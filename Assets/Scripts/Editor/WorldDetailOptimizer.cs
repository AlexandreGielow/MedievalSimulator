#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Part 4 of World-Building Architecture: Camera-Centered Grass & Tree Detail Bubble + Tree LOD Optimizer.
/// Menu: Tools/Graphics/Optimize World Detail Bubble & Tree LODs
///
/// Implements Coding Quests' performance architecture for large stylized valleys:
/// 1. Configures GrassSpawner's spatial-chunked Camera-Centered Detail Bubble so dense grass renders
///    in a crisp ~92m bubble around the RTS camera focus and smoothly thins/fades out from 64m -> 92m.
/// 2. Tunes Unity Terrain detail distance, billboard distance, crossfade, and drawInstanced = true.
/// 3. Ensures tree prefabs and scene trees have properly tuned LODGroups (full mesh close -> simplified
///    mesh mid -> billboard/far cull) with GPU Instancing enabled on all bark & foliage materials.
/// 4. Tunes URP shadow distance for sharp RTS-range shadows without wasting shadow map resolution.
/// </summary>
public class WorldDetailOptimizer : EditorWindow
{
    private const string TreePrefabsRoot = "Assets/Realistic Tree/Prefabs/URP";
    private const string TreeMaterialsRoot = "Assets/Realistic Tree/Source/Materials/URP";

    // --- Grass Detail Bubble ---
    private float _grassBubbleRadius = 92f;
    private float _grassFadeStartRadius = 64f;
    private float _grassChunkSize = 32f;

    // --- Terrain & URP Distances ---
    private float _terrainDetailDistance = 82f;
    private float _terrainTreeDistance = 260f;
    private float _terrainBillboardDistance = 88f;
    private float _urpShadowDistance = 115f;

    // --- Tree LOD Thresholds (Screen Relative Height) ---
    private float _lod0Height = 0.24f;
    private float _lod1Height = 0.10f;
    private float _lod2Height = 0.025f;
    private float _singleMeshCullHeight = 0.022f;

    [MenuItem("Tools/Graphics/Optimize World Detail Bubble & Tree LODs")]
    public static void ShowWindow()
    {
        WorldDetailOptimizer win = GetWindow<WorldDetailOptimizer>("World Detail Optimizer");
        win.minSize = new Vector2(370f, 430f);
        win.Show();
    }

    [MenuItem("Tools/Graphics/Quick Optimize World Detail Bubble & Tree LODs")]
    public static void QuickOptimizeDefault()
    {
        WorldDetailOptimizer temp = CreateInstance<WorldDetailOptimizer>();
        try
        {
            temp.RunOptimization();
        }
        finally
        {
            DestroyImmediate(temp);
        }
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Camera-Centered Grass Bubble & Tree LOD Optimizer", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Configures GrassSpawner's spatial-chunked camera detail bubble (dense grass near RTS camera, " +
            "smooth distance thinning beyond grazing angles), optimizes Terrain & URP shadow distances, and " +
            "verifies LODGroups + GPU Instancing on all tree prefabs and scene trees.",
            MessageType.Info);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("1. Camera-Centered Grass Detail Bubble", EditorStyles.boldLabel);
        _grassFadeStartRadius = EditorGUILayout.Slider("Fade Start Radius (m)", _grassFadeStartRadius, 30f, 120f);
        _grassBubbleRadius = EditorGUILayout.Slider("Max Bubble Radius (m)", _grassBubbleRadius, 50f, 160f);
        _grassChunkSize = EditorGUILayout.Slider("Spatial Chunk Size (m)", _grassChunkSize, 16f, 48f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("2. Terrain & URP Shadow Distances", EditorStyles.boldLabel);
        _terrainDetailDistance = EditorGUILayout.Slider("Terrain Detail Distance (m)", _terrainDetailDistance, 40f, 140f);
        _terrainBillboardDistance = EditorGUILayout.Slider("Tree Billboard Distance (m)", _terrainBillboardDistance, 50f, 160f);
        _terrainTreeDistance = EditorGUILayout.Slider("Max Tree Render Distance (m)", _terrainTreeDistance, 160f, 400f);
        _urpShadowDistance = EditorGUILayout.Slider("URP Shadow Distance (m)", _urpShadowDistance, 75f, 180f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("3. Tree LODGroup Thresholds", EditorStyles.boldLabel);
        _lod0Height = EditorGUILayout.Slider("LOD0 -> LOD1 Screen Height", _lod0Height, 0.12f, 0.45f);
        _lod1Height = EditorGUILayout.Slider("LOD1 -> LOD2 Screen Height", _lod1Height, 0.05f, 0.22f);
        _lod2Height = EditorGUILayout.Slider("LOD2 -> Cull Screen Height", _lod2Height, 0.01f, 0.08f);

        EditorGUILayout.Space(12f);
        GUI.backgroundColor = new Color(0.36f, 0.72f, 0.92f);
        if (GUILayout.Button("Optimize Detail Bubble, Tree LODs & Instancing", GUILayout.Height(36f)))
        {
            RunOptimization();
        }
        GUI.backgroundColor = Color.white;
    }

    public void RunOptimization()
    {
        // 1. Configure GrassSpawner camera-centered spatial chunks
        int grassChunks = 0;
        GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (grass != null)
        {
            Undo.RegisterCompleteObjectUndo(grass, "Configure Grass Detail Bubble");
            grass.enableCameraDetailBubble = true;
            grass.grassDetailBubbleRadius = _grassBubbleRadius;
            grass.grassFadeStartRadius = Mathf.Min(_grassFadeStartRadius, _grassBubbleRadius - 10f);
            grass.chunkSize = _grassChunkSize;
            if (terrain != null && terrain.terrainData != null)
            {
                grass.areaHalfSize = terrain.terrainData.size.x * 0.5f - 6f;
            }
            grass.RebuildGrass();
            grassChunks = grass.ChunkCount;
            EditorUtility.SetDirty(grass);
        }

        // 2. Configure Terrain GPU instancing & detail/tree distances
        bool terrainTuned = false;
        if (terrain != null)
        {
            Undo.RegisterCompleteObjectUndo(terrain, "Optimize Terrain Detail Distances");
            terrain.drawInstanced = true;
            terrain.detailObjectDistance = _terrainDetailDistance;
            terrain.detailObjectDensity = 0.85f;
            terrain.treeDistance = _terrainTreeDistance;
            terrain.treeBillboardDistance = _terrainBillboardDistance;
            terrain.treeCrossFadeLength = 18f;
            terrain.treeMaximumFullLODCount = 120;
            EditorUtility.SetDirty(terrain);
            terrainTuned = true;
        }

        // 3. Tune URP Pipeline shadow distance & Quality LOD Bias
        UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null)
        {
            Undo.RegisterCompleteObjectUndo(urp, "Optimize URP Shadow Distance");
            urp.shadowDistance = _urpShadowDistance;
            EditorUtility.SetDirty(urp);
        }
        QualitySettings.lodBias = 1.15f;

        // 4. Enable GPU Instancing on all tree materials
        int instancedMats = EnableGpuInstancingOnTreeMaterials();

        // 5. Verify / tune LODGroups on tree prefabs AND placed scene trees
        int prefabsTuned = OptimizeTreePrefabsLODs();
        int sceneTreesTuned = OptimizeSceneTreesLODs();

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log(
            $"[WorldDetailOptimizer] Optimization Complete! GrassBubble(fade={_grassFadeStartRadius}m->{_grassBubbleRadius}m, " +
            $"chunks={grassChunks}) | Terrain(tuned={terrainTuned}, detailDist={_terrainDetailDistance}m, drawInstanced=True) | " +
            $"URPShadowDist={_urpShadowDistance}m | TreeMaterialsInstanced={instancedMats} | " +
            $"TreePrefabsLODTuned={prefabsTuned}, SceneTreesLODTuned={sceneTreesTuned}.");
    }

    private static int EnableGpuInstancingOnTreeMaterials()
    {
        int count = 0;
        if (!AssetDatabase.IsValidFolder(TreeMaterialsRoot)) return 0;

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { TreeMaterialsRoot });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;
            if (!mat.enableInstancing)
            {
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }
            count++;
        }
        return count;
    }

    private int OptimizeTreePrefabsLODs()
    {
        if (!AssetDatabase.IsValidFolder(TreePrefabsRoot)) return 0;

        int tuned = 0;
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { TreePrefabsRoot });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null) continue;

            try
            {
                if (ConfigureLodGroupOnHierarchy(root))
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    tuned++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        return tuned;
    }

    private int OptimizeSceneTreesLODs()
    {
        int tuned = 0;
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>();
        for (int i = 0; i < trees.Length; i++)
        {
            HarvestableTree tree = trees[i];
            if (tree == null || tree.resourceType != ResourceType.Wood) continue;
            if (tree.GetComponent<PlantableTreeGrowth>() != null) continue;

            if (ConfigureLodGroupOnHierarchy(tree.gameObject))
            {
                EditorUtility.SetDirty(tree.gameObject);
                tuned++;
            }
        }
        return tuned;
    }

    private bool ConfigureLodGroupOnHierarchy(GameObject root)
    {
        LODGroup lodGroup = root.GetComponentInChildren<LODGroup>(true);
        if (lodGroup != null)
        {
            LOD[] lods = lodGroup.GetLODs();
            if (lods != null && lods.Length >= 3)
            {
                lods[0].screenRelativeTransitionHeight = _lod0Height;
                lods[1].screenRelativeTransitionHeight = _lod1Height;
                lods[2].screenRelativeTransitionHeight = _lod2Height;
                for (int k = 3; k < lods.Length; k++)
                {
                    lods[k].screenRelativeTransitionHeight = Mathf.Max(0.01f, _lod2Height * 0.5f);
                }
                lodGroup.SetLODs(lods);
                lodGroup.fadeMode = LODFadeMode.CrossFade;
                lodGroup.animateCrossFading = true;
                lodGroup.RecalculateBounds();
                return true;
            }
            else if (lods != null && lods.Length == 2)
            {
                lods[0].screenRelativeTransitionHeight = _lod0Height;
                lods[1].screenRelativeTransitionHeight = _lod2Height;
                lodGroup.SetLODs(lods);
                lodGroup.fadeMode = LODFadeMode.CrossFade;
                lodGroup.animateCrossFading = true;
                lodGroup.RecalculateBounds();
                return true;
            }
            else if (lods != null && lods.Length == 1)
            {
                lods[0].screenRelativeTransitionHeight = _singleMeshCullHeight;
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();
                return true;
            }
        }

        // No LODGroup present yet: attach a clean single-LOD distance cull group on the tree root.
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return false;

        // Also guarantee GPU instancing on every shared material used by this tree.
        for (int r = 0; r < renderers.Length; r++)
        {
            Material[] mats = renderers[r].sharedMaterials;
            if (mats == null) continue;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] != null && !mats[m].enableInstancing)
                {
                    mats[m].enableInstancing = true;
                    EditorUtility.SetDirty(mats[m]);
                }
            }
        }

        LODGroup added = root.AddComponent<LODGroup>();
        added.SetLODs(new LOD[] { new LOD(_singleMeshCullHeight, renderers) });
        added.fadeMode = LODFadeMode.CrossFade;
        added.animateCrossFading = true;
        added.RecalculateBounds();
        return true;
    }
}
#endif
