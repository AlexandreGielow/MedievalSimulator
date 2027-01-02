using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Compact bottom-right Tactical Mini-Map (toggleable with 'N' or header click).
/// Bakes terrain elevation, river, and dirt roads into a lightweight 128x128 Texture2D
/// at startup, overlays village buildings, distant Gold/Iron/Stone veins, villagers/militia,
/// pulsing enemy raiders & battering rams, and the current camera position.
/// Click or drag on the map to pan the RTS camera directly to that location.
/// </summary>
public class TacticalMinimapHUD : MonoBehaviour
{
    public static TacticalMinimapHUD Instance { get; private set; }

    [Header("Layout")]
    public float mapSize = 184f;
    public float marginRight = 16f;
    public float marginBottom = 16f;
    public bool isExpanded = true;
    public bool isLargeMap = false;

    [Header("World Bounds (Auto-synced from Terrain)")]
    public Vector2 worldMinXZ = new Vector2(-64f, -64f);
    public Vector2 worldMaxXZ = new Vector2(64f, 64f);

    private const int MapResolution = 256;

    private Texture2D _terrainMapTex;
    private Texture2D _frameBgTex;
    private Texture2D _dotTex;
    private GUIStyle _frameStyle;
    private GUIStyle _headerStyle;
    private GUIStyle _legendStyle;

    private Rect _activePanelRect;
    private Rect _activeMapRect;
    private bool _hasActiveRect;
    private bool _isDraggingMap;

    private struct MapMarker
    {
        public Vector3 worldPos;
        public Color color;
        public float size;
    }

    private readonly List<MapMarker> _resourceMarkers = new List<MapMarker>(32);
    private readonly List<MapMarker> _buildingMarkers = new List<MapMarker>(48);
    private readonly List<MapMarker> _villagerMarkers = new List<MapMarker>(32);
    private float _nextMarkerRefreshTime;

    public static TacticalMinimapHUD EnsureInstance()
    {
        if (Instance != null) return Instance;
        TacticalMinimapHUD existing = FindAnyObjectByType<TacticalMinimapHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            return gm.AddComponent<TacticalMinimapHUD>();
        }

        return new GameObject("TacticalMinimapHUD").AddComponent<TacticalMinimapHUD>();
    }

    public static bool IsPointerOverHUD(Vector2 screenPosition)
    {
        if (Instance == null || !Instance._hasActiveRect) return false;
        Vector2 guiPos = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        return Instance._activePanelRect.Contains(guiPos);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        SyncBoundsFromTerrain();
        BakeTerrainTexture();
        RefreshCachedMarkers();
    }

    private void OnDestroy()
    {
        if (_terrainMapTex != null) Destroy(_terrainMapTex);
        if (_frameBgTex != null) Destroy(_frameBgTex);
        if (_dotTex != null) Destroy(_dotTex);

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.nKey.wasPressedThisFrame)
            {
                bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                if (shift)
                {
                    isLargeMap = !isLargeMap;
                    if (isLargeMap) isExpanded = true;
                }
                else if (isLargeMap)
                {
                    isLargeMap = false;
                }
                else
                {
                    isExpanded = !isExpanded;
                }
            }
            else if (isLargeMap && keyboard.escapeKey.wasPressedThisFrame)
            {
                isLargeMap = false;
            }
        }

        if ((isExpanded || isLargeMap) && Time.unscaledTime >= _nextMarkerRefreshTime)
        {
            _nextMarkerRefreshTime = Time.unscaledTime + 0.45f;
            RefreshCachedMarkers();
        }
    }

    public void RebakeTerrainTexture()
    {
        SyncBoundsFromTerrain();
        BakeTerrainTexture();
    }

    private void OnGUI()
    {
        EnsureStyles();

        const float pad = 6f;
        const float headerH = 22f;
        const float legendH = 18f;

        if (!isExpanded && !isLargeMap)
        {
            float collapsedW = 148f;
            float collapsedH = 28f;
            _activePanelRect = new Rect(
                Screen.width - collapsedW - marginRight,
                Screen.height - collapsedH - marginBottom,
                collapsedW,
                collapsedH);
            _hasActiveRect = true;

            if (GUI.Button(_activePanelRect, "Valley Map [N]", _headerStyle))
            {
                isExpanded = true;
            }
            return;
        }

        float currentMapSize = isLargeMap
            ? Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.72f, 340f, 640f)
            : mapSize;

        float panelW = currentMapSize + pad * 2f;
        float panelH = headerH + currentMapSize + legendH + pad * 3f;

        if (isLargeMap)
        {
            _activePanelRect = new Rect(
                (Screen.width - panelW) * 0.5f,
                (Screen.height - panelH) * 0.5f,
                panelW,
                panelH);
        }
        else
        {
            _activePanelRect = new Rect(
                Screen.width - panelW - marginRight,
                Screen.height - panelH - marginBottom,
                panelW,
                panelH);
        }
        _hasActiveRect = true;

        GUI.Box(_activePanelRect, GUIContent.none, _frameStyle);

        // Header bar: main title collapses (or closes large map), right-side [+] / [-] button toggles Big Map [M].
        float toggleBtnW = isLargeMap ? 88f : 32f;
        Rect headerRect = new Rect(_activePanelRect.x + pad, _activePanelRect.y + pad, currentMapSize - toggleBtnW - 4f, headerH);
        string headerLabel = isLargeMap ? "Valley Map - Tactical View (Click to Pan)" : "Valley Map [N]";
        if (GUI.Button(headerRect, headerLabel, _headerStyle))
        {
            if (isLargeMap) isLargeMap = false;
            else isExpanded = false;
            return;
        }

        Rect sizeBtnRect = new Rect(headerRect.xMax + 4f, headerRect.y, toggleBtnW, headerH);
        string sizeBtnLabel = isLargeMap ? "Shrink" : "[+]";
        if (GUI.Button(sizeBtnRect, sizeBtnLabel, _headerStyle))
        {
            isLargeMap = !isLargeMap;
            return;
        }

        _activeMapRect = new Rect(_activePanelRect.x + pad, headerRect.yMax + 4f, currentMapSize, currentMapSize);
        float camYaw = GetCameraYawDegrees();

        // Keep the minimap locked cleanly North-Up inside its frame (no IMGUI rotation spill outside borders).
        if (_terrainMapTex != null)
        {
            GUI.DrawTexture(_activeMapRect, _terrainMapTex, ScaleMode.StretchToFill);
        }

        // Draw markers, rotating camera facing indicator, and fixed North badge cleanly inside the frame.
        DrawMarkerList(_resourceMarkers, 0f);
        DrawMarkerList(_buildingMarkers, 0f);

        // Overlay Fog of War onto the minimap so unexplored regions stay black and explored areas are dimmed.
        Texture2D fogTex = FogOfWarManager.FogTexture;
        if (fogTex != null)
        {
            GUI.DrawTexture(_activeMapRect, fogTex, ScaleMode.StretchToFill);
        }

        DrawMarkerList(_villagerMarkers, 0f);
        DrawLiveRaiderMarkers(0f);
        DrawCameraIndicator(camYaw);
        DrawNorthIndicator(0f);

        // Compact bottom legend using crisp texture color swatches (no font-dependent Unicode glyphs).
        Rect legendRect = new Rect(_activePanelRect.x + pad, _activeMapRect.yMax + 2f, currentMapSize, legendH);
        DrawLegendRow(legendRect);

        // Handle click & drag camera panning on the North-Up minimap.
        HandleMapMouseInput(0f);
    }

    private float GetCameraYawDegrees()
    {
        RTSCameraController camCtrl = FindAnyObjectByType<RTSCameraController>();
        if (camCtrl != null) return camCtrl.transform.eulerAngles.y;
        return Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f;
    }

    private void HandleMapMouseInput(float camYaw)
    {
        Event evt = Event.current;
        if (evt == null) return;

        if (evt.type == EventType.MouseDown && evt.button == 0 && _activeMapRect.Contains(evt.mousePosition))
        {
            _isDraggingMap = true;
            PanCameraToGuiPoint(evt.mousePosition, camYaw);
            evt.Use();
        }
        else if (_isDraggingMap && evt.type == EventType.MouseDrag && evt.button == 0)
        {
            PanCameraToGuiPoint(evt.mousePosition, camYaw);
            evt.Use();
        }
        else if (_isDraggingMap && evt.type == EventType.MouseUp && evt.button == 0)
        {
            _isDraggingMap = false;
            evt.Use();
        }
    }

    private void PanCameraToGuiPoint(Vector2 guiPos, float camYaw)
    {
        // Inverse-rotate GUI offset around map center by +camYaw to recover unrotated map UV.
        Vector2 center = _activeMapRect.center;
        Vector2 rel = guiPos - center;
        float rad = camYaw * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        Vector2 unrot = new Vector2(rel.x * cos - rel.y * sin, rel.x * sin + rel.y * cos);

        float u = Mathf.Clamp01((unrot.x / Mathf.Max(1f, _activeMapRect.width)) + 0.5f);
        float v = Mathf.Clamp01(0.5f - (unrot.y / Mathf.Max(1f, _activeMapRect.height)));

        float wx = Mathf.Lerp(worldMinXZ.x, worldMaxXZ.x, u);
        float wz = Mathf.Lerp(worldMinXZ.y, worldMaxXZ.y, v);

        RTSCameraController camCtrl = FindAnyObjectByType<RTSCameraController>();
        if (camCtrl != null)
        {
            camCtrl.FocusOnPosition(new Vector3(wx, 0f, wz));
        }
    }

    private void DrawMarkerList(List<MapMarker> markers, float camYaw)
    {
        Color prev = GUI.color;
        for (int i = 0; i < markers.Count; i++)
        {
            MapMarker m = markers[i];
            Vector2 pt = WorldToMapGui(m.worldPos, camYaw);
            if (!_activeMapRect.Contains(pt)) continue;
            GUI.color = m.color;
            float half = m.size * 0.5f;
            GUI.DrawTexture(new Rect(pt.x - half, pt.y - half, m.size, m.size), _dotTex);
        }
        GUI.color = prev;
    }

    private void DrawLiveRaiderMarkers(float camYaw)
    {
        IReadOnlyList<EnemyUnit> enemies = EnemyUnit.ActiveEnemies;
        if (enemies.Count == 0) return;

        float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 8f);
        Color prev = GUI.color;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyUnit e = enemies[i];
            if (e == null || !e.IsAlive) continue;
            if (!FogOfWarManager.IsWorldPositionVisible(e.transform.position)) continue;

            Vector2 pt = WorldToMapGui(e.transform.position, camYaw);
            if (!_activeMapRect.Contains(pt)) continue;
            float sz = e.isSiegeRam ? 8f : 5.5f;
            float half = sz * 0.5f;
            GUI.color = e.isSiegeRam
                ? new Color(1.0f, 0.22f, 0.12f, 1f)
                : new Color(1.0f, 0.25f * pulse, 0.20f * pulse, 1f);
            GUI.DrawTexture(new Rect(pt.x - half, pt.y - half, sz, sz), _dotTex);
        }

        GUI.color = prev;
    }

    private void DrawCameraIndicator(float camYaw)
    {
        RTSCameraController camCtrl = FindAnyObjectByType<RTSCameraController>();
        Vector3 focusPos = camCtrl != null
            ? camCtrl.transform.position
            : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);

        Vector2 pt = WorldToMapGui(focusPos, 0f);
        const float boxW = 20f;
        const float boxH = 14f;
        const float t = 1.5f;

        Color prev = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, 0.85f);
        GUI.DrawTexture(new Rect(pt.x - boxW * 0.5f, pt.y - boxH * 0.5f, boxW, t), _dotTex);
        GUI.DrawTexture(new Rect(pt.x - boxW * 0.5f, pt.y + boxH * 0.5f - t, boxW, t), _dotTex);
        GUI.DrawTexture(new Rect(pt.x - boxW * 0.5f, pt.y - boxH * 0.5f, t, boxH), _dotTex);
        GUI.DrawTexture(new Rect(pt.x + boxW * 0.5f - t, pt.y - boxH * 0.5f, t, boxH), _dotTex);

        // Rotating gold camera-facing indicator dot showing which way the camera looks on the North-Up map.
        float rad = camYaw * Mathf.Deg2Rad;
        Vector2 lookTip = pt + new Vector2(Mathf.Sin(rad) * 11f, -Mathf.Cos(rad) * 11f);
        GUI.color = new Color(1f, 0.86f, 0.30f, 1f);
        GUI.DrawTexture(new Rect(lookTip.x - 2.5f, lookTip.y - 2.5f, 5f, 5f), _dotTex);
        GUI.color = prev;
    }

    private void DrawNorthIndicator(float camYaw)
    {
        float rad = -camYaw * Mathf.Deg2Rad;
        float radius = _activeMapRect.width * 0.44f;
        Vector2 center = _activeMapRect.center;
        // Unrotated North is (0, -radius) in GUI space.
        Vector2 nPos = center + new Vector2(radius * Mathf.Sin(rad) * -1f, -radius * Mathf.Cos(rad));
        GUI.Label(new Rect(nPos.x - 8f, nPos.y - 8f, 16f, 16f), "<color=#FFD966><b>N</b></color>", _legendStyle);
    }

    private Vector2 WorldToMapGui(Vector3 worldPos, float camYaw)
    {
        float u = Mathf.InverseLerp(worldMinXZ.x, worldMaxXZ.x, worldPos.x);
        float v = Mathf.InverseLerp(worldMinXZ.y, worldMaxXZ.y, worldPos.z);

        // Offset from center in GUI space (Y-down), then rotate by -camYaw to match the rotated terrain texture.
        float relX = (Mathf.Clamp01(u) - 0.5f) * _activeMapRect.width;
        float relY = (0.5f - Mathf.Clamp01(v)) * _activeMapRect.height;

        float rad = -camYaw * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        float rotX = relX * cos - relY * sin;
        float rotY = relX * sin + relY * cos;

        Vector2 center = _activeMapRect.center;
        return new Vector2(center.x + rotX, center.y + rotY);
    }

    private void RefreshCachedMarkers()
    {
        _resourceMarkers.Clear();
        _buildingMarkers.Clear();
        _villagerMarkers.Clear();

        // 1. Distant Gold, Iron & Stone veins.
        HarvestableNode[] nodes = FindObjectsByType<HarvestableNode>();
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null || n.IsDepleted) continue;

            if (n.resourceType == ResourceType.Gold)
            {
                _resourceMarkers.Add(new MapMarker { worldPos = n.transform.position, color = new Color(1.0f, 0.82f, 0.20f, 1f), size = 6f });
            }
            else if (n.resourceType == ResourceType.Iron)
            {
                _resourceMarkers.Add(new MapMarker { worldPos = n.transform.position, color = new Color(0.56f, 0.66f, 0.78f, 1f), size = 5f });
            }
            else if (n.resourceType == ResourceType.Stone)
            {
                _resourceMarkers.Add(new MapMarker { worldPos = n.transform.position, color = new Color(0.72f, 0.69f, 0.64f, 0.9f), size = 4.5f });
            }
        }

        // 2. Village Landmarks & Placed Buildings.
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || !lm.isActiveAndEnabled) continue;

            bool isDefense = lm.GetComponent<DefensiveStructure>() != null;
            bool isBridge = lm.GetComponent<BridgeStructure>() != null;
            Color col = isBridge
                ? new Color(0.74f, 0.54f, 0.28f, 1f)
                : (isDefense ? new Color(0.78f, 0.65f, 0.40f, 1f) : new Color(0.92f, 0.84f, 0.64f, 1f));
            float sz = isDefense ? 4f : (isBridge ? 7f : 5.5f);

            _buildingMarkers.Add(new MapMarker { worldPos = lm.transform.position, color = col, size = sz });
        }

        // 3. Friendly Villagers & Militia.
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive) continue;

            Color col = v.IsMustered
                ? new Color(0.36f, 0.88f, 1.0f, 1f)
                : new Color(0.42f, 0.90f, 0.48f, 1f);
            _villagerMarkers.Add(new MapMarker { worldPos = v.transform.position, color = col, size = 3.5f });
        }
    }

    private void SyncBoundsFromTerrain()
    {
        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null || terrain.terrainData == null)
        {
            worldMinXZ = new Vector2(-64f, -64f);
            worldMaxXZ = new Vector2(64f, 64f);
            return;
        }

        Vector3 origin = terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        // Trim 12m border so the playable valley fills the minimap crisply.
        float insetX = Mathf.Min(12f, size.x * 0.1f);
        float insetZ = Mathf.Min(12f, size.z * 0.1f);
        worldMinXZ = new Vector2(origin.x + insetX, origin.z + insetZ);
        worldMaxXZ = new Vector2(origin.x + size.x - insetX, origin.z + size.z - insetZ);
    }

    private void DrawLegendRow(Rect legendRect)
    {
        // Four evenly spaced swatch + label entries that never garble across fonts or encodings.
        Color[] swatchColors =
        {
            new Color(1.00f, 0.82f, 0.20f, 1f), // Gold
            new Color(0.56f, 0.65f, 0.76f, 1f), // Iron
            new Color(0.90f, 0.82f, 0.64f, 1f), // Town
            new Color(1.00f, 0.23f, 0.19f, 1f)  // Raid
        };
        string[] labels = { "Gold", "Iron", "Town", "Raid" };

        const float swatchSize = 7f;
        const float gapSwatchToText = 3f;
        const float itemSpacing = 8f;

        float totalW = 0f;
        float[] textWidths = new float[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            textWidths[i] = _legendStyle.CalcSize(new GUIContent(labels[i])).x;
            totalW += swatchSize + gapSwatchToText + textWidths[i];
            if (i < labels.Length - 1) totalW += itemSpacing;
        }

        float x = legendRect.x + Mathf.Max(0f, (legendRect.width - totalW) * 0.5f);
        float swatchY = legendRect.y + (legendRect.height - swatchSize) * 0.5f;

        Color prev = GUI.color;
        for (int i = 0; i < labels.Length; i++)
        {
            GUI.color = swatchColors[i];
            GUI.DrawTexture(new Rect(x, swatchY, swatchSize, swatchSize), _dotTex);
            x += swatchSize + gapSwatchToText;

            GUI.color = Color.white;
            GUI.Label(new Rect(x, legendRect.y, textWidths[i] + 2f, legendRect.height), labels[i], _legendStyle);
            x += textWidths[i] + itemSpacing;
        }
        GUI.color = prev;
    }

    private void BakeTerrainTexture()
    {
        if (_terrainMapTex != null)
        {
            Destroy(_terrainMapTex);
        }

        _terrainMapTex = new Texture2D(MapResolution, MapResolution, TextureFormat.RGBA32, false);
        _terrainMapTex.wrapMode = TextureWrapMode.Clamp;
        _terrainMapTex.filterMode = FilterMode.Bilinear;

        Color[] pixels = new Color[MapResolution * MapResolution];
        Vector3 sunDir = new Vector3(-0.55f, 0.72f, 0.42f).normalized;

        for (int py = 0; py < MapResolution; py++)
        {
            float v = (float)py / (MapResolution - 1);
            float wz = Mathf.Lerp(worldMinXZ.y, worldMaxXZ.y, v);
            float riverCenterX = TerrainUtility.GetRiverCenterX(wz);
            float riverHalfW = 4.6f + Mathf.Sin(wz * 0.11f + 0.7f) * 0.40f;

            for (int px = 0; px < MapResolution; px++)
            {
                float u = (float)px / (MapResolution - 1);
                float wx = Mathf.Lerp(worldMinXZ.x, worldMaxXZ.x, u);
                Vector3 wp = new Vector3(wx, 0f, wz);

                float h = TerrainUtility.SampleHeight(wp);

                // Only paint water where an actual water body exists (main river, ponds, or tributaries)
                // so low dry valley meadows never falsely turn into a blue ocean.
                float riverDist = Mathf.Abs(wx - riverCenterX);
                float pondSigned = TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _);
                float tribDist = TerrainUtility.GetNearestTributaryDistance(wx, wz, out float tribHalfW, out _);

                bool inRiverWater = riverDist <= riverHalfW + 1.4f && h < TerrainUtility.WaterSurfaceY + 0.05f;
                bool inPondWater = pondSigned <= 0.8f && h < TerrainUtility.WaterSurfaceY + 0.05f;
                bool inTribWater = tribDist <= tribHalfW + 1.1f && h < TerrainUtility.WaterSurfaceY + 0.05f;
                bool isWater = inRiverWater || inPondWater || inTribWater;

                bool nearShore = !isWater && (
                    riverDist <= riverHalfW + 3.4f ||
                    pondSigned <= 2.8f ||
                    tribDist <= tribHalfW + 2.4f) && h < TerrainUtility.WaterSurfaceY + 0.55f;

                Color col;
                if (isWater)
                {
                    float depth = Mathf.Clamp01((TerrainUtility.WaterSurfaceY - h) / 2.2f);
                    col = Color.Lerp(new Color(0.24f, 0.49f, 0.64f), new Color(0.13f, 0.29f, 0.44f), depth);
                }
                else if (nearShore)
                {
                    col = new Color(0.42f, 0.43f, 0.35f);
                }
                else
                {
                    float elevT = Mathf.Clamp01((h + 0.5f) / 16.0f);
                    col = Color.Lerp(new Color(0.23f, 0.37f, 0.19f), new Color(0.39f, 0.46f, 0.27f), elevT);

                    // Subtle cliff/rock tint + directional hillshade so terraced corner plateaus & canyons read clearly.
                    float slope = TerrainUtility.SampleSlopeDegrees(wp);
                    if (slope > 19f)
                    {
                        float rockT = Mathf.Clamp01((slope - 19f) / 14f) * 0.72f;
                        col = Color.Lerp(col, new Color(0.38f, 0.37f, 0.34f), rockT);
                    }

                    Vector3 normal = TerrainUtility.SampleNormal(wp);
                    float shade = Mathf.Lerp(0.80f, 1.14f, Mathf.Clamp01(Vector3.Dot(normal, sunDir) * 0.65f + 0.40f));
                    col = new Color(
                        Mathf.Clamp01(col.r * shade),
                        Mathf.Clamp01(col.g * shade),
                        Mathf.Clamp01(col.b * shade),
                        1f);

                    float roadW = TerrainUtility.SampleLayerWeight(wp, DirtRoadSystem.DirtRoadLayerIndex);
                    if (roadW >= 0.22f)
                    {
                        col = Color.Lerp(col, new Color(0.55f, 0.45f, 0.32f), Mathf.Clamp01(roadW));
                    }
                }

                pixels[py * MapResolution + px] = col;
            }
        }

        _terrainMapTex.SetPixels(pixels);
        _terrainMapTex.Apply();
    }

    private void EnsureStyles()
    {
        if (_frameBgTex == null) _frameBgTex = MakeSolid(new Color(0.11f, 0.09f, 0.07f, 0.90f));
        if (_dotTex == null) _dotTex = MakeSolid(Color.white);

        if (_frameStyle == null)
        {
            _frameStyle = new GUIStyle(GUI.skin.box);
            _frameStyle.normal.background = _frameBgTex;
        }

        if (_headerStyle == null)
        {
            _headerStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
        }

        if (_legendStyle == null)
        {
            _legendStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            _legendStyle.normal.textColor = new Color(0.90f, 0.88f, 0.80f, 1f);
        }
    }

    private static Texture2D MakeSolid(Color c)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, c);
        tex.Apply();
        return tex;
    }
}
