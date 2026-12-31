#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Replaces BerryBush.prefab and all Food Berry Bush HarvestableNodes in SampleScene.unity
/// with the new Meshy Blueberry Bush 3D model using URP/Lit + GPU Instancing.
/// </summary>
public static class BlueberryBushSwapTool
{
    private const string BushDir = "Assets/Models/Foliage/BlueberryBush/Meshy_AI_Blueberry_20261205_texture_fbx";
    private const string BushBase = "Meshy_AI_Blueberry_20261205_texture";
    private const string MatPath = "Assets/Materials/M_BlueberryBush_URP.mat";
    private const string BerryPrefabPath = "Assets/Prefabs/World/BerryBush.prefab";

    [MenuItem("Tools/World/Replace Berry Bushes with Blueberry Bush")]
    public static void ReplaceAllBerryBushes()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[BlueberryBushSwapTool] Exit Play Mode first so scene changes can be saved!");
            return;
        }

        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{BushDir}/{BushBase}.fbx");
        if (fbx == null)
        {
            Debug.LogError($"[BlueberryBushSwapTool] Could not find Blueberry FBX at {BushDir}/{BushBase}.fbx");
            return;
        }

        Material mat = BuildBushMaterial();

        // 1. Update BerryBush.prefab
        int updatedPrefabs = 0;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(BerryPrefabPath) != null)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(BerryPrefabPath);
            try
            {
                ReplaceBushVisual(prefabRoot, fbx, mat, targetWidth: 1.85f, yaw: 0f, groundToTerrain: false);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, BerryPrefabPath);
                updatedPrefabs++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        // 2. Update all Food Berry Bush HarvestableNodes in the active scene
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updatedScene = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode node = nodes[i];
            if (node == null || node.resourceType != ResourceType.Food) continue;
            if (node.GetComponent<LandmarkInfo>() != null || node.GetComponent<FarmFieldPlot>() != null) continue;

            Undo.RegisterCompleteObjectUndo(node.gameObject, "Replace Berry Bush");
            Vector3 pos = node.transform.position;
            float hash = Mathf.Abs(Mathf.Sin(pos.x * 14.37f + pos.z * 71.91f + i * 2.13f));
            float width = Mathf.Lerp(1.65f, 2.15f, hash);
            float yaw = Mathf.Repeat(hash * 360f * 5.7f, 360f);

            ReplaceBushVisual(node.gameObject, fbx, mat, width, yaw, groundToTerrain: true);
            EditorUtility.SetDirty(node.gameObject);
            updatedScene++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log($"[BlueberryBushSwapTool] Replaced {updatedPrefabs} prefab(s) and {updatedScene} scene Berry Bush(es) with Meshy Blueberry Bush (URP/Lit + GPU Instancing) and saved SampleScene.unity.");
    }

    private static void ReplaceBushVisual(GameObject root, GameObject fbx, Material mat, float targetWidth, float yaw, bool groundToTerrain)
    {
        root.transform.localScale = Vector3.one;
        Vector3 rootPos = root.transform.position;
        if (groundToTerrain)
        {
            rootPos.y = TerrainUtility.SampleHeight(rootPos);
            root.transform.position = rootPos;
        }

        MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
        if (rootMr != null) Object.DestroyImmediate(rootMr);
        MeshFilter rootMf = root.GetComponent<MeshFilter>();
        if (rootMf != null) Object.DestroyImmediate(rootMf);

        for (int c = root.transform.childCount - 1; c >= 0; c--)
        {
            Object.DestroyImmediate(root.transform.GetChild(c).gameObject);
        }

        GameObject holder = new GameObject("BlueberryBushVisual");
        holder.transform.SetParent(root.transform, false);
        holder.transform.localPosition = Vector3.zero;
        holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.transform.localScale = Vector3.one;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, holder.transform);
        if (inst == null) inst = Object.Instantiate(fbx, holder.transform);
        inst.name = fbx.name;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = fbx.transform.localRotation;
        inst.transform.localScale = fbx.transform.localScale;

        foreach (Collider col in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        for (int r = 0; r < rends.Length; r++)
        {
            if (mat != null) rends[r].sharedMaterial = mat;
        }

        Bounds fitted = new Bounds(rootPos + Vector3.up * 0.6f, new Vector3(targetWidth, targetWidth * 0.68f, targetWidth));
        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
            float maxXZ = Mathf.Max(b.size.x, b.size.z);
            if (maxXZ > 0.001f)
            {
                float s = targetWidth / maxXZ;
                inst.transform.localScale *= s;

                b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                float bottomLocalY = b.min.y - rootPos.y;
                Vector3 centerOffset = b.center - rootPos;
                inst.transform.position += new Vector3(-centerOffset.x, -bottomLocalY - 0.06f, -centerOffset.z);

                b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                fitted = b;
            }
        }

        foreach (Collider oldCol in root.GetComponents<Collider>())
        {
            if (!(oldCol is BoxCollider)) Object.DestroyImmediate(oldCol);
        }
        BoxCollider box = root.GetComponent<BoxCollider>();
        if (box == null) box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(
            Mathf.Max(1.2f, fitted.size.x * 0.85f),
            Mathf.Max(1.0f, fitted.size.y * 0.92f),
            Mathf.Max(1.2f, fitted.size.z * 0.85f));
        box.center = new Vector3(0f, box.size.y * 0.48f, 0f);
    }

    private static Material BuildBushMaterial()
    {
        string baseTexPath = $"{BushDir}/{BushBase}.png";
        string normalTexPath = $"{BushDir}/{BushBase}_normal.png";

        ConfigureTexture(baseTexPath, isNormal: false);
        ConfigureTexture(normalTexPath, isNormal: true);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, MatPath);
        }

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalTexPath);
        if (baseTex != null)
        {
            mat.SetTexture("_BaseMap", baseTex);
            mat.SetTexture("_MainTex", baseTex);
        }
        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.85f);
        }

        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.14f);
        mat.SetFloat("_Metallic", 0.0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureTexture(string path, bool isNormal)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        bool dirty = false;
        if (imp.maxTextureSize > 1024) { imp.maxTextureSize = 1024; dirty = true; }
        if (isNormal && imp.textureType != TextureImporterType.NormalMap)
        {
            imp.textureType = TextureImporterType.NormalMap;
            dirty = true;
        }
        if (dirty) imp.SaveAndReimport();
    }
}
#endif
