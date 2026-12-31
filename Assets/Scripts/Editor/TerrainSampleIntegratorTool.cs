#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click, idempotent integrator ([MenuItem("Tools/Graphics/Apply Unity Terrain Asset Pack Layers")])
/// that upgrades our 7 VillageTerrainData layers (preserving Layer 3 TL_DirtRoad for DirtRoadSystem!)
/// using textures from Unity Technologies' "Terrain Asset Pack | Terrain Sample 3.0.0":
/// - Layer 0 (GrassMeadow)     <- Grass_A_TerrainLayer
/// - Layer 1 (ForestFloor)     <- Grass_Moss_TerrainLayer
/// - Layer 2 (RiverbedPebbles) <- Pebbles_A_TerrainLayer
/// - Layer 3 (DirtRoad)        <- Muddy_TerrainLayer (preserved at index 3 for DirtRoadSystem!)
/// - Layer 4 (CliffRock)       <- Rock_TerrainLayer
/// - Layer 5 (DryGrass)        <- Grass_Dry_TerrainLayer
/// - Layer 6 (DesertSand)      <- Sand_TerrainLayer
/// Clamps imported textures to <= 1024px for crisp URP performance and preserves WaterWorks & FogOfWarManager.
/// </summary>
public static class TerrainSampleIntegratorTool
{
    private const string PackLayersDir = "Assets/Terrain Asset Pack/TerrainLayers";

    private struct LayerMapping
    {
        public int Index;
        public string SourceLayerName;
        public Vector2 TileSize;
        public float Smoothness;
        public float NormalScale;
    }

    private static readonly LayerMapping[] Mappings =
    {
        new LayerMapping { Index = 0, SourceLayerName = "Grass_A_TerrainLayer",   TileSize = new Vector2(12f, 12f), Smoothness = 0.10f, NormalScale = 0.80f },
        new LayerMapping { Index = 1, SourceLayerName = "Grass_Moss_TerrainLayer",TileSize = new Vector2(10f, 10f), Smoothness = 0.12f, NormalScale = 0.85f },
        new LayerMapping { Index = 2, SourceLayerName = "Pebbles_A_TerrainLayer", TileSize = new Vector2(8f,  8f),  Smoothness = 0.30f, NormalScale = 0.90f },
        new LayerMapping { Index = 3, SourceLayerName = "Muddy_TerrainLayer",     TileSize = new Vector2(6f,  6f),  Smoothness = 0.12f, NormalScale = 0.75f },
        new LayerMapping { Index = 4, SourceLayerName = "Rock_TerrainLayer",      TileSize = new Vector2(12f, 12f), Smoothness = 0.16f, NormalScale = 1.00f },
        new LayerMapping { Index = 5, SourceLayerName = "Grass_Dry_TerrainLayer", TileSize = new Vector2(12f, 12f), Smoothness = 0.08f, NormalScale = 0.75f },
        new LayerMapping { Index = 6, SourceLayerName = "Sand_TerrainLayer",      TileSize = new Vector2(14f, 14f), Smoothness = 0.08f, NormalScale = 0.70f }
    };

    [MenuItem("Tools/Graphics/Apply Unity Terrain Asset Pack Layers")]
    public static void ApplyTerrainAssetPackLayers()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[TerrainSampleIntegratorTool] No active Terrain found in the scene.");
            return;
        }

        if (!AssetDatabase.IsValidFolder(PackLayersDir))
        {
            Debug.LogError($"[TerrainSampleIntegratorTool] Could not find '{PackLayersDir}'. Import 'Terrain Asset Pack | Terrain Sample' first.");
            return;
        }

        TerrainData td = terrain.terrainData;
        Undo.RegisterCompleteObjectUndo(td, "Apply Unity Terrain Asset Pack Layers");

        TerrainLayer[] currentLayers = td.terrainLayers;
        if (currentLayers == null || currentLayers.Length < 7)
        {
            Debug.LogWarning("[TerrainSampleIntegratorTool] Terrain has fewer than 7 layers; run Tools/Graphics/Paint Terrain Biomes first to create all 7 slots.");
            return;
        }

        int layersUpdated = 0;
        int texturesClamped = 0;

        for (int i = 0; i < Mappings.Length; i++)
        {
            LayerMapping m = Mappings[i];
            if (m.Index >= currentLayers.Length || currentLayers[m.Index] == null) continue;

            string srcPath = $"{PackLayersDir}/{m.SourceLayerName}.terrainlayer";
            TerrainLayer src = AssetDatabase.LoadAssetAtPath<TerrainLayer>(srcPath);
            if (src == null)
            {
                Debug.LogWarning($"[TerrainSampleIntegratorTool] Source layer missing: {srcPath}");
                continue;
            }

            TerrainLayer dst = currentLayers[m.Index];
            Undo.RegisterCompleteObjectUndo(dst, $"Update TerrainLayer {dst.name}");

            if (src.diffuseTexture != null)
            {
                if (ClampTextureSize(src.diffuseTexture, 1024)) texturesClamped++;
                dst.diffuseTexture = src.diffuseTexture;
            }
            if (src.normalMapTexture != null)
            {
                if (ClampTextureSize(src.normalMapTexture, 1024)) texturesClamped++;
                dst.normalMapTexture = src.normalMapTexture;
            }
            if (src.maskMapTexture != null)
            {
                if (ClampTextureSize(src.maskMapTexture, 1024)) texturesClamped++;
                dst.maskMapTexture = src.maskMapTexture;
            }

            dst.tileSize = m.TileSize;
            dst.tileOffset = Vector2.zero;
            dst.normalScale = m.NormalScale;
            dst.metallic = 0f;
            dst.smoothness = m.Smoothness;
            dst.diffuseRemapMin = Vector4.zero;
            dst.diffuseRemapMax = Vector4.one;

            EditorUtility.SetDirty(dst);
            layersUpdated++;
        }

        td.terrainLayers = currentLayers;
        EditorUtility.SetDirty(td);
        terrain.Flush();

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log(
            $"[TerrainSampleIntegratorTool] Upgraded {layersUpdated}/7 terrain layers using Unity Terrain Asset Pack " +
            $"(clamped {texturesClamped} texture(s) <= 1024px, Layer 3 TL_DirtRoad preserved).");
    }

    private static bool ClampTextureSize(Texture2D tex, int maxSize)
    {
        if (tex == null) return false;
        string path = AssetDatabase.GetAssetPath(tex);
        if (string.IsNullOrEmpty(path)) return false;

        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return false;

        if (importer.maxTextureSize > maxSize)
        {
            importer.maxTextureSize = maxSize;
            importer.SaveAndReimport();
            return true;
        }
        return false;
    }
}
#endif
