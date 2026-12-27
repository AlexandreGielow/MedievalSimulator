using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sets up the Blacksmith & Weapon-Gated Military Training system:
/// 1. Creates Tool_Spear.prefab and wires it onto Villager.prefab & scene villagers.
/// 2. Updates Barracks, ArcheryRange, and Stable prefabs to require matching crafted weapons
///    (Sword / Bow / Spear) and sets Stable's trainingTool to ToolType.Spear.
/// 3. Builds the Blacksmith prefab (forge hearth, glowing coals, chimney, anvil, weapon rack,
///    ProducerBuffer StorageNode accepting Sword/Bow/Spear, BlacksmithProduction, SaveableEntity)
///    and Blacksmith.asset BuildingDefinition (Economy tab, 10W 6S).
/// 4. Registers Blacksmith in BuildBarHUD & SaveGameManager and regenerates 3D menu icons.
/// </summary>
public static class BlacksmithSetupTool
{
    private const string SpearPrefabPath = "Assets/Prefabs/Tools/Tool_Spear.prefab";
    private const string BlacksmithPrefabPath = "Assets/Prefabs/Buildings/Blacksmith.prefab";
    private const string BlacksmithDefPath = "Assets/Data/Buildings/Blacksmith.asset";
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";

    [MenuItem("Tools/MedievalSimulator/Setup Blacksmith & Weapon-Gated Training")]
    public static void SetupBlacksmithSystem()
    {
        EnsureFolder("Assets/Prefabs/Tools");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");
        EnsureFolder("Assets/Materials/Buildings");

        Material stoneMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_BlacksmithStone.mat", new Color(0.42f, 0.40f, 0.38f), 0.12f, 0.0f);
        Material timberMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Buildings/M_DarkTimber.mat");
        if (timberMat == null)
        {
            timberMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_BlacksmithTimber.mat", new Color(0.30f, 0.19f, 0.11f), 0.10f, 0.0f);
        }
        Material roofMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_BlacksmithRoof.mat", new Color(0.24f, 0.18f, 0.15f), 0.12f, 0.0f);
        Material ironMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_BlacksmithIron.mat", new Color(0.22f, 0.23f, 0.26f), 0.55f, 0.80f);
        Material emberMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_ForgeEmbers.mat", new Color(1.0f, 0.42f, 0.08f), 0.30f, 0.0f, emissive: true);
        Material woodShaftMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_ToolWood.mat");
        if (woodShaftMat == null)
        {
            woodShaftMat = LoadOrCreateUrpMat("Assets/Materials/M_ToolWood.mat", new Color(0.45f, 0.28f, 0.14f), 0.12f, 0.0f);
        }
        Material spearTipMat = LoadOrCreateUrpMat("Assets/Materials/Tools/M_SpearHead.mat", new Color(0.72f, 0.75f, 0.80f), 0.68f, 0.85f);

        // 1. Create Tool_Spear.prefab & wire onto Villager.prefab + scene villagers.
        GameObject spearPrefab = BuildSpearToolPrefab(woodShaftMat, spearTipMat);
        int villagersWired = WireSpearOntoVillagers(spearPrefab);

        // 2. Configure MilitaryTrainingBuilding prefabs for weapon-gated training.
        ConfigureTrainingPrefab("Assets/Prefabs/Buildings/Barracks.prefab", SkillType.Combat, ToolType.Sword);
        ConfigureTrainingPrefab("Assets/Prefabs/Buildings/ArcheryRange.prefab", SkillType.Archery, ToolType.Bow);
        ConfigureTrainingPrefab("Assets/Prefabs/Buildings/Stable.prefab", SkillType.Riding, ToolType.Spear);

        // 3. Build Blacksmith prefab & BuildingDefinition.
        GameObject smithyPrefab = BuildBlacksmithPrefab(stoneMat, timberMat, roofMat, ironMat, emberMat, spearTipMat);
        BuildingDefinition smithyDef = CreateOrUpdateBlacksmithDefinition(smithyPrefab);

        // 4. Register Blacksmith in BuildBarHUD & SaveGameManager.
        WireBlacksmithIntoGameManager(smithyDef);

        // 5. Regenerate 3D Build Menu icons so Blacksmith has a crisp thumbnail.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[BlacksmithSetupTool] Created Tool_Spear.prefab (wired {villagersWired} scene villager(s) + Villager.prefab), weapon-gated Barracks/ArcheryRange/Stable, and created Blacksmith prefab + BuildingDefinition (10W 6S).");
    }

    private static GameObject BuildSpearToolPrefab(Material shaftMat, Material tipMat)
    {
        GameObject root = new GameObject("Tool_Spear");
        try
        {
            // Long ashwood shaft.
            AddPart(root.transform, "Shaft", PrimitiveType.Cylinder,
                new Vector3(0f, 0.35f, 0f), Vector3.zero, new Vector3(0.055f, 0.92f, 0.055f), shaftMat);
            // Iron collar ring.
            AddPart(root.transform, "Collar", PrimitiveType.Cylinder,
                new Vector3(0f, 1.24f, 0f), Vector3.zero, new Vector3(0.085f, 0.06f, 0.085f), tipMat);
            // Broad leaf-shaped steel spearhead.
            AddPart(root.transform, "Blade", PrimitiveType.Cube,
                new Vector3(0f, 1.44f, 0f), new Vector3(0f, 45f, 0f), new Vector3(0.11f, 0.34f, 0.035f), tipMat);

            return PrefabUtility.SaveAsPrefabAsset(root, SpearPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static int WireSpearOntoVillagers(GameObject spearPrefab)
    {
        int count = 0;
        VillagerToolController[] controllers = UnityEngine.Object.FindObjectsByType<VillagerToolController>(FindObjectsInactive.Include);
        for (int i = 0; i < controllers.Length; i++)
        {
            if (controllers[i] == null) continue;
            controllers[i].spearPrefab = spearPrefab;
            EditorUtility.SetDirty(controllers[i]);
            count++;
        }

        GameObject villagerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath);
        if (villagerPrefab != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(VillagerPrefabPath))
            {
                VillagerToolController ctrl = scope.prefabContentsRoot.GetComponent<VillagerToolController>();
                if (ctrl != null)
                {
                    ctrl.spearPrefab = spearPrefab;
                }
            }
        }

        return count;
    }

    private static void ConfigureTrainingPrefab(string prefabPath, SkillType skill, ToolType tool)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (asset == null) return;

        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
        {
            MilitaryTrainingBuilding mtb = scope.prefabContentsRoot.GetComponent<MilitaryTrainingBuilding>();
            if (mtb != null)
            {
                mtb.trainedSkill = skill;
                mtb.trainingTool = tool;
                mtb.requiresWeaponToCommit = true;
            }
        }
    }

    private static GameObject BuildBlacksmithPrefab(
        Material stoneMat,
        Material timberMat,
        Material roofMat,
        Material ironMat,
        Material emberMat,
        Material steelMat)
    {
        GameObject root = new GameObject("Blacksmith");
        try
        {
            // Heavy stone forge pad.
            AddPart(root.transform, "StonePad", PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), Vector3.zero, new Vector3(4.6f, 0.32f, 4.3f), stoneMat);

            // Back stone wall & tall smoking forge chimney.
            AddPart(root.transform, "BackStoneWall", PrimitiveType.Cube, new Vector3(0f, 1.35f, -1.72f), Vector3.zero, new Vector3(4.2f, 2.2f, 0.45f), stoneMat);
            AddPart(root.transform, "SideStoneWall", PrimitiveType.Cube, new Vector3(-1.92f, 1.35f, -0.35f), Vector3.zero, new Vector3(0.42f, 2.2f, 2.9f), stoneMat);
            AddPart(root.transform, "ChimneyStack", PrimitiveType.Cube, new Vector3(-1.25f, 2.95f, -1.55f), Vector3.zero, new Vector3(1.15f, 4.3f, 1.05f), stoneMat);
            AddPart(root.transform, "ChimneyCap", PrimitiveType.Cube, new Vector3(-1.25f, 5.18f, -1.55f), Vector3.zero, new Vector3(1.32f, 0.22f, 1.22f), ironMat);

            // Open-front timber canopy posts & sloped timber roof.
            AddPart(root.transform, "PostFR", PrimitiveType.Cube, new Vector3( 1.95f, 1.42f,  1.85f), Vector3.zero, new Vector3(0.24f, 2.55f, 0.24f), timberMat);
            AddPart(root.transform, "PostFL", PrimitiveType.Cube, new Vector3(-1.95f, 1.42f,  1.85f), Vector3.zero, new Vector3(0.24f, 2.55f, 0.24f), timberMat);
            AddPart(root.transform, "PostBR", PrimitiveType.Cube, new Vector3( 1.95f, 1.42f, -1.70f), Vector3.zero, new Vector3(0.24f, 2.55f, 0.24f), timberMat);
            AddPart(root.transform, "RoofDeck", PrimitiveType.Cube, new Vector3(0.05f, 2.88f, 0.08f), new Vector3(14f, 0f, 0f), new Vector3(4.75f, 0.20f, 4.55f), roofMat);

            // Glowing forge hearth & warm coals.
            AddPart(root.transform, "ForgeHearth", PrimitiveType.Cube, new Vector3(-1.15f, 0.72f, -0.95f), Vector3.zero, new Vector3(1.35f, 0.85f, 1.15f), stoneMat);
            AddPart(root.transform, "GlowingCoals", PrimitiveType.Cube, new Vector3(-1.15f, 1.18f, -0.82f), Vector3.zero, new Vector3(0.88f, 0.16f, 0.72f), emberMat);

            GameObject lightGo = new GameObject("ForgeLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(-1.15f, 1.65f, -0.55f);
            Light forgeLight = lightGo.AddComponent<Light>();
            forgeLight.type = LightType.Point;
            forgeLight.color = new Color(1.0f, 0.56f, 0.20f);
            forgeLight.range = 6.5f;
            forgeLight.intensity = 2.4f;
            forgeLight.shadows = LightShadows.None;

            // Iron anvil on an oak block in the open workspace.
            AddPart(root.transform, "AnvilStump", PrimitiveType.Cylinder, new Vector3(0.35f, 0.55f, 0.35f), Vector3.zero, new Vector3(0.62f, 0.32f, 0.62f), timberMat);
            AddPart(root.transform, "AnvilBase", PrimitiveType.Cube, new Vector3(0.35f, 0.96f, 0.35f), Vector3.zero, new Vector3(0.45f, 0.24f, 0.32f), ironMat);
            AddPart(root.transform, "AnvilTop", PrimitiveType.Cube, new Vector3(0.35f, 1.14f, 0.35f), Vector3.zero, new Vector3(0.76f, 0.16f, 0.36f), ironMat);

            // Water quench barrel & finished weapon rack.
            AddPart(root.transform, "QuenchBarrel", PrimitiveType.Cylinder, new Vector3(-0.75f, 0.64f, 0.95f), Vector3.zero, new Vector3(0.60f, 0.44f, 0.60f), timberMat);
            AddPart(root.transform, "WeaponRackL", PrimitiveType.Cube, new Vector3(1.45f, 0.90f, -0.65f), Vector3.zero, new Vector3(0.12f, 1.35f, 0.12f), timberMat);
            AddPart(root.transform, "WeaponRackR", PrimitiveType.Cube, new Vector3(1.45f, 0.90f,  0.45f), Vector3.zero, new Vector3(0.12f, 1.35f, 0.12f), timberMat);
            AddPart(root.transform, "WeaponRackBar", PrimitiveType.Cube, new Vector3(1.45f, 1.25f, -0.10f), Vector3.zero, new Vector3(0.12f, 0.12f, 1.22f), timberMat);
            AddPart(root.transform, "RackSword1", PrimitiveType.Cube, new Vector3(1.36f, 1.02f, -0.35f), new Vector3(0f, 0f, 14f), new Vector3(0.06f, 0.95f, 0.10f), steelMat);
            AddPart(root.transform, "RackSword2", PrimitiveType.Cube, new Vector3(1.36f, 1.02f,  0.15f), new Vector3(0f, 0f, 14f), new Vector3(0.06f, 0.95f, 0.10f), steelMat);

            // 2 Smith standing spots in front of the anvil and forge.
            Transform[] smithSpots = new Transform[2];
            Vector3[] offsets =
            {
                new Vector3( 0.45f, 0f,  2.65f),
                new Vector3(-0.95f, 0f,  2.65f)
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                GameObject spot = new GameObject($"SmithSpot_{i + 1}");
                spot.transform.SetParent(root.transform, false);
                spot.transform.localPosition = offsets[i];
                smithSpots[i] = spot.transform;
            }

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.65f, 0f);
            col.size = new Vector3(4.7f, 3.3f, 4.4f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1.4f, 0f);
            obs.size = new Vector3(4.8f, 2.8f, 4.5f);
            obs.carving = true;

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            Inventory inv = root.AddComponent<Inventory>();
            inv.maxCapacity = 12;

            StorageNode storage = root.AddComponent<StorageNode>();
            storage.role = StorageRole.ProducerBuffer;
            storage.acceptedResources = new[] { ResourceType.Sword, ResourceType.Bow, ResourceType.Spear, ResourceType.Crossbow };
            storage.inventory = inv;
            storage.minPickupItems = 1;
            storage.pickupFillRatio = 0.25f;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Blacksmith";
            lm.buildingDefinitionName = "Blacksmith";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;
            lm.landmarkInventory = inv;
            lm.storageCapacityPerLevel = new[] { 12, 24, 40 };

            BlacksmithProduction prod = root.AddComponent<BlacksmithProduction>();
            prod.entityLevel = lvl;
            prod.bufferInventory = inv;
            prod.storageNode = storage;
            prod.activeRecipe = WeaponRecipeType.Sword;
            prod.smithSpots = smithSpots;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, BlacksmithPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateBlacksmithDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(BlacksmithDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, BlacksmithDefPath);
        }

        def.buildingName = "Blacksmith";
        def.category = BuildingCategory.Economy;
        def.description = "Forges Swords, Bows, and Spears from Wood & Iron. Required to arm villagers before training at Barracks, Archery Range, or Stable.";
        def.woodCost = 10;
        def.stoneCost = 6;
        def.ironCost = 0;
        def.footprintSize = new Vector3(4.8f, 3.6f, 4.5f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = true;
        def.baseStorageCapacity = 12;
        def.maxLevel = 3;
        def.requiredTechId = string.Empty;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireBlacksmithIntoGameManager(BuildingDefinition smithyDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(smithyDef)) hud.buildings.Add(smithyDef);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(smithyDef)) saveMgr.buildingDefinitions.Add(smithyDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness, float metallic, bool emissive = false)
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
        if (emissive)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 2.2f);
        }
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
