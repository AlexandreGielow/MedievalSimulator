using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sets up the Gold Nodes & Treasury System:
/// 1. Creates gleaming URP Gold Ore & Carried Gold materials and wires goldCarriedMaterial
///    onto Villager.prefab + all scene villagers.
/// 2. Spawns 6 harvestable Gold Ore Veins (using faceted polygon ore meshes) further from
///    the starting village clearing across the outer hills (risk/reward expansion) under
///    [Environment]/ResourceNodes/GoldVeins with SaveableEntity IDs.
/// 3. Builds the optional Mine / Smelter prefab (using Medieval Village Pack URP models,
///    ProducerBuffer StorageNode accepting Gold/Iron/Stone, SmelterBuilding, SaveableEntity)
///    and Smelter.asset BuildingDefinition (Economy tab, 8W 6S), registered in BuildBarHUD
///    and SaveGameManager, with a fresh 3D Build Menu thumbnail.
/// 4. Integrates Gold costs into higher-tier TechDefinition assets and MilitaryTrainingBuilding
///    prefab upgrades (Barracks, ArcheryRange, Stable).
/// </summary>
public static class GoldSystemSetupTool
{
    private const string SmelterPrefabPath = "Assets/Prefabs/Buildings/Smelter.prefab";
    private const string SmelterDefPath = "Assets/Data/Buildings/Smelter.asset";
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string PackPrefabsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP";

    [MenuItem("Tools/MedievalSimulator/Setup Gold Nodes & Treasury System")]
    public static void SetupGoldSystem()
    {
        EnsureFolder("Assets/Materials/Resources");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");

        // 1. Create URP Gold materials and wire carried gold material onto villagers.
        Material hostRockMat = LoadOrCreateUrpMat("Assets/Materials/Resources/M_GoldHostRock.mat", new Color(0.24f, 0.23f, 0.25f), 0.14f, 0.10f);
        Material goldVeinMat = LoadOrCreateUrpMat("Assets/Materials/Resources/M_GoldOreVein.mat", new Color(0.94f, 0.74f, 0.16f), 0.78f, 0.92f);
        Material carriedGoldMat = LoadOrCreateUrpMat("Assets/Materials/M_CarriedGold.mat", new Color(0.96f, 0.78f, 0.20f), 0.75f, 0.88f);
        int villagersWired = WireCarriedGoldOntoVillagers(carriedGoldMat);

        // 2. Spawn 6 distant harvestable Gold Ore Veins for risk/reward expansion.
        int goldVeinCount = SpawnGoldOreVeins(hostRockMat, goldVeinMat);

        // 3. Build Mine / Smelter prefab + BuildingDefinition and wire into GameManager.
        GameObject smelterPrefab = BuildSmelterPrefab();
        BuildingDefinition smelterDef = CreateOrUpdateSmelterDefinition(smelterPrefab);
        WireSmelterIntoGameManager(smelterDef);

        // 4. Integrate Gold costs into higher-tier TechDefinitions & military building upgrades.
        ConfigureHigherTierTechGoldCosts();
        ConfigureMilitaryUpgradeGoldCosts();

        // 5. Regenerate 3D Build Menu icons so Mine / Smelter has a crisp thumbnail.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[GoldSystemSetupTool] Spawned {goldVeinCount} distant Gold Veins, wired carried gold onto {villagersWired} villager(s), created Mine / Smelter (8W 6S), and configured Gold costs on higher-tier techs & military upgrades.");
    }

    private static int WireCarriedGoldOntoVillagers(Material carriedGoldMat)
    {
        int count = 0;
        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            if (sceneVillagers[i] == null) continue;
            sceneVillagers[i].goldCarriedMaterial = carriedGoldMat;
            EditorUtility.SetDirty(sceneVillagers[i]);
            count++;
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(VillagerPrefabPath))
            {
                RTSVillager v = scope.prefabContentsRoot.GetComponent<RTSVillager>();
                if (v != null)
                {
                    v.goldCarriedMaterial = carriedGoldMat;
                }
            }
        }

        return count;
    }

    private static int SpawnGoldOreVeins(Material hostRockMat, Material goldVeinMat)
    {
        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform resRoot = FindOrCreateGroup("ResourceNodes", envRoot);
        Transform oldGroup = resRoot.Find("GoldVeins");
        if (oldGroup != null)
        {
            Object.DestroyImmediate(oldGroup.gameObject);
        }

        GameObject goldGroup = new GameObject("GoldVeins");
        goldGroup.transform.SetParent(resRoot, false);

        Mesh hostA = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_IronHost_A.asset");
        Mesh hostB = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_IronHost_B.asset");
        Mesh crystalA = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_IronCrystal_A.asset");
        Mesh crystalB = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_IronCrystal_B.asset");

        // Placed further out across outer ridges & hills (~32m-52m from village center) for risk/reward expansion.
        Vector2[] goldCoords =
        {
            new Vector2(-34f,  26f), // Northwest forested ridge
            new Vector2(-42f, -18f), // Far western hills
            new Vector2(-18f, -38f), // Southern hillside
            new Vector2( 16f,  38f), // Northern bluff
            new Vector2( 36f, -26f), // Southeastern valley beyond clearing
            new Vector2( 46f,  18f)  // Eastern high ground near river bend
        };

        for (int i = 0; i < goldCoords.Length; i++)
        {
            Vector3 pos = new Vector3(goldCoords[i].x, 0f, goldCoords[i].y);
            pos.y = TerrainUtility.SampleHeight(pos);

            GameObject root = new GameObject($"GoldVein_{i + 1}");
            root.transform.SetParent(goldGroup.transform, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, i * 63f, 0f);

            float scale = 1.05f + (i % 3) * 0.12f;
            root.transform.localScale = Vector3.one * scale;

            Mesh hostMesh = (i % 2 == 0) ? hostA : hostB;
            Mesh crystalMesh = (i % 2 == 0) ? crystalA : crystalB;

            CreateOreMeshChild(root.transform, "HostRock", hostMesh, hostRockMat, Vector3.zero, Vector3.zero, Vector3.one);
            CreateOreMeshChild(root.transform, "GoldCrystals_Main", crystalMesh, goldVeinMat, Vector3.zero, Vector3.zero, Vector3.one * 1.04f);
            CreateOreMeshChild(root.transform, "GoldCrystals_Side", crystalMesh, goldVeinMat, new Vector3(0.32f, -0.05f, -0.22f), new Vector3(0f, 128f, 0f), Vector3.one * 0.72f);

            SphereCollider col = root.AddComponent<SphereCollider>();
            col.center = new Vector3(0f, 0.75f, 0f);
            col.radius = 1.25f;

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Capsule;
            obs.center = new Vector3(0f, 0.75f, 0f);
            obs.radius = 1.15f;
            obs.height = 1.6f;
            obs.carving = true;

            HarvestableNode node = root.AddComponent<HarvestableNode>();
            node.resourceType = ResourceType.Gold;
            node.requiredSkill = SkillType.Mining;
            node.remainingYield = 8;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();
        }

        return goldCoords.Length;
    }

    private static void CreateOreMeshChild(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 localEuler, Vector3 localScale)
    {
        GameObject child = mesh != null ? new GameObject(name) : GameObject.CreatePrimitive(PrimitiveType.Cube);
        child.name = name;
        child.transform.SetParent(parent, false);
        child.transform.localPosition = localPos;
        child.transform.localEulerAngles = localEuler;
        child.transform.localScale = localScale;

        Collider c = child.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);

        if (mesh != null)
        {
            MeshFilter mf = child.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = child.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
        }
        else
        {
            Renderer r = child.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }
    }

    private static GameObject BuildSmelterPrefab()
    {
        GameObject root = new GameObject("Smelter");
        try
        {
            Vector3 footprint = new Vector3(4.6f, 3.6f, 4.2f);
            GameObject visualContainer = new GameObject("BuildingVisual");
            visualContainer.transform.SetParent(root.transform, false);

            // Use House_4_URP + Smoker_URP + Wooden_Cart_URP from Medieval Village Pack Vol.1.
            GameObject houseModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{PackPrefabsRoot}/House_4_URP.prefab");
            if (houseModel != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(houseModel, visualContainer.transform);
                if (PrefabUtility.IsPartOfAnyPrefab(inst))
                {
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                inst.name = "Model";
                StripColliders(inst);
                FitAndGround(inst, visualContainer.transform, footprint, 0.90f);
            }

            AttachProp(visualContainer.transform, $"{PackPrefabsRoot}/Smoker_URP.prefab", "SmelterFurnace", new Vector3(1.55f, 0f, 1.35f), -20f, 1.55f);
            AttachProp(visualContainer.transform, $"{PackPrefabsRoot}/Wooden_Cart_URP.prefab", "OreCart", new Vector3(-1.55f, 0f, 1.25f), 25f, 0.95f);

            // Warm smelter furnace point light.
            GameObject lightGo = new GameObject("SmelterLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(1.55f, 1.4f, 1.55f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1.0f, 0.62f, 0.18f);
            light.range = 6f;
            light.intensity = 2.0f;
            light.shadows = LightShadows.None;

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.8f, 0f);
            col.size = new Vector3(4.4f, 3.6f, 4.0f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1.4f, 0f);
            obs.size = new Vector3(4.6f, 2.8f, 4.2f);
            obs.carving = true;

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            Inventory inv = root.AddComponent<Inventory>();
            inv.maxCapacity = 16;

            StorageNode storage = root.AddComponent<StorageNode>();
            storage.role = StorageRole.ProducerBuffer;
            storage.acceptedResources = new[] { ResourceType.Gold, ResourceType.Iron, ResourceType.Stone };
            storage.inventory = inv;
            storage.minPickupItems = 2;
            storage.pickupFillRatio = 0.25f;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Ore Smelter";
            lm.buildingDefinitionName = "Ore Smelter";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;
            lm.landmarkInventory = inv;
            lm.upgradeWoodCosts = new[] { 8, 16 };
            lm.upgradeGoldCosts = new[] { 4, 8 };
            lm.storageCapacityPerLevel = new[] { 16, 32, 50 };

            SmelterBuilding smelter = root.AddComponent<SmelterBuilding>();
            smelter.entityLevel = lvl;
            smelter.baseOreSpeedBonus = 0.25f;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, SmelterPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateSmelterDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(SmelterDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, SmelterDefPath);
        }

        def.buildingName = "Ore Smelter";
        def.category = BuildingCategory.Economy;
        def.description = "Forward ore drop-off & smelter (+25% village Gold/Iron/Stone mining speed per smelter, scaling with level).";
        def.woodCost = 8;
        def.stoneCost = 6;
        def.ironCost = 0;
        def.footprintSize = new Vector3(4.6f, 3.6f, 4.2f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = true;
        def.baseStorageCapacity = 16;
        def.maxLevel = 3;
        def.requiredTechId = string.Empty;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireSmelterIntoGameManager(BuildingDefinition smelterDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(smelterDef)) hud.buildings.Add(smelterDef);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(smelterDef)) saveMgr.buildingDefinitions.Add(smelterDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static void ConfigureHigherTierTechGoldCosts()
    {
        SetTechGoldCost("Assets/Data/Tech/Tech_Crossbows.asset", 6);
        SetTechGoldCost("Assets/Data/Tech/Tech_Fletching.asset", 4);
        SetTechGoldCost("Assets/Data/Tech/Tech_ReinforcedCarts.asset", 4);
        SetTechGoldCost("Assets/Data/Tech/Tech_StoneMasonry.asset", 4);
    }

    private static void SetTechGoldCost(string assetPath, int gold)
    {
        TechDefinition tech = AssetDatabase.LoadAssetAtPath<TechDefinition>(assetPath);
        if (tech == null) return;
        tech.goldCost = gold;
        EditorUtility.SetDirty(tech);
    }

    private static void ConfigureMilitaryUpgradeGoldCosts()
    {
        string[] militaryPrefabs =
        {
            "Assets/Prefabs/Buildings/Barracks.prefab",
            "Assets/Prefabs/Buildings/ArcheryRange.prefab",
            "Assets/Prefabs/Buildings/Stable.prefab"
        };

        for (int i = 0; i < militaryPrefabs.Length; i++)
        {
            string path = militaryPrefabs[i];
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) continue;

            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(path))
            {
                LandmarkInfo lm = scope.prefabContentsRoot.GetComponent<LandmarkInfo>();
                if (lm != null)
                {
                    lm.upgradeGoldCosts = new[] { 4, 8 };
                }

                MilitaryTrainingBuilding mtb = scope.prefabContentsRoot.GetComponent<MilitaryTrainingBuilding>();
                if (mtb != null)
                {
                    mtb.crossbowGoldCost = 2;
                    mtb.mountGoldCost = 2;
                }
            }
        }
    }

    private static void FitAndGround(GameObject model, Transform parentSpace, Vector3 footprint, float fillRatio)
    {
        Bounds raw = ComputeLocalBounds(parentSpace, model);
        float scale = Mathf.Min((footprint.x * fillRatio) / Mathf.Max(0.1f, raw.size.x), (footprint.z * fillRatio) / Mathf.Max(0.1f, raw.size.z));
        model.transform.localScale = Vector3.one * scale;
        Bounds scaled = ComputeLocalBounds(parentSpace, model);
        model.transform.localPosition += new Vector3(-scaled.center.x, -scaled.min.y, -scaled.center.z);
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
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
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
