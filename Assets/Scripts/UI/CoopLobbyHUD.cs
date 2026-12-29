using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Compact Shared-Village Co-op LAN Lobby UI (toggled via F10 or TitleScreenHUD 'Co-op (LAN)').
/// Allows hosting a local/LAN shared village or joining a friend's village by IP:Port.
/// </summary>
public class CoopLobbyHUD : MonoBehaviour
{
    public static CoopLobbyHUD Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance._isOpen;

    private bool _isOpen;
    private string _hostIp = "127.0.0.1";
    private string _portText = "7777";
    private LanGameMode _selectedMode = LanGameMode.SharedCoop;

    private GUIStyle _cardStyle;
    private GUIStyle _titleStyle;
    private GUIStyle _labelStyle;
    private GUIStyle _buttonStyle;
    private GUIStyle _pillStyle;
    private Texture2D _cardBgTex;
    private Texture2D _goldBorderTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static CoopLobbyHUD EnsureInstance()
    {
        if (Instance != null) return Instance;
        CoopLobbyHUD existing = FindAnyObjectByType<CoopLobbyHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<CoopLobbyHUD>();
        return new GameObject("CoopLobbyHUD").AddComponent<CoopLobbyHUD>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (_cardBgTex != null) Destroy(_cardBgTex);
        if (_goldBorderTex != null) Destroy(_goldBorderTex);
        if (Instance == this) Instance = null;
    }

    public void Open()
    {
        _isOpen = true;
    }

    public void Close()
    {
        _isOpen = false;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.f10Key.wasPressedThisFrame)
        {
            _isOpen = !_isOpen;
        }
        else if (_isOpen && kb.escapeKey.wasPressedThisFrame)
        {
            _isOpen = false;
        }
    }

    private void OnGUI()
    {
        CoopSessionManager mgr = CoopSessionManager.EnsureInstance();
        EnsureStyles();

        // Compact status badge while in an active LAN session.
        if (!_isOpen && mgr != null && mgr.Role != CoopSessionRole.Solo && !TitleScreenHUD.IsTitleActive && !SettingsMenuHUD.IsMenuOpen)
        {
            string modeTag = mgr.ActiveMode == LanGameMode.Versus1v1 ? "1v1" : "CO-OP";
            string pill = mgr.Role == CoopSessionRole.Host
                ? $"{modeTag} HOST ({mgr.ConnectedPeerCount} peer) [F10]"
                : $"{modeTag} P2 CONNECTED [F10]";
            if (GUI.Button(new Rect(Screen.width - 210f, 44f, 198f, 24f), pill, _pillStyle))
            {
                _isOpen = true;
            }
            return;
        }

        if (!_isOpen) return;

        GUI.depth = -210;

        const float w = 396f;
        const float h = 336f;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;

        GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), _goldBorderTex);
        GUI.Box(new Rect(x, y, w, h), GUIContent.none, _cardStyle);

        float cy = y + 14f;
        GUI.Label(new Rect(x + 16f, cy, w - 32f, 26f), "MULTIPLAYER LAN LOBBY", _titleStyle);
        cy += 32f;

        // Game Mode Toggle: Shared Village (Co-op) vs 1v1 Rival Villages (PvP)
        float modeBtnW = (w - 48f) * 0.5f;
        Color prevModeBg = GUI.backgroundColor;
        GUI.backgroundColor = _selectedMode == LanGameMode.SharedCoop ? new Color(0.95f, 0.78f, 0.34f) : new Color(0.55f, 0.55f, 0.58f);
        if (GUI.Button(new Rect(x + 20f, cy, modeBtnW, 28f), "Shared Co-op", _buttonStyle))
        {
            _selectedMode = LanGameMode.SharedCoop;
        }
        GUI.backgroundColor = _selectedMode == LanGameMode.Versus1v1 ? new Color(0.90f, 0.38f, 0.32f) : new Color(0.55f, 0.55f, 0.58f);
        if (GUI.Button(new Rect(x + 28f + modeBtnW, cy, modeBtnW, 28f), "1v1 Rival Villages", _buttonStyle))
        {
            _selectedMode = LanGameMode.Versus1v1;
        }
        GUI.backgroundColor = prevModeBg;
        cy += 36f;

        string status = mgr != null ? mgr.StatusMessage : "Unavailable";
        if (mgr != null && mgr.Role == CoopSessionRole.Host)
        {
            status += $" ({mgr.ConnectedPeerCount} connected)";
        }
        GUI.Label(new Rect(x + 20f, cy, w - 40f, 22f), $"Status: {status}", _labelStyle);
        cy += 28f;

        // IP + Port fields
        GUI.Label(new Rect(x + 20f, cy + 2f, 70f, 22f), "Host IP:", _labelStyle);
        _hostIp = GUI.TextField(new Rect(x + 92f, cy, 152f, 24f), _hostIp);
        GUI.Label(new Rect(x + 252f, cy + 2f, 38f, 22f), "Port:", _labelStyle);
        _portText = GUI.TextField(new Rect(x + 292f, cy, 68f, 24f), _portText);
        cy += 38f;

        int parsedPort = int.TryParse(_portText, out int p) && p > 0 && p < 65535 ? p : CoopSessionManager.DefaultPort;

        Color prevBg = GUI.backgroundColor;
        string hostLabel = _selectedMode == LanGameMode.Versus1v1
            ? "Host 1v1 Match (Player 1 — SW Base)"
            : "Host Shared Village (Player 1)";
        GUI.backgroundColor = _selectedMode == LanGameMode.Versus1v1 ? new Color(0.80f, 0.34f, 0.28f) : new Color(0.34f, 0.66f, 0.38f);
        if (GUI.Button(new Rect(x + 20f, cy, w - 40f, 34f), hostLabel, _buttonStyle))
        {
            if (mgr != null && mgr.StartHost(parsedPort, _selectedMode))
            {
                _isOpen = false;
                if (TitleScreenHUD.IsTitleActive) TitleScreenHUD.Instance.DismissAndStartGame(loadSaved: false);
            }
        }
        cy += 42f;

        GUI.backgroundColor = new Color(0.32f, 0.56f, 0.80f);
        if (GUI.Button(new Rect(x + 20f, cy, w - 40f, 34f), "Join LAN Session (Player 2)", _buttonStyle))
        {
            if (mgr != null && mgr.JoinHost(_hostIp, parsedPort))
            {
                _isOpen = false;
                if (TitleScreenHUD.IsTitleActive) TitleScreenHUD.Instance.DismissAndStartGame(loadSaved: false);
            }
        }
        cy += 42f;

        float halfW = (w - 48f) * 0.5f;
        GUI.backgroundColor = new Color(0.72f, 0.30f, 0.26f);
        bool prevEn = GUI.enabled;
        GUI.enabled = mgr != null && mgr.Role != CoopSessionRole.Solo;
        if (GUI.Button(new Rect(x + 20f, cy, halfW, 30f), "Disconnect", _buttonStyle))
        {
            mgr.StopSession();
        }
        GUI.enabled = prevEn;

        GUI.backgroundColor = new Color(0.55f, 0.55f, 0.58f);
        if (GUI.Button(new Rect(x + 28f + halfW, cy, halfW, 30f), "Close [F10]", _buttonStyle))
        {
            _isOpen = false;
        }
        GUI.backgroundColor = prevBg;
    }

    private void EnsureStyles()
    {
        if (_cardBgTex == null) _cardBgTex = MakeTex(new Color(0.11f, 0.10f, 0.09f, 0.96f));
        if (_goldBorderTex == null) _goldBorderTex = MakeTex(new Color(0.78f, 0.62f, 0.26f, 0.95f));

        if (_cardStyle == null)
        {
            _cardStyle = new GUIStyle(GUI.skin.box);
            _cardStyle.normal.background = _cardBgTex;
        }
        if (_titleStyle == null)
        {
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _titleStyle.normal.textColor = new Color(0.96f, 0.84f, 0.48f, 1f);
        }
        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            _labelStyle.normal.textColor = new Color(0.90f, 0.90f, 0.90f, 1f);
        }
        if (_buttonStyle == null)
        {
            _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold };
        }
        if (_pillStyle == null)
        {
            _pillStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, fontStyle = FontStyle.Bold };
            _pillStyle.normal.textColor = new Color(0.58f, 0.95f, 0.68f, 1f);
        }
    }

    private static Texture2D MakeTex(Color col)
    {
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, col);
        tex.Apply();
        return tex;
    }
}
