using System.Collections.Generic;
using UnityEngine;

public enum ToastCategory
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Alert = 3
}

/// <summary>
/// Lightweight non-blocking toast notification queue rendered in the bottom-left corner.
/// Supports clickable world/villager camera focus, per-category color accents, deduplication,
/// and smooth fade-out. Auto-bootstrapped via ImmigrationManager.
/// </summary>
public class VillageToastHUD : MonoBehaviour
{
    private class ToastItem
    {
        public string title;
        public string subtitle;
        public ToastCategory category;
        public Vector3? focusWorldPos;
        public RTSVillager focusVillager;
        public float duration;
        public float remaining;
        public string dedupeKey;
    }

    public static VillageToastHUD Instance { get; private set; }

    private const int MaxVisibleToasts = 4;
    private const float ToastWidth = 310f;
    private const float ToastHeight = 54f;
    private const float ToastGap = 6f;
    private const float MarginLeft = 16f;
    private const float MarginBottom = 16f;

    private static readonly List<Rect> ActiveToastRects = new List<Rect>(MaxVisibleToasts);
    private readonly List<ToastItem> _toasts = new List<ToastItem>(8);
    private readonly Dictionary<string, float> _dedupeCooldowns = new Dictionary<string, float>();

    private GUIStyle _cardStyle;
    private GUIStyle _titleStyle;
    private GUIStyle _subStyle;
    private GUIStyle _closeStyle;
    private GUIStyle _jumpHintStyle;
    private Texture2D _cardBgTex;
    private Texture2D _whiteTex;

    public static VillageToastHUD EnsureInstance()
    {
        if (Instance != null) return Instance;

        VillageToastHUD existing = FindFirstObjectByType<VillageToastHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("VillageToastHUD");
        Instance = go.AddComponent<VillageToastHUD>();
        return Instance;
    }

    public static bool IsPointerOverHUD(Vector2 screenPosition)
    {
        Vector2 guiPos = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        for (int i = 0; i < ActiveToastRects.Count; i++)
        {
            if (ActiveToastRects[i].Contains(guiPos))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Enqueues a non-blocking toast notification. When focusWorldPos or focusVillager is supplied,
    /// clicking the toast smoothly pans RTSCameraController to that location (and selects the villager if alive).
    /// </summary>
    public static void Push(
        string title,
        string subtitle,
        ToastCategory category = ToastCategory.Info,
        Vector3? focusWorldPos = null,
        RTSVillager focusVillager = null,
        float duration = 7.5f,
        string dedupeKey = null,
        float dedupeCooldownSeconds = 18f)
    {
        if (string.IsNullOrEmpty(title)) return;

        VillageToastHUD hud = EnsureInstance();
        if (hud == null) return;

        hud.EnqueueToast(title, subtitle, category, focusWorldPos, focusVillager, duration, dedupeKey, dedupeCooldownSeconds);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ActiveToastRects.Clear();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            _toasts[i].remaining -= dt;
            if (_toasts[i].remaining <= 0f)
            {
                _toasts.RemoveAt(i);
            }
        }
    }

    private void EnqueueToast(
        string title,
        string subtitle,
        ToastCategory category,
        Vector3? focusWorldPos,
        RTSVillager focusVillager,
        float duration,
        string dedupeKey,
        float dedupeCooldownSeconds)
    {
        float now = Time.unscaledTime;

        if (!string.IsNullOrEmpty(dedupeKey))
        {
            // Refresh existing active toast with the same key instead of stacking duplicates.
            for (int i = 0; i < _toasts.Count; i++)
            {
                if (_toasts[i].dedupeKey == dedupeKey)
                {
                    _toasts[i].title = title;
                    _toasts[i].subtitle = subtitle ?? string.Empty;
                    _toasts[i].category = category;
                    _toasts[i].focusWorldPos = focusWorldPos;
                    _toasts[i].focusVillager = focusVillager;
                    _toasts[i].duration = Mathf.Max(2f, duration);
                    _toasts[i].remaining = Mathf.Max(2f, duration);
                    return;
                }
            }

            if (_dedupeCooldowns.TryGetValue(dedupeKey, out float nextAllowed) && now < nextAllowed)
            {
                return;
            }

            _dedupeCooldowns[dedupeKey] = now + Mathf.Max(1f, dedupeCooldownSeconds);
        }

        _toasts.Add(new ToastItem
        {
            title = title,
            subtitle = subtitle ?? string.Empty,
            category = category,
            focusWorldPos = focusWorldPos,
            focusVillager = focusVillager,
            duration = Mathf.Max(2f, duration),
            remaining = Mathf.Max(2f, duration),
            dedupeKey = dedupeKey
        });

        while (_toasts.Count > MaxVisibleToasts + 2)
        {
            _toasts.RemoveAt(0);
        }
    }

    private void OnGUI()
    {
        ActiveToastRects.Clear();
        if (_toasts.Count == 0 || SettingsMenuHUD.IsMenuOpen)
        {
            return;
        }

        EnsureStyles();

        int visibleCount = Mathf.Min(_toasts.Count, MaxVisibleToasts);
        int startIndex = _toasts.Count - visibleCount;
        float baseBottomY = Screen.height - MarginBottom;

        for (int i = 0; i < visibleCount; i++)
        {
            int idx = startIndex + i;
            ToastItem item = _toasts[idx];
            float y = baseBottomY - (i + 1) * ToastHeight - i * ToastGap;
            Rect cardRect = new Rect(MarginLeft, y, ToastWidth, ToastHeight);
            ActiveToastRects.Add(cardRect);

            float alpha = item.remaining < 1.0f ? Mathf.Clamp01(item.remaining) : 1f;
            Color prevGuiColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            // Card background
            GUI.Box(cardRect, GUIContent.none, _cardStyle);

            // Colored left category accent bar
            Color accent = GetCategoryColor(item.category);
            GUI.color = new Color(accent.r, accent.g, accent.b, alpha);
            GUI.DrawTexture(new Rect(cardRect.x, cardRect.y, 4f, cardRect.height), _whiteTex);

            // Thin remaining-time progress bar along bottom edge
            float frac = Mathf.Clamp01(item.remaining / Mathf.Max(0.1f, item.duration));
            GUI.color = new Color(accent.r, accent.g, accent.b, alpha * 0.55f);
            GUI.DrawTexture(new Rect(cardRect.x + 4f, cardRect.yMax - 2f, (cardRect.width - 4f) * frac, 2f), _whiteTex);

            GUI.color = new Color(1f, 1f, 1f, alpha);

            // Close ('x') button
            Rect closeRect = new Rect(cardRect.xMax - 24f, cardRect.y + 4f, 20f, 20f);
            bool clickedClose = GUI.Button(closeRect, "×", _closeStyle);

            bool hasTarget = item.focusWorldPos.HasValue || (item.focusVillager != null && item.focusVillager.IsAlive);

            // Title & subtitle
            Color prevContent = GUI.contentColor;
            GUI.contentColor = accent;
            GUI.Label(new Rect(cardRect.x + 12f, cardRect.y + 5f, cardRect.width - 42f, 20f), item.title, _titleStyle);
            GUI.contentColor = new Color(0.90f, 0.89f, 0.85f, 1f);
            GUI.Label(new Rect(cardRect.x + 12f, cardRect.y + 25f, cardRect.width - (hasTarget ? 64f : 24f), 22f), item.subtitle, _subStyle);

            if (hasTarget)
            {
                GUI.contentColor = new Color(0.95f, 0.84f, 0.45f, 0.90f);
                GUI.Label(new Rect(cardRect.xMax - 54f, cardRect.y + 27f, 46f, 18f), "[Jump]", _jumpHintStyle);
            }
            GUI.contentColor = prevContent;

            // Click anywhere on card (excluding close button) to jump camera & dismiss.
            if (clickedClose)
            {
                _toasts.RemoveAt(idx);
                GUI.color = prevGuiColor;
                break;
            }

            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && cardRect.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
                if (hasTarget)
                {
                    JumpToToastTarget(item);
                }
                _toasts.RemoveAt(idx);
                GUI.color = prevGuiColor;
                break;
            }

            GUI.color = prevGuiColor;
        }
    }

    private static void JumpToToastTarget(ToastItem item)
    {
        Vector3? worldPos = item.focusWorldPos;
        if (item.focusVillager != null && item.focusVillager.IsAlive)
        {
            worldPos = item.focusVillager.transform.position;
            RTSUnitSelector selector = FindFirstObjectByType<RTSUnitSelector>();
            if (selector != null)
            {
                selector.SelectUnits(new List<RTSVillager> { item.focusVillager });
            }
        }

        if (worldPos.HasValue)
        {
            RTSCameraController cam = FindFirstObjectByType<RTSCameraController>();
            if (cam != null)
            {
                cam.FocusOnPosition(worldPos.Value);
            }
        }
    }

    private static Color GetCategoryColor(ToastCategory category)
    {
        switch (category)
        {
            case ToastCategory.Success: return new Color(0.45f, 0.90f, 0.54f, 1f);
            case ToastCategory.Warning: return new Color(0.98f, 0.78f, 0.34f, 1f);
            case ToastCategory.Alert:   return new Color(0.98f, 0.40f, 0.36f, 1f);
            default:                    return new Color(0.84f, 0.88f, 0.96f, 1f);
        }
    }

    private void EnsureStyles()
    {
        if (_whiteTex == null)
        {
            _whiteTex = new Texture2D(1, 1);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
        }

        if (_cardBgTex == null)
        {
            _cardBgTex = new Texture2D(1, 1);
            _cardBgTex.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.10f, 0.88f));
            _cardBgTex.Apply();
        }

        if (_cardStyle == null)
        {
            _cardStyle = new GUIStyle(GUI.skin.box);
            _cardStyle.normal.background = _cardBgTex;
            _cardStyle.border = new RectOffset(2, 2, 2, 2);
        }

        if (_titleStyle == null)
        {
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip
            };
        }

        if (_subStyle == null)
        {
            _subStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip
            };
        }

        if (_closeStyle == null)
        {
            _closeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _closeStyle.normal.textColor = new Color(0.75f, 0.75f, 0.78f, 0.85f);
            _closeStyle.hover.textColor = Color.white;
        }

        if (_jumpHintStyle == null)
        {
            _jumpHintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
        }
    }
}
