using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Builds Assets/Prefabs/Enemies/BatteringRam.prefab — a medieval wheeled roofed
/// siege ram with iron-capped timber beam, 4 spinning wooden wheels, high HP/armor,
/// and EnemyUnit siege AI targeting Wooden Gates and Palisade/Stone Walls — and
/// wires it onto GameManager's RaidManager.
/// </summary>
public static class BatteringRamSetupTool
{
    private const string RamPrefabFolder = "Assets/Prefabs/Enemies";
    private const string RamPrefabPath = RamPrefabFolder + "/BatteringRam.prefab";
    private const string MatFolder = "Assets/Materials/Enemies";

    [MenuItem("Tools/MedievalSimulator/Setup Siege Battering Ram")]
    public static void SetupBatteringRam()
    {
        EnsureFolder(RamPrefabFolder);
        EnsureFolder(MatFolder);

        Material darkOakMat = LoadOrCreateUrpMat($"{MatFolder}/M_RamDarkOak.mat", new Color(0.28f, 0.18f, 0.11f), 0.12f, 0.0f);
        Material plankMat = LoadOrCreateUrpMat($"{MatFolder}/M_RamPlanks.mat", new Color(0.42f, 0.29f, 0.17f), 0.14f, 0.0f);
        Material ironMat = LoadOrCreateUrpMat($"{MatFolder}/M_RamIron.mat", new Color(0.22f, 0.23f, 0.26f), 0.62f, 0.85f);
        Material crimsonMat = LoadOrCreateUrpMat($"{MatFolder}/M_RamBanner.mat", new Color(0.54f, 0.09f, 0.09f), 0.10f, 0.0f);

        GameObject ramPrefab = BuildBatteringRamPrefab(darkOakMat, plankMat, ironMat, crimsonMat);

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            RaidManager raidMgr = gm.GetComponent<RaidManager>();
            if (raidMgr != null)
            {
                raidMgr.batteringRamPrefab = ramPrefab;
                EditorUtility.SetDirty(raidMgr);
                EditorUtility.SetDirty(gm);
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[BatteringRamSetupTool] Built BatteringRam.prefab and wired it into RaidManager.");
    }

    private static GameObject BuildBatteringRamPrefab(Material darkOakMat, Material plankMat, Material ironMat, Material crimsonMat)
    {
        GameObject root = new GameObject("BatteringRam");
        try
        {
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.15f, 0f);
            col.size = new Vector3(1.85f, 2.2f, 3.3f);

            NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.85f;
            agent.height = 2.2f;
            agent.baseOffset = 0f;
            agent.speed = 1.65f;
            agent.angularSpeed = 140f;
            agent.acceleration = 4f;
            agent.stoppingDistance = 1.2f;
            agent.autoBraking = true;

            Health health = root.AddComponent<Health>();
            health.baseMaxHealth = 260;
            health.maxHealth = 260;
            health.currentHealth = 260;
            health.defense = 6;
            health.enablePassiveRegen = false;
            health.destroyOnDeath = false;

            GameObject visual = new GameObject("RamVisual");
            visual.transform.SetParent(root.transform, false);

            // Heavy lower carriage rails & axles.
            CreatePart(visual.transform, "RailLeft", PrimitiveType.Cube, new Vector3(-0.72f, 0.55f, 0f), Vector3.zero, new Vector3(0.18f, 0.20f, 2.95f), darkOakMat);
            CreatePart(visual.transform, "RailRight", PrimitiveType.Cube, new Vector3(0.72f, 0.55f, 0f), Vector3.zero, new Vector3(0.18f, 0.20f, 2.95f), darkOakMat);
            CreatePart(visual.transform, "AxleFront", PrimitiveType.Cylinder, new Vector3(0f, 0.42f, 0.95f), new Vector3(0f, 0f, 90f), new Vector3(0.14f, 0.92f, 0.14f), ironMat);
            CreatePart(visual.transform, "AxleRear", PrimitiveType.Cylinder, new Vector3(0f, 0.42f, -0.95f), new Vector3(0f, 0f, 90f), new Vector3(0.14f, 0.92f, 0.14f), ironMat);

            // 4 large wooden wheels with iron rims.
            Vector3[] wheelPositions =
            {
                new Vector3(-0.90f, 0.42f,  0.95f),
                new Vector3( 0.90f, 0.42f,  0.95f),
                new Vector3(-0.90f, 0.42f, -0.95f),
                new Vector3( 0.90f, 0.42f, -0.95f)
            };
            Transform[] wheels = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject wheelRoot = new GameObject($"Wheel_{i + 1}");
                wheelRoot.transform.SetParent(visual.transform, false);
                wheelRoot.transform.localPosition = wheelPositions[i];

                CreatePart(wheelRoot.transform, "Rim", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.84f, 0.10f, 0.84f), darkOakMat);
                CreatePart(wheelRoot.transform, "Hub", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.24f, 0.14f, 0.24f), ironMat);
                CreatePart(wheelRoot.transform, "SpokeA", PrimitiveType.Cube, Vector3.zero, Vector3.zero, new Vector3(0.12f, 0.78f, 0.09f), plankMat);
                CreatePart(wheelRoot.transform, "SpokeB", PrimitiveType.Cube, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.12f, 0.78f, 0.09f), plankMat);
                wheels[i] = wheelRoot.transform;
            }

            // A-frame protective timber roof & side shields (against arrows).
            CreatePart(visual.transform, "PostFL", PrimitiveType.Cube, new Vector3(-0.72f, 1.25f, 1.15f), new Vector3(0f, 0f, -14f), new Vector3(0.15f, 1.45f, 0.15f), darkOakMat);
            CreatePart(visual.transform, "PostFR", PrimitiveType.Cube, new Vector3( 0.72f, 1.25f, 1.15f), new Vector3(0f, 0f,  14f), new Vector3(0.15f, 1.45f, 0.15f), darkOakMat);
            CreatePart(visual.transform, "PostRL", PrimitiveType.Cube, new Vector3(-0.72f, 1.25f, -1.15f), new Vector3(0f, 0f, -14f), new Vector3(0.15f, 1.45f, 0.15f), darkOakMat);
            CreatePart(visual.transform, "PostRR", PrimitiveType.Cube, new Vector3( 0.72f, 1.25f, -1.15f), new Vector3(0f, 0f,  14f), new Vector3(0.15f, 1.45f, 0.15f), darkOakMat);

            CreatePart(visual.transform, "RoofSlopeL", PrimitiveType.Cube, new Vector3(-0.48f, 1.65f, 0f), new Vector3(0f, 0f,  36f), new Vector3(1.25f, 0.12f, 2.85f), plankMat);
            CreatePart(visual.transform, "RoofSlopeR", PrimitiveType.Cube, new Vector3( 0.48f, 1.65f, 0f), new Vector3(0f, 0f, -36f), new Vector3(1.25f, 0.12f, 2.85f), plankMat);
            CreatePart(visual.transform, "RidgeBeam", PrimitiveType.Cube, new Vector3(0f, 2.02f, 0f), Vector3.zero, new Vector3(0.22f, 0.22f, 2.95f), darkOakMat);
            CreatePart(visual.transform, "WarPennant", PrimitiveType.Cube, new Vector3(0f, 2.25f, -1.15f), Vector3.zero, new Vector3(0.06f, 0.55f, 0.70f), crimsonMat);

            // Suspended iron-capped timber Ram Beam (animated on strike).
            GameObject ramBeam = new GameObject("RamBeam");
            ramBeam.transform.SetParent(visual.transform, false);
            ramBeam.transform.localPosition = new Vector3(0f, 1.05f, 0.25f);

            CreatePart(ramBeam.transform, "LogShaft", PrimitiveType.Cylinder, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.42f, 1.65f, 0.42f), darkOakMat);
            CreatePart(ramBeam.transform, "IronHead", PrimitiveType.Cube, new Vector3(0f, 0f, 1.65f), Vector3.zero, new Vector3(0.50f, 0.48f, 0.46f), ironMat);
            CreatePart(ramBeam.transform, "IronBandF", PrimitiveType.Cylinder, new Vector3(0f, 0f, 1.15f), new Vector3(90f, 0f, 0f), new Vector3(0.45f, 0.10f, 0.45f), ironMat);
            CreatePart(ramBeam.transform, "IronBandR", PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.95f), new Vector3(90f, 0f, 0f), new Vector3(0.45f, 0.10f, 0.45f), ironMat);

            EnemyUnit enemy = root.AddComponent<EnemyUnit>();
            enemy.health = health;
            enemy.isSiegeRam = true;
            enemy.attackDamage = 14;
            enemy.structureDamage = 48;
            enemy.attackRange = 2.6f;
            enemy.attackCooldown = 2.2f;
            enemy.aggroRadius = 10f;
            enemy.defenseBreachRadius = 8f;
            enemy.ramBeamVisual = ramBeam.transform;
            enemy.ramWheels = wheels;

            return PrefabUtility.SaveAsPrefabAsset(root, RamPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void CreatePart(Transform parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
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
