#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Replaces all Stone, Iron, and Gold HarvestableNode visuals in the active scene with the
/// new Meshy 3D vein models (StoneVein, IronVein, GoldVein) using URP/Lit + GPU Instancing,
/// removes all old mesh/procedural vein visuals, and cleans up legacy vein materials.
/// </summary>
public static class ResourceVeinSwapTool
{
    private const string StoneDir = "Assets/Models/ResourceVeins/StoneVein/Meshy_AI_Rugged_Boulder_20261127_texture_fbx";
    private const string StoneBase = "Meshy_AI_Rugged_Boulder_20261127_texture";

    private const string IronDir = "Assets/Models/ResourceVeins/IronVein/Meshy_AI_Ironvein_Bastion_20261102_texture_fbx";
    private const string IronBase = "Meshy_AI_Ironvein_Bastion_20261102_texture";

    private const string GoldDir = "Assets/Models/ResourceVeins/GoldVein/Meshy_AI_Golden_Vein_Outcrop_20261102_texture_fbx";
    private const string GoldBase = "Meshy_AI_Golden_Vein_Outcrop_20261102_texture";

    [MenuItem("Tools/World/Replace Stone, Iron & Gold Veins")]
    public static void ReplaceAllResourceVeins()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[ResourceVeinSwapTool] Exit Play Mode before running so scene changes can be saved!");
            return;
        }

        GameObject stoneFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{StoneDir}/{StoneBase}.fbx");
        GameObject ironFbx  = AssetDatabase.LoadAssetAtPath<GameObject>($"{IronDir}/{IronBase}.fbx");
        GameObject goldFbx  = AssetDatabase.LoadAssetAtPath<GameObject>($"{GoldDir}/{GoldBase}.fbx");

        if (stoneFbx == null || ironFbx == null || goldFbx == null)
        {
            Debug.LogError($"[ResourceVeinSwapTool] Missing FBX! Stone={stoneFbx != null}, Iron={ironFbx != null}, Gold={goldFbx != null}");
            return;
        }

        Material stoneMat = BuildVeinMaterial("Assets/Materials/M_Vein_Stone.mat", StoneDir, StoneBase, 0.16f, 0.00f);
        Material ironMat  = BuildVeinMaterial("Assets/Materials/M_Vein_Iron.mat",  IronDir,  IronBase,  0.24f, 0.28f);
        Material goldMat  = BuildVeinMaterial("Assets/Materials/M_Vein_Gold.mat",  GoldDir,  GoldBase,  0.28f, 0.36f);

        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int stoneCount = 0, ironCount = 0, goldCount = 0;

        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode node = nodes[i];
            if (node == null) continue;

            // Skip buildings that happen to have HarvestableNode (e.g., FarmField).
            if (node.GetComponent<LandmarkInfo>() != null || node.GetComponent<FarmFieldPlot>() != null) continue;

            GameObject fbx = null;
            Material mat = null;
            float baseTargetSize = 3.2f;

            switch (node.resourceType)
            {
                case ResourceType.Stone:
                    fbx = stoneFbx;
                    mat = stoneMat;
                    baseTargetSize = 3.3f;
                    stoneCount++;
                    break;
                case ResourceType.Iron:
                    fbx = ironFbx;
                    mat = ironMat;
                    baseTargetSize = 3.5f;
                    ironCount++;
                    break;
                case ResourceType.Gold:
                    fbx = goldFbx;
                    mat = goldMat;
                    baseTargetSize = 3.5f;
                    goldCount++;
                    break;
                default:
                    continue;
            }

            Undo.RegisterCompleteObjectUndo(node.gameObject, "Replace Resource Vein");
            ReplaceNodeVisual(node.gameObject, fbx, mat, baseTargetSize, i);
            EditorUtility.SetDirty(node.gameObject);
        }

        // Clean up legacy procedural vein materials if present.
        string[] legacyMats =
        {
            "Assets/Materials/M_Resource_Rock.mat",
            "Assets/Materials/M_Resource_Iron.mat",
            "Assets/Materials/M_Resource_Gold.mat",
            "Assets/Materials/M_StoneNode.mat",
            "Assets/Materials/M_IronNode.mat",
            "Assets/Materials/M_GoldNode.mat"
        };
        int removedLegacy = 0;
        for (int i = 0; i < legacyMats.Length; i++)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(legacyMats[i]) != null)
            {
                if (AssetDatabase.DeleteAsset(legacyMats[i])) removedLegacy++;
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log($"[ResourceVeinSwapTool] Replaced {stoneCount} Stone, {ironCount} Iron, and {goldCount} Gold veins with new Meshy 3D models (removed {removedLegacy} legacy vein material(s)) and saved SampleScene.unity.");
    }

    private static void ReplaceNodeVisual(GameObject nodeGo, GameObject fbx, Material mat, float baseTargetSize, int seedIdx)
    {
        // Reset root scale to (1,1,1) so collider & visual bounds are clean and predictable.
        nodeGo.transform.localScale = Vector3.one;

        // Ground root directly on terrain surface.
        Vector3 pos = nodeGo.transform.position;
        pos.y = TerrainUtility.SampleHeight(pos);
        nodeGo.transform.position = pos;

        // Remove any old MeshRenderer / MeshFilter directly on the root.
        MeshRenderer rootMr = nodeGo.GetComponent<MeshRenderer>();
        if (rootMr != null) Object.DestroyImmediate(rootMr);
        MeshFilter rootMf = nodeGo.GetComponent<MeshFilter>();
        if (rootMf != null) Object.DestroyImmediate(rootMf);

        // Remove all old child visual GameObjects.
        for (int c = nodeGo.transform.childCount - 1; c >= 0; c--)
        {
            Object.DestroyImmediate(nodeGo.transform.GetChild(c).gameObject);
        }

        // Deterministic organic variation per vein.
        float hash = Mathf.Abs(Mathf.Sin(pos.x * 12.9898f + pos.z * 78.233f + seedIdx * 3.17f));
        float sizeMult = Mathf.Lerp(0.88f, 1.16f, hash);
        float yaw = Mathf.Repeat(hash * 360f * 7.3f, 360f);
        float targetSize = baseTargetSize * sizeMult;

        GameObject visualHolder = new GameObject("VeinVisual");
        visualHolder.transform.SetParent(nodeGo.transform, false);
        visualHolder.transform.localPosition = Vector3.zero;
        visualHolder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        visualHolder.transform.localScale = Vector3.one;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visualHolder.transform);
        if (inst == null) inst = Object.Instantiate(fbx, visualHolder.transform);
        inst.name = fbx.name;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = fbx.transform.localRotation;
        inst.transform.localScale = fbx.transform.localScale;

        foreach (Collider col in inst.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(col);
        }

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        for (int r = 0; r < rends.Length; r++)
        {
            if (mat != null) rends[r].sharedMaterial = mat;
        }

        Bounds fittedBounds = new Bounds(pos + Vector3.up * 0.8f, new Vector3(targetSize, targetSize * 0.65f, targetSize));
        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
            float maxXZ = Mathf.Max(b.size.x, b.size.z);
            if (maxXZ > 0.001f)
            {
                float s = targetSize / maxXZ;
                inst.transform.localScale *= s;

                b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                float bottomLocalY = b.min.y - pos.y;
                Vector3 centerOffset = b.center - pos;
                // Embed slightly (-0.12m) so outcrops sit solidly on sloped terrain with zero floating edges.
                inst.transform.position += new Vector3(-centerOffset.x, -bottomLocalY - 0.12f, -centerOffset.z);

                b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                fittedBounds = b;
            }
        }

        // Update or add a crisp BoxCollider on the root for reliable right-click harvesting & placement checks.
        foreach (Collider oldCol in nodeGo.GetComponents<Collider>())
        {
            if (!(oldCol is BoxCollider)) Object.DestroyImmediate(oldCol);
        }
        BoxCollider box = nodeGo.GetComponent<BoxCollider>();
        if (box == null) box = nodeGo.AddComponent<BoxCollider>();
        box.size = new Vector3(
            Mathf.Max(1.6f, fittedBounds.size.x * 0.88f),
            Mathf.Max(1.4f, fittedBounds.size.y * 0.92f),
            Mathf.Max(1.6f, fittedBounds.size.z * 0.88f));
        box.center = new Vector3(0f, box.size.y * 0.45f, 0f);
    }

    private static Material BuildVeinMaterial(string matPath, string dir, string baseName, float smoothness, float metallic)
    {
        string baseTexPath = $"{dir}/{baseName}.png";
        string normalTexPath = $"{dir}/{baseName}_normal.png";

        ConfigureTexture(baseTexPath, isNormal: false);
        ConfigureTexture(normalTexPath, isNormal: true);

        string matDir = Path.GetDirectoryName(matPath);
        if (!string.IsNullOrEmpty(matDir) && !Directory.Exists(matDir)) Directory.CreateDirectory(matDir);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, matPath);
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
            mat.SetFloat("_BumpScale", 0.90f);
        }

        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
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
