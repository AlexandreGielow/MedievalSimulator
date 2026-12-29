using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Lightweight 128x128 RTS Fog of War system covering the 360x360m valley:
/// - Unexplored (0): near-black shroud (#050507 matching AoE diorama border)
/// - Explored   (1): dimmed charcoal shroud (static terrain & buildings stay visible)
/// - Visible    (2): crystal-clear active sight
/// Updated at 0.15s intervals with smooth alpha transitions, driven by friendly
/// RTSVillagers, Watchtowers/Walls, Keep, Buildings, and Siege Engines.
/// Hides hostile EnemyUnits, hostile RTSVillagers (1v1 LAN), and hostile PlayerSiegeUnits
/// outside active vision, overlays TacticalMinimapHUD, and persists explored bitmask in SaveData.
/// </summary>
public class FogOfWarManager : MonoBehaviour
{
    public static FogOfWarManager Instance { get; private set; }
    public const string PrefFogOfWarKey = "MedievalSim_FogOfWar";

    public const int GridRes = 128;
    private const float MapSize = 360f;
    private const float HalfMap = 180f;
    private const float UpdateInterval = 0.15f;

    [Header("Settings")]
    public bool fogOfWarEnabled = true;

    private byte[] _state;         // 0 = Unexplored, 1 = Explored, 2 = Visible
    private float[] _displayAlpha; // Smoothed alpha 0..1 per cell for soft transitions
    private Color32[] _pixels;
    private Texture2D _fogTex;
    private GameObject _overlayGo;
    private Material _overlayMat;
    private float _nextUpdateTime;
    private bool _dirtyVisuals = true;

    public static Texture2D FogTexture => Instance != null && Instance.fogOfWarEnabled ? Instance._fogTex : null;

    public static FogOfWarManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        FogOfWarManager existing = FindAnyObjectByType<FogOfWarManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<FogOfWarManager>();
        return new GameObject("FogOfWarManager").AddComponent<FogOfWarManager>();
    }

    public static bool IsWorldPositionVisible(Vector3 worldPos)
    {
        if (Instance == null || !Instance.fogOfWarEnabled || Instance._state == null) return true;
        int gx = Mathf.Clamp(Mathf.FloorToInt(((worldPos.x + HalfMap) / MapSize) * GridRes), 0, GridRes - 1);
        int gz = Mathf.Clamp(Mathf.FloorToInt(((worldPos.z + HalfMap) / MapSize) * GridRes), 0, GridRes - 1);
        return Instance._state[gz * GridRes + gx] == 2;
    }

    public static bool IsWorldPositionExplored(Vector3 worldPos)
    {
        if (Instance == null || !Instance.fogOfWarEnabled || Instance._state == null) return true;
        int gx = Mathf.Clamp(Mathf.FloorToInt(((worldPos.x + HalfMap) / MapSize) * GridRes), 0, GridRes - 1);
        int gz = Mathf.Clamp(Mathf.FloorToInt(((worldPos.z + HalfMap) / MapSize) * GridRes), 0, GridRes - 1);
        return Instance._state[gz * GridRes + gx] >= 1;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        fogOfWarEnabled = PlayerPrefs.GetInt(PrefFogOfWarKey, 1) == 1;
        InitFogOverlay();
    }

    private void OnDestroy()
    {
        if (_overlayGo != null) Destroy(_overlayGo);
        if (_fogTex != null) Destroy(_fogTex);
        if (_overlayMat != null) Destroy(_overlayMat);
        if (Instance == this) Instance = null;
    }

    public void SetFogOfWarEnabled(bool enabled)
    {
        fogOfWarEnabled = enabled;
        PlayerPrefs.SetInt(PrefFogOfWarKey, enabled ? 1 : 0);
        if (_overlayGo != null) _overlayGo.SetActive(enabled);

        if (!enabled)
        {
            RevealAllHostileRenderers();
        }
        else
        {
            _nextUpdateTime = 0f;
            _dirtyVisuals = true;
        }
    }

    /// <summary>
    /// Packs the 128x128 explored bitmask into a compact 2 KB Base64 string for SaveData / LAN snapshots.
    /// </summary>
    public string CaptureExploredBase64()
    {
        if (_state == null || _state.Length == 0) return string.Empty;
        int byteLen = (_state.Length + 7) / 8;
        byte[] packed = new byte[byteLen];
        for (int i = 0; i < _state.Length; i++)
        {
            if (_state[i] >= 1)
            {
                packed[i >> 3] |= (byte)(1 << (i & 7));
            }
        }
        return Convert.ToBase64String(packed);
    }

    public void RestoreExploredBase64(string base64)
    {
        if (_state == null) return;
        Array.Clear(_state, 0, _state.Length);

        if (!string.IsNullOrEmpty(base64))
        {
            try
            {
                byte[] packed = Convert.FromBase64String(base64);
                int maxBits = Mathf.Min(_state.Length, packed.Length * 8);
                for (int i = 0; i < maxBits; i++)
                {
                    if ((packed[i >> 3] & (1 << (i & 7))) != 0)
                    {
                        _state[i] = 1;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FogOfWarManager] Could not decode fogExploredBase64: {ex.Message}");
            }
        }

        RecomputeVisibility();
        SnapDisplayAlphasImmediate();
        UpdateHostileUnitVisibility();
    }

    private void Update()
    {
        if (_state == null || _displayAlpha == null || _pixels == null || _fogTex == null)
        {
            InitFogOverlay();
        }

        if (_overlayGo != null && _overlayGo.activeSelf != fogOfWarEnabled)
        {
            _overlayGo.SetActive(fogOfWarEnabled);
        }

        if (!fogOfWarEnabled) return;

        if (Time.unscaledTime >= _nextUpdateTime)
        {
            _nextUpdateTime = Time.unscaledTime + UpdateInterval;
            RecomputeVisibility();
            UpdateHostileUnitVisibility();
            _dirtyVisuals = true;
        }

        if (_dirtyVisuals)
        {
            StepSmoothFogTexture(Time.unscaledDeltaTime * 7.5f);
        }
    }

    private void InitFogOverlay()
    {
        int total = GridRes * GridRes;
        _state = new byte[total];
        _displayAlpha = new float[total];
        _pixels = new Color32[total];

        for (int i = 0; i < total; i++)
        {
            _displayAlpha[i] = 0.96f;
            _pixels[i] = new Color32(5, 5, 7, 245);
        }

        _fogTex = new Texture2D(GridRes, GridRes, TextureFormat.RGBA32, mipChain: false)
        {
            name = "FogOfWarTex128",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        _fogTex.SetPixels32(_pixels);
        _fogTex.Apply(false);

        Shader s = Shader.Find("MedievalSimulator/FogOfWarOverlay")
                ?? Shader.Find("Sprites/Default");
        _overlayMat = new Material(s);
        if (s != null && s.name == "MedievalSimulator/FogOfWarOverlay")
        {
            _overlayMat.SetTexture("_FogTex", _fogTex);
            _overlayMat.SetColor("_FogColor", new Color(0.0196f, 0.0196f, 0.0275f, 1f)); // #050507
        }
        else
        {
            _overlayMat.mainTexture = _fogTex;
            _overlayMat.color = Color.white;
        }
        _overlayMat.renderQueue = 3150;

        Mesh mesh = BuildTerrainOverlayMesh(64);
        _overlayGo = new GameObject("FogOfWarOverlay");
        _overlayGo.transform.SetParent(transform, false);
        MeshFilter mf = _overlayGo.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = _overlayGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = _overlayMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        _overlayGo.SetActive(fogOfWarEnabled);
    }

    private static Mesh BuildTerrainOverlayMesh(int segs)
    {
        int cols = segs + 1;
        Vector3[] verts = new Vector3[cols * cols];
        Vector2[] uvs = new Vector2[cols * cols];
        int[] tris = new int[segs * segs * 6];

        for (int z = 0; z < cols; z++)
        {
            float tz = (float)z / segs;
            float wz = Mathf.Lerp(-HalfMap, HalfMap, tz);
            for (int x = 0; x < cols; x++)
            {
                float tx = (float)x / segs;
                float wx = Mathf.Lerp(-HalfMap, HalfMap, tx);
                float wy = Mathf.Max(TerrainUtility.SampleHeight(new Vector3(wx, 0f, wz)), TerrainUtility.WaterSurfaceY) + 0.55f;
                int idx = z * cols + x;
                verts[idx] = new Vector3(wx, wy, wz);
                uvs[idx] = new Vector2(tx, tz);
            }
        }

        int ti = 0;
        for (int z = 0; z < segs; z++)
        {
            for (int x = 0; x < segs; x++)
            {
                int a = z * cols + x;
                int b = a + 1;
                int c = a + cols;
                int d = c + 1;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
            }
        }

        Mesh m = new Mesh { name = "FogOfWarVeilMesh" };
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private void RecomputeVisibility()
    {
        for (int i = 0; i < _state.Length; i++)
        {
            if (_state[i] == 2) _state[i] = 1;
        }

        int localFaction = GameCommandDispatcher.LocalPlayerFactionId;

        // 1. Friendly Villagers (civilian 14m, militia 18m, mounted 20m)
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v != null && v.IsAlive && FactionUtility.IsFriendly(v.factionId, localFaction))
            {
                float r = v.IsMounted ? 20f : (v.IsMustered || v.CommittedBranch != MilitaryBranch.None ? 18f : 14f);
                RevealCircle(v.transform.position, r);
            }
        }

        // 2. Friendly Keep (~26m)
        KeepBuilding[] keeps = FindObjectsByType<KeepBuilding>(FindObjectsSortMode.None);
        for (int i = 0; i < keeps.Length; i++)
        {
            if (keeps[i] != null && FactionUtility.IsFriendly(keeps[i].factionId, localFaction))
            {
                RevealCircle(keeps[i].transform.position, 26f);
            }
        }

        // 3. Friendly Defenses (Watchtower ~28m+, Walls/Gates ~10m)
        DefensiveStructure[] defs = FindObjectsByType<DefensiveStructure>(FindObjectsSortMode.None);
        for (int i = 0; i < defs.Length; i++)
        {
            if (defs[i] != null && FactionUtility.IsFriendly(defs[i].factionId, localFaction))
            {
                float r = defs[i].SupportsGarrison ? 30f : 10f;
                RevealCircle(defs[i].transform.position, r);
            }
        }

        // 4. Friendly Houses, Workshops, StorageNodes (~15-16m)
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>(FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || lm.GetComponent<DefensiveStructure>() != null || lm.GetComponent<KeepBuilding>() != null) continue;
            if (FactionUtility.IsFriendly(FactionUtility.GetFactionId(lm.gameObject), localFaction))
            {
                RevealCircle(lm.transform.position, 16f);
            }
        }

        // 5. Friendly Siege Engines (~16m)
        PlayerSiegeUnit[] siege = FindObjectsByType<PlayerSiegeUnit>(FindObjectsSortMode.None);
        for (int i = 0; i < siege.Length; i++)
        {
            if (siege[i] != null && siege[i].IsAlive && FactionUtility.IsFriendly(siege[i].factionId, localFaction))
            {
                RevealCircle(siege[i].transform.position, 16f);
            }
        }
    }

    private void StepSmoothFogTexture(float step)
    {
        bool anyMoving = false;
        for (int i = 0; i < _state.Length; i++)
        {
            float target = _state[i] == 2 ? 0f : (_state[i] == 1 ? 0.48f : 0.96f);
            float cur = _displayAlpha[i];
            if (Mathf.Abs(cur - target) > 0.004f)
            {
                cur = Mathf.MoveTowards(cur, target, step);
                _displayAlpha[i] = cur;
                anyMoving = true;
            }
            else
            {
                cur = target;
                _displayAlpha[i] = cur;
            }
            byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(cur * 255f), 0, 255);
            _pixels[i] = new Color32(5, 5, 7, a);
        }

        _fogTex.SetPixels32(_pixels);
        _fogTex.Apply(false);
        _dirtyVisuals = anyMoving;
    }

    private void SnapDisplayAlphasImmediate()
    {
        for (int i = 0; i < _state.Length; i++)
        {
            float target = _state[i] == 2 ? 0f : (_state[i] == 1 ? 0.48f : 0.96f);
            _displayAlpha[i] = target;
            byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(target * 255f), 0, 255);
            _pixels[i] = new Color32(5, 5, 7, a);
        }
        _fogTex.SetPixels32(_pixels);
        _fogTex.Apply(false);
        _dirtyVisuals = false;
    }

    private void RevealCircle(Vector3 worldPos, float radiusMeters)
    {
        float cellSize = MapSize / GridRes;
        int cx = Mathf.FloorToInt(((worldPos.x + HalfMap) / MapSize) * GridRes);
        int cz = Mathf.FloorToInt(((worldPos.z + HalfMap) / MapSize) * GridRes);
        int radCells = Mathf.CeilToInt(radiusMeters / cellSize);
        int radSq = radCells * radCells;

        int minX = Mathf.Max(0, cx - radCells);
        int maxX = Mathf.Min(GridRes - 1, cx + radCells);
        int minZ = Mathf.Max(0, cz - radCells);
        int maxZ = Mathf.Min(GridRes - 1, cz + radCells);

        // Soft circular vision reveal with smooth 2-cell feathered rim (eliminates blocky stair-steps).
        float rad = radiusMeters / cellSize;
        float innerRad = Mathf.Max(0.5f, rad - 1.8f);
        for (int z = minZ; z <= maxZ; z++)
        {
            int dz = z - cz;
            int row = z * GridRes;
            for (int x = minX; x <= maxX; x++)
            {
                int dx = x - cx;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist <= rad)
                {
                    _state[row + x] = 2;
                    if (dist > innerRad)
                    {
                        float feather = Mathf.InverseLerp(innerRad, rad, dist);
                        // Gentle rim feathering during smooth update
                        if (_displayAlpha[row + x] > feather * 0.48f)
                        {
                            _displayAlpha[row + x] = Mathf.Min(_displayAlpha[row + x], feather * 0.48f);
                        }
                    }
                }
            }
        }
    }

    private void UpdateHostileUnitVisibility()
    {
        int localFaction = GameCommandDispatcher.LocalPlayerFactionId;

        EnemyUnit[] enemies = FindObjectsByType<EnemyUnit>(FindObjectsSortMode.None);
        for (int i = 0; i < enemies.Length; i++)
        {
            EnemyUnit e = enemies[i];
            if (e == null || !e.IsAlive) continue;
            SetRenderersVisible(e.gameObject, IsWorldPositionVisible(e.transform.position));
        }

        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive) continue;
            if (FactionUtility.IsHostile(v.factionId, localFaction))
            {
                SetRenderersVisible(v.gameObject, IsWorldPositionVisible(v.transform.position));
            }
        }

        PlayerSiegeUnit[] siege = FindObjectsByType<PlayerSiegeUnit>(FindObjectsSortMode.None);
        for (int i = 0; i < siege.Length; i++)
        {
            PlayerSiegeUnit su = siege[i];
            if (su == null || !su.IsAlive) continue;
            if (FactionUtility.IsHostile(su.factionId, localFaction))
            {
                SetRenderersVisible(su.gameObject, IsWorldPositionVisible(su.transform.position));
            }
        }
    }

    private void RevealAllHostileRenderers()
    {
        EnemyUnit[] enemies = FindObjectsByType<EnemyUnit>(FindObjectsSortMode.None);
        for (int i = 0; i < enemies.Length; i++)
            if (enemies[i] != null) SetRenderersVisible(enemies[i].gameObject, true);

        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
            if (villagers[i] != null) SetRenderersVisible(villagers[i].gameObject, true);

        PlayerSiegeUnit[] siege = FindObjectsByType<PlayerSiegeUnit>(FindObjectsSortMode.None);
        for (int i = 0; i < siege.Length; i++)
            if (siege[i] != null) SetRenderersVisible(siege[i].gameObject, true);
    }

    private static void SetRenderersVisible(GameObject go, bool visible)
    {
        bool hasCharacterVisual = go.transform.Find("CharacterVisual") != null;
        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] == null) continue;
            // Never re-enable the hidden root placeholder Capsule MeshRenderer on medieval characters!
            if (hasCharacterVisual && rends[i].gameObject == go)
            {
                rends[i].enabled = false;
                continue;
            }
            if (rends[i].enabled != visible)
            {
                rends[i].enabled = visible;
            }
        }
    }
}
