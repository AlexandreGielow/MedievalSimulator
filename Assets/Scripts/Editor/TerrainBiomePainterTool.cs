using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click, idempotent URP Terrain Biome Painter ([MenuItem("Tools/Graphics/Paint Terrain Biomes")]):
/// Integrates Yughues Free Ground Materials (clamped <= 1024px) into VillageTerrainData.asset while
/// preserving Layer 3 (TL_DirtRoad) for DirtRoadSystem, painting:
/// - Forest Floor under all trees
/// - Wide noise-modulated River & Pond Pebble banks
/// - Steep-slope Cliff Rock (> 20-26 deg)
/// - Subtle Dry Grass meadow breakup
/// - Organic NW & SE corner Desert Sand biomes (opposite SW P1 & NE P2 villages) fading through Dry Grass.
/// </summary>
public static class TerrainBiomePainterTool
{
    private const string TerrainDir = "Assets/Terrain";
    private const float RiverHalfWidth = 4.6f;

    private static readonly Vector2 Player1SW = new Vector2(-130f, -126f);
    private static readonly Vector2 Player2NE = new Vector2( 130f,  126f);
    private static readonly Vector2 DesertNW  = new Vector2(-174f,  174f);
    private static readonly Vector2 DesertSE  = new Vector2( 174f, -174f);

    [MenuItem("Tools/Graphics/Paint Terrain Biomes")]
    public static void PaintTerrainBiomes()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[TerrainBiomePainterTool] No active Terrain found in the scene.");
            return;
        }

        TerrainData td = terrain.terrainData;
        Undo.RegisterCompleteObjectUndo(td, "Paint Terrain Biomes (Yughues)");

        int resizedTextures = 0;
        int yughuesLayersWired = 0;

        // 1. Preserve existing 4 base layers (0: Grass, 1: ForestFloor, 2: RiverPebbles, 3: DirtRoad)
        //    and append 4: CliffRock, 5: DryGrass, 6: DesertSand (keeping DirtRoad at index 3!).
        TerrainLayer[] existing = td.terrainLayers ?? new TerrainLayer[0];
        TerrainLayer[] layers = new TerrainLayer[7];

        layers[0] = existing.Length > 0 && existing[0] != null
            ? existing[0]
            : LoadOrCreateTerrainLayer($"{TerrainDir}/TL_GrassMeadow.terrainlayer", new Vector2(10f, 10f), 0.08f);

        layers[1] = existing.Length > 1 && existing[1] != null
            ? existing[1]
            : LoadOrCreateTerrainLayer($"{TerrainDir}/TL_ForestFloor.terrainlayer", new Vector2(10f, 10f), 0.08f);
        if (TryApplyYughuesMaterial(layers[1], new Vector2(10f, 10f), 0.08f, ref resizedTextures, "M_YFGM_GrassLeafs01", "M_YFGM_SoilMoss", "GrassLeafs01", "SoilMoss"))
            yughuesLayersWired++;

        layers[2] = existing.Length > 2 && existing[2] != null
            ? existing[2]
            : LoadOrCreateTerrainLayer($"{TerrainDir}/TL_RiverbedPebbles.terrainlayer", new Vector2(8f, 8f), 0.32f);
        if (TryApplyYughuesMaterial(layers[2], new Vector2(8f, 8f), 0.32f, ref resizedTextures, "M_YFGM_GroundStones01", "M_YFGM_SoilGravel01", "GroundStones01", "SoilGravel01"))
            yughuesLayersWired++;

        // Layer 3 MUST stay TL_DirtRoad for DirtRoadSystem!
        layers[3] = existing.Length > 3 && existing[3] != null
            ? existing[3]
            : LoadOrCreateTerrainLayer($"{TerrainDir}/TL_DirtRoad.terrainlayer", new Vector2(6f, 6f), 0.06f);

        layers[4] = existing.Length > 4 && existing[4] != null
            ? existing[4]
            : LoadOrCreateTerrainLayer($"{TerrainDir}/TL_CliffRock.terrainlayer", new Vector2(10f, 10f), 0.12f);
        if (TryApplyYughuesMaterial(layers[4], new Vector2(10f, 10f), 0.12f, ref resizedTextures, "M_YFGM_GroundStones02", "M_YFGM_MossStones", "GroundStones02", "MossStones"))
            yughuesLayersWired++;
        else if (layers[4].diffuseTexture == null && layers[2].diffuseTexture != null)
            layers[4].diffuseTexture = layers[2].diffuseTexture;

        layers[5] = existing.Length > 5 && existing[5] != null
            ? existing[5]
            : LoadOrCreateTerrainLayer($"{TerrainDir}/TL_DryGrass.terrainlayer", new Vector2(12f, 12f), 0.08f);
        if (TryApplyYughuesMaterial(layers[5], new Vector2(12f, 12f), 0.08f, ref resizedTextures, "M_YFGM_Dry01", "M_YFGM_SoilWeeds", "Dry01", "SoilWeeds"))
            yughuesLayersWired++;
        else if (layers[5].diffuseTexture == null && layers[0].diffuseTexture != null)
        {
            layers[5].diffuseTexture = layers[0].diffuseTexture;
            layers[5].diffuseRemapMax = new Vector4(0.95f, 0.86f, 0.62f, 1f);
        }

        layers[6] = existing.Length > 6 && existing[6] != null
            ? existing[6]
            : LoadOrCreateTerrainLayer($"{TerrainDir}/TL_DesertSand.terrainlayer", new Vector2(12f, 12f), 0.06f);
        if (TryApplyYughuesMaterial(layers[6], new Vector2(12f, 12f), 0.06f, ref resizedTextures, "M_YFGM_SandySoil", "M_YFGM_Dry02", "M_YFGM_Dry03", "SandySoil"))
            yughuesLayersWired++;
        else if (layers[6].diffuseTexture == null && layers[3].diffuseTexture != null)
        {
            layers[6].diffuseTexture = layers[3].diffuseTexture;
            layers[6].diffuseRemapMax = new Vector4(1.0f, 0.90f, 0.66f, 1f);
        }

        // Capture existing Layer 3 (DirtRoad) weights before changing layer array length.
        int aRes = td.alphamapResolution;
        int prevLayerCount = td.alphamapLayers;
        float[,,] prevAlphas = prevLayerCount > 0 ? td.GetAlphamaps(0, 0, aRes, aRes) : null;

        td.terrainLayers = layers;

        // 2. Collect all tree trunk positions for Forest Floor painting.
        List<Vector2> treePositions = CollectAllTreeXZ();

        // 3. Paint non-destructive multi-biome splatmap (preserving Layer 3 DirtRoad!).
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;
        float[,,] alphas = new float[aRes, aRes, 7];

        int forestCells = 0;
        int cliffCells = 0;
        int desertCells = 0;

        // Spatial grid acceleration for fast tree-radius lookups across 512x512 alphamap.
        const float treeCellSize = 12f;
        Dictionary<Vector2Int, List<Vector2>> treeGrid = BuildTreeGrid(treePositions, treeCellSize);

        for (int zIdx = 0; zIdx < aRes; zIdx++)
        {
            float tz = (zIdx + 0.5f) / aRes;
            float wz = origin.z + tz * size.z;

            for (int xIdx = 0; xIdx < aRes; xIdx++)
            {
                float tx = (xIdx + 0.5f) / aRes;
                float wx = origin.x + tx * size.x;
                Vector2 pt = new Vector2(wx, wz);

                float roadW = (prevAlphas != null && prevLayerCount > 3) ? Mathf.Clamp01(prevAlphas[zIdx, xIdx, 3]) : 0f;
                float avail = Mathf.Max(0f, 1f - roadW);

                float hWorld = origin.y + td.GetInterpolatedHeight(tx, tz);
                float slope = td.GetSteepness(tx, tz);

                // --- River & Pond Pebbles (Layer 2) ---
                float riverX = TerrainUtility.GetRiverCenterX(wz);
                float distRiver = Mathf.Abs(wx - riverX);
                float shoreNoise = (Mathf.PerlinNoise((wx + 50f) * 0.085f, (wz + 90f) * 0.085f) - 0.5f) * 3.8f;
                float riverPebble = 1f - SmoothStep(RiverHalfWidth - 0.4f, RiverHalfWidth + 8.5f + shoreNoise, distRiver);
                if (hWorld > TerrainUtility.WaterSurfaceY + 0.12f) riverPebble *= 0.65f;

                float pondSigned = TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _);
                float pondPebble = 1f - SmoothStep(-0.4f, 7.0f + shoreNoise * 0.7f, pondSigned);
                if (hWorld > TerrainUtility.WaterSurfaceY + 0.12f) pondPebble *= 0.65f;
                float pebbleW = Mathf.Clamp01(Mathf.Max(riverPebble, pondPebble));

                // --- Steep Slopes Cliff Rock (Layer 4) ---
                float cliffW = SmoothStep(19f, 27f, slope) * (1f - pebbleW * 0.7f);
                if (cliffW > 0.2f) cliffCells++;

                // --- Desert Biome strictly on outer NW & SE edges opposite both cities (Layer 6) ---
                float desertNoise = (Mathf.PerlinNoise((wx + 220f) * 0.022f, (wz + 140f) * 0.022f) - 0.5f) * 18f;
                float distNW = Vector2.Distance(pt, DesertNW) + desertNoise;
                float distSE = Vector2.Distance(pt, DesertSE) + desertNoise;
                float minDesertDist = Mathf.Min(distNW, distSE);

                // Keep desert strictly on the outer NW/SE corners, well clear of both cities and the river valley.
                float villageGuard = SmoothStep(58f, 92f, Mathf.Min(Vector2.Distance(pt, Player1SW), Vector2.Distance(pt, Player2NE)));
                float waterGuard = SmoothStep(RiverHalfWidth + 10f, RiverHalfWidth + 28f, distRiver) * SmoothStep(8f, 22f, pondSigned);
                float desertW = (1f - SmoothStep(28f, 68f, minDesertDist)) * villageGuard * waterGuard * (1f - cliffW * 0.65f);
                if (desertW > 0.25f) desertCells++;

                // Transition ring of Dry Grass hugging the desert edge + subtle Perlin meadow breakup.
                float desertHalo = (1f - SmoothStep(50f, 92f, minDesertDist)) * (1f - desertW) * villageGuard * waterGuard;
                float meadowDryNoise = SmoothStep(0.60f, 0.82f, Mathf.PerlinNoise((wx + 310f) * 0.025f, (wz + 70f) * 0.025f)) * 0.32f;
                float dryGrassW = Mathf.Clamp01(desertHalo * 0.85f + meadowDryNoise * (1f - pebbleW) * (1f - desertW));

                // --- Forest Floor under Trees (Layer 1) ---
                float treeInfluence = EvaluateTreeFloorInfluence(pt, treeGrid, treeCellSize);
                float forestNoise = 0.75f + 0.5f * Mathf.PerlinNoise(wx * 0.14f, wz * 0.14f);
                float forestW = Mathf.Clamp01(treeInfluence * forestNoise) * (1f - pebbleW * 0.8f) * (1f - desertW * 0.7f);
                if (forestW > 0.2f) forestCells++;

                // --- Base Meadow Grass (Layer 0) fills remainder ---
                float nonGrassSum = forestW + pebbleW + cliffW + dryGrassW + desertW;
                float grassW = Mathf.Max(0.02f, 1f - nonGrassSum);
                if (desertW > 0.75f) grassW = 0f;

                float norm = grassW + forestW + pebbleW + cliffW + dryGrassW + desertW;
                if (norm <= 0.0001f) norm = 1f;

                alphas[zIdx, xIdx, 0] = (grassW / norm) * avail;
                alphas[zIdx, xIdx, 1] = (forestW / norm) * avail;
                alphas[zIdx, xIdx, 2] = (pebbleW / norm) * avail;
                alphas[zIdx, xIdx, 3] = roadW;
                alphas[zIdx, xIdx, 4] = (cliffW / norm) * avail;
                alphas[zIdx, xIdx, 5] = (dryGrassW / norm) * avail;
                alphas[zIdx, xIdx, 6] = (desertW / norm) * avail;
            }
        }

        td.SetAlphamaps(0, 0, alphas);
        EditorUtility.SetDirty(td);
        terrain.Flush();

        // Refresh GrassSpawner so lush tufts clear cleanly out of the NW/SE desert sand zones.
        GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.desertSandLayerIndex = 6;
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        string yughuesNote = yughuesLayersWired > 0
            ? $"wired {yughuesLayersWired}/5 Yughues ground materials (resized {resizedTextures} texture(s) to <=1024px)"
            : "Yughues pack not found in Assets/ yet — painted full 7-layer biome splatmap using fallback textures (re-run after importing Yughues to swap textures automatically!)";

        Debug.Log($"[TerrainBiomePainterTool] Done! {yughuesNote} | Trees={treePositions.Count}, ForestCells={forestCells}, CliffCells={cliffCells}, DesertCells={desertCells}. Layer 3 (TL_DirtRoad) preserved.");
    }

    private static bool TryApplyYughuesMaterial(TerrainLayer layer, Vector2 tileSize, float smoothness, ref int resizedCount, params string[] materialKeywords)
    {
        layer.tileSize = tileSize;
        layer.smoothness = smoothness;
        layer.metallic = 0f;

        Material foundMat = FindMaterialByKeywords(materialKeywords);
        if (foundMat == null)
        {
            EditorUtility.SetDirty(layer);
            return false;
        }

        Texture2D albedo = ExtractTexture(foundMat, "_BaseMap", "_MainTex");
        Texture2D normal = ExtractTexture(foundMat, "_BumpMap", "_NormalMap");

        if (albedo != null)
        {
            if (ClampTextureImporter(albedo, isNormal: false)) resizedCount++;
            layer.diffuseTexture = albedo;
            layer.diffuseRemapMax = Vector4.one;
        }
        if (normal != null)
        {
            if (ClampTextureImporter(normal, isNormal: true)) resizedCount++;
            layer.normalMapTexture = normal;
            layer.normalScale = 0.85f;
        }

        EditorUtility.SetDirty(layer);
        return albedo != null;
    }

    private static Material FindMaterialByKeywords(string[] keywords)
    {
        string[] guids = AssetDatabase.FindAssets("t:Material");
        for (int k = 0; k < keywords.Length; k++)
        {
            string kw = keywords[k].ToLowerInvariant();
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.ToLowerInvariant().Contains(kw))
                {
                    Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m != null) return m;
                }
            }
        }
        return null;
    }

    private static Texture2D ExtractTexture(Material mat, params string[] propNames)
    {
        for (int i = 0; i < propNames.Length; i++)
        {
            if (mat.HasProperty(propNames[i]))
            {
                Texture2D t = mat.GetTexture(propNames[i]) as Texture2D;
                if (t != null) return t;
            }
        }
        return null;
    }

    private static bool ClampTextureImporter(Texture2D tex, bool isNormal)
    {
        string path = AssetDatabase.GetAssetPath(tex);
        if (string.IsNullOrEmpty(path)) return false;
        TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) return false;

        bool dirty = false;
        if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
        if (ti.isReadable) { ti.isReadable = false; dirty = true; }
        if (isNormal && ti.textureType != TextureImporterType.NormalMap)
        {
            ti.textureType = TextureImporterType.NormalMap;
            dirty = true;
        }
        if (dirty) ti.SaveAndReimport();
        return dirty;
    }

    private static TerrainLayer LoadOrCreateTerrainLayer(string assetPath, Vector2 tileSize, float smoothness)
    {
        TerrainLayer tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(assetPath);
        if (tl == null)
        {
            tl = new TerrainLayer
            {
                tileSize = tileSize,
                smoothness = smoothness,
                metallic = 0f
            };
            AssetDatabase.CreateAsset(tl, assetPath);
        }
        return tl;
    }

    private static List<Vector2> CollectAllTreeXZ()
    {
        List<Vector2> list = new List<Vector2>(256);
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode n = nodes[i];
            if (n != null && n.resourceType == ResourceType.Wood)
            {
                list.Add(new Vector2(n.transform.position.x, n.transform.position.z));
            }
        }
        return list;
    }

    private static Dictionary<Vector2Int, List<Vector2>> BuildTreeGrid(List<Vector2> trees, float cellSize)
    {
        var grid = new Dictionary<Vector2Int, List<Vector2>>(128);
        for (int i = 0; i < trees.Count; i++)
        {
            Vector2Int key = new Vector2Int(Mathf.FloorToInt(trees[i].x / cellSize), Mathf.FloorToInt(trees[i].y / cellSize));
            if (!grid.TryGetValue(key, out List<Vector2> bucket))
            {
                bucket = new List<Vector2>(4);
                grid[key] = bucket;
            }
            bucket.Add(trees[i]);
        }
        return grid;
    }

    private static float EvaluateTreeFloorInfluence(Vector2 pt, Dictionary<Vector2Int, List<Vector2>> grid, float cellSize)
    {
        int cx = Mathf.FloorToInt(pt.x / cellSize);
        int cz = Mathf.FloorToInt(pt.y / cellSize);
        float influence = 0f;

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!grid.TryGetValue(new Vector2Int(cx + dx, cz + dz), out List<Vector2> bucket)) continue;
                for (int i = 0; i < bucket.Count; i++)
                {
                    float d = Vector2.Distance(pt, bucket[i]);
                    if (d < 7.5f)
                    {
                        influence += (1f - SmoothStep(1.4f, 7.5f, d)) * 0.55f;
                    }
                }
            }
        }
        return Mathf.Clamp01(influence);
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }
}
