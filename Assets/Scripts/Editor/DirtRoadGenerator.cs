using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Generates a warm packed-earth medieval Dirt Road TerrainLayer (Layer 3 on VillageTerrainData),
/// paints natural gently-curved dirt road paths connecting Campfire, Woodpile, and Well
/// (plus worn landmark aprons and an eastern footpath toward the river bank),
/// and rebuilds GrassSpawner so grass tufts clear cleanly off the roads.
/// </summary>
public static class DirtRoadGenerator
{
    private const string TerrainFolder = "Assets/Terrain";
    private const string DirtRoadTexPath = TerrainFolder + "/T_DirtRoadAlbedo.png";
    private const string DirtRoadLayerPath = TerrainFolder + "/TL_DirtRoad.terrainlayer";
    private const string RockNormalPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_nor_gl_4k.exr";

    private struct RoadSegment
    {
        public Vector2 a;
        public Vector2 b;
        public float halfWidth;
    }

    [MenuItem("Tools/MedievalSimulator/Paint Dirt Roads Between Landmarks")]
    public static void PaintDirtRoads()
    {
        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null)
        {
            terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        }

        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[DirtRoadGenerator] No active Terrain found in scene.");
            return;
        }

        EnsureFolder(TerrainFolder);

        // 1. Generate seamless packed-earth dirt texture & TerrainLayer (Layer 3).
        Texture2D dirtTex = CreateOrUpdateDirtRoadTexture();
        TerrainLayer dirtLayer = CreateOrUpdateDirtRoadLayer(dirtTex);
        int roadLayerIndex = EnsureDirtRoadTerrainLayer(terrain.terrainData, dirtLayer);

        // 2. Locate core village landmarks (Campfire, Woodpile, Well).
        Vector2 campfire = FindLandmarkXZ("Campfire", new Vector2(0f, 0f));
        Vector2 woodpile = FindLandmarkXZ("Woodpile", new Vector2(-6f, 4f));
        Vector2 well = FindLandmarkXZ("Well", new Vector2(6f, 4f));

        // Subtle eastern village approach path toward the river crossing bank (stays on dry land).
        Vector2 hubEast = (campfire + well) * 0.5f;
        Vector2 riverApproach = new Vector2(18.5f, Mathf.Clamp(campfire.y, -4f, 4f));

        // 3. Build curved polyline segments between landmarks.
        List<RoadSegment> segments = new List<RoadSegment>(64);
        AddCurvedPath(segments, campfire, woodpile, curveBend: 1.35f, halfWidth: 1.55f, steps: 14);
        AddCurvedPath(segments, campfire, well, curveBend: -1.25f, halfWidth: 1.45f, steps: 14);
        AddCurvedPath(segments, woodpile, well, curveBend: 1.55f, halfWidth: 1.30f, steps: 14);
        AddCurvedPath(segments, hubEast, riverApproach, curveBend: -1.10f, halfWidth: 1.25f, steps: 14);

        // 4. Paint splatmap Layer 3 onto VillageTerrainData cleanly (preserving riverbed water layer).
        PaintRoadAlphamap(terrain, roadLayerIndex, segments, campfire, woodpile, well);

        // 5. Rebuild GrassSpawner so grass clears off the packed dirt paths and feathers along shoulders.
        GrassSpawner grass = UnityEngine.Object.FindAnyObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.dirtRoadLayerIndex = roadLayerIndex;
            grass.dirtRoadClearThreshold = 0.28f;
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        EditorUtility.SetDirty(terrain.terrainData);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[DirtRoadGenerator] Painted dirt road network (Layer {roadLayerIndex}) connecting Campfire {campfire}, Woodpile {woodpile}, Well {well}, and river approach, and rebuilt GrassSpawner.");
    }

    private static void PaintRoadAlphamap(
        Terrain terrain,
        int roadLayerIndex,
        List<RoadSegment> segments,
        Vector2 campfire,
        Vector2 woodpile,
        Vector2 well)
    {
        TerrainData td = terrain.terrainData;
        int alphaW = td.alphamapWidth;
        int alphaH = td.alphamapHeight;
        int layers = td.alphamapLayers;

        float[,,] maps = td.GetAlphamaps(0, 0, alphaW, alphaH);
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;

        for (int zIdx = 0; zIdx < alphaH; zIdx++)
        {
            float tz = (float)zIdx / (alphaH - 1);
            float worldZ = origin.z + tz * size.z;

            for (int xIdx = 0; xIdx < alphaW; xIdx++)
            {
                float tx = (float)xIdx / (alphaW - 1);
                float worldX = origin.x + tx * size.x;
                Vector2 p = new Vector2(worldX, worldZ);

                // Reset previous road paint first so re-running this tool stays idempotent.
                float existingRoad = maps[zIdx, xIdx, roadLayerIndex];
                if (existingRoad > 0.0001f)
                {
                    maps[zIdx, xIdx, roadLayerIndex] = 0f;
                    float remSum = 0f;
                    for (int l = 0; l < layers; l++)
                    {
                        if (l != roadLayerIndex) remSum += maps[zIdx, xIdx, l];
                    }
                    if (remSum > 0.0001f)
                    {
                        for (int l = 0; l < layers; l++)
                        {
                            if (l != roadLayerIndex) maps[zIdx, xIdx, l] /= remSum;
                        }
                    }
                    else
                    {
                        maps[zIdx, xIdx, 0] = 1f;
                    }
                }

                // Skip wet shoreline / riverbed.
                float groundY = TerrainUtility.SampleHeight(new Vector3(worldX, 0f, worldZ));
                if (groundY < TerrainUtility.WaterSurfaceY + 0.30f)
                {
                    continue;
                }

                // Organic edge wobble so path borders feel hand-trodden.
                float edgeNoise = (Mathf.PerlinNoise(worldX * 0.28f + 17.3f, worldZ * 0.28f + 9.1f) - 0.5f) * 0.65f;

                float roadWeight = 0f;

                // Evaluate distance to all curved road segments.
                for (int s = 0; s < segments.Count; s++)
                {
                    float dist = DistanceToSegment(p, segments[s].a, segments[s].b) + edgeNoise * 0.45f;
                    float hw = segments[s].halfWidth;
                    float w = 1f - SmoothStep(hw * 0.55f, hw + 1.15f, dist);
                    if (w > roadWeight) roadWeight = w;
                }

                // Worn packed-earth plaza aprons around Campfire, Woodpile, and Well.
                roadWeight = Mathf.Max(roadWeight, EvaluatePlazaWeight(p, campfire, 2.75f, edgeNoise));
                roadWeight = Mathf.Max(roadWeight, EvaluatePlazaWeight(p, woodpile, 2.45f, edgeNoise));
                roadWeight = Mathf.Max(roadWeight, EvaluatePlazaWeight(p, well, 2.20f, edgeNoise));

                if (roadWeight <= 0.01f)
                {
                    continue;
                }

                // Subtle dappled dirt variation so center isn't overly flat/artificial.
                float mottling = 0.88f + Mathf.PerlinNoise(worldX * 0.55f, worldZ * 0.55f) * 0.12f;
                float finalRoad = Mathf.Clamp01(roadWeight * mottling);

                float remaining = 1f - finalRoad;
                float nonRoadSum = 0f;
                for (int l = 0; l < layers; l++)
                {
                    if (l != roadLayerIndex) nonRoadSum += maps[zIdx, xIdx, l];
                }

                if (nonRoadSum > 0.0001f)
                {
                    float scale = remaining / nonRoadSum;
                    for (int l = 0; l < layers; l++)
                    {
                        if (l != roadLayerIndex) maps[zIdx, xIdx, l] *= scale;
                    }
                }
                else
                {
                    maps[zIdx, xIdx, 0] = remaining;
                }

                maps[zIdx, xIdx, roadLayerIndex] = finalRoad;
            }
        }

        td.SetAlphamaps(0, 0, maps);
    }

    private static float EvaluatePlazaWeight(Vector2 p, Vector2 center, float radius, float edgeNoise)
    {
        float dist = Vector2.Distance(p, center) + edgeNoise * 0.55f;
        return 1f - SmoothStep(radius * 0.58f, radius + 1.1f, dist);
    }

    private static void AddCurvedPath(List<RoadSegment> list, Vector2 start, Vector2 end, float curveBend, float halfWidth, int steps)
    {
        Vector2 delta = end - start;
        if (delta.sqrMagnitude < 0.25f) return;

        Vector2 mid = (start + end) * 0.5f;
        Vector2 perp = new Vector2(-delta.y, delta.x).normalized;
        Vector2 control = mid + perp * curveBend;

        Vector2 prev = start;
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            float inv = 1f - t;
            Vector2 next = (inv * inv) * start + (2f * inv * t) * control + (t * t) * end;
            list.Add(new RoadSegment { a = prev, b = next, halfWidth = halfWidth });
            prev = next;
        }
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.00001f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    private static Vector2 FindLandmarkXZ(string name, Vector2 fallback)
    {
        GameObject go = GameObject.Find(name);
        if (go != null)
        {
            return new Vector2(go.transform.position.x, go.transform.position.z);
        }
        return fallback;
    }

    private static int EnsureDirtRoadTerrainLayer(TerrainData td, TerrainLayer dirtLayer)
    {
        TerrainLayer[] existing = td.terrainLayers;
        if (existing != null)
        {
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] == dirtLayer || (existing[i] != null && existing[i].name == "TL_DirtRoad"))
                {
                    existing[i] = dirtLayer;
                    td.terrainLayers = existing;
                    return i;
                }
            }
        }

        int oldLen = existing != null ? existing.Length : 0;
        TerrainLayer[] next = new TerrainLayer[oldLen + 1];
        for (int i = 0; i < oldLen; i++)
        {
            next[i] = existing[i];
        }
        next[oldLen] = dirtLayer;
        td.terrainLayers = next;
        return oldLen;
    }

    private static TerrainLayer CreateOrUpdateDirtRoadLayer(Texture2D dirtTex)
    {
        TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(DirtRoadLayerPath);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, DirtRoadLayerPath);
        }

        layer.diffuseTexture = dirtTex;
        layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RockNormalPath);
        layer.normalScale = 0.42f;
        layer.tileSize = new Vector2(5.5f, 5.5f);
        layer.tileOffset = Vector2.zero;
        layer.metallic = 0f;
        layer.smoothness = 0.06f;

        EditorUtility.SetDirty(layer);
        return layer;
    }

    private static Texture2D CreateOrUpdateDirtRoadTexture()
    {
        const int size = 512;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        Color[] pixels = new Color[size * size];

        Color baseEarth = new Color(0.55f, 0.44f, 0.30f, 1f);
        Color darkEarth = new Color(0.39f, 0.30f, 0.20f, 1f);
        Color lightSand = new Color(0.66f, 0.56f, 0.41f, 1f);
        Color pebbleCol = new Color(0.52f, 0.50f, 0.46f, 1f);

        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;

                // Tileable periodic multi-octave earth grain.
                float n1 = TileableNoise(u, v, 4f, 11.3f);
                float n2 = TileableNoise(u, v, 12f, 37.9f);
                float n3 = TileableNoise(u, v, 32f, 83.2f);
                float pebble = TileableNoise(u, v, 64f, 141.7f);

                Color c = Color.Lerp(darkEarth, baseEarth, Mathf.Clamp01(n1 * 0.65f + n2 * 0.35f));
                c = Color.Lerp(c, lightSand, Mathf.Clamp01((n2 - 0.52f) * 1.4f + (n3 - 0.5f) * 0.4f));

                if (pebble > 0.78f)
                {
                    float pt = Mathf.InverseLerp(0.78f, 0.92f, pebble);
                    c = Color.Lerp(c, pebbleCol, pt * 0.55f);
                }

                pixels[y * size + x] = c;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        byte[] png = tex.EncodeToPNG();
        UnityEngine.Object.DestroyImmediate(tex);

        string fullPath = Path.Combine(Directory.GetCurrentDirectory(), DirtRoadTexPath);
        File.WriteAllBytes(fullPath, png);
        AssetDatabase.ImportAsset(DirtRoadTexPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(DirtRoadTexPath) as TextureImporter;
        if (importer != null)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 512;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(DirtRoadTexPath);
    }

    private static float TileableNoise(float u, float v, float freq, float seed)
    {
        // Seamless 2D periodic blending across [0..1] boundaries.
        float x = u * freq;
        float y = v * freq;
        float n00 = Mathf.PerlinNoise(x + seed, y + seed);
        float n10 = Mathf.PerlinNoise(x - freq + seed, y + seed);
        float n01 = Mathf.PerlinNoise(x + seed, y - freq + seed);
        float n11 = Mathf.PerlinNoise(x - freq + seed, y - freq + seed);

        float bx = SmoothStep(0f, 1f, u);
        float by = SmoothStep(0f, 1f, v);
        float nx0 = Mathf.Lerp(n00, n10, bx);
        float nx1 = Mathf.Lerp(n01, n11, bx);
        return Mathf.Lerp(nx0, nx1, by);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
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
