using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public enum CommandPulseKind
{
    Move = 0,
    Attack = 1,
    Work = 2,
    AttackMove = 3
}

/// <summary>
/// Diegetic RTS feedback:
/// 1. Pooled expanding & fading terrain-grounded command ring pulses (Gold = Move, Crimson = Attack, Sky Blue = Build/Work).
/// 2. Context-aware hover badge beside the mouse cursor when units are selected (Chop, Mine, Attack, Build, Assign, Garrison).
/// </summary>
public class CommandPulseFX : MonoBehaviour
{
    public static CommandPulseFX Instance { get; private set; }

    private sealed class PulseInstance
    {
        public GameObject Go;
        public Renderer Rend;
        public MaterialPropertyBlock Mpb;
        public float Elapsed;
        public float Duration;
        public float MaxScale;
        public Color BaseColor;
        public bool Active;
    }

    private const int PoolSize = 12;
    private readonly List<PulseInstance> _pool = new List<PulseInstance>(PoolSize);
    private Mesh _ringMesh;
    private Material _ringMat;
    private GUIStyle _cursorBadgeStyle;
    private Texture2D _badgeBg;
    private RTSUnitSelector _cachedSelector;
    private string _contextLabel = string.Empty;
    private Color _contextColor = Color.white;
    private float _nextHoverCheckTime;

    public static CommandPulseFX EnsureInstance()
    {
        if (Instance != null) return Instance;
        CommandPulseFX existing = FindAnyObjectByType<CommandPulseFX>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<CommandPulseFX>();
        return new GameObject("CommandPulseFX").AddComponent<CommandPulseFX>();
    }

    public static void Spawn(Vector3 worldPos, CommandPulseKind kind)
    {
        if (!Application.isPlaying) return;
        CommandPulseFX fx = Instance != null ? Instance : EnsureInstance();
        if (fx != null) fx.SpawnInternal(worldPos, kind);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        BuildPool();
    }

    private void OnDestroy()
    {
        if (_ringMesh != null) Destroy(_ringMesh);
        if (_ringMat != null) Destroy(_ringMat);
        if (_badgeBg != null) Destroy(_badgeBg);
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        for (int i = 0; i < _pool.Count; i++)
        {
            PulseInstance p = _pool[i];
            if (!p.Active) continue;

            p.Elapsed += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(p.Elapsed / p.Duration);
            if (u >= 1f)
            {
                p.Active = false;
                p.Go.SetActive(false);
                continue;
            }

            float easeOut = 1f - (1f - u) * (1f - u);
            float s = Mathf.Lerp(0.32f, p.MaxScale, easeOut);
            p.Go.transform.localScale = new Vector3(s, 1f, s);

            Color c = p.BaseColor;
            c.a = (1f - u) * 0.90f;
            p.Mpb.SetColor("_BaseColor", c);
            p.Mpb.SetColor("_Color", c);
            p.Rend.SetPropertyBlock(p.Mpb);
        }

        if (Time.unscaledTime >= _nextHoverCheckTime)
        {
            _nextHoverCheckTime = Time.unscaledTime + 0.08f;
            UpdateContextCursorLabel();
        }
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(_contextLabel) || Mouse.current == null) return;

        EnsureBadgeStyle();
        Vector2 mp = Mouse.current.position.ReadValue();
        float gx = mp.x + 18f;
        float gy = (Screen.height - mp.y) + 14f;

        Vector2 sz = _cursorBadgeStyle.CalcSize(new GUIContent(_contextLabel));
        Rect r = new Rect(gx, gy, sz.x + 12f, 20f);
        GUI.Box(r, GUIContent.none, _cursorBadgeStyle);

        Color prev = GUI.contentColor;
        GUI.contentColor = _contextColor;
        GUI.Label(r, _contextLabel, _cursorBadgeStyle);
        GUI.contentColor = prev;
    }

    private void SpawnInternal(Vector3 worldPos, CommandPulseKind kind)
    {
        PulseInstance p = null;
        for (int i = 0; i < _pool.Count; i++)
        {
            if (!_pool[i].Active) { p = _pool[i]; break; }
        }
        if (p == null && _pool.Count > 0) p = _pool[0];
        if (p == null) return;

        worldPos.y = TerrainUtility.SampleHeight(worldPos) + 0.08f;
        p.Go.transform.position = worldPos;
        p.Go.transform.localScale = new Vector3(0.32f, 1f, 0.32f);
        p.Elapsed = 0f;
        p.Duration = (kind == CommandPulseKind.Attack || kind == CommandPulseKind.AttackMove) ? 0.58f : 0.48f;
        p.MaxScale = kind == CommandPulseKind.Attack ? 2.1f : (kind == CommandPulseKind.AttackMove ? 1.95f : 1.65f);
        p.BaseColor = kind == CommandPulseKind.Attack
            ? new Color(0.98f, 0.24f, 0.20f, 1f)
            : (kind == CommandPulseKind.AttackMove
                ? new Color(1.00f, 0.36f, 0.16f, 1f)
                : (kind == CommandPulseKind.Work ? new Color(0.42f, 0.96f, 0.56f, 1f) : new Color(0.28f, 0.92f, 0.42f, 1f)));
        p.Active = true;
        p.Go.SetActive(true);
    }

    private void UpdateContextCursorLabel()
    {
        _contextLabel = string.Empty;
        if (Mouse.current == null || Camera.main == null) return;

        Vector2 mp = Mouse.current.position.ReadValue();
        if (InventoryHUD.IsPointerOverHUD(mp) || BuildBarHUD.IsPointerOverHUD(mp)) return;

        if (_cachedSelector == null) _cachedSelector = FindAnyObjectByType<RTSUnitSelector>();
        if (_cachedSelector == null || (_cachedSelector.SelectedUnits.Count == 0 && _cachedSelector.SelectedSiegeUnits.Count == 0)) return;

        if (RTSUnitSelector.IsAttackMoveMode)
        {
            _contextLabel = "[A] Attack-Move (LMB / RMB Cancel)";
            _contextColor = new Color(1.00f, 0.56f, 0.22f);
            return;
        }

        Ray ray = Camera.main.ScreenPointToRay(mp);
        if (!Physics.Raycast(ray, out RaycastHit hit, 250f)) return;

        GameObject go = hit.collider != null ? hit.collider.gameObject : null;
        if (go == null) return;

        EnemyUnit enemy = go.GetComponentInParent<EnemyUnit>();
        if (enemy != null && enemy.IsAlive)
        {
            _contextLabel = "[Sword] Attack";
            _contextColor = new Color(1f, 0.42f, 0.36f);
            return;
        }

        ConstructionSite site = go.GetComponentInParent<ConstructionSite>();
        if (site != null && !site.IsComplete)
        {
            _contextLabel = "[Hammer] Build";
            _contextColor = new Color(0.54f, 0.86f, 1f);
            return;
        }

        DroppedLootPile lootPile = go.GetComponentInParent<DroppedLootPile>();
        if (lootPile != null)
        {
            _contextLabel = "[Haul] Recover Loot";
            _contextColor = new Color(0.45f, 0.96f, 0.55f);
            return;
        }

        HarvestableNode node = go.GetComponentInParent<HarvestableNode>();
        if (node != null && !node.IsDepleted && node.CanHarvest)
        {
            if (node.resourceType == ResourceType.Wood)
            {
                _contextLabel = "[Axe] Chop";
                _contextColor = new Color(0.92f, 0.78f, 0.48f);
            }
            else if (node.resourceType == ResourceType.Food)
            {
                _contextLabel = "[Gather] Harvest";
                _contextColor = new Color(0.62f, 0.94f, 0.56f);
            }
            else
            {
                _contextLabel = "[Pickaxe] Mine";
                _contextColor = new Color(0.76f, 0.86f, 0.98f);
            }
            return;
        }

        DefensiveStructure def = go.GetComponentInParent<DefensiveStructure>();
        if (def != null && def.SupportsGarrison)
        {
            _contextLabel = "[Bow] Garrison";
            _contextColor = new Color(0.62f, 0.88f, 1f);
            return;
        }

        if (go.GetComponentInParent<BlacksmithProduction>() != null ||
            go.GetComponentInParent<ShieldmakerProduction>() != null ||
            go.GetComponentInParent<RefineryProduction>() != null ||
            go.GetComponentInParent<FishermanHutBuilding>() != null ||
            go.GetComponentInParent<ForesterLodgeBuilding>() != null ||
            WoodcutterCampBuilding.ResolveOrAttach(go) != null ||
            go.GetComponentInParent<ResearchHallBuilding>() != null)
        {
            _contextLabel = "[Work] Assign";
            _contextColor = new Color(0.58f, 0.86f, 1f);
        }
    }

    private void BuildPool()
    {
        _ringMesh = BuildRingMesh(0.78f, 1.0f, 32);
        Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        _ringMat = new Material(s);
        if (s != null && s.name.Contains("Universal Render Pipeline"))
        {
            _ringMat.SetFloat("_Surface", 1f);
            _ringMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _ringMat.SetOverrideTag("RenderType", "Transparent");
            _ringMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _ringMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _ringMat.SetFloat("_ZWrite", 0f);
        }
        _ringMat.renderQueue = 3100;

        for (int i = 0; i < PoolSize; i++)
        {
            GameObject go = new GameObject($"CommandPulse_{i}");
            go.transform.SetParent(transform, false);
            go.SetActive(false);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _ringMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _ringMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _pool.Add(new PulseInstance
            {
                Go = go,
                Rend = mr,
                Mpb = new MaterialPropertyBlock(),
                Active = false
            });
        }
    }

    private static Mesh BuildRingMesh(float innerR, float outerR, int segs)
    {
        Mesh m = new Mesh { name = "CommandPulseRing" };
        Vector3[] verts = new Vector3[segs * 2];
        int[] tris = new int[segs * 6];
        for (int i = 0; i < segs; i++)
        {
            float a = (Mathf.PI * 2f * i) / segs;
            float c = Mathf.Cos(a);
            float s = Mathf.Sin(a);
            verts[i * 2] = new Vector3(c * innerR, 0f, s * innerR);
            verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);

            int next = (i + 1) % segs;
            int i0 = i * 2;
            int o0 = i * 2 + 1;
            int i1 = next * 2;
            int o1 = next * 2 + 1;
            int t = i * 6;
            tris[t] = i0; tris[t + 1] = i1; tris[t + 2] = o0;
            tris[t + 3] = i1; tris[t + 4] = o1; tris[t + 5] = o0;
        }
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private void EnsureBadgeStyle()
    {
        if (_cursorBadgeStyle != null) return;
        _badgeBg = new Texture2D(1, 1);
        _badgeBg.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.10f, 0.82f));
        _badgeBg.Apply();

        _cursorBadgeStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        _cursorBadgeStyle.normal.background = _badgeBg;
        _cursorBadgeStyle.normal.textColor = Color.white;
    }
}
