using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Compact Age of Empires-style Technology Tree UI panel.
/// Opens automatically when clicking a Research Hall (or via the T hotkey / HUD button),
/// displays 4 branches (Economy, Military, Defense, Civic) with prerequisite links,
/// tech states (Locked, Available, Researching, Unlocked), costs, and live progress bar.
/// </summary>
public class TechTreeHUD : MonoBehaviour
{
    public static TechTreeHUD Instance { get; private set; }

    private static readonly TechCategory[] BranchOrder =
    {
        TechCategory.Economy,
        TechCategory.Military,
        TechCategory.Defense,
        TechCategory.Civic
    };

    private static readonly List<Rect> ActiveHudRects = new List<Rect>(4);

    [SerializeField] private bool isPanelOpen = false;
    public bool IsOpen => isPanelOpen;

    private RTSUnitSelector _selector;
    private readonly List<TechDefinition> _branchBuffer = new List<TechDefinition>(12);
    private int _selectedBranchFilter = -1; // -1 = All, 0..3 = TechCategory

    private GUIStyle _headerStyle;
    private GUIStyle _subHeaderStyle;
    private GUIStyle _branchTitleStyle;
    private GUIStyle _cardTitleStyle;
    private GUIStyle _cardBonusStyle;
    private GUIStyle _cardMetaStyle;
    private GUIStyle _badgeStyle;
    private GUIStyle _buttonStyle;
    private GUIStyle _arrowStyle;
    private GUIStyle _trackerStyle;

    private Texture2D _panelBgTex;
    private Texture2D _goldBorderTex;
    private Texture2D _headerBgTex;
    private Texture2D _cardUnlockedTex;
    private Texture2D _cardResearchingTex;
    private Texture2D _cardAvailableTex;
    private Texture2D _cardUnaffordableTex;
    private Texture2D _cardLockedTex;
    private Texture2D _progressBgTex;
    private Texture2D _progressFillTex;
    private Texture2D _lineGoldTex;
    private Texture2D _lineMutedTex;

    public bool IsPanelOpen => isPanelOpen;

    public static TechTreeHUD EnsureInstance()
    {
        if (Instance != null) return Instance;
        TechTreeHUD existing = FindAnyObjectByType<TechTreeHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<TechTreeHUD>();
        return new GameObject("TechTreeHUD").AddComponent<TechTreeHUD>();
    }

    public static bool IsPointerOverHUD(Vector2 screenPosition)
    {
        Vector2 guiPos = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        for (int i = 0; i < ActiveHudRects.Count; i++)
        {
            if (ActiveHudRects[i].Contains(guiPos))
            {
                return true;
            }
        }

        return false;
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

    private void OnEnable()
    {
        BindSelector();
    }

    private void Start()
    {
        BindSelector();
    }

    private void OnDisable()
    {
        ActiveHudRects.Clear();
        if (_selector != null)
        {
            _selector.OnLandmarkSelected -= HandleLandmarkSelected;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;

        DestroyTex(ref _panelBgTex);
        DestroyTex(ref _goldBorderTex);
        DestroyTex(ref _headerBgTex);
        DestroyTex(ref _cardUnlockedTex);
        DestroyTex(ref _cardResearchingTex);
        DestroyTex(ref _cardAvailableTex);
        DestroyTex(ref _cardUnaffordableTex);
        DestroyTex(ref _cardLockedTex);
        DestroyTex(ref _progressBgTex);
        DestroyTex(ref _progressFillTex);
        DestroyTex(ref _lineGoldTex);
        DestroyTex(ref _lineMutedTex);
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.tKey.wasPressedThisFrame && !SettingsMenuHUD.IsMenuOpen)
        {
            TechManager mgr = TechManager.Instance != null ? TechManager.Instance : FindAnyObjectByType<TechManager>();
            if (isPanelOpen)
            {
                isPanelOpen = false;
            }
            else if (mgr != null && mgr.HasResearchHall)
            {
                isPanelOpen = true;
            }
            else
            {
                InventoryHUD.ShowStatusMessage("Build a Research Hall (Economy tab) to open the Tech Tree!", 2.5f);
            }
        }
        else if (isPanelOpen && !BuildingPlacer.IsAnyPlacing && kb.escapeKey.wasPressedThisFrame)
        {
            isPanelOpen = false;
        }
    }

    public void OpenPanel()
    {
        isPanelOpen = true;
    }

    public void ClosePanel()
    {
        isPanelOpen = false;
    }

    public void TogglePanel()
    {
        isPanelOpen = !isPanelOpen;
    }

    private void BindSelector()
    {
        if (_selector == null)
        {
            _selector = FindAnyObjectByType<RTSUnitSelector>();
        }

        if (_selector != null)
        {
            _selector.OnLandmarkSelected -= HandleLandmarkSelected;
            _selector.OnLandmarkSelected += HandleLandmarkSelected;
        }
    }

    private void HandleLandmarkSelected(LandmarkInfo landmark)
    {
        if (landmark != null && landmark.GetComponent<ResearchHallBuilding>() != null)
        {
            isPanelOpen = true;
        }
        else if (isPanelOpen)
        {
            isPanelOpen = false;
        }
    }

    private void OnGUI()
    {
        TechManager mgr = TechManager.Instance != null ? TechManager.Instance : FindAnyObjectByType<TechManager>();
        if (mgr == null || mgr.allTechs == null || mgr.allTechs.Count == 0)
        {
            return;
        }

        EnsureStyles();
        ActiveHudRects.Clear();

        // Compact live tracker pill when a tech is researching and the full panel is closed.
        if (!isPanelOpen && mgr.ActiveTech != null)
        {
            DrawMiniResearchTracker(mgr);
            return;
        }

        if (!isPanelOpen)
        {
            return;
        }

        DrawFullTechTreePanel(mgr);
    }

    private void DrawMiniResearchTracker(TechManager mgr)
    {
        const float w = 270f;
        const float h = 42f;
        Rect borderRect = new Rect((Screen.width - w) * 0.5f - 1f, 54f - 1f, w + 2f, h + 2f);
        Rect rect = new Rect((Screen.width - w) * 0.5f, 54f, w, h);
        ActiveHudRects.Add(borderRect);

        GUI.DrawTexture(borderRect, _goldBorderTex);
        GUI.DrawTexture(rect, _panelBgTex);

        int pct = Mathf.RoundToInt(mgr.NormalizedProgress * 100f);
        float speed = mgr.GetResearchSpeedMultiplier();
        string label = $"Researching: {mgr.ActiveTech.displayName}  ({pct}%  |  {speed:0.0}x)";
        GUI.Label(new Rect(rect.x + 8f, rect.y + 4f, rect.width - 16f, 20f), label, _trackerStyle);

        Rect barBg = new Rect(rect.x + 10f, rect.y + 26f, rect.width - 20f, 8f);
        GUI.DrawTexture(barBg, _progressBgTex);
        GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * mgr.NormalizedProgress, barBg.height), _progressFillTex);

        if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
        {
            isPanelOpen = true;
        }
    }

    private void DrawFullTechTreePanel(TechManager mgr)
    {
        float panelW = Mathf.Min(Screen.width - 36f, 920f);
        float panelH = Mathf.Min(Screen.height - 110f, 560f);
        float panelX = (Screen.width - panelW) * 0.5f;
        float panelY = Mathf.Max(52f, (Screen.height - panelH) * 0.48f);

        Rect borderRect = new Rect(panelX - 2f, panelY - 2f, panelW + 4f, panelH + 4f);
        Rect panelRect = new Rect(panelX, panelY, panelW, panelH);
        ActiveHudRects.Add(borderRect);

        GUI.DrawTexture(borderRect, _goldBorderTex);
        GUI.DrawTexture(panelRect, _panelBgTex);

        // Header bar with current Keep Age badge.
        Rect headerRect = new Rect(panelX, panelY, panelW, 40f);
        GUI.DrawTexture(headerRect, _headerBgTex);

        int scholars = mgr.GetTotalActiveScholars();
        float speedMult = mgr.GetResearchSpeedMultiplier();
        int keepLvl = KeepBuilding.CurrentKeepLevel;
        string ageLabel = keepLvl >= 3 ? "Age III: Stone Keep" : (keepLvl == 2 ? "Age II: Wooden Hall" : "Age I: Campfire");
        string title = $"TECHNOLOGY TREE   |   {ageLabel} (Keep Lv.{keepLvl})   |   Unlocked: {mgr.UnlockedCount}/{mgr.allTechs.Count}   |   Scholars: {scholars} ({speedMult:0.0}x)";
        GUI.Label(new Rect(panelX + 14f, panelY + 8f, panelW - 96f, 24f), title, _headerStyle);

        if (GUI.Button(new Rect(panelX + panelW - 76f, panelY + 7f, 64f, 26f), "Close", _buttonStyle))
        {
            isPanelOpen = false;
            return;
        }

        // Active research bar strip.
        float stripY = panelY + 46f;
        Rect stripRect = new Rect(panelX + 12f, stripY, panelW - 24f, 44f);
        GUI.DrawTexture(stripRect, _headerBgTex);

        if (mgr.ActiveTech != null)
        {
            float remaining = Mathf.Max(0f, mgr.ActiveTech.researchSeconds - mgr.ResearchProgress);
            float eta = remaining / Mathf.Max(0.1f, speedMult);
            int pct = Mathf.RoundToInt(mgr.NormalizedProgress * 100f);

            string activeLabel = $"Researching: {mgr.ActiveTech.displayName}  —  {mgr.ActiveTech.GetBonusSummary()}  ({pct}%, ~{eta:0}s left)";
            GUI.Label(new Rect(stripRect.x + 10f, stripRect.y + 4f, stripRect.width - 106f, 20f), activeLabel, _subHeaderStyle);

            Rect barBg = new Rect(stripRect.x + 10f, stripRect.y + 26f, stripRect.width - 112f, 10f);
            GUI.DrawTexture(barBg, _progressBgTex);
            GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * mgr.NormalizedProgress, barBg.height), _progressFillTex);

            if (GUI.Button(new Rect(stripRect.xMax - 88f, stripRect.y + 8f, 78f, 28f), "Cancel", _buttonStyle))
            {
                mgr.CancelActiveResearch(refund: true);
            }
        }
        else
        {
            string hint = mgr.HasResearchHall
                ? "Select an Available technology below. Upgrade your Keep (Campfire -> Wooden Hall -> Stone Keep) to unlock Age II & Age III!"
                : "Construct a Research Hall (Civic tab in Build Menu [B]) to unlock research.";
            GUI.Label(new Rect(stripRect.x + 10f, stripRect.y + 11f, stripRect.width - 20f, 22f), hint, _subHeaderStyle);
        }

        // Branch filter bar (All / Economy / Military / Defense / Civic).
        float filterY = stripY + 50f;
        string[] filterNames = { "All Branches", "Economy", "Military", "Defense", "Civic" };
        float fx = panelX + 12f;
        for (int f = 0; f < filterNames.Length; f++)
        {
            int filterVal = f - 1;
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = _selectedBranchFilter == filterVal ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
            if (GUI.Button(new Rect(fx, filterY, 104f, 24f), filterNames[f], _buttonStyle))
            {
                _selectedBranchFilter = filterVal;
            }
            GUI.backgroundColor = prevBg;
            fx += 110f;
        }

        // 3 Age Rows: Age I (Keep Lv.1), Age II (Keep Lv.2), Age III (Keep Lv.3).
        float rowsY = filterY + 32f;
        float availH = panelRect.yMax - rowsY - 10f;
        float rowGap = 8f;
        float rowH = (availH - rowGap * 2f) / 3f;

        string[] ageHeaders =
        {
            "AGE I — CAMPFIRE (Keep Lv. 1)",
            "AGE II — WOODEN HALL (Keep Lv. 2)",
            "AGE III — STONE KEEP (Keep Lv. 3)"
        };

        for (int age = 1; age <= 3; age++)
        {
            float ry = rowsY + (age - 1) * (rowH + rowGap);
            bool ageUnlocked = keepLvl >= age;

            Rect ageHdr = new Rect(panelX + 12f, ry, panelW - 24f, 22f);
            GUI.DrawTexture(ageHdr, _headerBgTex);
            Color prevCol = GUI.contentColor;
            GUI.contentColor = ageUnlocked ? new Color(0.96f, 0.84f, 0.48f) : new Color(0.76f, 0.56f, 0.50f);
            string hdrTxt = ageUnlocked ? ageHeaders[age - 1] : $"{ageHeaders[age - 1]}   [REQUIRES KEEP LV. {age}]";
            GUI.Label(new Rect(ageHdr.x + 8f, ageHdr.y + 2f, ageHdr.width - 16f, 18f), hdrTxt, _branchTitleStyle);
            GUI.contentColor = prevCol;

            _branchBuffer.Clear();
            for (int i = 0; i < mgr.allTechs.Count; i++)
            {
                TechDefinition t = mgr.allTechs[i];
                if (t == null) continue;
                if (Mathf.Clamp(t.requiredKeepLevel, 1, 3) != age) continue;
                if (_selectedBranchFilter >= 0 && (int)t.category != _selectedBranchFilter) continue;
                _branchBuffer.Add(t);
            }

            if (_branchBuffer.Count == 0) continue;

            float cardY = ry + 26f;
            float cardH = Mathf.Max(78f, rowH - 28f);
            float cardGap = 8f;
            int cols = Mathf.Max(3, _branchBuffer.Count);
            float cardW = (panelW - 24f - cardGap * (cols - 1)) / cols;

            for (int i = 0; i < _branchBuffer.Count; i++)
            {
                Rect cardRect = new Rect(panelX + 12f + i * (cardW + cardGap), cardY, cardW, cardH);
                DrawTechCard(cardRect, _branchBuffer[i], mgr);
            }
        }
    }

    private void DrawTechCard(Rect rect, TechDefinition tech, TechManager mgr)
    {
        TechState state = mgr.GetTechState(tech);
        bool canAfford = tech.CanAfford(mgr.stockpileInventory, VillageFoodManager.Instance);
        bool canStart = state == TechState.Available && mgr.HasResearchHall && mgr.ActiveTech == null && canAfford;

        Texture2D bg = _cardLockedTex;
        string badge = "LOCKED";
        Color badgeColor = new Color(0.62f, 0.62f, 0.65f);

        switch (state)
        {
            case TechState.Unlocked:
                bg = _cardUnlockedTex;
                badge = "UNLOCKED";
                badgeColor = new Color(0.42f, 0.94f, 0.52f);
                break;
            case TechState.Researching:
                bg = _cardResearchingTex;
                badge = $"{Mathf.RoundToInt(mgr.NormalizedProgress * 100f)}%";
                badgeColor = new Color(1f, 0.85f, 0.35f);
                break;
            case TechState.Available:
                bg = canStart ? _cardAvailableTex : _cardUnaffordableTex;
                badge = canStart ? "RESEARCH" : (mgr.ActiveTech != null ? "BUSY" : "NEED RES");
                badgeColor = canStart ? new Color(0.98f, 0.84f, 0.44f) : new Color(0.92f, 0.54f, 0.44f);
                break;
        }

        // Subtle gold border on active/unlocked cards.
        if (state == TechState.Unlocked || state == TechState.Researching || canStart)
        {
            GUI.DrawTexture(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), _goldBorderTex);
        }

        GUI.DrawTexture(rect, bg);

        // Title & State Badge.
        GUI.Label(new Rect(rect.x + 8f, rect.y + 6f, rect.width - 78f, 22f), tech.displayName, _cardTitleStyle);

        Color prevColor = GUI.contentColor;
        GUI.contentColor = badgeColor;
        GUI.Label(new Rect(rect.xMax - 72f, rect.y + 7f, 66f, 18f), badge, _badgeStyle);
        GUI.contentColor = prevColor;

        // Bonus summary.
        GUI.Label(new Rect(rect.x + 8f, rect.y + 28f, rect.width - 16f, 38f), tech.GetBonusSummary(), _cardBonusStyle);

        // Cost & time or Keep/prerequisite lock note.
        if (state == TechState.Locked && !mgr.IsKeepLevelMet(tech))
        {
            GUI.Label(new Rect(rect.x + 8f, rect.y + 64f, rect.width - 16f, 20f),
                $"Requires Keep Lv. {tech.requiredKeepLevel}", _cardMetaStyle);
        }
        else if (state == TechState.Locked && tech.prerequisites != null && tech.prerequisites.Length > 0 && tech.prerequisites[0] != null)
        {
            GUI.Label(new Rect(rect.x + 8f, rect.y + 64f, rect.width - 16f, 20f),
                $"Requires: {tech.prerequisites[0].displayName}", _cardMetaStyle);
        }
        else if (state == TechState.Researching)
        {
            Rect barBg = new Rect(rect.x + 8f, rect.y + 68f, rect.width - 16f, 10f);
            GUI.DrawTexture(barBg, _progressBgTex);
            GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * mgr.NormalizedProgress, barBg.height), _progressFillTex);
        }

        string footer = state == TechState.Unlocked
            ? "<color=#7BE082>Active Village Bonus</color>"
            : $"{tech.GetDetailedRichCostLabel(mgr.stockpileInventory, VillageFoodManager.Instance)}  |  {tech.researchSeconds:0}s";
        bool prevRich = _cardMetaStyle.richText;
        _cardMetaStyle.richText = true;
        GUI.Label(new Rect(rect.x + 8f, rect.yMax - 22f, rect.width - 16f, 20f), footer, _cardMetaStyle);
        _cardMetaStyle.richText = prevRich;

        // Interactive click for available techs (routed via GameCommandDispatcher for LAN Co-op sync).
        if (state == TechState.Available)
        {
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                GameCommandDispatcher.Dispatch(new StartResearchCmd
                {
                    senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                    techId = tech.techId
                });
            }
        }
    }

    private void EnsureStyles()
    {
        if (_panelBgTex == null)
        {
            _panelBgTex = MakeTex(new Color(0.09f, 0.08f, 0.07f, 0.94f));
            _goldBorderTex = MakeTex(new Color(0.76f, 0.61f, 0.30f, 0.95f));
            _headerBgTex = MakeTex(new Color(0.15f, 0.13f, 0.10f, 0.96f));
            _cardUnlockedTex = MakeTex(new Color(0.11f, 0.24f, 0.15f, 0.95f));
            _cardResearchingTex = MakeTex(new Color(0.28f, 0.22f, 0.09f, 0.96f));
            _cardAvailableTex = MakeTex(new Color(0.17f, 0.15f, 0.12f, 0.96f));
            _cardUnaffordableTex = MakeTex(new Color(0.16f, 0.12f, 0.11f, 0.92f));
            _cardLockedTex = MakeTex(new Color(0.10f, 0.10f, 0.11f, 0.88f));
            _progressBgTex = MakeTex(new Color(0.05f, 0.05f, 0.05f, 0.95f));
            _progressFillTex = MakeTex(new Color(0.86f, 0.69f, 0.25f, 1f));
            _lineGoldTex = MakeTex(new Color(0.86f, 0.70f, 0.30f, 0.95f));
            _lineMutedTex = MakeTex(new Color(0.42f, 0.40f, 0.38f, 0.65f));
        }

        if (_headerStyle == null)
        {
            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _headerStyle.normal.textColor = new Color(0.96f, 0.87f, 0.62f);

            _subHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft
            };
            _subHeaderStyle.normal.textColor = new Color(0.90f, 0.88f, 0.82f);

            _branchTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _branchTitleStyle.normal.textColor = new Color(0.92f, 0.80f, 0.48f);

            _cardTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _cardTitleStyle.normal.textColor = Color.white;

            _cardBonusStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft
            };
            _cardBonusStyle.normal.textColor = new Color(0.86f, 0.92f, 0.82f);

            _cardMetaStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft
            };
            _cardMetaStyle.normal.textColor = new Color(0.78f, 0.75f, 0.68f);

            _badgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            _badgeStyle.normal.textColor = Color.white;

            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold
            };

            _arrowStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter
            };
            _arrowStyle.normal.textColor = new Color(0.84f, 0.72f, 0.38f);

            _trackerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _trackerStyle.normal.textColor = new Color(0.98f, 0.88f, 0.56f);
        }
    }

    private static Texture2D MakeTex(Color color)
    {
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, color);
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
