#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click idempotent Editor tool ([MenuItem("Tools/Buildings/Apply Tannery 3D Model")])
/// that configures matte URP/Lit GPU-Instanced PBR textures (Smoothness 0.16, <=1024px)
/// and applies Assets/Buildings/tannery/tannery.fbx onto TailorTannery.prefab with
/// bottom-center pivot flush on terrain (Y=0) and BuildingBuildRevealURP compatibility.
/// </summary>
public static class TanneryModelSwapTool
{
    private const string TanneryDir = "Assets/Buildings/tannery";
    private const string TanneryFbxPath = TanneryDir + "/tannery.fbx";
    private const string AlbedoPath = TanneryDir + "/Tannery_Albedo.png";
    private const string NormalPath = TanneryDir + "/Tannery_Normal.png";
    private const string MatDir = "Assets/Materials/Buildings/MeshyBatch";
    private const string MatPath = MatDir + "/M_tannery_URP.mat";
    private const string PrefabPath = "Assets/Prefabs/Buildings/TailorTannery.prefab";
    private static readonly Vector3 TargetFootprint = new Vector3(4.6f, 3.6f, 4.4f);

    [MenuItem("Tools/Buildings/Apply Tannery 3D Model")]
    public static void ApplyTanneryModel()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[TanneryModelSwapTool] Exit Play Mode before applying the Tannery model.");
            return;
        }

        AssetDatabase.Refresh();

        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(TanneryFbxPath);
        if (fbx == null)
        {
            Debug.LogError($"[TanneryModelSwapTool] Missing Tannery FBX at {TanneryFbxPath}.");
            return;
        }

        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder(MatDir);

        ConfigureTexture(AlbedoPath, isNormal: false);
        ConfigureTexture(NormalPath, isNormal: true);

        Material mat = BuildOrUpdateMaterial();

        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
        {
            Debug.LogError($"[TanneryModelSwapTool] Missing prefab at {PrefabPath}.");
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            RemoveOldVisualChildren(root.transform);

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(root.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;
            visualRoot.transform.localScale = Vector3.one;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(fbx, visualRoot.transform);
            inst.name = "tannery";

            foreach (Collider col in inst.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(col);
            }

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                rends[i].sharedMaterial = mat;
            }

            // Normalize scale to TargetFootprint and seat bottom-center flush at Y=0.
            Bounds rawBounds = ComputeCombinedBounds(inst);
            if (rawBounds.size.x > 0.001f && rawBounds.size.y > 0.001f && rawBounds.size.z > 0.001f)
            {
                float sx = TargetFootprint.x / rawBounds.size.x;
                float sy = TargetFootprint.y / rawBounds.size.y;
                float sz = TargetFootprint.z / rawBounds.size.z;
                float scale = Mathf.Min(sx, Mathf.Min(sy, sz));
                inst.transform.localScale = inst.transform.localScale * scale;

                Bounds fitted = ComputeCombinedBounds(inst);
                inst.transform.localPosition -= new Vector3(fitted.center.x, fitted.min.y, fitted.center.z);
            }

            // Sync BoxCollider & carving NavMeshObstacle to fitted bounds.
            Bounds finalBounds = ComputeCombinedBounds(visualRoot);
            if (finalBounds.size.sqrMagnitude > 0.01f)
            {
                BoxCollider box = root.GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.center = new Vector3(0f, finalBounds.size.y * 0.5f, 0f);
                    box.size = new Vector3(
                        Mathf.Max(2.2f, finalBounds.size.x * 0.94f),
                        Mathf.Max(1.8f, finalBounds.size.y),
                        Mathf.Max(2.2f, finalBounds.size.z * 0.94f));
                }

                NavMeshObstacle obs = root.GetComponent<NavMeshObstacle>();
                if (obs != null)
                {
                    obs.center = new Vector3(0f, finalBounds.size.y * 0.5f, 0f);
                    obs.size = new Vector3(
                        Mathf.Max(2.0f, finalBounds.size.x * 0.88f),
                        Mathf.Max(1.8f, finalBounds.size.y),
                        Mathf.Max(2.0f, finalBounds.size.z * 0.88f));
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.SaveAssets();
        BuildingIconGenerator.GenerateAllBuildingIcons();
        Debug.Log("[TanneryModelSwapTool] Applied Tannery 3D model (URP/Lit matte Smoothness 0.16, GPU Instancing, Y=0 grounded, BuildReveal compatible) to TailorTannery.prefab.");
    }

    private static Material BuildOrUpdateMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, MatPath);
        }

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(AlbedoPath);
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);

        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
        }
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.85f);
        }

        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Metallic", 0.04f);
        mat.SetFloat("_Smoothness", 0.16f);
        mat.DisableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", Color.black);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureTexture(string assetPath, bool isNormal)
    {
        if (!File.Exists(assetPath)) return;
        TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (ti == null) return;

        bool dirty = false;
        TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
        if (ti.sRGBTexture != !isNormal) { ti.sRGBTexture = !isNormal; dirty = true; }
        if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
        if (dirty) ti.SaveAndReimport();
    }

    private static void RemoveOldVisualChildren(Transform root)
    {
        for (int i = root.childCount - 1; i >= 0; i--)
        {
            Transform child = root.GetChild(i);
            string n = child.name;
            if (n.StartsWith("WorkSpot") || n == "RoadAnchor" || n == "ChimneyAnchor" || n == "GarrisonAnchor" ||
                n.Contains("Light") || n.StartsWith("FX_") || n == "__FoundationSkirt")
            {
                continue;
            }
            Object.DestroyImmediate(child.gameObject);
        }
    }

    private static Bounds ComputeCombinedBounds(GameObject go)
    {
        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool hasAny = false;
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] is MeshRenderer || rends[i] is SkinnedMeshRenderer)
            {
                if (!hasAny) { b = rends[i].bounds; hasAny = true; }
                else b.Encapsulate(rends[i].bounds);
            }
        }
        return b;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string leaf = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
#endif
