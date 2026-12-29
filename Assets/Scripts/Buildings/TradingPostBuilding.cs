using System;
using System.Collections.Generic;
using UnityEngine;

public enum TradeRuleMode
{
    Off = 0,
    ExportAbove = 1,
    ImportBelow = 2
}

[Serializable]
public class AutoTradeRule
{
    public ResourceType resource;
    public TradeRuleMode mode = TradeRuleMode.Off;
    public int reserveLimit = 30;
    public bool routeUnlocked = true;
    public int unlockGoldFee = 0;
    public int exportGoldPerBatch = 4;
    public int importGoldPerBatch = 6;
    public int batchSize = 5;
}

/// <summary>
/// Attached to the buildable Trading Post building.
/// Runs a TimeManager-driven Traveling Merchant cycle: a merchant caravan arrives
/// periodically with finite Gold coin and import stock (Iron, Food), allowing the
/// player to sell surplus Wood, Stone, or crafted Weapons for Gold, or spend Gold
/// to import Iron/Food. Scales merchant capacity and arrival frequency with EntityLevel.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class TradingPostBuilding : MonoBehaviour
{
    public static readonly List<TradingPostBuilding> ActiveTradingPosts = new List<TradingPostBuilding>(8);

    [Header("References")]
    public EntityLevel entityLevel;
    [Tooltip("Optional child visual (merchant cart, banner, lantern) shown only while the merchant is present.")]
    public GameObject merchantVisual;

    [Header("Merchant Schedule (In-Game Days)")]
    [Min(0.25f)] public float baseDaysBetweenVisits = 2.0f;
    [Min(0.15f)] public float initialArrivalDelayDays = 0.35f;
    [Min(0.20f)] public float visitDurationDays = 0.85f;

    [Header("Merchant Stock (Base Lv.1)")]
    [Min(5)] public int baseMerchantGold = 36;
    [Min(2)] public int baseMerchantIronStock = 10;
    [Min(4)] public int baseMerchantFoodStock = 24;

    [Header("Runtime State")]
    [SerializeField] private bool isMerchantPresent;
    [SerializeField] private float stateTimerDays;
    [SerializeField] private int merchantGoldReserve;
    [SerializeField] private int merchantIronStock;
    [SerializeField] private int merchantFoodStock;
    [SerializeField] private string lastAutoTradeSummary = "No automated trades yet.";

    [Header("Automated Trade Rules (Manor Lords Reserve Limits)")]
    public List<AutoTradeRule> autoTradeRules = new List<AutoTradeRule>();

    public string LastAutoTradeSummary => lastAutoTradeSummary;

    private void EnsureDefaultAutoTradeRules()
    {
        if (autoTradeRules != null && autoTradeRules.Count > 0) return;
        autoTradeRules = new List<AutoTradeRule>
        {
            new AutoTradeRule { resource = ResourceType.Planks,    mode = TradeRuleMode.Off, reserveLimit = 40, routeUnlocked = false, unlockGoldFee = 15, exportGoldPerBatch = 5, importGoldPerBatch = 8, batchSize = 5 },
            new AutoTradeRule { resource = ResourceType.CutStone,  mode = TradeRuleMode.Off, reserveLimit = 30, routeUnlocked = false, unlockGoldFee = 15, exportGoldPerBatch = 6, importGoldPerBatch = 9, batchSize = 5 },
            new AutoTradeRule { resource = ResourceType.IronIngot, mode = TradeRuleMode.Off, reserveLimit = 20, routeUnlocked = false, unlockGoldFee = 20, exportGoldPerBatch = 8, importGoldPerBatch = 12, batchSize = 4 },
            new AutoTradeRule { resource = ResourceType.Iron,      mode = TradeRuleMode.Off, reserveLimit = 25, routeUnlocked = true,  unlockGoldFee = 0,  exportGoldPerBatch = 4, importGoldPerBatch = 6, batchSize = 5 },
            new AutoTradeRule { resource = ResourceType.Food,      mode = TradeRuleMode.Off, reserveLimit = 30, routeUnlocked = true,  unlockGoldFee = 0,  exportGoldPerBatch = 3, importGoldPerBatch = 5, batchSize = 8 },
            new AutoTradeRule { resource = ResourceType.Shield,    mode = TradeRuleMode.Off, reserveLimit = 6,  routeUnlocked = false, unlockGoldFee = 20, exportGoldPerBatch = 7, importGoldPerBatch = 11, batchSize = 2 }
        };
    }

    public bool TryUnlockTradeRoute(AutoTradeRule rule)
    {
        if (rule == null || rule.routeUnlocked) return true;
        if (rule.unlockGoldFee > 0 && !VillageStockpile.Has(ResourceType.Gold, rule.unlockGoldFee, _stockpileInventory))
        {
            InventoryHUD.ShowStatusMessage($"Need {rule.unlockGoldFee} Gold to unlock {rule.resource} Trade Route!", 2.5f);
            return false;
        }
        if (rule.unlockGoldFee > 0) VillageStockpile.Remove(ResourceType.Gold, rule.unlockGoldFee, _stockpileInventory);
        rule.routeUnlocked = true;
        VillageAudioManager.PlaySfx(VillageSfx.CoinClink, transform.position, 0.85f);
        InventoryHUD.ShowStatusMessage($"{rule.resource} Trade Route unlocked!", 2.4f);
        OnTradeStateChanged?.Invoke();
        return true;
    }

    public void CycleAutoTradeMode(AutoTradeRule rule)
    {
        if (rule == null || !rule.routeUnlocked) return;
        rule.mode = (TradeRuleMode)(((int)rule.mode + 1) % 3);
        OnTradeStateChanged?.Invoke();
    }

    public void AdjustAutoTradeLimit(AutoTradeRule rule, int delta)
    {
        if (rule == null) return;
        rule.reserveLimit = Mathf.Clamp(rule.reserveLimit + delta, 0, 500);
        OnTradeStateChanged?.Invoke();
    }

    private void ExecuteAutomatedTradeRules()
    {
        EnsureDefaultAutoTradeRules();
        ResolveStockpile();
        if (_stockpileInventory == null) return;

        int goldEarned = 0;
        int goldSpent = 0;
        int tradesExecuted = 0;

        for (int i = 0; i < autoTradeRules.Count; i++)
        {
            AutoTradeRule r = autoTradeRules[i];
            if (r == null || !r.routeUnlocked || r.mode == TradeRuleMode.Off) continue;

            int stock = VillageStockpile.GetTotal(r.resource, _stockpileInventory);
            if (r.mode == TradeRuleMode.ExportAbove && stock > r.reserveLimit + r.batchSize - 1 && merchantGoldReserve >= r.exportGoldPerBatch)
            {
                int surplus = stock - r.reserveLimit;
                int maxBatchesByStock = surplus / Mathf.Max(1, r.batchSize);
                int maxBatchesByCoin = merchantGoldReserve / Mathf.Max(1, r.exportGoldPerBatch);
                int batches = Mathf.Min(maxBatchesByStock, maxBatchesByCoin);
                if (batches > 0)
                {
                    int qty = batches * r.batchSize;
                    int earn = batches * r.exportGoldPerBatch;
                    VillageStockpile.Remove(r.resource, qty, _stockpileInventory);
                    _stockpileInventory.Add(ResourceType.Gold, earn);
                    merchantGoldReserve -= earn;
                    goldEarned += earn;
                    tradesExecuted++;
                }
            }
            else if (r.mode == TradeRuleMode.ImportBelow && stock < r.reserveLimit)
            {
                int deficit = r.reserveLimit - stock;
                int neededBatches = Mathf.CeilToInt(deficit / (float)Mathf.Max(1, r.batchSize));
                int availGold = VillageStockpile.GetTotal(ResourceType.Gold, _stockpileInventory);
                int maxBatchesByGold = availGold / Mathf.Max(1, r.importGoldPerBatch);
                int batches = Mathf.Min(neededBatches, maxBatchesByGold);
                if (batches > 0)
                {
                    int qty = batches * r.batchSize;
                    int cost = batches * r.importGoldPerBatch;
                    VillageStockpile.Remove(ResourceType.Gold, cost, _stockpileInventory);
                    _stockpileInventory.Add(r.resource, qty);
                    merchantGoldReserve += cost;
                    goldSpent += cost;
                    tradesExecuted++;
                }
            }
        }

        if (tradesExecuted > 0)
        {
            lastAutoTradeSummary = $"Auto-Trade: +{goldEarned}G earned, -{goldSpent}G spent ({tradesExecuted} routes)";
            VillageAudioManager.PlaySfx(VillageSfx.CoinClink, transform.position, 0.85f);
            VillageToastHUD.Push("Automated Caravan Trade", lastAutoTradeSummary, ToastCategory.Success, transform.position, duration: 8f);
        }
    }

    private Inventory _stockpileInventory;
    private bool _hasInitializedSchedule;
    private float _lastSampledGameDays = -1f;

    public bool IsMerchantPresent => isMerchantPresent;
    public float StateTimerDays => stateTimerDays;
    public int MerchantGoldReserve => merchantGoldReserve;
    public int MerchantIronStock => merchantIronStock;
    public int MerchantFoodStock => merchantFoodStock;

    public float CurrentTravelDurationDays
    {
        get
        {
            int lvl = entityLevel != null ? entityLevel.level : 1;
            if (lvl >= 3) return Mathf.Max(0.5f, baseDaysBetweenVisits * 0.68f);
            if (lvl == 2) return Mathf.Max(0.5f, baseDaysBetweenVisits * 0.82f);
            return Mathf.Max(0.5f, baseDaysBetweenVisits);
        }
    }

    public float DaysUntilArrival => isMerchantPresent ? 0f : Mathf.Max(0f, stateTimerDays);
    public float DaysRemainingInVisit => isMerchantPresent ? Mathf.Max(0f, stateTimerDays) : 0f;

    public float NormalizedTravelProgress
    {
        get
        {
            if (isMerchantPresent) return 1f;
            float dur = Mathf.Max(0.1f, CurrentTravelDurationDays);
            return Mathf.Clamp01(1f - (stateTimerDays / dur));
        }
    }

    public float NormalizedVisitRemaining
    {
        get
        {
            if (!isMerchantPresent) return 0f;
            return Mathf.Clamp01(stateTimerDays / Mathf.Max(0.1f, visitDurationDays));
        }
    }

    public event Action OnTradeStateChanged;

    public static bool IsAnyMerchantPresent()
    {
        for (int i = ActiveTradingPosts.Count - 1; i >= 0; i--)
        {
            TradingPostBuilding tp = ActiveTradingPosts[i];
            if (tp == null)
            {
                ActiveTradingPosts.RemoveAt(i);
                continue;
            }

            if (tp.isActiveAndEnabled && tp.IsMerchantPresent)
            {
                return true;
            }
        }

        return false;
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (!ActiveTradingPosts.Contains(this))
        {
            ActiveTradingPosts.Add(this);
        }

        if (!_hasInitializedSchedule)
        {
            _hasInitializedSchedule = true;
            isMerchantPresent = false;
            stateTimerDays = Mathf.Max(0.1f, initialArrivalDelayDays);
            merchantGoldReserve = 0;
            merchantIronStock = 0;
            merchantFoodStock = 0;
        }

        _lastSampledGameDays = SampleTotalGameDays();
        SyncMerchantVisual();
    }

    private void OnDisable()
    {
        ActiveTradingPosts.Remove(this);
    }

    private void Update()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            _lastSampledGameDays = SampleTotalGameDays();
            return;
        }

        float deltaDays;
        if (tm != null)
        {
            float nowDays = SampleTotalGameDays();
            if (_lastSampledGameDays < 0f)
            {
                _lastSampledGameDays = nowDays;
                return;
            }

            deltaDays = nowDays - _lastSampledGameDays;
            _lastSampledGameDays = nowDays;
            if (deltaDays < 0f || deltaDays > 2f)
            {
                // Ignore date jumps from Save/Load.
                return;
            }
        }
        else
        {
            deltaDays = Time.deltaTime / 240f;
        }

        if (deltaDays <= 0f)
        {
            return;
        }

        stateTimerDays -= deltaDays;
        if (stateTimerDays <= 0f)
        {
            if (isMerchantPresent)
            {
                DepartMerchant();
            }
            else
            {
                ArriveMerchant();
            }
        }
    }

    [ContextMenu("Summon Merchant Now")]
    public void SummonMerchantNow()
    {
        ArriveMerchant();
    }

    public void RestoreTradeState(
        bool savedPresent,
        float savedTimerDays,
        int savedGold,
        int savedIron,
        int savedFood)
    {
        _hasInitializedSchedule = true;
        isMerchantPresent = savedPresent;
        stateTimerDays = Mathf.Max(0.01f, savedTimerDays);
        merchantGoldReserve = Mathf.Max(0, savedGold);
        merchantIronStock = Mathf.Max(0, savedIron);
        merchantFoodStock = Mathf.Max(0, savedFood);
        _lastSampledGameDays = SampleTotalGameDays();
        SyncMerchantVisual();
        OnTradeStateChanged?.Invoke();
    }

    public void GetExportOffer(ResourceType type, out int batchSize, out int goldEarned)
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        int weaponBonus = lvl >= 3 ? 1 : 0;

        switch (type)
        {
            case ResourceType.Wood:
                batchSize = 5;
                goldEarned = lvl >= 2 ? 3 : 2;
                break;
            case ResourceType.Stone:
                batchSize = 5;
                goldEarned = 3;
                break;
            case ResourceType.Sword:
                batchSize = 1;
                goldEarned = 4 + weaponBonus;
                break;
            case ResourceType.Bow:
                batchSize = 1;
                goldEarned = 3 + weaponBonus;
                break;
            case ResourceType.Spear:
                batchSize = 1;
                goldEarned = 3 + weaponBonus;
                break;
            case ResourceType.Crossbow:
                batchSize = 1;
                goldEarned = 6 + weaponBonus;
                break;
            default:
                batchSize = 0;
                goldEarned = 0;
                break;
        }
    }

    public void GetImportOffer(ResourceType type, out int batchSize, out int goldCost, out int availableStock)
    {
        switch (type)
        {
            case ResourceType.Iron:
                batchSize = 4;
                goldCost = 3;
                availableStock = merchantIronStock;
                break;
            case ResourceType.Food:
                batchSize = 6;
                goldCost = 2;
                availableStock = merchantFoodStock;
                break;
            default:
                batchSize = 0;
                goldCost = 0;
                availableStock = 0;
                break;
        }
    }

    public bool CanSell(ResourceType type, out int batchSize, out int goldEarned)
    {
        GetExportOffer(type, out batchSize, out goldEarned);
        if (!isMerchantPresent || batchSize <= 0 || goldEarned <= 0)
        {
            return false;
        }

        if (merchantGoldReserve < goldEarned)
        {
            return false;
        }

        if (IsWeaponResource(type))
        {
            return BlacksmithProduction.GetTotalVillageWeaponCount(type) >= batchSize;
        }

        ResolveStockpile();
        return _stockpileInventory != null && _stockpileInventory.HasAmount(type, batchSize);
    }

    public bool TrySell(ResourceType type)
    {
        if (!CanSell(type, out int batchSize, out int goldEarned))
        {
            return false;
        }

        ResolveStockpile();
        if (_stockpileInventory == null)
        {
            return false;
        }

        if (IsWeaponResource(type))
        {
            for (int i = 0; i < batchSize; i++)
            {
                if (!BlacksmithProduction.TryConsumeVillageWeapon(type))
                {
                    return false;
                }
            }
        }
        else
        {
            if (_stockpileInventory.Remove(type, batchSize) < batchSize)
            {
                return false;
            }
        }

        merchantGoldReserve = Mathf.Max(0, merchantGoldReserve - goldEarned);
        _stockpileInventory.Add(ResourceType.Gold, goldEarned);
        VillageAudioManager.PlaySfx(VillageSfx.CoinClink, transform.position, 0.85f);
        InventoryHUD.ShowStatusMessage($"Sold {batchSize} {type} for +{goldEarned} Gold!", 2.2f);
        OnTradeStateChanged?.Invoke();
        return true;
    }

    public bool CanImport(ResourceType type, out int batchSize, out int goldCost, out int availableStock)
    {
        GetImportOffer(type, out batchSize, out goldCost, out availableStock);
        if (!isMerchantPresent || batchSize <= 0 || goldCost <= 0)
        {
            return false;
        }

        if (availableStock < batchSize)
        {
            return false;
        }

        ResolveStockpile();
        return _stockpileInventory != null && _stockpileInventory.HasAmount(ResourceType.Gold, goldCost);
    }

    public bool TryImport(ResourceType type)
    {
        if (!CanImport(type, out int batchSize, out int goldCost, out _))
        {
            return false;
        }

        ResolveStockpile();
        if (_stockpileInventory == null || _stockpileInventory.Remove(ResourceType.Gold, goldCost) < goldCost)
        {
            return false;
        }

        if (type == ResourceType.Iron)
        {
            merchantIronStock = Mathf.Max(0, merchantIronStock - batchSize);
        }
        else if (type == ResourceType.Food)
        {
            merchantFoodStock = Mathf.Max(0, merchantFoodStock - batchSize);
        }

        _stockpileInventory.Add(type, batchSize);
        VillageAudioManager.PlaySfx(VillageSfx.CoinClink, transform.position, 0.85f);
        InventoryHUD.ShowStatusMessage($"Imported {batchSize} {type} for {goldCost} Gold!", 2.2f);
        OnTradeStateChanged?.Invoke();
        return true;
    }

    public string GetFormattedTimerText()
    {
        float days = Mathf.Max(0f, stateTimerDays);
        if (days < 1f)
        {
            float hours = Mathf.Max(0.1f, days * 24f);
            return $"{hours:0.0}h";
        }

        return $"{days:0.0}d";
    }

    private void ArriveMerchant()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        float scale = lvl >= 3 ? 1.85f : (lvl == 2 ? 1.40f : 1.0f);

        isMerchantPresent = true;
        stateTimerDays = Mathf.Max(0.25f, visitDurationDays);
        merchantGoldReserve = Mathf.RoundToInt(baseMerchantGold * scale);
        merchantIronStock = Mathf.RoundToInt(baseMerchantIronStock * scale);
        merchantFoodStock = Mathf.RoundToInt(baseMerchantFoodStock * scale);

        SyncMerchantVisual();
        ExecuteAutomatedTradeRules();
        InventoryHUD.ShowStatusMessage("A Traveling Merchant has arrived at the Trading Post!", 3.5f);
        VillageToastHUD.Push("Merchant Arrived", "Caravan open at the Trading Post.", ToastCategory.Warning, transform.position, duration: 9f, dedupeKey: $"merchant_{GetEntityId()}");
        OnTradeStateChanged?.Invoke();
    }

    private void DepartMerchant()
    {
        isMerchantPresent = false;
        stateTimerDays = CurrentTravelDurationDays;
        merchantGoldReserve = 0;
        merchantIronStock = 0;
        merchantFoodStock = 0;

        SyncMerchantVisual();
        InventoryHUD.ShowStatusMessage("The Traveling Merchant has departed.", 2.5f);
        OnTradeStateChanged?.Invoke();
    }

    private void SyncMerchantVisual()
    {
        if (merchantVisual == null)
        {
            Transform found = transform.Find("MerchantVisual");
            if (found != null)
            {
                merchantVisual = found.gameObject;
            }
        }

        if (merchantVisual != null)
        {
            merchantVisual.SetActive(isMerchantPresent);
        }
    }

    private static bool IsWeaponResource(ResourceType type)
    {
        return type == ResourceType.Sword ||
               type == ResourceType.Bow ||
               type == ResourceType.Spear ||
               type == ResourceType.Crossbow;
    }

    private static float SampleTotalGameDays()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm == null) return 0f;
        int dpm = Mathf.Max(1, tm.daysPerMonth);
        return ((tm.currentMonth - 1) * dpm) + (tm.currentDay - 1) + Mathf.Clamp01(tm.timeOfDay);
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        EnsureDefaultAutoTradeRules();
        if (merchantVisual == null)
        {
            Transform found = transform.Find("MerchantVisual");
            if (found != null) merchantVisual = found.gameObject;
        }
        ResolveStockpile();
    }

    private void ResolveStockpile()
    {
        if (_stockpileInventory != null) return;
        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null) _stockpileInventory = wp.GetComponent<Inventory>();
    }
}
