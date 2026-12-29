using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Expands the valley map from 160x160m to 240x240m (preserving the central village & roads),
/// sets up a crisp Procedural Medieval Skybox + Sky Reflection Probe + subtle valley fog for
/// realistic water & metallic reflections, extends the river across the full 240m valley,
/// and rebuilds the 4x larger fishing pond with zero rocks/trees inside it.
/// </summary>
public static class WorldExpansionAndSkySetupTool
{
    private const string SkyMatPath = "Assets/Materials/M_MedievalValleySky.mat";
    private const string RiverWaterMeshPath = "Assets/Terrain/RiverWaterMesh.asset";
    private const string RiverNavBlockerMeshPath = "Assets/Terrain/RiverNavBlockerMesh.asset";
    private const float TargetMapSize = 240f;
    private const float RiverHalfWidth = 4.1f;
    private const float RiverbedBottomY = -1.90f;

    [MenuItem("Tools/MedievalSimulator/Expand Map (240m), Add Skybox & 4x Pond")]
    public static void ExpandMapAndSetupSky()
    {
        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Terrain");

        // 1. Create Procedural Medieval Skybox + Sky Reflection Probe + Atmospheric Valley Fog.
        SetupSkyAndReflections();

        // 2. Expand Terrain from 160x160m to 240x240m (preserving central village clearing & dirt roads).
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain != null && terrain.terrainData != null)
        {
            ExpandTerrainTo240m(terrain);
            RebuildFullLengthRiverMesh(terrain);
        }

        // 3. Update scene CameraRig & BuildingPlacer serialized bounds for 240m map.
        UpdateSceneBounds();

        // 4. Carve the 4x larger fishing pond, nudge all rocks/trees cleanly outside, apply sky-lit water & rebake NavMesh.
        FishingPondSetupTool.SetupFishingPondSystem();

        // 5. Refresh lighting environment & save.
        DynamicGI.UpdateEnvironment();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log("[WorldExpansionAndSkySetupTool] Expanded valley to 240x240m, configured Procedural Medieval Skybox + Reflection Probe + fog, extended river, and carved 4x fishing pond.");
    }

    private static void SetupSkyAndReflections()
    {
        Shader skyShader = Shader.Find("Skybox/Procedural");
        if (skyShader != null)
        {
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(SkyMatPath);
            if (skyMat == null)
            {
                skyMat = new Material(skyShader);
                AssetDatabase.CreateAsset(skyMat, SkyMatPath);
            }
            else
            {
                skyMat.shader = skyShader;
            }

            skyMat.SetFloat("_SunDisk", 2f); // High-quality sun disk
            skyMat.SetFloat("_SunSize", 0.035f);
            skyMat.SetFloat("_SunSizeConvergence", 6.0f);
            skyMat.SetFloat("_AtmosphereThickness", 0.85f);
            skyMat.SetColor("_SkyTint", new Color(0.36f, 0.56f, 0.86f, 1f));
            skyMat.SetColor("_GroundColor", new Color(0.28f, 0.34f, 0.26f, 1f));
            skyMat.SetFloat("_Exposure", 1.15f);
            EditorUtility.SetDirty(skyMat);

            RenderSettings.skybox = skyMat;
        }

        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = 1.0f;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 1.0f;

        // Subtle atmospheric valley fog for horizon depth.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.68f, 0.78f, 0.86f, 1f);
        RenderSettings.fogDensity = 0.0024f;

        // Add/update a valley-wide Reflection Probe under [Lighting & Camera] so water picks up crisp sky reflections.
        Transform lightRoot = FindOrCreateGroup("[Lighting & Camera]", null);
        Transform existingProbe = lightRoot.Find("ValleyReflectionProbe");
        GameObject probeGo = existingProbe != null ? existingProbe.gameObject : new GameObject("ValleyReflectionProbe");
        probeGo.transform.SetParent(lightRoot, false);
        probeGo.transform.position = new Vector3(12f, 12f, 10f);

        ReflectionProbe probe = probeGo.GetComponent<ReflectionProbe>();
        if (probe == null) probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        probe.size = new Vector3(260f, 80f, 260f);
        probe.resolution = 256;
        probe.intensity = 1.0f;
        probe.clearFlags = ReflectionProbeClearFlags.Skybox;
        EditorUtility.SetDirty(probe);
    }

    private static void ExpandTerrainTo240m(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        Vector3 oldOrigin = terrain.transform.position;
        Vector3 oldSize = td.size;

        // Only expand if currently smaller than TargetMapSize.
        if (oldSize.x >= TargetMapSize - 1f && oldSize.z >= TargetMapSize - 1f)
        {
            return;
        }

        int hRes = td.heightmapResolution;
        int aRes = td.alphamapResolution;
        int aLayers = td.alphamapLayers;

        float[,] oldHeights = td.GetHeights(0, 0, hRes, hRes);
        float[,,] oldAlphas = td.GetAlphamaps(0, 0, aRes, aRes);

        Vector3 newSize = new Vector3(TargetMapSize, Mathf.Max(22f, oldSize.y), TargetMapSize);
        Vector3 newOrigin = new Vector3(-TargetMapSize * 0.5f, oldOrigin.y, -TargetMapSize * 0.5f);

        float[,] newHeights = new float[hRes, hRes];
        for (int zIdx = 0; zIdx < hRes; zIdx++)
        {
            float tz = (float)zIdx / (hRes - 1);
            float wz = newOrigin.z + tz * newSize.z;

            for (int xIdx = 0; xIdx < hRes; xIdx++)
            {
                float tx = (float)xIdx / (hRes - 1);
                float wx = newOrigin.x + tx * newSize.x;

                float oldNx = (wx - oldOrigin.x) / oldSize.x;
                float oldNz = (wz - oldOrigin.z) / oldSize.z;

                float worldY;
                if (oldNx >= 0.02f && oldNx <= 0.98f && oldNz >= 0.02f && oldNz <= 0.98f)
                {
                    // Sample existing terrain smoothly inside the original 160x160m area.
                    worldY = oldOrigin.y + SampleBilinear(oldHeights, oldNx, oldNz) * oldSize.y;
                }
                else
                {
                    // Natural rolling outer hills around the expanded perimeter.
                    float n1 = Mathf.PerlinNoise((wx + 120f) * 0.022f, (wz + 120f) * 0.022f);
                    float n2 = Mathf.PerlinNoise((wx + 45f) * 0.055f, (wz + 85f) * 0.055f);
                    float hillY = (n1 * 5.2f + n2 * 1.4f) - 0.6f;

                    // Blend smoothly with original border if near the 160m seam.
                    float edgeDist = Mathf.Max(Mathf.Abs(wx) - (oldSize.x * 0.48f), Mathf.Abs(wz) - (oldSize.z * 0.48f));
                    float seamBlend = Mathf.Clamp01(edgeDist / 14f);
                    float clampedNx = Mathf.Clamp01(oldNx);
                    float clampedNz = Mathf.Clamp01(oldNz);
                    float borderY = oldOrigin.y + SampleBilinear(oldHeights, clampedNx, clampedNz) * oldSize.y;
                    worldY = Mathf.Lerp(borderY, hillY, seamBlend);

                    // Continue carving the eastern river channel out to Z = +-120m.
                    float riverCenterX = TerrainUtility.GetRiverCenterX(wz);
                    float distToRiver = Mathf.Abs(wx - riverCenterX);
                    if (distToRiver < 16f)
                    {
                        float bankT = 1f - SmoothStep(RiverHalfWidth + 1.0f, 15.5f, distToRiver);
                        worldY = Mathf.Lerp(worldY, Mathf.Min(worldY, 0.25f), bankT);
                        float chanT = 1f - SmoothStep(RiverHalfWidth * 0.35f, RiverHalfWidth + 1.8f, distToRiver);
                        worldY = Mathf.Lerp(worldY, RiverbedBottomY, Mathf.Pow(chanT, 1.35f));
                    }
                }

                newHeights[zIdx, xIdx] = Mathf.Clamp01((worldY - newOrigin.y) / newSize.y);
            }
        }

        float[,,] newAlphas = new float[aRes, aRes, aLayers];
        for (int zIdx = 0; zIdx < aRes; zIdx++)
        {
            float nz = (zIdx + 0.5f) / aRes;
            float wz = newOrigin.z + nz * newSize.z;
            float riverCenterX = TerrainUtility.GetRiverCenterX(wz);

            for (int xIdx = 0; xIdx < aRes; xIdx++)
            {
                float nx = (xIdx + 0.5f) / aRes;
                float wx = newOrigin.x + nx * newSize.x;

                float oldNx = (wx - oldOrigin.x) / oldSize.x;
                float oldNz = (wz - oldOrigin.z) / oldSize.z;

                if (oldNx >= 0f && oldNx <= 1f && oldNz >= 0f && oldNz <= 1f)
                {
                    int ox = Mathf.Clamp(Mathf.RoundToInt(oldNx * (aRes - 1)), 0, aRes - 1);
                    int oz = Mathf.Clamp(Mathf.RoundToInt(oldNz * (aRes - 1)), 0, aRes - 1);
                    for (int l = 0; l < aLayers; l++)
                    {
                        newAlphas[zIdx, xIdx, l] = oldAlphas[oz, ox, l];
                    }
                }
                else
                {
                    float distToRiver = Mathf.Abs(wx - riverCenterX);
                    float pebbleW = aLayers > 2 ? (1f - SmoothStep(RiverHalfWidth - 0.3f, RiverHalfWidth + 2.2f, distToRiver)) : 0f;
                    float n = Mathf.PerlinNoise((wx + 312.7f) * 0.06f, (wz + 194.3f) * 0.06f);
                    float rockW = SmoothStep(0.65f, 0.90f, n) * 0.75f * (1f - pebbleW);
                    float grassW = Mathf.Max(0f, 1f - pebbleW - rockW);

                    newAlphas[zIdx, xIdx, 0] = grassW;
                    if (aLayers > 1) newAlphas[zIdx, xIdx, 1] = rockW;
                    if (aLayers > 2) newAlphas[zIdx, xIdx, 2] = pebbleW;
                    for (int l = 3; l < aLayers; l++) newAlphas[zIdx, xIdx, l] = 0f;
                }
            }
        }

        td.size = newSize;
        terrain.transform.position = newOrigin;
        td.SetHeights(0, 0, newHeights);
        td.SetAlphamaps(0, 0, newAlphas);
        EditorUtility.SetDirty(td);
        EditorUtility.SetDirty(terrain.transform);
        terrain.Flush();
    }

    private static void RebuildFullLengthRiverMesh(Terrain terrain)
    {
        float halfZ = TargetMapSize * 0.5f;
        const int lengthSteps = 120;
        const int widthSteps = 6;

        Mesh waterMesh = BuildRiverRibbonMesh(-halfZ, halfZ, lengthSteps, widthSteps, RiverHalfWidth + 1.25f, TerrainUtility.WaterSurfaceY);
        SaveMeshAsset(waterMesh, RiverWaterMeshPath);
        Mesh savedWater = AssetDatabase.LoadAssetAtPath<Mesh>(RiverWaterMeshPath);

        GameObject riverWater = GameObject.Find("[Environment]/River/RiverWater") ?? GameObject.Find("RiverWater");
        if (riverWater != null)
        {
            MeshFilter mf = riverWater.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = savedWater;
            EditorUtility.SetDirty(riverWater);
        }

        Mesh blockerMesh = BuildRiverRibbonMesh(-halfZ, halfZ, 80, 2, RiverHalfWidth - 0.1f, TerrainUtility.WaterSurfaceY);
        SaveMeshAsset(blockerMesh, RiverNavBlockerMeshPath);
        Mesh savedBlocker = AssetDatabase.LoadAssetAtPath<Mesh>(RiverNavBlockerMeshPath);

        Transform blockerT = terrain.transform.Find("RiverNavBlocker");
        if (blockerT != null)
        {
            MeshCollider mc = blockerT.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = savedBlocker;
            EditorUtility.SetDirty(blockerT);
        }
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
                uvs[idx] = new Vector2(wx * 0.08f, wz * 0.08f);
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

    private static void UpdateSceneBounds()
    {
        RTSCameraController cam = Object.FindAnyObjectByType<RTSCameraController>();
        if (cam != null)
        {
            SerializedObject so = new SerializedObject(cam);
            SerializedProperty panProp = so.FindProperty("panBoundsHalfExtent");
            if (panProp != null) panProp.floatValue = 104f;
            SerializedProperty zoomProp = so.FindProperty("maxZoom");
            if (zoomProp != null) zoomProp.floatValue = 82f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cam);
        }

        BuildingPlacer placer = Object.FindAnyObjectByType<BuildingPlacer>();
        if (placer != null)
        {
            SerializedObject so = new SerializedObject(placer);
            SerializedProperty mapProp = so.FindProperty("mapHalfExtent");
            if (mapProp != null) mapProp.floatValue = 96f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(placer);
        }
    }

    private static float SampleBilinear(float[,] grid, float nx, float nz)
    {
        int h = grid.GetLength(0);
        int w = grid.GetLength(1);
        float fx = Mathf.Clamp01(nx) * (w - 1);
        float fz = Mathf.Clamp01(nz) * (h - 1);
        int x0 = Mathf.FloorToInt(fx);
        int z0 = Mathf.FloorToInt(fz);
        int x1 = Mathf.Min(w - 1, x0 + 1);
        int z1 = Mathf.Min(h - 1, z0 + 1);
        float tx = fx - x0;
        float tz = fz - z0;
        float v00 = grid[z0, x0];
        float v10 = grid[z0, x1];
        float v01 = grid[z1, x0];
        float v11 = grid[z1, x1];
        return Mathf.Lerp(Mathf.Lerp(v00, v10, tx), Mathf.Lerp(v01, v11, tx), tz);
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

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath)) return;
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
