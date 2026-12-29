using UnityEngine;

/// <summary>
/// Compact medieval Title Screen overlay shown on game launch:
/// - Pauses TimeManager behind the live gently orbiting village camera.
/// - Offers New Game, Load Saved Village, Settings, and Quit.
/// - Keeps F5/F9 quick save/load intact and includes an Editor-only Skip toggle.
/// </summary>
public class TitleScreenHUD : MonoBehaviour
{
    public static TitleScreenHUD Instance { get; private set; }
    public static bool IsTitleActive => Instance != null && Instance._isOpen;

#if UNITY_EDITOR
    private const string PrefEditorSkipTitle = "MS_Editor_SkipTitle";
#endif

    private bool _isOpen;
    private bool _dismissed;
    private bool _showNewGameSetup;
    private int _setupPacingIndex; // 0 = Single-Player (~4h), 1 = Fast Skirmish (~30m)
    private int _setupStartingRes = 20; // 20, 50, or 100
    private bool _setupFogOfWar = true;
    private bool _setupScheduledRaids = true;

    private GUIStyle _cardStyle;
    private GUIStyle _titleStyle;
    private GUIStyle _subtitleStyle;
    private GUIStyle _buttonStyle;
    private GUIStyle _smallLabelStyle;
    private Texture2D _vignetteTex;
    private Texture2D _cardBgTex;
    private Texture2D _goldBorderTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static TitleScreenHUD EnsureInstance()
    {
        if (Instance != null) return Instance;
        TitleScreenHUD existing = FindAnyObjectByType<TitleScreenHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            return gm.AddComponent<TitleScreenHUD>();
        }

        return new GameObject("TitleScreenHUD").AddComponent<TitleScreenHUD>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;

#if UNITY_EDITOR
        if (PlayerPrefs.GetInt(PrefEditorSkipTitle, 0) != 0)
        {
            _isOpen = false;
            _dismissed = true;
            return;
        }
#endif

        _isOpen = true;
        _dismissed = false;
    }

    private void Start()
    {
        if (_isOpen && TimeManager.Instance != null)
        {
            TimeManager.Instance.speedMultiplier = 0f;
        }
    }

    private void Update()
    {
        if (_isOpen && TimeManager.Instance != null && TimeManager.Instance.speedMultiplier > 0f)
        {
            TimeManager.Instance.speedMultiplier = 0f;
        }
    }

    private void OnDestroy()
    {
        DestroyTex(ref _vignetteTex);
        DestroyTex(ref _cardBgTex);
        DestroyTex(ref _goldBorderTex);
        if (Instance == this) Instance = null;
    }

    public void DismissAndStartGame(bool loadSaved)
    {
        if (_dismissed) return;
        _isOpen = false;
        _dismissed = true;

        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindAnyObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.speedMultiplier = 1f;
        }

        if (loadSaved)
        {
            SaveGameManager saveMgr = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
            if (saveMgr != null && saveMgr.HasSaveFile())
            {
                saveMgr.LoadGame();
            }
        }
        else
        {
            InventoryHUD.ShowStatusMessage("A new medieval settlement begins! Assign villagers and build defenses.", 3.5f);
        }
    }

    private void OnGUI()
    {
        if (!_isOpen || SettingsMenuHUD.IsMenuOpen || CoopLobbyHUD.IsOpen) return;

        GUI.depth = -200;
        EnsureStyles();

        // Subtle warm-dark wash so the live orbiting village remains visible behind the title card.
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignetteTex);

        if (_showNewGameSetup)
        {
            DrawNewGameSetupCard();
            return;
        }

        const float cardW = 360f;
#if UNITY_EDITOR
        const float cardH = 372f;
#else
        const float cardH = 338f;
#endif
        float cx = (Screen.width - cardW) * 0.5f;
        float cy = (Screen.height - cardH) * 0.5f;

        GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, cardW + 4f, cardH + 4f), _goldBorderTex);
        GUI.Box(new Rect(cx, cy, cardW, cardH), GUIContent.none, _cardStyle);

        float y = cy + 20f;
        GUI.Label(new Rect(cx + 16f, y, cardW - 32f, 34f), "MEDIEVAL SIMULATOR", _titleStyle);
        y += 32f;
        GUI.Label(new Rect(cx + 16f, y, cardW - 32f, 22f), "Build, Harvest, Trade & Defend Your Settlement", _subtitleStyle);
        y += 38f;

        float btnW = cardW - 48f;
        float bx = cx + 24f;

        Color prevBg = GUI.backgroundColor;

        // 1. New Game
        GUI.backgroundColor = new Color(0.34f, 0.66f, 0.38f);
        if (GUI.Button(new Rect(bx, y, btnW, 38f), "New Game", _buttonStyle))
        {
            GUI.backgroundColor = prevBg;
            _showNewGameSetup = true;
            _setupFogOfWar = FogOfWarManager.Instance != null ? FogOfWarManager.Instance.fogOfWarEnabled : true;
            return;
        }
        y += 46f;

        // 2. Load Saved Village
        SaveGameManager saveMgr = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
        bool hasSave = saveMgr != null && saveMgr.HasSaveFile();
        bool prevEnabled = GUI.enabled;
        GUI.enabled = hasSave;
        GUI.backgroundColor = hasSave ? new Color(0.86f, 0.70f, 0.30f) : new Color(0.45f, 0.45f, 0.48f);
        if (GUI.Button(new Rect(bx, y, btnW, 36f), hasSave ? "Load Saved Village" : "Load Saved Village (No Save)", _buttonStyle))
        {
            GUI.enabled = prevEnabled;
            GUI.backgroundColor = prevBg;
            DismissAndStartGame(loadSaved: true);
            return;
        }
        GUI.enabled = prevEnabled;
        y += 44f;

        // 3. Multiplayer LAN (Co-op / 1v1)
        GUI.backgroundColor = new Color(0.32f, 0.56f, 0.80f);
        if (GUI.Button(new Rect(bx, y, btnW, 34f), "Multiplayer (LAN)  [F10]", _buttonStyle))
        {
            GUI.backgroundColor = prevBg;
            CoopLobbyHUD.EnsureInstance().Open();
            return;
        }
        y += 42f;

        // 4. Settings
        GUI.backgroundColor = new Color(0.55f, 0.60f, 0.68f);
        if (GUI.Button(new Rect(bx, y, btnW, 34f), "Settings", _buttonStyle))
        {
            GUI.backgroundColor = prevBg;
            SettingsMenuHUD.EnsureInstance().OpenMenu();
            return;
        }
        y += 42f;

        // 4. Quit
        GUI.backgroundColor = new Color(0.70f, 0.28f, 0.24f);
        if (GUI.Button(new Rect(bx, y, btnW, 32f), "Quit", _buttonStyle))
        {
            GUI.backgroundColor = prevBg;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
            return;
        }
        GUI.backgroundColor = prevBg;

#if UNITY_EDITOR
        y += 42f;
        bool skipNext = PlayerPrefs.GetInt(PrefEditorSkipTitle, 0) != 0;
        bool toggled = GUI.Toggle(new Rect(bx, y, btnW, 22f), skipNext, "  Skip Title Screen in Editor (Next Play)");
        if (toggled != skipNext)
        {
            PlayerPrefs.SetInt(PrefEditorSkipTitle, toggled ? 1 : 0);
            PlayerPrefs.Save();
        }
#endif
    }

    private void DrawNewGameSetupCard()
    {
        const float cardW = 420f;
        const float cardH = 386f;
        float cx = (Screen.width - cardW) * 0.5f;
        float cy = (Screen.height - cardH) * 0.5f;

        GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, cardW + 4f, cardH + 4f), _goldBorderTex);
        GUI.Box(new Rect(cx, cy, cardW, cardH), GUIContent.none, _cardStyle);

        float y = cy + 16f;
        float bx = cx + 22f;
        float contentW = cardW - 44f;

        GUI.Label(new Rect(cx + 16f, y, cardW - 32f, 30f), "NEW SETTLEMENT SETUP", _titleStyle);
        y += 38f;

        Color prevBg = GUI.backgroundColor;

        // 1. Game Pacing selector
        GUI.Label(new Rect(bx, y, contentW, 20f), "Game Pacing:", _subtitleStyle);
        y += 22f;
        float halfW = (contentW - 8f) * 0.5f;
        GUI.backgroundColor = _setupPacingIndex == 0 ? new Color(0.92f, 0.76f, 0.32f) : Color.white;
        if (GUI.Button(new Rect(bx, y, halfW, 30f), "Standard (~4h)", _buttonStyle))
        {
            _setupPacingIndex = 0;
            _setupScheduledRaids = true;
        }
        GUI.backgroundColor = _setupPacingIndex == 1 ? new Color(0.92f, 0.76f, 0.32f) : Color.white;
        if (GUI.Button(new Rect(bx + halfW + 8f, y, halfW, 30f), "Fast Skirmish (~30m)", _buttonStyle))
        {
            _setupPacingIndex = 1;
            _setupScheduledRaids = false;
        }
        y += 40f;

        // 2. Starting Resources (20 / 50 / 100)
        GUI.backgroundColor = prevBg;
        GUI.Label(new Rect(bx, y, contentW, 20f), "Initial Resources (Wood, Stone, Iron, Food):", _subtitleStyle);
        y += 22f;
        int[] presets = { 20, 50, 100 };
        string[] labels = { "20 (Classic)", "50 (Standard)", "100 (Abundant)" };
        float thirdW = (contentW - 16f) / 3f;
        for (int i = 0; i < presets.Length; i++)
        {
            GUI.backgroundColor = _setupStartingRes == presets[i] ? new Color(0.92f, 0.76f, 0.32f) : Color.white;
            if (GUI.Button(new Rect(bx + i * (thirdW + 8f), y, thirdW, 30f), labels[i], _buttonStyle))
            {
                _setupStartingRes = presets[i];
            }
        }
        y += 42f;

        // 3. Fog of War & Scheduled Raids toggles
        GUI.backgroundColor = prevBg;
        _setupFogOfWar = GUI.Toggle(new Rect(bx, y, contentW, 24f), _setupFogOfWar, "  Enable RTS Fog of War (Unexplored Shroud)");
        y += 28f;
        _setupScheduledRaids = GUI.Toggle(new Rect(bx, y, contentW, 24f), _setupScheduledRaids, "  Enable Scheduled Raider Waves");
        y += 38f;

        // 4. Start / Back buttons
        GUI.backgroundColor = new Color(0.34f, 0.68f, 0.38f);
        if (GUI.Button(new Rect(bx, y, contentW, 38f), "Start Settlement", _buttonStyle))
        {
            GUI.backgroundColor = prevBg;
            ApplyNewGameSetupAndLaunch();
            return;
        }
        y += 44f;

        GUI.backgroundColor = new Color(0.50f, 0.52f, 0.56f);
        if (GUI.Button(new Rect(bx, y, contentW, 30f), "Back", _buttonStyle))
        {
            GUI.backgroundColor = prevBg;
            _showNewGameSetup = false;
            return;
        }
        GUI.backgroundColor = prevBg;
    }

    private void ApplyNewGameSetupAndLaunch()
    {
        GamePacingProfile.SetActiveByName(_setupPacingIndex == 1 ? "PvP 1v1" : "Single-Player");

        // Apply chosen initial resources (20, 50, or 100) to the Woodpile stockpile.
        GameObject wp = GameObject.Find("Woodpile");
        Inventory stockpile = wp != null ? wp.GetComponent<Inventory>() : null;
        if (stockpile != null)
        {
            SetStockpileAmount(stockpile, ResourceType.Wood, _setupStartingRes);
            SetStockpileAmount(stockpile, ResourceType.Stone, _setupStartingRes);
            SetStockpileAmount(stockpile, ResourceType.Iron, _setupStartingRes);
            SetStockpileAmount(stockpile, ResourceType.Food, _setupStartingRes);
            SetStockpileAmount(stockpile, ResourceType.Gold, _setupStartingRes / 2);
        }

        FogOfWarManager fow = FogOfWarManager.Instance != null ? FogOfWarManager.Instance : FogOfWarManager.EnsureInstance();
        if (fow != null) fow.SetFogOfWarEnabled(_setupFogOfWar);

        RaidManager raidMgr = RaidManager.Instance != null ? RaidManager.Instance : FindAnyObjectByType<RaidManager>();
        if (raidMgr != null) raidMgr.enableScheduledRaids = _setupScheduledRaids;

        _showNewGameSetup = false;
        DismissAndStartGame(loadSaved: false);
    }

    private static void SetStockpileAmount(Inventory inv, ResourceType type, int target)
    {
        int cur = inv.GetAmount(type);
        if (target > cur) inv.Add(type, target - cur);
        else if (cur > target) inv.Remove(type, cur - target);
    }

    private void EnsureStyles()
    {
        if (_vignetteTex == null) _vignetteTex = MakeTex(new Color(0.05f, 0.05f, 0.07f, 0.42f));
        if (_cardBgTex == null) _cardBgTex = MakeTex(new Color(0.11f, 0.10f, 0.09f, 0.94f));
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
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _titleStyle.normal.textColor = new Color(0.96f, 0.84f, 0.48f, 1f);
        }

        if (_subtitleStyle == null)
        {
            _subtitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Italic,
                alignment = TextAnchor.MiddleCenter
            };
            _subtitleStyle.normal.textColor = new Color(0.84f, 0.82f, 0.78f, 1f);
        }

        if (_buttonStyle == null)
        {
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
        }

        if (_smallLabelStyle == null)
        {
            _smallLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter
            };
            _smallLabelStyle.normal.textColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        }
    }

    private static Texture2D MakeTex(Color col)
    {
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, col);
        tex.Apply();
        return tex;
    }

    private static void DestroyTex(ref Texture2D tex)
    {
        if (tex != null)
        {
            Destroy(tex);
            tex = null;
        }
    }
}
