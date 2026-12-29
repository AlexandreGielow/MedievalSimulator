using System;
using System.Collections.Generic;
using UnityEngine;

public enum BackyardExtensionType
{
    None = 0,
    AppleOrchard = 1,
    ChickenCoop = 2,
    VegetableGarden = 3
}

/// <summary>
/// Residential house (Burgage Plot) component whose resident capacity scales with
/// EntityLevel (Lv.1 = 2, Lv.2 = 3, Lv.3 = 4), tracks resident IDs, and supports a
/// one-time Manor Lords-style Backyard Extension (Apple Orchard, Chicken Coop, or
/// Vegetable Garden) tied to TimeManager.Season.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class HouseBuilding : MonoBehaviour
{
    public const int OrchardWoodCost = 4;
    public const int OrchardGoldCost = 2;
    public const int OrchardHarvestYield = 6;
    public const float OrchardDaysToMature = 1.5f;

    public const int CoopWoodCost = 4;
    public const int CoopGoldCost = 2;

    public const int GardenWoodCost = 3;
    public const int GardenGoldCost = 1;
    public const int GardenHarvestYield = 8;
    public const float GardenDaysToGrow = 1.25f;

    [Header("References")]
    public int factionId = FactionUtility.Player1FactionId;
    public EntityLevel entityLevel;
    public Transform backyardPlotAnchor;

    [Header("Residents")]
    public int maxResidents = 2;
    public List<RTSVillager> residents = new List<RTSVillager>();
    public List<string> residentIds = new List<string>();

    [Header("Backyard Extension")]
    [SerializeField] private BackyardExtensionType extensionType = BackyardExtensionType.None;
    [SerializeField] private bool hasBackyardOrchard;
    [Range(0f, 1f)] [SerializeField] private float orchardGrowthProgress;
    [SerializeField] private bool orchardHarvestReady;
    [SerializeField] private int orchardApplesRemaining;
    [SerializeField] private bool orchardHarvestedThisAutumn;

    private Inventory _orchardInventory;
    private StorageNode _orchardStorageNode;
    private HarvestableNode _orchardHarvestNode;
    private GameObject _orchardVisualRoot;
    private GameObject _coopVisualRoot;
    private GameObject _gardenVisualRoot;
    private readonly List<Transform> _orchardTreeRoots = new List<Transform>(4);
    private readonly List<Renderer> _orchardCanopyRenderers = new List<Renderer>(8);
    private readonly List<GameObject> _orchardBlossomClusters = new List<GameObject>(16);
    private readonly List<GameObject> _orchardAppleClusters = new List<GameObject>(16);
    private readonly List<Transform> _gardenCropRows = new List<Transform>(8);

    private Inventory _stockpileInventory;
    private float _residentHarvestTimer;
    private Season _lastVisualSeason = (Season)(-1);

    private static Material _fenceWoodMat;
    private static Material _trunkWoodMat;
    private static Material _springCanopyMat;
    private static Material _summerCanopyMat;
    private static Material _autumnCanopyMat;
    private static Material _winterCanopyMat;
    private static Material _blossomMat;
    private static Material _appleMat;
    private static Material _coopRoofMat;
    private static Material _chickenWhiteMat;
    private static Material _chickenBrownMat;
    private static Material _soilRowMat;
    private static Material _veggieLeafMat;

    public BackyardExtensionType ExtensionType => extensionType != BackyardExtensionType.None ? extensionType : (hasBackyardOrchard ? BackyardExtensionType.AppleOrchard : BackyardExtensionType.None);
    public bool HasBackyardExtension => ExtensionType != BackyardExtensionType.None;
    public bool HasBackyardOrchard => ExtensionType == BackyardExtensionType.AppleOrchard;
    public bool HasChickenCoop => ExtensionType == BackyardExtensionType.ChickenCoop;
    public bool HasVegetableGarden => ExtensionType == BackyardExtensionType.VegetableGarden;
    public string ExtensionId
    {
        get
        {
            if (!HasBackyardExtension) return string.Empty;
            SaveableEntity se = GetComponent<SaveableEntity>();
            string houseId = se != null ? se.Id : name;
            return $"{houseId}:{ExtensionType}";
        }
    }
    public float OrchardGrowthProgress => orchardGrowthProgress;
    public bool OrchardHarvestReady => orchardHarvestReady;
    public int OrchardApplesRemaining => orchardApplesRemaining;
    public bool OrchardHarvestedThisAutumn => orchardHarvestedThisAutumn;
    public Inventory OrchardInventory => _orchardInventory;
    public StorageNode OrchardStorageNode => _orchardStorageNode;

    public int OccupiedSlots
    {
        get
        {
            PruneNullResidents();
            return residents.Count;
        }
    }

    public event Action OnHouseStateChanged;

    private void Awake()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }

        SyncCapacityFromLevel();
        ImmigrationManager.RegisterHouse(this);

        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
            TimeManager.Instance.OnDayChanged += HandleDayChanged;
        }

        if (HasBackyardExtension)
        {
            EnsureActiveExtensionVisualAndLogistics();
        }

        if (ImmigrationManager.Instance != null)
        {
            ConstructionSite site = GetComponent<ConstructionSite>();
            if (site == null || site.IsComplete)
            {
                ImmigrationManager.Instance.AssignHomelessVillagersToOpenHouses();
            }
        }
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }

        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
        }

        ImmigrationManager.UnregisterHouse(this);
    }

    private void HandleDayChanged(int month, int day)
    {
        // Chicken Coops produce steady year-round Eggs (Food) even in Winter!
        if (ExtensionType != BackyardExtensionType.ChickenCoop || _orchardInventory == null)
        {
            return;
        }

        bool isWinter = TimeManager.Instance != null && TimeManager.Instance.IsWinter;
        int eggsPerDay = isWinter ? 1 : 2;
        int space = _orchardStorageNode != null ? _orchardStorageNode.GetRemainingCapacity(ResourceType.Food) : eggsPerDay;
        int toAdd = Mathf.Min(eggsPerDay, Mathf.Max(0, space));
        if (toAdd > 0)
        {
            _orchardInventory.Add(ResourceType.Food, toAdd);
            OnHouseStateChanged?.Invoke();
        }
    }

    private void Update()
    {
        BackyardExtensionType activeType = ExtensionType;
        if (activeType == BackyardExtensionType.None || activeType == BackyardExtensionType.ChickenCoop)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm == null || tm.IsPaused || tm.secondsPerDay <= 0f)
        {
            return;
        }

        if (activeType == BackyardExtensionType.VegetableGarden)
        {
            UpdateVegetableGarden(tm);
            return;
        }

        Season season = tm.CurrentSeason;

        // Reset yearly autumn harvest flag once we leave Autumn.
        if (season != Season.Autumn)
        {
            if (orchardHarvestedThisAutumn || orchardHarvestReady)
            {
                orchardHarvestedThisAutumn = false;
                orchardHarvestReady = false;
                orchardApplesRemaining = 0;
                if (_orchardHarvestNode != null) _orchardHarvestNode.remainingYield = 0;
                SyncOrchardVisuals(force: true);
                OnHouseStateChanged?.Invoke();
            }
        }

        // Sync season canopy/blossom/apple visuals when season shifts.
        if (season != _lastVisualSeason)
        {
            SyncOrchardVisuals(force: true);
        }

        // Winter is dormant: no growth, no harvest.
        if (season == Season.Winter)
        {
            return;
        }

        float deltaDays = (Time.deltaTime * tm.speedMultiplier) / tm.secondsPerDay;

        // Grow saplings to mature apple trees during Spring/Summer/Autumn.
        if (orchardGrowthProgress < 1f)
        {
            float growthMult = season == Season.Spring ? 1.15f : 1.0f;
            orchardGrowthProgress = Mathf.Clamp01(orchardGrowthProgress + (deltaDays * growthMult) / OrchardDaysToMature);
            SyncOrchardTreeScale();

            if (orchardGrowthProgress >= 1f)
            {
                SyncOrchardVisuals(force: true);
                OnHouseStateChanged?.Invoke();
            }
        }

        // In Autumn, mature orchards bear ripe apples!
        if (season == Season.Autumn && orchardGrowthProgress >= 1f)
        {
            if (!orchardHarvestReady && !orchardHarvestedThisAutumn)
            {
                orchardHarvestReady = true;
                orchardApplesRemaining = OrchardHarvestYield;
                if (_orchardHarvestNode != null)
                {
                    _orchardHarvestNode.remainingYield = orchardApplesRemaining;
                }
                SyncOrchardVisuals(force: true);
                InventoryHUD.ShowStatusMessage($"{name} Backyard Orchard is ripe with Autumn apples!", 2.8f);
                OnHouseStateChanged?.Invoke();
            }

            if (orchardHarvestReady)
            {
                // Sync remaining count if a free villager picked apples directly via HarvestableNode.
                if (_orchardHarvestNode != null && _orchardHarvestNode.remainingYield < orchardApplesRemaining)
                {
                    orchardApplesRemaining = Mathf.Max(0, _orchardHarvestNode.remainingYield);
                    if (orchardApplesRemaining <= 0)
                    {
                        FinishAutumnHarvest();
                        return;
                    }
                }

                // Assigned house residents passively harvest ripe apples into the house's StorageNode buffer.
                int residentCount = OccupiedSlots;
                if (residentCount > 0 && _orchardStorageNode != null && _orchardStorageNode.HasSpaceFor(ResourceType.Food, 1))
                {
                    float rate = tm.speedMultiplier * (1f + (residentCount - 1) * 0.4f);
                    _residentHarvestTimer += Time.deltaTime * rate;
                    if (_residentHarvestTimer >= 2.2f)
                    {
                        _residentHarvestTimer = 0f;
                        HarvestOneAppleIntoBuffer();
                    }
                }
            }
        }
    }

    public int GetFreeSlots()
    {
        SyncCapacityFromLevel();
        PruneNullResidents();
        return Mathf.Max(0, maxResidents - residents.Count);
    }

    public bool HasAvailableSlot()
    {
        return GetFreeSlots() > 0;
    }

    public bool TryAssignResident(RTSVillager villager)
    {
        if (villager == null || !villager.IsAlive)
        {
            return false;
        }

        PruneNullResidents();
        if (residents.Contains(villager))
        {
            SyncResidentIds();
            return true;
        }

        if (!HasAvailableSlot())
        {
            return false;
        }

        residents.Add(villager);

        SaveableEntity houseEntity = GetComponent<SaveableEntity>();
        if (houseEntity != null)
        {
            houseEntity.EnsureId();
            villager.assignedHouseId = houseEntity.Id;
        }
        villager.assignedExtensionId = ExtensionId;

        SyncResidentIds();
        ImmigrationManager.NotifyStateChanged();
        OnHouseStateChanged?.Invoke();
        return true;
    }

    public void RemoveResident(RTSVillager villager)
    {
        if (villager != null && residents.Remove(villager))
        {
            villager.assignedExtensionId = string.Empty;
            SyncResidentIds();
            ImmigrationManager.NotifyStateChanged();
            OnHouseStateChanged?.Invoke();
        }
    }

    public void SyncResidentExtensionIds()
    {
        string extId = ExtensionId;
        PruneNullResidents();
        for (int i = 0; i < residents.Count; i++)
        {
            if (residents[i] != null)
            {
                residents[i].assignedExtensionId = extId;
            }
        }
    }

    public Vector3 GetBackyardWorkSpot(RTSVillager resident)
    {
        Vector3 anchorPos = backyardPlotAnchor != null
            ? backyardPlotAnchor.position
            : transform.position - transform.forward * 3.6f;

        int slot = resident != null ? Mathf.Max(0, residents.IndexOf(resident)) : 0;
        float angle = (slot * 1.45f + 0.4f);
        Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.65f;
        Vector3 spot = anchorPos + offset;
        spot.y = TerrainUtility.SampleHeight(spot);
        return spot;
    }

    public void ApplyResidentTendingBoost(RTSVillager resident)
    {
        if (!HasBackyardExtension || resident == null || !resident.IsAlive) return;

        if (resident.villagerSkills != null)
        {
            resident.villagerSkills.AddXp(SkillType.Farming, 4);
        }

        BackyardExtensionType activeType = ExtensionType;
        if (activeType == BackyardExtensionType.ChickenCoop)
        {
            if (_orchardInventory != null && _orchardStorageNode != null && _orchardStorageNode.HasSpaceFor(ResourceType.Food, 1))
            {
                _orchardInventory.Add(ResourceType.Food, 1);
                FloatingTextHUD.SpawnText(GetBackyardWorkSpot(resident) + Vector3.up * 1.1f, "+1 Egg", new Color(1f, 0.94f, 0.72f));
            }
        }
        else if (orchardHarvestReady && orchardApplesRemaining > 0)
        {
            if (_orchardInventory != null && _orchardStorageNode != null && _orchardStorageNode.HasSpaceFor(ResourceType.Food, 1))
            {
                orchardApplesRemaining = Mathf.Max(0, orchardApplesRemaining - 1);
                _orchardInventory.Add(ResourceType.Food, 1);
                if (_orchardHarvestNode != null) _orchardHarvestNode.remainingYield = orchardApplesRemaining;
                string item = activeType == BackyardExtensionType.VegetableGarden ? "Veg" : "Apple";
                FloatingTextHUD.SpawnText(GetBackyardWorkSpot(resident) + Vector3.up * 1.1f, $"+1 {item}", new Color(0.62f, 0.94f, 0.54f));
                if (orchardApplesRemaining <= 0)
                {
                    orchardHarvestReady = false;
                    if (activeType == BackyardExtensionType.VegetableGarden) orchardGrowthProgress = 0.08f;
                }
            }
        }
        else
        {
            orchardGrowthProgress = Mathf.Clamp01(orchardGrowthProgress + 0.08f);
        }

        OnHouseStateChanged?.Invoke();
    }

    public void ClearResidents()
    {
        residents.Clear();
        residentIds.Clear();
        ImmigrationManager.NotifyStateChanged();
    }

    public string GetResidentsListLabel()
    {
        PruneNullResidents();
        if (residents.Count == 0)
        {
            return "None";
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
        for (int i = 0; i < residents.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(residents[i].name);
        }
        return sb.ToString();
    }

    public static void GetExtensionCost(BackyardExtensionType type, out int woodCost, out int goldCost)
    {
        switch (type)
        {
            case BackyardExtensionType.ChickenCoop:
                woodCost = CoopWoodCost;
                goldCost = CoopGoldCost;
                break;
            case BackyardExtensionType.VegetableGarden:
                woodCost = GardenWoodCost;
                goldCost = GardenGoldCost;
                break;
            default:
                woodCost = OrchardWoodCost;
                goldCost = OrchardGoldCost;
                break;
        }
    }

    public bool CanBuildBackyardOrchard() => CanBuildExtension(BackyardExtensionType.AppleOrchard);

    public bool CanBuildExtension(BackyardExtensionType type)
    {
        if (HasBackyardExtension || type == BackyardExtensionType.None)
        {
            return false;
        }

        ResolveStockpile();
        if (_stockpileInventory == null)
        {
            return false;
        }

        GetExtensionCost(type, out int woodCost, out int goldCost);
        return VillageStockpile.Has(ResourceType.Wood, woodCost, _stockpileInventory) &&
               VillageStockpile.Has(ResourceType.Gold, goldCost, _stockpileInventory);
    }

    public bool TryBuildBackyardOrchard() => TryBuildExtension(BackyardExtensionType.AppleOrchard);

    public bool TryBuildExtension(BackyardExtensionType type)
    {
        if (type == BackyardExtensionType.None || !CanBuildExtension(type))
        {
            GetExtensionCost(type, out int wReq, out int gReq);
            InventoryHUD.ShowStatusMessage($"Need {wReq} Wood & {gReq} Gold for {GetExtensionDisplayName(type)}!", 2.5f);
            return false;
        }

        GetExtensionCost(type, out int woodCost, out int goldCost);
        VillageStockpile.Remove(ResourceType.Wood, woodCost, _stockpileInventory);
        VillageStockpile.Remove(ResourceType.Gold, goldCost, _stockpileInventory);

        extensionType = type;
        hasBackyardOrchard = (type == BackyardExtensionType.AppleOrchard);
        orchardGrowthProgress = type == BackyardExtensionType.ChickenCoop ? 1f : 0.22f;
        orchardHarvestReady = false;
        orchardApplesRemaining = 0;
        orchardHarvestedThisAutumn = false;

        EnsureActiveExtensionVisualAndLogistics();
        SyncResidentExtensionIds();

        InventoryHUD.ShowStatusMessage($"Built {GetExtensionDisplayName(type)} at {name}!", 2.8f);
        if (VillageApprovalManager.Instance != null)
        {
            VillageApprovalManager.Instance.RecalculateApproval();
        }
        OnHouseStateChanged?.Invoke();
        return true;
    }

    public static string GetExtensionDisplayName(BackyardExtensionType type)
    {
        switch (type)
        {
            case BackyardExtensionType.AppleOrchard: return "Apple Orchard";
            case BackyardExtensionType.ChickenCoop: return "Chicken Coop";
            case BackyardExtensionType.VegetableGarden: return "Vegetable Garden";
            default: return "None";
        }
    }

    public string GetExtensionBufferItemLabel()
    {
        switch (ExtensionType)
        {
            case BackyardExtensionType.ChickenCoop: return "Eggs";
            case BackyardExtensionType.VegetableGarden: return "Vegetables";
            default: return "Apples";
        }
    }

    public string GetOrchardStatusLabel()
    {
        BackyardExtensionType activeType = ExtensionType;
        if (activeType == BackyardExtensionType.None)
        {
            return "No Backyard Extension";
        }

        Season season = TimeManager.Instance != null ? TimeManager.Instance.CurrentSeason : Season.Spring;

        if (activeType == BackyardExtensionType.ChickenCoop)
        {
            return season == Season.Winter
                ? "Laying Eggs (+1/day in Winter)"
                : "Laying Eggs (+2/day year-round)";
        }

        if (activeType == BackyardExtensionType.VegetableGarden)
        {
            if (season == Season.Winter) return "Dormant (Winter)";
            if (orchardHarvestReady && orchardApplesRemaining > 0)
            {
                return $"Harvesting ({orchardApplesRemaining} Vegetables left)";
            }
            int vPct = Mathf.RoundToInt(orchardGrowthProgress * 100f);
            return $"Growing Vegetables ({vPct}%)";
        }

        if (season == Season.Winter)
        {
            return "Dormant (Winter)";
        }

        if (orchardGrowthProgress < 1f)
        {
            int pct = Mathf.RoundToInt(orchardGrowthProgress * 100f);
            return $"Growing Saplings ({pct}%)";
        }

        if (season == Season.Autumn)
        {
            if (orchardHarvestReady && orchardApplesRemaining > 0)
            {
                return $"Ready to Harvest ({orchardApplesRemaining} Apples)";
            }
            return "Harvested (Autumn)";
        }

        if (season == Season.Spring)
        {
            return "Blooming (Spring)";
        }

        return "Maturing (Summer)";
    }

    public void RestoreHouseState(
        bool savedHasOrchard,
        float savedGrowthProgress,
        bool savedHarvestReady,
        int savedApplesRemaining,
        bool savedHarvestedThisAutumn,
        List<string> savedResidentIds,
        int savedExtensionType = 0)
    {
        residentIds = savedResidentIds != null ? new List<string>(savedResidentIds) : new List<string>();
        if (savedExtensionType > 0 && savedExtensionType <= 3)
        {
            extensionType = (BackyardExtensionType)savedExtensionType;
        }
        else
        {
            extensionType = savedHasOrchard ? BackyardExtensionType.AppleOrchard : BackyardExtensionType.None;
        }

        hasBackyardOrchard = (extensionType == BackyardExtensionType.AppleOrchard);
        orchardGrowthProgress = Mathf.Clamp01(savedGrowthProgress);
        orchardHarvestReady = HasBackyardExtension && savedHarvestReady;
        int maxYield = extensionType == BackyardExtensionType.VegetableGarden ? GardenHarvestYield : OrchardHarvestYield;
        orchardApplesRemaining = HasBackyardExtension ? Mathf.Clamp(savedApplesRemaining, 0, maxYield) : 0;
        orchardHarvestedThisAutumn = hasBackyardOrchard && savedHarvestedThisAutumn;

        if (HasBackyardExtension)
        {
            EnsureActiveExtensionVisualAndLogistics();
            SyncResidentExtensionIds();
            if (_orchardHarvestNode != null)
            {
                _orchardHarvestNode.remainingYield = orchardHarvestReady ? orchardApplesRemaining : 0;
            }
        }
        else
        {
            if (_orchardVisualRoot != null) _orchardVisualRoot.SetActive(false);
            if (_coopVisualRoot != null) _coopVisualRoot.SetActive(false);
            if (_gardenVisualRoot != null) _gardenVisualRoot.SetActive(false);
            if (_orchardStorageNode != null) _orchardStorageNode.enabled = false;
        }

        OnHouseStateChanged?.Invoke();
    }

    private void UpdateVegetableGarden(TimeManager tm)
    {
        Season season = tm.CurrentSeason;
        if (season == Season.Winter)
        {
            SyncGardenCropScale(0.18f);
            return;
        }

        float deltaDays = (Time.deltaTime * tm.speedMultiplier) / tm.secondsPerDay;
        float seasonBoost = (season == Season.Summer || season == Season.Autumn) ? 1.25f : 0.85f;

        if (!orchardHarvestReady)
        {
            orchardGrowthProgress = Mathf.Clamp01(orchardGrowthProgress + (deltaDays * seasonBoost) / GardenDaysToGrow);
            SyncGardenCropScale(Mathf.Lerp(0.22f, 1.0f, orchardGrowthProgress));
            if (orchardGrowthProgress >= 1f)
            {
                orchardHarvestReady = true;
                orchardApplesRemaining = GardenHarvestYield;
                OnHouseStateChanged?.Invoke();
            }
        }
        else
        {
            int residentCount = Mathf.Max(1, OccupiedSlots);
            if (_orchardStorageNode != null && _orchardStorageNode.HasSpaceFor(ResourceType.Food, 1))
            {
                float rate = tm.speedMultiplier * (1f + (residentCount - 1) * 0.4f);
                _residentHarvestTimer += Time.deltaTime * rate;
                if (_residentHarvestTimer >= 2.0f)
                {
                    _residentHarvestTimer = 0f;
                    int added = _orchardInventory != null ? _orchardInventory.Add(ResourceType.Food, 1) : 0;
                    if (added > 0)
                    {
                        orchardApplesRemaining = Mathf.Max(0, orchardApplesRemaining - 1);
                        if (orchardApplesRemaining <= 0)
                        {
                            orchardHarvestReady = false;
                            orchardGrowthProgress = 0.15f;
                            SyncGardenCropScale(0.22f);
                        }
                        OnHouseStateChanged?.Invoke();
                    }
                }
            }
        }
    }

    private void EnsureActiveExtensionVisualAndLogistics()
    {
        if (_orchardVisualRoot != null) _orchardVisualRoot.SetActive(false);
        if (_coopVisualRoot != null) _coopVisualRoot.SetActive(false);
        if (_gardenVisualRoot != null) _gardenVisualRoot.SetActive(false);

        BackyardExtensionType active = ExtensionType;
        if (active == BackyardExtensionType.AppleOrchard)
        {
            EnsureOrchardVisualAndLogistics();
            SyncOrchardVisuals(force: true);
        }
        else if (active == BackyardExtensionType.ChickenCoop)
        {
            EnsureSharedBackyardLogisticsAndAnchor();
            EnsureCoopVisual();
        }
        else if (active == BackyardExtensionType.VegetableGarden)
        {
            EnsureSharedBackyardLogisticsAndAnchor();
            EnsureGardenVisual();
            SyncGardenCropScale(Mathf.Lerp(0.22f, 1.0f, orchardGrowthProgress));
        }
    }

    private void EnsureSharedBackyardLogisticsAndAnchor()
    {
        if (_orchardInventory == null)
        {
            _orchardInventory = GetComponent<Inventory>() ?? gameObject.AddComponent<Inventory>();
            _orchardInventory.maxCapacity = 12;
        }

        if (_orchardStorageNode == null)
        {
            _orchardStorageNode = GetComponent<StorageNode>() ?? gameObject.AddComponent<StorageNode>();
            _orchardStorageNode.role = StorageRole.ProducerBuffer;
            _orchardStorageNode.acceptedResources = new[] { ResourceType.Food };
            _orchardStorageNode.inventory = _orchardInventory;
            _orchardStorageNode.minPickupItems = 2;
            _orchardStorageNode.pickupFillRatio = 0.25f;
        }
        _orchardStorageNode.enabled = true;

        LandmarkInfo lm = GetComponent<LandmarkInfo>();
        if (lm != null && lm.landmarkInventory == null) lm.landmarkInventory = _orchardInventory;

        if (backyardPlotAnchor == null)
        {
            Transform existingAnchor = transform.Find("BackyardPlotAnchor");
            if (existingAnchor != null)
            {
                backyardPlotAnchor = existingAnchor;
            }
            else
            {
                GameObject anchorGo = new GameObject("BackyardPlotAnchor");
                anchorGo.transform.SetParent(transform, false);
                anchorGo.transform.localPosition = new Vector3(0f, 0f, -3.55f);
                backyardPlotAnchor = anchorGo.transform;
            }
        }
    }

    private void EnsureCoopVisual()
    {
        if (_coopVisualRoot != null)
        {
            _coopVisualRoot.SetActive(true);
            return;
        }

        EnsureOrchardMaterials();
        EnsureExtraBackyardMaterials();

        _coopVisualRoot = new GameObject("ChickenCoopPlot");
        _coopVisualRoot.transform.SetParent(backyardPlotAnchor, false);
        float deltaY = TerrainUtility.SampleHeight(backyardPlotAnchor.position) - backyardPlotAnchor.position.y;
        _coopVisualRoot.transform.localPosition = new Vector3(0f, deltaY, 0f);

        BuildFenceBorder(_coopVisualRoot.transform, 1.95f, 1.45f);

        // Compact timber chicken coop house + pitched straw roof + ramp.
        SpawnBackyardCube(_coopVisualRoot.transform, "CoopBody", new Vector3(-0.75f, 0.55f, -0.45f), Vector3.zero, new Vector3(1.35f, 0.90f, 1.05f), _fenceWoodMat);
        SpawnBackyardCube(_coopVisualRoot.transform, "CoopRoofL", new Vector3(-0.75f, 1.12f, -0.72f), new Vector3(-28f, 0f, 0f), new Vector3(1.52f, 0.12f, 0.78f), _coopRoofMat);
        SpawnBackyardCube(_coopVisualRoot.transform, "CoopRoofR", new Vector3(-0.75f, 1.12f, -0.18f), new Vector3( 28f, 0f, 0f), new Vector3(1.52f, 0.12f, 0.78f), _coopRoofMat);
        SpawnBackyardCube(_coopVisualRoot.transform, "CoopRamp", new Vector3(-0.15f, 0.22f, 0.25f), new Vector3(24f, 0f, 0f), new Vector3(0.42f, 0.06f, 0.68f), _fenceWoodMat);

        // 4 small pecking chickens inside the yard.
        Vector3[] chickenPos =
        {
            new Vector3( 0.65f, 0.18f,  0.45f),
            new Vector3( 1.05f, 0.18f, -0.15f),
            new Vector3( 0.25f, 0.18f,  0.75f),
            new Vector3( 0.85f, 0.18f, -0.68f)
        };
        for (int i = 0; i < chickenPos.Length; i++)
        {
            Material cMat = (i % 2 == 0) ? _chickenWhiteMat : _chickenBrownMat;
            SpawnBackyardCube(_coopVisualRoot.transform, $"Chicken_{i + 1}", chickenPos[i], new Vector3(0f, i * 85f, 0f), new Vector3(0.24f, 0.22f, 0.32f), cMat);
        }
    }

    private void EnsureGardenVisual()
    {
        if (_gardenVisualRoot != null)
        {
            _gardenVisualRoot.SetActive(true);
            return;
        }

        EnsureOrchardMaterials();
        EnsureExtraBackyardMaterials();

        _gardenVisualRoot = new GameObject("VegetableGardenPlot");
        _gardenVisualRoot.transform.SetParent(backyardPlotAnchor, false);
        float deltaY = TerrainUtility.SampleHeight(backyardPlotAnchor.position) - backyardPlotAnchor.position.y;
        _gardenVisualRoot.transform.localPosition = new Vector3(0f, deltaY, 0f);

        BuildFenceBorder(_gardenVisualRoot.transform, 2.00f, 1.50f);

        _gardenCropRows.Clear();
        for (int r = 0; r < 4; r++)
        {
            float rz = -0.90f + r * 0.60f;
            SpawnBackyardCube(_gardenVisualRoot.transform, $"SoilRow_{r + 1}", new Vector3(0f, 0.08f, rz), Vector3.zero, new Vector3(3.30f, 0.16f, 0.38f), _soilRowMat);
            GameObject cropRow = SpawnBackyardCube(_gardenVisualRoot.transform, $"VeggieRow_{r + 1}", new Vector3(0f, 0.26f, rz), Vector3.zero, new Vector3(3.05f, 0.32f, 0.30f), _veggieLeafMat);
            _gardenCropRows.Add(cropRow.transform);
        }
    }

    private void SyncGardenCropScale(float yScale)
    {
        for (int i = 0; i < _gardenCropRows.Count; i++)
        {
            if (_gardenCropRows[i] != null)
            {
                _gardenCropRows[i].localScale = new Vector3(3.05f, 0.36f * yScale, 0.30f);
            }
        }
    }

    private static GameObject SpawnBackyardCube(Transform parent, string name, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        Collider c = go.GetComponent<Collider>();
        if (c != null) Destroy(c);
        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return go;
    }

    private static void EnsureExtraBackyardMaterials()
    {
        if (_coopRoofMat == null) _coopRoofMat = MakeSimpleUrpMat(new Color(0.76f, 0.62f, 0.32f), 0.08f);
        if (_chickenWhiteMat == null) _chickenWhiteMat = MakeSimpleUrpMat(new Color(0.94f, 0.92f, 0.86f), 0.12f);
        if (_chickenBrownMat == null) _chickenBrownMat = MakeSimpleUrpMat(new Color(0.62f, 0.36f, 0.18f), 0.12f);
        if (_soilRowMat == null) _soilRowMat = MakeSimpleUrpMat(new Color(0.24f, 0.16f, 0.10f), 0.06f);
        if (_veggieLeafMat == null) _veggieLeafMat = MakeSimpleUrpMat(new Color(0.24f, 0.56f, 0.22f), 0.14f);
    }

    private static Material MakeSimpleUrpMat(Color color, float smoothness)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = new Material(s);
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.enableInstancing = true;
        return m;
    }

    private void HarvestOneAppleIntoBuffer()
    {
        if (orchardApplesRemaining <= 0 || _orchardInventory == null)
        {
            FinishAutumnHarvest();
            return;
        }

        int added = _orchardInventory.Add(ResourceType.Food, 1);
        if (added <= 0)
        {
            return;
        }

        orchardApplesRemaining = Mathf.Max(0, orchardApplesRemaining - 1);
        if (_orchardHarvestNode != null)
        {
            _orchardHarvestNode.remainingYield = orchardApplesRemaining;
        }

        if (orchardApplesRemaining <= 0)
        {
            FinishAutumnHarvest();
        }
        else
        {
            OnHouseStateChanged?.Invoke();
        }
    }

    private void FinishAutumnHarvest()
    {
        orchardHarvestReady = false;
        orchardHarvestedThisAutumn = true;
        orchardApplesRemaining = 0;
        if (_orchardHarvestNode != null)
        {
            _orchardHarvestNode.remainingYield = 0;
        }
        SyncOrchardVisuals(force: true);
        OnHouseStateChanged?.Invoke();
    }

    private void EnsureOrchardVisualAndLogistics()
    {
        // 1. Local Food ProducerBuffer on this House so LogisticsManager hauls harvested apples to Granaries.
        if (_orchardInventory == null)
        {
            _orchardInventory = GetComponent<Inventory>();
            if (_orchardInventory == null)
            {
                _orchardInventory = gameObject.AddComponent<Inventory>();
            }
            _orchardInventory.maxCapacity = 12;
        }

        if (_orchardStorageNode == null)
        {
            _orchardStorageNode = GetComponent<StorageNode>();
            if (_orchardStorageNode == null)
            {
                _orchardStorageNode = gameObject.AddComponent<StorageNode>();
            }
            _orchardStorageNode.role = StorageRole.ProducerBuffer;
            _orchardStorageNode.acceptedResources = new[] { ResourceType.Food };
            _orchardStorageNode.inventory = _orchardInventory;
            _orchardStorageNode.minPickupItems = 2;
            _orchardStorageNode.pickupFillRatio = 0.25f;
        }
        _orchardStorageNode.enabled = true;

        LandmarkInfo lm = GetComponent<LandmarkInfo>();
        if (lm != null && lm.landmarkInventory == null)
        {
            lm.landmarkInventory = _orchardInventory;
        }

        // 2. Backyard plot anchor behind the house.
        if (backyardPlotAnchor == null)
        {
            Transform existingAnchor = transform.Find("BackyardPlotAnchor");
            if (existingAnchor != null)
            {
                backyardPlotAnchor = existingAnchor;
            }
            else
            {
                GameObject anchorGo = new GameObject("BackyardPlotAnchor");
                anchorGo.transform.SetParent(transform, false);
                anchorGo.transform.localPosition = new Vector3(0f, 0f, -3.55f);
                backyardPlotAnchor = anchorGo.transform;
            }
        }

        if (_orchardVisualRoot != null)
        {
            _orchardVisualRoot.SetActive(true);
            return;
        }

        EnsureOrchardMaterials();

        _orchardVisualRoot = new GameObject("AppleOrchardPlot");
        _orchardVisualRoot.transform.SetParent(backyardPlotAnchor, false);
        _orchardVisualRoot.transform.localPosition = Vector3.zero;

        // Ground the plot cleanly on sloped terrain relative to house pivot.
        Vector3 plotWorld = backyardPlotAnchor.position;
        float terrainY = TerrainUtility.SampleHeight(plotWorld);
        float deltaY = terrainY - plotWorld.y;
        _orchardVisualRoot.transform.localPosition = new Vector3(0f, deltaY, 0f);

        // Renewable HarvestableNode so any free villager can also right-click the orchard to pick ripe apples.
        BoxCollider plotCol = _orchardVisualRoot.AddComponent<BoxCollider>();
        plotCol.center = new Vector3(0f, 0.85f, 0f);
        plotCol.size = new Vector3(4.0f, 1.7f, 3.2f);
        plotCol.isTrigger = true;

        _orchardHarvestNode = _orchardVisualRoot.AddComponent<HarvestableNode>();
        _orchardHarvestNode.resourceType = ResourceType.Food;
        _orchardHarvestNode.requiredSkill = SkillType.Farming;
        _orchardHarvestNode.isRenewable = true;
        _orchardHarvestNode.remainingYield = orchardHarvestReady ? orchardApplesRemaining : 0;

        // Split-rail wooden fence enclosing the burgage backyard (4.2m x 3.2m).
        BuildFenceBorder(_orchardVisualRoot.transform, 2.05f, 1.55f);

        // 4 neat apple trees inside the fenced burgage backyard.
        Vector3[] treeOffsets =
        {
            new Vector3(-1.15f, 0f,  0.65f),
            new Vector3( 1.15f, 0f,  0.65f),
            new Vector3(-1.10f, 0f, -0.75f),
            new Vector3( 1.10f, 0f, -0.75f)
        };

        _orchardTreeRoots.Clear();
        _orchardCanopyRenderers.Clear();
        _orchardBlossomClusters.Clear();
        _orchardAppleClusters.Clear();

        for (int i = 0; i < treeOffsets.Length; i++)
        {
            BuildAppleTree(_orchardVisualRoot.transform, $"AppleTree_{i + 1}", treeOffsets[i], i * 47f);
        }
    }

    private void BuildFenceBorder(Transform parent, float hx, float hz)
    {
        // Corner & side fence posts.
        Vector3[] posts =
        {
            new Vector3(-hx, 0.36f,  hz),
            new Vector3( hx, 0.36f,  hz),
            new Vector3(-hx, 0.36f, -hz),
            new Vector3( hx, 0.36f, -hz),
            new Vector3( 0f, 0.36f, -hz),
            new Vector3(-hx, 0.36f,  0f),
            new Vector3( hx, 0.36f,  0f)
        };

        for (int i = 0; i < posts.Length; i++)
        {
            CreateOrchardPart(parent, $"FencePost_{i}", PrimitiveType.Cube, posts[i], Vector3.zero, new Vector3(0.11f, 0.72f, 0.11f), _fenceWoodMat);
        }

        // Two-tier horizontal rails (back, left, right — open front facing house doorway).
        float[] railY = { 0.28f, 0.56f };
        for (int r = 0; r < railY.Length; r++)
        {
            float y = railY[r];
            CreateOrchardPart(parent, $"RailBack_{r}", PrimitiveType.Cube, new Vector3(0f, y, -hz), Vector3.zero, new Vector3(hx * 2f + 0.08f, 0.07f, 0.07f), _fenceWoodMat);
            CreateOrchardPart(parent, $"RailLeft_{r}", PrimitiveType.Cube, new Vector3(-hx, y, 0f), Vector3.zero, new Vector3(0.07f, 0.07f, hz * 2f + 0.08f), _fenceWoodMat);
            CreateOrchardPart(parent, $"RailRight_{r}", PrimitiveType.Cube, new Vector3(hx, y, 0f), Vector3.zero, new Vector3(0.07f, 0.07f, hz * 2f + 0.08f), _fenceWoodMat);
        }
    }

    private void BuildAppleTree(Transform parent, string treeName, Vector3 localPos, float yaw)
    {
        GameObject tree = new GameObject(treeName);
        tree.transform.SetParent(parent, false);
        tree.transform.localPosition = localPos;
        tree.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        // Sturdy trunk.
        CreateOrchardPart(tree.transform, "Trunk", PrimitiveType.Cylinder, new Vector3(0f, 0.62f, 0f), Vector3.zero, new Vector3(0.20f, 0.62f, 0.20f), _trunkWoodMat);

        // Two overlapping rounded foliage crowns for a full orchard silhouette.
        GameObject crownMain = CreateOrchardPart(tree.transform, "CrownMain", PrimitiveType.Sphere, new Vector3(0f, 1.48f, 0f), Vector3.zero, new Vector3(1.22f, 1.05f, 1.18f), _summerCanopyMat);
        GameObject crownTop = CreateOrchardPart(tree.transform, "CrownTop", PrimitiveType.Sphere, new Vector3(0.18f, 1.82f, -0.10f), Vector3.zero, new Vector3(0.82f, 0.72f, 0.80f), _summerCanopyMat);

        Renderer rMain = crownMain.GetComponent<Renderer>();
        Renderer rTop = crownTop.GetComponent<Renderer>();
        if (rMain != null) _orchardCanopyRenderers.Add(rMain);
        if (rTop != null) _orchardCanopyRenderers.Add(rTop);

        // Blossom clusters (Spring) & ripe crimson apple clusters (Autumn) around the canopy rim.
        Vector3[] fruitOffsets =
        {
            new Vector3( 0.50f, 1.38f,  0.22f),
            new Vector3(-0.48f, 1.44f,  0.26f),
            new Vector3( 0.14f, 1.62f, -0.50f),
            new Vector3(-0.22f, 1.24f, -0.42f)
        };

        for (int f = 0; f < fruitOffsets.Length; f++)
        {
            GameObject blossom = CreateOrchardPart(tree.transform, $"Blossom_{f}", PrimitiveType.Sphere, fruitOffsets[f], Vector3.zero, new Vector3(0.24f, 0.20f, 0.24f), _blossomMat);
            blossom.SetActive(false);
            _orchardBlossomClusters.Add(blossom);

            GameObject apple = CreateOrchardPart(tree.transform, $"Apple_{f}", PrimitiveType.Sphere, fruitOffsets[f], Vector3.zero, new Vector3(0.20f, 0.20f, 0.20f), _appleMat);
            apple.SetActive(false);
            _orchardAppleClusters.Add(apple);
        }

        _orchardTreeRoots.Add(tree.transform);
    }

    private void SyncOrchardTreeScale()
    {
        float scale = Mathf.Lerp(0.32f, 1.0f, orchardGrowthProgress);
        for (int i = 0; i < _orchardTreeRoots.Count; i++)
        {
            if (_orchardTreeRoots[i] != null)
            {
                _orchardTreeRoots[i].localScale = Vector3.one * scale;
            }
        }
    }

    private void SyncOrchardVisuals(bool force = false)
    {
        if (!hasBackyardOrchard || _orchardVisualRoot == null)
        {
            return;
        }

        Season season = TimeManager.Instance != null ? TimeManager.Instance.CurrentSeason : Season.Spring;
        if (!force && season == _lastVisualSeason)
        {
            return;
        }

        _lastVisualSeason = season;
        SyncOrchardTreeScale();

        Material canopyMat = _summerCanopyMat;
        switch (season)
        {
            case Season.Spring: canopyMat = _springCanopyMat; break;
            case Season.Summer: canopyMat = _summerCanopyMat; break;
            case Season.Autumn: canopyMat = _autumnCanopyMat; break;
            case Season.Winter: canopyMat = _winterCanopyMat; break;
        }

        for (int i = 0; i < _orchardCanopyRenderers.Count; i++)
        {
            if (_orchardCanopyRenderers[i] != null && canopyMat != null)
            {
                _orchardCanopyRenderers[i].sharedMaterial = canopyMat;
            }
        }

        bool showBlossoms = season == Season.Spring && orchardGrowthProgress >= 0.55f;
        for (int i = 0; i < _orchardBlossomClusters.Count; i++)
        {
            if (_orchardBlossomClusters[i] != null)
            {
                _orchardBlossomClusters[i].SetActive(showBlossoms);
            }
        }

        bool showApples = season == Season.Autumn && orchardHarvestReady && orchardApplesRemaining > 0;
        for (int i = 0; i < _orchardAppleClusters.Count; i++)
        {
            if (_orchardAppleClusters[i] != null)
            {
                _orchardAppleClusters[i].SetActive(showApples);
            }
        }
    }

    private static GameObject CreateOrchardPart(Transform parent, string partName, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(primitive);
        go.name = partName;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localEulerAngles = localEuler;
        go.transform.localScale = localScale;

        Collider c = go.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return go;
    }

    private static void EnsureOrchardMaterials()
    {
        if (_fenceWoodMat == null) _fenceWoodMat = MakeLitMat(new Color(0.45f, 0.31f, 0.18f), 0.10f);
        if (_trunkWoodMat == null) _trunkWoodMat = MakeLitMat(new Color(0.32f, 0.21f, 0.13f), 0.08f);
        if (_springCanopyMat == null) _springCanopyMat = MakeLitMat(new Color(0.32f, 0.62f, 0.24f), 0.12f);
        if (_summerCanopyMat == null) _summerCanopyMat = MakeLitMat(new Color(0.20f, 0.48f, 0.17f), 0.12f);
        if (_autumnCanopyMat == null) _autumnCanopyMat = MakeLitMat(new Color(0.56f, 0.52f, 0.18f), 0.10f);
        if (_winterCanopyMat == null) _winterCanopyMat = MakeLitMat(new Color(0.72f, 0.78f, 0.84f), 0.18f);
        if (_blossomMat == null) _blossomMat = MakeLitMat(new Color(0.98f, 0.80f, 0.86f), 0.15f);
        if (_appleMat == null) _appleMat = MakeLitMat(new Color(0.84f, 0.12f, 0.10f), 0.45f);
    }

    private static Material MakeLitMat(Color color, float smoothness)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(s);
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        return mat;
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
        ImmigrationManager.NotifyStateChanged();
        if (ImmigrationManager.Instance != null)
        {
            ConstructionSite site = GetComponent<ConstructionSite>();
            if (site == null || site.IsComplete)
            {
                ImmigrationManager.Instance.AssignHomelessVillagersToOpenHouses();
            }
        }
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        // Lv.1 = 2 residents, Lv.2 = 3 residents, Lv.3 = 4 residents.
        maxResidents = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private void SyncResidentIds()
    {
        residentIds.Clear();
        for (int i = 0; i < residents.Count; i++)
        {
            RTSVillager v = residents[i];
            if (v == null) continue;
            SaveableEntity se = v.GetComponent<SaveableEntity>();
            if (se != null)
            {
                se.EnsureId();
                residentIds.Add(se.Id);
            }
        }
    }

    private void PruneNullResidents()
    {
        bool changed = false;
        for (int i = residents.Count - 1; i >= 0; i--)
        {
            if (residents[i] == null || !residents[i].IsAlive)
            {
                residents.RemoveAt(i);
                changed = true;
            }
        }

        if (changed)
        {
            SyncResidentIds();
        }
    }

    private void ResolveStockpile()
    {
        if (_stockpileInventory != null) return;
        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null) _stockpileInventory = wp.GetComponent<Inventory>();
    }
}
