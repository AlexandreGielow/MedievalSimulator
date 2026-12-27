using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Handles click-to-place building previews using Unity's new Input System.
/// Shows a green/red semi-transparent ghost on the ground, supports Q/E/R rotation,
/// checks footprint overlap & stockpile cost, and instantiates the real prefab on confirm.
/// </summary>
public class BuildingPlacer : MonoBehaviour
{
    public static BuildingPlacer Instance { get; private set; }
    public static bool IsAnyPlacing => Instance != null && Instance.IsPlacing;

    [Header("References")]
    public Inventory stockpileInventory;
    public Camera targetCamera;
    public Transform buildingsParent;

    [Header("Placement Settings")]
    [SerializeField] private float maxRayDistance = 300f;
    [SerializeField] private float scrollRotationStepDegrees = 15f;
    [SerializeField] private float shiftFreeRotationStepDegrees = 3f;
    [SerializeField] private float quickRotateSnapDegrees = 90f;
    [SerializeField] private float defenseSnapRadius = 1.65f;
    [SerializeField] private float normalGridSnapStep = 0.5f;
    [SerializeField] private float overlapShrinkXZ = 0.14f;
    [SerializeField] private float mapHalfExtent = 46f;
    [SerializeField] private LayerMask overlapLayers = ~0;

    private GameObject _ghostInstance;
    private Renderer[] _ghostRenderers;
    private Material _ghostValidMat;
    private Material _ghostInvalidMat;
    private float _currentYaw;
    private bool _hasValidGroundPoint;
    private bool _isCurrentPlacementValid;
    private bool _isBlockedByOverlap;
    private bool _canAffordCurrent;
    private bool _isWithinBounds;
    private bool _lastVisualValid;
    private bool _hasAppliedVisualState;

    public BuildingDefinition ActiveBuilding { get; private set; }
    public bool IsPlacing => ActiveBuilding != null;

    public event Action<BuildingDefinition> OnPlacementStateChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResolveReferences();
        CreateGhostMaterials();
    }

    private void Start()
    {
        ResolveReferences();
    }

    private void OnDestroy()
    {
        CancelPlacement();

        if (Instance == this)
        {
            Instance = null;
        }

        if (_ghostValidMat != null)
        {
            Destroy(_ghostValidMat);
        }

        if (_ghostInvalidMat != null)
        {
            Destroy(_ghostInvalidMat);
        }
    }

    public void BeginPlacement(BuildingDefinition definition)
    {
        if (definition == null || definition.prefab == null)
        {
            return;
        }

        ResolveReferences();
        ClearGhost();

        ActiveBuilding = definition;
        // Preserve _currentYaw across consecutive placements so walls/buildings keep their chosen facing.
        _hasValidGroundPoint = false;
        _isCurrentPlacementValid = false;
        _isBlockedByOverlap = false;
        _canAffordCurrent = false;
        _isWithinBounds = false;
        _hasAppliedVisualState = false;

        _ghostInstance = Instantiate(definition.prefab);
        _ghostInstance.name = $"{definition.buildingName}_Ghost";
        PrepareGhostInstance(_ghostInstance);

        OnPlacementStateChanged?.Invoke(ActiveBuilding);
    }

    public void CancelPlacement()
    {
        if (ActiveBuilding == null && _ghostInstance == null)
        {
            return;
        }

        ClearGhost();
        ActiveBuilding = null;
        _hasValidGroundPoint = false;
        _isCurrentPlacementValid = false;
        _hasAppliedVisualState = false;

        OnPlacementStateChanged?.Invoke(null);
    }

    private void Update()
    {
        if (!IsPlacing)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;

        if ((mouse != null && mouse.rightButton.wasPressedThisFrame) ||
            (keyboard != null && keyboard.escapeKey.wasPressedThisFrame))
        {
            CancelPlacement();
            return;
        }

        bool shiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

        // Scroll-wheel rotation (15° steps per notch; Shift + scroll for smooth free rotation).
        if (mouse != null)
        {
            float scrollY = mouse.scroll.ReadValue().y;
            if (!Mathf.Approximately(scrollY, 0f))
            {
                float notches = Mathf.Abs(scrollY) > 10f ? scrollY / 120f : scrollY;
                if (shiftHeld)
                {
                    _currentYaw = Mathf.Repeat(_currentYaw + notches * shiftFreeRotationStepDegrees, 360f);
                }
                else
                {
                    float dir = Mathf.Sign(notches);
                    _currentYaw = Mathf.Repeat(Mathf.Round(_currentYaw / scrollRotationStepDegrees) * scrollRotationStepDegrees + dir * scrollRotationStepDegrees, 360f);
                }
            }
        }

        // Keyboard rotation: R = quick 90° snap, Q/E = 15° steps.
        if (keyboard != null)
        {
            if (keyboard.rKey.wasPressedThisFrame)
            {
                _currentYaw = Mathf.Repeat(Mathf.Round(_currentYaw / quickRotateSnapDegrees) * quickRotateSnapDegrees + quickRotateSnapDegrees, 360f);
            }
            else if (keyboard.eKey.wasPressedThisFrame)
            {
                _currentYaw = Mathf.Repeat(_currentYaw + scrollRotationStepDegrees, 360f);
            }
            else if (keyboard.qKey.wasPressedThisFrame)
            {
                _currentYaw = Mathf.Repeat(_currentYaw - scrollRotationStepDegrees + 360f, 360f);
            }
        }

        if (mouse == null || targetCamera == null)
        {
            return;
        }

        Vector2 screenPos = mouse.position.ReadValue();
        UpdateGhostPoseAndValidity(screenPos, shiftHeld);

        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (InventoryHUD.IsPointerOverHUD(screenPos) || BuildBarHUD.IsPointerOverHUD(screenPos))
            {
                return;
            }

            if (_hasValidGroundPoint && _isCurrentPlacementValid)
            {
                ConfirmPlacement();
            }
            else if (_hasValidGroundPoint)
            {
                if (_isBlockedByOverlap)
                {
                    InventoryHUD.ShowStatusMessage("Blocked by another object", 1.8f);
                }
                else if (!_canAffordCurrent)
                {
                    InventoryHUD.ShowStatusMessage("Not enough resources!", 1.8f);
                }
                else if (!_isWithinBounds)
                {
                    InventoryHUD.ShowStatusMessage("Out of buildable area", 1.8f);
                }
            }
        }
    }

    private void UpdateGhostPoseAndValidity(Vector2 screenPos, bool shiftHeld)
    {
        if (_ghostInstance == null)
        {
            return;
        }

        if (!TryGetGroundPoint(screenPos, out Vector3 groundPoint))
        {
            _hasValidGroundPoint = false;
            _isCurrentPlacementValid = false;
            _isBlockedByOverlap = false;
            _canAffordCurrent = false;
            _isWithinBounds = false;
            ApplyGhostTint(false);
            return;
        }

        _hasValidGroundPoint = true;

        Vector3 targetPos = groundPoint;
        float targetYaw = _currentYaw;

        if (ActiveBuilding.category == BuildingCategory.Defense)
        {
            if (TrySnapDefensivePiece(groundPoint, _currentYaw, shiftHeld, out Vector3 snappedPos, out float snappedYaw))
            {
                targetPos = snappedPos;
                targetYaw = snappedYaw;
            }
        }
        else if (!shiftHeld && normalGridSnapStep > 0.01f)
        {
            targetPos.x = Mathf.Round(targetPos.x / normalGridSnapStep) * normalGridSnapStep;
            targetPos.z = Mathf.Round(targetPos.z / normalGridSnapStep) * normalGridSnapStep;
        }

        targetPos.y = 0f;
        Quaternion rotation = Quaternion.Euler(0f, targetYaw, 0f);
        _ghostInstance.transform.SetPositionAndRotation(targetPos, rotation);

        _isWithinBounds = Mathf.Abs(targetPos.x) <= mapHalfExtent && Mathf.Abs(targetPos.z) <= mapHalfExtent;
        _canAffordCurrent = ActiveBuilding.CanAfford(stockpileInventory);
        _isBlockedByOverlap = HasFootprintOverlap(targetPos, rotation, ActiveBuilding.footprintSize);

        _isCurrentPlacementValid = _isWithinBounds && _canAffordCurrent && !_isBlockedByOverlap;
        ApplyGhostTint(_isCurrentPlacementValid);
    }

    private bool TrySnapDefensivePiece(Vector3 cursorPoint, float userYaw, bool disableSnap, out Vector3 snappedPos, out float snappedYaw)
    {
        snappedPos = cursorPoint;
        snappedYaw = userYaw;

        if (disableSnap || ActiveBuilding == null)
        {
            return false;
        }

        DefensiveStructure[] neighbors = FindObjectsByType<DefensiveStructure>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        if (neighbors == null || neighbors.Length == 0)
        {
            return false;
        }

        float ghostHalfW = Mathf.Max(0.25f, ActiveBuilding.footprintSize.x * 0.5f);
        float ghostHalfD = Mathf.Max(0.25f, ActiveBuilding.footprintSize.z * 0.5f);
        float bestDistSq = defenseSnapRadius * defenseSnapRadius;
        bool foundSnap = false;

        for (int i = 0; i < neighbors.Length; i++)
        {
            DefensiveStructure neighbor = neighbors[i];
            if (neighbor == null || !neighbor.isActiveAndEnabled)
            {
                continue;
            }

            Transform nt = neighbor.transform;
            Vector3 nPos = nt.position;
            nPos.y = 0f;

            Vector3 nRight = nt.right;
            nRight.y = 0f;
            if (nRight.sqrMagnitude < 0.001f) continue;
            nRight.Normalize();

            Vector3 nForward = nt.forward;
            nForward.y = 0f;
            if (nForward.sqrMagnitude < 0.001f) continue;
            nForward.Normalize();

            float nHalfW = 2.0f;
            float nHalfD = 0.45f;
            BoxCollider nBox = neighbor.GetComponent<BoxCollider>();
            if (nBox != null)
            {
                nHalfW = Mathf.Max(0.25f, nBox.size.x * Mathf.Abs(nt.lossyScale.x) * 0.5f);
                nHalfD = Mathf.Max(0.25f, nBox.size.z * Mathf.Abs(nt.lossyScale.z) * 0.5f);
            }

            // Always allow snapping to left/right edges; Watchtowers also allow front/back edges.
            int edgeCount = neighbor.defenseType == DefenseType.Tower ? 4 : 2;
            for (int e = 0; e < edgeCount; e++)
            {
                Vector3 edgeDir;
                float nEdgeDist;
                switch (e)
                {
                    case 0:
                        edgeDir = nRight;
                        nEdgeDist = nHalfW;
                        break;
                    case 1:
                        edgeDir = -nRight;
                        nEdgeDist = nHalfW;
                        break;
                    case 2:
                        edgeDir = nForward;
                        nEdgeDist = nHalfD;
                        break;
                    default:
                        edgeDir = -nForward;
                        nEdgeDist = nHalfD;
                        break;
                }

                // Compute yaw whose local +right points along edgeDir (so walls align flush end-to-end).
                float alignedYaw = Mathf.Repeat(Mathf.Atan2(-edgeDir.z, edgeDir.x) * Mathf.Rad2Deg, 360f);

                // Support 90° corner snaps if the player intentionally rotated perpendicular to this wall.
                float deltaPerpA = Mathf.Abs(Mathf.DeltaAngle(userYaw, alignedYaw + 90f));
                float deltaPerpB = Mathf.Abs(Mathf.DeltaAngle(userYaw, alignedYaw - 90f));
                bool wantsCorner = Mathf.Min(deltaPerpA, deltaPerpB) <= 22.5f;

                Vector3 candidatePos;
                float candidateYaw;
                if (wantsCorner)
                {
                    candidateYaw = deltaPerpA <= deltaPerpB
                        ? Mathf.Repeat(alignedYaw + 90f, 360f)
                        : Mathf.Repeat(alignedYaw - 90f, 360f);
                    Vector3 ghostRight = Quaternion.Euler(0f, candidateYaw, 0f) * Vector3.right;
                    Vector3 edgePoint = nPos + edgeDir * (nEdgeDist + ghostHalfD);
                    // Snap either corner extension (forward or backward along the perpendicular wall).
                    float sign = Vector3.Dot(cursorPoint - edgePoint, ghostRight) >= 0f ? 1f : -1f;
                    candidatePos = edgePoint + ghostRight * (sign * (ghostHalfW - ghostHalfD));
                }
                else
                {
                    candidateYaw = alignedYaw;
                    candidatePos = nPos + edgeDir * (nEdgeDist + ghostHalfW);
                }

                candidatePos.y = 0f;
                Vector3 delta = cursorPoint - candidatePos;
                delta.y = 0f;
                float distSq = delta.sqrMagnitude;

                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    snappedPos = candidatePos;
                    snappedYaw = candidateYaw;
                    foundSnap = true;
                }
            }
        }

        return foundSnap;
    }

    private void ConfirmPlacement()
    {
        if (ActiveBuilding == null || _ghostInstance == null)
        {
            return;
        }

        if (!ActiveBuilding.ConsumeCost(stockpileInventory))
        {
            return;
        }

        EnsureBuildingsParent();

        Vector3 spawnPos = _ghostInstance.transform.position;
        Quaternion spawnRot = _ghostInstance.transform.rotation;

        GameObject placed = Instantiate(ActiveBuilding.prefab, spawnPos, spawnRot, buildingsParent);
        placed.name = ActiveBuilding.buildingName;

        EntityLevel entityLevel = placed.GetComponent<EntityLevel>();
        if (entityLevel == null)
        {
            entityLevel = placed.AddComponent<EntityLevel>();
        }

        entityLevel.level = 1;
        entityLevel.maxLevel = Mathf.Max(1, ActiveBuilding.maxLevel);

        Inventory inv = placed.GetComponent<Inventory>();
        if (ActiveBuilding.hasInventory)
        {
            if (inv == null)
            {
                inv = placed.AddComponent<Inventory>();
            }

            inv.maxCapacity = ActiveBuilding.baseStorageCapacity;
        }

        LandmarkInfo landmark = placed.GetComponent<LandmarkInfo>();
        if (landmark == null)
        {
            landmark = placed.AddComponent<LandmarkInfo>();
        }

        landmark.displayName = ActiveBuilding.buildingName;
        landmark.buildingDefinitionName = ActiveBuilding.buildingName;
        landmark.isPlacedBuilding = true;
        landmark.entityLevel = entityLevel;
        landmark.landmarkInventory = inv;
        landmark.stockpileInventory = stockpileInventory;

        SaveableEntity saveEntity = placed.GetComponent<SaveableEntity>();
        if (saveEntity == null)
        {
            saveEntity = placed.AddComponent<SaveableEntity>();
        }

        saveEntity.EnsureId();

        // Ensure placed building keeps its colliders and carving NavMeshObstacles active.
        foreach (Collider col in placed.GetComponentsInChildren<Collider>(true))
        {
            col.enabled = true;
        }

        foreach (NavMeshObstacle obs in placed.GetComponentsInChildren<NavMeshObstacle>(true))
        {
            obs.enabled = true;
            obs.carving = true;
        }

        // Preserve chosen yaw (including snapped orientation) for consecutive placements.
        _currentYaw = Mathf.Repeat(spawnRot.eulerAngles.y, 360f);

        // Keep placement active for consecutive defensive pieces while affordable; single-place normal buildings.
        bool continueChain = ActiveBuilding.category == BuildingCategory.Defense && ActiveBuilding.CanAfford(stockpileInventory);
        if (!continueChain)
        {
            CancelPlacement();
        }
    }

    private bool TryGetGroundPoint(Vector2 screenPos, out Vector3 point)
    {
        Ray ray = targetCamera.ScreenPointToRay(screenPos);
        RaycastHit[] hits = Physics.RaycastAll(ray, maxRayDistance);

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider != null && hits[i].collider.gameObject.name == "Ground")
            {
                point = hits[i].point;
                point.y = 0f;
                return true;
            }
        }

        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
        if (groundPlane.Raycast(ray, out float enter) && enter <= maxRayDistance)
        {
            point = ray.GetPoint(enter);
            point.y = 0f;
            return true;
        }

        point = Vector3.zero;
        return false;
    }

    private bool HasFootprintOverlap(Vector3 position, Quaternion rotation, Vector3 footprintSize)
    {
        // Shrink X/Z slightly (~0.14m total) so edge-to-edge snapped walls do not falsely collide.
        float shrinkHalf = Mathf.Max(0.02f, overlapShrinkXZ * 0.5f);
        Vector3 halfExtents = new Vector3(
            Mathf.Max(0.15f, footprintSize.x * 0.5f - shrinkHalf),
            Mathf.Max(0.25f, footprintSize.y * 0.45f),
            Mathf.Max(0.15f, footprintSize.z * 0.5f - shrinkHalf)
        );

        Vector3 center = position + Vector3.up * (halfExtents.y + 0.15f);
        Collider[] hits = Physics.OverlapBox(center, halfExtents, rotation, overlapLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null || col.isTrigger || col.gameObject.name == "Ground")
            {
                continue;
            }

            if (_ghostInstance != null && col.transform.IsChildOf(_ghostInstance.transform))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void PrepareGhostInstance(GameObject ghost)
    {
        foreach (Collider col in ghost.GetComponentsInChildren<Collider>(true))
        {
            Destroy(col);
        }

        foreach (NavMeshObstacle obs in ghost.GetComponentsInChildren<NavMeshObstacle>(true))
        {
            Destroy(obs);
        }

        foreach (LandmarkInfo lm in ghost.GetComponentsInChildren<LandmarkInfo>(true))
        {
            Destroy(lm);
        }

        foreach (EntityLevel lvl in ghost.GetComponentsInChildren<EntityLevel>(true))
        {
            Destroy(lvl);
        }

        foreach (NightLightController nlc in ghost.GetComponentsInChildren<NightLightController>(true))
        {
            Destroy(nlc);
        }

        foreach (HouseBuilding hb in ghost.GetComponentsInChildren<HouseBuilding>(true))
        {
            Destroy(hb);
        }

        foreach (MilitaryTrainingBuilding mtb in ghost.GetComponentsInChildren<MilitaryTrainingBuilding>(true))
        {
            Destroy(mtb);
        }

        foreach (DefensiveStructure ds in ghost.GetComponentsInChildren<DefensiveStructure>(true))
        {
            Destroy(ds);
        }

        foreach (SaveableEntity se in ghost.GetComponentsInChildren<SaveableEntity>(true))
        {
            Destroy(se);
        }

        foreach (StorageNode sn in ghost.GetComponentsInChildren<StorageNode>(true))
        {
            Destroy(sn);
        }

        foreach (Inventory inv in ghost.GetComponentsInChildren<Inventory>(true))
        {
            Destroy(inv);
        }

        foreach (Light l in ghost.GetComponentsInChildren<Light>(true))
        {
            Destroy(l);
        }

        _ghostRenderers = ghost.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < _ghostRenderers.Length; i++)
        {
            _ghostRenderers[i].shadowCastingMode = ShadowCastingMode.Off;
            _ghostRenderers[i].receiveShadows = false;
        }
    }

    private void ApplyGhostTint(bool isValid)
    {
        if (_ghostRenderers == null || (_hasAppliedVisualState && _lastVisualValid == isValid))
        {
            return;
        }

        _hasAppliedVisualState = true;
        _lastVisualValid = isValid;

        Material targetMat = isValid ? _ghostValidMat : _ghostInvalidMat;
        for (int i = 0; i < _ghostRenderers.Length; i++)
        {
            if (_ghostRenderers[i] == null)
            {
                continue;
            }

            Material[] slots = new Material[_ghostRenderers[i].sharedMaterials.Length];
            for (int j = 0; j < slots.Length; j++)
            {
                slots[j] = targetMat;
            }

            _ghostRenderers[i].sharedMaterials = slots;
        }
    }

    private void ClearGhost()
    {
        if (_ghostInstance != null)
        {
            Destroy(_ghostInstance);
            _ghostInstance = null;
        }

        _ghostRenderers = null;
    }

    private void CreateGhostMaterials()
    {
        _ghostValidMat = CreateTransparentUrpMaterial(new Color(0.20f, 0.90f, 0.35f, 0.45f));
        _ghostInvalidMat = CreateTransparentUrpMaterial(new Color(0.92f, 0.22f, 0.20f, 0.45f));
    }

    private static Material CreateTransparentUrpMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Smoothness", 0.1f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }

    private void EnsureBuildingsParent()
    {
        if (buildingsParent != null)
        {
            return;
        }

        GameObject existing = GameObject.Find("PlacedBuildings");
        if (existing != null)
        {
            buildingsParent = existing.transform;
            return;
        }

        GameObject parentGo = new GameObject("PlacedBuildings");
        buildingsParent = parentGo.transform;
    }

    private void ResolveReferences()
    {
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (stockpileInventory == null)
        {
            GameObject wp = GameObject.Find("Woodpile");
            if (wp != null)
            {
                stockpileInventory = wp.GetComponent<Inventory>();
            }
        }
    }
}
