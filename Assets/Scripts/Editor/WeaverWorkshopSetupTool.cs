#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click, idempotent Editor setup ([MenuItem("Tools/Economy/Setup Weaver Workshop")]):
/// 1. Creates buildable Weaver Workshop (WeaverWorkshop.prefab + WeaverWorkshop.asset, 8W 4S, Industry tab,
///    RefineryProduction: 2 Wool -> 1 Clothing, required for House Lv. 2+ upgrades & winter warmth).
/// 2. Ensures StorageHouse accepts Wool & Clothing and LivestockPasture accepts Wool.
/// 3. Registers WeaverWorkshop.asset in BuildBarHUD, SaveGameManager, and BuildingPlacer.
/// 4. Assigns a dedicated icon without overwriting existing 2D concept icons on other buildings.
/// </summary>
public static class WeaverWorkshopSetupTool
{
    private const string WeaverPrefabPath = "Assets/Prefabs/Buildings/WeaverWorkshop.prefab";
    private const string WeaverDefPath = "Assets/Data/Buildings/WeaverWorkshop.asset";
    private const string WeaverIconPath = "Assets/Art/BuildingIcons/Icon_WeaverWorkshop.png";
    private const string StorageHousePrefabPath = "Assets/Prefabs/Buildings/StorageHouse.prefab";
    private const string PasturePrefabPath = "Assets/Prefabs/Buildings/LivestockPasture.prefab";

    [MenuItem("Tools/Economy/Setup Weaver Workshop")]
    public static void SetupWeaverWorkshop()
    {
        UpdateStorageAcceptance(StorageHousePrefabPath, new[] { ResourceType.Wool, ResourceType.Clothing });
        UpdateStorageAcceptance(PasturePrefabPath, new[] { ResourceType.Meat, ResourceType.Leather, ResourceType.Wool });

        GameObject weaverPrefab = BuildWeaverPrefab();
        BuildingDefinition weaverDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(WeaverDefPath);
        if (weaverDef == null)
        {
            weaverDef = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(weaverDef, WeaverDefPath);
        }

        weaverDef.buildingName = "Weaver Workshop";
        weaverDef.category = BuildingCategory.Industry;
        weaverDef.description = "Weaves 2 Wool into 1 Clothing (required for House Lv. 2+ upgrades & winter warmth).";
        weaverDef.woodCost = 8;
        weaverDef.stoneCost = 4;
        weaverDef.planksCost = 0;
        weaverDef.ironCost = 0;
        weaverDef.ironIngotCost = 0;
        weaverDef.cutStoneCost = 0;
        weaverDef.goldCost = 0;
        weaverDef.footprintSize = new Vector3(5.0f, 3.8f, 4.6f);
        weaverDef.prefab = weaverPrefab;
        weaverDef.hasInventory = true;
        weaverDef.baseStorageCapacity = 24;
        weaverDef.maxLevel = 3;
        weaverDef.requiredKeepLevel = 1;
        weaverDef.requiredTechId = "";

        Texture2D iconTex = EnsureWeaverIcon();
        if (iconTex != null)
        {
            weaverDef.icon = iconTex;
        }

        EditorUtility.SetDirty(weaverDef);

        RegisterInSceneManagers(weaverDef);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[WeaverWorkshopSetupTool] Created Weaver Workshop (2 Wool -> 1 Clothing, 8W 4S, Industry tab), updated StorageHouse & LivestockPasture, and registered in BuildBarHUD & SaveGameManager.");
    }

    private static GameObject BuildWeaverPrefab()
    {
        GameObject root = new GameObject("WeaverWorkshop");
        Vector3 footprint = new Vector3(5.0f, 3.8f, 4.6f);

        GameObject holder = new GameObject("BuildingVisual");
        holder.transform.SetParent(root.transform, false);

        // Use a warm medieval cottage/workshop base mesh until a dedicated Meshy model is swapped in.
        GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Buildings/Meshy_AI_Thatchwood_Workshop_20261101_texture_fbx/Meshy_AI_Thatchwood_Workshop_20261101_texture.fbx")
                      ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_4_URP.prefab")
                      ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_2_URP.prefab");

        if (src != null)
        {
            GameObject inst = PrefabUtility.InstantiatePrefab(src, holder.transform) as GameObject;
            if (inst != null)
            {
                foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
                Material workshopMat = AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/Buildings/Meshy_AI_Thatchwood_Workshop_20261101_texture_fbx/M_Meshy_AI_Thatchwood_Workshop_20261101_texture_URP.mat");
                if (workshopMat != null)
                {
                    workshopMat.SetFloat("_Smoothness", Mathf.Clamp(workshopMat.GetFloat("_Smoothness"), 0.10f, 0.22f));
                    workshopMat.enableInstancing = true;
                    for (int r = 0; r < rends.Length; r++)
                    {
                        rends[r].sharedMaterial = workshopMat;
                    }
                }
                if (rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                    float s = Mathf.Min((footprint.x * 0.92f) / Mathf.Max(0.1f, b.size.x), (footprint.z * 0.92f) / Mathf.Max(0.1f, b.size.z));
                    inst.transform.localScale *= Mathf.Clamp(s, 0.25f, 3.5f);
                    Bounds sb = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) sb.Encapsulate(rends[i].bounds);
                    inst.transform.localPosition += new Vector3(-sb.center.x, -sb.min.y, -sb.center.z);
                }
            }
        }

        // Add subtle stylized dyed-cloth drying rack accent beside the workshop so it reads visually as a Weaver.
        AddClothRackAccent(holder.transform);

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, footprint.y * 0.5f, 0f);
        box.size = footprint;

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box.center;
        obs.size = footprint * 0.92f;
        obs.carving = true;

        EntityLevel el = root.AddComponent<EntityLevel>();
        el.maxLevel = 3;

        Inventory inv = root.AddComponent<Inventory>();
        inv.maxCapacity = 24;

        StorageNode sn = root.AddComponent<StorageNode>();
        sn.role = StorageRole.ProducerBuffer;
        sn.inventory = inv;
        sn.acceptedResources = new[] { ResourceType.Clothing };

        Transform ws0 = CreateChildAnchor(root.transform, "WorkSpot_0", new Vector3(-1.2f, 0f, footprint.z * 0.5f + 0.85f));
        Transform ws1 = CreateChildAnchor(root.transform, "WorkSpot_1", new Vector3(1.2f, 0f, footprint.z * 0.5f + 0.85f));
        CreateChildAnchor(root.transform, "DropSpot", new Vector3(0f, 0f, footprint.z * 0.5f + 1.1f));
        CreateChildAnchor(root.transform, "RoadAnchor", new Vector3(0f, 0f, footprint.z * 0.5f + 1.5f));

        RefineryProduction rp = root.AddComponent<RefineryProduction>();
        rp.entityLevel = el;
        rp.bufferInventory = inv;
        rp.storageNode = sn;
        rp.workshopDisplayName = "Weaver Workshop";
        rp.inputResource = ResourceType.Wool;
        rp.inputAmount = 2;
        rp.outputResource = ResourceType.Clothing;
        rp.outputAmount = 1;
        rp.refineDurationSeconds = 8.5f;
        rp.xpPerBatch = 10;
        rp.maxWorkers = 2;
        rp.workerSpots = new[] { ws0, ws1 };
        rp.workTool = ToolType.None;
        rp.workSfx = VillageSfx.BuildHammer;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = "Weaver Workshop";
        lm.buildingDefinitionName = "Weaver Workshop";
        lm.entityLevel = el;
        lm.landmarkInventory = inv;
        lm.upgradeWoodCosts = new[] { 8, 14 };
        lm.upgradePlanksCosts = new[] { 4, 8 };

        root.AddComponent<SaveableEntity>();
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, WeaverPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static void AddClothRackAccent(Transform parent)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material woodMat = GetOrCreateMat("Assets/Materials/M_WeaverRackWood.mat", lit, new Color(0.38f, 0.25f, 0.14f), 0.14f);
        Material clothA = GetOrCreateMat("Assets/Materials/M_WeaverClothBlue.mat", lit, new Color(0.24f, 0.42f, 0.68f), 0.10f);
        Material clothB = GetOrCreateMat("Assets/Materials/M_WeaverClothCream.mat", lit, new Color(0.86f, 0.80f, 0.68f), 0.10f);

        GameObject rack = new GameObject("ClothDryingRack");
        rack.transform.SetParent(parent, false);
        rack.transform.localPosition = new Vector3(2.15f, 0f, 0.65f);

        CreateSimplePart(rack.transform, "PostL", PrimitiveType.Cube, new Vector3(0f, 0.75f, -0.65f), new Vector3(0.10f, 1.50f, 0.10f), woodMat);
        CreateSimplePart(rack.transform, "PostR", PrimitiveType.Cube, new Vector3(0f, 0.75f, 0.65f), new Vector3(0.10f, 1.50f, 0.10f), woodMat);
        CreateSimplePart(rack.transform, "Crossbar", PrimitiveType.Cube, new Vector3(0f, 1.42f, 0f), new Vector3(0.08f, 0.08f, 1.45f), woodMat);
        CreateSimplePart(rack.transform, "ClothBoltA", PrimitiveType.Cube, new Vector3(0.02f, 0.96f, -0.28f), new Vector3(0.06f, 0.88f, 0.46f), clothA);
        CreateSimplePart(rack.transform, "ClothBoltB", PrimitiveType.Cube, new Vector3(-0.02f, 1.00f, 0.28f), new Vector3(0.06f, 0.80f, 0.44f), clothB);
    }

    private static Material GetOrCreateMat(string path, Shader shader, Color color, float smoothness)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.enableInstancing = true;
            AssetDatabase.CreateAsset(mat, path);
        }
        return mat;
    }

    private static void CreateSimplePart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        Collider c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Transform CreateChildAnchor(Transform parent, string name, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go.transform;
    }

    private static Texture2D EnsureWeaverIcon()
    {
        string dir = Path.GetDirectoryName(WeaverIconPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // Draw a crisp 128x128 medieval loom / woven tunic emblem matching our Build Menu aesthetic.
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color bg = new Color(0.16f, 0.13f, 0.10f, 1f);
        Color frame = new Color(0.78f, 0.64f, 0.34f, 1f);
        Color cloth = new Color(0.28f, 0.50f, 0.78f, 1f);
        Color trim = new Color(0.92f, 0.85f, 0.68f, 1f);
        Color wood = new Color(0.48f, 0.32f, 0.18f, 1f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color c = bg;
                bool border = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                if (border) c = frame;

                // Wooden loom frame
                if ((x >= 20 && x <= 28 || x >= 100 && x <= 108) && y >= 18 && y <= 110) c = wood;
                if (y >= 98 && y <= 106 && x >= 18 && x <= 110) c = wood;
                if (y >= 20 && y <= 28 && x >= 18 && x <= 110) c = wood;

                // Woven tunic / cloth banner hanging in the middle
                if (x >= 38 && x <= 90 && y >= 32 && y <= 96)
                {
                    c = ((x / 8 + y / 8) % 2 == 0) ? cloth : Color.Lerp(cloth, trim, 0.22f);
                    if (y >= 88 && y <= 96) c = trim;
                    if (x >= 60 && x <= 68 && y >= 52 && y <= 88) c = trim;
                }

                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        File.WriteAllBytes(WeaverIconPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(WeaverIconPath, ImportAssetOptions.ForceUpdate);
        TextureImporter imp = AssetImporter.GetAtPath(WeaverIconPath) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.GUI;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(WeaverIconPath);
    }

    private static void UpdateStorageAcceptance(string prefabPath, ResourceType[] extras)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            StorageNode sn = root.GetComponent<StorageNode>();
            if (sn != null && sn.acceptedResources != null)
            {
                List<ResourceType> list = new List<ResourceType>(sn.acceptedResources);
                for (int i = 0; i < extras.Length; i++)
                {
                    if (!list.Contains(extras[i])) list.Add(extras[i]);
                }
                sn.acceptedResources = list.ToArray();
                EditorUtility.SetDirty(sn);
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void RegisterInSceneManagers(BuildingDefinition def)
    {
        if (def == null) return;

        BuildBarHUD bar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (bar != null)
        {
            AddUniqueToSerializedList(bar, "buildings", def);
        }

        SaveGameManager sgm = Object.FindAnyObjectByType<SaveGameManager>();
        if (sgm != null)
        {
            AddUniqueToSerializedList(sgm, "buildingDefinitions", def);
        }

        BuildingPlacer placer = Object.FindAnyObjectByType<BuildingPlacer>();
        if (placer != null)
        {
            AddUniqueToSerializedList(placer, "availableBuildings", def);
        }
    }

    private static void AddUniqueToSerializedList(Object target, string propertyName, Object value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(propertyName);
        if (prop == null || !prop.isArray) return;

        for (int i = 0; i < prop.arraySize; i++)
        {
            if (prop.GetArrayElementAtIndex(i).objectReferenceValue == value) return;
        }

        int idx = prop.arraySize;
        prop.InsertArrayElementAtIndex(idx);
        prop.GetArrayElementAtIndex(idx).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }
}
#endif
