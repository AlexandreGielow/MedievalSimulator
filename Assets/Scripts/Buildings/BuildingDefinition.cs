using System.Text;
using UnityEngine;

public enum BuildingCategory
{
    Economy,
    Storage,
    Military,
    Housing,
    Defense,
    Infrastructure,
    Harvesting,
    Industry,
    Civic,
    Food
}

/// <summary>
/// Data-driven blueprint defining a buildable medieval landmark, including
/// category, icon thumbnail, Wood/Stone/Iron costs, description, and live stat summary.
/// </summary>
[CreateAssetMenu(fileName = "NewBuildingDefinition", menuName = "MedievalSimulator/Building Definition")]
public class BuildingDefinition : ScriptableObject
{
    [Header("Identity")]
    public string buildingName = "New Building";
    public BuildingCategory category = BuildingCategory.Economy;
    public Texture2D icon;
    [TextArea(1, 3)] public string description = string.Empty;

    [Header("Construction Cost")]
    [Min(0)] public int woodCost = 4;
    [Min(0)] public int stoneCost = 0;
    [Min(0)] public int ironCost = 0;
    [Min(0)] public int planksCost = 0;
    [Min(0)] public int ironIngotCost = 0;
    [Min(0)] public int cutStoneCost = 0;
    [Min(0)] public int goldCost = 0;

    [Header("Placement & Prefab")]
    public Vector3 footprintSize = new Vector3(3f, 2.5f, 3f);
    public GameObject prefab;
    public bool requiresWaterCrossing = false;
    public bool requiresWaterBank = false;
    public bool requiresMineralNode = false;

    [Header("Storage & Progression")]
    public bool hasInventory = false;
    [Min(0)] public int baseStorageCapacity = 20;
    [Min(1)] public int maxLevel = 3;

    [Header("Technology & Age Requirement")]
    [Range(1, 3)] public int requiredKeepLevel = 1;
    [Tooltip("Optional TechDefinition.techId required to unlock this building (empty = unlocked by default).")]
    public string requiredTechId = string.Empty;

    public bool IsTownCenter => prefab != null && prefab.GetComponent<KeepBuilding>() != null;

    public bool IsFree =>
        woodCost <= 0 && stoneCost <= 0 && ironCost <= 0 &&
        planksCost <= 0 && ironIngotCost <= 0 && cutStoneCost <= 0 && goldCost <= 0;

    public bool IsUnlocked()
    {
        if (IsTownCenter)
        {
            // Only one Town Center can be built per village.
            return KeepBuilding.Instance == null;
        }

#if UNITY_EDITOR
        // In Unity Editor Play Mode, keep every building unlocked and enabled for rapid testing.
        return true;
#else
        // The Town Center must be built first before any other structure.
        if (KeepBuilding.Instance == null)
        {
            return false;
        }

        if (requiredKeepLevel > 1 && KeepBuilding.CurrentKeepLevel < requiredKeepLevel)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(requiredTechId))
        {
            return TechManager.CheckRequirement(requiredTechId);
        }

        if (TechManager.Instance != null)
        {
            return TechManager.Instance.IsBuildingUnlocked(buildingName);
        }

        return true;
#endif
    }

    public string GetLockReason()
    {
        if (IsUnlocked())
        {
            return string.Empty;
        }

        if (IsTownCenter && KeepBuilding.Instance != null)
        {
            return "Already Built (Max 1)";
        }

        if (!IsTownCenter && KeepBuilding.Instance == null)
        {
            return "Build Town Center First";
        }

        if (requiredKeepLevel > 1 && KeepBuilding.CurrentKeepLevel < requiredKeepLevel)
        {
            string ageName = requiredKeepLevel >= 3 ? "Age III Stone Keep" : "Age II Wooden Hall";
            return $"Requires Town Center Lv.{requiredKeepLevel} ({ageName})";
        }

        string techName = TechManager.FormatRequirementName(requiredTechId);
        return string.IsNullOrEmpty(techName) ? "Locked" : $"Requires: {techName}";
    }

    public bool CanAfford(Inventory stockpile)
    {
#if UNITY_EDITOR
        return true;
#else
        if (IsFree)
        {
            return true;
        }

        Inventory resolved = VillageStockpile.ResolveMainInventory(stockpile);
        if (resolved == null)
        {
            return false;
        }

        // Village-wide pool: Town Center / stockpile + Woodcutter Lodge / Stone Camp / Granary / workshop buffers.
        if (woodCost > 0 && !VillageStockpile.Has(ResourceType.Wood, woodCost, resolved)) return false;
        if (stoneCost > 0 && !VillageStockpile.Has(ResourceType.Stone, stoneCost, resolved)) return false;
        if (ironCost > 0 && !VillageStockpile.Has(ResourceType.Iron, ironCost, resolved)) return false;
        if (planksCost > 0 && !VillageStockpile.Has(ResourceType.Planks, planksCost, resolved)) return false;
        if (ironIngotCost > 0 && !VillageStockpile.Has(ResourceType.IronIngot, ironIngotCost, resolved)) return false;
        if (cutStoneCost > 0 && !VillageStockpile.Has(ResourceType.CutStone, cutStoneCost, resolved)) return false;
        if (goldCost > 0 && !VillageStockpile.Has(ResourceType.Gold, goldCost, resolved)) return false;

        return true;
#endif
    }

    public bool ConsumeCost(Inventory stockpile)
    {
        if (IsFree)
        {
            return true;
        }

        if (!CanAfford(stockpile))
        {
            return false;
        }

        Inventory resolved = VillageStockpile.ResolveMainInventory(stockpile);
        if (woodCost > 0) VillageStockpile.Remove(ResourceType.Wood, woodCost, resolved);
        if (stoneCost > 0) VillageStockpile.Remove(ResourceType.Stone, stoneCost, resolved);
        if (ironCost > 0) VillageStockpile.Remove(ResourceType.Iron, ironCost, resolved);
        if (planksCost > 0) VillageStockpile.Remove(ResourceType.Planks, planksCost, resolved);
        if (ironIngotCost > 0) VillageStockpile.Remove(ResourceType.IronIngot, ironIngotCost, resolved);
        if (cutStoneCost > 0) VillageStockpile.Remove(ResourceType.CutStone, cutStoneCost, resolved);
        if (goldCost > 0) VillageStockpile.Remove(ResourceType.Gold, goldCost, resolved);

        return true;
    }

    public string GetCostLabel()
    {
        StringBuilder sb = new StringBuilder(36);
        if (woodCost > 0) sb.Append(woodCost).Append("W");
        if (stoneCost > 0)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(stoneCost).Append("S");
        }
        if (ironCost > 0)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(ironCost).Append("I");
        }
        if (planksCost > 0)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(planksCost).Append("P");
        }
        if (ironIngotCost > 0)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(ironIngotCost).Append("Ing");
        }
        if (cutStoneCost > 0)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(cutStoneCost).Append("CS");
        }
        if (goldCost > 0)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(goldCost).Append("G");
        }

        return sb.Length > 0 ? sb.ToString() : "Free";
    }

    /// <summary>
    /// Builds a concise, live stat line by inspecting this definition and its prefab components.
    /// </summary>
    public string GetStatsSummary()
    {
        StringBuilder sb = new StringBuilder(96);

        if (prefab != null)
        {
            PlantableTreeGrowth treeGrowth = prefab.GetComponent<PlantableTreeGrowth>();
            if (treeGrowth != null)
            {
                HarvestableNode hn = prefab.GetComponent<HarvestableNode>();
                int yield = hn != null ? hn.remainingYield : 3;
                AppendStat(sb, $"Grows in {treeGrowth.daysToMature:0.#} Days");
                AppendStat(sb, $"Yields: {yield} Wood");
                return sb.ToString();
            }

            FarmFieldPlot farmPlot = prefab.GetComponent<FarmFieldPlot>();
            if (farmPlot != null)
            {
                AppendStat(sb, $"Grows in {farmPlot.daysToGrow:0.#} Days");
                AppendStat(sb, $"Yields: {farmPlot.yieldPerHarvest} Food");
                return sb.ToString();
            }

            HouseBuilding house = prefab.GetComponent<HouseBuilding>();
            if (house != null)
            {
                int res = Mathf.Max(1, house.maxResidents);
                AppendStat(sb, $"Housing: +{res} Pop (up to +{maxLevel})");
            }

            MilitaryTrainingBuilding training = prefab.GetComponent<MilitaryTrainingBuilding>();
            if (training != null)
            {
                AppendStat(sb, $"Trains: {training.GetTrainedSkillLabel()}");
                AppendStat(sb, $"Slots: {Mathf.Max(2, training.maxTrainees)}");
            }

            ResearchHallBuilding researchHall = prefab.GetComponent<ResearchHallBuilding>();
            if (researchHall != null)
            {
                AppendStat(sb, "Unlocks Tech Tree [T]");
                AppendStat(sb, $"Scholars: {Mathf.Max(2, researchHall.maxScholars)}");
            }

            BlacksmithProduction blacksmith = prefab.GetComponent<BlacksmithProduction>();
            if (blacksmith != null)
            {
                AppendStat(sb, "Crafts: Sword, Bow, Spear, Crossbow");
                AppendStat(sb, $"Smiths: {Mathf.Max(2, blacksmith.maxSmiths)}");
            }

            RefineryProduction refinery = prefab.GetComponent<RefineryProduction>();
            if (refinery != null)
            {
                AppendStat(sb, $"Refines: {refinery.GetRecipeSummary()}");
                AppendStat(sb, $"Workers: {Mathf.Max(2, refinery.maxWorkers)}");
            }

            FishermanHutBuilding fishermanHut = prefab.GetComponent<FishermanHutBuilding>();
            if (fishermanHut != null)
            {
                AppendStat(sb, $"Catches: {fishermanHut.fishPerCycle} Fish (Food)");
                AppendStat(sb, $"Fishermen: {Mathf.Max(1, fishermanHut.maxFishermen)}");
                AppendStat(sb, "Water Bank Only");
            }

            ForesterLodgeBuilding foresterLodge = prefab.GetComponent<ForesterLodgeBuilding>();
            if (foresterLodge != null)
            {
                AppendStat(sb, "Auto-plants Tree Saplings");
                AppendStat(sb, $"Foresters: {Mathf.Max(1, foresterLodge.maxForesters)}");
            }

            MiningPitBuilding miningPit = prefab.GetComponent<MiningPitBuilding>();
            if (miningPit != null)
            {
                AppendStat(sb, "Unlimited Stone/Iron/Gold");
                AppendStat(sb, $"Activate: {miningPit.activationGoldCost}G");
            }

            DefensiveStructure defense = prefab.GetComponent<DefensiveStructure>();
            if (defense != null)
            {
                int hp = defense.healthPerLevel != null && defense.healthPerLevel.Length > 0
                    ? defense.healthPerLevel[0]
                    : defense.maxHealth;
                AppendStat(sb, $"HP: {hp}");
                if (defense.defenseType == DefenseType.Tower)
                {
                    int garr = defense.towerGarrisonPerLevel != null && defense.towerGarrisonPerLevel.Length > 0
                        ? defense.towerGarrisonPerLevel[0]
                        : 2;
                    AppendStat(sb, $"Garrison: {garr}");
                }
                else if (defense.defenseType == DefenseType.Gate)
                {
                    AppendStat(sb, "Toggleable Gate");
                }
            }

            BridgeStructure bridge = prefab.GetComponent<BridgeStructure>();
            if (bridge != null || requiresWaterCrossing)
            {
                AppendStat(sb, "River Crossing");
            }

            StorageNode storage = prefab.GetComponent<StorageNode>();
            if (storage != null)
            {
                string roleTag = storage.role == StorageRole.ProducerBuffer ? "Buffer" : "Storage";
                AppendStat(sb, $"{roleTag}: {baseStorageCapacity} ({storage.GetAcceptedResourcesLabel()})");
            }
            else if (hasInventory && baseStorageCapacity > 0)
            {
                AppendStat(sb, $"Storage: {baseStorageCapacity}");
            }
        }

        AppendStat(sb, $"Max Lv. {maxLevel}");
        return sb.ToString();
    }

    private static void AppendStat(StringBuilder sb, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (sb.Length > 0) sb.Append("  |  ");
        sb.Append(text);
    }
}
