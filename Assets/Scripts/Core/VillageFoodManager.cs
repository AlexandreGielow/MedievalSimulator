using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Drives the village Food & Hunger upkeep loop tied to TimeManager.OnDayChanged.
/// Consumes 1 Food per alive villager per day (drawing from Granaries first, then Woodpile).
/// When food runs out, triggers starvation (mild daily HP loss, pauses regen, halts immigration).
/// </summary>
public class VillageFoodManager : MonoBehaviour
{
    public static VillageFoodManager Instance { get; private set; }

    [Header("Upkeep Settings")]
    [Min(0)] public int foodPerVillagerPerDay = 1;
    [Min(1)] public int starvationDamagePerDay = 10;

    [Header("Runtime Status (Read Only)")]
    [SerializeField] private bool isStarving;
    [SerializeField] private int consecutiveStarvingDays;
    [SerializeField] private int lastDailyConsumption;

    public bool IsStarving => isStarving;
    public int ConsecutiveStarvingDays => consecutiveStarvingDays;
    public int LastDailyConsumption => lastDailyConsumption;

    public event Action OnFoodStateChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnEnable()
    {
        BindTimeManager();
    }

    private void Start()
    {
        BindTimeManager();
    }

    private void OnDisable()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// Returns total Food stored across all Granaries and the main Woodpile stockpile.
    /// </summary>
    public int GetTotalVillageFood()
    {
        int total = 0;
        HashSet<Inventory> counted = new HashSet<Inventory>();

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                StorageNode node = nodes[i];
                if (node == null || !node.isActiveAndEnabled || node.inventory == null) continue;
                if (counted.Add(node.inventory))
                {
                    total += node.inventory.GetAmount(ResourceType.Food);
                }
            }
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            Inventory wpInv = wp.GetComponent<Inventory>();
            if (wpInv != null && counted.Add(wpInv))
            {
                total += wpInv.GetAmount(ResourceType.Food);
            }
        }

        return total;
    }

    public int GetDailyFoodDemand()
    {
        int aliveCount = 0;
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
        for (int i = 0; i < villagers.Length; i++)
        {
            if (villagers[i] != null && villagers[i].IsAlive)
            {
                aliveCount++;
            }
        }

        return aliveCount * foodPerVillagerPerDay;
    }

    private void HandleDayChanged(int month, int day)
    {
        ProcessDailyFoodUpkeep();
    }

    public void ProcessDailyFoodUpkeep()
    {
        RTSVillager[] all = FindObjectsByType<RTSVillager>();
        List<RTSVillager> alive = new List<RTSVillager>(all.Length);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].IsAlive)
            {
                alive.Add(all[i]);
            }
        }

        if (alive.Count == 0)
        {
            return;
        }

        int needed = alive.Count * foodPerVillagerPerDay;
        int consumed = ConsumeFoodFromVillageStorage(needed);
        lastDailyConsumption = consumed;

        int unfedUnits = Mathf.Max(0, needed - consumed);
        if (unfedUnits > 0)
        {
            isStarving = true;
            consecutiveStarvingDays++;

            // Apply mild starvation HP loss to unfed villagers & pause passive healing.
            int unfedVillagers = Mathf.CeilToInt((float)unfedUnits / Mathf.Max(1, foodPerVillagerPerDay));
            for (int i = 0; i < alive.Count; i++)
            {
                Health h = alive[i].health;
                if (h == null) continue;
                h.enablePassiveRegen = false;

                if (i < unfedVillagers && h.currentHealth > 1)
                {
                    // Starvation drains HP directly (ignores armor, leaves at least 1 HP on first starving day).
                    int prevDef = h.defense;
                    h.defense = 0;
                    int dmg = consecutiveStarvingDays <= 1
                        ? Mathf.Min(starvationDamagePerDay, h.currentHealth - 1)
                        : starvationDamagePerDay;
                    if (dmg > 0)
                    {
                        h.TakeDamage(dmg, null);
                    }
                    h.defense = prevDef;
                }
            }

            InventoryHUD.ShowStatusMessage("Famine! Out of Food — gather berries or build Farm Fields!", 4.2f);
        }
        else
        {
            isStarving = false;
            consecutiveStarvingDays = 0;

            for (int i = 0; i < alive.Count; i++)
            {
                if (alive[i].health != null)
                {
                    alive[i].health.enablePassiveRegen = true;
                }
            }

            int remainingFood = GetTotalVillageFood();
            if (remainingFood < needed * 2)
            {
                InventoryHUD.ShowStatusMessage($"Low Food warning: {remainingFood} Food left (-{needed}/day)", 3.0f);
            }
        }

        OnFoodStateChanged?.Invoke();
    }

    /// <summary>
    /// Draws Food from Granaries first, then falls back to Woodpile stockpile.
    /// Used by daily village upkeep and Food-costing technology research.
    /// </summary>
    public int ConsumeVillageFood(int amountNeeded)
    {
        int taken = ConsumeFoodFromVillageStorage(amountNeeded);
        if (taken > 0)
        {
            OnFoodStateChanged?.Invoke();
        }
        return taken;
    }

    private int ConsumeFoodFromVillageStorage(int amountNeeded)
    {
        if (amountNeeded <= 0) return 0;

        int remaining = amountNeeded;
        List<Inventory> granaries = new List<Inventory>();
        Inventory woodpileInv = null;

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                StorageNode node = nodes[i];
                if (node == null || !node.isActiveAndEnabled || node.inventory == null) continue;

                if (node.gameObject.name == "Woodpile")
                {
                    woodpileInv = node.inventory;
                }
                else if (node.Accepts(ResourceType.Food) && !granaries.Contains(node.inventory))
                {
                    granaries.Add(node.inventory);
                }
            }
        }

        // 1. Draw from dedicated Granaries first.
        for (int i = 0; i < granaries.Count && remaining > 0; i++)
        {
            int taken = granaries[i].Remove(ResourceType.Food, remaining);
            remaining -= taken;
        }

        // 2. Fall back to main Woodpile stockpile if needed.
        if (remaining > 0)
        {
            if (woodpileInv == null)
            {
                GameObject wp = GameObject.Find("Woodpile");
                if (wp != null) woodpileInv = wp.GetComponent<Inventory>();
            }

            if (woodpileInv != null)
            {
                int taken = woodpileInv.Remove(ResourceType.Food, remaining);
                remaining -= taken;
            }
        }

        return amountNeeded - remaining;
    }

    private void BindTimeManager()
    {
        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindAnyObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.OnDayChanged -= HandleDayChanged;
            tm.OnDayChanged += HandleDayChanged;
        }
    }
}
