using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Converts the starter Keep/Campfire into a buildable Town Center (with Inventory + StorageNode
/// copied from Woodpile and an enlarged BoxCollider click area), converts the starter Well into a
/// buildable Well prefab + BuildingDefinition, registers both in BuildBarHUD and SaveGameManager,
/// generates their 3D Build Menu icons, and removes the pre-placed starter Campfire, Woodpile,
/// and Well from the scene so players start clean and place their Town Center first.
/// </summary>
public static class VillageCampSetupTool
{
    private const string TownCenterPrefabPath = "Assets/Prefabs/Buildings/VillageCamp.prefab";
    private const string TownCenterDefPath = "Assets/Data/Buildings/VillageCamp.asset";
    private const string WellPrefabPath = "Assets/Prefabs/Buildings/Well.prefab";
    private const string WellDefPath = "Assets/Data/Buildings/Well.asset";

    [MenuItem("Tools/Medieval Simulator/Convert Starter Keep to Buildable Village Camp")]
    public static void SetupBuildableVillageCamp()
    {
        GameObject sceneWoodpile = GameObject.Find("Woodpile");
        GameObject sceneWell = GameObject.Find("Well");
        GameObject sceneKeep = GameObject.Find("Campfire");
        if (sceneKeep == null)
        {
            KeepBuilding existingKeep = UnityEngine.Object.FindAnyObjectByType<KeepBuilding>();
            if (existingKeep != null) sceneKeep = existingKeep.gameObject;
        }

        // Capture Woodpile storage settings before removing it from the scene.
        int stockpileCapacity = 200;
        ResourceType[] acceptedResources = (ResourceType[])Enum.GetValues(typeof(ResourceType));
        if (sceneWoodpile != null)
        {
            Inventory wpInv = sceneWoodpile.GetComponent<Inventory>();
            if (wpInv != null && wpInv.maxCapacity > 0)
            {
                stockpileCapacity = Mathf.Max(200, wpInv.maxCapacity);
            }

            StorageNode wpNode = sceneWoodpile.GetComponent<StorageNode>();
            if (wpNode != null && wpNode.acceptedResources != null && wpNode.acceptedResources.Length > 0)
            {
                acceptedResources = (ResourceType[])wpNode.acceptedResources.Clone();
            }
        }

        BuildBarHUD bar = UnityEngine.Object.FindAnyObjectByType<BuildBarHUD>();
        SaveGameManager sgm = UnityEngine.Object.FindAnyObjectByType<SaveGameManager>();

        // 1. Update / create Town Center prefab & definition (with Inventory + StorageNode + enlarged BoxCollider).
        BuildingDefinition townCenterDef = SetupTownCenter(sceneKeep, stockpileCapacity, acceptedResources);
        if (townCenterDef != null)
        {
            if (bar != null && bar.buildings != null)
            {
                bar.buildings.Remove(townCenterDef);
                bar.buildings.Insert(0, townCenterDef);
                EditorUtility.SetDirty(bar);
            }

            if (sgm != null && sgm.buildingDefinitions != null && !sgm.buildingDefinitions.Contains(townCenterDef))
            {
                sgm.buildingDefinitions.Add(townCenterDef);
                EditorUtility.SetDirty(sgm);
            }
        }

        // 2. Convert Well into buildable prefab & definition (with enlarged BoxCollider).
        BuildingDefinition wellDef = SetupWell(sceneWell);
        if (wellDef != null)
        {
            if (bar != null && bar.buildings != null)
            {
                bar.buildings.Remove(wellDef);
                int insertIndex = Mathf.Min(1, bar.buildings.Count);
                bar.buildings.Insert(insertIndex, wellDef);
                EditorUtility.SetDirty(bar);
            }

            if (sgm != null && sgm.buildingDefinitions != null && !sgm.buildingDefinitions.Contains(wellDef))
            {
                sgm.buildingDefinitions.Add(wellDef);
                EditorUtility.SetDirty(sgm);
            }
        }

        // 3. Remove pre-placed starter Campfire, Woodpile, and Well from the scene.
        if (sceneKeep != null) UnityEngine.Object.DestroyImmediate(sceneKeep);
        if (sceneWoodpile != null) UnityEngine.Object.DestroyImmediate(sceneWoodpile);
        if (sceneWell != null) UnityEngine.Object.DestroyImmediate(sceneWell);

        AssetDatabase.SaveAssets();
        BuildingIconGenerator.GenerateAllBuildingIcons();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log("[VillageCampSetupTool] Configured buildable Town Center (with Inventory + StorageNode + 6.6x4.7x6.4 click BoxCollider) and buildable Well (with 3.2x2.8x3.2 click BoxCollider), registered both in BuildBarHUD & SaveGameManager, generated icons, and removed starter Campfire/Woodpile/Well from the scene.");
    }

    private static BuildingDefinition SetupTownCenter(GameObject sceneKeep, int stockpileCapacity, ResourceType[] acceptedResources)
    {
        GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TownCenterPrefabPath);
        GameObject sourceObj = sceneKeep != null ? sceneKeep : existingPrefab;
        if (sourceObj == null)
        {
            Debug.LogError("[VillageCampSetupTool] Could not find scene Campfire/KeepBuilding or existing VillageCamp.prefab.");
            return null;
        }

        GameObject tempCopy = UnityEngine.Object.Instantiate(sourceObj);
        tempCopy.name = "VillageCamp";
        tempCopy.transform.position = Vector3.zero;
        tempCopy.transform.rotation = Quaternion.identity;
        tempCopy.transform.localScale = Vector3.one;

        // Replace tiny SphereCollider with generous BoxCollider covering full tent/hall/keep volume.
        foreach (SphereCollider sc in tempCopy.GetComponents<SphereCollider>())
        {
            UnityEngine.Object.DestroyImmediate(sc);
        }

        BoxCollider box = tempCopy.GetComponent<BoxCollider>();
        if (box == null) box = tempCopy.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 2.35f, 0f);
        box.size = new Vector3(6.6f, 4.7f, 6.4f);
        box.enabled = true;

        // Give Town Center the main village Inventory + Deposit StorageNode.
        Inventory inv = tempCopy.GetComponent<Inventory>();
        if (inv == null) inv = tempCopy.AddComponent<Inventory>();
        inv.maxCapacity = stockpileCapacity;

        StorageNode storage = tempCopy.GetComponent<StorageNode>();
        if (storage == null) storage = tempCopy.AddComponent<StorageNode>();
        storage.role = StorageRole.Deposit;
        storage.inventory = inv;
        storage.acceptedResources = acceptedResources;
        storage.supportsHandcartHauling = true;
        storage.maxAssignedHaulers = 2;

        LandmarkInfo lm = tempCopy.GetComponent<LandmarkInfo>();
        if (lm != null)
        {
            lm.displayName = "Town Center";
            lm.buildingDefinitionName = "Town Center";
            lm.isPlacedBuilding = true;
            lm.landmarkInventory = inv;
            lm.stockpileInventory = inv;
            lm.storageCapacityPerLevel = new int[] { 600, 900, 1200 };
        }

        KeepBuilding keep = tempCopy.GetComponent<KeepBuilding>();
        if (keep != null && keep.tierVisuals != null)
        {
            for (int i = 0; i < keep.tierVisuals.Length; i++)
            {
                if (keep.tierVisuals[i] != null)
                {
                    keep.tierVisuals[i].SetActive(i == 0);
                }
            }
        }

        PrefabUtility.SaveAsPrefabAsset(tempCopy, TownCenterPrefabPath);
        UnityEngine.Object.DestroyImmediate(tempCopy);

        GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TownCenterPrefabPath);

        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(TownCenterDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, TownCenterDefPath);
        }

        def.buildingName = "Town Center";
        def.category = BuildingCategory.Civic;
        def.description = "Your village headquarters, starting stockpile, and central Keep (Lv.1 Town Center -> Lv.2 Wooden Hall -> Lv.3 Stone Keep). Must be built first (Max 1).";
        def.prefab = savedPrefab;
        def.woodCost = 0;
        def.stoneCost = 0;
        def.ironCost = 0;
        def.planksCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = 0;
        def.goldCost = 0;
        def.hasInventory = true;
        def.baseStorageCapacity = Mathf.Max(600, stockpileCapacity);
        def.requiredKeepLevel = 1;
        def.footprintSize = new Vector3(6.4f, 4.6f, 6.2f);
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);

        return def;
    }

    private static BuildingDefinition SetupWell(GameObject sceneWell)
    {
        GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WellPrefabPath);
        GameObject sourceObj = sceneWell != null ? sceneWell : existingPrefab;
        if (sourceObj == null)
        {
            Debug.LogWarning("[VillageCampSetupTool] Could not find scene Well or existing Well.prefab.");
            return null;
        }

        GameObject tempCopy = UnityEngine.Object.Instantiate(sourceObj);
        tempCopy.name = "Well";
        tempCopy.transform.position = Vector3.zero;
        tempCopy.transform.rotation = Quaternion.identity;
        tempCopy.transform.localScale = Vector3.one;

        // Replace narrow CapsuleCollider with generous BoxCollider so the Well is easy to click.
        foreach (CapsuleCollider cc in tempCopy.GetComponents<CapsuleCollider>())
        {
            UnityEngine.Object.DestroyImmediate(cc);
        }

        BoxCollider box = tempCopy.GetComponent<BoxCollider>();
        if (box == null) box = tempCopy.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 1.4f, 0f);
        box.size = new Vector3(3.2f, 2.8f, 3.2f);
        box.enabled = true;

        LandmarkInfo lm = tempCopy.GetComponent<LandmarkInfo>();
        if (lm != null)
        {
            lm.displayName = "Well";
            lm.buildingDefinitionName = "Well";
            lm.isPlacedBuilding = true;
            lm.stockpileInventory = null;
        }

        PrefabUtility.SaveAsPrefabAsset(tempCopy, WellPrefabPath);
        UnityEngine.Object.DestroyImmediate(tempCopy);

        GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WellPrefabPath);

        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(WellDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, WellDefPath);
        }

        def.buildingName = "Well";
        def.category = BuildingCategory.Civic;
        def.description = "Stone village well providing fresh water for your settlement.";
        def.prefab = savedPrefab;
        def.woodCost = 4;
        def.stoneCost = 4;
        def.ironCost = 0;
        def.planksCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = 0;
        def.goldCost = 0;
        def.hasInventory = false;
        def.requiredKeepLevel = 1;
        def.footprintSize = new Vector3(3.0f, 2.8f, 3.0f);
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);

        return def;
    }

    [MenuItem("Tools/Medieval Simulator/Fix Town Center Capacity, House Chimney & Clean Substituted Assets")]
    public static void FixTownCenterHouseSmokeAndCleanAssets()
    {
        // 1. Update Town Center prefab storage capacity (600 / 900 / 1200) & remove disabled legacy campfire children.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(TownCenterPrefabPath) != null)
        {
            GameObject tcRoot = PrefabUtility.LoadPrefabContents(TownCenterPrefabPath);
            try
            {
                Inventory inv = tcRoot.GetComponent<Inventory>();
                if (inv != null && inv.maxCapacity < 600) inv.maxCapacity = 600;

                LandmarkInfo lm = tcRoot.GetComponent<LandmarkInfo>();
                if (lm != null)
                {
                    lm.storageCapacityPerLevel = new int[] { 600, 900, 1200 };
                }

                KeepBuilding keep = tcRoot.GetComponent<KeepBuilding>();
                int removedLegacy = 0;
                for (int i = tcRoot.transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = tcRoot.transform.GetChild(i);
                    if (child.gameObject.activeSelf) continue;

                    bool isKeepTier = false;
                    if (keep != null && keep.tierVisuals != null)
                    {
                        for (int k = 0; k < keep.tierVisuals.Length; k++)
                        {
                            if (keep.tierVisuals[k] == child.gameObject)
                            {
                                isKeepTier = true;
                                break;
                            }
                        }
                    }

                    if (!isKeepTier && child.GetComponent<Light>() == null)
                    {
                        UnityEngine.Object.DestroyImmediate(child.gameObject);
                        removedLegacy++;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(tcRoot, TownCenterPrefabPath);
                Debug.Log($"[VillageCampSetupTool] Updated Town Center capacity to 600/900/1200 and removed {removedLegacy} disabled legacy child(ren).");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(tcRoot);
            }
        }

        BuildingDefinition tcDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(TownCenterDefPath);
        if (tcDef != null)
        {
            tcDef.baseStorageCapacity = 600;
            EditorUtility.SetDirty(tcDef);
        }

        // 2. Align House.prefab ChimneyAnchor & ChimneySmokeController.tierLocalPositions to exact mesh chimney peaks.
        const string housePrefabPath = "Assets/Prefabs/Buildings/House.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(housePrefabPath) != null)
        {
            GameObject houseRoot = PrefabUtility.LoadPrefabContents(housePrefabPath);
            try
            {
                Vector3[] tierAnchors = new Vector3[3];
                for (int t = 1; t <= 3; t++)
                {
                    Transform tier = houseRoot.transform.Find($"VisualTiers/Tier_{t}");
                    tierAnchors[t - 1] = ComputeChimneyPeakLocalPos(houseRoot.transform, tier, new Vector3(0.6f, 3.8f + (t - 1) * 0.9f, 0.2f));
                    Debug.Log($"[VillageCampSetupTool] House Tier_{t} computed chimney anchor = {tierAnchors[t - 1]:F3}");
                }

                Transform anchor = houseRoot.transform.Find("ChimneyAnchor");
                if (anchor != null)
                {
                    anchor.localPosition = tierAnchors[0];
                    ChimneySmokeController ctrl = anchor.GetComponentInChildren<ChimneySmokeController>(true);
                    if (ctrl != null)
                    {
                        ctrl.tierLocalPositions = tierAnchors;
                        EditorUtility.SetDirty(ctrl);
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(houseRoot, housePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(houseRoot);
            }
        }

        // 3. Delete verified unreferenced/substituted Meshy_AI building folders from Assets/Buildings/.
        string[] substitutedFolders =
        {
            "Assets/Buildings/Meshy_AI_medieval_blacksmith_forge_3d_20261204_image-to-3d-texture_fbx",
            "Assets/Buildings/Meshy_AI_medieval_fantasy_farmhouse_3d_20260918_image-to-3d-texture_fbx",
            "Assets/Buildings/Meshy_AI_Merchant_Warehouse_20261007_texture_fbx",
            "Assets/Buildings/Meshy_AI_Old_Stone_Manor_20261115_texture_fbx",
            "Assets/Buildings/Meshy_AI_Rustic_Merchant_Stall_20260924_texture_fbx",
            "Assets/Buildings/Meshy_AI_Rustic_Thatched_Hut_20261129_texture_fbx",
            "Assets/Buildings/Meshy_AI_Timberstone_Tavern_20260929_texture_fbx"
        };

        int deletedCount = 0;
        for (int i = 0; i < substitutedFolders.Length; i++)
        {
            if (AssetDatabase.IsValidFolder(substitutedFolders[i]))
            {
                if (AssetDatabase.DeleteAsset(substitutedFolders[i]))
                {
                    deletedCount++;
                }
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[VillageCampSetupTool] Cleanup complete: deleted {deletedCount} substituted Meshy_AI building folder(s).");
    }

    private static Vector3 ComputeChimneyPeakLocalPos(Transform rootTransform, Transform tierTransform, Vector3 fallback)
    {
        if (tierTransform == null) return fallback;

        MeshFilter[] filters = tierTransform.GetComponentsInChildren<MeshFilter>(true);
        float maxY = float.MinValue;
        var allPts = new System.Collections.Generic.List<Vector3>(2048);

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;
            Vector3[] verts = mf.sharedMesh.vertices;
            Matrix4x4 mtx = rootTransform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            for (int v = 0; v < verts.Length; v++)
            {
                Vector3 p = mtx.MultiplyPoint3x4(verts[v]);
                if (p.y > maxY) maxY = p.y;
                allPts.Add(p);
            }
        }

        if (allPts.Count == 0 || maxY <= 0.1f) return fallback;

        // Average vertices within 0.12m of the highest peak (the chimney cap).
        Vector3 sum = Vector3.zero;
        int count = 0;
        for (int i = 0; i < allPts.Count; i++)
        {
            if (allPts[i].y >= maxY - 0.12f)
            {
                sum += allPts[i];
                count++;
            }
        }

        if (count == 0) return fallback;
        Vector3 avg = sum / count;
        return new Vector3(avg.x, maxY + 0.04f, avg.z);
    }
}
