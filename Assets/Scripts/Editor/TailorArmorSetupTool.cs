#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click editor setup ([MenuItem("Tools/Economy/Setup Tailor & Armor Chain")]):
/// 1. Creates buildable Tailor / Tannery (TailorTannery.prefab + TailorTannery.asset, 8W 4S, Economy tab,
///    RefineryProduction: 2 Leather -> 1 LeatherArmor).
/// 2. Updates StorageHouse.prefab & LivestockPasture.prefab StorageNodes to accept Leather, LeatherArmor, MailArmor.
/// 3. Registers Tailor / Tannery in BuildBarHUD and regenerates 3D Build Menu icons.
/// </summary>
public static class TailorArmorSetupTool
{
    private const string TailorPrefabPath = "Assets/Prefabs/Buildings/TailorTannery.prefab";
    private const string TailorDefPath = "Assets/Data/Buildings/TailorTannery.asset";
    private const string StorageHousePrefabPath = "Assets/Prefabs/Buildings/StorageHouse.prefab";
    private const string PasturePrefabPath = "Assets/Prefabs/Buildings/LivestockPasture.prefab";

    [MenuItem("Tools/Economy/Setup Tailor & Armor Chain")]
    public static void SetupTailorAndArmorChain()
    {
        UpdateStorageAcceptance(StorageHousePrefabPath, new[] { ResourceType.Leather, ResourceType.LeatherArmor, ResourceType.MailArmor });
        UpdateStorageAcceptance(PasturePrefabPath, new[] { ResourceType.Meat, ResourceType.Leather });

        GameObject tailorPrefab = BuildTailorPrefab();
        BuildingDefinition tailorDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(TailorDefPath);
        if (tailorDef == null)
        {
            tailorDef = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(tailorDef, TailorDefPath);
        }

        tailorDef.buildingName = "Tailor Tannery";
        tailorDef.category = BuildingCategory.Economy;
        tailorDef.description = "Crafts 2 Leather into 1 Leather Armor (+2 Melee / +1 Pierce DEF).";
        tailorDef.woodCost = 8;
        tailorDef.stoneCost = 4;
        tailorDef.planksCost = 0;
        tailorDef.ironCost = 0;
        tailorDef.ironIngotCost = 0;
        tailorDef.cutStoneCost = 0;
        tailorDef.goldCost = 0;
        tailorDef.footprintSize = new Vector3(4.6f, 3.6f, 4.4f);
        tailorDef.prefab = tailorPrefab;
        tailorDef.hasInventory = true;
        tailorDef.baseStorageCapacity = 20;
        tailorDef.maxLevel = 3;
        EditorUtility.SetDirty(tailorDef);

        RegisterInBuildBar(tailorDef);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        BuildingIconGenerator.GenerateAllBuildingIcons();

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[TailorArmorSetupTool] Created Tailor Tannery (2 Leather -> 1 LeatherArmor), updated StorageHouse & LivestockPasture, and regenerated icons.");
    }

    private static GameObject BuildTailorPrefab()
    {
        GameObject root = new GameObject("TailorTannery");
        Vector3 footprint = new Vector3(4.6f, 3.6f, 4.4f);

        GameObject holder = new GameObject("Visual");
        holder.transform.SetParent(root.transform, false);

        GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_4_URP.prefab")
                      ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_2_URP.prefab");
        if (src != null)
        {
            GameObject inst = PrefabUtility.InstantiatePrefab(src, holder.transform) as GameObject;
            if (inst != null)
            {
                foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
                if (rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                    float s = Mathf.Min((footprint.x * 0.90f) / Mathf.Max(0.1f, b.size.x), (footprint.z * 0.90f) / Mathf.Max(0.1f, b.size.z));
                    inst.transform.localScale = Vector3.one * Mathf.Clamp(s, 0.25f, 3.0f);
                    Bounds sb = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) sb.Encapsulate(rends[i].bounds);
                    inst.transform.localPosition += new Vector3(-sb.center.x, -sb.min.y, -sb.center.z);
                }
            }
        }

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, footprint.y * 0.5f, 0f);
        box.size = footprint;

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box.center;
        obs.size = footprint;
        obs.carving = true;

        EntityLevel el = root.AddComponent<EntityLevel>();
        el.maxLevel = 3;

        Inventory inv = root.AddComponent<Inventory>();
        inv.maxCapacity = 20;

        StorageNode sn = root.AddComponent<StorageNode>();
        sn.role = StorageRole.ProducerBuffer;
        sn.inventory = inv;
        sn.acceptedResources = new[] { ResourceType.LeatherArmor };

        RefineryProduction rp = root.AddComponent<RefineryProduction>();
        rp.workshopDisplayName = "Tailor Tannery";
        rp.inputResource = ResourceType.Leather;
        rp.inputAmount = 2;
        rp.outputResource = ResourceType.LeatherArmor;
        rp.outputAmount = 1;
        rp.refineDurationSeconds = 9f;
        rp.workSfx = VillageSfx.BuildHammer;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = "Tailor Tannery";
        lm.buildingDefinitionName = "Tailor Tannery";
        lm.entityLevel = el;
        lm.landmarkInventory = inv;
        lm.upgradeWoodCosts = new[] { 8, 14 };
        lm.upgradePlanksCosts = new[] { 4, 8 };

        root.AddComponent<SaveableEntity>();
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, TailorPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static void UpdateStorageAcceptance(string prefabPath, ResourceType[] extras)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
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
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static void RegisterInBuildBar(BuildingDefinition def)
    {
        if (def == null) return;
        BuildBarHUD bar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (bar == null) return;
        SerializedObject so = new SerializedObject(bar);
        SerializedProperty listProp = so.FindProperty("buildings");
        if (listProp != null && listProp.isArray)
        {
            for (int i = 0; i < listProp.arraySize; i++)
            {
                if (listProp.GetArrayElementAtIndex(i).objectReferenceValue == def) return;
            }
            int idx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(idx);
            listProp.GetArrayElementAtIndex(idx).objectReferenceValue = def;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(bar);
        }
    }
}
#endif
