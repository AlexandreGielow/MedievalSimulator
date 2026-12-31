using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Drop-in pipeline for Full-Model Building Swaps ([MenuItem("Tools/Buildings/Swap Meshy Building Models")]):
/// Place exported FBX/OBJ models (Origin: Bottom, 1024x1024 PBR textures) inside Assets/Meshy/Buildings/
/// named after the target prefab (e.g. StorageHouse.fbx, SiegeWorkshop.fbx, Sawpit.fbx, Blacksmith.fbx,
/// Smelter.fbx, CastleKeep.fbx, House.fbx).
/// Preserves all root components, BoxCollider, NavMeshObstacle, and spot anchors (WorkSpot, DropSpot,
/// RoadAnchor, BackyardPlotAnchor), strips nested MeshColliders, grounds at Y = 0, enables GPU Instancing,
/// and regenerates Build Menu 3D icons automatically.
/// </summary>
public static class MeshyBuildingSwapTool
{
    private const string MeshyBuildingsDir = "Assets/Meshy/Buildings";
    private const string PrefabsDir = "Assets/Prefabs/Buildings";

    [MenuItem("Tools/Buildings/Swap Meshy Building Models")]
    public static void SwapMeshyBuildingModels()
    {
        EnsureDropFolder();

        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { MeshyBuildingsDir });
        if (modelGuids.Length == 0)
        {
            Debug.Log($"[MeshyBuildingSwapTool] No models found in {MeshyBuildingsDir}. Drop FBX models (e.g. StorageHouse.fbx, SiegeWorkshop.fbx, Sawpit.fbx, Blacksmith.fbx, House.fbx) there and re-run.");
            return;
        }

        // Map building prefab paths & BuildingDefinitions by lowercase name.
        Dictionary<string, string> prefabMap = new Dictionary<string, string>();
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabsDir });
        for (int i = 0; i < prefabGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
            string key = Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Replace(" ", "").Replace("_", "");
            prefabMap[key] = p;
        }

        int swappedCount = 0;
        int clampedTextures = ClampMeshyTextures();

        for (int i = 0; i < modelGuids.Length; i++)
        {
            string modelPath = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
            string modelName = Path.GetFileNameWithoutExtension(modelPath);
            string key = modelName.ToLowerInvariant().Replace(" ", "").Replace("_", "");

            if (!prefabMap.TryGetValue(key, out string targetPrefabPath))
            {
                Debug.LogWarning($"[MeshyBuildingSwapTool] Skipping '{modelName}': no matching prefab found in {PrefabsDir}.");
                continue;
            }

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null) continue;

            Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
            try
            {
                // Preserve root BoxCollider footprint so ConstructionRig and NavMeshObstacle stay exact.
                BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
                Vector3 targetFootprint = rootCol != null && rootCol.size.x > 0.5f
                    ? rootCol.size
                    : new Vector3(4.5f, 3.2f, 4.5f);

                // Remove old modular visual containers while keeping all anchors & gameplay children intact.
                RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
                RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
                RemoveChildIfExists(prefabRoot.transform, "Props");

                GameObject visualRoot = new GameObject("BuildingVisual");
                visualRoot.transform.SetParent(prefabRoot.transform, false);

                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
                if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
                inst.name = modelName;
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                // Strip nested MeshColliders & assign URP/Lit GPU-instanced material.
                Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

                Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
                if (urpMat != null)
                {
                    for (int r = 0; r < rends.Length; r++)
                    {
                        rends[r].sharedMaterial = urpMat;
                    }
                }

                // Fit uniformly to footprint X/Z and ground bottom flush at local Y = 0.
                Bounds b = ComputeCombinedBounds(rends);
                if (b.size.x > 0.01f && b.size.z > 0.01f)
                {
                    float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                    inst.transform.localScale = Vector3.one * scaleXZ;
                    b = ComputeCombinedBounds(rends);
                    float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                    Vector3 centerOffset = b.center - prefabRoot.transform.position;
                    inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                }

                // Ensure House prefabs keep a clean rear BackyardPlotAnchor.
                if (prefabRoot.GetComponent<HouseBuilding>() != null && prefabRoot.transform.Find("BackyardPlotAnchor") == null)
                {
                    GameObject anchor = new GameObject("BackyardPlotAnchor");
                    anchor.transform.SetParent(prefabRoot.transform, false);
                    anchor.transform.localPosition = new Vector3(0f, 0f, -(targetFootprint.z * 0.5f + 2.6f));
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
                swappedCount++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (swappedCount > 0)
        {
            BuildingIconGenerator.GenerateAllBuildingIcons();
        }

        Debug.Log($"[MeshyBuildingSwapTool] Swapped {swappedCount} building prefab(s), clamped {clampedTextures} texture(s) to 1024px URP/Lit, and regenerated Build Menu icons.");
    }

    private static void EnsureDropFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Meshy")) AssetDatabase.CreateFolder("Assets", "Meshy");
        if (!AssetDatabase.IsValidFolder(MeshyBuildingsDir)) AssetDatabase.CreateFolder("Assets/Meshy", "Buildings");
    }

    private static int ClampMeshyTextures()
    {
        int count = 0;
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { MeshyBuildingsDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (path.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty)
            {
                ti.SaveAndReimport();
                count++;
            }
        }
        return count;
    }

    private static Material BuildOrUpdateUrpMaterialForModel(string modelPath, string modelName)
    {
        string dir = Path.GetDirectoryName(modelPath)?.Replace("\\", "/") ?? MeshyBuildingsDir;
        string matPath = $"{dir}/M_{modelName}_URP.mat";
        Shader urp = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(urp);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = urp;
        }

        // Auto-wire sibling albedo, normal, and metallic textures matching modelName.
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { dir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            string fn = Path.GetFileNameWithoutExtension(tp).ToLowerInvariant();
            if (!fn.Contains(modelName.ToLowerInvariant())) continue;

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
            if (tex == null) continue;

            if (fn.Contains("normal")) mat.SetTexture("_BumpMap", tex);
            else if (fn.Contains("metallic")) mat.SetTexture("_MetallicGlossMap", tex);
            else if (!fn.Contains("roughness") && !fn.Contains("ao") && !fn.Contains("emission")) mat.SetTexture("_BaseMap", tex);
        }

        // Explicitly bind exact "<modelName>.png" as _BaseMap if present so auxiliary maps never overwrite albedo.
        Texture2D exactAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{modelName}.png");
        if (exactAlbedo != null) mat.SetTexture("_BaseMap", exactAlbedo);

        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.18f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Bounds ComputeCombinedBounds(Renderer[] rends)
    {
        bool has = false;
        Bounds b = default;
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null) continue;

            // Inside PrefabUtility.LoadPrefabContents, Renderer.bounds can be zero on newly instantiated FBXs;
            // transform MeshFilter.sharedMesh.bounds explicitly so bounds are ALWAYS exact!
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds localB = mf.sharedMesh.bounds;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                Vector3 c = localB.center;
                Vector3 e = localB.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 worldPt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!has) { b = new Bounds(worldPt, Vector3.zero); has = true; }
                    else b.Encapsulate(worldPt);
                }
            }
            else if (r.bounds.size.sqrMagnitude > 0.0001f)
            {
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
        }
        return b;
    }

    private static void RemoveChildIfExists(Transform parent, string childName)
    {
        Transform t = parent.Find(childName);
        if (t != null) Object.DestroyImmediate(t.gameObject);
    }

    [MenuItem("Tools/Buildings/Apply Meshy Blacksmith (Age II)")]
    public static void ApplyMeshyBlacksmithAge2()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_medieval_blacksmith_forge_3d_20261204_image-to-3d-texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_medieval_blacksmith_forge_3d_20261204_image-to-3d-texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/Blacksmith.prefab";
        const string defPath = "Assets/Data/Buildings/Blacksmith.asset";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Blacksmith FBX at {modelPath}.");
            return;
        }

        // Clamp textures to 1024px & mark normal map properly.
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { meshyDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 targetFootprint = GetBlacksmithReferenceFootprint();
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            if (rootCol != null)
            {
                rootCol.size = new Vector3(targetFootprint.x * 0.90f, targetFootprint.y, targetFootprint.z * 0.85f);
                rootCol.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }
            UnityEngine.AI.NavMeshObstacle navObs = prefabRoot.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (navObs != null)
            {
                navObs.size = new Vector3(targetFootprint.x * 0.86f, targetFootprint.y, targetFootprint.z * 0.82f);
                navObs.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }

            // Remove old visual containers while keeping all anchors & gameplay components intact.
            RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
            RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
            RemoveChildIfExists(prefabRoot.transform, "Props");

            // Also remove any direct legacy visual mesh children that aren't spot anchors.
            for (int c = prefabRoot.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = prefabRoot.transform.GetChild(c);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant") || cn.Contains("banner")) continue;
                if (ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(prefabRoot.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
            inst.name = "MeshyBlacksmithForge";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = Vector3.one;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.01f && b.size.z > 0.01f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                inst.transform.localScale = Vector3.one * scaleXZ;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        // Gate Blacksmith strictly to Age II (Keep Lv. 2).
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(defPath);
        if (def != null)
        {
            def.requiredKeepLevel = 2;
            def.category = BuildingCategory.Industry;
            EditorUtility.SetDirty(def);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Blacksmith Forge FBX (URP/Lit + GPU Instancing, grounded Y=0) to Blacksmith.prefab and locked Blacksmith.asset to Age II (Keep Lv. 2).");
    }

    [MenuItem("Tools/Buildings/Apply Meshy Spiked Palisade (Lv. 1)")]
    public static void ApplyMeshySpikedPalisadeLv1()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Spiked_Palisade_20261201_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Spiked_Palisade_20261201_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/PalisadeWall.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Spiked Palisade FBX at {modelPath}.");
            return;
        }

        // Clamp textures to 1024px & mark normal map properly.
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { meshyDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            Vector3 targetFootprint = rootCol != null && rootCol.size.x > 0.5f
                ? rootCol.size
                : new Vector3(4.0f, 2.6f, 0.9f);

            DefensiveStructure def = prefabRoot.GetComponent<DefensiveStructure>();

            // Find or create the Lv. 1 visual container (preserving Lv. 2 & Lv. 3 tiers if present).
            Transform tier1Parent = null;
            if (def != null && def.levelVisualTiers != null && def.levelVisualTiers.Length > 0 && def.levelVisualTiers[0] != null)
            {
                tier1Parent = def.levelVisualTiers[0].transform;
            }
            else
            {
                Transform vt = prefabRoot.transform.Find("VisualTiers");
                if (vt != null) tier1Parent = vt.Find("Tier_1");
            }

            if (tier1Parent != null)
            {
                // Clear only Tier 1's old child meshes, leaving Tier 2 & Tier 3 untouched!
                for (int c = tier1Parent.childCount - 1; c >= 0; c--)
                {
                    Object.DestroyImmediate(tier1Parent.GetChild(c).gameObject);
                }
            }
            else
            {
                // No multi-tier setup yet: replace direct legacy meshes and put Lv. 1 under BuildingVisual.
                RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
                for (int c = prefabRoot.transform.childCount - 1; c >= 0; c--)
                {
                    Transform ch = prefabRoot.transform.GetChild(c);
                    string cn = ch.name.ToLowerInvariant();
                    if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("tier")) continue;
                    if (ch.GetComponentInChildren<Renderer>(true) != null)
                    {
                        Object.DestroyImmediate(ch.gameObject);
                    }
                }
                GameObject vis = new GameObject("BuildingVisual");
                vis.transform.SetParent(prefabRoot.transform, false);
                tier1Parent = vis.transform;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, tier1Parent);
            if (inst == null) inst = Object.Instantiate(modelAsset, tier1Parent);
            inst.name = "MeshySpikedPalisade_Lv1";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = Vector3.one;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            // Align wall segment's longer horizontal axis along local X so drag-wall snapping connects edge-to-edge!
            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.z > b.size.x * 1.15f)
            {
                inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * modelAsset.transform.localRotation;
                b = ComputeCombinedBounds(rends);
            }

            // Scale cleanly so X spans the wall segment width (slight +4% overlap so adjacent segments seal tightly) and ground at Y = 0.
            if (b.size.x > 0.01f)
            {
                float scale = (targetFootprint.x * 1.04f) / b.size.x;
                inst.transform.localScale = Vector3.one * scale;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Spiked Palisade FBX (URP/Lit + GPU Instancing, X-aligned & grounded Y=0) as Lv. 1 visual on PalisadeWall.prefab.");
    }

    [MenuItem("Tools/Buildings/Apply Meshy Stone Barricade (Lv. 2)")]
    public static void ApplyMeshyStoneBarricadeLv2()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Weathered_Stone_Barricade_20261116_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Weathered_Stone_Barricade_20261116_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/PalisadeWall.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Stone Barricade FBX at {modelPath}.");
            return;
        }

        // Clamp textures to 1024px & mark normal map properly.
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { meshyDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            Vector3 targetFootprint = rootCol != null && rootCol.size.x > 0.5f
                ? rootCol.size
                : new Vector3(4.0f, 2.6f, 0.9f);

            DefensiveStructure def = prefabRoot.GetComponent<DefensiveStructure>();

            // Find or create the Lv. 2 visual container (preserving Tier 1 Spiked Palisade & Tier 3 if present).
            Transform tier2Parent = null;
            if (def != null && def.levelVisualTiers != null && def.levelVisualTiers.Length >= 2 && def.levelVisualTiers[1] != null)
            {
                tier2Parent = def.levelVisualTiers[1].transform;
            }
            else
            {
                Transform vt = prefabRoot.transform.Find("VisualTiers");
                if (vt == null)
                {
                    GameObject vtGo = new GameObject("VisualTiers");
                    vtGo.transform.SetParent(prefabRoot.transform, false);
                    vt = vtGo.transform;
                }

                // Ensure Tier_1 exists (move BuildingVisual under Tier_1 if needed).
                Transform t1 = vt.Find("Tier_1");
                if (t1 == null)
                {
                    GameObject t1Go = new GameObject("Tier_1");
                    t1Go.transform.SetParent(vt, false);
                    t1 = t1Go.transform;
                    Transform bv = prefabRoot.transform.Find("BuildingVisual");
                    if (bv != null) bv.SetParent(t1, true);
                }

                tier2Parent = vt.Find("Tier_2");
                if (tier2Parent == null)
                {
                    GameObject t2Go = new GameObject("Tier_2");
                    t2Go.transform.SetParent(vt, false);
                    tier2Parent = t2Go.transform;
                }

                if (def != null)
                {
                    Transform t3 = vt.Find("Tier_3");
                    def.levelVisualTiers = t3 != null
                        ? new[] { t1.gameObject, tier2Parent.gameObject, t3.gameObject }
                        : new[] { t1.gameObject, tier2Parent.gameObject };
                }
            }

            // Clear only Tier 2's old child meshes.
            for (int c = tier2Parent.childCount - 1; c >= 0; c--)
            {
                Object.DestroyImmediate(tier2Parent.GetChild(c).gameObject);
            }

            // Temporarily activate Tier 2 so renderer bounds calculate cleanly, then deactivate for Lv. 1 prefab default.
            bool wasActive = tier2Parent.gameObject.activeSelf;
            tier2Parent.gameObject.SetActive(true);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, tier2Parent);
            if (inst == null) inst = Object.Instantiate(modelAsset, tier2Parent);
            inst.name = "MeshyWeatheredStoneBarricade_Lv2";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            // Align wall segment's longer horizontal axis along local X so drag-wall snapping connects edge-to-edge!
            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.z > b.size.x * 1.15f)
            {
                inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * modelAsset.transform.localRotation;
                b = ComputeCombinedBounds(rends);
            }

            if (b.size.x > 0.0001f)
            {
                float scale = (targetFootprint.x * 1.04f) / b.size.x;
                inst.transform.localScale *= scale;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                // Embed foundation 0.35m into the ground so stone walls never float on terrain slopes.
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY - 0.35f, -centerOffset.z);
            }

            // Default prefab state is Lv. 1 active, Lv. 2 hidden until upgraded.
            tier2Parent.gameObject.SetActive(false);

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Weathered Stone Barricade FBX (URP/Lit + GPU Instancing, X-aligned & grounded Y=0) as Lv. 2 visual on PalisadeWall.prefab.");
    }

    [MenuItem("Tools/Buildings/Apply Meshy Stone Wall (Lv. 3)")]
    public static void ApplyMeshyStoneWallLv3()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Stone_Wall_Structure_20261119_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Stone_Wall_Structure_20261119_texture.fbx";
        const string palisadePrefabPath = "Assets/Prefabs/Buildings/PalisadeWall.prefab";
        const string stoneWallPrefabPath = "Assets/Prefabs/Buildings/StoneWall.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Stone Wall Structure FBX at {modelPath}.");
            return;
        }

        // Clamp textures to 1024px & mark normal map properly.
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { meshyDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        // 1. Apply as Lv. 3 (Tier_3 / levelVisualTiers[2]) on PalisadeWall.prefab
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(palisadePrefabPath);
        try
        {
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            Vector3 targetFootprint = rootCol != null && rootCol.size.x > 0.5f
                ? rootCol.size
                : new Vector3(4.0f, 2.6f, 0.9f);

            DefensiveStructure def = prefabRoot.GetComponent<DefensiveStructure>();

            Transform vt = prefabRoot.transform.Find("VisualTiers");
            if (vt == null)
            {
                GameObject vtGo = new GameObject("VisualTiers");
                vtGo.transform.SetParent(prefabRoot.transform, false);
                vt = vtGo.transform;
            }

            Transform tier3Parent = null;
            if (def != null && def.levelVisualTiers != null && def.levelVisualTiers.Length >= 3 && def.levelVisualTiers[2] != null)
            {
                tier3Parent = def.levelVisualTiers[2].transform;
            }
            else
            {
                tier3Parent = vt.Find("Tier_3");
                if (tier3Parent == null)
                {
                    GameObject t3Go = new GameObject("Tier_3");
                    t3Go.transform.SetParent(vt, false);
                    tier3Parent = t3Go.transform;
                }

                if (def != null)
                {
                    GameObject t1Obj = (def.levelVisualTiers != null && def.levelVisualTiers.Length > 0 && def.levelVisualTiers[0] != null)
                        ? def.levelVisualTiers[0]
                        : vt.Find("Tier_1")?.gameObject;
                    GameObject t2Obj = (def.levelVisualTiers != null && def.levelVisualTiers.Length > 1 && def.levelVisualTiers[1] != null)
                        ? def.levelVisualTiers[1]
                        : vt.Find("Tier_2")?.gameObject;
                    def.levelVisualTiers = new[] { t1Obj, t2Obj, tier3Parent.gameObject };
                }
            }

            for (int c = tier3Parent.childCount - 1; c >= 0; c--)
            {
                Object.DestroyImmediate(tier3Parent.GetChild(c).gameObject);
            }

            tier3Parent.gameObject.SetActive(true);
            InstantiateFittedWallSegment(modelAsset, urpMat, tier3Parent, prefabRoot.transform.position, targetFootprint, "MeshyStoneWallStructure_Lv3");
            tier3Parent.gameObject.SetActive(false); // Default prefab starts at Lv. 1

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, palisadePrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        // 2. Also update StoneWall.prefab if it exists so standalone Stone Walls match Lv. 3 visually.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(stoneWallPrefabPath) != null)
        {
            GameObject swRoot = PrefabUtility.LoadPrefabContents(stoneWallPrefabPath);
            try
            {
                BoxCollider swCol = swRoot.GetComponent<BoxCollider>();
                Vector3 swFootprint = swCol != null && swCol.size.x > 0.5f
                    ? swCol.size
                    : new Vector3(4.0f, 3.0f, 1.0f);

                RemoveChildIfExists(swRoot.transform, "VisualTiers");
                RemoveChildIfExists(swRoot.transform, "BuildingVisual");
                for (int c = swRoot.transform.childCount - 1; c >= 0; c--)
                {
                    Transform ch = swRoot.transform.GetChild(c);
                    string cn = ch.name.ToLowerInvariant();
                    if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("garrison")) continue;
                    if (ch.GetComponentInChildren<Renderer>(true) != null)
                    {
                        Object.DestroyImmediate(ch.gameObject);
                    }
                }

                GameObject vis = new GameObject("BuildingVisual");
                vis.transform.SetParent(swRoot.transform, false);
                InstantiateFittedWallSegment(modelAsset, urpMat, vis.transform, swRoot.transform.position, swFootprint, "MeshyStoneWallStructure");

                PrefabUtility.SaveAsPrefabAsset(swRoot, stoneWallPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(swRoot);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Stone Wall Structure FBX (URP/Lit + GPU Instancing, X-aligned & grounded Y=0) as Lv. 3 on PalisadeWall.prefab (and StoneWall.prefab).");
    }

    private static void InstantiateFittedWallSegment(GameObject modelAsset, Material urpMat, Transform parent, Vector3 rootWorldPos, Vector3 targetFootprint, string instanceName)
    {
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, parent);
        if (inst == null) inst = Object.Instantiate(modelAsset, parent);
        inst.name = instanceName;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = modelAsset.transform.localRotation;
        inst.transform.localScale = modelAsset.transform.localScale;

        Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
        for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (urpMat != null)
        {
            for (int r = 0; r < rends.Length; r++)
            {
                rends[r].sharedMaterial = urpMat;
            }
        }

        Bounds b = ComputeCombinedBounds(rends);
        if (b.size.z > b.size.x * 1.15f)
        {
            inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * modelAsset.transform.localRotation;
            b = ComputeCombinedBounds(rends);
        }

        if (b.size.x > 0.0001f)
        {
            float scale = (targetFootprint.x * 1.04f) / b.size.x;
            inst.transform.localScale *= scale;
            b = ComputeCombinedBounds(rends);
            float bottomLocalY = b.min.y - rootWorldPos.y;
            Vector3 centerOffset = b.center - rootWorldPos;
            // Embed stone wall foundation 0.35m into the ground so it sits firmly on terrain slopes.
            inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY - 0.35f, -centerOffset.z);
        }
    }

    [MenuItem("Tools/Buildings/Apply Meshy Watchtower")]
    public static void ApplyMeshyWatchtower()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Mosswood_Lookout_20261114_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Mosswood_Lookout_20261114_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/Watchtower.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Watchtower FBX at {modelPath}.");
            return;
        }

        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { meshyDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            Vector3 targetFootprint = rootCol != null && rootCol.size.x > 0.5f
                ? rootCol.size
                : new Vector3(3.2f, 5.2f, 3.2f);

            DefensiveStructure def = prefabRoot.GetComponent<DefensiveStructure>();
            if (def != null) def.levelVisualTiers = null;

            RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
            RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
            RemoveChildIfExists(prefabRoot.transform, "Props");

            for (int c = prefabRoot.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = prefabRoot.transform.GetChild(c);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("garrison") || cn.Contains("pennant") || cn.Contains("banner")) continue;
                if (ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(prefabRoot.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
            inst.name = "MeshyMosswoodLookout";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            float fittedHeight = 5.4f;
            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.0001f && b.size.z > 0.0001f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                // Ensure the watchtower stands tall and imposing (~5.6m minimum).
                float minScaleForHeight = 5.6f / Mathf.Max(0.0001f, b.size.y);
                float finalScale = Mathf.Max(scaleXZ, minScaleForHeight);
                inst.transform.localScale *= finalScale;
                b = ComputeCombinedBounds(rends);
                fittedHeight = b.size.y;
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                Debug.Log($"[MeshyBuildingSwapTool] Watchtower Lv.1 fitted size={b.size}, scale={inst.transform.localScale}");
            }

            // Position GarrisonAnchor at deck surface + villager hip-pivot offset (~0.77 * towerHeight) so boots rest flush on the planks.
            Transform garr = prefabRoot.transform.Find("GarrisonAnchor");
            if (garr == null)
            {
                GameObject gGo = new GameObject("GarrisonAnchor");
                gGo.transform.SetParent(prefabRoot.transform, false);
                garr = gGo.transform;
            }
            garr.localPosition = new Vector3(0f, Mathf.Clamp(fittedHeight * 0.77f, 3.6f, 5.4f), 0f);
            if (def != null) def.garrisonAnchor = garr;

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Mosswood Lookout FBX (URP/Lit + GPU Instancing, grounded Y=0, GarrisonAnchor synced) to Watchtower.prefab.");
    }

    [MenuItem("Tools/Buildings/Apply Meshy Stone Watchtower (Lv. 2)")]
    public static void ApplyMeshyStoneWatchtowerLv2()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Watch_Tower_20261228_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Watch_Tower_20261228_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/Watchtower.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Stone Watchtower FBX at {modelPath}.");
            return;
        }

        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { meshyDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            Vector3 targetFootprint = rootCol != null && rootCol.size.x > 0.5f
                ? rootCol.size
                : new Vector3(3.4f, 6.0f, 3.4f);

            DefensiveStructure def = prefabRoot.GetComponent<DefensiveStructure>();

            Transform vt = prefabRoot.transform.Find("VisualTiers");
            if (vt == null)
            {
                GameObject vtGo = new GameObject("VisualTiers");
                vtGo.transform.SetParent(prefabRoot.transform, false);
                vt = vtGo.transform;
            }

            // Preserve Lv. 1 Mosswood Lookout inside Tier_1.
            Transform tier1 = vt.Find("Tier_1");
            if (tier1 == null)
            {
                GameObject t1Go = new GameObject("Tier_1");
                t1Go.transform.SetParent(vt, false);
                tier1 = t1Go.transform;
                Transform bv = prefabRoot.transform.Find("BuildingVisual");
                if (bv != null) bv.SetParent(tier1, true);
            }
            tier1.gameObject.SetActive(true);

            // Create/replace Tier_2 with Stone Watchtower.
            Transform tier2 = vt.Find("Tier_2");
            if (tier2 == null)
            {
                GameObject t2Go = new GameObject("Tier_2");
                t2Go.transform.SetParent(vt, false);
                tier2 = t2Go.transform;
            }
            for (int c = tier2.childCount - 1; c >= 0; c--)
            {
                Object.DestroyImmediate(tier2.GetChild(c).gameObject);
            }

            tier2.gameObject.SetActive(true);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, tier2);
            if (inst == null) inst = Object.Instantiate(modelAsset, tier2);
            inst.name = "MeshyStoneWatchTower_Lv2";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.0001f && b.size.z > 0.0001f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                float minScaleForHeight = 6.2f / Mathf.Max(0.0001f, b.size.y);
                float finalScale = Mathf.Max(scaleXZ, minScaleForHeight);
                inst.transform.localScale *= finalScale;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                Debug.Log($"[MeshyBuildingSwapTool] Watchtower Lv.2 fitted size={b.size}, scale={inst.transform.localScale}");
            }

            // Default prefab starts at Lv. 1 (Tier_1 active, Tier_2 hidden until upgraded).
            tier2.gameObject.SetActive(false);

            if (def != null)
            {
                def.levelVisualTiers = new[] { tier1.gameObject, tier2.gameObject };
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Stone Watch Tower FBX (URP/Lit + GPU Instancing, grounded Y=0) as Lv. 2 visual on Watchtower.prefab (Tier_1 = Mosswood Lookout, Tier_2 = Stone Watch Tower).");
    }

    [MenuItem("Tools/Buildings/Apply Meshy House (Lv. 1)")]
    public static void ApplyMeshyHouseLv1()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Rustic_Thatched_Hut_20261129_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Rustic_Thatched_Hut_20261129_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/House.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Rustic Thatched Hut FBX at {modelPath}.");
            return;
        }

        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { meshyDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 targetFootprint = GetBlacksmithReferenceFootprint();
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            if (rootCol != null)
            {
                rootCol.size = new Vector3(targetFootprint.x * 0.90f, targetFootprint.y, targetFootprint.z * 0.85f);
                rootCol.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }
            UnityEngine.AI.NavMeshObstacle navObs = prefabRoot.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (navObs != null)
            {
                navObs.size = new Vector3(targetFootprint.x * 0.86f, targetFootprint.y, targetFootprint.z * 0.82f);
                navObs.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }

            Transform vt = prefabRoot.transform.Find("VisualTiers");
            if (vt == null)
            {
                GameObject vtGo = new GameObject("VisualTiers");
                vtGo.transform.SetParent(prefabRoot.transform, false);
                vt = vtGo.transform;
            }

            Transform tier1 = vt.Find("Tier_1");
            if (tier1 == null)
            {
                GameObject t1Go = new GameObject("Tier_1");
                t1Go.transform.SetParent(vt, false);
                tier1 = t1Go.transform;
            }

            // Clear only Tier_1's old child meshes, preserving Tier_2, Tier_3, Props, and BackyardPlotAnchor!
            for (int c = tier1.childCount - 1; c >= 0; c--)
            {
                Object.DestroyImmediate(tier1.GetChild(c).gameObject);
            }

            tier1.gameObject.SetActive(true);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, tier1);
            if (inst == null) inst = Object.Instantiate(modelAsset, tier1);
            inst.name = "MeshyRusticThatchedHut_Lv1";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = Vector3.one;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.01f && b.size.z > 0.01f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                inst.transform.localScale = Vector3.one * scaleXZ;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Rustic Thatched Hut FBX (URP/Lit + GPU Instancing, grounded Y=0) as Lv. 1 visual (Tier_1) on House.prefab.");
    }

    [MenuItem("Tools/Buildings/Apply Meshy House (Lv. 2 & Lv. 3)")]
    public static void ApplyMeshyHouseLv2AndLv3()
    {
        const string dirLv2 = "Assets/Buildings/Meshy_AI_medieval_fantasy_farmhouse_3d_20260918_image-to-3d-texture_fbx";
        const string modelLv2 = dirLv2 + "/Meshy_AI_medieval_fantasy_farmhouse_3d_20260918_image-to-3d-texture.fbx";
        const string dirLv3 = "Assets/Buildings/Meshy_AI_Timberstone_Tavern_20260929_texture_fbx";
        const string modelLv3 = dirLv3 + "/Meshy_AI_Timberstone_Tavern_20260929_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/House.prefab";

        GameObject assetLv2 = AssetDatabase.LoadAssetAtPath<GameObject>(modelLv2);
        GameObject assetLv3 = AssetDatabase.LoadAssetAtPath<GameObject>(modelLv3);
        if (assetLv2 == null || assetLv3 == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Missing House Lv.2 or Lv.3 FBX ({modelLv2} / {modelLv3}).");
            return;
        }

        ClampAndFixTexturesInDir(dirLv2);
        ClampAndFixTexturesInDir(dirLv3);

        Material matLv2 = BuildOrUpdateUrpMaterialForModel(modelLv2, Path.GetFileNameWithoutExtension(modelLv2));
        Material matLv3 = BuildOrUpdateUrpMaterialForModel(modelLv3, Path.GetFileNameWithoutExtension(modelLv3));

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 baseFootprint = GetBlacksmithReferenceFootprint();

            Transform vt = prefabRoot.transform.Find("VisualTiers");
            if (vt == null)
            {
                GameObject vtGo = new GameObject("VisualTiers");
                vtGo.transform.SetParent(prefabRoot.transform, false);
                vt = vtGo.transform;
            }

            ApplyHouseTierModel(vt, "Tier_2", assetLv2, matLv2, prefabRoot.transform.position, baseFootprint * 1.38f, "MeshyMedievalFarmhouse_Lv2", defaultActive: false);
            ApplyHouseTierModel(vt, "Tier_3", assetLv3, matLv3, prefabRoot.transform.position, baseFootprint * 1.48f, "MeshyTimberstoneTavern_Lv3", defaultActive: false);

            Transform tier1 = vt.Find("Tier_1");
            if (tier1 != null) tier1.gameObject.SetActive(true);

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Medieval Fantasy Farmhouse (Tier_2 / Lv. 2) and Meshy Timberstone Tavern (Tier_3 / Lv. 3) to House.prefab (URP/Lit + GPU Instancing, grounded Y=0).");
    }

    private static void ClampAndFixTexturesInDir(string dir)
    {
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { dir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(tp) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (tp.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty) ti.SaveAndReimport();
        }
    }

    private static void ApplyHouseTierModel(Transform visualTiers, string tierName, GameObject modelAsset, Material urpMat, Vector3 rootWorldPos, Vector3 targetFootprint, string instanceName, bool defaultActive)
    {
        Transform tier = visualTiers.Find(tierName);
        if (tier == null)
        {
            GameObject tGo = new GameObject(tierName);
            tGo.transform.SetParent(visualTiers, false);
            tier = tGo.transform;
        }

        for (int c = tier.childCount - 1; c >= 0; c--)
        {
            Object.DestroyImmediate(tier.GetChild(c).gameObject);
        }

        tier.gameObject.SetActive(true);
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, tier);
        if (inst == null) inst = Object.Instantiate(modelAsset, tier);
        inst.name = instanceName;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = modelAsset.transform.localRotation;
        inst.transform.localScale = modelAsset.transform.localScale;

        Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
        for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (urpMat != null)
        {
            for (int r = 0; r < rends.Length; r++)
            {
                rends[r].sharedMaterial = urpMat;
            }
        }

        Bounds b = ComputeCombinedBounds(rends);
        if (b.size.x > 0.0001f && b.size.z > 0.0001f)
        {
            float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
            inst.transform.localScale *= scaleXZ;
            b = ComputeCombinedBounds(rends);
            float bottomLocalY = b.min.y - rootWorldPos.y;
            Vector3 centerOffset = b.center - rootWorldPos;
            inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
            Debug.Log($"[MeshyBuildingSwapTool] {instanceName} fitted size={b.size}, scale={inst.transform.localScale}");
        }

        tier.gameObject.SetActive(defaultActive);
    }

    [MenuItem("Tools/Buildings/Re-Apply All Meshy Buildings")]
    public static void ReapplyAllMeshyBuildings()
    {
        ApplyMeshyBlacksmithAge2();
        ApplyMeshySpikedPalisadeLv1();
        ApplyMeshyStoneBarricadeLv2();
        ApplyMeshyStoneWallLv3();
        ApplyMeshyWatchtower();
        ApplyMeshyStoneWatchtowerLv2();
        ApplyMeshyHouseLv1();
        ApplyMeshyHouseLv2AndLv3();
        ApplyMeshyWoodcutterCabin();
        Debug.Log("[MeshyBuildingSwapTool] Re-applied all Meshy buildings with native FBX upright rotations preserved!");
    }

    [MenuItem("Tools/Buildings/Apply Meshy Woodcutter Cabin")]
    public static void ApplyMeshyWoodcutterCabin()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_medieval_woodcutter_cabin_3d_20260908_image-to-3d-texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_medieval_woodcutter_cabin_3d_20260908_image-to-3d-texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/Woodcutter.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Woodcutter Cabin FBX at {modelPath}.");
            return;
        }

        ClampAndFixTexturesInDir(meshyDir);

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        // Wire optional warm window emission map if present.
        Texture2D emissionTex = AssetDatabase.LoadAssetAtPath<Texture2D>(meshyDir + "/" + modelName + "_emission.png");
        if (urpMat != null && emissionTex != null)
        {
            urpMat.SetTexture("_EmissionMap", emissionTex);
            urpMat.SetColor("_EmissionColor", new Color(1.0f, 0.78f, 0.42f, 1f));
            urpMat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(urpMat);
        }

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 targetFootprint = GetBlacksmithReferenceFootprint();
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            if (rootCol != null)
            {
                rootCol.size = new Vector3(targetFootprint.x * 0.90f, targetFootprint.y, targetFootprint.z * 0.85f);
                rootCol.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }
            UnityEngine.AI.NavMeshObstacle navObs = prefabRoot.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (navObs != null)
            {
                navObs.size = new Vector3(targetFootprint.x * 0.86f, targetFootprint.y, targetFootprint.z * 0.82f);
                navObs.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }

            // Keep the same cabin visual on all levels (remove tiered container so EntityLevel doesn't swap it).
            RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
            RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
            RemoveChildIfExists(prefabRoot.transform, "Props");

            for (int c = prefabRoot.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = prefabRoot.transform.GetChild(c);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant") || cn.Contains("banner")) continue;
                if (ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(prefabRoot.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
            inst.name = "MeshyWoodcutterCabin";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.0001f && b.size.z > 0.0001f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                inst.transform.localScale *= scaleXZ;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                Debug.Log($"[MeshyBuildingSwapTool] WoodcutterCabin fitted size={b.size}, scale={inst.transform.localScale}");
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Woodcutter Cabin FBX (URP/Lit + Emission + GPU Instancing, upright & grounded Y=0, constant across all levels) to Woodcutter.prefab.");
    }

    private static Vector3 GetBlacksmithReferenceFootprint()
    {
        const string bsPath = "Assets/Prefabs/Buildings/Blacksmith.prefab";
        GameObject bsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(bsPath);
        if (bsPrefab != null)
        {
            Renderer[] rends = bsPrefab.GetComponentsInChildren<Renderer>(true);
            Bounds b = ComputeCombinedBounds(rends);
            float maxXZ = Mathf.Max(b.size.x, b.size.z);
            if (maxXZ > 4.5f)
            {
                return new Vector3(maxXZ, Mathf.Max(4.2f, b.size.y), maxXZ);
            }
        }
        return new Vector3(6.6f, 4.2f, 6.6f);
    }

    [MenuItem("Tools/Buildings/Apply Meshy StorageHouse (Lv. 2)")]
    public static void ApplyMeshyStorageHouseLv2()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Merchant_Warehouse_20261007_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Merchant_Warehouse_20261007_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/StorageHouse.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Merchant Warehouse FBX at {modelPath}.");
            return;
        }

        ClampAndFixTexturesInDir(meshyDir);

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 targetFootprint = GetBlacksmithReferenceFootprint() * 1.10f;

            Transform vt = prefabRoot.transform.Find("VisualTiers");
            if (vt == null)
            {
                GameObject vtGo = new GameObject("VisualTiers");
                vtGo.transform.SetParent(prefabRoot.transform, false);
                vt = vtGo.transform;
            }

            // Ensure Tier_1 stays active and untouched.
            Transform tier1 = vt.Find("Tier_1");
            if (tier1 == null)
            {
                GameObject t1Go = new GameObject("Tier_1");
                t1Go.transform.SetParent(vt, false);
                tier1 = t1Go.transform;
                Transform bv = prefabRoot.transform.Find("BuildingVisual");
                if (bv != null) bv.SetParent(tier1, true);
            }
            tier1.gameObject.SetActive(true);

            // Replace only Tier_2 with Merchant Warehouse (hidden by default on Lv. 1).
            Transform tier2 = vt.Find("Tier_2");
            if (tier2 == null)
            {
                GameObject t2Go = new GameObject("Tier_2");
                t2Go.transform.SetParent(vt, false);
                tier2 = t2Go.transform;
            }

            for (int c = tier2.childCount - 1; c >= 0; c--)
            {
                Object.DestroyImmediate(tier2.GetChild(c).gameObject);
            }

            tier2.gameObject.SetActive(true);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, tier2);
            if (inst == null) inst = Object.Instantiate(modelAsset, tier2);
            inst.name = "MeshyMerchantWarehouse_Lv2";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.0001f && b.size.z > 0.0001f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                inst.transform.localScale *= scaleXZ;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                Debug.Log($"[MeshyBuildingSwapTool] StorageHouse Lv.2 fitted size={b.size}, scale={inst.transform.localScale}");
            }

            tier2.gameObject.SetActive(false);

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Merchant Warehouse FBX (URP/Lit + GPU Instancing, upright & grounded Y=0) as Lv. 2 visual (Tier_2) on StorageHouse.prefab.");
    }

    [MenuItem("Tools/Buildings/Apply Meshy StorageHouse (Lv. 1 & Lv. 3)")]
    public static void ApplyMeshyStorageHouseLv1AndLv3()
    {
        const string dirLv1 = "Assets/Buildings/Meshy_AI_Rustic_Merchant_Stall_20260924_texture_fbx";
        const string modelLv1 = dirLv1 + "/Meshy_AI_Rustic_Merchant_Stall_20260924_texture.fbx";
        const string dirLv3 = "Assets/Buildings/Meshy_AI_Old_Stone_Manor_20261115_texture_fbx";
        const string modelLv3 = dirLv3 + "/Meshy_AI_Old_Stone_Manor_20261115_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/StorageHouse.prefab";

        GameObject assetLv1 = AssetDatabase.LoadAssetAtPath<GameObject>(modelLv1);
        GameObject assetLv3 = AssetDatabase.LoadAssetAtPath<GameObject>(modelLv3);
        if (assetLv1 == null || assetLv3 == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Missing StorageHouse Lv.1 or Lv.3 FBX ({modelLv1} / {modelLv3}).");
            return;
        }

        ClampAndFixTexturesInDir(dirLv1);
        ClampAndFixTexturesInDir(dirLv3);

        Material matLv1 = BuildOrUpdateUrpMaterialForModel(modelLv1, Path.GetFileNameWithoutExtension(modelLv1));
        Material matLv3 = BuildOrUpdateUrpMaterialForModel(modelLv3, Path.GetFileNameWithoutExtension(modelLv3));

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 baseFootprint = GetBlacksmithReferenceFootprint();

            Transform vt = prefabRoot.transform.Find("VisualTiers");
            if (vt == null)
            {
                GameObject vtGo = new GameObject("VisualTiers");
                vtGo.transform.SetParent(prefabRoot.transform, false);
                vt = vtGo.transform;
            }

            ApplyScaledTierModel(vt, "Tier_1", assetLv1, matLv1, prefabRoot.transform.position, baseFootprint * 0.95f, "MeshyRusticMerchantStall_Lv1", defaultActive: true);
            ApplyScaledTierModel(vt, "Tier_3", assetLv3, matLv3, prefabRoot.transform.position, baseFootprint * 1.22f, "MeshyOldStoneManor_Lv3", defaultActive: false);

            Transform tier2 = vt.Find("Tier_2");
            if (tier2 != null) tier2.gameObject.SetActive(false);

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Rustic Merchant Stall (Tier_1 / Lv. 1) and Meshy Old Stone Manor (Tier_3 / Lv. 3) to StorageHouse.prefab.");
    }

    private static void ApplyScaledTierModel(Transform visualTiers, string tierName, GameObject modelAsset, Material urpMat, Vector3 rootWorldPos, Vector3 targetFootprint, string instanceName, bool defaultActive)
    {
        Transform tier = visualTiers.Find(tierName);
        if (tier == null)
        {
            GameObject tGo = new GameObject(tierName);
            tGo.transform.SetParent(visualTiers, false);
            tier = tGo.transform;
        }

        for (int c = tier.childCount - 1; c >= 0; c--)
        {
            Object.DestroyImmediate(tier.GetChild(c).gameObject);
        }

        tier.gameObject.SetActive(true);
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, tier);
        if (inst == null) inst = Object.Instantiate(modelAsset, tier);
        inst.name = instanceName;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = modelAsset.transform.localRotation;
        inst.transform.localScale = modelAsset.transform.localScale;

        Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
        for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (urpMat != null)
        {
            for (int r = 0; r < rends.Length; r++)
            {
                rends[r].sharedMaterial = urpMat;
            }
        }

        Bounds b = ComputeCombinedBounds(rends);
        if (b.size.x > 0.0001f && b.size.z > 0.0001f)
        {
            float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
            inst.transform.localScale *= scaleXZ;
            b = ComputeCombinedBounds(rends);
            float bottomLocalY = b.min.y - rootWorldPos.y;
            Vector3 centerOffset = b.center - rootWorldPos;
            inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
            Debug.Log($"[MeshyBuildingSwapTool] {instanceName} fitted size={b.size}, scale={inst.transform.localScale}");
        }

        tier.gameObject.SetActive(defaultActive);
    }

    [MenuItem("Tools/Buildings/Apply Meshy Ore Smelter")]
    public static void ApplyMeshyOreSmelter()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Emberforge_Workshop_20260926_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Emberforge_Workshop_20260926_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/Smelter.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Emberforge Workshop FBX at {modelPath}.");
            return;
        }

        ClampAndFixTexturesInDir(meshyDir);

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 targetFootprint = GetBlacksmithReferenceFootprint();
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            if (rootCol != null)
            {
                rootCol.size = new Vector3(targetFootprint.x * 0.90f, targetFootprint.y, targetFootprint.z * 0.85f);
                rootCol.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }
            UnityEngine.AI.NavMeshObstacle navObs = prefabRoot.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (navObs != null)
            {
                navObs.size = new Vector3(targetFootprint.x * 0.86f, targetFootprint.y, targetFootprint.z * 0.82f);
                navObs.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }

            RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
            RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
            RemoveChildIfExists(prefabRoot.transform, "Props");

            for (int c = prefabRoot.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = prefabRoot.transform.GetChild(c);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant") || cn.Contains("banner")) continue;
                if (ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(prefabRoot.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
            inst.name = "MeshyEmberforgeWorkshop";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.0001f && b.size.z > 0.0001f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                inst.transform.localScale *= scaleXZ;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                Debug.Log($"[MeshyBuildingSwapTool] OreSmelter fitted size={b.size}, scale={inst.transform.localScale}");
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        BuildingDefinition smelterDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/Data/Buildings/Smelter.asset");
        if (smelterDef != null)
        {
            smelterDef.requiredKeepLevel = 2;
            EditorUtility.SetDirty(smelterDef);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Emberforge Workshop FBX (URP/Lit + GPU Instancing, upright & grounded Y=0) to Smelter.prefab and locked Smelter.asset to Age II (Keep Lv. 2).");
    }

    [MenuItem("Tools/Buildings/Apply Meshy Barracks")]
    public static void ApplyMeshyBarracks()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Palisade_Outpost_20260915_texture_fbx";
        const string modelPath = meshyDir + "/Meshy_AI_Palisade_Outpost_20260915_texture.fbx";
        const string targetPrefabPath = "Assets/Prefabs/Buildings/Barracks.prefab";

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Palisade Outpost FBX at {modelPath}.");
            return;
        }

        ClampAndFixTexturesInDir(meshyDir);

        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 targetFootprint = GetBlacksmithReferenceFootprint() * 1.25f;
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            if (rootCol != null)
            {
                rootCol.size = new Vector3(targetFootprint.x * 0.90f, targetFootprint.y, targetFootprint.z * 0.85f);
                rootCol.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }
            UnityEngine.AI.NavMeshObstacle navObs = prefabRoot.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (navObs != null)
            {
                navObs.size = new Vector3(targetFootprint.x * 0.86f, targetFootprint.y, targetFootprint.z * 0.82f);
                navObs.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }

            RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
            RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
            RemoveChildIfExists(prefabRoot.transform, "Props");

            for (int c = prefabRoot.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = prefabRoot.transform.GetChild(c);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant") || cn.Contains("banner")) continue;
                if (ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(prefabRoot.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
            inst.name = "MeshyPalisadeOutpost";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.0001f && b.size.z > 0.0001f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                inst.transform.localScale *= scaleXZ;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                Debug.Log($"[MeshyBuildingSwapTool] Barracks fitted size={b.size}, scale={inst.transform.localScale}");
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MeshyBuildingSwapTool] Applied Meshy Palisade Outpost FBX (URP/Lit + GPU Instancing, upright & grounded Y=0) to Barracks.prefab.");
    }

    [MenuItem("Tools/Buildings/Apply Meshy Sawpit")]
    public static void ApplyMeshySawpit()
    {
        ApplySingleMeshyModelToPrefab(
            "Assets/Buildings/Meshy_AI_Thatchwood_Workshop_20261101_texture_fbx",
            "Meshy_AI_Thatchwood_Workshop_20261101_texture.fbx",
            "Assets/Prefabs/Buildings/Sawpit.prefab",
            "MeshyThatchwoodWorkshop",
            1.0f);
    }

    [MenuItem("Tools/Buildings/Apply Meshy Stonecutter")]
    public static void ApplyMeshyStonecutter()
    {
        ApplySingleMeshyModelToPrefab(
            "Assets/Buildings/Meshy_AI_settlers_stonemason_3d_20261125_image-to-3d-texture_fbx",
            "Meshy_AI_settlers_stonemason_3d_20261125_image-to-3d-texture.fbx",
            "Assets/Prefabs/Buildings/Stonecutter.prefab",
            "MeshySettlersStonemason",
            1.0f);
    }

    [MenuItem("Tools/Buildings/Apply Meshy Keep Lv1")]
    public static void ApplyMeshyKeepLv1()
    {
        const string meshyDir = "Assets/Buildings/Meshy_AI_Medieval_Wooden_Tent_with_Table_and_20261231_texture_fbx";
        const string fbxName = "Meshy_AI_Medieval_Wooden_Tent_with_Table_and_20261231_texture.fbx";
        string modelPath = $"{meshyDir}/{fbxName}";
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load Keep Lv.1 FBX at {modelPath}.");
            return;
        }

        ClampAndFixTexturesInDir(meshyDir);
        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        KeepBuilding[] keeps = Object.FindObjectsByType<KeepBuilding>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (keeps.Length == 0)
        {
            GameObject campfire = GameObject.Find("Campfire");
            if (campfire != null)
            {
                KeepBuilding kb = campfire.GetComponent<KeepBuilding>() ?? campfire.AddComponent<KeepBuilding>();
                keeps = new[] { kb };
            }
        }

        // 20% smaller than previous 1.15x Blacksmith footprint -> 0.92x.
        Vector3 targetFootprint = GetBlacksmithReferenceFootprint() * (1.15f * 0.80f);
        int updated = 0;

        for (int i = 0; i < keeps.Length; i++)
        {
            KeepBuilding keep = keeps[i];
            if (keep == null) continue;
            Undo.RegisterCompleteObjectUndo(keep.gameObject, "Apply Meshy Keep Lv1");
            ApplyKeepLv1VisualToTarget(keep, modelAsset, urpMat, targetFootprint);
            EditorUtility.SetDirty(keep);
            EditorUtility.SetDirty(keep.gameObject);
            updated++;
        }

        // Also update the buildable Town Center (VillageCamp.prefab) so newly built Town Centers match.
        const string villageCampPrefabPath = "Assets/Prefabs/Buildings/VillageCamp.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(villageCampPrefabPath) != null)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(villageCampPrefabPath);
            try
            {
                KeepBuilding prefabKeep = prefabRoot.GetComponent<KeepBuilding>();
                if (prefabKeep != null)
                {
                    ApplyKeepLv1VisualToTarget(prefabKeep, modelAsset, urpMat, targetFootprint);
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, villageCampPrefabPath);
                    updated++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[MeshyBuildingSwapTool] Applied Meshy Keep Lv1 (-20% scale, {fbxName}, URP/Lit + GPU Instancing, grounded Y=0) to {updated} Keep(s)/Prefab(s).");
    }

    private static void ApplyKeepLv1VisualToTarget(KeepBuilding keep, GameObject modelAsset, Material urpMat, Vector3 targetFootprint)
    {
        // Remove old procedural StarterMedievalTent & previous KeepVisual_Lv1.
        RemoveChildIfExists(keep.transform, "StarterMedievalTent");
        RemoveChildIfExists(keep.transform, "KeepVisual_Lv1");

        // Hide legacy campfire stones/flame children while keeping Lv2/Lv3 tier visuals & anchors intact.
        for (int c = 0; c < keep.transform.childCount; c++)
        {
            Transform ch = keep.transform.GetChild(c);
            string cn = ch.name.ToLowerInvariant();
            if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant") || cn.Contains("banner") ||
                cn.Contains("accent") || cn.Contains("lv2") || cn.Contains("lv3") || cn.Contains("tier2") || cn.Contains("tier3") ||
                cn.Contains("hall") || cn.Contains("keep"))
            {
                continue;
            }
            if (ch.GetComponentInChildren<Renderer>(true) != null)
            {
                ch.gameObject.SetActive(false);
            }
        }

        GameObject lv1Root = new GameObject("KeepVisual_Lv1");
        lv1Root.transform.SetParent(keep.transform, false);
        lv1Root.transform.localPosition = Vector3.zero;
        lv1Root.transform.localRotation = Quaternion.identity;
        lv1Root.transform.localScale = Vector3.one;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, lv1Root.transform);
        if (inst == null) inst = Object.Instantiate(modelAsset, lv1Root.transform);
        inst.name = "MeshyKeepLv1Tent";
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = modelAsset.transform.localRotation;
        inst.transform.localScale = modelAsset.transform.localScale;

        Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
        for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (urpMat != null)
        {
            for (int r = 0; r < rends.Length; r++)
            {
                rends[r].sharedMaterial = urpMat;
            }
        }

        Bounds b = ComputeCombinedBounds(rends);
        if (b.size.x > 0.0001f && b.size.z > 0.0001f)
        {
            float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
            inst.transform.localScale *= scaleXZ;
            b = ComputeCombinedBounds(rends);
            float bottomLocalY = b.min.y - keep.transform.position.y;
            Vector3 centerOffset = b.center - keep.transform.position;
            inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
            Debug.Log($"[MeshyBuildingSwapTool] Keep Lv1 fitted size={b.size}, scale={inst.transform.localScale}");
        }

        // Wire tierVisuals[0] so Keep Lv.1 -> Lv.2 -> Lv.3 upgrades switch cleanly!
        if (keep.tierVisuals == null || keep.tierVisuals.Length < 1)
        {
            keep.tierVisuals = new GameObject[] { lv1Root };
        }
        else
        {
            keep.tierVisuals[0] = lv1Root;
        }
        lv1Root.SetActive(keep.Level <= 1);

        BoxCollider rootCol = keep.GetComponent<BoxCollider>();
        if (rootCol != null)
        {
            rootCol.size = new Vector3(targetFootprint.x * 0.88f, Mathf.Max(2.4f, targetFootprint.y), targetFootprint.z * 0.84f);
            rootCol.center = new Vector3(0f, rootCol.size.y * 0.5f, 0f);
        }

        UnityEngine.AI.NavMeshObstacle navObs = keep.GetComponent<UnityEngine.AI.NavMeshObstacle>();
        if (navObs != null)
        {
            navObs.size = new Vector3(targetFootprint.x * 0.84f, Mathf.Max(2.4f, targetFootprint.y), targetFootprint.z * 0.80f);
            navObs.center = new Vector3(0f, navObs.size.y * 0.5f, 0f);
        }
    }

    [MenuItem("Tools/Buildings/Apply Meshy Stone Camp")]
    public static void ApplyMeshyStoneCamp()
    {
        ApplySingleMeshyModelToPrefab(
            "Assets/Buildings/Meshy_AI_remeshed_stonecutter_camp_10k_20261208_texture_remesh_tri_fbx",
            "Meshy_AI_remeshed_stonecutter_camp_10k_20261208_texture_remesh_tri.fbx",
            "Assets/Prefabs/Buildings/StoneCamp.prefab",
            "MeshyStoneCamp",
            1.0f);
    }

    private static void ApplySingleMeshyModelToPrefab(string meshyDir, string fbxFileName, string targetPrefabPath, string instanceName, float footprintMult)
    {
        string modelPath = $"{meshyDir}/{fbxFileName}";
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[MeshyBuildingSwapTool] Could not load FBX at {modelPath}.");
            return;
        }

        ClampAndFixTexturesInDir(meshyDir);
        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
        try
        {
            Vector3 targetFootprint = GetBlacksmithReferenceFootprint() * footprintMult;
            BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
            if (rootCol != null)
            {
                rootCol.size = new Vector3(targetFootprint.x * 0.90f, targetFootprint.y, targetFootprint.z * 0.85f);
                rootCol.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }
            UnityEngine.AI.NavMeshObstacle navObs = prefabRoot.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (navObs != null)
            {
                navObs.size = new Vector3(targetFootprint.x * 0.86f, targetFootprint.y, targetFootprint.z * 0.82f);
                navObs.center = new Vector3(0f, targetFootprint.y * 0.5f, 0f);
            }

            RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
            RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
            RemoveChildIfExists(prefabRoot.transform, "Props");

            for (int c = prefabRoot.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = prefabRoot.transform.GetChild(c);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant") || cn.Contains("banner")) continue;
                if (ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(prefabRoot.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
            inst.name = instanceName;
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (urpMat != null)
            {
                for (int r = 0; r < rends.Length; r++)
                {
                    rends[r].sharedMaterial = urpMat;
                }
            }

            Bounds b = ComputeCombinedBounds(rends);
            if (b.size.x > 0.0001f && b.size.z > 0.0001f)
            {
                float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                inst.transform.localScale *= scaleXZ;
                b = ComputeCombinedBounds(rends);
                float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                Vector3 centerOffset = b.center - prefabRoot.transform.position;
                inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                Debug.Log($"[MeshyBuildingSwapTool] {instanceName} fitted size={b.size}, scale={inst.transform.localScale}");
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[MeshyBuildingSwapTool] Applied {fbxFileName} (URP/Lit + GPU Instancing, upright & grounded Y=0) to {targetPrefabPath}.");
    }
}
