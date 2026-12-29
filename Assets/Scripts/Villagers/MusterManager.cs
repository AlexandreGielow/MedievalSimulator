using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Handles the Muster Command (M hotkey): pulls trained militia (or selected villagers / peasant levy)
/// off civilian work, equips their best weapon + military armor overlay, and forms them into a
/// structured medieval battle line (Infantry/Recruit front rank, Cavalry flanks, Archers back rank)
/// at the right-clicked rally point. Shift+M (or Stand Down button) stands everyone down.
/// </summary>
public class MusterManager : MonoBehaviour
{
    public static MusterManager Instance { get; private set; }
    public static bool IsAwaitingMusterTarget => Instance != null && Instance._awaitingTarget;

    [Header("References")]
    public Camera targetCamera;
    public RTSUnitSelector unitSelector;

    [Header("Formation Settings")]
    [SerializeField] private float unitSpacing = 1.65f;
    [SerializeField] private float archerRankBackOffset = 2.2f;
    [SerializeField] private float cavalryFlankOffset = 1.85f;
    [SerializeField] private float maxRayDistance = 300f;

    private bool _awaitingTarget;
    private readonly List<RTSVillager> _pendingRoster = new List<RTSVillager>(16);

    private GameObject _rallyPreviewMarker;
    private GameObject _activeRallyBanner;
    private Material _bannerRedMat;
    private Material _ringGoldMat;

    public bool HasAnyMusteredUnits
    {
        get
        {
            RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].IsAlive && all[i].IsMustered)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public int MusteredCount
    {
        get
        {
            int count = 0;
            RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].IsAlive && all[i].IsMustered)
                {
                    count++;
                }
            }

            return count;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResolveReferences();
        CreateMarkerVisuals();
    }

    private void Start()
    {
        ResolveReferences();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (_rallyPreviewMarker != null) Destroy(_rallyPreviewMarker);
        if (_activeRallyBanner != null) Destroy(_activeRallyBanner);
        if (_bannerRedMat != null) Destroy(_bannerRedMat);
        if (_ringGoldMat != null) Destroy(_ringGoldMat);
    }

    private void Update()
    {
        if (BuildingPlacer.IsAnyPlacing)
        {
            if (_awaitingTarget)
            {
                CancelMusterTargeting();
            }

            return;
        }

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (keyboard != null)
        {
            bool shiftHeld = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

            if (keyboard.mKey.wasPressedThisFrame)
            {
                if (shiftHeld)
                {
                    StandDownAll();
                }
                else if (_awaitingTarget)
                {
                    CancelMusterTargeting();
                }
                else
                {
                    BeginMusterTargeting();
                }

                return;
            }

            if (_awaitingTarget && keyboard.escapeKey.wasPressedThisFrame)
            {
                CancelMusterTargeting();
                return;
            }
        }

        if (_awaitingTarget && mouse != null)
        {
            UpdateRallyPreview(mouse.position.ReadValue());

            if (mouse.rightButton.wasPressedThisFrame)
            {
                Vector2 screenPos = mouse.position.ReadValue();
                if (!InventoryHUD.IsPointerOverHUD(screenPos) && !BuildBarHUD.IsPointerOverHUD(screenPos))
                {
                    if (TryGetRallyPoint(screenPos, out Vector3 rallyPoint))
                    {
                        ExecuteMusterAt(rallyPoint);
                    }
                }
            }
        }
        else if (_activeRallyBanner != null && _activeRallyBanner.activeSelf && !HasAnyMusteredUnits)
        {
            _activeRallyBanner.SetActive(false);
        }
    }

    public void BeginMusterTargeting()
    {
        ResolveReferences();
        _pendingRoster.Clear();

        bool usedSelection = false;
        bool usedLevyFallback = false;

        // 1. Prefer currently selected alive villagers if the player has a selection.
        if (unitSelector != null && unitSelector.SelectedUnits != null && unitSelector.SelectedUnits.Count > 0)
        {
            for (int i = 0; i < unitSelector.SelectedUnits.Count; i++)
            {
                RTSVillager v = unitSelector.SelectedUnits[i];
                if (v != null && v.IsAlive && !_pendingRoster.Contains(v))
                {
                    _pendingRoster.Add(v);
                }
            }

            usedSelection = _pendingRoster.Count > 0;
        }

        // 2. Otherwise pull all trained militia (Melee, Archery, or Cavalry Lv.2+).
        if (_pendingRoster.Count == 0)
        {
            RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                RTSVillager v = all[i];
                if (v != null && v.IsAlive && v.IsMilitiaTrained)
                {
                    _pendingRoster.Add(v);
                }
            }

            // 3. Fallback: if no one is trained yet, raise an emergency Peasant Levy from all alive villagers.
            if (_pendingRoster.Count == 0)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    RTSVillager v = all[i];
                    if (v != null && v.IsAlive)
                    {
                        _pendingRoster.Add(v);
                    }
                }

                usedLevyFallback = _pendingRoster.Count > 0;
            }
        }

        if (_pendingRoster.Count == 0)
        {
            InventoryHUD.ShowStatusMessage("No villagers available to muster!", 2.2f);
            return;
        }

        // Immediately equip weapons & armor so the village visibly answers the horn.
        for (int i = 0; i < _pendingRoster.Count; i++)
        {
            _pendingRoster[i].CommandMusterInPlace();
        }

        if (unitSelector != null)
        {
            unitSelector.SelectUnits(_pendingRoster);
        }

        _awaitingTarget = true;
        if (_rallyPreviewMarker != null)
        {
            _rallyPreviewMarker.SetActive(true);
        }

        string groupLabel = usedSelection
            ? "selected unit(s)"
            : (usedLevyFallback ? "villager(s) (Peasant Levy)" : "trained militia");
        InventoryHUD.ShowStatusMessage($"Mustered {_pendingRoster.Count} {groupLabel} — Right-click to form up!", 3.2f);
    }

    public void CancelMusterTargeting()
    {
        _awaitingTarget = false;
        _pendingRoster.Clear();
        if (_rallyPreviewMarker != null)
        {
            _rallyPreviewMarker.SetActive(false);
        }
    }

    public void StandDownAll()
    {
        CancelMusterTargeting();

        int stoodDown = 0;
        RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].IsMustered)
            {
                all[i].StandDown(true);
                stoodDown++;
            }
        }

        if (_activeRallyBanner != null)
        {
            _activeRallyBanner.SetActive(false);
        }

        if (stoodDown > 0)
        {
            InventoryHUD.ShowStatusMessage($"Stood down {stoodDown} militia back to village duties.", 2.5f);
        }
    }

    /// <summary>
    /// Forms up a list of villagers into a 2-rank medieval battle formation at rallyPoint
    /// (Infantry/Recruit front line, Cavalry flanks, Archers back rank) facing away from the village center
    /// or along the squad's movement direction.
    /// </summary>
    public void FormUpUnitsAt(IReadOnlyList<RTSVillager> units, Vector3 rallyPoint)
    {
        if (units == null || units.Count == 0)
        {
            return;
        }

        // Compute squad centroid to derive natural facing direction toward the rally point.
        Vector3 centroid = Vector3.zero;
        int aliveCount = 0;
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] != null && units[i].IsAlive)
            {
                centroid += units[i].transform.position;
                aliveCount++;
            }
        }

        if (aliveCount == 0)
        {
            return;
        }

        centroid /= aliveCount;
        Vector3 forward = rallyPoint - centroid;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.25f)
        {
            forward = rallyPoint; // Face outward from village center (0,0,0)
            forward.y = 0f;
        }

        if (forward.sqrMagnitude < 0.04f)
        {
            forward = Vector3.right; // Default facing east toward the river choke point
        }

        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Quaternion facing = Quaternion.LookRotation(forward, Vector3.up);

        // Sort into tactical battle roles: Frontline (Infantry/Recruit), Flanks (Cavalry), Back Rank (Archers).
        List<RTSVillager> frontLine = new List<RTSVillager>();
        List<RTSVillager> archers = new List<RTSVillager>();
        List<RTSVillager> cavalry = new List<RTSVillager>();

        for (int i = 0; i < units.Count; i++)
        {
            RTSVillager v = units[i];
            if (v == null || !v.IsAlive) continue;

            CombatRole role = v.combatStats != null ? v.combatStats.PreferredRole : CombatRole.Recruit;
            bool isRanged = role == CombatRole.Archer || role == CombatRole.Crossbowman;
            if (isRanged)
            {
                archers.Add(v);
            }
            else if (v.IsMounted || role == CombatRole.Cavalry)
            {
                cavalry.Add(v);
            }
            else
            {
                frontLine.Add(v);
            }
        }

        // Place front line centered on rallyPoint.
        AssignLinePositions(frontLine, rallyPoint, right, facing, unitSpacing);

        // Place archers neatly behind the frontline (or at center if only archers).
        Vector3 archerOrigin = frontLine.Count > 0 ? rallyPoint - forward * archerRankBackOffset : rallyPoint;
        AssignLinePositions(archers, archerOrigin, right, facing, unitSpacing);

        // Place cavalry on the outer left/right flanks of the frontline.
        float halfFrontSpan = frontLine.Count > 0 ? (frontLine.Count - 1) * unitSpacing * 0.5f : 0f;
        for (int i = 0; i < cavalry.Count; i++)
        {
            float side = (i % 2 == 0) ? 1f : -1f;
            int wingTier = (i / 2) + 1;
            float lateral = side * (halfFrontSpan + cavalryFlankOffset * wingTier);
            Vector3 slot = rallyPoint + right * lateral + forward * 0.4f;
            slot.y = TerrainUtility.SampleHeight(slot);
            cavalry[i].CommandMusterMove(slot, facing);
        }

        // Plant the rally banner marker at the formation point.
        if (_activeRallyBanner != null)
        {
            if (_bannerRedMat != null)
            {
                _bannerRedMat.SetColor("_BaseColor", FactionUtility.GetFactionPrimaryColor(GameCommandDispatcher.LocalPlayerFactionId));
            }
            Vector3 bannerPos = rallyPoint;
            bannerPos.y = TerrainUtility.SampleHeight(bannerPos);
            _activeRallyBanner.transform.SetPositionAndRotation(bannerPos, facing);
            _activeRallyBanner.SetActive(true);
        }
    }

    private void ExecuteMusterAt(Vector3 rallyPoint)
    {
        List<RTSVillager> activeSquad = new List<RTSVillager>(_pendingRoster.Count);
        for (int i = 0; i < _pendingRoster.Count; i++)
        {
            if (_pendingRoster[i] != null && _pendingRoster[i].IsAlive)
            {
                activeSquad.Add(_pendingRoster[i]);
            }
        }

        CancelMusterTargeting();

        if (activeSquad.Count == 0)
        {
            return;
        }

        FormUpUnitsAt(activeSquad, rallyPoint);

        if (unitSelector != null)
        {
            unitSelector.SelectUnits(activeSquad);
        }

        InventoryHUD.ShowStatusMessage($"Forming up {activeSquad.Count} unit(s) at rally point!", 2.2f);
    }

    private void AssignLinePositions(List<RTSVillager> group, Vector3 lineCenter, Vector3 rightAxis, Quaternion facing, float spacing)
    {
        int count = group.Count;
        if (count == 0)
        {
            return;
        }

        float startOffset = -(count - 1) * spacing * 0.5f;
        for (int i = 0; i < count; i++)
        {
            Vector3 slot = lineCenter + rightAxis * (startOffset + i * spacing);
            slot.y = TerrainUtility.SampleHeight(slot);
            group[i].CommandMusterMove(slot, facing);
        }
    }

    private void UpdateRallyPreview(Vector2 screenPos)
    {
        if (_rallyPreviewMarker == null)
        {
            return;
        }

        if (TryGetRallyPoint(screenPos, out Vector3 point))
        {
            _rallyPreviewMarker.SetActive(true);
            _rallyPreviewMarker.transform.position = point;
        }
        else
        {
            _rallyPreviewMarker.SetActive(false);
        }
    }

    private bool TryGetRallyPoint(Vector2 screenPos, out Vector3 point)
    {
        ResolveReferences();
        if (targetCamera == null)
        {
            point = Vector3.zero;
            return false;
        }

        Ray ray = targetCamera.ScreenPointToRay(screenPos);
        RaycastHit[] hits = Physics.RaycastAll(ray, maxRayDistance);
        float bestDist = float.MaxValue;
        bool found = false;
        Vector3 bestPoint = Vector3.zero;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.isTrigger) continue;
            if (TerrainUtility.IsGroundCollider(col) || col.GetComponentInParent<BridgeStructure>() != null)
            {
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestPoint = hits[i].point;
                    found = true;
                }
            }
        }

        point = bestPoint;
        return found;
    }

    private void CreateMarkerVisuals()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        _bannerRedMat = new Material(lit);
        _bannerRedMat.SetColor("_BaseColor", new Color(0.76f, 0.14f, 0.14f, 1f));
        _bannerRedMat.SetFloat("_Smoothness", 0.15f);

        _ringGoldMat = new Material(lit);
        _ringGoldMat.SetColor("_BaseColor", new Color(0.95f, 0.78f, 0.24f, 0.75f));
        _ringGoldMat.SetColor("_EmissionColor", new Color(0.75f, 0.56f, 0.14f, 1f));
        _ringGoldMat.EnableKeyword("_EMISSION");

        // Cursor targeting ring preview.
        _rallyPreviewMarker = new GameObject("MusterRallyPreview");
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "Ring";
        ring.transform.SetParent(_rallyPreviewMarker.transform, false);
        ring.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        ring.transform.localScale = new Vector3(3.0f, 0.04f, 3.0f);
        Destroy(ring.GetComponent<Collider>());
        Renderer r1 = ring.GetComponent<Renderer>();
        r1.sharedMaterial = _ringGoldMat;
        r1.shadowCastingMode = ShadowCastingMode.Off;
        _rallyPreviewMarker.SetActive(false);

        // Planted medieval rally banner post.
        _activeRallyBanner = new GameObject("MusterRallyBanner");
        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.SetParent(_activeRallyBanner.transform, false);
        pole.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        pole.transform.localScale = new Vector3(0.10f, 1.35f, 0.10f);
        Destroy(pole.GetComponent<Collider>());
        pole.GetComponent<Renderer>().sharedMaterial = _ringGoldMat;

        GameObject flag = GameObject.CreatePrimitive(PrimitiveType.Cube);
        flag.name = "Flag";
        flag.transform.SetParent(_activeRallyBanner.transform, false);
        flag.transform.localPosition = new Vector3(0f, 2.25f, 0.45f);
        flag.transform.localScale = new Vector3(0.06f, 0.65f, 0.90f);
        Destroy(flag.GetComponent<Collider>());
        flag.GetComponent<Renderer>().sharedMaterial = _bannerRedMat;

        _activeRallyBanner.SetActive(false);
    }

    private void ResolveReferences()
    {
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (unitSelector == null)
        {
            unitSelector = FindAnyObjectByType<RTSUnitSelector>();
        }
    }
}
