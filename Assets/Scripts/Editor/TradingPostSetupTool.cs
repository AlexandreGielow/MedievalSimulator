using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sets up the Trading Post & Traveling Merchant system:
/// 1. Builds TradingPost.prefab using Medieval Village Pack Vol.1 URP models
///    (House_6_URP + market stall table/barrels/pots + toggleable MerchantVisual
///    caravan cart, banner, and lantern), BoxCollider, NavMeshObstacle, EntityLevel,
///    LandmarkInfo, TradingPostBuilding, and SaveableEntity.
/// 2. Creates Assets/Data/Buildings/TradingPost.asset (Economy tab, 10W 6S).
/// 3. Registers TradingPost.asset in GameManager's BuildBarHUD and SaveGameManager.
/// 4. Regenerates 3D Build Menu icons via BuildingIconGenerator.
/// </summary>
public static class TradingPostSetupTool
{
    private const string TradingPostPrefabPath = "Assets/Prefabs/Buildings/TradingPost.prefab";
    private const string TradingPostDefPath = "Assets/Data/Buildings/TradingPost.asset";
    private const string PackPrefabsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP";

    [MenuItem("Tools/MedievalSimulator/Setup Trading Post & Traveling Merchant")]
    public static void SetupTradingPost()
    {
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");

        Material bannerClothMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_MerchantBanner.mat", new Color(0.76f, 0.16f, 0.14f), 0.12f, 0.02f);
        Material bannerGoldMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_MerchantTrim.mat", new Color(0.92f, 0.74f, 0.22f), 0.65f, 0.75f);
        Material poleWoodMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_MerchantPole.mat", new Color(0.36f, 0.24f, 0.14f), 0.10f, 0.0f);

        GameObject tradingPostPrefab = BuildTradingPostPrefab(bannerClothMat, bannerGoldMat, poleWoodMat);
        BuildingDefinition tradingPostDef = CreateOrUpdateTradingPostDefinition(tradingPostPrefab);
        WireIntoGameManager(tradingPostDef);

        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log("[TradingPostSetupTool] Created Trading Post prefab (10W 6S), TradingPost.asset, wired BuildBarHUD & SaveGameManager, and generated 3D menu icon.");
    }

    private static GameObject BuildTradingPostPrefab(Material bannerClothMat, Material bannerGoldMat, Material poleWoodMat)
    {
        GameObject root = new GameObject("TradingPost");
        try
        {
            Vector3 footprint = new Vector3(5.0f, 3.8f, 4.6f);
            GameObject visualContainer = new GameObject("BuildingVisual");
            visualContainer.transform.SetParent(root.transform, false);

            GameObject mainModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{PackPrefabsRoot}/House_6_URP.prefab");
            if (mainModel != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(mainModel, visualContainer.transform);
                if (PrefabUtility.IsPartOfAnyPrefab(inst))
                {
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                inst.name = "Model";
                StripColliders(inst);
                FitAndGround(inst, visualContainer.transform, footprint, 0.88f);
            }

            // Market stall props in front of the trading hall.
            AttachProp(visualContainer.transform, $"{PackPrefabsRoot}/Wooden_Table_URP.prefab", "TradeCounter", new Vector3(-0.75f, 0f, 1.85f), 5f, 0.85f);
            AttachProp(visualContainer.transform, $"{PackPrefabsRoot}/Wooden_Barrel_URP.prefab", "TradeBarrel_A", new Vector3(-1.85f, 0f, 1.65f), 20f, 0.82f);
            AttachProp(visualContainer.transform, $"{PackPrefabsRoot}/Wooden_Bucket_URP.prefab", "TradeBucket", new Vector3(-1.35f, 0f, 2.05f), 0f, 0.45f);
            AttachProp(visualContainer.transform, $"{PackPrefabsRoot}/Pot_1_URP.prefab", "TradePot", new Vector3(0.05f, 0f, 1.95f), 15f, 0.55f);

            // Toggleable Traveling Merchant caravan visual (hidden until merchant arrives).
            GameObject merchantVisual = new GameObject("MerchantVisual");
            merchantVisual.transform.SetParent(root.transform, false);

            AttachProp(merchantVisual.transform, $"{PackPrefabsRoot}/Wooden_Cart_URP.prefab", "MerchantCart", new Vector3(1.65f, 0f, 1.55f), -32f, 1.05f);
            AttachProp(merchantVisual.transform, $"{PackPrefabsRoot}/Wooden_Barrel_URP.prefab", "CaravanCrate", new Vector3(1.95f, 0f, 0.70f), 12f, 0.78f);

            // Merchant banner pole + crimson/gold cloth pennant so players can spot arrivals from afar.
            CreatePrimitivePart(merchantVisual.transform, "BannerPole", PrimitiveType.Cylinder,
                new Vector3(1.10f, 1.75f, 2.05f), Vector3.zero, new Vector3(0.09f, 1.75f, 0.09f), poleWoodMat);
            CreatePrimitivePart(merchantVisual.transform, "BannerCrossbar", PrimitiveType.Cube,
                new Vector3(1.10f, 3.25f, 2.05f), Vector3.zero, new Vector3(0.95f, 0.08f, 0.08f), bannerGoldMat);
            CreatePrimitivePart(merchantVisual.transform, "BannerCloth", PrimitiveType.Cube,
                new Vector3(1.10f, 2.65f, 2.05f), Vector3.zero, new Vector3(0.80f, 1.10f, 0.04f), bannerClothMat);
            CreatePrimitivePart(merchantVisual.transform, "BannerFinial", PrimitiveType.Sphere,
                new Vector3(1.10f, 3.55f, 2.05f), Vector3.zero, new Vector3(0.18f, 0.18f, 0.18f), bannerGoldMat);

            GameObject lanternGo = new GameObject("MerchantLantern");
            lanternGo.transform.SetParent(merchantVisual.transform, false);
            lanternGo.transform.localPosition = new Vector3(1.35f, 2.15f, 2.05f);
            Light lantern = lanternGo.AddComponent<Light>();
            lantern.type = LightType.Point;
            lantern.color = new Color(1.0f, 0.78f, 0.32f);
            lantern.range = 7.5f;
            lantern.intensity = 2.4f;
            lantern.shadows = LightShadows.None;

            merchantVisual.SetActive(false);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.9f, 0f);
            col.size = new Vector3(4.8f, 3.8f, 4.4f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1.4f, 0f);
            obs.size = new Vector3(5.0f, 2.8f, 4.6f);
            obs.carving = true;

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Trading Post";
            lm.buildingDefinitionName = "Trading Post";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;
            lm.upgradeWoodCosts = new[] { 10, 18 };
            lm.upgradeGoldCosts = new[] { 6, 12 };

            TradingPostBuilding tradingPost = root.AddComponent<TradingPostBuilding>();
            tradingPost.entityLevel = lvl;
            tradingPost.merchantVisual = merchantVisual;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, TradingPostPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateTradingPostDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(TradingPostDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, TradingPostDefPath);
        }

        def.buildingName = "Trading Post";
        def.category = BuildingCategory.Economy;
        def.description = "Attracts a periodic Traveling Merchant to sell surplus Wood, Stone, or Weapons for Gold and import Iron or Food.";
        def.woodCost = 10;
        def.stoneCost = 6;
        def.ironCost = 0;
        def.footprintSize = new Vector3(5.0f, 3.8f, 4.6f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.hasInventory = false;
        def.baseStorageCapacity = 0;
        def.maxLevel = 3;
        def.requiredTechId = string.Empty;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireIntoGameManager(BuildingDefinition def)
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
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(def)) saveMgr.buildingDefinitions.Add(def);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static void CreatePrimitivePart(Transform parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(primitive);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localEulerAngles = localEuler;
        go.transform.localScale = localScale;

        Collider c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);

        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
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
