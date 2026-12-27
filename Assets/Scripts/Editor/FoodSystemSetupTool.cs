using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Sets up the Food & Hunger loop: creates the buildable FarmField prefab + BuildingDefinition
/// (Economy tab, 4 Wood), spawns 6 wild regrowing Berry Bushes around the valley clearing,
/// wires VillageFoodManager onto [Systems]/GameManager, and generates Farm Field's 3D menu icon.
/// </summary>
public static class FoodSystemSetupTool
{
    private const string FarmPrefabPath = "Assets/Prefabs/Buildings/FarmField.prefab";
    private const string FarmDefPath = "Assets/Data/Buildings/FarmField.asset";

    [MenuItem("Tools/MedievalSimulator/Setup Food & Hunger Loop (Farms & Berry Bushes)")]
    public static void SetupFoodSystem()
    {
        // 1. Create clean URP Lit materials for tilled soil, wheat, berry bushes, and crimson berries.
        Material soilMat = LoadOrCreateUrpMat("Assets/Materials/M_TilledSoil.mat", new Color(0.27f, 0.19f, 0.12f), 0.06f);
        Material wheatMat = LoadOrCreateUrpMat("Assets/Materials/M_WheatGold.mat", new Color(0.84f, 0.69f, 0.24f), 0.08f);
        Material bushMat = LoadOrCreateUrpMat("Assets/Materials/M_BerryFoliage.mat", new Color(0.16f, 0.34f, 0.14f), 0.10f);
        Material berryMat = LoadOrCreateUrpMat("Assets/Materials/M_BerryRed.mat", new Color(0.76f, 0.12f, 0.16f), 0.22f);
        Material timberMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Buildings/M_DarkTimber.mat");
        if (timberMat == null)
        {
            timberMat = LoadOrCreateUrpMat("Assets/Materials/M_Wood.mat", new Color(0.42f, 0.27f, 0.16f), 0.10f);
        }

        // 2. Build FarmField prefab + BuildingDefinition.
        GameObject farmPrefab = BuildFarmFieldPrefab(soilMat, wheatMat, timberMat);
        BuildingDefinition farmDef = CreateOrUpdateFarmDefinition(farmPrefab);

        // 3. Spawn 6 wild Berry Bushes under [Environment]/ResourceNodes/BerryBushes and upgrade them to polygon meshes.
        int bushCount = SpawnWildBerryBushes(bushMat, berryMat);
        BerryBushPolygonUpgrader.UpgradeAllBerryBushes();

        // 4. Wire VillageFoodManager, BuildBarHUD, and SaveGameManager on [Systems]/GameManager.
        WireIntoGameManager(farmDef);

        // 5. Rebuild GrassSpawner so grass clears around the new Berry Bushes.
        GrassSpawner grass = UnityEngine.Object.FindAnyObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        // 6. Regenerate Build Menu 3D thumbnails so Farm Field has a crisp icon.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[FoodSystemSetupTool] Created FarmField prefab + BuildingDefinition (4W), spawned {bushCount} regrowing Berry Bushes, and wired VillageFoodManager.");
    }

    private static GameObject BuildFarmFieldPrefab(Material soilMat, Material wheatMat, Material timberMat)
    {
        GameObject root = new GameObject("FarmField");
        try
        {
            // Raised dark tilled earth plot (5m x 5m).
            AddPart(root.transform, "SoilBase", PrimitiveType.Cube, new Vector3(0f, 0.07f, 0f), Vector3.zero, new Vector3(4.8f, 0.16f, 4.8f), soilMat);

            // Low rustic timber corner posts & perimeter border rails.
            float p = 2.42f;
            AddPart(root.transform, "PostFL", PrimitiveType.Cube, new Vector3(-p, 0.35f,  p), Vector3.zero, new Vector3(0.16f, 0.7f, 0.16f), timberMat);
            AddPart(root.transform, "PostFR", PrimitiveType.Cube, new Vector3( p, 0.35f,  p), Vector3.zero, new Vector3(0.16f, 0.7f, 0.16f), timberMat);
            AddPart(root.transform, "PostBL", PrimitiveType.Cube, new Vector3(-p, 0.35f, -p), Vector3.zero, new Vector3(0.16f, 0.7f, 0.16f), timberMat);
            AddPart(root.transform, "PostBR", PrimitiveType.Cube, new Vector3( p, 0.35f, -p), Vector3.zero, new Vector3(0.16f, 0.7f, 0.16f), timberMat);
            AddPart(root.transform, "RailBack", PrimitiveType.Cube, new Vector3(0f, 0.48f, -p), Vector3.zero, new Vector3(4.85f, 0.10f, 0.10f), timberMat);
            AddPart(root.transform, "RailLeft", PrimitiveType.Cube, new Vector3(-p, 0.48f, 0f), Vector3.zero, new Vector3(0.10f, 0.10f, 4.85f), timberMat);
            AddPart(root.transform, "RailRight", PrimitiveType.Cube, new Vector3( p, 0.48f, 0f), Vector3.zero, new Vector3(0.10f, 0.10f, 4.85f), timberMat);

            // Growing crop rows parented under CropsRoot (scales smoothly in Y from sprout to golden wheat).
            GameObject cropsRoot = new GameObject("CropsRoot");
            cropsRoot.transform.SetParent(root.transform, false);
            cropsRoot.transform.localPosition = new Vector3(0f, 0.14f, 0f);

            for (int row = -2; row <= 2; row++)
            {
                float z = row * 0.85f;
                // Furrow soil ridge + golden wheat row.
                AddPart(root.transform, $"Furrow_{row + 2}", PrimitiveType.Cube, new Vector3(0f, 0.14f, z), Vector3.zero, new Vector3(4.25f, 0.10f, 0.42f), soilMat);
                AddPart(cropsRoot.transform, $"WheatRow_{row + 2}", PrimitiveType.Cube, new Vector3(0f, 0.46f, z), Vector3.zero, new Vector3(4.15f, 0.92f, 0.34f), wheatMat);
            }

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.5f, 0f);
            col.size = new Vector3(4.9f, 1.0f, 4.9f);

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Farm Field";
            lm.buildingDefinitionName = "Farm Field";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;

            HarvestableNode node = root.AddComponent<HarvestableNode>();
            node.resourceType = ResourceType.Food;
            node.requiredSkill = SkillType.Farming;
            node.remainingYield = 0; // Becomes 6 once ripe

            FarmFieldPlot plot = root.AddComponent<FarmFieldPlot>();
            plot.cropsRoot = cropsRoot.transform;
            plot.harvestableNode = node;
            plot.daysToGrow = 1.5f;
            plot.yieldPerHarvest = 6;
            plot.sproutScaleY = 0.18f;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, FarmPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateFarmDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(FarmDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, FarmDefPath);
        }

        def.buildingName = "Farm Field";
        def.category = BuildingCategory.Economy;
        def.description = "Cultivated wheat plot. Crops grow over 1.5 days and automatically replant after harvesting Food for Granary upkeep.";
        def.woodCost = 4;
        def.stoneCost = 0;
        def.ironCost = 0;
        def.footprintSize = new Vector3(5.0f, 1.2f, 5.0f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = false;
        def.baseStorageCapacity = 0;
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);
        return def;
    }

    private static int SpawnWildBerryBushes(Material bushMat, Material berryMat)
    {
        Transform resourceNodes = FindOrCreateGroup("ResourceNodes", FindOrCreateGroup("[Environment]", null));
        Transform oldGroup = resourceNodes.Find("BerryBushes");
        if (oldGroup != null)
        {
            UnityEngine.Object.DestroyImmediate(oldGroup.gameObject);
        }

        GameObject bushParent = new GameObject("BerryBushes");
        bushParent.transform.SetParent(resourceNodes, false);

        Vector2[] bushCoords =
        {
            new Vector2(-11.5f, -7.5f),
            new Vector2( 11.5f, -6.5f),
            new Vector2( -5.5f, 12.5f),
            new Vector2( 13.0f,  8.0f),
            new Vector2(-13.5f,  6.5f),
            new Vector2(  6.5f, -13.5f)
        };

        for (int i = 0; i < bushCoords.Length; i++)
        {
            Vector3 pos = new Vector3(bushCoords[i].x, 0f, bushCoords[i].y);
            pos.y = TerrainUtility.SampleHeight(pos);

            GameObject root = new GameObject($"BerryBush_{i + 1}");
            root.transform.SetParent(bushParent.transform, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, i * 57f, 0f);

            // Lush multi-sphere bush canopy.
            AddPart(root.transform, "BushMain", PrimitiveType.Sphere, new Vector3(0f, 0.52f, 0f), Vector3.zero, new Vector3(1.55f, 1.15f, 1.45f), bushMat);
            AddPart(root.transform, "BushSideA", PrimitiveType.Sphere, new Vector3(0.55f, 0.40f, 0.35f), Vector3.zero, new Vector3(1.05f, 0.85f, 0.98f), bushMat);
            AddPart(root.transform, "BushSideB", PrimitiveType.Sphere, new Vector3(-0.52f, 0.42f, -0.28f), Vector3.zero, new Vector3(1.10f, 0.88f, 1.02f), bushMat);

            // Bright crimson berry clusters under Berries child (toggled by BerryBushRegrowth).
            GameObject berriesRoot = new GameObject("Berries");
            berriesRoot.transform.SetParent(root.transform, false);
            Vector3[] berryOffsets =
            {
                new Vector3( 0.42f, 0.86f,  0.34f),
                new Vector3(-0.38f, 0.82f,  0.40f),
                new Vector3( 0.12f, 1.02f, -0.26f),
                new Vector3( 0.72f, 0.62f, -0.10f),
                new Vector3(-0.68f, 0.65f, -0.32f),
                new Vector3( 0.05f, 0.75f,  0.68f)
            };

            for (int b = 0; b < berryOffsets.Length; b++)
            {
                AddPart(berriesRoot.transform, $"Berry_{b + 1}", PrimitiveType.Sphere, berryOffsets[b], Vector3.zero, new Vector3(0.18f, 0.18f, 0.18f), berryMat);
            }

            SphereCollider col = root.AddComponent<SphereCollider>();
            col.center = new Vector3(0f, 0.55f, 0f);
            col.radius = 1.15f;

            HarvestableNode node = root.AddComponent<HarvestableNode>();
            node.resourceType = ResourceType.Food;
            node.requiredSkill = SkillType.Farming;
            node.remainingYield = 5;

            BerryBushRegrowth regrowth = root.AddComponent<BerryBushRegrowth>();
            regrowth.berriesRoot = berriesRoot.transform;
            regrowth.harvestableNode = node;
            regrowth.regrowDays = 1.5f;
            regrowth.maxYield = 5;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();
        }

        return bushCoords.Length;
    }

    private static void WireIntoGameManager(BuildingDefinition farmDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        VillageFoodManager foodMgr = gm.GetComponent<VillageFoodManager>();
        if (foodMgr == null)
        {
            foodMgr = gm.AddComponent<VillageFoodManager>();
        }
        EditorUtility.SetDirty(foodMgr);

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(farmDef)) hud.buildings.Add(farmDef);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(farmDef)) saveMgr.buildingDefinitions.Add(farmDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void AddPart(Transform parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;

        Collider col = part.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.DestroyImmediate(col);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Transform FindOrCreateGroup(string name, Transform parent)
    {
        GameObject existing = null;
        if (parent != null)
        {
            Transform child = parent.Find(name);
            if (child != null) existing = child.gameObject;
        }
        if (existing == null) existing = GameObject.Find(name);
        if (existing == null) existing = new GameObject(name);
        existing.transform.SetParent(parent, false);
        existing.transform.localPosition = Vector3.zero;
        return existing.transform;
    }
}
