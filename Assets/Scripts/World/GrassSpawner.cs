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

    [Header("Material")]
    public Material grassMaterial;

    [Header("Field Coverage")]
    public float areaHalfSize = 58f;
    [Range(500, 12000)] public int meadowTuftCount = 6200;
    [Range(0, 300)] public int extraTuftsPerTree = 140;
    public int randomSeed = 1337;
    [Range(5f, 60f)] public float maxGrassSlopeDegrees = 28f;
    [Range(0f, 1f)] public float terrainNormalAlignment = 0.45f;

    [Header("Tuft Scale")]
    public Vector2 widthRange = new Vector2(0.85f, 1.35f);
    public Vector2 heightRange = new Vector2(0.75f, 1.35f);

    [Header("Landmark Trampling & Tree Clustering")]
    public float landmarkClearRadius = 2.2f;
    public float landmarkTrampleRadius = 4.6f;
    public float treeClearRadius = 1.15f;
    public float treeClusterRadius = 5.2f;

    [Header("Dirt Road Clearing")]
    public int dirtRoadLayerIndex = 3;
    [Range(0.05f, 0.9f)] public float dirtRoadClearThreshold = 0.28f;

    private Mesh _tuftMesh;
    private Material _runtimeFallbackMaterial;
    private readonly List<Matrix4x4[]> _batches = new List<Matrix4x4[]>();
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

        Material mat = grassMaterial != null ? grassMaterial : _runtimeFallbackMaterial;
        if (_tuftMesh == null || mat == null || _batches.Count == 0)
        {
            return;
        }

        if (!mat.enableInstancing)
        {
            mat.enableInstancing = true;
        }

        for (int i = 0; i < _batches.Count; i++)
        {
            Matrix4x4[] batch = _batches[i];
            if (batch != null && batch.Length > 0)
            {
                Graphics.DrawMeshInstanced(
                    _tuftMesh,
                    0,
                    mat,
                    batch,
                    batch.Length,
                    null,
                    ShadowCastingMode.Off,
                    true,
                    gameObject.layer
                );
            }
        }
    }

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
        _batches.Clear();
        CacheTerrainAlphamap();

        List<Vector3> landmarkPositions = CollectLandmarkPositions();
        List<Vector3> treePositions = CollectTreePositions();
        List<Vector3> blockedNodePositions = CollectAllResourceNodePositions();

        System.Random rng = new System.Random(randomSeed);
        List<Matrix4x4> matrices = new List<Matrix4x4>(meadowTuftCount + treePositions.Count * extraTuftsPerTree);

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

            matrices.Add(CreateTuftMatrix(pos, densityScale, rng));
        }

        // 2. Denser grass clusters around perimeter trees (Tree_1–Tree_7).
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
                matrices.Add(CreateTuftMatrix(pos, densityScale * 1.12f, rng));
            }
        }

        // Slice into hardware GPU instancing batches (max 1023 per DrawMeshInstanced call).
        int total = matrices.Count;
        for (int offset = 0; offset < total; offset += MaxInstancesPerBatch)
        {
            int count = Mathf.Min(MaxInstancesPerBatch, total - offset);
            Matrix4x4[] batch = new Matrix4x4[count];
            matrices.CopyTo(offset, batch, 0, count);
            _batches.Add(batch);
        }
        // Clear cached alphamap after building batches so we don't hold extra memory in RAM.
        _cachedAlphaMap = null;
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
        if (_cachedAlphaMap == null || dirtRoadLayerIndex < 0 || dirtRoadLayerIndex >= _cachedAlphaLayers)
        {
            return 0f;
        }

        float nx = (worldPos.x - _cachedTerrainOrigin.x) / Mathf.Max(0.001f, _cachedTerrainSize.x);
        float nz = (worldPos.z - _cachedTerrainOrigin.z) / Mathf.Max(0.001f, _cachedTerrainSize.z);
        if (nx < 0f || nx > 1f || nz < 0f || nz > 1f) return 0f;

        int ax = Mathf.Clamp(Mathf.RoundToInt(nx * (_cachedAlphaW - 1)), 0, _cachedAlphaW - 1);
        int az = Mathf.Clamp(Mathf.RoundToInt(nz * (_cachedAlphaH - 1)), 0, _cachedAlphaH - 1);
        return _cachedAlphaMap[az, ax, dirtRoadLayerIndex];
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
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>(FindObjectsSortMode.None);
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
        HarvestableNode[] nodes = FindObjectsByType<HarvestableNode>(FindObjectsSortMode.None);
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
        HarvestableTree[] trees = FindObjectsByType<HarvestableTree>(FindObjectsSortMode.None);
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

        _batches.Clear();
        _isBuilt = false;
    }
}
