#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click editor setup ([MenuItem("Tools/Economy/Setup Storage House & Granary")]):
/// 1. Restricts Granary (prefab, definition, and scene instances) to Food only with +250 cap/level (250/500/750).
/// 2. Creates buildable Storage House (Assets/Prefabs/Buildings/StorageHouse.prefab + StorageHouse.asset)
///    in the Economy tab accepting all non-food resources with +250 cap/level (250/500/750), wires it into
///    BuildBarHUD in the open scene, and regenerates 3D Build Menu icons.
/// </summary>
public static class StorageHouseSetupTool
{
    private const string GranaryPrefabPath = "Assets/Prefabs/Buildings/Granary.prefab";
    private const string GranaryDefPath = "Assets/Data/Buildings/Granary.asset";
    private const string StorageHousePrefabPath = "Assets/Prefabs/Buildings/StorageHouse.prefab";
    private const string StorageHouseDefPath = "Assets/Data/Buildings/StorageHouse.asset";

    private static readonly ResourceType[] NonFoodResources =
    {
        ResourceType.Wood,
        ResourceType.Planks,
        ResourceType.Stone,
        ResourceType.CutStone,
        ResourceType.Iron,
        ResourceType.IronIngot,
        ResourceType.Gold,
        ResourceType.Sword,
        ResourceType.Bow,
        ResourceType.Spear,
        ResourceType.Crossbow,
        ResourceType.Shield
    };

    private static readonly int[] StorageCapTiers = { 250, 500, 750 };

    [MenuItem("Tools/Economy/Setup Storage House & Granary")]
    public static void SetupStorageHouseAndGranary()
    {
        ConfigureGranary();
        GameObject storagePrefab = CreateOrUpdateStorageHousePrefab();
        BuildingDefinition storageDef = CreateOrUpdateStorageHouseDefinition(storagePrefab);
        RegisterDefinitionInBuildBar(storageDef);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        BuildingIconGenerator.GenerateAllBuildingIcons();

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[StorageHouseSetupTool] Configured Granary (Food-only, 250/500/750 cap) and created buildable Storage House (all non-food resources, 250/500/750 cap, 8W 4S).");
    }

    private static void ConfigureGranary()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(GranaryPrefabPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(GranaryPrefabPath);
            ApplyGranarySettings(root);
            PrefabUtility.SaveAsPrefabAsset(root, GranaryPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        BuildingDefinition granaryDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(GranaryDefPath);
        if (granaryDef != null)
        {
            granaryDef.hasInventory = true;
            granaryDef.baseStorageCapacity = 250;
            granaryDef.maxLevel = 3;
            granaryDef.description = "Food-only granary protecting village rations (+250 capacity per level: 250 / 500 / 750).";
            EditorUtility.SetDirty(granaryDef);
        }

        // Update any existing Granary instances in the open scene.
        StorageNode[] sceneNodes = Object.FindObjectsByType<StorageNode>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneNodes.Length; i++)
        {
            StorageNode sn = sceneNodes[i];
            if (sn == null) continue;
            LandmarkInfo lm = sn.GetComponent<LandmarkInfo>();
            bool isGranary = sn.gameObject.name.Contains("Granary") ||
                             (lm != null && (lm.DisplayName.Contains("Granary") || (lm.buildingDefinitionName != null && lm.buildingDefinitionName.Contains("Granary"))));
            if (isGranary)
            {
                ApplyGranarySettings(sn.gameObject);
                EditorUtility.SetDirty(sn.gameObject);
            }
        }
    }

    private static void ApplyGranarySettings(GameObject go)
    {
        StorageNode sn = go.GetComponent<StorageNode>();
        if (sn != null)
        {
            sn.role = StorageRole.Deposit;
            sn.acceptedResources = new[] { ResourceType.Food };
            EditorUtility.SetDirty(sn);
        }

        Inventory inv = go.GetComponent<Inventory>();
        if (inv != null)
        {
            inv.maxCapacity = 250;
            EditorUtility.SetDirty(inv);
        }

        LandmarkInfo lm = go.GetComponent<LandmarkInfo>();
        if (lm != null)
        {
            lm.storageCapacityPerLevel = (int[])StorageCapTiers.Clone();
            EditorUtility.SetDirty(lm);
        }
    }

    private static GameObject CreateOrUpdateStorageHousePrefab()
    {
        GameObject root = new GameObject("StorageHouse");
        Vector3 footprint = new Vector3(5.2f, 3.8f, 4.6f);

        // Try to reuse a medieval warehouse/house model from Free Medieval Village Pack Vol.1.
        GameObject visualSrc = FindFirstPrefab(new[]
        {
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_6_URP.prefab",
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_7_URP.prefab",
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_3_URP.prefab"
        });

        GameObject visualHolder = new GameObject("Visual");
        visualHolder.transform.SetParent(root.transform, false);

        if (visualSrc != null)
        {
            GameObject inst = PrefabUtility.InstantiatePrefab(visualSrc, visualHolder.transform) as GameObject;
            if (inst != null)
            {
                Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Object.DestroyImmediate(cols[i]);
                FitAndGround(inst, footprint);
            }
        }
        else
        {
            // Clean fallback timber storehouse mesh.
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(visualHolder.transform, false);
            body.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            body.transform.localScale = new Vector3(4.6f, 2.8f, 4.0f);
            Object.DestroyImmediate(body.GetComponent<Collider>());
        }

        // Accent props: Wooden Barrel & Wooden Cart beside entrance if available.
        GameObject barrelSrc = FindFirstPrefab(new[]
        {
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/Wooden_Barrel_URP.prefab"
        });
        if (barrelSrc != null)
        {
            GameObject barrel = PrefabUtility.InstantiatePrefab(barrelSrc, visualHolder.transform) as GameObject;
            if (barrel != null)
            {
                barrel.transform.localPosition = new Vector3(2.15f, 0f, 1.85f);
                foreach (Collider c in barrel.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            }
        }

        // Gameplay root components
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, footprint.y * 0.5f, 0f);
        box.size = footprint;

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box.center;
        obs.size = footprint;
        obs.carving = true;

        EntityLevel el = root.AddComponent<EntityLevel>();
        el.level = 1;
        el.maxLevel = 3;

        Inventory inv = root.AddComponent<Inventory>();
        inv.maxCapacity = 250;

        StorageNode sn = root.AddComponent<StorageNode>();
        sn.role = StorageRole.Deposit;
        sn.inventory = inv;
        sn.acceptedResources = (ResourceType[])NonFoodResources.Clone();
        sn.maxAssignedHaulers = 2;
        sn.supportsHandcartHauling = true;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = "Storage House";
        lm.buildingDefinitionName = "Storage House";
        lm.entityLevel = el;
        lm.landmarkInventory = inv;
        lm.storageCapacityPerLevel = (int[])StorageCapTiers.Clone();
        lm.upgradeWoodCosts = new[] { 8, 14 };
        lm.upgradePlanksCosts = new[] { 4, 8 };
        lm.upgradeCutStoneCosts = new[] { 0, 4 };

        root.AddComponent<SaveableEntity>();

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, StorageHousePrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static BuildingDefinition CreateOrUpdateStorageHouseDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(StorageHouseDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, StorageHouseDefPath);
        }

        def.buildingName = "Storage House";
        def.category = BuildingCategory.Economy;
        def.description = "Stores all non-food resources, refined materials, weapons & shields (+250 cap/level: 250 / 500 / 750).";
        def.woodCost = 8;
        def.stoneCost = 4;
        def.ironCost = 0;
        def.planksCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = 0;
        def.goldCost = 0;
        def.footprintSize = new Vector3(5.2f, 3.8f, 4.6f);
        def.prefab = prefab;
        def.hasInventory = true;
        def.baseStorageCapacity = 250;
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);
        return def;
    }

    private static void RegisterDefinitionInBuildBar(BuildingDefinition def)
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
                if (listProp.GetArrayElementAtIndex(i).objectReferenceValue == def)
                {
                    return; // Already registered
                }
            }

            int idx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(idx);
            listProp.GetArrayElementAtIndex(idx).objectReferenceValue = def;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(bar);
        }
    }

    private static GameObject FindFirstPrefab(string[] paths)
    {
        for (int i = 0; i < paths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (go != null) return go;
        }
        return null;
    }

    private static void FitAndGround(GameObject inst, Vector3 footprint)
    {
        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (rends == null || rends.Length == 0) return;

        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

        float scaleXZ = Mathf.Min(
            (footprint.x * 0.92f) / Mathf.Max(0.1f, b.size.x),
            (footprint.z * 0.92f) / Mathf.Max(0.1f, b.size.z));
        inst.transform.localScale = Vector3.one * Mathf.Clamp(scaleXZ, 0.25f, 3.0f);

        Bounds scaled = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) scaled.Encapsulate(rends[i].bounds);
        inst.transform.localPosition += new Vector3(-scaled.center.x, -scaled.min.y, -scaled.center.z);
    }
}
#endif
