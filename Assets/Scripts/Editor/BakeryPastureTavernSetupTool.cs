#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click editor setup ([MenuItem("Tools/Economy/Setup Bakery, Pasture & Tavern")]):
/// 1. Builds Bakery / Mill (BakeryMill.prefab + BakeryMill.asset, 10W 6S, Economy tab, RefineryProduction: 1 Food -> 3 Bread).
/// 2. Builds Cattle / Sheep Pasture (LivestockPasture.prefab + LivestockPasture.asset, 8W 4S, Economy tab, LivestockPastureBuilding -> Meat).
/// 3. Builds Tavern / Alehouse (Tavern.prefab + Tavern.asset, 10W 6S 4P, Economy tab, TavernBuilding -> +12/+16/+20 Approval).
/// 4. Updates Granary & Woodpile StorageNodes to accept Bread & Meat, registers all 3 in BuildBarHUD, and regenerates 3D icons.
/// </summary>
public static class BakeryPastureTavernSetupTool
{
    private const string BakeryPrefabPath = "Assets/Prefabs/Buildings/BakeryMill.prefab";
    private const string BakeryDefPath = "Assets/Data/Buildings/BakeryMill.asset";
    private const string PasturePrefabPath = "Assets/Prefabs/Buildings/LivestockPasture.prefab";
    private const string PastureDefPath = "Assets/Data/Buildings/LivestockPasture.asset";
    private const string TavernPrefabPath = "Assets/Prefabs/Buildings/Tavern.prefab";
    private const string TavernDefPath = "Assets/Data/Buildings/Tavern.asset";
    private const string GranaryPrefabPath = "Assets/Prefabs/Buildings/Granary.prefab";

    [MenuItem("Tools/Economy/Setup Bakery, Pasture & Tavern")]
    public static void SetupAll()
    {
        UpdateGranaryForNewFoods();

        GameObject bakeryPrefab = BuildBakeryPrefab();
        BuildingDefinition bakeryDef = UpsertDefinition(
            BakeryDefPath, "Bakery Mill", BuildingCategory.Economy,
            "Refines 1 Food into 3 Bread (3x food multiplier & Bread variety bonus).",
            wood: 10, stone: 6, planks: 0, footprint: new Vector3(4.8f, 5.2f, 4.8f), prefab: bakeryPrefab, hasInv: true, baseCap: 30);

        GameObject pasturePrefab = BuildPasturePrefab();
        BuildingDefinition pastureDef = UpsertDefinition(
            PastureDefPath, "Livestock Pasture", BuildingCategory.Economy,
            "Fenced grazing paddock steadily producing Meat for food variety.",
            wood: 8, stone: 4, planks: 0, footprint: new Vector3(6.2f, 2.8f, 5.6f), prefab: pasturePrefab, hasInv: true, baseCap: 24);

        GameObject tavernPrefab = BuildTavernPrefab();
        BuildingDefinition tavernDef = UpsertDefinition(
            TavernDefPath, "Tavern", BuildingCategory.Economy,
            "Serves ale & cider from surplus Food for +12 / +16 / +20 Approval.",
            wood: 10, stone: 6, planks: 4, footprint: new Vector3(5.6f, 4.2f, 5.0f), prefab: tavernPrefab, hasInv: false, baseCap: 0);

        RegisterInBuildBar(bakeryDef);
        RegisterInBuildBar(pastureDef);
        RegisterInBuildBar(tavernDef);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        BuildingIconGenerator.GenerateAllBuildingIcons();

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[BakeryPastureTavernSetupTool] Created Bakery / Mill, Livestock Pasture, and Tavern prefabs, definitions, icons, and updated Granary for Bread & Meat.");
    }

    private static void UpdateGranaryForNewFoods()
    {
        ResourceType[] foodTypes = { ResourceType.Food, ResourceType.Bread, ResourceType.Meat };
        if (AssetDatabase.LoadAssetAtPath<GameObject>(GranaryPrefabPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(GranaryPrefabPath);
            StorageNode sn = root.GetComponent<StorageNode>();
            if (sn != null)
            {
                sn.acceptedResources = foodTypes;
                EditorUtility.SetDirty(sn);
            }
            PrefabUtility.SaveAsPrefabAsset(root, GranaryPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        StorageNode[] sceneNodes = Object.FindObjectsByType<StorageNode>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneNodes.Length; i++)
        {
            StorageNode sn = sceneNodes[i];
            if (sn == null) continue;
            if (sn.gameObject.name.Contains("Granary"))
            {
                sn.acceptedResources = foodTypes;
                EditorUtility.SetDirty(sn);
            }
        }
    }

    private static GameObject BuildBakeryPrefab()
    {
        GameObject root = new GameObject("BakeryMill");
        Vector3 footprint = new Vector3(4.8f, 5.2f, 4.8f);
        AttachFittedVisual(root.transform, new[]
        {
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/WindMill_URP.prefab",
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_5_URP.prefab"
        }, footprint);

        AddRootPhysics(root, footprint);
        EntityLevel el = root.AddComponent<EntityLevel>();
        el.maxLevel = 3;

        Inventory inv = root.AddComponent<Inventory>();
        inv.maxCapacity = 30;

        StorageNode sn = root.AddComponent<StorageNode>();
        sn.role = StorageRole.ProducerBuffer;
        sn.inventory = inv;
        sn.acceptedResources = new[] { ResourceType.Bread };

        RefineryProduction rp = root.AddComponent<RefineryProduction>();
        rp.workshopDisplayName = "Bakery Mill";
        rp.inputResource = ResourceType.Food;
        rp.inputAmount = 1;
        rp.outputResource = ResourceType.Bread;
        rp.outputAmount = 3;
        rp.refineDurationSeconds = 7f;
        rp.workSfx = VillageSfx.WoodChop;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = "Bakery Mill";
        lm.buildingDefinitionName = "Bakery Mill";
        lm.entityLevel = el;
        lm.landmarkInventory = inv;
        lm.upgradeWoodCosts = new[] { 8, 14 };
        lm.upgradePlanksCosts = new[] { 4, 8 };

        root.AddComponent<SaveableEntity>();
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, BakeryPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildPasturePrefab()
    {
        GameObject root = new GameObject("LivestockPasture");
        Vector3 footprint = new Vector3(6.2f, 2.8f, 5.6f);
        AttachFittedVisual(root.transform, new[]
        {
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/Animal_Shed_URP.prefab",
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_1_URP.prefab"
        }, new Vector3(4.2f, 2.6f, 3.6f));

        // Add 3 lightweight grazing sheep/cattle shapes in the front paddock.
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material woolMat = new Material(lit);
        woolMat.SetColor("_BaseColor", new Color(0.90f, 0.87f, 0.80f, 1f));
        woolMat.enableInstancing = true;
        AssetDatabase.CreateAsset(woolMat, "Assets/Materials/M_PastureLivestock.mat");

        Vector3[] animalPos = { new Vector3(-1.4f, 0.35f, 1.8f), new Vector3(0.2f, 0.35f, 2.1f), new Vector3(1.5f, 0.35f, 1.6f) };
        for (int i = 0; i < animalPos.Length; i++)
        {
            GameObject sheep = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            sheep.name = $"Livestock_{i + 1}";
            sheep.transform.SetParent(root.transform, false);
            sheep.transform.localPosition = animalPos[i];
            sheep.transform.localRotation = Quaternion.Euler(90f, i * 48f, 0f);
            sheep.transform.localScale = new Vector3(0.42f, 0.48f, 0.42f);
            Object.DestroyImmediate(sheep.GetComponent<Collider>());
            sheep.GetComponent<Renderer>().sharedMaterial = woolMat;
        }

        AddRootPhysics(root, footprint);
        EntityLevel el = root.AddComponent<EntityLevel>();
        el.maxLevel = 3;

        Inventory inv = root.AddComponent<Inventory>();
        inv.maxCapacity = 24;

        StorageNode sn = root.AddComponent<StorageNode>();
        sn.role = StorageRole.ProducerBuffer;
        sn.inventory = inv;
        sn.acceptedResources = new[] { ResourceType.Meat };

        LivestockPastureBuilding pasture = root.AddComponent<LivestockPastureBuilding>();
        pasture.entityLevel = el;
        pasture.bufferInventory = inv;
        pasture.storageNode = sn;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = "Livestock Pasture";
        lm.buildingDefinitionName = "Livestock Pasture";
        lm.entityLevel = el;
        lm.landmarkInventory = inv;
        lm.upgradeWoodCosts = new[] { 6, 12 };
        lm.upgradePlanksCosts = new[] { 3, 6 };

        root.AddComponent<SaveableEntity>();
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PasturePrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildTavernPrefab()
    {
        GameObject root = new GameObject("Tavern");
        Vector3 footprint = new Vector3(5.6f, 4.2f, 5.0f);
        AttachFittedVisual(root.transform, new[]
        {
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/Tavern_URP.prefab",
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_8_URP.prefab"
        }, footprint);

        AddRootPhysics(root, footprint);
        EntityLevel el = root.AddComponent<EntityLevel>();
        el.maxLevel = 3;

        TavernBuilding tavern = root.AddComponent<TavernBuilding>();
        tavern.entityLevel = el;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = "Tavern";
        lm.buildingDefinitionName = "Tavern";
        lm.entityLevel = el;
        lm.upgradeWoodCosts = new[] { 10, 16 };
        lm.upgradePlanksCosts = new[] { 6, 10 };
        lm.upgradeCutStoneCosts = new[] { 2, 6 };

        root.AddComponent<SaveableEntity>();
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, TavernPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static void AttachFittedVisual(Transform parent, string[] candidatePaths, Vector3 footprint)
    {
        GameObject holder = new GameObject("Visual");
        holder.transform.SetParent(parent, false);

        GameObject src = null;
        for (int i = 0; i < candidatePaths.Length; i++)
        {
            src = AssetDatabase.LoadAssetAtPath<GameObject>(candidatePaths[i]);
            if (src != null) break;
        }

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
                    float s = Mathf.Min(
                        (footprint.x * 0.90f) / Mathf.Max(0.1f, b.size.x),
                        (footprint.z * 0.90f) / Mathf.Max(0.1f, b.size.z));
                    inst.transform.localScale = Vector3.one * Mathf.Clamp(s, 0.25f, 3.0f);
                    Bounds sb = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) sb.Encapsulate(rends[i].bounds);
                    inst.transform.localPosition += new Vector3(-sb.center.x, -sb.min.y, -sb.center.z);
                }
            }
        }
    }

    private static void AddRootPhysics(GameObject root, Vector3 footprint)
    {
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, footprint.y * 0.5f, 0f);
        box.size = footprint;

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box.center;
        obs.size = footprint;
        obs.carving = true;
    }

    private static BuildingDefinition UpsertDefinition(
        string path, string bName, BuildingCategory cat, string desc,
        int wood, int stone, int planks, Vector3 footprint, GameObject prefab, bool hasInv, int baseCap)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, path);
        }

        def.buildingName = bName;
        def.category = cat;
        def.description = desc;
        def.woodCost = wood;
        def.stoneCost = stone;
        def.planksCost = planks;
        def.ironCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = 0;
        def.goldCost = 0;
        def.footprintSize = footprint;
        def.prefab = prefab;
        def.hasInventory = hasInv;
        def.baseStorageCapacity = baseCap;
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);
        return def;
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
