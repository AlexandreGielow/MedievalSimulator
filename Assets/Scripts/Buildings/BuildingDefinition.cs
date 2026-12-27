using System.Text;
using UnityEngine;

public enum BuildingCategory
{
    Economy,
    Storage,
    Military,
    Housing,
    Defense,
    Infrastructure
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

    [Header("Placement & Prefab")]
    public Vector3 footprintSize = new Vector3(3f, 2.5f, 3f);
    public GameObject prefab;
    public bool requiresWaterCrossing = false;

    [Header("Storage & Progression")]
    public bool hasInventory = false;
    [Min(0)] public int baseStorageCapacity = 20;
    [Min(1)] public int maxLevel = 3;

    [Header("Technology Requirement")]
    [Tooltip("Optional TechDefinition.techId required to unlock this building (empty = unlocked by default).")]
    public string requiredTechId = string.Empty;

    public bool IsUnlocked()
    {
        if (!string.IsNullOrEmpty(requiredTechId))
        {
            return TechManager.CheckRequirement(requiredTechId);
        }

        if (TechManager.Instance != null)
        {
            return TechManager.Instance.IsBuildingUnlocked(buildingName);
        }

        return true;
    }

    public string GetLockReason()
    {
        if (IsUnlocked())
        {
            return string.Empty;
        }

        string techName = TechManager.FormatRequirementName(requiredTechId);
        return string.IsNullOrEmpty(techName) ? "Locked" : $"Requires: {techName}";
    }

    public bool CanAfford(Inventory stockpile)
    {
        if (stockpile == null)
        {
            return false;
        }

        if (woodCost > 0 && !stockpile.HasAmount(ResourceType.Wood, woodCost))
        {
            return false;
        }

        if (stoneCost > 0 && !stockpile.HasAmount(ResourceType.Stone, stoneCost))
        {
            return false;
        }

        if (ironCost > 0 && !stockpile.HasAmount(ResourceType.Iron, ironCost))
        {
            return false;
        }

        return true;
    }

    public bool ConsumeCost(Inventory stockpile)
    {
        if (!CanAfford(stockpile))
        {
            return false;
        }

        if (woodCost > 0)
        {
            stockpile.Remove(ResourceType.Wood, woodCost);
        }

        if (stoneCost > 0)
        {
            stockpile.Remove(ResourceType.Stone, stoneCost);
        }

        if (ironCost > 0)
        {
            stockpile.Remove(ResourceType.Iron, ironCost);
        }

        return true;
    }

    public string GetCostLabel()
    {
        StringBuilder sb = new StringBuilder(24);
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
                AppendStat(sb, "Crafts: Sword, Bow, Spear");
                AppendStat(sb, $"Smiths: {Mathf.Max(2, blacksmith.maxSmiths)}");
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
