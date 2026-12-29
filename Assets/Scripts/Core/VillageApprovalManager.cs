using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum TaxLevel
{
    None = 0,
    Low = 1,
    Normal = 2,
    High = 3
}

/// <summary>
/// Manages village Taxes, monthly Gold collection from occupied houses,
/// military upkeep, and Village Approval / Happiness (0-100) which directly
/// controls immigration speed in ImmigrationManager.
/// </summary>
public class VillageApprovalManager : MonoBehaviour
{
    public static VillageApprovalManager Instance { get; private set; }

    [Header("References")]
    public Inventory stockpileInventory;

    [Header("Policy & Runtime State")]
    public TaxLevel currentTaxLevel = TaxLevel.Normal;
    [Range(0, 100)] [SerializeField] private int approval = 60;
    [SerializeField] private bool hasUnpaidUpkeep;
    [SerializeField] private int lastMonthlyNetGold;
    [SerializeField] private int lastMonthlyGrossTax;
    [SerializeField] private int lastMonthlyUpkeep;
    [SerializeField] private int projectedMonthlyNetGold;

    private float _nextRefreshTime;
    private string _cachedBreakdown = string.Empty;
    private readonly StringBuilder _sb = new StringBuilder(128);

    public int Approval => approval;
    public bool HasUnpaidUpkeep => hasUnpaidUpkeep;
    public int LastMonthlyNetGold => lastMonthlyNetGold;
    public int LastMonthlyGrossTax => lastMonthlyGrossTax;
    public int LastMonthlyUpkeep => lastMonthlyUpkeep;
    public int ProjectedMonthlyNetGold => projectedMonthlyNetGold;
    public string BreakdownSummary => _cachedBreakdown;

    public event Action OnApprovalOrTaxChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResolveReferences();
    }

    private void OnEnable()
    {
        BindEvents();
        RecalculateApproval();
    }

    private void Start()
    {
        ResolveReferences();
        BindEvents();
        RecalculateApproval();
    }

    private void OnDisable()
    {
        UnbindEvents();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (Time.unscaledTime >= _nextRefreshTime)
        {
            _nextRefreshTime = Time.unscaledTime + 1.0f;
            RecalculateApproval();
        }
    }

    public void CycleTaxLevel()
    {
        int next = ((int)currentTaxLevel + 1) % 4;
        SetTaxLevel((TaxLevel)next, showStatusToast: true);
    }

    public void SetTaxLevel(TaxLevel level, bool showStatusToast = false)
    {
        currentTaxLevel = level;
        RecalculateApproval();

        if (showStatusToast)
        {
            int projectedNet = CalculateProjectedMonthlyNetGold(out int gross, out int upkeep);
            string sign = projectedNet >= 0 ? "+" : "";
            InventoryHUD.ShowStatusMessage(
                $"Tax set to {GetTaxLevelLabel(currentTaxLevel)} ({sign}{projectedNet}G/mo) | Approval: {approval}% ({GetApprovalMoodLabel()})",
                3.0f);
        }
    }

    public void RestoreState(int savedTaxLevel, bool savedUnpaidUpkeep)
    {
        currentTaxLevel = (TaxLevel)Mathf.Clamp(savedTaxLevel, 0, 3);
        hasUnpaidUpkeep = savedUnpaidUpkeep;
        RecalculateApproval();
    }

    public int GetHouseMonthlyTaxYield(HouseBuilding house)
    {
        if (house == null || !house.isActiveAndEnabled || house.OccupiedSlots <= 0)
        {
            return 0;
        }

        int lvl = house.entityLevel != null ? Mathf.Max(1, house.entityLevel.level) : 1;
        int baseYield;
        switch (currentTaxLevel)
        {
            case TaxLevel.None:   return 0;
            case TaxLevel.Low:    baseYield = 1 + (lvl - 1); break;
            case TaxLevel.Normal: baseYield = 2 + (lvl - 1); break;
            case TaxLevel.High:   baseYield = 3 + (lvl - 1) * 2; break;
            default:              return 0;
        }
        float techMult = TechManager.Instance != null ? TechManager.Instance.GetTradeAndTaxBonusMultiplier() : 1f;
        return Mathf.Max(1, Mathf.RoundToInt(baseYield * techMult));
    }

    public int CalculateProjectedMonthlyNetGold(out int grossTax, out int upkeep)
    {
        grossTax = 0;
        HouseBuilding[] houses = FindObjectsByType<HouseBuilding>(FindObjectsSortMode.None);
        for (int i = 0; i < houses.Length; i++)
        {
            grossTax += GetHouseMonthlyTaxYield(houses[i]);
        }

        int trainedSoldiers = 0;
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v != null && v.IsAlive && v.CommittedBranch != MilitaryBranch.None)
            {
                trainedSoldiers++;
            }
        }

        // Gentle military upkeep: 1 Gold per 2 trained soldiers.
        upkeep = trainedSoldiers / 2;
        return grossTax - upkeep;
    }

    public void RecalculateApproval()
    {
        int score = 55; // Base village morale.
        _sb.Clear();

        // 1. Food & Variety (-30 to +15).
        int foodMod = 0;
        VillageFoodManager foodMgr = VillageFoodManager.Instance;
        if (foodMgr != null)
        {
            if (foodMgr.IsStarving)
            {
                foodMod = -30;
                AppendFactor("Famine", foodMod);
            }
            else
            {
                int totalFood = foodMgr.GetTotalVillageFood();
                int dailyDemand = Mathf.Max(1, foodMgr.GetDailyFoodDemand());
                if (totalFood < dailyDemand * 2)
                {
                    foodMod = -8;
                    AppendFactor("Low Food", foodMod);
                }
                else if (totalFood >= dailyDemand * 4)
                {
                    foodMod = 8;
                    AppendFactor("Well-Fed", foodMod);
                }

                int varietyMod = ComputeFoodVarietyBonus(out string varietyLabel);
                if (varietyMod > 0)
                {
                    foodMod += varietyMod;
                    AppendFactor(varietyLabel, varietyMod);
                }
            }
        }
        score += foodMod;

        // 2. Safety & Fortifications (-15 to +15).
        RaidManager raidMgr = RaidManager.Instance;
        if (raidMgr != null && raidMgr.ActiveRaiderCount > 0)
        {
            score -= 15;
            AppendFactor("Raiders", -15);
        }
        else
        {
            int safetyMod = ComputeSafetyBonus();
            if (safetyMod > 0)
            {
                score += safetyMod;
                AppendFactor("Safety", safetyMod);
            }
        }

        // 3. Housing Comfort (-10 to +8).
        int housingMod = ComputeHousingBonus(out string housingLabel);

        // 3b. Tavern / Alehouse Morale Bonus (+12 to +20 when stocked & serving).
        int tavernMod = TavernBuilding.GetTotalTavernApprovalBonus();
        if (tavernMod > 0)
        {
            score += tavernMod;
            AppendFactor("Alehouse", tavernMod);
        }
        if (housingMod != 0)
        {
            score += housingMod;
            AppendFactor(housingLabel, housingMod);
        }

        // 4. Tax Burden (-18 to +12).
        int taxMod = GetTaxApprovalModifier(currentTaxLevel);
        if (taxMod != 0)
        {
            score += taxMod;
            AppendFactor("Taxes", taxMod);
        }

        // 5. Clothing Warmth & Winter Firewood / Freezing Penalty.
        int totalClothing = VillageStockpile.GetTotal(ResourceType.Clothing);
        int livingPop = ImmigrationManager.Instance != null ? ImmigrationManager.Instance.CurrentPopulation : 0;
        bool hasWarmClothing = livingPop > 0 && totalClothing >= livingPop;
        if (hasWarmClothing)
        {
            score += 8;
            AppendFactor("Warm Clothing", +8);
        }
        else if (livingPop > 0 && totalClothing * 2 >= livingPop)
        {
            score += 4;
            AppendFactor("Clothing", +4);
        }

        if (foodMgr != null && foodMgr.IsFreezing)
        {
            int freezePen = hasWarmClothing ? -7 : -15;
            score += freezePen;
            AppendFactor(hasWarmClothing ? "Freezing (Clothed)" : "Freezing", freezePen);
        }

        // 6. Unpaid Upkeep Penalty (-8).
        if (hasUnpaidUpkeep)
        {
            score -= 8;
            AppendFactor("Unpaid Upkeep", -8);
        }

        int clamped = Mathf.Clamp(score, 0, 100);
        _cachedBreakdown = _sb.Length > 0 ? _sb.ToString() : "Balanced";
        projectedMonthlyNetGold = CalculateProjectedMonthlyNetGold(out _, out _);

        if (clamped != approval)
        {
            approval = clamped;
            OnApprovalOrTaxChanged?.Invoke();
        }
    }

    public string GetApprovalMoodLabel()
    {
        if (approval >= 75) return "Prosperous";
        if (approval >= 45) return "Content";
        if (approval >= 25) return "Restless";
        return "Unrest";
    }

    public string GetImmigrationPaceLabel()
    {
        if (approval >= 75) return "Fast (2x)";
        if (approval >= 45) return "Normal";
        if (approval >= 25) return "Slow";
        return "Paused";
    }

    public static string GetTaxLevelLabel(TaxLevel level)
    {
        switch (level)
        {
            case TaxLevel.None: return "None";
            case TaxLevel.Low: return "Low";
            case TaxLevel.High: return "High";
            default: return "Normal";
        }
    }

    public static int GetTaxApprovalModifier(TaxLevel level)
    {
        switch (level)
        {
            case TaxLevel.None: return 12;
            case TaxLevel.Low: return 0;
            case TaxLevel.High: return -18;
            default: return -6;
        }
    }

    private void HandleNewMonth(int newMonth)
    {
        ProcessMonthlyTaxes();
    }

    private void ProcessMonthlyTaxes()
    {
        ResolveReferences();

        int net = CalculateProjectedMonthlyNetGold(out int gross, out int upkeep);
        lastMonthlyGrossTax = gross;
        lastMonthlyUpkeep = upkeep;
        lastMonthlyNetGold = net;
        hasUnpaidUpkeep = false;

        if (stockpileInventory != null)
        {
            if (net > 0)
            {
                stockpileInventory.Add(ResourceType.Gold, net);
            }
            else if (net < 0)
            {
                int deficit = -net;
                int paid = stockpileInventory.Remove(ResourceType.Gold, deficit);
                if (paid < deficit)
                {
                    hasUnpaidUpkeep = true;
                }
            }
        }

        RecalculateApproval();

        if (gross > 0 || upkeep > 0)
        {
            string sign = net >= 0 ? "+" : "";
            string msg = upkeep > 0
                ? $"Monthly Treasury: {sign}{net}G ({gross}G tax - {upkeep}G upkeep) | Approval {approval}%"
                : $"Monthly Taxes Collected: +{gross}G | Approval {approval}%";
            InventoryHUD.ShowStatusMessage(msg, 3.4f);
        }

        OnApprovalOrTaxChanged?.Invoke();
    }

    private int ComputeFoodVarietyBonus(out string label)
    {
        label = "Variety";
        VillageFoodManager foodMgr = VillageFoodManager.Instance;
        int sources = foodMgr != null ? foodMgr.GetActiveFoodSourceCount() : 0;

        if (sources >= 4)
        {
            label = "Feast Variety";
            return 15;
        }

        if (sources == 3)
        {
            label = "Rich Variety";
            return 11;
        }

        if (sources == 2)
        {
            label = "Variety";
            return 6;
        }

        return 0;
    }

    private int ComputeSafetyBonus()
    {
        int safety = 0;
        DefensiveStructure[] defenses = FindObjectsByType<DefensiveStructure>(FindObjectsSortMode.None);
        for (int i = 0; i < defenses.Length; i++)
        {
            DefensiveStructure d = defenses[i];
            if (d == null || !d.isActiveAndEnabled || d.currentHealth <= 0) continue;
            safety += d.defenseType == DefenseType.Tower ? 5 : 2;
        }

        return Mathf.Min(15, safety);
    }

    private int ComputeHousingBonus(out string label)
    {
        label = "Housing";

        int homelessCount = 0;
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive) continue;
            if (v.GetHomeDisplayName() == "Homeless")
            {
                homelessCount++;
            }
        }

        if (homelessCount > 0)
        {
            label = $"Homeless ({homelessCount})";
            return -Mathf.Min(16, homelessCount * 4);
        }

        HouseBuilding[] houses = FindObjectsByType<HouseBuilding>(FindObjectsSortMode.None);
        if (houses.Length == 0)
        {
            label = "No Homes";
            return -6;
        }

        int bonus = 4; // All villagers sheltered
        int upgradedBonus = 0;
        int orchardBonus = 0;
        for (int i = 0; i < houses.Length; i++)
        {
            HouseBuilding h = houses[i];
            if (h == null || !h.isActiveAndEnabled) continue;
            if (h.OccupiedSlots > 0 && h.entityLevel != null && h.entityLevel.level >= 2)
            {
                upgradedBonus += 3;
            }
            if (h.HasBackyardOrchard)
            {
                orchardBonus += 2;
            }
        }

        bonus += Mathf.Min(9, upgradedBonus) + Mathf.Min(6, orchardBonus);
        label = upgradedBonus > 0 ? "Upgraded Homes" : "Sheltered";
        return bonus;
    }

    private void AppendFactor(string name, int delta)
    {
        if (_sb.Length > 0) _sb.Append(" | ");
        string sign = delta > 0 ? "+" : "";
        _sb.Append(name).Append(' ').Append(sign).Append(delta);
    }

    private void BindEvents()
    {
        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindFirstObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.OnNewMonth -= HandleNewMonth;
            tm.OnNewMonth += HandleNewMonth;
        }

        if (VillageFoodManager.Instance != null)
        {
            VillageFoodManager.Instance.OnFoodStateChanged -= RecalculateApproval;
            VillageFoodManager.Instance.OnFoodStateChanged += RecalculateApproval;
        }
    }

    private void UnbindEvents()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnNewMonth -= HandleNewMonth;
        }

        if (VillageFoodManager.Instance != null)
        {
            VillageFoodManager.Instance.OnFoodStateChanged -= RecalculateApproval;
        }
    }

    private void ResolveReferences()
    {
        if (stockpileInventory == null)
        {
            GameObject wp = GameObject.Find("Woodpile");
            if (wp != null) stockpileInventory = wp.GetComponent<Inventory>();
        }
    }
}
