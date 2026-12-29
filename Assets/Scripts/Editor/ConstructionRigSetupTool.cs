using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click editor tool that generates the reusable 1x1x1 unit-normalized
/// Assets/Prefabs/Buildings/ConstructionRig.prefab (FoundationStage + FramingStage)
/// with persistent URP/Lit GPU-instanced materials, and ensures Woodcutter.prefab
/// has WoodcutterCampBuilding attached.
/// </summary>
public static class ConstructionRigSetupTool
{
    private const string PrefabDir = "Assets/Prefabs/Buildings";
    private const string PrefabPath = "Assets/Prefabs/Buildings/ConstructionRig.prefab";
    private const string MatDir = "Assets/Materials/ConstructionRig";

    [MenuItem("Tools/Buildings/Create ConstructionRig Prefab")]
    public static void CreateConstructionRigPrefab()
    {
        EnsureFolder("Assets/Prefabs");
        EnsureFolder(PrefabDir);
        EnsureFolder("Assets/Materials");
        EnsureFolder(MatDir);

        Material timberMat = LoadOrCreateUrpMat($"{MatDir}/MAT_RigTimber.mat", new Color(0.56f, 0.40f, 0.22f), 0.08f);
        Material plankMat  = LoadOrCreateUrpMat($"{MatDir}/MAT_RigPlank.mat",  new Color(0.70f, 0.55f, 0.34f), 0.10f);
        Material padMat    = LoadOrCreateUrpMat($"{MatDir}/MAT_RigDirtPad.mat", new Color(0.42f, 0.35f, 0.25f), 0.04f);
        Material ropeMat   = LoadOrCreateUrpMat($"{MatDir}/MAT_RigRope.mat",   new Color(0.76f, 0.67f, 0.48f), 0.05f);
        Material stoneMat  = LoadOrCreateUrpMat($"{MatDir}/MAT_RigStone.mat",  new Color(0.55f, 0.54f, 0.52f), 0.12f);

        GameObject root = new GameObject("ConstructionRig");
        try
        {
            GameObject foundation = new GameObject("FoundationStage");
            foundation.transform.SetParent(root.transform, false);

            GameObject framing = new GameObject("FramingStage");
            framing.transform.SetParent(root.transform, false);

            // Normalized 1x1x1 unit rig (scaled by ConstructionSite to footprintSize).
            const float hw = 0.54f;
            const float hd = 0.54f;
            const float h = 0.94f;

            // --- Stage 1: Foundation Pad + 4 Corner Stakes + Rope + Logs & Stones ---
            AddPart(foundation.transform, "FoundationPad", new Vector3(0f, 0.01f, 0f), Vector3.zero, new Vector3(1.12f, 0.02f, 1.12f), padMat);

            Vector3[] stakes =
            {
                new Vector3(-0.58f, 0.11f, -0.58f),
                new Vector3( 0.58f, 0.11f, -0.58f),
                new Vector3(-0.58f, 0.11f,  0.58f),
                new Vector3( 0.58f, 0.11f,  0.58f)
            };
            for (int i = 0; i < stakes.Length; i++)
            {
                AddPart(foundation.transform, $"Stake_{i + 1}", stakes[i], Vector3.zero, new Vector3(0.03f, 0.22f, 0.03f), timberMat);
            }

            AddPart(foundation.transform, "RopeFront", new Vector3(0f, 0.17f,  0.58f), Vector3.zero, new Vector3(1.16f, 0.01f, 0.01f), ropeMat);
            AddPart(foundation.transform, "RopeBack",  new Vector3(0f, 0.17f, -0.58f), Vector3.zero, new Vector3(1.16f, 0.01f, 0.01f), ropeMat);
            AddPart(foundation.transform, "RopeLeft",  new Vector3(-0.58f, 0.17f, 0f), Vector3.zero, new Vector3(0.01f, 0.01f, 1.16f), ropeMat);
            AddPart(foundation.transform, "RopeRight", new Vector3( 0.58f, 0.17f, 0f), Vector3.zero, new Vector3(0.01f, 0.01f, 1.16f), ropeMat);

            // Stacked logs
            AddPart(foundation.transform, "LogPile_1", new Vector3(-0.28f, 0.045f, 0.28f), new Vector3(0f, 0f, 90f), new Vector3(0.045f, 0.18f, 0.045f), timberMat, PrimitiveType.Cylinder);
            AddPart(foundation.transform, "LogPile_2", new Vector3(-0.28f, 0.045f, 0.34f), new Vector3(0f, 0f, 90f), new Vector3(0.045f, 0.18f, 0.045f), timberMat, PrimitiveType.Cylinder);
            AddPart(foundation.transform, "LogPile_3", new Vector3(-0.28f, 0.085f, 0.31f), new Vector3(0f, 0f, 90f), new Vector3(0.045f, 0.18f, 0.045f), plankMat, PrimitiveType.Cylinder);

            // Stacked stones
            AddPart(foundation.transform, "StonePile_1", new Vector3(0.24f, 0.05f, 0.30f), new Vector3(0f, 18f, 0f),  new Vector3(0.10f, 0.08f, 0.08f), stoneMat);
            AddPart(foundation.transform, "StonePile_2", new Vector3(0.33f, 0.04f, 0.32f), new Vector3(0f, -22f, 0f), new Vector3(0.09f, 0.06f, 0.08f), stoneMat);
            AddPart(foundation.transform, "StonePile_3", new Vector3(0.28f, 0.10f, 0.31f), new Vector3(0f, 34f, 0f),  new Vector3(0.08f, 0.06f, 0.07f), stoneMat);

            // --- Stage 2: Framing Scaffolding ---
            Vector3[] poles =
            {
                new Vector3(-hw, h * 0.5f, -hd),
                new Vector3( hw, h * 0.5f, -hd),
                new Vector3(-hw, h * 0.5f,  hd),
                new Vector3( hw, h * 0.5f,  hd)
            };
            for (int i = 0; i < poles.Length; i++)
            {
                AddPart(framing.transform, $"Pole_{i + 1}", poles[i], Vector3.zero, new Vector3(0.035f, h, 0.035f), timberMat);
            }

            float[] rails = { h * 0.45f, h * 0.88f };
            for (int r = 0; r < rails.Length; r++)
            {
                float ry = rails[r];
                AddPart(framing.transform, $"RailFront_{r}", new Vector3(0f, ry,  hd), Vector3.zero, new Vector3(hw * 2f + 0.04f, 0.025f, 0.025f), timberMat);
                AddPart(framing.transform, $"RailBack_{r}",  new Vector3(0f, ry, -hd), Vector3.zero, new Vector3(hw * 2f + 0.04f, 0.025f, 0.025f), timberMat);
                AddPart(framing.transform, $"RailLeft_{r}",  new Vector3(-hw, ry, 0f), Vector3.zero, new Vector3(0.025f, 0.025f, hd * 2f + 0.04f), timberMat);
                AddPart(framing.transform, $"RailRight_{r}", new Vector3( hw, ry, 0f), Vector3.zero, new Vector3(0.025f, 0.025f, hd * 2f + 0.04f), timberMat);
            }

            AddPart(framing.transform, "PlankFront", new Vector3(0f, h * 0.48f,  hd + 0.05f), Vector3.zero, new Vector3(hw * 2.04f, 0.02f, 0.12f), plankMat);
            AddPart(framing.transform, "PlankBack",  new Vector3(0f, h * 0.48f, -hd - 0.05f), Vector3.zero, new Vector3(hw * 2.04f, 0.02f, 0.12f), plankMat);

            float diagLen = Mathf.Sqrt((hd * 2f) * (hd * 2f) + (h * 0.82f) * (h * 0.82f));
            float diagAngle = Mathf.Atan2(h * 0.82f, hd * 2f) * Mathf.Rad2Deg;
            AddPart(framing.transform, "BraceL", new Vector3(-hw - 0.01f, h * 0.46f, 0f), new Vector3( diagAngle, 0f, 0f), new Vector3(0.02f, 0.02f, diagLen), timberMat);
            AddPart(framing.transform, "BraceR", new Vector3( hw + 0.01f, h * 0.46f, 0f), new Vector3(-diagAngle, 0f, 0f), new Vector3(0.02f, 0.02f, diagLen), timberMat);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        // Also ensure Woodcutter.prefab has WoodcutterCampBuilding baked on the prefab asset.
        bool wiredWoodcutter = WireWoodcutterPrefab();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[ConstructionRigSetupTool] Saved reusable {PrefabPath} (URP/Lit + GPU Instancing). Woodcutter.prefab wired: {wiredWoodcutter}.");
    }

    private static bool WireWoodcutterPrefab()
    {
        string[] guids = AssetDatabase.FindAssets("Woodcutter t:Prefab", new[] { "Assets/Prefabs" });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!path.EndsWith("Woodcutter.prefab")) continue;

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (prefabRoot.GetComponent<WoodcutterCampBuilding>() == null)
                {
                    prefabRoot.AddComponent<WoodcutterCampBuilding>();
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, path);
                    return true;
                }
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }
        return false;
    }

    private static void AddPart(Transform parent, string name, Vector3 pos, Vector3 euler, Vector3 scale, Material mat, PrimitiveType prim = PrimitiveType.Cube)
    {
        GameObject go = GameObject.CreatePrimitive(prim);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;

        Collider c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);

        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader urp = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (existing != null)
        {
            existing.shader = urp;
            existing.SetColor("_BaseColor", color);
            existing.SetFloat("_Smoothness", smoothness);
            existing.enableInstancing = true;
            EditorUtility.SetDirty(existing);
            return existing;
        }

        Material mat = new Material(urp);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        string parent = path.Substring(0, slash);
        string child = path.Substring(slash + 1);
        AssetDatabase.CreateFolder(parent, child);
    }
}
