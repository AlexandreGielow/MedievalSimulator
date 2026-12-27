using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Upgrades the flat Ground plane in SampleScene into a Unity Terrain with
/// a flat village clearing at Y = 0 and gentle rolling hills around the valley,
/// preserving the 80% grass / 20% rocky forest floor aesthetic via URP TerrainLayers.
/// </summary>
public static class TerrainUpgradeTool
{
    private const string TerrainFolder = "Assets/Terrain";
    private const string TerrainDataPath = TerrainFolder + "/VillageTerrainData.asset";
    private const string TerrainMaterialPath = TerrainFolder + "/M_VillageTerrainURP.mat";
    private const string GrassLayerPath = TerrainFolder + "/TL_GrassMeadow.terrainlayer";
    private const string RockLayerPath = TerrainFolder + "/TL_RockyForestFloor.terrainlayer";

    private const string GrassAlbedoPath = "Assets/Textures/Forest/forrest_ground_01_diff_4k.jpg";
    private const string GrassNormalPath = "Assets/Textures/Forest/forrest_ground_01_nor_gl_4k.exr";
    private const string RockAlbedoPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_diff_4k.jpg";
    private const string RockNormalPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_nor_gl_4k.exr";

    // 160x160m terrain centered at world (0,0), resting at Y = -4 so the flat village clearing
    // stays at world Y = 0 while leaving 4m of vertical depth below Y = 0 for future riverbed carving.
    private const float TerrainWidth = 160f;
    private const float TerrainLength = 160f;
    private const float TerrainHeight = 28f;
    private const float TerrainBaseOffsetY = -4f;
    private const float VillageElevationWorldY = 0f;

    private const int HeightmapResolution = 513;
    private const int AlphamapResolution = 512;

    [MenuItem("Tools/MedievalSimulator/Upgrade Ground To Rolling Terrain")]
    public static void UpgradeGroundToRollingTerrain()
    {
        EnsureFolder(TerrainFolder);

        // 1. Ensure ground textures are imported cleanly with Repeat wrapping & NormalMap type.
        EnsureTextureImport(GrassAlbedoPath, false);
        EnsureTextureImport(GrassNormalPath, true);
        EnsureTextureImport(RockAlbedoPath, false);
        EnsureTextureImport(RockNormalPath, true);

        // 2. Create/update URP TerrainLayers and URP Terrain Lit material.
        TerrainLayer grassLayer = CreateOrUpdateTerrainLayer(
            GrassLayerPath,
            GrassAlbedoPath,
            GrassNormalPath,
            new Vector2(10f, 10f),
            normalScale: 0.35f,
            smoothness: 0.08f,
            tint: new Color(0.72f, 0.88f, 0.58f, 1f));

        TerrainLayer rockLayer = CreateOrUpdateTerrainLayer(
            RockLayerPath,
            RockAlbedoPath,
            RockNormalPath,
            new Vector2(8.5f, 8.5f),
            normalScale: 0.45f,
            smoothness: 0.10f,
            tint: new Color(0.88f, 0.88f, 0.86f, 1f));

        Material terrainMat = CreateOrUpdateTerrainMaterial(TerrainMaterialPath);

        // 3. Create/update TerrainData asset.
        TerrainData terrainData = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
        if (terrainData == null)
        {
            terrainData = new TerrainData();
            AssetDatabase.CreateAsset(terrainData, TerrainDataPath);
        }

        terrainData.heightmapResolution = HeightmapResolution;
        terrainData.alphamapResolution = AlphamapResolution;
        terrainData.baseMapResolution = 512;
        terrainData.size = new Vector3(TerrainWidth, TerrainHeight, TerrainLength);
        terrainData.terrainLayers = new TerrainLayer[] { grassLayer, rockLayer };

        // 4. Sculpt rolling hills with a flat central village clearing.
        float[,] heights = GenerateRollingValleyHeights(HeightmapResolution);
        terrainData.SetHeights(0, 0, heights);

        // 5. Paint splatmaps (~80% grass / ~20% rocky forest floor + steeper hillside rock).
        List<Vector3> rockyNodePositions = CollectRockyNodePositions();
        float[,,] alphamaps = GenerateValleyAlphamaps(terrainData, AlphamapResolution, rockyNodePositions);
        terrainData.SetAlphamaps(0, 0, alphamaps);

        EditorUtility.SetDirty(terrainData);
        AssetDatabase.SaveAssets();

        // 6. Replace flat Ground plane (or update existing Terrain) under [Environment].
        Transform envGroup = FindOrCreateEnvironmentGroup();
        GameObject oldGround = FindGroundObject(envGroup);

        NavMeshSurfaceSnapshot navSnapshot = CaptureNavMeshSettings(oldGround);
        int oldSiblingIndex = oldGround != null ? oldGround.transform.GetSiblingIndex() : 0;

        Terrain terrainComp = oldGround != null ? oldGround.GetComponent<Terrain>() : null;
        GameObject terrainGo;

        if (terrainComp != null)
        {
            terrainGo = oldGround;
            terrainComp.terrainData = terrainData;
            TerrainCollider existingCol = terrainGo.GetComponent<TerrainCollider>();
            if (existingCol == null)
            {
                existingCol = terrainGo.AddComponent<TerrainCollider>();
            }
            existingCol.terrainData = terrainData;
        }
        else
        {
            if (oldGround != null)
            {
                Object.DestroyImmediate(oldGround);
            }

            terrainGo = Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "Ground";
            terrainGo.transform.SetParent(envGroup, false);
            terrainGo.transform.SetSiblingIndex(oldSiblingIndex);
            terrainComp = terrainGo.GetComponent<Terrain>();
        }

        terrainGo.transform.position = new Vector3(-TerrainWidth * 0.5f, TerrainBaseOffsetY, -TerrainLength * 0.5f);
        terrainGo.transform.rotation = Quaternion.identity;
        terrainGo.transform.localScale = Vector3.one;
        terrainGo.isStatic = true;

        terrainComp.materialTemplate = terrainMat;
        terrainComp.heightmapPixelError = 4f;
        terrainComp.basemapDistance = 300f;
        terrainComp.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        terrainComp.drawInstanced = true;
        terrainComp.Flush();
        EditorUtility.SetDirty(terrainComp);

        // 7. Restore/attach NavMeshSurface onto Ground and bake over the new Terrain.
        NavMeshSurface navSurface = terrainGo.GetComponent<NavMeshSurface>();
        if (navSurface == null)
        {
            navSurface = terrainGo.AddComponent<NavMeshSurface>();
        }
        ApplyNavMeshSettings(navSurface, navSnapshot);

        // 8. Snap all scene objects (trees, rocks, landmarks, buildings, villagers) onto the terrain surface.
        int snappedCount = SnapAllSceneObjectsToTerrain(terrainComp);

        // 9. Rebuild GrassSpawner so grass tufts hug the rolling hills.
        GrassSpawner grass = Object.FindFirstObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.areaHalfSize = 58f;
            grass.meadowTuftCount = 6200;
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        // 10. Rebake all NavMeshSurfaces in the scene.
        NavMeshSurface[] allSurfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        for (int i = 0; i < allSurfaces.Length; i++)
        {
            allSurfaces[i].BuildNavMesh();
            EditorUtility.SetDirty(allSurfaces[i]);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        Debug.Log($"[MedievalSimulator] Upgraded Ground to {TerrainWidth}x{TerrainLength}m Unity Terrain (clearing Y={VillageElevationWorldY}, baseY={TerrainBaseOffsetY}), snapped {snappedCount} objects, rebuilt grass, and baked {allSurfaces.Length} NavMeshSurface(s).");
    }

    [MenuItem("Tools/MedievalSimulator/Snap Scene Objects To Terrain")]
    public static void SnapSceneObjectsMenu()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindFirstObjectByType<Terrain>();
        if (terrain == null)
        {
            Debug.LogWarning("[MedievalSimulator] No Terrain found in the active scene.");
            return;
        }

        int count = SnapAllSceneObjectsToTerrain(terrain);
        GrassSpawner grass = Object.FindFirstObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[MedievalSimulator] Snapped {count} scene objects to Terrain and rebuilt grass.");
    }

    private static float[,] GenerateRollingValleyHeights(int res)
    {
        float[,] raw = new float[res, res];
        float baseNormalizedY = (VillageElevationWorldY - TerrainBaseOffsetY) / TerrainHeight;

        for (int zIdx = 0; zIdx < res; zIdx++)
        {
            float tz = (float)zIdx / (res - 1);
            float worldZ = (tz - 0.5f) * TerrainLength;

            for (int xIdx = 0; xIdx < res; xIdx++)
            {
                float tx = (float)xIdx / (res - 1);
                float worldX = (tx - 0.5f) * TerrainWidth;

                float dist = Mathf.Sqrt(worldX * worldX + worldZ * worldZ);

                // Keep central village clearing (radius <= 18m) completely flat at world Y = 0.
                float innerBlend = SmoothStep(18f, 34f, dist);
                float outerBlend = SmoothStep(32f, 74f, dist);

                // Gentle multi-octave rolling hills.
                float h1 = Mathf.PerlinNoise((worldX + 213.4f) * 0.018f, (worldZ + 147.9f) * 0.018f);
                float h2 = Mathf.PerlinNoise((worldX + 511.2f) * 0.042f, (worldZ + 389.1f) * 0.042f);
                float h3 = Mathf.PerlinNoise((worldX + 87.6f) * 0.085f, (worldZ + 622.3f) * 0.085f);

                // Combined rolling undulation in [0..1], slightly biased upward for gentle hills.
                float hillNoise = h1 * 0.62f + h2 * 0.28f + h3 * 0.10f;

                // Subtle mid-valley swells (+0.4m to +3.2m around perimeter trees & mines, gentle walkable slopes).
                float midElevation = innerBlend * (0.35f + hillNoise * 2.85f);

                // Scenic outer hills rising softly around the valley rim (+2m to +9.5m).
                float rimElevation = outerBlend * (2.2f + hillNoise * 7.8f);

                // Keep a soft, wide rolling meadow valley along the eastern flank (around X = +27, gentle S-curve)
                // so the upcoming River & Bridge task flows through natural low ground without harsh cliffs.
                float riverPathCenterX = 27.5f + Mathf.Sin(worldZ * 0.045f) * 6.0f;
                float distToRiverCorridor = Mathf.Abs(worldX - riverPathCenterX);
                float corridorFactor = SmoothStep(8f, 32f, distToRiverCorridor);
                float passAttenuation = Mathf.Lerp(0.32f, 1.0f, corridorFactor);

                float worldY = VillageElevationWorldY + (midElevation + rimElevation) * passAttenuation;
                float normalizedY = Mathf.Clamp01((worldY - TerrainBaseOffsetY) / TerrainHeight);
                raw[zIdx, xIdx] = normalizedY;
            }
        }

        // Apply 2 light smoothing passes so slopes are silky smooth for NavMesh and building placement.
        float[,] smoothed = BoxBlurHeights(raw, res, 2);
        // Re-lock the central village clearing (radius <= 17.5m) cleanly to exact Y = 0.
        for (int zIdx = 0; zIdx < res; zIdx++)
        {
            float tz = (float)zIdx / (res - 1);
            float worldZ = (tz - 0.5f) * TerrainLength;
            for (int xIdx = 0; xIdx < res; xIdx++)
            {
                float tx = (float)xIdx / (res - 1);
                float worldX = (tx - 0.5f) * TerrainWidth;
                float dist = Mathf.Sqrt(worldX * worldX + worldZ * worldZ);
                if (dist < 20f)
                {
                    float t = SmoothStep(17.5f, 20f, dist);
                    smoothed[zIdx, xIdx] = Mathf.Lerp(baseNormalizedY, smoothed[zIdx, xIdx], t);
                }
            }
        }

        return smoothed;
    }

    private static float[,] BoxBlurHeights(float[,] src, int res, int passes)
    {
        float[,] a = (float[,])src.Clone();
        float[,] b = new float[res, res];

        for (int p = 0; p < passes; p++)
        {
            for (int z = 0; z < res; z++)
            {
                int zMin = Mathf.Max(0, z - 1);
                int zMax = Mathf.Min(res - 1, z + 1);
                for (int x = 0; x < res; x++)
                {
                    int xMin = Mathf.Max(0, x - 1);
                    int xMax = Mathf.Min(res - 1, x + 1);

                    float sum = 0f;
                    int count = 0;
                    for (int zz = zMin; zz <= zMax; zz++)
                    {
                        for (int xx = xMin; xx <= xMax; xx++)
                        {
                            sum += a[zz, xx];
                            count++;
                        }
                    }

                    b[z, x] = sum / count;
                }
            }

            float[,] tmp = a;
            a = b;
            b = tmp;
        }

        return a;
    }

    private static float[,,] GenerateValleyAlphamaps(TerrainData td, int res, List<Vector3> rockyNodes)
    {
        float[,,] map = new float[res, res, 2];

        for (int zIdx = 0; zIdx < res; zIdx++)
        {
            float nz = (zIdx + 0.5f) / res;
            float worldZ = (nz - 0.5f) * TerrainLength;

            for (int xIdx = 0; xIdx < res; xIdx++)
            {
                float nx = (xIdx + 0.5f) / res;
                float worldX = (nx - 0.5f) * TerrainWidth;

                // Match the organic ~80% Grass / ~20% Rocky Forest Floor noise blend.
                float n1 = Mathf.PerlinNoise((worldX + 312.7f) * 0.06f, (worldZ + 194.3f) * 0.06f);
                float n2 = Mathf.PerlinNoise((worldX + 71.1f) * 0.13f, (worldZ + 528.9f) * 0.13f);
                float organic = Mathf.Clamp01(((n1 * 0.68f + n2 * 0.32f) - 0.5f) * 1.48f + 0.5f);
                float rockWeight = SmoothStep(0.66f, 0.90f, organic) * 0.85f;

                // Blend in rocky forest floor on steeper hillside slopes (> 14 deg).
                float slope = td.GetSteepness(nx, nz);
                float slopeRock = SmoothStep(13f, 27f, slope);
                rockWeight = Mathf.Max(rockWeight, slopeRock * 0.9f);

                // Subtle rocky patches under Stone & Iron resource nodes.
                for (int r = 0; r < rockyNodes.Count; r++)
                {
                    float dx = worldX - rockyNodes[r].x;
                    float dz = worldZ - rockyNodes[r].z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq < 12.25f) // 3.5m radius
                    {
                        float d = Mathf.Sqrt(dSq);
                        float nodeRock = (1f - SmoothStep(1.2f, 3.5f, d)) * 0.72f;
                        rockWeight = Mathf.Max(rockWeight, nodeRock);
                    }
                }

                // Keep central campfire clearing slightly greener and welcoming.
                float centerDist = Mathf.Sqrt(worldX * worldX + worldZ * worldZ);
                if (centerDist < 12f)
                {
                    rockWeight *= Mathf.Lerp(0.45f, 1.0f, SmoothStep(4f, 12f, centerDist));
                }

                rockWeight = Mathf.Clamp01(rockWeight);
                map[zIdx, xIdx, 0] = 1f - rockWeight;
                map[zIdx, xIdx, 1] = rockWeight;
            }
        }

        return map;
    }

    private static int SnapAllSceneObjectsToTerrain(Terrain terrain)
    {
        HashSet<Transform> snapped = new HashSet<Transform>();
        float baseY = terrain.transform.position.y;

        // 1. Harvestable resource nodes (Trees, StoneNodes, IronNodes).
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null) continue;
            SnapTransform(nodes[i].transform, terrain, baseY, 0f, snapped);
        }

        // 2. Landmarks and player-placed buildings.
        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] == null) continue;
            SnapTransform(landmarks[i].transform, terrain, baseY, 0f, snapped);
        }

        // 3. Villagers (capsule pivot is 1.0m above ground).
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            if (villagers[i] == null) continue;
            SnapTransform(villagers[i].transform, terrain, baseY, 1.0f, snapped);
        }

        return snapped.Count;
    }

    private static void SnapTransform(Transform t, Terrain terrain, float terrainOriginY, float verticalOffset, HashSet<Transform> snapped)
    {
        if (t == null || !snapped.Add(t))
        {
            return;
        }

        Vector3 pos = t.position;
        float surfaceY = terrain.SampleHeight(pos) + terrainOriginY;
        pos.y = surfaceY + verticalOffset;
        t.position = pos;
        EditorUtility.SetDirty(t);
    }

    private static List<Vector3> CollectRockyNodePositions()
    {
        List<Vector3> list = new List<Vector3>();
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] != null && (nodes[i].resourceType == ResourceType.Stone || nodes[i].resourceType == ResourceType.Iron))
            {
                list.Add(nodes[i].transform.position);
            }
        }
        return list;
    }

    private static TerrainLayer CreateOrUpdateTerrainLayer(
        string assetPath,
        string albedoPath,
        string normalPath,
        Vector2 tileSize,
        float normalScale,
        float smoothness,
        Color tint)
    {
        TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(assetPath);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, assetPath);
        }

        layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        layer.tileSize = tileSize;
        layer.tileOffset = Vector2.zero;
        layer.normalScale = normalScale;
        layer.metallic = 0f;
        layer.smoothness = smoothness;
        layer.diffuseRemapMin = Vector4.zero;
        layer.diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, tint.a);
        layer.specular = Color.black;

        EditorUtility.SetDirty(layer);
        return layer;
    }

    private static Material CreateOrUpdateTerrainMaterial(string matPath)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (shader == null)
        {
            Debug.LogWarning("[MedievalSimulator] Could not find 'Universal Render Pipeline/Terrain/Lit'; falling back to Terrain/Standard.");
            shader = Shader.Find("Nature/Terrain/Standard");
        }

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (shader != null)
        {
            mat.shader = shader;
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Transform FindOrCreateEnvironmentGroup()
    {
        GameObject env = GameObject.Find("[Environment]");
        if (env == null)
        {
            env = new GameObject("[Environment]");
            env.transform.position = Vector3.zero;
        }
        return env.transform;
    }

    private static GameObject FindGroundObject(Transform envGroup)
    {
        if (envGroup != null)
        {
            Transform child = envGroup.Find("Ground");
            if (child != null)
            {
                return child.gameObject;
            }
        }
        return GameObject.Find("Ground");
    }

    private struct NavMeshSurfaceSnapshot
    {
        public bool hasValues;
        public int agentTypeID;
        public CollectObjects collectObjects;
        public LayerMask layerMask;
        public NavMeshCollectGeometry useGeometry;
        public int defaultArea;
        public bool ignoreNavMeshAgent;
        public bool ignoreNavMeshObstacle;
        public bool overrideVoxelSize;
        public float voxelSize;
        public bool overrideTileSize;
        public int tileSize;
        public bool buildHeightMesh;
    }

    private static NavMeshSurfaceSnapshot CaptureNavMeshSettings(GameObject oldGround)
    {
        NavMeshSurfaceSnapshot snap = new NavMeshSurfaceSnapshot { hasValues = false };
        if (oldGround == null)
        {
            return snap;
        }

        NavMeshSurface s = oldGround.GetComponent<NavMeshSurface>();
        if (s == null)
        {
            return snap;
        }

        snap.hasValues = true;
        snap.agentTypeID = s.agentTypeID;
        snap.collectObjects = s.collectObjects;
        snap.layerMask = s.layerMask;
        snap.useGeometry = s.useGeometry;
        snap.defaultArea = s.defaultArea;
        snap.ignoreNavMeshAgent = s.ignoreNavMeshAgent;
        snap.ignoreNavMeshObstacle = s.ignoreNavMeshObstacle;
        snap.overrideVoxelSize = s.overrideVoxelSize;
        snap.voxelSize = s.voxelSize;
        snap.overrideTileSize = s.overrideTileSize;
        snap.tileSize = s.tileSize;
        snap.buildHeightMesh = s.buildHeightMesh;
        return snap;
    }

    private static void ApplyNavMeshSettings(NavMeshSurface s, NavMeshSurfaceSnapshot snap)
    {
        if (snap.hasValues)
        {
            s.agentTypeID = snap.agentTypeID;
            s.collectObjects = snap.collectObjects;
            s.layerMask = snap.layerMask;
            s.useGeometry = snap.useGeometry;
            s.defaultArea = snap.defaultArea;
            s.ignoreNavMeshAgent = snap.ignoreNavMeshAgent;
            s.ignoreNavMeshObstacle = snap.ignoreNavMeshObstacle;
            s.overrideVoxelSize = snap.overrideVoxelSize;
            s.voxelSize = snap.voxelSize;
            s.overrideTileSize = snap.overrideTileSize;
            s.tileSize = snap.tileSize;
            s.buildHeightMesh = snap.buildHeightMesh;
        }
        else
        {
            s.collectObjects = CollectObjects.Children;
            s.layerMask = ~0;
            s.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        }

        // If CollectObjects.Children is used on a Terrain, PhysicsColliders cleanly collects TerrainCollider.
        if (s.collectObjects == CollectObjects.Children)
        {
            s.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        }

        EditorUtility.SetDirty(s);
    }

    private static void EnsureTextureImport(string assetPath, bool isNormalMap)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            return;
        }

        bool dirty = false;
        if (isNormalMap && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            dirty = true;
        }

        if (importer.wrapMode != TextureWrapMode.Repeat)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            dirty = true;
        }

        if (dirty)
        {
            importer.SaveAndReimport();
        }
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        string parent = System.IO.Path.GetDirectoryName(folderPath)?.Replace("\\", "/");
        string name = System.IO.Path.GetFileName(folderPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, name);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
