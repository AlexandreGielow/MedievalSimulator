using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dynamic Manor Lords-style Backyard Extension visual controller attached to House prefabs.
/// Spawns a terrain-conforming wooden fenced plot behind the House with a recessed muted
/// tilled soil plane and exposes serialized prop prefab hooks (gardenCropPrefab,
/// chickenCoopPrefab, orchardTreePrefab) with lightweight low-poly placeholders until
/// dedicated Meshy assets are dropped in.
/// </summary>
public class HouseBackyardExtension : MonoBehaviour
{
    [Header("Plot Layout (Relative to House Rear)")]
    public Vector3 rearLocalOffset = new Vector3(0f, 0f, -3.55f);
    public Vector2 plotHalfExtents = new Vector2(2.05f, 1.55f);

    [Header("Custom 3D Prop Prefab Hooks (Optional — Low-Poly Placeholders Used When Null)")]
    [Tooltip("Optional prefab spawned along each Vegetable Garden crop cluster (scaled 0.2x -> 1.0x over growth).")]
    public GameObject gardenCropPrefab;
    [Tooltip("Optional prefab spawned as the Chicken Coop structure inside the fenced yard.")]
    public GameObject chickenCoopPrefab;
    [Tooltip("Optional prefab spawned for each of the 4 Orchard fruit trees inside the fenced yard.")]
    public GameObject orchardTreePrefab;

    private struct WanderingChicken
    {
        public Transform root;
        public Vector3 homeLocal;
        public Vector3 targetLocal;
        public float waitTimer;
        public float bobPhase;
    }

    private Transform _plotAnchor;
    private GameObject _activePlotRoot;
    private BackyardExtensionType _builtType = BackyardExtensionType.None;

    private readonly List<Transform> _gardenCropClusters = new List<Transform>(16);
    private readonly List<Vector3> _gardenCropBaseScales = new List<Vector3>(16);
    private readonly List<Transform> _orchardTreeRoots = new List<Transform>(4);
    private readonly List<Renderer> _orchardCanopyRenderers = new List<Renderer>(8);
    private readonly List<GameObject> _orchardBlossomClusters = new List<GameObject>(16);
    private readonly List<GameObject> _orchardAppleClusters = new List<GameObject>(16);
    private readonly List<WanderingChicken> _chickens = new List<WanderingChicken>(4);

    private static Material _fenceWoodMat;
    private static Material _soilPlaneMat;
    private static Material _soilRidgeMat;
    private static Material _veggieLeafMat;
    private static Material _coopRoofMat;
    private static Material _chickenWhiteMat;
    private static Material _chickenBrownMat;
    private static Material _trunkWoodMat;
    private static Material _springCanopyMat;
    private static Material _summerCanopyMat;
    private static Material _autumnCanopyMat;
    private static Material _winterCanopyMat;
    private static Material _blossomMat;
    private static Material _appleMat;

    public GameObject ActivePlotRoot => _activePlotRoot;
    public BackyardExtensionType BuiltType => _builtType;

    public Transform EnsurePlotAnchor(Transform existingAnchor = null)
    {
        if (existingAnchor != null)
        {
            _plotAnchor = existingAnchor;
            return _plotAnchor;
        }

        if (_plotAnchor != null) return _plotAnchor;

        Transform found = transform.Find("BackyardPlotAnchor");
        if (found != null)
        {
            _plotAnchor = found;
            return _plotAnchor;
        }

        GameObject anchorGo = new GameObject("BackyardPlotAnchor");
        anchorGo.transform.SetParent(transform, false);
        anchorGo.transform.localPosition = rearLocalOffset;
        _plotAnchor = anchorGo.transform;
        return _plotAnchor;
    }

    public GameObject BuildExtensionVisual(BackyardExtensionType type, Transform anchor = null)
    {
        if (type == BackyardExtensionType.None)
        {
            ClearVisual();
            return null;
        }

        EnsurePlotAnchor(anchor);

        if (_activePlotRoot != null && _builtType == type)
        {
            _activePlotRoot.SetActive(true);
            return _activePlotRoot;
        }

        ClearVisual();
        EnsureMaterials();

        _builtType = type;
        string rootName = type == BackyardExtensionType.AppleOrchard
            ? "AppleOrchardPlot"
            : (type == BackyardExtensionType.ChickenCoop ? "ChickenCoopPlot" : "VegetableGardenPlot");

        _activePlotRoot = new GameObject(rootName);
        _activePlotRoot.transform.SetParent(_plotAnchor, false);
        _activePlotRoot.transform.localPosition = Vector3.zero;
        _activePlotRoot.transform.localRotation = Quaternion.identity;

        float hw = Mathf.Max(1.4f, plotHalfExtents.x);
        float hd = Mathf.Max(1.1f, plotHalfExtents.y);

        // 1. Terrain-conforming wooden fence posts & sloped rails (zero floating corners on hills).
        BuildTerrainConformingFence(_activePlotRoot.transform, hw, hd);

        // 2. Slightly recessed muted earthy soil/dirt plane inside the fence.
        BuildTerrainConformingSoilPlane(_activePlotRoot.transform, hw * 0.92f, hd * 0.92f);

        // 3. Extension-specific props (using serialized prefab hooks when assigned, else low-poly placeholders).
        switch (type)
        {
            case BackyardExtensionType.VegetableGarden:
                BuildVegetableGardenProps(_activePlotRoot.transform);
                break;
            case BackyardExtensionType.ChickenCoop:
                BuildChickenCoopProps(_activePlotRoot.transform);
                break;
            case BackyardExtensionType.AppleOrchard:
                BuildAppleOrchardProps(_activePlotRoot.transform);
                break;
        }

        return _activePlotRoot;
    }

    public void ClearVisual()
    {
        if (_activePlotRoot != null)
        {
            Destroy(_activePlotRoot);
            _activePlotRoot = null;
        }
        _builtType = BackyardExtensionType.None;
        _gardenCropClusters.Clear();
        _gardenCropBaseScales.Clear();
        _orchardTreeRoots.Clear();
        _orchardCanopyRenderers.Clear();
        _orchardBlossomClusters.Clear();
        _orchardAppleClusters.Clear();
        _chickens.Clear();
    }

    public void SyncGrowthAndSeason(float growthProgress, Season season, bool harvestReady, int applesRemaining)
    {
        if (_activePlotRoot == null) return;

        if (_builtType == BackyardExtensionType.VegetableGarden)
        {
            float scale = season == Season.Winter
                ? 0.20f
                : Mathf.Lerp(0.20f, 1.0f, Mathf.Clamp01(growthProgress));
            for (int i = 0; i < _gardenCropClusters.Count; i++)
            {
                if (_gardenCropClusters[i] == null) continue;
                Vector3 baseS = _gardenCropBaseScales[i];
                _gardenCropClusters[i].localScale = new Vector3(
                    baseS.x * Mathf.Lerp(0.55f, 1.0f, scale),
                    baseS.y * scale,
                    baseS.z * Mathf.Lerp(0.55f, 1.0f, scale));
            }
            return;
        }

        if (_builtType == BackyardExtensionType.AppleOrchard)
        {
            EnsureMaterials();
            float treeScale = Mathf.Lerp(0.45f, 1.0f, Mathf.Clamp01(growthProgress));
            for (int i = 0; i < _orchardTreeRoots.Count; i++)
            {
                if (_orchardTreeRoots[i] != null)
                {
                    _orchardTreeRoots[i].localScale = Vector3.one * treeScale;
                }
            }

            Material canopyMat = _summerCanopyMat;
            if (season == Season.Spring) canopyMat = _springCanopyMat;
            else if (season == Season.Autumn) canopyMat = _autumnCanopyMat;
            else if (season == Season.Winter) canopyMat = _winterCanopyMat;

            for (int i = 0; i < _orchardCanopyRenderers.Count; i++)
            {
                if (_orchardCanopyRenderers[i] != null)
                {
                    _orchardCanopyRenderers[i].sharedMaterial = canopyMat;
                }
            }

            bool showBlossoms = season == Season.Spring && growthProgress >= 0.45f;
            for (int i = 0; i < _orchardBlossomClusters.Count; i++)
            {
                if (_orchardBlossomClusters[i] != null)
                {
                    _orchardBlossomClusters[i].SetActive(showBlossoms);
                }
            }

            bool showApples = harvestReady && applesRemaining > 0;
            for (int i = 0; i < _orchardAppleClusters.Count; i++)
            {
                if (_orchardAppleClusters[i] != null)
                {
                    _orchardAppleClusters[i].SetActive(showApples);
                }
            }
        }
    }

    private void Update()
    {
        if (_builtType != BackyardExtensionType.ChickenCoop || _chickens.Count == 0 || _activePlotRoot == null)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        for (int i = 0; i < _chickens.Count; i++)
        {
            WanderingChicken c = _chickens[i];
            if (c.root == null) continue;

            c.bobPhase += dt * 7.5f;
            Vector3 toTarget = c.targetLocal - c.root.localPosition;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude < 0.02f)
            {
                c.waitTimer -= dt;
                if (c.waitTimer <= 0f)
                {
                    c.waitTimer = Random.Range(1.2f, 3.2f);
                    c.targetLocal = new Vector3(
                        Random.Range(0.05f, plotHalfExtents.x - 0.35f),
                        0f,
                        Random.Range(-plotHalfExtents.y + 0.35f, plotHalfExtents.y - 0.35f));
                }
                // Gentle pecking bob while idle
                float groundY = SampleLocalGroundY(_activePlotRoot.transform, c.root.localPosition);
                c.root.localPosition = new Vector3(c.root.localPosition.x, groundY + 0.11f + Mathf.Abs(Mathf.Sin(c.bobPhase * 0.6f)) * 0.03f, c.root.localPosition.z);
            }
            else
            {
                Vector3 dir = toTarget.normalized;
                Vector3 nextPos = c.root.localPosition + dir * (0.45f * dt);
                float groundY = SampleLocalGroundY(_activePlotRoot.transform, nextPos);
                nextPos.y = groundY + 0.12f + Mathf.Abs(Mathf.Sin(c.bobPhase)) * 0.045f;
                c.root.localPosition = nextPos;
                c.root.localRotation = Quaternion.Slerp(c.root.localRotation, Quaternion.LookRotation(dir, Vector3.up), dt * 6f);
            }

            _chickens[i] = c;
        }
    }

    private void BuildTerrainConformingFence(Transform parent, float hw, float hd)
    {
        // 8 perimeter fence posts around the rectangular plot, each grounded to exact terrain height.
        Vector3[] postXZ =
        {
            new Vector3(-hw, 0f, -hd),
            new Vector3( 0f, 0f, -hd),
            new Vector3( hw, 0f, -hd),
            new Vector3( hw, 0f,  0f),
            new Vector3( hw, 0f,  hd),
            new Vector3( 0f, 0f,  hd),
            new Vector3(-hw, 0f,  hd),
            new Vector3(-hw, 0f,  0f)
        };

        Vector3[] postTops = new Vector3[postXZ.Length];
        for (int i = 0; i < postXZ.Length; i++)
        {
            float groundY = SampleLocalGroundY(parent, postXZ[i]);
            // Embed post 0.15m into soil so steep slopes never show a gap under any post.
            Vector3 p = new Vector3(postXZ[i].x, groundY + 0.28f, postXZ[i].z);
            SpawnPrimitive(parent, $"FencePost_{i + 1}", PrimitiveType.Cube, p, Quaternion.identity, new Vector3(0.11f, 0.86f, 0.11f), _fenceWoodMat);
            postTops[i] = new Vector3(postXZ[i].x, groundY, postXZ[i].z);
        }

        // Connect consecutive posts with sloped lower & upper rails (leaving a narrow entrance gap on the front side toward the house).
        for (int i = 0; i < postTops.Length; i++)
        {
            int next = (i + 1) % postTops.Length;
            // Skip front-center gate segment between post 4 -> 5 so residents walk straight into the yard.
            if (i == 4) continue;

            SpawnSlopedRail(parent, $"RailLo_{i}", postTops[i] + Vector3.up * 0.24f, postTops[next] + Vector3.up * 0.24f, 0.06f, 0.08f);
            SpawnSlopedRail(parent, $"RailHi_{i}", postTops[i] + Vector3.up * 0.56f, postTops[next] + Vector3.up * 0.56f, 0.06f, 0.08f);
        }
    }

    private void SpawnSlopedRail(Transform parent, string name, Vector3 a, Vector3 b, float thickness, float height)
    {
        Vector3 delta = b - a;
        float len = delta.magnitude;
        if (len < 0.05f) return;

        Vector3 mid = (a + b) * 0.5f;
        Quaternion rot = Quaternion.LookRotation(delta.normalized, Vector3.up);
        SpawnPrimitive(parent, name, PrimitiveType.Cube, mid, rot, new Vector3(thickness, height, len + 0.06f), _fenceWoodMat);
    }

    private void BuildTerrainConformingSoilPlane(Transform parent, float hw, float hd)
    {
        // Build a 2x2 grid of recessed tilled-earth pads so the soil follows terrain slope cleanly.
        float cellW = hw;
        float cellD = hd;
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                float cx = (ix == 0 ? -0.5f : 0.5f) * cellW;
                float cz = (iz == 0 ? -0.5f : 0.5f) * cellD;
                float gy = SampleLocalGroundY(parent, new Vector3(cx, 0f, cz));
                SpawnPrimitive(
                    parent,
                    $"TilledSoilPad_{ix}_{iz}",
                    PrimitiveType.Cube,
                    new Vector3(cx, gy + 0.015f, cz),
                    Quaternion.identity,
                    new Vector3(cellW * 0.98f, 0.06f, cellD * 0.98f),
                    _soilPlaneMat);
            }
        }
    }

    private void BuildVegetableGardenProps(Transform parent)
    {
        _gardenCropClusters.Clear();
        _gardenCropBaseScales.Clear();

        for (int r = 0; r < 4; r++)
        {
            float rz = -0.92f + r * 0.61f;
            float ridgeY = SampleLocalGroundY(parent, new Vector3(0f, 0f, rz));
            SpawnPrimitive(parent, $"SoilRidge_{r + 1}", PrimitiveType.Cube,
                new Vector3(0f, ridgeY + 0.08f, rz), Quaternion.identity, new Vector3(3.25f, 0.14f, 0.36f), _soilRidgeMat);

            for (int c = 0; c < 3; c++)
            {
                float cx = -1.05f + c * 1.05f;
                float cy = SampleLocalGroundY(parent, new Vector3(cx, 0f, rz));
                Vector3 pos = new Vector3(cx, cy + 0.15f, rz);

                if (gardenCropPrefab != null)
                {
                    GameObject inst = Instantiate(gardenCropPrefab, parent);
                    inst.name = $"GardenCrop_{r + 1}_{c + 1}";
                    inst.transform.localPosition = pos;
                    inst.transform.localRotation = Quaternion.Euler(0f, (r * 37 + c * 91) % 360, 0f);
                    StripColliders(inst);
                    _gardenCropClusters.Add(inst.transform);
                    _gardenCropBaseScales.Add(inst.transform.localScale);
                }
                else
                {
                    GameObject leaf = SpawnPrimitive(parent, $"VeggieCluster_{r + 1}_{c + 1}", PrimitiveType.Cube,
                        pos + Vector3.up * 0.12f, Quaternion.Euler(0f, (r * 23 + c * 41) % 90, 0f),
                        new Vector3(0.72f, 0.34f, 0.28f), _veggieLeafMat);
                    _gardenCropClusters.Add(leaf.transform);
                    _gardenCropBaseScales.Add(leaf.transform.localScale);
                }
            }
        }
    }

    private void BuildChickenCoopProps(Transform parent)
    {
        _chickens.Clear();

        Vector3 coopXZ = new Vector3(-0.82f, 0f, -0.35f);
        float coopGroundY = SampleLocalGroundY(parent, coopXZ);

        if (chickenCoopPrefab != null)
        {
            GameObject inst = Instantiate(chickenCoopPrefab, parent);
            inst.name = "ChickenCoopStructure";
            inst.transform.localPosition = new Vector3(coopXZ.x, coopGroundY, coopXZ.z);
            inst.transform.localRotation = Quaternion.identity;
            StripColliders(inst);
        }
        else
        {
            SpawnPrimitive(parent, "CoopBody", PrimitiveType.Cube, new Vector3(coopXZ.x, coopGroundY + 0.45f, coopXZ.z), Quaternion.identity, new Vector3(1.30f, 0.85f, 1.00f), _fenceWoodMat);
            SpawnPrimitive(parent, "CoopRoofL", PrimitiveType.Cube, new Vector3(coopXZ.x, coopGroundY + 0.98f, coopXZ.z - 0.26f), Quaternion.Euler(-28f, 0f, 0f), new Vector3(1.46f, 0.11f, 0.74f), _coopRoofMat);
            SpawnPrimitive(parent, "CoopRoofR", PrimitiveType.Cube, new Vector3(coopXZ.x, coopGroundY + 0.98f, coopXZ.z + 0.26f), Quaternion.Euler( 28f, 0f, 0f), new Vector3(1.46f, 0.11f, 0.74f), _coopRoofMat);
            SpawnPrimitive(parent, "CoopRamp", PrimitiveType.Cube, new Vector3(coopXZ.x + 0.62f, coopGroundY + 0.20f, coopXZ.z + 0.52f), Quaternion.Euler(24f, 0f, 0f), new Vector3(0.40f, 0.06f, 0.64f), _fenceWoodMat);
        }

        // 3 animated bobbing/wandering chickens inside the yard.
        Vector3[] starts =
        {
            new Vector3(0.55f, 0f,  0.42f),
            new Vector3(1.05f, 0f, -0.20f),
            new Vector3(0.40f, 0f, -0.68f)
        };

        for (int i = 0; i < starts.Length; i++)
        {
            float gy = SampleLocalGroundY(parent, starts[i]);
            Material cMat = (i % 2 == 0) ? _chickenWhiteMat : _chickenBrownMat;
            GameObject chicken = SpawnPrimitive(parent, $"Chicken_{i + 1}", PrimitiveType.Cube,
                new Vector3(starts[i].x, gy + 0.12f, starts[i].z), Quaternion.Euler(0f, i * 110f, 0f),
                new Vector3(0.22f, 0.20f, 0.30f), cMat);

            _chickens.Add(new WanderingChicken
            {
                root = chicken.transform,
                homeLocal = starts[i],
                targetLocal = starts[i],
                waitTimer = Random.Range(0.5f, 2.0f),
                bobPhase = i * 2.1f
            });
        }
    }

    private void BuildAppleOrchardProps(Transform parent)
    {
        _orchardTreeRoots.Clear();
        _orchardCanopyRenderers.Clear();
        _orchardBlossomClusters.Clear();
        _orchardAppleClusters.Clear();

        Vector3[] treeOffsets =
        {
            new Vector3(-1.12f, 0f,  0.62f),
            new Vector3( 1.12f, 0f,  0.62f),
            new Vector3(-1.12f, 0f, -0.62f),
            new Vector3( 1.12f, 0f, -0.62f)
        };

        for (int i = 0; i < treeOffsets.Length; i++)
        {
            float gy = SampleLocalGroundY(parent, treeOffsets[i]);
            GameObject treeRoot = new GameObject($"AppleTree_{i + 1}");
            treeRoot.transform.SetParent(parent, false);
            treeRoot.transform.localPosition = new Vector3(treeOffsets[i].x, gy, treeOffsets[i].z);
            treeRoot.transform.localRotation = Quaternion.Euler(0f, i * 90f + 15f, 0f);
            _orchardTreeRoots.Add(treeRoot.transform);

            if (orchardTreePrefab != null)
            {
                GameObject inst = Instantiate(orchardTreePrefab, treeRoot.transform);
                inst.name = "OrchardTreeMesh";
                inst.transform.localPosition = Vector3.zero;
                StripColliders(inst);
            }
            else
            {
                SpawnPrimitive(treeRoot.transform, "Trunk", PrimitiveType.Cylinder,
                    new Vector3(0f, 0.45f, 0f), Quaternion.identity, new Vector3(0.20f, 0.45f, 0.20f), _trunkWoodMat);
                GameObject canopy = SpawnPrimitive(treeRoot.transform, "Canopy", PrimitiveType.Sphere,
                    new Vector3(0f, 1.12f, 0f), Quaternion.identity, new Vector3(1.18f, 0.92f, 1.18f), _summerCanopyMat);
                Renderer cr = canopy.GetComponent<Renderer>();
                if (cr != null) _orchardCanopyRenderers.Add(cr);
            }

            // Toggleable spring blossoms & autumn fruit dots around canopy perimeter.
            Vector3[] fruitSpots =
            {
                new Vector3( 0.42f, 1.05f,  0.22f),
                new Vector3(-0.38f, 1.15f,  0.28f),
                new Vector3( 0.18f, 1.24f, -0.40f),
                new Vector3(-0.28f, 0.96f, -0.34f)
            };

            for (int f = 0; f < fruitSpots.Length; f++)
            {
                GameObject blossom = SpawnPrimitive(treeRoot.transform, $"Blossom_{f}", PrimitiveType.Sphere,
                    fruitSpots[f] + Vector3.up * 0.06f, Quaternion.identity, Vector3.one * 0.15f, _blossomMat);
                blossom.SetActive(false);
                _orchardBlossomClusters.Add(blossom);

                GameObject apple = SpawnPrimitive(treeRoot.transform, $"Apple_{f}", PrimitiveType.Sphere,
                    fruitSpots[f], Quaternion.identity, Vector3.one * 0.14f, _appleMat);
                apple.SetActive(false);
                _orchardAppleClusters.Add(apple);
            }
        }
    }

    private static float SampleLocalGroundY(Transform parent, Vector3 localXZ)
    {
        Vector3 worldPos = parent.TransformPoint(new Vector3(localXZ.x, 0f, localXZ.z));
        float terrainY = TerrainUtility.SampleHeight(worldPos);
        Vector3 localGround = parent.InverseTransformPoint(new Vector3(worldPos.x, terrainY, worldPos.z));
        return localGround.y;
    }

    private static GameObject SpawnPrimitive(Transform parent, string name, PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;

        Collider c = go.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return go;
    }

    private static void StripColliders(GameObject go)
    {
        Collider[] cols = go.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
    }

    private static Material CreateMatteMat(Shader shader, Color color, float smoothness)
    {
        Material m = new Material(shader);
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", Mathf.Clamp(smoothness, 0.10f, 0.20f));
        m.SetFloat("_Metallic", 0f);
        m.enableInstancing = true;
        return m;
    }

    private static void EnsureMaterials()
    {
        if (_fenceWoodMat != null) return;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        _fenceWoodMat    = CreateMatteMat(lit, new Color(0.46f, 0.32f, 0.19f), 0.12f);
        _soilPlaneMat    = CreateMatteMat(lit, new Color(0.30f, 0.22f, 0.14f), 0.12f);
        _soilRidgeMat    = CreateMatteMat(lit, new Color(0.26f, 0.18f, 0.11f), 0.14f);
        _veggieLeafMat   = CreateMatteMat(lit, new Color(0.25f, 0.50f, 0.20f), 0.16f);
        _coopRoofMat     = CreateMatteMat(lit, new Color(0.66f, 0.54f, 0.28f), 0.12f);
        _chickenWhiteMat = CreateMatteMat(lit, new Color(0.90f, 0.88f, 0.82f), 0.15f);
        _chickenBrownMat = CreateMatteMat(lit, new Color(0.58f, 0.36f, 0.20f), 0.15f);
        _trunkWoodMat    = CreateMatteMat(lit, new Color(0.38f, 0.25f, 0.15f), 0.12f);
        _springCanopyMat = CreateMatteMat(lit, new Color(0.34f, 0.58f, 0.24f), 0.15f);
        _summerCanopyMat = CreateMatteMat(lit, new Color(0.22f, 0.44f, 0.18f), 0.15f);
        _autumnCanopyMat = CreateMatteMat(lit, new Color(0.68f, 0.42f, 0.16f), 0.15f);
        _winterCanopyMat = CreateMatteMat(lit, new Color(0.46f, 0.48f, 0.50f), 0.12f);
        _blossomMat      = CreateMatteMat(lit, new Color(0.94f, 0.82f, 0.86f), 0.18f);
        _appleMat        = CreateMatteMat(lit, new Color(0.76f, 0.16f, 0.14f), 0.20f);
    }
}
