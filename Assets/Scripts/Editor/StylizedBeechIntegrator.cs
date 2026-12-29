using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click editor tool integrating "Forest Stylized (Beech) - Free Sample" (Sonny7 Creations)
/// cleanly into our URP project:
/// 1. Converts Built-in / custom non-URP materials to Universal Render Pipeline/Lit
///    (preserving _BaseColorMap/_Albedo/_NormalMap, enabling Alpha Clipping + Double-Sided on foliage/flora + GPU Instancing).
/// 2. Clamps all pack textures to Max Size = 1024 with Read/Write disabled.
/// 3. Scatters reeds/grass patches, clovers, and white Wood Sorrel flowers lightly along the
///    eastern river and fishing pond wet pebble shorelines under [Environment]/RiverFlora.
/// 4. Blends a curated set of Stylized Beech trees into outer forest zones under [Environment]/Forest,
///    wired with HarvestableTree (HarvestableNode), bark-matched TreeStump.prefab, and unique SaveableEntity IDs.
/// </summary>
public static class StylizedBeechIntegrator
{
    private const string DefaultPackRoot = "Assets/Sonny7 Creations/StylizedBeechForest";
    private const string StumpPrefabPath = "Assets/Prefabs/World/TreeStump.prefab";

    private const int RiverShoreFloraTarget = 52;
    private const int PondShoreFloraTarget = 22;
    private const int BeechForestTreeTarget = 18;

    [MenuItem("Tools/Forest/Integrate Stylized Beech Assets")]
    public static void IntegrateStylizedBeechAssets()
    {
        string packRoot = LocateBeechPackRoot();
        if (string.IsNullOrEmpty(packRoot))
        {
            Debug.LogError("[StylizedBeechIntegrator] Could not locate 'StylizedBeechForest' / 'Forest Stylized (Beech)' folder inside Assets/.");
            return;
        }

        // 1. Clamp all textures inside the pack to Max Size = 1024, Read/Write = false.
        int texturesClamped = ClampPackTextures(packRoot);

        // 2. Convert non-URP materials in the pack to URP/Lit with Alpha Clip, Double-Sided foliage, & GPU Instancing.
        int materialsConverted = ConvertPackMaterialsToUrpLit(packRoot);

        // 3. Scatter reeds/grass, clovers, and white Wood Sorrel flowers lightly along river & pond shorelines.
        int floraPlaced = PopulateShorelineFlora(packRoot);

        // 4. Blend Stylized Beech trees into outer forest zones with full HarvestableTree + Stump + SaveableEntity wiring.
        int beechTreesPlaced = PopulateBeechForestTrees(packRoot);

        // 5. Rebake NavMeshSurface(s) so new Beech tree obstacles carve cleanly.
        if (beechTreesPlaced > 0)
        {
            NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
            for (int i = 0; i < surfaces.Length; i++)
            {
                if (surfaces[i] != null)
                {
                    surfaces[i].BuildNavMesh();
                    EditorUtility.SetDirty(surfaces[i]);
                }
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log(
            $"[StylizedBeechIntegrator] Integration complete (pack: '{packRoot}'): " +
            $"{materialsConverted} material(s) converted to URP/Lit, " +
            $"{texturesClamped} texture(s) clamped to <=1024 (Read/Write off), " +
            $"{floraPlaced} shoreline flora placed under [Environment]/RiverFlora, " +
            $"{beechTreesPlaced} Beech tree(s) placed under [Environment]/Forest."
        );
    }

    private static string LocateBeechPackRoot()
    {
        if (AssetDatabase.IsValidFolder(DefaultPackRoot))
        {
            return DefaultPackRoot;
        }

        string[] folders = AssetDatabase.GetSubFolders("Assets");
        for (int i = 0; i < folders.Length; i++)
        {
            if (folders[i].IndexOf("Beech", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return folders[i];
            }

            string[] subFolders = AssetDatabase.GetSubFolders(folders[i]);
            for (int j = 0; j < subFolders.Length; j++)
            {
                if (subFolders[j].IndexOf("Beech", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return subFolders[j];
                }
            }
        }

        return null;
    }

    private static int ClampPackTextures(string packRoot)
    {
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { packRoot });
        int updated = 0;

        for (int i = 0; i < texGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            bool dirty = false;
            if (importer.maxTextureSize > 1024)
            {
                importer.maxTextureSize = 1024;
                dirty = true;
            }

            if (importer.isReadable)
            {
                importer.isReadable = false;
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
                updated++;
            }
        }

        return updated;
    }

    private static int ConvertPackMaterialsToUrpLit(string packRoot)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[StylizedBeechIntegrator] Could not find 'Universal Render Pipeline/Lit' shader.");
            return 0;
        }

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { packRoot });
        int converted = 0;

        for (int i = 0; i < matGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            // Skip demo studio dome/metal materials.
            if (path.Contains("/Demo/")) continue;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            bool isFoliage =
                path.IndexOf("Leaf", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Leaves", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Grass", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Clover", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Sorrel", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Plant", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Flower", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Reed", System.StringComparison.OrdinalIgnoreCase) >= 0;

            bool isGroundMat = path.IndexOf("/Ground/", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (isGroundMat) isFoliage = false;

            // Capture textures from Sonny7 custom shader slots before swapping shader to URP/Lit.
            Texture albedo = FindFirstTexture(mat, "_BaseColorMap", "_Albedo", "_BaseMap", "_MainTex");
            Texture normal = FindFirstTexture(mat, "_NormalMap", "_Normal", "_BumpMap");
            Texture occlusion = FindFirstTexture(mat, "_AmbientOcclusionMap", "_OcclusionMap");

            Color baseColor = Color.white;
            if (mat.HasProperty("_BaseColor"))
            {
                Color c = mat.GetColor("_BaseColor");
                if (c.r + c.g + c.b > 0.1f) baseColor = new Color(c.r, c.g, c.b, 1f);
            }

            mat.shader = urpLit;

            if (albedo != null)
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTexture("_MainTex", albedo);
            }
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);

            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 0.85f);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.DisableKeyword("_NORMALMAP");
            }

            if (occlusion != null)
            {
                mat.SetTexture("_OcclusionMap", occlusion);
                mat.SetFloat("_OcclusionStrength", 0.85f);
            }

            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", isFoliage ? 0.12f : 0.14f);
            mat.SetFloat("_Surface", 0f); // Opaque (with Alpha Clip for foliage)
            mat.SetFloat("_ReceiveShadows", 1f);
            mat.enableInstancing = true;

            if (isFoliage)
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.42f);
                mat.SetFloat("_Cull", 0f); // Double-sided rendering for leaves/reeds/flowers/clovers
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else
            {
                mat.SetFloat("_AlphaClip", 0f);
                mat.SetFloat("_Cull", 2f); // Back-face culling for solid bark/stumps
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            }

            EditorUtility.SetDirty(mat);
            converted++;
        }

        return converted;
    }

    private static int PopulateShorelineFlora(string packRoot)
    {
        List<GameObject> floraPrefabs = LoadFloraPrefabs(packRoot);
        if (floraPrefabs.Count == 0)
        {
            Debug.LogWarning($"[StylizedBeechIntegrator] No flora prefabs found under '{packRoot}/Prefabs'.");
            return 0;
        }

        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform oldFlora = envRoot.Find("RiverFlora");
        if (oldFlora != null)
        {
            Object.DestroyImmediate(oldFlora.gameObject);
        }

        GameObject floraRoot = new GameObject("RiverFlora");
        floraRoot.transform.SetParent(envRoot, false);

        List<Vector2> bridgePositions = CollectBridgePositions();
        List<Vector2> buildingPositions = CollectBuildingPositions();
        List<Vector2> placedFlora = new List<Vector2>(96);

        System.Random rng = new System.Random(77341);
        int placed = 0;

        // A) Eastern River wet pebble shoreline (both west & east banks).
        int riverPlaced = 0;
        int attempts = 0;
        while (riverPlaced < RiverShoreFloraTarget && attempts < RiverShoreFloraTarget * 18)
        {
            attempts++;
            float z = (float)(rng.NextDouble() * 94.0 - 47.0);
            float riverCenterX = TerrainUtility.GetRiverCenterX(z);
            float side = (rng.NextDouble() < 0.62) ? -1f : 1f; // Slightly favor village-facing west bank
            float bankOffset = 4.25f + (float)rng.NextDouble() * 2.55f;
            float x = riverCenterX + side * bankOffset;

            if (!IsValidShorelineSpot(x, z, bridgePositions, buildingPositions, placedFlora, minSpacing: 1.55f))
            {
                continue;
            }

            GameObject prefab = floraPrefabs[rng.Next(floraPrefabs.Count)];
            SpawnFloraInstance(floraRoot.transform, $"RiverFlora_{placed + 1}", prefab, x, z, rng);
            placedFlora.Add(new Vector2(x, z));
            riverPlaced++;
            placed++;
        }

        // B) New Eastern Fishing Pond wet pebble shoreline.
        int pondPlaced = 0;
        attempts = 0;
        Vector3 pondCenter = TerrainUtility.PondCenter;
        while (pondPlaced < PondShoreFloraTarget && attempts < PondShoreFloraTarget * 18)
        {
            attempts++;
            float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float rx = 5.45f + (float)rng.NextDouble() * 1.95f;
            float rz = 4.85f + (float)rng.NextDouble() * 1.85f;
            float x = pondCenter.x + Mathf.Cos(angle) * rx;
            float z = pondCenter.z + Mathf.Sin(angle) * rz;

            if (!IsValidShorelineSpot(x, z, bridgePositions, buildingPositions, placedFlora, minSpacing: 1.35f))
            {
                continue;
            }

            GameObject prefab = floraPrefabs[rng.Next(floraPrefabs.Count)];
            SpawnFloraInstance(floraRoot.transform, $"PondFlora_{pondPlaced + 1}", prefab, x, z, rng);
            placedFlora.Add(new Vector2(x, z));
            pondPlaced++;
            placed++;
        }

        return placed;
    }

    private static int PopulateBeechForestTrees(string packRoot)
    {
        List<GameObject> beechPrefabs = LoadBeechTreePrefabs(packRoot);
        if (beechPrefabs.Count == 0)
        {
            Debug.LogWarning($"[StylizedBeechIntegrator] No Beech tree prefabs found under '{packRoot}/Prefabs'.");
            return 0;
        }

        GameObject stumpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StumpPrefabPath);

        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform forestRoot = FindOrCreateGroup("Forest", envRoot);
        Transform oldBeechGroup = forestRoot.Find("StylizedBeechTrees");
        if (oldBeechGroup != null)
        {
            Object.DestroyImmediate(oldBeechGroup.gameObject);
        }

        GameObject beechGroup = new GameObject("StylizedBeechTrees");
        beechGroup.transform.SetParent(forestRoot, false);

        List<Vector2> occupiedTrees = new List<Vector2>(256);
        List<Vector2> occupiedResources = new List<Vector2>(64);
        List<Vector2> occupiedBuildings = CollectBuildingPositions();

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

        System.Random rng = new System.Random(91423);
        int placed = 0;
        int attempts = 0;

        while (placed < BeechForestTreeTarget && attempts < BeechForestTreeTarget * 35)
        {
            attempts++;
            float x = (float)(rng.NextDouble() * 102.0 - 51.0);
            float z = (float)(rng.NextDouble() * 102.0 - 51.0);

            // Keep village clearing generously open.
            if (Mathf.Sqrt(x * x + z * z) < 18.0f) continue;

            Vector3 pos = new Vector3(x, 0f, z);
            pos.y = TerrainUtility.SampleHeight(pos);

            if (TerrainUtility.IsUnderwater(pos, 0.35f)) continue;
            if (Mathf.Abs(x - TerrainUtility.GetRiverCenterX(z)) < 7.2f) continue;
            if (Vector2.Distance(new Vector2(x, z), new Vector2(TerrainUtility.PondCenter.x, TerrainUtility.PondCenter.z)) < 8.6f) continue;
            if (TerrainUtility.SampleLayerWeight(pos, 3) > 0.16f) continue; // Keep TL_DirtRoad clear
            if (TerrainUtility.SampleSlopeDegrees(pos) > 26f) continue;

            if (!HasClearance(occupiedTrees, x, z, 4.2f)) continue;
            if (!HasClearance(occupiedResources, x, z, 5.2f)) continue;
            if (!HasClearance(occupiedBuildings, x, z, 6.5f)) continue;

            GameObject beechPrefab = beechPrefabs[rng.Next(beechPrefabs.Count)];
            float scaleMult = 0.85f + (float)rng.NextDouble() * 0.40f; // 0.85 - 1.25
            float targetHeight = 9.6f * scaleMult;
            float yaw = (float)(rng.NextDouble() * 360.0);

            CreateHarvestableBeechTree(beechGroup.transform, $"BeechTree_{placed + 1}", pos, beechPrefab, targetHeight, yaw, stumpPrefab);
            occupiedTrees.Add(new Vector2(x, z));
            placed++;
        }

        return placed;
    }

    private static void CreateHarvestableBeechTree(
        Transform parent,
        string treeName,
        Vector3 worldPos,
        GameObject beechPrefab,
        float targetHeight,
        float yaw,
        GameObject stumpPrefab)
    {
        GameObject root = new GameObject(treeName);
        root.transform.SetParent(parent, false);
        root.transform.position = worldPos;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(beechPrefab, root.transform);
        if (PrefabUtility.IsPartOfAnyPrefab(visual))
        {
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        visual.name = $"Visual_{beechPrefab.name}";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        visual.transform.localScale = Vector3.one;

        foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        Bounds rawBounds = ComputeVisualBounds(visual);
        float scaleFactor = targetHeight / Mathf.Max(0.5f, rawBounds.size.y);
        visual.transform.localScale = Vector3.one * scaleFactor;

        Bounds scaledBounds = ComputeVisualBounds(visual);
        float yOffset = (root.transform.position.y - scaledBounds.min.y) - 0.12f;
        visual.transform.localPosition = new Vector3(0f, yOffset, 0f);

        CapsuleCollider col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, Mathf.Clamp(targetHeight * 0.38f, 2.2f, 4.6f), 0f);
        col.radius = 0.70f;
        col.height = Mathf.Clamp(targetHeight * 0.78f, 4.5f, 9.4f);

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Capsule;
        obs.center = new Vector3(0f, 1.5f, 0f);
        obs.radius = 0.48f;
        obs.height = 3.0f;
        obs.carving = true;

        HarvestableTree tree = root.AddComponent<HarvestableTree>();
        tree.resourceType = ResourceType.Wood;
        tree.requiredSkill = SkillType.Woodcutting;
        float t = Mathf.InverseLerp(7.4f, 12.0f, targetHeight);
        tree.remainingYield = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(8f, 14f, t)), 8, 14);
        tree.stumpPrefab = stumpPrefab;

        SaveableEntity save = root.AddComponent<SaveableEntity>();
        save.EnsureId();
    }

    private static void SpawnFloraInstance(Transform parent, string name, GameObject prefab, float x, float z, System.Random rng)
    {
        Vector3 pos = new Vector3(x, 0f, z);
        pos.y = TerrainUtility.SampleHeight(pos) - 0.04f;
        Vector3 normal = TerrainUtility.SampleNormal(pos);

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        if (PrefabUtility.IsPartOfAnyPrefab(inst))
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }

        inst.name = name;
        inst.transform.position = pos;

        float yaw = (float)(rng.NextDouble() * 360.0);
        Quaternion tilt = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, normal, 0.5f));
        inst.transform.rotation = tilt * Quaternion.Euler(0f, yaw, 0f);

        float scale = 0.78f + (float)rng.NextDouble() * 0.42f;
        inst.transform.localScale = Vector3.one * scale;

        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }
        foreach (Rigidbody r in inst.GetComponentsInChildren<Rigidbody>(true))
        {
            Object.DestroyImmediate(r);
        }
    }

    private static bool IsValidShorelineSpot(
        float x,
        float z,
        List<Vector2> bridgePositions,
        List<Vector2> buildingPositions,
        List<Vector2> placedFlora,
        float minSpacing)
    {
        if (Mathf.Abs(x) > 54f || Mathf.Abs(z) > 54f) return false;
        if (Mathf.Sqrt(x * x + z * z) < 13.5f) return false; // Keep village clearing open

        Vector3 pos = new Vector3(x, 0f, z);
        pos.y = TerrainUtility.SampleHeight(pos);

        // Must sit on the damp shoreline bank (not submerged in deep water, not way up on a hill).
        if (pos.y < TerrainUtility.WaterSurfaceY - 0.04f) return false;
        if (pos.y > TerrainUtility.WaterSurfaceY + 0.95f) return false;

        // Keep TL_DirtRoad paths clear (Layer 3).
        if (TerrainUtility.SampleLayerWeight(pos, 3) > 0.14f) return false;

        // Keep bridge approaches, buildings, and neighboring flora clean.
        if (!HasClearance(bridgePositions, x, z, 7.5f)) return false;
        if (!HasClearance(buildingPositions, x, z, 4.5f)) return false;
        if (!HasClearance(placedFlora, x, z, minSpacing)) return false;

        return true;
    }

    private static List<GameObject> LoadFloraPrefabs(string packRoot)
    {
        List<GameObject> list = new List<GameObject>();
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { packRoot + "/Prefabs" });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (path.Contains("/Demo/") || path.Contains("/Beech Trees/") || path.Contains("/Stumps"))
            {
                continue;
            }

            if (path.IndexOf("Grass", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Clover", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Sorrel", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Reed", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Flower", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) list.Add(prefab);
            }
        }
        return list;
    }

    private static List<GameObject> LoadBeechTreePrefabs(string packRoot)
    {
        List<GameObject> list = new List<GameObject>();
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { packRoot + "/Prefabs" });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (path.Contains("/Beech Trees/"))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) list.Add(prefab);
            }
        }
        return list;
    }

    private static List<Vector2> CollectBridgePositions()
    {
        List<Vector2> list = new List<Vector2>();
        BridgeStructure[] bridges = Object.FindObjectsByType<BridgeStructure>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < bridges.Length; i++)
        {
            if (bridges[i] != null)
            {
                list.Add(new Vector2(bridges[i].transform.position.x, bridges[i].transform.position.z));
            }
        }
        return list;
    }

    private static List<Vector2> CollectBuildingPositions()
    {
        List<Vector2> list = new List<Vector2>();
        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] != null)
            {
                list.Add(new Vector2(landmarks[i].transform.position.x, landmarks[i].transform.position.z));
            }
        }
        return list;
    }

    private static Texture FindFirstTexture(Material mat, params string[] propNames)
    {
        for (int i = 0; i < propNames.Length; i++)
        {
            if (mat.HasProperty(propNames[i]))
            {
                Texture tex = mat.GetTexture(propNames[i]);
                if (tex != null) return tex;
            }
        }
        return null;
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
