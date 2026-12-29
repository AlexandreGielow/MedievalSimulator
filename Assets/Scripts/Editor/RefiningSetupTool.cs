using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sets up the Material Transformation Chains (Refining Buildings):
/// 1. Builds Sawpit (Wood -> Planks) and Stonecutter (Stone -> CutStone) prefabs + BuildingDefinitions.
/// 2. Upgrades the existing Ore Smelter prefab with RefineryProduction (Iron -> IronIngot) while
///    preserving its SmelterBuilding ore-mining speed bonus and forward ore buffer.
/// 3. Updates StoneWall.asset and Lv. 2+ LandmarkInfo upgrades across advanced building prefabs to
///    consume refined materials (Planks, CutStone, IronIngot).
/// 4. Registers Sawpit & Stonecutter in BuildBarHUD and SaveGameManager, updates Woodpile accepted
///    resources, and regenerates 3D Build Menu thumbnails.
/// </summary>
public static class RefiningSetupTool
{
    private const string PackPrefabsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP";
    private const string SawpitPrefabPath = "Assets/Prefabs/Buildings/Sawpit.prefab";
    private const string SawpitDefPath = "Assets/Data/Buildings/Sawpit.asset";
    private const string StonecutterPrefabPath = "Assets/Prefabs/Buildings/Stonecutter.prefab";
    private const string StonecutterDefPath = "Assets/Data/Buildings/Stonecutter.asset";
    private const string SmelterPrefabPath = "Assets/Prefabs/Buildings/Smelter.prefab";
    private const string SmelterDefPath = "Assets/Data/Buildings/Smelter.asset";
    private const string StoneWallDefPath = "Assets/Data/Buildings/StoneWall.asset";
    private const string BlacksmithDefPath = "Assets/Data/Buildings/Blacksmith.asset";

    [MenuItem("Tools/MedievalSimulator/Setup Material Refining Chains")]
    public static void SetupRefiningChains()
    {
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");

        Material plankMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_RefinedPlanks.mat", new Color(0.78f, 0.59f, 0.34f), 0.16f, 0.0f);
        Material cutStoneMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_RefinedCutStone.mat", new Color(0.74f, 0.74f, 0.72f), 0.18f, 0.0f);

        // 1. Build Sawpit & Stonecutter prefabs + BuildingDefinitions.
        GameObject sawpitPrefab = BuildSawpitPrefab(plankMat);
        BuildingDefinition sawpitDef = CreateOrUpdateDefinition(
            SawpitDefPath,
            "Sawpit",
            "Refines raw Wood into milled Planks (1 Wood -> 5 Planks) for weapons, Stone Walls, and Lv. 2+ building upgrades.",
            6, 2, 0, 0, 0, 0,
            new Vector3(4.4f, 3.4f, 4.0f),
            sawpitPrefab,
            25);

        GameObject stonecutterPrefab = BuildStonecutterPrefab(cutStoneMat);
        BuildingDefinition stonecutterDef = CreateOrUpdateDefinition(
            StonecutterDefPath,
            "Stonecutter",
            "Dresses raw Stone into Cut Stone blocks (2 Stone -> 2 Cut Stone) for Stone Walls and Lv. 2+ building upgrades.",
            6, 4, 0, 0, 0, 0,
            new Vector3(4.5f, 3.5f, 4.2f),
            stonecutterPrefab,
            16);

        // 2. Upgrade existing Ore Smelter prefab with RefineryProduction (2 Iron -> 2 IronIngot).
        UpgradeSmelterPrefab();
        BuildingDefinition smelterDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(SmelterDefPath);
        if (smelterDef != null)
        {
            smelterDef.description = "Refines Iron Ore into Iron Ingots (2 Iron -> 2 Ingots) and grants +25% village ore mining speed.";
            EditorUtility.SetDirty(smelterDef);
        }

        // 3. Update StoneWall & Blacksmith descriptions/costs to use refined materials.
        BuildingDefinition stoneWallDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(StoneWallDefPath);
        if (stoneWallDef != null)
        {
            stoneWallDef.woodCost = 0;
            stoneWallDef.stoneCost = 0;
            stoneWallDef.ironCost = 0;
            stoneWallDef.planksCost = 2;
            stoneWallDef.cutStoneCost = 4;
            stoneWallDef.ironIngotCost = 0;
            stoneWallDef.description = "Heavy dressed-stone fortification built from Cut Stone & Planks. Requires Stone Masonry.";
            EditorUtility.SetDirty(stoneWallDef);
        }

        BuildingDefinition blacksmithDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(BlacksmithDefPath);
        if (blacksmithDef != null)
        {
            blacksmithDef.description = "Forges Swords, Spears & Crossbows from Iron Ingots & Planks (Bows use Wood & Iron).";
            EditorUtility.SetDirty(blacksmithDef);
        }

        // 4. Update Lv. 2+ LandmarkInfo upgrade costs on advanced buildings to consume refined materials.
        ConfigureAdvancedUpgradeCosts();

        // 5. Register Sawpit & Stonecutter in GameManager (BuildBarHUD & SaveGameManager) and update Woodpile StorageNode.
        WireIntoScene(sawpitDef, stonecutterDef);

        // 6. Regenerate 3D Build Menu icons.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log("[RefiningSetupTool] Material Refining Chains configured: Sawpit (Wood->Planks), Ore Smelter (Iron->IronIngot), Stonecutter (Stone->CutStone), Stone Wall & Lv.2+ refined costs.");
    }

    private static GameObject BuildSawpitPrefab(Material plankMat)
    {
        GameObject root = new GameObject("Sawpit");
        try
        {
            Vector3 footprint = new Vector3(4.4f, 3.4f, 4.0f);
            GameObject visual = new GameObject("BuildingVisual");
            visual.transform.SetParent(root.transform, false);

            InstantiatePackModel(visual.transform, $"{PackPrefabsRoot}/House_2_URP.prefab", "Model", footprint, 0.86f);
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Stump_A_URP.prefab", "SawStump", new Vector3(-1.45f, 0f, 1.35f), 15f, 0.72f);
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Table_URP.prefab", "SawBench", new Vector3(1.35f, 0f, 1.35f), -12f, 0.88f);

            // Stacked freshly milled lumber planks out front for clear visual silhouette.
            AddBoxPart(visual.transform, "PlankStack_1", new Vector3(1.35f, 0.14f, 1.85f), new Vector3(0f, 8f, 0f), new Vector3(1.15f, 0.14f, 0.32f), plankMat);
            AddBoxPart(visual.transform, "PlankStack_2", new Vector3(1.32f, 0.28f, 1.82f), new Vector3(0f, 5f, 0f), new Vector3(1.12f, 0.14f, 0.30f), plankMat);
            AddBoxPart(visual.transform, "PlankStack_3", new Vector3(1.36f, 0.42f, 1.86f), new Vector3(0f, 11f, 0f), new Vector3(1.08f, 0.12f, 0.28f), plankMat);

            Transform[] spots = CreateWorkerSpots(root.transform, new Vector3(0.65f, 0f, 2.55f), new Vector3(-0.85f, 0f, 2.55f));

            AddStandardBuildingComponents(
                root,
                "Sawpit",
                footprint,
                ResourceType.Wood, 1,
                ResourceType.Planks, 5,
                7f,
                ToolType.Axe,
                VillageSfx.WoodChop,
                spots,
                new[] { 4, 8 },
                new[] { 4, 6 },
                new[] { 0, 2 },
                new int[0]);

            Inventory sawInv = root.GetComponent<Inventory>();
            if (sawInv != null) sawInv.maxCapacity = 25;
            LandmarkInfo sawLm = root.GetComponent<LandmarkInfo>();
            if (sawLm != null) sawLm.storageCapacityPerLevel = new[] { 25, 50, 80 };

            return PrefabUtility.SaveAsPrefabAsset(root, SawpitPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static GameObject BuildStonecutterPrefab(Material cutStoneMat)
    {
        GameObject root = new GameObject("Stonecutter");
        try
        {
            Vector3 footprint = new Vector3(4.5f, 3.5f, 4.2f);
            GameObject visual = new GameObject("BuildingVisual");
            visual.transform.SetParent(root.transform, false);

            InstantiatePackModel(visual.transform, $"{PackPrefabsRoot}/House_6_URP.prefab", "Model", footprint, 0.88f);
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Cart_URP.prefab", "StoneCart", new Vector3(-1.55f, 0f, 1.35f), 28f, 0.92f);

            // Stacked dressed ashlar Cut Stone blocks out front.
            AddBoxPart(visual.transform, "AshlarBlock_1", new Vector3(1.25f, 0.22f, 1.65f), new Vector3(0f, -6f, 0f), new Vector3(0.68f, 0.44f, 0.50f), cutStoneMat);
            AddBoxPart(visual.transform, "AshlarBlock_2", new Vector3(1.88f, 0.22f, 1.62f), new Vector3(0f, 4f, 0f), new Vector3(0.56f, 0.44f, 0.50f), cutStoneMat);
            AddBoxPart(visual.transform, "AshlarBlock_3", new Vector3(1.54f, 0.64f, 1.64f), new Vector3(0f, -2f, 0f), new Vector3(0.66f, 0.40f, 0.48f), cutStoneMat);

            Transform[] spots = CreateWorkerSpots(root.transform, new Vector3(0.75f, 0f, 2.65f), new Vector3(-0.85f, 0f, 2.65f));

            AddStandardBuildingComponents(
                root,
                "Stonecutter",
                footprint,
                ResourceType.Stone, 2,
                ResourceType.CutStone, 2,
                8f,
                ToolType.Pickaxe,
                VillageSfx.StoneMine,
                spots,
                new[] { 4, 8 },
                new[] { 4, 6 },
                new[] { 2, 4 },
                new int[0]);

            return PrefabUtility.SaveAsPrefabAsset(root, StonecutterPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void UpgradeSmelterPrefab()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SmelterPrefabPath) == null) return;

        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(SmelterPrefabPath))
        {
            GameObject root = scope.prefabContentsRoot;
            EntityLevel lvl = root.GetComponent<EntityLevel>();
            Inventory inv = root.GetComponent<Inventory>();
            StorageNode storage = root.GetComponent<StorageNode>();
            if (storage != null)
            {
                storage.acceptedResources = new[]
                {
                    ResourceType.IronIngot,
                    ResourceType.Gold,
                    ResourceType.Iron,
                    ResourceType.Stone
                };
            }

            Transform spot1 = root.transform.Find("WorkerSpot_1");
            Transform spot2 = root.transform.Find("WorkerSpot_2");
            Transform[] spots;
            if (spot1 == null || spot2 == null)
            {
                spots = CreateWorkerSpots(root.transform, new Vector3(0.75f, 0f, 2.65f), new Vector3(-0.85f, 0f, 2.65f));
            }
            else
            {
                spots = new[] { spot1, spot2 };
            }

            RefineryProduction refinery = root.GetComponent<RefineryProduction>();
            if (refinery == null)
            {
                refinery = root.AddComponent<RefineryProduction>();
            }
            refinery.entityLevel = lvl;
            refinery.bufferInventory = inv;
            refinery.storageNode = storage;
            refinery.workshopDisplayName = "Ore Smelter";
            refinery.inputResource = ResourceType.Iron;
            refinery.inputAmount = 2;
            refinery.outputResource = ResourceType.IronIngot;
            refinery.outputAmount = 2;
            refinery.refineDurationSeconds = 8f;
            refinery.xpPerBatch = 12;
            refinery.workTool = ToolType.Pickaxe;
            refinery.workSfx = VillageSfx.AnvilClang;
            refinery.workerSpots = spots;
        }
    }

    private static void ConfigureAdvancedUpgradeCosts()
    {
        SetPrefabUpgradeCosts("Assets/Prefabs/Buildings/House.prefab",
            wood: new[] { 4, 6 }, planks: new[] { 4, 6 }, cutStone: new[] { 0, 2 }, ingots: new int[0], gold: new int[0]);

        string[] militaryPrefabs =
        {
            "Assets/Prefabs/Buildings/Barracks.prefab",
            "Assets/Prefabs/Buildings/ArcheryRange.prefab",
            "Assets/Prefabs/Buildings/Stable.prefab"
        };
        for (int i = 0; i < militaryPrefabs.Length; i++)
        {
            SetPrefabUpgradeCosts(militaryPrefabs[i],
                wood: new[] { 0, 0 }, planks: new[] { 4, 8 }, cutStone: new[] { 0, 4 }, ingots: new[] { 2, 4 }, gold: new[] { 4, 8 });
        }

        string[] civicWorkshops =
        {
            "Assets/Prefabs/Buildings/Blacksmith.prefab",
            "Assets/Prefabs/Buildings/ResearchHall.prefab",
            "Assets/Prefabs/Buildings/Smelter.prefab",
            "Assets/Prefabs/Buildings/TradingPost.prefab"
        };
        for (int i = 0; i < civicWorkshops.Length; i++)
        {
            SetPrefabUpgradeCosts(civicWorkshops[i],
                wood: new[] { 4, 6 }, planks: new[] { 4, 6 }, cutStone: new[] { 2, 4 }, ingots: new[] { 0, 2 }, gold: null);
        }

        string[] woodDefenses =
        {
            "Assets/Prefabs/Buildings/PalisadeWall.prefab",
            "Assets/Prefabs/Buildings/WoodenGate.prefab",
            "Assets/Prefabs/Buildings/Watchtower.prefab"
        };
        for (int i = 0; i < woodDefenses.Length; i++)
        {
            SetPrefabUpgradeCosts(woodDefenses[i],
                wood: new[] { 2, 4 }, planks: new[] { 2, 4 }, cutStone: new[] { 0, 2 }, ingots: new int[0], gold: null);
        }

        SetPrefabUpgradeCosts("Assets/Prefabs/Buildings/StoneWall.prefab",
            wood: new[] { 0, 0 }, planks: new[] { 2, 4 }, cutStone: new[] { 4, 8 }, ingots: new int[0], gold: null);
    }

    private static void SetPrefabUpgradeCosts(
        string prefabPath,
        int[] wood,
        int[] planks,
        int[] cutStone,
        int[] ingots,
        int[] gold)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;

        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
        {
            LandmarkInfo lm = scope.prefabContentsRoot.GetComponent<LandmarkInfo>();
            if (lm == null) return;

            if (wood != null) lm.upgradeWoodCosts = wood;
            if (planks != null) lm.upgradePlanksCosts = planks;
            if (cutStone != null) lm.upgradeCutStoneCosts = cutStone;
            if (ingots != null) lm.upgradeIronIngotCosts = ingots;
            if (gold != null) lm.upgradeGoldCosts = gold;
        }
    }

    private static void WireIntoScene(BuildingDefinition sawpitDef, BuildingDefinition stonecutterDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
            if (hud != null)
            {
                if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
                if (!hud.buildings.Contains(sawpitDef)) hud.buildings.Add(sawpitDef);
                if (!hud.buildings.Contains(stonecutterDef)) hud.buildings.Add(stonecutterDef);
                EditorUtility.SetDirty(hud);
            }

            SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
            if (saveMgr != null)
            {
                if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
                if (!saveMgr.buildingDefinitions.Contains(sawpitDef)) saveMgr.buildingDefinitions.Add(sawpitDef);
                if (!saveMgr.buildingDefinitions.Contains(stonecutterDef)) saveMgr.buildingDefinitions.Add(stonecutterDef);
                EditorUtility.SetDirty(saveMgr);
            }

            EditorUtility.SetDirty(gm);
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            StorageNode wpStorage = wp.GetComponent<StorageNode>();
            if (wpStorage != null)
            {
                wpStorage.acceptedResources = new[]
                {
                    ResourceType.Wood,
                    ResourceType.Stone,
                    ResourceType.Iron,
                    ResourceType.Food,
                    ResourceType.Gold,
                    ResourceType.Sword,
                    ResourceType.Bow,
                    ResourceType.Spear,
                    ResourceType.Crossbow,
                    ResourceType.Planks,
                    ResourceType.IronIngot,
                    ResourceType.CutStone
                };
                EditorUtility.SetDirty(wpStorage);
            }
        }
    }

    private static void AddStandardBuildingComponents(
        GameObject root,
        string displayName,
        Vector3 footprint,
        ResourceType inputRes, int inputAmt,
        ResourceType outputRes, int outputAmt,
        float durationSec,
        ToolType workTool,
        VillageSfx workSfx,
        Transform[] spots,
        int[] upgWood,
        int[] upgPlanks,
        int[] upgCutStone,
        int[] upgIngots)
    {
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, footprint.y * 0.5f, 0f);
        col.size = new Vector3(footprint.x - 0.1f, footprint.y, footprint.z - 0.1f);

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = new Vector3(0f, 1.4f, 0f);
        obs.size = new Vector3(footprint.x, 2.8f, footprint.z);
        obs.carving = true;

        EntityLevel lvl = root.AddComponent<EntityLevel>();
        lvl.level = 1;
        lvl.maxLevel = 3;

        Inventory inv = root.AddComponent<Inventory>();
        inv.maxCapacity = 16;

        StorageNode storage = root.AddComponent<StorageNode>();
        storage.role = StorageRole.ProducerBuffer;
        storage.acceptedResources = new[] { outputRes };
        storage.inventory = inv;
        storage.minPickupItems = 2;
        storage.pickupFillRatio = 0.25f;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = displayName;
        lm.buildingDefinitionName = displayName;
        lm.isPlacedBuilding = true;
        lm.entityLevel = lvl;
        lm.landmarkInventory = inv;
        lm.upgradeWoodCosts = upgWood;
        lm.upgradePlanksCosts = upgPlanks;
        lm.upgradeCutStoneCosts = upgCutStone;
        lm.upgradeIronIngotCosts = upgIngots;
        lm.storageCapacityPerLevel = new[] { 16, 32, 50 };

        RefineryProduction refinery = root.AddComponent<RefineryProduction>();
        refinery.entityLevel = lvl;
        refinery.bufferInventory = inv;
        refinery.storageNode = storage;
        refinery.workshopDisplayName = displayName;
        refinery.inputResource = inputRes;
        refinery.inputAmount = inputAmt;
        refinery.outputResource = outputRes;
        refinery.outputAmount = outputAmt;
        refinery.refineDurationSeconds = durationSec;
        refinery.xpPerBatch = 10;
        refinery.workTool = workTool;
        refinery.workSfx = workSfx;
        refinery.workerSpots = spots;

        SaveableEntity save = root.AddComponent<SaveableEntity>();
        save.EnsureId();
    }

    private static Transform[] CreateWorkerSpots(Transform parent, Vector3 offset1, Vector3 offset2)
    {
        Transform[] spots = new Transform[2];
        Vector3[] offsets = { offset1, offset2 };
        for (int i = 0; i < offsets.Length; i++)
        {
            GameObject spot = new GameObject($"WorkerSpot_{i + 1}");
            spot.transform.SetParent(parent, false);
            spot.transform.localPosition = offsets[i];
            spots[i] = spot.transform;
        }
        return spots;
    }

    private static BuildingDefinition CreateOrUpdateDefinition(
        string assetPath,
        string buildingName,
        string description,
        int wood, int stone, int iron,
        int planks, int ingots, int cutStone,
        Vector3 footprint,
        GameObject prefab,
        int baseStorage)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(assetPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, assetPath);
        }

        def.buildingName = buildingName;
        def.category = BuildingCategory.Economy;
        def.description = description;
        def.woodCost = wood;
        def.stoneCost = stone;
        def.ironCost = iron;
        def.planksCost = planks;
        def.ironIngotCost = ingots;
        def.cutStoneCost = cutStone;
        def.footprintSize = footprint;
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = true;
        def.baseStorageCapacity = baseStorage;
        def.maxLevel = 3;
        def.requiredTechId = string.Empty;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void InstantiatePackModel(Transform parent, string prefabPath, string name, Vector3 footprint, float fillRatio)
    {
        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (modelPrefab == null) return;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, parent);
        if (PrefabUtility.IsPartOfAnyPrefab(inst))
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        inst.name = name;
        StripColliders(inst);

        Bounds raw = ComputeLocalBounds(parent, inst);
        float scale = Mathf.Min((footprint.x * fillRatio) / Mathf.Max(0.1f, raw.size.x), (footprint.z * fillRatio) / Mathf.Max(0.1f, raw.size.z));
        inst.transform.localScale = Vector3.one * scale;
        Bounds scaled = ComputeLocalBounds(parent, inst);
        inst.transform.localPosition += new Vector3(-scaled.center.x, -scaled.min.y, -scaled.center.z);
    }

    private static void AttachProp(Transform parent, string prefabPath, string name, Vector3 offset, float yaw, float targetHeight)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        if (PrefabUtility.IsPartOfAnyPrefab(inst))
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }

        inst.name = name;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = Vector3.one;
        StripColliders(inst);

        Bounds b = ComputeLocalBounds(parent, inst);
        float scale = targetHeight / Mathf.Max(0.05f, b.size.y);
        inst.transform.localScale = Vector3.one * scale;
        Bounds sb = ComputeLocalBounds(parent, inst);
        inst.transform.localPosition = new Vector3(offset.x - sb.center.x, -sb.min.y, offset.z - sb.center.z);
    }

    private static void AddBoxPart(Transform parent, string name, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = pos;
        part.transform.localEulerAngles = euler;
        part.transform.localScale = scale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Rigidbody r in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(r);
        foreach (Animator a in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
    }

    private static Bounds ComputeLocalBounds(Transform space, GameObject target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        bool hasAny = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.one);
        for (int i = 0; i < renderers.Length; i++)
        {
            Bounds wb = renderers[i].bounds;
            for (int cx = 0; cx < 2; cx++)
                for (int cy = 0; cy < 2; cy++)
                    for (int cz = 0; cz < 2; cz++)
                    {
                        Vector3 pt = space.InverseTransformPoint(new Vector3(cx == 0 ? wb.min.x : wb.max.x, cy == 0 ? wb.min.y : wb.max.y, cz == 0 ? wb.min.z : wb.max.z));
                        if (!hasAny) { result = new Bounds(pt, Vector3.zero); hasAny = true; }
                        else result.Encapsulate(pt);
                    }
        }
        return result;
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness, float metallic)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath)) return;
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
