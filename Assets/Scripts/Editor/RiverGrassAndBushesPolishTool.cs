using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click polish tool that:
/// 1. Carves the eastern river cleanly from edge to edge across the entire 240x240m map
///    (Z = -120 to +120), repaints TL_RiverbedPebbles along the full riverbed, and extends
///    RiverWater & RiverNavBlocker to Z = -121..+121 so there is no visible start/cutoff.
/// 2. Upgrades GrassSpawner to render lush GPU-instanced Forest Stylized (Beech) grass patches
///    plus clover & white Wood Sorrel flower patches across the expanded valley.
/// 3. Scatters ~95 decorative woodland Forest Bushes (polygon canopy + alpha-clipped leaf cards,
///    zero colliders, GPU instanced) around forest edges, tree trunks, and hillsides under [Environment]/ForestBushes.
/// </summary>
public static class RiverGrassAndBushesPolishTool
{
    private const string RiverWaterMeshPath = "Assets/Terrain/RiverWaterMesh.asset";
    private const string RiverNavBlockerMeshPath = "Assets/Terrain/RiverNavBlockerMesh.asset";
    private const string GrassPatchPrefabPath = "Assets/Sonny7 Creations/StylizedBeechForest/Prefabs/Grass/SM_SBF_Grass_Patch_00_.prefab";
    private const string CloverFlowerPrefabPath = "Assets/Sonny7 Creations/StylizedBeechForest/Prefabs/Plants And Flowers/SM_SBF_Clover_WoodSorrel_Patch_00_.prefab";
    private const string GrassMatPath = "Assets/Sonny7 Creations/StylizedBeechForest/Materials/Grass/M_SBF_Grass_Cut.mat";
    private const string CloverMatPath = "Assets/Sonny7 Creations/StylizedBeechForest/Materials/Plants And Flowers/M_SBF_WoodSorrel_Clover.mat";

    private const float RiverHalfWidth = 4.1f;
    private const float RiverBankBlendRadius = 12.5f;
    private const float RiverbedBottomY = -1.90f;
    private const int ForestBushTargetCount = 95;

    [MenuItem("Tools/MedievalSimulator/Fix Full River, Stylized Grass & Forest Bushes")]
    public static void RunPolish()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain != null && terrain.terrainData != null)
        {
            CarveFullLengthRiverEdgeToEdge(terrain);
            RebuildEdgeToEdgeRiverMeshes(terrain);
        }

        UpgradeGrassSpawnerToStylizedBeech();
        int bushCount = PopulateForestBushes();

        if (terrain != null)
        {
            NavMeshSurface surface = terrain.GetComponent<NavMeshSurface>();
            if (surface != null)
            {
                surface.BuildNavMesh();
                EditorUtility.SetDirty(surface);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[RiverGrassAndBushesPolishTool] Carved full edge-to-edge river across 240m map, upgraded GrassSpawner to Forest Stylized (Beech) grass + clovers/flowers, and spawned {bushCount} forest bushes.");
    }

    private static void CarveFullLengthRiverEdgeToEdge(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;
        int hRes = td.heightmapResolution;

        float[,] heights = td.GetHeights(0, 0, hRes, hRes);

        for (int zIdx = 0; zIdx < hRes; zIdx++)
        {
            float tz = (float)zIdx / (hRes - 1);
            float wz = origin.z + tz * size.z;
            float riverCenterX = TerrainUtility.GetRiverCenterX(wz);
            float localHalfW = RiverHalfWidth + Mathf.Sin(wz * 0.11f + 0.7f) * 0.45f;

            for (int xIdx = 0; xIdx < hRes; xIdx++)
            {
                float tx = (float)xIdx / (hRes - 1);
                float wx = origin.x + tx * size.x;
                float distToRiver = Mathf.Abs(wx - riverCenterX);
                if (distToRiver > RiverBankBlendRadius + 5f) continue;

                float currentY = origin.y + heights[zIdx, xIdx] * size.y;

                // Grade hillsides gently into a natural river floodplain all the way to both map borders.
                float bankGradeT = 1f - SmoothStep(localHalfW + 1.0f, RiverBankBlendRadius + 4.5f, distToRiver);
                float floodplainY = 0.22f + Mathf.PerlinNoise((wx + 80f) * 0.05f, (wz + 40f) * 0.05f) * 0.22f;
                float gradedY = Mathf.Lerp(currentY, Mathf.Min(currentY, floodplainY), bankGradeT);

                // Smooth U-shaped channel down to RiverbedBottomY.
                float channelT = 1f - SmoothStep(localHalfW * 0.35f, localHalfW + 1.8f, distToRiver);
                float trough = Mathf.Pow(Mathf.Clamp01(channelT), 1.35f);
                float bedJitter = (Mathf.PerlinNoise(wx * 0.22f, wz * 0.22f) - 0.5f) * 0.14f;
                float carvedY = Mathf.Lerp(gradedY, RiverbedBottomY + bedJitter, trough);

                heights[zIdx, xIdx] = Mathf.Clamp01((carvedY - origin.y) / size.y);
            }
        }

        td.SetHeights(0, 0, heights);

        // Paint wet pebble riverbed (Layer 2) seamlessly along the entire 240m channel.
        int aRes = td.alphamapResolution;
        int layers = td.alphamapLayers;
        if (layers >= 3)
        {
            float[,,] alphas = td.GetAlphamaps(0, 0, aRes, aRes);
            for (int zIdx = 0; zIdx < aRes; zIdx++)
            {
                float nz = (zIdx + 0.5f) / aRes;
                float wz = origin.z + nz * size.z;
                float riverCenterX = TerrainUtility.GetRiverCenterX(wz);
                float localHalfW = RiverHalfWidth + Mathf.Sin(wz * 0.11f + 0.7f) * 0.45f;

                for (int xIdx = 0; xIdx < aRes; xIdx++)
                {
                    float nx = (xIdx + 0.5f) / aRes;
                    float wx = origin.x + nx * size.x;
                    float distToRiver = Mathf.Abs(wx - riverCenterX);
                    if (distToRiver > localHalfW + 3.5f) continue;

                    float shoreNoise = (Mathf.PerlinNoise(wx * 0.18f, wz * 0.18f) - 0.5f) * 1.0f;
                    float pebbleW = 1f - SmoothStep(localHalfW - 0.3f, localHalfW + 2.2f + shoreNoise, distToRiver);
                    float worldY = origin.y + td.GetInterpolatedHeight(nx, nz);
                    if (worldY < TerrainUtility.WaterSurfaceY + 0.12f)
                    {
                        pebbleW = Mathf.Max(pebbleW, 0.94f);
                    }

                    pebbleW = Mathf.Clamp01(pebbleW);
                    if (pebbleW <= 0.01f) continue;

                    float targetPebble = Mathf.Max(alphas[zIdx, xIdx, 2], pebbleW);
                    float otherSum = 0f;
                    for (int l = 0; l < layers; l++) if (l != 2) otherSum += alphas[zIdx, xIdx, l];
                    float rem = Mathf.Max(0f, 1f - targetPebble);
                    for (int l = 0; l < layers; l++)
                    {
                        alphas[zIdx, xIdx, l] = (l == 2) ? targetPebble : (otherSum > 0.0001f ? (alphas[zIdx, xIdx, l] / otherSum) * rem : 0f);
                    }
                }
            }
            td.SetAlphamaps(0, 0, alphas);
        }

        EditorUtility.SetDirty(td);
        terrain.Flush();
    }

    private static void RebuildEdgeToEdgeRiverMeshes(Terrain terrain)
    {
        Vector3 origin = terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        float minZ = origin.z - 1.5f;
        float maxZ = origin.z + size.z + 1.5f;

        Mesh waterMesh = BuildRiverRibbonMesh(minZ, maxZ, 140, 8, RiverHalfWidth + 1.4f, TerrainUtility.WaterSurfaceY);
        SaveMeshAsset(waterMesh, RiverWaterMeshPath);
        Mesh savedWater = AssetDatabase.LoadAssetAtPath<Mesh>(RiverWaterMeshPath);

        GameObject riverWater = GameObject.Find("[Environment]/River/RiverWater") ?? GameObject.Find("RiverWater");
        if (riverWater != null)
        {
            riverWater.transform.position = Vector3.zero;
            riverWater.transform.rotation = Quaternion.identity;
            riverWater.transform.localScale = Vector3.one;
            MeshFilter mf = riverWater.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = savedWater;
            EditorUtility.SetDirty(riverWater);
        }

        Mesh blockerMesh = BuildRiverRibbonMesh(minZ, maxZ, 90, 2, RiverHalfWidth - 0.1f, TerrainUtility.WaterSurfaceY);
        SaveMeshAsset(blockerMesh, RiverNavBlockerMeshPath);
        Mesh savedBlocker = AssetDatabase.LoadAssetAtPath<Mesh>(RiverNavBlockerMeshPath);

        Transform blockerT = terrain.transform.Find("RiverNavBlocker");
        if (blockerT != null)
        {
            blockerT.position = Vector3.zero;
            blockerT.rotation = Quaternion.identity;
            blockerT.localScale = Vector3.one;
            MeshCollider mc = blockerT.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = savedBlocker;
            EditorUtility.SetDirty(blockerT);
        }
    }

    private static void UpgradeGrassSpawnerToStylizedBeech()
    {
        GrassSpawner spawner = Object.FindAnyObjectByType<GrassSpawner>();
        if (spawner == null) return;

        Mesh grassMesh = ExtractMeshFromPrefab(GrassPatchPrefabPath);
        Mesh cloverMesh = ExtractMeshFromPrefab(CloverFlowerPrefabPath);
        Material grassMat = AssetDatabase.LoadAssetAtPath<Material>(GrassMatPath);
        Material cloverMat = AssetDatabase.LoadAssetAtPath<Material>(CloverMatPath);

        if (grassMat != null)
        {
            grassMat.enableInstancing = true;
            EditorUtility.SetDirty(grassMat);
        }
        if (cloverMat != null)
        {
            cloverMat.enableInstancing = true;
            EditorUtility.SetDirty(cloverMat);
        }

        spawner.customGrassMesh = grassMesh;
        spawner.grassMaterial = grassMat != null ? grassMat : spawner.grassMaterial;
        spawner.customAccentMesh = cloverMesh;
        spawner.accentMaterial = cloverMat;
        spawner.accentRatio = 0.26f;
        spawner.areaHalfSize = 108f;
        spawner.meadowTuftCount = 7200;
        spawner.extraTuftsPerTree = 34;
        spawner.widthRange = new Vector2(0.72f, 1.18f);
        spawner.heightRange = new Vector2(0.68f, 1.12f);

        spawner.RebuildGrass();
        EditorUtility.SetDirty(spawner);
    }

    private static int PopulateForestBushes()
    {
        Mesh stemsMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_BerryBush_Stems.asset");
        Mesh canopyA = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_BerryBush_Canopy_A.asset");
        Mesh canopyB = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_BerryBush_Canopy_B.asset");
        Mesh leafCards = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Resources/Mesh_BerryBush_LeafCards.asset");

        Material stemMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Realistic Tree/Source/Materials/URP/Bark/Ash_Bark.mat");
        Material bushLeafMat = LoadOrCreateBushMaterial("Assets/Materials/M_ForestBushFoliage.mat", new Color(0.24f, 0.42f, 0.18f));
        Material bushCardMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sonny7 Creations/StylizedBeechForest/Materials/BeechTrees/BeechLeaves/M_SBF_TreeLeaves_2k_01.mat") ?? bushLeafMat;

        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform oldBushes = envRoot.Find("ForestBushes");
        if (oldBushes != null) Object.DestroyImmediate(oldBushes.gameObject);

        GameObject bushesRoot = new GameObject("ForestBushes");
        bushesRoot.transform.SetParent(envRoot, false);

        List<Vector2> treePositions = new List<Vector2>(256);
        List<Vector2> blockedPositions = new List<Vector2>(96);

        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null) continue;
            Vector2 xz = new Vector2(nodes[i].transform.position.x, nodes[i].transform.position.z);
            if (nodes[i].resourceType == ResourceType.Wood) treePositions.Add(xz);
            else blockedPositions.Add(xz);
        }

        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] != null) blockedPositions.Add(new Vector2(landmarks[i].transform.position.x, landmarks[i].transform.position.z));
        }

        List<Vector2> placedBushes = new List<Vector2>(ForestBushTargetCount);
        System.Random rng = new System.Random(55109);
        int placed = 0;
        int attempts = 0;

        while (placed < ForestBushTargetCount && attempts < ForestBushTargetCount * 24)
        {
            attempts++;

            // 70% tucked near forest trees, 30% scattered on outer hillsides.
            float x, z;
            if (treePositions.Count > 0 && rng.NextDouble() < 0.72)
            {
                Vector2 tree = treePositions[rng.Next(treePositions.Count)];
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = 1.6f + (float)rng.NextDouble() * 3.8f;
                x = tree.x + Mathf.Cos(ang) * dist;
                z = tree.y + Mathf.Sin(ang) * dist;
            }
            else
            {
                x = (float)(rng.NextDouble() * 196.0 - 98.0);
                z = (float)(rng.NextDouble() * 196.0 - 98.0);
            }

            if (Mathf.Abs(x) > 106f || Mathf.Abs(z) > 106f) continue;
            if (Mathf.Sqrt(x * x + z * z) < 16.5f) continue; // Keep village clearing open

            Vector3 pos = new Vector3(x, 0f, z);
            pos.y = TerrainUtility.SampleHeight(pos);

            if (TerrainUtility.IsUnderwater(pos, 0.30f)) continue;
            if (Mathf.Abs(x - TerrainUtility.GetRiverCenterX(z)) < 6.0f) continue;
            if (Vector2.Distance(new Vector2(x, z), new Vector2(TerrainUtility.PondCenter.x, TerrainUtility.PondCenter.z)) < TerrainUtility.PondRadius + 2.2f) continue;
            if (TerrainUtility.SampleLayerWeight(pos, 3) > 0.14f) continue; // Keep dirt roads clear
            if (TerrainUtility.SampleSlopeDegrees(pos) > 27f) continue;

            if (!HasClearance(blockedPositions, x, z, 4.2f)) continue;
            if (!HasClearance(placedBushes, x, z, 2.4f)) continue;

            GameObject bush = new GameObject($"ForestBush_{placed + 1}");
            bush.transform.SetParent(bushesRoot.transform, false);
            bush.transform.position = new Vector3(x, pos.y - 0.06f, z);
            bush.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
            float scale = 0.72f + (float)rng.NextDouble() * 0.68f;
            bush.transform.localScale = new Vector3(scale, scale * (0.85f + (float)rng.NextDouble() * 0.3f), scale);

            if (stemsMesh != null) AddMeshChild(bush.transform, "Stems", stemsMesh, stemMat);
            Mesh canopy = (placed % 2 == 0) ? canopyA : canopyB;
            if (canopy != null) AddMeshChild(bush.transform, "Canopy", canopy, bushLeafMat);
            if (leafCards != null) AddMeshChild(bush.transform, "LeafCards", leafCards, bushCardMat);

            placedBushes.Add(new Vector2(x, z));
            placed++;
        }

        return placed;
    }

    private static void AddMeshChild(Transform parent, string name, Mesh mesh, Material mat)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        MeshFilter mf = child.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = child.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static Mesh ExtractMeshFromPrefab(string prefabPath)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return null;
        MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>(true);
        return mf != null ? mf.sharedMesh : null;
    }

    private static Material LoadOrCreateBushMaterial(string path, Color color)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(s);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Smoothness", 0.10f);
        mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Mesh BuildRiverRibbonMesh(float minZ, float maxZ, int lengthSteps, int widthSteps, float halfW, float yHeight)
    {
        Mesh mesh = new Mesh { name = "RiverRibbonMesh" };
        int cols = widthSteps + 1;
        int rows = lengthSteps + 1;
        Vector3[] verts = new Vector3[cols * rows];
        Vector2[] uvs = new Vector2[cols * rows];
        Vector3[] normals = new Vector3[cols * rows];

        for (int r = 0; r < rows; r++)
        {
            float tz = (float)r / lengthSteps;
            float wz = Mathf.Lerp(minZ, maxZ, tz);
            float cx = TerrainUtility.GetRiverCenterX(wz);

            for (int c = 0; c < cols; c++)
            {
                float tx = (float)c / widthSteps;
                float wx = cx + Mathf.Lerp(-halfW, halfW, tx);
                int idx = r * cols + c;
                verts[idx] = new Vector3(wx, yHeight, wz);
                uvs[idx] = new Vector2(tx, tz * 18f);
                normals[idx] = Vector3.up;
            }
        }

        List<int> tris = new List<int>(lengthSteps * widthSteps * 6);
        for (int r = 0; r < lengthSteps; r++)
        {
            for (int c = 0; c < widthSteps; c++)
            {
                int a = r * cols + c;
                int b = a + 1;
                int d = a + cols;
                int e = d + 1;
                tris.Add(a); tris.Add(d); tris.Add(b);
                tris.Add(b); tris.Add(d); tris.Add(e);
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.normals = normals;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void SaveMeshAsset(Mesh mesh, string path)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
        }
        else
        {
            AssetDatabase.CreateAsset(mesh, path);
        }
    }

    private static bool HasClearance(List<Vector2> list, float x, float z, float minDist)
    {
        float sq = minDist * minDist;
        for (int i = 0; i < list.Count; i++)
        {
            float dx = x - list[i].x;
            float dz = z - list[i].y;
            if (dx * dx + dz * dz < sq) return false;
        }
        return true;
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }

    private static Transform FindOrCreateGroup(string name, Transform parent)
    {
        if (parent == null)
        {
            GameObject existing = GameObject.Find(name);
            if (existing != null) return existing.transform;
            return new GameObject(name).transform;
        }
        Transform found = parent.Find(name);
        if (found != null) return found;
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child.transform;
    }
}
