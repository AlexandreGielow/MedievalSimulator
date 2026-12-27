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
        SkillType.Building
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

    private RTSVillager _selectedVillager;
    private Inventory _selectedVillagerInventory;
    private VillagerSkills _selectedVillagerSkills;
    private string _selectedVillagerHeader = string.Empty;
    private string _selectedVillagerCivSkillsLine = string.Empty;
    private string _selectedVillagerMilSkillsLine = string.Empty;

    private LandmarkInfo _selectedLandmark;
    private EntityLevel _selectedLandmarkLevel;
    private Inventory _selectedLandmarkInventory;
    private StorageNode _selectedLandmarkStorage;
    private HouseBuilding _selectedLandmarkHouse;
    private MilitaryTrainingBuilding _selectedLandmarkTraining;
    private DefensiveStructure _selectedLandmarkDefense;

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
        if (_bgTexture != null)
        {
            Destroy(_bgTexture);
        }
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

        _selectedVillager = null;
        _selectedVillagerHeader = string.Empty;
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
        }
    }

    private void HandleSelectionChanged(IReadOnlyList<RTSVillager> selectedUnits)
    {
        UnbindSelectedVillager();

        if (selectedUnits == null || selectedUnits.Count != 1 || selectedUnits[0] == null)
        {
            return;
        }

        _selectedVillager = selectedUnits[0];
        _selectedVillagerInventory = _selectedVillager.GetComponent<Inventory>();
        _selectedVillagerSkills = _selectedVillager.GetComponent<VillagerSkills>();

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

    private void HandleSelectedLandmarkLevelChanged(int newLevel)
    {
    }

    private void HandleSelectedLandmarkInventoryChanged(ResourceType type, int newAmount)
    {
    }

    private void RebuildSelectedVillagerText()
    {
        if (_selectedVillager == null)
        {
            _selectedVillagerHeader = string.Empty;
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
            }
        }

        _sb.Append("  |  Status: ").Append(_selectedVillager.GetStatusLabel());
        _selectedVillagerHeader = _sb.ToString();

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

        // Top-left village stockpile panel (Wood, Stone, Iron, Food).
        Rect stockpileRect = new Rect(16f, 16f, 180f, 118f);
        ActiveHudRects.Add(stockpileRect);

        GUI.Box(stockpileRect, GUIContent.none, _boxStyle);
        GUI.Label(new Rect(28f, 22f, 156f, 24f), $"Wood:  {_wood}", _labelStyle);
        GUI.Label(new Rect(28f, 46f, 156f, 24f), $"Stone: {_stone}", _labelStyle);
        GUI.Label(new Rect(28f, 70f, 156f, 24f), $"Iron:  {_iron}", _labelStyle);
        GUI.Label(new Rect(28f, 94f, 156f, 24f), $"Food:  {_food}", _labelStyle);

        // Population & Calendar panel right next to stockpile.
        Rect statusPanelRect = new Rect(204f, 16f, 250f, 118f);
        ActiveHudRects.Add(statusPanelRect);
        GUI.Box(statusPanelRect, GUIContent.none, _boxStyle);

        GUI.Label(new Rect(216f, 22f, 226f, 24f), $"Pop:   {_currentPop} / {_housingCap}", _labelStyle);

        TimeManager tm = TimeManager.Instance;
        string clockSuffix = tm != null ? $"  |  {tm.GetFormattedClock()} ({tm.GetPhaseLabel()})" : string.Empty;
        GUI.Label(new Rect(216f, 48f, 226f, 24f), $"M{_currentMonth} D{_currentDay}{clockSuffix}", _subLabelStyle);

        if (tm != null)
        {
            string speedLabel = $"Speed: {tm.GetSpeedLabel()}";
            if (GUI.Button(new Rect(216f, 78f, 112f, 28f), speedLabel, _buttonStyle))
            {
                tm.CycleSpeed();
            }
        }

        ImmigrationManager imm = ImmigrationManager.Instance;
        if (imm != null)
        {
            if (GUI.Button(new Rect(334f, 78f, 108f, 28f), "+Join (I)", _buttonStyle))
            {
                imm.DebugSpawnImmigrant();
            }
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
            const float statusWidth = 280f;
            const float statusHeight = 32f;
            Rect statusRect = new Rect((Screen.width - statusWidth) * 0.5f, 16f, statusWidth, statusHeight);
            GUI.Box(statusRect, GUIContent.none, _boxStyle);
            GUI.Label(statusRect, _statusMessage, _statusLabelStyle);
        }

        // Selected single villager info panel.
        if (!string.IsNullOrEmpty(_selectedVillagerHeader))
        {
            float panelWidth = Mathf.Min(Screen.width - 32f, 700f);
            Rect villagerRect = new Rect(16f, 142f, panelWidth, 82f);
            ActiveHudRects.Add(villagerRect);

            GUI.Box(villagerRect, GUIContent.none, _boxStyle);
            GUI.Label(new Rect(28f, 146f, panelWidth - 24f, 24f), _selectedVillagerHeader, _subLabelStyle);
            GUI.Label(new Rect(28f, 170f, panelWidth - 24f, 22f), _selectedVillagerCivSkillsLine, _skillsLabelStyle);
            GUI.Label(new Rect(28f, 194f, panelWidth - 24f, 22f), _selectedVillagerMilSkillsLine, _skillsLabelStyle);
            return;
        }

        // Selected landmark / building info panel (with House/Military/Defense/StorageNode details & Upgrade button).
        if (_selectedLandmark != null && _selectedLandmarkLevel != null)
        {
            bool hasStorageNode = _selectedLandmarkStorage != null;
            bool hasInventory = _selectedLandmarkInventory != null;
            bool hasHouse = _selectedLandmarkHouse != null;
            bool hasTraining = _selectedLandmarkTraining != null;
            bool hasDefense = _selectedLandmarkDefense != null;

            float panelHeight = 84f;
            if (hasHouse)
            {
                panelHeight += 26f;
            }

            if (hasTraining)
            {
                panelHeight += 68f;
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

            Rect landmarkRect = new Rect(16f, 142f, 320f, panelHeight);
            ActiveHudRects.Add(landmarkRect);

            GUI.Box(landmarkRect, GUIContent.none, _boxStyle);

            float y = 148f;
            string header = $"{_selectedLandmark.DisplayName}  |  Lv. {_selectedLandmarkLevel.level}/{_selectedLandmarkLevel.maxLevel}";
            GUI.Label(new Rect(28f, y, 296f, 24f), header, _labelStyle);
            y += 26f;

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
            else
            {
                int cost = _selectedLandmark.GetNextUpgradeCost();
                bool prevEnabled = GUI.enabled;
                GUI.enabled = _selectedLandmark.CanUpgrade();

                if (GUI.Button(new Rect(28f, y, 185f, 28f), $"Upgrade ({cost} Wood)", _buttonStyle))
                {
                    _selectedLandmark.UpgradeLandmark();
                }

                GUI.enabled = prevEnabled;
            }
        }
    }

    private void EnsureStyles()
    {
        if (_bgTexture == null)
        {
            _bgTexture = new Texture2D(1, 1);
            _bgTexture.SetPixel(0, 0, new Color(0.11f, 0.09f, 0.07f, 0.84f));
            _bgTexture.Apply();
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
}
