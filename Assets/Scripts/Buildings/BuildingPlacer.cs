using System;
using System.Collections.Generic;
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
    [SerializeField] private float mapHalfExtent = 96f;
    [SerializeField] private float maxNormalBuildSlopeDegrees = 34f;
    [SerializeField] private float maxDefenseBuildSlopeDegrees = 36f;
    [SerializeField] private float maxFootprintHeightDelta = 3.5f;
    [SerializeField] private float maxFoundationDrop = 3.5f;
    [SerializeField] private LayerMask overlapLayers = ~0;
    [SerializeField] private int maxDragWallSegments = 30;

    private struct DragWallSegment
    {
        public Vector3 position;
        public Quaternion rotation;
        public bool isValid;
    }

    private GameObject _ghostInstance;
    private BuildingFoundation _ghostFoundation;
    private GameObject _ghostDirectionArrow;
    private Renderer _ghostArrowRenderer;
    private Material _arrowValidMat;
    private Material _arrowInvalidMat;
    private Mesh _arrowMesh;
    private Renderer[] _ghostRenderers;
    private Material _ghostValidMat;
    private Material _ghostInvalidMat;
    private float _currentYaw;
    private bool _hasValidGroundPoint;
    private bool _isCurrentPlacementValid;
    private bool _isBlockedByOverlap;
    private bool _isTooSteep;
    private bool _isInvalidWaterPlacement;
    private bool _isMissingMineralNode;
    private HarvestableNode _snappedMineralNode;
    private bool _canAffordCurrent;
    private bool _isWithinBounds;
    private bool _hasManualBridgeRotation;
    private bool _lastVisualValid;
    private bool _hasAppliedVisualState;

    private bool _isDraggingWall;
    private Vector3 _dragStartPos;
    private float _dragStartYaw;
    private readonly List<DragWallSegment> _dragSegments = new List<DragWallSegment>(24);
    private readonly List<GameObject> _dragGhostPool = new List<GameObject>(24);

    public BuildingDefinition ActiveBuilding { get; private set; }
    public bool IsPlacing => ActiveBuilding != null;
    public bool IsDraggingWall => _isDraggingWall;
    public int DragValidSegmentCount { get; private set; }
    public int DragTotalSegmentCount => _dragSegments.Count;

    public event Action<BuildingDefinition> OnPlacementStateChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;

        // Upgrade legacy serialized scene slope limits so hillside building with stone foundation skirts works immediately.
        if (maxNormalBuildSlopeDegrees < 34f) maxNormalBuildSlopeDegrees = 34f;
        if (maxDefenseBuildSlopeDegrees < 36f) maxDefenseBuildSlopeDegrees = 36f;
        if (maxFootprintHeightDelta < 3.5f) maxFootprintHeightDelta = 3.5f;
        if (maxFoundationDrop < 3.5f) maxFoundationDrop = 3.5f;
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

        if (!definition.IsUnlocked())
        {
            InventoryHUD.ShowStatusMessage($"{definition.buildingName} is locked â€” {definition.GetLockReason()}", 2.4f);
            return;
        }

        ResolveReferences();
        if (definition.prefab.GetComponent<KeepBuilding>() != null && KeepBuilding.Instance != null)
        {
            InventoryHUD.ShowStatusMessage("Village Camp / Keep is already built!", 2.4f);
            return;
        }
        ClearGhost();

        ActiveBuilding = definition;
        // Enforce mandatory 45-degree angle alignment for walls, wall corners, gates, and towers.
        if (IsMandatoryDefenseAngle(definition))
        {
            _currentYaw = SnapTo45(_currentYaw);
        }
        _hasValidGroundPoint = false;
        _isCurrentPlacementValid = false;
        _isBlockedByOverlap = false;
        _isTooSteep = false;
        _isInvalidWaterPlacement = false;
        _isMissingMineralNode = false;
        _snappedMineralNode = null;
        _canAffordCurrent = false;
        _isWithinBounds = false;
        _hasAppliedVisualState = false;
        _hasManualBridgeRotation = false;

        if (DirtRoadSystem.Instance != null && DirtRoadSystem.IsPaintingRoads)
        {
            DirtRoadSystem.Instance.SetRoadPaintMode(false);
        }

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
        bool mandatoryDefenseAngle = IsMandatoryDefenseAngle(ActiveBuilding);
        float stepDeg = mandatoryDefenseAngle ? 45f : scrollRotationStepDegrees;

        // Scroll-wheel rotation (mandatory 45-degree steps for defenses; 15-degree steps or Shift free-rotate for other buildings).
        if (mouse != null)
        {
            float scrollY = mouse.scroll.ReadValue().y;
            if (!Mathf.Approximately(scrollY, 0f))
            {
                _hasManualBridgeRotation = true;
                float notches = Mathf.Abs(scrollY) > 10f ? scrollY / 120f : scrollY;
                if (shiftHeld && !mandatoryDefenseAngle)
                {
                    _currentYaw = Mathf.Repeat(_currentYaw + notches * shiftFreeRotationStepDegrees, 360f);
                }
                else
                {
                    float dir = Mathf.Sign(notches);
                    _currentYaw = Mathf.Repeat(Mathf.Round(_currentYaw / stepDeg) * stepDeg + dir * stepDeg, 360f);
                }
            }
        }

        // Keyboard rotation: R = quick 90-degree snap, Q/E = 45-degree steps for defenses (15-degree for other buildings).
        if (keyboard != null)
        {
            if (keyboard.rKey.wasPressedThisFrame)
            {
                _hasManualBridgeRotation = true;
                _currentYaw = Mathf.Repeat(Mathf.Round(_currentYaw / quickRotateSnapDegrees) * quickRotateSnapDegrees + quickRotateSnapDegrees, 360f);
            }
            else if (keyboard.eKey.wasPressedThisFrame)
            {
                _hasManualBridgeRotation = true;
                _currentYaw = Mathf.Repeat(Mathf.Round(_currentYaw / stepDeg) * stepDeg + stepDeg, 360f);
            }
            else if (keyboard.qKey.wasPressedThisFrame)
            {
                _hasManualBridgeRotation = true;
                _currentYaw = Mathf.Repeat(Mathf.Round(_currentYaw / stepDeg) * stepDeg - stepDeg + 360f, 360f);
            }
        }

        if (mouse == null || targetCamera == null)
        {
            return;
        }

        Vector2 screenPos = mouse.position.ReadValue();

        // Active click-and-drag wall line preview & release-to-place.
        if (_isDraggingWall)
        {
            UpdateWallDragPreview(screenPos);

            if (mouse.leftButton.wasReleasedThisFrame)
            {
                ConfirmWallDragPlacement();
            }

            return;
        }

        UpdateGhostPoseAndValidity(screenPos, shiftHeld);

        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (InventoryHUD.IsPointerOverHUD(screenPos) ||
                BuildBarHUD.IsPointerOverHUD(screenPos) ||
                TechTreeHUD.IsPointerOverHUD(screenPos))
            {
                return;
            }

            if (IsDraggableWall(ActiveBuilding) && _hasValidGroundPoint)
            {
                BeginWallDrag();
                UpdateWallDragPreview(screenPos);
                return;
            }

            if (_hasValidGroundPoint && _isCurrentPlacementValid)
            {
                ConfirmPlacement();
            }
            else if (_hasValidGroundPoint)
            {
                ShowPlacementFailureReason();
            }
        }
    }

    private void ShowPlacementFailureReason()
    {
        if (_isBlockedByOverlap)
        {
            InventoryHUD.ShowStatusMessage("Blocked by another object", 1.8f);
        }
        else if (_isMissingMineralNode)
        {
            InventoryHUD.ShowStatusMessage("Must be placed directly on a Stone, Iron, or Gold deposit!", 2.2f);
        }
        else if (_isInvalidWaterPlacement)
        {
            string waterMsg = ActiveBuilding != null && ActiveBuilding.requiresWaterCrossing
                ? "Bridge must span across the river!"
                : "Cannot build in water!";
            InventoryHUD.ShowStatusMessage(waterMsg, 1.8f);
        }
        else if (_isTooSteep)
        {
            InventoryHUD.ShowStatusMessage("Terrain too steep!", 1.8f);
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

    private static bool IsMandatoryDefenseAngle(BuildingDefinition def)
    {
        return def != null && def.category == BuildingCategory.Defense;
    }

    private static float SnapTo45(float yaw)
    {
        return Mathf.Repeat(Mathf.Round(yaw / 45f) * 45f, 360f);
    }

    private static bool IsDraggableWall(BuildingDefinition def)
    {
        if (def == null || def.prefab == null || def.category != BuildingCategory.Defense)
        {
            return false;
        }

        DefensiveStructure ds = def.prefab.GetComponent<DefensiveStructure>();
        return ds != null && ds.defenseType == DefenseType.Wall && !ds.IsWallCorner;
    }

    private void BeginWallDrag()
    {
        if (_ghostInstance == null) return;
        _isDraggingWall = true;
        _dragStartPos = _ghostInstance.transform.position;
        _dragStartYaw = _ghostInstance.transform.eulerAngles.y;
        _dragSegments.Clear();
        DragValidSegmentCount = 0;

        if (_ghostInstance != null)
        {
            _ghostInstance.SetActive(false);
        }
    }

    private void UpdateWallDragPreview(Vector2 screenPos)
    {
        _dragSegments.Clear();
        DragValidSegmentCount = 0;

        if (ActiveBuilding == null || !TryGetGroundPoint(screenPos, out Vector3 cursorPos))
        {
            HideAllDragGhosts();
            return;
        }

        float segmentLen = GetWallDragStepLength(ActiveBuilding);
        Vector3 delta = cursorPos - _dragStartPos;
        delta.y = 0f;
        float dist = delta.magnitude;

        Vector3 dir;
        float yaw;
        int count;

        if (dist < segmentLen * 0.45f)
        {
            yaw = SnapTo45(_dragStartYaw);
            dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            count = 1;
        }
        else
        {
            float rawYaw = Mathf.Repeat(Mathf.Atan2(-delta.z, delta.x) * Mathf.Rad2Deg, 360f);
            yaw = SnapTo45(rawYaw);
            dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            float projectedDist = Mathf.Max(0f, Vector3.Dot(delta, dir));
            count = Mathf.Clamp(Mathf.FloorToInt(projectedDist / segmentLen) + 1, 1, Mathf.Max(1, maxDragWallSegments));
        }

        // If dragging away from an existing wall at a new 45°/90° angle, re-snap segment 0
        // at the actual drag yaw so the corner joint interlocks cleanly without a sideways offset.
        Vector3 dragOrigin = _dragStartPos;
        if (TrySnapDefensivePiece(_dragStartPos, yaw, disableSnap: false, out Vector3 snappedOrigin, out float snappedOriginYaw))
        {
            if (Mathf.Abs(Mathf.DeltaAngle(snappedOriginYaw, yaw)) <= 1f)
            {
                dragOrigin = snappedOrigin;
            }
        }

        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        int availWood = VillageStockpile.GetTotal(ResourceType.Wood, stockpileInventory);
        int availStone = VillageStockpile.GetTotal(ResourceType.Stone, stockpileInventory);
        int availIron = VillageStockpile.GetTotal(ResourceType.Iron, stockpileInventory);
        int availPlanks = VillageStockpile.GetTotal(ResourceType.Planks, stockpileInventory);
        int availIngots = VillageStockpile.GetTotal(ResourceType.IronIngot, stockpileInventory);
        int availCutStone = VillageStockpile.GetTotal(ResourceType.CutStone, stockpileInventory);
        int usedWood = 0;
        int usedStone = 0;
        int usedIron = 0;
        int usedPlanks = 0;
        int usedIngots = 0;
        int usedCutStone = 0;

        for (int i = 0; i < count; i++)
        {
            Vector3 segPos = dragOrigin + dir * (i * segmentLen);
            segPos.y = TerrainUtility.SampleHeight(segPos);

            bool withinBounds = Mathf.Abs(segPos.x) <= mapHalfExtent && Mathf.Abs(segPos.z) <= mapHalfExtent;
            bool invalidWater = IsInvalidWaterPlacement(segPos, rot, ActiveBuilding);
            bool tooSteep = IsTerrainTooSteep(segPos, rot, ActiveBuilding);
            bool overlap = HasFootprintOverlap(segPos, rot, ActiveBuilding.footprintSize);

            bool canAffordNext =
                (usedWood + ActiveBuilding.woodCost <= availWood) &&
                (usedStone + ActiveBuilding.stoneCost <= availStone) &&
                (usedIron + ActiveBuilding.ironCost <= availIron) &&
                (usedPlanks + ActiveBuilding.planksCost <= availPlanks) &&
                (usedIngots + ActiveBuilding.ironIngotCost <= availIngots) &&
                (usedCutStone + ActiveBuilding.cutStoneCost <= availCutStone);

            bool valid = withinBounds && !invalidWater && !tooSteep && !overlap && canAffordNext;
            if (valid)
            {
                usedWood += ActiveBuilding.woodCost;
                usedStone += ActiveBuilding.stoneCost;
                usedIron += ActiveBuilding.ironCost;
                usedPlanks += ActiveBuilding.planksCost;
                usedIngots += ActiveBuilding.ironIngotCost;
                usedCutStone += ActiveBuilding.cutStoneCost;
                DragValidSegmentCount++;
            }

            _dragSegments.Add(new DragWallSegment
            {
                position = segPos,
                rotation = rot,
                isValid = valid
            });
        }

        // Sync pooled ghost meshes to match the current drag segments.
        EnsureDragGhostPoolSize(_dragSegments.Count);
        for (int i = 0; i < _dragGhostPool.Count; i++)
        {
            GameObject g = _dragGhostPool[i];
            if (g == null) continue;

            if (i < _dragSegments.Count)
            {
                DragWallSegment seg = _dragSegments[i];
                g.SetActive(true);
                g.transform.SetPositionAndRotation(seg.position, seg.rotation);
                ApplyMaterialToGhost(g, seg.isValid ? _ghostValidMat : _ghostInvalidMat);
            }
            else
            {
                g.SetActive(false);
            }
        }
    }

    private static float GetWallDragStepLength(BuildingDefinition def)
    {
        if (def == null) return 3.4f;
        if (def.prefab != null)
        {
            DefensiveStructure ds = def.prefab.GetComponent<DefensiveStructure>();
            bool isStone = ds != null && ds.IsStoneWall;
            float overlap = isStone ? 0.44f : 0.30f;

            BoxCollider box = def.prefab.GetComponent<BoxCollider>();
            if (box != null && box.size.x > 0.5f)
            {
                // Match straight-wall snap port spacing (2 * endTuck -> airtight seamless wall line).
                return Mathf.Max(1.0f, box.size.x - overlap);
            }
        }
        return Mathf.Max(1.0f, def.footprintSize.x - 0.36f);
    }

    private void ConfirmWallDragPlacement()
    {
        _isDraggingWall = false;
        HideAllDragGhosts();

        if (_ghostInstance != null)
        {
            _ghostInstance.SetActive(true);
        }

        if (ActiveBuilding == null || _dragSegments.Count == 0)
        {
            return;
        }

        int placedCount = 0;
        float lastYaw = _currentYaw;

        for (int i = 0; i < _dragSegments.Count; i++)
        {
            DragWallSegment seg = _dragSegments[i];
            if (!seg.isValid) continue;
            if (!ActiveBuilding.ConsumeCost(stockpileInventory)) break;

            bool assignBuilder = placedCount < 4;
            Vector3 segPos = seg.position;
            Quaternion segRot = seg.rotation;
            GameCommandDispatcher.Dispatch(new PlaceBuildingCmd
            {
                senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                buildingDefinitionName = ActiveBuilding.buildingName,
                position = segPos,
                rotation = segRot,
                localExecuteAction = () => SpawnPlacedBuildingAt(segPos, segRot, dispatchIdleBuilder: assignBuilder)
            });
            lastYaw = seg.rotation.eulerAngles.y;
            placedCount++;
        }

        _dragSegments.Clear();
        DragValidSegmentCount = 0;

        if (placedCount > 0)
        {
            _currentYaw = Mathf.Repeat(lastYaw, 360f);
            if (placedCount > 1)
            {
                InventoryHUD.ShowStatusMessage($"Placed {placedCount} {ActiveBuilding.buildingName} segments!", 2.2f);
            }

            if (!ActiveBuilding.CanAfford(stockpileInventory))
            {
                CancelPlacement();
            }
        }
        else
        {
            InventoryHUD.ShowStatusMessage("Cannot place wall line here (blocked or insufficient resources).", 2.0f);
        }
    }

    private void EnsureDragGhostPoolSize(int required)
    {
        while (_dragGhostPool.Count < required && ActiveBuilding != null && ActiveBuilding.prefab != null)
        {
            GameObject g = Instantiate(ActiveBuilding.prefab);
            g.name = $"{ActiveBuilding.buildingName}_DragGhost_{_dragGhostPool.Count}";
            PrepareGhostInstance(g);
            g.SetActive(false);
            _dragGhostPool.Add(g);
        }
    }

    private void HideAllDragGhosts()
    {
        for (int i = 0; i < _dragGhostPool.Count; i++)
        {
            if (_dragGhostPool[i] != null) _dragGhostPool[i].SetActive(false);
        }
    }

    private void DestroyAllDragGhosts()
    {
        for (int i = 0; i < _dragGhostPool.Count; i++)
        {
            if (_dragGhostPool[i] != null) Destroy(_dragGhostPool[i]);
        }
        _dragGhostPool.Clear();
        _dragSegments.Clear();
        _isDraggingWall = false;
        DragValidSegmentCount = 0;
    }

    private static void ApplyMaterialToGhost(GameObject ghost, Material mat)
    {
        if (ghost == null || mat == null) return;
        Renderer[] renderers = ghost.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            Material[] mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int m = 0; m < mats.Length; m++) mats[m] = mat;
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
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
            _isTooSteep = false;
            _isInvalidWaterPlacement = false;
            _canAffordCurrent = false;
            _isWithinBounds = false;
            ApplyGhostTint(false);
            return;
        }

        _hasValidGroundPoint = true;

        Vector3 targetPos = groundPoint;
        float targetYaw = _currentYaw;

        if (ActiveBuilding.requiresWaterCrossing)
        {
            // Auto-snap X gently onto river centerline & orient perpendicular to current unless player rotated manually.
            if (!shiftHeld)
            {
                float riverX = TerrainUtility.GetRiverCenterX(targetPos.z);
                if (Mathf.Abs(targetPos.x - riverX) <= 5.5f)
                {
                    targetPos.x = riverX;
                }

                if (!_hasManualBridgeRotation)
                {
                    targetYaw = TerrainUtility.GetRiverCrossingYaw(targetPos.z);
                    _currentYaw = targetYaw;
                }
            }

            // Seat bridge cleanly above the water surface, matching bank height.
            Quaternion previewRot = Quaternion.Euler(0f, targetYaw, 0f);
            float halfSpan = Mathf.Max(4.0f, ActiveBuilding.footprintSize.x * 0.5f);
            float bankAY = TerrainUtility.SampleHeight(targetPos - previewRot * Vector3.right * halfSpan);
            float bankBY = TerrainUtility.SampleHeight(targetPos + previewRot * Vector3.right * halfSpan);
            float bankDeckY = Mathf.Max(bankAY, bankBY) + 0.08f;
            targetPos.y = Mathf.Max(TerrainUtility.WaterSurfaceY + 0.52f, bankDeckY);
        }
        else
        {
            if (ActiveBuilding.category == BuildingCategory.Defense)
            {
                targetYaw = SnapTo45(_currentYaw);
                if (TrySnapDefensivePiece(groundPoint, targetYaw, shiftHeld, out Vector3 snappedPos, out float snappedYaw))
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

            targetPos.y = TerrainUtility.SampleHeight(targetPos);
        }

        if (ActiveBuilding.requiresWaterBank && !_hasManualBridgeRotation)
        {
            if (TerrainUtility.TryFindNearbyWaterDirection(targetPos, 1.8f, 6.2f, out Vector3 waterDir))
            {
                targetYaw = Mathf.Repeat(Mathf.Atan2(waterDir.x, waterDir.z) * Mathf.Rad2Deg, 360f);
                _currentYaw = targetYaw;
            }
        }

        _snappedMineralNode = null;
        _isMissingMineralNode = false;

        if (ActiveBuilding.requiresMineralNode)
        {
            HarvestableNode nearestDeposit = FindNearestMineralDeposit(targetPos, 6.5f);
            if (nearestDeposit != null)
            {
                _snappedMineralNode = nearestDeposit;
                targetPos = nearestDeposit.transform.position;
                targetPos.y = TerrainUtility.SampleHeight(targetPos);
            }
            else
            {
                _isMissingMineralNode = true;
            }
        }

        // Auto-orient non-defense land buildings so their front door (+Z) faces the uphill/ground-touching side on slopes
        // (until the player manually rotates with Q/E/R or Scroll).
        if (!_hasManualBridgeRotation &&
            BuildingFoundation.SupportsFoundation(ActiveBuilding) &&
            ActiveBuilding.category != BuildingCategory.Defense &&
            !ActiveBuilding.requiresWaterBank)
        {
            float sampleR = Mathf.Clamp(Mathf.Max(ActiveBuilding.footprintSize.x, ActiveBuilding.footprintSize.z) * 0.5f, 1.5f, 6f);
            float hPx = TerrainUtility.SampleHeight(targetPos + Vector3.right * sampleR);
            float hNx = TerrainUtility.SampleHeight(targetPos - Vector3.right * sampleR);
            float hPz = TerrainUtility.SampleHeight(targetPos + Vector3.forward * sampleR);
            float hNz = TerrainUtility.SampleHeight(targetPos - Vector3.forward * sampleR);
            Vector2 uphill = new Vector2(hPx - hNx, hPz - hNz);
            if (uphill.magnitude > 0.22f)
            {
                float uphillYaw = Mathf.Atan2(uphill.x, uphill.y) * Mathf.Rad2Deg;
                targetYaw = Mathf.Repeat(Mathf.Round(uphillYaw / 15f) * 15f, 360f);
                _currentYaw = targetYaw;
            }
        }

        Quaternion rotation = Quaternion.Euler(0f, targetYaw, 0f);

        // Seat land buildings on the highest footprint corner (minus snug 0.12m embed) and preview the procedural stone foundation skirt.
        if (BuildingFoundation.SupportsFoundation(ActiveBuilding))
        {
            BuildingFoundation.FoundationMetrics fm = BuildingFoundation.ComputeFoundationMetrics(targetPos, rotation, ActiveBuilding.footprintSize);
            targetPos.y = fm.seatedY;
            _ghostInstance.transform.SetPositionAndRotation(targetPos, rotation);

            if (_ghostFoundation == null)
            {
                _ghostFoundation = _ghostInstance.GetComponent<BuildingFoundation>();
                if (_ghostFoundation == null) _ghostFoundation = _ghostInstance.AddComponent<BuildingFoundation>();
                _ghostFoundation.isGhostPreview = true;
            }
            _ghostFoundation.ConfigureAndBuild(ActiveBuilding.footprintSize, seatTransformToHighestCorner: false,
                overrideMaterial: _isCurrentPlacementValid ? _ghostValidMat : _ghostInvalidMat);
        }
        else
        {
            _ghostInstance.transform.SetPositionAndRotation(targetPos, rotation);
        }

        _isWithinBounds = Mathf.Abs(targetPos.x) <= mapHalfExtent && Mathf.Abs(targetPos.z) <= mapHalfExtent;
        _canAffordCurrent = ActiveBuilding.CanAfford(stockpileInventory);
        _isInvalidWaterPlacement = IsInvalidWaterPlacement(targetPos, rotation, ActiveBuilding);
        _isTooSteep = (ActiveBuilding.requiresWaterCrossing || ActiveBuilding.requiresWaterBank || ActiveBuilding.requiresMineralNode)
            ? false
            : IsTerrainTooSteep(targetPos, rotation, ActiveBuilding);
        _isBlockedByOverlap = HasFootprintOverlap(targetPos, rotation, ActiveBuilding.footprintSize);

        _isCurrentPlacementValid = _isWithinBounds && _canAffordCurrent && !_isInvalidWaterPlacement && !_isMissingMineralNode && !_isTooSteep && !_isBlockedByOverlap;
        ApplyGhostTint(_isCurrentPlacementValid);
        if (_ghostFoundation != null)
        {
            _ghostFoundation.SetGhostMaterial(_isCurrentPlacementValid ? _ghostValidMat : _ghostInvalidMat);
        }
        UpdateGhostDirectionArrow(targetPos, rotation, _isCurrentPlacementValid);
    }

    private void UpdateGhostDirectionArrow(Vector3 ghostPos, Quaternion ghostRot, bool valid)
    {
        if (ActiveBuilding == null || _ghostInstance == null)
        {
            if (_ghostDirectionArrow != null) _ghostDirectionArrow.SetActive(false);
            return;
        }

        if (_ghostDirectionArrow == null)
        {
            _ghostDirectionArrow = new GameObject("__PlacementDirectionArrow");
            MeshFilter mf = _ghostDirectionArrow.AddComponent<MeshFilter>();
            if (_arrowMesh == null) _arrowMesh = BuildFlatArrowMesh();
            mf.sharedMesh = _arrowMesh;

            _ghostArrowRenderer = _ghostDirectionArrow.AddComponent<MeshRenderer>();
            _ghostArrowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ghostArrowRenderer.receiveShadows = false;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (_arrowValidMat == null)
            {
                _arrowValidMat = new Material(unlit);
                _arrowValidMat.SetColor("_BaseColor", new Color(0.98f, 0.86f, 0.24f, 1f));
                _arrowValidMat.SetColor("_Color", new Color(0.98f, 0.86f, 0.24f, 1f));
            }
            if (_arrowInvalidMat == null)
            {
                _arrowInvalidMat = new Material(unlit);
                _arrowInvalidMat.SetColor("_BaseColor", new Color(0.94f, 0.26f, 0.22f, 1f));
                _arrowInvalidMat.SetColor("_Color", new Color(0.94f, 0.26f, 0.22f, 1f));
            }
        }

        _ghostDirectionArrow.SetActive(true);
        // Position arrow just outside the front door (+Z) for buildings, or facing outside (+Z) for walls/defenses.
        float forwardOffset = Mathf.Max(1.0f, ActiveBuilding.footprintSize.z * 0.5f + 0.85f);
        Vector3 arrowWorld = ghostPos + (ghostRot * Vector3.forward) * forwardOffset;
        arrowWorld.y = Mathf.Max(ghostPos.y, TerrainUtility.SampleHeight(arrowWorld)) + 0.22f;

        _ghostDirectionArrow.transform.SetPositionAndRotation(arrowWorld, ghostRot);
        if (_ghostArrowRenderer != null)
        {
            _ghostArrowRenderer.sharedMaterial = valid ? _arrowValidMat : _arrowInvalidMat;
        }
    }

    private static Mesh BuildFlatArrowMesh()
    {
        Mesh m = new Mesh { name = "PlacementDirectionArrowMesh" };
        // Flat horizontal arrow pointing along +Z (length ~1.4m, head width ~0.95m).
        Vector3[] verts =
        {
            // Shaft (0..3)
            new Vector3(-0.18f, 0f, -0.45f),
            new Vector3( 0.18f, 0f, -0.45f),
            new Vector3( 0.18f, 0f,  0.22f),
            new Vector3(-0.18f, 0f,  0.22f),
            // Arrowhead triangle (4..6)
            new Vector3(-0.50f, 0f,  0.22f),
            new Vector3( 0.50f, 0f,  0.22f),
            new Vector3( 0.00f, 0f,  0.95f)
        };
        // CW winding viewed from +Y so both shaft and arrowhead face straight up toward the RTS camera.
        int[] tris =
        {
            0, 3, 2, 0, 2, 1,
            4, 6, 5
        };
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private bool TrySnapDefensivePiece(Vector3 cursorPoint, float userYaw, bool disableSnap, out Vector3 snappedPos, out float snappedYaw)
    {
        snappedPos = cursorPoint;
        snappedYaw = userYaw;

        if (disableSnap || ActiveBuilding == null)
        {
            return false;
        }

        DefensiveStructure[] neighbors = FindObjectsByType<DefensiveStructure>(FindObjectsInactive.Exclude);
        if (neighbors == null || neighbors.Length == 0)
        {
            return false;
        }

        DefensiveStructure ghostDef = ActiveBuilding.prefab != null
            ? ActiveBuilding.prefab.GetComponent<DefensiveStructure>()
            : null;
        bool ghostIsStraightWall = ghostDef != null && ghostDef.defenseType == DefenseType.Wall && !ghostDef.IsWallCorner;

        Vector3[] ghostPortsPos;
        Vector3[] ghostPortsDir;
        if (ghostDef != null)
        {
            ghostDef.GetSnapPortsLocal(ActiveBuilding.footprintSize, out ghostPortsPos, out ghostPortsDir);
        }
        else
        {
            float ghostHalfW = Mathf.Max(0.25f, ActiveBuilding.footprintSize.x * 0.5f);
            ghostPortsPos = new[] { new Vector3(ghostHalfW, 0f, 0f), new Vector3(-ghostHalfW, 0f, 0f) };
            ghostPortsDir = new[] { Vector3.right, Vector3.left };
        }

        float bestScore = float.MaxValue;
        float maxSnapDistSq = (defenseSnapRadius * 1.45f) * (defenseSnapRadius * 1.45f);
        bool foundSnap = false;
        float snappedUserYaw = SnapTo45(userYaw);

        for (int i = 0; i < neighbors.Length; i++)
        {
            DefensiveStructure neighbor = neighbors[i];
            if (neighbor == null || !neighbor.isActiveAndEnabled)
            {
                continue;
            }

            Transform nt = neighbor.transform;
            bool neighborIsStraightWall = neighbor.defenseType == DefenseType.Wall && !neighbor.IsWallCorner;
            BoxCollider nBox = neighbor.GetComponent<BoxCollider>();
            Vector3 nFootprint = nBox != null ? nBox.size : new Vector3(4.2f, 2.5f, 1.4f);
            neighbor.GetSnapPortsLocal(nFootprint, out Vector3[] nPortsLocal, out Vector3[] nDirsLocal);

            for (int np = 0; np < nPortsLocal.Length; np++)
            {
                Vector3 nPortPosWS = nt.TransformPoint(nPortsLocal[np]);
                nPortPosWS.y = 0f;

                Vector3 nPortDirWS = nt.TransformDirection(nDirsLocal[np]);
                nPortDirWS.y = 0f;
                if (nPortDirWS.sqrMagnitude < 0.001f) continue;
                nPortDirWS.Normalize();

                Vector3 targetGhostPortDirWS = -nPortDirWS;
                float targetDirAngle = Mathf.Atan2(-targetGhostPortDirWS.z, targetGhostPortDirWS.x) * Mathf.Rad2Deg;

                for (int gp = 0; gp < ghostPortsPos.Length; gp++)
                {
                    Vector3 gDirLocal = ghostPortsDir[gp];
                    float localDirAngle = Mathf.Atan2(-gDirLocal.z, gDirLocal.x) * Mathf.Rad2Deg;
                    float colinearYaw = SnapTo45(targetDirAngle - localDirAngle);

                    // 1. Standard flush colinear snap (straight wall-to-wall or wall-to-corner-piece).
                    EvaluateDefensiveSnapCandidate(
                        cursorPoint, snappedUserYaw, maxSnapDistSq,
                        nPortPosWS, ghostPortsPos[gp], colinearYaw, 0f,
                        ref bestScore, ref snappedPos, ref snappedYaw, ref foundSnap);

                    // 2. Angled post-to-post corner snap (45° or 90°) between two straight walls:
                    //    Snap end-posts cleanly onto the same corner point, tucking BOTH walls inward
                    //    so 90° and 45° junctions interlock flush with zero outer notch or gap.
                    if (ghostIsStraightWall && neighborIsStraightWall)
                    {
                        float relAngle = Mathf.Abs(Mathf.DeltaAngle(colinearYaw, snappedUserYaw));
                        if (relAngle >= 35f && relAngle <= 145f)
                        {
                            float cornerTuck = relAngle >= 70f ? 0.36f : 0.22f;
                            Quaternion userRot = Quaternion.Euler(0f, snappedUserYaw, 0f);
                            Vector3 gDirWS = (userRot * gDirLocal).normalized;

                            // Tuck neighbor inward (-nPortDirWS) and pull ghost center inward (+gDirWS)
                            // so candidatePos = cornerJointPos - gDirWS * halfW sits closer to the corner.
                            Vector3 cornerJointPos = nPortPosWS - (nPortDirWS * cornerTuck) + (gDirWS * cornerTuck);

                            EvaluateDefensiveSnapCandidate(
                                cursorPoint, snappedUserYaw, maxSnapDistSq,
                                cornerJointPos, ghostPortsPos[gp], snappedUserYaw, -0.15f,
                                ref bestScore, ref snappedPos, ref snappedYaw, ref foundSnap);
                        }
                    }
                }
            }
        }

        return foundSnap;
    }

    private static void EvaluateDefensiveSnapCandidate(
        Vector3 cursorPoint,
        float snappedUserYaw,
        float maxSnapDistSq,
        Vector3 targetPortWorldPos,
        Vector3 ghostPortLocalPos,
        float candidateYaw,
        float scoreBias,
        ref float bestScore,
        ref Vector3 snappedPos,
        ref float snappedYaw,
        ref bool foundSnap)
    {
        Quaternion candidateRot = Quaternion.Euler(0f, candidateYaw, 0f);
        Vector3 candidatePos = targetPortWorldPos - (candidateRot * ghostPortLocalPos);
        candidatePos.y = 0f;

        Vector3 delta = cursorPoint - candidatePos;
        delta.y = 0f;
        float distSq = delta.sqrMagnitude;
        if (distSq > maxSnapDistSq) return;

        float angleDiff = Mathf.Abs(Mathf.DeltaAngle(snappedUserYaw, candidateYaw));
        float score = distSq + (angleDiff / 180f) * 0.45f + scoreBias;

        if (score < bestScore)
        {
            bestScore = score;
            snappedPos = candidatePos;
            snappedYaw = candidateYaw;
            foundSnap = true;
        }
    }

    private void ConfirmPlacement()
    {
        if (ActiveBuilding == null || _ghostInstance == null)
        {
            return;
        }

        if (ActiveBuilding.prefab != null && ActiveBuilding.prefab.GetComponent<KeepBuilding>() != null && KeepBuilding.Instance != null)
        {
            InventoryHUD.ShowStatusMessage("Village Camp / Keep is already built!", 2.4f);
            CancelPlacement();
            return;
        }

        if (!ActiveBuilding.ConsumeCost(stockpileInventory))
        {
            return;
        }

        EnsureBuildingsParent();

        Vector3 spawnPos = _ghostInstance.transform.position;
        Quaternion spawnRot = _ghostInstance.transform.rotation;

        // Special case: plantable forestry sapling goes under [Environment]/ResourceNodes/Trees without building components.
        if (ActiveBuilding.prefab.GetComponent<PlantableTreeGrowth>() != null)
        {
            Transform treesParent = FindTreesParent();
            GameObject sapling = Instantiate(ActiveBuilding.prefab, spawnPos, spawnRot, treesParent);
            sapling.name = $"PlantedTree_{UnityEngine.Random.Range(100, 999)}";

            SaveableEntity saplingSave = sapling.GetComponent<SaveableEntity>();
            if (saplingSave == null) saplingSave = sapling.AddComponent<SaveableEntity>();
            saplingSave.EnsureId();

            foreach (Collider col in sapling.GetComponentsInChildren<Collider>(true))
            {
                col.enabled = true;
            }

            _currentYaw = Mathf.Repeat(spawnRot.eulerAngles.y + 47f, 360f);
            if (!ActiveBuilding.CanAfford(stockpileInventory))
            {
                CancelPlacement();
            }
            return;
        }

        GameCommandDispatcher.Dispatch(new PlaceBuildingCmd
        {
            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
            buildingDefinitionName = ActiveBuilding.buildingName,
            position = spawnPos,
            rotation = spawnRot,
            localExecuteAction = () => SpawnPlacedBuildingAt(spawnPos, spawnRot, dispatchIdleBuilder: true)
        });

        // Preserve chosen yaw (including snapped orientation) for consecutive placements.
        _currentYaw = Mathf.Repeat(spawnRot.eulerAngles.y, 360f);

        // Keep placement active for consecutive defensive pieces while affordable; single-place normal buildings.
        bool continueChain = ActiveBuilding.category == BuildingCategory.Defense && ActiveBuilding.CanAfford(stockpileInventory);
        if (!continueChain)
        {
            CancelPlacement();
        }
    }

    /// <summary>
    /// Executes a remote Co-op PlaceBuildingCmd by looking up the BuildingDefinition by name.
    /// </summary>
    public void PlaceBuildingByNameFromNetwork(string buildingName, Vector3 spawnPos, Quaternion spawnRot)
    {
        if (string.IsNullOrEmpty(buildingName)) return;
        BuildBarHUD bar = FindAnyObjectByType<BuildBarHUD>();
        if (bar == null || bar.buildings == null) return;

        BuildingDefinition found = null;
        for (int i = 0; i < bar.buildings.Count; i++)
        {
            if (bar.buildings[i] != null && bar.buildings[i].buildingName == buildingName)
            {
                found = bar.buildings[i];
                break;
            }
        }
        if (found == null || found.prefab == null) return;

        BuildingDefinition prevActive = ActiveBuilding;
        ActiveBuilding = found;
        if (found.ConsumeCost(stockpileInventory))
        {
            SpawnPlacedBuildingAt(spawnPos, spawnRot, dispatchIdleBuilder: true);
        }
        ActiveBuilding = prevActive;
    }

    private void SpawnPlacedBuildingAt(Vector3 spawnPos, Quaternion spawnRot, bool dispatchIdleBuilder)
    {
        EnsureBuildingsParent();
        if (ActiveBuilding != null)
        {
            ClearOverlappingTrees(spawnPos, spawnRot, ActiveBuilding.footprintSize);
            if (BuildingFoundation.SupportsFoundation(ActiveBuilding))
            {
                BuildingFoundation.FoundationMetrics fm = BuildingFoundation.ComputeFoundationMetrics(spawnPos, spawnRot, ActiveBuilding.footprintSize);
                spawnPos.y = fm.seatedY;
            }
        }
        GameObject placed = Instantiate(ActiveBuilding.prefab, spawnPos, spawnRot, buildingsParent);
        placed.name = ActiveBuilding.buildingName;

        // Build procedural stone foundation skirt BEFORE ConstructionSite initializes so it reveals smoothly from the ground up!
        if (BuildingFoundation.SupportsFoundation(ActiveBuilding))
        {
            BuildingFoundation foundation = placed.GetComponent<BuildingFoundation>();
            if (foundation == null) foundation = placed.AddComponent<BuildingFoundation>();
            foundation.isGhostPreview = false;
            foundation.ConfigureAndBuild(ActiveBuilding.footprintSize, seatTransformToHighestCorner: false);
        }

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

        // If placed directly on a mineral deposit (Mining Pit), consume the surface boulder and lock the pit to its mineral.
        MiningPitBuilding miningPit = placed.GetComponent<MiningPitBuilding>();
        if (miningPit != null && ActiveBuilding.requiresMineralNode && _snappedMineralNode != null)
        {
            ResourceType depositType = _snappedMineralNode.resourceType;
            _snappedMineralNode.remainingYield = 0;
            _snappedMineralNode.gameObject.SetActive(false);
            _snappedMineralNode = null;
            miningPit.InitializeFromMineralDeposit(depositType);
            landmark.displayName = $"{depositType} Mining Pit";
        }

        // Ensure placed building keeps its colliders and carving NavMeshObstacles active.
        foreach (Collider col in placed.GetComponentsInChildren<Collider>(true))
        {
            col.enabled = true;
        }

        // Attach a front-door RoadAnchor child transform so players can snap manual roads cleanly to every construction.
        if (ActiveBuilding.category != BuildingCategory.Defense && !ActiveBuilding.requiresWaterCrossing)
        {
            if (placed.transform.Find("RoadAnchor") == null)
            {
                GameObject anchor = new GameObject("RoadAnchor");
                anchor.transform.SetParent(placed.transform, false);
                anchor.transform.localPosition = new Vector3(0f, 0f, ActiveBuilding.footprintSize.z * 0.5f + 1.05f);
            }
        }

        foreach (NavMeshObstacle obs in placed.GetComponentsInChildren<NavMeshObstacle>(true))
        {
            obs.enabled = true;
            obs.carving = true;
        }

        BridgeStructure bridge = placed.GetComponent<BridgeStructure>();
        if (bridge != null)
        {
            bridge.RefreshBridgeLink();
        }

        // Start newly placed buildings as scaffolded ConstructionSites and auto-dispatch 1 nearest idle builder.
        ConstructionSite site = placed.GetComponent<ConstructionSite>();
        if (site == null)
        {
            site = placed.AddComponent<ConstructionSite>();
        }
        int totalCost = ActiveBuilding.woodCost + ActiveBuilding.stoneCost + ActiveBuilding.ironCost
                      + ActiveBuilding.planksCost + ActiveBuilding.ironIngotCost + ActiveBuilding.cutStoneCost;
        bool isTreeSapling = ActiveBuilding.prefab != null && ActiveBuilding.prefab.GetComponent<PlantableTreeGrowth>() != null;
        float buildDuration = isTreeSapling ? 5f : Mathf.Clamp(22f + totalCost * 1.65f, 22f, 85f);
        site.InitializeSite(ActiveBuilding.footprintSize, buildDuration, 0f);
        if (dispatchIdleBuilder)
        {
            TryDispatchNearestIdleBuilder(site);
        }
    }

    private bool TryGetGroundPoint(Vector2 screenPos, out Vector3 point)
    {
        Ray ray = targetCamera.ScreenPointToRay(screenPos);
        RaycastHit[] hits = Physics.RaycastAll(ray, maxRayDistance);

        float closestDist = float.MaxValue;
        bool foundHit = false;
        Vector3 bestPoint = Vector3.zero;

        for (int i = 0; i < hits.Length; i++)
        {
            if (TerrainUtility.IsGroundCollider(hits[i].collider) && hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
                bestPoint = hits[i].point;
                foundHit = true;
            }
        }

        if (foundHit)
        {
            point = bestPoint;
            return true;
        }

        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
        if (groundPlane.Raycast(ray, out float enter) && enter <= maxRayDistance)
        {
            point = ray.GetPoint(enter);
            point.y = TerrainUtility.SampleHeight(point);
            return true;
        }

        point = Vector3.zero;
        return false;
    }

    private bool IsInvalidWaterPlacement(Vector3 position, Quaternion rotation, BuildingDefinition definition)
    {
        if (definition == null)
        {
            return false;
        }

        if (definition.requiresWaterCrossing)
        {
            // Bridge center must sit over the river water, and both abutment ends must reach dry banks.
            bool centerOverWater = TerrainUtility.IsUnderwater(position, 0.05f);
            float endDist = Mathf.Max(3.6f, definition.footprintSize.x * 0.45f);
            Vector3 right = rotation * Vector3.right;
            Vector3 endA = position - right * endDist;
            Vector3 endB = position + right * endDist;

            bool bankADry = !TerrainUtility.IsUnderwater(endA, -0.05f);
            bool bankBDry = !TerrainUtility.IsUnderwater(endB, -0.05f);

            return !(centerOverWater && bankADry && bankBDry);
        }

        if (definition.requiresWaterBank)
        {
            // Fisherman's Hut must sit on dry bank (center + rear corners dry) with water right in front or nearby.
            bool centerDry = !TerrainUtility.IsUnderwater(position, 0.02f);
            Vector3 backPos = position - (rotation * Vector3.forward) * Mathf.Max(1.0f, definition.footprintSize.z * 0.38f);
            bool backDry = !TerrainUtility.IsUnderwater(backPos, 0.04f);
            bool hasNearbyWater = TerrainUtility.TryFindNearbyWaterDirection(position, 1.6f, 6.2f, out _);
            return !(centerDry && backDry && hasNearbyWater);
        }

        // Normal land buildings cannot sit in water or on wet riverbed banks.
        if (TerrainUtility.IsUnderwater(position, TerrainUtility.ShorelineMargin))
        {
            return true;
        }

        float halfW = Mathf.Max(0.25f, definition.footprintSize.x * 0.42f);
        float halfD = Mathf.Max(0.25f, definition.footprintSize.z * 0.42f);
        Vector3[] corners =
        {
            new Vector3(-halfW, 0f, -halfD),
            new Vector3( halfW, 0f, -halfD),
            new Vector3(-halfW, 0f,  halfD),
            new Vector3( halfW, 0f,  halfD)
        };

        for (int i = 0; i < corners.Length; i++)
        {
            if (TerrainUtility.IsUnderwater(position + rotation * corners[i], TerrainUtility.ShorelineMargin * 0.5f))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsTerrainTooSteep(Vector3 position, Quaternion rotation, BuildingDefinition definition)
    {
        if (definition == null || Terrain.activeTerrain == null)
        {
            return false;
        }

        float maxSlope = definition.category == BuildingCategory.Defense
            ? maxDefenseBuildSlopeDegrees
            : maxNormalBuildSlopeDegrees;

        if (TerrainUtility.SampleSlopeDegrees(position) > maxSlope)
        {
            return true;
        }

        float halfW = Mathf.Max(0.25f, definition.footprintSize.x * 0.45f);
        float halfD = Mathf.Max(0.25f, definition.footprintSize.z * 0.45f);

        Vector3[] cornerOffsets =
        {
            new Vector3(-halfW, 0f, -halfD),
            new Vector3( halfW, 0f, -halfD),
            new Vector3(-halfW, 0f,  halfD),
            new Vector3( halfW, 0f,  halfD)
        };

        float minY = position.y;
        float maxY = position.y;
        int steepCorners = 0;
        bool isDefense = definition.category == BuildingCategory.Defense;

        for (int i = 0; i < cornerOffsets.Length; i++)
        {
            Vector3 worldCorner = position + rotation * cornerOffsets[i];
            if (TerrainUtility.SampleSlopeDegrees(worldCorner) > maxSlope)
            {
                steepCorners++;
                if (!isDefense || steepCorners > 2)
                {
                    return true;
                }
            }

            float h = TerrainUtility.SampleHeight(worldCorner);
            if (h < minY) minY = h;
            if (h > maxY) maxY = h;
        }

        float allowedDelta = Mathf.Max(maxFoundationDrop, isDefense
            ? maxFootprintHeightDelta * 1.25f
            : maxFootprintHeightDelta);

        return (maxY - minY) > allowedDelta;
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

        bool placingDefense = ActiveBuilding != null && ActiveBuilding.category == BuildingCategory.Defense;
        DefensiveStructure ghostDefense = (placingDefense && ActiveBuilding.prefab != null)
            ? ActiveBuilding.prefab.GetComponent<DefensiveStructure>()
            : null;
        bool placingWallOrCorner = ghostDefense != null && ghostDefense.defenseType == DefenseType.Wall;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null || col.isTrigger || TerrainUtility.IsGroundCollider(col) || col.gameObject.name == "RiverNavBlocker")
            {
                continue;
            }

            if (_ghostInstance != null && col.transform.IsChildOf(_ghostInstance.transform))
            {
                continue;
            }

            if (_snappedMineralNode != null && col.transform.IsChildOf(_snappedMineralNode.transform))
            {
                continue;
            }

            // Allow placing any building directly over trees (trees will be cleared automatically on placement).
            if (IsClearableTreeCollider(col))
            {
                continue;
            }

            // Allow wall/corner/tower joints to interlock cleanly at 45° and 90° corners without blocking,
            // while still blocking structures stacked directly on top of an existing center.
            if (ghostDefense != null && (ghostDefense.defenseType == DefenseType.Wall || ghostDefense.defenseType == DefenseType.Tower))
            {
                DefensiveStructure hitDefense = col.GetComponentInParent<DefensiveStructure>();
                if (hitDefense != null && (hitDefense.defenseType == DefenseType.Wall || hitDefense.defenseType == DefenseType.Tower))
                {
                    Vector3 delta = hitDefense.transform.position - position;
                    delta.y = 0f;
                    bool involvesTower = ghostDefense.defenseType == DefenseType.Tower || hitDefense.defenseType == DefenseType.Tower;
                    float minCenterDist = involvesTower
                        ? 1.55f
                        : ((ghostDefense.IsWallCorner || hitDefense.IsWallCorner) ? 1.45f : 2.15f);
                    if (delta.sqrMagnitude >= minCenterDist * minCenterDist)
                    {
                        continue;
                    }
                }
            }

            // Allow walls/defenses (and building edges) to overlap slightly into scenario cliffs,
            // boulders, and rocks so fortifications seal airtight against terrain obstacles with zero gaps.
            if (IsScenarioObstacleCollider(col))
            {
                Vector3 closest = col.ClosestPoint(center);
                Vector3 localClosest = Quaternion.Inverse(rotation) * (closest - center);
                float allowTuckX = placingDefense ? 1.45f : 0.45f;
                float allowTuckZ = placingDefense ? 0.35f : 0.45f;
                float coreHalfX = Mathf.Max(0.30f, halfExtents.x - allowTuckX);
                float coreHalfZ = Mathf.Max(0.25f, halfExtents.z - allowTuckZ);

                bool hitsInnerCore = Mathf.Abs(localClosest.x) < coreHalfX && Mathf.Abs(localClosest.z) < coreHalfZ;
                if (!hitsInnerCore)
                {
                    continue;
                }
            }

            return true;
        }

        return false;
    }

    private static bool IsScenarioObstacleCollider(Collider col)
    {
        if (col == null) return false;
        if (col.GetComponentInParent<LandmarkInfo>() != null) return false;
        if (col.GetComponentInParent<ConstructionSite>() != null) return false;
        if (col.GetComponentInParent<DefensiveStructure>() != null) return false;
        if (col.GetComponentInParent<RTSVillager>() != null) return false;
        if (col.GetComponentInParent<EnemyUnit>() != null) return false;
        if (col.GetComponentInParent<PlayerSiegeUnit>() != null) return false;
        return true;
    }

    private static bool IsClearableTreeCollider(Collider col)
    {
        if (col == null) return false;
        if (col.GetComponentInParent<HarvestableTree>() != null) return true;
        if (col.GetComponentInParent<PlantableTreeGrowth>() != null) return true;
        HarvestableNode node = col.GetComponentInParent<HarvestableNode>();
        if (node != null && node.resourceType == ResourceType.Wood) return true;
        return false;
    }

    private static GameObject ResolveTreeRoot(Collider col)
    {
        if (col == null) return null;
        HarvestableTree tree = col.GetComponentInParent<HarvestableTree>();
        if (tree != null) return tree.gameObject;
        PlantableTreeGrowth sapling = col.GetComponentInParent<PlantableTreeGrowth>();
        if (sapling != null) return sapling.gameObject;
        HarvestableNode node = col.GetComponentInParent<HarvestableNode>();
        if (node != null && node.resourceType == ResourceType.Wood) return node.gameObject;
        return null;
    }

    private void ClearOverlappingTrees(Vector3 position, Quaternion rotation, Vector3 footprintSize)
    {
        Vector3 halfExtents = new Vector3(
            Mathf.Max(0.8f, footprintSize.x * 0.5f + 0.55f),
            Mathf.Max(2.0f, footprintSize.y * 0.5f + 1.5f),
            Mathf.Max(0.8f, footprintSize.z * 0.5f + 0.55f));
        Vector3 center = position + Vector3.up * halfExtents.y;

        Collider[] hits = Physics.OverlapBox(center, halfExtents, rotation, overlapLayers, QueryTriggerInteraction.Collide);
        if (hits == null || hits.Length == 0) return;

        HashSet<GameObject> toClear = new HashSet<GameObject>();
        for (int i = 0; i < hits.Length; i++)
        {
            GameObject treeRoot = ResolveTreeRoot(hits[i]);
            if (treeRoot != null)
            {
                toClear.Add(treeRoot);
            }
        }

        foreach (GameObject treeGo in toClear)
        {
            if (treeGo != null)
            {
                Destroy(treeGo);
            }
        }
    }

    private static HarvestableNode FindNearestMineralDeposit(Vector3 worldPos, float maxSnapRadius)
    {
        IReadOnlyList<HarvestableNode> nodes = HarvestableNode.AllActiveNodes;
        HarvestableNode best = null;
        float bestSq = maxSnapRadius * maxSnapRadius;

        for (int i = 0; i < nodes.Count; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null || !n.gameObject.activeInHierarchy || n.IsDepleted || n.isUnlimited) continue;
            if (n.resourceType != ResourceType.Stone && n.resourceType != ResourceType.Iron && n.resourceType != ResourceType.Gold) continue;
            if (n.GetComponent<MiningPitBuilding>() != null) continue;

            Vector3 d = n.transform.position - worldPos;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq <= bestSq)
            {
                bestSq = sq;
                best = n;
            }
        }

        return best;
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

        foreach (BridgeStructure bs in ghost.GetComponentsInChildren<BridgeStructure>(true))
        {
            Destroy(bs);
        }

        foreach (Unity.AI.Navigation.NavMeshLink link in ghost.GetComponentsInChildren<Unity.AI.Navigation.NavMeshLink>(true))
        {
            Destroy(link);
        }

        foreach (PlantableTreeGrowth ptg in ghost.GetComponentsInChildren<PlantableTreeGrowth>(true))
        {
            if (ptg.visualRoot != null)
            {
                ptg.visualRoot.localScale *= Mathf.Clamp(ptg.saplingScale, 0.15f, 0.5f);
            }
        }

        // Dependency-safe multi-pass strip on temporary ghost so [RequireComponent]
        // (e.g. StorageNode/RefineryProduction -> Inventory, KeepBuilding -> EntityLevel/Health)
        // never throws "Can't remove ... because ... depends on it".
        foreach (MonoBehaviour mb in ghost.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            if (mb is StorageNode || mb is Inventory || mb is EntityLevel || mb is Health) continue;
            DestroyImmediate(mb);
        }

        foreach (StorageNode sn in ghost.GetComponentsInChildren<StorageNode>(true))
        {
            if (sn != null) DestroyImmediate(sn);
        }

        foreach (Inventory inv in ghost.GetComponentsInChildren<Inventory>(true))
        {
            if (inv != null) DestroyImmediate(inv);
        }

        foreach (Health hp in ghost.GetComponentsInChildren<Health>(true))
        {
            if (hp != null) DestroyImmediate(hp);
        }

        foreach (EntityLevel lvl in ghost.GetComponentsInChildren<EntityLevel>(true))
        {
            if (lvl != null) DestroyImmediate(lvl);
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

    private static void TryDispatchNearestIdleBuilder(ConstructionSite site)
    {
        if (site == null || site.IsComplete) return;

        RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
        RTSVillager best = null;
        float bestDistSq = float.MaxValue;
        Vector3 sitePos = site.transform.position;

        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive || v.IsMustered) continue;
            if (v.CurrentState != RTSVillager.VillagerState.Idle) continue;

            float dSq = (v.transform.position - sitePos).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = v;
            }
        }

        if (best != null)
        {
            best.CommandBuild(site);
        }
    }

    private void ClearGhost()
    {
        DestroyAllDragGhosts();

        if (_ghostDirectionArrow != null)
        {
            Destroy(_ghostDirectionArrow);
            _ghostDirectionArrow = null;
            _ghostArrowRenderer = null;
        }
        if (_ghostInstance != null)
        {
            Destroy(_ghostInstance);
            _ghostInstance = null;
        }
        _ghostFoundation = null;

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

    private static Transform FindTreesParent()
    {
        GameObject existing = GameObject.Find("Trees");
        if (existing != null)
        {
            return existing.transform;
        }

        GameObject env = GameObject.Find("[Environment]");
        GameObject trees = new GameObject("Trees");
        if (env != null)
        {
            trees.transform.SetParent(env.transform, false);
        }

        return trees.transform;
    }

    private void ResolveReferences()
    {
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (stockpileInventory == null)
        {
            stockpileInventory = VillageStockpile.ResolveMainInventory();
        }

        Terrain activeTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (activeTerrain != null && activeTerrain.terrainData != null)
        {
            float terrainHalf = Mathf.Min(activeTerrain.terrainData.size.x, activeTerrain.terrainData.size.z) * 0.5f - 8f;
            if (terrainHalf > mapHalfExtent)
            {
                mapHalfExtent = terrainHalf;
            }
        }
    }
}
