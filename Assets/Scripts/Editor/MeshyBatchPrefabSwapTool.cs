#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click, idempotent Editor tool ([MenuItem("Tools/Buildings/Apply Batch Meshy Buildings")])
/// that upgrades URP/Lit + GPU-Instanced materials (base_color + normal, clamped <= 1024px)
/// and applies all 9 newly generated Meshy API .fbx models from Assets/Buildings/:
/// - blacksmith         -> Assets/Prefabs/Buildings/Blacksmith.prefab
/// - house_lv1/lv2/lv3  -> Assets/Prefabs/Buildings/House.prefab (tier visuals)
/// - storage_house_lv1/2-> Assets/Prefabs/Buildings/StorageHouse.prefab (tier visuals)
/// - keep_lv2/lv3       -> scene KeepBuilding tierVisuals[1..2] (preserving Keep Lv. 1!)
/// - well               -> scene Well visual
/// </summary>
public static class MeshyBatchPrefabSwapTool
{
    private const string BuildingsDir = "Assets/Buildings";
    private const string GeneratedMatsDir = "Assets/Materials/Buildings/MeshyBatch";

    [MenuItem("Tools/Buildings/Apply Batch Meshy Buildings")]
    public static void ApplyAllBatchMeshyBuildings()
    {
        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder(GeneratedMatsDir);

        int applied = 0;

        // 1. Blacksmith
        if (ApplySinglePrefab("blacksmith", "Assets/Prefabs/Buildings/Blacksmith.prefab", new Vector3(5.6f, 4.2f, 5.2f)))
            applied++;

        // 2. House Lv. 1 / Lv. 2 / Lv. 3
        if (ApplyTieredPrefab("Assets/Prefabs/Buildings/House.prefab",
                new[] { "house_lv1", "house_lv2", "house_lv3" },
                new[]
                {
                    new Vector3(5.0f, 3.8f, 5.0f),
                    new Vector3(6.2f, 5.4f, 6.0f),
                    new Vector3(6.8f, 6.2f, 6.4f)
                }))
            applied++;

        // 3. Storage House Lv. 1 / Lv. 2 / Lv. 3
        if (ApplyTieredPrefab("Assets/Prefabs/Buildings/StorageHouse.prefab",
                new[] { "storage_house_lv1", "storage_house_lv2", "storage_house_lv3" },
                new[]
                {
                    new Vector3(5.8f, 4.0f, 5.2f),
                    new Vector3(6.8f, 4.8f, 6.2f),
                    new Vector3(7.6f, 5.6f, 6.8f)
                }))
            applied++;

        // 4. Civic, Economy, Harvesting, Military & Defense Buildings
        if (ApplySinglePrefab("research_hall",     "Assets/Prefabs/Buildings/ResearchHall.prefab",     new Vector3(8.2f, 6.4f, 7.0f))) applied++;
        if (ApplySinglePrefab("armorer",           "Assets/Prefabs/Buildings/Armorer.prefab",          new Vector3(6.0f, 4.4f, 5.4f))) applied++;
        if (ApplySinglePrefab("granary",           "Assets/Prefabs/Buildings/Granary.prefab",          new Vector3(6.2f, 4.8f, 5.6f))) applied++;
        if (ApplySinglePrefab("shieldmaker",       "Assets/Prefabs/Buildings/Shieldmaker.prefab",      new Vector3(5.8f, 4.2f, 5.2f))) applied++;
        if (ApplySinglePrefab("tavern",            "Assets/Prefabs/Buildings/Tavern.prefab",           new Vector3(6.8f, 5.2f, 6.0f))) applied++;
        if (ApplySinglePrefab("trading_post",      "Assets/Prefabs/Buildings/TradingPost.prefab",      new Vector3(6.8f, 4.8f, 5.8f))) applied++;
        if (ApplySinglePrefab("bakery_mill",       "Assets/Prefabs/Buildings/BakeryMill.prefab",       new Vector3(6.4f, 5.2f, 5.8f))) applied++;
        if (ApplySinglePrefab("farm_field",        "Assets/Prefabs/Buildings/FarmField.prefab",        new Vector3(14.5f, 4.6f, 13.5f))) applied++;
        if (ApplySinglePrefab("fishermans_hut",    "Assets/Prefabs/Buildings/FishermanHut.prefab",     new Vector3(5.6f, 4.0f, 5.2f))) applied++;
        if (ApplySinglePrefab("foresters_lodge",   "Assets/Prefabs/Buildings/ForesterLodge.prefab",    new Vector3(5.8f, 4.2f, 5.4f))) applied++;
        if (ApplySinglePrefab("livestock_pasture", "Assets/Prefabs/Buildings/LivestockPasture.prefab", new Vector3(11.5f, 4.0f, 10.5f))) applied++;
        if (ApplySinglePrefab("mining_camp",       "Assets/Prefabs/Buildings/StoneCamp.prefab",        new Vector3(6.4f, 4.4f, 5.8f))) applied++;
        if (ApplySinglePrefab("mining_pit",        "Assets/Prefabs/Buildings/MiningPit.prefab",        new Vector3(7.4f, 4.8f, 6.8f))) applied++;
        if (ApplySinglePrefab("ore_smelter",       "Assets/Prefabs/Buildings/Smelter.prefab",          new Vector3(6.4f, 4.8f, 5.8f))) applied++;
        if (ApplySinglePrefab("sawpit",            "Assets/Prefabs/Buildings/Sawpit.prefab",           new Vector3(6.2f, 4.2f, 5.4f))) applied++;
        if (ApplySinglePrefab("stonecutter",       "Assets/Prefabs/Buildings/Stonecutter.prefab",      new Vector3(6.0f, 4.4f, 5.4f))) applied++;
        if (ApplySinglePrefab("tailor_tannery",    "Assets/Prefabs/Buildings/TailorTannery.prefab",    new Vector3(5.8f, 4.2f, 5.2f))) applied++;
        if (ApplySinglePrefab("woodcutter",        "Assets/Prefabs/Buildings/Woodcutter.prefab",       new Vector3(5.8f, 4.2f, 5.2f))) applied++;
        if (ApplySinglePrefab("archery_range",     "Assets/Prefabs/Buildings/ArcheryRange.prefab",     new Vector3(6.4f, 4.2f, 5.6f))) applied++;
        if (ApplySinglePrefab("barracks",       "Assets/Prefabs/Buildings/Barracks.prefab",      new Vector3(7.0f, 5.0f, 6.2f))) applied++;
        if (ApplySinglePrefab("siege_workshop", "Assets/Prefabs/Buildings/SiegeWorkshop.prefab", new Vector3(7.4f, 4.8f, 6.4f))) applied++;
        if (ApplySinglePrefab("stable",         "Assets/Prefabs/Buildings/Stable.prefab",        new Vector3(7.2f, 4.6f, 5.8f))) applied++;
        if (ApplyTieredPrefab("Assets/Prefabs/Buildings/PalisadeWall.prefab",
                new[] { "palisade_wall", "stone_wall", "stone_wall" },
                new[]
                {
                    new Vector3(4.2f, 3.2f, 1.4f),
                    new Vector3(4.2f, 3.8f, 1.6f),
                    new Vector3(4.2f, 4.1f, 1.65f)
                }))
            applied++;
        if (ApplySinglePrefab("stone_wall",        "Assets/Prefabs/Buildings/StoneWall.prefab",        new Vector3(4.2f, 3.8f, 1.6f))) applied++;
        if (ApplySinglePrefab("wooden_gate",       "Assets/Prefabs/Buildings/WoodenGate.prefab",       new Vector3(4.8f, 4.4f, 2.2f))) applied++;
        if (ApplySinglePrefab("wooden_bridge",     "Assets/Prefabs/Buildings/WoodenBridge.prefab",     new Vector3(11.0f, 2.6f, 4.8f))) applied++;

        // 5. Watchtower Lv. 1 / Lv. 2 / Lv. 3
        if (ApplyTieredPrefab("Assets/Prefabs/Buildings/Watchtower.prefab",
                new[] { "watchtower_lv1", "watchtower_lv2", "watchtower_lv2" },
                new[]
                {
                    new Vector3(3.8f, 7.6f, 3.8f),
                    new Vector3(4.4f, 9.2f, 4.4f),
                    new Vector3(4.6f, 9.8f, 4.6f)
                }))
            applied++;

        // 6. Keep Lv. 2 / Lv. 3 in active scene (preserving KeepVisual_Lv1!)
        applied += ApplyKeepTiersInScene();

        // 7. Well in active scene
        if (ApplyWellInScene())
            applied++;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[MeshyBatchPrefabSwapTool] Applied batch Meshy models & URP textures cleanly ({applied} target(s) updated). Press Ctrl+S to save SampleScene.unity.");
    }

    private static bool ApplySinglePrefab(string folderName, string prefabPath, Vector3 footprint)
    {
        GameObject modelAsset = LoadMeshyFbx(folderName);
        if (modelAsset == null || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return false;

        Material mat = BuildOrUpdateUrpMaterial(folderName);
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            RemoveOldVisualChildren(root.transform);

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(root.transform, false);
            InstantiateAndFit(modelAsset, visualRoot.transform, mat, footprint, folderName);

            DefensiveStructure ds = root.GetComponent<DefensiveStructure>();
            if (ds != null)
            {
                ds.levelVisualTiers = new[] { visualRoot };
                EditorUtility.SetDirty(ds);
            }

            UpdateRootBounds(root, footprint);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool ApplyTieredPrefab(string prefabPath, string[] tierFolders, Vector3[] tierFootprints)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return false;

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            RemoveOldVisualChildren(root.transform);

            GameObject tiersRoot = new GameObject("VisualTiers");
            tiersRoot.transform.SetParent(root.transform, false);

            GameObject[] tierGos = new GameObject[tierFolders.Length];
            for (int i = 0; i < tierFolders.Length; i++)
            {
                GameObject modelAsset = LoadMeshyFbx(tierFolders[i]);
                if (modelAsset == null) continue;

                Material mat = BuildOrUpdateUrpMaterial(tierFolders[i]);
                GameObject tierGo = new GameObject($"Tier_{i + 1}");
                tierGo.transform.SetParent(tiersRoot.transform, false);
                InstantiateAndFit(modelAsset, tierGo.transform, mat, tierFootprints[i], tierFolders[i]);
                tierGo.SetActive(i == 0);
                tierGos[i] = tierGo;
            }

            // Wire DefensiveStructure.levelVisualTiers (Watchtower / PalisadeWall) so Lv.1 -> Lv.2 -> Lv.3 upgrades switch Meshy models cleanly!
            DefensiveStructure ds = root.GetComponent<DefensiveStructure>();
            if (ds != null)
            {
                ds.levelVisualTiers = tierGos;
                EditorUtility.SetDirty(ds);
            }

            UpdateRootBounds(root, tierFootprints[0]);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static int ApplyKeepTiersInScene()
    {
        KeepBuilding[] keeps = Object.FindObjectsByType<KeepBuilding>();
        int updated = 0;

        GameObject lv2Asset = LoadMeshyFbx("keep_lv2");
        GameObject lv3Asset = LoadMeshyFbx("keep_lv3");
        if (lv2Asset == null && lv3Asset == null) return 0;

        Material lv2Mat = lv2Asset != null ? BuildOrUpdateUrpMaterial("keep_lv2") : null;
        Material lv3Mat = lv3Asset != null ? BuildOrUpdateUrpMaterial("keep_lv3") : null;

        for (int i = 0; i < keeps.Length; i++)
        {
            KeepBuilding keep = keeps[i];
            if (keep == null) continue;
            Undo.RegisterCompleteObjectUndo(keep.gameObject, "Apply Meshy Keep Lv2 & Lv3");

            GameObject lv1 = keep.tierVisuals != null && keep.tierVisuals.Length > 0
                ? keep.tierVisuals[0]
                : keep.transform.Find("KeepVisual_Lv1")?.gameObject;

            GameObject lv2 = null;
            if (lv2Asset != null)
            {
                Transform old = keep.transform.Find("KeepVisual_Lv2");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                lv2 = new GameObject("KeepVisual_Lv2");
                lv2.transform.SetParent(keep.transform, false);
                InstantiateAndFit(lv2Asset, lv2.transform, lv2Mat, new Vector3(8.5f, 6.8f, 8.2f), "keep_lv2");
                lv2.SetActive(keep.Level == 2);
            }

            GameObject lv3 = null;
            if (lv3Asset != null)
            {
                Transform old = keep.transform.Find("KeepVisual_Lv3");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                lv3 = new GameObject("KeepVisual_Lv3");
                lv3.transform.SetParent(keep.transform, false);
                InstantiateAndFit(lv3Asset, lv3.transform, lv3Mat, new Vector3(10.5f, 9.0f, 10.2f), "keep_lv3");
                lv3.SetActive(keep.Level >= 3);
            }

            keep.tierVisuals = new GameObject[] { lv1, lv2, lv3 };
            EditorUtility.SetDirty(keep);
            updated++;
        }

        return updated;
    }

    private static bool ApplyWellInScene()
    {
        GameObject wellAsset = LoadMeshyFbx("well");
        if (wellAsset == null) return false;

        GameObject wellGo = GameObject.Find("Well");
        if (wellGo == null) return false;

        Undo.RegisterCompleteObjectUndo(wellGo, "Apply Meshy Well");
        Material mat = BuildOrUpdateUrpMaterial("well");

        RemoveOldVisualChildren(wellGo.transform);
        GameObject visualRoot = new GameObject("BuildingVisual");
        visualRoot.transform.SetParent(wellGo.transform, false);
        InstantiateAndFit(wellAsset, visualRoot.transform, mat, new Vector3(2.8f, 2.8f, 2.8f), "well");

        EditorUtility.SetDirty(wellGo);
        return true;
    }

    private static void InstantiateAndFit(GameObject modelAsset, Transform parent, Material mat, Vector3 footprint, string name)
    {
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, parent);
        if (inst == null) inst = Object.Instantiate(modelAsset, parent);
        inst.name = $"Meshy_{name}";
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = modelAsset.transform.localRotation;
        inst.transform.localScale = modelAsset.transform.localScale;

        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (mat != null)
        {
            for (int r = 0; r < rends.Length; r++)
            {
                rends[r].sharedMaterial = mat;
            }
        }

        Bounds b = ComputeMeshBounds(parent);
        if (b.size.x > 0.0001f && b.size.z > 0.0001f)
        {
            float scaleXZ = Mathf.Min(footprint.x / b.size.x, footprint.z / b.size.z);
            inst.transform.localScale *= scaleXZ;
            b = ComputeMeshBounds(parent);
            inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        }
    }

    private static Material BuildOrUpdateUrpMaterial(string folderName)
    {
        string matPath = $"{GeneratedMatsDir}/M_Meshy_{folderName}.mat";
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(urpLit);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        string baseTexPath = $"{BuildingsDir}/{folderName}/{folderName}_base_color.png";
        string normTexPath = $"{BuildingsDir}/{folderName}/{folderName}_normal.png";

        Texture2D baseTex = LoadAndClampTexture(baseTexPath, isNormal: false, 1024);
        Texture2D normTex = LoadAndClampTexture(normTexPath, isNormal: true, 1024);

        if (baseTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
        if (normTex != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normTex);
            mat.EnableKeyword("_NORMALMAP");
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 1.0f);
        }
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Texture2D LoadAndClampTexture(string assetPath, bool isNormal, int maxSize)
    {
        TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null)
        {
            bool changed = false;
            if (imp.maxTextureSize > maxSize) { imp.maxTextureSize = maxSize; changed = true; }
            if (isNormal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
            if (changed) imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static GameObject LoadMeshyFbx(string folderName)
    {
        string path = $"{BuildingsDir}/{folderName}/{folderName}.fbx";
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    private static void RemoveOldVisualChildren(Transform root)
    {
        for (int i = root.childCount - 1; i >= 0; i--)
        {
            Transform ch = root.GetChild(i);
            string cn = ch.name.ToLowerInvariant();
            if (cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant") || cn.Contains("banner") || cn.Contains("accent"))
            {
                continue;
            }
            if (cn == "visualtiers" || cn == "buildingvisual" || cn == "props" || ch.GetComponentInChildren<Renderer>(true) != null)
            {
                Object.DestroyImmediate(ch.gameObject);
            }
        }
    }

    private static void UpdateRootBounds(GameObject root, Vector3 footprint)
    {
        BoxCollider col = root.GetComponent<BoxCollider>();
        if (col != null)
        {
            col.size = new Vector3(footprint.x * 0.90f, footprint.y, footprint.z * 0.86f);
            col.center = new Vector3(0f, footprint.y * 0.5f, 0f);
        }
        NavMeshObstacle obs = root.GetComponent<NavMeshObstacle>();
        if (obs != null)
        {
            obs.size = new Vector3(footprint.x * 0.86f, footprint.y, footprint.z * 0.82f);
            obs.center = new Vector3(0f, footprint.y * 0.5f, 0f);
        }
    }

    private static Bounds ComputeMeshBounds(Transform root)
    {
        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        Bounds acc = new Bounds();
        bool hasAny = false;
        Matrix4x4 worldToRoot = root.worldToLocalMatrix;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = worldToRoot * mf.transform.localToWorldMatrix;

            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasAny) { acc = new Bounds(pt, Vector3.zero); hasAny = true; }
                        else acc.Encapsulate(pt);
                    }
        }
        return hasAny ? acc : new Bounds(Vector3.zero, Vector3.one);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
#endif
