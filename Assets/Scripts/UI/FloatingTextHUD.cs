using UnityEngine;

/// <summary>
/// Pooled, zero-GC world-to-screen floating combat & resource popup HUD.
/// Displays brief rising numbers for damage (-14), shield mitigation (BLOCKED!),
/// AoE counter bonuses (+60% vs CAV, AP!), and resource deliveries (+5 Wood, +3 Bread).
/// Controlled by the 'Show Floating Numbers' toggle in SettingsMenuHUD (PlayerPrefs).
/// </summary>
public class FloatingTextHUD : MonoBehaviour
{
    public static FloatingTextHUD Instance { get; private set; }

    public const string PrefShowFloatingNumbers = "MS_UI_FloatingNumbers";
    private const int PoolSize = 72;

    private struct Entry
    {
        public bool active;
        public Vector3 worldPos;
        public string text;
        public Color color;
        public float age;
        public float lifetime;
        public float riseSpeed;
        public bool bold;
    }

    private readonly Entry[] _pool = new Entry[PoolSize];
    private int _nextCursor;
    private Camera _cachedCamera;
    private GUIStyle _normalStyle;
    private GUIStyle _boldStyle;
    private readonly GUIContent _content = new GUIContent();
    private bool _stylesBuilt;

    private static bool _enabledLoaded;
    private static bool _showFloatingNumbers = true;

    public static bool ShowFloatingNumbers
    {
        get
        {
            if (!_enabledLoaded)
            {
                _showFloatingNumbers = PlayerPrefs.GetInt(PrefShowFloatingNumbers, 1) != 0;
                _enabledLoaded = true;
            }
            return _showFloatingNumbers;
        }
        set
        {
            _showFloatingNumbers = value;
            _enabledLoaded = true;
            PlayerPrefs.SetInt(PrefShowFloatingNumbers, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static FloatingTextHUD EnsureInstance()
    {
        if (Instance != null) return Instance;
        FloatingTextHUD existing = FindAnyObjectByType<FloatingTextHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            return gm.AddComponent<FloatingTextHUD>();
        }

        return new GameObject("FloatingTextHUD").AddComponent<FloatingTextHUD>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        _ = ShowFloatingNumbers;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;

        for (int i = 0; i < PoolSize; i++)
        {
            if (!_pool[i].active) continue;
            _pool[i].age += dt;
            _pool[i].worldPos.y += _pool[i].riseSpeed * dt;
            if (_pool[i].age >= _pool[i].lifetime)
            {
                _pool[i].active = false;
            }
        }
    }

    public static void SpawnText(Vector3 worldPos, string text, Color color, bool bold = false, float lifetime = 1.15f, float riseSpeed = 1.25f)
    {
        if (!ShowFloatingNumbers || string.IsNullOrEmpty(text)) return;
        if (TitleScreenHUD.IsTitleActive) return;

        FloatingTextHUD hud = EnsureInstance();
        if (hud == null) return;

        // Slight horizontal jitter so simultaneous hits / deliveries don't stack identically.
        float jitterX = ((hud._nextCursor % 5) - 2) * 0.16f;
        worldPos.x += jitterX;

        int slot = hud.AllocateSlot();
        hud._pool[slot] = new Entry
        {
            active = true,
            worldPos = worldPos,
            text = text,
            color = color,
            age = 0f,
            lifetime = Mathf.Max(0.35f, lifetime),
            riseSpeed = riseSpeed,
            bold = bold
        };
    }

    public static void SpawnDamage(Vector3 worldPos, int damage, bool hitPlayerUnit)
    {
        if (damage <= 0) return;
        Color col = hitPlayerUnit
            ? new Color(1f, 0.36f, 0.32f, 1f)   // Coral red when villager/building takes damage
            : new Color(1f, 0.90f, 0.42f, 1f);  // Crisp gold when raider takes damage
        SpawnText(worldPos + Vector3.up * 1.75f, $"-{damage}", col, bold: true, lifetime: 0.95f, riseSpeed: 1.45f);
    }

    public static void SpawnCombatBadge(Vector3 worldPos, string badge, Color color)
    {
        if (string.IsNullOrEmpty(badge)) return;
        SpawnText(worldPos + Vector3.up * 2.25f, badge, color, bold: true, lifetime: 1.10f, riseSpeed: 1.65f);
    }

    public static void SpawnResource(Vector3 worldPos, ResourceType type, int amount)
    {
        if (amount <= 0) return;
        Color col = GetResourceColor(type);
        SpawnText(worldPos + Vector3.up * 1.85f, $"+{amount} {GetShortResourceName(type)}", col, bold: false, lifetime: 1.35f, riseSpeed: 1.10f);
    }

    private int AllocateSlot()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            int idx = (_nextCursor + i) % PoolSize;
            if (!_pool[idx].active)
            {
                _nextCursor = (idx + 1) % PoolSize;
                return idx;
            }
        }

        int fallback = _nextCursor;
        _nextCursor = (_nextCursor + 1) % PoolSize;
        return fallback;
    }

    private void OnGUI()
    {
        if (!ShowFloatingNumbers || TitleScreenHUD.IsTitleActive || SettingsMenuHUD.IsMenuOpen) return;

        if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled)
        {
            _cachedCamera = Camera.main;
            if (_cachedCamera == null) return;
        }

        EnsureStyles();

        float screenH = Screen.height;
        float screenW = Screen.width;
        Color prevColor = GUI.color;

        for (int i = 0; i < PoolSize; i++)
        {
            if (!_pool[i].active) continue;

            Vector3 screenPos = _cachedCamera.WorldToScreenPoint(_pool[i].worldPos);
            if (screenPos.z <= 0.1f) continue;

            float guiX = screenPos.x;
            float guiY = screenH - screenPos.y;
            if (guiX < -80f || guiX > screenW + 80f || guiY < -40f || guiY > screenH + 40f) continue;

            float t = Mathf.Clamp01(_pool[i].age / _pool[i].lifetime);
            float alpha = t < 0.65f ? 1f : Mathf.Clamp01(1f - (t - 0.65f) / 0.35f);

            GUIStyle style = _pool[i].bold ? _boldStyle : _normalStyle;
            _content.text = _pool[i].text;
            Vector2 size = style.CalcSize(_content);
            Rect rect = new Rect(guiX - size.x * 0.5f, guiY - size.y * 0.5f, size.x + 6f, size.y + 4f);

            // Drop shadow for legibility against terrain & snow.
            GUI.color = new Color(0f, 0f, 0f, alpha * 0.85f);
            Rect shadowRect = new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height);
            GUI.Label(shadowRect, _content, style);

            Color c = _pool[i].color;
            c.a = alpha;
            GUI.color = c;
            GUI.Label(rect, _content, style);
        }

        GUI.color = prevColor;
    }

    private void EnsureStyles()
    {
        if (_stylesBuilt) return;
        _stylesBuilt = true;

        _normalStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Normal,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false
        };
        _normalStyle.normal.textColor = Color.white;

        _boldStyle = new GUIStyle(_normalStyle)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold
        };
    }

    private static Color GetResourceColor(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.Gold:
                return new Color(1f, 0.86f, 0.30f, 1f);
            case ResourceType.Wood:
            case ResourceType.Planks:
                return new Color(0.92f, 0.74f, 0.48f, 1f);
            case ResourceType.Food:
            case ResourceType.Meat:
            case ResourceType.Bread:
            case ResourceType.Vegetables:
            case ResourceType.Eggs:
                return new Color(0.56f, 0.94f, 0.52f, 1f);
            case ResourceType.Stone:
            case ResourceType.CutStone:
            case ResourceType.Iron:
            case ResourceType.IronIngot:
                return new Color(0.80f, 0.86f, 0.94f, 1f);
            default:
                return new Color(0.72f, 0.88f, 1f, 1f);
        }
    }

    private static string GetShortResourceName(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.CutStone: return "Cut Stone";
            case ResourceType.IronIngot: return "Ingot";
            case ResourceType.LeatherArmor: return "Leather Armor";
            case ResourceType.MailArmor: return "Mail Armor";
            default: return type.ToString();
        }
    }
}
