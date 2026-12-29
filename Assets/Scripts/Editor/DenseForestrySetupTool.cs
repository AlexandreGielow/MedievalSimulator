using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Populates denser outer forests across the rolling hills while keeping the village clearing,
/// dirt roads, river, fishing pond, and ore veins generously clear; verifies GPU Instancing
/// on European Forests URP bark/foliage materials; upgrades mature tree wood yields to 8-14 Wood
/// based on tree size; updates TreeSapling.prefab mature yield; wires bark-matched TreeStump.prefab
/// and unique SaveableEntity IDs; and rebakes the NavMesh.
/// </summary>
public static class DenseForestrySetupTool
{
    private const string UrpTreeMaterialsRoot = "Assets/Realistic Tree/Source/Materials/URP";
    private const string StumpPrefabPath = "Assets/Prefabs/World/TreeStump.prefab";
    private const string SaplingPrefabPath = "Assets/Prefabs/Buildings/TreeSapling.prefab";
    private const int AdditionalDenseTreesTarget = 85;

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

    [MenuItem("Tools/MedievalSimulator/Setup Dense Forestry & Higher Tree Yields")]
    public static void SetupDenseForestry()
    {
        GameObject stumpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StumpPrefabPath);

        // 1. Ensure GPU Instancing is enabled on all European Forests URP bark & foliage materials.
        int instancedMats = EnsureTreeMaterialsGpuInstancing();

        // 2. Upgrade mature wood yield (8-14 Wood) on all existing scene trees & TreeSapling.prefab.
        int upgradedExisting = UpgradeExistingTreeYields(stumpPrefab);
        UpdateSaplingMatureYield();

        // 3. Populate additional dense forest clusters across outer hills & riverbanks.
        int spawnedDense = PopulateDenseOuterForest(stumpPrefab);

        // 4. Rebuild GrassSpawner so grass tufts clear around new tree trunks.
        GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        // 5. Rebake NavMeshSurface(s) so new trees carve cleanly.
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null)
            {
                surfaces[i].BuildNavMesh();
                EditorUtility.SetDirty(surfaces[i]);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[DenseForestrySetupTool] Verified GPU Instancing on {instancedMats} tree material(s), upgraded yield (8-14 Wood) on {upgradedExisting} existing tree(s), populated {spawnedDense} additional dense outer forest tree(s), and rebaked NavMesh.");
    }

    private static int EnsureTreeMaterialsGpuInstancing()
    {
        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { UrpTreeMaterialsRoot });
        int count = 0;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;
            if (!mat.enableInstancing)
            {
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }
            count++;
        }
        return count;
    }

    private static int UpgradeExistingTreeYields(GameObject stumpPrefab)
    {
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updated = 0;

        for (int i = 0; i < trees.Length; i++)
        {
            HarvestableTree tree = trees[i];
            if (tree == null || tree.resourceType != ResourceType.Wood) continue;
            if (tree.GetComponent<PlantableTreeGrowth>() != null) continue;

            Bounds b = ComputeVisualBounds(tree.gameObject);
            int scaledYield = ComputeYieldFromHeight(b.size.y);
            tree.remainingYield = scaledYield;
            if (stumpPrefab != null)
            {
                tree.stumpPrefab = stumpPrefab;
            }

            SaveableEntity se = tree.GetComponent<SaveableEntity>();
            if (se == null)
            {
                se = tree.gameObject.AddComponent<SaveableEntity>();
            }
            se.EnsureId();

            EditorUtility.SetDirty(tree);
            updated++;
        }

        return updated;
    }

    private static void UpdateSaplingMatureYield()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SaplingPrefabPath) == null) return;
        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(SaplingPrefabPath))
        {
            PlantableTreeGrowth growth = scope.prefabContentsRoot.GetComponent<PlantableTreeGrowth>();
            if (growth != null)
            {
                growth.matureWoodYield = 9;
            }

            HarvestableTree tree = scope.prefabContentsRoot.GetComponent<HarvestableTree>();
            if (tree != null)
            {
                tree.remainingYield = 9;
            }
        }
    }

    private static int PopulateDenseOuterForest(GameObject stumpPrefab)
    {
        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform forestRoot = FindOrCreateGroup("ForestTrees", envRoot);
        Transform oldExpansion = forestRoot.Find("DenseForestExpansion");
        if (oldExpansion != null)
        {
            Object.DestroyImmediate(oldExpansion.gameObject);
        }

        GameObject expansionGroup = new GameObject("DenseForestExpansion");
        expansionGroup.transform.SetParent(forestRoot, false);

        // Gather occupied positions (all existing trees, ore veins, buildings, landmarks) for generous clearance.
        List<Vector2> occupiedTrees = new List<Vector2>(256);
        List<Vector2> occupiedResources = new List<Vector2>(64);
        List<Vector2> occupiedBuildings = new List<Vector2>(64);

        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null) continue;
            Vector2 xz = new Vector2(nodes[i].transform.position.x, nodes[i].transform.position.z);
            if (nodes[i].resourceType == ResourceType.Wood)
            {
                occupiedTrees.Add(xz);
            }
            else
            {
                occupiedResources.Add(xz);
            }
        }

        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] == null) continue;
            occupiedBuildings.Add(new Vector2(landmarks[i].transform.position.x, landmarks[i].transform.position.z));
        }

        System.Random rng = new System.Random(20261227);
        int spawned = 0;
        int attempts = 0;
        int maxAttempts = AdditionalDenseTreesTarget * 28;

        while (spawned < AdditionalDenseTreesTarget && attempts < maxAttempts)
        {
            attempts++;

            // Sample across the outer rolling hills & forest zones (-54..54).
            float x = (float)(rng.NextDouble() * 108.0 - 54.0);
            float z = (float)(rng.NextDouble() * 108.0 - 54.0);

            // Keep village clearing generously open.
            float distCenter = Mathf.Sqrt(x * x + z * z);
            if (distCenter < 17.5f) continue;

            Vector3 candidatePos = new Vector3(x, 0f, z);
            candidatePos.y = TerrainUtility.SampleHeight(candidatePos);

            // Skip underwater / wet shoreline.
            if (TerrainUtility.IsUnderwater(candidatePos, 0.35f)) continue;

            // Keep river corridor open (except riverbank willows at 7.0..10.5m).
            float distToRiver = Mathf.Abs(x - TerrainUtility.GetRiverCenterX(z));
            if (distToRiver < 6.6f) continue;

            // Keep Fishing Pond & its flat building bank open.
            Vector2 pondDelta = new Vector2(x - TerrainUtility.PondCenter.x, z - TerrainUtility.PondCenter.z);
            if (pondDelta.magnitude < 8.4f) continue;

            // Keep TL_DirtRoad paths clear (Layer 3).
            if (TerrainUtility.SampleLayerWeight(candidatePos, 3) > 0.16f) continue;

            // Skip overly steep cliffs.
            if (TerrainUtility.SampleSlopeDegrees(candidatePos) > 27f) continue;

            // Respect clearance around existing trees, ore veins/GoldVeins, and buildings.
            if (!HasClearance(occupiedTrees, x, z, 3.4f)) continue;
            if (!HasClearance(occupiedResources, x, z, 5.2f)) continue;
            if (!HasClearance(occupiedBuildings, x, z, 6.2f)) continue;

            bool nearRiverbank = distToRiver >= 6.6f && distToRiver <= 10.8f;
            string prefabPath = nearRiverbank
                ? RiverbankWillowPool[rng.Next(RiverbankWillowPool.Length)]
                : ForestTreePool[rng.Next(ForestTreePool.Length)];

            float scaleMult = 0.85f + (float)rng.NextDouble() * 0.40f; // 0.85 - 1.25
            float targetHeight = 9.2f * scaleMult;
            float yaw = (float)(rng.NextDouble() * 360.0);

            if (CreateDenseForestTree(expansionGroup.transform, $"DenseTree_{spawned + 1}", candidatePos, prefabPath, targetHeight, yaw, stumpPrefab))
            {
                occupiedTrees.Add(new Vector2(x, z));
                spawned++;
            }
        }

        return spawned;
    }

    private static bool CreateDenseForestTree(
        Transform parent,
        string treeName,
        Vector3 worldPos,
        string prefabPath,
        float targetHeight,
        float yaw,
        GameObject stumpPrefab)
    {
        GameObject treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (treePrefab == null) return false;

        GameObject root = new GameObject(treeName);
        root.transform.SetParent(parent, false);
        root.transform.position = worldPos;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, root.transform);
        if (PrefabUtility.IsPartOfAnyPrefab(visual))
        {
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        visual.name = $"Visual_{treePrefab.name}";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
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
        float yOffset = (root.transform.position.y - scaledBounds.min.y) - 0.12f;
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
        tree.remainingYield = ComputeYieldFromHeight(targetHeight);
        tree.stumpPrefab = stumpPrefab;

        SaveableEntity save = root.AddComponent<SaveableEntity>();
        save.EnsureId();

        return true;
    }

    private static int ComputeYieldFromHeight(float height)
    {
        float t = Mathf.InverseLerp(7.4f, 12.0f, height);
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(8f, 14f, t)), 8, 14);
    }

    private static bool HasClearance(List<Vector2> occupied, float x, float z, float minDist)
    {
        float minSq = minDist * minDist;
        for (int i = 0; i < occupied.Count; i++)
        {
            float dx = x - occupied[i].x;
            float dz = z - occupied[i].y;
            if (dx * dx + dz * dz < minSq) return false;
        }
        return true;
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

    private static Transform FindOrCreateGroup(string name, Transform parent)
    {
        if (parent == null)
        {
            GameObject existing = GameObject.Find(name);
            if (existing != null) return existing.transform;
            return new GameObject(name).transform;
        }

        Transform found = parent.Find(name);
        if (found != null) return found;
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child.transform;
    }
}
