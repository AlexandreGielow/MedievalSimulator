using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Clean medieval Victory / Defeat summary modal driven by GameStateManager.
/// Displays run telemetry (Days Survived, Peak Population, Raiders Defeated, Keep Tier, Treasury Gold)
/// with Continue Endless, Load Save (F9), and New Game actions.
/// </summary>
public class EndRunHUD : MonoBehaviour
{
    public static EndRunHUD Instance { get; private set; }
    public static bool IsOpen => GameStateManager.Instance != null && GameStateManager.Instance.CurrentOutcome != RunOutcome.Playing;

    private GUIStyle _panelStyle;
    private GUIStyle _titleStyle;
    private GUIStyle _statStyle;
    private GUIStyle _buttonStyle;
    private Texture2D _backdropTex;
    private Texture2D _panelBgTex;
    private Texture2D _borderTex;

    public static EndRunHUD EnsureInstance()
    {
        if (Instance != null) return Instance;
        EndRunHUD existing = FindAnyObjectByType<EndRunHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<EndRunHUD>();
        return new GameObject("EndRunHUD").AddComponent<EndRunHUD>();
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
        if (Instance == this) Instance = null;
    }

    private void OnGUI()
    {
        GameStateManager gsm = GameStateManager.Instance;
        if (gsm == null || gsm.CurrentOutcome == RunOutcome.Playing) return;

        EnsureStyles();

        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _backdropTex);

        const float w = 440f;
        const float h = 340f;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;

        GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), _borderTex);
        GUI.Box(new Rect(x, y, w, h), GUIContent.none, _panelStyle);

        bool victory = gsm.CurrentOutcome == RunOutcome.Victory;
        Color prevCol = GUI.contentColor;
        GUI.contentColor = victory ? new Color(1.0f, 0.88f, 0.36f) : new Color(1.0f, 0.42f, 0.38f);
        GUI.Label(new Rect(x + 20f, y + 18f, w - 40f, 34f), victory ? "VICTORY — THE VALLEY STANDS!" : "DEFEAT — THE VILLAGE HAS FALLEN", _titleStyle);
        GUI.contentColor = prevCol;

        float rowY = y + 66f;
        int gold = VillageStockpile.GetTotal(ResourceType.Gold);
        string keepName = KeepBuilding.Instance != null ? KeepBuilding.Instance.GetTierName() : "Village Campfire";

        GUI.Label(new Rect(x + 36f, rowY, w - 72f, 24f), $"Days Survived:          {gsm.GetDaysSurvived()}", _statStyle); rowY += 26f;
        GUI.Label(new Rect(x + 36f, rowY, w - 72f, 24f), $"Peak Population:        {gsm.PeakPopulation}", _statStyle); rowY += 26f;
        GUI.Label(new Rect(x + 36f, rowY, w - 72f, 24f), $"Raiders Defeated:       {gsm.TotalRaidersDefeated}", _statStyle); rowY += 26f;
        GUI.Label(new Rect(x + 36f, rowY, w - 72f, 24f), $"Central Keep Tier:      {keepName} (Lv. {KeepBuilding.CurrentKeepLevel})", _statStyle); rowY += 26f;
        GUI.Label(new Rect(x + 36f, rowY, w - 72f, 24f), $"Treasury Gold:          {gold} G", _statStyle); rowY += 40f;

        if (victory)
        {
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.38f, 0.72f, 0.42f);
            if (GUI.Button(new Rect(x + 36f, rowY, w - 72f, 34f), "Continue Endless Mode", _buttonStyle))
            {
                gsm.ContinueEndless();
                return;
            }
            GUI.backgroundColor = prevBg;
            rowY += 42f;
        }

        float halfW = (w - 72f - 10f) * 0.5f;
        SaveGameManager saveMgr = SaveGameManager.Instance;
        bool prevEn = GUI.enabled;
        GUI.enabled = saveMgr != null && saveMgr.HasSaveFile();
        if (GUI.Button(new Rect(x + 36f, rowY, halfW, 32f), "Load Save [F9]", _buttonStyle))
        {
            saveMgr.LoadGame();
            return;
        }
        GUI.enabled = prevEn;

        if (GUI.Button(new Rect(x + 36f + halfW + 10f, rowY, halfW, 32f), "New Game", _buttonStyle))
        {
            if (TimeManager.Instance != null) TimeManager.Instance.speedMultiplier = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }

    private void EnsureStyles()
    {
        if (_backdropTex == null) _backdropTex = MakeTex(new Color(0.02f, 0.02f, 0.02f, 0.68f));
        if (_panelBgTex == null) _panelBgTex = MakeTex(new Color(0.11f, 0.09f, 0.07f, 0.96f));
        if (_borderTex == null) _borderTex = MakeTex(new Color(0.75f, 0.60f, 0.28f, 0.95f));

        if (_panelStyle == null)
        {
            _panelStyle = new GUIStyle(GUI.skin.box);
            _panelStyle.normal.background = _panelBgTex;
        }
        if (_titleStyle == null)
        {
            _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }
        if (_statStyle == null)
        {
            _statStyle = new GUIStyle(GUI.skin.label) { fontSize = 14 };
            _statStyle.normal.textColor = new Color(0.92f, 0.90f, 0.84f);
        }
        if (_buttonStyle == null)
        {
            _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold };
        }
    }

    private static Texture2D MakeTex(Color c)
    {
        Texture2D t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
