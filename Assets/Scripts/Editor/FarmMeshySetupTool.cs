#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Applies the Meshy 3D Farm model (Assets/Buildings/farm/Meshy_AI_Farm_20261205_texture_fbx/)
/// to FarmField.prefab with URP/Lit + GPU Instancing, and configures it to produce
/// Vegetables and Eggs (also updating Granary & StorageHouse acceptance).
/// </summary>
public static class FarmMeshySetupTool
{
    private const string MeshyDir = "Assets/Buildings/farm/Meshy_AI_Farm_20261205_texture_fbx";
    private const string FbxPath = MeshyDir + "/Meshy_AI_Farm_20261205_texture.fbx";
    private const string BaseTexPath = MeshyDir + "/Meshy_AI_Farm_20261205_texture.png";
    private const string NormalTexPath = MeshyDir + "/Meshy_AI_Farm_20261205_texture_normal.png";
    private const string MatPath = "Assets/Materials/Buildings/MeshyBatch/M_farm.mat";
    private const string FarmPrefabPath = "Assets/Prefabs/Buildings/FarmField.prefab";
    private const string FarmDefPath = "Assets/Data/Buildings/FarmField.asset";
    private const string GranaryPrefabPath = "Assets/Prefabs/Buildings/Granary.prefab";
    private const string StorageHousePrefabPath = "Assets/Prefabs/Buildings/StorageHouse.prefab";

    [MenuItem("Tools/Buildings/Apply Meshy Farm (Vegetables & Eggs)")]
    public static void ApplyMeshyFarm()
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (fbx == null)
        {
            Debug.LogError($"[FarmMeshySetupTool] Could not find Farm FBX at {FbxPath}.");
            return;
        }

        ConfigureTexture(BaseTexPath, isNormal: false);
        ConfigureTexture(NormalTexPath, isNormal: true);

        Material mat = BuildOrUpdateFarmMaterial();
        // Full homestead diorama (+30% larger -> ~20.3m x 5.4m x 19.2m) so farmhouse door & fences match villager height!
        Vector3 footprint = new Vector3(20.3f, 5.4f, 19.2f);

        GameObject root = PrefabUtility.LoadPrefabContents(FarmPrefabPath);
        try
        {
            // Remove old flat farm visual / CropsRoot cubes while keeping anchors/spots.
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform ch = root.transform.GetChild(i);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("spot") || cn.Contains("anchor")) continue;
                Object.DestroyImmediate(ch.gameObject);
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(root.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(fbx, visualRoot.transform);
            inst.name = "MeshyFarmModel";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = fbx.transform.localRotation;
            inst.transform.localScale = fbx.transform.localScale;

            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (mat != null)
            {
                for (int r = 0; r < rends.Length; r++) rends[r].sharedMaterial = mat;
            }

            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                if (b.size.x > 0.001f && b.size.z > 0.001f)
                {
                    float s = Mathf.Min(footprint.x / b.size.x, footprint.z / b.size.z);
                    inst.transform.localScale *= s;

                    b = rends[0].bounds;
                    for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                    inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
                    Debug.Log($"[FarmMeshySetupTool] Fitted Farm size={b.size}, scale={inst.transform.localScale}");
                }
            }

            BoxCollider box = root.GetComponent<BoxCollider>();
            if (box == null) box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(footprint.x * 0.90f, Mathf.Max(2.6f, footprint.y), footprint.z * 0.88f);
            box.center = new Vector3(0f, box.size.y * 0.5f, 0f);

            NavMeshObstacle obs = root.GetComponent<NavMeshObstacle>();
            if (obs == null) obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.size = new Vector3(footprint.x * 0.85f, Mathf.Max(2.6f, footprint.y), footprint.z * 0.84f);
            obs.center = box.center;
            obs.carving = true;

            Inventory inv = root.GetComponent<Inventory>();
            if (inv == null) inv = root.AddComponent<Inventory>();
            inv.maxCapacity = 30;

            StorageNode sn = root.GetComponent<StorageNode>();
            if (sn == null) sn = root.AddComponent<StorageNode>();
            sn.role = StorageRole.ProducerBuffer;
            sn.inventory = inv;
            sn.acceptedResources = new[] { ResourceType.Vegetables, ResourceType.Eggs };

            HarvestableNode hn = root.GetComponent<HarvestableNode>();
            if (hn == null) hn = root.AddComponent<HarvestableNode>();
            hn.resourceType = ResourceType.Vegetables;
            hn.remainingYield = 5;

            FarmFieldPlot plot = root.GetComponent<FarmFieldPlot>();
            if (plot == null) plot = root.AddComponent<FarmFieldPlot>();
            plot.harvestableNode = hn;
            plot.bufferInventory = inv;
            plot.storageNode = sn;
            plot.yieldPerHarvest = 5;
            plot.eggsPerCycle = 3;

            LandmarkInfo lm = root.GetComponent<LandmarkInfo>();
            if (lm != null)
            {
                lm.displayName = "Farm";
                lm.landmarkInventory = inv;
            }

            Transform ds = root.transform.Find("DropSpot");
            if (ds == null)
            {
                ds = new GameObject("DropSpot").transform;
                ds.SetParent(root.transform, false);
            }
            ds.localPosition = new Vector3(0f, 0f, footprint.z * 0.5f + 0.8f);

            Transform ra = root.transform.Find("RoadAnchor");
            if (ra == null)
            {
                ra = new GameObject("RoadAnchor").transform;
                ra.SetParent(root.transform, false);
            }
            ra.localPosition = new Vector3(0f, 0f, footprint.z * 0.5f + 1.3f);

            PrefabUtility.SaveAsPrefabAsset(root, FarmPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        // Update Farm BuildingDefinition metadata & footprint.
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(FarmDefPath);
        if (def != null)
        {
            def.description = "Produces Vegetables and Eggs for village food & variety.";
            def.footprintSize = footprint;
            def.hasInventory = true;
            def.baseStorageCapacity = 30;
            EditorUtility.SetDirty(def);
        }

        // Ensure Granary & StorageHouse accept Vegetables and Eggs.
        UpdateStorageAcceptance(GranaryPrefabPath, new[] { ResourceType.Vegetables, ResourceType.Eggs });
        UpdateStorageAcceptance(StorageHousePrefabPath, new[] { ResourceType.Vegetables, ResourceType.Eggs });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[FarmMeshySetupTool] Applied Meshy 3D Farm model (URP/Lit + GPU Instancing) producing Vegetables & Eggs, and updated Granary & StorageHouse.");
    }

    private static void ConfigureTexture(string path, bool isNormal)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        bool dirty = false;
        if (imp.maxTextureSize > 1024) { imp.maxTextureSize = 1024; dirty = true; }
        if (isNormal && imp.textureType != TextureImporterType.NormalMap)
        {
            imp.textureType = TextureImporterType.NormalMap;
            dirty = true;
        }
        if (dirty) imp.SaveAndReimport();
    }

    private static Material BuildOrUpdateFarmMaterial()
    {
        string dir = Path.GetDirectoryName(MatPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, MatPath);
        }

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BaseTexPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTexPath);
        if (baseTex != null)
        {
            mat.SetTexture("_BaseMap", baseTex);
            mat.SetTexture("_MainTex", baseTex);
        }
        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.85f);
        }

        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.16f);
        mat.SetFloat("_Metallic", 0.0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void UpdateStorageAcceptance(string prefabPath, ResourceType[] extras)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            StorageNode sn = root.GetComponent<StorageNode>();
            if (sn != null && sn.acceptedResources != null)
            {
                List<ResourceType> list = new List<ResourceType>(sn.acceptedResources);
                for (int i = 0; i < extras.Length; i++)
                {
                    if (!list.Contains(extras[i])) list.Add(extras[i]);
                }
                sn.acceptedResources = list.ToArray();
                EditorUtility.SetDirty(sn);
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
#endif
