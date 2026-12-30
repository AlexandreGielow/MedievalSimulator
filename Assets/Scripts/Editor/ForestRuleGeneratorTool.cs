#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Part 3 of World-Building Architecture: Rule-Based Forest Edge Softening & Variation.
/// Menu: Tools/World/Apply Natural Forest Rules
///
/// Implements Coding Quests' rule-based forest placement architecture:
/// 1. Jittered grid-based minimum spacing (spatial hash) so big trees never clip into each other.
/// 2. Strict exclusions: main river, organic ponds, 3 crossable tributaries, Layer 3 dirt roads,
///    steep cliff slopes, NW/SE desert sand, P1/P2 camp clearings, existing buildings, and ore/rock nodes.
/// 3. Feathered forest edges: multi-octave noise density field with SmoothStep falloff so dense
///    woodlands thin gradually into open meadows with occasional lone trees, plus riparian willows
///    near streams and highland spruces on elevated plateaus.
/// 4. Organic variation: random Y rotation (0-360Â°), subtle scale (0.85-1.20x), gentle trunk lean,
///    and GPU-instancing-safe subtle foliage tint variation via TreeTintHook.
/// 5. Every placed tree has HarvestableTree (HarvestableNode), CapsuleCollider, NavMeshObstacle,
///    stumpPrefab, and SaveableEntity. Idempotent under [Environment]/NaturalRuleForest.
/// </summary>
public class ForestRuleGeneratorTool : EditorWindow
{
    private const string NaturalForestGroupName = "NaturalRuleForest";
    private const string StumpPrefabPath = "Assets/Prefabs/World/TreeStump.prefab";

    private static readonly string[] BroadleafPool =
    {
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 4.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 5.prefab"
    };

    private static readonly string[] HighlandConiferPool =
    {
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 4.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 5.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 3.prefab"
    };

    private static readonly string[] RiparianWillowPool =
    {
        "Assets/Realistic Tree/Prefabs/URP/Weeping Willow/Weeping_Willow 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Weeping Willow/Weeping_Willow 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Weeping Willow/Weeping_Willow 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 1.prefab"
    };

    // Subtle medieval woodland foliage tint palette (warm olive, lush forest, sunlit sage, deep pine)
    private static readonly Color[] FoliageTintPalette =
    {
        new Color(1.00f, 1.00f, 1.00f, 1f),
        new Color(0.95f, 1.03f, 0.90f, 1f),
        new Color(1.05f, 0.98f, 0.87f, 1f),
        new Color(0.90f, 0.97f, 0.92f, 1f),
        new Color(1.03f, 1.02f, 0.93f, 1f)
    };

    private static readonly Vector2 Player1CampXZ = new Vector2(-130f, -126f);
    private static readonly Vector2 Player2CampXZ = new Vector2(130f, 126f);

    // --- Parameters ---
    private int _seed = 4207;
    private float _gridCellSize = 4.8f;
    private float _coreTreeSpacing = 3.6f;
    private float _minTreeSpacing = 5.4f;
    private float _maxSlopeDegrees = 24.0f;
    private float _campClearRadius = 30.0f;
    private float _forestNoiseScale = 0.0125f;
    private float _forestCoreThreshold = 0.50f;
    private float _forestEdgeThreshold = 0.34f;
    private float _loneMeadowTreeChance = 0.04f;
    private float _minScale = 0.85f;
    private float _maxScale = 1.22f;
    private int _maxRuleTrees = 1150;
    private bool _applyTintToExistingTrees = true;
    private bool _pruneClippingExistingTrees = true;
    private bool _snapAllSceneObjects = true;
    private bool _rebuildGrassAndNavMesh = true;

    private Vector2 _scrollPos;

    [MenuItem("Tools/World/Apply Natural Forest Rules")]
    public static void ShowWindow()
    {
        ForestRuleGeneratorTool win = GetWindow<ForestRuleGeneratorTool>("Natural Forest Rules");
        win.minSize = new Vector2(380f, 520f);
        win.Show();
    }

    [MenuItem("Tools/World/Quick Apply Natural Forest Rules (Default)")]
    public static void QuickApplyDefault()
    {
        ForestRuleGeneratorTool temp = CreateInstance<ForestRuleGeneratorTool>();
        try
        {
            temp.ApplyForestRules();
        }
        finally
        {
            DestroyImmediate(temp);
        }
    }

    private void OnGUI()
    {
        _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

        EditorGUILayout.LabelField("Rule-Based Forest Edge Softening & Variation", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Scatters & refines natural medieval forests across the 480x480m valley using jittered grid spacing, " +
            "strict river/tributary/road/slope/camp exclusions, feathered noise edges with lone meadow trees, " +
            "species ecology (willows near water, spruce on highlands), and GPU-instanced tint variation.\n" +
            "Every placed tree includes HarvestableTree (HarvestableNode), Collider, NavMeshObstacle, and SaveableEntity.",
            MessageType.Info);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("1. Seed & Grid Spacing", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        _seed = EditorGUILayout.IntField("Forest Seed", _seed);
        if (GUILayout.Button("Random", GUILayout.Width(72f)))
        {
            _seed = Random.Range(1, 999999);
        }
        EditorGUILayout.EndHorizontal();

        _gridCellSize = EditorGUILayout.Slider("Grid Cell Size (m)", _gridCellSize, 3.8f, 10.0f);
        _coreTreeSpacing = EditorGUILayout.Slider("Dense Core Spacing (m)", _coreTreeSpacing, 2.8f, 6.0f);
        _minTreeSpacing = EditorGUILayout.Slider("Edge / Meadow Spacing (m)", _minTreeSpacing, 4.0f, 9.0f);
        _maxRuleTrees = EditorGUILayout.IntSlider("Max Rule-Placed Trees", _maxRuleTrees, 200, 1800);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("2. Exclusions & Clearings", EditorStyles.boldLabel);
        _maxSlopeDegrees = EditorGUILayout.Slider("Max Tree Slope (deg)", _maxSlopeDegrees, 12f, 32f);
        _campClearRadius = EditorGUILayout.Slider("Camp Clearing Radius (m)", _campClearRadius, 22f, 45f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("3. Feathered Forest Edges", EditorStyles.boldLabel);
        _forestNoiseScale = EditorGUILayout.Slider("Forest Cluster Scale", _forestNoiseScale, 0.006f, 0.024f);
        _forestCoreThreshold = EditorGUILayout.Slider("Dense Core Threshold", _forestCoreThreshold, 0.45f, 0.72f);
        _forestEdgeThreshold = EditorGUILayout.Slider("Feathered Edge Threshold", _forestEdgeThreshold, 0.20f, 0.50f);
        _loneMeadowTreeChance = EditorGUILayout.Slider("Lone Meadow Tree Chance", _loneMeadowTreeChance, 0.0f, 0.12f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("4. Organic Variation & Cleanup", EditorStyles.boldLabel);
        _minScale = EditorGUILayout.Slider("Min Scale Multiplier", _minScale, 0.70f, 1.00f);
        _maxScale = EditorGUILayout.Slider("Max Scale Multiplier", _maxScale, 1.05f, 1.40f);
        _applyTintToExistingTrees = EditorGUILayout.Toggle("Add Subtle Tint to Existing Trees", _applyTintToExistingTrees);
        _pruneClippingExistingTrees = EditorGUILayout.Toggle("Remove Clipping/Underwater Trees", _pruneClippingExistingTrees);
        _snapAllSceneObjects = EditorGUILayout.Toggle("Ground All Floating Scene Objects", _snapAllSceneObjects);
        _rebuildGrassAndNavMesh = EditorGUILayout.Toggle("Rebuild Grass & NavMesh", _rebuildGrassAndNavMesh);

        EditorGUILayout.Space(12f);
        GUI.backgroundColor = new Color(0.38f, 0.78f, 0.46f);
        if (GUILayout.Button("Apply Natural Forest Rules", GUILayout.Height(36f)))
        {
            ApplyForestRules();
        }
        GUI.backgroundColor = Color.white;

        EditorGUILayout.EndScrollView();
    }

    public void ApplyForestRules()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[ForestRuleGeneratorTool] No active Terrain found in the scene.");
            return;
        }

        List<GameObject> broadleafPrefabs = LoadPrefabs(BroadleafPool);
        List<GameObject> highlandPrefabs = LoadPrefabs(HighlandConiferPool);
        List<GameObject> riparianPrefabs = LoadPrefabs(RiparianWillowPool);
        if (broadleafPrefabs.Count == 0 && highlandPrefabs.Count == 0)
        {
            Debug.LogError("[ForestRuleGeneratorTool] No tree prefabs found under Assets/Realistic Tree/Prefabs/URP/.");
            return;
        }

        GameObject stumpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StumpPrefabPath);

        // 1. Replace previous NaturalRuleForest group cleanly for full idempotency.
        GameObject envGo = GameObject.Find("[Environment]") ?? new GameObject("[Environment]");
        Transform existingGroup = envGo.transform.Find(NaturalForestGroupName);
        if (existingGroup != null)
        {
            Undo.DestroyObjectImmediate(existingGroup.gameObject);
        }

        GameObject forestGroup = new GameObject(NaturalForestGroupName);
        Undo.RegisterCreatedObjectUndo(forestGroup, "Create NaturalRuleForest");
        forestGroup.transform.SetParent(envGo.transform, false);

        // 2. Build spatial hash of existing scene trees, buildings, and non-tree resource nodes.
        TerrainData td = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;
        float halfX = size.x * 0.5f - 8f;
        float halfZ = size.z * 0.5f - 8f;

        SpatialGrid2D treeGrid = new SpatialGrid2D(_minTreeSpacing);
        List<Vector2> buildingPositions = new List<Vector2>();
        List<Vector2> nonTreeResourcePositions = new List<Vector2>();

        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] == null) continue;
            Vector3 p = landmarks[i].transform.position;
            buildingPositions.Add(new Vector2(p.x, p.z));
        }

        System.Random rng = new System.Random(_seed);
        int prunedExisting = 0;
        int tintedExisting = 0;

        HarvestableNode[] existingNodes = Object.FindObjectsByType<HarvestableNode>();
        for (int i = 0; i < existingNodes.Length; i++)
        {
            HarvestableNode node = existingNodes[i];
            if (node == null) continue;
            Vector3 p = node.transform.position;
            Vector2 xz = new Vector2(p.x, p.z);

            if (node.resourceType != ResourceType.Wood)
            {
                nonTreeResourcePositions.Add(xz);
                continue;
            }

            // Optionally prune clipping, underwater, or road-blocking existing trees (keep player-planted saplings).
            if (_pruneClippingExistingTrees && node.GetComponent<PlantableTreeGrowth>() == null)
            {
                bool underwater = IsInWaterExclusion(p.x, p.z, p.y);
                bool onRoad = TerrainUtility.SampleLayerWeight(p, 3) > 0.16f;
                bool clipsOther = treeGrid.HasNeighborWithin(xz, _minTreeSpacing * 0.72f);
                if (underwater || onRoad || clipsOther)
                {
                    Undo.DestroyObjectImmediate(node.gameObject);
                    prunedExisting++;
                    continue;
                }
            }

            treeGrid.Insert(xz);

            // Apply subtle GPU-instanced foliage tint variation to existing scene trees too.
            if (_applyTintToExistingTrees)
            {
                TreeTintHook hook = node.GetComponent<TreeTintHook>();
                if (hook == null) hook = Undo.AddComponent<TreeTintHook>(node.gameObject);
                hook.tintMultiplier = FoliageTintPalette[rng.Next(FoliageTintPalette.Length)];
                hook.ApplyTint();
                EditorUtility.SetDirty(node.gameObject);
                tintedExisting++;
            }
        }

        // 3. Generate jittered grid candidate positions across the 480x480m valley.
        Vector2 noiseOff1 = new Vector2((float)rng.NextDouble() * 1500f - 750f, (float)rng.NextDouble() * 1500f - 750f);
        Vector2 noiseOff2 = new Vector2((float)rng.NextDouble() * 1500f - 750f, (float)rng.NextDouble() * 1500f - 750f);

        List<Vector2> candidates = new List<Vector2>();
        float jitter = _gridCellSize * 0.36f;
        for (float z = -halfZ; z <= halfZ; z += _gridCellSize)
        {
            for (float x = -halfX; x <= halfX; x += _gridCellSize)
            {
                float cx = x + ((float)rng.NextDouble() * 2f - 1f) * jitter;
                float cz = z + ((float)rng.NextDouble() * 2f - 1f) * jitter;
                if (Mathf.Abs(cx) <= halfX && Mathf.Abs(cz) <= halfZ)
                {
                    candidates.Add(new Vector2(cx, cz));
                }
            }
        }

        // Shuffle candidates deterministically so tree cap distributes evenly across all quadrants.
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            Vector2 tmp = candidates[i];
            candidates[i] = candidates[j];
            candidates[j] = tmp;
        }

        int placedCore = 0;
        int placedEdge = 0;
        int placedLone = 0;

        for (int i = 0; i < candidates.Count && (placedCore + placedEdge + placedLone) < _maxRuleTrees; i++)
        {
            Vector2 pt = candidates[i];
            float wx = pt.x;
            float wz = pt.y;

            // --- Rule 1: Camp clearings ---
            if (Vector2.Distance(pt, Player1CampXZ) < _campClearRadius) continue;
            if (Vector2.Distance(pt, Player2CampXZ) < _campClearRadius) continue;

            // --- Rule 2: Height, water, tributary & slope exclusions ---
            float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + origin.y;
            if (IsInWaterExclusion(wx, wz, wy)) continue;

            float nx = Mathf.Clamp01((wx - origin.x) / size.x);
            float nz = Mathf.Clamp01((wz - origin.z) / size.z);
            float slope = td.GetSteepness(nx, nz);
            if (slope > _maxSlopeDegrees) continue;

            // --- Rule 3: Dirt road (Layer 3) & Desert sand (Layer 6) exclusions ---
            Vector3 worldPos = new Vector3(wx, wy, wz);
            if (TerrainUtility.SampleLayerWeight(worldPos, 3) > 0.12f) continue;
            if (td.alphamapLayers > 6 && TerrainUtility.SampleLayerWeight(worldPos, 6) > 0.35f) continue;

            // --- Rule 4: Feathered Forest Edge Noise Field (evaluated before spacing so dense cores pack tightly!) ---
            float nLarge = Mathf.PerlinNoise((wx + noiseOff1.x) * _forestNoiseScale, (wz + noiseOff1.y) * _forestNoiseScale);
            float nDetail = Mathf.PerlinNoise((wx + noiseOff2.x) * (_forestNoiseScale * 2.6f), (wz + noiseOff2.y) * (_forestNoiseScale * 2.6f));
            float density = nLarge * 0.72f + nDetail * 0.28f;

            // Gentle woodland boost around outer valley ring & mid-hills (leaving open meadows near camps/river flats).
            float campRingBoost = SmoothStep(_campClearRadius, _campClearRadius + 24f, Mathf.Min(Vector2.Distance(pt, Player1CampXZ), Vector2.Distance(pt, Player2CampXZ)));
            density *= Mathf.Lerp(0.68f, 1.12f, campRingBoost);

            float spawnProb;
            float requiredSpacing;
            bool isEdgeTree = false;
            bool isLoneTree = false;

            if (density >= _forestCoreThreshold)
            {
                // Concentrated dense forest interior: tighter spacing & very high canopy density!
                spawnProb = 0.94f;
                requiredSpacing = _coreTreeSpacing;
            }
            else if (density >= _forestEdgeThreshold)
            {
                // Feathered transition boundary: gradually thins out & widens spacing into open meadow
                float edgeT = SmoothStep(_forestEdgeThreshold, _forestCoreThreshold, density);
                spawnProb = Mathf.Lerp(0.12f, 0.84f, edgeT);
                requiredSpacing = Mathf.Lerp(_minTreeSpacing, _coreTreeSpacing, edgeT);
                isEdgeTree = true;
            }
            else
            {
                // Open meadow: occasional picturesque lone tree
                spawnProb = _loneMeadowTreeChance;
                requiredSpacing = _minTreeSpacing * 1.15f;
                isLoneTree = true;
            }

            if ((float)rng.NextDouble() > spawnProb) continue;

            // --- Rule 5: Grid-based minimum spacing (buildings, rocks/veins, other trees) ---
            if (HasPointWithin(buildingPositions, pt, 7.5f)) continue;
            if (HasPointWithin(nonTreeResourcePositions, pt, 4.6f)) continue;
            if (treeGrid.HasNeighborWithin(pt, requiredSpacing)) continue;

            // --- Rule 6: Ecological Species Selection ---
            float riverDist = Mathf.Abs(wx - TerrainUtility.GetRiverCenterX(wz));
            float tribDist = TerrainUtility.GetNearestTributaryDistance(wx, wz, out float tribHalfW, out _);
            bool nearWaterBank = (riverDist < 14.5f) || (tribDist < tribHalfW + 8.5f);
            bool isHighland = wy > 6.5f;

            GameObject chosenPrefab;
            if (nearWaterBank && riparianPrefabs.Count > 0 && rng.NextDouble() < 0.68)
            {
                chosenPrefab = riparianPrefabs[rng.Next(riparianPrefabs.Count)];
            }
            else if (isHighland && highlandPrefabs.Count > 0 && rng.NextDouble() < 0.78)
            {
                chosenPrefab = highlandPrefabs[rng.Next(highlandPrefabs.Count)];
            }
            else if (broadleafPrefabs.Count > 0)
            {
                chosenPrefab = broadleafPrefabs[rng.Next(broadleafPrefabs.Count)];
            }
            else
            {
                chosenPrefab = highlandPrefabs[rng.Next(highlandPrefabs.Count)];
            }

            // --- Rule 7: Organic Scale, Rotation & Foliage Tint Variation ---
            float scaleMult = Mathf.Lerp(_minScale, _maxScale, (float)rng.NextDouble());
            // Edge trees tend slightly younger/smaller so the canopy silhouette feathers down gently into meadows.
            if (isEdgeTree) scaleMult *= Mathf.Lerp(0.84f, 1.00f, (float)rng.NextDouble());

            float targetHeight = 9.0f * scaleMult;
            float yaw = (float)(rng.NextDouble() * 360.0);
            float leanX = ((float)rng.NextDouble() - 0.5f) * 4.5f;
            float leanZ = ((float)rng.NextDouble() - 0.5f) * 4.5f;
            Color tint = FoliageTintPalette[rng.Next(FoliageTintPalette.Length)];

            int totalIndex = placedCore + placedEdge + placedLone + 1;
            if (SpawnRuleTree(forestGroup.transform, $"RuleTree_{totalIndex:000}", worldPos, chosenPrefab, targetHeight, yaw, leanX, leanZ, tint, stumpPrefab))
            {
                treeGrid.Insert(pt);
                if (isLoneTree) placedLone++;
                else if (isEdgeTree) placedEdge++;
                else placedCore++;
            }
        }

        // 4. Ground all floating scene objects (scenic rocks, props, bushes, buildings, units, camps).
        int groundedObjects = _snapAllSceneObjects ? SnapAllSceneObjectsToTerrain(terrain) : 0;

        // 5. Rebuild GrassSpawner & NavMesh so new feathered forests carve cleanly and grass clears trunks.
        int navRebaked = 0;
        if (_rebuildGrassAndNavMesh)
        {
            GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
            if (grass != null)
            {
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
                    navRebaked++;
                }
            }
        }

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        int totalPlaced = placedCore + placedEdge + placedLone;
        Debug.Log(
            $"[ForestRuleGeneratorTool] Applied Natural Forest Rules (seed={_seed}) | " +
            $"Placed={totalPlaced} (Core={placedCore}, FeatheredEdge={placedEdge}, LoneMeadow={placedLone}) | " +
            $"PrunedClipping/Wet={prunedExisting}, TintedExisting={tintedExisting}, GroundedFloatingObjects={groundedObjects}, NavMeshesRebaked={navRebaked}.");
    }

    [MenuItem("Tools/World/Snap All Scene Objects To Terrain")]
    public static void SnapAllSceneObjectsMenu()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[ForestRuleGeneratorTool] No active Terrain found.");
            return;
        }

        int grounded = SnapAllSceneObjectsToTerrain(terrain);
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }
        Debug.Log($"[ForestRuleGeneratorTool] Grounded {grounded} floating scene object(s) cleanly onto terrain.");
    }

    /// <summary>
    /// Grounds ALL misplaced/floating scene objects (scenic rocks, bushes, props, resources,
    /// buildings, villagers, enemies, and EnemySpawnCamp) cleanly onto the current Terrain surface.
    /// Uses renderer bounds.min.y for scenic rocks/props so nothing hovers or floats on slopes.
    /// </summary>
    public static int SnapAllSceneObjectsToTerrain(Terrain terrain)
    {
        if (terrain == null || terrain.terrainData == null) return 0;

        int grounded = 0;
        Vector3 origin = terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        HashSet<Transform> snappedRoots = new HashSet<Transform>();

        // 1. Snap all HarvestableNode, LandmarkInfo, RTSVillager, EnemyUnit roots directly to groundY.
        void SnapRoot(Transform t, float sink = 0f)
        {
            if (t == null || snappedRoots.Contains(t)) return;
            string lower = t.name.ToLowerInvariant();
            if (lower.Contains("bridge") || lower.Contains("water") || lower.Contains("fish")) return;

            Vector3 p = t.position;
            if (p.x < origin.x || p.x > origin.x + size.x || p.z < origin.z || p.z > origin.z + size.z) return;

            float groundY = terrain.SampleHeight(p) + origin.y - sink;
            if (Mathf.Abs(p.y - groundY) > 0.03f)
            {
                Undo.RecordObject(t, "Ground Scene Object");
                p.y = groundY;
                t.position = p;
                EditorUtility.SetDirty(t);
                grounded++;
            }
            snappedRoots.Add(t);
        }

        foreach (var n in Object.FindObjectsByType<HarvestableNode>())
            if (n != null) SnapRoot(n.transform, 0f);
        foreach (var lm in Object.FindObjectsByType<LandmarkInfo>())
            if (lm != null) SnapRoot(lm.transform, 0f);
        foreach (var v in Object.FindObjectsByType<RTSVillager>())
            if (v != null) SnapRoot(v.transform, 0f);
        foreach (var e in Object.FindObjectsByType<EnemyUnit>())
            if (e != null) SnapRoot(e.transform, 0f);

        GameObject enemyCamp = GameObject.Find("EnemySpawnCamp");
        if (enemyCamp != null) SnapRoot(enemyCamp.transform, 0f);

        // 2. Snap all decorative / scenic environment objects (rocks, boulders, reeds, bushes, flowers, props)
        //    under [Environment] or root scene that have Renderers and aren't water/sky/border/fog/smoke/children.
        GameObject envGo = GameObject.Find("[Environment]");
        if (envGo != null)
        {
            Transform[] children = envGo.GetComponentsInChildren<Transform>(false);
            for (int i = 0; i < children.Length; i++)
            {
                Transform t = children[i];
                if (t == null || t == envGo.transform || snappedRoots.Contains(t)) continue;

                // Skip anything inside an already-snapped root or inside excluded environment groups.
                if (IsInsideExcludedEnvGroup(t, envGo.transform, snappedRoots)) continue;

                // Only snap leaf-level or prop-root objects that own renderers (e.g., rock_set_*, Bush_*, Flower_*).
                bool hasDirectRenderer = t.GetComponent<Renderer>() != null;
                bool isPrefabRoot = PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject);
                if (!hasDirectRenderer && !isPrefabRoot) continue;
                if (t.GetComponentInChildren<Renderer>(false) == null) continue;

                Vector3 p = t.position;
                if (p.x < origin.x || p.x > origin.x + size.x || p.z < origin.z || p.z > origin.z + size.z) continue;

                Bounds b = ComputeVisualBounds(t.gameObject);
                float groundY = terrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + origin.y;

                // Sink scenic rocks/boulders slightly (-0.25m) so sloped terrain never exposes bottom edges.
                string lower = t.name.ToLowerInvariant();
                float sink = (lower.Contains("rock") || lower.Contains("boulder") || lower.Contains("stone")) ? 0.25f : 0.05f;
                float deltaY = (groundY - sink) - b.min.y;

                if (Mathf.Abs(deltaY) > 0.06f)
                {
                    Undo.RecordObject(t, "Ground Scenic Prop");
                    t.position = new Vector3(p.x, p.y + deltaY, p.z);
                    EditorUtility.SetDirty(t);
                    grounded++;
                }
                snappedRoots.Add(t);
            }
        }

        return grounded;
    }

    private static bool IsInsideExcludedEnvGroup(Transform t, Transform envRoot, HashSet<Transform> snappedRoots)
    {
        Transform cur = t;
        while (cur != null && cur != envRoot)
        {
            if (cur != t && snappedRoots.Contains(cur)) return true;
            string n = cur.name.ToLowerInvariant();
            if (n.Contains("water") || n.Contains("river") && !n.Contains("springrocks") ||
                n.Contains("pond") || n.Contains("fish") || n.Contains("skirt") ||
                n.Contains("border") || n.Contains("fog") || n.Contains("grass") ||
                n.Contains("smoke") || n.Contains("cloud") || n.Contains("sky") ||
                n.Contains("light") || n.Contains("camera") || n.Contains("navblocker"))
            {
                return true;
            }
            cur = cur.parent;
        }
        return false;
    }

    private static bool IsInWaterExclusion(float wx, float wz, float wy)
    {
        if (wy < TerrainUtility.WaterSurfaceY + 0.35f) return true;
        float distRiver = Mathf.Abs(wx - TerrainUtility.GetRiverCenterX(wz));
        if (distRiver < 7.2f) return true;

        float pondSigned = TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _);
        if (pondSigned < 4.5f) return true;

        float tribDist = TerrainUtility.GetNearestTributaryDistance(wx, wz, out float tribHalfW, out _);
        if (tribDist < tribHalfW + 3.2f) return true;

        return false;
    }

    private static bool SpawnRuleTree(
        Transform parent,
        string treeName,
        Vector3 worldPos,
        GameObject treePrefab,
        float targetHeight,
        float yaw,
        float leanX,
        float leanZ,
        Color tint,
        GameObject stumpPrefab)
    {
        if (treePrefab == null) return false;

        GameObject root = new GameObject(treeName);
        root.transform.SetParent(parent, false);
        root.transform.position = worldPos;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, root.transform);
        if (visual == null) visual = Object.Instantiate(treePrefab, root.transform);
        if (PrefabUtility.IsPartOfAnyPrefab(visual))
        {
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        visual.name = $"Visual_{treePrefab.name}";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.Euler(leanX, yaw, leanZ);
        visual.transform.localScale = Vector3.one;

        foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }
        foreach (ParticleSystem ps in visual.GetComponentsInChildren<ParticleSystem>(true))
        {
            Object.DestroyImmediate(ps.gameObject);
        }

        Bounds rawBounds = ComputeVisualBounds(visual);
        float rawHeight = Mathf.Max(0.5f, rawBounds.size.y);
        float scaleFactor = targetHeight / rawHeight;
        visual.transform.localScale = Vector3.one * scaleFactor;

        Bounds scaledBounds = ComputeVisualBounds(visual);
        float yOffset = (root.transform.position.y - scaledBounds.min.y) - 0.14f;
        visual.transform.localPosition = new Vector3(0f, yOffset, 0f);

        CapsuleCollider col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, Mathf.Clamp(targetHeight * 0.38f, 2.2f, 4.5f), 0f);
        col.radius = 0.68f;
        col.height = Mathf.Clamp(targetHeight * 0.78f, 4.5f, 9.2f);

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Capsule;
        obs.center = new Vector3(0f, 1.5f, 0f);
        obs.radius = 0.48f;
        obs.height = 3.0f;
        obs.carving = true;

        HarvestableTree tree = root.AddComponent<HarvestableTree>();
        tree.resourceType = ResourceType.Wood;
        tree.requiredSkill = SkillType.Woodcutting;
        float tYield = Mathf.InverseLerp(7.2f, 11.5f, targetHeight);
        tree.remainingYield = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(8f, 14f, tYield)), 8, 14);
        tree.stumpPrefab = stumpPrefab;

        TreeTintHook tintHook = root.AddComponent<TreeTintHook>();
        tintHook.tintMultiplier = tint;
        tintHook.ApplyTint();

        SaveableEntity save = root.AddComponent<SaveableEntity>();
        save.EnsureId();

        EditorUtility.SetDirty(root);
        return true;
    }

    private static List<GameObject> LoadPrefabs(string[] paths)
    {
        List<GameObject> list = new List<GameObject>();
        for (int i = 0; i < paths.Length; i++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (prefab != null) list.Add(prefab);
        }
        return list;
    }

    private static bool HasPointWithin(List<Vector2> pts, Vector2 query, float radius)
    {
        float rSq = radius * radius;
        for (int i = 0; i < pts.Count; i++)
        {
            if ((pts[i] - query).sqrMagnitude < rSq) return true;
        }
        return false;
    }

    private static Bounds ComputeVisualBounds(GameObject target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return new Bounds(target.transform.position, new Vector3(1f, 9f, 1f));
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }
        return b;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        if (Mathf.Approximately(edge0, edge1)) return x < edge0 ? 0f : 1f;
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private sealed class SpatialGrid2D
    {
        private readonly float _cellSize;
        private readonly Dictionary<Vector2Int, List<Vector2>> _cells = new Dictionary<Vector2Int, List<Vector2>>();

        public SpatialGrid2D(float cellSize)
        {
            _cellSize = Mathf.Max(1f, cellSize);
        }

        private Vector2Int Key(Vector2 p) => new Vector2Int(Mathf.FloorToInt(p.x / _cellSize), Mathf.FloorToInt(p.y / _cellSize));

        public void Insert(Vector2 p)
        {
            Vector2Int k = Key(p);
            if (!_cells.TryGetValue(k, out List<Vector2> list))
            {
                list = new List<Vector2>();
                _cells[k] = list;
            }
            list.Add(p);
        }

        public bool HasNeighborWithin(Vector2 p, float minDist)
        {
            float rSq = minDist * minDist;
            Vector2Int c = Key(p);
            int span = Mathf.CeilToInt(minDist / _cellSize);
            for (int dx = -span; dx <= span; dx++)
            {
                for (int dz = -span; dz <= span; dz++)
                {
                    if (!_cells.TryGetValue(new Vector2Int(c.x + dx, c.y + dz), out List<Vector2> list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if ((list[i] - p).sqrMagnitude < rSq) return true;
                    }
                }
            }
            return false;
        }
    }
}
#endif
