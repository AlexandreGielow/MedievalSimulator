using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Builds a reusable sculpted URP TreeStump prefab (bark body, flared roots,
/// fresh-cut pale heartwood top with inner growth ring, and scattered wood chips)
/// and wires it onto all HarvestableTree instances in the scene and TreeSapling.prefab.
/// </summary>
public static class TreeFellingSetupTool
{
    private const string StumpPrefabPath = "Assets/Prefabs/World/TreeStump.prefab";
    private const string SaplingPrefabPath = "Assets/Prefabs/Buildings/TreeSapling.prefab";
    private const string CutWoodMatPath = "Assets/Materials/M_FreshCutWood.mat";
    private const string HeartwoodRingMatPath = "Assets/Materials/M_FreshCutHeartwood.mat";

    [MenuItem("Tools/MedievalSimulator/Setup Falling Trees & Stumps")]
    public static void SetupFallingTreesAndStumps()
    {
        EnsureFolder("Assets/Prefabs/World");
        EnsureFolder("Assets/Materials");

        Material defaultBarkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Realistic Tree/Source/Materials/URP/Bark/Ash_Bark.mat");
        if (defaultBarkMat == null)
        {
            defaultBarkMat = LoadOrCreateUrpMat("Assets/Materials/M_StumpBarkFallback.mat", new Color(0.32f, 0.22f, 0.14f), 0.08f);
        }

        Material cutWoodMat = LoadOrCreateUrpMat(CutWoodMatPath, new Color(0.79f, 0.64f, 0.42f), 0.14f);
        Material heartwoodMat = LoadOrCreateUrpMat(HeartwoodRingMatPath, new Color(0.58f, 0.41f, 0.24f), 0.12f);

        GameObject stumpPrefab = BuildTreeStumpPrefab(defaultBarkMat, cutWoodMat, heartwoodMat);

        // Wire onto all HarvestableTree instances in the active scene.
        HarvestableTree[] sceneTrees = UnityEngine.Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include);
        int wiredSceneCount = 0;
        for (int i = 0; i < sceneTrees.Length; i++)
        {
            HarvestableTree tree = sceneTrees[i];
            if (tree == null) continue;
            tree.stumpPrefab = stumpPrefab;
            EditorUtility.SetDirty(tree);
            wiredSceneCount++;
        }

        // Also wire onto TreeSapling.prefab so player-planted trees fall & swap to stumps when mature and chopped.
        bool wiredSapling = false;
        GameObject saplingAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SaplingPrefabPath);
        if (saplingAsset != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(SaplingPrefabPath))
            {
                HarvestableTree saplingTree = scope.prefabContentsRoot.GetComponent<HarvestableTree>();
                if (saplingTree != null)
                {
                    saplingTree.stumpPrefab = stumpPrefab;
                    wiredSapling = true;
                }
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[TreeFellingSetupTool] Created '{StumpPrefabPath}', wired {wiredSceneCount} scene tree(s), sapling prefab wired: {wiredSapling}.");
    }

    private static GameObject BuildTreeStumpPrefab(Material barkMat, Material cutWoodMat, Material heartwoodMat)
    {
        GameObject root = new GameObject("TreeStump");
        try
        {
            // Main bark cylinder trunk base (sunk slightly below Y=0 so it never floats on slopes).
            AddPart(root.transform, "BarkBody", PrimitiveType.Cylinder,
                new Vector3(0f, 0.26f, 0f), Vector3.zero, new Vector3(0.74f, 0.30f, 0.74f), barkMat);

            // Slightly wider lower bark collar.
            AddPart(root.transform, "BarkCollar", PrimitiveType.Cylinder,
                new Vector3(0f, 0.10f, 0f), Vector3.zero, new Vector3(0.86f, 0.14f, 0.86f), barkMat);

            // Freshly chopped pale cut wood top cap + darker inner heartwood ring.
            AddPart(root.transform, "CutTop", PrimitiveType.Cylinder,
                new Vector3(0f, 0.556f, 0f), Vector3.zero, new Vector3(0.68f, 0.012f, 0.68f), cutWoodMat);
            AddPart(root.transform, "CutRing", PrimitiveType.Cylinder,
                new Vector3(0f, 0.564f, 0f), Vector3.zero, new Vector3(0.36f, 0.008f, 0.36f), heartwoodMat);

            // Axe notch bevel accent on one edge of the cut top.
            AddPart(root.transform, "CutNotch", PrimitiveType.Cube,
                new Vector3(0.24f, 0.52f, 0f), new Vector3(0f, 0f, -22f), new Vector3(0.24f, 0.07f, 0.42f), cutWoodMat);

            // 5 buttress root flares hugging the terrain around the base.
            for (int i = 0; i < 5; i++)
            {
                float angleDeg = i * 72f + (i % 2 == 0 ? 12f : -8f);
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad) * 0.36f, 0.12f, Mathf.Sin(rad) * 0.36f);
                Quaternion rot = Quaternion.LookRotation(new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)), Vector3.up)
                    * Quaternion.Euler(28f, 0f, 0f);
                AddPart(root.transform, $"RootFlare_{i + 1}", PrimitiveType.Cube,
                    pos, rot.eulerAngles, new Vector3(0.22f, 0.24f, 0.46f), barkMat);
            }

            // Scattered fresh wood splinters around the base.
            AddPart(root.transform, "Splinter_1", PrimitiveType.Cube,
                new Vector3(0.56f, 0.05f, 0.24f), new Vector3(4f, 34f, 8f), new Vector3(0.18f, 0.04f, 0.08f), cutWoodMat);
            AddPart(root.transform, "Splinter_2", PrimitiveType.Cube,
                new Vector3(-0.48f, 0.05f, 0.38f), new Vector3(-6f, 118f, 5f), new Vector3(0.14f, 0.035f, 0.07f), cutWoodMat);
            AddPart(root.transform, "Splinter_3", PrimitiveType.Cube,
                new Vector3(0.18f, 0.05f, -0.58f), new Vector3(3f, 215f, -7f), new Vector3(0.16f, 0.04f, 0.075f), cutWoodMat);

            return PrefabUtility.SaveAsPrefabAsset(root, StumpPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness)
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
        mat.SetFloat("_Metallic", 0f);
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
