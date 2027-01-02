using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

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
    private int _planks;
    private int _ironIngot;
    private int _cutStone;
    private int _bread;
    private int _meat;
    private int _vegetables;
    private int _eggs;

    private enum TopDropdownTab { None, Resources, Arms, Population }
    private TopDropdownTab _openDropdown = TopDropdownTab.None;

    // Persisted active tab for the Selected Unit panel (0 = Overview, 1 = Skills, 2 = Loadout).
    private int _selectedUnitTab = 0;

    // Cached procedural 48x48 medieval role portrait badges for the Selected Unit header.
    private Texture2D _portraitCivilian;
    private Texture2D _portraitSword;
    private Texture2D _portraitSpear;
    private Texture2D _portraitArcher;
    private Texture2D _portraitMounted;

    private HarvestableNode _hoveredNode;
    private RTSVillager _hoveredVillager;
    private EnemyUnit _hoveredEnemy;
    private PlayerSiegeUnit _hoveredSiege;
    private Vector2 _hoveredMousePos;

    private TimeManager _cachedTimeMgr;
    private ImmigrationManager _cachedImmMgr;
    private VillageApprovalManager _cachedApprovalMgr;
    private MusterManager _cachedMusterMgr;
    private RaidManager _cachedRaidMgr;
    private VillageFoodManager _cachedFoodMgr;

    private T ResolveManager<T>(ref T cached, T singleton) where T : MonoBehaviour
    {
        if (singleton != null) { cached = singleton; return singleton; }
        if (cached != null) return cached;
        cached = FindAnyObjectByType<T>();
        return cached;
    }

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
    private LandmarkInfo _demolishConfirmLandmark;
    private EntityLevel _selectedLandmarkLevel;
    private Inventory _selectedLandmarkInventory;
    private StorageNode _selectedLandmarkStorage;
    private HouseBuilding _selectedLandmarkHouse;
    private MilitaryTrainingBuilding _selectedLandmarkTraining;
    private DefensiveStructure _selectedLandmarkDefense;
    private ResearchHallBuilding _selectedLandmarkResearchHall;
    private BlacksmithProduction _selectedLandmarkBlacksmith;
    private ArmorerProduction _selectedLandmarkArmorer;
    private ShieldmakerProduction _selectedLandmarkShieldmaker;
    private RefineryProduction _selectedLandmarkRefinery;
    private FishermanHutBuilding _selectedLandmarkFishermanHut;
    private ForesterLodgeBuilding _selectedLandmarkForesterLodge;
    private WoodcutterCampBuilding _selectedLandmarkWoodcutter;
    private StoneCampBuilding _selectedLandmarkStoneCamp;
    private LivestockPastureBuilding _selectedLandmarkPasture;
    private SiegeWorkshopBuilding _selectedLandmarkSiegeWorkshop;
    private MiningPitBuilding _selectedLandmarkMiningPit;
    private SmelterBuilding _selectedLandmarkSmelter;
    private TradingPostBuilding _selectedLandmarkTradingPost;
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
    private Texture2D _iconWood;
    private Texture2D _iconStone;
    private Texture2D _iconIron;
    private Texture2D _iconFood;
    private Texture2D _iconGold;
    private Texture2D _iconArms;
    private Texture2D _iconPop;
    private Texture2D _parchmentTex;
    private Texture2D _parchmentBtnTex;
    private Texture2D _parchmentBtnHoverTex;
    private GUIStyle _parchmentBoxStyle;
    private GUIStyle _parchmentTitleStyle;
    private GUIStyle _parchmentSubStyle;
    private GUIStyle _parchmentBodyStyle;
    private GUIStyle _parchmentBtnStyle;
    private GUIStyle _aoeValStyle;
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
        KeepBuilding.OnKeepSpawned -= HandleKeepSpawned;
        KeepBuilding.OnKeepSpawned += HandleKeepSpawned;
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
        KeepBuilding.OnKeepSpawned -= HandleKeepSpawned;
        UnbindStockpile();
        UnbindSelector();
        UnbindTimeAndImmigration();
        UnbindSelectedVillager();
        UnbindSelectedLandmark();
        ActiveHudRects.Clear();
    }

    private void HandleKeepSpawned(KeepBuilding keep)
    {
        if (keep == null) return;
        Inventory keepInv = keep.GetComponent<Inventory>();
        if (keepInv == null) return;
        UnbindStockpile();
        stockpileInventory = keepInv;
        BindStockpile();
    }

    private void OnDestroy()
    {
        if (_bgTexture != null) Destroy(_bgTexture);
        if (_hpBgTexture != null) Destroy(_hpBgTexture);
        if (_hpGreenTexture != null) Destroy(_hpGreenTexture);
        if (_hpAmberTexture != null) Destroy(_hpAmberTexture);
        if (_hpRedTexture != null) Destroy(_hpRedTexture);
        if (_iconWood != null) Destroy(_iconWood);
        if (_iconStone != null) Destroy(_iconStone);
        if (_iconIron != null) Destroy(_iconIron);
        if (_iconFood != null) Destroy(_iconFood);
        if (_iconGold != null) Destroy(_iconGold);
        if (_iconArms != null) Destroy(_iconArms);
        if (_iconPop != null) Destroy(_iconPop);
    }

    private void ResolveReferences()
    {
        if (stockpileInventory == null)
        {
            stockpileInventory = VillageStockpile.ResolveMainInventory();
        }

        if (unitSelector == null)
        {
            unitSelector = FindAnyObjectByType<RTSUnitSelector>();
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
        _planks = stockpileInventory.GetAmount(ResourceType.Planks);
        _ironIngot = stockpileInventory.GetAmount(ResourceType.IronIngot);
        _cutStone = stockpileInventory.GetAmount(ResourceType.CutStone);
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
        _selectedLandmarkArmorer = null;
        _selectedLandmarkShieldmaker = null;
        _selectedLandmarkRefinery = null;
        _selectedLandmarkFishermanHut = null;
        _selectedLandmarkForesterLodge = null;
        _selectedLandmarkWoodcutter = null;
        _selectedLandmarkStoneCamp = null;
        _selectedLandmarkPasture = null;
        _selectedLandmarkSiegeWorkshop = null;
        _selectedLandmarkMiningPit = null;
        _selectedLandmarkSmelter = null;
        _selectedLandmarkTradingPost = null;
        _selectedLandmarkConstruction = null;
        _selectedLandmark = null;
    }

    private void BindTimeAndImmigration()
    {
        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindAnyObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.OnDayChanged -= HandleDayChanged;
            tm.OnDayChanged += HandleDayChanged;
            _currentMonth = tm.currentMonth;
            _currentDay = tm.currentDay;
        }

        ImmigrationManager imm = ImmigrationManager.Instance != null ? ImmigrationManager.Instance : FindAnyObjectByType<ImmigrationManager>();
        if (imm != null)
        {
            imm.OnPopulationOrHousingChanged -= HandlePopOrHousingChanged;
            imm.OnPopulationOrHousingChanged += HandlePopOrHousingChanged;
            _currentPop = imm.CurrentPopulation;
            _housingCap = imm.EffectivePopulationCap;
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
        ImmigrationManager imm = ResolveManager(ref _cachedImmMgr, ImmigrationManager.Instance);
        if (imm != null)
        {
            _currentPop = imm.CurrentPopulation;
            _housingCap = imm.EffectivePopulationCap;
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
            case ResourceType.Planks:
                _planks = newAmount;
                break;
            case ResourceType.IronIngot:
                _ironIngot = newAmount;
                break;
            case ResourceType.CutStone:
                _cutStone = newAmount;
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
        _selectedLandmarkArmorer = landmark.GetComponent<ArmorerProduction>();
        _selectedLandmarkShieldmaker = landmark.GetComponent<ShieldmakerProduction>();
        _selectedLandmarkRefinery = landmark.GetComponent<RefineryProduction>();
        _selectedLandmarkFishermanHut = landmark.GetComponent<FishermanHutBuilding>();
        _selectedLandmarkForesterLodge = landmark.GetComponent<ForesterLodgeBuilding>();
        _selectedLandmarkWoodcutter = WoodcutterCampBuilding.ResolveOrAttach(landmark.gameObject);
        _selectedLandmarkStoneCamp = StoneCampBuilding.ResolveOrAttach(landmark.gameObject);
        _selectedLandmarkPasture = landmark.GetComponent<LivestockPastureBuilding>();
        _selectedLandmarkSiegeWorkshop = landmark.GetComponent<SiegeWorkshopBuilding>();
        _selectedLandmarkMiningPit = landmark.GetComponent<MiningPitBuilding>();
        _selectedLandmarkSmelter = landmark.GetComponent<SmelterBuilding>();
        _selectedLandmarkTradingPost = landmark.GetComponent<TradingPostBuilding>();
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
                AppendResourceCount(ResourceType.Planks, cap, ref first);
                AppendResourceCount(ResourceType.Stone, cap, ref first);
                AppendResourceCount(ResourceType.CutStone, cap, ref first);
                AppendResourceCount(ResourceType.Iron, cap, ref first);
                AppendResourceCount(ResourceType.IronIngot, cap, ref first);
                AppendResourceCount(ResourceType.Food, cap, ref first);
                AppendResourceCount(ResourceType.Gold, cap, ref first);
                AppendResourceCount(ResourceType.Sword, cap, ref first);
                AppendResourceCount(ResourceType.Bow, cap, ref first);
                AppendResourceCount(ResourceType.Spear, cap, ref first);
                AppendResourceCount(ResourceType.Crossbow, cap, ref first);
                AppendResourceCount(ResourceType.Shield, cap, ref first);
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
            if (_selectedVillager.HasShield)
            {
                roleDisplay += " <color=#8CD6FF>[Shielded]</color>";
            }
            if (_selectedVillager.IsHoldingPosition)
            {
                roleDisplay += " <color=#8CD6FF><b>[HOLD]</b></color>";
            }
            else if (_selectedVillager.IsAttackMoving)
            {
                roleDisplay += " <color=#FF9E54><b>[A-MOVE]</b></color>";
            }
            _sb.Append("Branch: ").Append(roleDisplay)
                .Append("  |  ATK: ").Append(_selectedVillagerCombatStats.EffectiveAttack);
            if (_selectedVillagerCombatStats.ArmorPenetration > 0)
            {
                _sb.Append(" (AP ").Append(_selectedVillagerCombatStats.ArmorPenetration).Append(')');
            }
            _sb.Append("  |  M-DEF: ").Append(_selectedVillagerCombatStats.MeleeArmor)
                .Append("  |  P-DEF: ").Append(_selectedVillagerCombatStats.PierceArmor)
                .Append("  |  RNG: ").Append(_selectedVillagerCombatStats.AttackRange.ToString("0.0")).Append('m')
                .Append("  |  <color=#FFD966>PWR: ").Append(_selectedVillagerCombatStats.PowerScore).Append("</color>");

            int highGroundPct = CombatMath.GetHighGroundBonusPercent(_selectedVillager.transform.position);
            if (highGroundPct >= 5)
            {
                _sb.Append("  |  <color=#FFD966>High Ground (+").Append(highGroundPct).Append("%)</color>");
            }

            if (_selectedVillager.CurrentRoadTier == RoadTier.Stone)
            {
                _sb.Append("  |  <color=#B8D8F8>Stone Road (+30% SPD)</color>");
            }
            else if (_selectedVillager.CurrentRoadTier == RoadTier.Dirt)
            {
                _sb.Append("  |  <color=#C8E6A0>Dirt Road (+15% SPD)</color>");
            }

            string homeName = _selectedVillager.GetHomeDisplayName();
            if (homeName == "Homeless")
            {
                _sb.Append("  |  <color=#FF9988>Home: Homeless</color>");
            }
            else
            {
                _sb.Append("  |  Home: ").Append(homeName);
                HouseBuilding homeHouse = ImmigrationManager.FindHouseById(_selectedVillager.assignedHouseId);
                if (homeHouse != null && homeHouse.HasBackyardExtension)
                {
                    _sb.Append(" (").Append(HouseBuilding.GetExtensionDisplayName(homeHouse.ExtensionType)).Append(')');
                }
            }

            _selectedVillager.SyncCitizenEquipment();
            if (_selectedVillager.equipment != null && (_selectedVillager.equipment.HasAnyGear || _selectedVillager.equipment.isDrafted))
            {
                _sb.Append("  |  Loadout: ").Append(_selectedVillager.equipment.GetSummaryLabel());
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

        bool isLargeMultiStorage = node != null && node.acceptedResources != null && node.acceptedResources.Length > 4;
        if (isLargeMultiStorage)
        {
            int total = inv.TotalItems;
            if (maxCap > 0)
            {
                _sb.Append("Stored: ").Append(total).Append('/').Append(maxCap);
            }
            else
            {
                _sb.Append("Stored: ").Append(total);
            }

            int shown = 0;
            int hiddenTypes = 0;
            foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
            {
                int count = inv.GetAmount(res);
                if (count <= 0) continue;

                if (shown < 4)
                {
                    _sb.Append(shown == 0 ? " (" : ", ");
                    _sb.Append(res).Append(' ').Append(count);
                    shown++;
                }
                else
                {
                    hiddenTypes++;
                }
            }

            if (shown > 0)
            {
                if (hiddenTypes > 0)
                {
                    _sb.Append(", +").Append(hiddenTypes).Append(" more");
                }
                _sb.Append(')');
            }
            else
            {
                _sb.Append(" (Empty)");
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

        // Top-left 3 Collapsible HUD Dropdown Pills: Resources | Weapons & Gear | Population.
        VillageFoodManager foodMgr = ResolveManager(ref _cachedFoodMgr, VillageFoodManager.Instance);
        int displayedFood = foodMgr != null ? foodMgr.GetTotalVillageFood() : (_food + _bread + _meat + _vegetables + _eggs);
        int dailyDemand = foodMgr != null ? foodMgr.GetDailyFoodDemand() : 0;
        bool starving = foodMgr != null && foodMgr.IsStarving;
        int dailyFirewood = foodMgr != null ? foodMgr.GetDailyFirewoodDemand() : 0;
        bool freezing = foodMgr != null && foodMgr.IsFreezing;

        int swordsCount = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Sword);
        int spearsCount = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Spear);
        int bowsCount = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Bow);
        int xbowsCount = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Crossbow);
        int shieldsCount = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Shield);
        int totalArms = swordsCount + spearsCount + bowsCount + xbowsCount + shieldsCount;

        // Full-width medieval Top Bar: Resources | Arms | Pop dropdowns + Calendar, Approval, Raid Timer & Idle Jump.
        MusterManager muster = ResolveManager(ref _cachedMusterMgr, MusterManager.Instance);
        RaidManager raidMgr = ResolveManager(ref _cachedRaidMgr, RaidManager.Instance);
        VillageApprovalManager approvalMgr = ResolveManager(ref _cachedApprovalMgr, VillageApprovalManager.Instance);
        TimeManager tm = ResolveManager(ref _cachedTimeMgr, TimeManager.Instance);

        Rect topBarRect = new Rect(0f, 0f, Screen.width, 36f);
        ActiveHudRects.Add(topBarRect);

        // Compact active research progress indicator below the top HUD bar.
        TechManager topTech = TechManager.Instance;
        if (topTech != null && topTech.ActiveTech != null)
        {
            float pillW = 280f;
            float pillH = 26f;
            Rect resRect = new Rect((Screen.width - pillW) * 0.5f, topBarRect.yMax + 6f, pillW, pillH);
            ActiveHudRects.Add(resRect);
            GUI.Box(resRect, GUIContent.none, _boxStyle);
            float fillW = Mathf.Clamp01(topTech.NormalizedProgress) * (pillW - 8f);
            if (_hpAmberTexture != null && fillW > 1f)
            {
                GUI.DrawTexture(new Rect(resRect.x + 4f, resRect.yMax - 5f, fillW, 3f), _hpAmberTexture);
            }
            int pct = Mathf.RoundToInt(topTech.NormalizedProgress * 100f);
            GUI.Label(new Rect(resRect.x + 8f, resRect.y + 2f, pillW - 16f, 20f),
                $"Research: {topTech.ActiveTech.displayName}  {pct}% ({topTech.GetFormattedRemainingTime()})", _skillsLabelStyle);
        }
        GUI.Box(topBarRect, GUIContent.none, _boxStyle);

        EnsureResourceIcons();

        Color prevPillBg = GUI.backgroundColor;
        Rect resBtnRect = new Rect(8f, 4f, 344f, 28f);
        GUI.backgroundColor = _openDropdown == TopDropdownTab.Resources ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
        if (GUI.Button(resBtnRect, GUIContent.none, _buttonStyle))
        {
            _openDropdown = _openDropdown == TopDropdownTab.Resources ? TopDropdownTab.None : TopDropdownTab.Resources;
        }
        DrawAoeResourceCell(resBtnRect.x + 8f,   resBtnRect.y + 5f, _iconWood,  _wood,         new Color(0.95f, 0.80f, 0.56f));
        DrawAoeResourceCell(resBtnRect.x + 70f,  resBtnRect.y + 5f, _iconStone, _stone,        new Color(0.84f, 0.86f, 0.90f));
        DrawAoeResourceCell(resBtnRect.x + 132f, resBtnRect.y + 5f, _iconIron,  _iron,         new Color(0.70f, 0.84f, 0.98f));
        DrawAoeResourceCell(resBtnRect.x + 194f, resBtnRect.y + 5f, _iconFood,  displayedFood, starving ? new Color(1f, 0.42f, 0.38f) : new Color(0.66f, 0.96f, 0.60f));
        DrawAoeResourceCell(resBtnRect.x + 256f, resBtnRect.y + 5f, _iconGold,  _gold,         new Color(1.00f, 0.86f, 0.30f));
        GUI.Label(new Rect(resBtnRect.xMax - 20f, resBtnRect.y + 4f, 16f, 20f), _openDropdown == TopDropdownTab.Resources ? "Ã¢â€“Â²" : "Ã¢â€“Â¼", _aoeValStyle);

        Rect armsBtnRect = new Rect(358f, 4f, 92f, 28f);
        GUI.backgroundColor = _openDropdown == TopDropdownTab.Arms ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
        if (GUI.Button(armsBtnRect, GUIContent.none, _buttonStyle))
        {
            _openDropdown = _openDropdown == TopDropdownTab.Arms ? TopDropdownTab.None : TopDropdownTab.Arms;
        }
        DrawAoeResourceCell(armsBtnRect.x + 8f, armsBtnRect.y + 5f, _iconArms, totalArms, new Color(0.86f, 0.90f, 0.96f));
        GUI.Label(new Rect(armsBtnRect.xMax - 20f, armsBtnRect.y + 4f, 16f, 20f), _openDropdown == TopDropdownTab.Arms ? "Ã¢â€“Â²" : "Ã¢â€“Â¼", _aoeValStyle);

        Rect popBtnRect = new Rect(456f, 4f, 108f, 28f);
        GUI.backgroundColor = _openDropdown == TopDropdownTab.Population ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
        if (GUI.Button(popBtnRect, GUIContent.none, _buttonStyle))
        {
            _openDropdown = _openDropdown == TopDropdownTab.Population ? TopDropdownTab.None : TopDropdownTab.Population;
        }
        if (_iconPop != null) GUI.DrawTexture(new Rect(popBtnRect.x + 8f, popBtnRect.y + 5f, 18f, 18f), _iconPop);
        Color prevPopCol = GUI.contentColor;
        GUI.contentColor = _currentPop >= _housingCap ? new Color(1f, 0.78f, 0.36f) : new Color(0.95f, 0.94f, 0.88f);
        GUI.Label(new Rect(popBtnRect.x + 30f, popBtnRect.y + 4f, 56f, 20f), $"{_currentPop}/{_housingCap}", _aoeValStyle);
        GUI.contentColor = prevPopCol;
        GUI.Label(new Rect(popBtnRect.xMax - 20f, popBtnRect.y + 4f, 16f, 20f), _openDropdown == TopDropdownTab.Population ? "Ã¢â€“Â²" : "Ã¢â€“Â¼", _aoeValStyle);
        GUI.backgroundColor = prevPillBg;

        // Top-bar inline status summary (Calendar | Approval | Next Raid)
        string seasonPrefix = string.Empty;
        if (tm != null)
        {
            string sHex = tm.CurrentSeason == Season.Spring ? "#8CE68C"
                : (tm.CurrentSeason == Season.Summer ? "#FFD966"
                : (tm.CurrentSeason == Season.Autumn ? "#F29E4C" : "#99D6FF"));
            string wLbl = WeatherManager.Instance != null ? WeatherManager.Instance.GetShortHudLabel() : string.Empty;
            string wTag = !string.IsNullOrEmpty(wLbl) ? $" <color=#A8D0F0>({wLbl})</color>" : string.Empty;
            seasonPrefix = $"Y{tm.CurrentYear} <color={sHex}>{tm.GetSeasonLabel()}</color>{wTag}  M{_currentMonth} D{_currentDay}  {tm.GetFormattedClock()}";
        }
        string approvalInline = approvalMgr != null
            ? $"  |  Appr: <color={(approvalMgr.Approval >= 75 ? "#6BE07B" : (approvalMgr.Approval >= 45 ? "#F5E8C8" : (approvalMgr.Approval >= 25 ? "#FFC857" : "#FF5C54")))}>{approvalMgr.Approval}%</color>"
            : string.Empty;
        string settlerSuffix = string.Empty;
        ImmigrationManager immHud = ResolveManager(ref _cachedImmMgr, ImmigrationManager.Instance);
        if (immHud != null)
        {
            string immLabel = immHud.GetNextImmigrantCountdownLabel(out bool immPaused);
            string immColor = immPaused ? "#FFC857" : "#9CE6A8";
            settlerSuffix = $"  |  <color={immColor}>{immLabel}</color>";
        }
        string merchantSuffix = TradingPostBuilding.IsAnyMerchantPresent() ? "  |  <color=#FFD966>Merchant!</color>" : string.Empty;
        string raidTimerSuffix = raidMgr != null ? $"  |  <color=#FF9988>{raidMgr.GetNextRaidCountdownLabel()}</color>" : string.Empty;
        if (raidMgr != null && raidMgr.ActiveRaiderCount > 0)
        {
            raidTimerSuffix = $"  |  <color=#FF6B5C>RAIDERS: {raidMgr.ActiveRaiderCount}</color>";
        }

        bool prevSubRich = _subLabelStyle.richText;
        _subLabelStyle.richText = true;
        GUI.Label(new Rect(572f, 8f, Mathf.Max(200f, Screen.width - 788f), 22f), $"{seasonPrefix}{approvalInline}{settlerSuffix}{merchantSuffix}{raidTimerSuffix}", _subLabelStyle);
        _subLabelStyle.richText = prevSubRich;

        // Clickable Idle Villager badge on the right side of the top bar (left of Menu Esc button).
        int idleCount = RTSUnitSelector.CountIdleCivilians();
        Color prevIdleBg = GUI.backgroundColor;
        Color prevIdleContent = GUI.contentColor;
        GUI.backgroundColor = idleCount > 0 ? new Color(0.95f, 0.76f, 0.30f, 1f) : new Color(0.45f, 0.45f, 0.48f, 0.85f);
        GUI.contentColor = idleCount > 0 ? new Color(1.0f, 0.96f, 0.82f, 1f) : new Color(0.75f, 0.75f, 0.78f, 0.9f);
        if (GUI.Button(new Rect(Screen.width - 210f, 4f, 92f, 28f), $"Idle: {idleCount} (I)", _buttonStyle))
        {
            if (unitSelector == null) unitSelector = FindAnyObjectByType<RTSUnitSelector>();
            if (unitSelector != null) unitSelector.FocusNextIdleVillager();
        }
        GUI.backgroundColor = prevIdleBg;
        GUI.contentColor = prevIdleContent;

        // Compact single-row Command Bar directly beneath the top bar.
        float statusPanelW = 240f;
        if (approvalMgr != null) statusPanelW += 138f;
        statusPanelW += 92f;
        if (muster != null) statusPanelW += 114f;
        if (raidMgr != null) statusPanelW += 108f;

        Rect statusPanelRect = new Rect(8f, 40f, statusPanelW, 36f);
        ActiveHudRects.Add(statusPanelRect);
        GUI.Box(statusPanelRect, GUIContent.none, _boxStyle);

        float btnY = 44f;
        float btnX = 14f;
        if (tm != null)
        {
            bool prevSpdEn = GUI.enabled;
            GUI.enabled = !TimeManager.IsSpeedLockedByLan;
            string speedLabel = $"Speed: {tm.GetSpeedLabel()}";
            if (GUI.Button(new Rect(btnX, btnY, 106f, 28f), speedLabel, _buttonStyle))
            {
                tm.CycleSpeed();
            }
            GUI.enabled = prevSpdEn;

            btnX += 112f;
        }

        if (approvalMgr != null)
        {
            int projNet = approvalMgr.ProjectedMonthlyNetGold;
            string sign = projNet >= 0 ? "+" : "";
            string taxBtnLabel = $"Tax: {VillageApprovalManager.GetTaxLevelLabel(approvalMgr.currentTaxLevel)} ({sign}{projNet}G)";
            Color prevTaxCol = GUI.contentColor;
            GUI.contentColor = new Color(1.0f, 0.88f, 0.42f, 1f);
            if (GUI.Button(new Rect(btnX, btnY, 134f, 28f), taxBtnLabel, _buttonStyle))
            {
                approvalMgr.CycleTaxLevel();
            }
            GUI.contentColor = prevTaxCol;

            btnX += 140f;
        }

        {
            bool paintingRoads = DirtRoadSystem.IsPaintingRoads;
            Color prevRoadBg = GUI.backgroundColor;
            GUI.backgroundColor = paintingRoads ? new Color(0.92f, 0.74f, 0.34f, 1f) : Color.white;
            if (GUI.Button(new Rect(btnX, btnY, 86f, 28f), paintingRoads ? "Road: ON" : "Road (R)", _buttonStyle))
            {
                DirtRoadSystem roadSys = DirtRoadSystem.EnsureInstance();
                if (roadSys != null) roadSys.ToggleRoadPaintMode();
            }
            GUI.backgroundColor = prevRoadBg;
            btnX += 92f;
        }

        if (muster != null)
        {
            bool hasMustered = muster.HasAnyMusteredUnits;
            string musterLabel = MusterManager.IsAwaitingMusterTarget
                ? "Cancel (Esc)"
                : (hasMustered ? "Stand Down" : "Muster (M)");

            if (GUI.Button(new Rect(btnX, btnY, 108f, 28f), musterLabel, _buttonStyle))
            {
                if (MusterManager.IsAwaitingMusterTarget)
                {
                    muster.CancelMusterTargeting();
                }
                else
                {
                    GameCommandDispatcher.Dispatch(new MusterCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        standDown = hasMustered,
                        localMusterManager = muster
                    });
                }
            }

            btnX += 114f;
        }

        if (raidMgr != null)
        {
            Color prevContent = GUI.contentColor;
            GUI.contentColor = new Color(1.0f, 0.52f, 0.45f, 1f);
            if (GUI.Button(new Rect(btnX, btnY, 98f, 28f), "Raid! (F8)", _buttonStyle))
            {
                raidMgr.SpawnRaiderWave();
            }

            GUI.contentColor = prevContent;
        }

        // Top-right compact Menu (Esc) button (opens Main Menu with Audio, Graphics, Save [F5], and Load [F9]).
        {
            const float btnW = 108f;
            const float btnH = 30f;
            const float pad = 8f;
            float panelW = btnW + pad * 2f;
            float panelH = btnH + pad * 2f;
            Rect menuPanelRect = new Rect(Screen.width - panelW - 16f, 16f, panelW, panelH);
            ActiveHudRects.Add(menuPanelRect);

            GUI.Box(menuPanelRect, GUIContent.none, _boxStyle);

            if (GUI.Button(new Rect(menuPanelRect.x + pad, menuPanelRect.y + pad, btnW, btnH), "Menu (Esc)", _buttonStyle))
            {
                SettingsMenuHUD.EnsureInstance().ToggleMenu();
            }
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

        // Directional Raid Banner Alert (clickable to pan camera to the threatened flank).
        if (raidMgr != null && raidMgr.IsRaidBannerActive)
        {
            const float bannerW = 540f;
            const float bannerH = 34f;
            Rect bannerRect = new Rect((Screen.width - bannerW) * 0.5f, 54f, bannerW, bannerH);
            ActiveHudRects.Add(bannerRect);

            Color prevBg = GUI.backgroundColor;
            Color prevContent = GUI.contentColor;
            GUI.backgroundColor = new Color(0.75f, 0.14f, 0.12f, 0.95f);
            GUI.contentColor = new Color(1.0f, 0.92f, 0.72f, 1f);

            int activeCount = raidMgr.ActiveRaiderCount;
            string countText = activeCount > 0 ? $"{activeCount} raiders active" : $"{raidMgr.LastRaidWaveSize} raiders spotted";
            string bannerLabel = $"! RAID WAVE {raidMgr.WaveNumber}  Ã¢â‚¬â€  {countText} ({raidMgr.LastRaidDirectionLabel})  [Click to Focus]";
            if (GUI.Button(bannerRect, bannerLabel, _buttonStyle))
            {
                raidMgr.FocusCameraOnLastRaid();
            }

            GUI.backgroundColor = prevBg;
            GUI.contentColor = prevContent;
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
        else if (DirtRoadSystem.IsPaintingRoads)
        {
            DirtRoadSystem roadSys = DirtRoadSystem.Instance;
            bool isStone = roadSys != null && roadSys.ActiveBrushTier == RoadTier.Stone;

            const float hintW = 760f;
            const float hintH = 36f;
            BuildBarHUD buildBar = FindAnyObjectByType<BuildBarHUD>();
            float hintY = (buildBar != null && buildBar.IsMenuOpen) ? Screen.height - 236f : Screen.height - 114f;
            Rect hintRect = new Rect((Screen.width - hintW) * 0.5f, hintY, hintW, hintH);
            ActiveHudRects.Add(hintRect);
            GUI.Box(hintRect, GUIContent.none, _boxStyle);

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = !isStone ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
            if (GUI.Button(new Rect(hintRect.x + 8f, hintRect.y + 4f, 160f, 28f), "[1] Dirt (Free +15%)", _buttonStyle))
            {
                roadSys?.SetBrushTier(RoadTier.Dirt);
            }

            GUI.backgroundColor = isStone ? new Color(0.70f, 0.85f, 1.0f) : Color.white;
            if (GUI.Button(new Rect(hintRect.x + 174f, hintRect.y + 4f, 172f, 28f), "[2] Stone (1S +30%)", _buttonStyle))
            {
                roadSys?.SetBrushTier(RoadTier.Stone);
            }
            GUI.backgroundColor = prevBg;

            string modeTip;
            if (roadSys != null && roadSys.HasPendingStartPoint)
            {
                string costPart = isStone ? $" ({roadSys.PreviewStoneCost}S)" : " (Free)";
                modeTip = $"Click End to build {roadSys.PreviewLengthMeters:0}m{costPart}  |  Shift+Click: Chain  |  RMB: Cancel";
            }
            else
            {
                modeTip = isStone
                    ? "Click Start -> Click End for Stone Path (+30% SPD, 1S/3m)  |  RMB/Esc: Exit"
                    : "Click Start -> Click End for Dirt Path (+15% SPD, Free)  |  RMB/Esc: Exit";
            }
            GUI.Label(new Rect(hintRect.x + 354f, hintRect.y + 6f, hintW - 362f, 24f), modeTip, _statusLabelStyle);
        }

        // Draw lightweight world-space mini health bars above any damaged or selected unit.
        DrawUnitHealthBars();
        DrawAltResourceNodeLabels();
        DrawHoveredResourceNodeTooltip();
        DrawHoveredVillagerNameplate();
        DrawControlGroupChips();
        DrawOpenTopDropdown(displayedFood, dailyDemand, starving, dailyFirewood, freezing, swordsCount, spearsCount, bowsCount, xbowsCount, shieldsCount);

        // Multi-unit group selection summary panel.
        if (_groupSelection.Count > 1)
        {
            if (Time.unscaledTime >= _groupNextRefreshTime)
            {
                RebuildGroupSummary();
            }

            float groupW = Mathf.Min(Screen.width - 32f, 520f);
            float groupH = 56f;
            float gx = Mathf.Round((Screen.width - groupW) * 0.5f);
            float gy = Mathf.Max(88f, Screen.height - groupH - 58f);
            Rect groupRect = new Rect(gx, gy, groupW, groupH);
            ActiveHudRects.Add(groupRect);
            GUI.Box(groupRect, GUIContent.none, _boxStyle);
            GUI.Label(new Rect(gx + 12f, gy + 4f, groupW - 24f, 22f), _groupHeaderLine, _subLabelStyle);
            DrawHealthBarRect(new Rect(gx + 12f, gy + 30f, 110f, 12f), _groupAvgHealth);
            GUI.Label(new Rect(gx + 130f, gy + 26f, groupW - 142f, 22f), _groupBreakdownLine, _skillsLabelStyle);
        }

        // Selected single villager info panel (clean 3-tab layout: Overview | Skills | Loadout).
        if (!string.IsNullOrEmpty(_selectedVillagerHeader) && _selectedVillager != null)
        {
            DrawSelectedUnitTabbedPanel();
            return;
        }

        // Selected landmark / building info panel (hidden while the full Technology Tree window is open so they never overlap).
        if (_selectedLandmark != null && _selectedLandmarkLevel != null && !(TechTreeHUD.Instance != null && TechTreeHUD.Instance.IsOpen))
        {
            bool isUnderConstruction = _selectedLandmarkConstruction != null && !_selectedLandmarkConstruction.IsComplete;
            bool hasHouse = !isUnderConstruction && _selectedLandmarkHouse != null;
            bool hasStorageNode = !isUnderConstruction && !hasHouse && _selectedLandmarkStorage != null;
            bool hasInventory = !isUnderConstruction && !hasHouse && _selectedLandmarkInventory != null;
            bool hasTraining = !isUnderConstruction && _selectedLandmarkTraining != null;
            bool hasDefense = !isUnderConstruction && _selectedLandmarkDefense != null;
            bool hasResearchHall = !isUnderConstruction && _selectedLandmarkResearchHall != null;
            bool hasBlacksmith = !isUnderConstruction && _selectedLandmarkBlacksmith != null;
            bool hasArmorer = !isUnderConstruction && _selectedLandmarkArmorer != null;
            bool hasShieldmaker = !isUnderConstruction && _selectedLandmarkShieldmaker != null;
            bool hasRefinery = !isUnderConstruction && _selectedLandmarkRefinery != null;
            bool hasFishermanHut = !isUnderConstruction && _selectedLandmarkFishermanHut != null;
            bool hasForesterLodge = !isUnderConstruction && _selectedLandmarkForesterLodge != null;
            bool hasWoodcutter = !isUnderConstruction && _selectedLandmarkWoodcutter != null;
            bool hasStoneCamp = !isUnderConstruction && _selectedLandmarkStoneCamp != null;
            bool hasPasture = !isUnderConstruction && _selectedLandmarkPasture != null;
            bool hasSiegeWorkshop = !isUnderConstruction && _selectedLandmarkSiegeWorkshop != null;
            bool hasMiningPit = !isUnderConstruction && _selectedLandmarkMiningPit != null;
            bool hasSmelter = !isUnderConstruction && _selectedLandmarkSmelter != null;
            bool hasTradingPost = !isUnderConstruction && _selectedLandmarkTradingPost != null;
            string upgradeTechLock = _selectedLandmark.GetUpgradeTechLockReason();
            bool hasUpgradeTechLock = !isUnderConstruction && !_selectedLandmarkLevel.IsMaxLevel && !string.IsNullOrEmpty(upgradeTechLock);
            string upgradeBenefits = (!isUnderConstruction && !_selectedLandmarkLevel.IsMaxLevel)
                ? _selectedLandmark.GetNextUpgradeBenefitsSummary()
                : string.Empty;
            bool hasUpgradeBenefits = !string.IsNullOrEmpty(upgradeBenefits);

            bool canDemolish = _selectedLandmark.CanDemolish();
            if (_demolishConfirmLandmark != null &&
                (_demolishConfirmLandmark != _selectedLandmark ||
                 (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)))
            {
                _demolishConfirmLandmark = null;
            }

            float panelHeight = isUnderConstruction ? 136f : 108f;
            if (canDemolish)
            {
                panelHeight += 38f;
            }
            float upgradeBenefitsHeight = 0f;
            string upgradeBenefitsText = string.Empty;
            if (hasUpgradeBenefits)
            {
                upgradeBenefitsText = $"Lv.{_selectedLandmarkLevel.level + 1} Gain: {upgradeBenefits}";
                bool prevWrap = _skillsLabelStyle.wordWrap;
                _skillsLabelStyle.wordWrap = true;
                upgradeBenefitsHeight = Mathf.Max(22f, _skillsLabelStyle.CalcHeight(new GUIContent(upgradeBenefitsText), 288f) + 4f);
                _skillsLabelStyle.wordWrap = prevWrap;
                panelHeight += upgradeBenefitsHeight + 6f;
            }
            if (hasUpgradeTechLock)
            {
                panelHeight += 22f;
            }
            if (hasHouse)
            {
                panelHeight += VillageApprovalManager.Instance != null ? 132f : 108f;
            }

            if (hasTraining)
            {
                panelHeight += (_selectedLandmarkTraining.IsArcheryRange || _selectedLandmarkTraining.IsBarracks) ? 162f : 96f;
            }

            if (hasResearchHall)
            {
                panelHeight += 116f;
            }

            if (hasBlacksmith)
            {
                panelHeight += 286f;
            }

            if (hasArmorer)
            {
                panelHeight += 236f;
            }

            if (hasShieldmaker)
            {
                panelHeight += 236f;
            }

            if (hasRefinery)
            {
                panelHeight += _selectedLandmarkRefinery.IsTailorWorkshop ? 206f : 172f;
            }

            if (hasFishermanHut)
            {
                panelHeight += 86f;
            }

            if (hasForesterLodge)
            {
                panelHeight += 76f;
            }
            if (hasWoodcutter)
            {
                panelHeight += 74f;
            }
            if (hasStoneCamp)
            {
                panelHeight += 82f;
            }
            if (hasPasture)
            {
                panelHeight += 92f;
            }

            if (hasSiegeWorkshop)
            {
                panelHeight += 182f;
            }

            if (hasMiningPit)
            {
                panelHeight += 96f;
            }

            if (hasSmelter)
            {
                panelHeight += 26f;
            }

            if (hasTradingPost)
            {
                panelHeight += _selectedLandmarkTradingPost.IsMerchantPresent ? 236f : 196f;
            }

            if (hasDefense)
            {
                panelHeight += 26f; // HP row
                if (_selectedLandmarkDefense.NeedsRepair)
                {
                    panelHeight += 34f; // Repair info / Auto-Repair toggle
                }
                if (_selectedLandmarkDefense.SupportsGarrison)
                {
                    panelHeight += 80f; // Garrison row + range/hint + Ungarrison button
                }
                else if (_selectedLandmarkDefense.defenseType == DefenseType.Gate)
                {
                    panelHeight += 60f; // Gate status + Open/Close button
                }
            }

            if (hasStorageNode)
            {
                panelHeight += _selectedLandmarkStorage.role == StorageRole.Deposit ? 132f : 84f;
            }
            else if (hasInventory)
            {
                panelHeight += 26f;
            }

            EnsureParchmentStyles();

            string header = isUnderConstruction
                ? $"{_selectedLandmark.DisplayName} (Building)"
                : $"{_selectedLandmark.DisplayName}  |  Lv. {_selectedLandmarkLevel.level}/{_selectedLandmarkLevel.maxLevel}";
            string roleDesc = _selectedLandmark.GetRoleDescription();

            bool prevTitleWrap = _parchmentTitleStyle.wordWrap;
            TextAnchor prevTitleAlign = _parchmentTitleStyle.alignment;
            _parchmentTitleStyle.wordWrap = true;
            _parchmentTitleStyle.alignment = TextAnchor.UpperLeft;
            float headerH = Mathf.Max(22f, Mathf.Ceil(_parchmentTitleStyle.CalcHeight(new GUIContent(header), 276f)));

            bool prevBodyWrap = _parchmentBodyStyle.wordWrap;
            TextAnchor prevBodyAlign = _parchmentBodyStyle.alignment;
            _parchmentBodyStyle.wordWrap = true;
            _parchmentBodyStyle.alignment = TextAnchor.UpperLeft;
            float roleH = Mathf.Max(18f, Mathf.Ceil(_parchmentBodyStyle.CalcHeight(new GUIContent(roleDesc), 288f)));

            // Add any extra height beyond the baseline 48px reserved for header + role description.
            float extraTopH = Mathf.Max(0f, (headerH + roleH + 10f) - 48f);

            const float panelW = 410f;
            float panelH = Mathf.Max(panelHeight + extraTopH + 22f, 136f);
            float centerX = Mathf.Round((Screen.width - panelW) * 0.5f);
            float centerY = Mathf.Clamp(Mathf.Round((Screen.height - panelH) * 0.5f), 64f, Mathf.Max(64f, Screen.height - panelH - 96f));

            Rect landmarkRect = new Rect(centerX, centerY, panelW, panelH);
            ActiveHudRects.Add(landmarkRect);

            GUI.Box(landmarkRect, GUIContent.none, _parchmentBoxStyle);

            // Top-right [X] close button on the centered parchment sheet.
            if (GUI.Button(new Rect(centerX + panelW - 30f, centerY + 6f, 22f, 20f), "X", _parchmentBtnStyle))
            {
                _parchmentTitleStyle.wordWrap = prevTitleWrap;
                _parchmentTitleStyle.alignment = prevTitleAlign;
                _parchmentBodyStyle.wordWrap = prevBodyWrap;
                _parchmentBodyStyle.alignment = prevBodyAlign;
                if (unitSelector != null) unitSelector.ClearAllSelections();
                else UnbindSelectedLandmark();
                return;
            }

            // Temporarily translate IMGUI coordinates & swap to dark sepia ink styles for high-contrast parchment readability.
            Matrix4x4 prevMatrix = GUI.matrix;
            GUIStyle origLabel = _labelStyle;
            GUIStyle origSub = _subLabelStyle;
            GUIStyle origSkills = _skillsLabelStyle;
            GUIStyle origBtn = _buttonStyle;

            GUI.matrix = Matrix4x4.TRS(new Vector3(centerX - 10f, centerY - 160f, 0f), Quaternion.identity, Vector3.one);
            _labelStyle = _parchmentTitleStyle;
            _subLabelStyle = _parchmentSubStyle;
            _skillsLabelStyle = _parchmentBodyStyle;
            _buttonStyle = _parchmentBtnStyle;

            try
            {
            float y = 172f;
            GUI.Label(new Rect(28f, y, 276f, headerH), header, _labelStyle);
            y += headerH + 4f;

            // Concise building role description (dynamically sized so multi-line text never overlaps).
            GUI.Label(new Rect(28f, y, 288f, roleH), roleDesc, _skillsLabelStyle);
            y += roleH + 6f;

            // Restore default single-line/middle-left alignment for subsequent body rows.
            _parchmentTitleStyle.wordWrap = prevTitleWrap;
            _parchmentTitleStyle.alignment = prevTitleAlign;
            _parchmentBodyStyle.wordWrap = prevBodyWrap;
            _parchmentBodyStyle.alignment = prevBodyAlign;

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
                y += 22f;

                GUI.Label(new Rect(28f, y, 296f, 20f), $"Assigned: {_selectedLandmarkHouse.GetResidentsListLabel()}", _skillsLabelStyle);
                y += 22f;

                if (VillageApprovalManager.Instance != null)
                {
                    int houseTax = VillageApprovalManager.Instance.GetHouseMonthlyTaxYield(_selectedLandmarkHouse);
                    string taxRateName = VillageApprovalManager.GetTaxLevelLabel(VillageApprovalManager.Instance.currentTaxLevel);
                    Color prevHCol = GUI.contentColor;
                    GUI.contentColor = new Color(1.0f, 0.85f, 0.34f, 1f);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Monthly Tax: +{houseTax} Gold ({taxRateName})", _skillsLabelStyle);
                    GUI.contentColor = prevHCol;
                    y += 24f;
                }

                if (!_selectedLandmarkHouse.HasBackyardExtension)
                {
                    GUI.Label(new Rect(28f, y, 296f, 19f), "Choose Backyard Extension (One-time):", _skillsLabelStyle);
                    y += 20f;

                    BackyardExtensionType[] choices =
                    {
                        BackyardExtensionType.AppleOrchard,
                        BackyardExtensionType.ChickenCoop,
                        BackyardExtensionType.VegetableGarden
                    };
                    string[] labels =
                    {
                        $"Orchard\n({HouseBuilding.OrchardWoodCost}W {HouseBuilding.OrchardGoldCost}G)",
                        $"Coop\n({HouseBuilding.CoopWoodCost}W {HouseBuilding.CoopGoldCost}G)",
                        $"Garden\n({HouseBuilding.GardenWoodCost}W {HouseBuilding.GardenGoldCost}G)"
                    };

                    float cBtnW = 94f;
                    bool prevEnabled = GUI.enabled;
                    for (int c = 0; c < choices.Length; c++)
                    {
                        GUI.enabled = _selectedLandmarkHouse.CanBuildExtension(choices[c]);
                        if (GUI.Button(new Rect(28f + c * (cBtnW + 5f), y, cBtnW, 38f), labels[c], _buttonStyle))
                        {
                            GameCommandDispatcher.Dispatch(new SetHouseBackyardCmd
                            {
                                senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                                houseEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkHouse),
                                extensionType = (int)choices[c],
                                localHouse = _selectedLandmarkHouse
                            });
                        }
                    }
                    GUI.enabled = prevEnabled;
                    y += 44f;
                }
                else
                {
                    string extName = HouseBuilding.GetExtensionDisplayName(_selectedLandmarkHouse.ExtensionType);
                    string itemLabel = _selectedLandmarkHouse.GetExtensionBufferItemLabel();
                    Color prevOCol = GUI.contentColor;
                    GUI.contentColor = new Color(0.68f, 0.94f, 0.62f, 1f);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"{extName}: {_selectedLandmarkHouse.GetOrchardStatusLabel()}", _skillsLabelStyle);
                    GUI.contentColor = prevOCol;
                    y += 22f;

                    int foodInBuf = _selectedLandmarkHouse.OrchardInventory != null
                        ? _selectedLandmarkHouse.OrchardInventory.GetAmount(ResourceType.Food)
                        : 0;
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Backyard Buffer: {foodInBuf} / 12 {itemLabel} (Auto-hauled)", _skillsLabelStyle);
                    y += 24f;
                }
            }

            if (hasTraining)
            {
                if (_selectedLandmarkTraining.IsBarracks || _selectedLandmarkTraining.IsArcheryRange)
                {
                    MilitaryBranch activeBranch = _selectedLandmarkTraining.IsBarracks
                        ? (_selectedLandmarkTraining.trainSpearman ? MilitaryBranch.Spearman : MilitaryBranch.Swordsman)
                        : (_selectedLandmarkTraining.trainCrossbowman ? MilitaryBranch.Crossbowman : MilitaryBranch.Archer);
                    MilitiaTier curTier = (MilitiaTier)Mathf.Clamp(KeepBuilding.CurrentKeepLevel, 1, 3);
                    string curTitle = VillagerCombatStats.GetTieredRoleTitle(activeBranch, curTier);
                    string roman = VillagerCombatStats.GetRomanTier(curTier);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Trains: {curTitle} [Age {roman}]", _subLabelStyle);
                    y += 20f;

                    string nextLine = curTier < MilitiaTier.Tier3
                        ? $"Next: {VillagerCombatStats.GetTieredRoleTitle(activeBranch, curTier + 1)} at Keep Lv. {(int)curTier + 1}"
                        : "Max Age Tier (Age III Stone Keep)";
                    GUI.Label(new Rect(28f, y, 296f, 18f), nextLine, _skillsLabelStyle);
                    y += 20f;
                }
                else
                {
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Trains: {_selectedLandmarkTraining.GetTrainedSkillLabel()}", _skillsLabelStyle);
                    y += 21f;
                }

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
                    int shields = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Shield);
                    Color prevWCol = GUI.contentColor;
                    GUI.contentColor = (spears + swords) > 0 ? new Color(0.55f, 0.92f, 0.58f) : new Color(1.0f, 0.78f, 0.44f);
                    GUI.Label(new Rect(28f, y, 296f, 28f), $"Mounts any soldier | Spear({spears}) Sword({swords}) Shield({shields})", _skillsLabelStyle);
                    GUI.contentColor = prevWCol;
                    y += 32f;
                }
                else
                {
                    bool spearSelected = _selectedLandmarkTraining.trainSpearman;
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = !spearSelected ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
                    if (GUI.Button(new Rect(28f, y, 142f, 34f), "Swordsman\n(1 Sword)", _buttonStyle))
                    {
                        _selectedLandmarkTraining.SetTrainSpearman(false);
                    }

                    GUI.backgroundColor = spearSelected ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
                    if (GUI.Button(new Rect(176f, y, 146f, 34f), "Spearman\n(1 Spear)", _buttonStyle))
                    {
                        _selectedLandmarkTraining.SetTrainSpearman(true);
                    }
                    GUI.backgroundColor = prevBg;
                    y += 40f;

                    ResourceType reqWeapon = _selectedLandmarkTraining.GetRequiredWeapon();
                    int townWeapons = BlacksmithProduction.GetTotalVillageWeaponCount(reqWeapon);
                    int townShields = BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Shield);
                    Color prevWCol = GUI.contentColor;
                    GUI.contentColor = townWeapons > 0 ? new Color(0.55f, 0.92f, 0.58f) : new Color(1.0f, 0.58f, 0.44f);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Req: 1 {reqWeapon} (Stock: {townWeapons})  |  Shields: {townShields}", _skillsLabelStyle);
                    GUI.contentColor = prevWCol;
                    y += 26f;
                }
            }

            if (hasBlacksmith)
            {
                DrawWorkshopWorkerRow(ref y, "Smiths", _selectedLandmarkBlacksmith);

                BlacksmithProduction.GetRecipeInputs(_selectedLandmarkBlacksmith.activeRecipe, out ResourceType mType, out _, out ResourceType tType, out _);
                int inMetal = _selectedLandmarkBlacksmith.GetLocalInputAmount(mType);
                int inTimber = _selectedLandmarkBlacksmith.GetLocalInputAmount(tType);
                GUI.Label(new Rect(28f, y, 296f, 18f), $"Forge Inputs: {inMetal} {mType}  |  {inTimber} {tType}", _skillsLabelStyle);
                y += 22f;

                // 4 Selectable Weapon recipes (Shields -> Shieldmaker, Armor -> Armorer).
                WeaponRecipeType[] recipes = { WeaponRecipeType.Sword, WeaponRecipeType.Bow, WeaponRecipeType.Spear, WeaponRecipeType.Crossbow };
                float btnW = 144f;
                float btnH = 34f;
                for (int r = 0; r < recipes.Length; r++)
                {
                    WeaponRecipeType rec = recipes[r];
                    int col = r % 2;
                    int row = r / 2;
                    bool isSelectedRec = _selectedLandmarkBlacksmith.activeRecipe == rec;
                    bool isQueuedRec = _selectedLandmarkBlacksmith.QueuedNextRecipe.HasValue && _selectedLandmarkBlacksmith.QueuedNextRecipe.Value == rec;
                    bool isUnlocked = BlacksmithProduction.IsRecipeUnlocked(rec);

                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = isSelectedRec
                        ? new Color(0.95f, 0.78f, 0.34f)
                        : (isQueuedRec
                            ? new Color(0.45f, 0.82f, 0.96f)
                            : (isUnlocked ? Color.white : new Color(0.55f, 0.55f, 0.58f)));

                    string recLabel = !isUnlocked
                        ? $"{rec} [LOCKED]"
                        : (isQueuedRec ? $"{rec} [NEXT]" : $"{rec} ({BlacksmithProduction.GetRecipeCostLabel(rec)})");

                    if (GUI.Button(new Rect(28f + col * (btnW + 6f), y + row * (btnH + 4f), btnW, btnH), recLabel, _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkBlacksmith),
                            recipeIndex = (int)rec,
                            changeRecipe = true,
                            localBlacksmith = _selectedLandmarkBlacksmith
                        });
                    }
                    GUI.backgroundColor = prevBg;
                }
                int recipeRows = (recipes.Length + 1) / 2;
                y += recipeRows * (btnH + 4f) + 4f;

                int bsMinSrc = _selectedLandmarkBlacksmith.minSourceStock;
                int prevBsMin = bsMinSrc;
                DrawMinSourceReserveRow(ref y, ref bsMinSrc, _selectedLandmarkBlacksmith.PrimaryInputResource,
                    VillageStockpile.GetTotal(_selectedLandmarkBlacksmith.PrimaryInputResource), _selectedLandmarkBlacksmith.IsBelowMinSourceReserve);
                if (bsMinSrc != prevBsMin)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkBlacksmith),
                        minSourceStock = bsMinSrc,
                        changeMinSource = true,
                        localBlacksmith = _selectedLandmarkBlacksmith
                    });
                }

                int bsLim = _selectedLandmarkBlacksmith.productionLimit;
                int prevBsLim = bsLim;
                DrawProductionLimitRow(ref y, ref bsLim,
                    BlacksmithProduction.GetTotalVillageWeaponCount(BlacksmithProduction.GetOutputResource(_selectedLandmarkBlacksmith.activeRecipe)),
                    _selectedLandmarkBlacksmith.IsAtProductionLimit);
                if (bsLim != prevBsLim)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkBlacksmith),
                        productionLimit = bsLim,
                        changeLimit = true,
                        localBlacksmith = _selectedLandmarkBlacksmith
                    });
                }

                // Active crafting progress bar & status line.
                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkBlacksmith.GetStatusSummary(), _skillsLabelStyle);
                y += 21f;

                Rect progBg = new Rect(28f, y, 286f, 10f);
                GUI.DrawTexture(progBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(progBg.x, progBg.y, progBg.width * _selectedLandmarkBlacksmith.NormalizedProgress, progBg.height), _hpAmberTexture);
                y += 18f;
            }

            if (hasArmorer)
            {
                DrawWorkshopWorkerRow(ref y, "Armorers", _selectedLandmarkArmorer);

                int lIn = _selectedLandmarkArmorer.GetLocalInputAmount(ResourceType.Leather);
                int iIn = _selectedLandmarkArmorer.GetLocalInputAmount(ResourceType.IronIngot);
                GUI.Label(new Rect(28f, y, 296f, 18f), $"Workshop Inputs: {lIn} Leather  |  {iIn} IronIngots", _skillsLabelStyle);
                y += 22f;

                ArmorRecipeType[] aRecipes = { ArmorRecipeType.LeatherArmor, ArmorRecipeType.MailArmor };
                for (int ar = 0; ar < aRecipes.Length; ar++)
                {
                    ArmorRecipeType rec = aRecipes[ar];
                    bool isSel = _selectedLandmarkArmorer.activeRecipe == rec;
                    bool isQ = _selectedLandmarkArmorer.QueuedNextRecipe.HasValue && _selectedLandmarkArmorer.QueuedNextRecipe.Value == rec;
                    bool isUnl = _selectedLandmarkArmorer.IsRecipeUnlocked(rec);

                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = isSel ? new Color(0.95f, 0.78f, 0.34f)
                        : (isQ ? new Color(0.45f, 0.82f, 0.96f) : (isUnl ? Color.white : new Color(0.55f, 0.55f, 0.58f)));

                    string lbl = !isUnl ? "Mail [Keep Lv.2]"
                        : (isQ ? $"{rec} [NEXT]" : ArmorerProduction.GetRecipeLabel(rec));

                    if (GUI.Button(new Rect(28f + ar * 150f, y, 144f, 34f), lbl, _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkArmorer),
                            recipeIndex = (int)rec,
                            changeRecipe = true,
                            localArmorer = _selectedLandmarkArmorer
                        });
                    }
                    GUI.backgroundColor = prevBg;
                }
                y += 40f;

                int armMin = _selectedLandmarkArmorer.minSourceStock;
                int prevArmMin = armMin;
                DrawMinSourceReserveRow(ref y, ref armMin, _selectedLandmarkArmorer.PrimaryInputResource,
                    VillageStockpile.GetTotal(_selectedLandmarkArmorer.PrimaryInputResource), _selectedLandmarkArmorer.IsBelowMinSourceReserve);
                if (armMin != prevArmMin)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkArmorer),
                        minSourceStock = armMin,
                        changeMinSource = true,
                        localArmorer = _selectedLandmarkArmorer
                    });
                }

                int armLim = _selectedLandmarkArmorer.productionLimit;
                int prevArmLim = armLim;
                DrawProductionLimitRow(ref y, ref armLim,
                    VillageStockpile.GetTotal(_selectedLandmarkArmorer.PrimaryOutputResource),
                    _selectedLandmarkArmorer.IsAtProductionLimit);
                if (armLim != prevArmLim)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkArmorer),
                        productionLimit = armLim,
                        changeLimit = true,
                        localArmorer = _selectedLandmarkArmorer
                    });
                }

                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkArmorer.GetStatusSummary(), _skillsLabelStyle);
                y += 22f;

                Rect armProgBg = new Rect(28f, y, 286f, 10f);
                GUI.DrawTexture(armProgBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(armProgBg.x, armProgBg.y, armProgBg.width * _selectedLandmarkArmorer.NormalizedProgress, armProgBg.height), _hpAmberTexture);
                y += 18f;
            }

            if (hasShieldmaker)
            {
                DrawWorkshopWorkerRow(ref y, "Joiners", _selectedLandmarkShieldmaker);

                int pIn = _selectedLandmarkShieldmaker.GetLocalInputAmount(ResourceType.Planks);
                int iIn = _selectedLandmarkShieldmaker.GetLocalInputAmount(ResourceType.IronIngot);
                GUI.Label(new Rect(28f, y, 296f, 18f), $"Workshop Inputs: {pIn} Planks  |  {iIn} IronIngots", _skillsLabelStyle);
                y += 22f;

                ShieldRecipeType[] sRecipes = { ShieldRecipeType.WoodenShield, ShieldRecipeType.ReinforcedShield };
                for (int sr = 0; sr < sRecipes.Length; sr++)
                {
                    ShieldRecipeType rec = sRecipes[sr];
                    bool isSel = _selectedLandmarkShieldmaker.activeRecipe == rec;
                    bool isQ = _selectedLandmarkShieldmaker.QueuedNextRecipe.HasValue && _selectedLandmarkShieldmaker.QueuedNextRecipe.Value == rec;
                    bool isUnl = _selectedLandmarkShieldmaker.IsRecipeUnlocked(rec);

                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = isSel ? new Color(0.95f, 0.78f, 0.34f)
                        : (isQ ? new Color(0.45f, 0.82f, 0.96f) : (isUnl ? Color.white : new Color(0.55f, 0.55f, 0.58f)));

                    string lbl = !isUnl ? "Reinforced [Lv.2]"
                        : (isQ ? $"{rec} [NEXT]" : ShieldmakerProduction.GetRecipeLabel(rec));

                    if (GUI.Button(new Rect(28f + sr * 150f, y, 144f, 34f), lbl, _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkShieldmaker),
                            recipeIndex = (int)rec,
                            changeRecipe = true,
                            localShieldmaker = _selectedLandmarkShieldmaker
                        });
                    }
                    GUI.backgroundColor = prevBg;
                }
                y += 40f;

                int smMin = _selectedLandmarkShieldmaker.minSourceStock;
                int prevSmMin = smMin;
                DrawMinSourceReserveRow(ref y, ref smMin, ResourceType.Planks,
                    VillageStockpile.GetTotal(ResourceType.Planks), _selectedLandmarkShieldmaker.IsBelowMinSourceReserve);
                if (smMin != prevSmMin)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkShieldmaker),
                        minSourceStock = smMin,
                        changeMinSource = true,
                        localShieldmaker = _selectedLandmarkShieldmaker
                    });
                }

                int curLimit = _selectedLandmarkShieldmaker.productionLimit;
                int prevLimit = curLimit;
                DrawProductionLimitRow(ref y, ref curLimit,
                    BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Shield),
                    _selectedLandmarkShieldmaker.IsAtProductionLimit);
                if (curLimit != prevLimit)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkShieldmaker),
                        productionLimit = curLimit,
                        changeLimit = true,
                        localShieldmaker = _selectedLandmarkShieldmaker
                    });
                }

                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkShieldmaker.GetStatusSummary(), _skillsLabelStyle);
                y += 22f;

                Rect smProgBg = new Rect(28f, y, 286f, 10f);
                GUI.DrawTexture(smProgBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(smProgBg.x, smProgBg.y, smProgBg.width * _selectedLandmarkShieldmaker.NormalizedProgress, smProgBg.height), _hpAmberTexture);
                y += 18f;
            }

            if (hasResearchHall)
            {
                TechManager techMgr = TechManager.Instance;
                float speed = techMgr != null ? techMgr.GetResearchSpeedMultiplier() : 1f;
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Scholars: {_selectedLandmarkResearchHall.ActiveScholarCount} / {_selectedLandmarkResearchHall.maxScholars}  (Speed: {speed:0.0}x)", _subLabelStyle);
                y += 22f;

                if (techMgr != null && techMgr.ActiveTech != null)
                {
                    int pct = Mathf.RoundToInt(techMgr.NormalizedProgress * 100f);
                    GUI.Label(new Rect(28f, y, 296f, 18f),
                        $"Researching: {techMgr.ActiveTech.displayName} — {pct}% ({techMgr.GetFormattedRemainingTime()})", _skillsLabelStyle);
                    y += 20f;

                    Rect barBg = new Rect(28f, y, 286f, 10f);
                    if (_hpBgTexture != null) GUI.DrawTexture(barBg, _hpBgTexture);
                    if (_hpAmberTexture != null) GUI.DrawTexture(new Rect(barBg.x + 1f, barBg.y + 1f, (barBg.width - 2f) * techMgr.NormalizedProgress, barBg.height - 2f), _hpAmberTexture);
                    y += 16f;

                    bool techOpen = TechTreeHUD.Instance != null && TechTreeHUD.Instance.IsOpen;
                    string techBtnLabel = techOpen ? "Close Tech [T]" : "Tech Tree [T]";
                    if (GUI.Button(new Rect(28f, y, 140f, 28f), techBtnLabel, _buttonStyle))
                    {
                        TechTreeHUD.EnsureInstance().TogglePanel();
                    }

                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.72f, 0.28f, 0.22f);
                    if (GUI.Button(new Rect(174f, y, 140f, 28f), "Cancel Research", _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new CancelResearchCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            refundFraction = techMgr.cancelRefundFraction
                        });
                    }
                    GUI.backgroundColor = prevBg;
                    y += 34f;
                }
                else
                {
                    GUI.Label(new Rect(28f, y, 296f, 20f), "Active: Idle (Right-click to assign Scholars)", _skillsLabelStyle);
                    y += 24f;

                    bool techOpen = TechTreeHUD.Instance != null && TechTreeHUD.Instance.IsOpen;
                    string techBtnLabel = techOpen ? "Close Tech Tree [T]" : "Open Tech Tree [T]";
                    if (GUI.Button(new Rect(28f, y, 185f, 28f), techBtnLabel, _buttonStyle))
                    {
                        TechTreeHUD.EnsureInstance().TogglePanel();
                    }
                    y += 34f;
                }
            }

            if (hasRefinery)
            {
                DrawWorkshopWorkerRow(ref y, "Workers", _selectedLandmarkRefinery);

                int localIn = _selectedLandmarkRefinery.GetLocalInputAmount(_selectedLandmarkRefinery.inputResource);
                GUI.Label(new Rect(28f, y, 296f, 19f), $"Recipe: {_selectedLandmarkRefinery.GetRecipeSummary()}  |  In: {localIn}", _skillsLabelStyle);
                y += 20f;

                if (_selectedLandmarkRefinery.IsTailorWorkshop)
                {
                    bool isCloth = _selectedLandmarkRefinery.outputResource == ResourceType.Clothing;
                    Color prevB = GUI.backgroundColor;
                    GUI.backgroundColor = !isCloth ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
                    if (GUI.Button(new Rect(28f, y, 142f, 26f), "Leather Armor (2L)", _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkRefinery),
                            recipeIndex = 0,
                            changeRecipe = true,
                            localRefinery = _selectedLandmarkRefinery
                        });
                    }
                    bool tailorUnlocked = TechManager.CheckRequirement("tailoring");
                    GUI.backgroundColor = isCloth ? new Color(0.95f, 0.78f, 0.34f) : (tailorUnlocked ? Color.white : new Color(0.6f, 0.6f, 0.62f));
                    if (GUI.Button(new Rect(176f, y, 146f, 26f), tailorUnlocked ? "Clothing (2 Wool)" : "Clothing [Tailoring]", _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkRefinery),
                            recipeIndex = 1,
                            changeRecipe = true,
                            localRefinery = _selectedLandmarkRefinery
                        });
                    }
                    GUI.backgroundColor = prevB;
                    y += 32f;
                }

                int refMin = _selectedLandmarkRefinery.minSourceStock;
                int prevRefMin = refMin;
                DrawMinSourceReserveRow(ref y, ref refMin, _selectedLandmarkRefinery.inputResource,
                    VillageStockpile.GetTotal(_selectedLandmarkRefinery.inputResource), _selectedLandmarkRefinery.IsBelowMinSourceReserve);
                if (refMin != prevRefMin)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkRefinery),
                        minSourceStock = refMin,
                        changeMinSource = true,
                        localRefinery = _selectedLandmarkRefinery
                    });
                }

                int refLim = _selectedLandmarkRefinery.productionLimit;
                int prevRefLim = refLim;
                DrawProductionLimitRow(ref y, ref refLim,
                    VillageStockpile.GetTotal(_selectedLandmarkRefinery.outputResource),
                    _selectedLandmarkRefinery.IsAtProductionLimit);
                if (refLim != prevRefLim)
                {
                    GameCommandDispatcher.Dispatch(new SetWorkshopConfigCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workshopEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkRefinery),
                        productionLimit = refLim,
                        changeLimit = true,
                        localRefinery = _selectedLandmarkRefinery
                    });
                }

                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkRefinery.GetStatusSummary(), _skillsLabelStyle);
                y += 21f;

                Rect refProgBg = new Rect(28f, y, 286f, 10f);
                GUI.DrawTexture(refProgBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(refProgBg.x, refProgBg.y, refProgBg.width * _selectedLandmarkRefinery.NormalizedProgress, refProgBg.height), _hpAmberTexture);
                y += 18f;
            }

            if (hasFishermanHut)
            {
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Fishermen: {_selectedLandmarkFishermanHut.ActiveFishermanCount} / {_selectedLandmarkFishermanHut.maxFishermen} ({_selectedLandmarkFishermanHut.GetAssignedFishermenLabel()})", _subLabelStyle);
                y += 22f;

                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkFishermanHut.GetStatusSummary(), _skillsLabelStyle);
                y += 21f;

                Rect fishProgBg = new Rect(28f, y, 286f, 10f);
                GUI.DrawTexture(fishProgBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(fishProgBg.x, fishProgBg.y, fishProgBg.width * _selectedLandmarkFishermanHut.NormalizedProgress, fishProgBg.height), _hpGreenTexture);
                y += 18f;
            }

            if (hasForesterLodge)
            {
                GUI.Label(new Rect(28f, y + 2f, 202f, 20f), $"Foresters: {_selectedLandmarkForesterLodge.ActiveForesterCount} / {_selectedLandmarkForesterLodge.maxForesters}", _subLabelStyle);
                bool prevFEn = GUI.enabled;
                GUI.enabled = _selectedLandmarkForesterLodge.ActiveForesterCount > 0;
                if (GUI.Button(new Rect(236f, y, 36f, 22f), "-", _buttonStyle))
                {
                    GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkForesterLodge),
                        unassignOne = true,
                        localForester = _selectedLandmarkForesterLodge
                    });
                }
                GUI.enabled = _selectedLandmarkForesterLodge.ActiveForesterCount < _selectedLandmarkForesterLodge.maxForesters;
                if (GUI.Button(new Rect(276f, y, 36f, 22f), "+", _buttonStyle))
                {
                    RTSVillager avail = RTSVillager.FindNearestAvailableWorker(_selectedLandmarkForesterLodge.transform.position, GameCommandDispatcher.LocalPlayerFactionId);
                    if (avail != null)
                    {
                        GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            unitEntityIds = new[] { GameCommandDispatcher.GetEntityId(avail) },
                            workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkForesterLodge),
                            localUnits = new[] { avail },
                            localForester = _selectedLandmarkForesterLodge
                        });
                    }
                    else InventoryHUD.ShowStatusMessage("No idle unassigned villagers available!", 2.2f);
                }
                GUI.enabled = prevFEn;
                y += 26f;
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Assigned: {_selectedLandmarkForesterLodge.GetAssignedForestersLabel()}", _skillsLabelStyle);
                y += 22f;
                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkForesterLodge.GetStatusSummary(), _skillsLabelStyle);
                y += 24f;
            }

            if (hasPasture)
            {
                GUI.Label(new Rect(28f, y + 2f, 202f, 20f), $"Herders: {_selectedLandmarkPasture.ActiveWorkerCount} / {_selectedLandmarkPasture.maxWorkers}", _subLabelStyle);
                bool prevPEn = GUI.enabled;
                GUI.enabled = _selectedLandmarkPasture.ActiveWorkerCount > 0;
                if (GUI.Button(new Rect(236f, y, 36f, 22f), "-", _buttonStyle))
                {
                    GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkPasture),
                        unassignOne = true,
                        localPasture = _selectedLandmarkPasture
                    });
                }
                GUI.enabled = _selectedLandmarkPasture.ActiveWorkerCount < _selectedLandmarkPasture.maxWorkers;
                if (GUI.Button(new Rect(276f, y, 36f, 22f), "+", _buttonStyle))
                {
                    RTSVillager avail = RTSVillager.FindNearestAvailableWorker(_selectedLandmarkPasture.transform.position, GameCommandDispatcher.LocalPlayerFactionId);
                    if (avail != null)
                    {
                        GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            unitEntityIds = new[] { GameCommandDispatcher.GetEntityId(avail) },
                            workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkPasture),
                            localUnits = new[] { avail },
                            localPasture = _selectedLandmarkPasture
                        });
                    }
                    else InventoryHUD.ShowStatusMessage("No idle unassigned villagers available!", 2.2f);
                }
                GUI.enabled = prevPEn;
                y += 26f;
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Assigned: {_selectedLandmarkPasture.GetAssignedWorkersLabel()}", _skillsLabelStyle);
                y += 20f;
                Color prevPCol = GUI.contentColor;
                if (_selectedLandmarkPasture.ActiveWorkerCount <= 0) GUI.contentColor = new Color(0.85f, 0.28f, 0.16f);
                GUI.Label(new Rect(28f, y, 296f, 20f), _selectedLandmarkPasture.GetStatusSummary(), _skillsLabelStyle);
                GUI.contentColor = prevPCol;
                y += 22f;
                Rect pProgBg = new Rect(28f, y, 286f, 10f);
                GUI.DrawTexture(pProgBg, _hpBgTexture);
                GUI.DrawTexture(new Rect(pProgBg.x, pProgBg.y, pProgBg.width * _selectedLandmarkPasture.NormalizedProgress, pProgBg.height), _hpGreenTexture);
                y += 18f;
            }

            if (hasWoodcutter)
            {
                GUI.Label(new Rect(28f, y + 2f, 202f, 20f), $"Woodcutters: {_selectedLandmarkWoodcutter.ActiveWoodcutterCount} / {_selectedLandmarkWoodcutter.maxWoodcutters}", _subLabelStyle);
                bool prevWEn = GUI.enabled;
                GUI.enabled = _selectedLandmarkWoodcutter.ActiveWoodcutterCount > 0;
                if (GUI.Button(new Rect(236f, y, 36f, 22f), "-", _buttonStyle))
                {
                    GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkWoodcutter),
                        unassignOne = true,
                        localWoodcutter = _selectedLandmarkWoodcutter
                    });
                }
                GUI.enabled = _selectedLandmarkWoodcutter.ActiveWoodcutterCount < _selectedLandmarkWoodcutter.maxWoodcutters;
                if (GUI.Button(new Rect(276f, y, 36f, 22f), "+", _buttonStyle))
                {
                    RTSVillager avail = RTSVillager.FindNearestAvailableWorker(_selectedLandmarkWoodcutter.transform.position, GameCommandDispatcher.LocalPlayerFactionId);
                    if (avail != null)
                    {
                        GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            unitEntityIds = new[] { GameCommandDispatcher.GetEntityId(avail) },
                            workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkWoodcutter),
                            localUnits = new[] { avail },
                            localWoodcutter = _selectedLandmarkWoodcutter
                        });
                    }
                    else InventoryHUD.ShowStatusMessage("No idle unassigned villagers available!", 2.2f);
                }
                GUI.enabled = prevWEn;
                y += 26f;
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Assigned: {_selectedLandmarkWoodcutter.GetAssignedWoodcuttersLabel()}", _skillsLabelStyle);
                y += 22f;
            }

            if (hasStoneCamp)
            {
                GUI.Label(new Rect(28f, y + 2f, 202f, 20f), $"Miners: {_selectedLandmarkStoneCamp.ActiveMinerCount} / {_selectedLandmarkStoneCamp.maxMiners}", _subLabelStyle);
                bool prevSEn = GUI.enabled;
                GUI.enabled = _selectedLandmarkStoneCamp.ActiveMinerCount > 0;
                if (GUI.Button(new Rect(236f, y, 36f, 22f), "-", _buttonStyle))
                {
                    GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkStoneCamp),
                        unassignOne = true,
                        localStoneCamp = _selectedLandmarkStoneCamp
                    });
                }
                GUI.enabled = _selectedLandmarkStoneCamp.ActiveMinerCount < _selectedLandmarkStoneCamp.maxMiners;
                if (GUI.Button(new Rect(276f, y, 36f, 22f), "+", _buttonStyle))
                {
                    RTSVillager avail = RTSVillager.FindNearestAvailableWorker(_selectedLandmarkStoneCamp.transform.position, GameCommandDispatcher.LocalPlayerFactionId);
                    if (avail != null)
                    {
                        GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            unitEntityIds = new[] { GameCommandDispatcher.GetEntityId(avail) },
                            workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkStoneCamp),
                            localUnits = new[] { avail },
                            localStoneCamp = _selectedLandmarkStoneCamp
                        });
                    }
                    else InventoryHUD.ShowStatusMessage("No idle unassigned villagers available!", 2.2f);
                }
                GUI.enabled = prevSEn;
                y += 26f;
                if (GUI.Button(new Rect(28f, y, 284f, 22f), $"Mine Target: {_selectedLandmarkStoneCamp.GetTargetModeLabel()}", _buttonStyle))
                {
                    _selectedLandmarkStoneCamp.CycleTargetMode();
                }
                y += 26f;
                GUI.Label(new Rect(28f, y, 296f, 20f), $"Assigned: {_selectedLandmarkStoneCamp.GetAssignedMinersLabel()}", _skillsLabelStyle);
                y += 22f;
            }

            if (hasSiegeWorkshop)
            {
                if (_selectedLandmarkSiegeWorkshop.IsBuilding)
                {
                    int pct = Mathf.RoundToInt(_selectedLandmarkSiegeWorkshop.NormalizedProgress * 100f);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Constructing {_selectedLandmarkSiegeWorkshop.BuildingType}... {pct}%", _subLabelStyle);
                    y += 22f;
                    Rect siegeProgBg = new Rect(28f, y, 286f, 12f);
                    GUI.DrawTexture(siegeProgBg, _hpBgTexture);
                    GUI.DrawTexture(new Rect(siegeProgBg.x, siegeProgBg.y, siegeProgBg.width * _selectedLandmarkSiegeWorkshop.NormalizedProgress, siegeProgBg.height), _hpGreenTexture);
                    y += 20f;
                }
                else
                {
                    GUI.Label(new Rect(28f, y, 296f, 20f), "Construct Siege Engines:", _subLabelStyle);
                    y += 22f;
                }

                bool prevEn = GUI.enabled;
                GUI.enabled = !_selectedLandmarkSiegeWorkshop.IsBuilding && _selectedLandmarkSiegeWorkshop.CanAfford(SiegeEngineType.BatteringRam);
                if (GUI.Button(new Rect(28f, y, 344f, 26f), $"Build Battering Ram ({SiegeWorkshopBuilding.RamPlanksCost}P {SiegeWorkshopBuilding.RamIngotsCost}I {SiegeWorkshopBuilding.RamGoldCost}G)", _buttonStyle))
                {
                    _selectedLandmarkSiegeWorkshop.TryStartBuild(SiegeEngineType.BatteringRam);
                }
                y += 30f;

                GUI.enabled = !_selectedLandmarkSiegeWorkshop.IsBuilding && _selectedLandmarkSiegeWorkshop.CanAfford(SiegeEngineType.Mangonel);
                if (GUI.Button(new Rect(28f, y, 344f, 26f), $"Build Mangonel ({SiegeWorkshopBuilding.MangonelPlanksCost}P {SiegeWorkshopBuilding.MangonelCutStoneCost}CS {SiegeWorkshopBuilding.MangonelGoldCost}G)", _buttonStyle))
                {
                    _selectedLandmarkSiegeWorkshop.TryStartBuild(SiegeEngineType.Mangonel);
                }
                y += 30f;

                GUI.enabled = !_selectedLandmarkSiegeWorkshop.IsBuilding && _selectedLandmarkSiegeWorkshop.CanAfford(SiegeEngineType.Trebuchet);
                if (GUI.Button(new Rect(28f, y, 344f, 26f), $"Build Trebuchet ({SiegeWorkshopBuilding.TrebuchetPlanksCost}P {SiegeWorkshopBuilding.TrebuchetCutStoneCost}CS {SiegeWorkshopBuilding.TrebuchetGoldCost}G)", _buttonStyle))
                {
                    _selectedLandmarkSiegeWorkshop.TryStartBuild(SiegeEngineType.Trebuchet);
                }
                y += 30f;

                GUI.enabled = !_selectedLandmarkSiegeWorkshop.IsBuilding && _selectedLandmarkSiegeWorkshop.CanAfford(SiegeEngineType.Ballista);
                if (GUI.Button(new Rect(28f, y, 344f, 26f), $"Build Ballista ({SiegeWorkshopBuilding.BallistaPlanksCost}P {SiegeWorkshopBuilding.BallistaIngotsCost}I {SiegeWorkshopBuilding.BallistaGoldCost}G)", _buttonStyle))
                {
                    _selectedLandmarkSiegeWorkshop.TryStartBuild(SiegeEngineType.Ballista);
                }
                GUI.enabled = prevEn;
                y += 32f;
            }

            if (hasMiningPit)
            {
                if (_selectedLandmarkMiningPit.IsActivated)
                {
                    Color prevCol = GUI.contentColor;
                    GUI.contentColor = new Color(0.55f, 0.92f, 0.58f);
                    GUI.Label(new Rect(28f, y, 296f, 22f), $"ACTIVE Ã¢â‚¬â€ Unlimited {_selectedLandmarkMiningPit.MinedResource} Mine", _subLabelStyle);
                    GUI.contentColor = prevCol;
                    y += 24f;
                    GUI.Label(new Rect(28f, y, 296f, 20f), "Right-click with villagers to mine indefinitely", _skillsLabelStyle);
                    y += 26f;
                }
                else
                {
                    GUI.Label(new Rect(28f, y, 296f, 20f), "Sealed Shaft Ã¢â‚¬â€ Pay 50 Gold to activate unlimited mining", _skillsLabelStyle);
                    y += 22f;

                    bool canPay = _selectedLandmarkMiningPit.CanAffordActivation();
                    bool prevEn = GUI.enabled;
                    GUI.enabled = canPay;
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(1.0f, 0.85f, 0.34f);
                    if (GUI.Button(new Rect(28f, y, 220f, 28f), $"Activate Mining Pit ({_selectedLandmarkMiningPit.activationGoldCost}G)", _buttonStyle))
                    {
                        _selectedLandmarkMiningPit.TryActivatePit();
                    }
                    GUI.backgroundColor = prevBg;
                    GUI.enabled = prevEn;
                    y += 34f;
                }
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

            if (hasTradingPost)
            {
                y = DrawTradingPostPanel(y);
            }

            if (hasDefense)
            {
                GUI.Label(new Rect(28f, y, 296f, 22f), $"HP: {_selectedLandmarkDefense.currentHealth} / {_selectedLandmarkDefense.maxHealth}", _subLabelStyle);
                y += 26f;

                if (_selectedLandmarkDefense.NeedsRepair)
                {
                    RaidManager rm = RaidManager.Instance;
                    bool autoRep = rm != null && rm.autoRepairDefenses;
                    ResourceType repMat = _selectedLandmarkDefense.GetRepairResourceType();
                    if (GUI.Button(new Rect(28f, y, 162f, 26f), $"Auto-Repair: {(autoRep ? "ON" : "OFF")}", _buttonStyle))
                    {
                        if (rm != null)
                        {
                            rm.autoRepairDefenses = !rm.autoRepairDefenses;
                            if (rm.autoRepairDefenses) rm.DispatchIdleBuildersToRepairDefenses();
                        }
                    }
                    GUI.Label(new Rect(196f, y + 3f, 130f, 22f), $"Uses: {repMat}", _skillsLabelStyle);
                    y += 34f;
                }

                if (_selectedLandmarkDefense.SupportsGarrison)
                {
                    string garrTitle = _selectedLandmarkDefense.defenseType == DefenseType.Tower ? "Garrison" : "Battlement";
                    GUI.Label(new Rect(28f, y, 296f, 22f), $"{garrTitle}: {_selectedLandmarkDefense.GarrisonCount} / {_selectedLandmarkDefense.maxGarrison} ({_selectedLandmarkDefense.GetGarrisonedNamesLabel()})", _subLabelStyle);
                    y += 22f;

                    float tRange = _selectedLandmarkDefense.GetEffectiveTowerRange(12f);
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Firing Range: {tRange:0}m (+High Ground)", _skillsLabelStyle);
                    y += 22f;

                    if (_selectedLandmarkDefense.GarrisonCount > 0)
                    {
                        if (GUI.Button(new Rect(28f, y, 185f, 28f), "Ungarrison All", _buttonStyle))
                        {
                            _selectedLandmarkDefense.UngarrisonAll();
                        }
                    }
                    else
                    {
                        GUI.Label(new Rect(28f, y, 296f, 20f), "Right-click with Archers to garrison", _skillsLabelStyle);
                    }
                    y += 34f;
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
                bool prevStockWrap = _subLabelStyle.wordWrap;
                _subLabelStyle.wordWrap = true;
                float stockH = Mathf.Max(20f, _subLabelStyle.CalcHeight(new GUIContent(stockLine), 288f));
                GUI.Label(new Rect(28f, y, 288f, stockH), stockLine, _subLabelStyle);
                _subLabelStyle.wordWrap = prevStockWrap;
                y += stockH + 3f;

                GUI.Label(new Rect(28f, y, 288f, 20f), $"Accepts: {_selectedLandmarkStorage.GetAcceptedResourcesLabel()}", _skillsLabelStyle);
                y += 24f;

                if (_selectedLandmarkStorage.role == StorageRole.Deposit)
                {
                    GUI.Label(new Rect(28f, y + 2f, 202f, 20f), $"Haulers: {_selectedLandmarkStorage.AssignedHaulerCount} / {_selectedLandmarkStorage.maxAssignedHaulers}", _subLabelStyle);
                    bool prevHEn = GUI.enabled;
                    GUI.enabled = _selectedLandmarkStorage.AssignedHaulerCount > 0;
                    if (GUI.Button(new Rect(236f, y, 36f, 22f), "-", _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkStorage),
                            unassignOne = true,
                            localStorage = _selectedLandmarkStorage
                        });
                    }
                    GUI.enabled = _selectedLandmarkStorage.AssignedHaulerCount < _selectedLandmarkStorage.maxAssignedHaulers;
                    if (GUI.Button(new Rect(276f, y, 36f, 22f), "+", _buttonStyle))
                    {
                        RTSVillager avail = RTSVillager.FindNearestAvailableWorker(_selectedLandmarkStorage.transform.position, GameCommandDispatcher.LocalPlayerFactionId);
                        if (avail != null)
                        {
                            GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                            {
                                senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                                unitEntityIds = new[] { GameCommandDispatcher.GetEntityId(avail) },
                                workplaceEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmarkStorage),
                                localUnits = new[] { avail },
                                localStorage = _selectedLandmarkStorage
                            });
                        }
                        else InventoryHUD.ShowStatusMessage("No idle unassigned villagers available!", 2.2f);
                    }
                    GUI.enabled = prevHEn;
                    y += 26f;
                    GUI.Label(new Rect(28f, y, 296f, 20f), $"Assigned: {_selectedLandmarkStorage.GetAssignedHaulersLabel()}", _skillsLabelStyle);
                    y += 22f;
                }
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
                if (hasUpgradeBenefits)
                {
                    bool prevBenefitWrap = _skillsLabelStyle.wordWrap;
                    _skillsLabelStyle.wordWrap = true;
                    GUI.Label(new Rect(28f, y, 288f, upgradeBenefitsHeight), upgradeBenefitsText, _skillsLabelStyle);
                    _skillsLabelStyle.wordWrap = prevBenefitWrap;
                    y += upgradeBenefitsHeight + 4f;
                }

                if (hasUpgradeTechLock)
                {
                    bool prevEnabled = GUI.enabled;
                    GUI.enabled = false;
                    GUI.Button(new Rect(28f, y, 210f, 28f), $"Upgrade Locked (Lv.{_selectedLandmarkLevel.level + 1})", _buttonStyle);
                    GUI.enabled = prevEnabled;
                    y += 30f;

                    Color prevColor = GUI.contentColor;
                    GUI.contentColor = new Color(0.68f, 0.16f, 0.10f);
                    GUI.Label(new Rect(28f, y, 286f, 20f), upgradeTechLock, _skillsLabelStyle);
                    GUI.contentColor = prevColor;
                }
                else if (_selectedLandmark.IsUpgrading)
                {
                    int upgPct = Mathf.RoundToInt(_selectedLandmark.NormalizedUpgradeProgress * 100f);
                    GUI.Label(new Rect(28f, y, 286f, 18f),
                        $"Upgrading to Lv.{_selectedLandmarkLevel.level + 1}: {upgPct}% ({_selectedLandmark.GetFormattedUpgradeRemainingTime()})", _skillsLabelStyle);
                    y += 20f;
                    Rect upgBar = new Rect(28f, y, 286f, 10f);
                    if (_hpBgTexture != null) GUI.DrawTexture(upgBar, _hpBgTexture);
                    if (_hpGreenTexture != null) GUI.DrawTexture(new Rect(upgBar.x + 1f, upgBar.y + 1f, (upgBar.width - 2f) * _selectedLandmark.NormalizedUpgradeProgress, upgBar.height - 2f), _hpGreenTexture);
                    y += 16f;
                }
                else
                {
                    string upgradeCostLabel = _selectedLandmark.GetNextUpgradeCostLabel();
                    bool prevEnabled = GUI.enabled;
                    GUI.enabled = _selectedLandmark.CanUpgrade();

                    if (GUI.Button(new Rect(28f, y, 224f, 28f), $"Upgrade ({upgradeCostLabel})", _buttonStyle))
                    {
                        GameCommandDispatcher.Dispatch(new UpgradeBuildingCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            buildingEntityId = GameCommandDispatcher.GetEntityId(_selectedLandmark),
                            localLandmark = _selectedLandmark
                        });
                    }

                    GUI.enabled = prevEnabled;
                    y += 34f;
                }
            }

            if (canDemolish)
            {
                if (hasUpgradeTechLock)
                {
                    y += 24f;
                }

                Color prevBg = GUI.backgroundColor;
                if (_demolishConfirmLandmark == _selectedLandmark)
                {
                    GUI.backgroundColor = new Color(0.82f, 0.22f, 0.18f);
                    if (GUI.Button(new Rect(28f, y, 166f, 26f), "Confirm Demolish", _buttonStyle))
                    {
                        LandmarkInfo target = _selectedLandmark;
                        _demolishConfirmLandmark = null;
                        GameCommandDispatcher.Dispatch(new DemolishBuildingCmd
                        {
                            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                            buildingEntityId = GameCommandDispatcher.GetEntityId(target),
                            refundFraction = LandmarkInfo.DemolishRefundFraction,
                            localLandmark = target
                        });
                    }

                    GUI.backgroundColor = new Color(0.45f, 0.45f, 0.48f);
                    if (GUI.Button(new Rect(200f, y, 82f, 26f), "Cancel", _buttonStyle))
                    {
                        _demolishConfirmLandmark = null;
                    }
                }
                else
                {
                    int refundPct = Mathf.RoundToInt(Mathf.Clamp01(LandmarkInfo.DemolishRefundFraction) * 100f);
                    string demolishLabel = refundPct > 0 ? $"Demolish ({refundPct}% Refund)" : "Demolish Building";
                    GUI.backgroundColor = new Color(0.62f, 0.24f, 0.20f);
                    if (GUI.Button(new Rect(28f, y, 224f, 26f), demolishLabel, _buttonStyle))
                    {
                        _demolishConfirmLandmark = _selectedLandmark;
                    }
                }
                GUI.backgroundColor = prevBg;
            }
            }
            finally
            {
                GUI.matrix = prevMatrix;
                _labelStyle = origLabel;
                _subLabelStyle = origSub;
                _skillsLabelStyle = origSkills;
                _buttonStyle = origBtn;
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
            PlayerSiegeUnit siegeUnit = h.GetComponent<PlayerSiegeUnit>();
            bool isHostile = enemy != null
                || (v != null && FactionUtility.IsHostile(v.factionId, GameCommandDispatcher.LocalPlayerFactionId))
                || (siegeUnit != null && FactionUtility.IsHostile(siegeUnit.factionId, GameCommandDispatcher.LocalPlayerFactionId));
            if (isHostile && !FogOfWarManager.IsWorldPositionVisible(h.transform.position))
            {
                continue;
            }
            bool isEnemy = isHostile;
            bool isSelected = v != null && v.IsSelected;
            bool isDamaged = h.currentHealth < h.maxHealth;

            if (!isEnemy && !isSelected && !isDamaged)
            {
                continue;
            }

            bool isSiege = enemy != null && enemy.isSiegeRam;
            bool isMounted = v != null && v.IsMounted;
            float yOffset = isSiege ? 2.65f : (isMounted ? 1.48f : 1.18f);
            Vector3 worldPos = h.transform.position + Vector3.up * yOffset;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0f)
            {
                continue;
            }

            float barW = isSiege ? 68f : 48f;
            float barH = isSiege ? 8f : 6f;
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

    private float _nextTotalsRefreshTime;

    private void Update()
    {
        UpdateHoveredResourceNode();
        RefreshVillageTotals();
    }

    /// <summary>
    /// Top-left stock readouts show the village-wide total (Woodpile + Woodcutter Lodge, Stone Camp, Granary,
    /// and workshop buffers) since all of it is spendable on construction & upgrades.
    /// </summary>
    private void RefreshVillageTotals()
    {
        if (Time.unscaledTime < _nextTotalsRefreshTime) return;
        _nextTotalsRefreshTime = Time.unscaledTime + 0.25f;

        _wood = VillageStockpile.GetTotal(ResourceType.Wood, stockpileInventory);
        _stone = VillageStockpile.GetTotal(ResourceType.Stone, stockpileInventory);
        _iron = VillageStockpile.GetTotal(ResourceType.Iron, stockpileInventory);
        _food = VillageStockpile.GetTotal(ResourceType.Food, stockpileInventory);
        _gold = VillageStockpile.GetTotal(ResourceType.Gold, stockpileInventory);
        _planks = VillageStockpile.GetTotal(ResourceType.Planks, stockpileInventory);
        _ironIngot = VillageStockpile.GetTotal(ResourceType.IronIngot, stockpileInventory);
        _cutStone = VillageStockpile.GetTotal(ResourceType.CutStone, stockpileInventory);
        _bread = VillageStockpile.GetTotal(ResourceType.Bread, stockpileInventory);
        _meat = VillageStockpile.GetTotal(ResourceType.Meat, stockpileInventory);
        _vegetables = VillageStockpile.GetTotal(ResourceType.Vegetables, stockpileInventory);
        _eggs = VillageStockpile.GetTotal(ResourceType.Eggs, stockpileInventory);
    }

    private void UpdateHoveredResourceNode()
    {
        _hoveredNode = null;
        _hoveredVillager = null;
        _hoveredEnemy = null;
        _hoveredSiege = null;

        if (SettingsMenuHUD.IsMenuOpen || BuildingPlacer.IsAnyPlacing || DirtRoadSystem.IsPaintingRoads)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        Camera cam = Camera.main;
        if (mouse == null || cam == null)
        {
            return;
        }

        Vector2 mousePos = mouse.position.ReadValue();
        _hoveredMousePos = mousePos;

        if (IsPointerOverHUD(mousePos) ||
            BuildBarHUD.IsPointerOverHUD(mousePos) ||
            TechTreeHUD.IsPointerOverHUD(mousePos) ||
            TacticalMinimapHUD.IsPointerOverHUD(mousePos) ||
            VillageToastHUD.IsPointerOverHUD(mousePos))
        {
            return;
        }

        Ray ray = cam.ScreenPointToRay(mousePos);
        if (Physics.Raycast(ray, out RaycastHit hit, 250f, ~0, QueryTriggerInteraction.Ignore))
        {
            RTSVillager hoveredV = hit.collider.GetComponentInParent<RTSVillager>();
            if (hoveredV != null && hoveredV.IsAlive && hoveredV.gameObject.activeInHierarchy)
            {
                bool hostileV = FactionUtility.IsHostile(GameCommandDispatcher.LocalPlayerFactionId, hoveredV.factionId);
                if (!hostileV || FogOfWarManager.IsWorldPositionVisible(hoveredV.transform.position))
                {
                    _hoveredVillager = hoveredV;
                    return;
                }
            }

            EnemyUnit hoveredE = hit.collider.GetComponentInParent<EnemyUnit>();
            if (hoveredE != null && hoveredE.IsAlive && hoveredE.gameObject.activeInHierarchy)
            {
                if (FogOfWarManager.IsWorldPositionVisible(hoveredE.transform.position))
                {
                    _hoveredEnemy = hoveredE;
                    return;
                }
            }

            PlayerSiegeUnit hoveredS = hit.collider.GetComponentInParent<PlayerSiegeUnit>();
            if (hoveredS != null && hoveredS.IsAlive && hoveredS.gameObject.activeInHierarchy)
            {
                bool hostileS = FactionUtility.IsHostile(GameCommandDispatcher.LocalPlayerFactionId, hoveredS.factionId);
                if (!hostileS || FogOfWarManager.IsWorldPositionVisible(hoveredS.transform.position))
                {
                    _hoveredSiege = hoveredS;
                    return;
                }
            }

            HarvestableNode node = hit.collider.GetComponentInParent<HarvestableNode>();
            if (node != null && node.gameObject.activeInHierarchy)
            {
                _hoveredNode = node;
            }
        }
    }

    private string BuildCombatComparisonLine(GameObject targetObj, int targetPower)
    {
        if (_selectedVillager == null || !_selectedVillager.IsAlive || _selectedVillagerCombatStats == null || targetObj == null)
        {
            return string.Empty;
        }

        int myPwr = _selectedVillagerCombatStats.PowerScore;
        string vsHex = myPwr >= targetPower + 12 ? "#7BE88C" : (targetPower >= myPwr + 12 ? "#FF6B5A" : "#FFD966");
        string vsVerdict = myPwr >= targetPower + 12 ? "Advantage" : (targetPower >= myPwr + 12 ? "Danger" : "Even");

        DamageType dmgType = _selectedVillagerCombatStats.IsRangedSpecialist ? DamageType.Pierce : DamageType.Melee;
        float counterMult = CombatMath.GetCounterMultiplier(_selectedVillager.gameObject, targetObj, dmgType, out bool isXbowPierce, out bool targetHasShield);

        string counterTag = string.Empty;
        if (isXbowPierce && targetHasShield)
        {
            counterTag = "  <color=#7CE0FF><b>[AP PIERCE]</b></color>";
        }
        else if (counterMult >= 1.20f)
        {
            int pct = Mathf.RoundToInt((counterMult - 1f) * 100f);
            counterTag = $"  <color=#7BE88C><b>[COUNTER! +{pct}%]</b></color>";
        }
        else if (counterMult <= 0.75f)
        {
            counterTag = "  <color=#FF8870><b>[SHIELDED -40%]</b></color>";
        }

        return $"vs Selected: <color={vsHex}><b>{myPwr} vs {targetPower} ({vsVerdict})</b></color>{counterTag}";
    }

    private void DrawControlGroupChips()
    {
        ControlGroupManager cgm = ControlGroupManager.Instance;
        if (cgm == null || !cgm.HasAnyNonEmptyGroup()) return;

        const float chipW = 54f;
        const float chipH = 26f;
        const float gap = 6f;

        int activeChips = 0;
        for (int s = 1; s <= 9; s++)
        {
            if (cgm.GetGroupCount(s) > 0) activeChips++;
        }
        if (activeChips == 0) return;

        float totalW = activeChips * chipW + (activeChips - 1) * gap;
        float startX = Mathf.Max(16f, (Screen.width - totalW) * 0.5f);
        float y = Screen.height - chipH - 14f;

        Rect barBounds = new Rect(startX - 4f, y - 4f, totalW + 8f, chipH + 8f);
        ActiveHudRects.Add(barBounds);
        GUI.Box(barBounds, GUIContent.none, _boxStyle);

        float x = startX;
        for (int slot = 1; slot <= 9; slot++)
        {
            int count = cgm.GetGroupCount(slot);
            if (count <= 0) continue;

            Rect chipRect = new Rect(x, y, chipW, chipH);
            bool clicked = GUI.Button(chipRect, $"[{slot}] {count}", _buttonStyle);
            if (clicked)
            {
                bool shift = UnityEngine.InputSystem.Keyboard.current != null &&
                             (UnityEngine.InputSystem.Keyboard.current.leftShiftKey.isPressed ||
                              UnityEngine.InputSystem.Keyboard.current.rightShiftKey.isPressed);
                bool rightClick = Event.current != null && Event.current.button == 1;
                cgm.SelectGroup(slot, additive: shift, focusCamera: rightClick);
            }
            x += chipW + gap;
        }
    }

    private void DrawHoveredVillagerNameplate()
    {
        if (SettingsMenuHUD.IsMenuOpen)
        {
            return;
        }

        string line1 = null;
        string line2 = string.Empty;
        float plateW = 356f;

        if (_hoveredEnemy != null && _hoveredEnemy.IsAlive)
        {
            Health eh = _hoveredEnemy.health != null ? _hoveredEnemy.health : _hoveredEnemy.GetComponent<Health>();
            int curHp = eh != null ? eh.currentHealth : 80;
            int maxHp = eh != null ? eh.maxHealth : 80;
            int atk = _hoveredEnemy.isSiegeRam ? _hoveredEnemy.structureDamage : _hoveredEnemy.attackDamage;
            string atkLabel = _hoveredEnemy.isSiegeRam ? "SIEGE" : "ATK";
            string apTag = _hoveredEnemy.raiderRole == RaiderRole.RaiderCrossbowman ? " (+4 AP)" : string.Empty;
            string badge = $"<color={_hoveredEnemy.GetTierBadgeHex()}><b>[{_hoveredEnemy.GetTierRoman()}]</b></color>";
            line1 = $"<color=#FF5E45><b>HOSTILE</b></color>  {_hoveredEnemy.GetTieredRoleName(includeBadge: false)} {badge} Ã¢â‚¬â€ HP {curHp}/{maxHp} | {atkLabel} {atk}{apTag} | PWR {_hoveredEnemy.PowerScore}";
            line2 = BuildCombatComparisonLine(_hoveredEnemy.gameObject, _hoveredEnemy.PowerScore);
            plateW = 430f;
        }
        else if (_hoveredSiege != null && _hoveredSiege.IsAlive)
        {
            Health sh = _hoveredSiege.health != null ? _hoveredSiege.health : _hoveredSiege.GetComponent<Health>();
            int curHp = sh != null ? sh.currentHealth : 240;
            int maxHp = sh != null ? sh.maxHealth : 240;
            bool isHostile = FactionUtility.IsHostile(GameCommandDispatcher.LocalPlayerFactionId, _hoveredSiege.factionId);
            string tag = isHostile ? "<color=#FF5E45><b>HOSTILE</b></color>" : "<color=#8CD4FF><b>SIEGE</b></color>";
            string badge = $"<color={_hoveredSiege.GetTierBadgeHex()}><b>[{_hoveredSiege.GetTierRoman()}]</b></color>"
                + (_hoveredSiege.IsHoldingPosition ? " <color=#8CD6FF><b>[HOLD]</b></color>" : string.Empty);
            line1 = $"{tag}  {_hoveredSiege.DisplayName} {badge} Ã¢â‚¬â€ HP {curHp}/{maxHp} | SIEGE {_hoveredSiege.siegeDamage} | PWR {_hoveredSiege.PowerScore}";
            if (isHostile)
            {
                line2 = BuildCombatComparisonLine(_hoveredSiege.gameObject, _hoveredSiege.PowerScore);
            }
            plateW = 416f;
        }
        else if (_hoveredVillager != null && _hoveredVillager.IsAlive)
        {
            bool isHostile = FactionUtility.IsHostile(GameCommandDispatcher.LocalPlayerFactionId, _hoveredVillager.factionId);
            string prefix = isHostile ? "<color=#FF5E45><b>RIVAL</b></color>  " : string.Empty;
            if (_hoveredVillager.CommittedBranch != MilitaryBranch.None && _hoveredVillager.combatStats != null)
            {
                VillagerCombatStats cs = _hoveredVillager.combatStats;
                Health hvHp = _hoveredVillager.GetComponent<Health>();
                int hpVal = hvHp != null ? hvHp.currentHealth : cs.DerivedMaxHealth;
                int tierNum = (int)cs.CurrentMilitiaTier;
                string tierHex = tierNum >= 3 ? "#FF5E45" : (tierNum == 2 ? "#FFD966" : "#D0D4DA");
                string roman = tierNum >= 3 ? "III" : (tierNum == 2 ? "II" : "I");
                string apTag = cs.ArmorPenetration > 0 ? $" (+{cs.ArmorPenetration} AP)" : string.Empty;
                string roleBase = cs.GetRoleLabel().Replace($" [{roman}]", string.Empty)
                    + (_hoveredVillager.IsHoldingPosition ? " <color=#8CD6FF><b>[HOLD]</b></color>" : string.Empty);
                line1 = $"{prefix}{roleBase} <color={tierHex}><b>[{roman}]</b></color> Ã¢â‚¬â€ HP {hpVal} | ATK {cs.EffectiveAttack}{apTag} | PWR {cs.PowerScore}";
                if (isHostile)
                {
                    line2 = BuildCombatComparisonLine(_hoveredVillager.gameObject, cs.PowerScore);
                }
                plateW = isHostile ? 420f : 368f;
            }
            else
            {
                string role = _hoveredVillager.HasCartUpgrade ? "Hauler (Cart)" : "Villager";
                line1 = $"{prefix}{_hoveredVillager.name} Ã¢â‚¬â€ {role} ({_hoveredVillager.GetStatusLabel()})";
                plateW = 326f;
            }
        }
        else
        {
            return;
        }

        bool hasLine2 = !string.IsNullOrEmpty(line2);
        float plateH = hasLine2 ? 44f : 26f;
        float gx = Mathf.Clamp(_hoveredMousePos.x + 14f, 8f, Screen.width - plateW - 8f);
        float gy = Mathf.Clamp((Screen.height - _hoveredMousePos.y) - (plateH + 6f), 8f, Screen.height - plateH - 8f);

        Rect r = new Rect(gx, gy, plateW, plateH);
        GUI.Box(r, GUIContent.none, _boxStyle);
        bool prevWrap = _skillsLabelStyle.wordWrap;
        bool prevRich = _skillsLabelStyle.richText;
        _skillsLabelStyle.wordWrap = false;
        _skillsLabelStyle.richText = true;
        GUI.Label(new Rect(r.x + 8f, r.y + 4f, plateW - 16f, 18f), line1, _skillsLabelStyle);
        if (hasLine2)
        {
            GUI.Label(new Rect(r.x + 8f, r.y + 22f, plateW - 16f, 18f), line2, _skillsLabelStyle);
        }
        _skillsLabelStyle.wordWrap = prevWrap;
        _skillsLabelStyle.richText = prevRich;
    }

    private void DrawSelectedUnitTabbedPanel()
    {
        if (_selectedVillager == null) return;

        // Responsive width centered at bottom-middle of the screen (clear of top-left resource dropdown & minimap).
        float panelW = Mathf.Clamp(Screen.width - 32f, 380f, 540f);
        float panelH = _selectedUnitTab == 1 ? 254f : 224f;
        float panelX = Mathf.Round((Screen.width - panelW) * 0.5f);
        float panelY = Mathf.Max(88f, Screen.height - panelH - 58f);
        Rect panelRect = new Rect(panelX, panelY, panelW, panelH);
        ActiveHudRects.Add(panelRect);
        GUI.Box(panelRect, GUIContent.none, _boxStyle);

        float pad = 12f;
        float innerW = panelW - pad * 2f;
        float x = panelRect.x + pad;
        float y = panelRect.y + 8f;

        // --- MINI UNIT PORTRAIT / ROLE ICON (48x48 top-left of header) ---
        const float portraitSize = 48f;
        Texture2D portraitTex = ResolveUnitRolePortrait(_selectedVillager);
        if (portraitTex != null)
        {
            GUI.DrawTexture(new Rect(x, y + 4f, portraitSize, portraitSize), portraitTex, ScaleMode.ScaleToFit);
        }

        float headerX = x + portraitSize + 10f;
        float headerW = innerW - (portraitSize + 10f);

        // --- FIXED HEADER LINE 1: Unit Name, [Branch/Rank], Stance ---
        string branchTag = _selectedVillager.CommittedBranch != MilitaryBranch.None
            ? _selectedVillager.CommittedBranch.ToString()
            : _selectedVillager.GetCombatRank();
        string carryText = BuildCompactCarryLabel();
        string statusText = _selectedVillager.GetStatusLabel();
        string stanceBadge = _selectedVillager.IsHoldingPosition
            ? " <color=#8CD6FF>[HOLD]</color>"
            : (_selectedVillager.IsAttackMoving ? " <color=#FF9E54>[A-MOVE]</color>" : string.Empty);

        bool prevSubRich = _subLabelStyle.richText;
        bool prevSubWrap = _subLabelStyle.wordWrap;
        _subLabelStyle.richText = true;
        _subLabelStyle.wordWrap = false;

        string headerLine1 = $"<b>{_selectedVillager.name}</b> [{branchTag}]{stanceBadge}";
        GUI.Label(new Rect(headerX, y, headerW, 20f), headerLine1, _subLabelStyle);
        _subLabelStyle.richText = prevSubRich;
        _subLabelStyle.wordWrap = prevSubWrap;

        // --- FIXED HEADER LINE 2: Status & Carrying ---
        bool prevSkillsRich = _skillsLabelStyle.richText;
        bool prevSkillsWrap = _skillsLabelStyle.wordWrap;
        _skillsLabelStyle.richText = true;
        _skillsLabelStyle.wordWrap = false;

        GUI.Label(new Rect(headerX, y + 19f, headerW, 18f), $"{statusText}  |  Carry: {carryText}", _skillsLabelStyle);

        // --- FIXED HEADER LINE 3: HP Bar + Stamina Bar side by side ---
        float barRowY = y + 38f;
        float halfW = (headerW - 8f) * 0.5f;
        float barW = Mathf.Clamp(halfW * 0.38f, 52f, 88f);

        // Left half: HP
        if (_selectedVillagerHealth != null)
        {
            DrawHealthBarRect(new Rect(headerX, barRowY + 4f, barW, 11f), _selectedVillagerHealth.NormalizedHealth);
            GUI.Label(new Rect(headerX + barW + 6f, barRowY, halfW - barW - 6f, 20f),
                $"HP: {_selectedVillagerHealth.currentHealth}/{_selectedVillagerHealth.maxHealth}", _skillsLabelStyle);
        }

        // Right half: Stamina
        float rx = headerX + halfW + 8f;
        if (_selectedVillager.IsAlive)
        {
            float stamNorm = _selectedVillager.StaminaNormalized;
            int stamPct = Mathf.RoundToInt(stamNorm * 100f);
            DrawHealthBarRect(new Rect(rx, barRowY + 4f, barW, 11f), stamNorm, forceRed: _selectedVillager.IsFatigued);
            string stamLbl = _selectedVillager.IsFatigued
                ? $"<color=#FF7864>Stam: {stamPct}%!</color>"
                : $"Stam: {stamPct}%";
            GUI.Label(new Rect(rx + barW + 6f, barRowY, halfW - barW - 6f, 20f), stamLbl, _skillsLabelStyle);
        }
        y += 64f;

        // --- 3-TAB BAR: Overview | Skills | Loadout (persisted across unit selection switches) ---
        string[] tabs = { "Overview", "Skills", "Loadout" };
        float tabGap = 6f;
        float tabW = (innerW - tabGap * 2f) / 3f;
        Color prevBg = GUI.backgroundColor;
        for (int t = 0; t < tabs.Length; t++)
        {
            GUI.backgroundColor = _selectedUnitTab == t ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
            if (GUI.Button(new Rect(x + t * (tabW + tabGap), y, tabW, 24f), tabs[t], _buttonStyle))
            {
                _selectedUnitTab = t;
            }
        }
        GUI.backgroundColor = prevBg;
        y += 30f;

        // --- TAB CONTENT ---
        if (_selectedUnitTab == 0)
        {
            DrawSelectedUnitOverviewTab(x, y, innerW, panelRect.yMax - 10f);
        }
        else if (_selectedUnitTab == 1)
        {
            DrawSelectedUnitSkillsTab(x, y, innerW);
        }
        else
        {
            DrawSelectedUnitLoadoutTab(x, y, innerW, panelRect.yMax - 10f);
        }

        _skillsLabelStyle.richText = prevSkillsRich;
        _skillsLabelStyle.wordWrap = prevSkillsWrap;
    }

    private void DrawSelectedUnitOverviewTab(float x, float y, float innerW, float bottomY)
    {
        // Row 1: Home (full name, no clipping) & Branch
        string homeName = _selectedVillager.GetHomeDisplayName();
        string homeDisplay;
        if (homeName == "Homeless")
        {
            homeDisplay = "<color=#FF9988>Home: Homeless</color>";
        }
        else
        {
            HouseBuilding homeHouse = ImmigrationManager.FindHouseById(_selectedVillager.assignedHouseId);
            string ext = (homeHouse != null && homeHouse.HasBackyardExtension)
                ? $" ({HouseBuilding.GetExtensionDisplayName(homeHouse.ExtensionType)})"
                : string.Empty;
            homeDisplay = $"Home: {homeName}{ext}";
        }

        string roleDisplay = _selectedVillager.CommittedBranch != MilitaryBranch.None
            ? $"{_selectedVillager.CommittedBranch} (Locked)"
            : (_selectedVillagerCombatStats != null ? _selectedVillagerCombatStats.GetRoleLabel() : "Civilian");
        if (_selectedVillager.IsMounted && !roleDisplay.Contains("Mounted")) roleDisplay += " [Mounted]";
        if (_selectedVillager.HasShield) roleDisplay += " <color=#8CD6FF>[Shield]</color>";

        float halfW = (innerW - 8f) * 0.5f;
        GUI.Label(new Rect(x, y, halfW, 20f), homeDisplay, _skillsLabelStyle);
        GUI.Label(new Rect(x + halfW + 8f, y, halfW, 20f), $"Branch: {roleDisplay}", _skillsLabelStyle);
        y += 22f;

        // Row 2: Clean 5-column combat stat grid (ATK | M-DEF | P-DEF | RNG | PWR)
        if (_selectedVillagerCombatStats != null)
        {
            float colW = innerW / 5f;
            string atkStr = _selectedVillagerCombatStats.ArmorPenetration > 0
                ? $"ATK: {_selectedVillagerCombatStats.EffectiveAttack} (AP{_selectedVillagerCombatStats.ArmorPenetration})"
                : $"ATK: {_selectedVillagerCombatStats.EffectiveAttack}";
            GUI.Label(new Rect(x + colW * 0f, y, colW, 20f), atkStr, _skillsLabelStyle);
            GUI.Label(new Rect(x + colW * 1f, y, colW, 20f), $"M-DEF: {_selectedVillagerCombatStats.MeleeArmor}", _skillsLabelStyle);
            GUI.Label(new Rect(x + colW * 2f, y, colW, 20f), $"P-DEF: {_selectedVillagerCombatStats.PierceArmor}", _skillsLabelStyle);
            GUI.Label(new Rect(x + colW * 3f, y, colW, 20f), $"RNG: {_selectedVillagerCombatStats.AttackRange:0.0}m", _skillsLabelStyle);
            GUI.Label(new Rect(x + colW * 4f, y, colW, 20f), $"<color=#FFD966>PWR: {_selectedVillagerCombatStats.PowerScore}</color>", _skillsLabelStyle);
            y += 22f;
        }

        // Optional compact terrain/road modifier strip
        string modLine = string.Empty;
        int highGroundPct = CombatMath.GetHighGroundBonusPercent(_selectedVillager.transform.position);
        if (highGroundPct >= 5) modLine += $"<color=#FFD966>High Ground (+{highGroundPct}%)</color>   ";
        if (_selectedVillager.CurrentRoadTier == RoadTier.Stone) modLine += "<color=#B8D8F8>Stone Road (+30% SPD)</color>";
        else if (_selectedVillager.CurrentRoadTier == RoadTier.Dirt) modLine += "<color=#C8E6A0>Dirt Road (+15% SPD)</color>";
        if (!string.IsNullOrEmpty(modLine))
        {
            GUI.Label(new Rect(x, y, innerW, 18f), modLine, _skillsLabelStyle);
        }

        // Bottom Action Row: Draft Militia + Buy Handcart (padded equal widths, zero clipping)
        if (_selectedVillager.IsAlive)
        {
            _selectedVillager.SyncCitizenEquipment();
            CitizenEquipment eq = _selectedVillager.equipment;
            float btnH = 26f;
            float btnY = bottomY - btnH;
            float gap = 8f;
            float draftW = (innerW - gap) * 0.44f;
            float cartW = (innerW - gap) * 0.56f;

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = eq.isDrafted ? new Color(0.88f, 0.36f, 0.28f) : new Color(0.45f, 0.72f, 0.45f);
            if (GUI.Button(new Rect(x, btnY, draftW, btnH), eq.isDrafted ? "Stand Down" : "Draft Militia", _buttonStyle))
            {
                DispatchCitizenLoadout(_selectedVillager, eq.weaponType, eq.shieldType, eq.armorType, !eq.isDrafted);
            }
            GUI.backgroundColor = prevBg;

            float cartX = x + draftW + gap;
            if (_selectedVillager.HasCartUpgrade)
            {
                Color prevC = GUI.contentColor;
                GUI.contentColor = new Color(0.95f, 0.82f, 0.38f);
                GUI.Label(new Rect(cartX + 6f, btnY + 4f, cartW - 6f, 20f), "[Handcart Active: 3x Carry Cap]", _skillsLabelStyle);
                GUI.contentColor = prevC;
            }
            else
            {
                bool prevEn = GUI.enabled;
                GUI.enabled = _selectedVillager.CanAffordCartUpgrade();
                if (GUI.Button(new Rect(cartX, btnY, cartW, btnH), "Buy Handcart (2P/4W, 3x)", _buttonStyle))
                {
                    _selectedVillager.TryPurchaseCartUpgrade();
                }
                GUI.enabled = prevEn;
            }
        }
    }

    private void DrawSelectedUnitSkillsTab(float x, float y, float innerW)
    {
        if (_selectedVillagerSkills == null)
        {
            GUI.Label(new Rect(x, y, innerW, 20f), "No skill data available.", _skillsLabelStyle);
            return;
        }

        float colGap = 14f;
        float colW = (innerW - colGap) * 0.5f;
        float rightX = x + colW + colGap;

        // Column headers
        GUI.Label(new Rect(x, y, colW, 18f), "<color=#E6C986><b>WORK SKILLS</b></color>", _skillsLabelStyle);
        GUI.Label(new Rect(rightX, y, colW, 18f), "<color=#E6C986><b>COMBAT SKILLS</b></color>", _skillsLabelStyle);
        y += 20f;

        // Left Column: Work (Woodcutting, Mining, Farming, Building, Crafting)
        for (int i = 0; i < CivilianSkills.Length; i++)
        {
            SkillType st = CivilianSkills[i];
            GUI.Label(new Rect(x, y + i * 20f, colW, 19f), FormatSingleSkillLine(st), _skillsLabelStyle);
        }

        // Right Column: Combat (Melee, Archery, Riding)
        for (int i = 0; i < MilitarySkills.Length; i++)
        {
            SkillType st = MilitarySkills[i];
            GUI.Label(new Rect(rightX, y + i * 20f, colW, 19f), FormatSingleSkillLine(st), _skillsLabelStyle);
        }
    }

    private string FormatSingleSkillLine(SkillType skill)
    {
        VillagerSkills.SkillProgress prog = _selectedVillagerSkills.GetProgress(skill);
        string label = skill == SkillType.Combat ? "Melee" : skill.ToString();
        bool isActive = _selectedVillager != null && _selectedVillager.ActiveSkill.HasValue && _selectedVillager.ActiveSkill.Value == skill;
        string xpPart = prog.IsMaxLevel ? " (MAX)" : $" ({prog.currentXp}/{prog.xpToNextLevel} XP)";
        string text = $"{label}: Lv. {prog.level}{xpPart}";
        return isActive ? $"<color=#FFD966><b>*{text}</b></color>" : text;
    }

    private void DrawSelectedUnitLoadoutTab(float x, float y, float innerW, float bottomY)
    {
        if (!_selectedVillager.IsAlive)
        {
            GUI.Label(new Rect(x, y, innerW, 20f), "Unit is deceased.", _skillsLabelStyle);
            return;
        }

        _selectedVillager.SyncCitizenEquipment();
        CitizenEquipment eq = _selectedVillager.equipment;

        // Equal-width row of 3 buttons: Weapon | Shield | Armor
        float gap = 8f;
        float btnW = (innerW - gap * 2f) / 3f;
        float btnH = 28f;

        if (GUI.Button(new Rect(x, y, btnW, btnH), $"Weapon: {eq.weaponType}", _buttonStyle))
        {
            CitizenWeaponType nextW = eq.weaponType;
            for (int step = 1; step <= 5; step++)
            {
                CitizenWeaponType candidate = (CitizenWeaponType)(((int)eq.weaponType + step) % 5);
                if (candidate == CitizenWeaponType.None || candidate == eq.weaponType)
                {
                    nextW = candidate;
                    break;
                }
                ResourceType reqRes = candidate == CitizenWeaponType.Sword ? ResourceType.Sword
                    : (candidate == CitizenWeaponType.Spear ? ResourceType.Spear
                    : (candidate == CitizenWeaponType.Bow ? ResourceType.Bow : ResourceType.Crossbow));
                if (VillageStockpile.GetTotal(reqRes) > 0)
                {
                    nextW = candidate;
                    break;
                }
            }
            if (nextW == eq.weaponType && eq.weaponType == CitizenWeaponType.None)
            {
                InventoryHUD.ShowStatusMessage("No weapons available in town storage!", 2.0f);
            }
            else
            {
                DispatchCitizenLoadout(_selectedVillager, nextW, eq.shieldType, eq.armorType, eq.isDrafted);
            }
        }

        string shieldLbl = eq.shieldType == CitizenShieldType.WoodenShield ? "Wood" : "None";
        if (GUI.Button(new Rect(x + (btnW + gap), y, btnW, btnH), $"Shield: {shieldLbl}", _buttonStyle))
        {
            CitizenShieldType nextS = eq.shieldType == CitizenShieldType.None ? CitizenShieldType.WoodenShield : CitizenShieldType.None;
            DispatchCitizenLoadout(_selectedVillager, eq.weaponType, nextS, eq.armorType, eq.isDrafted);
        }

        if (GUI.Button(new Rect(x + (btnW + gap) * 2f, y, btnW, btnH), $"Armor: {eq.armorType}", _buttonStyle))
        {
            CitizenArmorType nextA = eq.armorType;
            for (int step = 1; step <= 3; step++)
            {
                CitizenArmorType candidate = (CitizenArmorType)(((int)eq.armorType + step) % 3);
                if (candidate == CitizenArmorType.None || candidate == eq.armorType)
                {
                    nextA = candidate;
                    break;
                }
                ResourceType reqArmor = candidate == CitizenArmorType.Leather ? ResourceType.LeatherArmor : ResourceType.MailArmor;
                if (VillageStockpile.GetTotal(reqArmor) > 0)
                {
                    nextA = candidate;
                    break;
                }
            }
            if (nextA == eq.armorType && eq.armorType == CitizenArmorType.None)
            {
                InventoryHUD.ShowStatusMessage("No Leather or Mail Armor in town storage!", 2.0f);
            }
            else
            {
                DispatchCitizenLoadout(_selectedVillager, eq.weaponType, eq.shieldType, nextA, eq.isDrafted);
            }
        }

        y += btnH + 8f;

        // Compact town armory stock hint so player knows what's available to equip
        int sw = VillageStockpile.GetTotal(ResourceType.Sword);
        int sp = VillageStockpile.GetTotal(ResourceType.Spear);
        int bw = VillageStockpile.GetTotal(ResourceType.Bow);
        int xb = VillageStockpile.GetTotal(ResourceType.Crossbow);
        int sh = VillageStockpile.GetTotal(ResourceType.Shield);
        int la = VillageStockpile.GetTotal(ResourceType.LeatherArmor);
        int ma = VillageStockpile.GetTotal(ResourceType.MailArmor);
        GUI.Label(new Rect(x, y, innerW, 20f),
            $"Armory Stock: Sw:{sw}  Sp:{sp}  Bow:{bw}  XBow:{xb}  Sh:{sh}  L-Arm:{la}  M-Arm:{ma}",
            _skillsLabelStyle);

        // Draft / Stand Down button at bottom of Loadout tab too for quick mobilization
        float draftH = 26f;
        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = eq.isDrafted ? new Color(0.88f, 0.36f, 0.28f) : new Color(0.45f, 0.72f, 0.45f);
        if (GUI.Button(new Rect(x, bottomY - draftH, innerW, draftH), eq.isDrafted ? "Stand Down Militia" : "Draft Militia", _buttonStyle))
        {
            DispatchCitizenLoadout(_selectedVillager, eq.weaponType, eq.shieldType, eq.armorType, !eq.isDrafted);
        }
        GUI.backgroundColor = prevBg;
    }

    private string BuildCompactCarryLabel()
    {
        if (_selectedVillagerInventory == null) return "None";
        int cap = _selectedVillagerInventory.maxCapacity;
        if (_selectedVillagerInventory.TotalItems == 0)
        {
            return cap > 0 ? $"None (0/{cap})" : "None";
        }
        return $"{_selectedVillagerInventory.TotalItems}/{cap}";
    }

    private Texture2D ResolveUnitRolePortrait(RTSVillager v)
    {
        if (v == null) return null;
        EnsureUnitRolePortraits();

        if (v.IsMounted) return _portraitMounted;

        MilitaryBranch branch = v.CommittedBranch;
        CitizenWeaponType weapon = v.equipment != null ? v.equipment.weaponType : CitizenWeaponType.None;

        if (branch == MilitaryBranch.Archer || branch == MilitaryBranch.Crossbowman ||
            weapon == CitizenWeaponType.Bow || weapon == CitizenWeaponType.Crossbow)
        {
            return _portraitArcher;
        }
        if (branch == MilitaryBranch.Spearman || weapon == CitizenWeaponType.Spear)
        {
            return _portraitSpear;
        }
        if (branch == MilitaryBranch.Swordsman || weapon == CitizenWeaponType.Sword)
        {
            return _portraitSword;
        }
        return _portraitCivilian;
    }

    private void EnsureUnitRolePortraits()
    {
        if (_portraitCivilian != null) return;
        _portraitCivilian = BuildRolePortraitTex(0, new Color(0.24f, 0.20f, 0.14f), new Color(0.84f, 0.68f, 0.36f));
        _portraitSword    = BuildRolePortraitTex(1, new Color(0.28f, 0.14f, 0.14f), new Color(0.92f, 0.72f, 0.34f));
        _portraitSpear    = BuildRolePortraitTex(2, new Color(0.14f, 0.20f, 0.30f), new Color(0.74f, 0.84f, 0.96f));
        _portraitArcher   = BuildRolePortraitTex(3, new Color(0.15f, 0.25f, 0.16f), new Color(0.86f, 0.76f, 0.38f));
        _portraitMounted  = BuildRolePortraitTex(4, new Color(0.24f, 0.18f, 0.28f), new Color(0.96f, 0.82f, 0.36f));
    }

    private static Texture2D BuildRolePortraitTex(int roleKind, Color bgCol, Color borderCol)
    {
        const int sz = 48;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        Color skin = new Color(0.88f, 0.72f, 0.56f, 1f);
        Color tunic = new Color(0.54f, 0.38f, 0.24f, 1f);
        Color steel = new Color(0.82f, 0.86f, 0.90f, 1f);
        Color gold = new Color(0.95f, 0.78f, 0.32f, 1f);
        Color wood = new Color(0.58f, 0.38f, 0.20f, 1f);

        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                bool isBorder = x < 2 || x >= sz - 2 || y < 2 || y >= sz - 2;
                Color c = isBorder ? borderCol : Color.Lerp(bgCol * 0.78f, bgCol * 1.18f, (float)y / sz);

                if (!isBorder)
                {
                    if (roleKind == 0) // Civilian villager bust
                    {
                        float dxH = x - 24f; float dyH = y - 31f;
                        if (dxH * dxH + dyH * dyH <= 56f) c = skin;
                        if (y >= 8 && y <= 24 && Mathf.Abs(x - 24) <= (13 - (y - 8) * 0.25f)) c = tunic;
                        if (y >= 15 && y <= 17 && Mathf.Abs(x - 24) <= 11) c = gold;
                    }
                    else if (roleKind == 1) // Sword emblem (diagonal blade + crossguard)
                    {
                        int d = x - y;
                        if (Mathf.Abs(d) <= 2 && x >= 12 && x <= 38 && y >= 12 && y <= 38) c = steel;
                        if (Mathf.Abs((x + y) - 32) <= 2 && x >= 10 && x <= 24 && y >= 10 && y <= 24) c = gold;
                        if (Mathf.Abs(d) <= 2 && x >= 8 && x <= 14 && y >= 8 && y <= 14) c = wood;
                    }
                    else if (roleKind == 2) // Spear emblem (tall shaft + diamond tip)
                    {
                        if (Mathf.Abs(x - 24) <= 1 && y >= 7 && y <= 30) c = wood;
                        if (y >= 29 && y <= 41 && Mathf.Abs(x - 24) <= (41 - y) * 0.48f) c = steel;
                    }
                    else if (roleKind == 3) // Bow & arrow emblem
                    {
                        float dist = Mathf.Sqrt((x - 16f) * (x - 16f) + (y - 24f) * (y - 24f));
                        if (x >= 18 && Mathf.Abs(dist - 14f) <= 1.8f) c = wood;
                        if (x == 18 && y >= 11 && y <= 37) c = steel;
                        if (Mathf.Abs(y - 24) <= 1 && x >= 14 && x <= 38) c = gold;
                    }
                    else // Mounted knight helmet/crest emblem
                    {
                        float dx = x - 24f; float dy = y - 24f;
                        if (dx * dx + dy * dy <= 110f && y >= 14) c = steel;
                        if (y >= 22 && y <= 25 && Mathf.Abs(x - 24) <= 8) c = bgCol * 0.5f;
                        if (y >= 34 && y <= 42 && Mathf.Abs(x - 24) <= 4) c = gold;
                    }
                }

                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private void DrawOpenTopDropdown(
        int displayedFood, int dailyDemand, bool starving, int dailyFirewood, bool freezing,
        int swords, int spears, int bows, int xbows, int shields)
    {
        if (_openDropdown == TopDropdownTab.None || SettingsMenuHUD.IsMenuOpen)
        {
            return;
        }

        if (_openDropdown == TopDropdownTab.Resources)
        {
            Rect r = new Rect(8f, 80f, 304f, 256f);
            ActiveHudRects.Add(r);
            GUI.Box(r, GUIContent.none, _boxStyle);

            float y = r.y + 8f;
            GUI.Label(new Rect(r.x + 10f, y, 270f, 18f), "RAW RESOURCES", _skillsLabelStyle); y += 20f;
            GUI.Label(new Rect(r.x + 12f, y, 130f, 20f), $"Wood: {_wood}", _subLabelStyle);
            GUI.Label(new Rect(r.x + 146f, y, 130f, 20f), $"Stone: {_stone}", _subLabelStyle); y += 20f;
            GUI.Label(new Rect(r.x + 12f, y, 130f, 20f), $"Iron: {_iron}", _subLabelStyle);
            GUI.Label(new Rect(r.x + 146f, y, 130f, 20f), $"Gold: {_gold}", _subLabelStyle); y += 24f;

            GUI.Label(new Rect(r.x + 10f, y, 270f, 18f), "REFINED & CLOTHING", _skillsLabelStyle); y += 20f;
            GUI.Label(new Rect(r.x + 12f, y, 130f, 20f), $"Planks: {_planks}", _subLabelStyle);
            GUI.Label(new Rect(r.x + 146f, y, 130f, 20f), $"Cut Stone: {_cutStone}", _subLabelStyle); y += 20f;
            GUI.Label(new Rect(r.x + 12f, y, 130f, 20f), $"Iron Ingots: {_ironIngot}", _subLabelStyle);
            GUI.Label(new Rect(r.x + 146f, y, 130f, 20f), $"Wool: {VillageStockpile.GetTotal(ResourceType.Wool)}", _subLabelStyle); y += 20f;
            GUI.Label(new Rect(r.x + 12f, y, 260f, 20f), $"Clothing: {VillageStockpile.GetTotal(ResourceType.Clothing)} (House Lv.2+ & Warmth)", _subLabelStyle); y += 24f;

            GUI.Label(new Rect(r.x + 10f, y, 270f, 18f), "FOOD & WINTER UPKEEP", _skillsLabelStyle); y += 20f;
            string foodSummary = starving
                ? $"Total Food: {displayedFood} (STARVING! -{dailyDemand}/d)"
                : $"Total Food: {displayedFood} (-{dailyDemand}/d)";
            GUI.Label(new Rect(r.x + 12f, y, 268f, 20f), foodSummary, _subLabelStyle); y += 20f;
            int variety = VillageFoodManager.Instance != null ? VillageFoodManager.Instance.GetActiveFoodSourceCount() : 0;
            GUI.Label(new Rect(r.x + 12f, y, 280f, 18f), $"Rations:{_food}  Bread:{_bread}  Meat:{_meat}", _skillsLabelStyle); y += 18f;
            GUI.Label(new Rect(r.x + 12f, y, 280f, 18f), $"Vegetables:{_vegetables}  Eggs:{_eggs}  (Variety:{variety})", _skillsLabelStyle); y += 18f;
            string fireText = dailyFirewood > 0
                ? (freezing ? $"Winter Firewood: FREEZING! (-{dailyFirewood}/d)" : $"Winter Firewood: -{dailyFirewood} Wood/d")
                : "Winter Firewood: Not Winter";
            GUI.Label(new Rect(r.x + 12f, y, 268f, 18f), fireText, _skillsLabelStyle);
        }
        else if (_openDropdown == TopDropdownTab.Arms)
        {
            Rect r = new Rect(358f, 80f, 210f, 132f);
            ActiveHudRects.Add(r);
            GUI.Box(r, GUIContent.none, _boxStyle);

            float y = r.y + 8f;
            GUI.Label(new Rect(r.x + 10f, y, 190f, 18f), "WEAPONS & GEAR STOCK", _skillsLabelStyle); y += 22f;
            GUI.Label(new Rect(r.x + 12f, y, 186f, 19f), $"Swords:      {swords}", _subLabelStyle); y += 19f;
            GUI.Label(new Rect(r.x + 12f, y, 186f, 19f), $"Spears:      {spears}", _subLabelStyle); y += 19f;
            GUI.Label(new Rect(r.x + 12f, y, 186f, 19f), $"Bows:        {bows}", _subLabelStyle); y += 19f;
            GUI.Label(new Rect(r.x + 12f, y, 186f, 19f), $"Crossbows:   {xbows}", _subLabelStyle); y += 19f;
            GUI.Label(new Rect(r.x + 12f, y, 186f, 19f), $"Shields:     {shields}", _subLabelStyle);
        }
        else if (_openDropdown == TopDropdownTab.Population)
        {
            RTSVillager[] all = FindObjectsByType<RTSVillager>();
            int civIdle = 0, civWork = 0;
            List<RTSVillager> swordsmen = new List<RTSVillager>();
            List<RTSVillager> spearmen = new List<RTSVillager>();
            List<RTSVillager> archers = new List<RTSVillager>();
            List<RTSVillager> xbowmen = new List<RTSVillager>();
            List<RTSVillager> mounted = new List<RTSVillager>();
            int musteredCount = 0;

            for (int i = 0; i < all.Length; i++)
            {
                RTSVillager v = all[i];
                if (v == null || !v.IsAlive || !v.gameObject.activeInHierarchy) continue;
                if (v.IsMustered) musteredCount++;
                if (v.IsMounted) mounted.Add(v);
                switch (v.CommittedBranch)
                {
                    case MilitaryBranch.Swordsman: swordsmen.Add(v); break;
                    case MilitaryBranch.Spearman: spearmen.Add(v); break;
                    case MilitaryBranch.Archer: archers.Add(v); break;
                    case MilitaryBranch.Crossbowman: xbowmen.Add(v); break;
                    default:
                        if (v.CurrentState == RTSVillager.VillagerState.Idle) civIdle++;
                        else civWork++;
                        break;
                }
            }

            Rect r = new Rect(456f, 80f, 276f, 232f);
            ActiveHudRects.Add(r);
            GUI.Box(r, GUIContent.none, _boxStyle);

            float y = r.y + 8f;
            GUI.Label(new Rect(r.x + 10f, y, 256f, 20f), $"CIVILIANS ({civIdle + civWork}) Ã¢â‚¬â€ Idle: {civIdle}  Work: {civWork}", _skillsLabelStyle); y += 22f;
            if (GUI.Button(new Rect(r.x + 10f, y, 256f, 24f), $"Jump to Idle Villager ({civIdle})", _buttonStyle))
            {
                if (unitSelector == null) unitSelector = FindAnyObjectByType<RTSUnitSelector>();
                unitSelector?.FocusNextIdleVillager();
                _openDropdown = TopDropdownTab.None;
            }
            y += 30f;

            GUI.Label(new Rect(r.x + 10f, y, 256f, 20f), $"MILITARY (Click to Select)  |  Mustered: {musteredCount}", _skillsLabelStyle); y += 22f;
            DrawPopSelectRow(r.x + 10f, ref y, 256f, $"Swordsmen: {swordsmen.Count}", swordsmen);
            DrawPopSelectRow(r.x + 10f, ref y, 256f, $"Spearmen: {spearmen.Count}", spearmen);
            DrawPopSelectRow(r.x + 10f, ref y, 256f, $"Archers: {archers.Count}", archers);
            DrawPopSelectRow(r.x + 10f, ref y, 256f, $"Crossbowmen: {xbowmen.Count}", xbowmen);
            DrawPopSelectRow(r.x + 10f, ref y, 256f, $"Mounted Cavalry: {mounted.Count}", mounted);
        }
    }

    private void DrawPopSelectRow(float x, ref float y, float w, string label, List<RTSVillager> units)
    {
        bool prevEn = GUI.enabled;
        GUI.enabled = units.Count > 0;
        if (GUI.Button(new Rect(x, y, w, 24f), label, _buttonStyle))
        {
            if (unitSelector == null) unitSelector = FindAnyObjectByType<RTSUnitSelector>();
            if (unitSelector != null)
            {
                unitSelector.SelectUnits(units);
            }
            if (units.Count > 0 && units[0] != null)
            {
                RTSCameraController camCtrl = FindAnyObjectByType<RTSCameraController>();
                camCtrl?.FocusOnPosition(units[0].transform.position);
            }
            _openDropdown = TopDropdownTab.None;
        }
        GUI.enabled = prevEn;
        y += 26f;
    }

    private void DrawAutoTradeRulesList(TradingPostBuilding tp, ref float y)
    {
        if (tp == null || tp.autoTradeRules == null) return;
        GUI.Label(new Rect(28f, y, 296f, 18f), "Auto-Trade Rules (Runs on Caravan Arrival):", _skillsLabelStyle);
        y += 18f;

        int maxShown = Mathf.Min(tp.autoTradeRules.Count, 5);
        for (int i = 0; i < maxShown; i++)
        {
            AutoTradeRule rule = tp.autoTradeRules[i];
            if (rule == null) continue;

            GUI.Label(new Rect(28f, y + 2f, 76f, 20f), rule.resource.ToString(), _skillsLabelStyle);
            if (!rule.routeUnlocked)
            {
                if (GUI.Button(new Rect(106f, y, 212f, 21f), $"Unlock Route ({rule.unlockGoldFee}G)", _buttonStyle))
                {
                    tp.TryUnlockTradeRoute(rule);
                }
            }
            else
            {
                string modeLabel = rule.mode == TradeRuleMode.Off
                    ? "Off"
                    : (rule.mode == TradeRuleMode.ExportAbove ? $"Export >{rule.reserveLimit}" : $"Import <{rule.reserveLimit}");
                if (GUI.Button(new Rect(106f, y, 134f, 21f), modeLabel, _buttonStyle))
                {
                    TradeRuleMode nextMode = (TradeRuleMode)(((int)rule.mode + 1) % 3);
                    GameCommandDispatcher.Dispatch(new SetTradeRuleCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        tradingPostEntityId = GameCommandDispatcher.GetEntityId(tp),
                        resource = rule.resource,
                        newMode = nextMode,
                        reserveLimit = rule.reserveLimit,
                        localTradingPost = tp,
                        localRule = rule
                    });
                }
                if (GUI.Button(new Rect(244f, y, 34f, 21f), "-5", _buttonStyle))
                {
                    GameCommandDispatcher.Dispatch(new SetTradeRuleCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        tradingPostEntityId = GameCommandDispatcher.GetEntityId(tp),
                        resource = rule.resource,
                        newMode = rule.mode,
                        reserveLimit = Mathf.Max(0, rule.reserveLimit - 5),
                        localTradingPost = tp,
                        localRule = rule
                    });
                }
                if (GUI.Button(new Rect(282f, y, 36f, 21f), "+5", _buttonStyle))
                {
                    GameCommandDispatcher.Dispatch(new SetTradeRuleCmd
                    {
                        senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                        tradingPostEntityId = GameCommandDispatcher.GetEntityId(tp),
                        resource = rule.resource,
                        newMode = rule.mode,
                        reserveLimit = rule.reserveLimit + 5,
                        localTradingPost = tp,
                        localRule = rule
                    });
                }
            }
            y += 23f;
        }
    }

    private void DrawHoveredResourceNodeTooltip()
    {
        if (_hoveredNode == null || !_hoveredNode.gameObject.activeInHierarchy || SettingsMenuHUD.IsMenuOpen)
        {
            return;
        }

        const float tipW = 228f;
        const float tipH = 74f;
        float guiX = _hoveredMousePos.x + 18f;
        float guiY = (Screen.height - _hoveredMousePos.y) + 14f;

        if (guiX + tipW > Screen.width - 10f) guiX = _hoveredMousePos.x - tipW - 14f;
        if (guiY + tipH > Screen.height - 10f) guiY = (Screen.height - _hoveredMousePos.y) - tipH - 12f;

        Rect tipRect = new Rect(Mathf.Max(8f, guiX), Mathf.Max(8f, guiY), tipW, tipH);
        GUI.Box(tipRect, GUIContent.none, _boxStyle);

        Color resCol = GetResourceTintColor(_hoveredNode.resourceType);
        Color prevContent = GUI.contentColor;

        // Title line
        GUI.contentColor = resCol;
        GUI.Label(new Rect(tipRect.x + 10f, tipRect.y + 6f, tipW - 20f, 20f), _hoveredNode.GetDisplayLabel(), _labelStyle);

        // Resource remaining readout
        GUI.contentColor = Color.white;
        string amountText = _hoveredNode.isUnlimited
            ? $"{_hoveredNode.resourceType}: Unlimited"
            : $"{_hoveredNode.resourceType}: {_hoveredNode.remainingYield} / {_hoveredNode.MaxYield}";
        GUI.Label(new Rect(tipRect.x + 10f, tipRect.y + 26f, tipW - 20f, 18f), amountText, _subLabelStyle);

        // Fill bar
        float fillFrac = _hoveredNode.isUnlimited
            ? 1f
            : Mathf.Clamp01(_hoveredNode.remainingYield / (float)Mathf.Max(1, _hoveredNode.MaxYield));
        DrawHealthBarRect(new Rect(tipRect.x + 10f, tipRect.y + 46f, tipW - 20f, 7f), fillFrac, forceRed: false);

        // Status / hint line
        GUI.contentColor = new Color(0.84f, 0.82f, 0.76f, 0.95f);
        GUI.Label(new Rect(tipRect.x + 10f, tipRect.y + 54f, tipW - 20f, 18f), _hoveredNode.GetStatusDetail(), _skillsLabelStyle);

        GUI.contentColor = prevContent;
    }

    private void DrawAltResourceNodeLabels()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || (!kb.leftAltKey.isPressed && !kb.rightAltKey.isPressed) || SettingsMenuHUD.IsMenuOpen)
        {
            return;
        }

        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 camPos = cam.transform.position;
        IReadOnlyList<HarvestableNode> nodes = HarvestableNode.AllActiveNodes;
        Color prevContent = GUI.contentColor;

        for (int i = 0; i < nodes.Count; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null || !n.gameObject.activeInHierarchy || n.IsDepleted) continue;
            if ((n.transform.position - camPos).sqrMagnitude > 65f * 65f) continue;

            float yOff = n.resourceType == ResourceType.Wood ? 2.4f : 1.35f;
            Vector3 sp = cam.WorldToScreenPoint(n.transform.position + Vector3.up * yOff);
            if (sp.z <= 0f || sp.x < 0f || sp.x > Screen.width || sp.y < 0f || sp.y > Screen.height) continue;

            string tag = n.isUnlimited ? $"{n.resourceType}: Ã¢Ë†Å¾" : $"{n.resourceType}: {n.remainingYield}";
            const float tagW = 84f;
            const float tagH = 18f;
            Rect r = new Rect(sp.x - tagW * 0.5f, Screen.height - sp.y - tagH * 0.5f, tagW, tagH);
            GUI.Box(r, GUIContent.none, _boxStyle);
            GUI.contentColor = GetResourceTintColor(n.resourceType);
            GUI.Label(new Rect(r.x + 4f, r.y + 1f, tagW - 8f, tagH), tag, _skillsLabelStyle);
        }

        // Also show [PopIcon] active / max staffing badges above every workplace & house while Alt is held.
        DrawAltBuildingWorkerBadges(cam, camPos);

        GUI.contentColor = prevContent;
    }

    private void DrawWorkshopWorkerRow(ref float y, string rolePlural, IProductionWorkshop ws)
    {
        if (ws == null) return;
        GUI.Label(new Rect(28f, y + 2f, 202f, 20f), $"{rolePlural}: {ws.ActiveWorkerCount} / {ws.MaxWorkers} ({ws.GetAssignedWorkersLabel()})", _subLabelStyle);

        bool prevEn = GUI.enabled;
        GUI.enabled = ws.ActiveWorkerCount > 0;
        if (GUI.Button(new Rect(236f, y, 36f, 22f), "-", _buttonStyle))
        {
            GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
            {
                senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                workplaceEntityId = GameCommandDispatcher.GetEntityId(ws as Component),
                unassignOne = true,
                localWorkshop = ws
            });
        }

        GUI.enabled = ws.ActiveWorkerCount < ws.MaxWorkers;
        if (GUI.Button(new Rect(276f, y, 36f, 22f), "+", _buttonStyle))
        {
            RTSVillager avail = RTSVillager.FindNearestAvailableWorker(ws.WorkshopTransform.position, GameCommandDispatcher.LocalPlayerFactionId);
            if (avail != null)
            {
                GameCommandDispatcher.Dispatch(new AssignWorkplaceCmd
                {
                    senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
                    unitEntityIds = new[] { GameCommandDispatcher.GetEntityId(avail) },
                    workplaceEntityId = GameCommandDispatcher.GetEntityId(ws as Component),
                    localUnits = new[] { avail },
                    localWorkshop = ws
                });
            }
            else
            {
                InventoryHUD.ShowStatusMessage("No idle unassigned villagers available!", 2.2f);
            }
        }
        GUI.enabled = prevEn;
        y += 26f;
    }

    private void DrawMinSourceReserveRow(ref float y, ref int minSource, ResourceType srcType, int currentSrcStock, bool belowReserve)
    {
        string text = minSource <= 0
            ? $"Keep Min {srcType}: 0 (Have: {currentSrcStock})"
            : (belowReserve ? $"Keep Min {srcType}: {minSource} (PAUSED {currentSrcStock})" : $"Keep Min {srcType}: {minSource} (Have: {currentSrcStock})");

        Color prevCol = GUI.contentColor;
        if (belowReserve) GUI.contentColor = new Color(0.85f, 0.32f, 0.14f);
        GUI.Label(new Rect(28f, y + 2f, 250f, 22f), text, _skillsLabelStyle);
        GUI.contentColor = prevCol;

        if (GUI.Button(new Rect(282f, y, 32f, 22f), "-5", _buttonStyle))
        {
            minSource = Mathf.Max(0, minSource - 5);
        }
        if (GUI.Button(new Rect(318f, y, 32f, 22f), "+5", _buttonStyle))
        {
            minSource += 5;
        }
        if (GUI.Button(new Rect(354f, y, 34f, 22f), "0", _buttonStyle))
        {
            minSource = 0;
        }
        y += 26f;
    }

    private void DrawProductionLimitRow(ref float y, ref int limit, int currentStock, bool atLimit)
    {
        string limitText = limit <= 0
            ? $"Limit: Unlimited (Stock: {currentStock})"
            : (atLimit ? $"Limit: {limit} (PAUSED {currentStock}/{limit})" : $"Limit: {limit} (Stock: {currentStock})");

        Color prevCol = GUI.contentColor;
        if (atLimit) GUI.contentColor = new Color(0.75f, 0.42f, 0.08f);
        GUI.Label(new Rect(28f, y + 2f, 250f, 22f), limitText, _skillsLabelStyle);
        GUI.contentColor = prevCol;

        if (GUI.Button(new Rect(282f, y, 32f, 22f), "-5", _buttonStyle))
        {
            limit = Mathf.Max(0, limit - 5);
        }
        if (GUI.Button(new Rect(318f, y, 32f, 22f), "+5", _buttonStyle))
        {
            limit += 5;
        }
        if (GUI.Button(new Rect(354f, y, 34f, 22f), "Inf", _buttonStyle))
        {
            limit = 0;
        }
        y += 28f;
    }

    private void DrawAltBuildingWorkerBadges(Camera cam, Vector3 camPos)
    {
        EnsureResourceIcons();
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>();
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || !lm.gameObject.activeInHierarchy) continue;
            if ((lm.transform.position - camPos).sqrMagnitude > 95f * 95f) continue;

            ConstructionSite site = lm.GetComponent<ConstructionSite>();
            if (site != null && !site.IsComplete) continue;

            int active = -1;
            int max = 0;

            BlacksmithProduction bs = lm.GetComponent<BlacksmithProduction>();
            if (bs != null) { active = bs.ActiveSmithCount; max = bs.maxSmiths; }
            else
            {
                ShieldmakerProduction sm = lm.GetComponent<ShieldmakerProduction>();
                if (sm != null) { active = sm.ActiveWorkerCount; max = sm.MaxWorkers; }
                else
                {
                    RefineryProduction rp = lm.GetComponent<RefineryProduction>();
                if (rp != null) { active = rp.ActiveWorkerCount; max = rp.maxWorkers; }
                else
                {
                    FishermanHutBuilding fh = lm.GetComponent<FishermanHutBuilding>();
                    if (fh != null) { active = fh.ActiveFishermanCount; max = fh.maxFishermen; }
                    else
                    {
                        ForesterLodgeBuilding fl = lm.GetComponent<ForesterLodgeBuilding>();
                        if (fl != null) { active = fl.ActiveForesterCount; max = fl.maxForesters; }
                        else
                        {
                            WoodcutterCampBuilding wc = WoodcutterCampBuilding.ResolveOrAttach(lm.gameObject);
                            if (wc != null) { active = wc.ActiveWoodcutterCount; max = wc.maxWoodcutters; }
                            else
                            {
                                ResearchHallBuilding rh = lm.GetComponent<ResearchHallBuilding>();
                                if (rh != null) { active = rh.ActiveScholarCount; max = rh.maxScholars; }
                                else
                                {
                                    HouseBuilding hb = lm.GetComponent<HouseBuilding>();
                                    if (hb != null) { active = hb.OccupiedSlots; max = hb.maxResidents; }
                                    else
                                    {
                                        StorageNode sn = lm.GetComponent<StorageNode>();
                                        if (sn != null && sn.role == StorageRole.Deposit && sn.maxAssignedHaulers > 0)
                                        {
                                            active = sn.assignedHaulers != null ? sn.assignedHaulers.Count : 0;
                                            max = sn.maxAssignedHaulers;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            }

            if (active < 0 || max <= 0) continue;

            Vector3 sp = cam.WorldToScreenPoint(lm.transform.position + Vector3.up * 4.1f);
            if (sp.z <= 0f || sp.x < 0f || sp.x > Screen.width || sp.y < 0f || sp.y > Screen.height) continue;

            const float pillW = 64f;
            const float pillH = 22f;
            Rect r = new Rect(sp.x - pillW * 0.5f, Screen.height - sp.y - pillH * 0.5f, pillW, pillH);
            GUI.Box(r, GUIContent.none, _boxStyle);
            if (_iconPop != null)
            {
                GUI.DrawTexture(new Rect(r.x + 4f, r.y + 3f, 16f, 16f), _iconPop);
            }
            GUI.contentColor = active >= max
                ? new Color(0.54f, 0.94f, 0.56f)
                : (active > 0 ? new Color(1f, 0.84f, 0.36f) : new Color(0.76f, 0.76f, 0.80f));
            GUI.Label(new Rect(r.x + 23f, r.y + 2f, pillW - 26f, 18f), $"{active}/{max}", _aoeValStyle);
        }
    }

    private void DispatchCitizenLoadout(
        RTSVillager villager,
        CitizenWeaponType weapon,
        CitizenShieldType shield,
        CitizenArmorType armor,
        bool drafted)
    {
        if (villager == null || !villager.IsAlive) return;
        GameCommandDispatcher.Dispatch(new SetCitizenLoadoutCmd
        {
            senderFactionId = GameCommandDispatcher.LocalPlayerFactionId,
            unitEntityId = GameCommandDispatcher.GetEntityId(villager),
            weaponType = (int)weapon,
            shieldType = (int)shield,
            armorType = (int)armor,
            isDrafted = drafted,
            localUnit = villager
        });
    }

    private void EnsureParchmentStyles()
    {
        if (_parchmentTex == null)
        {
            _parchmentTex = BuildAgedParchmentTexture(128, 128);
        }
        if (_parchmentBtnTex == null)
        {
            _parchmentBtnTex = MakeSolidTexture(new Color(0.76f, 0.66f, 0.49f, 0.96f));
        }
        if (_parchmentBtnHoverTex == null)
        {
            _parchmentBtnHoverTex = MakeSolidTexture(new Color(0.84f, 0.74f, 0.56f, 0.98f));
        }

        if (_parchmentBoxStyle == null)
        {
            _parchmentBoxStyle = new GUIStyle(GUI.skin.box)
            {
                border = new RectOffset(10, 10, 10, 10)
            };
            _parchmentBoxStyle.normal.background = _parchmentTex;
        }

        if (_parchmentTitleStyle == null)
        {
            _parchmentTitleStyle = new GUIStyle(_labelStyle);
            _parchmentTitleStyle.normal.textColor = new Color(0.16f, 0.10f, 0.05f, 1f); // Deep sepia ink
        }

        if (_parchmentSubStyle == null)
        {
            _parchmentSubStyle = new GUIStyle(_subLabelStyle);
            _parchmentSubStyle.normal.textColor = new Color(0.24f, 0.15f, 0.08f, 1f);
        }

        if (_parchmentBodyStyle == null)
        {
            _parchmentBodyStyle = new GUIStyle(_skillsLabelStyle);
            _parchmentBodyStyle.normal.textColor = new Color(0.28f, 0.19f, 0.10f, 1f);
        }

        if (_parchmentBtnStyle == null)
        {
            _parchmentBtnStyle = new GUIStyle(_buttonStyle);
            _parchmentBtnStyle.normal.background = _parchmentBtnTex;
            _parchmentBtnStyle.hover.background = _parchmentBtnHoverTex;
            _parchmentBtnStyle.active.background = _parchmentBtnTex;
            _parchmentBtnStyle.normal.textColor = new Color(0.16f, 0.10f, 0.05f, 1f);
            _parchmentBtnStyle.hover.textColor = new Color(0.10f, 0.06f, 0.02f, 1f);
            _parchmentBtnStyle.active.textColor = new Color(0.10f, 0.06f, 0.02f, 1f);
        }
    }

    private static Texture2D BuildAgedParchmentTexture(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color[] pixels = new Color[w * h];
        Color paperLight = new Color(0.91f, 0.84f, 0.69f, 0.97f);
        Color paperWarm  = new Color(0.83f, 0.74f, 0.56f, 0.97f);
        Color edgeBurn   = new Color(0.42f, 0.30f, 0.18f, 0.98f);
        Color borderInk  = new Color(0.28f, 0.19f, 0.10f, 1.00f);

        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1);
            for (int x = 0; x < w; x++)
            {
                float nx = (float)x / (w - 1);
                // Crisp outer dark border + thin inner ink rule.
                if (x <= 1 || x >= w - 2 || y <= 1 || y >= h - 2)
                {
                    pixels[y * w + x] = borderInk;
                    continue;
                }
                if (x == 5 || x == w - 6 || y == 5 || y == h - 6)
                {
                    pixels[y * w + x] = new Color(0.45f, 0.33f, 0.19f, 0.75f);
                    continue;
                }

                // Multi-scale aged paper mottling + subtle horizontal fibers.
                float n1 = Mathf.PerlinNoise(nx * 6.5f + 1.3f, ny * 6.5f + 2.7f);
                float n2 = Mathf.PerlinNoise(nx * 24f + 7.1f, ny * 8f + 3.4f) * 0.35f;
                float grain = Mathf.Clamp01(n1 * 0.75f + n2);

                Color baseCol = Color.Lerp(paperWarm, paperLight, grain);

                // Soft darkened sepia vignette along all 4 aged edges.
                float edgeDist = Mathf.Min(Mathf.Min(nx, 1f - nx), Mathf.Min(ny, 1f - ny));
                float vig = 1f - Mathf.SmoothStep(0.01f, 0.14f, edgeDist);
                pixels[y * w + x] = Color.Lerp(baseCol, edgeBurn, vig * 0.42f);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Color GetResourceTintColor(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.Wood:  return new Color(0.86f, 0.72f, 0.48f, 1f);
            case ResourceType.Stone: return new Color(0.82f, 0.85f, 0.88f, 1f);
            case ResourceType.Iron:  return new Color(0.68f, 0.82f, 0.96f, 1f);
            case ResourceType.Gold:  return new Color(1.00f, 0.86f, 0.32f, 1f);
            case ResourceType.Food:  return new Color(0.62f, 0.92f, 0.54f, 1f);
            default:                 return Color.white;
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

    private float DrawTradingPostPanel(float y)
    {
        TradingPostBuilding tp = _selectedLandmarkTradingPost;
        if (tp == null) return y;

        Color prevContent = GUI.contentColor;
        if (!tp.IsMerchantPresent)
        {
            GUI.Label(new Rect(28f, y, 296f, 20f), $"Traveling Merchant: Arrives in {tp.GetFormattedTimerText()}", _subLabelStyle);
            y += 22f;

            Rect progBg = new Rect(28f, y, 286f, 10f);
            GUI.DrawTexture(progBg, _hpBgTexture);
            GUI.DrawTexture(new Rect(progBg.x, progBg.y, progBg.width * tp.NormalizedTravelProgress, progBg.height), _hpAmberTexture);
            y += 16f;

            GUI.Label(new Rect(28f, y, 296f, 20f), tp.LastAutoTradeSummary, _skillsLabelStyle);
            y += 20f;
            DrawAutoTradeRulesList(tp, ref y);
            return y + 6f;
        }

        GUI.contentColor = new Color(1.0f, 0.85f, 0.34f, 1f);
        GUI.Label(new Rect(28f, y, 296f, 20f), $"Merchant Here!  (Departs in {tp.GetFormattedTimerText()})", _subLabelStyle);
        GUI.contentColor = prevContent;
        y += 21f;

        GUI.Label(new Rect(28f, y, 296f, 20f), $"Caravan Coin: {tp.MerchantGoldReserve}G  |  Iron: {tp.MerchantIronStock}  |  Food: {tp.MerchantFoodStock}", _skillsLabelStyle);
        y += 22f;

        GUI.Label(new Rect(28f, y, 296f, 18f), "Export Surplus (Earn Gold):", _skillsLabelStyle);
        y += 20f;

        ResourceType[] exports =
        {
            ResourceType.Wood, ResourceType.Stone,
            ResourceType.Sword, ResourceType.Bow,
            ResourceType.Spear, ResourceType.Crossbow
        };

        const float btnW = 140f;
        const float btnH = 28f;
        const float gapX = 8f;
        const float gapY = 4f;

        bool prevEnabled = GUI.enabled;
        for (int i = 0; i < exports.Length; i++)
        {
            ResourceType res = exports[i];
            int col = i % 2;
            int row = i / 2;
            bool canSell = tp.CanSell(res, out int batch, out int goldEarned);
            string shortName = res == ResourceType.Crossbow ? "Xbow" : res.ToString();
            string label = $"{batch} {shortName} -> +{goldEarned}G";

            GUI.enabled = canSell;
            if (GUI.Button(new Rect(28f + col * (btnW + gapX), y + row * (btnH + gapY), btnW, btnH), label, _buttonStyle))
            {
                tp.TrySell(res);
            }
        }
        GUI.enabled = prevEnabled;
        y += (btnH + gapY) * 3f + 4f;

        GUI.Label(new Rect(28f, y, 296f, 18f), "Import Goods (Spend Gold):", _skillsLabelStyle);
        y += 20f;

        ResourceType[] imports = { ResourceType.Iron, ResourceType.Food };
        for (int i = 0; i < imports.Length; i++)
        {
            ResourceType res = imports[i];
            bool canBuy = tp.CanImport(res, out int batch, out int goldCost, out int stock);
            string label = stock >= batch
                ? $"Buy {batch} {res} ({goldCost}G)"
                : $"{res} (Sold Out)";

            GUI.enabled = canBuy;
            if (GUI.Button(new Rect(28f + i * (btnW + gapX), y, btnW, btnH), label, _buttonStyle))
            {
                tp.TryImport(res);
            }
        }
        GUI.enabled = prevEnabled;
        return y + btnH + 8f;
    }

    private void DrawAoeResourceCell(float x, float y, Texture2D icon, int value, Color valueColor)
    {
        if (icon != null)
        {
            GUI.DrawTexture(new Rect(x, y, 18f, 18f), icon);
        }

        Color prev = GUI.contentColor;
        GUI.contentColor = valueColor;
        GUI.Label(new Rect(x + 21f, y - 1f, 38f, 20f), value.ToString(), _aoeValStyle);
        GUI.contentColor = prev;
    }

    private void EnsureResourceIcons()
    {
        if (_aoeValStyle == null)
        {
            _aoeValStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _aoeValStyle.normal.textColor = Color.white;
        }

        if (_iconWood != null) return;

        // 16x16 crisp AoE-style pixel icons (FilterMode.Point for razor-sharp retro-medieval clarity).
        _iconWood = BuildPixelIcon(new[]
        {
            "................",
            "................",
            "....bbbbbb......",
            "...bBBBBBBb.....",
            "...bBrrrrBb.....",
            "..bbBBBBBBbb....",
            ".bBBBBbbBBBBb...",
            ".bBrrBbBrrrrb...",
            ".bBBBBbbBBBBb...",
            ".bbbbbbbbbbbb...",
            "..bBBBBBBBBb....",
            "..bBrrBBrrBb....",
            "..bBBBBBBBBb....",
            "...bbbbbbbb.....",
            "................",
            "................"
        }, c => c == 'b' ? new Color(0.28f, 0.16f, 0.08f)
              : c == 'B' ? new Color(0.56f, 0.34f, 0.16f)
              : c == 'r' ? new Color(0.84f, 0.66f, 0.40f) : Color.clear);

        _iconStone = BuildPixelIcon(new[]
        {
            "................",
            "................",
            ".....gggggg.....",
            "...ggLLLLLLgg...",
            "..gLLllllllLLg..",
            "..gLllGGGGllLg..",
            ".gLLlGGGGGGllLg.",
            ".gLllGGGGGGllLg.",
            ".gLllGGddGGllLg.",
            ".gLllGddddGllLg.",
            "..gllGddddGllg..",
            "..gGGddddddGGg..",
            "...gggggggggg...",
            "................",
            "................",
            "................"
        }, c => c == 'g' ? new Color(0.24f, 0.26f, 0.30f)
              : c == 'd' ? new Color(0.42f, 0.45f, 0.50f)
              : c == 'G' ? new Color(0.58f, 0.62f, 0.68f)
              : c == 'l' ? new Color(0.74f, 0.78f, 0.84f)
              : c == 'L' ? new Color(0.90f, 0.93f, 0.96f) : Color.clear);

        _iconIron = BuildPixelIcon(new[]
        {
            "................",
            "................",
            "................",
            "....kkkkkkkk....",
            "...kSSssssSSk...",
            "..kSssBBBBssSk..",
            "..kSsBWWWWBsSk..",
            ".kSssBWWWWBssSk.",
            ".kSssBBBBBBssSk.",
            ".kSssbbbbbbssSk.",
            "..kssbbbbbbssk..",
            "..kkkkkkkkkkkk..",
            "................",
            "................",
            "................",
            "................"
        }, c => c == 'k' ? new Color(0.14f, 0.18f, 0.26f)
              : c == 'b' ? new Color(0.32f, 0.44f, 0.62f)
              : c == 'B' ? new Color(0.48f, 0.64f, 0.86f)
              : c == 's' ? new Color(0.66f, 0.78f, 0.94f)
              : c == 'S' ? new Color(0.84f, 0.92f, 1.00f)
              : c == 'W' ? Color.white : Color.clear);

        _iconFood = BuildPixelIcon(new[]
        {
            "................",
            "........gg......",
            ".......gGGg.....",
            "......gGGgg.....",
            "....rrrggrrr....",
            "...rRRRrrRRRr...",
            "..rRRWWrrrrRRr..",
            "..rRRWWRRRRRRr..",
            "..rRRRRRRRRRRr..",
            "..rRRRRRRddRRr..",
            "...rRRRRdddRr...",
            "...rRRRddddRr...",
            "....rRddddRr....",
            ".....rrrrrr.....",
            "................",
            "................"
        }, c => c == 'g' ? new Color(0.18f, 0.46f, 0.18f)
              : c == 'G' ? new Color(0.42f, 0.82f, 0.34f)
              : c == 'r' ? new Color(0.48f, 0.10f, 0.10f)
              : c == 'd' ? new Color(0.68f, 0.16f, 0.14f)
              : c == 'R' ? new Color(0.90f, 0.24f, 0.20f)
              : c == 'W' ? new Color(1.00f, 0.76f, 0.72f) : Color.clear);

        _iconGold = BuildPixelIcon(new[]
        {
            "................",
            "................",
            ".....oooooo.....",
            "...ooYYYYYYoo...",
            "..oYYWWWWWWYYo..",
            "..oYWWYYYYWWYo..",
            ".oYYWYYYYYYWYYo.",
            ".oYYWYYooYYWYYo.",
            ".oYYWYYooYYWYYo.",
            ".oYYWYYYYYYWYYo.",
            "..oYYYYYYYYYYo..",
            "..oYYooooooYYo..",
            "...ooYYYYYYoo...",
            ".....oooooo.....",
            "................",
            "................"
        }, c => c == 'o' ? new Color(0.56f, 0.36f, 0.06f)
              : c == 'Y' ? new Color(0.96f, 0.78f, 0.18f)
              : c == 'W' ? new Color(1.00f, 0.96f, 0.64f) : Color.clear);

        _iconArms = BuildPixelIcon(new[]
        {
            "................",
            "............kk..",
            "...........kSSk.",
            "..........kSSSk.",
            ".........kSSSk..",
            "........kSSSk...",
            ".......kSSSk....",
            "......kSSSk.....",
            "..gg.kSSSk......",
            "...ggSSSk.......",
            "....gGGg........",
            "...bBggG........",
            "..bBb..gg.......",
            ".gGg............",
            "................",
            "................"
        }, c => c == 'k' ? new Color(0.22f, 0.25f, 0.32f)
              : c == 'S' ? new Color(0.86f, 0.90f, 0.96f)
              : c == 'g' ? new Color(0.62f, 0.44f, 0.12f)
              : c == 'G' ? new Color(0.96f, 0.80f, 0.28f)
              : c == 'b' ? new Color(0.32f, 0.18f, 0.08f)
              : c == 'B' ? new Color(0.58f, 0.34f, 0.16f) : Color.clear);

        _iconPop = BuildPixelIcon(new[]
        {
            "................",
            "......kkkk......",
            ".....kSSSSk.....",
            ".....kSSSSk.....",
            ".....kSSSSk.....",
            "......kkkk......",
            "....kkkkkkkk....",
            "...kTTTTTTTTk...",
            "..kTTTTTTTTTTk..",
            "..kTTTbbbbTTTk..",
            "..kTTTTTTTTTTk..",
            "..kTTTTTTTTTTk..",
            "...kTTTTTTTTk...",
            "...kkkkkkkkkk...",
            "................",
            "................"
        }, c => c == 'k' ? new Color(0.18f, 0.14f, 0.10f)
              : c == 'S' ? new Color(0.94f, 0.78f, 0.62f)
              : c == 'T' ? new Color(0.34f, 0.56f, 0.84f)
              : c == 'b' ? new Color(0.50f, 0.32f, 0.16f) : Color.clear);
    }

    private static Texture2D BuildPixelIcon(string[] rows, Func<char, Color> palette)
    {
        const int size = 16;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            string row = rows[size - 1 - y];
            for (int x = 0; x < size; x++)
            {
                char ch = x < row.Length ? row[x] : '.';
                tex.SetPixel(x, y, palette(ch));
            }
        }
        tex.Apply();
        return tex;
    }
}
