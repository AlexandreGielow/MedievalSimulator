using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Upgrades European Forests - Realistic Trees materials to clean URP Lit
/// (Alpha Clipping + double-sided for foliage, proper normal maps for bark,
/// fallback textures for missing Chestnut leaf maps, GPU Instancing enabled),
/// swaps Tree_1–Tree_7 visuals, and populates rolling hills with additional
/// harvestable forest trees while keeping the village clearing & river corridor open.
/// </summary>
public static class TreeAssetUpgrader
{
    private const string UrpMaterialsRoot = "Assets/Realistic Tree/Source/Materials/URP";

    private static readonly string[] StarterTreePrefabMix =
    {
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 3.prefab"
    };

    private static readonly string[] ForestTreePool =
    {
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 4.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 4.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 5.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 5.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 3.prefab"
    };

    private static readonly string[] RiverbankWillowPool =
    {
        "Assets/Realistic Tree/Prefabs/URP/Weeping Willow/Weeping_Willow 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Weeping Willow/Weeping_Willow 2.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Weeping Willow/Weeping_Willow 3.prefab"
    };

    private static readonly float[] StarterTargetHeights =
    {
        9.4f,  // Tree_1: Ash 1
        10.2f, // Tree_2: Spruce 1
        8.6f,  // Tree_3: Birch 1
        9.2f,  // Tree_4: Chestnut 1
        9.8f,  // Tree_5: Spruce 3
        8.9f,  // Tree_6: Ash 3
        8.2f   // Tree_7: Birch 3
    };

    private static readonly float[] StarterYawRotations = { 18f, 112f, 205f, 287f, 64f, 155f, 330f };

    private const int AdditionalForestTreeTarget = 68;

    [MenuItem("Tools/MedievalSimulator/Upgrade Forest Trees (URP + Scene Swap)")]
    public static void UpgradeAllForestTrees()
    {
        int convertedCount = AuditAndUpgradeTreeMaterials();
        int swappedCount = SwapStarterSceneTrees();
        int addedCount = PopulateAdditionalForestTrees();

        // Rebuild grass so tufts clear around all new trunks and cluster near the forest.
        GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.extraTuftsPerTree = 65;
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        // Rebake NavMeshSurface(s).
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        for (int i = 0; i < surfaces.Length; i++)
        {
            surfaces[i].BuildNavMesh();
            EditorUtility.SetDirty(surfaces[i]);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[TreeAssetUpgrader] Complete: converted {convertedCount} URP Lit materials, upgraded {swappedCount} starter trees, populated {addedCount} additional forest trees (total {swappedCount + addedCount}), rebuilt grass & baked NavMesh.");
    }

    private static int AuditAndUpgradeTreeMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[TreeAssetUpgrader] Could not find 'Universal Render Pipeline/Lit' shader.");
            return 0;
        }

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { UrpMaterialsRoot });
        int converted = 0;

        for (int i = 0; i < matGuids.Length; i++)
        {
            string matPath = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                continue;
            }

            bool isLeafMat = matPath.Contains("/Leaves/") || matPath.Contains("/Falling Leaves/");
            bool isBarkMat = matPath.Contains("/Bark/");

            // Always convert Realistic Tree materials to clean URP Lit so old URP ShaderGraphs
            // never produce black trunks or broken foliage in Unity 7 URP.
            ConvertMaterialToUrpLit(mat, matPath, urpLit, isLeafMat, isBarkMat);
            converted++;
            EditorUtility.SetDirty(mat);
        }

        return converted;
    }

    private static void ConvertMaterialToUrpLit(Material mat, string matPath, Shader urpLit, bool isLeaf, bool isBark)
    {
        Texture mainTex = FindFirstTexture(mat,
            "_BaseMap",
            "_MainTex",
            "Texture2D_bfb8accc76d9413bad4df77aa898cfaf", // Leaves_Optimized_URP
            "Texture2D_cbb76ab1a4654e3198e3497297f67f4f", // Bark_Optimized_URP
            "Texture2D_0849f000bf184f02b7d8759fb31f82fb"  // Secondary albedo slot
        );

        Texture normalTex = FindFirstTexture(mat,
            "_BumpMap",
            "Texture2D_ffdb7414286146bb8d61d59a32adb117", // Leaves normal
            "Texture2D_d7aaffda7b064d9d9ffe55ff95a3957f", // Bark normal
            "Texture2D_5c609ec3bcdf4b7da6b379bbcfeb5608"  // Secondary bark normal
        );

        Color baseTint = Color.white;

        // Resolve missing textures by species/material path (e.g. Chestnut pack omitted Leaf textures).
        ResolveFallbackTextures(matPath, mat.name, isLeaf, isBark, ref mainTex, ref normalTex, ref baseTint);

        float alphaClip = 0.42f;
        if (mat.HasProperty("_Cutoff"))
        {
            float existing = mat.GetFloat("_Cutoff");
            if (existing >= 0.15f && existing <= 0.70f)
            {
                alphaClip = existing;
            }
        }

        mat.shader = urpLit;

        if (mainTex != null)
        {
            mat.SetTexture("_BaseMap", mainTex);
            mat.SetTexture("_MainTex", mainTex);
        }
        else
        {
            Debug.LogWarning($"[TreeAssetUpgrader] Material '{mat.name}' at '{matPath}' still has no albedo texture!");
        }

        mat.SetColor("_BaseColor", baseTint);
        mat.SetColor("_Color", baseTint);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", isLeaf ? 0.10f : 0.14f);

        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", isBark ? 0.85f : 0.5f);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
        }

        if (isLeaf)
        {
            mat.SetFloat("_Surface", 0f); // Opaque + Alpha Clip for clean depth & crisp shadows
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", alphaClip);
            mat.SetFloat("_Cull", 0f); // Double-sided foliage
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }
        else
        {
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetFloat("_Cull", 2f);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        }

        mat.enableInstancing = true;
    }

    private static void ResolveFallbackTextures(
        string matPath,
        string matName,
        bool isLeaf,
        bool isBark,
        ref Texture mainTex,
        ref Texture normalTex,
        ref Color baseTint)
    {
        string lowerPath = matPath.ToLowerInvariant();
        string lowerName = matName.ToLowerInvariant();

        if (isLeaf)
        {
            if (lowerPath.Contains("chestnut") || lowerName.Contains("chestnut"))
            {
                if (mainTex == null)
                {
                    // Chestnut leaf textures were omitted from the imported pack; reuse crisp Ash foliage with warm deep-green chestnut tint.
                    string fallbackPath = lowerName.Contains("2")
                        ? "Assets/Realistic Tree/Source/Textures/Ash/Leaf_2.png"
                        : "Assets/Realistic Tree/Source/Textures/Ash/Leaf_1.png";
                    mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>(fallbackPath);
                    baseTint = lowerName.Contains("3")
                        ? new Color(0.88f, 0.84f, 0.62f, 1f)  // Subtle warm autumn-gold chestnut accent
                        : new Color(0.76f, 0.88f, 0.66f, 1f); // Rich forest chestnut green
                }
            }
            else if (mainTex == null)
            {
                if (lowerPath.Contains("ash"))
                    mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Ash/Leaf_1.png");
                else if (lowerPath.Contains("birch"))
                    mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Birch/Leaf_1.png");
                else if (lowerPath.Contains("spruce"))
                    mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Spruce/Leaf_1.png");
                else if (lowerPath.Contains("willow"))
                    mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Weeping Willow/Leaf_1.png");
            }
        }
        else if (isBark)
        {
            if (lowerName.Contains("ash"))
            {
                if (mainTex == null) mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Ash/Ash_Bark.png");
                if (normalTex == null) normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Ash/Ash_Bark_Normal.png");
            }
            else if (lowerName.Contains("birch"))
            {
                if (mainTex == null) mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Birch/Birch_Bark.png");
                if (normalTex == null) normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Birch/Birch_Bark_Normal.png");
            }
            else if (lowerName.Contains("chestnut"))
            {
                if (mainTex == null) mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Chestnut/Chestnut_Bark.png");
                if (normalTex == null) normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Chestnut/Chestnut_Normal.png");
            }
            else if (lowerName.Contains("spruce"))
            {
                if (mainTex == null) mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Spruce/Spruce_Bark.png");
                if (normalTex == null) normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Spruce/Spruce_Normal.png");
            }
            else if (lowerName.Contains("willow"))
            {
                if (mainTex == null) mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Weeping Willow/Willow_Bark.png");
                if (normalTex == null) normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Realistic Tree/Source/Textures/Weeping Willow/Willow_Normal.png");
            }
        }
    }

    private static Texture FindFirstTexture(Material mat, params string[] propNames)
    {
        for (int i = 0; i < propNames.Length; i++)
        {
            if (mat.HasProperty(propNames[i]))
            {
                Texture tex = mat.GetTexture(propNames[i]);
                if (tex != null)
                {
                    return tex;
                }
            }
        }

        return null;
    }

    private static int SwapStarterSceneTrees()
    {
        int swapped = 0;

        for (int i = 0; i < 7; i++)
        {
            string treeName = $"Tree_{i + 1}";
            GameObject treeRoot = GameObject.Find(treeName);
            if (treeRoot == null)
            {
                Debug.LogWarning($"[TreeAssetUpgrader] Could not find '{treeName}' in active scene.");
                continue;
            }

            // Snap root to terrain elevation first.
            Vector3 pos = treeRoot.transform.position;
            pos.y = TerrainUtility.SampleHeight(pos);
            treeRoot.transform.position = pos;

            string prefabPath = StarterTreePrefabMix[i % StarterTreePrefabMix.Length];
            float targetHeight = StarterTargetHeights[i % StarterTargetHeights.Length];
            float yaw = StarterYawRotations[i % StarterYawRotations.Length];

            if (ApplyTreeVisualAndComponents(treeRoot, prefabPath, targetHeight, yaw))
            {
                swapped++;
            }
        }

        return swapped;
    }

    private static int PopulateAdditionalForestTrees()
    {
        Transform treesParent = FindOrCreateTreesParent();

        // Remove any previously generated Tree_8+ so re-running is cleanly idempotent.
        List<GameObject> oldExtraTrees = new List<GameObject>();
        for (int i = 0; i < treesParent.childCount; i++)
        {
            Transform child = treesParent.GetChild(i);
            if (child.name.StartsWith("Tree_") &&
                int.TryParse(child.name.Substring(5), out int idx) &&
                idx >= 8)
            {
                oldExtraTrees.Add(child.gameObject);
            }
        }

        for (int i = 0; i < oldExtraTrees.Count; i++)
        {
            Object.DestroyImmediate(oldExtraTrees[i]);
        }

        // Collect all existing obstacles (starter trees, stone/iron nodes, landmarks) to keep spacing clean.
        List<Vector2> occupied = new List<Vector2>();
        HarvestableNode[] existingNodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < existingNodes.Length; i++)
        {
            if (existingNodes[i] != null)
            {
                Vector3 p = existingNodes[i].transform.position;
                occupied.Add(new Vector2(p.x, p.z));
            }
        }

        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] != null)
            {
                Vector3 p = landmarks[i].transform.position;
                occupied.Add(new Vector2(p.x, p.z));
            }
        }

        System.Random rng = new System.Random(4242);
        int spawned = 0;
        int nextTreeIndex = 8;

        // 1. Place 5 scenic Weeping Willows near the future eastern riverbank (8m..13m from river centerline).
        int willowsPlaced = 0;
        for (int attempt = 0; attempt < 160 && willowsPlaced < 5; attempt++)
        {
            float z = NextRange(rng, -48f, 48f);
            float riverCenterX = 27.5f + Mathf.Sin(z * 0.045f) * 6.0f;
            float side = (attempt % 2 == 0) ? -1f : 1f;
            float x = riverCenterX + side * NextRange(rng, 8.0f, 13.5f);

            if (!IsValidForestLocation(x, z, occupied, minSpacing: 6.5f, allowNearRiver: true))
            {
                continue;
            }

            string willowPath = RiverbankWillowPool[willowsPlaced % RiverbankWillowPool.Length];
            float targetH = NextRange(rng, 8.2f, 10.6f);
            float yaw = NextRange(rng, 0f, 360f);

            if (CreateForestTree(treesParent, $"Tree_{nextTreeIndex}", x, z, willowPath, targetH, yaw))
            {
                occupied.Add(new Vector2(x, z));
                nextTreeIndex++;
                willowsPlaced++;
                spawned++;
            }
        }

        // 2. Populate natural mixed European forest groves across the rolling hills (radius 22m..64m).
        for (int attempt = 0; attempt < 1200 && spawned < AdditionalForestTreeTarget; attempt++)
        {
            // Slightly clustered distribution using polar coordinates + organic grove noise.
            float angle = NextRange(rng, 0f, Mathf.PI * 2f);
            float radius = Mathf.Lerp(23f, 64f, Mathf.Pow((float)rng.NextDouble(), 0.72f));
            float x = Mathf.Cos(angle) * radius;
            float z = Mathf.Sin(angle) * radius;

            // Favor natural groves using Perlin noise so meadows stay open between clusters.
            float groveNoise = Mathf.PerlinNoise((x + 150f) * 0.045f, (z + 230f) * 0.045f);
            if (groveNoise < 0.34f && rng.NextDouble() < 0.75)
            {
                continue;
            }

            if (!IsValidForestLocation(x, z, occupied, minSpacing: 5.8f, allowNearRiver: false))
            {
                continue;
            }

            string prefabPath = ForestTreePool[rng.Next(ForestTreePool.Length)];
            float targetH = NextRange(rng, 7.6f, 12.2f);
            float yaw = NextRange(rng, 0f, 360f);

            if (CreateForestTree(treesParent, $"Tree_{nextTreeIndex}", x, z, prefabPath, targetH, yaw))
            {
                occupied.Add(new Vector2(x, z));
                nextTreeIndex++;
                spawned++;
            }
        }

        return spawned;
    }

    private static bool IsValidForestLocation(float x, float z, List<Vector2> occupied, float minSpacing, bool allowNearRiver)
    {
        if (Mathf.Abs(x) > 66f || Mathf.Abs(z) > 66f)
        {
            return false;
        }

        // Keep central flat village clearing (radius < 22m) open for building.
        float distFromCenter = Mathf.Sqrt(x * x + z * z);
        if (distFromCenter < 22f)
        {
            return false;
        }

        // Keep the future eastern river channel clear so no trees stand inside the riverbed.
        float riverCenterX = 27.5f + Mathf.Sin(z * 0.045f) * 6.0f;
        float distToRiver = Mathf.Abs(x - riverCenterX);
        float riverClearance = allowNearRiver ? 7.2f : 8.5f;
        if (distToRiver < riverClearance)
        {
            return false;
        }

        Vector3 samplePos = new Vector3(x, 0f, z);
        if (TerrainUtility.SampleSlopeDegrees(samplePos) > 26f)
        {
            return false;
        }

        float minSq = minSpacing * minSpacing;
        for (int i = 0; i < occupied.Count; i++)
        {
            float dx = x - occupied[i].x;
            float dz = z - occupied[i].y;
            if (dx * dx + dz * dz < minSq)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CreateForestTree(Transform parent, string treeName, float x, float z, string prefabPath, float targetHeight, float yaw)
    {
        GameObject root = new GameObject(treeName);
        root.transform.SetParent(parent, false);
        float y = TerrainUtility.SampleHeight(new Vector3(x, 0f, z));
        root.transform.position = new Vector3(x, y, z);
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        HarvestableTree tree = root.AddComponent<HarvestableTree>();
        tree.resourceType = ResourceType.Wood;
        tree.requiredSkill = SkillType.Woodcutting;
        tree.remainingYield = 3;

        SaveableEntity saveEntity = root.AddComponent<SaveableEntity>();
        saveEntity.EnsureId();

        if (!ApplyTreeVisualAndComponents(root, prefabPath, targetHeight, yaw))
        {
            Object.DestroyImmediate(root);
            return false;
        }

        return true;
    }

    private static bool ApplyTreeVisualAndComponents(GameObject treeRoot, string prefabPath, float targetHeight, float yaw)
    {
        GameObject treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (treePrefab == null)
        {
            Debug.LogWarning($"[TreeAssetUpgrader] Missing tree prefab at '{prefabPath}'.");
            return false;
        }

        treeRoot.transform.localScale = Vector3.one;

        List<GameObject> toDestroy = new List<GameObject>();
        for (int c = 0; c < treeRoot.transform.childCount; c++)
        {
            toDestroy.Add(treeRoot.transform.GetChild(c).gameObject);
        }

        for (int c = 0; c < toDestroy.Count; c++)
        {
            Object.DestroyImmediate(toDestroy[c]);
        }

        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, treeRoot.transform);
        if (PrefabUtility.IsPartOfAnyPrefab(visual))
        {
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        visual.name = $"Visual_{treePrefab.name}";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        visual.transform.localScale = Vector3.one;

        // Strip any child colliders so root CapsuleCollider handles right-click selection cleanly.
        foreach (Collider childCol in visual.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(childCol);
        }

        // Repair any missing/null/broken material slots on instantiated tree renderers.
        RepairMissingRendererMaterials(visual, prefabPath);

        // Remove continuous falling-leaf ParticleSystems for clean RTS performance across 50+ trees.
        foreach (ParticleSystem ps in visual.GetComponentsInChildren<ParticleSystem>(true))
        {
            Object.DestroyImmediate(ps.gameObject);
        }

        Bounds visualBounds = ComputeVisualBounds(visual);
        float rawHeight = Mathf.Max(0.5f, visualBounds.size.y);
        float scaleFactor = targetHeight / rawHeight;
        visual.transform.localScale = Vector3.one * scaleFactor;

        // Ground the tree flush onto the terrain (sink 0.12m so trunks never float on hill slopes).
        Bounds scaledBounds = ComputeVisualBounds(visual);
        float bottomWorldY = scaledBounds.min.y;
        float rootWorldY = treeRoot.transform.position.y;
        float yOffset = (rootWorldY - bottomWorldY) - 0.12f;
        visual.transform.localPosition = new Vector3(0f, yOffset, 0f);

        float trunkRadius = EstimateLowerTrunkRadius(visual, treeRoot.transform.position, 0.15f, 2.2f);
        float obstacleRadius = Mathf.Clamp(trunkRadius + 0.06f, 0.35f, 0.68f);
        float colliderRadius = Mathf.Clamp(trunkRadius + 0.22f, 0.55f, 0.90f);
        float colliderHeight = Mathf.Clamp(targetHeight * 0.78f, 4.5f, 9.0f);

        NavMeshObstacle obs = treeRoot.GetComponent<NavMeshObstacle>();
        if (obs == null)
        {
            obs = treeRoot.AddComponent<NavMeshObstacle>();
        }

        obs.shape = NavMeshObstacleShape.Capsule;
        obs.radius = obstacleRadius;
        obs.height = 3.6f;
        obs.center = new Vector3(0f, 1.8f, 0f);
        obs.carving = true;
        obs.enabled = true;

        CapsuleCollider cap = treeRoot.GetComponent<CapsuleCollider>();
        if (cap == null)
        {
            cap = treeRoot.AddComponent<CapsuleCollider>();
        }

        cap.radius = colliderRadius;
        cap.height = colliderHeight;
        cap.center = new Vector3(0f, colliderHeight * 0.5f, 0f);
        cap.enabled = true;

        LODGroup lodGroup = visual.GetComponentInChildren<LODGroup>(true);
        if (lodGroup != null)
        {
            lodGroup.enabled = true;
        }

        EditorUtility.SetDirty(treeRoot);
        return true;
    }

    private static void RepairMissingRendererMaterials(GameObject visual, string prefabPath)
    {
        string lowerPrefab = prefabPath.ToLowerInvariant();
        Material fallbackBark = null;
        Material fallbackLeaf = null;

        if (lowerPrefab.Contains("birch"))
        {
            fallbackBark = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Bark/Birch.mat");
            fallbackLeaf = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Leaves/Birch/Birch_Leaves_1.mat");
        }
        else if (lowerPrefab.Contains("spruce"))
        {
            fallbackBark = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Bark/Spruce.mat");
            fallbackLeaf = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Leaves/Spruce/Spruce_1.mat");
        }
        else if (lowerPrefab.Contains("chestnut"))
        {
            fallbackBark = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Bark/Chestnut.mat");
            fallbackLeaf = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Leaves/Chestnut/Chestnut_1.mat");
        }
        else if (lowerPrefab.Contains("willow"))
        {
            fallbackBark = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Bark/Bark_Willow.mat");
            fallbackLeaf = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Leaves/Weeping Willow/Weeping_Willow.mat");
        }
        else
        {
            fallbackBark = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Bark/Ash_Bark.mat");
            fallbackLeaf = AssetDatabase.LoadAssetAtPath<Material>(UrpMaterialsRoot + "/Leaves/Ash/Ash_Leaves_1.mat");
        }

        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r is ParticleSystemRenderer) continue;

            Material[] mats = r.sharedMaterials;
            bool modified = false;
            bool likelyLeaf = r.name.ToLowerInvariant().Contains("leaf") || r.name.ToLowerInvariant().Contains("leaves");

            for (int m = 0; m < mats.Length; m++)
            {
                bool isBroken = mats[m] == null || mats[m].shader == null || mats[m].shader.name == "Hidden/InternalErrorShader";
                if (isBroken)
                {
                    // On combined multi-submesh trees, slot 0 is bark and slot 1+ is leaves.
                    bool useLeaf = likelyLeaf || (mats.Length > 1 && m > 0);
                    mats[m] = useLeaf ? fallbackLeaf : fallbackBark;
                    modified = true;
                }
            }

            if (modified)
            {
                r.sharedMaterials = mats;
                EditorUtility.SetDirty(r);
            }
        }
    }

    private static Transform FindOrCreateTreesParent()
    {
        GameObject existing = GameObject.Find("Trees");
        if (existing != null)
        {
            return existing.transform;
        }

        GameObject resourceNodes = GameObject.Find("ResourceNodes");
        if (resourceNodes == null)
        {
            GameObject env = GameObject.Find("[Environment]");
            if (env == null)
            {
                env = new GameObject("[Environment]");
                env.transform.position = Vector3.zero;
            }

            resourceNodes = new GameObject("ResourceNodes");
            resourceNodes.transform.SetParent(env.transform, false);
        }

        GameObject trees = new GameObject("Trees");
        trees.transform.SetParent(resourceNodes.transform, false);
        return trees.transform;
    }

    private static float NextRange(System.Random rng, float min, float max)
    {
        return min + (float)rng.NextDouble() * (max - min);
    }

    private static Bounds ComputeVisualBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool hasBounds = false;
        Bounds combined = new Bounds(root.transform.position, Vector3.zero);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r is ParticleSystemRenderer)
            {
                continue;
            }

            if (r.name.Contains("_LOD1") || r.name.Contains("_LOD2") || r.name.Contains("_LOD3"))
            {
                continue;
            }

            if (!hasBounds)
            {
                combined = r.bounds;
                hasBounds = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }

        if (!hasBounds && renderers.Length > 0)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] is ParticleSystemRenderer) continue;
                if (!hasBounds) { combined = renderers[i].bounds; hasBounds = true; }
                else { combined.Encapsulate(renderers[i].bounds); }
            }
        }

        return combined;
    }

    private static float EstimateLowerTrunkRadius(GameObject visual, Vector3 treeWorldOrigin, float minY, float maxY)
    {
        MeshFilter[] filters = visual.GetComponentsInChildren<MeshFilter>(false);
        float maxDistSq = 0f;
        int sampleCount = 0;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf.sharedMesh == null)
            {
                continue;
            }

            string lowerName = mf.name.ToLowerInvariant();
            if (lowerName.Contains("leaf") || lowerName.Contains("leaves") ||
                lowerName.Contains("_lod1") || lowerName.Contains("_lod2") || lowerName.Contains("_lod3"))
            {
                continue;
            }

            Vector3[] verts = mf.sharedMesh.vertices;
            Matrix4x4 l2w = mf.transform.localToWorldMatrix;

            for (int v = 0; v < verts.Length; v++)
            {
                Vector3 wp = l2w.MultiplyPoint3x4(verts[v]);
                float relY = wp.y - treeWorldOrigin.y;
                if (relY < minY || relY > maxY)
                {
                    continue;
                }

                float dx = wp.x - treeWorldOrigin.x;
                float dz = wp.z - treeWorldOrigin.z;
                float distSq = dx * dx + dz * dz;
                if (distSq > maxDistSq)
                {
                    maxDistSq = distSq;
                }

                sampleCount++;
            }
        }

        if (sampleCount == 0 || maxDistSq <= 0.0001f)
        {
            return 0.42f;
        }

        return Mathf.Sqrt(maxDistSq);
    }
}
