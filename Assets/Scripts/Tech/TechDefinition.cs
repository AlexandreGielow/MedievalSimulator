using System.Text;
using UnityEngine;

public enum TechCategory
{
    Economy,
    Military,
    Defense,
    Civic
}

/// <summary>
/// Data-driven technology blueprint (Age of Empires style) defining costs,
/// research duration, prerequisite chain, and global gameplay modifiers.
/// </summary>
[CreateAssetMenu(fileName = "NewTechDefinition", menuName = "MedievalSimulator/Tech Definition")]
public class TechDefinition : ScriptableObject
{
    [Header("Identity")]
    public string techId = "tech_id";
    public string displayName = "New Technology";
    [TextArea(2, 4)] public string description = string.Empty;
    public Sprite icon;
    public TechCategory category = TechCategory.Economy;

    [Header("Research Cost & Time")]
    [Min(0)] public int woodCost = 6;
    [Min(0)] public int stoneCost = 0;
    [Min(0)] public int ironCost = 0;
    [Min(0)] public int foodCost = 0;
    [Min(0)] public int goldCost = 0;
    [Min(1f)] public float researchSeconds = 20f;

    [Header("Prerequisites")]
    public TechDefinition[] prerequisites = new TechDefinition[0];

    [Header("Modifier Payload")]
    [Tooltip("Global gather speed bonus applied to all resources (e.g. 0.10 = +10%).")]
    public float gatherSpeedBonus = 0f;
    [Tooltip("Woodcutting speed bonus (e.g. 0.20 = +20%).")]
    public float woodGatherSpeedBonus = 0f;
    [Tooltip("Mining (Stone & Iron) speed bonus (e.g. 0.20 = +20%).")]
    public float miningGatherSpeedBonus = 0f;
    [Tooltip("Farming / Food gathering speed bonus (e.g. 0.25 = +25%).")]
    public float foodGatherSpeedBonus = 0f;
    [Tooltip("Flat extra carry capacity added to every villager.")]
    public int carryCapacityBonus = 0;
    [Tooltip("Melee (Combat / Riding) attack damage multiplier bonus (e.g. 0.20 = +20%).")]
    public float meleeDamageBonus = 0f;
    [Tooltip("Archery ranged attack damage multiplier bonus (e.g. 0.20 = +20%).")]
    public float rangedDamageBonus = 0f;
    [Tooltip("Defensive structure (Wall, Gate, Watchtower) max HP bonus (e.g. 0.35 = +35%).")]
    public float wallHpBonus = 0f;
    [Tooltip("Optional building definition name unlocked by this tech.")]
    public string unlocksBuildingId = string.Empty;

    public bool CanAfford(Inventory stockpile, VillageFoodManager foodManager = null)
    {
        if (woodCost > 0 && (stockpile == null || !stockpile.HasAmount(ResourceType.Wood, woodCost)))
        {
            return false;
        }

        if (stoneCost > 0 && (stockpile == null || !stockpile.HasAmount(ResourceType.Stone, stoneCost)))
        {
            return false;
        }

        if (ironCost > 0 && (stockpile == null || !stockpile.HasAmount(ResourceType.Iron, ironCost)))
        {
            return false;
        }

        if (goldCost > 0 && (stockpile == null || !stockpile.HasAmount(ResourceType.Gold, goldCost)))
        {
            return false;
        }

        if (foodCost > 0)
        {
            int totalFood = foodManager != null
                ? foodManager.GetTotalVillageFood()
                : (stockpile != null ? stockpile.GetAmount(ResourceType.Food) : 0);
            if (totalFood < foodCost)
            {
                return false;
            }
        }

        return true;
    }

    public bool ConsumeCost(Inventory stockpile, VillageFoodManager foodManager = null)
    {
        if (!CanAfford(stockpile, foodManager))
        {
            return false;
        }

        if (woodCost > 0 && stockpile != null) stockpile.Remove(ResourceType.Wood, woodCost);
        if (stoneCost > 0 && stockpile != null) stockpile.Remove(ResourceType.Stone, stoneCost);
        if (ironCost > 0 && stockpile != null) stockpile.Remove(ResourceType.Iron, ironCost);
        if (goldCost > 0 && stockpile != null) stockpile.Remove(ResourceType.Gold, goldCost);

        if (foodCost > 0)
        {
            if (foodManager != null)
            {
                foodManager.ConsumeVillageFood(foodCost);
            }
            else if (stockpile != null)
            {
                stockpile.Remove(ResourceType.Food, foodCost);
            }
        }

        return true;
    }

    public void RefundCost(Inventory stockpile)
    {
        if (stockpile == null) return;
        if (woodCost > 0) stockpile.Add(ResourceType.Wood, woodCost);
        if (stoneCost > 0) stockpile.Add(ResourceType.Stone, stoneCost);
        if (ironCost > 0) stockpile.Add(ResourceType.Iron, ironCost);
        if (foodCost > 0) stockpile.Add(ResourceType.Food, foodCost);
        if (goldCost > 0) stockpile.Add(ResourceType.Gold, goldCost);
    }

    public string GetCostLabel()
    {
        StringBuilder sb = new StringBuilder(32);
        if (woodCost > 0) AppendPart(sb, $"{woodCost}W");
        if (stoneCost > 0) AppendPart(sb, $"{stoneCost}S");
        if (ironCost > 0) AppendPart(sb, $"{ironCost}I");
        if (foodCost > 0) AppendPart(sb, $"{foodCost}F");
        if (goldCost > 0) AppendPart(sb, $"{goldCost}G");
        return sb.Length > 0 ? sb.ToString() : "Free";
    }

    public string GetBonusSummary()
    {
        StringBuilder sb = new StringBuilder(96);
        if (gatherSpeedBonus > 0.001f) AppendBonus(sb, $"+{Mathf.RoundToInt(gatherSpeedBonus * 100f)}% Gather Speed");
        if (woodGatherSpeedBonus > 0.001f) AppendBonus(sb, $"+{Mathf.RoundToInt(woodGatherSpeedBonus * 100f)}% Woodcutting");
        if (miningGatherSpeedBonus > 0.001f) AppendBonus(sb, $"+{Mathf.RoundToInt(miningGatherSpeedBonus * 100f)}% Mining");
        if (foodGatherSpeedBonus > 0.001f) AppendBonus(sb, $"+{Mathf.RoundToInt(foodGatherSpeedBonus * 100f)}% Farming");
        if (carryCapacityBonus > 0) AppendBonus(sb, $"+{carryCapacityBonus} Carry Capacity");
        if (meleeDamageBonus > 0.001f) AppendBonus(sb, $"+{Mathf.RoundToInt(meleeDamageBonus * 100f)}% Melee DMG");
        if (rangedDamageBonus > 0.001f) AppendBonus(sb, $"+{Mathf.RoundToInt(rangedDamageBonus * 100f)}% Archery DMG");
        if (wallHpBonus > 0.001f) AppendBonus(sb, $"+{Mathf.RoundToInt(wallHpBonus * 100f)}% Wall/Gate HP");
        if (!string.IsNullOrEmpty(unlocksBuildingId)) AppendBonus(sb, $"Unlocks {unlocksBuildingId}");
        return sb.Length > 0 ? sb.ToString() : description;
    }

    private static void AppendPart(StringBuilder sb, string part)
    {
        if (sb.Length > 0) sb.Append(' ');
        sb.Append(part);
    }

    private static void AppendBonus(StringBuilder sb, string text)
    {
        if (sb.Length > 0) sb.Append(", ");
        sb.Append(text);
    }
}
