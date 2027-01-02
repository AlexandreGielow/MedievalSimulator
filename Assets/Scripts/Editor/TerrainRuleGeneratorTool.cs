#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Part 1 of World-Building Architecture: River-First Terrain Elevation, Map Expansion,
/// Elevated Tactical Plateaus, Crossable Tributary Streams, and Slope-Based Painting.
/// Menu: Tools/World/Apply Terrain Elevation Rules
///
/// Implements Coding Quests' "build land around rivers" reverse-sculpting approach:
/// 1. Supports expanding the valley to 480x480m (syncing RiverWater, RiverNavBlocker, MapBorderSkirt,
///    Minimap, Camera, BuildingPlacer, GrassSpawner, and NavMesh).
/// 2. Keeps the main meandering river + West/East ponds carved low, adds 3 shallow CROSSABLE
///    tributary streams joining the main river (no NavMesh blocker), and sculpts elevated tactical
///    highland plateaus & ridges outward from the water.
/// 3. Layers 3 octaves of deterministic seed-driven Perlin noise.
/// 4. Protects flat handcrafted zones (P1 SW camp, P2 NE outpost, buildings/bridges, Layer 3 dirt roads).
/// 5. Applies slope-based texture rules (flat -> grass, medium slope -> earth/soil, steep -> cliff rock)
///    preserving Yughues 7-layer setup, Layer 3 DirtRoad, wet riverbed/tributary pebbles, and NW/SE desert.
/// </summary>
public class TerrainRuleGeneratorTool : EditorWindow
{
    public enum SculptMode
    {
        GentleRefinement = 0,
        FullSeedGeneration = 1
    }

    private const string RiverWaterMeshPath = "Assets/Terrain/RiverWaterMesh.asset";
    private const string RiverNavBlockerMeshPath = "Assets/Terrain/RiverNavBlockerMesh.asset";
    private const string TributaryMeshDir = "Assets/Terrain";

    // --- Map Size, Seed & Mode ---
    private float _targetMapSize = 480f;
    private int _seed = 1337;
    private SculptMode _mode = SculptMode.GentleRefinement;
    private float _refinementBlend = 0.72f;

    // --- River-First Reverse Sculpting ---
    private float _riverHalfWidth = 4.6f;
    private float _riverbedBottomY = -2.60f;
    private float _tributaryBedY = -1.15f; // Clear water depth under WaterSurfaceY (-0.35f), still fordable (no NavBlocker)
    private bool _enableTributaries = true;
    private float _floodplainRadius = 17.0f;
    private float _valleyRiseDistance = 110.0f;
    private float _meadowBaseHeight = 0.25f;
    private float _outerRimMaxHeight = 16.5f;
    private float _rimSteepnessPower = 1.55f;

    // --- Elevated Tactical Plateaus & Ridges ---
    private bool _enableElevatedAreas = true;
    private float _highlandPlateauHeight = 14.0f;
    private float _overlookRidgeHeight = 8.5f;

    // --- 3-Octave Layered Noise ---
    private float _oct1Scale = 0.010f;
    private float _oct1Amp = 4.8f;
    private float _oct2Scale = 0.030f;
    private float _oct2Amp = 1.50f;
    private float _oct3Scale = 0.082f;
    private float _oct3Amp = 0.35f;

    // --- Protected Handcrafted Zones ---
    private bool _protectCampsAndBuildings = true;
    private bool _protectRoadCorridors = true;
    private float _campFlatRadius = 26f;
    private float _campBlendRadius = 54f;

    // --- Slope-Based Texture Rules ---
    private bool _applySlopePainting = true;
    private float _earthSlopeStart = 9.0f;
    private float _earthSlopeFull = 17.5f;
    private float _cliffSlopeStart = 17.5f;
    private float _cliffSlopeFull = 26.0f;
    private float _slopePaintStrength = 0.88f;

    // --- Post-Pass Maintenance ---
    private bool _snapScenePropsToTerrain = true;
    private bool _rebuildGrassAndNavMesh = true;

    private Vector2 _scrollPos;

    private static readonly Vector2 Player1CampXZ = new Vector2(-178f, -192f);
    private static readonly Vector2 Player2CampXZ = new Vector2( 178f,  192f);
    private static readonly Vector2 Player3CampXZ = new Vector2(-178f,  192f);
    private static readonly Vector2 Player4CampXZ = new Vector2( 178f, -192f);

    [MenuItem("Tools/World/Apply Terrain Elevation Rules")]
    public static void ShowWindow()
    {
        TerrainRuleGeneratorTool win = GetWindow<TerrainRuleGeneratorTool>("Terrain Elevation Rules");
        win.minSize = new Vector2(390f, 600f);
        win.Show();
    }

    /// <summary>
    /// One-click menu entry using default 480x480m + Elevated Areas + Crossable Tributaries settings.
    /// </summary>
    [MenuItem("Tools/World/Quick Apply River-First Elevation (Default)")]
    public static void QuickApplyDefault()
    {
        TerrainRuleGeneratorTool temp = CreateInstance<TerrainRuleGeneratorTool>();
        try
        {
            temp.ApplyRules();
        }
        finally
        {
            DestroyImmediate(temp);
        }
    }

    private void OnGUI()
    {
        _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

        EditorGUILayout.LabelField("River-First Terrain, Highlands & Tributaries", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Expands map to 480x480m (optional), carves the main river + 3 shallow crossable tributary streams, " +
            "sculpts elevated tactical plateaus & valley rims outward from water, protects P1/P2 camps & roads, " +
            "and updates slope-based Yughues splatmaps. Supports Ctrl+Z Undo.",
            MessageType.Info);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("1. Map Size, Seed & Sculpt Mode", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        _targetMapSize = EditorGUILayout.Slider("Map Size (m)", _targetMapSize, 360f, 560f);
        if (GUILayout.Button("480m", GUILayout.Width(52f))) _targetMapSize = 480f;
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        _seed = EditorGUILayout.IntField("Valley Seed", _seed);
        if (GUILayout.Button("Random", GUILayout.Width(72f)))
        {
            _seed = Random.Range(1, 999999);
        }
        EditorGUILayout.EndHorizontal();

        _mode = (SculptMode)EditorGUILayout.EnumPopup("Sculpt Mode", _mode);
        if (_mode == SculptMode.GentleRefinement)
        {
            _refinementBlend = EditorGUILayout.Slider("Refinement Blend", _refinementBlend, 0.1f, 1.0f);
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("2. Main River & Crossable Tributaries", EditorStyles.boldLabel);
        _riverHalfWidth = EditorGUILayout.Slider("Main River Half-Width (m)", _riverHalfWidth, 3.0f, 8.0f);
        _riverbedBottomY = EditorGUILayout.Slider("Main Riverbed Depth Y (m)", _riverbedBottomY, -4.0f, -1.0f);
        _enableTributaries = EditorGUILayout.Toggle("Add Crossable Tributaries", _enableTributaries);
        using (new EditorGUI.DisabledScope(!_enableTributaries))
        {
            _tributaryBedY = EditorGUILayout.Slider("Tributary Bed Depth Y (m)", _tributaryBedY, -1.80f, -0.55f);
        }
        _floodplainRadius = EditorGUILayout.Slider("Flat Meadow Floodplain (m)", _floodplainRadius, 8f, 36f);
        _valleyRiseDistance = EditorGUILayout.Slider("Valley Rise Distance (m)", _valleyRiseDistance, 50f, 180f);
        _meadowBaseHeight = EditorGUILayout.Slider("Meadow Base Height (m)", _meadowBaseHeight, 0.0f, 1.2f);
        _outerRimMaxHeight = EditorGUILayout.Slider("Outer Valley Rim Max Y (m)", _outerRimMaxHeight, 6.0f, 24.0f);
        _rimSteepnessPower = EditorGUILayout.Slider("Rim Curve Steepness", _rimSteepnessPower, 1.0f, 2.6f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("3. Elevated Tactical Areas (Plateaus & Ridges)", EditorStyles.boldLabel);
        _enableElevatedAreas = EditorGUILayout.Toggle("Sculpt Elevated Plateaus", _enableElevatedAreas);
        using (new EditorGUI.DisabledScope(!_enableElevatedAreas))
        {
            _highlandPlateauHeight = EditorGUILayout.Slider("Highland Plateaus (m)", _highlandPlateauHeight, 6.0f, 22.0f);
            _overlookRidgeHeight = EditorGUILayout.Slider("River Overlook Ridges (m)", _overlookRidgeHeight, 4.0f, 14.0f);
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("4. 3-Octave Layered Noise", EditorStyles.boldLabel);
        _oct1Scale = EditorGUILayout.Slider("Oct 1 (Rolling Hills) Freq", _oct1Scale, 0.004f, 0.025f);
        _oct1Amp = EditorGUILayout.Slider("Oct 1 (Rolling Hills) Amp", _oct1Amp, 0.0f, 8.0f);
        _oct2Scale = EditorGUILayout.Slider("Oct 2 (Medium Bumps) Freq", _oct2Scale, 0.015f, 0.06f);
        _oct2Amp = EditorGUILayout.Slider("Oct 2 (Medium Bumps) Amp", _oct2Amp, 0.0f, 3.5f);
        _oct3Scale = EditorGUILayout.Slider("Oct 3 (Fine Breakup) Freq", _oct3Scale, 0.05f, 0.16f);
        _oct3Amp = EditorGUILayout.Slider("Oct 3 (Fine Breakup) Amp", _oct3Amp, 0.0f, 1.0f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("5. Protected Handcrafted Zones", EditorStyles.boldLabel);
        _protectCampsAndBuildings = EditorGUILayout.Toggle("Protect Camps & Buildings", _protectCampsAndBuildings);
        _protectRoadCorridors = EditorGUILayout.Toggle("Protect Dirt Roads (Layer 3)", _protectRoadCorridors);
        _campFlatRadius = EditorGUILayout.Slider("Camp Flat Radius (m)", _campFlatRadius, 16f, 40f);
        _campBlendRadius = EditorGUILayout.Slider("Camp Blend Radius (m)", _campBlendRadius, 32f, 70f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("6. Slope-Based Texture Rules", EditorStyles.boldLabel);
        _applySlopePainting = EditorGUILayout.Toggle("Update Slope Splatmaps", _applySlopePainting);
        using (new EditorGUI.DisabledScope(!_applySlopePainting))
        {
            _earthSlopeStart = EditorGUILayout.Slider("Earth Slope Start (deg)", _earthSlopeStart, 4f, 18f);
            _earthSlopeFull = EditorGUILayout.Slider("Earth Slope Full (deg)", _earthSlopeFull, 12f, 26f);
            _cliffSlopeStart = EditorGUILayout.Slider("Cliff Slope Start (deg)", _cliffSlopeStart, 14f, 28f);
            _cliffSlopeFull = EditorGUILayout.Slider("Cliff Slope Full (deg)", _cliffSlopeFull, 22f, 40f);
            _slopePaintStrength = EditorGUILayout.Slider("Slope Blend Strength", _slopePaintStrength, 0.2f, 1.0f);
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("7. Post-Pass Sync", EditorStyles.boldLabel);
        _snapScenePropsToTerrain = EditorGUILayout.Toggle("Snap Props/Trees to Terrain", _snapScenePropsToTerrain);
        _rebuildGrassAndNavMesh = EditorGUILayout.Toggle("Rebuild Grass & NavMesh", _rebuildGrassAndNavMesh);

        EditorGUILayout.Space(12f);
        GUI.backgroundColor = new Color(0.45f, 0.82f, 0.52f);
        if (GUILayout.Button("Apply Map Size, Rivers, Highlands & Slope Rules", GUILayout.Height(36f)))
        {
            ApplyRules();
        }
        GUI.backgroundColor = Color.white;

        EditorGUILayout.Space(4f);
        if (GUILayout.Button("Slope-Only Texture Repaint (Keep Heights)", GUILayout.Height(26f)))
        {
            ApplySlopePaintingOnly();
        }

        EditorGUILayout.EndScrollView();
    }

    public void ApplyRules()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[TerrainRuleGeneratorTool] No active Terrain found in the scene.");
            return;
        }

        TerrainData td = terrain.terrainData;
        Undo.RegisterCompleteObjectUndo(td, "Apply Terrain Elevation Rules");
        Undo.RecordObject(terrain.transform, "Resize Terrain Origin");

        // Snapshot previous terrain bounds & heights/roads BEFORE resizing so world-space sampling stays accurate.
        Vector3 oldOrigin = terrain.transform.position;
        Vector3 oldSize = td.size;
        int hRes = td.heightmapResolution;
        float[,] oldHeights = td.GetHeights(0, 0, hRes, hRes);
        float[,,] oldAlphas = td.alphamapLayers > 3 ? td.GetAlphamaps(0, 0, td.alphamapResolution, td.alphamapResolution) : null;
        int oldAlphaRes = td.alphamapResolution;

        // Resize terrain cleanly to _targetMapSize x 44m x _targetMapSize centered at (0, originY, 0).
        // CRITICAL: originY must be strictly below _riverbedBottomY (<= -4.0f) so Unity Terrain's [0..1]
        // normalized heightmap never clamps negative river/pond/tributary channels up to Y = 0!
        float targetHeightY = Mathf.Max(44f, oldSize.y);
        float safeOriginY = Mathf.Min(oldOrigin.y, _riverbedBottomY - 1.4f);
        Vector3 newSize = new Vector3(_targetMapSize, targetHeightY, _targetMapSize);
        Vector3 newOrigin = new Vector3(-_targetMapSize * 0.5f, safeOriginY, -_targetMapSize * 0.5f);
        bool sizeChanged = Mathf.Abs(oldSize.x - _targetMapSize) > 0.5f || Mathf.Abs(oldSize.z - _targetMapSize) > 0.5f;

        td.size = newSize;
        terrain.transform.position = newOrigin;

        List<ProtectedZone> protectedZones = CollectProtectedZones(terrain);

        // Deterministic seed offsets for the 3 noise octaves.
        System.Random rng = new System.Random(_seed);
        Vector2 off1 = new Vector2((float)rng.NextDouble() * 2000f - 1000f, (float)rng.NextDouble() * 2000f - 1000f);
        Vector2 off2 = new Vector2((float)rng.NextDouble() * 2000f - 1000f, (float)rng.NextDouble() * 2000f - 1000f);
        Vector2 off3 = new Vector2((float)rng.NextDouble() * 2000f - 1000f, (float)rng.NextDouble() * 2000f - 1000f);

        float[,] newHeights = new float[hRes, hRes];
        float blend = _mode == SculptMode.FullSeedGeneration ? 1.0f : Mathf.Clamp01(_refinementBlend);
        float halfMap = _targetMapSize * 0.5f;

        for (int zIdx = 0; zIdx < hRes; zIdx++)
        {
            float tz = (float)zIdx / (hRes - 1);
            float wz = newOrigin.z + tz * newSize.z;
            float riverCenterX = TerrainUtility.GetRiverCenterX(wz);
            float localHalfW = _riverHalfWidth + Mathf.Sin(wz * 0.11f + 0.7f) * 0.40f;

            for (int xIdx = 0; xIdx < hRes; xIdx++)
            {
                float tx = (float)xIdx / (hRes - 1);
                float wx = newOrigin.x + tx * newSize.x;

                // Smoothly fade old-terrain blend across a 24m margin near old bounds so resizing never leaves a step seam.
                float distToOldEdgeX = Mathf.Min(wx - oldOrigin.x, (oldOrigin.x + oldSize.x) - wx);
                float distToOldEdgeZ = Mathf.Min(wz - oldOrigin.z, (oldOrigin.z + oldSize.z) - wz);
                float oldEdgeMargin = Mathf.Min(distToOldEdgeX, distToOldEdgeZ);
                float insideOldWeight = SmoothStep(-4f, 24f, oldEdgeMargin);
                bool insideOld = oldEdgeMargin >= 0f;
                float prevWorldY = insideOldWeight > 0.001f
                    ? SampleGridHeightWorld(oldHeights, hRes, oldOrigin, oldSize, wx, wz)
                    : _meadowBaseHeight;
                float localBlend = Mathf.Lerp(1.0f, blend, insideOldWeight);

                // --- Step 1: Distance from nearest water (main river + organic ponds + crossable tributaries) ---
                float distToRiver = Mathf.Abs(wx - riverCenterX);
                float riverBankDist = Mathf.Max(0f, distToRiver - localHalfW);

                float signedPondDist = TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _);
                float pondBankDist = Mathf.Max(0f, signedPondDist);

                float tribDist = float.MaxValue;
                float tribHalfW = 2.0f;
                float tribProgress = 0f;
                float tribBankDist = float.MaxValue;
                if (_enableTributaries)
                {
                    tribDist = TerrainUtility.GetNearestTributaryDistance(wx, wz, out tribHalfW, out tribProgress);
                    tribBankDist = Mathf.Max(0f, tribDist - tribHalfW);
                }

                float distFromWater = Mathf.Min(Mathf.Min(riverBankDist, pondBankDist), tribBankDist);

                // --- Step 2: Reverse-sculpt base elevation rising smoothly away from water ---
                float valleyRiseT = SmoothStep(_floodplainRadius, _floodplainRadius + _valleyRiseDistance, distFromWater);
                float baseRise = Mathf.Pow(valleyRiseT, _rimSteepnessPower) * (_outerRimMaxHeight * 0.48f);

                // Outer valley mountain rim framing the 480x480m amphitheater (dips low at N/S river exits).
                float edgeNormX = Mathf.Abs(wx) / halfMap;
                float edgeNormZ = Mathf.Abs(wz) / halfMap;
                float edgeFactor = SmoothStep(0.70f, 0.98f, Mathf.Max(edgeNormX, edgeNormZ));
                float riverExitMask = SmoothStep(localHalfW + 10f, localHalfW + 38f, distToRiver);
                float rimRise = edgeFactor * riverExitMask * (_outerRimMaxHeight * 0.62f);

                // --- Step 3: Elevated Tactical Areas (climbable plateaus & river overlook ridges) ---
                float elevatedBonus = 0f;
                if (_enableElevatedAreas)
                {
                    elevatedBonus = EvaluateElevatedAreas(wx, wz);
                    // Taper elevated ridges smoothly down near water corridors so tributaries carve natural valleys.
                    float waterCarveMask = SmoothStep(4.0f, 26.0f, distFromWater);
                    elevatedBonus *= waterCarveMask;
                }

                // --- Step 4: 3-Octave Layered Noise (Rolling Hills -> Medium Bumps -> Fine Breakup) ---
                float n1 = Mathf.PerlinNoise((wx + off1.x) * _oct1Scale, (wz + off1.y) * _oct1Scale);
                float n2 = Mathf.PerlinNoise((wx + off2.x) * _oct2Scale, (wz + off2.y) * _oct2Scale);
                float n3 = Mathf.PerlinNoise((wx + off3.x) * _oct3Scale, (wz + off3.y) * _oct3Scale);

                float noiseWaterMask = SmoothStep(2.5f, _floodplainRadius + 10f, distFromWater);
                float layeredNoise = ((n1 - 0.38f) * _oct1Amp + (n2 - 0.5f) * _oct2Amp + (n3 - 0.5f) * _oct3Amp) * noiseWaterMask;

                float targetWorldY = _meadowBaseHeight + baseRise + rimRise + elevatedBonus + layeredNoise;
                targetWorldY = Mathf.Clamp(targetWorldY, -0.10f, _outerRimMaxHeight + 8.0f);

                // --- Step 5: Blend with existing terrain if in Gentle Refinement mode ---
                float blendedY = Mathf.Lerp(prevWorldY, targetWorldY, localBlend);

                // --- Step 6: Protect handcrafted camps, buildings, bridges, and Layer 3 dirt road corridors ---
                if (_protectCampsAndBuildings && protectedZones.Count > 0)
                {
                    float maxProtect = 0f;
                    float weightSum = 0f;
                    float weightedTargetY = 0f;
                    for (int p = 0; p < protectedZones.Count; p++)
                    {
                        ProtectedZone pz = protectedZones[p];
                        float dx = wx - pz.centerXZ.x;
                        float dz = wz - pz.centerXZ.y;
                        float distSq = dx * dx + dz * dz;
                        if (distSq >= pz.blendRadius * pz.blendRadius) continue;

                        float d = Mathf.Sqrt(distSq);
                        float w = 1f - SmoothStep(pz.flatRadius, pz.blendRadius, d);
                        if (w > 0.0001f)
                        {
                            if (w > maxProtect) maxProtect = w;
                            weightSum += w;
                            weightedTargetY += pz.targetY * w;
                        }
                    }

                    if (maxProtect > 0.001f && weightSum > 0.0001f)
                    {
                        float smoothTargetY = weightedTargetY / weightSum;
                        blendedY = Mathf.Lerp(blendedY, smoothTargetY, maxProtect);
                    }
                }

                if (_protectRoadCorridors && oldAlphas != null && insideOld)
                {
                    float roadW = SampleGridAlphaWorld(oldAlphas, oldAlphaRes, oldOrigin, oldSize, wx, wz, 3);
                    if (roadW > 0.05f)
                    {
                        blendedY = Mathf.Lerp(blendedY, prevWorldY, Mathf.Clamp01(roadW * 1.25f));
                    }
                }

                // --- Step 7: Carve Crossable Shallow Tributary Streams (fordable, NO NavBlocker) ---
                if (_enableTributaries && tribDist < tribHalfW + 12f)
                {
                    float bankShelfT = 1f - SmoothStep(tribHalfW + 0.8f, tribHalfW + 11.5f, tribDist);
                    blendedY = Mathf.Lerp(blendedY, Mathf.Min(blendedY, 0.25f), bankShelfT);

                    float creekT = 1f - SmoothStep(tribHalfW * 0.25f, tribHalfW + 1.5f, tribDist);
                    if (creekT > 0.001f)
                    {
                        // Smoothly deepen right at the mouth (progressT > 0.88) to merge seamlessly into main river bed.
                        float mouthBlend = SmoothStep(0.86f, 1.0f, tribProgress);
                        float localBedY = Mathf.Lerp(_tributaryBedY, _riverbedBottomY * 0.85f, mouthBlend);
                        blendedY = Mathf.Lerp(blendedY, localBedY, Mathf.Pow(creekT, 1.25f));
                    }
                }

                // --- Step 8: Carve Main River & Organic Ponds last so WaterWorks sits cleanly ---
                if (distToRiver < localHalfW + 18f)
                {
                    float bankShelfT = 1f - SmoothStep(localHalfW + 1.2f, localHalfW + 17.5f, distToRiver);
                    blendedY = Mathf.Lerp(blendedY, Mathf.Min(blendedY, 0.22f), bankShelfT);

                    float chanT = 1f - SmoothStep(localHalfW * 0.35f, localHalfW + 1.8f, distToRiver);
                    if (chanT > 0.001f)
                    {
                        float bedJitter = (Mathf.PerlinNoise((wx + off3.x) * 0.20f, (wz + off3.y) * 0.20f) - 0.5f) * 0.14f;
                        blendedY = Mathf.Lerp(blendedY, _riverbedBottomY + bedJitter, Mathf.Pow(chanT, 1.35f));
                    }
                }

                if (signedPondDist < 14f)
                {
                    float shoreShelfT = 1f - SmoothStep(1.2f, 13.5f, signedPondDist);
                    blendedY = Mathf.Lerp(blendedY, Mathf.Min(blendedY, 0.20f), shoreShelfT);

                    float basinT = 1f - SmoothStep(-2.6f, 2.0f, signedPondDist);
                    if (basinT > 0.001f)
                    {
                        blendedY = Mathf.Lerp(blendedY, _riverbedBottomY, Mathf.Pow(basinT, 1.25f));
                    }
                }

                newHeights[zIdx, xIdx] = Mathf.Clamp01((blendedY - newOrigin.y) / newSize.y);
            }
        }

        // Run a light 2-pass smoothing filter on dry ground around camp transition rings to eliminate any harsh terrain creases.
        SmoothCampTransitionSeams(newHeights, hRes, newOrigin, newSize);

        td.SetHeights(0, 0, newHeights);
        terrain.Flush();

        // Rebuild main river water + NavBlocker across full map span, plus crossable tributary water ribbons & spring rock clusters.
        RebuildMainRiverWaterAndBlocker(terrain, halfMap);
        int tributaryMeshes = _enableTributaries ? RebuildCrossableTributaryWaters() : RemoveCrossableTributaryWaters();
        int springRocks = _enableTributaries ? RebuildTributarySpringRocks(terrain) : 0;

        // Rebuild AoE diorama black map border & earth skirt to wrap the new map size cleanly.
        MapBorderSkirtTool.BuildMapBorderAndSkirt();

        // Re-map & update slope-based splatmap textures (preserving Layer 3 DirtRoad in world space if resized).
        int slopeCellsUpdated = 0;
        if (_applySlopePainting)
        {
            slopeCellsUpdated = ApplySlopeTextureRules(terrain, sizeChanged ? oldAlphas : null, oldOrigin, oldSize);
        }

        int snappedCount = 0;
        if (_snapScenePropsToTerrain)
        {
            snappedCount = SnapSceneObjectsToTerrain(terrain);
        }

        // Sync Minimap, Camera, BuildingPlacer, GrassSpawner, and NavMesh to the new map bounds.
        SyncSceneBounds(halfMap);

        int navMeshesRebaked = 0;
        if (_rebuildGrassAndNavMesh)
        {
            GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
            if (grass != null)
            {
                grass.areaHalfSize = halfMap - 6f;
                grass.RebuildGrass();
                EditorUtility.SetDirty(grass);
            }

            NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>();
            for (int i = 0; i < surfaces.Length; i++)
            {
                if (surfaces[i] != null && surfaces[i].isActiveAndEnabled)
                {
                    surfaces[i].BuildNavMesh();
                    EditorUtility.SetDirty(surfaces[i]);
                    navMeshesRebaked++;
                }
            }
        }

        EditorUtility.SetDirty(td);
        EditorUtility.SetDirty(terrain);
        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log(
            $"[TerrainRuleGeneratorTool] Applied River-First Elevation Rules (size={_targetMapSize}x{_targetMapSize}m, " +
            $"mode={_mode}, seed={_seed}, tributaries={tributaryMeshes}, springRocks={springRocks}, elevatedAreas={_enableElevatedAreas}) | " +
            $"ProtectedZones={protectedZones.Count}, SlopeCellsUpdated={slopeCellsUpdated}, SnappedObjects={snappedCount}, " +
            $"NavMeshesRebaked={navMeshesRebaked}. Press Ctrl+S to save SampleScene.unity.");
    }

    /// <summary>
    /// Computes climbable elevated tactical plateaus & valley overlook ridges across the map.
    /// Flat-ish tops allow Watchtowers/encampments while smooth flanks keep NavMesh walkable.
    /// </summary>
    private float EvaluateElevatedAreas(float wx, float wz)
    {
        Vector2 p = new Vector2(wx, wz);
        float h = 0f;

        // 1. NW Highland Plateau (major tactical hill overlooking NW valley & West Creek)
        h = Mathf.Max(h, PlateauBump(p, new Vector2(-152f, 152f), 26f, 78f, _highlandPlateauHeight));

        // 2. SE Highland Plateau (symmetric major tactical hill overlooking SE valley & East Creek)
        h = Mathf.Max(h, PlateauBump(p, new Vector2(152f, -152f), 26f, 78f, _highlandPlateauHeight));

        // 3. West Central Overlook Ridge (high ground overlooking the central river valley)
        h = Mathf.Max(h, PlateauBump(p, new Vector2(-94f, 44f), 14f, 52f, _overlookRidgeHeight));

        // 4. East Central Overlook Ridge (mirror high ground overlooking the eastern river bank)
        h = Mathf.Max(h, PlateauBump(p, new Vector2(98f, -34f), 14f, 52f, _overlookRidgeHeight));

        // 5. West & East Flanking Knolls (mid-elevation tactical hills near outer flanks)
        h = Mathf.Max(h, PlateauBump(p, new Vector2(-162f, -36f), 14f, 50f, _overlookRidgeHeight * 0.85f));
        h = Mathf.Max(h, PlateauBump(p, new Vector2(164f, 38f), 14f, 50f, _overlookRidgeHeight * 0.85f));

        // 6. North & South River Overlook Bluffs (framing outer north/south crossings)
        h = Mathf.Max(h, PlateauBump(p, new Vector2(-62f, 168f), 14f, 48f, _overlookRidgeHeight * 0.95f));
        h = Mathf.Max(h, PlateauBump(p, new Vector2(64f, -168f), 14f, 48f, _overlookRidgeHeight * 0.95f));

        return h;
    }

    private static float PlateauBump(Vector2 p, Vector2 center, float topRadius, float outerRadius, float height)
    {
        float d = Vector2.Distance(p, center);
        if (d >= outerRadius) return 0f;
        float t = 1f - SmoothStep(topRadius, outerRadius, d);
        return t * height;
    }

    private void RebuildMainRiverWaterAndBlocker(Terrain terrain, float halfZ)
    {
        int lengthSegs = Mathf.RoundToInt(halfZ * 1.4f);
        Mesh waterMesh = BuildMainRiverRibbonMesh(-halfZ, halfZ, lengthSegs, 8, _riverHalfWidth + 1.6f, TerrainUtility.WaterSurfaceY);
        Mesh savedWater = SaveMeshAsset(waterMesh, RiverWaterMeshPath);

        GameObject riverParent = GameObject.Find("[Environment]/River");
        if (riverParent != null)
        {
            riverParent.transform.position = Vector3.zero;
            riverParent.transform.rotation = Quaternion.identity;
            riverParent.transform.localScale = Vector3.one;
            EditorUtility.SetDirty(riverParent);
        }

        GameObject riverWater = GameObject.Find("[Environment]/River/RiverWater") ?? GameObject.Find("RiverWater");
        if (riverWater != null)
        {
            MeshFilter mf = riverWater.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = savedWater;
            riverWater.transform.position = Vector3.zero;
            riverWater.transform.rotation = Quaternion.identity;
            riverWater.transform.localScale = Vector3.one;
            EditorUtility.SetDirty(riverWater);
        }

        Mesh blockerMesh = BuildMainRiverRibbonMesh(-halfZ, halfZ, Mathf.RoundToInt(halfZ * 1.0f), 2, _riverHalfWidth + 0.1f, TerrainUtility.WaterSurfaceY);
        Mesh savedBlocker = SaveMeshAsset(blockerMesh, RiverNavBlockerMeshPath);

        Transform blockerT = terrain.transform.Find("RiverNavBlocker");
        if (blockerT == null)
        {
            GameObject existing = GameObject.Find("RiverNavBlocker");
            if (existing != null) blockerT = existing.transform;
        }
        if (blockerT != null)
        {
            MeshCollider mc = blockerT.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = savedBlocker;
            MeshFilter mf = blockerT.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = savedBlocker;
            blockerT.position = Vector3.zero;
            blockerT.rotation = Quaternion.identity;
            blockerT.localScale = Vector3.one;
            EditorUtility.SetDirty(blockerT);
        }
    }

    /// <summary>
    /// Builds animated WaterWorks water ribbons for each shallow, crossable tributary stream.
    /// Deliberately adds NO NavBlocker or Collider so units wade right across them.
    /// </summary>
    private int RebuildCrossableTributaryWaters()
    {
        GameObject envGo = GameObject.Find("[Environment]") ?? new GameObject("[Environment]");
        Transform riverRoot = envGo.transform.Find("River");
        if (riverRoot == null)
        {
            GameObject rGo = new GameObject("River");
            rGo.transform.SetParent(envGo.transform, false);
            riverRoot = rGo.transform;
        }

        Material riverMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Water/M_WaterWorks_River.mat")
                         ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/WaterWorks/Materials/SSR_Water.mat")
                         ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_StylizedWoodlandWater.mat");

        int built = 0;
        TerrainUtility.TributaryDef[] tribs = TerrainUtility.Tributaries;
        int buildSegs = 80;
        for (int i = 0; i < tribs.Length; i++)
        {
            TerrainUtility.TributaryDef trib = tribs[i];
            Mesh mesh = BuildTributaryRibbonMesh(trib, buildSegs, 4, TerrainUtility.WaterSurfaceY - 0.005f);
            string meshPath = $"{TributaryMeshDir}/{trib.Name}Mesh.asset";
            Mesh savedMesh = SaveMeshAsset(mesh, meshPath);

            Transform existing = riverRoot.Find(trib.Name);
            GameObject go = existing != null ? existing.gameObject : new GameObject(trib.Name);
            go.transform.SetParent(riverRoot, false);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = savedMesh;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            if (riverMat != null) mr.sharedMaterial = riverMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;

            // Ensure no collider/NavBlocker exists so units cross freely!
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            EditorUtility.SetDirty(go);
            built++;
        }

        return built;
    }

    private static int RemoveCrossableTributaryWaters()
    {
        GameObject riverRoot = GameObject.Find("[Environment]/River");
        if (riverRoot == null) return 0;
        TerrainUtility.TributaryDef[] tribs = TerrainUtility.Tributaries;
        for (int i = 0; i < tribs.Length; i++)
        {
            Transform t = riverRoot.transform.Find(tribs[i].Name);
            if (t != null) Object.DestroyImmediate(t.gameObject);
            Transform sr = riverRoot.transform.Find("SpringRocks_" + tribs[i].Name);
            if (sr != null) Object.DestroyImmediate(sr.gameObject);
        }
        return 0;
    }

    /// <summary>
    /// Places a natural U-shaped cluster of stylized Jermesa boulders around the source of each
    /// tributary stream so the water emerges naturally from a rocky highland spring instead of a flat end.
    /// </summary>
    private int RebuildTributarySpringRocks(Terrain terrain)
    {
        GameObject envGo = GameObject.Find("[Environment]") ?? new GameObject("[Environment]");
        Transform riverRoot = envGo.transform.Find("River");
        if (riverRoot == null)
        {
            GameObject rGo = new GameObject("River");
            rGo.transform.SetParent(envGo.transform, false);
            riverRoot = rGo.transform;
        }

        List<GameObject> rockPrefabs = LoadJermesaRockPrefabs();
        if (rockPrefabs.Count == 0)
        {
            return 0;
        }

        System.Random rng = new System.Random(_seed + 917);
        TerrainUtility.TributaryDef[] tribs = TerrainUtility.Tributaries;
        int totalPlaced = 0;

        for (int i = 0; i < tribs.Length; i++)
        {
            TerrainUtility.TributaryDef trib = tribs[i];
            string groupName = "SpringRocks_" + trib.Name;
            Transform existing = riverRoot.Find(groupName);
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            GameObject group = new GameObject(groupName);
            group.transform.SetParent(riverRoot, false);
            group.transform.position = Vector3.zero;

            Vector2 src = TerrainUtility.EvaluateTributaryXZ(trib, 0f);
            Vector2 ahead = TerrainUtility.EvaluateTributaryXZ(trib, 0.04f);
            Vector2 fwd = (ahead - src).normalized;
            Vector2 right = new Vector2(fwd.y, -fwd.x);

            // U-shaped rocky spring grotto: (forwardOffset, rightOffset, minScale, maxScale, sinkY)
            (float f, float r, float sMin, float sMax, float sink)[] layout = new[]
            {
                // Center headwall boulder hiding the rectangular start of the water ribbon
                (-1.2f,  0.0f, 2.2f, 2.8f, 0.45f),
                (-2.4f, -1.6f, 1.8f, 2.4f, 0.35f),
                (-2.3f,  1.7f, 1.8f, 2.4f, 0.35f),
                // Flanking canyon boulders hugging the spring banks
                ( 0.4f, -2.5f, 1.5f, 2.1f, 0.30f),
                ( 0.5f,  2.6f, 1.5f, 2.1f, 0.30f),
                ( 2.2f, -3.0f, 1.1f, 1.6f, 0.25f),
                ( 2.4f,  3.1f, 1.1f, 1.6f, 0.25f),
                // Smaller mossy/stream rocks along the emergence & rim
                ( 0.1f, -0.9f, 0.85f, 1.25f, 0.22f),
                ( 0.2f,  1.0f, 0.85f, 1.25f, 0.22f),
                ( 4.2f, -2.6f, 0.75f, 1.15f, 0.20f),
                ( 4.5f,  2.7f, 0.75f, 1.15f, 0.20f),
                (-3.5f,  0.2f, 1.3f, 1.9f, 0.35f)
            };

            for (int k = 0; k < layout.Length; k++)
            {
                var slot = layout[k];
                float jitterF = ((float)rng.NextDouble() - 0.5f) * 0.65f;
                float jitterR = ((float)rng.NextDouble() - 0.5f) * 0.65f;
                Vector2 xz = src + fwd * (slot.f + jitterF) + right * (slot.r + jitterR);

                float groundY = terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + terrain.transform.position.y;
                // Keep centerpiece boulders grounded near/above water surface so they visibly bridge the spring.
                float y = Mathf.Max(groundY, TerrainUtility.WaterSurfaceY - 0.35f) - slot.sink;

                GameObject prefab = rockPrefabs[rng.Next(rockPrefabs.Count)];
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
                if (inst == null) inst = Object.Instantiate(prefab, group.transform);

                inst.name = $"SpringBoulder_{k + 1:00}";
                inst.transform.position = new Vector3(xz.x, y, xz.y);
                float yaw = (float)rng.NextDouble() * 360f;
                float tiltX = ((float)rng.NextDouble() - 0.5f) * 14f;
                float tiltZ = ((float)rng.NextDouble() - 0.5f) * 14f;
                inst.transform.rotation = Quaternion.Euler(tiltX, yaw, tiltZ);

                float s = Mathf.Lerp(slot.sMin, slot.sMax, (float)rng.NextDouble());
                float sy = s * Mathf.Lerp(0.82f, 1.15f, (float)rng.NextDouble());
                inst.transform.localScale = new Vector3(s, sy, s);

                // Keep spring rocks purely decorative so units & camera aren't snagged awkwardly.
                EditorUtility.SetDirty(inst);
                totalPlaced++;
            }

            EditorUtility.SetDirty(group);
        }

        return totalPlaced;
    }

    private static List<GameObject> LoadJermesaRockPrefabs()
    {
        List<GameObject> list = new List<GameObject>();
        string folder = "Assets/Mountain Terrain rocks and tree/Prefab";
        if (!AssetDatabase.IsValidFolder(folder)) return list;

        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { folder });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (path.ToLowerInvariant().Contains("rock"))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) list.Add(prefab);
            }
        }
        return list;
    }

    private static Mesh BuildMainRiverRibbonMesh(float minZ, float maxZ, int lengthSegs, int widthSegs, float halfWidth, float waterY)
    {
        int rows = lengthSegs + 1;
        int cols = widthSegs + 1;
        Vector3[] verts = new Vector3[rows * cols];
        Vector2[] uvs = new Vector2[rows * cols];
        int[] tris = new int[lengthSegs * widthSegs * 6];

        float totalLen = maxZ - minZ;
        for (int r = 0; r < rows; r++)
        {
            float tz = (float)r / lengthSegs;
            float wz = Mathf.Lerp(minZ, maxZ, tz);
            float cx = TerrainUtility.GetRiverCenterX(wz);
            float localHalfW = halfWidth + Mathf.Sin(wz * 0.11f + 0.7f) * 0.40f;

            for (int c = 0; c < cols; c++)
            {
                float tx = (float)c / widthSegs;
                float wx = cx + Mathf.Lerp(-localHalfW, localHalfW, tx);
                int idx = r * cols + c;
                verts[idx] = new Vector3(wx, waterY, wz);
                uvs[idx] = new Vector2(tx, (wz - minZ) / Mathf.Max(1f, totalLen) * 18f);
            }
        }

        int ti = 0;
        for (int r = 0; r < lengthSegs; r++)
        {
            for (int c = 0; c < widthSegs; c++)
            {
                int a = r * cols + c;
                int b = a + 1;
                int d = a + cols;
                int e = d + 1;
                tris[ti++] = a; tris[ti++] = d; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = d; tris[ti++] = e;
            }
        }

        Mesh m = new Mesh { name = "RiverWaterMesh" };
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static Mesh BuildTributaryRibbonMesh(in TerrainUtility.TributaryDef trib, int lengthSegs, int widthSegs, float waterY)
    {
        int rows = lengthSegs + 1;
        int cols = widthSegs + 1;
        Vector3[] verts = new Vector3[rows * cols];
        Vector2[] uvs = new Vector2[rows * cols];
        int[] tris = new int[lengthSegs * widthSegs * 6];

        float accumLen = 0f;
        Vector2 prevPt = TerrainUtility.EvaluateTributaryXZ(trib, 0f);

        for (int r = 0; r < rows; r++)
        {
            float t = (float)r / lengthSegs;
            Vector2 pt = TerrainUtility.EvaluateTributaryXZ(trib, t);
            if (r > 0) accumLen += Vector2.Distance(prevPt, pt);
            prevPt = pt;

            Vector2 ptAhead = TerrainUtility.EvaluateTributaryXZ(trib, Mathf.Min(1f, t + 0.015f));
            Vector2 ptBehind = TerrainUtility.EvaluateTributaryXZ(trib, Mathf.Max(0f, t - 0.015f));
            Vector2 tangent = (ptAhead - ptBehind).normalized;
            // In Unity XZ (left-handed Y-up), clockwise 90 deg = (tangent.y, -tangent.x) is RIGHT,
            // so (d - a) x (b - a) = tangent x right = +Y (upward-facing water surface!).
            Vector2 right = new Vector2(tangent.y, -tangent.x);

            float halfW = Mathf.Lerp(trib.SourceHalfWidth, trib.MouthHalfWidth, t) + 2.25f;
            for (int c = 0; c < cols; c++)
            {
                float tx = (float)c / widthSegs;
                Vector2 worldXZ = pt + right * Mathf.Lerp(-halfW, halfW, tx);
                int idx = r * cols + c;
                verts[idx] = new Vector3(worldXZ.x, waterY, worldXZ.y);
                uvs[idx] = new Vector2(tx, accumLen * 0.08f);
            }
        }

        int ti = 0;
        for (int r = 0; r < lengthSegs; r++)
        {
            for (int c = 0; c < widthSegs; c++)
            {
                int a = r * cols + c;
                int b = a + 1;
                int d = a + cols;
                int e = d + 1;
                tris[ti++] = a; tris[ti++] = d; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = d; tris[ti++] = e;
            }
        }

        Mesh m = new Mesh { name = trib.Name + "Mesh" };
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static Mesh SaveMeshAsset(Mesh mesh, string assetPath)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, assetPath);
        return mesh;
    }

    private static void SyncSceneBounds(float halfExtent)
    {
        TacticalMinimapHUD minimap = Object.FindAnyObjectByType<TacticalMinimapHUD>();
        if (minimap != null)
        {
            minimap.worldMinXZ = new Vector2(-halfExtent, -halfExtent);
            minimap.worldMaxXZ = new Vector2(halfExtent, halfExtent);
            EditorUtility.SetDirty(minimap);
        }

        RTSCameraController cam = Object.FindAnyObjectByType<RTSCameraController>();
        if (cam != null)
        {
            SerializedObject so = new SerializedObject(cam);
            SerializedProperty panProp = so.FindProperty("panBoundsHalfExtent");
            if (panProp != null) panProp.floatValue = halfExtent - 20f;
            SerializedProperty zoomProp = so.FindProperty("maxZoom");
            if (zoomProp != null) zoomProp.floatValue = Mathf.Max(125f, halfExtent * 0.56f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cam);
        }

        BuildingPlacer placer = Object.FindAnyObjectByType<BuildingPlacer>();
        if (placer != null)
        {
            SerializedObject so = new SerializedObject(placer);
            SerializedProperty mapProp = so.FindProperty("mapHalfExtent");
            if (mapProp != null) mapProp.floatValue = halfExtent - 20f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(placer);
        }
    }

    private void ApplySlopePaintingOnly()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[TerrainRuleGeneratorTool] No active Terrain found.");
            return;
        }

        Undo.RegisterCompleteObjectUndo(terrain.terrainData, "Slope-Based Terrain Texture Paint");
        int updated = ApplySlopeTextureRules(terrain, null, terrain.transform.position, terrain.terrainData.size);
        EditorUtility.SetDirty(terrain.terrainData);
        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[TerrainRuleGeneratorTool] Updated slope-based splatmap weights across {updated} sloped cell(s) (Layer 3 DirtRoad preserved).");
    }

    private int ApplySlopeTextureRules(Terrain terrain, float[,,] oldAlphasIfResized, Vector3 oldOrigin, Vector3 oldSize)
    {
        TerrainData td = terrain.terrainData;
        int aRes = td.alphamapResolution;
        int layers = td.alphamapLayers;
        if (layers < 3)
        {
            Debug.LogWarning("[TerrainRuleGeneratorTool] Terrain has fewer than 3 layers; run Tools/Graphics/Paint Terrain Biomes first for full 7-layer Yughues blending.");
            return 0;
        }

        float[,,] alphas = td.GetAlphamaps(0, 0, aRes, aRes);
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;

        bool hasRoadLayer = layers > 3;
        bool hasCliffLayer = layers > 4;
        bool hasEarthLayer = layers > 5;
        bool hasDesertLayer = layers > 6;

        int updatedCells = 0;

        for (int zIdx = 0; zIdx < aRes; zIdx++)
        {
            float tz = (zIdx + 0.5f) / aRes;
            float wz = origin.z + tz * size.z;
            float riverCenterX = TerrainUtility.GetRiverCenterX(wz);

            for (int xIdx = 0; xIdx < aRes; xIdx++)
            {
                float tx = (xIdx + 0.5f) / aRes;
                float wx = origin.x + tx * size.x;

                // Preserve painted Layer 3 dirt roads in world coordinates even across a 360m -> 480m resize!
                float roadW = 0f;
                if (hasRoadLayer)
                {
                    if (oldAlphasIfResized != null)
                    {
                        bool insideOld = wx >= oldOrigin.x && wx <= oldOrigin.x + oldSize.x &&
                                         wz >= oldOrigin.z && wz <= oldOrigin.z + oldSize.z;
                        roadW = insideOld ? SampleGridAlphaWorld(oldAlphasIfResized, aRes, oldOrigin, oldSize, wx, wz, 3) : 0f;
                    }
                    else
                    {
                        roadW = Mathf.Clamp01(alphas[zIdx, xIdx, 3]);
                    }
                }

                float avail = Mathf.Max(0f, 1f - roadW);
                if (avail <= 0.01f)
                {
                    for (int l = 0; l < layers; l++) alphas[zIdx, xIdx, l] = (l == 3) ? 1f : 0f;
                    continue;
                }

                float worldY = origin.y + td.GetInterpolatedHeight(tx, tz);
                float slope = td.GetSteepness(tx, tz);

                // Wet pebbles along main river, ponds, and crossable tributary creeks.
                float distRiver = Mathf.Abs(wx - riverCenterX);
                float pondSigned = TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _);
                float shoreNoise = (Mathf.PerlinNoise((wx + 55f) * 0.09f, (wz + 85f) * 0.09f) - 0.5f) * 2.6f;
                float riverPebble = 1f - SmoothStep(_riverHalfWidth - 0.4f, _riverHalfWidth + 6.5f + shoreNoise, distRiver);
                float pondPebble = 1f - SmoothStep(-0.4f, 6.0f + shoreNoise * 0.7f, pondSigned);

                float tribPebble = 0f;
                if (_enableTributaries)
                {
                    float tDist = TerrainUtility.GetNearestTributaryDistance(wx, wz, out float tHalfW, out _);
                    tribPebble = 1f - SmoothStep(tHalfW - 0.3f, tHalfW + 3.2f + shoreNoise * 0.4f, tDist);
                }

                float pebbleW = Mathf.Clamp01(Mathf.Max(Mathf.Max(riverPebble, pondPebble), tribPebble));
                if (worldY < TerrainUtility.WaterSurfaceY + 0.10f)
                {
                    pebbleW = Mathf.Max(pebbleW, 0.92f);
                }
                else if (worldY > TerrainUtility.WaterSurfaceY + 0.25f)
                {
                    pebbleW *= 0.60f;
                }

                float prevGrass = oldAlphasIfResized != null ? 1f : alphas[zIdx, xIdx, 0];
                float prevForest = oldAlphasIfResized != null ? 0f : alphas[zIdx, xIdx, 1];
                float prevEarth = (oldAlphasIfResized == null && hasEarthLayer) ? alphas[zIdx, xIdx, 5] : 0f;
                float prevDesert = (oldAlphasIfResized == null && hasDesertLayer) ? alphas[zIdx, xIdx, 6] : 0f;

                // Slope-driven Earth (medium slope) and Cliff Rock (steep slope).
                float earthRule = SmoothStep(_earthSlopeStart, _earthSlopeFull, slope) * _slopePaintStrength;
                float cliffRule = SmoothStep(_cliffSlopeStart, _cliffSlopeFull, slope) * _slopePaintStrength;

                float dryMask = 1f - pebbleW * 0.75f;
                float cliffW = cliffRule * dryMask;
                float earthSlopeW = earthRule * (1f - cliffW * 0.85f) * dryMask;

                if (cliffW > 0.15f || earthSlopeW > 0.15f) updatedCells++;

                float outCliff = hasCliffLayer ? cliffW : 0f;
                float outEarth = hasEarthLayer ? Mathf.Max(prevEarth * (1f - cliffW * 0.7f), earthSlopeW * 0.78f) : 0f;
                float outForest = Mathf.Max(prevForest * (1f - cliffW * 0.75f), earthSlopeW * (hasEarthLayer ? 0.22f : 0.65f)) * dryMask;
                float outDesert = hasDesertLayer ? prevDesert * (1f - cliffW * 0.65f) * (1f - pebbleW * 0.9f) : 0f;
                if (!hasCliffLayer)
                {
                    outForest = Mathf.Max(outForest, cliffW);
                }

                float nonGrass = outForest + pebbleW + outCliff + outEarth + outDesert;
                float outGrass = Mathf.Max(0f, Mathf.Lerp(prevGrass, Mathf.Max(0.02f, 1f - nonGrass), 0.70f));
                if (cliffW > 0.70f || outDesert > 0.75f)
                {
                    outGrass *= 0.15f;
                }

                float sum = outGrass + outForest + pebbleW + outCliff + outEarth + outDesert;
                if (sum <= 0.0001f)
                {
                    outGrass = 1f;
                    sum = 1f;
                }

                alphas[zIdx, xIdx, 0] = (outGrass / sum) * avail;
                alphas[zIdx, xIdx, 1] = (outForest / sum) * avail;
                alphas[zIdx, xIdx, 2] = (pebbleW / sum) * avail;
                if (hasRoadLayer) alphas[zIdx, xIdx, 3] = roadW;
                if (hasCliffLayer) alphas[zIdx, xIdx, 4] = (outCliff / sum) * avail;
                if (hasEarthLayer) alphas[zIdx, xIdx, 5] = (outEarth / sum) * avail;
                if (hasDesertLayer) alphas[zIdx, xIdx, 6] = (outDesert / sum) * avail;
            }
        }

        td.SetAlphamaps(0, 0, alphas);
        terrain.Flush();
        return updatedCells;
    }

    private struct ProtectedZone
    {
        public Vector2 centerXZ;
        public float flatRadius;
        public float blendRadius;
        public float targetY;
    }

    private List<ProtectedZone> CollectProtectedZones(Terrain terrain)
    {
        List<ProtectedZone> zones = new List<ProtectedZone>
        {
            new ProtectedZone { centerXZ = Player1CampXZ, flatRadius = _campFlatRadius, blendRadius = _campBlendRadius, targetY = 0f },
            new ProtectedZone { centerXZ = Player2CampXZ, flatRadius = _campFlatRadius, blendRadius = _campBlendRadius, targetY = 0f },
            new ProtectedZone { centerXZ = Player3CampXZ, flatRadius = _campFlatRadius, blendRadius = _campBlendRadius, targetY = 0f },
            new ProtectedZone { centerXZ = Player4CampXZ, flatRadius = _campFlatRadius, blendRadius = _campBlendRadius, targetY = 0f }
        };

        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null) continue;
            Vector3 p = lm.transform.position;
            float groundY = TerrainUtility.SampleHeight(p);
            bool isBridge = lm.gameObject.name.ToLowerInvariant().Contains("bridge");

            zones.Add(new ProtectedZone
            {
                centerXZ = new Vector2(p.x, p.z),
                flatRadius = isBridge ? 8f : 7f,
                blendRadius = isBridge ? 18f : 16f,
                targetY = isBridge ? 0.15f : Mathf.Max(0f, groundY)
            });
        }

        return zones;
    }

    private static float SampleGridHeightWorld(float[,] heights, int res, Vector3 origin, Vector3 size, float wx, float wz)
    {
        float tx = Mathf.Clamp01((wx - origin.x) / size.x);
        float tz = Mathf.Clamp01((wz - origin.z) / size.z);
        float fx = tx * (res - 1);
        float fz = tz * (res - 1);
        int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, res - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, res - 1);
        int x1 = Mathf.Min(x0 + 1, res - 1);
        int z1 = Mathf.Min(z0 + 1, res - 1);
        float dx = fx - x0;
        float dz = fz - z0;

        float h00 = heights[z0, x0];
        float h10 = heights[z0, x1];
        float h01 = heights[z1, x0];
        float h11 = heights[z1, x1];
        float h = Mathf.Lerp(Mathf.Lerp(h00, h10, dx), Mathf.Lerp(h01, h11, dx), dz);
        return origin.y + h * size.y;
    }

    private static float SampleGridAlphaWorld(float[,,] alphas, int res, Vector3 origin, Vector3 size, float wx, float wz, int layer)
    {
        float tx = Mathf.Clamp01((wx - origin.x) / size.x);
        float tz = Mathf.Clamp01((wz - origin.z) / size.z);
        int ax = Mathf.Clamp(Mathf.RoundToInt(tx * (res - 1)), 0, res - 1);
        int az = Mathf.Clamp(Mathf.RoundToInt(tz * (res - 1)), 0, res - 1);
        return alphas[az, ax, layer];
    }

    private static int SnapSceneObjectsToTerrain(Terrain terrain)
    {
        int snapped = 0;

        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null) continue;
            Transform t = nodes[i].transform;
            Vector3 pos = t.position;
            bool moved = false;

            // Nudge any tree/rock/vein that sits underwater in a newly carved tributary onto the dry creek bank.
            float tDist = TerrainUtility.GetNearestTributaryDistance(pos.x, pos.z, out float tHalfW, out _);
            if (tDist < tHalfW + 1.6f)
            {
                // Step perpendicular/outward until dry.
                float bestAngle = 0f;
                float bestY = -999f;
                for (int a = 0; a < 8; a++)
                {
                    float rad = a * (Mathf.PI * 0.25f);
                    Vector3 cand = pos + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * (tHalfW + 3.2f);
                    float cy = terrain.SampleHeight(cand) + terrain.transform.position.y;
                    if (cy > bestY)
                    {
                        bestY = cy;
                        bestAngle = rad;
                    }
                }
                pos += new Vector3(Mathf.Cos(bestAngle), 0f, Mathf.Sin(bestAngle)) * (tHalfW + 3.2f);
                moved = true;
            }

            float groundY = terrain.SampleHeight(pos) + terrain.transform.position.y;
            if (moved || Mathf.Abs(pos.y - groundY) > 0.02f)
            {
                Undo.RecordObject(t, "Snap Resource Node to Terrain");
                pos.y = groundY;
                t.position = pos;
                EditorUtility.SetDirty(t);
                snapped++;
            }
        }

        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] == null) continue;
            string lower = landmarks[i].gameObject.name.ToLowerInvariant();
            if (lower.Contains("bridge")) continue;

            Transform t = landmarks[i].transform;
            Vector3 pos = t.position;
            float groundY = terrain.SampleHeight(pos) + terrain.transform.position.y;
            if (Mathf.Abs(pos.y - groundY) > 0.02f)
            {
                Undo.RecordObject(t, "Snap Building to Terrain");
                pos.y = groundY;
                t.position = pos;
                EditorUtility.SetDirty(t);
                snapped++;
            }
        }

        return snapped;
    }

    private static void SmoothCampTransitionSeams(float[,] heights, int res, Vector3 origin, Vector3 size)
    {
        float[,] copy = new float[res, res];
        for (int pass = 0; pass < 3; pass++)
        {
            System.Array.Copy(heights, copy, heights.Length);
            for (int z = 1; z < res - 1; z++)
            {
                float wz = origin.z + ((float)z / (res - 1)) * size.z;
                for (int x = 1; x < res - 1; x++)
                {
                    float wx = origin.x + ((float)x / (res - 1)) * size.x;
                    Vector2 p = new Vector2(wx, wz);

                    // Smooth generously in the 24m..95m ring around P1 & P2 bases (skipping carved water beds).
                    float d1 = Vector2.Distance(p, Player1CampXZ);
                    float d2 = Vector2.Distance(p, Player2CampXZ);
                    float dCamp = Mathf.Min(d1, d2);
                    if (dCamp < 22f || dCamp > 95f) continue;

                    float worldY = origin.y + copy[z, x] * size.y;
                    if (worldY < TerrainUtility.WaterSurfaceY + 0.10f) continue;

                    float avg = (copy[z, x] * 4f + copy[z - 1, x] + copy[z + 1, x] + copy[z, x - 1] + copy[z, x + 1]) * 0.125f;
                    heights[z, x] = avg;
                }
            }
        }
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        if (Mathf.Approximately(edge0, edge1)) return x < edge0 ? 0f : 1f;
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
#endif
