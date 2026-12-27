using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Event-driven top-left HUD displaying the village stockpile (Wood, Stone, Food),
/// selected villager inventory + per-skill progression, selected landmark/StorageNode
/// details with an Upgrade button, and temporary status alerts (e.g., "Storage full!").
/// </summary>
public class InventoryHUD : MonoBehaviour
{
    private static readonly List<Rect> ActiveHudRects = new List<Rect>(4);
    private static readonly SkillType[] CivilianSkills =
    {
        SkillType.Woodcutting,
        SkillType.Mining,
        SkillType.Farming,
        SkillType.Building,
        SkillType.Crafting
    };

    private static readonly SkillType[] MilitarySkills =
    {
        SkillType.Combat,
        SkillType.Archery,
        SkillType.Riding
    };

    private static string _statusMessage = string.Empty;
    private static float _statusExpiresAt = 0f;

    [Header("References")]
    public Inventory stockpileInventory;
    public RTSUnitSelector unitSelector;

    private int _wood;
    private int _stone;
    private int _iron;
    private int _food;
    private int _gold;

    private RTSVillager _selectedVillager;
    private Inventory _selectedVillagerInventory;
    private VillagerSkills _selectedVillagerSkills;
    private Health _selectedVillagerHealth;
    private VillagerCombatStats _selectedVillagerCombatStats;
    private string _selectedVillagerHeader = string.Empty;
    private string _selectedVillagerCombatLine = string.Empty;
    private string _selectedVillagerCivSkillsLine = string.Empty;
    private string _selectedVillagerMilSkillsLine = string.Empty;

    private readonly List<RTSVillager> _groupSelection = new List<RTSVillager>(16);
    private string _groupHeaderLine = string.Empty;
    private string _groupBreakdownLine = string.Empty;
    private float _groupAvgHealth = 1f;
    private float _groupNextRefreshTime;

    private LandmarkInfo _selectedLandmark;
    private EntityLevel _selectedLandmarkLevel;
    private Inventory _selectedLandmarkInventory;
    private StorageNode _selectedLandmarkStorage;
    private HouseBuilding _selectedLandmarkHouse;
    private MilitaryTrainingBuilding _selectedLandmarkTraining;
    private DefensiveStructure _selectedLandmarkDefense;
    private ResearchHallBuilding _selectedLandmarkResearchHall;
    private BlacksmithProduction _selectedLandmarkBlacksmith;
    private SmelterBuilding _selectedLandmarkSmelter;
    private ConstructionSite _selectedLandmarkConstruction;

    private int _currentMonth = 1;
    private int _currentDay = 1;
    private int _currentPop = 0;
    private int _housingCap = 0;

    private GUIStyle _boxStyle;
    private GUIStyle _labelStyle;
    private GUIStyle _subLabelStyle;
    private GUIStyle _skillsLabelStyle;
    private GUIStyle _statusLabelStyle;
    private GUIStyle _buttonStyle;
    private Texture2D _bgTexture;
    private Texture2D _hpBgTexture;
    private Texture2D _hpGreenTexture;
    private Texture2D _hpAmberTexture;
    private Texture2D _hpRedTexture;
    private readonly StringBuilder _sb = new StringBuilder(160);

    public static void ShowStatusMessage(string message, float durationSeconds = 3f)
    {
        _statusMessage = message ?? string.Empty;
        _statusExpiresAt = Time.unscaledTime + Mathf.Max(0.5f, durationSeconds);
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

    private void OnEnable()
    {
        ResolveReferences();
        BindStockpile();
        BindSelector();
        BindTimeAndImmigration();
    }

    private void Start()
    {
        if (stockpileInventory == null || unitSelector == null)
        {
            ResolveReferences();
            BindStockpile();
            BindSelector();
        }

        BindTimeAndImmigration();
    }

    private void OnDisable()
    {
        UnbindStockpile();
        UnbindSelector();
        UnbindTimeAndImmigration();
        UnbindSelectedVillager();
        UnbindSelectedLandmark();
        ActiveHudRects.Clear();
    }

    private void OnDestroy()
    {
        if (_bgTexture != null) Destroy(_bgTexture);
        if (_hpBgTexture != null) Destroy(_hpBgTexture);
        if (_hpGreenTexture != null) Destroy(_hpGreenTexture);
        if (_hpAmberTexture != null) Destroy(_hpAmberTexture);
        if (_hpRedTexture != null) Destroy(_hpRedTexture);
    }

    private void ResolveReferences()
    {
        if (stockpileInventory == null)
        {
            GameObject wp = GameObject.Find("Woodpile");
            if (wp != null)
            {
                stockpileInventory = wp.GetComponent<Inventory>();
            }
        }

        if (unitSelector == null)
        {
            unitSelector = FindFirstObjectByType<RTSUnitSelector>();
        }
    }

    private void BindStockpile()
    {
        if (stockpileInventory == null)
        {
            return;
        }

        stockpileInventory.OnInventoryChanged -= HandleStockpileChanged;
        stockpileInventory.OnInventoryChanged += HandleStockpileChanged;

        _wood = stockpileInventory.GetAmount(ResourceType.Wood);
        _stone = stockpileInventory.GetAmount(ResourceType.Stone);
        _iron = stockpileInventory.GetAmount(ResourceType.Iron);
        _food = stockpileInventory.GetAmount(ResourceType.Food);
        _gold = stockpileInventory.GetAmount(ResourceType.Gold);
    }

    private void UnbindStockpile()
    {
        if (stockpileInventory != null)
        {
            stockpileInventory.OnInventoryChanged -= HandleStockpileChanged;
        }
    }

    private void BindSelector()
    {
        if (unitSelector == null)
        {
            return;
        }

        unitSelector.OnSelectionChanged -= HandleSelectionChanged;
        unitSelector.OnSelectionChanged += HandleSelectionChanged;

        unitSelector.OnLandmarkSelected -= HandleLandmarkSelected;
        unitSelector.OnLandmarkSelected += HandleLandmarkSelected;

        HandleSelectionChanged(unitSelector.SelectedUnits);
        HandleLandmarkSelected(unitSelector.SelectedLandmark);
    }

    private void UnbindSelector()
    {
        if (unitSelector != null)
        {
            unitSelector.OnSelectionChanged -= HandleSelectionChanged;
            unitSelector.OnLandmarkSelected -= HandleLandmarkSelected;
        }
    }

    private void UnbindSelectedVillager()
    {
        if (_selectedVillager != null)
        {
            _selectedVillager.OnActiveSkillChanged -= HandleSelectedVillagerActiveSkillChanged;
            _selectedVillager.OnStatusChanged -= HandleSelectedVillagerStatusChanged;
        }

        if (_selectedVillagerInventory != null)
        {
            _selectedVillagerInventory.OnInventoryChanged -= HandleSelectedVillagerInventoryChanged;
            _selectedVillagerInventory = null;
        }

        if (_selectedVillagerSkills != null)
        {
            _selectedVillagerSkills.OnSkillLevelChanged -= HandleSelectedVillagerSkillLevelChanged;
            _selectedVillagerSkills.OnSkillXpChanged -= HandleSelectedVillagerSkillXpChanged;
            _selectedVillagerSkills = null;
        }

        if (_selectedVillagerHealth != null)
        {
            _selectedVillagerHealth.OnHealthChanged -= HandleSelectedVillagerHealthChanged;
            _selectedVillagerHealth = null;
        }

        if (_selectedVillagerCombatStats != null)
        {
            _selectedVillagerCombatStats.OnStatsChanged -= HandleSelectedVillagerCombatStatsChanged;
            _selectedVillagerCombatStats = null;
        }

        _selectedVillager = null;
        _selectedVillagerHeader = string.Empty;
        _selectedVillagerCombatLine = string.Empty;
        _selectedVillagerCivSkillsLine = string.Empty;
        _selectedVillagerMilSkillsLine = string.Empty;
    }

    private void UnbindSelectedLandmark()
    {
        if (_selectedLandmarkLevel != null)
        {
            _selectedLandmarkLevel.OnLevelChanged -= HandleSelectedLandmarkLevelChanged;
            _selectedLandmarkLevel = null;
        }

        if (_selectedLandmarkInventory != null)
        {
            _selectedLandmarkInventory.OnInventoryChanged -= HandleSelectedLandmarkInventoryChanged;
            _selectedLandmarkInventory = null;
        }

        _selectedLandmarkStorage = null;
        _selectedLandmarkHouse = null;
        _selectedLandmarkTraining = null;
        _selectedLandmarkDefense = null;
        _selectedLandmarkResearchHall = null;
        _selectedLandmarkBlacksmith = null;
        _selectedLandmarkSmelter = null;
        _selectedLandmarkConstruction = null;
        _selectedLandmark = null;
    }

    private void BindTimeAndImmigration()
    {
        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindFirstObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.OnDayChanged -= HandleDayChanged;
            tm.OnDayChanged += HandleDayChanged;
            _currentMonth = tm.currentMonth;
            _currentDay = tm.currentDay;
        }

        ImmigrationManager imm = ImmigrationManager.Instance != null ? ImmigrationManager.Instance : FindFirstObjectByType<ImmigrationManager>();
        if (imm != null)
        {
            imm.OnPopulationOrHousingChanged -= HandlePopOrHousingChanged;
            imm.OnPopulationOrHousingChanged += HandlePopOrHousingChanged;
            _currentPop = imm.CurrentPopulation;
            _housingCap = imm.TotalHousingCapacity;
        }
    }

    private void UnbindTimeAndImmigration()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
        }

        if (ImmigrationManager.Instance != null)
        {
            ImmigrationManager.Instance.OnPopulationOrHousingChanged -= HandlePopOrHousingChanged;
        }
    }

    private void HandleDayChanged(int month, int day)
    {
        _currentMonth = month;
        _currentDay = day;
    }

    private void HandlePopOrHousingChanged()
    {
        ImmigrationManager imm = ImmigrationManager.Instance;
        if (imm != null)
        {
            _currentPop = imm.CurrentPopulation;
            _housingCap = imm.TotalHousingCapacity;
        }
    }

    private void HandleStockpileChanged(ResourceType type, int newAmount)
    {
        switch (type)
        {
            case ResourceType.Wood:
                _wood = newAmount;
                break;
            case ResourceType.Stone:
                _stone = newAmount;
                break;
            case ResourceType.Iron:
                _iron = newAmount;
                break;
            case ResourceType.Food:
                _food = newAmount;
                break;
            case ResourceType.Gold:
                _gold = newAmount;
                break;
        }
    }

    private void HandleSelectionChanged(IReadOnlyList<RTSVillager> selectedUnits)
    {
        UnbindSelectedVillager();

        _groupSelection.Clear();
        if (selectedUnits != null && selectedUnits.Count > 1)
        {
            for (int i = 0; i < selectedUnits.Count; i++)
            {
                if (selectedUnits[i] != null) _groupSelection.Add(selectedUnits[i]);
            }
        }
        RebuildGroupSummary();

        if (selectedUnits == null || selectedUnits.Count != 1 || selectedUnits[0] == null)
        {
            return;
        }

        _selectedVillager = selectedUnits[0];
        _selectedVillagerInventory = _selectedVillager.GetComponent<Inventory>();
        _selectedVillagerSkills = _selectedVillager.GetComponent<VillagerSkills>();
        _selectedVillagerHealth = _selectedVillager.GetComponent<Health>();
        _selectedVillagerCombatStats = _selectedVillager.GetComponent<VillagerCombatStats>();

        _selectedVillager.OnActiveSkillChanged += HandleSelectedVillagerActiveSkillChanged;
        _selectedVillager.OnStatusChanged += HandleSelectedVillagerStatusChanged;

        if (_selectedVillagerInventory != null)
        {
            _selectedVillagerInventory.OnInventoryChanged += HandleSelectedVillagerInventoryChanged;
        }

        if (_selectedVillagerSkills != null)
        {
            _selectedVillagerSkills.OnSkillLevelChanged += HandleSelectedVillagerSkillLevelChanged;
            _selectedVillagerSkills.OnSkillXpChanged += HandleSelectedVillagerSkillXpChanged;
        }

        if (_selectedVillagerHealth != null)
        {
            _selectedVillagerHealth.OnHealthChanged += HandleSelectedVillagerHealthChanged;
        }

        if (_selectedVillagerCombatStats != null)
        {
            _selectedVillagerCombatStats.OnStatsChanged += HandleSelectedVillagerCombatStatsChanged;
        }

        RebuildSelectedVillagerText();
    }

    private void HandleLandmarkSelected(LandmarkInfo landmark)
    {
        UnbindSelectedLandmark();

        if (landmark == null)
        {
            return;
        }

        _selectedLandmark = landmark;
        _selectedLandmarkLevel = landmark.GetComponent<EntityLevel>();
        _selectedLandmarkInventory = landmark.GetComponent<Inventory>();
        _selectedLandmarkStorage = landmark.GetComponent<StorageNode>();
        _selectedLandmarkHouse = landmark.GetComponent<HouseBuilding>();
        _selectedLandmarkTraining = landmark.GetComponent<MilitaryTrainingBuilding>();
        _selectedLandmarkDefense = landmark.GetComponent<DefensiveStructure>();
        _selectedLandmarkResearchHall = landmark.GetComponent<ResearchHallBuilding>();
        _selectedLandmarkBlacksmith = landmark.GetComponent<BlacksmithProduction>();
        _selectedLandmarkSmelter = landmark.GetComponent<SmelterBuilding>();
        _selectedLandmarkConstruction = landmark.GetComponent<ConstructionSite>();

        if (_selectedLandmarkLevel != null)
        {
            _selectedLandmarkLevel.OnLevelChanged += HandleSelectedLandmarkLevelChanged;
        }

        if (_selectedLandmarkInventory != null)
        {
            _selectedLandmarkInventory.OnInventoryChanged += HandleSelectedLandmarkInventoryChanged;
        }
    }

    private void HandleSelectedVillagerInventoryChanged(ResourceType type, int newAmount)
    {
        RebuildSelectedVillagerText();
    }

    private void HandleSelectedVillagerSkillLevelChanged(SkillType skill, int newLevel)
    {
        RebuildSelectedVillagerText();
    }

    private void HandleSelectedVillagerSkillXpChanged(SkillType skill, VillagerSkills.SkillProgress progress)
    {
        RebuildSelectedVillagerText();
    }

    private void HandleSelectedVillagerActiveSkillChanged(SkillType? activeSkill)
    {
        RebuildSelectedVillagerText();
    }

    private void HandleSelectedVillagerStatusChanged()
    {
        RebuildSelectedVillagerText();
    }

    private void HandleSelectedVillagerHealthChanged(int currentHp, int maxHp)
    {
        RebuildSelectedVillagerText();
    }

    private void HandleSelectedVillagerCombatStatsChanged()
    {
        RebuildSelectedVillagerText();
    }

    private void HandleSelectedLandmarkLevelChanged(int newLevel)
    {
    }

    private void HandleSelectedLandmarkInventoryChanged(ResourceType type, int newAmount)
    {
    }

    private void RebuildGroupSummary()
    {
        _groupNextRefreshTime = Time.unscaledTime + 0.5f;

        for (int i = _groupSelection.Count - 1; i >= 0; i--)
        {
            RTSVillager v = _groupSelection[i];
            if (v == null || !v.IsAlive || !v.gameObject.activeInHierarchy)
            {
                _groupSelection.RemoveAt(i);
            }
        }

        if (_groupSelection.Count <= 1)
        {
            _groupHeaderLine = string.Empty;
            _groupBreakdownLine = string.Empty;
            return;
        }

        Dictionary<string, int> counts = new Dictionary<string, int>();
        List<string> order = new List<string>();
        int idle = 0;
        int mustered = 0;
        int mounted = 0;
        float hpSum = 0f;

        for (int i = 0; i < _groupSelection.Count; i++)
        {
            RTSVillager v = _groupSelection[i];
            string key = v.CommittedBranch != MilitaryBranch.None
                ? (v.IsMounted ? $"Mounted {v.CommittedBranch}" : v.CommittedBranch.ToString())
                : "Villager";
            if (!counts.ContainsKey(key))
            {
                counts[key] = 0;
                order.Add(key);
            }
            counts[key]++;

            if (v.CurrentState == RTSVillager.VillagerState.Idle) idle++;
            if (v.IsMustered) mustered++;
            if (v.IsMounted) mounted++;
            hpSum += v.health != null ? v.health.NormalizedHealth : 1f;
        }

        _groupAvgHealth = hpSum / _groupSelection.Count;

        _sb.Clear();
        _sb.Append("Selected: ").Append(_groupSelection.Count).Append(" units");
        if (idle > 0) _sb.Append("  |  Idle: ").Append(idle);
        if (mustered > 0) _sb.Append("  |  Mustered: ").Append(mustered);
        if (mounted > 0) _sb.Append("  |  Mounted: ").Append(mounted);
        _groupHeaderLine = _sb.ToString();

        _sb.Clear();
        _sb.Append("Avg HP ").Append(Mathf.RoundToInt(_groupAvgHealth * 100f)).Append("%  |  ");
        for (int i = 0; i < order.Count; i++)
        {
            if (i > 0) _sb.Append(", ");
            _sb.Append(counts[order[i]]).Append("x ").Append(order[i]);
        }
        _groupBreakdownLine = _sb.ToString();
    }

    private void RebuildSelectedVillagerText()
    {
        if (_selectedVillager == null)
        {
            _selectedVillagerHeader = string.Empty;
            _selectedVillagerCombatLine = string.Empty;
            _selectedVillagerCivSkillsLine = string.Empty;
            _selectedVillagerMilSkillsLine = string.Empty;
            return;
        }

        _sb.Clear();
        _sb.Append("Selected: ").Append(_selectedVillager.name)
            .Append(" [").Append(_selectedVillager.GetCombatRank()).Append("]")
            .Append("  |  Carrying: ");

        if (_selectedVillagerInventory == null)
        {
            _sb.Append("None");
        }
        else
        {
            int cap = _selectedVillagerInventory.maxCapacity;
            if (_selectedVillagerInventory.TotalItems == 0)
            {
                _sb.Append("None");
                if (cap > 0)
                {
                    _sb.Append(" (0/").Append(cap).Append(')');
                }
            }
            else
            {
                bool first = true;
                AppendResourceCount(ResourceType.Wood, cap, ref first);
                AppendResourceCount(ResourceType.Stone, cap, ref first);
                AppendResourceCount(ResourceType.Iron, cap, ref first);
                AppendResourceCount(ResourceType.Food, cap, ref first);
                AppendResourceCount(ResourceType.Gold, cap, ref first);
                AppendResourceCount(ResourceType.Sword, cap, ref first);
                AppendResourceCount(ResourceType.Bow, cap, ref first);
                AppendResourceCount(ResourceType.Spear, cap, ref first);
                AppendResourceCount(ResourceType.Crossbow, cap, ref first);
            }
        }

        _sb.Append("  |  Status: ").Append(_selectedVillager.GetStatusLabel());
        _selectedVillagerHeader = _sb.ToString();

        _sb.Clear();
        if (_selectedVillagerHealth != null)
        {
            _sb.Append("HP: ").Append(_selectedVillagerHealth.currentHealth)
                .Append('/').Append(_selectedVillagerHealth.maxHealth);
        }

        if (_selectedVillagerCombatStats != null)
        {
            if (_sb.Length > 0) _sb.Append("  |  ");
            string roleDisplay = _selectedVillager.CommittedBranch != MilitaryBranch.None
                ? $"{_selectedVillager.CommittedBranch} (Locked)"
                : _selectedVillagerCombatStats.GetRoleLabel();
            if (_selectedVillager.IsMounted && !roleDisplay.Contains("Mounted"))
            {
                roleDisplay += " [Mounted]";
            }
            _sb.Append("Branch: ").Append(roleDisplay)
                .Append("  |  ATK: ").Append(_selectedVillagerCombatStats.EffectiveAttack);
            if (_selectedVillagerCombatStats.ArmorPenetration > 0)
            {
                _sb.Append(" (AP ").Append(_selectedVillagerCombatStats.ArmorPenetration).Append(')');
            }
            _sb.Append("  |  DEF: ").Append(_selectedVillagerCombatStats.EffectiveDefense)
                .Append("  |  RNG: ").Append(_selectedVillagerCombatStats.AttackRange.ToString("0.0")).Append('m');

            int highGroundPct = CombatMath.GetHighGroundBonusPercent(_selectedVillager.transform.position);
            if (highGroundPct >= 5)
            {
                _sb.Append("  |  <color=#FFD966>High Ground (+").Append(highGroundPct).Append("%)</color>");
            }
        }

        _selectedVillagerCombatLine = _sb.ToString();
        _selectedVillagerCivSkillsLine = BuildSkillRow("Work: ", CivilianSkills);
        _selectedVillagerMilSkillsLine = BuildSkillRow("Combat: ", MilitarySkills);
    }

    private string BuildSkillRow(string prefix, SkillType[] skills)
    {
        _sb.Clear();
        if (_selectedVillagerSkills == null)
        {
            return string.Empty;
        }

        _sb.Append(prefix);
        SkillType? activeSkill = _selectedVillager.ActiveSkill;
        for (int i = 0; i < skills.Length; i++)
        {
            if (i > 0)
            {
                _sb.Append("  |  ");
            }

            SkillType skill = skills[i];
            VillagerSkills.SkillProgress prog = _selectedVillagerSkills.GetProgress(skill);
            bool isActive = activeSkill.HasValue && activeSkill.Value == skill;

            if (isActive)
            {
                _sb.Append("<color=#FFD966><b>*");
            }

            string label = skill == SkillType.Combat ? "Melee" : skill.ToString();
            _sb.Append(label).Append(": Lv. ").Append(prog.level);

            if (isActive || prog.currentXp > 0 || prog.IsMaxLevel)
            {
                if (prog.IsMaxLevel)
                {
                    _sb.Append(" (MAX)");
                }
                else
                {
                    _sb.Append(" (").Append(prog.currentXp).Append('/').Append(prog.xpToNextLevel).Append(" XP)");
                }
            }

            if (isActive)
            {
                _sb.Append("</b></color>");
            }
        }

        return _sb.ToString();
    }

    private void AppendResourceCount(ResourceType type, int capacity, ref bool first)
    {
        int amount = _selectedVillagerInventory.GetAmount(type);
        if (amount <= 0)
        {
            return;
        }

        if (!first)
        {
            _sb.Append(", ");
        }

        _sb.Append(type).Append(" (").Append(amount);
        if (capacity > 0)
        {
            _sb.Append('/').Append(capacity);
        }

        _sb.Append(')');
        first = false;
    }

    private string BuildStorageStockSummary(Inventory inv, StorageNode node)
    {
        if (inv == null)
        {
            return "Stock: 0";
        }

        _sb.Clear();
        int maxCap = inv.maxCapacity;

        if (node != null && node.acceptedResources != null && node.acceptedResources.Length == 1)
        {
            ResourceType single = node.acceptedResources[0];
            int count = inv.GetAmount(single);
            _sb.Append(single).Append(": ").Append(count);
            if (maxCap > 0)
            {
                _sb.Append('/').Append(maxCap);
            }

            return _sb.ToString();
        }

        bool any = false;
        foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
        {
            int count = inv.GetAmount(res);
            if (count > 0 || (node != null && node.Accepts(res)))
            {
                if (any)
                {
                    _sb.Append(", ");
                }

                _sb.Append(res).Append(": ").Append(count);
                any = true;
            }
        }

        if (!any)
        {
            _sb.Append("Empty");
        }

        if (maxCap > 0)
        {
            _sb.Append("  (").Append(inv.TotalItems).Append('/').Append(maxCap).Append(')');
        }

        return _sb.ToString();
    }

    private void OnGUI()
    {
        EnsureStyles();
        ActiveHudRects.Clear();

        // Top-left village stockpile panel (Wood, Stone, Iron, Food + daily upkeep).
        VillageFoodManager foodMgr = VillageFoodManager.Instance;
        int displayedFood = foodMgr != null ? foodMgr.GetTotalVillageFood() : _food;
        int dailyDemand = foodMgr != null ? foodMgr.GetDailyFoodDemand() : 0;
        bool starving = foodMgr != null && foodMgr.IsStarving;

        Rect stockpileRect = new Rect(16f, 16f, 180f, 142f);
        ActiveHudRects.Add(stockpileRect);

        GUI.Box(stockpileRect, GUIContent.none, _boxStyle);
        GUI.Label(new Rect(28f, 22f, 156f, 24f), $"Wood:  {_wood}", _labelStyle);
        GUI.Label(new Rect(28f, 46f, 156f, 24f), $"Stone: {_stone}", _labelStyle);
        GUI.Label(new Rect(28f, 70f, 156f, 24f), $"Iron:  {_iron}", _labelStyle);

        Color prevFoodColor = GUI.contentColor;
        string foodText = starving
            ? $"Food:  {displayedFood} (!)"
            : (dailyDemand > 0 ? $"Food:  {displayedFood} (-{dailyDemand}/d)" : $"Food:  {displayedFood}");
        if (starving)
        {
            GUI.contentColor = new Color(1.0f, 0.36f, 0.32f, 1f);
        }
        else if (dailyDemand > 0 && displayedFood < dailyDemand * 2)
        {
            GUI.contentColor = new Color(1.0f, 0.78f, 0.30f, 1f);
        }

        GUI.Label(new Rect(28f, 94f, 162f, 24f), foodText, _labelStyle);
        GUI.contentColor = new Color(1.0f, 0.85f, 0.34f, 1f);
        GUI.Label(new Rect(28f, 118f, 156f, 24f), $"Gold:  {_gold}", _labelStyle);
        GUI.contentColor = prevFoodColor;

        // Population, Calendar, Militia Muster & Raid panel right next to stockpile.
        MusterManager muster = MusterManager.Instance;
        RaidManager raidMgr = RaidManager.Instance;
        float statusPanelW = 250f;
        if (muster != null) statusPanelW += 110f;
        if (raidMgr != null) statusPanelW += 108f;

        Rect statusPanelRect = new Rect(204f, 16f, statusPanelW, 118f);
        ActiveHudRects.Add(statusPanelRect);
        GUI.Box(statusPanelRect, GUIContent.none, _boxStyle);

        string popHeader = $"Pop:   {_currentPop} / {_housingCap}";
        if (raidMgr != null && raidMgr.ActiveRaiderCount > 0)
        {
            popHeader += $"   |   Raiders: {raidMgr.ActiveRaiderCount}";
        }

        GUI.Label(new Rect(216f, 22f, statusPanelW - 24f, 24f), popHeader, _labelStyle);

        TimeManager tm = TimeManager.Instance;
        string clockSuffix = tm != null ? $"  |  {tm.GetFormattedClock()} ({tm.GetPhaseLabel()})" : string.Empty;
        GUI.Label(new Rect(216f, 48f, statusPanelW - 24f, 24f), $"M{_currentMonth} D{_currentDay}{clockSuffix}", _subLabelStyle);

        float btnX = 216f;
        if (tm != null)
        {
            string speedLabel = $"Speed: {tm.GetSpeedLabel()}";
            if (GUI.Button(new Rect(btnX, 78f, 106f, 28f), speedLabel, _buttonStyle))
            {
                tm.CycleSpeed();
            }

            btnX += 112f;
        }

        ImmigrationManager imm = ImmigrationManager.Instance;
        if (imm != null)
        {
            if (GUI.Button(new Rect(btnX, 78f, 94f, 28f), "+Join (I)", _buttonStyle))
            {
                imm.DebugSpawnImmigrant();
            }

            btnX += 100f;
        }

        if (muster != null)
        {
            bool hasMustered = muster.HasAnyMusteredUnits;
            string musterLabel = MusterManager.IsAwaitingMusterTarget
                ? "Cancel (Esc)"
                : (hasMustered ? "Stand Down" : "Muster (M)");

            if (GUI.Button(new Rect(btnX, 78f, 108f, 28f), musterLabel, _buttonStyle))
            {
                if (MusterManager.IsAwaitingMusterTarget)
                {
                    muster.CancelMusterTargeting();
                }
                else if (hasMustered)
                {
                    muster.StandDownAll();
                }
                else
                {
                    muster.BeginMusterTargeting();
                }
            }

            btnX += 114f;
        }

        if (raidMgr != null)
        {
            Color prevContent = GUI.contentColor;
            GUI.contentColor = new Color(1.0f, 0.52f, 0.45f, 1f);
            if (GUI.Button(new Rect(btnX, 78f, 98f, 28f), "Raid! (F8)", _buttonStyle))
            {
                raidMgr.SpawnRaiderWave();
            }

            GUI.contentColor = prevContent;
        }

        // Top-right compact Save (F5) / Load (F9) buttons.
        SaveGameManager saveMgr = SaveGameManager.Instance;
        if (saveMgr != null)
        {
            const float btnW = 92f;
            const float btnH = 30f;
            const float gap = 8f;
            const float pad = 8f;
            float panelW = btnW * 2f + gap + pad * 2f;
            float panelH = btnH + pad * 2f;
            Rect savePanelRect = new Rect(Screen.width - panelW - 16f, 16f, panelW, panelH);
            ActiveHudRects.Add(savePanelRect);

            GUI.Box(savePanelRect, GUIContent.none, _boxStyle);

            if (GUI.Button(new Rect(savePanelRect.x + pad, savePanelRect.y + pad, btnW, btnH), "Save (F5)", _buttonStyle))
            {
                saveMgr.SaveGame();
            }

            bool prevEnabled = GUI.enabled;
            GUI.enabled = saveMgr.HasSaveFile();
            if (GUI.Button(new Rect(savePanelRect.x + pad + btnW + gap, savePanelRect.y + pad, btnW, btnH), "Load (F9)", _buttonStyle))
            {
                saveMgr.LoadGame();
            }

            GUI.enabled = prevEnabled;
        }

        // Top-center temporary status alert (e.g., "Storage full!", "Game saved!").
        if (!string.IsNullOrEmpty(_statusMessage) && Time.unscaledTime < _statusExpiresAt)
        {
            const float statusWidth = 420f;
            const float statusHeight = 32f;
            Rect statusRect = new Rect((Screen.width - statusWidth) * 0.5f, 16f, statusWidth, statusHeight);
            GUI.Box(statusRect, GUIContent.none, _boxStyle);
            GUI.Label(statusRect, _statusMessage, _statusLabelStyle);
        }

        // Muster targeting banner hint when awaiting rally right-click.
        if (MusterManager.IsAwaitingMusterTarget)
        {
            const float hintW = 580f;
            const float hintH = 30f;
            Rect hintRect = new Rect((Screen.width - hintW) * 0.5f, Screen.height - 110f, hintW, hintH);
            ActiveHudRects.Add(hintRect);
            GUI.Box(hintRect, GUIContent.none, _boxStyle);
            GUI.Label(hintRect, "MUSTER MODE  |  Right-Click ground to form up  |  Shift+M: Stand Down  |  Esc: Cancel", _statusLabelStyle);
        }

        // Draw lightweight world-space mini health bars above any damaged or selected unit.
        DrawUnitHealthBars();

        // Multi-unit group selection summary panel.
        if (_groupSelection.Count > 1)
        {
            if (Time.unscaledTime >= _groupNextRefreshTime)
            {
                RebuildGroupSummary();
            }

            float groupW = Mathf.Min(Screen.width - 32f, 700f);
            Rect groupRect = new Rect(16f, 166f, groupW, 76f);
            ActiveHudRects.Add(groupRect);
            GUI.Box(groupRect, GUIContent.none, _boxStyle);
            GUI.Label(new Rect(28f, 170f, groupW - 24f, 22f), _groupHeaderLine, _subLabelStyle);
            DrawHealthBarRect(new Rect(28f, 198f, 110f, 12f), _groupAvgHealth);
            GUI.Label(new Rect(146f, 194f, groupW - 158f, 22f), _groupBreakdownLine, _skillsLabelStyle);
            GUI.Label(new Rect(28f, 216f, groupW - 24f, 20f),
                "Drag: Box Select  |  Shift: Add/Remove  |  Double-Click / Ctrl+Click: Select Same Type  |  Right-Click: Group Order",
                _skillsLabelStyle);
        }

        // Selected single villager info panel.
        if (!string.IsNullOrEmpty(_selectedVillagerHeader))
        {
            float panelWidth = Mathf.Min(Screen.width - 32f, 700f);
            bool hasCombatRow = !string.IsNullOrEmpty(_selectedVillagerCombatLine);
            float panelHeight = hasCombatRow ? 108f : 82f;
            Rect villagerRect = new Rect(16f, 166f, panelWidth, panelHeight);
            ActiveHudRects.Add(villagerRect);

            GUI.Box(villagerRect, GUIContent.none, _boxStyle);
            GUI.Label(new Rect(28f, 170f, panelWidth - 24f, 24f), _selectedVillagerHeader, _subLabelStyle);

            float rowY = 194f;
            if (hasCombatRow)
            {
                if (_selectedVillagerHealth != null)
                {
                    DrawHealthBarRect(new Rect(28f, rowY + 4f, 110f, 12f), _selectedVillagerHealth.NormalizedHealth);
                    GUI.Label(new Rect(146f, rowY, panelWidth - 158f, 22f), _selectedVillagerCombatLine, _skillsLabelStyle);
                }
                else
                {
                    GUI.Label(new Rect(28f, rowY, panelWidth - 24f, 22f), _selectedVillagerCombatLine, _skillsLabelStyle);
                }

                rowY += 24f;
            }

            GUI.Label(new Rect(28f, rowY, panelWidth - 24f, 22f), _selectedVillagerCivSkillsLine, _skillsLabelStyle);
            GUI.Label(new Rect(28f, rowY + 24f, panelWidth - 24f, 22f), _selectedVillagerMilSkillsLine, _skillsLabelStyle);
            return;
        }

        // Selected landmark / building info panel (with House/Military/Defense/StorageNode details & Upgrade button).
        if (_selectedLandmark != null && _selectedLandmarkLevel != null)
        {
            bool isUnderConstruction = _selectedLandmarkConstruction != null && !_selectedLandmarkConstruction.IsComplete;
            bool hasStorageNode = !isUnderConstruction && _selectedLandmarkStorage != null;
            bool hasInventory = !isUnderConstruction && _selectedLandmarkInventory != null;
            bool hasHouse = !isUnderConstruction && _selectedLandmarkHouse != null;
            bool hasTraining = !isUnderConstruction && _selectedLandmarkTraining != null;
            bool hasDefense = !isUnderConstruction && _selectedLandmarkDefense != null;
            bool hasResearchHall = !isUnderConstruction && _selectedLandmarkResearchHall != null;
            bool hasBlacksmith = !isUnderConstruction && _selectedLandmarkBlacksmith != null;
            bool hasSmelter = !isUnderConstruction && _selectedLandmarkSmelter != null;
            string upgradeTechLock = _selectedLandmark.GetUpgradeTechLockReason();
            bool hasUpgradeTechLock = !isUnderConstruction && !_selectedLandmarkLevel.IsMaxLevel && !string.IsNullOrEmpty(upgradeTechLock);

            float panelHeight = isUnderConstruction ? 112f : 84f;
            if (hasUpgradeTechLock)
            {
                panelHeight += 22f;
            }
            if (hasHouse)
            {
                panelHeight += 26f;
            }

            if (hasTraining)
            {
                panelHeight += _selectedLandmarkTraining.IsArcheryRange ? 136f : 96f;
            }

            if (hasResearchHall)
            {
                panelHeight += 80f;
            }

            if (hasBlacksmith)
            {
                panelHeight += 168f;
            }

            if (hasSmelter)
            {
                panelHeight += 26f;
            }

            if (hasDefense)
            {
                panelHeight += 26f; // HP row
                if (_selectedLandmarkDefense.defenseType == DefenseType.Tower)
                {
                    panelHeight += 26f; // Garrison row
                }
                else if (_selectedLandmarkDefense.defenseType == DefenseType.Gate)
                {
                    panelHeight += 60f; // Gate status + Open/Close button
                }
            }

            if (hasStorageNode)
            {
                panelHeight += 68f;
            }
            else if (hasInventory)
            {
                panelHeight += 26f;
            }

            Rect landmarkRect = new Rect(16f, 166f, 320f, panelHeight);
            ActiveHudRects.Add(landmarkRect);

            GUI.Box(landmarkRect, GUIContent.none, _boxStyle);

            float y = 172f;
            string header = isUnderConstruction
                ? $"{_selectedLandmark.DisplayName}  (Under Construction)"
                : $"{_selectedLandmark.DisplayName}  |  Lv. {_selectedLandmarkLevel.level}/{_selectedLandmarkLevel.maxLevel}";
            GUI.Label(new Rect(28f, y, 296f, 24f), header, _labelStyle);
            y += 26f;

            if (isUnderConstruction)
            {
                int pct = Mathf.RoundToInt(_selectedLandmarkConstruction.NormalizedProgress * 100f);
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Progress: {pct}%  |  Builders: {_selectedLandmarkConstruction.ActiveBuilderCount}", _subLabelStyle);
                y += 22f;

                Rect barBg = new Rect(28f, y, 286f, 12f);
                GUI.DrawTexture(barBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * _selectedLandmarkConstruction.NormalizedProgress, barBg.height), _hpAmberTexture);
                y += 18f;

                GUI.Label(new Rect(28f, y, 296f, 20f), "Right-click with villagers to build (+Building XP)", _skillsLabelStyle);
                return;
            }

            if (hasHouse)
            {
                string resLine = $"Residents: {_selectedLandmarkHouse.OccupiedSlots} / {_selectedLandmarkHouse.maxResidents}";
                GUI.Label(new Rect(28f, y, 296f, 22f), resLine, _subLabelStyle);
                y += 26f;
            }

            if (hasTraining)
            {
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Trains: {_selectedLandmarkTraining.GetTrainedSkillLabel()}", _skillsLabelStyle);
                y += 21f;

                GUI.Label(new Rect(28f, y, 296f, 20f), $"Trainees: {_selectedLandmarkTraining.ActiveTraineeCount} / {_selectedLandmarkTraining.maxTrainees}", _subLabelStyle);
                y += 21f;

                GUI.Label(new Rect(28f, y, 296f, 20f), $"XP Rate: +{_selectedLandmarkTraining.GetEffectiveXpPerCycle()} XP / {_selectedLandmarkTraining.cycleDuration:0.#}s", _skillsLabelStyle);
                y += 21f;

                if (_selectedLandmarkTraining.IsArcheryRange)
                {
                    bool xbowSelected = _selectedLandmarkTraining.trainCrossbowman;
                    bool xbowUnlocked = TechManager.CheckRequirement(BlacksmithProduction.CrossbowsTechId);

                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = !xbowSelected ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
                    if (GUI.Button(new Rect(28f, y, 142f, 34f), "Archer\n(1 Bow)", _buttonStyle))
                    {
                        _selectedLandmarkTraining.SetTrainCrossbowman(false);
                    }

                    GUI.backgroundColor = xbowSelected
                        ? new Color(0.95f, 0.78f, 0.34f)
                        : (xbowUnlocked ? Color.white : new Color(0.55f, 0.55f, 0.58f));
                    string xbowLabel = xbowUnlocked ? "Crossbowman\n(1 Crossbow)" : "Crossbowman\n[LOCKED]";
                    if (GUI.Button(new Rect(176f, y, 146f, 34f), xbowLabel, _buttonStyle))
                    {
                        _selectedLandmarkTraining.SetTrainCrossbowman(true);
                    }
                    GUI.backgroundColor = prevBg;
                    y += 40f;

                    ResourceType reqWeapon = _selectedLandmarkTraining.GetRequiredWeapon();
                    int townWeapons = BlacksmithProduction.GetTotalVillageWeaponCount(reqWeapon);
                    Color prevWCol = GUI.contentColor;
                    GUI.contentColor = townWeapons > 0 ? new Color(0.55f, 0.92f, 0.58f) : new Color(1.0f, 0.58f, 0.44f);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Weapon Req: 1 {reqWeapon} (Town Stock: {townWeapons})", _skillsLabelStyle);
                    GUI.contentColor = prevWCol;
                    y += 26f;
                }
                else if (_selectedLandmarkTraining.IsStable)
                {
                    int spears = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Spear);
                    int swords = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Sword);
                    Color prevWCol = GUI.contentColor;
                    GUI.contentColor = (spears + swords) > 0 ? new Color(0.55f, 0.92f, 0.58f) : new Color(1.0f, 0.78f, 0.44f);
                    GUI.Label(new Rect(28f, y, 296f, 28f), $"Mounts any soldier (keeps weapon) | Recruits: Spear({spears})/Sword({swords})", _skillsLabelStyle);
                    GUI.contentColor = prevWCol;
                    y += 32f;
                }
                else
                {
                    ResourceType reqWeapon = _selectedLandmarkTraining.GetRequiredWeapon();
                    int townWeapons = BlacksmithProduction.GetTotalVillageWeaponCount(reqWeapon);
                    Color prevWCol = GUI.contentColor;
                    GUI.contentColor = townWeapons > 0 ? new Color(0.55f, 0.92f, 0.58f) : new Color(1.0f, 0.58f, 0.44f);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Weapon Req: 1 {reqWeapon} (Town Stock: {townWeapons})", _skillsLabelStyle);
                    GUI.contentColor = prevWCol;
                    y += 26f;
                }
            }

            if (hasBlacksmith)
            {
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Smiths: {_selectedLandmarkBlacksmith.ActiveSmithCount} / {_selectedLandmarkBlacksmith.maxSmiths}", _subLabelStyle);
                y += 22f;

                // 4 Selectable weapon recipe buttons in a clean 2x2 grid (Crossbow tech-gated).
                WeaponRecipeType[] recipes = { WeaponRecipeType.Sword, WeaponRecipeType.Bow, WeaponRecipeType.Spear, WeaponRecipeType.Crossbow };
                float btnW = 144f;
                float btnH = 38f;
                for (int r = 0; r < recipes.Length; r++)
                {
                    WeaponRecipeType rec = recipes[r];
                    int col = r % 2;
                    int row = r / 2;
                    bool isSelectedRec = _selectedLandmarkBlacksmith.activeRecipe == rec;
                    bool isUnlocked = BlacksmithProduction.IsRecipeUnlocked(rec);

                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = isSelectedRec
                        ? new Color(0.95f, 0.78f, 0.34f)
                        : (isUnlocked ? Color.white : new Color(0.55f, 0.55f, 0.58f));

                    string recLabel = isUnlocked
                        ? $"{rec} ({BlacksmithProduction.GetRecipeCostLabel(rec)})"
                        : $"{rec} [LOCKED]";

                    if (GUI.Button(new Rect(28f + col * (btnW + 6f), y + row * (btnH + 4f), btnW, btnH), recLabel, _buttonStyle))
                    {
                        _selectedLandmarkBlacksmith.SetRecipe(rec);
                    }
                    GUI.backgroundColor = prevBg;
                }
                y += (btnH * 2f) + 10f;

                // Active crafting progress bar & status line.
                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkBlacksmith.GetStatusSummary(), _skillsLabelStyle);
                y += 21f;

                Rect progBg = new Rect(28f, y, 286f, 10f);
                GUI.DrawTexture(progBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(progBg.x, progBg.y, progBg.width * _selectedLandmarkBlacksmith.NormalizedProgress, progBg.height), _hpAmberTexture);
                y += 18f;
            }

            if (hasResearchHall)
            {
                TechManager techMgr = TechManager.Instance;
                float speed = techMgr != null ? techMgr.GetResearchSpeedMultiplier() : 1f;
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Scholars: {_selectedLandmarkResearchHall.ActiveScholarCount} / {_selectedLandmarkResearchHall.maxScholars}  (Speed: {speed:0.0}x)", _subLabelStyle);
                y += 22f;

                string researchLine = techMgr != null && techMgr.ActiveTech != null
                    ? $"Active: {techMgr.ActiveTech.displayName} ({Mathf.RoundToInt(techMgr.NormalizedProgress * 100f)}%)"
                    : "Active: Idle (Right-click to assign Scholars)";
                GUI.Label(new Rect(28f, y, 296f, 20f), researchLine, _skillsLabelStyle);
                y += 24f;

                if (GUI.Button(new Rect(28f, y, 185f, 28f), "Open Tech Tree [T]", _buttonStyle))
                {
                    if (TechTreeHUD.Instance != null)
                    {
                        TechTreeHUD.Instance.TogglePanel();
                    }
                }
                y += 34f;
            }

            if (hasSmelter)
            {
                int bonusPct = Mathf.RoundToInt(_selectedLandmarkSmelter.GetSpeedBonusContribution() * 100f);
                float globalMult = SmelterBuilding.GetGlobalOreSpeedMultiplier();
                Color prevSCol = GUI.contentColor;
                GUI.contentColor = new Color(1.0f, 0.85f, 0.34f, 1f);
                GUI.Label(new Rect(28f, y, 296f, 22f), $"Ore Smelting: +{bonusPct}%  (Village: {globalMult:0.00}x)", _skillsLabelStyle);
                GUI.contentColor = prevSCol;
                y += 26f;
            }

            if (hasDefense)
            {
                GUI.Label(new Rect(28f, y, 296f, 22f), $"HP: {_selectedLandmarkDefense.currentHealth} / {_selectedLandmarkDefense.maxHealth}", _subLabelStyle);
                y += 26f;

                if (_selectedLandmarkDefense.defenseType == DefenseType.Tower)
                {
                    GUI.Label(new Rect(28f, y, 296f, 22f), $"Garrison: {_selectedLandmarkDefense.GarrisonCount} / {_selectedLandmarkDefense.maxGarrison}", _subLabelStyle);
                    y += 26f;
                }
                else if (_selectedLandmarkDefense.defenseType == DefenseType.Gate)
                {
                    string gateState = _selectedLandmarkDefense.isOpen ? "Open (Passable)" : "Closed (Blocked)";
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Gate: {gateState}", _skillsLabelStyle);
                    y += 24f;

                    string toggleLabel = _selectedLandmarkDefense.isOpen ? "Close Gate" : "Open Gate";
                    if (GUI.Button(new Rect(28f, y, 185f, 28f), toggleLabel, _buttonStyle))
                    {
                        _selectedLandmarkDefense.ToggleGate();
                    }

                    y += 36f;
                }
            }

            if (hasStorageNode)
            {
                GUI.Label(new Rect(28f, y, 276f, 20f), $"Role: {_selectedLandmarkStorage.GetRoleLabel()}", _skillsLabelStyle);
                y += 21f;

                string stockLine = BuildStorageStockSummary(_selectedLandmarkInventory, _selectedLandmarkStorage);
                GUI.Label(new Rect(28f, y, 276f, 20f), stockLine, _subLabelStyle);
                y += 21f;

                GUI.Label(new Rect(28f, y, 276f, 20f), $"Accepts: {_selectedLandmarkStorage.GetAcceptedResourcesLabel()}", _skillsLabelStyle);
                y += 26f;
            }
            else if (hasInventory)
            {
                string stockLine = BuildStorageStockSummary(_selectedLandmarkInventory, null);
                GUI.Label(new Rect(28f, y, 276f, 22f), stockLine, _subLabelStyle);
                y += 26f;
            }

            if (_selectedLandmarkLevel.IsMaxLevel)
            {
                GUI.Label(new Rect(28f, y, 276f, 24f), "Max Level Reached", _subLabelStyle);
            }
            else if (hasUpgradeTechLock)
            {
                bool prevEnabled = GUI.enabled;
                GUI.enabled = false;
                GUI.Button(new Rect(28f, y, 210f, 28f), $"Upgrade Locked (Lv.{_selectedLandmarkLevel.level + 1})", _buttonStyle);
                GUI.enabled = prevEnabled;
                y += 30f;

                Color prevColor = GUI.contentColor;
                GUI.contentColor = new Color(1.0f, 0.60f, 0.42f);
                GUI.Label(new Rect(28f, y, 286f, 20f), upgradeTechLock, _skillsLabelStyle);
                GUI.contentColor = prevColor;
            }
            else
            {
                string upgradeCostLabel = _selectedLandmark.GetNextUpgradeCostLabel();
                bool prevEnabled = GUI.enabled;
                GUI.enabled = _selectedLandmark.CanUpgrade();

                if (GUI.Button(new Rect(28f, y, 210f, 28f), $"Upgrade ({upgradeCostLabel})", _buttonStyle))
                {
                    _selectedLandmark.UpgradeLandmark();
                }

                GUI.enabled = prevEnabled;
            }
        }
    }

    private void DrawUnitHealthBars()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            return;
        }

        IReadOnlyList<Health> allHealth = Health.ActiveInstances;
        for (int i = 0; i < allHealth.Count; i++)
        {
            Health h = allHealth[i];
            if (h == null || h.IsDead)
            {
                continue;
            }

            RTSVillager v = h.GetComponent<RTSVillager>();
            EnemyUnit enemy = h.GetComponent<EnemyUnit>();
            bool isEnemy = enemy != null;
            bool isSelected = v != null && v.IsSelected;
            bool isDamaged = h.currentHealth < h.maxHealth;

            if (!isEnemy && !isSelected && !isDamaged)
            {
                continue;
            }

            Vector3 worldPos = h.transform.position + Vector3.up * 1.45f;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0f)
            {
                continue;
            }

            const float barW = 48f;
            const float barH = 6f;
            Rect rect = new Rect(screenPos.x - barW * 0.5f, Screen.height - screenPos.y - barH * 0.5f, barW, barH);
            DrawHealthBarRect(rect, h.NormalizedHealth, forceRed: isEnemy);
        }
    }

    private void DrawHealthBarRect(Rect rect, float normalized, bool forceRed = false)
    {
        GUI.DrawTexture(rect, _hpBgTexture);
        float fillW = Mathf.Clamp01(normalized) * (rect.width - 2f);
        if (fillW > 0.5f)
        {
            Texture2D fillTex = forceRed
                ? _hpRedTexture
                : (normalized > 0.55f ? _hpGreenTexture : (normalized > 0.28f ? _hpAmberTexture : _hpRedTexture));
            GUI.DrawTexture(new Rect(rect.x + 1f, rect.y + 1f, fillW, Mathf.Max(1f, rect.height - 2f)), fillTex);
        }
    }

    private void EnsureStyles()
    {
        if (_bgTexture == null)
        {
            _bgTexture = MakeSolidTexture(new Color(0.11f, 0.09f, 0.07f, 0.84f));
        }

        if (_hpBgTexture == null)
        {
            _hpBgTexture = MakeSolidTexture(new Color(0.08f, 0.07f, 0.06f, 0.92f));
        }

        if (_hpGreenTexture == null)
        {
            _hpGreenTexture = MakeSolidTexture(new Color(0.26f, 0.76f, 0.34f, 0.96f));
        }

        if (_hpAmberTexture == null)
        {
            _hpAmberTexture = MakeSolidTexture(new Color(0.92f, 0.72f, 0.22f, 0.96f));
        }

        if (_hpRedTexture == null)
        {
            _hpRedTexture = MakeSolidTexture(new Color(0.86f, 0.24f, 0.22f, 0.96f));
        }

        if (_boxStyle == null)
        {
            _boxStyle = new GUIStyle(GUI.skin.box);
            _boxStyle.normal.background = _bgTexture;
        }

        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 17,
                fontStyle = FontStyle.Bold
            };
            _labelStyle.normal.textColor = new Color(0.96f, 0.91f, 0.80f, 1f);
        }

        if (_subLabelStyle == null)
        {
            _subLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
            _subLabelStyle.normal.textColor = new Color(0.94f, 0.92f, 0.84f, 1f);
        }

        if (_skillsLabelStyle == null)
        {
            _skillsLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 13,
                fontStyle = FontStyle.Normal,
                richText = true
            };
            _skillsLabelStyle.normal.textColor = new Color(0.82f, 0.86f, 0.78f, 1f);
        }

        if (_statusLabelStyle == null)
        {
            _statusLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                fontStyle = FontStyle.Bold
            };
            _statusLabelStyle.normal.textColor = new Color(1.0f, 0.78f, 0.36f, 1f);
        }

        if (_buttonStyle == null)
        {
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
        }
    }

    private static Texture2D MakeSolidTexture(Color color)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }
}
