using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Sleek, data-driven medieval build menu grouped by BuildingCategory tabs
/// (Housing, Economy, Military, Defense), featuring 3D building thumbnails,
/// color-coded Wood/Stone/Iron costs, unaffordable grey-out states, rich hover
/// tooltips with live stats, and a clean toggle hotkey (B or Tab).
/// </summary>
public class BuildBarHUD : MonoBehaviour
{
    public enum MenuTab
    {
        HousingCivic,
        Harvesting,
        FoodStorage,
        Industry,
        Military,
        Defense,
        Roads
    }

    private static readonly MenuTab[] TabOrder =
    {
        MenuTab.HousingCivic,
        MenuTab.Harvesting,
        MenuTab.FoodStorage,
        MenuTab.Industry,
        MenuTab.Military,
        MenuTab.Defense,
        MenuTab.Roads
    };

    private static readonly List<Rect> ActiveBarRects = new List<Rect>(6);

    [Header("References")]
    public BuildingPlacer buildingPlacer;
    public Inventory stockpileInventory;

    [Header("Buildable Definitions")]
    public List<BuildingDefinition> buildings = new List<BuildingDefinition>();

    [Header("Menu State")]
    [SerializeField] private bool isMenuOpen = false;
    [SerializeField] private MenuTab activeTab = MenuTab.HousingCivic;

    private readonly List<BuildingDefinition> _filteredBuffer = new List<BuildingDefinition>(12);
    private readonly StringBuilder _sb = new StringBuilder(160);

    private GUIStyle _panelStyle;
    private GUIStyle _borderStyle;
    private GUIStyle _tabStyle;
    private GUIStyle _tabActiveStyle;
    private GUIStyle _cardStyle;
    private GUIStyle _cardSelectedStyle;
    private GUIStyle _cardLockedStyle;
    private GUIStyle _cardTitleStyle;
    private GUIStyle _cardCostStyle;
    private GUIStyle _toggleButtonStyle;
    private GUIStyle _closeButtonStyle;
    private GUIStyle _hintStyle;
    private GUIStyle _tooltipTitleStyle;
    private GUIStyle _tooltipBodyStyle;
    private GUIStyle _tooltipStatStyle;
    private GUIStyle _lockBadgeStyle;

    private Texture2D _panelBgTex;
    private Texture2D _goldBorderTex;
    private Texture2D _tabBgTex;
    private Texture2D _tabActiveBgTex;
    private Texture2D _cardBgTex;
    private Texture2D _cardSelectedBgTex;
    private Texture2D _cardLockedBgTex;
    private Texture2D _dimOverlayTex;
    private Texture2D _tooltipBgTex;
    private Texture2D _lockBadgeBgTex;

    public bool IsMenuOpen => isMenuOpen;

    public static bool IsPointerOverHUD(Vector2 screenPosition)
    {
        Vector2 guiPos = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        for (int i = 0; i < ActiveBarRects.Count; i++)
        {
            if (ActiveBarRects[i].Contains(guiPos))
            {
                return true;
            }
        }

        return false;
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void Start()
    {
        ResolveReferences();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.bKey.wasPressedThisFrame || keyboard.tabKey.wasPressedThisFrame)
        {
            ToggleMenu();
        }
        else if (isMenuOpen && !BuildingPlacer.IsAnyPlacing && keyboard.escapeKey.wasPressedThisFrame)
        {
            isMenuOpen = false;
        }
    }

    private void OnDisable()
    {
        ActiveBarRects.Clear();
    }

    private void OnDestroy()
    {
        DestroyTex(ref _panelBgTex);
        DestroyTex(ref _goldBorderTex);
        DestroyTex(ref _tabBgTex);
        DestroyTex(ref _tabActiveBgTex);
        DestroyTex(ref _cardBgTex);
        DestroyTex(ref _cardSelectedBgTex);
        DestroyTex(ref _cardLockedBgTex);
        DestroyTex(ref _dimOverlayTex);
        DestroyTex(ref _tooltipBgTex);
        DestroyTex(ref _lockBadgeBgTex);
    }

    public void ToggleMenu()
    {
        isMenuOpen = !isMenuOpen;
    }

    private void ResolveReferences()
    {
        if (buildingPlacer == null)
        {
            buildingPlacer = FindAnyObjectByType<BuildingPlacer>();
        }

        if (stockpileInventory == null)
        {
            stockpileInventory = VillageStockpile.ResolveMainInventory();
        }

        // Remove legacy Farm Field from the Build Menu (replaced by House backyards, Bakery Mill, Pastures & Fishing).
        if (buildings != null)
        {
            for (int i = buildings.Count - 1; i >= 0; i--)
            {
                BuildingDefinition d = buildings[i];
                if (d == null) continue;
                string n = (d.buildingName ?? string.Empty).ToLowerInvariant();
                if (n.Contains("farm field") || d.name == "FarmField")
                {
                    buildings.RemoveAt(i);
                }
            }
        }
    }

    private void OnGUI()
    {
        if (buildings == null || buildings.Count == 0)
        {
            return;
        }

        if (stockpileInventory == null)
        {
            stockpileInventory = VillageStockpile.ResolveMainInventory();
        }

        EnsureStyles();
        ActiveBarRects.Clear();

        float bottomAnchorY = Screen.height - 14f;

        if (!isMenuOpen)
        {
            // Sleek compact bottom-center Build Menu pill when collapsed so viewport stays spacious.
            const float pillW = 178f;
            const float pillH = 38f;
            Rect pillBorder = new Rect((Screen.width - pillW) * 0.5f - 1f, bottomAnchorY - pillH - 1f, pillW + 2f, pillH + 2f);
            Rect pillRect = new Rect((Screen.width - pillW) * 0.5f, bottomAnchorY - pillH, pillW, pillH);
            ActiveBarRects.Add(pillBorder);

            GUI.DrawTexture(pillBorder, _goldBorderTex);
            if (GUI.Button(pillRect, "Build Menu  [B]", _toggleButtonStyle))
            {
                isMenuOpen = true;
            }

            DrawPlacementHint(pillRect.y - 8f);
            return;
        }

        // Expanded categorized medieval build menu.
        PopulateFilteredBuildings(activeTab);

        const float cardW = 122f;
        const float cardH = 120f;
        const float cardGap = 8f;
        const float padX = 12f;
        const float padTop = 10f;
        const float padBottom = 10f;
        const float tabRowH = 30f;
        const float tabContentGap = 10f;

        int itemCount = activeTab == MenuTab.Roads ? 2 : Mathf.Max(1, _filteredBuffer.Count);
        float cardsWidth = itemCount * cardW + (itemCount - 1) * cardGap;
        float minMenuWidth = 820f;
        float maxMenuWidth = Mathf.Max(360f, Screen.width - 32f);
        float panelW = Mathf.Clamp(Mathf.Max(minMenuWidth, cardsWidth + padX * 2f), 360f, maxMenuWidth);
        float panelH = padTop + tabRowH + tabContentGap + cardH + padBottom;

        float panelX = (Screen.width - panelW) * 0.5f;
        float panelY = bottomAnchorY - panelH;
        Rect panelRect = new Rect(panelX, panelY, panelW, panelH);
        Rect borderRect = new Rect(panelX - 1.5f, panelY - 1.5f, panelW + 3f, panelH + 3f);
        ActiveBarRects.Add(borderRect);

        // Outer gold trim + dark oak background.
        GUI.DrawTexture(borderRect, _goldBorderTex);
        GUI.Box(panelRect, GUIContent.none, _panelStyle);

        // 1. Category Tabs Row + Collapse button.
        const float closeBtnW = 54f;
        const float tabGap = 6f;
        float tabAreaW = panelW - padX * 2f - closeBtnW - tabGap;
        float tabW = (tabAreaW - tabGap * (TabOrder.Length - 1)) / TabOrder.Length;
        float tabY = panelY + padTop;

        for (int i = 0; i < TabOrder.Length; i++)
        {
            MenuTab tab = TabOrder[i];
            int countInTab = CountBuildingsInTab(tab);
            Rect tabRect = new Rect(panelX + padX + i * (tabW + tabGap), tabY, tabW, tabRowH);
            bool isActive = tab == activeTab;

            string tabLabel = $"{GetTabDisplayName(tab)} ({countInTab})";
            if (GUI.Button(tabRect, tabLabel, isActive ? _tabActiveStyle : _tabStyle))
            {
                activeTab = tab;
                PopulateFilteredBuildings(activeTab);
            }
        }

        Rect closeRect = new Rect(panelX + panelW - padX - closeBtnW, tabY, closeBtnW, tabRowH);
        if (GUI.Button(closeRect, "× [B]", _closeButtonStyle))
        {
            isMenuOpen = false;
        }

        // 2. Building Cards Row inside the active tab (or Roads brush cards when Roads tab is active).
        float cardsY = tabY + tabRowH + tabContentGap;

        if (activeTab == MenuTab.Roads)
        {
            DrawRoadsTabCards(panelX, panelW, cardsY, cardW, cardH, cardGap);
            DrawPlacementHint(panelY - 8f);
            return;
        }

        float totalCardsRowW = _filteredBuffer.Count * cardW + Mathf.Max(0, _filteredBuffer.Count - 1) * cardGap;
        float startX = panelX + (panelW - totalCardsRowW) * 0.5f;

        BuildingDefinition hoveredDef = null;
        Rect hoveredCardRect = default;
        Vector2 mouseGui = Event.current.mousePosition;

        for (int i = 0; i < _filteredBuffer.Count; i++)
        {
            BuildingDefinition def = _filteredBuffer[i];
            Rect cardRect = new Rect(startX + i * (cardW + cardGap), cardsY, cardW, cardH);

            bool isSelected = buildingPlacer != null && buildingPlacer.ActiveBuilding == def;
            bool isTechUnlocked = def.IsUnlocked();
            bool canAfford = def.CanAfford(stockpileInventory);
            bool isUsable = isTechUnlocked && canAfford;

            GUIStyle cardStyle = isSelected ? _cardSelectedStyle : (isUsable ? _cardStyle : _cardLockedStyle);
            if (GUI.Button(cardRect, GUIContent.none, cardStyle))
            {
                if (!isTechUnlocked)
                {
                    InventoryHUD.ShowStatusMessage($"{def.buildingName} is locked — {def.GetLockReason()}", 2.4f);
                }
                else if (buildingPlacer != null)
                {
                    if (isSelected)
                    {
                        buildingPlacer.CancelPlacement();
                    }
                    else if (canAfford)
                    {
                        buildingPlacer.BeginPlacement(def);
                    }
                    else
                    {
                        InventoryHUD.ShowStatusMessage($"Need {def.GetCostLabel()} to build {def.buildingName}!", 2.2f);
                    }
                }
            }

            // Card thumbnail icon (62x62 centered at top).
            Rect iconRect = new Rect(cardRect.x + (cardW - 62f) * 0.5f, cardRect.y + 8f, 62f, 62f);
            Color prevColor = GUI.color;
            if (!isUsable && !isSelected)
            {
                GUI.color = isTechUnlocked
                    ? new Color(0.55f, 0.55f, 0.55f, 0.65f)
                    : new Color(0.38f, 0.38f, 0.40f, 0.52f);
            }

            if (def.icon != null)
            {
                GUI.DrawTexture(iconRect, def.icon, ScaleMode.ScaleToFit, true);
            }
            else
            {
                GUI.DrawTexture(iconRect, _tabBgTex);
            }

            GUI.color = prevColor;

            // Building title.
            Color prevContent = GUI.contentColor;
            GUI.contentColor = isUsable || isSelected
                ? new Color(0.97f, 0.93f, 0.82f, 1f)
                : new Color(0.62f, 0.60f, 0.56f, 0.9f);
            GUI.Label(new Rect(cardRect.x + 4f, cardRect.y + 72f, cardW - 8f, 20f), def.buildingName, _cardTitleStyle);

            // Rich color-coded resource cost line (Wood / Stone / Iron).
            string costRich = BuildRichCostLine(def, compact: true);
            GUI.contentColor = Color.white;
            GUI.Label(new Rect(cardRect.x + 4f, cardRect.y + 94f, cardW - 8f, 20f), costRich, _cardCostStyle);
            GUI.contentColor = prevContent;

            // Subtle grey-out dim veil for unaffordable or tech-locked buildings.
            if (!isUsable && !isSelected)
            {
                GUI.DrawTexture(cardRect, _dimOverlayTex);
            }

            // Prominent LOCKED pill badge on tech-gated buildings.
            if (!isTechUnlocked)
            {
                Rect badgeRect = new Rect(cardRect.x + 14f, cardRect.y + 6f, cardW - 28f, 18f);
                GUI.DrawTexture(badgeRect, _lockBadgeBgTex);
                GUI.Label(badgeRect, "LOCKED", _lockBadgeStyle);
            }

            if (cardRect.Contains(mouseGui))
            {
                hoveredDef = def;
                hoveredCardRect = cardRect;
            }
        }

        // 3. Placement hint bar (or hover tooltip above hovered card).
        if (hoveredDef != null)
        {
            DrawHoverTooltip(hoveredDef, hoveredCardRect, panelY - 8f);
        }
        else
        {
            DrawPlacementHint(panelY - 8f);
        }
    }

    private void DrawHoverTooltip(BuildingDefinition def, Rect cardRect, float bottomY)
    {
        const float tipW = 310f;
        string desc = string.IsNullOrEmpty(def.description)
            ? GetFallbackDescription(def)
            : def.description;
        string stats = def.GetStatsSummary();
        string costDetail = BuildRichCostLine(def, compact: false);
        string lockReason = def.GetLockReason();
        bool isLocked = !string.IsNullOrEmpty(lockReason);

        float tipH = isLocked ? 124f : 104f;
        float tipX = Mathf.Clamp(cardRect.center.x - tipW * 0.5f, 16f, Screen.width - tipW - 16f);
        float tipY = bottomY - tipH;

        Rect borderRect = new Rect(tipX - 1f, tipY - 1f, tipW + 2f, tipH + 2f);
        Rect tipRect = new Rect(tipX, tipY, tipW, tipH);

        GUI.DrawTexture(borderRect, _goldBorderTex);
        GUI.DrawTexture(tipRect, _tooltipBgTex);

        float y = tipY + 7f;
        GUI.Label(new Rect(tipX + 10f, y, tipW - 20f, 20f), $"{def.buildingName}  <color=#B8A98A>({def.category})</color>", _tooltipTitleStyle);
        y += 22f;

        if (isLocked)
        {
            GUI.Label(new Rect(tipX + 10f, y, tipW - 20f, 19f), $"<color=#F07860>LOCKED  —  {lockReason}</color>", _tooltipStatStyle);
            y += 20f;
        }

        GUI.Label(new Rect(tipX + 10f, y, tipW - 20f, 30f), desc, _tooltipBodyStyle);
        y += 30f;

        GUI.Label(new Rect(tipX + 10f, y, tipW - 20f, 19f), stats, _tooltipStatStyle);
        y += 20f;

        GUI.Label(new Rect(tipX + 10f, y, tipW - 20f, 20f), $"Cost: {costDetail}", _tooltipStatStyle);
    }

    private void DrawPlacementHint(float bottomY)
    {
        if (buildingPlacer == null || !buildingPlacer.IsPlacing)
        {
            return;
        }

        const float hintW = 620f;
        const float hintH = 28f;
        Rect hintRect = new Rect((Screen.width - hintW) * 0.5f, bottomY - hintH, hintW, hintH);
        ActiveBarRects.Add(hintRect);

        GUI.Box(hintRect, GUIContent.none, _panelStyle);
        BuildingDefinition active = buildingPlacer.ActiveBuilding;
        string hintText;
        if (buildingPlacer.IsDraggingWall)
        {
            int valid = buildingPlacer.DragValidSegmentCount;
            int total = buildingPlacer.DragTotalSegmentCount;
            int wCost = valid * active.woodCost;
            int sCost = valid * active.stoneCost;
            int iCost = valid * active.ironCost;
            int pCost = valid * active.planksCost;
            int ingCost = valid * active.ironIngotCost;
            int csCost = valid * active.cutStoneCost;
            string costStr = $"{(wCost > 0 ? wCost + "W " : "")}{(sCost > 0 ? sCost + "S " : "")}{(iCost > 0 ? iCost + "I " : "")}{(pCost > 0 ? pCost + "P " : "")}{(ingCost > 0 ? ingCost + "Ing " : "")}{(csCost > 0 ? csCost + "CS" : "")}".Trim();
            hintText = $"Dragging {active.buildingName}: {valid}/{total} valid ({costStr})  |  Release Left-Click: Build  |  Right-Click / Esc: Cancel";
        }
        else if (active.category == BuildingCategory.Defense && active.prefab != null &&
                 active.prefab.GetComponent<DefensiveStructure>() != null &&
                 active.prefab.GetComponent<DefensiveStructure>().defenseType == DefenseType.Wall)
        {
            hintText = $"Placing {active.buildingName}  |  Click or Click-and-Drag Line  |  Scroll: Rotate  |  Right-Click / Esc: Cancel";
        }
        else
        {
            hintText = $"Placing {active.buildingName}  |  Left-Click: Place  |  Scroll: Rotate (15°)  |  R: 90°  |  Right-Click / Esc: Cancel";
        }
        GUI.Label(hintRect, hintText, _hintStyle);
    }

    private string BuildRichCostLine(BuildingDefinition def, bool compact)
    {
        _sb.Clear();
        AppendCostToken(ResourceType.Wood, def.woodCost, compact ? "W" : " Wood", "#E6B86A");
        AppendCostToken(ResourceType.Stone, def.stoneCost, compact ? "S" : " Stone", "#C4C9D0");
        AppendCostToken(ResourceType.Iron, def.ironCost, compact ? "I" : " Iron", "#8BB8D8");
        AppendCostToken(ResourceType.Planks, def.planksCost, compact ? "P" : " Planks", "#F2C97D");
        AppendCostToken(ResourceType.IronIngot, def.ironIngotCost, compact ? "Ing" : " Ingots", "#B8D4E8");
        AppendCostToken(ResourceType.CutStone, def.cutStoneCost, compact ? "CS" : " Cut Stone", "#DDE2E8");
        AppendCostToken(ResourceType.Gold, def.goldCost, compact ? "G" : " Gold", "#FFD966");
        return _sb.Length > 0 ? _sb.ToString() : "<color=#8FD694>Free</color>";
    }

    private void AppendCostToken(ResourceType type, int cost, string suffix, string affordableHex)
    {
        if (cost <= 0) return;
        if (_sb.Length > 0) _sb.Append("  ");

        bool hasEnough = VillageStockpile.Has(type, cost, stockpileInventory);
        string colorHex = hasEnough ? affordableHex : "#E05A4F";
        _sb.Append("<color=").Append(colorHex).Append(">").Append(cost).Append(suffix).Append("</color>");
    }

    private void PopulateFilteredBuildings(MenuTab tab)
    {
        _filteredBuffer.Clear();
        if (buildings == null) return;

        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingDefinition def = buildings[i];
            if (def != null && MapBuildingToTab(def) == tab)
            {
                _filteredBuffer.Add(def);
            }
        }
    }

    private void DrawRoadsTabCards(float panelX, float panelW, float cardsY, float cardW, float cardH, float cardGap)
    {
        DirtRoadSystem roadSys = DirtRoadSystem.EnsureInstance();
        bool isPainting = DirtRoadSystem.IsPaintingRoads;
        bool isStone = isPainting && roadSys != null && roadSys.ActiveBrushTier == RoadTier.Stone;
        bool isDirt = isPainting && !isStone;

        float totalW = 2f * cardW + cardGap;
        float startX = panelX + (panelW - totalW) * 0.5f;

        // Card 1: Dirt Path (Free, +15% Speed)
        Rect dirtRect = new Rect(startX, cardsY, cardW, cardH);
        if (GUI.Button(dirtRect, GUIContent.none, isDirt ? _cardSelectedStyle : _cardStyle))
        {
            if (isDirt)
            {
                roadSys?.SetRoadPaintMode(false);
            }
            else if (roadSys != null)
            {
                roadSys.SetBrushTier(RoadTier.Dirt);
                roadSys.SetRoadPaintMode(true);
            }
        }
        GUI.Label(new Rect(dirtRect.x + 6f, dirtRect.y + 18f, cardW - 12f, 24f), "Dirt Path", _cardTitleStyle);
        GUI.Label(new Rect(dirtRect.x + 6f, dirtRect.y + 46f, cardW - 12f, 22f), "+15% Speed", _tooltipStatStyle);
        GUI.Label(new Rect(dirtRect.x + 6f, dirtRect.y + 84f, cardW - 12f, 22f), "<color=#8CE68C>Free</color>", _cardCostStyle);

        // Card 2: Stone Path (1 Stone / 3m, +30% Speed)
        Rect stoneRect = new Rect(startX + cardW + cardGap, cardsY, cardW, cardH);
        if (GUI.Button(stoneRect, GUIContent.none, isStone ? _cardSelectedStyle : _cardStyle))
        {
            if (isStone)
            {
                roadSys?.SetRoadPaintMode(false);
            }
            else if (roadSys != null)
            {
                roadSys.SetBrushTier(RoadTier.Stone);
                roadSys.SetRoadPaintMode(true);
            }
        }
        GUI.Label(new Rect(stoneRect.x + 6f, stoneRect.y + 18f, cardW - 12f, 24f), "Stone Path", _cardTitleStyle);
        GUI.Label(new Rect(stoneRect.x + 6f, stoneRect.y + 46f, cardW - 12f, 22f), "+30% Speed", _tooltipStatStyle);
        GUI.Label(new Rect(stoneRect.x + 6f, stoneRect.y + 84f, cardW - 12f, 22f), "<color=#C8D4E6>1S / 3m</color>", _cardCostStyle);
    }

    private int CountBuildingsInTab(MenuTab tab)
    {
        if (tab == MenuTab.Roads) return 2;
        int count = 0;
        if (buildings == null) return 0;

        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] != null && MapBuildingToTab(buildings[i]) == tab)
            {
                count++;
            }
        }

        return count;
    }

    public static MenuTab MapBuildingToTab(BuildingDefinition def)
    {
        if (def == null) return MenuTab.Harvesting;

        switch (def.category)
        {
            case BuildingCategory.Housing:
            case BuildingCategory.Civic:
                return MenuTab.HousingCivic;
            case BuildingCategory.Harvesting:
                return MenuTab.Harvesting;
            case BuildingCategory.Food:
            case BuildingCategory.Storage:
                return MenuTab.FoodStorage;
            case BuildingCategory.Industry:
                return MenuTab.Industry;
            case BuildingCategory.Military:
                return MenuTab.Military;
            case BuildingCategory.Defense:
            case BuildingCategory.Infrastructure:
                return MenuTab.Defense;
        }

        // Auto-classify legacy BuildingCategory.Economy assets cleanly by building role.
        // Check storage/food BEFORE "house" so "Storage House" routes into Food & Storage!
        string n = (def.buildingName ?? string.Empty).ToLowerInvariant();
        if (n.Contains("storage") || n.Contains("storehouse") || n.Contains("granary") || n.Contains("farm") || n.Contains("pasture") || n.Contains("bakery") || n.Contains("mill"))
            return MenuTab.FoodStorage;
        if (n.Contains("sawpit") || n.Contains("stonecutter") || n.Contains("smelter") || n.Contains("blacksmith") || n.Contains("tailor") || n.Contains("tannery") || n.Contains("shieldmaker") || n.Contains("joiner") || n.Contains("armorer") || n.Contains("armory"))
            return MenuTab.Industry;
        if (n.Contains("tavern") || n.Contains("research") || n.Contains("trading") || n.Contains("house") || n.Contains("keep"))
            return MenuTab.HousingCivic;

        return MenuTab.Harvesting;
    }

    public static MenuTab MapCategoryToTab(BuildingCategory category)
    {
        switch (category)
        {
            case BuildingCategory.Housing:
            case BuildingCategory.Civic:
                return MenuTab.HousingCivic;
            case BuildingCategory.Harvesting:
                return MenuTab.Harvesting;
            case BuildingCategory.Food:
            case BuildingCategory.Storage:
                return MenuTab.FoodStorage;
            case BuildingCategory.Industry:
                return MenuTab.Industry;
            case BuildingCategory.Military:
                return MenuTab.Military;
            case BuildingCategory.Defense:
            case BuildingCategory.Infrastructure:
            default:
                return MenuTab.Defense;
        }
    }

    private static string GetTabDisplayName(MenuTab tab)
    {
        switch (tab)
        {
            case MenuTab.HousingCivic: return "Civic";
            case MenuTab.Harvesting:   return "Harvest";
            case MenuTab.FoodStorage:  return "Food";
            case MenuTab.Industry:     return "Industry";
            case MenuTab.Military:     return "Military";
            case MenuTab.Defense:      return "Defense";
            case MenuTab.Roads:        return "Roads";
            default: return tab.ToString();
        }
    }

    private static string GetFallbackDescription(BuildingDefinition def)
    {
        switch (def.category)
        {
            case BuildingCategory.Housing: return "Provides shelter and attracts new villagers each month.";
            case BuildingCategory.Economy: return "Local resource drop-off buffer near work sites.";
            case BuildingCategory.Storage: return "Expands long-term village resource storage.";
            case BuildingCategory.Military: return "Trains citizen villagers into skilled militia.";
            case BuildingCategory.Infrastructure: return "Spans across the river to create tactical choke points.";
            case BuildingCategory.Defense: return "Fortifies village approaches against enemy raiders.";
            default: return "Medieval village structure.";
        }
    }

    private void EnsureStyles()
    {
        if (_panelBgTex == null) _panelBgTex = MakeTex(new Color(0.10f, 0.08f, 0.06f, 0.90f));
        if (_goldBorderTex == null) _goldBorderTex = MakeTex(new Color(0.58f, 0.45f, 0.22f, 0.85f));
        if (_tabBgTex == null) _tabBgTex = MakeTex(new Color(0.17f, 0.14f, 0.11f, 0.92f));
        if (_tabActiveBgTex == null) _tabActiveBgTex = MakeTex(new Color(0.36f, 0.27f, 0.14f, 0.98f));
        if (_cardBgTex == null) _cardBgTex = MakeTex(new Color(0.15f, 0.12f, 0.10f, 0.95f));
        if (_cardSelectedBgTex == null) _cardSelectedBgTex = MakeTex(new Color(0.18f, 0.40f, 0.21f, 0.98f));
        if (_cardLockedBgTex == null) _cardLockedBgTex = MakeTex(new Color(0.12f, 0.11f, 0.10f, 0.78f));
        if (_dimOverlayTex == null) _dimOverlayTex = MakeTex(new Color(0.06f, 0.06f, 0.06f, 0.34f));
        if (_tooltipBgTex == null) _tooltipBgTex = MakeTex(new Color(0.09f, 0.07f, 0.05f, 0.96f));
        if (_lockBadgeBgTex == null) _lockBadgeBgTex = MakeTex(new Color(0.55f, 0.16f, 0.13f, 0.92f));

        if (_panelStyle == null)
        {
            _panelStyle = new GUIStyle(GUI.skin.box);
            _panelStyle.normal.background = _panelBgTex;
        }

        if (_borderStyle == null)
        {
            _borderStyle = new GUIStyle(GUI.skin.box);
            _borderStyle.normal.background = _goldBorderTex;
        }

        if (_toggleButtonStyle == null)
        {
            _toggleButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _toggleButtonStyle.normal.background = _panelBgTex;
            _toggleButtonStyle.hover.background = _tabActiveBgTex;
            _toggleButtonStyle.normal.textColor = new Color(0.96f, 0.88f, 0.68f, 1f);
            _toggleButtonStyle.hover.textColor = Color.white;
        }

        if (_tabStyle == null)
        {
            _tabStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _tabStyle.normal.background = _tabBgTex;
            _tabStyle.hover.background = _cardBgTex;
            _tabStyle.normal.textColor = new Color(0.84f, 0.79f, 0.68f, 1f);
            _tabStyle.hover.textColor = new Color(0.98f, 0.94f, 0.84f, 1f);
        }

        if (_tabActiveStyle == null)
        {
            _tabActiveStyle = new GUIStyle(_tabStyle);
            _tabActiveStyle.normal.background = _tabActiveBgTex;
            _tabActiveStyle.hover.background = _tabActiveBgTex;
            _tabActiveStyle.normal.textColor = new Color(1.0f, 0.93f, 0.72f, 1f);
        }

        if (_closeButtonStyle == null)
        {
            _closeButtonStyle = new GUIStyle(_tabStyle) { fontSize = 12 };
            _closeButtonStyle.normal.textColor = new Color(0.92f, 0.65f, 0.56f, 1f);
        }

        if (_cardStyle == null)
        {
            _cardStyle = new GUIStyle(GUI.skin.button);
            _cardStyle.normal.background = _cardBgTex;
            _cardStyle.hover.background = _tabActiveBgTex;
            _cardStyle.active.background = _tabActiveBgTex;
        }

        if (_cardSelectedStyle == null)
        {
            _cardSelectedStyle = new GUIStyle(_cardStyle);
            _cardSelectedStyle.normal.background = _cardSelectedBgTex;
            _cardSelectedStyle.hover.background = _cardSelectedBgTex;
        }

        if (_cardLockedStyle == null)
        {
            _cardLockedStyle = new GUIStyle(_cardStyle);
            _cardLockedStyle.normal.background = _cardLockedBgTex;
            _cardLockedStyle.hover.background = _cardLockedBgTex;
        }

        if (_cardTitleStyle == null)
        {
            _cardTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip
            };
            _cardTitleStyle.normal.textColor = new Color(0.97f, 0.93f, 0.82f, 1f);
        }

        if (_cardCostStyle == null)
        {
            _cardCostStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
        }

        if (_hintStyle == null)
        {
            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _hintStyle.normal.textColor = new Color(0.95f, 0.91f, 0.78f, 1f);
        }

        if (_tooltipTitleStyle == null)
        {
            _tooltipTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                richText = true
            };
            _tooltipTitleStyle.normal.textColor = new Color(1.0f, 0.90f, 0.62f, 1f);
        }

        if (_tooltipBodyStyle == null)
        {
            _tooltipBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true
            };
            _tooltipBodyStyle.normal.textColor = new Color(0.88f, 0.86f, 0.80f, 1f);
        }

        if (_tooltipStatStyle == null)
        {
            _tooltipStatStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                richText = true
            };
            _tooltipStatStyle.normal.textColor = new Color(0.76f, 0.90f, 0.74f, 1f);
        }

        if (_lockBadgeStyle == null)
        {
            _lockBadgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _lockBadgeStyle.normal.textColor = new Color(1.0f, 0.92f, 0.78f, 1f);
        }
    }

    private static Texture2D MakeTex(Color color)
    {
        Texture2D tex = new Texture2D(1, 1);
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
