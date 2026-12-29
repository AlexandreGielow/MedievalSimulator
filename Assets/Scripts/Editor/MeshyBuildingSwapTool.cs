using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Drop-in pipeline for Full-Model Building Swaps ([MenuItem("Tools/Buildings/Swap Meshy Building Models")]):
/// Place exported FBX/OBJ models (Origin: Bottom, 1024x1024 PBR textures) inside Assets/Meshy/Buildings/
/// named after the target prefab (e.g. StorageHouse.fbx, SiegeWorkshop.fbx, Sawpit.fbx, Blacksmith.fbx,
/// Smelter.fbx, CastleKeep.fbx, House.fbx).
/// Preserves all root components, BoxCollider, NavMeshObstacle, and spot anchors (WorkSpot, DropSpot,
/// RoadAnchor, BackyardPlotAnchor), strips nested MeshColliders, grounds at Y = 0, enables GPU Instancing,
/// and regenerates Build Menu 3D icons automatically.
/// </summary>
public static class MeshyBuildingSwapTool
{
    private const string MeshyBuildingsDir = "Assets/Meshy/Buildings";
    private const string PrefabsDir = "Assets/Prefabs/Buildings";

    [MenuItem("Tools/Buildings/Swap Meshy Building Models")]
    public static void SwapMeshyBuildingModels()
    {
        EnsureDropFolder();

        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { MeshyBuildingsDir });
        if (modelGuids.Length == 0)
        {
            Debug.Log($"[MeshyBuildingSwapTool] No models found in {MeshyBuildingsDir}. Drop FBX models (e.g. StorageHouse.fbx, SiegeWorkshop.fbx, Sawpit.fbx, Blacksmith.fbx, House.fbx) there and re-run.");
            return;
        }

        // Map building prefab paths & BuildingDefinitions by lowercase name.
        Dictionary<string, string> prefabMap = new Dictionary<string, string>();
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabsDir });
        for (int i = 0; i < prefabGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
            string key = Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Replace(" ", "").Replace("_", "");
            prefabMap[key] = p;
        }

        int swappedCount = 0;
        int clampedTextures = ClampMeshyTextures();

        for (int i = 0; i < modelGuids.Length; i++)
        {
            string modelPath = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
            string modelName = Path.GetFileNameWithoutExtension(modelPath);
            string key = modelName.ToLowerInvariant().Replace(" ", "").Replace("_", "");

            if (!prefabMap.TryGetValue(key, out string targetPrefabPath))
            {
                Debug.LogWarning($"[MeshyBuildingSwapTool] Skipping '{modelName}': no matching prefab found in {PrefabsDir}.");
                continue;
            }

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null) continue;

            Material urpMat = BuildOrUpdateUrpMaterialForModel(modelPath, modelName);

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(targetPrefabPath);
            try
            {
                // Preserve root BoxCollider footprint so ConstructionRig and NavMeshObstacle stay exact.
                BoxCollider rootCol = prefabRoot.GetComponent<BoxCollider>();
                Vector3 targetFootprint = rootCol != null && rootCol.size.x > 0.5f
                    ? rootCol.size
                    : new Vector3(4.5f, 3.2f, 4.5f);

                // Remove old modular visual containers while keeping all anchors & gameplay children intact.
                RemoveChildIfExists(prefabRoot.transform, "VisualTiers");
                RemoveChildIfExists(prefabRoot.transform, "BuildingVisual");
                RemoveChildIfExists(prefabRoot.transform, "Props");

                GameObject visualRoot = new GameObject("BuildingVisual");
                visualRoot.transform.SetParent(prefabRoot.transform, false);

                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
                if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
                inst.name = modelName;
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                // Strip nested MeshColliders & assign URP/Lit GPU-instanced material.
                Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

                Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
                if (urpMat != null)
                {
                    for (int r = 0; r < rends.Length; r++)
                    {
                        rends[r].sharedMaterial = urpMat;
                    }
                }

                // Fit uniformly to footprint X/Z and ground bottom flush at local Y = 0.
                Bounds b = ComputeCombinedBounds(rends);
                if (b.size.x > 0.01f && b.size.z > 0.01f)
                {
                    float scaleXZ = Mathf.Min(targetFootprint.x / b.size.x, targetFootprint.z / b.size.z);
                    inst.transform.localScale = Vector3.one * scaleXZ;
                    b = ComputeCombinedBounds(rends);
                    float bottomLocalY = b.min.y - prefabRoot.transform.position.y;
                    Vector3 centerOffset = b.center - prefabRoot.transform.position;
                    inst.transform.localPosition = new Vector3(-centerOffset.x, -bottomLocalY, -centerOffset.z);
                }

                // Ensure House prefabs keep a clean rear BackyardPlotAnchor.
                if (prefabRoot.GetComponent<HouseBuilding>() != null && prefabRoot.transform.Find("BackyardPlotAnchor") == null)
                {
                    GameObject anchor = new GameObject("BackyardPlotAnchor");
                    anchor.transform.SetParent(prefabRoot.transform, false);
                    anchor.transform.localPosition = new Vector3(0f, 0f, -(targetFootprint.z * 0.5f + 2.6f));
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, targetPrefabPath);
                swappedCount++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (swappedCount > 0)
        {
            BuildingIconGenerator.GenerateAllBuildingIcons();
        }

        Debug.Log($"[MeshyBuildingSwapTool] Swapped {swappedCount} building prefab(s), clamped {clampedTextures} texture(s) to 1024px URP/Lit, and regenerated Build Menu icons.");
    }

    private static void EnsureDropFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Meshy")) AssetDatabase.CreateFolder("Assets", "Meshy");
        if (!AssetDatabase.IsValidFolder(MeshyBuildingsDir)) AssetDatabase.CreateFolder("Assets/Meshy", "Buildings");
    }

    private static int ClampMeshyTextures()
    {
        int count = 0;
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { MeshyBuildingsDir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            bool dirty = false;
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.isReadable) { ti.isReadable = false; dirty = true; }
            if (path.ToLowerInvariant().Contains("normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (dirty)
            {
                ti.SaveAndReimport();
                count++;
            }
        }
        return count;
    }

    private static Material BuildOrUpdateUrpMaterialForModel(string modelPath, string modelName)
    {
        string dir = Path.GetDirectoryName(modelPath)?.Replace("\\", "/") ?? MeshyBuildingsDir;
        string matPath = $"{dir}/M_{modelName}_URP.mat";
        Shader urp = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(urp);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = urp;
        }

        // Auto-wire sibling albedo, normal, and metallic textures matching modelName.
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { dir });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string tp = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            string fn = Path.GetFileNameWithoutExtension(tp).ToLowerInvariant();
            if (!fn.Contains(modelName.ToLowerInvariant())) continue;

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
            if (tex == null) continue;

            if (fn.Contains("normal")) mat.SetTexture("_BumpMap", tex);
            else if (fn.Contains("metallic")) mat.SetTexture("_MetallicGlossMap", tex);
            else if (!fn.Contains("roughness") && !fn.Contains("ao")) mat.SetTexture("_BaseMap", tex);
        }

        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.18f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Bounds ComputeCombinedBounds(Renderer[] rends)
    {
        bool has = false;
        Bounds b = default;
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] == null) continue;
            if (!has) { b = rends[i].bounds; has = true; }
            else b.Encapsulate(rends[i].bounds);
        }
        return b;
    }

    private static void RemoveChildIfExists(Transform parent, string childName)
    {
        Transform t = parent.Find(childName);
        if (t != null) Object.DestroyImmediate(t.gameObject);
    }
}
