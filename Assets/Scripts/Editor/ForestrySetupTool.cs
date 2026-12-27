using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Creates the plantable TreeSapling prefab + BuildingDefinition (Economy tab, 1 Wood),
/// wires it into BuildBarHUD and SaveGameManager, and generates its 3D Build Menu thumbnail.
/// </summary>
public static class ForestrySetupTool
{
    private const string SourceTreePrefabPath = "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 1.prefab";
    private const string SaplingPrefabPath = "Assets/Prefabs/Buildings/TreeSapling.prefab";
    private const string SaplingDefPath = "Assets/Data/Buildings/TreeSapling.asset";

    private const float MatureTargetHeight = 8.8f;

    [MenuItem("Tools/MedievalSimulator/Setup Forestry (Tree Sapling)")]
    public static void SetupForestry()
    {
        GameObject sourceTree = AssetDatabase.LoadAssetAtPath<GameObject>(SourceTreePrefabPath);
        if (sourceTree == null)
        {
            Debug.LogError($"[ForestrySetupTool] Missing source tree prefab at '{SourceTreePrefabPath}'.");
            return;
        }

        GameObject saplingPrefab = BuildSaplingPrefab(sourceTree);
        BuildingDefinition saplingDef = CreateOrUpdateSaplingDefinition(saplingPrefab);
        WireIntoGameManager(saplingDef, saplingPrefab);

        // Refresh all build menu 3D thumbnails so Tree Sapling has an icon right away.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[ForestrySetupTool] Created TreeSapling prefab + BuildingDefinition (1W, 2-day growth) and wired BuildBarHUD + SaveGameManager.");
    }

    private static GameObject BuildSaplingPrefab(GameObject sourceTree)
    {
        GameObject root = new GameObject("TreeSapling");
        try
        {
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(sourceTree, root.transform);
            if (PrefabUtility.IsPartOfAnyPrefab(visual))
            {
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            visual.name = "Visual_SaplingTree";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            foreach (Collider c in visual.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (ParticleSystem ps in visual.GetComponentsInChildren<ParticleSystem>(true)) UnityEngine.Object.DestroyImmediate(ps.gameObject);

            // Normalize mature height cleanly to ~8.8m grounded slightly below Y = 0 so it never floats on slopes.
            Bounds rawBounds = ComputeVisualBounds(visual);
            float rawH = Mathf.Max(0.5f, rawBounds.size.y);
            float matureScale = MatureTargetHeight / rawH;
            visual.transform.localScale = Vector3.one * matureScale;

            Bounds scaledBounds = ComputeVisualBounds(visual);
            visual.transform.localPosition = new Vector3(0f, -scaledBounds.min.y - 0.10f, 0f);

            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.radius = 0.65f;
            cap.height = 5.5f;
            cap.center = new Vector3(0f, 2.75f, 0f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Capsule;
            obs.radius = 0.48f;
            obs.height = 3.5f;
            obs.center = new Vector3(0f, 1.75f, 0f);
            obs.carving = true;
            obs.enabled = false; // Enabled automatically by PlantableTreeGrowth once Young/Mature

            HarvestableTree harvest = root.AddComponent<HarvestableTree>();
            harvest.resourceType = ResourceType.Wood;
            harvest.requiredSkill = SkillType.Woodcutting;
            harvest.remainingYield = 3;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            PlantableTreeGrowth growth = root.AddComponent<PlantableTreeGrowth>();
            growth.visualRoot = visual.transform;
            growth.harvestableTree = harvest;
            growth.navObstacle = obs;
            growth.treeCollider = cap;
            growth.daysToYoung = 1.0f;
            growth.daysToMature = 2.0f;
            growth.saplingScale = 0.22f;
            growth.youngScale = 0.54f;
            growth.matureScale = 1.0f;

            return PrefabUtility.SaveAsPrefabAsset(root, SaplingPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateSaplingDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(SaplingDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, SaplingDefPath);
        }

        def.buildingName = "Tree Sapling";
        def.category = BuildingCategory.Economy;
        def.description = "Plant a young European tree sapling. Grows over 2 days (Sapling -> Young -> Mature) before it can be harvested for Wood.";
        def.woodCost = 1;
        def.stoneCost = 0;
        def.ironCost = 0;
        def.footprintSize = new Vector3(1.6f, 2.2f, 1.6f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = false;
        def.baseStorageCapacity = 0;
        def.maxLevel = 1;
        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireIntoGameManager(BuildingDefinition def, GameObject prefab)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(def)) hud.buildings.Add(def);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            saveMgr.plantedTreePrefab = prefab;
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(def)) saveMgr.buildingDefinitions.Add(def);
            EditorUtility.SetDirty(saveMgr);
        }
    }

    private static Bounds ComputeVisualBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool has = false;
        Bounds combined = new Bounds(root.transform.position, Vector3.one);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r is ParticleSystemRenderer) continue;
            if (r.name.Contains("_LOD1") || r.name.Contains("_LOD2") || r.name.Contains("_LOD3")) continue;
            if (!has) { combined = r.bounds; has = true; }
            else { combined.Encapsulate(r.bounds); }
        }

        return combined;
    }
}
