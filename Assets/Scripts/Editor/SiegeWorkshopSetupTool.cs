#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click setup tool ([MenuItem("Tools/Combat/Setup Player Siege Workshop & Engines")]) that creates:
/// - Assets/Prefabs/Units/PlayerBatteringRam.prefab (arrow-resistant heavy ram)
/// - Assets/Prefabs/Units/PlayerMangonel.prefab (long-range AoE boulder catapult)
/// - Assets/Prefabs/Buildings/SiegeWorkshop.prefab (Military tab building)
/// - Assets/Data/Buildings/SiegeWorkshop.asset (wired into BuildBarHUD & SaveGameManager)
/// </summary>
public static class SiegeWorkshopSetupTool
{
    private const string RamPrefabPath = "Assets/Prefabs/Units/PlayerBatteringRam.prefab";
    private const string MangonelPrefabPath = "Assets/Prefabs/Units/PlayerMangonel.prefab";
    private const string WorkshopPrefabPath = "Assets/Prefabs/Buildings/SiegeWorkshop.prefab";
    private const string WorkshopAssetPath = "Assets/Data/Buildings/SiegeWorkshop.asset";

    [MenuItem("Tools/Combat/Setup Player Siege Workshop & Engines")]
    public static void SetupSiegeWorkshopAndEngines()
    {
        EnsureFolder("Assets/Prefabs/Units");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");
        EnsureFolder("Assets/Materials/Siege");

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material oakMat = LoadOrCreateMat("Assets/Materials/Siege/M_SiegeOak.mat", urpLit, new Color(0.34f, 0.22f, 0.12f));
        Material darkWoodMat = LoadOrCreateMat("Assets/Materials/Siege/M_SiegeDarkWood.mat", urpLit, new Color(0.22f, 0.14f, 0.08f));
        Material ironMat = LoadOrCreateMat("Assets/Materials/Siege/M_SiegeIron.mat", urpLit, new Color(0.26f, 0.29f, 0.34f), 0.7f, 0.45f);
        Material stoneMat = LoadOrCreateMat("Assets/Materials/Siege/M_SiegeStone.mat", urpLit, new Color(0.50f, 0.52f, 0.54f));
        Material ringMat = LoadOrCreateMat("Assets/Materials/Siege/M_SiegeSelectionRing.mat", Shader.Find("Universal Render Pipeline/Unlit") ?? urpLit, new Color(0.20f, 0.92f, 0.35f, 1f));

        GameObject ramPrefab = BuildBatteringRamPrefab(oakMat, darkWoodMat, ironMat, ringMat);
        GameObject mangonelPrefab = BuildMangonelPrefab(oakMat, darkWoodMat, ironMat, stoneMat, ringMat);
        GameObject workshopPrefab = BuildSiegeWorkshopPrefab(oakMat, darkWoodMat, ironMat, ramPrefab, mangonelPrefab);
        BuildingDefinition workshopDef = CreateOrUpdateWorkshopAsset(workshopPrefab);

        WireIntoSceneManagers(workshopDef);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log("[SiegeWorkshopSetupTool] Created PlayerBatteringRam, PlayerMangonel, SiegeWorkshop prefab & BuildingDefinition, and wired into BuildBarHUD (Military tab) + SaveGameManager!");
    }

    private static GameObject BuildBatteringRamPrefab(Material oak, Material darkWood, Material iron, Material ringMat)
    {
        GameObject root = new GameObject("PlayerBatteringRam");
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 1.0f, 0f);
        col.size = new Vector3(1.9f, 2.0f, 3.2f);

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 1.05f;
        agent.height = 2.1f;
        agent.speed = 2.4f;
        agent.angularSpeed = 160f;

        Health hp = root.AddComponent<Health>();
        hp.baseMaxHealth = 450;
        hp.maxHealth = 450;
        hp.currentHealth = 450;
        hp.SetArmor(6, 12);

        PlayerSiegeUnit siege = root.AddComponent<PlayerSiegeUnit>();
        siege.engineType = SiegeEngineType.BatteringRam;
        siege.health = hp;
        root.AddComponent<SaveableEntity>();

        GameObject vis = new GameObject("Visual");
        vis.transform.SetParent(root.transform, false);

        // Wheeled oak frame + pitched roof canopy
        AddBox(vis.transform, "Chassis", new Vector3(0f, 0.55f, 0f), new Vector3(1.5f, 0.25f, 2.8f), darkWood);
        AddBox(vis.transform, "RoofL", new Vector3(-0.55f, 1.55f, 0f), new Vector3(1.25f, 0.14f, 2.95f), oak, Quaternion.Euler(0f, 0f, 36f));
        AddBox(vis.transform, "RoofR", new Vector3( 0.55f, 1.55f, 0f), new Vector3(1.25f, 0.14f, 2.95f), oak, Quaternion.Euler(0f, 0f, -36f));
        AddBox(vis.transform, "Ridge", new Vector3(0f, 1.95f, 0f), new Vector3(0.22f, 0.22f, 3.0f), iron);

        // 4 iron-rimmed wheels
        Vector3[] wheels = { new Vector3(-0.88f, 0.42f, 0.95f), new Vector3(0.88f, 0.42f, 0.95f), new Vector3(-0.88f, 0.42f, -0.95f), new Vector3(0.88f, 0.42f, -0.95f) };
        for (int i = 0; i < wheels.Length; i++)
        {
            GameObject w = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            w.name = $"Wheel_{i + 1}";
            w.transform.SetParent(vis.transform, false);
            w.transform.localPosition = wheels[i];
            w.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            w.transform.localScale = new Vector3(0.82f, 0.12f, 0.82f);
            Object.DestroyImmediate(w.GetComponent<Collider>());
            w.GetComponent<Renderer>().sharedMaterial = iron;
        }

        // Swinging iron-shod ram beam
        GameObject ramBeam = new GameObject("RamBeam");
        ramBeam.transform.SetParent(vis.transform, false);
        ramBeam.transform.localPosition = new Vector3(0f, 0.95f, 0.2f);
        GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        log.transform.SetParent(ramBeam.transform, false);
        log.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        log.transform.localScale = new Vector3(0.42f, 1.65f, 0.42f);
        Object.DestroyImmediate(log.GetComponent<Collider>());
        log.GetComponent<Renderer>().sharedMaterial = darkWood;
        AddBox(ramBeam.transform, "IronHead", new Vector3(0f, 0f, 1.65f), new Vector3(0.48f, 0.48f, 0.48f), iron);
        siege.animatedPart = ramBeam.transform;

        // Selection ring
        siege.selectionRing = CreateSelectionRing(root.transform, 2.4f, ringMat);

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, RamPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildMangonelPrefab(Material oak, Material darkWood, Material iron, Material stone, Material ringMat)
    {
        GameObject root = new GameObject("PlayerMangonel");
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 1.1f, 0f);
        col.size = new Vector3(2.1f, 2.2f, 2.8f);

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 1.1f;
        agent.height = 2.2f;
        agent.speed = 2.1f;
        agent.angularSpeed = 140f;

        Health hp = root.AddComponent<Health>();
        hp.baseMaxHealth = 240;
        hp.maxHealth = 240;
        hp.currentHealth = 240;
        hp.SetArmor(2, 4);

        PlayerSiegeUnit siege = root.AddComponent<PlayerSiegeUnit>();
        siege.engineType = SiegeEngineType.Mangonel;
        siege.health = hp;
        root.AddComponent<SaveableEntity>();

        GameObject vis = new GameObject("Visual");
        vis.transform.SetParent(root.transform, false);

        // Heavy catapult chassis + upright timber crossbeam
        AddBox(vis.transform, "FrameL", new Vector3(-0.75f, 0.55f, 0f), new Vector3(0.24f, 0.30f, 2.6f), oak);
        AddBox(vis.transform, "FrameR", new Vector3( 0.75f, 0.55f, 0f), new Vector3(0.24f, 0.30f, 2.6f), oak);
        AddBox(vis.transform, "PostL", new Vector3(-0.75f, 1.35f, 0.45f), new Vector3(0.22f, 1.65f, 0.22f), darkWood);
        AddBox(vis.transform, "PostR", new Vector3( 0.75f, 1.35f, 0.45f), new Vector3(0.22f, 1.65f, 0.22f), darkWood);
        AddBox(vis.transform, "Crossbar", new Vector3(0f, 2.05f, 0.45f), new Vector3(1.8f, 0.24f, 0.24f), iron);

        Vector3[] wheels = { new Vector3(-0.98f, 0.44f, 0.85f), new Vector3(0.98f, 0.44f, 0.85f), new Vector3(-0.98f, 0.44f, -0.85f), new Vector3(0.98f, 0.44f, -0.85f) };
        for (int i = 0; i < wheels.Length; i++)
        {
            GameObject w = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            w.name = $"Wheel_{i + 1}";
            w.transform.SetParent(vis.transform, false);
            w.transform.localPosition = wheels[i];
            w.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            w.transform.localScale = new Vector3(0.86f, 0.12f, 0.86f);
            Object.DestroyImmediate(w.GetComponent<Collider>());
            w.GetComponent<Renderer>().sharedMaterial = iron;
        }

        // Pivoting throwing arm + loaded stone boulder
        GameObject armPivot = new GameObject("ThrowingArm");
        armPivot.transform.SetParent(vis.transform, false);
        armPivot.transform.localPosition = new Vector3(0f, 0.65f, 0.35f);
        armPivot.transform.localRotation = Quaternion.Euler(42f, 0f, 0f);
        AddBox(armPivot.transform, "ArmBeam", new Vector3(0f, 1.05f, 0f), new Vector3(0.20f, 2.15f, 0.20f), darkWood);
        AddBox(armPivot.transform, "Cup", new Vector3(0f, 2.10f, -0.15f), new Vector3(0.55f, 0.22f, 0.55f), iron);
        GameObject boulder = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        boulder.transform.SetParent(armPivot.transform, false);
        boulder.transform.localPosition = new Vector3(0f, 2.35f, -0.15f);
        boulder.transform.localScale = Vector3.one * 0.46f;
        Object.DestroyImmediate(boulder.GetComponent<Collider>());
        boulder.GetComponent<Renderer>().sharedMaterial = stone;
        siege.animatedPart = armPivot.transform;

        siege.selectionRing = CreateSelectionRing(root.transform, 2.5f, ringMat);

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, MangonelPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildSiegeWorkshopPrefab(Material oak, Material darkWood, Material iron, GameObject ramPrefab, GameObject mangonelPrefab)
    {
        GameObject root = new GameObject("SiegeWorkshop");
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 1.9f, 0f);
        col.size = new Vector3(5.6f, 3.8f, 5.2f);

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = col.center;
        obs.size = col.size;
        obs.carving = true;

        EntityLevel lvl = root.AddComponent<EntityLevel>();
        lvl.level = 1;
        lvl.maxLevel = 3;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = "Siege Workshop";
        lm.buildingDefinitionName = "Siege Workshop";

        root.AddComponent<SaveableEntity>();

        SiegeWorkshopBuilding sw = root.AddComponent<SiegeWorkshopBuilding>();
        sw.entityLevel = lvl;
        sw.batteringRamPrefab = ramPrefab;
        sw.mangonelPrefab = mangonelPrefab;

        GameObject sp = new GameObject("SpawnPoint");
        sp.transform.SetParent(root.transform, false);
        sp.transform.localPosition = new Vector3(0f, 0f, 4.4f);
        sw.spawnPoint = sp.transform;

        GameObject anchor = new GameObject("RoadAnchor");
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.localPosition = new Vector3(0f, 0f, 3.6f);

        GameObject vis = new GameObject("BuildingVisual");
        vis.transform.SetParent(root.transform, false);

        // Sturdy open-front timber siege workshop barn with crane beam & wheel rack
        AddBox(vis.transform, "Floor", new Vector3(0f, 0.10f, 0f), new Vector3(5.4f, 0.20f, 4.8f), darkWood);
        AddBox(vis.transform, "BackWall", new Vector3(0f, 1.5f, -2.2f), new Vector3(5.2f, 2.8f, 0.35f), oak);
        AddBox(vis.transform, "LeftWall", new Vector3(-2.5f, 1.5f, 0f), new Vector3(0.35f, 2.8f, 4.6f), oak);
        AddBox(vis.transform, "RightWall", new Vector3( 2.5f, 1.5f, 0f), new Vector3(0.35f, 2.8f, 4.6f), oak);
        AddBox(vis.transform, "RoofL", new Vector3(-1.45f, 3.45f, 0f), new Vector3(3.4f, 0.24f, 5.2f), darkWood, Quaternion.Euler(0f, 0f, 24f));
        AddBox(vis.transform, "RoofR", new Vector3( 1.45f, 3.45f, 0f), new Vector3(3.4f, 0.24f, 5.2f), darkWood, Quaternion.Euler(0f, 0f, -24f));
        AddBox(vis.transform, "CraneBeam", new Vector3(0f, 2.75f, 2.2f), new Vector3(0.28f, 0.28f, 2.4f), iron);

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, WorkshopPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static BuildingDefinition CreateOrUpdateWorkshopAsset(GameObject workshopPrefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(WorkshopAssetPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, WorkshopAssetPath);
        }

        def.buildingName = "Siege Workshop";
        def.category = BuildingCategory.Military;
        def.description = "Constructs heavy Battering Rams (450 HP, anti-wall) and Mangonel Catapults (24m AoE boulder siege).";
        def.woodCost = 14;
        def.stoneCost = 10;
        def.planksCost = 6;
        def.ironCost = 0;
        def.ironIngotCost = 2;
        def.footprintSize = new Vector3(5.6f, 3.8f, 5.2f);
        def.prefab = workshopPrefab;
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireIntoSceneManagers(BuildingDefinition workshopDef)
    {
        BuildBarHUD bar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (bar != null && bar.buildings != null && !bar.buildings.Contains(workshopDef))
        {
            bar.buildings.Add(workshopDef);
            EditorUtility.SetDirty(bar);
        }

        SaveGameManager saveMgr = Object.FindAnyObjectByType<SaveGameManager>();
        if (saveMgr != null && saveMgr.buildingDefinitions != null && !saveMgr.buildingDefinitions.Contains(workshopDef))
        {
            saveMgr.buildingDefinitions.Add(workshopDef);
            EditorUtility.SetDirty(saveMgr);
        }
    }

    private static GameObject CreateSelectionRing(Transform parent, float diameter, Material mat)
    {
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "SelectionRing";
        ring.transform.SetParent(parent, false);
        ring.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        ring.transform.localScale = new Vector3(diameter, 0.02f, diameter);
        Object.DestroyImmediate(ring.GetComponent<Collider>());
        ring.GetComponent<Renderer>().sharedMaterial = mat;
        ring.SetActive(false);
        return ring;
    }

    private static void AddBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name;
        b.transform.SetParent(parent, false);
        b.transform.localPosition = pos;
        b.transform.localRotation = rot ?? Quaternion.identity;
        b.transform.localScale = scale;
        Object.DestroyImmediate(b.GetComponent<Collider>());
        if (mat != null) b.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Material LoadOrCreateMat(string path, Shader shader, Color col, float metallic = 0f, float smoothness = 0.22f)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader) { color = col, enableInstancing = true };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string[] parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }
}
#endif
