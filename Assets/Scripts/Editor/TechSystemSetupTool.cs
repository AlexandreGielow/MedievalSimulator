using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Seeds the 6 starter TechDefinition ScriptableObjects, builds the ResearchHall prefab
/// and BuildingDefinition (Economy tab, 12W 8S), wires TechManager & TechTreeHUD onto
/// [Systems]/GameManager, and generates the 3D Build Menu thumbnail icon.
/// </summary>
public static class TechSystemSetupTool
{
    private const string TechDataFolder = "Assets/Data/Tech";
    private const string HallPrefabPath = "Assets/Prefabs/Buildings/ResearchHall.prefab";
    private const string HallDefPath = "Assets/Data/Buildings/ResearchHall.asset";

    [MenuItem("Tools/MedievalSimulator/Setup Tech Tree & Research Hall")]
    public static void SetupTechSystem()
    {
        EnsureFolder(TechDataFolder);
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");
        EnsureFolder("Assets/Materials/Buildings");

        // 1. Create clean URP Lit materials for the medieval Research Hall.
        Material stoneMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_ResearchStone.mat", new Color(0.56f, 0.54f, 0.49f), 0.12f);
        Material plasterMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_ResearchPlaster.mat", new Color(0.82f, 0.77f, 0.67f), 0.08f);
        Material slateRoofMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_ResearchSlateRoof.mat", new Color(0.20f, 0.28f, 0.38f), 0.22f);
        Material timberMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Buildings/M_DarkTimber.mat");
        if (timberMat == null)
        {
            timberMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_ResearchTimber.mat", new Color(0.32f, 0.21f, 0.12f), 0.10f);
        }
        Material goldMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_ResearchGoldTrim.mat", new Color(0.84f, 0.67f, 0.22f), 0.65f, 0.72f);
        Material glassMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_ResearchGlass.mat", new Color(0.95f, 0.84f, 0.48f), 0.45f, 0.0f);

        // 2. Seed 6 starter TechDefinition assets with prerequisite links.
        List<TechDefinition> seededTechs = SeedStarterTechs();

        // 3. Build ResearchHall prefab + BuildingDefinition.
        GameObject hallPrefab = BuildResearchHallPrefab(stoneMat, plasterMat, slateRoofMat, timberMat, goldMat, glassMat);
        BuildingDefinition hallDef = CreateOrUpdateHallDefinition(hallPrefab);

        // 4. Wire TechManager, TechTreeHUD, BuildBarHUD, and SaveGameManager on [Systems]/GameManager.
        WireIntoGameManager(seededTechs, hallDef);

        // 5. Regenerate 3D Build Menu icons so Research Hall has a crisp thumbnail.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[TechSystemSetupTool] Seeded {seededTechs.Count} TechDefinitions, created ResearchHall prefab + BuildingDefinition (12W 8S), and wired TechManager & TechTreeHUD.");
    }

    private static List<TechDefinition> SeedStarterTechs()
    {
        TechDefinition ironAxes = CreateOrUpdateTech(
            "Tech_IronAxes.asset",
            "iron_axes",
            "Iron Axes",
            "Tempered iron felling axes speed up timber harvesting across the valley.",
            TechCategory.Economy,
            wood: 6, stone: 0, iron: 4, food: 0, seconds: 20f,
            prereqs: null,
            woodGather: 0.20f);

        TechDefinition reinforcedCarts = CreateOrUpdateTech(
            "Tech_ReinforcedCarts.asset",
            "reinforced_carts",
            "Reinforced Carts",
            "Sturdy iron-banded packs and handcarts let every villager haul more resources per trip.",
            TechCategory.Economy,
            wood: 8, stone: 4, iron: 0, food: 0, seconds: 25f,
            prereqs: new[] { ironAxes },
            carryCap: 2);

        TechDefinition forgedBlades = CreateOrUpdateTech(
            "Tech_ForgedBlades.asset",
            "forged_blades",
            "Forged Blades",
            "Quenched steel swords increase melee attack damage for Infantry and Cavalry.",
            TechCategory.Military,
            wood: 6, stone: 0, iron: 6, food: 0, seconds: 24f,
            prereqs: null,
            meleeDmg: 0.20f);

        TechDefinition fletching = CreateOrUpdateTech(
            "Tech_Fletching.asset",
            "fletching",
            "Fletching",
            "Balanced broadhead arrows and goose-feather fletching increase Archery damage.",
            TechCategory.Military,
            wood: 8, stone: 0, iron: 4, food: 0, seconds: 24f,
            prereqs: new[] { forgedBlades },
            rangedDmg: 0.20f);

        TechDefinition stoneMasonry = CreateOrUpdateTech(
            "Tech_StoneMasonry.asset",
            "stone_masonry",
            "Stone Masonry",
            "Mortared foundations reinforce all Palisade Walls, Wooden Gates, and Watchtowers.",
            TechCategory.Defense,
            wood: 6, stone: 10, iron: 0, food: 0, seconds: 28f,
            prereqs: null,
            wallHp: 0.35f);

        TechDefinition cropRotation = CreateOrUpdateTech(
            "Tech_CropRotation.asset",
            "crop_rotation",
            "Crop Rotation",
            "Three-field medieval agriculture speeds up Farming harvests and improves haul efficiency.",
            TechCategory.Civic,
            wood: 6, stone: 0, iron: 0, food: 6, seconds: 22f,
            prereqs: null,
            foodGather: 0.25f,
            carryCap: 1);

        return new List<TechDefinition>
        {
            ironAxes,
            reinforcedCarts,
            forgedBlades,
            fletching,
            stoneMasonry,
            cropRotation
        };
    }

    private static TechDefinition CreateOrUpdateTech(
        string fileName,
        string techId,
        string displayName,
        string description,
        TechCategory category,
        int wood,
        int stone,
        int iron,
        int food,
        float seconds,
        TechDefinition[] prereqs,
        float gatherAll = 0f,
        float woodGather = 0f,
        float miningGather = 0f,
        float foodGather = 0f,
        int carryCap = 0,
        float meleeDmg = 0f,
        float rangedDmg = 0f,
        float wallHp = 0f,
        string unlocksBuilding = "")
    {
        string path = $"{TechDataFolder}/{fileName}";
        TechDefinition tech = AssetDatabase.LoadAssetAtPath<TechDefinition>(path);
        if (tech == null)
        {
            tech = ScriptableObject.CreateInstance<TechDefinition>();
            AssetDatabase.CreateAsset(tech, path);
        }

        tech.techId = techId;
        tech.displayName = displayName;
        tech.description = description;
        tech.category = category;
        tech.woodCost = wood;
        tech.stoneCost = stone;
        tech.ironCost = iron;
        tech.foodCost = food;
        tech.researchSeconds = seconds;
        tech.prerequisites = prereqs ?? new TechDefinition[0];
        tech.gatherSpeedBonus = gatherAll;
        tech.woodGatherSpeedBonus = woodGather;
        tech.miningGatherSpeedBonus = miningGather;
        tech.foodGatherSpeedBonus = foodGather;
        tech.carryCapacityBonus = carryCap;
        tech.meleeDamageBonus = meleeDmg;
        tech.rangedDamageBonus = rangedDmg;
        tech.wallHpBonus = wallHp;
        tech.unlocksBuildingId = unlocksBuilding;

        EditorUtility.SetDirty(tech);
        return tech;
    }

    private static GameObject BuildResearchHallPrefab(
        Material stoneMat,
        Material plasterMat,
        Material slateRoofMat,
        Material timberMat,
        Material goldMat,
        Material glassMat)
    {
        GameObject root = new GameObject("ResearchHall");
        try
        {
            // Raised stone plinth & front steps.
            AddPart(root.transform, "StoneFoundation", PrimitiveType.Cube, new Vector3(0f, 0.25f, 0f), Vector3.zero, new Vector3(5.0f, 0.50f, 4.6f), stoneMat);
            AddPart(root.transform, "FrontSteps", PrimitiveType.Cube, new Vector3(0f, 0.14f, 2.55f), Vector3.zero, new Vector3(2.2f, 0.28f, 0.65f), stoneMat);

            // Main lower stone walls + upper half-timbered scholar library chamber.
            AddPart(root.transform, "MainStoneBody", PrimitiveType.Cube, new Vector3(0f, 1.35f, 0f), Vector3.zero, new Vector3(4.5f, 1.75f, 4.1f), stoneMat);
            AddPart(root.transform, "UpperLibraryBody", PrimitiveType.Cube, new Vector3(0f, 2.75f, 0f), Vector3.zero, new Vector3(4.75f, 1.25f, 4.35f), plasterMat);

            // Corner timber columns & horizontal cross-beams.
            float px = 2.34f;
            float pz = 2.14f;
            AddPart(root.transform, "PillarFL", PrimitiveType.Cube, new Vector3(-px, 1.85f,  pz), Vector3.zero, new Vector3(0.24f, 3.2f, 0.24f), timberMat);
            AddPart(root.transform, "PillarFR", PrimitiveType.Cube, new Vector3( px, 1.85f,  pz), Vector3.zero, new Vector3(0.24f, 3.2f, 0.24f), timberMat);
            AddPart(root.transform, "PillarBL", PrimitiveType.Cube, new Vector3(-px, 1.85f, -pz), Vector3.zero, new Vector3(0.24f, 3.2f, 0.24f), timberMat);
            AddPart(root.transform, "PillarBR", PrimitiveType.Cube, new Vector3( px, 1.85f, -pz), Vector3.zero, new Vector3(0.24f, 3.2f, 0.24f), timberMat);
            AddPart(root.transform, "MidBeamFront", PrimitiveType.Cube, new Vector3(0f, 2.18f,  pz), Vector3.zero, new Vector3(4.82f, 0.16f, 0.18f), timberMat);
            AddPart(root.transform, "MidBeamBack", PrimitiveType.Cube, new Vector3(0f, 2.18f, -pz), Vector3.zero, new Vector3(4.82f, 0.16f, 0.18f), timberMat);

            // Tall timber arched entrance & warm scholar windows.
            AddPart(root.transform, "EntranceDoor", PrimitiveType.Cube, new Vector3(0f, 1.15f, 2.08f), Vector3.zero, new Vector3(1.15f, 1.55f, 0.12f), timberMat);
            AddPart(root.transform, "DoorFrameL", PrimitiveType.Cube, new Vector3(-0.66f, 1.20f, 2.12f), Vector3.zero, new Vector3(0.18f, 1.65f, 0.22f), stoneMat);
            AddPart(root.transform, "DoorFrameR", PrimitiveType.Cube, new Vector3( 0.66f, 1.20f, 2.12f), Vector3.zero, new Vector3(0.18f, 1.65f, 0.22f), stoneMat);
            AddPart(root.transform, "WindowFrontL", PrimitiveType.Cube, new Vector3(-1.35f, 2.75f, 2.18f), Vector3.zero, new Vector3(0.70f, 0.72f, 0.08f), glassMat);
            AddPart(root.transform, "WindowFrontR", PrimitiveType.Cube, new Vector3( 1.35f, 2.75f, 2.18f), Vector3.zero, new Vector3(0.70f, 0.72f, 0.08f), glassMat);
            AddPart(root.transform, "WindowSideL", PrimitiveType.Cube, new Vector3(-2.38f, 2.75f, 0f), Vector3.zero, new Vector3(0.08f, 0.72f, 1.10f), glassMat);
            AddPart(root.transform, "WindowSideR", PrimitiveType.Cube, new Vector3( 2.38f, 2.75f, 0f), Vector3.zero, new Vector3(0.08f, 0.72f, 1.10f), glassMat);

            // Pitched blue-slate scholar roof + central bell/observatory cupola with gold orb finial.
            AddPart(root.transform, "RoofSlopeLeft", PrimitiveType.Cube, new Vector3(-1.26f, 3.85f, 0f), new Vector3(0f, 0f, 34f), new Vector3(3.15f, 0.18f, 4.85f), slateRoofMat);
            AddPart(root.transform, "RoofSlopeRight", PrimitiveType.Cube, new Vector3( 1.26f, 3.85f, 0f), new Vector3(0f, 0f, -34f), new Vector3(3.15f, 0.18f, 4.85f), slateRoofMat);
            AddPart(root.transform, "RoofRidge", PrimitiveType.Cube, new Vector3(0f, 4.65f, 0f), Vector3.zero, new Vector3(0.28f, 0.24f, 4.92f), timberMat);
            AddPart(root.transform, "CupolaBase", PrimitiveType.Cylinder, new Vector3(0f, 4.95f, 0f), Vector3.zero, new Vector3(1.05f, 0.42f, 1.05f), stoneMat);
            AddPart(root.transform, "CupolaCap", PrimitiveType.Sphere, new Vector3(0f, 5.42f, 0f), Vector3.zero, new Vector3(1.18f, 0.75f, 1.18f), slateRoofMat);
            AddPart(root.transform, "SpirePole", PrimitiveType.Cylinder, new Vector3(0f, 5.95f, 0f), Vector3.zero, new Vector3(0.08f, 0.35f, 0.08f), goldMat);
            AddPart(root.transform, "SpireFinial", PrimitiveType.Sphere, new Vector3(0f, 6.32f, 0f), Vector3.zero, new Vector3(0.26f, 0.26f, 0.26f), goldMat);

            // Exterior scholar reading lectern beside front stairs.
            AddPart(root.transform, "LecternStand", PrimitiveType.Cube, new Vector3(1.85f, 0.55f, 2.55f), Vector3.zero, new Vector3(0.22f, 0.90f, 0.22f), timberMat);
            AddPart(root.transform, "LecternDesk", PrimitiveType.Cube, new Vector3(1.85f, 1.02f, 2.55f), new Vector3(24f, 0f, 0f), new Vector3(0.62f, 0.08f, 0.44f), timberMat);
            AddPart(root.transform, "LecternTome", PrimitiveType.Cube, new Vector3(1.85f, 1.08f, 2.56f), new Vector3(24f, 0f, 0f), new Vector3(0.44f, 0.06f, 0.30f), plasterMat);

            // 4 Scholar standing spots around the courtyard perimeter.
            Vector3[] spotOffsets =
            {
                new Vector3( 1.85f, 0f,  3.35f),
                new Vector3(-1.85f, 0f,  3.35f),
                new Vector3( 3.25f, 0f,  0.65f),
                new Vector3(-3.25f, 0f,  0.65f)
            };
            Transform[] scholarSpots = new Transform[spotOffsets.Length];
            for (int i = 0; i < spotOffsets.Length; i++)
            {
                GameObject spot = new GameObject($"ScholarSpot_{i + 1}");
                spot.transform.SetParent(root.transform, false);
                spot.transform.localPosition = spotOffsets[i];
                scholarSpots[i] = spot.transform;
            }

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 2.4f, 0.1f);
            col.size = new Vector3(5.1f, 4.8f, 4.9f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1.5f, 0.1f);
            obs.size = new Vector3(5.2f, 3.0f, 5.0f);
            obs.carving = true;

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Research Hall";
            lm.buildingDefinitionName = "Research Hall";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;

            ResearchHallBuilding hall = root.AddComponent<ResearchHallBuilding>();
            hall.entityLevel = lvl;
            hall.maxScholars = 2;
            hall.speedBonusPerScholar = 0.50f;
            hall.speedBonusPerExtraLevel = 0.20f;
            hall.scholarSpots = scholarSpots;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, HallPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateHallDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(HallDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, HallDefPath);
        }

        def.buildingName = "Research Hall";
        def.category = BuildingCategory.Economy;
        def.description = "Center of medieval scholarship. Click to open the Technology Tree [T] and research upgrades; right-click with villagers to assign Scholars (+50% speed each).";
        def.woodCost = 12;
        def.stoneCost = 8;
        def.ironCost = 0;
        def.footprintSize = new Vector3(5.4f, 4.8f, 5.2f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = false;
        def.baseStorageCapacity = 0;
        def.maxLevel = 3;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireIntoGameManager(List<TechDefinition> techs, BuildingDefinition hallDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            Debug.LogWarning("[TechSystemSetupTool] Could not find [Systems]/GameManager in active scene.");
            return;
        }

        TechManager techMgr = gm.GetComponent<TechManager>();
        if (techMgr == null)
        {
            techMgr = gm.AddComponent<TechManager>();
        }
        techMgr.allTechs = new List<TechDefinition>(techs);

        GameObject woodpile = GameObject.Find("Woodpile");
        if (woodpile != null)
        {
            techMgr.stockpileInventory = woodpile.GetComponent<Inventory>();
        }
        EditorUtility.SetDirty(techMgr);

        TechTreeHUD techHud = gm.GetComponent<TechTreeHUD>();
        if (techHud == null)
        {
            techHud = gm.AddComponent<TechTreeHUD>();
        }
        EditorUtility.SetDirty(techHud);

        BuildBarHUD buildHud = gm.GetComponent<BuildBarHUD>();
        if (buildHud != null)
        {
            if (buildHud.buildings == null) buildHud.buildings = new List<BuildingDefinition>();
            if (!buildHud.buildings.Contains(hallDef)) buildHud.buildings.Add(hallDef);
            EditorUtility.SetDirty(buildHud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(hallDef)) saveMgr.buildingDefinitions.Add(hallDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness, float metallic = 0f)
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
        mat.SetFloat("_Metallic", metallic);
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

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath)) return;
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
