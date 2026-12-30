using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Procedurally builds a lightweight multi-blade 3D grass tuft mesh and renders
/// thousands of wind-reactive tufts across the 100x100 Ground plane via GPU instancing
/// (Graphics.DrawMeshInstanced), naturally trampled around landmarks and denser near trees.
/// </summary>
[ExecuteAlways]
public class GrassSpawner : MonoBehaviour
{
    private const int MaxInstancesPerBatch = 1023;

    [Header("Material & Custom Foliage Meshes (Optional)")]
    public Material grassMaterial;
    [Tooltip("Optional custom grass patch mesh (e.g. Forest Stylized Beech SM_SBF_Grass_Patch).")]
    public Mesh customGrassMesh;
    [Tooltip("Optional secondary accent mesh (e.g. Clovers & white Wood Sorrel flowers).")]
    public Mesh customAccentMesh;
    public Material accentMaterial;
    [Range(0f, 0.5f)] public float accentRatio = 0.25f;

    [Header("Field Coverage")]
    public float areaHalfSize = 174f;
    [Range(500, 45000)] public int meadowTuftCount = 26000;
    [Range(0, 300)] public int extraTuftsPerTree = 160;
    public int randomSeed = 1337;
    [Range(5f, 60f)] public float maxGrassSlopeDegrees = 32f;
    [Range(0f, 1f)] public float terrainNormalAlignment = 0.45f;

    [Header("Tuft Scale")]
    public Vector2 widthRange = new Vector2(0.95f, 1.55f);
    public Vector2 heightRange = new Vector2(0.85f, 1.45f);

    [Header("Landmark Trampling & Tree Clustering")]
    public float landmarkClearRadius = 2.2f;
    public float landmarkTrampleRadius = 4.6f;
    public float treeClearRadius = 1.15f;
    public float treeClusterRadius = 5.2f;

    [Header("Dirt Road & Desert Clearing")]
    public int dirtRoadLayerIndex = 3;
    [Range(0.05f, 0.9f)] public float dirtRoadClearThreshold = 0.28f;
    public int desertSandLayerIndex = 6;
    [Range(0.05f, 0.9f)] public float desertGrassClearThreshold = 0.35f;

    [Header("Camera-Centered Detail Bubble (Optimization)")]
    public bool enableCameraDetailBubble = true;
    [Range(30f, 180f)] public float grassDetailBubbleRadius = 92f;
    [Range(15f, 140f)] public float grassFadeStartRadius = 64f;
    [Range(16f, 64f)] public float chunkSize = 32f;

    private sealed class GrassChunk
    {
        public Vector2 CenterXZ;
        public Bounds Bounds;
        public readonly List<Matrix4x4[]> GrassBatches = new List<Matrix4x4[]>();
        public readonly List<Matrix4x4[]> AccentBatches = new List<Matrix4x4[]>();
    }

    private Mesh _tuftMesh;
    private Material _runtimeFallbackMaterial;
    private MaterialPropertyBlock _seasonMpb;
    private readonly List<GrassChunk> _chunks = new List<GrassChunk>();
    private readonly Plane[] _frustumPlanes = new Plane[6];
    private bool _isBuilt;

    private float[,,] _cachedAlphaMap;
    private int _cachedAlphaW;
    private int _cachedAlphaH;
    private int _cachedAlphaLayers;
    private Vector3 _cachedTerrainOrigin;
    private Vector3 _cachedTerrainSize;

    private void OnEnable()
    {
        RebuildGrass();
    }

    private void OnValidate()
    {
        _isBuilt = false;
    }

    public void RefreshAfterRoadChange()
    {
        _cachedAlphaMap = null;
        _isBuilt = false;
    }

    private void OnDisable()
    {
        CleanupProceduralAssets();
    }

    private void Update()
    {
        if (!_isBuilt)
        {
            RebuildGrass();
        }

        Mesh activeGrassMesh = customGrassMesh != null ? customGrassMesh : _tuftMesh;
        Material mat = grassMaterial != null ? grassMaterial : _runtimeFallbackMaterial;
        if (activeGrassMesh == null || mat == null || _chunks.Count == 0)
        {
            return;
        }

        if (!mat.enableInstancing)
        {
            mat.enableInstancing = true;
        }

        bool drawAccents = customAccentMesh != null && accentMaterial != null;
        if (drawAccents && !accentMaterial.enableInstancing)
        {
            accentMaterial.enableInstancing = true;
        }

        MaterialPropertyBlock mpb = null;
        if (Application.isPlaying && DayNightController.Instance != null)
        {
            if (_seasonMpb == null) _seasonMpb = new MaterialPropertyBlock();
            Color tint = DayNightController.Instance.CurrentGrassTint;
            _seasonMpb.SetColor("_BaseColor", tint);
            _seasonMpb.SetColor("_Color", tint);
            mpb = _seasonMpb;
        }

        Camera cam = ResolveActiveCamera();
        bool useBubble = enableCameraDetailBubble && cam != null;
        Vector2 focusXZ = Vector2.zero;
        if (useBubble)
        {
            focusXZ = ComputeCameraFocusXZ(cam);
            GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);
        }

        float maxRadius = Mathf.Max(20f, grassDetailBubbleRadius);
        float fadeStart = Mathf.Clamp(grassFadeStartRadius, 10f, maxRadius - 4f);
        float chunkCullMargin = chunkSize * 0.72f;

        for (int c = 0; c < _chunks.Count; c++)
        {
            GrassChunk chunk = _chunks[c];
            float keepRatio = 1f;

            if (useBubble)
            {
                float dist = Vector2.Distance(chunk.CenterXZ, focusXZ);
                if (dist > maxRadius + chunkCullMargin)
                {
                    continue;
                }

                if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, chunk.Bounds))
                {
                    continue;
                }

                if (dist > fadeStart)
                {
                    float fadeT = Mathf.Clamp01((dist - fadeStart) / Mathf.Max(1f, maxRadius - fadeStart));
                    keepRatio = Mathf.Lerp(1f, 0.12f, fadeT * fadeT);
                }
            }

            for (int i = 0; i < chunk.GrassBatches.Count; i++)
            {
                Matrix4x4[] batch = chunk.GrassBatches[i];
                if (batch == null || batch.Length == 0) continue;
                int count = keepRatio >= 0.999f ? batch.Length : Mathf.Clamp(Mathf.RoundToInt(batch.Length * keepRatio), 1, batch.Length);
                Graphics.DrawMeshInstanced(
                    activeGrassMesh,
                    0,
                    mat,
                    batch,
                    count,
                    mpb,
                    ShadowCastingMode.Off,
                    true,
                    gameObject.layer
                );
            }

            if (drawAccents)
            {
                for (int i = 0; i < chunk.AccentBatches.Count; i++)
                {
                    Matrix4x4[] batch = chunk.AccentBatches[i];
                    if (batch == null || batch.Length == 0) continue;
                    int count = keepRatio >= 0.999f ? batch.Length : Mathf.Clamp(Mathf.RoundToInt(batch.Length * keepRatio), 1, batch.Length);
                    Graphics.DrawMeshInstanced(
                        customAccentMesh,
                        0,
                        accentMaterial,
                        batch,
                        count,
                        mpb,
                        ShadowCastingMode.Off,
                        true,
                        gameObject.layer
                    );
                }
            }
        }
    }

    private static Camera ResolveActiveCamera()
    {
        if (Application.isPlaying)
        {
            return Camera.main;
        }
#if UNITY_EDITOR
        if (UnityEditor.SceneView.lastActiveSceneView != null && UnityEditor.SceneView.lastActiveSceneView.camera != null)
        {
            return UnityEditor.SceneView.lastActiveSceneView.camera;
        }
#endif
        return Camera.main;
    }

    private static Vector2 ComputeCameraFocusXZ(Camera cam)
    {
        Vector3 camPos = cam.transform.position;
        Vector3 fwd = cam.transform.forward;
        if (fwd.y < -0.05f)
        {
            float t = Mathf.Clamp((0f - camPos.y) / fwd.y, 0f, 110f);
            Vector3 hit = camPos + fwd * t;
            return new Vector2(hit.x, hit.z);
        }
        return new Vector2(camPos.x, camPos.z);
    }

    public int ChunkCount => _chunks.Count;

    [ContextMenu("Rebuild Grass Field")]
    public void RebuildGrass()
    {
        EnsureTuftMesh();
        EnsureMaterial();
        BuildInstanceBatches();
        _isBuilt = true;
    }

    private void BuildInstanceBatches()
    {
        _chunks.Clear();
        CacheTerrainAlphamap();

        List<Vector3> landmarkPositions = CollectLandmarkPositions();
        List<Vector3> treePositions = CollectTreePositions();
        List<Vector3> blockedNodePositions = CollectAllResourceNodePositions();

        System.Random rng = new System.Random(randomSeed);
        bool useAccents = customAccentMesh != null && accentMaterial != null && accentRatio > 0.001f;
        List<Matrix4x4> matrices = new List<Matrix4x4>(meadowTuftCount + treePositions.Count * extraTuftsPerTree);
        List<Matrix4x4> accentMatrices = new List<Matrix4x4>(useAccents ? (meadowTuftCount / 3) : 0);

        // 1. General meadow scatter across the rolling valley terrain.
        for (int i = 0; i < meadowTuftCount; i++)
        {
            float x = NextRange(rng, -areaHalfSize, areaHalfSize);
            float z = NextRange(rng, -areaHalfSize, areaHalfSize);
            Vector3 pos = new Vector3(x, 0f, z);
            pos.y = TerrainUtility.SampleHeight(pos);

            if (pos.y < TerrainUtility.WaterSurfaceY + TerrainUtility.ShorelineMargin)
            {
                continue;
            }

            if (TerrainUtility.SampleSlopeDegrees(pos) > maxGrassSlopeDegrees)
            {
                continue;
            }

            float densityScale = EvaluateLocationScale(pos, landmarkPositions, blockedNodePositions, rng);
            if (densityScale <= 0f)
            {
                continue;
            }

            Matrix4x4 m = CreateTuftMatrix(pos, densityScale, rng);
            if (useAccents && rng.NextDouble() < accentRatio)
            {
                accentMatrices.Add(m);
            }
            else
            {
                matrices.Add(m);
            }
        }

        // 2. Denser grass clusters around perimeter trees (Tree_1â€“Tree_7).
        for (int t = 0; t < treePositions.Count; t++)
        {
            Vector3 treeCenter = treePositions[t];
            for (int i = 0; i < extraTuftsPerTree; i++)
            {
                float angle = NextRange(rng, 0f, Mathf.PI * 2f);
                // Bias slightly closer to the tree drip-line.
                float rNorm = Mathf.Pow((float)rng.NextDouble(), 0.72f);
                float radius = Mathf.Lerp(treeClearRadius, treeClusterRadius, rNorm);

                Vector3 pos = new Vector3(
                    treeCenter.x + Mathf.Cos(angle) * radius,
                    0f,
                    treeCenter.z + Mathf.Sin(angle) * radius
                );

                if (Mathf.Abs(pos.x) > areaHalfSize || Mathf.Abs(pos.z) > areaHalfSize)
                {
                    continue;
                }

                pos.y = TerrainUtility.SampleHeight(pos);
                if (pos.y < TerrainUtility.WaterSurfaceY + TerrainUtility.ShorelineMargin)
                {
                    continue;
                }

                if (TerrainUtility.SampleSlopeDegrees(pos) > maxGrassSlopeDegrees)
                {
                    continue;
                }

                float densityScale = EvaluateLocationScale(pos, landmarkPositions, blockedNodePositions, rng);
                if (densityScale <= 0f)
                {
                    continue;
                }

                // Slightly taller, lush tufts near the forest perimeter.
                Matrix4x4 tm = CreateTuftMatrix(pos, densityScale * 1.12f, rng);
                if (useAccents && rng.NextDouble() < accentRatio * 1.15f)
                {
                    accentMatrices.Add(tm);
                }
                else
                {
                    matrices.Add(tm);
                }
            }
        }

        // Partition into spatial chunks so only chunks inside the camera's detail bubble are drawn.
        BuildSpatialChunks(matrices, accentMatrices);

        // Clear cached alphamap after building chunks so we don't hold extra memory in RAM.
        _cachedAlphaMap = null;
    }

    private void BuildSpatialChunks(List<Matrix4x4> grassMatrices, List<Matrix4x4> accentMatrices)
    {
        float cell = Mathf.Max(16f, chunkSize);
        Dictionary<Vector2Int, List<Matrix4x4>> grassBuckets = new Dictionary<Vector2Int, List<Matrix4x4>>();
        Dictionary<Vector2Int, List<Matrix4x4>> accentBuckets = new Dictionary<Vector2Int, List<Matrix4x4>>();
        Dictionary<Vector2Int, Vector2> minMaxY = new Dictionary<Vector2Int, Vector2>();

        void AddToBucket(Dictionary<Vector2Int, List<Matrix4x4>> buckets, Matrix4x4 m)
        {
            Vector3 p = m.GetColumn(3);
            Vector2Int key = new Vector2Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.z / cell));
            if (!buckets.TryGetValue(key, out List<Matrix4x4> list))
            {
                list = new List<Matrix4x4>();
                buckets[key] = list;
            }
            list.Add(m);

            if (minMaxY.TryGetValue(key, out Vector2 yr))
            {
                minMaxY[key] = new Vector2(Mathf.Min(yr.x, p.y), Mathf.Max(yr.y, p.y));
            }
            else
            {
                minMaxY[key] = new Vector2(p.y, p.y);
            }
        }

        for (int i = 0; i < grassMatrices.Count; i++) AddToBucket(grassBuckets, grassMatrices[i]);
        for (int i = 0; i < accentMatrices.Count; i++) AddToBucket(accentBuckets, accentMatrices[i]);

        HashSet<Vector2Int> allKeys = new HashSet<Vector2Int>(grassBuckets.Keys);
        foreach (Vector2Int k in accentBuckets.Keys) allKeys.Add(k);

        foreach (Vector2Int k in allKeys)
        {
            GrassChunk chunk = new GrassChunk();
            float cx = (k.x + 0.5f) * cell;
            float cz = (k.y + 0.5f) * cell;
            chunk.CenterXZ = new Vector2(cx, cz);
            Vector2 yr = minMaxY.TryGetValue(k, out Vector2 yv) ? yv : new Vector2(-2f, 2f);
            float midY = (yr.x + yr.y) * 0.5f;
            float heightY = Mathf.Max(4f, (yr.y - yr.x) + 3.5f);
            chunk.Bounds = new Bounds(new Vector3(cx, midY, cz), new Vector3(cell + 2f, heightY, cell + 2f));

            if (grassBuckets.TryGetValue(k, out List<Matrix4x4> gList))
            {
                SliceIntoBatches(gList, chunk.GrassBatches);
            }
            if (accentBuckets.TryGetValue(k, out List<Matrix4x4> aList))
            {
                SliceIntoBatches(aList, chunk.AccentBatches);
            }

            _chunks.Add(chunk);
        }
    }

    private static void SliceIntoBatches(List<Matrix4x4> source, List<Matrix4x4[]> target)
    {
        int total = source.Count;
        for (int offset = 0; offset < total; offset += MaxInstancesPerBatch)
        {
            int count = Mathf.Min(MaxInstancesPerBatch, total - offset);
            Matrix4x4[] batch = new Matrix4x4[count];
            source.CopyTo(offset, batch, 0, count);
            target.Add(batch);
        }
    }

    private void CacheTerrainAlphamap()
    {
        _cachedAlphaMap = null;
        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null) terrain = FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null) return;

        TerrainData td = terrain.terrainData;
        if (dirtRoadLayerIndex < 0 || dirtRoadLayerIndex >= td.alphamapLayers) return;

        _cachedAlphaW = td.alphamapWidth;
        _cachedAlphaH = td.alphamapHeight;
        _cachedAlphaLayers = td.alphamapLayers;
        _cachedTerrainOrigin = terrain.transform.position;
        _cachedTerrainSize = td.size;
        _cachedAlphaMap = td.GetAlphamaps(0, 0, _cachedAlphaW, _cachedAlphaH);
    }

    private float SampleCachedDirtRoadWeight(Vector3 worldPos)
    {
        return SampleCachedLayerWeight(worldPos, dirtRoadLayerIndex);
    }

    private float SampleCachedLayerWeight(Vector3 worldPos, int layerIndex)
    {
        if (_cachedAlphaMap == null || layerIndex < 0 || layerIndex >= _cachedAlphaLayers)
        {
            return 0f;
        }

        float nx = (worldPos.x - _cachedTerrainOrigin.x) / Mathf.Max(0.001f, _cachedTerrainSize.x);
        float nz = (worldPos.z - _cachedTerrainOrigin.z) / Mathf.Max(0.001f, _cachedTerrainSize.z);
        if (nx < 0f || nx > 1f || nz < 0f || nz > 1f) return 0f;

        int ax = Mathf.Clamp(Mathf.RoundToInt(nx * (_cachedAlphaW - 1)), 0, _cachedAlphaW - 1);
        int az = Mathf.Clamp(Mathf.RoundToInt(nz * (_cachedAlphaH - 1)), 0, _cachedAlphaH - 1);
        return _cachedAlphaMap[az, ax, layerIndex];
    }

    private float EvaluateLocationScale(
        Vector3 pos,
        List<Vector3> landmarks,
        List<Vector3> trees,
        System.Random rng)
    {
        // Keep packed dirt roads free of grass tufts, with feathered thinning along road shoulders.
        float roadWeight = SampleCachedDirtRoadWeight(pos);
        if (roadWeight >= dirtRoadClearThreshold)
        {
            return 0f;
        }

        // Clear lush green grass tufts inside arid NW/SE desert sand zones, with natural edge thinning.
        float desertWeight = SampleCachedLayerWeight(pos, desertSandLayerIndex);
        if (desertWeight >= desertGrassClearThreshold)
        {
            return 0f;
        }
        if (desertWeight > 0.12f)
        {
            float desertEdgeT = Mathf.InverseLerp(desertGrassClearThreshold, 0.12f, desertWeight);
            if (rng.NextDouble() > desertEdgeT * 0.85f) return 0f;
        }

        float scaleMultiplier = 1f;
        if (roadWeight > 0.08f)
        {
            float shoulderT = Mathf.InverseLerp(dirtRoadClearThreshold, 0.08f, roadWeight);
            if (rng.NextDouble() > shoulderT * 0.85f)
            {
                return 0f;
            }
            scaleMultiplier = Mathf.Min(scaleMultiplier, Mathf.Lerp(0.45f, 1.0f, shoulderT));
        }

        // Keep clear of tree trunks.
        float treeClearSq = treeClearRadius * treeClearRadius;
        for (int i = 0; i < trees.Count; i++)
        {
            Vector2 d = new Vector2(pos.x - trees[i].x, pos.z - trees[i].z);
            if (d.sqrMagnitude < treeClearSq)
            {
                return 0f;
            }
        }

        // Naturally sparse & trampled around Campfire, Well, and Woodpile.
        for (int i = 0; i < landmarks.Count; i++)
        {
            Vector2 d = new Vector2(pos.x - landmarks[i].x, pos.z - landmarks[i].z);
            float dist = d.magnitude;

            if (dist < landmarkClearRadius)
            {
                return 0f;
            }

            if (dist < landmarkTrampleRadius)
            {
                float t = Mathf.InverseLerp(landmarkClearRadius, landmarkTrampleRadius, dist);
                // Reject more tufts closer to the landmark center for a worn-earth look.
                if (rng.NextDouble() > t * 0.78f)
                {
                    return 0f;
                }

                scaleMultiplier = Mathf.Min(scaleMultiplier, Mathf.Lerp(0.45f, 1.0f, t));
            }
        }

        return scaleMultiplier;
    }

    private Matrix4x4 CreateTuftMatrix(Vector3 pos, float heightMultiplier, System.Random rng)
    {
        float yaw = NextRange(rng, 0f, 360f);
        float w = NextRange(rng, widthRange.x, widthRange.y);
        float h = NextRange(rng, heightRange.x, heightRange.y) * heightMultiplier;

        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        if (terrainNormalAlignment > 0.001f)
        {
            Vector3 surfaceNormal = TerrainUtility.SampleNormal(pos);
            Vector3 blendedNormal = Vector3.Slerp(Vector3.up, surfaceNormal, terrainNormalAlignment);
            rot = Quaternion.FromToRotation(Vector3.up, blendedNormal) * rot;
        }

        // Sink root slightly (-0.03m) so blades never float on curved slopes.
        Vector3 groundedPos = new Vector3(pos.x, pos.y - 0.03f, pos.z);
        return Matrix4x4.TRS(groundedPos, rot, new Vector3(w, h, w));
    }

    private List<Vector3> CollectLandmarkPositions()
    {
        List<Vector3> result = new List<Vector3>(8);
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] != null)
            {
                result.Add(landmarks[i].transform.position);
            }
        }

        if (result.Count == 0)
        {
            TryAddByName(result, "Campfire");
            TryAddByName(result, "Woodpile");
            TryAddByName(result, "Well");
        }

        return result;
    }

    private List<Vector3> CollectAllResourceNodePositions()
    {
        List<Vector3> result = new List<Vector3>(16);
        HarvestableNode[] nodes = FindObjectsByType<HarvestableNode>();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] != null)
            {
                result.Add(nodes[i].transform.position);
            }
        }

        return result;
    }

    private List<Vector3> CollectTreePositions()
    {
        List<Vector3> result = new List<Vector3>(8);
        HarvestableTree[] trees = FindObjectsByType<HarvestableTree>();
        for (int i = 0; i < trees.Length; i++)
        {
            if (trees[i] != null)
            {
                result.Add(trees[i].transform.position);
            }
        }

        return result;
    }

    private static void TryAddByName(List<Vector3> list, string goName)
    {
        GameObject go = GameObject.Find(goName);
        if (go != null)
        {
            list.Add(go.transform.position);
        }
    }

    private static float NextRange(System.Random rng, float min, float max)
    {
        return min + (float)rng.NextDouble() * (max - min);
    }

    private void EnsureMaterial()
    {
        if (grassMaterial != null)
        {
            grassMaterial.enableInstancing = true;
            return;
        }

        if (_runtimeFallbackMaterial == null)
        {
            Shader shader = Shader.Find("Custom/URP/GrassWindURP");
            if (shader != null)
            {
                _runtimeFallbackMaterial = new Material(shader)
                {
                    name = "M_GrassTuft_Runtime",
                    enableInstancing = true
                };
            }
        }
    }

    private void EnsureTuftMesh()
    {
        if (_tuftMesh != null)
        {
            return;
        }

        // Build 4 crossed, slightly splayed, 2-segment tapered blades per tuft (24 verts, 12 tris).
        const int bladeCount = 4;
        float[] yawAngles = { 0f, 47f, 95f, 142f };
        float[] bladeHeights = { 0.48f, 0.56f, 0.44f, 0.52f };
        float[] bladeLeans = { 0.09f, 0.12f, 0.08f, 0.11f };
        Vector2[] baseOffsets =
        {
            new Vector2( 0.00f,  0.00f),
            new Vector2( 0.05f, -0.04f),
            new Vector2(-0.05f,  0.04f),
            new Vector2( 0.04f,  0.05f)
        };

        List<Vector3> vertices = new List<Vector3>(bladeCount * 5);
        List<Vector3> normals = new List<Vector3>(bladeCount * 5);
        List<Vector2> uvs = new List<Vector2>(bladeCount * 5);
        List<int> triangles = new List<int>(bladeCount * 9);

        for (int b = 0; b < bladeCount; b++)
        {
            Quaternion rot = Quaternion.Euler(0f, yawAngles[b], 0f);
            Vector3 right = rot * Vector3.right;
            Vector3 forward = rot * Vector3.forward;
            Vector3 rootOffset = new Vector3(baseOffsets[b].x, 0f, baseOffsets[b].y);

            float h = bladeHeights[b];
            float lean = bladeLeans[b];
            float halfW0 = 0.075f;
            float halfW1 = 0.048f;

            int vBase = vertices.Count;

            // Row 0: root (uv.y = 0)
            Vector3 p0L = rootOffset - right * halfW0;
            Vector3 p0R = rootOffset + right * halfW0;

            // Row 1: mid-blade (uv.y = 0.52)
            Vector3 midCenter = rootOffset + Vector3.up * (h * 0.52f) + forward * (lean * 0.4f);
            Vector3 p1L = midCenter - right * halfW1;
            Vector3 p1R = midCenter + right * halfW1;

            // Row 2: tapered tip (uv.y = 1.0)
            Vector3 pTip = rootOffset + Vector3.up * h + forward * lean;

            vertices.Add(p0L);
            vertices.Add(p0R);
            vertices.Add(p1L);
            vertices.Add(p1R);
            vertices.Add(pTip);

            Vector3 n = Vector3.up;
            for (int k = 0; k < 5; k++)
            {
                normals.Add(n);
            }

            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(0f, 0.52f));
            uvs.Add(new Vector2(1f, 0.52f));
            uvs.Add(new Vector2(0.5f, 1f));

            // Lower quad (2 tris) + upper tip triangle (1 tri) = 3 tris per blade.
            triangles.Add(vBase + 0);
            triangles.Add(vBase + 2);
            triangles.Add(vBase + 1);

            triangles.Add(vBase + 1);
            triangles.Add(vBase + 2);
            triangles.Add(vBase + 3);

            triangles.Add(vBase + 2);
            triangles.Add(vBase + 4);
            triangles.Add(vBase + 3);
        }

        _tuftMesh = new Mesh
        {
            name = "ProceduralGrassTuft"
        };
        _tuftMesh.SetVertices(vertices);
        _tuftMesh.SetNormals(normals);
        _tuftMesh.SetUVs(0, uvs);
        _tuftMesh.SetTriangles(triangles, 0);
        _tuftMesh.RecalculateBounds();
    }

    private void CleanupProceduralAssets()
    {
        if (_tuftMesh != null)
        {
            if (Application.isPlaying)
            {
                Destroy(_tuftMesh);
            }
            else
            {
                DestroyImmediate(_tuftMesh);
            }

            _tuftMesh = null;
        }

        if (_runtimeFallbackMaterial != null)
        {
            if (Application.isPlaying)
            {
                Destroy(_runtimeFallbackMaterial);
            }
            else
            {
                DestroyImmediate(_runtimeFallbackMaterial);
            }

            _runtimeFallbackMaterial = null;
        }

        _chunks.Clear();
        _isBuilt = false;
    }
}
