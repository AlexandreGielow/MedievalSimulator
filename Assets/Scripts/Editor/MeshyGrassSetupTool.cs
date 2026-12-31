#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Normalizes the Meshy Grass Cluster and Sunlit Purple Plumes FBX meshes to bottom-pivoted
/// Y-up GPU-instanced meshes, builds URP/Lit materials, and configures GrassSpawner across
/// the full 480x480m valley (1 purple plume per 20 regular grass tufts, excluding rock ground,
/// rivers/water, and dirt/stone paths).
/// </summary>
public static class MeshyGrassSetupTool
{
    private const string GrassDir = "Assets/Models/Foliage/GrassCluster/Meshy_AI_Unreal_Grass_Cluster_20260927_texture_fbx";
    private const string GrassBase = "Meshy_AI_Unreal_Grass_Cluster_20260927_texture";

    private const string PlumeDir = "Assets/Models/Foliage/PurplePlumes/Meshy_AI_Sunlit_Purple_Plumes_20260303_texture_fbx";
    private const string PlumeBase = "Meshy_AI_Sunlit_Purple_Plumes_20260303_texture";

    private const string NormalizedGrassMeshPath = "Assets/Models/Foliage/GrassCluster_Normalized.asset";
    private const string NormalizedPlumeMeshPath = "Assets/Models/Foliage/PurplePlumes_Normalized.asset";

    private const string GrassMatPath = "Assets/Materials/M_GrassCluster_URP.mat";
    private const string PlumeMatPath = "Assets/Materials/M_PurplePlumes_URP.mat";

    [MenuItem("Tools/World/Apply Meshy Grass & Purple Plumes")]
    public static void ApplyMeshyGrassAndPlumes()
    {
        GameObject grassFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{GrassDir}/{GrassBase}.fbx");
        GameObject plumeFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{PlumeDir}/{PlumeBase}.fbx");

        if (grassFbx == null || plumeFbx == null)
        {
            Debug.LogError($"[MeshyGrassSetupTool] Missing FBX! Grass={grassFbx != null}, Plumes={plumeFbx != null}");
            return;
        }

        // Normalize both meshes to world-meter scale with bottom pivot at Y=0.
        Mesh grassMesh = CreateNormalizedMeshAsset(grassFbx, NormalizedGrassMeshPath, targetHeight: 0.46f);
        Mesh plumeMesh = CreateNormalizedMeshAsset(plumeFbx, NormalizedPlumeMeshPath, targetHeight: 0.72f);

        Material grassMat = BuildFoliageMaterial(GrassMatPath, GrassDir, GrassBase, new Color(0.451f, 0.478f, 0.310f, 1f), smoothness: 0.14f);
        Material plumeMat = BuildFoliageMaterial(PlumeMatPath, PlumeDir, PlumeBase, new Color(0.48f, 0.49f, 0.34f, 1f), smoothness: 0.14f);

        GrassSpawner spawner = Object.FindAnyObjectByType<GrassSpawner>();
        if (spawner == null)
        {
            GameObject go = new GameObject("GrassField");
            Transform env = GameObject.Find("[Environment]")?.transform;
            if (env != null) go.transform.SetParent(env, false);
            spawner = go.AddComponent<GrassSpawner>();
        }

        Undo.RegisterCompleteObjectUndo(spawner, "Apply Meshy Grass & Purple Plumes");
        spawner.customGrassMesh = grassMesh;
        spawner.grassMaterial = grassMat;
        spawner.grassBaseTint = new Color(0.451f, 0.478f, 0.310f, 1f); // #737A4F olive-sage terrain blend
        spawner.customAccentMesh = plumeMesh;
        spawner.accentMaterial = plumeMat;
        spawner.accentBaseTint = new Color(0.48f, 0.49f, 0.34f, 1f); // Matching muted olive-sage for plumes
        spawner.renderInEditMode = false;
        spawner.accentRatio = 0.05f; // 1 Purple Plume per 20 regular grass clusters!
        spawner.accentScaleMultiplier = 1.08f;

        if (grassMesh != null && plumeMesh != null)
        {
            Debug.Log($"[MeshyGrassSetupTool] Mesh triangle counts -> GrassCluster: {grassMesh.triangles.Length / 3:N0} tris, PurplePlumes: {plumeMesh.triangles.Length / 3:N0} tris");
        }

        // Clustered natural coverage (~45% fewer tufts, 70m camera cull bubble, 32m LOD1 switch).
        spawner.areaHalfSize = 232f;
        spawner.meadowTuftCount = 24000;
        spawner.extraTuftsPerTree = 24;
        spawner.extraTuftsPerRock = 16;
        spawner.meadowClumpStrength = 0.68f;
        spawner.maxGrassSlopeDegrees = 24f;
        spawner.widthRange = new Vector2(0.85f, 1.25f);
        spawner.heightRange = new Vector2(0.85f, 1.25f);
        spawner.dirtRoadLayerIndex = 3;
        spawner.dirtRoadClearThreshold = 0.22f;
        spawner.rockGroundLayerIndex = 4;
        spawner.rockGroundClearThreshold = 0.24f;
        spawner.enableCameraDetailBubble = true;
        spawner.lod1SwitchRadius = 32f;
        spawner.highAltitudeLodHeight = 56f;
        spawner.grassDetailBubbleRadius = 70f;
        spawner.grassFadeStartRadius = 48f;
        spawner.chunkSize = 32f;

        // Also tune Terrain Detail settings (70m distance, 0.5 density) for any painted terrain details.
        Terrain activeTerrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (activeTerrain != null)
        {
            activeTerrain.detailObjectDistance = 70f;
            activeTerrain.detailObjectDensity = 0.5f;
            EditorUtility.SetDirty(activeTerrain);
        }

        spawner.RebuildGrass();
        EditorUtility.SetDirty(spawner);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        Debug.Log($"[MeshyGrassSetupTool] Optimized GPU-instanced Grass (#737A4F olive-sage, 0 Hierarchy GameObjects, CastShadows=Off, 70m bubble, 32m LOD1): {spawner.TotalGrassInstanceCount} grass + {spawner.TotalAccentInstanceCount} plumes across {spawner.ChunkCount} chunks ({spawner.TotalBatchCount} total batches). Saved SampleScene.unity.");
    }

    private static Mesh CreateNormalizedMeshAsset(GameObject fbxPrefab, string assetPath, float targetHeight, float extraPitchDegrees = 0f)
    {
        GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
        if (temp == null) temp = Object.Instantiate(fbxPrefab);
        temp.transform.position = Vector3.zero;
        // Preserve the FBX root's native import rotation (e.g. -90° X for Unreal/Blender Z-up exports)!
        temp.transform.rotation = fbxPrefab.transform.localRotation * Quaternion.Euler(extraPitchDegrees, 0f, 0f);

        try
        {
            MeshFilter[] mfs = temp.GetComponentsInChildren<MeshFilter>(true);
            if (mfs.Length == 0)
            {
                Debug.LogError($"[MeshyGrassSetupTool] No MeshFilter in {fbxPrefab.name}");
                return null;
            }

            // Combine all sub-meshes in temp's world space (which starts at origin).
            CombineInstance[] combines = new CombineInstance[mfs.Length];
            for (int i = 0; i < mfs.Length; i++)
            {
                combines[i].mesh = mfs[i].sharedMesh;
                combines[i].transform = mfs[i].transform.localToWorldMatrix;
            }

            Mesh combined = new Mesh { name = Path.GetFileNameWithoutExtension(assetPath) };
            combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            combined.CombineMeshes(combines, mergeSubMeshes: true, useMatrices: true);

            Bounds b = combined.bounds;
            float scale = targetHeight / Mathf.Max(0.001f, b.size.y);
            Vector3[] verts = combined.vertices;
            Vector3 centerOffset = new Vector3(b.center.x, b.min.y, b.center.z);
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] = (verts[i] - centerOffset) * scale;
            }
            combined.vertices = verts;
            combined.RecalculateBounds();
            combined.RecalculateNormals();

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                AssetDatabase.DeleteAsset(assetPath);
            }
            AssetDatabase.CreateAsset(combined, assetPath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }
    }

    private static Material BuildFoliageMaterial(string matPath, string dir, string baseName, Color baseColor, float smoothness)
    {
        string baseTexPath = $"{dir}/{baseName}.png";
        string normalTexPath = $"{dir}/{baseName}_normal.png";

        ConfigureTexture(baseTexPath, isNormal: false);
        ConfigureTexture(normalTexPath, isNormal: true);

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
            mat.SetFloat("_BumpScale", 0.75f);
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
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
        if (imp.maxTextureSize > 512) { imp.maxTextureSize = 512; dirty = true; }
        if (isNormal && imp.textureType != TextureImporterType.NormalMap)
        {
            imp.textureType = TextureImporterType.NormalMap;
            dirty = true;
        }
        if (dirty) imp.SaveAndReimport();
    }
}
#endif
