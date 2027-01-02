using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Procedural Stone Foundation Skirt for buildings placed on sloped terrain.
/// Samples the terrain at the building's center and 4 footprint corners, seats the building
/// at the highest corner (with a snug 0.12m embed), and generates an auto-tiled stone
/// plinth box extending down to minCornerHeight - 0.50m whenever dropDepth > 0.08m.
/// Recomputes deterministically from transform.position + terrain on Start() so F5/F9
/// Save/Load and LAN Co-op require zero extra save fields.
/// </summary>
public class BuildingFoundation : MonoBehaviour
{
    public const string SkirtChildName = "__FoundationSkirt";
    public const float MinDropThreshold = 0.08f;
    public const float UphillEmbedDepth = 0.12f;
    public const float DownhillExtraDepth = 0.50f;
    public const float FootprintInsetRatio = 0.97f;
    public const float TileMeters = 2.2f;

    public struct FoundationMetrics
    {
        public float minHeight;
        public float maxHeight;
        public float dropDepth;
        public float seatedY;
        public float skirtHeight;
        public bool needsSkirt;
    }

    [Header("Foundation Footprint")]
    public Vector3 footprintSize = new Vector3(4.5f, 3.5f, 4.5f);
    public bool isGhostPreview;

    private GameObject _skirtGo;
    private MeshFilter _skirtMf;
    private MeshRenderer _skirtMr;
    private Mesh _skirtMesh;
    private Vector3 _lastBuiltDims;
    private bool _hasBuiltOnce;
    public FoundationMetrics LastMetrics { get; private set; }

    private static Material _sharedFoundationMat;
    private static Texture2D _sharedProceduralStoneTex;

    public static FoundationMetrics ComputeFoundationMetrics(Vector3 position, Quaternion rotation, Vector3 footprint)
    {
        float halfW = Mathf.Max(0.4f, footprint.x * 0.5f);
        float halfD = Mathf.Max(0.4f, footprint.z * 0.5f);

        float centerH = TerrainUtility.SampleHeight(position);
        float minH = centerH;
        float maxH = centerH;

        Vector3[] offsets =
        {
            new Vector3(-halfW, 0f, -halfD),
            new Vector3( halfW, 0f, -halfD),
            new Vector3(-halfW, 0f,  halfD),
            new Vector3( halfW, 0f,  halfD)
        };

        for (int i = 0; i < offsets.Length; i++)
        {
            float h = TerrainUtility.SampleHeight(position + rotation * offsets[i]);
            if (h < minH) minH = h;
            if (h > maxH) maxH = h;
        }

        float drop = maxH - minH;
        float seatedY = drop > MinDropThreshold ? (maxH - UphillEmbedDepth) : centerH;
        float bottomY = minH - DownhillExtraDepth;
        float skirtH = Mathf.Max(0.40f, seatedY - bottomY);

        return new FoundationMetrics
        {
            minHeight = minH,
            maxHeight = maxH,
            dropDepth = drop,
            seatedY = seatedY,
            skirtHeight = skirtH,
            needsSkirt = drop > MinDropThreshold
        };
    }

    public static bool SupportsFoundation(BuildingDefinition def)
    {
        if (def == null) return false;
        if (def.requiresWaterCrossing || def.requiresMineralNode) return false;
        if (def.prefab != null && def.prefab.GetComponent<PlantableTreeGrowth>() != null) return false;
        return true;
    }

    private void Start()
    {
        if (!isGhostPreview)
        {
            if (footprintSize.x <= 0.1f || footprintSize.z <= 0.1f)
            {
                BoxCollider box = GetComponent<BoxCollider>();
                if (box != null) footprintSize = box.size;
            }

            // If ConstructionSite already built the skirt and swapped its reveal material, do not overwrite it.
            ConstructionSite site = GetComponent<ConstructionSite>();
            if (_hasBuiltOnce && site != null && !site.IsComplete)
            {
                return;
            }

            RebuildFoundation(seatTransformToHighestCorner: false);
        }
    }

    private void OnDestroy()
    {
        if (_skirtMesh != null)
        {
            Destroy(_skirtMesh);
            _skirtMesh = null;
        }
    }

    public FoundationMetrics ConfigureAndBuild(Vector3 footprint, bool seatTransformToHighestCorner, Material overrideMaterial = null)
    {
        footprintSize = footprint;
        return RebuildFoundation(seatTransformToHighestCorner, overrideMaterial);
    }

    public FoundationMetrics RebuildFoundation(bool seatTransformToHighestCorner, Material overrideMaterial = null)
    {
        FoundationMetrics m = ComputeFoundationMetrics(transform.position, transform.rotation, footprintSize);
        LastMetrics = m;
        _hasBuiltOnce = true;

        if (seatTransformToHighestCorner)
        {
            Vector3 p = transform.position;
            p.y = m.seatedY;
            transform.position = p;
        }

        EnsureSkirtObject();

        if (!m.needsSkirt)
        {
            if (_skirtGo != null && _skirtGo.activeSelf) _skirtGo.SetActive(false);
            return m;
        }

        if (!_skirtGo.activeSelf) _skirtGo.SetActive(true);

        // Measure actual visual footprint XZ when available so the stone skirt hugs the building's real stone base snugly.
        Vector3 effectiveFootprint = ResolveVisualFootprint(footprintSize);

        // Compute skirt height relative to the building's actual transform.position.y so saved/seated heights always reach minHeight - 0.50m.
        float actualHeight = Mathf.Max(0.45f, (transform.position.y + 0.08f) - (m.minHeight - DownhillExtraDepth));
        float w = Mathf.Max(0.5f, effectiveFootprint.x * FootprintInsetRatio);
        float d = Mathf.Max(0.5f, effectiveFootprint.z * FootprintInsetRatio);

        Vector3 dims = new Vector3(w, actualHeight, d);
        if ((dims - _lastBuiltDims).sqrMagnitude > 0.0004f || _skirtMesh == null)
        {
            _lastBuiltDims = dims;
            BuildAutoTiledBoxMesh(w, actualHeight, d, topLocalY: 0.08f);
            _skirtMf.sharedMesh = _skirtMesh;
        }

        if (_skirtMr != null)
        {
            _skirtMr.sharedMaterial = overrideMaterial != null ? overrideMaterial : GetOrCreateFoundationMaterial();
        }

        return m;
    }

    public void SetGhostMaterial(Material ghostMat)
    {
        if (_skirtMr != null && ghostMat != null)
        {
            _skirtMr.sharedMaterial = ghostMat;
        }
    }

    private void EnsureSkirtObject()
    {
        if (_skirtGo != null) return;
        Transform existing = transform.Find(SkirtChildName);
        if (existing != null)
        {
            _skirtGo = existing.gameObject;
        }
        else
        {
            _skirtGo = new GameObject(SkirtChildName);
            _skirtGo.transform.SetParent(transform, false);
            _skirtGo.transform.localPosition = Vector3.zero;
            _skirtGo.transform.localRotation = Quaternion.identity;
            _skirtGo.transform.localScale = Vector3.one;
        }

        _skirtMf = _skirtGo.GetComponent<MeshFilter>();
        if (_skirtMf == null) _skirtMf = _skirtGo.AddComponent<MeshFilter>();
        _skirtMr = _skirtGo.GetComponent<MeshRenderer>();
        if (_skirtMr == null) _skirtMr = _skirtGo.AddComponent<MeshRenderer>();
        _skirtMr.shadowCastingMode = isGhostPreview ? ShadowCastingMode.Off : ShadowCastingMode.On;
        _skirtMr.receiveShadows = !isGhostPreview;
    }

    /// <summary>
    /// Builds a 24-vertex box mesh with world-metric UVs on every side face so stone masonry
    /// never stretches vertically or horizontally regardless of slope drop depth.
    /// </summary>
    private void BuildAutoTiledBoxMesh(float width, float height, float depth, float topLocalY)
    {
        if (_skirtMesh == null)
        {
            _skirtMesh = new Mesh { name = "ProceduralFoundationSkirtMesh" };
        }
        else
        {
            _skirtMesh.Clear();
        }

        float hw = width * 0.5f;
        float hd = depth * 0.5f;
        float yTop = topLocalY;
        float yBot = topLocalY - height;

        float uW = width / TileMeters;
        float uD = depth / TileMeters;
        float vH = height / TileMeters;

        Vector3[] verts =
        {
            // Front (+Z)
            new Vector3(-hw, yBot,  hd), new Vector3( hw, yBot,  hd), new Vector3( hw, yTop,  hd), new Vector3(-hw, yTop,  hd),
            // Back (-Z)
            new Vector3( hw, yBot, -hd), new Vector3(-hw, yBot, -hd), new Vector3(-hw, yTop, -hd), new Vector3( hw, yTop, -hd),
            // Left (-X)
            new Vector3(-hw, yBot, -hd), new Vector3(-hw, yBot,  hd), new Vector3(-hw, yTop,  hd), new Vector3(-hw, yTop, -hd),
            // Right (+X)
            new Vector3( hw, yBot,  hd), new Vector3( hw, yBot, -hd), new Vector3( hw, yTop, -hd), new Vector3( hw, yTop,  hd),
            // Top (+Y)
            new Vector3(-hw, yTop,  hd), new Vector3( hw, yTop,  hd), new Vector3( hw, yTop, -hd), new Vector3(-hw, yTop, -hd)
        };

        Vector3[] norms =
        {
            Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            Vector3.back,    Vector3.back,    Vector3.back,    Vector3.back,
            Vector3.left,    Vector3.left,    Vector3.left,    Vector3.left,
            Vector3.right,   Vector3.right,   Vector3.right,   Vector3.right,
            Vector3.up,      Vector3.up,      Vector3.up,      Vector3.up
        };

        Vector2[] uvs =
        {
            new Vector2(0f, 0f), new Vector2(uW, 0f), new Vector2(uW, vH), new Vector2(0f, vH),
            new Vector2(0f, 0f), new Vector2(uW, 0f), new Vector2(uW, vH), new Vector2(0f, vH),
            new Vector2(0f, 0f), new Vector2(uD, 0f), new Vector2(uD, vH), new Vector2(0f, vH),
            new Vector2(0f, 0f), new Vector2(uD, 0f), new Vector2(uD, vH), new Vector2(0f, vH),
            new Vector2(0f, 0f), new Vector2(uW, 0f), new Vector2(uW, uD), new Vector2(0f, uD)
        };

        // Unity left-handed CW winding viewed from outside each face so all 4 side walls + top face outward!
        int[] tris =
        {
            0, 1, 2, 0, 2, 3,       // Front (+Z)
            4, 5, 6, 4, 6, 7,       // Back (-Z)
            8, 9, 10, 8, 10, 11,    // Left (-X)
            12, 13, 14, 12, 14, 15, // Right (+X)
            16, 17, 18, 16, 18, 19  // Top (+Y)
        };

        _skirtMesh.vertices = verts;
        _skirtMesh.normals = norms;
        _skirtMesh.uv = uvs;
        _skirtMesh.triangles = tris;
        _skirtMesh.RecalculateBounds();
    }

    private Vector3 ResolveVisualFootprint(Vector3 fallback)
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null && box.size.x > 0.5f && box.size.z > 0.5f)
        {
            return new Vector3(
                Mathf.Max(fallback.x, box.size.x),
                Mathf.Max(fallback.y, box.size.y),
                Mathf.Max(fallback.z, box.size.z));
        }
        return fallback;
    }

    public static Material GetOrCreateFoundationMaterial()
    {
        if (_sharedFoundationMat != null) return _sharedFoundationMat;

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        _sharedFoundationMat = new Material(lit) { name = "M_FoundationStone_URP" };
        _sharedFoundationMat.SetColor("_BaseColor", new Color(0.56f, 0.54f, 0.50f, 1f));
        _sharedFoundationMat.SetFloat("_Smoothness", 0.14f);
        _sharedFoundationMat.SetFloat("_Metallic", 0.0f);
        _sharedFoundationMat.enableInstancing = true;

        Texture2D stoneTex = GetOrCreateProceduralStoneTexture();
        if (stoneTex != null)
        {
            _sharedFoundationMat.SetTexture("_BaseMap", stoneTex);
            _sharedFoundationMat.SetTexture("_MainTex", stoneTex);
        }

        return _sharedFoundationMat;
    }

    private static Texture2D GetOrCreateProceduralStoneTexture()
    {
        if (_sharedProceduralStoneTex != null) return _sharedProceduralStoneTex;

        const int res = 128;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, mipChain: true)
        {
            name = "ProceduralFoundationMasonry",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };

        // Crisp stylized medieval ashlar stone blocks with dark mortar seams.
        const int rows = 6;
        const int cols = 4;
        for (int y = 0; y < res; y++)
        {
            int row = (y * rows) / res;
            float rowLocalY = ((float)(y * rows) / res) - row;
            float xOffset = (row % 2 == 1) ? 0.5f : 0f;

            for (int x = 0; x < res; x++)
            {
                float colF = ((float)(x * cols) / res) + xOffset;
                int col = Mathf.FloorToInt(colF);
                float colLocalX = colF - col;

                bool mortar = rowLocalY < 0.10f || rowLocalY > 0.93f || colLocalX < 0.06f || colLocalX > 0.95f;
                float blockHash = Mathf.Abs(Mathf.Sin((row * 17.3f + (col % cols) * 43.1f) * 3.17f));
                float grain = Mathf.PerlinNoise(x * 0.18f + 5.1f, y * 0.18f + 9.7f);

                float lum = mortar
                    ? Mathf.Lerp(0.36f, 0.44f, grain)
                    : Mathf.Lerp(0.68f, 0.94f, blockHash * 0.65f + grain * 0.35f);

                // Subtle warm-cool medieval stone variation
                Color c = new Color(lum * 1.00f, lum * 0.98f, lum * 0.94f, 1f);
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply(true, makeNoLongerReadable: true);
        _sharedProceduralStoneTex = tex;
        return _sharedProceduralStoneTex;
    }
}
