using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click editor tool setting up Rich Mineral Nodes (>= 250 yield on all Stone, Iron,
/// and Gold nodes) and the Unlimited Deep Mining Pit building (10W 6S, 50 Gold to activate):
/// 1. Bumps all Stone (300), Iron (275), and Gold (250) HarvestableNodes in SampleScene to >= 250.
/// 2. Builds MiningPit.prefab (deep dark mine shaft rim, timber winch headframe, lantern,
///    Medieval Village Pack Wooden_Cart_URP & Wooden_Barrel_URP props, MiningPitBuilding,
///    unlimited HarvestableNode, LandmarkInfo, SaveableEntity) and MiningPit.asset (10W 6S, Economy tab).
/// 3. Registers Mining Pit in GameManager (BuildBarHUD & SaveGameManager) and regenerates 3D icons.
/// </summary>
public static class MiningPitSetupTool
{
    private const string PackPrefabsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP";
    private const string PitPrefabPath = "Assets/Prefabs/Buildings/MiningPit.prefab";
    private const string PitDefPath = "Assets/Data/Buildings/MiningPit.asset";

    [MenuItem("Tools/MedievalSimulator/Setup Mining Pit & Rich Mineral Nodes")]
    public static void SetupMiningPitAndRichNodes()
    {
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");

        // 1. Upgrade all Stone, Iron, and Gold nodes in the active scene to >= 250 yield.
        int nodesUpgraded = UpgradeMineralNodesInScene();

        // 2. Build Mining Pit prefab & BuildingDefinition, register in GameManager, regenerate icons.
        GameObject pitPrefab = BuildMiningPitPrefab();
        BuildingDefinition pitDef = CreateOrUpdateMiningPitDefinition(pitPrefab);
        WirePitIntoGameManager(pitDef);
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[MiningPitSetupTool] Upgraded {nodesUpgraded} Stone/Iron/Gold node(s) to >= 250 yield and created Unlimited Mining Pit (10W 6S, 50G to activate).");
    }

    private static int UpgradeMineralNodesInScene()
    {
        int count = 0;
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null || n.isUnlimited) continue;

            if (n.resourceType == ResourceType.Stone && n.remainingYield < 300)
            {
                n.remainingYield = 300;
                EditorUtility.SetDirty(n);
                count++;
            }
            else if (n.resourceType == ResourceType.Iron && n.remainingYield < 275)
            {
                n.remainingYield = 275;
                EditorUtility.SetDirty(n);
                count++;
            }
            else if (n.resourceType == ResourceType.Gold && n.remainingYield < 250)
            {
                n.remainingYield = 250;
                EditorUtility.SetDirty(n);
                count++;
            }
        }
        return count;
    }

    private static GameObject BuildMiningPitPrefab()
    {
        Material stoneRimMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_MiningPitStone.mat", new Color(0.36f, 0.35f, 0.34f), 0.12f, 0.0f);
        Material shaftDarkMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_MiningShaftDark.mat", new Color(0.05f, 0.04f, 0.04f), 0.02f, 0.0f);
        Material timberMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_MiningTimber.mat", new Color(0.34f, 0.22f, 0.12f), 0.10f, 0.0f);
        Material ironMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_MiningIron.mat", new Color(0.24f, 0.25f, 0.28f), 0.55f, 0.80f);

        GameObject root = new GameObject("MiningPit");
        try
        {
            Vector3 footprint = new Vector3(4.8f, 3.8f, 4.8f);
            GameObject visual = new GameObject("BuildingVisual");
            visual.transform.SetParent(root.transform, false);

            // Stone pit foundation rim & dark deep mine shaft opening.
            AddPart(visual.transform, "StonePad", PrimitiveType.Cube, new Vector3(0f, 0.18f, 0f), Vector3.zero, new Vector3(4.4f, 0.36f, 4.4f), stoneRimMat);
            AddPart(visual.transform, "DarkShaft", PrimitiveType.Cube, new Vector3(0f, 0.37f, 0f), Vector3.zero, new Vector3(2.4f, 0.06f, 2.4f), shaftDarkMat);

            // Timber pit cribbing beams around the shaft mouth.
            AddPart(visual.transform, "CribFront", PrimitiveType.Cube, new Vector3(0f, 0.48f,  1.28f), Vector3.zero, new Vector3(2.8f, 0.22f, 0.22f), timberMat);
            AddPart(visual.transform, "CribBack",  PrimitiveType.Cube, new Vector3(0f, 0.48f, -1.28f), Vector3.zero, new Vector3(2.8f, 0.22f, 0.22f), timberMat);
            AddPart(visual.transform, "CribLeft",  PrimitiveType.Cube, new Vector3(-1.28f, 0.48f, 0f), Vector3.zero, new Vector3(0.22f, 0.22f, 2.5f), timberMat);
            AddPart(visual.transform, "CribRight", PrimitiveType.Cube, new Vector3( 1.28f, 0.48f, 0f), Vector3.zero, new Vector3(0.22f, 0.22f, 2.5f), timberMat);

            // Tall timber A-frame winch headframe & hanging iron hoist pulley.
            AddPart(visual.transform, "FramePostL", PrimitiveType.Cube, new Vector3(-1.35f, 1.85f, 0f), new Vector3(0f, 0f, -10f), new Vector3(0.24f, 3.3f, 0.24f), timberMat);
            AddPart(visual.transform, "FramePostR", PrimitiveType.Cube, new Vector3( 1.35f, 1.85f, 0f), new Vector3(0f, 0f,  10f), new Vector3(0.24f, 3.3f, 0.24f), timberMat);
            AddPart(visual.transform, "CrossBeam",  PrimitiveType.Cube, new Vector3(0f, 3.35f, 0f), Vector3.zero, new Vector3(3.1f, 0.26f, 0.28f), timberMat);
            AddPart(visual.transform, "WinchDrum",  PrimitiveType.Cylinder, new Vector3(0f, 2.65f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.28f, 1.15f, 0.28f), timberMat);
            AddPart(visual.transform, "HoistChain", PrimitiveType.Cylinder, new Vector3(0f, 1.65f, 0f), Vector3.zero, new Vector3(0.06f, 1.1f, 0.06f), ironMat);
            AddPart(visual.transform, "HoistBucket",PrimitiveType.Cylinder, new Vector3(0f, 0.85f, 0f), Vector3.zero, new Vector3(0.55f, 0.38f, 0.55f), ironMat);

            // Sloped timber canopy roof over the winch.
            AddPart(visual.transform, "RoofL", PrimitiveType.Cube, new Vector3(-0.78f, 3.72f, 0f), new Vector3(0f, 0f,  22f), new Vector3(1.85f, 0.14f, 2.2f), timberMat);
            AddPart(visual.transform, "RoofR", PrimitiveType.Cube, new Vector3( 0.78f, 3.72f, 0f), new Vector3(0f, 0f, -22f), new Vector3(1.85f, 0.14f, 2.2f), timberMat);

            // Accent props from Medieval Village Pack Vol.1.
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Cart_URP.prefab", "MineCart", new Vector3(-1.75f, 0f, 1.55f), 32f, 0.92f);
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Barrel_URP.prefab", "MineBarrel", new Vector3(1.75f, 0f, 1.55f), -18f, 0.85f);

            // Warm mine shaft lantern (lights up once activated for 50 Gold!).
            GameObject lightGo = new GameObject("ShaftLantern");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.35f, 0.45f);
            Light shaftLight = lightGo.AddComponent<Light>();
            shaftLight.type = LightType.Point;
            shaftLight.color = new Color(1.0f, 0.68f, 0.24f);
            shaftLight.range = 7.5f;
            shaftLight.intensity = 2.6f;
            shaftLight.shadows = LightShadows.None;
            shaftLight.enabled = false;

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.85f, 0f);
            col.size = new Vector3(4.6f, 3.7f, 4.6f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1.4f, 0f);
            obs.size = new Vector3(4.5f, 2.8f, 4.5f);
            obs.carving = true;

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            HarvestableNode node = root.AddComponent<HarvestableNode>();
            node.resourceType = ResourceType.Iron;
            node.requiredSkill = SkillType.Mining;
            node.remainingYield = 999;
            node.isUnlimited = true;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Mining Pit";
            lm.buildingDefinitionName = "Mining Pit";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;
            lm.upgradeWoodCosts = new[] { 6, 10 };
            lm.upgradePlanksCosts = new[] { 6, 10 };
            lm.upgradeCutStoneCosts = new[] { 4, 8 };

            MiningPitBuilding pit = root.AddComponent<MiningPitBuilding>();
            pit.entityLevel = lvl;
            pit.harvestableNode = node;
            pit.shaftLanternLight = shaftLight;
            pit.activationGoldCost = 50;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, PitPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateMiningPitDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(PitDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, PitDefPath);
        }

        def.buildingName = "Mining Pit";
        def.category = BuildingCategory.Economy;
        def.description = "Deep mine shaft providing unlimited Stone, Iron, or Gold once activated for 50 Gold.";
        def.woodCost = 10;
        def.stoneCost = 6;
        def.ironCost = 0;
        def.planksCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = 0;
        def.footprintSize = new Vector3(4.8f, 3.8f, 4.8f);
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

    private static void WirePitIntoGameManager(BuildingDefinition pitDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(pitDef)) hud.buildings.Add(pitDef);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(pitDef)) saveMgr.buildingDefinitions.Add(pitDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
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
