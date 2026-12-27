using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Seeds the starter Tech-Gated Progression setup:
/// 1. Creates buildable Stone Wall (Defense tab, 2W 6S, locked behind "stone_masonry").
/// 2. Updates Tech_StoneMasonry.asset to declare unlocksBuildingId = "Stone Wall".
/// 3. Gates Palisade Wall Lv.2 behind "stone_masonry", Barracks Lv.2 behind "forged_blades",
///    and Archery Range Lv.2 behind "fletching" (both prefabs and existing scene instances).
/// 4. Creates gleaming upgraded tool materials (Steel / War Bow) and wires them onto
///    Villager.prefab and scene villagers' VillagerToolController.
/// 5. Registers Stone Wall in BuildBarHUD & SaveGameManager and regenerates 3D menu icons.
/// </summary>
public static class TechProgressionSetupTool
{
    private const string StoneWallPrefabPath = "Assets/Prefabs/Buildings/StoneWall.prefab";
    private const string StoneWallDefPath = "Assets/Data/Buildings/StoneWall.asset";
    private const string StoneMasonryTechPath = "Assets/Data/Tech/Tech_StoneMasonry.asset";

    private const string PalisadePrefabPath = "Assets/Prefabs/Buildings/PalisadeWall.prefab";
    private const string BarracksPrefabPath = "Assets/Prefabs/Buildings/Barracks.prefab";
    private const string ArcheryRangePrefabPath = "Assets/Prefabs/Buildings/ArcheryRange.prefab";
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";

    [MenuItem("Tools/MedievalSimulator/Setup Tech-Gated Progression (Stone Wall & Upgrade Locks)")]
    public static void SetupTechProgression()
    {
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder("Assets/Materials/Tools");

        Material stoneMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_StoneWallAshlar.mat", new Color(0.55f, 0.54f, 0.51f), 0.14f, 0.0f);
        Material stoneTrimMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_StoneWallTrim.mat", new Color(0.42f, 0.41f, 0.39f), 0.16f, 0.0f);
        Material steelToolMat = LoadOrCreateUrpMat("Assets/Materials/Tools/M_UpgradedSteel.mat", new Color(0.84f, 0.89f, 0.96f), 0.80f, 0.90f);
        Material warBowMat = LoadOrCreateUrpMat("Assets/Materials/Tools/M_UpgradedWarBow.mat", new Color(0.68f, 0.44f, 0.16f), 0.48f, 0.18f);

        // 1. Build Stone Wall prefab & BuildingDefinition gated behind "stone_masonry".
        GameObject stoneWallPrefab = BuildStoneWallPrefab(stoneMat, stoneTrimMat);
        BuildingDefinition stoneWallDef = CreateOrUpdateStoneWallDefinition(stoneWallPrefab);

        // 2. Link Stone Masonry tech unlocksBuildingId for clean Tech Tree summary.
        TechDefinition stoneMasonry = AssetDatabase.LoadAssetAtPath<TechDefinition>(StoneMasonryTechPath);
        if (stoneMasonry != null)
        {
            stoneMasonry.unlocksBuildingId = "Stone Wall";
            EditorUtility.SetDirty(stoneMasonry);
        }

        // 3. Configure EntityLevel.upgradeRequiredTechIds on building prefabs & scene instances.
        ConfigurePrefabUpgradeLocks(PalisadePrefabPath, new[] { "stone_masonry", "" });
        ConfigurePrefabUpgradeLocks(BarracksPrefabPath, new[] { "forged_blades", "" });
        ConfigurePrefabUpgradeLocks(ArcheryRangePrefabPath, new[] { "fletching", "" });
        int sceneBuildingsUpdated = ConfigureSceneBuildingUpgradeLocks();

        // 4. Wire upgraded steel & war-bow materials onto Villager.prefab and scene villagers.
        WireVillagerToolTiers(steelToolMat, warBowMat, out int sceneVillagersWired);

        // 5. Register StoneWall.asset in BuildBarHUD and SaveGameManager.
        WireStoneWallIntoGameManager(stoneWallDef);

        // 6. Regenerate 3D Build Menu icons so Stone Wall has a crisp thumbnail.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[TechProgressionSetupTool] Created tech-gated Stone Wall (requires stone_masonry), gated Palisade/Barracks/ArcheryRange Lv.2 upgrades ({sceneBuildingsUpdated} scene buildings updated), and wired tool tier materials onto {sceneVillagersWired} scene villager(s) + Villager.prefab.");
    }

    private static GameObject BuildStoneWallPrefab(Material stoneMat, Material trimMat)
    {
        GameObject root = new GameObject("StoneWall");
        try
        {
            // Wide sturdy stone foundation plinth (4.0m wide to snap cleanly alongside Palisade Walls & Gates).
            AddPart(root.transform, "WallPlinth", PrimitiveType.Cube, new Vector3(0f, 0.22f, 0f), Vector3.zero, new Vector3(4.02f, 0.44f, 1.02f), trimMat);

            // Main fortified stone wall body.
            AddPart(root.transform, "WallCore", PrimitiveType.Cube, new Vector3(0f, 1.48f, 0f), Vector3.zero, new Vector3(3.96f, 2.20f, 0.78f), stoneMat);

            // Stone battlement walkway ledge.
            AddPart(root.transform, "WalkwayLedge", PrimitiveType.Cube, new Vector3(0f, 2.62f, 0f), Vector3.zero, new Vector3(4.04f, 0.16f, 0.94f), trimMat);

            // 4 medieval crenellation merlons across the front parapet.
            for (int i = 0; i < 4; i++)
            {
                float x = -1.42f + i * 0.95f;
                AddPart(root.transform, $"Merlon_{i + 1}", PrimitiveType.Cube,
                    new Vector3(x, 2.94f, 0.30f), Vector3.zero, new Vector3(0.54f, 0.50f, 0.26f), stoneMat);
            }

            // Corner stone buttress piers at left & right ends for seamless snapping.
            AddPart(root.transform, "ButtressL", PrimitiveType.Cube, new Vector3(-1.92f, 1.42f, 0f), Vector3.zero, new Vector3(0.32f, 2.84f, 0.98f), trimMat);
            AddPart(root.transform, "ButtressR", PrimitiveType.Cube, new Vector3( 1.92f, 1.42f, 0f), Vector3.zero, new Vector3(0.32f, 2.84f, 0.98f), trimMat);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.55f, 0f);
            col.size = new Vector3(4.0f, 3.1f, 0.95f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1.4f, 0f);
            obs.size = new Vector3(4.0f, 2.8f, 0.95f);
            obs.carving = true;

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;
            lvl.upgradeRequiredTechIds = new string[0];

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Stone Wall";
            lm.buildingDefinitionName = "Stone Wall";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;
            lm.upgradeWoodCosts = new[] { 8, 16 };

            DefensiveStructure def = root.AddComponent<DefensiveStructure>();
            def.entityLevel = lvl;
            def.defenseType = DefenseType.Wall;
            def.healthPerLevel = new[] { 260, 420, 650 };
            def.maxHealth = 260;
            def.currentHealth = 260;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, StoneWallPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateStoneWallDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(StoneWallDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, StoneWallDefPath);
        }

        def.buildingName = "Stone Wall";
        def.category = BuildingCategory.Defense;
        def.description = "Heavy crenellated stone fortification with far higher durability than wooden palisades. Unlocked via Stone Masonry.";
        def.woodCost = 2;
        def.stoneCost = 6;
        def.ironCost = 0;
        def.footprintSize = new Vector3(4.0f, 3.1f, 0.95f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = false;
        def.baseStorageCapacity = 0;
        def.maxLevel = 3;
        def.requiredTechId = "stone_masonry";

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void ConfigurePrefabUpgradeLocks(string prefabPath, string[] requiredTechIds)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (asset == null) return;

        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
        {
            EntityLevel lvl = scope.prefabContentsRoot.GetComponent<EntityLevel>();
            if (lvl != null)
            {
                lvl.upgradeRequiredTechIds = requiredTechIds;
            }
        }
    }

    private static int ConfigureSceneBuildingUpgradeLocks()
    {
        int count = 0;
        LandmarkInfo[] landmarks = UnityEngine.Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include);
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || lm.entityLevel == null) continue;

            string key = string.IsNullOrEmpty(lm.buildingDefinitionName) ? lm.DisplayName : lm.buildingDefinitionName;
            if (key == "Palisade Wall")
            {
                lm.entityLevel.upgradeRequiredTechIds = new[] { "stone_masonry", "" };
                EditorUtility.SetDirty(lm.entityLevel);
                count++;
            }
            else if (key == "Barracks")
            {
                lm.entityLevel.upgradeRequiredTechIds = new[] { "forged_blades", "" };
                EditorUtility.SetDirty(lm.entityLevel);
                count++;
            }
            else if (key == "Archery Range")
            {
                lm.entityLevel.upgradeRequiredTechIds = new[] { "fletching", "" };
                EditorUtility.SetDirty(lm.entityLevel);
                count++;
            }
        }

        return count;
    }

    private static void WireVillagerToolTiers(Material steelMat, Material warBowMat, out int sceneWired)
    {
        sceneWired = 0;

        VillagerToolController[] controllers = UnityEngine.Object.FindObjectsByType<VillagerToolController>(FindObjectsInactive.Include);
        for (int i = 0; i < controllers.Length; i++)
        {
            VillagerToolController ctrl = controllers[i];
            if (ctrl == null) continue;
            ctrl.ironAxeTechId = "iron_axes";
            ctrl.steelSwordTechId = "forged_blades";
            ctrl.warBowTechId = "fletching";
            ctrl.upgradedMetalMaterial = steelMat;
            ctrl.upgradedBowMaterial = warBowMat;
            EditorUtility.SetDirty(ctrl);
            sceneWired++;
        }

        GameObject villagerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath);
        if (villagerPrefab != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(VillagerPrefabPath))
            {
                VillagerToolController ctrl = scope.prefabContentsRoot.GetComponent<VillagerToolController>();
                if (ctrl != null)
                {
                    ctrl.ironAxeTechId = "iron_axes";
                    ctrl.steelSwordTechId = "forged_blades";
                    ctrl.warBowTechId = "fletching";
                    ctrl.upgradedMetalMaterial = steelMat;
                    ctrl.upgradedBowMaterial = warBowMat;
                }
            }
        }
    }

    private static void WireStoneWallIntoGameManager(BuildingDefinition stoneWallDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(stoneWallDef)) hud.buildings.Add(stoneWallDef);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(stoneWallDef)) saveMgr.buildingDefinitions.Add(stoneWallDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness, float metallic)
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
