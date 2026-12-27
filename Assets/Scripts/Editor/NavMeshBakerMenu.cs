using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NavMeshBakerMenu
{
    [MenuItem("Tools/MedievalSimulator/Bake NavMesh")]
    public static void BakeAllNavMeshSurfaces()
    {
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        int bakedCount = 0;

        foreach (NavMeshSurface surface in surfaces)
        {
            surface.BuildNavMesh();
            EditorUtility.SetDirty(surface);
            EditorSceneManager.MarkSceneDirty(surface.gameObject.scene);
            bakedCount++;
        }

        Material emberMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_Ember.mat");
        if (emberMat != null)
        {
            emberMat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(emberMat);
        }

        Material ringMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_SelectionRing.mat");
        if (ringMat != null)
        {
            ringMat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(ringMat);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[MedievalSimulator] Baked NavMesh on {bakedCount} NavMeshSurface(s).");
    }

    [MenuItem("Tools/MedievalSimulator/Wire RTS Scene References")]
    public static void WireRTSSceneReferences()
    {
        GameObject woodpileGo = GameObject.Find("Woodpile");
        Transform woodpileTransform = woodpileGo != null ? woodpileGo.transform : null;
        Inventory stockpileInventory = woodpileGo != null ? woodpileGo.GetComponent<Inventory>() : null;

        // Wire landmarks (Woodpile, Campfire, Well) - keep EntityLevel on landmarks/buildings.
        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsSortMode.None);
        foreach (LandmarkInfo landmark in landmarks)
        {
            EntityLevel lvl = landmark.GetComponent<EntityLevel>();
            if (lvl == null)
            {
                lvl = landmark.gameObject.AddComponent<EntityLevel>();
            }

            lvl.level = 1;
            lvl.maxLevel = 3;
            EditorUtility.SetDirty(lvl);

            Inventory lmInv = landmark.GetComponent<Inventory>();
            if (lmInv != null && landmark.gameObject.name == "Woodpile")
            {
                lmInv.maxCapacity = 20;
                EditorUtility.SetDirty(lmInv);

                StorageNode wpNode = landmark.GetComponent<StorageNode>();
                if (wpNode == null)
                {
                    wpNode = landmark.gameObject.AddComponent<StorageNode>();
                }

                wpNode.role = StorageRole.Deposit;
                wpNode.acceptedResources = new ResourceType[] { ResourceType.Wood };
                wpNode.inventory = lmInv;
                EditorUtility.SetDirty(wpNode);
            }

            SerializedObject lso = new SerializedObject(landmark);
            lso.FindProperty("displayName").stringValue = landmark.gameObject.name;
            lso.FindProperty("entityLevel").objectReferenceValue = lvl;
            lso.FindProperty("landmarkInventory").objectReferenceValue = lmInv;
            if (stockpileInventory != null)
            {
                lso.FindProperty("stockpileInventory").objectReferenceValue = stockpileInventory;
            }

            lso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(landmark);
        }

        // Wire villagers - upgrade from generic EntityLevel to per-skill VillagerSkills.
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        foreach (RTSVillager villager in villagers)
        {
            EntityLevel oldGenericLevel = villager.GetComponent<EntityLevel>();
            if (oldGenericLevel != null)
            {
                Object.DestroyImmediate(oldGenericLevel);
            }

            Inventory villagerInv = villager.GetComponent<Inventory>();
            if (villagerInv == null)
            {
                villagerInv = villager.gameObject.AddComponent<Inventory>();
            }

            villagerInv.maxCapacity = 1;
            EditorUtility.SetDirty(villagerInv);

            VillagerSkills skills = villager.GetComponent<VillagerSkills>();
            if (skills == null)
            {
                skills = villager.gameObject.AddComponent<VillagerSkills>();
            }

            skills.defaultMaxLevel = 5;
            skills.baseXpToNextLevel = 30;
            skills.xpStepPerLevel = 15;
            EditorUtility.SetDirty(skills);

            SerializedObject so = new SerializedObject(villager);
            if (woodpileTransform != null)
            {
                so.FindProperty("woodpile").objectReferenceValue = woodpileTransform;
            }

            if (stockpileInventory != null)
            {
                so.FindProperty("stockpileInventory").objectReferenceValue = stockpileInventory;
            }

            so.FindProperty("villagerInventory").objectReferenceValue = villagerInv;
            so.FindProperty("villagerSkills").objectReferenceValue = skills;

            Transform ring = villager.transform.Find("SelectionRing");
            if (ring != null)
            {
                so.FindProperty("selectionRing").objectReferenceValue = ring.gameObject;
            }

            Transform log = villager.transform.Find("CarriedLog");
            if (log != null)
            {
                so.FindProperty("carriedLog").objectReferenceValue = log.gameObject;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(villager);
        }

        RTSUnitSelector selector = Object.FindFirstObjectByType<RTSUnitSelector>();
        Camera mainCam = Camera.main;
        if (selector != null && mainCam != null)
        {
            SerializedObject so = new SerializedObject(selector);
            so.FindProperty("targetCamera").objectReferenceValue = mainCam;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(selector);
        }

        InventoryHUD hud = Object.FindFirstObjectByType<InventoryHUD>();
        if (hud != null)
        {
            SerializedObject so = new SerializedObject(hud);
            if (stockpileInventory != null)
            {
                so.FindProperty("stockpileInventory").objectReferenceValue = stockpileInventory;
            }

            if (selector != null)
            {
                so.FindProperty("unitSelector").objectReferenceValue = selector;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hud);
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            if (gm.GetComponent<LogisticsManager>() == null)
            {
                gm.AddComponent<LogisticsManager>();
            }

            SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
            if (saveMgr == null)
            {
                saveMgr = gm.AddComponent<SaveGameManager>();
            }

            SerializedObject sso = new SerializedObject(saveMgr);
            if (stockpileInventory != null)
            {
                sso.FindProperty("stockpileInventory").objectReferenceValue = stockpileInventory;
            }

            BuildBarHUD buildBar = gm.GetComponent<BuildBarHUD>();
            if (buildBar != null && buildBar.buildings != null && buildBar.buildings.Count > 0)
            {
                SerializedProperty defsProp = sso.FindProperty("buildingDefinitions");
                defsProp.ClearArray();
                for (int i = 0; i < buildBar.buildings.Count; i++)
                {
                    defsProp.InsertArrayElementAtIndex(i);
                    defsProp.GetArrayElementAtIndex(i).objectReferenceValue = buildBar.buildings[i];
                }
            }

            sso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(saveMgr);
            EditorUtility.SetDirty(gm);
        }

        // Attach stable SaveableEntity IDs to all scene trees, landmarks, and villagers.
        int saveableCount = 0;
        HarvestableTree[] allTrees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (HarvestableTree t in allTrees)
        {
            EnsureSaveable(t.gameObject);
            saveableCount++;
        }

        foreach (LandmarkInfo lm in landmarks)
        {
            EnsureSaveable(lm.gameObject);
            saveableCount++;
        }

        foreach (RTSVillager v in villagers)
        {
            EnsureSaveable(v.gameObject);
            saveableCount++;
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[MedievalSimulator] Wired SaveGameManager, {saveableCount} SaveableEntity ID(s), LogisticsManager, StorageNodes, {villagers.Length} villager(s), and {landmarks.Length} landmark(s).");
    }

    private static void EnsureSaveable(GameObject go)
    {
        SaveableEntity entity = go.GetComponent<SaveableEntity>();
        if (entity == null)
        {
            entity = go.AddComponent<SaveableEntity>();
        }

        entity.EnsureId();
        EditorUtility.SetDirty(entity);
    }

    [MenuItem("Tools/MedievalSimulator/Apply Ground Terrain Textures")]
    public static void ApplyGroundTerrainTextures()
    {
        const string materialPath = "Assets/Materials/M_GrassGround.mat";
        const string albedoPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_diff_4k.jpg";
        const string normalPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_nor_gl_4k.exr";

        // 1. Ensure normal map is imported as NormalMap with Repeat wrapping.
        TextureImporter normalImporter = AssetImporter.GetAtPath(normalPath) as TextureImporter;
        if (normalImporter != null)
        {
            bool changed = false;
            if (normalImporter.textureType != TextureImporterType.NormalMap)
            {
                normalImporter.textureType = TextureImporterType.NormalMap;
                changed = true;
            }

            if (normalImporter.wrapMode != TextureWrapMode.Repeat)
            {
                normalImporter.wrapMode = TextureWrapMode.Repeat;
                changed = true;
            }

            if (changed)
            {
                normalImporter.SaveAndReimport();
            }
        }

        TextureImporter albedoImporter = AssetImporter.GetAtPath(albedoPath) as TextureImporter;
        if (albedoImporter != null && albedoImporter.wrapMode != TextureWrapMode.Repeat)
        {
            albedoImporter.wrapMode = TextureWrapMode.Repeat;
            albedoImporter.SaveAndReimport();
        }

        // 2. Load material & textures.
        Material groundMat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        Texture2D albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);

        if (groundMat == null)
        {
            Debug.LogError($"[MedievalSimulator] Ground material not found at {materialPath}");
            return;
        }

        // 3. Switch to custom anti-tiling URP shader and configure soft matte meadow look.
        Shader antiTileShader = Shader.Find("Custom/URP/GroundAntiTile");
        if (antiTileShader != null)
        {
            groundMat.shader = antiTileShader;
        }
        else
        {
            Debug.LogWarning("[MedievalSimulator] Could not find shader 'Custom/URP/GroundAntiTile'; keeping existing shader.");
        }

        if (albedoTex != null)
        {
            groundMat.SetTexture("_BaseMap", albedoTex);
        }

        // Natural muted meadow-green tint so the ground stays fresh under warm late-afternoon light.
        Color meadowGreenTint = new Color(0.62f, 0.78f, 0.50f, 1.0f);
        groundMat.SetColor("_BaseColor", meadowGreenTint);

        if (normalTex != null)
        {
            groundMat.SetTexture("_BumpMap", normalTex);
            groundMat.SetFloat("_BumpScale", 0.3f);
            groundMat.EnableKeyword("_NORMALMAP");
        }

        // Soft, matte ground finish from RTS altitude.
        groundMat.SetFloat("_Metallic", 0.0f);
        groundMat.SetFloat("_Smoothness", 0.1f);

        // Dual-scale rotated anti-tiling + subtle world-space macro meadow variation.
        Vector2 tiling = new Vector2(10f, 10f);
        groundMat.SetTextureScale("_BaseMap", tiling);
        groundMat.SetFloat("_SecondaryScale", 0.43f);
        groundMat.SetFloat("_SecondaryRotation", 37.0f);
        groundMat.SetFloat("_BlendNoiseScale", 0.06f);
        groundMat.SetFloat("_MacroNoiseScale", 0.045f);
        groundMat.SetFloat("_MacroVariationStrength", 0.22f);
        groundMat.SetColor("_MacroTintA", new Color(0.84f, 0.96f, 0.78f, 1.0f));
        groundMat.SetColor("_MacroTintB", new Color(1.04f, 1.02f, 0.84f, 1.0f));

        EditorUtility.SetDirty(groundMat);
        AssetDatabase.SaveAssets();

        Debug.Log($"[MedievalSimulator] Updated {materialPath} with shader='{groundMat.shader.name}', tiling={tiling}, bumpScale=0.3, smoothness=0.1.");
    }

    [MenuItem("Tools/MedievalSimulator/Setup Wind & Grass")]
    public static void SetupWindAndGrass()
    {
        const string tuftMatPath = "Assets/Materials/M_GrassTuft.mat";

        Shader grassShader = Shader.Find("Custom/URP/GrassWindURP");
        if (grassShader == null)
        {
            Debug.LogError("[MedievalSimulator] Shader 'Custom/URP/GrassWindURP' not found.");
            return;
        }

        Material tuftMat = AssetDatabase.LoadAssetAtPath<Material>(tuftMatPath);
        if (tuftMat == null)
        {
            tuftMat = new Material(grassShader);
            AssetDatabase.CreateAsset(tuftMat, tuftMatPath);
        }
        else
        {
            tuftMat.shader = grassShader;
        }

        tuftMat.enableInstancing = true;
        tuftMat.SetColor("_RootColor", new Color(0.17f, 0.28f, 0.13f, 1f));
        tuftMat.SetColor("_TipColor", new Color(0.45f, 0.58f, 0.25f, 1f));
        tuftMat.SetFloat("_BendAmplitude", 0.42f);
        tuftMat.SetFloat("_WaveScale", 0.32f);
        tuftMat.SetFloat("_GustWaveScale", 0.11f);
        tuftMat.SetFloat("_ColorVariation", 0.16f);
        EditorUtility.SetDirty(tuftMat);
        AssetDatabase.SaveAssets();

        // Attach WindManager to GameManager.
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            gm = new GameObject("GameManager");
        }

        WindManager wind = gm.GetComponent<WindManager>();
        if (wind == null)
        {
            wind = gm.AddComponent<WindManager>();
        }

        wind.windDirection = new Vector2(1f, 0.35f);
        wind.windStrength = 0.4f;
        wind.windSpeed = 1.5f;
        wind.gustStrength = 0.35f;
        wind.gustFrequency = 0.45f;
        EditorUtility.SetDirty(wind);

        // Create/wire GrassField with GrassSpawner.
        GameObject grassField = GameObject.Find("GrassField");
        if (grassField == null)
        {
            grassField = new GameObject("GrassField");
            grassField.transform.position = Vector3.zero;
        }

        GrassSpawner spawner = grassField.GetComponent<GrassSpawner>();
        if (spawner == null)
        {
            spawner = grassField.AddComponent<GrassSpawner>();
        }

        SerializedObject sso = new SerializedObject(spawner);
        sso.FindProperty("grassMaterial").objectReferenceValue = tuftMat;
        sso.ApplyModifiedPropertiesWithoutUndo();
        spawner.RebuildGrass();
        EditorUtility.SetDirty(spawner);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[MedievalSimulator] Configured WindManager on GameManager, M_GrassTuft.mat (GPU Instanced), and GrassSpawner on GrassField.");
    }

    [MenuItem("Tools/MedievalSimulator/Setup Stone, Iron & Starter Resources")]
    public static void SetupStoneIronAndStarterResources()
    {
        // 1. Create distinct placeholder URP Lit materials for Stone & Iron nodes.
        Material stoneNodeMat = LoadOrCreateUrpLitMat("Assets/Materials/M_StoneNode.mat", new Color(0.49f, 0.50f, 0.52f), 0.0f, 0.12f);
        Material ironOreMat = LoadOrCreateUrpLitMat("Assets/Materials/M_IronOre.mat", new Color(0.24f, 0.22f, 0.22f), 0.45f, 0.35f);
        Material ironVeinMat = LoadOrCreateUrpLitMat("Assets/Materials/M_IronVein.mat", new Color(0.58f, 0.34f, 0.18f), 0.65f, 0.45f);
        Material foodCrateMat = LoadOrCreateUrpLitMat("Assets/Materials/M_FoodCrate.mat", new Color(0.76f, 0.62f, 0.30f), 0.0f, 0.12f);

        // 2. Ensure existing Tree_1–Tree_7 have Wood / Woodcutting / remainingYield = 3.
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (HarvestableTree t in trees)
        {
            t.resourceType = ResourceType.Wood;
            t.requiredSkill = SkillType.Woodcutting;
            if (t.remainingYield <= 0)
            {
                t.remainingYield = 3;
            }

            EnsureSaveable(t.gameObject);
            EditorUtility.SetDirty(t);
        }

        // 3. Create StoneNodes group (4 clustered rocky nodes).
        GameObject stoneParent = GameObject.Find("StoneNodes");
        if (stoneParent != null)
        {
            Object.DestroyImmediate(stoneParent);
        }

        stoneParent = new GameObject("StoneNodes");
        Vector3[] stonePositions =
        {
            new Vector3(-16f, 0f, -10f),
            new Vector3( 15f, 0f, -13f),
            new Vector3(-13f, 0f,  17f),
            new Vector3( 16f, 0f,  12f)
        };

        for (int i = 0; i < stonePositions.Length; i++)
        {
            CreateStoneNode(stoneParent.transform, $"StoneNode_{i + 1}", stonePositions[i], stoneNodeMat);
        }

        // 4. Create IronNodes group (3 darker angular ore clusters with rust-amber veins).
        GameObject ironParent = GameObject.Find("IronNodes");
        if (ironParent != null)
        {
            Object.DestroyImmediate(ironParent);
        }

        ironParent = new GameObject("IronNodes");
        Vector3[] ironPositions =
        {
            new Vector3( 19f, 0f,   1f),
            new Vector3(-19f, 0f,   4f),
            new Vector3(  3f, 0f, -17f)
        };

        for (int i = 0; i < ironPositions.Length; i++)
        {
            CreateIronNode(ironParent.transform, $"IronNode_{i + 1}", ironPositions[i], ironOreMat, ironVeinMat);
        }

        // 5. Update Woodpile stockpile capacity (120 / 250 / 500) & acceptedResources (Wood, Stone, Iron, Food).
        GameObject wp = GameObject.Find("Woodpile");
        Inventory stockpile = wp != null ? wp.GetComponent<Inventory>() : null;
        if (wp != null && stockpile != null)
        {
            stockpile.maxCapacity = 120;
            EditorUtility.SetDirty(stockpile);

            LandmarkInfo wpInfo = wp.GetComponent<LandmarkInfo>();
            if (wpInfo != null)
            {
                wpInfo.storageCapacityPerLevel = new int[] { 120, 250, 500 };
                EditorUtility.SetDirty(wpInfo);
            }

            StorageNode wpNode = wp.GetComponent<StorageNode>();
            if (wpNode != null)
            {
                wpNode.role = StorageRole.Deposit;
                wpNode.acceptedResources = new ResourceType[]
                {
                    ResourceType.Wood,
                    ResourceType.Stone,
                    ResourceType.Iron,
                    ResourceType.Food
                };
                EditorUtility.SetDirty(wpNode);
            }
        }

        // 6. Attach StarterResources (20 each) onto GameManager.
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            StarterResources starter = gm.GetComponent<StarterResources>();
            if (starter == null)
            {
                starter = gm.AddComponent<StarterResources>();
            }

            starter.stockpileInventory = stockpile;
            starter.startingWood = 20;
            starter.startingStone = 20;
            starter.startingIron = 20;
            starter.startingFood = 20;
            EditorUtility.SetDirty(starter);
        }

        // 7. Add CarriedOre child visual onto each villager and wire carried materials.
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        foreach (RTSVillager v in villagers)
        {
            Transform oreChild = v.transform.Find("CarriedOre");
            GameObject oreGo;
            if (oreChild == null)
            {
                oreGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                oreGo.name = "CarriedOre";
                oreGo.transform.SetParent(v.transform, false);
                oreGo.transform.localPosition = new Vector3(0f, 0.5f, 0.62f);
                oreGo.transform.localEulerAngles = new Vector3(12f, 28f, 8f);
                oreGo.transform.localScale = new Vector3(0.36f, 0.36f, 0.36f);

                Collider col = oreGo.GetComponent<Collider>();
                if (col != null)
                {
                    Object.DestroyImmediate(col);
                }
            }
            else
            {
                oreGo = oreChild.gameObject;
            }

            Renderer r = oreGo.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = stoneNodeMat;
            }

            oreGo.SetActive(false);

            SerializedObject vso = new SerializedObject(v);
            vso.FindProperty("carriedOre").objectReferenceValue = oreGo;
            vso.FindProperty("stoneCarriedMaterial").objectReferenceValue = stoneNodeMat;
            vso.FindProperty("ironCarriedMaterial").objectReferenceValue = ironOreMat;
            vso.FindProperty("foodCarriedMaterial").objectReferenceValue = foodCrateMat;
            vso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(v);
        }

        // 8. Refresh GrassSpawner so grass clears around the new Stone & Iron nodes.
        GrassSpawner grass = Object.FindFirstObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[MedievalSimulator] Spawned 4 StoneNodes, 3 IronNodes, StarterResources (20 each), and villager CarriedOre visuals.");
    }

    private static void CreateStoneNode(Transform parent, string name, Vector3 pos, Material stoneMat)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = pos;

        AddClusterPart(root, "BoulderMain", PrimitiveType.Sphere, new Vector3(0f, 0.55f, 0f), new Vector3(5f, 20f, 0f), new Vector3(1.85f, 1.25f, 1.65f), stoneMat);
        AddClusterPart(root, "BoulderSideA", PrimitiveType.Cube, new Vector3(0.75f, 0.38f, 0.45f), new Vector3(12f, 38f, 15f), new Vector3(0.95f, 0.85f, 0.90f), stoneMat);
        AddClusterPart(root, "BoulderSideB", PrimitiveType.Sphere, new Vector3(-0.75f, 0.36f, -0.35f), Vector3.zero, new Vector3(1.1f, 0.78f, 1.0f), stoneMat);
        AddClusterPart(root, "BoulderTop", PrimitiveType.Cube, new Vector3(-0.15f, 0.92f, 0.2f), new Vector3(18f, -22f, 10f), new Vector3(0.75f, 0.55f, 0.72f), stoneMat);

        SphereCollider col = root.AddComponent<SphereCollider>();
        col.center = new Vector3(0f, 0.65f, 0f);
        col.radius = 1.55f;

        UnityEngine.AI.NavMeshObstacle obs = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obs.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
        obs.center = new Vector3(0f, 0.75f, 0f);
        obs.radius = 1.45f;
        obs.height = 1.6f;
        obs.carving = true;

        HarvestableNode node = root.AddComponent<HarvestableNode>();
        node.resourceType = ResourceType.Stone;
        node.requiredSkill = SkillType.Mining;
        node.remainingYield = 5;

        EnsureSaveable(root);
    }

    private static void CreateIronNode(Transform parent, string name, Vector3 pos, Material ironMat, Material veinMat)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = pos;

        // Darker angular rock cluster with rust-amber metallic ore veins.
        AddClusterPart(root, "OreRockMain", PrimitiveType.Cube, new Vector3(0f, 0.65f, 0f), new Vector3(14f, 32f, -10f), new Vector3(1.55f, 1.45f, 1.4f), ironMat);
        AddClusterPart(root, "OreRockSideA", PrimitiveType.Cube, new Vector3(0.72f, 0.42f, -0.35f), new Vector3(-18f, 65f, 22f), new Vector3(1.05f, 0.95f, 0.95f), ironMat);
        AddClusterPart(root, "OreRockSideB", PrimitiveType.Cube, new Vector3(-0.68f, 0.45f, 0.42f), new Vector3(24f, -40f, 14f), new Vector3(1.0f, 1.05f, 0.88f), ironMat);

        AddClusterPart(root, "IronVeinA", PrimitiveType.Cube, new Vector3(0.35f, 0.95f, 0.42f), new Vector3(20f, 15f, 35f), new Vector3(0.42f, 0.42f, 0.42f), veinMat);
        AddClusterPart(root, "IronVeinB", PrimitiveType.Cube, new Vector3(-0.45f, 0.78f, -0.38f), new Vector3(-12f, 52f, 25f), new Vector3(0.38f, 0.45f, 0.36f), veinMat);
        AddClusterPart(root, "IronVeinC", PrimitiveType.Cube, new Vector3(0.62f, 0.62f, -0.15f), new Vector3(30f, -20f, 12f), new Vector3(0.32f, 0.34f, 0.32f), veinMat);

        SphereCollider col = root.AddComponent<SphereCollider>();
        col.center = new Vector3(0f, 0.7f, 0f);
        col.radius = 1.5f;

        UnityEngine.AI.NavMeshObstacle obs = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obs.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
        obs.center = new Vector3(0f, 0.75f, 0f);
        obs.radius = 1.4f;
        obs.height = 1.6f;
        obs.carving = true;

        HarvestableNode node = root.AddComponent<HarvestableNode>();
        node.resourceType = ResourceType.Iron;
        node.requiredSkill = SkillType.Mining;
        node.remainingYield = 4;

        EnsureSaveable(root);
    }

    private static void AddClusterPart(GameObject parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;
        part.transform.SetParent(parent.transform, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;

        Collider col = part.GetComponent<Collider>();
        if (col != null)
        {
            Object.DestroyImmediate(col);
        }

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null)
        {
            r.sharedMaterial = mat;
        }
    }

    private static Material LoadOrCreateUrpLitMat(string path, Color color, float metallic, float smoothness)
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
        EditorUtility.SetDirty(mat);
        return mat;
    }

    [MenuItem("Tools/MedievalSimulator/Apply Ground Blend Material")]
    public static void ApplyGroundBlendMaterial()
    {
        const string materialPath = "Assets/Materials/M_GrassGround.mat";
        const string grassAlbedoPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_diff_4k.jpg";
        const string grassNormalPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_nor_gl_4k.exr";
        const string rockAlbedoPath = "Assets/Textures/Forest/forrest_ground_01_diff_4k.jpg";
        const string rockNormalPath = "Assets/Textures/Forest/forrest_ground_01_nor_gl_4k.exr";

        EnsureTextureImport(grassNormalPath, true);
        EnsureTextureImport(rockNormalPath, true);
        EnsureTextureImport(grassAlbedoPath, false);
        EnsureTextureImport(rockAlbedoPath, false);

        Shader blendShader = Shader.Find("Custom/URP/GroundBlendURP");
        if (blendShader == null)
        {
            Debug.LogError("[MedievalSimulator] Shader 'Custom/URP/GroundBlendURP' not found.");
            return;
        }

        Material groundMat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (groundMat == null)
        {
            Debug.LogError($"[MedievalSimulator] Material not found at {materialPath}");
            return;
        }

        Texture2D grassAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>(grassAlbedoPath);
        Texture2D grassNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(grassNormalPath);
        Texture2D rockAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>(rockAlbedoPath);
        Texture2D rockNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(rockNormalPath);

        groundMat.shader = blendShader;

        if (grassAlbedo != null) groundMat.SetTexture("_GrassMap", grassAlbedo);
        if (grassNormal != null) groundMat.SetTexture("_GrassNormal", grassNormal);
        groundMat.SetVector("_GrassTiling", new Vector4(10f, 10f, 0f, 0f));
        groundMat.SetFloat("_GrassNormalScale", 0.3f);
        groundMat.SetColor("_GrassTint", new Color(0.66f, 0.80f, 0.52f, 1f));

        if (rockAlbedo != null) groundMat.SetTexture("_RockMap", rockAlbedo);
        if (rockNormal != null) groundMat.SetTexture("_RockNormal", rockNormal);
        groundMat.SetVector("_RockTiling", new Vector4(12f, 12f, 0f, 0f));
        groundMat.SetFloat("_RockNormalScale", 0.4f);
        groundMat.SetColor("_RockTint", new Color(0.90f, 0.88f, 0.82f, 1f));

        groundMat.SetFloat("_BlendThreshold", 0.78f);
        groundMat.SetFloat("_BlendSoftness", 0.15f);
        groundMat.SetFloat("_NoiseScale", 0.06f);
        groundMat.SetFloat("_Smoothness", 0.1f);
        groundMat.SetFloat("_Metallic", 0.0f);

        EditorUtility.SetDirty(groundMat);
        AssetDatabase.SaveAssets();

        Debug.Log($"[MedievalSimulator] Wired {materialPath} to GroundBlendURP (Grass='{grassAlbedo?.name}', Forest='{rockAlbedo?.name}', Threshold=0.78, Softness=0.15).");
    }

    private static void EnsureTextureImport(string assetPath, bool isNormalMap)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            return;
        }

        bool dirty = false;
        if (isNormalMap && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            dirty = true;
        }

        if (importer.wrapMode != TextureWrapMode.Repeat)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            dirty = true;
        }

        if (dirty)
        {
            importer.SaveAndReimport();
        }
    }

    [MenuItem("Tools/MedievalSimulator/Organize Scene Hierarchy")]
    public static void OrganizeSceneHierarchy()
    {
        // Create or locate clean root parent groups at identity transform.
        Transform systemsGroup = FindOrCreateGroup("[Systems]", null);
        Transform lightingCameraGroup = FindOrCreateGroup("[Lighting & Camera]", null);
        Transform environmentGroup = FindOrCreateGroup("[Environment]", null);
        Transform buildingsGroup = FindOrCreateGroup("[Buildings]", null);
        Transform unitsGroup = FindOrCreateGroup("[Units]", null);

        // Enforce deterministic top-level order in Hierarchy.
        systemsGroup.SetSiblingIndex(0);
        lightingCameraGroup.SetSiblingIndex(1);
        environmentGroup.SetSiblingIndex(2);
        buildingsGroup.SetSiblingIndex(3);
        unitsGroup.SetSiblingIndex(4);

        // [Systems] -> GameManager
        MoveIfFound("GameManager", systemsGroup);

        // [Lighting & Camera] -> Directional Light, Global Volume, CameraRig
        MoveIfFound("Directional Light", lightingCameraGroup);
        MoveIfFound("Global Volume", lightingCameraGroup);
        MoveIfFound("CameraRig", lightingCameraGroup);

        // [Environment] -> Ground, GrassField, ResourceNodes (Trees, StoneNodes, IronNodes)
        MoveIfFound("Ground", environmentGroup);
        MoveIfFound("GrassField", environmentGroup);
        Transform resourceNodesGroup = FindOrCreateGroup("ResourceNodes", environmentGroup);
        MoveIfFound("Trees", resourceNodesGroup);
        MoveIfFound("StoneNodes", resourceNodesGroup);
        MoveIfFound("IronNodes", resourceNodesGroup);

        // [Buildings] -> Landmarks, PlacedBuildings
        MoveIfFound("Landmarks", buildingsGroup);
        Transform placedBuildingsGroup = FindOrCreateGroup("PlacedBuildings", buildingsGroup);

        // [Units] -> Villagers
        MoveIfFound("Villagers", unitsGroup);
        GameObject villagersGo = GameObject.Find("Villagers");

        // Wire PlacedBuildings into BuildingPlacer & SaveGameManager, and Villagers into ImmigrationManager.
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            BuildingPlacer placer = gm.GetComponent<BuildingPlacer>();
            if (placer != null)
            {
                SerializedObject pso = new SerializedObject(placer);
                pso.FindProperty("buildingsParent").objectReferenceValue = placedBuildingsGroup;
                pso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(placer);
            }

            SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
            if (saveMgr != null)
            {
                SerializedObject sso = new SerializedObject(saveMgr);
                sso.FindProperty("placedBuildingsParent").objectReferenceValue = placedBuildingsGroup;
                sso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(saveMgr);
            }

            ImmigrationManager imm = gm.GetComponent<ImmigrationManager>();
            if (imm != null && villagersGo != null)
            {
                SerializedObject iso = new SerializedObject(imm);
                iso.FindProperty("villagersParent").objectReferenceValue = villagersGo.transform;
                iso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(imm);
            }
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[MedievalSimulator] Organized SampleScene Hierarchy into [Systems], [Lighting & Camera], [Environment], [Buildings], and [Units] and wired PlacedBuildings & Villagers references.");
    }

    private static Transform FindOrCreateGroup(string name, Transform parent)
    {
        GameObject existing = null;
        if (parent != null)
        {
            Transform child = parent.Find(name);
            if (child != null)
            {
                existing = child.gameObject;
            }
        }

        if (existing == null)
        {
            existing = GameObject.Find(name);
        }

        if (existing == null)
        {
            existing = new GameObject(name);
        }

        existing.transform.SetParent(parent, false);
        existing.transform.localPosition = Vector3.zero;
        existing.transform.localRotation = Quaternion.identity;
        existing.transform.localScale = Vector3.one;
        return existing.transform;
    }

    private static void MoveIfFound(string objectName, Transform newParent)
    {
        GameObject go = GameObject.Find(objectName);
        if (go != null && go.transform.parent != newParent)
        {
            go.transform.SetParent(newParent, true);
            EditorUtility.SetDirty(go);
        }
    }

    [MenuItem("Tools/MedievalSimulator/Apply Tool Wood Textures")]
    public static void ApplyToolWoodTextures()
    {
        const string materialPath = "Assets/Materials/M_ToolWood.mat";
        const string albedoPath = "Assets/Textures/Wood/textures/oak_wood_planks_diff_4k.jpg";
        const string normalPath = "Assets/Textures/Wood/textures/oak_wood_planks_nor_gl_4k.exr";

        EnsureTextureImport(normalPath, true);
        EnsureTextureImport(albedoPath, false);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (mat == null)
        {
            Debug.LogError($"[MedievalSimulator] Material not found at {materialPath}");
            return;
        }

        Texture2D albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);

        if (albedoTex != null)
        {
            mat.SetTexture("_BaseMap", albedoTex);
            mat.SetTexture("_MainTex", albedoTex);
        }

        Color neutralWoodTint = new Color(0.92f, 0.88f, 0.82f, 1.0f);
        mat.SetColor("_BaseColor", neutralWoodTint);
        mat.SetColor("_Color", neutralWoodTint);

        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", 0.5f);
            mat.EnableKeyword("_NORMALMAP");
        }

        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Smoothness", 0.22f);

        Vector2 tiling = new Vector2(1f, 2f);
        mat.SetTextureScale("_BaseMap", tiling);
        mat.SetTextureScale("_MainTex", tiling);

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();

        Debug.Log($"[MedievalSimulator] Updated {materialPath} with albedo='{albedoTex?.name}', normal='{normalTex?.name}', bumpScale=0.5, smoothness=0.22, tiling={tiling}.");
    }

    [MenuItem("Tools/MedievalSimulator/Apply Tree Bark Textures & Slow Day Cycle")]
    public static void ApplyTreeBarkAndSlowDayCycle()
    {
        // 1. Create/update 3 URP Lit bark materials from Assets/Textures/Wood/textures/ (excluding planks).
        Material[] barkMaterials =
        {
            CreateOrUpdateBarkMaterial(
                "Assets/Materials/M_BarkWillow1.mat",
                "Assets/Textures/Wood/textures/bark_willow_diff_4k.jpg",
                "Assets/Textures/Wood/textures/bark_willow_nor_gl_4k.exr"),
            CreateOrUpdateBarkMaterial(
                "Assets/Materials/M_BarkWillow2.mat",
                "Assets/Textures/Wood/textures/bark_willow_02_diff_4k.jpg",
                "Assets/Textures/Wood/textures/bark_willow_02_nor_gl_4k.exr"),
            CreateOrUpdateBarkMaterial(
                "Assets/Materials/M_BarkJolchamOak.mat",
                "Assets/Textures/Wood/textures/jolcham_oak_bark_01_diff_4k.jpg",
                "Assets/Textures/Wood/textures/jolcham_oak_bark_01_nor_gl_4k.exr")
        };

        // 2. Randomly assign the 3 bark materials across Tree_1..Tree_7 trunks (shuffled so all 3 appear).
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        System.Random rng = new System.Random();
        int updatedTrunks = 0;

        for (int i = 0; i < trees.Length; i++)
        {
            HarvestableTree tree = trees[i];
            if (tree == null) continue;

            // Guarantee all 3 barks are represented first, then pick randomly for the rest.
            Material chosenBark = i < barkMaterials.Length
                ? barkMaterials[i]
                : barkMaterials[rng.Next(barkMaterials.Length)];

            Transform trunk = null;
            for (int c = 0; c < tree.transform.childCount; c++)
            {
                Transform child = tree.transform.GetChild(c);
                if (child.name.StartsWith("Trunk", System.StringComparison.OrdinalIgnoreCase))
                {
                    trunk = child;
                    break;
                }
            }

            if (trunk != null && chosenBark != null)
            {
                Renderer r = trunk.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = chosenBark;
                    EditorUtility.SetDirty(r);
                    updatedTrunks++;
                }
            }
        }

        // 3. Slow day/night cycle speed by 10x (24s -> 240s per day).
        TimeManager tm = Object.FindFirstObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.secondsPerDay = 240f;
            EditorUtility.SetDirty(tm);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[MedievalSimulator] Applied 3 bark textures across {updatedTrunks} tree trunk(s) and set TimeManager.secondsPerDay = 240f (10x slower).");
    }

    private static Material CreateOrUpdateBarkMaterial(string matPath, string albedoPath, string normalPath)
    {
        EnsureTextureImport(normalPath, true);
        EnsureTextureImport(albedoPath, false);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }

        Texture2D albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);

        if (albedoTex != null)
        {
            mat.SetTexture("_BaseMap", albedoTex);
            mat.SetTexture("_MainTex", albedoTex);
        }

        Color neutralTint = new Color(0.92f, 0.90f, 0.88f, 1.0f);
        mat.SetColor("_BaseColor", neutralTint);
        mat.SetColor("_Color", neutralTint);

        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", 0.7f);
            mat.EnableKeyword("_NORMALMAP");
        }

        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Smoothness", 0.12f);

        Vector2 tiling = new Vector2(1f, 2f);
        mat.SetTextureScale("_BaseMap", tiling);
        mat.SetTextureScale("_MainTex", tiling);

        EditorUtility.SetDirty(mat);
        return mat;
    }
}
