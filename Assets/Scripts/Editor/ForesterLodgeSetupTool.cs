using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click editor tool setting up the Forester's Lodge & Wood/Plank economy balance:
/// 1. Builds ForesterLodge.prefab (House_10_URP + sapling planter boxes + stump/table props,
///    ForesterLodgeBuilding wired with TreeSapling.prefab, LandmarkInfo, SaveableEntity)
///    and ForesterLodge.asset BuildingDefinition (6W 2S, Economy tab).
/// 2. Registers Forester's Lodge in GameManager (BuildBarHUD & SaveGameManager) and regenerates 3D icons.
/// 3. Updates Sawpit.prefab & Sawpit.asset to 1 Wood -> 5 Planks (buffer capacity 25/50/80).
/// 4. Enforces minimum 5 Wood logs on every scene tree and TreeSapling.prefab (mature yield 8+).
/// </summary>
public static class ForesterLodgeSetupTool
{
    private const string PackPrefabsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP";
    private const string ForesterPrefabPath = "Assets/Prefabs/Buildings/ForesterLodge.prefab";
    private const string ForesterDefPath = "Assets/Data/Buildings/ForesterLodge.asset";
    private const string SaplingPrefabPath = "Assets/Prefabs/Buildings/TreeSapling.prefab";
    private const string SawpitPrefabPath = "Assets/Prefabs/Buildings/Sawpit.prefab";
    private const string SawpitDefPath = "Assets/Data/Buildings/Sawpit.asset";

    [MenuItem("Tools/MedievalSimulator/Setup Forester Lodge & Wood-Plank Balance")]
    public static void SetupForesterAndBalance()
    {
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");

        // 1. Build Forester's Lodge prefab & BuildingDefinition.
        GameObject saplingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SaplingPrefabPath);
        GameObject lodgePrefab = BuildForesterLodgePrefab(saplingPrefab);
        BuildingDefinition lodgeDef = CreateOrUpdateForesterDefinition(lodgePrefab);
        WireLodgeIntoGameManager(lodgeDef);

        // 2. Update Sawpit prefab & BuildingDefinition to 1 Wood -> 5 Planks.
        UpdateSawpitToFivePlanksPerWood();

        // 3. Enforce >= 5 Wood per tree across scene trees & TreeSapling.prefab.
        int treesUpdated = EnforceMinimumWoodPerTree();

        // 4. Regenerate 3D Build Menu icons so Forester's Lodge has a crisp thumbnail.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[ForesterLodgeSetupTool] Created Forester's Lodge (6W 2S), updated Sawpit to 1 Wood -> 5 Planks, and enforced >= 5 Wood on {treesUpdated} scene tree(s) + TreeSapling.prefab.");
    }

    private static GameObject BuildForesterLodgePrefab(GameObject saplingPrefab)
    {
        Material planterWoodMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_PlanterWood.mat", new Color(0.45f, 0.30f, 0.16f), 0.10f);
        Material soilMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_PlanterSoil.mat", new Color(0.24f, 0.16f, 0.10f), 0.05f);
        Material sproutMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_SaplingSprout.mat", new Color(0.26f, 0.56f, 0.20f), 0.12f);

        GameObject root = new GameObject("ForesterLodge");
        try
        {
            Vector3 footprint = new Vector3(4.4f, 3.5f, 4.2f);
            GameObject visual = new GameObject("BuildingVisual");
            visual.transform.SetParent(root.transform, false);

            GameObject houseModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{PackPrefabsRoot}/House_10_URP.prefab");
            if (houseModel != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(houseModel, visual.transform);
                if (PrefabUtility.IsPartOfAnyPrefab(inst))
                {
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                inst.name = "Model";
                StripColliders(inst);
                Bounds raw = ComputeLocalBounds(visual.transform, inst);
                float scale = Mathf.Min((footprint.x * 0.84f) / Mathf.Max(0.1f, raw.size.x), (footprint.z * 0.80f) / Mathf.Max(0.1f, raw.size.z));
                inst.transform.localScale = Vector3.one * scale;
                Bounds scaled = ComputeLocalBounds(visual.transform, inst);
                inst.transform.localPosition += new Vector3(-scaled.center.x, -scaled.min.y, -0.25f - scaled.center.z);
            }

            AttachProp(visual.transform, $"{PackPrefabsRoot}/Stump_A_URP.prefab", "ForesterStump", new Vector3(-1.45f, 0f, 1.45f), 22f, 0.68f);
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Table_URP.prefab", "SeedlingBench", new Vector3(1.40f, 0f, 1.35f), -10f, 0.85f);

            // Nursery sapling planter box with green tree sprouts out front.
            AddPart(visual.transform, "NurseryBox", PrimitiveType.Cube, new Vector3(0.10f, 0.22f, 1.78f), Vector3.zero, new Vector3(1.55f, 0.40f, 0.72f), planterWoodMat);
            AddPart(visual.transform, "NurserySoil", PrimitiveType.Cube, new Vector3(0.10f, 0.41f, 1.78f), Vector3.zero, new Vector3(1.42f, 0.06f, 0.58f), soilMat);
            for (int i = 0; i < 4; i++)
            {
                float sx = -0.42f + i * 0.34f;
                AddPart(visual.transform, $"SproutStem_{i + 1}", PrimitiveType.Cylinder, new Vector3(sx, 0.62f, 1.78f), Vector3.zero, new Vector3(0.05f, 0.22f, 0.05f), planterWoodMat);
                AddPart(visual.transform, $"SproutLeaf_{i + 1}", PrimitiveType.Sphere, new Vector3(sx, 0.88f, 1.78f), Vector3.zero, new Vector3(0.28f, 0.34f, 0.28f), sproutMat);
            }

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

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Forester's Lodge";
            lm.buildingDefinitionName = "Forester's Lodge";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;
            lm.upgradeWoodCosts = new[] { 4, 8 };
            lm.upgradePlanksCosts = new[] { 4, 6 };

            ForesterLodgeBuilding lodge = root.AddComponent<ForesterLodgeBuilding>();
            lodge.entityLevel = lvl;
            lodge.saplingPrefab = saplingPrefab;
            lodge.minPlantRadius = 5.5f;
            lodge.maxPlantRadius = 22f;
            lodge.minTreeSpacing = 3.8f;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, ForesterPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateForesterDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(ForesterDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, ForesterDefPath);
        }

        def.buildingName = "Forester's Lodge";
        def.category = BuildingCategory.Economy;
        def.description = "Assigned Foresters automatically plant Tree Saplings in open ground nearby so your village never runs out of timber.";
        def.woodCost = 6;
        def.stoneCost = 2;
        def.ironCost = 0;
        def.planksCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = 0;
        def.footprintSize = new Vector3(4.4f, 3.5f, 4.2f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.requiresWaterBank = false;
        def.hasInventory = false;
        def.baseStorageCapacity = 0;
        def.maxLevel = 3;
        def.requiredTechId = string.Empty;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireLodgeIntoGameManager(BuildingDefinition lodgeDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(lodgeDef)) hud.buildings.Add(lodgeDef);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(lodgeDef)) saveMgr.buildingDefinitions.Add(lodgeDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static void UpdateSawpitToFivePlanksPerWood()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SawpitPrefabPath) != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(SawpitPrefabPath))
            {
                RefineryProduction refProd = scope.prefabContentsRoot.GetComponent<RefineryProduction>();
                if (refProd != null)
                {
                    refProd.inputResource = ResourceType.Wood;
                    refProd.inputAmount = 1;
                    refProd.outputResource = ResourceType.Planks;
                    refProd.outputAmount = 5;
                }

                Inventory inv = scope.prefabContentsRoot.GetComponent<Inventory>();
                if (inv != null && inv.maxCapacity < 25) inv.maxCapacity = 25;

                LandmarkInfo lm = scope.prefabContentsRoot.GetComponent<LandmarkInfo>();
                if (lm != null) lm.storageCapacityPerLevel = new[] { 25, 50, 80 };
            }
        }

        BuildingDefinition sawpitDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(SawpitDefPath);
        if (sawpitDef != null)
        {
            sawpitDef.description = "Refines raw Wood into milled Planks (1 Wood -> 5 Planks) for weapons, Stone Walls, and Lv. 2+ building upgrades.";
            sawpitDef.baseStorageCapacity = 25;
            EditorUtility.SetDirty(sawpitDef);
        }
    }

    private static int EnforceMinimumWoodPerTree()
    {
        int updated = 0;
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null || n.resourceType != ResourceType.Wood) continue;
            if (n.remainingYield < 5)
            {
                n.remainingYield = 8;
                EditorUtility.SetDirty(n);
                updated++;
            }
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(SaplingPrefabPath) != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(SaplingPrefabPath))
            {
                HarvestableNode hn = scope.prefabContentsRoot.GetComponent<HarvestableNode>();
                if (hn != null && hn.remainingYield < 5) hn.remainingYield = 8;
                PlantableTreeGrowth growth = scope.prefabContentsRoot.GetComponent<PlantableTreeGrowth>();
                if (growth != null && growth.matureWoodYield < 5) growth.matureWoodYield = 8;
            }
        }

        return updated;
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
        inst.transform.localPosition = new Vector3(offset.x - sb.center.x, offset.y - sb.min.y, offset.z - sb.center.z);
    }

    private static void AddPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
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

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness)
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
        mat.SetFloat("_Metallic", 0f);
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
