#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Creates modular 90-degree and 45-degree Wall Corner prefabs & BuildingDefinitions
/// for both Palisade and Stone Walls with exact 2.0m snap-port geometry so straight walls
/// and custom 3D corner models snap flush at mandatory 45-degree / 90-degree angles.
/// </summary>
public static class WallCornerSetupTool
{
    private const float ArmLength = 2.0f;

    [MenuItem("Tools/Medieval Simulator/Setup 90° & 45° Wall Corners")]
    public static void SetupWallCorners()
    {
        Material palisadeMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Buildings/M_DarkTimber.mat");
        Material stoneMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Buildings/M_StoneWallAshlar.mat");
        if (palisadeMat == null) palisadeMat = CreateFallbackMat(new Color(0.45f, 0.31f, 0.18f));
        if (stoneMat == null) stoneMat = CreateFallbackMat(new Color(0.56f, 0.55f, 0.53f));

        BuildingDefinition palisade90 = CreateOrUpdateCorner(
            prefabPath: "Assets/Prefabs/Buildings/PalisadeCorner90.prefab",
            defPath: "Assets/Data/Buildings/PalisadeCorner90.asset",
            buildingName: "Palisade Corner 90°",
            description: "90° wooden palisade corner piece (2W 1P). Snaps flush to Palisade walls at mandatory 45°/90° angles.",
            cornerAngle: 90,
            isStone: false,
            mat: palisadeMat);

        BuildingDefinition palisade45 = CreateOrUpdateCorner(
            prefabPath: "Assets/Prefabs/Buildings/PalisadeCorner45.prefab",
            defPath: "Assets/Data/Buildings/PalisadeCorner45.asset",
            buildingName: "Palisade Corner 45°",
            description: "45° wooden palisade corner piece (2W 1P). Snaps flush to Palisade walls at mandatory 45°/90° angles.",
            cornerAngle: 45,
            isStone: false,
            mat: palisadeMat);

        BuildingDefinition stone90 = CreateOrUpdateCorner(
            prefabPath: "Assets/Prefabs/Buildings/StoneCorner90.prefab",
            defPath: "Assets/Data/Buildings/StoneCorner90.asset",
            buildingName: "Stone Corner 90°",
            description: "90° stone battlement corner piece (4CS). Snaps flush to Stone Walls at mandatory 45°/90° angles.",
            cornerAngle: 90,
            isStone: true,
            mat: stoneMat);

        BuildingDefinition stone45 = CreateOrUpdateCorner(
            prefabPath: "Assets/Prefabs/Buildings/StoneCorner45.prefab",
            defPath: "Assets/Data/Buildings/StoneCorner45.asset",
            buildingName: "Stone Corner 45°",
            description: "45° stone battlement corner piece (4CS). Snaps flush to Stone Walls at mandatory 45°/90° angles.",
            cornerAngle: 45,
            isStone: true,
            mat: stoneMat);

        BuildingDefinition[] created = { palisade90, palisade45, stone90, stone45 };

        BuildBarHUD bar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (bar != null && bar.buildings != null)
        {
            for (int i = 0; i < created.Length; i++)
            {
                if (created[i] != null && !bar.buildings.Contains(created[i]))
                {
                    bar.buildings.Add(created[i]);
                }
            }
            EditorUtility.SetDirty(bar);
        }

        SaveGameManager sgm = Object.FindAnyObjectByType<SaveGameManager>();
        if (sgm != null && sgm.buildingDefinitions != null)
        {
            for (int i = 0; i < created.Length; i++)
            {
                if (created[i] != null && !sgm.buildingDefinitions.Contains(created[i]))
                {
                    sgm.buildingDefinitions.Add(created[i]);
                }
            }
            EditorUtility.SetDirty(sgm);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log("[WallCornerSetupTool] Upgraded PalisadeCorner90, PalisadeCorner45, StoneCorner90, StoneCorner45 with Meshy wall geometry, flush corner posts, and BuildingDefinitions.");
    }

    private static BuildingDefinition CreateOrUpdateCorner(
        string prefabPath,
        string defPath,
        string buildingName,
        string description,
        int cornerAngle,
        bool isStone,
        Material mat)
    {
        float height = isStone ? 3.8f : 3.2f;
        float thickness = isStone ? 1.35f : 1.15f;

        GameObject root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(prefabPath));

        EntityLevel lvl = root.AddComponent<EntityLevel>();
        lvl.level = 1;
        lvl.maxLevel = 3;

        DefensiveStructure ds = root.AddComponent<DefensiveStructure>();
        ds.defenseType = DefenseType.Wall;
        ds.wallCornerAngle = cornerAngle;
        ds.cornerArmLength = ArmLength;
        ds.supportsWallBattlement = isStone;
        ds.healthPerLevel = isStone ? new[] { 260, 460, 720 } : new[] { 100, 200, 350 };
        ds.maxHealth = ds.healthPerLevel[0];
        ds.currentHealth = ds.maxHealth;

        LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
        lm.displayName = buildingName;
        lm.buildingDefinitionName = buildingName;
        lm.isPlacedBuilding = true;
        lm.entityLevel = lvl;

        root.AddComponent<SaveableEntity>();

        // Compact central collider & carving NavMeshObstacle that stays clear of adjacent snapped walls.
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, height * 0.5f, 0f);
        box.size = new Vector3(2.0f, height, 2.0f);

        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box.center;
        obs.size = new Vector3(1.9f, height, 1.9f);
        obs.carving = true;

        // Pivot convention: (0,0,0) at corner joint bottom.
        //   Port A: (-2.0, 0, 0) facing -X
        //   Port B (90°): (0, 0, +2.0) facing +Z
        //   Port B (45°): (+1.414, 0, +1.414) facing (+0.707, 0, +0.707)
        GameObject visual = new GameObject("BuildingVisual");
        visual.transform.SetParent(root.transform, false);

        string meshyFolder = isStone ? "stone_wall" : "palisade_wall";
        GameObject meshyFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Buildings/{meshyFolder}/{meshyFolder}.fbx");
        Material meshyMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Buildings/MeshyBatch/M_{meshyFolder}.mat") ?? mat;

        Vector3 dirB = cornerAngle == 90
            ? Vector3.forward
            : new Vector3(0.70710678f, 0f, 0.70710678f);
        float yawB = cornerAngle == 90 ? -90f : -45f;

        if (meshyFbx != null)
        {
            // Fit two matching Meshy wall arms meeting solidly at the corner post (each slightly past 0 to eliminate wedge gaps).
            float armSpan = ArmLength + 0.36f;
            Vector3 armTarget = new Vector3(armSpan, height, thickness);

            SpawnFittedWallArm(visual.transform, "ArmA", meshyFbx, meshyMat,
                new Vector3(-ArmLength * 0.5f + 0.14f, 0f, 0f), Quaternion.identity, armTarget);

            SpawnFittedWallArm(visual.transform, "ArmB", meshyFbx, meshyMat,
                dirB * (ArmLength * 0.5f - 0.14f), Quaternion.Euler(0f, yawB, 0f), armTarget);
        }
        else
        {
            AddPart(visual.transform, "CornerPost",
                new Vector3(0f, height * 0.52f, 0f),
                Quaternion.identity,
                new Vector3(thickness * 1.15f, height * 1.04f, thickness * 1.15f),
                mat);
            AddPart(visual.transform, "ArmA",
                new Vector3(-ArmLength * 0.5f, height * 0.5f, 0f),
                Quaternion.identity,
                new Vector3(ArmLength, height, thickness),
                mat);
            AddPart(visual.transform, "ArmB",
                dirB * (ArmLength * 0.5f) + Vector3.up * (height * 0.5f),
                Quaternion.Euler(0f, yawB, 0f),
                new Vector3(ArmLength, height, thickness),
                mat);
        }

        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);

        GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(defPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, defPath);
        }

        def.buildingName = buildingName;
        def.category = BuildingCategory.Defense;
        def.description = description;
        def.prefab = savedPrefab;
        def.woodCost = isStone ? 0 : 2;
        def.planksCost = isStone ? 0 : 1;
        def.stoneCost = 0;
        def.ironCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = isStone ? 4 : 0;
        def.goldCost = 0;
        def.footprintSize = new Vector3(2.0f, height, 2.0f);
        def.maxLevel = 3;
        def.requiredKeepLevel = isStone ? 2 : 1;
        def.requiredTechId = isStone ? "stone_masonry" : string.Empty;
        EditorUtility.SetDirty(def);

        return def;
    }

    private static void SpawnFittedWallArm(Transform parent, string name, GameObject fbxAsset, Material mat, Vector3 localPos, Quaternion localRot, Vector3 targetSize)
    {
        GameObject holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPos;
        holder.transform.localRotation = localRot;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, holder.transform);
        if (inst == null) inst = Object.Instantiate(fbxAsset, holder.transform);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = fbxAsset.transform.localScale;

        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (mat != null)
        {
            for (int i = 0; i < rends.Length; i++) rends[i].sharedMaterial = mat;
        }

        if (rends.Length == 0) return;

        // Measure in local space of holder (temporarily zero parent rotation/position by using world bounds on unrotated inst).
        holder.transform.localPosition = Vector3.zero;
        holder.transform.localRotation = Quaternion.identity;

        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

        // Ensure longest horizontal axis is along local X (wall length).
        if (b.size.z > b.size.x * 1.15f)
        {
            inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        }

        if (b.size.x > 0.001f && b.size.y > 0.001f && b.size.z > 0.001f)
        {
            float sx = targetSize.x / b.size.x;
            float sy = targetSize.y / b.size.y;
            float sz = targetSize.z / b.size.z;
            inst.transform.localScale = new Vector3(
                inst.transform.localScale.x * sx,
                inst.transform.localScale.y * sy,
                inst.transform.localScale.z * sz);

            b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        }

        holder.transform.localPosition = localPos;
        holder.transform.localRotation = localRot;
    }

    private static void AddPart(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = pos;
        part.transform.localRotation = rot;
        part.transform.localScale = scale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Material CreateFallbackMat(Color color)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(lit);
        mat.SetColor("_BaseColor", color);
        return mat;
    }
}
#endif
