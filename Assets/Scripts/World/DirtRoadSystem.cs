using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum RoadTier
{
    None = 0,
    Dirt = 1,
    Stone = 2
}

/// <summary>
/// Manages runtime Dirt Road & upgraded Stone (Cobblestone) Road painting (R hotkey / HUD button),
/// automatic worn dirt path stamping when buildings are placed, fast O(1) road-tier detection
/// (+15% speed on Dirt, +30% speed on Stone), procedural GPU-instanced cobblestone pavers,
/// and Save/Load persistence without permanently mutating TerrainData assets on disk.
/// </summary>
public class DirtRoadSystem : MonoBehaviour
{
    public const int DirtRoadLayerIndex = 3;
    public const float RoadSpeedBonus = 0.15f;
    public const float StoneRoadSpeedBonus = 0.30f;
    public const float RoadDetectionThreshold = 0.24f;

    public static DirtRoadSystem Instance { get; private set; }
    public static bool IsPaintingRoads => Instance != null && Instance._isPaintingMode;

    [Header("Brush Settings")]
    [Min(0.6f)] public float brushHalfWidth = 1.45f;
    [Range(0.2f, 1.0f)] public float brushStrength = 0.90f;
    [Min(0.5f)] public float minDragStepDistance = 1.1f;
    [Min(1f)] public float stoneRoadMetersPerStone = 3.2f;

    private bool _isPaintingMode;
    private RoadTier _activeBrushTier = RoadTier.Dirt;
    private bool _hasStartPoint;
    private Vector3 _roadStartPoint;
    private Vector3 _roadHoverPoint;
    private float _previewLengthMeters;
    private int _previewStoneCost;
    private bool _previewValid;
    private string _previewInvalidReason;
    private float _stoneCreditMeters;

    private Terrain _terrain;
    private TerrainData _terrainData;
    private float[,,] _originalAlphamaps;
    private float[,,] _workingAlphamaps;
    private byte[,] _stoneRoadGrid;
    private int _alphaW;
    private int _alphaH;
    private int _alphaLayers;
    private bool _cacheReady;
    private bool _terrainModified;

    private readonly List<RoadStrokeSaveData> _recordedStrokes = new List<RoadStrokeSaveData>(64);
    private readonly List<Vector3> _cachedRoadAnchors = new List<Vector3>(32);
    private readonly List<Vector3> _roadEndpoints = new List<Vector3>(64);
    private readonly List<Vector2> _placedStoneSegmentPositions = new List<Vector2>(256);
    private readonly List<GameObject> _anchorVisuals = new List<GameObject>(32);
    private GameObject _brushCursor;
    private GameObject _startPinMarker;
    private LineRenderer _previewLine;
    private Material _previewLineMat;
    private Transform _stoneVisualsRoot;
    private Transform _anchorVisualsRoot;
    private Inventory _stockpileInventory;
    private bool _isSnappedToAnchor;

    [Header("Custom Stone Road Visuals")]
    public Material customStoneRoadMaterial;
    public GameObject customStoneRoadSegmentPrefab;

    private static Material _cobbleStoneMat;
    private static Material _cobbleCurbMat;
    private static Material _anchorRingMat;

    private const float AnchorSnapRadius = 3.2f;
    private const float MinRoadSegmentLength = 1.0f;
    private const float MaxRoadSegmentLength = 85f;
    private const float StoneSegmentNominalLength = 1.85f;
    private const float StoneSegmentMinSpacing = 1.22f;

    public RoadTier ActiveBrushTier => _activeBrushTier;
    public bool HasPendingStartPoint => _hasStartPoint;
    public float PreviewLengthMeters => _previewLengthMeters;
    public int PreviewStoneCost => _previewStoneCost;
    public bool IsPreviewValid => _previewValid;

    public void SetBrushTier(RoadTier tier)
    {
        _activeBrushTier = tier == RoadTier.Stone ? RoadTier.Stone : RoadTier.Dirt;
    }

    public static float GetRoadSpeedMultiplier(RoadTier tier)
    {
        switch (tier)
        {
            case RoadTier.Stone: return 1f + StoneRoadSpeedBonus;
            case RoadTier.Dirt: return 1f + RoadSpeedBonus;
            default: return 1f;
        }
    }

    public static RoadTier GetRoadTierAt(Vector3 worldPos)
    {
        DirtRoadSystem sys = Instance;
        if (sys != null && sys.EnsureCache())
        {
            if (sys.IsCachedStoneRoad(worldPos))
            {
                return RoadTier.Stone;
            }
            return sys.SampleCachedRoadWeight(worldPos) >= RoadDetectionThreshold ? RoadTier.Dirt : RoadTier.None;
        }

        return TerrainUtility.SampleLayerWeight(worldPos, DirtRoadLayerIndex) >= RoadDetectionThreshold
            ? RoadTier.Dirt
            : RoadTier.None;
    }

    public static DirtRoadSystem EnsureInstance()
    {
        if (Instance != null) return Instance;
        DirtRoadSystem existing = FindAnyObjectByType<DirtRoadSystem>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            return gm.AddComponent<DirtRoadSystem>();
        }

        return new GameObject("DirtRoadSystem").AddComponent<DirtRoadSystem>();
    }

    /// <summary>
    /// Fast O(1) check whether a world XZ coordinate sits on a painted/stamped Dirt Road.
    /// </summary>
    public static bool IsOnDirtRoad(Vector3 worldPos)
    {
        DirtRoadSystem sys = Instance;
        if (sys != null && sys.EnsureCache())
        {
            return sys.SampleCachedRoadWeight(worldPos) >= RoadDetectionThreshold;
        }

        return TerrainUtility.SampleLayerWeight(worldPos, DirtRoadLayerIndex) >= RoadDetectionThreshold;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureCache();
    }

    private void OnDestroy()
    {
        RestoreOriginalAlphamaps();

        if (_brushCursor != null)
        {
            Destroy(_brushCursor);
            _brushCursor = null;
        }
        if (_startPinMarker != null)
        {
            Destroy(_startPinMarker);
            _startPinMarker = null;
        }
        if (_previewLine != null)
        {
            Destroy(_previewLine.gameObject);
            _previewLine = null;
        }
        if (_previewLineMat != null)
        {
            Destroy(_previewLineMat);
            _previewLineMat = null;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
        {
            if (!BuildingPlacer.IsAnyPlacing && !MusterManager.IsAwaitingMusterTarget)
            {
                ToggleRoadPaintMode();
            }
        }

        if (!_isPaintingMode)
        {
            HidePlacementVisuals();
            SetAnchorVisualsVisible(false);
            return;
        }

        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            if (_hasStartPoint)
            {
                CancelPendingStartPoint();
            }
            else
            {
                SetRoadPaintMode(false);
            }
            return;
        }

        if (keyboard != null)
        {
            if (keyboard.digit1Key.wasPressedThisFrame) SetBrushTier(RoadTier.Dirt);
            else if (keyboard.digit2Key.wasPressedThisFrame) SetBrushTier(RoadTier.Stone);
        }

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        if (mouse.rightButton.wasPressedThisFrame)
        {
            if (_hasStartPoint)
            {
                CancelPendingStartPoint();
            }
            else
            {
                SetRoadPaintMode(false);
            }
            return;
        }

        Vector2 mousePos = mouse.position.ReadValue();
        bool overHud = InventoryHUD.IsPointerOverHUD(mousePos) ||
                       BuildBarHUD.IsPointerOverHUD(mousePos) ||
                       TacticalMinimapHUD.IsPointerOverHUD(mousePos) ||
                       SettingsMenuHUD.IsPointerOverHUD(mousePos) ||
                       VillageToastHUD.IsPointerOverHUD(mousePos);

        if (!TryRaycastTerrain(mousePos, out Vector3 hitPoint))
        {
            if (_brushCursor != null) _brushCursor.SetActive(false);
            return;
        }

        _isSnappedToAnchor = TrySnapToRoadAnchorOrEndpoint(ref hitPoint);
        _roadHoverPoint = hitPoint;
        bool isStone = _activeBrushTier == RoadTier.Stone;

        if (!_hasStartPoint)
        {
            bool pointValid = !overHud && !TerrainUtility.IsUnderwater(hitPoint, 0.1f);
            bool canAffordAny = !isStone || _stoneCreditMeters > 0.1f || HasStoneForRoad();
            UpdateBrushCursor(hitPoint, pointValid && canAffordAny);
            if (_startPinMarker != null) _startPinMarker.SetActive(false);
            if (_previewLine != null) _previewLine.gameObject.SetActive(false);
            _previewLengthMeters = 0f;
            _previewStoneCost = 0;
            _previewValid = pointValid && canAffordAny;

            if (!overHud && mouse.leftButton.wasPressedThisFrame)
            {
                if (TerrainUtility.IsUnderwater(hitPoint, 0.1f))
                {
                    InventoryHUD.ShowStatusMessage("Cannot start a road underwater!", 2.0f);
                }
                else if (isStone && !canAffordAny)
                {
                    InventoryHUD.ShowStatusMessage("Need Stone (or Cut Stone) to pave Stone Path!", 2.2f);
                }
                else
                {
                    _roadStartPoint = hitPoint;
                    _hasStartPoint = true;
                    UpdateStartPinMarker(_roadStartPoint);
                }
            }
        }
        else
        {
            EvaluatePreviewPath(_roadStartPoint, hitPoint, isStone);
            UpdateBrushCursor(hitPoint, !overHud && _previewValid);
            UpdateStartPinMarker(_roadStartPoint);
            UpdatePreviewRibbon(_roadStartPoint, hitPoint, _previewValid, isStone);

            if (!overHud && mouse.leftButton.wasPressedThisFrame)
            {
                if (!_previewValid)
                {
                    if (!string.IsNullOrEmpty(_previewInvalidReason))
                    {
                        InventoryHUD.ShowStatusMessage(_previewInvalidReason, 2.2f);
                    }
                    return;
                }

                if (isStone && !TryConsumeStoneRoadCost(_previewLengthMeters, _previewStoneCost))
                {
                    InventoryHUD.ShowStatusMessage("Not enough Stone (or Cut Stone) for this Stone Path!", 2.2f);
                    return;
                }

                StampRoadSegment(_roadStartPoint, hitPoint, brushHalfWidth, recordStroke: true, refreshGrassNow: true, isStoneRoad: isStone);
                RegisterRoadEndpoint(_roadStartPoint);
                RegisterRoadEndpoint(hitPoint);

                bool chainNext = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
                if (chainNext)
                {
                    _roadStartPoint = hitPoint;
                    UpdateStartPinMarker(_roadStartPoint);
                }
                else
                {
                    CancelPendingStartPoint();
                }
            }
        }
    }

    public void ToggleRoadPaintMode()
    {
        SetRoadPaintMode(!_isPaintingMode);
    }

    public void SetRoadPaintMode(bool active)
    {
        if (active && BuildingPlacer.Instance != null && BuildingPlacer.Instance.IsPlacing)
        {
            BuildingPlacer.Instance.CancelPlacement();
        }
        if (active)
        {
            RefreshBuildingRoadAnchors();
            SetAnchorVisualsVisible(true);
        }
        else
        {
            SetAnchorVisualsVisible(false);
        }

        _isPaintingMode = active;
        CancelPendingStartPoint();

        if (!active)
        {
            HidePlacementVisuals();
        }
    }

    private void CancelPendingStartPoint()
    {
        _hasStartPoint = false;
        _previewLengthMeters = 0f;
        _previewStoneCost = 0;
        _previewValid = false;
        _previewInvalidReason = null;
        if (_startPinMarker != null) _startPinMarker.SetActive(false);
        if (_previewLine != null) _previewLine.gameObject.SetActive(false);
    }

    private void HidePlacementVisuals()
    {
        if (_brushCursor != null && _brushCursor.activeSelf) _brushCursor.SetActive(false);
        if (_startPinMarker != null && _startPinMarker.activeSelf) _startPinMarker.SetActive(false);
        if (_previewLine != null && _previewLine.gameObject.activeSelf) _previewLine.gameObject.SetActive(false);
    }

    /// <summary>
    /// Automatically stamps a worn dirt apron and gently curved footpath connecting a newly
    /// placed village building to the nearest existing landmark or Campfire hub.
    /// </summary>
    public void AutoStampRoadToBuilding(Vector3 buildingPos, Vector3 footprintSize)
    {
        if (!EnsureCache()) return;

        // 1. Stamp a compact worn dirt apron around the building's base.
        float apronRadius = Mathf.Clamp(Mathf.Max(footprintSize.x, footprintSize.z) * 0.42f, 1.4f, 2.8f);
        StampRoadSegment(buildingPos, buildingPos, apronRadius, recordStroke: true, refreshGrassNow: false);

        // 2. Find nearest village hub or non-defensive landmark within 36m to connect with a path.
        Vector3 anchor = FindNearestRoadAnchor(buildingPos, 36f, out bool found);
        if (found)
        {
            Vector3 delta = anchor - buildingPos;
            delta.y = 0f;
            float dist = delta.magnitude;
            if (dist > 2.2f)
            {
                Vector3 dir = delta / dist;
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                float bend = Mathf.Clamp(dist * 0.12f, 0.4f, 2.6f) * ((buildingPos.x + buildingPos.z) % 2f >= 0f ? 1f : -1f);
                Vector3 mid = Vector3.Lerp(buildingPos, anchor, 0.5f) + perp * bend;
                mid.y = TerrainUtility.SampleHeight(mid);

                StampRoadSegment(buildingPos, mid, 1.25f, recordStroke: true, refreshGrassNow: false);
                StampRoadSegment(mid, anchor, 1.25f, recordStroke: true, refreshGrassNow: false);
            }
        }

        RefreshSceneGrass();
    }

    public List<RoadStrokeSaveData> GetSavedStrokesCopy()
    {
        List<RoadStrokeSaveData> copy = new List<RoadStrokeSaveData>(_recordedStrokes.Count);
        for (int i = 0; i < _recordedStrokes.Count; i++)
        {
            RoadStrokeSaveData s = _recordedStrokes[i];
            if (s != null)
            {
                copy.Add(new RoadStrokeSaveData { start = s.start, end = s.end, width = s.width, isStoneRoad = s.isStoneRoad });
            }
        }
        return copy;
    }

    public void RestoreRoadStrokes(List<RoadStrokeSaveData> savedStrokes)
    {
        RestoreOriginalAlphamaps();
        ClearStoneRoadVisuals();
        _recordedStrokes.Clear();
        _roadEndpoints.Clear();
        _stoneCreditMeters = 0f;
        _cacheReady = false;

        if (!EnsureCache()) return;

        if (savedStrokes != null && savedStrokes.Count > 0)
        {
            for (int i = 0; i < savedStrokes.Count; i++)
            {
                RoadStrokeSaveData s = savedStrokes[i];
                if (s == null) continue;
                StampRoadSegment(s.start, s.end, Mathf.Clamp(s.width, 0.8f, 3.5f), recordStroke: true, refreshGrassNow: false, isStoneRoad: s.isStoneRoad);
                RegisterRoadEndpoint(s.start);
                RegisterRoadEndpoint(s.end);
            }
        }

        RefreshSceneGrass();
    }

    public void StampRoadSegment(Vector3 start, Vector3 end, float halfWidth, bool recordStroke, bool refreshGrassNow, bool isStoneRoad = false)
    {
        if (!EnsureCache() || _alphaLayers <= DirtRoadLayerIndex)
        {
            return;
        }

        Vector3 origin = _terrain.transform.position;
        Vector3 size = _terrainData.size;
        if (size.x <= 0.01f || size.z <= 0.01f) return;

        float margin = halfWidth + 1.1f;
        float minX = Mathf.Min(start.x, end.x) - margin;
        float maxX = Mathf.Max(start.x, end.x) + margin;
        float minZ = Mathf.Min(start.z, end.z) - margin;
        float maxZ = Mathf.Max(start.z, end.z) + margin;

        int ax0 = Mathf.Clamp(Mathf.FloorToInt(((minX - origin.x) / size.x) * (_alphaW - 1)), 0, _alphaW - 1);
        int ax1 = Mathf.Clamp(Mathf.CeilToInt(((maxX - origin.x) / size.x) * (_alphaW - 1)), 0, _alphaW - 1);
        int az0 = Mathf.Clamp(Mathf.FloorToInt(((minZ - origin.z) / size.z) * (_alphaH - 1)), 0, _alphaH - 1);
        int az1 = Mathf.Clamp(Mathf.CeilToInt(((maxZ - origin.z) / size.z) * (_alphaH - 1)), 0, _alphaH - 1);

        int patchW = ax1 - ax0 + 1;
        int patchH = az1 - az0 + 1;
        if (patchW <= 0 || patchH <= 0) return;

        float[,,] patch = new float[patchH, patchW, _alphaLayers];
        Vector2 a = new Vector2(start.x, start.z);
        Vector2 b = new Vector2(end.x, end.z);
        Vector2 ab = b - a;
        float abLenSq = ab.sqrMagnitude;
        float outerRadius = halfWidth + 0.9f;
        bool anyChanged = false;

        for (int pz = 0; pz < patchH; pz++)
        {
            int az = az0 + pz;
            float wz = origin.z + ((float)az / (_alphaH - 1)) * size.z;

            for (int px = 0; px < patchW; px++)
            {
                int ax = ax0 + px;
                float wx = origin.x + ((float)ax / (_alphaW - 1)) * size.x;

                for (int l = 0; l < _alphaLayers; l++)
                {
                    patch[pz, px, l] = _workingAlphamaps[az, ax, l];
                }

                Vector2 p = new Vector2(wx, wz);
                float proj = abLenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLenSq) : 0f;
                Vector2 closest = a + ab * proj;
                float dist = Vector2.Distance(p, closest);

                if (dist > outerRadius) continue;

                // Never paint dirt road underwater across the river bed.
                if (TerrainUtility.IsUnderwater(new Vector3(wx, 0f, wz), 0.12f)) continue;

                float falloff = dist <= halfWidth
                    ? 1f
                    : Mathf.SmoothStep(1f, 0f, (dist - halfWidth) / Mathf.Max(0.05f, outerRadius - halfWidth));
                float targetRoad = Mathf.Clamp01(falloff * brushStrength);

                if (isStoneRoad && dist <= halfWidth + 0.15f && _stoneRoadGrid != null)
                {
                    if (_stoneRoadGrid[az, ax] == 0)
                    {
                        _stoneRoadGrid[az, ax] = 1;
                        anyChanged = true;
                    }
                }

                float currentRoad = patch[pz, px, DirtRoadLayerIndex];
                if (targetRoad <= currentRoad + 0.005f) continue;

                float otherSum = 0f;
                for (int l = 0; l < _alphaLayers; l++)
                {
                    if (l != DirtRoadLayerIndex) otherSum += patch[pz, px, l];
                }

                float remaining = Mathf.Max(0f, 1f - targetRoad);
                for (int l = 0; l < _alphaLayers; l++)
                {
                    if (l == DirtRoadLayerIndex)
                    {
                        patch[pz, px, l] = targetRoad;
                    }
                    else if (otherSum > 0.0001f)
                    {
                        patch[pz, px, l] = (patch[pz, px, l] / otherSum) * remaining;
                    }
                    else
                    {
                        patch[pz, px, l] = (l == 0) ? remaining : 0f;
                    }

                    _workingAlphamaps[az, ax, l] = patch[pz, px, l];
                }

                anyChanged = true;
            }
        }

        if (anyChanged || isStoneRoad)
        {
            if (anyChanged)
            {
                _terrainData.SetAlphamaps(ax0, az0, patch);
                _terrainModified = true;
            }

            if (isStoneRoad)
            {
                SpawnStonePaverVisuals(start, end, halfWidth);
            }

            if (recordStroke)
            {
                _recordedStrokes.Add(new RoadStrokeSaveData
                {
                    start = start,
                    end = end,
                    width = halfWidth,
                    isStoneRoad = isStoneRoad
                });
            }

            if (refreshGrassNow)
            {
                RefreshSceneGrass();
            }
        }
    }

    private Vector3 FindNearestRoadAnchor(Vector3 fromPos, float maxDistance, out bool found)
    {
        found = false;
        Vector3 bestPos = Vector3.zero;
        float bestDistSq = maxDistance * maxDistance;

        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || !lm.isActiveAndEnabled) continue;
            if (lm.GetComponent<DefensiveStructure>() != null || lm.GetComponent<BridgeStructure>() != null) continue;

            float dSq = HorizontalDistSq(fromPos, lm.transform.position);
            if (dSq < 4.5f) continue; // Skip self!
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPos = lm.transform.position;
                found = true;
            }
        }

        if (!found)
        {
            GameObject cf = GameObject.Find("Campfire");
            if (cf != null && HorizontalDistSq(fromPos, cf.transform.position) <= bestDistSq)
            {
                bestPos = cf.transform.position;
                found = true;
            }
        }

        return bestPos;
    }

    private bool EnsureCache()
    {
        if (_cacheReady && _terrain != null && _terrainData != null)
        {
            return true;
        }

        _terrain = Terrain.activeTerrain;
        if (_terrain == null || _terrain.terrainData == null)
        {
            return false;
        }

        _terrainData = _terrain.terrainData;
        _alphaW = _terrainData.alphamapWidth;
        _alphaH = _terrainData.alphamapHeight;
        _alphaLayers = _terrainData.alphamapLayers;
        if (_alphaW <= 0 || _alphaH <= 0 || _alphaLayers <= DirtRoadLayerIndex)
        {
            return false;
        }

        _originalAlphamaps = _terrainData.GetAlphamaps(0, 0, _alphaW, _alphaH);
        _workingAlphamaps = (float[,,])_originalAlphamaps.Clone();
        _stoneRoadGrid = new byte[_alphaH, _alphaW];
        _cacheReady = true;
        return true;
    }

    private bool IsCachedStoneRoad(Vector3 worldPos)
    {
        if (_stoneRoadGrid == null || _terrain == null || _terrainData == null) return false;
        Vector3 local = worldPos - _terrain.transform.position;
        Vector3 size = _terrainData.size;
        if (size.x <= 0.001f || size.z <= 0.001f) return false;

        int ax = Mathf.Clamp(Mathf.RoundToInt((local.x / size.x) * (_alphaW - 1)), 0, _alphaW - 1);
        int az = Mathf.Clamp(Mathf.RoundToInt((local.z / size.z) * (_alphaH - 1)), 0, _alphaH - 1);
        return _stoneRoadGrid[az, ax] > 0;
    }

    private int GetAvailableStoneForRoad()
    {
        ResolveStockpile();
        return VillageStockpile.GetTotal(ResourceType.Stone, _stockpileInventory) +
               VillageStockpile.GetTotal(ResourceType.CutStone, _stockpileInventory);
    }

    private bool HasStoneForRoad()
    {
        return GetAvailableStoneForRoad() > 0;
    }

    private int CalculateStoneCostForLength(float meters)
    {
        float uncovered = Mathf.Max(0f, meters - _stoneCreditMeters);
        if (uncovered <= 0.05f) return 0;
        return Mathf.CeilToInt(uncovered / Mathf.Max(1.0f, stoneRoadMetersPerStone));
    }

    private bool TryConsumeStoneRoadCost(float meters, int requiredStone)
    {
        if (requiredStone <= 0)
        {
            _stoneCreditMeters = Mathf.Max(0f, _stoneCreditMeters - meters);
            return true;
        }

        if (GetAvailableStoneForRoad() < requiredStone)
        {
            return false;
        }

        ResolveStockpile();
        int remaining = requiredStone;
        if (remaining > 0)
        {
            remaining -= VillageStockpile.Remove(ResourceType.Stone, remaining, _stockpileInventory);
        }
        if (remaining > 0)
        {
            remaining -= VillageStockpile.Remove(ResourceType.CutStone, remaining, _stockpileInventory);
        }

        int paid = requiredStone - remaining;
        if (paid <= 0) return false;

        _stoneCreditMeters += paid * Mathf.Max(1.0f, stoneRoadMetersPerStone);
        _stoneCreditMeters = Mathf.Max(0f, _stoneCreditMeters - meters);
        return remaining <= 0;
    }

    private void EvaluatePreviewPath(Vector3 start, Vector3 end, bool isStone)
    {
        Vector3 flatDelta = end - start;
        flatDelta.y = 0f;
        float dist = flatDelta.magnitude;
        _previewLengthMeters = dist;
        _previewStoneCost = isStone ? CalculateStoneCostForLength(dist) : 0;
        _previewInvalidReason = null;

        if (dist < MinRoadSegmentLength)
        {
            _previewValid = false;
            _previewInvalidReason = "Click farther from start point to lay a road.";
            return;
        }

        if (dist > MaxRoadSegmentLength)
        {
            _previewValid = false;
            _previewInvalidReason = $"Road segment too long (max {MaxRoadSegmentLength:0}m).";
            return;
        }

        int samples = Mathf.Max(2, Mathf.CeilToInt(dist / 1.5f));
        for (int i = 0; i <= samples; i++)
        {
            Vector3 p = Vector3.Lerp(start, end, (float)i / samples);
            if (TerrainUtility.IsUnderwater(p, 0.12f))
            {
                _previewValid = false;
                _previewInvalidReason = "Cannot build road across water! Use a Bridge instead.";
                return;
            }
        }

        if (isStone && _previewStoneCost > GetAvailableStoneForRoad())
        {
            _previewValid = false;
            _previewInvalidReason = $"Need {_previewStoneCost} Stone (or Cut Stone) for this Stone Path!";
            return;
        }

        _previewValid = true;
    }

    private void ResolveStockpile()
    {
        if (_stockpileInventory != null) return;
        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null) _stockpileInventory = wp.GetComponent<Inventory>();
    }

    private void SpawnStonePaverVisuals(Vector3 start, Vector3 end, float halfWidth)
    {
        EnsureStonePaverMaterials();
        if (_stoneVisualsRoot == null)
        {
            GameObject container = new GameObject("StoneRoadVisuals");
            Transform env = GameObject.Find("[Environment]")?.transform;
            if (env != null) container.transform.SetParent(env, false);
            _stoneVisualsRoot = container.transform;
        }

        Vector3 delta = end - start;
        delta.y = 0f;
        float dist = delta.magnitude;
        Vector3 fwd = dist > 0.05f ? delta / dist : Vector3.forward;
        Vector3 right = new Vector3(-fwd.z, 0f, fwd.x);
        if (customStoneRoadSegmentPrefab == null)
        {
            customStoneRoadSegmentPrefab = Resources.Load<GameObject>("AncientStonePathSegment");
        }
        bool use3DSegment = customStoneRoadSegmentPrefab != null;
        float targetStep = use3DSegment ? 1.78f : 1.05f;
        int steps = Mathf.Max(1, Mathf.RoundToInt(dist / targetStep));
        float actualStep = dist / steps;
        float minSpacingSq = StoneSegmentMinSpacing * StoneSegmentMinSpacing;

        for (int i = 0; i < steps; i++)
        {
            float t = (i + 0.5f) / steps;
            Vector3 p = Vector3.Lerp(start, end, t);
            if (TerrainUtility.IsUnderwater(p, 0.14f)) continue;

            // Prevent overlapping/stacked 3D stone meshes at junctions or retraced roads.
            Vector2 p2 = new Vector2(p.x, p.z);
            if (IsTooCloseToExistingStoneSegment(p2, minSpacingSq)) continue;

            p.y = TerrainUtility.SampleHeight(p);
            Vector3 n = TerrainUtility.SampleNormal(p);
            Quaternion align = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.LookRotation(fwd, Vector3.up);

            if (use3DSegment)
            {
                GameObject seg = Instantiate(customStoneRoadSegmentPrefab, p + n * 0.02f, align, _stoneVisualsRoot);
                seg.name = "AncientStonePathSeg";
                float widthMult = Mathf.Clamp(halfWidth / 1.45f, 0.75f, 1.6f);
                float lengthMult = Mathf.Clamp(actualStep / StoneSegmentNominalLength, 0.72f, 1.12f);
                seg.transform.localScale = new Vector3(
                    seg.transform.localScale.x * widthMult,
                    seg.transform.localScale.y,
                    seg.transform.localScale.z * lengthMult);
                _placedStoneSegmentPositions.Add(p2);
            }
            else
            {
                // Fallback dressed flagstone slab + subtle side curb stones (zero colliders, GPU instanced).
                CreatePaverSlab(p + n * 0.03f, align, new Vector3(halfWidth * 1.55f, 0.07f, 0.88f), _cobbleStoneMat);
                CreatePaverSlab(p + right * (halfWidth * 0.86f) + n * 0.045f, align, new Vector3(0.24f, 0.09f, 0.92f), _cobbleCurbMat);
                CreatePaverSlab(p - right * (halfWidth * 0.86f) + n * 0.045f, align, new Vector3(0.24f, 0.09f, 0.92f), _cobbleCurbMat);
                _placedStoneSegmentPositions.Add(p2);
            }
        }
    }

    private bool IsTooCloseToExistingStoneSegment(Vector2 pos, float minSpacingSq)
    {
        for (int i = 0; i < _placedStoneSegmentPositions.Count; i++)
        {
            if ((_placedStoneSegmentPositions[i] - pos).sqrMagnitude < minSpacingSq)
            {
                return true;
            }
        }
        return false;
    }

    private void CreatePaverSlab(Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        slab.name = "StonePaver";
        slab.transform.SetParent(_stoneVisualsRoot, false);
        slab.transform.SetPositionAndRotation(pos, rot);
        slab.transform.localScale = scale;

        Collider c = slab.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = slab.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    private void ClearStoneRoadVisuals()
    {
        _placedStoneSegmentPositions.Clear();
        if (_stoneVisualsRoot != null)
        {
            Destroy(_stoneVisualsRoot.gameObject);
            _stoneVisualsRoot = null;
        }
    }

    private static void EnsureStonePaverMaterials()
    {
        if (Instance != null && Instance.customStoneRoadMaterial != null)
        {
            _cobbleStoneMat = Instance.customStoneRoadMaterial;
        }
#if UNITY_EDITOR
        if (_cobbleStoneMat == null || _cobbleStoneMat.mainTexture == null)
        {
            Material loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_StoneRoad_AncientPath.mat");
            if (loaded != null) _cobbleStoneMat = loaded;
        }
#endif
        if (_cobbleStoneMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _cobbleStoneMat = new Material(s);
            _cobbleStoneMat.SetColor("_BaseColor", new Color(0.62f, 0.63f, 0.64f));
            _cobbleStoneMat.SetFloat("_Smoothness", 0.18f);
            _cobbleStoneMat.enableInstancing = true;
        }

        if (_cobbleCurbMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _cobbleCurbMat = new Material(s);
            _cobbleCurbMat.SetColor("_BaseColor", new Color(0.48f, 0.49f, 0.50f));
            _cobbleCurbMat.SetFloat("_Smoothness", 0.14f);
            _cobbleCurbMat.enableInstancing = true;
        }
    }

    private float SampleCachedRoadWeight(Vector3 worldPos)
    {
        Vector3 local = worldPos - _terrain.transform.position;
        Vector3 size = _terrainData.size;
        if (size.x <= 0.001f || size.z <= 0.001f) return 0f;

        int ax = Mathf.Clamp(Mathf.RoundToInt((local.x / size.x) * (_alphaW - 1)), 0, _alphaW - 1);
        int az = Mathf.Clamp(Mathf.RoundToInt((local.z / size.z) * (_alphaH - 1)), 0, _alphaH - 1);
        return _workingAlphamaps[az, ax, DirtRoadLayerIndex];
    }

    private void RestoreOriginalAlphamaps()
    {
        if (_terrainModified && _terrainData != null && _originalAlphamaps != null)
        {
            _terrainData.SetAlphamaps(0, 0, _originalAlphamaps);
            _terrainModified = false;
        }
    }

    private void RefreshSceneGrass()
    {
        GrassSpawner[] spawners = FindObjectsByType<GrassSpawner>();
        for (int i = 0; i < spawners.Length; i++)
        {
            if (spawners[i] != null)
            {
                spawners[i].RefreshAfterRoadChange();
            }
        }
    }

    private void UpdateBrushCursor(Vector3 hitPoint, bool valid)
    {
        if (_brushCursor == null)
        {
            _brushCursor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _brushCursor.name = "__RoadBrushCursor";
            Collider c = _brushCursor.GetComponent<Collider>();
            if (c != null) Destroy(c);

            Renderer r = _brushCursor.GetComponent<Renderer>();
            if (r != null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                Material mat = new Material(s);
                mat.SetColor("_BaseColor", new Color(0.86f, 0.68f, 0.34f, 0.55f));
                mat.SetColor("_Color", new Color(0.86f, 0.68f, 0.34f, 0.55f));
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        _brushCursor.SetActive(true);
        _brushCursor.transform.position = new Vector3(hitPoint.x, hitPoint.y + 0.08f, hitPoint.z);
        float d = brushHalfWidth * 2f;
        _brushCursor.transform.localScale = new Vector3(d, 0.04f, d);

        Renderer rend = _brushCursor.GetComponent<Renderer>();
        if (rend != null && rend.sharedMaterial != null)
        {
            Color validCol = _isSnappedToAnchor
                ? new Color(1.00f, 0.88f, 0.24f, 0.80f)
                : (_activeBrushTier == RoadTier.Stone
                    ? new Color(0.72f, 0.80f, 0.90f, 0.60f)
                    : new Color(0.86f, 0.68f, 0.34f, 0.55f));
            Color col = valid ? validCol : new Color(0.88f, 0.25f, 0.22f, 0.55f);
            rend.sharedMaterial.SetColor("_BaseColor", col);
            rend.sharedMaterial.SetColor("_Color", col);
        }
    }

    private void UpdateStartPinMarker(Vector3 pos)
    {
        if (_startPinMarker == null)
        {
            _startPinMarker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _startPinMarker.name = "__RoadStartPin";
            Collider c = _startPinMarker.GetComponent<Collider>();
            if (c != null) Destroy(c);

            Renderer r = _startPinMarker.GetComponent<Renderer>();
            if (r != null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                Material mat = new Material(s);
                mat.SetColor("_BaseColor", new Color(0.98f, 0.86f, 0.25f, 0.90f));
                mat.SetColor("_Color", new Color(0.98f, 0.86f, 0.25f, 0.90f));
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        _startPinMarker.SetActive(true);
        _startPinMarker.transform.position = new Vector3(pos.x, pos.y + 0.14f, pos.z);
        float d = brushHalfWidth * 1.45f;
        _startPinMarker.transform.localScale = new Vector3(d, 0.08f, d);
    }

    private void UpdatePreviewRibbon(Vector3 start, Vector3 end, bool valid, bool isStone)
    {
        if (_previewLine == null)
        {
            GameObject go = new GameObject("__RoadPreviewRibbon");
            _previewLine = go.AddComponent<LineRenderer>();
            _previewLine.useWorldSpace = true;
            _previewLine.alignment = LineAlignment.TransformZ;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _previewLine.numCapVertices = 4;
            _previewLine.numCornerVertices = 4;
            _previewLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _previewLine.receiveShadows = false;

            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _previewLineMat = new Material(s);
            if (_previewLineMat.HasProperty("_Surface"))
            {
                _previewLineMat.SetFloat("_Surface", 1f);
                _previewLineMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _previewLineMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _previewLineMat.SetInt("_ZWrite", 0);
                _previewLineMat.renderQueue = 3000;
            }
            _previewLine.sharedMaterial = _previewLineMat;
        }

        _previewLine.gameObject.SetActive(true);
        float width = brushHalfWidth * 1.85f;
        _previewLine.startWidth = width;
        _previewLine.endWidth = width;

        Color col = !valid
            ? new Color(0.90f, 0.24f, 0.20f, 0.72f)
            : (isStone
                ? new Color(0.45f, 0.72f, 0.96f, 0.68f)
                : new Color(0.94f, 0.78f, 0.36f, 0.62f));

        _previewLine.startColor = col;
        _previewLine.endColor = col;
        if (_previewLineMat != null)
        {
            _previewLineMat.SetColor("_BaseColor", col);
            _previewLineMat.SetColor("_Color", col);
        }

        float dist = Vector2.Distance(new Vector2(start.x, start.z), new Vector2(end.x, end.z));
        int segments = Mathf.Clamp(Mathf.CeilToInt(dist / 1.5f), 2, 64);
        _previewLine.positionCount = segments + 1;

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            Vector3 p = Vector3.Lerp(start, end, t);
            p.y = TerrainUtility.SampleHeight(p) + 0.16f;
            _previewLine.SetPosition(i, p);
        }
    }

    private void RegisterRoadEndpoint(Vector3 point)
    {
        for (int i = 0; i < _roadEndpoints.Count; i++)
        {
            if (HorizontalDistSq(_roadEndpoints[i], point) < 2.25f) return;
        }
        point.y = TerrainUtility.SampleHeight(point);
        _roadEndpoints.Add(point);
    }

    private bool TrySnapToRoadAnchorOrEndpoint(ref Vector3 hitPoint)
    {
        float bestSq = AnchorSnapRadius * AnchorSnapRadius;
        Vector3 bestPos = hitPoint;
        bool found = false;

        for (int i = 0; i < _cachedRoadAnchors.Count; i++)
        {
            float dSq = HorizontalDistSq(hitPoint, _cachedRoadAnchors[i]);
            if (dSq < bestSq)
            {
                bestSq = dSq;
                bestPos = _cachedRoadAnchors[i];
                found = true;
            }
        }

        for (int i = 0; i < _roadEndpoints.Count; i++)
        {
            float dSq = HorizontalDistSq(hitPoint, _roadEndpoints[i]);
            if (dSq < bestSq)
            {
                bestSq = dSq;
                bestPos = _roadEndpoints[i];
                found = true;
            }
        }

        if (found)
        {
            hitPoint = bestPos;
            return true;
        }
        return false;
    }

    private static bool TryRaycastTerrain(Vector2 screenPos, out Vector3 hitPoint)
    {
        hitPoint = Vector3.zero;
        Camera cam = Camera.main;
        if (cam == null) return false;

        Ray ray = cam.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, 300f))
        {
            if (TerrainUtility.IsGroundCollider(hit.collider))
            {
                hitPoint = hit.point;
                return true;
            }
        }

        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
        if (groundPlane.Raycast(ray, out float enter))
        {
            Vector3 p = ray.GetPoint(enter);
            p.y = TerrainUtility.SampleHeight(p);
            hitPoint = p;
            return true;
        }

        return false;
    }

    private void RefreshBuildingRoadAnchors()
    {
        _cachedRoadAnchors.Clear();
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || !lm.gameObject.activeInHierarchy) continue;
            if (lm.GetComponent<DefensiveStructure>() != null || lm.GetComponent<BridgeStructure>() != null) continue;

            Vector3 anchorPos = ResolveRoadAnchorPosition(lm.transform);
            anchorPos.y = TerrainUtility.SampleHeight(anchorPos);
            _cachedRoadAnchors.Add(anchorPos);
        }

        SyncAnchorVisualMarkers();
    }

    private static Vector3 ResolveRoadAnchorPosition(Transform building)
    {
        Transform explicitAnchor = building.Find("RoadAnchor");
        if (explicitAnchor != null)
        {
            return explicitAnchor.position;
        }

        float forwardOffset = 2.6f;
        Collider col = building.GetComponentInChildren<Collider>();
        if (col != null)
        {
            forwardOffset = Mathf.Clamp(Mathf.Max(col.bounds.extents.x, col.bounds.extents.z) + 1.0f, 1.8f, 4.5f);
        }
        return building.position + building.forward * forwardOffset;
    }

    private bool TrySnapToBuildingRoadAnchor(ref Vector3 hitPoint)
    {
        float bestSq = AnchorSnapRadius * AnchorSnapRadius;
        int bestIdx = -1;
        for (int i = 0; i < _cachedRoadAnchors.Count; i++)
        {
            float dSq = HorizontalDistSq(hitPoint, _cachedRoadAnchors[i]);
            if (dSq < bestSq)
            {
                bestSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
        {
            hitPoint = _cachedRoadAnchors[bestIdx];
            return true;
        }
        return false;
    }

    private void SyncAnchorVisualMarkers()
    {
        if (_anchorVisualsRoot == null)
        {
            GameObject root = new GameObject("__RoadAnchorMarkers");
            _anchorVisualsRoot = root.transform;
        }

        if (_anchorRingMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (s != null)
            {
                _anchorRingMat = new Material(s) { enableInstancing = true };
                _anchorRingMat.SetColor("_BaseColor", new Color(0.98f, 0.82f, 0.24f, 0.90f));
                _anchorRingMat.SetColor("_Color", new Color(0.98f, 0.82f, 0.24f, 0.90f));
            }
        }

        while (_anchorVisuals.Count < _cachedRoadAnchors.Count)
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "RoadAnchorPin";
            ring.transform.SetParent(_anchorVisualsRoot, false);
            ring.transform.localScale = new Vector3(1.1f, 0.05f, 1.1f);
            Collider c = ring.GetComponent<Collider>();
            if (c != null) Destroy(c);
            Renderer r = ring.GetComponent<Renderer>();
            if (r != null && _anchorRingMat != null)
            {
                r.sharedMaterial = _anchorRingMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _anchorVisuals.Add(ring);
        }

        for (int i = 0; i < _anchorVisuals.Count; i++)
        {
            bool active = i < _cachedRoadAnchors.Count;
            _anchorVisuals[i].SetActive(active);
            if (active)
            {
                Vector3 p = _cachedRoadAnchors[i];
                _anchorVisuals[i].transform.position = new Vector3(p.x, p.y + 0.12f, p.z);
            }
        }
    }

    private void SetAnchorVisualsVisible(bool visible)
    {
        if (_anchorVisualsRoot != null && _anchorVisualsRoot.gameObject.activeSelf != visible)
        {
            _anchorVisualsRoot.gameObject.SetActive(visible);
        }
    }

    private static float HorizontalDistSq(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return dx * dx + dz * dz;
    }
}
