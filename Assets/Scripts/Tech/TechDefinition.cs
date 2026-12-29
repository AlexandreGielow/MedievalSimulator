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
    [Range(1, 3)] public int requiredKeepLevel = 1; // 1 = Age I Campfire, 2 = Age II Wooden Hall, 3 = Age III Stone Keep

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
    [Tooltip("Trade gold & tax yield multiplier bonus (e.g. 0.20 = +20%).")]
    public float tradeAndTaxBonus = 0f;
    [Tooltip("Optional building definition name unlocked by this tech.")]
    public string unlocksBuildingId = string.Empty;

    public string GetAgeLabel()
    {
        if (requiredKeepLevel >= 3) return "Age III (Stone Keep)";
        if (requiredKeepLevel == 2) return "Age II (Wooden Hall)";
        return "Age I (Campfire)";
    }

    public float EffectiveResearchSeconds => Mathf.Max(1f, researchSeconds * GamePacingProfile.Active.researchTimeMultiplier);

    public bool CanAfford(Inventory stockpile, VillageFoodManager foodManager = null)
    {
        GamePacingProfile p = GamePacingProfile.Active;
        int w = p.ScaleResearchCost(woodCost);
        int s = p.ScaleResearchCost(stoneCost);
        int i = p.ScaleResearchCost(ironCost);
        int g = p.ScaleResearchCost(goldCost);
        int f = p.ScaleResearchCost(foodCost);

        if (w > 0 && !VillageStockpile.Has(ResourceType.Wood, w, stockpile)) return false;
        if (s > 0 && !VillageStockpile.Has(ResourceType.Stone, s, stockpile)) return false;
        if (i > 0 && !VillageStockpile.Has(ResourceType.Iron, i, stockpile)) return false;
        if (g > 0 && !VillageStockpile.Has(ResourceType.Gold, g, stockpile)) return false;

        if (f > 0)
        {
            int totalFood = foodManager != null
                ? foodManager.GetTotalVillageFood()
                : VillageStockpile.GetTotal(ResourceType.Food, stockpile);
            if (totalFood < f)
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

        GamePacingProfile p = GamePacingProfile.Active;
        int w = p.ScaleResearchCost(woodCost);
        int s = p.ScaleResearchCost(stoneCost);
        int i = p.ScaleResearchCost(ironCost);
        int g = p.ScaleResearchCost(goldCost);
        int f = p.ScaleResearchCost(foodCost);

        if (w > 0) VillageStockpile.Remove(ResourceType.Wood, w, stockpile);
        if (s > 0) VillageStockpile.Remove(ResourceType.Stone, s, stockpile);
        if (i > 0) VillageStockpile.Remove(ResourceType.Iron, i, stockpile);
        if (g > 0) VillageStockpile.Remove(ResourceType.Gold, g, stockpile);

        if (f > 0)
        {
            if (foodManager != null)
            {
                foodManager.ConsumeVillageFood(f);
            }
            else
            {
                VillageStockpile.Remove(ResourceType.Food, f, stockpile);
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
        StringBuilder sb = new StringBuilder(48);
        if (woodCost > 0) AppendPart(sb, $"{woodCost} Wood");
        if (stoneCost > 0) AppendPart(sb, $"{stoneCost} Stone");
        if (ironCost > 0) AppendPart(sb, $"{ironCost} Iron");
        if (foodCost > 0) AppendPart(sb, $"{foodCost} Food");
        if (goldCost > 0) AppendPart(sb, $"{goldCost} Gold");
        return sb.Length > 0 ? sb.ToString() : "Free";
    }

    /// <summary>
    /// Full resource names with color-coded Have / Need readouts (green when affordable, red when missing).
    /// </summary>
    public string GetDetailedRichCostLabel(Inventory stockpile, VillageFoodManager foodManager = null)
    {
        StringBuilder sb = new StringBuilder(128);
        AppendRichCost(sb, "Wood", woodCost, VillageStockpile.GetTotal(ResourceType.Wood, stockpile));
        AppendRichCost(sb, "Stone", stoneCost, VillageStockpile.GetTotal(ResourceType.Stone, stockpile));
        AppendRichCost(sb, "Iron", ironCost, VillageStockpile.GetTotal(ResourceType.Iron, stockpile));
        int totalFood = foodManager != null
            ? foodManager.GetTotalVillageFood()
            : VillageStockpile.GetTotal(ResourceType.Food, stockpile);
        AppendRichCost(sb, "Food", foodCost, totalFood);
        AppendRichCost(sb, "Gold", goldCost, VillageStockpile.GetTotal(ResourceType.Gold, stockpile));
        return sb.Length > 0 ? sb.ToString() : "<color=#7BE082>Free</color>";
    }

    private static void AppendRichCost(StringBuilder sb, string label, int need, int have)
    {
        if (need <= 0) return;
        if (sb.Length > 0) sb.Append("  ");
        string hex = have >= need ? "#7BE082" : "#FF7066";
        sb.Append("<color=").Append(hex).Append('>').Append(label).Append(": ").Append(have).Append('/').Append(need).Append("</color>");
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
