using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Carves a shallow meandering riverbed into the valley Terrain, adds an animated URP water ribbon,
/// blocks wading across the river on the NavMesh (creating strategic choke points), generates a
/// buildable Wooden Bridge prefab + BuildingDefinition with NavMeshLink crossing, and wires it
/// into BuildBarHUD and SaveGameManager.
/// </summary>
public static class RiverAndBridgeGenerator
{
    private const string TerrainFolder = "Assets/Terrain";
    private const string RiverbedLayerPath = TerrainFolder + "/TL_RiverbedPebbles.terrainlayer";
    private const string RiverWaterMeshPath = TerrainFolder + "/RiverWaterMesh.asset";
    private const string RiverNavBlockerMeshPath = TerrainFolder + "/RiverNavBlockerMesh.asset";
    private const string RiverWaterMatPath = "Assets/Materials/M_RiverWater.mat";

    private const string RockAlbedoPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_diff_4k.jpg";
    private const string RockNormalPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_nor_gl_4k.exr";

    private const string BridgePrefabPath = "Assets/Prefabs/Buildings/WoodenBridge.prefab";
    private const string BridgeDefPath = "Assets/Data/Buildings/WoodenBridge.asset";

    private const float RiverHalfWidth = 4.1f;
    private const float RiverBankBlendRadius = 11.5f;
    private const float RiverbedBottomY = -1.90f;

    [MenuItem("Tools/MedievalSimulator/Build River & Wooden Bridge")]
    public static void BuildRiverAndWoodenBridge()
    {
        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null)
        {
            terrain = Object.FindAnyObjectByType<Terrain>();
        }
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[RiverAndBridgeGenerator] No active Unity Terrain found! Run 'Upgrade Ground To Rolling Terrain' first.");
            return;
        }

        EnsureFolder(TerrainFolder);
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");

        // 1. Add wet pebble riverbed TerrainLayer, carve riverbed into heightmap, and repaint splatmaps.
        CarveRiverIntoTerrain(terrain);

        // 2. Build animated URP RiverWater ribbon under [Environment]/River.
        BuildRiverWaterVisual();

        // 3. Build impassable RiverNavBlocker under Ground so NavMesh treats the river as Not Walkable.
        BuildRiverNavBlocker(terrain);

        // 4. Generate buildable Wooden Bridge prefab & BuildingDefinition and wire into BuildBarHUD & SaveGameManager.
        BuildingDefinition bridgeDef = CreateWoodenBridgeAssets();
        WireBridgeIntoGameManager(bridgeDef);

        // 5. Nudge any trees standing inside the carved riverbed onto dry banks & snap all scene objects.
        int nudgedTrees = NudgeTreesOutOfRiver();
        int snappedObjects = SnapSceneObjectsToTerrain(terrain);

        // 6. Rebuild GrassSpawner (skipping underwater/wet shoreline).
        GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }

        // 7. Configure Ground's NavMeshSurface to collect Terrain + RiverNavBlocker child, then bake.
        NavMeshSurface surface = terrain.GetComponent<NavMeshSurface>();
        if (surface == null)
        {
            surface = terrain.gameObject.AddComponent<NavMeshSurface>();
        }

        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.layerMask = ~0;
        surface.BuildNavMesh();
        EditorUtility.SetDirty(surface);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[RiverAndBridgeGenerator] Carved riverbed (water Y={TerrainUtility.WaterSurfaceY}, bed Y={RiverbedBottomY}), added URP RiverWater + Not-Walkable NavMesh blocker, created buildable Wooden Bridge (6W 2S), nudged {nudgedTrees} tree(s), snapped {snappedObjects} scene object(s), and rebaked NavMesh.");
    }

    private static void CarveRiverIntoTerrain(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;
        int res = td.heightmapResolution;

        // Ensure 3rd TerrainLayer (wet riverbed pebbles) is attached without losing layers 0 & 1.
        TerrainLayer riverbedLayer = CreateOrUpdateRiverbedLayer();
        TerrainLayer[] existingLayers = td.terrainLayers;
        if (existingLayers == null || existingLayers.Length < 3)
        {
            TerrainLayer grassLayer = existingLayers != null && existingLayers.Length > 0
                ? existingLayers[0]
                : AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainFolder + "/TL_GrassMeadow.terrainlayer");
            TerrainLayer rockLayer = existingLayers != null && existingLayers.Length > 1
                ? existingLayers[1]
                : AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainFolder + "/TL_RockyForestFloor.terrainlayer");
            td.terrainLayers = new TerrainLayer[] { grassLayer, rockLayer, riverbedLayer };
        }
        else
        {
            existingLayers[2] = riverbedLayer;
            td.terrainLayers = existingLayers;
        }

        // Start from current terrain heights (re-sculpt cleanly along the river corridor).
        float[,] heights = td.GetHeights(0, 0, res, res);

        for (int zIdx = 0; zIdx < res; zIdx++)
        {
            float tz = (float)zIdx / (res - 1);
            float worldZ = origin.z + tz * size.z;
            float riverCenterX = TerrainUtility.GetRiverCenterX(worldZ);
            float localHalfW = RiverHalfWidth + Mathf.Sin(worldZ * 0.11f + 0.7f) * 0.45f;

            for (int xIdx = 0; xIdx < res; xIdx++)
            {
                float tx = (float)xIdx / (res - 1);
                float worldX = origin.x + tx * size.x;
                float distToRiver = Mathf.Abs(worldX - riverCenterX);

                if (distToRiver > RiverBankBlendRadius + 5f)
                {
                    continue;
                }

                float currentWorldY = origin.y + heights[zIdx, xIdx] * size.y;

                // 1. Gently grade hillsides near the river corridor down toward a natural meadow floodplain (~0.15m..0.35m)
                // so the river never climbs up a hill at the north/south map edges.
                float bankGradeT = 1f - SmoothStep(localHalfW + 1.0f, RiverBankBlendRadius + 4.5f, distToRiver);
                float floodplainY = 0.22f + Mathf.PerlinNoise((worldX + 80f) * 0.05f, (worldZ + 40f) * 0.05f) * 0.22f;
                float gradedY = Mathf.Lerp(currentWorldY, Mathf.Min(currentWorldY, floodplainY), bankGradeT);

                // 2. Carve the smooth shallow river channel down to RiverbedBottomY at centerline.
                float channelT = 1f - SmoothStep(localHalfW * 0.35f, localHalfW + 1.8f, distToRiver);
                // Smooth U-shaped trough profile.
                float trough = Mathf.Pow(channelT, 1.35f);
                float bedJitter = (Mathf.PerlinNoise(worldX * 0.22f, worldZ * 0.22f) - 0.5f) * 0.16f;
                float carvedY = Mathf.Lerp(gradedY, RiverbedBottomY + bedJitter, trough);

                heights[zIdx, xIdx] = Mathf.Clamp01((carvedY - origin.y) / size.y);
            }
        }

        td.SetHeights(0, 0, heights);

        // Repaint 3-layer splatmaps (0 = Grass Meadow, 1 = Rocky Forest Floor, 2 = Wet Riverbed Pebbles).
        int alphaRes = td.alphamapResolution;
        float[,,] alphamaps = new float[alphaRes, alphaRes, 3];
        List<Vector3> rockyNodes = CollectRockyNodePositions();

        for (int zIdx = 0; zIdx < alphaRes; zIdx++)
        {
            float nz = (zIdx + 0.5f) / alphaRes;
            float worldZ = origin.z + nz * size.z;
            float riverCenterX = TerrainUtility.GetRiverCenterX(worldZ);
            float localHalfW = RiverHalfWidth + Mathf.Sin(worldZ * 0.11f + 0.7f) * 0.45f;

            for (int xIdx = 0; xIdx < alphaRes; xIdx++)
            {
                float nx = (xIdx + 0.5f) / alphaRes;
                float worldX = origin.x + nx * size.x;

                // Base ~80% grass / ~20% rocky forest floor.
                float n1 = Mathf.PerlinNoise((worldX + 312.7f) * 0.06f, (worldZ + 194.3f) * 0.06f);
                float n2 = Mathf.PerlinNoise((worldX + 71.1f) * 0.13f, (worldZ + 528.9f) * 0.13f);
                float organic = Mathf.Clamp01(((n1 * 0.68f + n2 * 0.32f) - 0.5f) * 1.48f + 0.5f);
                float rockWeight = SmoothStep(0.66f, 0.90f, organic) * 0.85f;

                float slope = td.GetSteepness(nx, nz);
                float slopeRock = SmoothStep(14f, 28f, slope);
                rockWeight = Mathf.Max(rockWeight, slopeRock * 0.85f);

                for (int r = 0; r < rockyNodes.Count; r++)
                {
                    float dx = worldX - rockyNodes[r].x;
                    float dz = worldZ - rockyNodes[r].z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq < 12.25f)
                    {
                        float d = Mathf.Sqrt(dSq);
                        rockWeight = Mathf.Max(rockWeight, (1f - SmoothStep(1.2f, 3.5f, d)) * 0.72f);
                    }
                }

                float centerDist = Mathf.Sqrt(worldX * worldX + worldZ * worldZ);
                if (centerDist < 12f)
                {
                    rockWeight *= Mathf.Lerp(0.45f, 1.0f, SmoothStep(4f, 12f, centerDist));
                }

                // Wet pebble riverbed & shoreline mud/pebble bank blend.
                float distToRiver = Mathf.Abs(worldX - riverCenterX);
                float shorelineNoise = (Mathf.PerlinNoise(worldX * 0.18f, worldZ * 0.18f) - 0.5f) * 1.1f;
                float pebbleWeight = 1f - SmoothStep(localHalfW - 0.4f, localHalfW + 2.2f + shorelineNoise, distToRiver);
                float worldY = origin.y + td.GetInterpolatedHeight(nx, nz);
                if (worldY < TerrainUtility.WaterSurfaceY + 0.12f)
                {
                    pebbleWeight = Mathf.Max(pebbleWeight, 0.92f);
                }

                pebbleWeight = Mathf.Clamp01(pebbleWeight);
                float remaining = 1f - pebbleWeight;
                rockWeight = Mathf.Clamp01(rockWeight) * remaining;
                float grassWeight = Mathf.Max(0f, remaining - rockWeight);

                alphamaps[zIdx, xIdx, 0] = grassWeight;
                alphamaps[zIdx, xIdx, 1] = rockWeight;
                alphamaps[zIdx, xIdx, 2] = pebbleWeight;
            }
        }

        td.SetAlphamaps(0, 0, alphamaps);
        EditorUtility.SetDirty(td);
        terrain.Flush();
    }

    private static TerrainLayer CreateOrUpdateRiverbedLayer()
    {
        TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(RiverbedLayerPath);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, RiverbedLayerPath);
        }

        layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RockAlbedoPath);
        layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RockNormalPath);
        layer.tileSize = new Vector2(5.5f, 5.5f);
        layer.tileOffset = Vector2.zero;
        layer.normalScale = 0.65f;
        layer.metallic = 0f;
        layer.smoothness = 0.36f; // Damp wet riverbank pebble sheen
        layer.diffuseRemapMin = Vector4.zero;
        layer.diffuseRemapMax = new Vector4(0.58f, 0.54f, 0.46f, 1f);
        layer.specular = Color.black;

        EditorUtility.SetDirty(layer);
        return layer;
    }

    private static void BuildRiverWaterVisual()
    {
        // 1. Create or update URP River Water material.
        Shader waterShader = Shader.Find("Custom/URP/RiverWaterURP");
        if (waterShader == null)
        {
            Debug.LogError("[RiverAndBridgeGenerator] Shader 'Custom/URP/RiverWaterURP' not found!");
            return;
        }

        Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(RiverWaterMatPath);
        if (waterMat == null)
        {
            waterMat = new Material(waterShader);
            AssetDatabase.CreateAsset(waterMat, RiverWaterMatPath);
        }
        else
        {
            waterMat.shader = waterShader;
        }

        waterMat.SetColor("_ShallowColor", new Color(0.24f, 0.56f, 0.54f, 0.68f));
        waterMat.SetColor("_DeepColor", new Color(0.09f, 0.27f, 0.34f, 0.90f));
        waterMat.SetColor("_FoamColor", new Color(0.86f, 0.92f, 0.90f, 0.80f));
        waterMat.SetFloat("_FlowSpeed", 0.55f);
        waterMat.SetFloat("_WaveScale", 0.95f);
        waterMat.SetFloat("_WaveStrength", 0.14f);
        waterMat.SetFloat("_SpecularPower", 96f);
        waterMat.SetFloat("_SpecularIntensity", 0.65f);
        waterMat.SetFloat("_FoamWidth", 0.16f);
        waterMat.SetFloat("_FresnelStrength", 0.45f);
        EditorUtility.SetDirty(waterMat);

        // 2. Build custom curved ribbon mesh tucked slightly into both banks at WaterSurfaceY.
        Mesh waterMesh = BuildRiverRibbonMesh("RiverWaterMesh", halfWidthExtra: 1.35f, zSegments: 160, xSegments: 10);
        SaveOrReplaceMeshAsset(waterMesh, RiverWaterMeshPath);
        waterMesh = AssetDatabase.LoadAssetAtPath<Mesh>(RiverWaterMeshPath);

        // 3. Place under [Environment]/River/RiverWater.
        Transform envGroup = FindOrCreateGroup("[Environment]", null);
        Transform riverGroup = FindOrCreateGroup("River", envGroup);

        Transform existingWater = riverGroup.Find("RiverWater");
        GameObject waterGo = existingWater != null ? existingWater.gameObject : new GameObject("RiverWater");
        waterGo.transform.SetParent(riverGroup, false);
        waterGo.transform.position = new Vector3(0f, TerrainUtility.WaterSurfaceY, 0f);
        waterGo.transform.rotation = Quaternion.identity;
        waterGo.transform.localScale = Vector3.one;
        waterGo.layer = 4; // Built-in Water layer

        MeshFilter mf = waterGo.GetComponent<MeshFilter>();
        if (mf == null) mf = waterGo.AddComponent<MeshFilter>();
        mf.sharedMesh = waterMesh;

        MeshRenderer mr = waterGo.GetComponent<MeshRenderer>();
        if (mr == null) mr = waterGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = waterMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;

        // No collider on visual water so raycasts pass straight to Terrain for elevation/bridge placement.
        Collider col = waterGo.GetComponent<Collider>();
        if (col != null)
        {
            Object.DestroyImmediate(col);
        }

        EditorUtility.SetDirty(waterGo);
    }

    private static void BuildRiverNavBlocker(Terrain terrain)
    {
        // Slightly narrower than the visual tuck so dry walkable riverbanks meet bridge ramps cleanly.
        Mesh blockerMesh = BuildRiverRibbonMesh("RiverNavBlockerMesh", halfWidthExtra: 0.15f, zSegments: 120, xSegments: 4);
        SaveOrReplaceMeshAsset(blockerMesh, RiverNavBlockerMeshPath);
        blockerMesh = AssetDatabase.LoadAssetAtPath<Mesh>(RiverNavBlockerMeshPath);

        Transform existing = terrain.transform.Find("RiverNavBlocker");
        GameObject blockerGo = existing != null ? existing.gameObject : new GameObject("RiverNavBlocker");
        blockerGo.transform.SetParent(terrain.transform, false);
        // Position in world space at WaterSurfaceY - 0.05 so it caps the underwater channel cleanly.
        blockerGo.transform.position = new Vector3(0f, TerrainUtility.WaterSurfaceY - 0.05f, 0f);
        blockerGo.transform.rotation = Quaternion.identity;
        blockerGo.transform.localScale = Vector3.one;
        blockerGo.layer = 2; // Ignore Raycast

        MeshCollider mc = blockerGo.GetComponent<MeshCollider>();
        if (mc == null) mc = blockerGo.AddComponent<MeshCollider>();
        mc.sharedMesh = blockerMesh;
        mc.convex = false;
        mc.isTrigger = false;

        NavMeshModifier mod = blockerGo.GetComponent<NavMeshModifier>();
        if (mod == null) mod = blockerGo.AddComponent<NavMeshModifier>();
        mod.overrideArea = true;
        mod.area = 1; // Built-in "Not Walkable"
        mod.ignoreFromBuild = false;

        EditorUtility.SetDirty(blockerGo);
    }

    private static Mesh BuildRiverRibbonMesh(string meshName, float halfWidthExtra, int zSegments, int xSegments)
    {
        float zMin = -79.5f;
        float zMax = 79.5f;
        int vCols = xSegments + 1;
        int vRows = zSegments + 1;

        Vector3[] verts = new Vector3[vCols * vRows];
        Vector3[] normals = new Vector3[vCols * vRows];
        Vector2[] uvs = new Vector2[vCols * vRows];
        int[] tris = new int[zSegments * xSegments * 6];

        for (int r = 0; r < vRows; r++)
        {
            float v = (float)r / zSegments;
            float z = Mathf.Lerp(zMin, zMax, v);
            float centerX = TerrainUtility.GetRiverCenterX(z);
            float halfW = RiverHalfWidth + Mathf.Sin(z * 0.11f + 0.7f) * 0.45f + halfWidthExtra;

            for (int c = 0; c < vCols; c++)
            {
                float u = (float)c / xSegments;
                float x = Mathf.Lerp(centerX - halfW, centerX + halfW, u);
                int idx = r * vCols + c;

                verts[idx] = new Vector3(x, 0f, z);
                normals[idx] = Vector3.up;
                uvs[idx] = new Vector2(u, v * 16f);
            }
        }

        int t = 0;
        for (int r = 0; r < zSegments; r++)
        {
            for (int c = 0; c < xSegments; c++)
            {
                int i0 = r * vCols + c;
                int i1 = i0 + 1;
                int i2 = (r + 1) * vCols + c;
                int i3 = i2 + 1;

                tris[t++] = i0;
                tris[t++] = i2;
                tris[t++] = i1;

                tris[t++] = i1;
                tris[t++] = i2;
                tris[t++] = i3;
            }
        }

        Mesh mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void SaveOrReplaceMeshAsset(Mesh newMesh, string assetPath)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            EditorUtility.CopySerialized(newMesh, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(newMesh);
        }
        else
        {
            AssetDatabase.CreateAsset(newMesh, assetPath);
        }
    }

    private static BuildingDefinition CreateWoodenBridgeAssets()
    {
        Material plankMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_ToolWood.mat");
        if (plankMat == null) plankMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_Wood.mat");
        Material darkTimberMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Buildings/M_DarkTimber.mat");
        if (darkTimberMat == null) darkTimberMat = plankMat;
        Material stoneMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_Stone.mat");
        Material stoneDarkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_StoneDark.mat");
        if (stoneDarkMat == null) stoneDarkMat = stoneMat;

        Vector3 footprint = new Vector3(11.4f, 2.2f, 3.8f);

        GameObject root = new GameObject("WoodenBridge");
        try
        {
            // 1. Stone bank abutments seated deeply into both banks (-5.4m and +5.4m).
            AddPart(root, "AbutmentWest", PrimitiveType.Cube, new Vector3(-5.35f, -0.55f, 0f), Vector3.zero, new Vector3(1.45f, 1.35f, 3.9f), stoneMat);
            AddPart(root, "AbutmentEast", PrimitiveType.Cube, new Vector3(5.35f, -0.55f, 0f), Vector3.zero, new Vector3(1.45f, 1.35f, 3.9f), stoneMat);
            AddPart(root, "AbutmentCapWest", PrimitiveType.Cube, new Vector3(-5.35f, 0.08f, 0f), Vector3.zero, new Vector3(1.55f, 0.16f, 4.05f), stoneDarkMat);
            AddPart(root, "AbutmentCapEast", PrimitiveType.Cube, new Vector3(5.35f, 0.08f, 0f), Vector3.zero, new Vector3(1.55f, 0.16f, 4.05f), stoneDarkMat);

            // 2. Heavy vertical timber support pilings driven into the riverbed (3 pairs).
            float[] pilingXs = { -2.85f, 0f, 2.85f };
            for (int i = 0; i < pilingXs.Length; i++)
            {
                float px = pilingXs[i];
                AddPart(root, $"PilingN_{i}", PrimitiveType.Cylinder, new Vector3(px, -1.25f, 1.52f), Vector3.zero, new Vector3(0.32f, 1.45f, 0.32f), darkTimberMat);
                AddPart(root, $"PilingS_{i}", PrimitiveType.Cylinder, new Vector3(px, -1.25f, -1.52f), Vector3.zero, new Vector3(0.32f, 1.45f, 0.32f), darkTimberMat);
                AddPart(root, $"CrossCap_{i}", PrimitiveType.Cube, new Vector3(px, -0.10f, 0f), Vector3.zero, new Vector3(0.34f, 0.28f, 3.55f), darkTimberMat);
            }

            // 3. Longitudinal timber stringer beams beneath the plank deck.
            float[] beamZs = { -1.35f, 0f, 1.35f };
            for (int i = 0; i < beamZs.Length; i++)
            {
                AddPart(root, $"Stringer_{i}", PrimitiveType.Cube, new Vector3(0f, 0.02f, beamZs[i]), Vector3.zero, new Vector3(10.6f, 0.24f, 0.24f), darkTimberMat);
            }

            // 4. Transverse oak deck planks spanning from -4.95m to +4.95m.
            const int plankCount = 21;
            for (int i = 0; i < plankCount; i++)
            {
                float t = (float)i / (plankCount - 1);
                float px = Mathf.Lerp(-4.85f, 4.85f, t);
                // Very subtle natural timber arch (+0.12m at center).
                float archY = Mathf.Sin(t * Mathf.PI) * 0.12f;
                AddPart(root, $"Plank_{i:00}", PrimitiveType.Cube, new Vector3(px, 0.18f + archY, 0f), Vector3.zero, new Vector3(0.43f, 0.10f, 3.45f), plankMat);
            }

            // 5. Gentle wooden approach ramps onto the west & east banks.
            AddPart(root, "RampWest", PrimitiveType.Cube, new Vector3(-5.55f, 0.06f, 0f), new Vector3(0f, 0f, 12f), new Vector3(1.15f, 0.10f, 3.35f), plankMat);
            AddPart(root, "RampEast", PrimitiveType.Cube, new Vector3(5.55f, 0.06f, 0f), new Vector3(0f, 0f, -12f), new Vector3(1.15f, 0.10f, 3.35f), plankMat);

            // 6. Side railings (posts + top/mid rails along both north & south edges).
            float[] postXs = { -4.75f, -2.85f, -0.95f, 0.95f, 2.85f, 4.75f };
            for (int side = -1; side <= 1; side += 2)
            {
                float rz = side * 1.66f;
                string tag = side > 0 ? "N" : "S";

                for (int i = 0; i < postXs.Length; i++)
                {
                    float t = Mathf.InverseLerp(-4.85f, 4.85f, postXs[i]);
                    float archY = Mathf.Sin(t * Mathf.PI) * 0.12f;
                    AddPart(root, $"RailPost_{tag}_{i}", PrimitiveType.Cube, new Vector3(postXs[i], 0.68f + archY, rz), Vector3.zero, new Vector3(0.16f, 1.05f, 0.16f), darkTimberMat);
                }

                AddPart(root, $"TopRail_{tag}", PrimitiveType.Cube, new Vector3(0f, 1.22f, rz), Vector3.zero, new Vector3(9.85f, 0.13f, 0.16f), plankMat);
                AddPart(root, $"MidRail_{tag}", PrimitiveType.Cube, new Vector3(0f, 0.76f, rz), Vector3.zero, new Vector3(9.65f, 0.10f, 0.11f), darkTimberMat);
            }

            // 7. Root gameplay, selection, persistence, and NavMesh crossing components.
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.55f, 0f);
            col.size = new Vector3(11.0f, 1.2f, 3.6f);

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Wooden Bridge";
            lm.buildingDefinitionName = "Wooden Bridge";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;

            SaveableEntity saveEntity = root.AddComponent<SaveableEntity>();
            saveEntity.EnsureId();

            NavMeshLink link = root.AddComponent<NavMeshLink>();
            link.startPoint = new Vector3(-5.8f, 0.12f, 0f);
            link.endPoint = new Vector3(5.8f, 0.12f, 0f);
            link.width = 3.2f;
            link.bidirectional = true;
            link.area = 0;
            link.costModifier = 1;
            link.autoUpdate = false;

            BridgeStructure bridge = root.AddComponent<BridgeStructure>();
            bridge.spanHalfLength = 5.8f;
            bridge.deckWidth = 3.2f;
            bridge.deckSurfaceOffsetY = 0.12f;
            bridge.crossingLink = link;

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, BridgePrefabPath);

            BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(BridgeDefPath);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<BuildingDefinition>();
                AssetDatabase.CreateAsset(def, BridgeDefPath);
            }

            def.buildingName = "Wooden Bridge";
            def.category = BuildingCategory.Infrastructure;
            def.woodCost = 6;
            def.stoneCost = 2;
            def.footprintSize = footprint;
            def.prefab = savedPrefab;
            def.requiresWaterCrossing = true;
            def.hasInventory = false;
            def.baseStorageCapacity = 0;
            def.maxLevel = 3;
            EditorUtility.SetDirty(def);

            return def;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void WireBridgeIntoGameManager(BuildingDefinition bridgeDef)
    {
        if (bridgeDef == null)
        {
            return;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            return;
        }

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null)
            {
                hud.buildings = new List<BuildingDefinition>();
            }

            if (!hud.buildings.Contains(bridgeDef))
            {
                hud.buildings.Add(bridgeDef);
            }

            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null)
            {
                saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            }

            if (!saveMgr.buildingDefinitions.Contains(bridgeDef))
            {
                saveMgr.buildingDefinitions.Add(bridgeDef);
            }

            EditorUtility.SetDirty(saveMgr);
        }
    }

    private static int NudgeTreesOutOfRiver()
    {
        int nudged = 0;
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < trees.Length; i++)
        {
            HarvestableTree tree = trees[i];
            if (tree == null) continue;

            Vector3 p = tree.transform.position;
            float riverX = TerrainUtility.GetRiverCenterX(p.z);
            float dx = p.x - riverX;
            if (Mathf.Abs(dx) < 6.4f)
            {
                float side = dx <= 0f ? -1f : 1f;
                p.x = riverX + side * 7.6f;
                p.y = TerrainUtility.SampleHeight(p);
                tree.transform.position = p;
                EditorUtility.SetDirty(tree.transform);
                nudged++;
            }
        }

        return nudged;
    }

    private static int SnapSceneObjectsToTerrain(Terrain terrain)
    {
        HashSet<Transform> snapped = new HashSet<Transform>();
        float baseY = terrain.transform.position.y;

        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] != null) SnapTransform(nodes[i].transform, terrain, baseY, 0f, snapped);
        }

        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] != null && landmarks[i].GetComponent<BridgeStructure>() == null)
            {
                SnapTransform(landmarks[i].transform, terrain, baseY, 0f, snapped);
            }
        }

        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            if (villagers[i] != null) SnapTransform(villagers[i].transform, terrain, baseY, 1.0f, snapped);
        }

        return snapped.Count;
    }

    private static void SnapTransform(Transform t, Terrain terrain, float terrainOriginY, float verticalOffset, HashSet<Transform> snapped)
    {
        if (t == null || !snapped.Add(t)) return;
        Vector3 pos = t.position;
        pos.y = terrain.SampleHeight(pos) + terrainOriginY + verticalOffset;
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

    private static void AddPart(GameObject parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;
        part.transform.SetParent(parent.transform, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;

        Collider col = part.GetComponent<Collider>();
        if (col != null)
        {
            Object.DestroyImmediate(col);
        }

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null)
        {
            r.sharedMaterial = mat;
        }
    }

    private static Transform FindOrCreateGroup(string name, Transform parent)
    {
        GameObject existing = null;
        if (parent != null)
        {
            Transform child = parent.Find(name);
            if (child != null) existing = child.gameObject;
        }

        if (existing == null) existing = GameObject.Find(name);
        if (existing == null) existing = new GameObject(name);

        existing.transform.SetParent(parent, false);
        existing.transform.localPosition = Vector3.zero;
        existing.transform.localRotation = Quaternion.identity;
        existing.transform.localScale = Vector3.one;
        return existing.transform;
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;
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
