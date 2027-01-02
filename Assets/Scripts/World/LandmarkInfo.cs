using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Selectable village landmark (Woodpile, Campfire, Well) with level-based
/// wood upgrades, optional storage capacity scaling, and subtle visual growth.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class LandmarkInfo : MonoBehaviour
{
    [Header("Identity")]
    public string displayName;
    public string buildingDefinitionName;
    public bool isPlacedBuilding;

    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory landmarkInventory;
    public Inventory stockpileInventory;

    [Header("Upgrade Costs (Wood, Refined Materials & Optional Gold)")]
    public int[] upgradeWoodCosts = new int[] { 5, 12 };
    public int[] upgradePlanksCosts = new int[0];
    public int[] upgradeCutStoneCosts = new int[0];
    public int[] upgradeIronIngotCosts = new int[0];
    public int[] upgradeGoldCosts = new int[0];

    [Header("Storage Capacity Per Level (When Inventory Present)")]
    public int[] storageCapacityPerLevel = new int[] { 20, 50, 100 };

    [Header("Timed Upgrade Settings")]
    [Tooltip("Real-time seconds required to upgrade from Lv.1->2 and Lv.2->3 (scaled by construction speed pacing).")]
    public float[] upgradeDurationSecondsPerLevel = new float[] { 30f, 55f };

    [Header("Timed Upgrade Runtime State")]
    [SerializeField] private bool isUpgrading;
    [SerializeField] private float upgradeProgress;
    private float _upgradeSfxTimer;

    public bool IsUpgrading => isUpgrading;
    public float UpgradeProgress => upgradeProgress;
    public float CurrentUpgradeDuration
    {
        get
        {
            if (entityLevel == null || upgradeDurationSecondsPerLevel == null || upgradeDurationSecondsPerLevel.Length == 0)
            {
                return 30f;
            }
            int idx = Mathf.Clamp(entityLevel.level - 1, 0, upgradeDurationSecondsPerLevel.Length - 1);
            return Mathf.Max(2f, upgradeDurationSecondsPerLevel[idx]);
        }
    }
    public float NormalizedUpgradeProgress => CurrentUpgradeDuration > 0.01f
        ? Mathf.Clamp01(upgradeProgress / CurrentUpgradeDuration)
        : 0f;
    public float UpgradeTimeRemainingSeconds
    {
        get
        {
            if (!isUpgrading) return 0f;
            float pacing = Mathf.Max(0.1f, GamePacingProfile.Active.constructionSpeedMultiplier);
            return Mathf.Max(0f, (CurrentUpgradeDuration - upgradeProgress) / pacing);
        }
    }

    public string GetFormattedUpgradeRemainingTime()
    {
        int totalSec = Mathf.CeilToInt(UpgradeTimeRemainingSeconds);
        return $"{totalSec / 60:00}:{totalSec % 60:00}";
    }

    public void RestoreUpgradeState(bool savedUpgrading, float savedProgress)
    {
        if (entityLevel == null || entityLevel.IsMaxLevel)
        {
            isUpgrading = false;
            upgradeProgress = 0f;
            return;
        }
        isUpgrading = savedUpgrading;
        upgradeProgress = savedUpgrading ? Mathf.Clamp(savedProgress, 0f, CurrentUpgradeDuration) : 0f;
    }

    private void Update()
    {
        if (!isUpgrading) return;

        if (entityLevel == null || entityLevel.IsMaxLevel)
        {
            isUpgrading = false;
            upgradeProgress = 0f;
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float pacingMult = Mathf.Max(0.1f, GamePacingProfile.Active.constructionSpeedMultiplier);
        upgradeProgress += Time.deltaTime * timeMult * pacingMult;
        _upgradeSfxTimer += Time.deltaTime * timeMult;

        if (_upgradeSfxTimer >= 2.8f)
        {
            _upgradeSfxTimer = 0f;
            VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.55f);
        }

        if (upgradeProgress >= CurrentUpgradeDuration)
        {
            isUpgrading = false;
            upgradeProgress = 0f;
            if (entityLevel.TryLevelUp())
            {
                VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.85f);
                InventoryHUD.ShowStatusMessage($"{DisplayName} upgraded to Lv.{entityLevel.level}!", 2.6f);
                VillageToastHUD.Push("Upgrade Complete", $"{DisplayName} reached Level {entityLevel.level}.", ToastCategory.Success, transform.position);
            }
        }
    }

    [Header("Visual Feedback")]
    [SerializeField] private float scaleBoostPerLevel = 0f;

    private Vector3 _baseScale;
    private Light _childLight;
    private float _baseLightRange;
    private float _baseLightIntensity;
    private bool _capturedBaseVisuals;

    public string DisplayName => string.IsNullOrEmpty(displayName) ? gameObject.name : displayName;

    /// <summary>
    /// Returns a concise one-line description of this building's role for the inspector panel.
    /// </summary>
    public string GetRoleDescription()
    {
        IProductionWorkshop ws = GetComponent<IProductionWorkshop>();
        if (ws != null && !string.IsNullOrEmpty(ws.RoleDescription)) return ws.RoleDescription;

        if (GetComponent<KeepBuilding>() != null) return "Town Center: unlocks Ages I-III, militia tiers, and village leadership.";
        if (GetComponent<HouseBuilding>() != null) return "Houses villagers, collects monthly taxes, and hosts backyard food plots.";
        if (GetComponent<TradingPostBuilding>() != null) return "Hosts traveling merchants to export goods for Gold and import supplies.";
        if (GetComponent<ResearchHallBuilding>() != null) return "Assigned scholars research Economy, Military, Defense, and Civic techs.";
        if (GetComponent<WoodcutterCampBuilding>() != null) return "Dispatches woodcutters to fell nearby trees and store raw Timber.";
        if (GetComponent<ForesterLodgeBuilding>() != null) return "Automatically plants tree saplings to sustain nearby forests.";
        if (GetComponent<FishermanHutBuilding>() != null) return "Catches fresh Fish along riverbanks and ponds for Food variety.";
        if (GetComponent<LivestockPastureBuilding>() != null) return "Raises sheep & cattle for Wool, Meat, and Leather.";
        if (GetComponent<SiegeWorkshopBuilding>() != null) return "Constructs Battering Rams and Catapults for assaulting fortifications.";
        if (GetComponent<MiningPitBuilding>() != null) return "Deep mine shaft providing unlimited Stone, Iron, or Gold once activated.";
        if (GetComponent<SmelterBuilding>() != null) return "Boosts village-wide ore mining and smelting efficiency.";

        MilitaryTrainingBuilding tr = GetComponent<MilitaryTrainingBuilding>();
        if (tr != null)
        {
            if (tr.IsBarracks) return "Trains Swordsmen and Spearmen from villagers using forged weapons.";
            if (tr.IsArcheryRange) return "Trains Archers and Crossbowmen using Bows or Crossbows.";
            return "Mounts trained militia onto warhorses for fast flanking cavalry.";
        }

        DefensiveStructure def = GetComponent<DefensiveStructure>();
        if (def != null)
        {
            if (def.defenseType == DefenseType.Tower) return "Elevated watchtower garrisoning archers with extended high-ground range.";
            if (def.defenseType == DefenseType.Gate) return "Fortified gate blocking raiders while letting friendly units pass.";
            return def.IsStoneWall ? "Heavy stone wall with battlement garrison slot for an archer." : "Timber defensive wall blocking and delaying enemy raiders.";
        }

        StorageNode sn = GetComponent<StorageNode>();
        if (sn != null && sn.role == StorageRole.Deposit) return "Central storage depot with dedicated haulers supplying workshops.";

        return "Village landmark supporting settlement growth and logistics.";
    }

    private void Awake()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        if (landmarkInventory == null)
        {
            landmarkInventory = GetComponent<Inventory>();
        }

        CaptureBaseVisuals();
    }

    private void OnEnable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }
    }

    private void Start()
    {
        ResolveStockpile();
        ApplyLevelEffects();

        // Deterministically restore/generate procedural stone foundation skirt for placed/loaded buildings on sloped terrain.
        if (isPlacedBuilding && GetComponent<BridgeStructure>() == null && GetComponent<MiningPitBuilding>() == null)
        {
            BuildingFoundation bf = GetComponent<BuildingFoundation>();
            if (bf == null)
            {
                bf = gameObject.AddComponent<BuildingFoundation>();
                BoxCollider box = GetComponent<BoxCollider>();
                if (box != null) bf.footprintSize = box.size;
                bf.RebuildFoundation(seatTransformToHighestCorner: false);
            }
        }
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    public int GetNextUpgradeCost()
    {
        if (entityLevel == null || entityLevel.IsMaxLevel)
        {
            return 0;
        }

        if (upgradeWoodCosts == null || upgradeWoodCosts.Length == 0)
        {
            return 5 * entityLevel.level;
        }

        int index = Mathf.Clamp(entityLevel.level - 1, 0, upgradeWoodCosts.Length - 1);
        return upgradeWoodCosts[index];
    }

    public int GetNextUpgradeGoldCost()
    {
        return GetLevelArrayCost(upgradeGoldCosts);
    }

    public int GetNextUpgradePlanksCost()
    {
        return GetLevelArrayCost(upgradePlanksCosts);
    }

    public int GetNextUpgradeCutStoneCost()
    {
        return GetLevelArrayCost(upgradeCutStoneCosts);
    }

    public int GetNextUpgradeIronIngotCost()
    {
        return GetLevelArrayCost(upgradeIronIngotCosts);
    }

    private int GetLevelArrayCost(int[] costs)
    {
        if (entityLevel == null || entityLevel.IsMaxLevel || costs == null || costs.Length == 0)
        {
            return 0;
        }

        int index = Mathf.Clamp(entityLevel.level - 1, 0, costs.Length - 1);
        return Mathf.Max(0, costs[index]);
    }

    public int GetNextUpgradeClothingCost()
    {
        if (entityLevel == null || entityLevel.IsMaxLevel) return 0;
        if (!GamePacingProfile.Active.strictHousingNeeds) return 0;
        if (GetComponent<HouseBuilding>() == null) return 0;
        // Upgrading Houses to Lv. 2 requires 2 Clothing, Lv. 3 requires 4 Clothing (Manor Lords burgage tiering).
        return entityLevel.level == 1 ? 2 : 4;
    }

    public string GetNextUpgradeCostLabel()
    {
        int wood = GetNextUpgradeCost();
        int planks = GetNextUpgradePlanksCost();
        int cutStone = GetNextUpgradeCutStoneCost();
        int ingots = GetNextUpgradeIronIngotCost();
        int gold = GetNextUpgradeGoldCost();
        int clothing = GetNextUpgradeClothingCost();

        if (planks <= 0 && cutStone <= 0 && ingots <= 0 && gold <= 0 && clothing <= 0)
        {
            return $"{wood} Wood";
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(48);
        if (wood > 0) sb.Append(wood).Append('W');
        if (planks > 0) { if (sb.Length > 0) sb.Append(' '); sb.Append(planks).Append('P'); }
        if (cutStone > 0) { if (sb.Length > 0) sb.Append(' '); sb.Append(cutStone).Append("CS"); }
        if (ingots > 0) { if (sb.Length > 0) sb.Append(' '); sb.Append(ingots).Append("Ing"); }
        if (gold > 0) { if (sb.Length > 0) sb.Append(' '); sb.Append(gold).Append('G'); }
        if (clothing > 0) { if (sb.Length > 0) sb.Append(' '); sb.Append(clothing).Append("Clth"); }
        return sb.Length > 0 ? sb.ToString() : "Free";
    }

    /// <summary>
    /// Returns a concise, player-facing description of what upgrading this building to the next level grants
    /// (e.g., storage capacity jump, extra workers/housing/garrison, faster production, Age unlock).
    /// </summary>
    public string GetNextUpgradeBenefitsSummary()
    {
        if (entityLevel == null || entityLevel.IsMaxLevel)
        {
            return string.Empty;
        }

        int curLv = Mathf.Max(1, entityLevel.level);
        int nextLv = curLv + 1;
        System.Collections.Generic.List<string> perks = new System.Collections.Generic.List<string>(4);

        KeepBuilding keep = GetComponent<KeepBuilding>();
        if (keep != null)
        {
            string ageLabel = nextLv >= 3 ? "Age III (Stone Keep)" : "Age II (Wooden Hall)";
            string tierRoman = nextLv >= 3 ? "III" : "II";
            perks.Add($"Unlocks {ageLabel}");
            perks.Add($"Promotes Militia to Tier {tierRoman}");
            perks.Add("+Keep HP");
        }

        HouseBuilding house = GetComponent<HouseBuilding>();
        if (house != null)
        {
            int curCap = curLv == 1 ? 2 : (curLv == 2 ? 3 : 4);
            int nextCap = nextLv == 2 ? 3 : 4;
            perks.Add($"Housing {curCap}->{nextCap}");
            perks.Add("+Tax yield & Approval");
        }

        DefensiveStructure def = GetComponent<DefensiveStructure>();
        if (def != null)
        {
            if (def.healthPerLevel != null && def.healthPerLevel.Length > 0)
            {
                int curHp = def.healthPerLevel[Mathf.Clamp(curLv - 1, 0, def.healthPerLevel.Length - 1)];
                int nextHp = def.healthPerLevel[Mathf.Clamp(nextLv - 1, 0, def.healthPerLevel.Length - 1)];
                if (nextHp > curHp) perks.Add($"HP {curHp}->{nextHp}");
            }
            if (def.defenseType == DefenseType.Tower && def.towerGarrisonPerLevel != null && def.towerGarrisonPerLevel.Length > 0)
            {
                int curG = def.towerGarrisonPerLevel[Mathf.Clamp(curLv - 1, 0, def.towerGarrisonPerLevel.Length - 1)];
                int nextG = def.towerGarrisonPerLevel[Mathf.Clamp(nextLv - 1, 0, def.towerGarrisonPerLevel.Length - 1)];
                if (nextG > curG) perks.Add($"Garrison {curG}->{nextG}");
                perks.Add("+2m firing range");
            }
        }

        if (GetComponent<BlacksmithProduction>() != null)
        {
            perks.Add("+1 Smith slot & faster forging");
        }

        if (GetComponent<ShieldmakerProduction>() != null)
        {
            perks.Add("+1 Joiner slot & faster crafting");
        }

        RefineryProduction refinery = GetComponent<RefineryProduction>();
        if (refinery != null)
        {
            perks.Add("+1 Worker slot & faster refining");
        }

        if (GetComponent<WoodcutterCampBuilding>() != null)
        {
            perks.Add("Faster woodcutting & larger log buffer");
        }

        if (GetComponent<ForesterLodgeBuilding>() != null)
        {
            perks.Add("Faster sapling planting & wider range");
        }

        if (GetComponent<FishermanHutBuilding>() != null)
        {
            perks.Add("Faster fishing & bigger catch buffer");
        }

        if (GetComponent<SmelterBuilding>() != null)
        {
            perks.Add("+25% village ore smelting speed");
        }

        if (GetComponent<MilitaryTrainingBuilding>() != null)
        {
            perks.Add("Faster soldier training");
        }

        if (GetComponent<ResearchHallBuilding>() != null)
        {
            perks.Add("Faster research & +Scholar speed");
        }

        if (GetComponent<TradingPostBuilding>() != null)
        {
            perks.Add("Richer merchant Gold & import stock");
        }

        if (GetComponent<LivestockPastureBuilding>() != null)
        {
            perks.Add("Higher Wool, Meat & Leather yield");
        }

        if (GetComponent<SiegeWorkshopBuilding>() != null)
        {
            perks.Add("Faster Siege Engine construction");
        }

        if (GetComponent<MiningPitBuilding>() != null)
        {
            perks.Add("Faster deep-shaft ore extraction");
        }

        // Storage capacity scaling (Woodpile, Storage House, Granary, Stone Camp, buffers).
        if (landmarkInventory != null && storageCapacityPerLevel != null && storageCapacityPerLevel.Length > 1)
        {
            int curCap = storageCapacityPerLevel[Mathf.Clamp(curLv - 1, 0, storageCapacityPerLevel.Length - 1)];
            int nextCap = storageCapacityPerLevel[Mathf.Clamp(nextLv - 1, 0, storageCapacityPerLevel.Length - 1)];
            if (nextCap > curCap)
            {
                perks.Add($"Storage {curCap}->{nextCap}");
            }
        }

        if (perks.Count == 0)
        {
            perks.Add("Higher building tier, visual upgrade & durability");
        }

        return string.Join(", ", perks);
    }

    public string GetUpgradeTechLockReason()
    {
        if (entityLevel == null || entityLevel.IsMaxLevel)
        {
            return string.Empty;
        }

        if (GetComponent<KeepBuilding>() != null && entityLevel.level == 1 && !HasBuiltStoneMason())
        {
            return "Requires Stonecutter (Stone Mason)";
        }

        return entityLevel.GetNextLevelLockReason();
    }

    public bool CanUpgrade()
    {
        if (entityLevel == null || entityLevel.IsMaxLevel || isUpgrading)
        {
            return false;
        }

        if (GetComponent<KeepBuilding>() != null && entityLevel.level == 1 && !HasBuiltStoneMason())
        {
            return false;
        }

        if (!entityLevel.IsNextLevelTechUnlocked())
        {
            return false;
        }

        ResolveStockpile();
        if (stockpileInventory == null)
        {
            return false;
        }

        int cost = GetNextUpgradeCost();
        int planksCost = GetNextUpgradePlanksCost();
        int cutStoneCost = GetNextUpgradeCutStoneCost();
        int ingotsCost = GetNextUpgradeIronIngotCost();
        int goldCost = GetNextUpgradeGoldCost();
        int clothingCost = GetNextUpgradeClothingCost();

        if (cost > 0 && !VillageStockpile.Has(ResourceType.Wood, cost, stockpileInventory)) return false;
        if (planksCost > 0 && !VillageStockpile.Has(ResourceType.Planks, planksCost, stockpileInventory)) return false;
        if (cutStoneCost > 0 && !VillageStockpile.Has(ResourceType.CutStone, cutStoneCost, stockpileInventory)) return false;
        if (ingotsCost > 0 && !VillageStockpile.Has(ResourceType.IronIngot, ingotsCost, stockpileInventory)) return false;
        if (goldCost > 0 && !VillageStockpile.Has(ResourceType.Gold, goldCost, stockpileInventory)) return false;
        if (clothingCost > 0 && !VillageStockpile.Has(ResourceType.Clothing, clothingCost, stockpileInventory)) return false;

        return cost > 0 || planksCost > 0 || cutStoneCost > 0 || ingotsCost > 0 || goldCost > 0 || clothingCost > 0;
    }

    public bool UpgradeLandmark()
    {
        if (!CanUpgrade())
        {
            return false;
        }

        int cost = GetNextUpgradeCost();
        int planksCost = GetNextUpgradePlanksCost();
        int cutStoneCost = GetNextUpgradeCutStoneCost();
        int ingotsCost = GetNextUpgradeIronIngotCost();
        int goldCost = GetNextUpgradeGoldCost();
        int clothingCost = GetNextUpgradeClothingCost();

        int removedWood = cost > 0 ? VillageStockpile.Remove(ResourceType.Wood, cost, stockpileInventory) : 0;
        int removedPlanks = planksCost > 0 ? VillageStockpile.Remove(ResourceType.Planks, planksCost, stockpileInventory) : 0;
        int removedCutStone = cutStoneCost > 0 ? VillageStockpile.Remove(ResourceType.CutStone, cutStoneCost, stockpileInventory) : 0;
        int removedIngots = ingotsCost > 0 ? VillageStockpile.Remove(ResourceType.IronIngot, ingotsCost, stockpileInventory) : 0;
        int removedGold = goldCost > 0 ? VillageStockpile.Remove(ResourceType.Gold, goldCost, stockpileInventory) : 0;
        int removedClothing = clothingCost > 0 ? VillageStockpile.Remove(ResourceType.Clothing, clothingCost, stockpileInventory) : 0;

        if (removedWood < cost || removedPlanks < planksCost || removedCutStone < cutStoneCost ||
            removedIngots < ingotsCost || removedGold < goldCost || removedClothing < clothingCost)
        {
            if (removedWood > 0) stockpileInventory.Add(ResourceType.Wood, removedWood);
            if (removedPlanks > 0) stockpileInventory.Add(ResourceType.Planks, removedPlanks);
            if (removedCutStone > 0) stockpileInventory.Add(ResourceType.CutStone, removedCutStone);
            if (removedIngots > 0) stockpileInventory.Add(ResourceType.IronIngot, removedIngots);
            if (removedGold > 0) stockpileInventory.Add(ResourceType.Gold, removedGold);
            if (removedClothing > 0) stockpileInventory.Add(ResourceType.Clothing, removedClothing);
            return false;
        }

        // Enter timed Upgrading state (completes automatically after CurrentUpgradeDuration).
        isUpgrading = true;
        upgradeProgress = 0f;
        _upgradeSfxTimer = 0f;
        VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.70f);
        InventoryHUD.ShowStatusMessage($"Upgrading {DisplayName} to Lv.{entityLevel.level + 1} ({GetFormattedUpgradeRemainingTime()})...", 2.4f);
        return true;
    }

    private void HandleLevelChanged(int newLevel)
    {
        ApplyLevelEffects();
    }

    private void ApplyLevelEffects()
    {
        if (entityLevel == null)
        {
            return;
        }

        CaptureBaseVisuals();

        // Scale storage capacity if this landmark has an Inventory (e.g., Town Center: 600 -> 900 -> 1200).
        if (landmarkInventory != null && storageCapacityPerLevel != null && storageCapacityPerLevel.Length > 0)
        {
            int idx = Mathf.Clamp(entityLevel.level - 1, 0, storageCapacityPerLevel.Length - 1);
            landmarkInventory.maxCapacity = Mathf.Max(storageCapacityPerLevel[idx], landmarkInventory.TotalItems);
        }

        // Town Center (or legacy Woodpile) acts as the village's starting Storehouse Deposit accepting all core resources & crafted weapons.
        StorageNode storageNode = GetComponent<StorageNode>();
        if (storageNode != null && (gameObject.name == "Woodpile" || GetComponent<KeepBuilding>() != null))
        {
            storageNode.acceptedResources = new ResourceType[]
            {
                ResourceType.Wood,
                ResourceType.Stone,
                ResourceType.Iron,
                ResourceType.Food,
                ResourceType.Gold,
                ResourceType.Sword,
                ResourceType.Bow,
                ResourceType.Spear,
                ResourceType.Crossbow,
                ResourceType.Planks,
                ResourceType.IronIngot,
                ResourceType.CutStone,
                ResourceType.Shield,
                ResourceType.Bread,
                ResourceType.Meat,
                ResourceType.Leather,
                ResourceType.LeatherArmor,
                ResourceType.MailArmor,
                ResourceType.Wool,
                ResourceType.Clothing,
                ResourceType.Vegetables,
                ResourceType.Eggs
            };
        }

        // Keep building scale constant across all levels (visual upgrades swap meshes/tiers instead of stretching).
        transform.localScale = _baseScale;

        // If this landmark has a cozy light (e.g., Campfire), brighten its warmth slightly on upgrade.
        if (_childLight != null)
        {
            float lightBoost = 1f + Mathf.Max(0, entityLevel.level - 1) * 0.25f;
            _childLight.range = _baseLightRange * lightBoost;
            _childLight.intensity = _baseLightIntensity * lightBoost;
        }
    }

    private void CaptureBaseVisuals()
    {
        if (_capturedBaseVisuals)
        {
            return;
        }

        _capturedBaseVisuals = true;
        _baseScale = transform.localScale;
        _childLight = GetComponentInChildren<Light>();
        if (_childLight != null)
        {
            _baseLightRange = _childLight.range;
            _baseLightIntensity = _childLight.intensity;
        }
    }

    private static bool HasBuiltStoneMason()
    {
        RefineryProduction[] refineries = FindObjectsByType<RefineryProduction>(FindObjectsInactive.Exclude);
        for (int i = 0; i < refineries.Length; i++)
        {
            RefineryProduction r = refineries[i];
            if (r == null || !r.isActiveAndEnabled) continue;
            if (r.outputResource != ResourceType.CutStone) continue;

            ConstructionSite site = r.GetComponent<ConstructionSite>();
            if (site != null && !site.IsComplete) continue;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Configurable refund fraction when demolishing a building (0.5 = 50% refund, 0.0 = no refund).
    /// </summary>
    public static float DemolishRefundFraction = 0.5f;

    public bool CanDemolish()
    {
        // Protect the player's Town Center / Keep from accidental demolition.
        if (GetComponent<KeepBuilding>() != null)
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Cleanly demolishes this building: unassigns residents, workers, builders, and garrisoned units,
    /// refunds the configured fraction of construction resources, frees NavMesh/colliders immediately,
    /// clears selection, and destroys the GameObject.
    /// </summary>
    public void DemolishBuilding(float refundFraction = -1f)
    {
        if (!CanDemolish())
        {
            return;
        }

        float effectiveRefund = refundFraction >= 0f ? Mathf.Clamp01(refundFraction) : Mathf.Clamp01(DemolishRefundFraction);
        string myEntityId = GameCommandDispatcher.GetEntityId(this);
        string label = DisplayName;
        Vector3 pos = transform.position;

        // 1. Unassign house residents cleanly.
        HouseBuilding house = GetComponent<HouseBuilding>();
        if (house != null)
        {
            house.ClearResidents();
        }

        // 2. Eject any garrisoned archers safely onto the NavMesh.
        DefensiveStructure defense = GetComponent<DefensiveStructure>();
        if (defense != null)
        {
            defense.UngarrisonAll();
        }

        // 3. Release any active builders if still under construction.
        ConstructionSite site = GetComponent<ConstructionSite>();
        if (site != null && !site.IsComplete)
        {
            site.ReleaseBuildersOnDemolish();
        }

        // 4. Release all workers/haulers/scholars assigned to this building.
        if (!string.IsNullOrEmpty(myEntityId))
        {
            RTSVillager[] allVillagers = FindObjectsByType<RTSVillager>();
            for (int i = 0; i < allVillagers.Length; i++)
            {
                RTSVillager v = allVillagers[i];
                if (v == null || !v.IsAlive) continue;
                if (v.assignedWorkplaceId == myEntityId)
                {
                    v.ReleaseFromWorkplaceToIdle();
                }
            }
        }

        // 5. Refund configured fraction of build cost to the main stockpile.
        string refundSummary = RefundBuildCost(effectiveRefund);

        // 6. Immediately disable colliders & NavMeshObstacles so footprint & NavMesh free up right away.
        Collider[] cols = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) cols[i].enabled = false;
        }

        UnityEngine.AI.NavMeshObstacle[] obstacles = GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true);
        for (int i = 0; i < obstacles.Length; i++)
        {
            if (obstacles[i] != null)
            {
                obstacles[i].carving = false;
                obstacles[i].enabled = false;
            }
        }

        // 7. Clear selection if this building was selected.
        RTSUnitSelector selector = FindAnyObjectByType<RTSUnitSelector>();
        if (selector != null && selector.SelectedLandmark == this)
        {
            selector.ClearAllSelections();
        }

        VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, pos, 0.75f);
        string msg = string.IsNullOrEmpty(refundSummary)
            ? $"Demolished {label}."
            : $"Demolished {label} ({refundSummary} refunded)";
        InventoryHUD.ShowStatusMessage(msg, 2.5f);

        Destroy(gameObject);

        if (house != null)
        {
            ImmigrationManager.NotifyStateChanged();
        }
    }

    private string RefundBuildCost(float refundFraction)
    {
        if (refundFraction <= 0.001f || string.IsNullOrEmpty(buildingDefinitionName))
        {
            return string.Empty;
        }

        BuildingDefinition def = FindMatchingBuildingDefinition(buildingDefinitionName);
        if (def == null)
        {
            return string.Empty;
        }

        Inventory mainInv = VillageStockpile.ResolveMainInventory(stockpileInventory);
        if (mainInv == null)
        {
            return string.Empty;
        }

        var parts = new List<string>(6);
        TryRefundResource(mainInv, ResourceType.Wood, Mathf.FloorToInt(def.woodCost * refundFraction), "W", parts);
        TryRefundResource(mainInv, ResourceType.Stone, Mathf.FloorToInt(def.stoneCost * refundFraction), "S", parts);
        TryRefundResource(mainInv, ResourceType.Iron, Mathf.FloorToInt(def.ironCost * refundFraction), "I", parts);
        TryRefundResource(mainInv, ResourceType.Planks, Mathf.FloorToInt(def.planksCost * refundFraction), "P", parts);
        TryRefundResource(mainInv, ResourceType.IronIngot, Mathf.FloorToInt(def.ironIngotCost * refundFraction), "II", parts);
        TryRefundResource(mainInv, ResourceType.CutStone, Mathf.FloorToInt(def.cutStoneCost * refundFraction), "CS", parts);
        TryRefundResource(mainInv, ResourceType.Gold, Mathf.FloorToInt(def.goldCost * refundFraction), "G", parts);

        return parts.Count > 0 ? string.Join(" ", parts) : string.Empty;
    }

    private static void TryRefundResource(Inventory inv, ResourceType type, int amount, string shortTag, List<string> parts)
    {
        if (amount <= 0) return;
        int added = inv.Add(type, amount);
        if (added > 0)
        {
            parts.Add($"+{added}{shortTag}");
        }
    }

    private static BuildingDefinition FindMatchingBuildingDefinition(string defName)
    {
        BuildBarHUD bar = FindAnyObjectByType<BuildBarHUD>();
        if (bar != null && bar.buildings != null)
        {
            for (int i = 0; i < bar.buildings.Count; i++)
            {
                BuildingDefinition d = bar.buildings[i];
                if (d != null && string.Equals(d.buildingName, defName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return d;
                }
            }
        }

        SaveGameManager sgm = FindAnyObjectByType<SaveGameManager>();
        if (sgm != null && sgm.buildingDefinitions != null)
        {
            for (int i = 0; i < sgm.buildingDefinitions.Count; i++)
            {
                BuildingDefinition d = sgm.buildingDefinitions[i];
                if (d != null && string.Equals(d.buildingName, defName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return d;
                }
            }
        }

        return null;
    }

    private void ResolveStockpile()
    {
        if (stockpileInventory != null)
        {
            return;
        }

        if (landmarkInventory != null && (gameObject.name == "Woodpile" || GetComponent<KeepBuilding>() != null))
        {
            stockpileInventory = landmarkInventory;
            return;
        }

        stockpileInventory = VillageStockpile.ResolveMainInventory();
    }
}
