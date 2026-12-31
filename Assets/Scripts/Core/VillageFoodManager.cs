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
    [Min(1)] public int starvationDamagePerDay = 6;
    [Min(0)] public int winterFirewoodPerHousePerDay = 1;

    [Header("Runtime Status (Read Only)")]
    [SerializeField] private bool isStarving;
    [SerializeField] private int consecutiveStarvingDays;
    [SerializeField] private int lastDailyConsumption;
    [SerializeField] private bool isFreezing;
    [SerializeField] private int lastDailyFirewoodConsumption;

    public bool IsStarving => isStarving;
    public int ConsecutiveStarvingDays => consecutiveStarvingDays;
    public int LastDailyConsumption => lastDailyConsumption;
    public bool IsFreezing => isFreezing;
    public int LastDailyFirewoodConsumption => lastDailyFirewoodConsumption;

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
                    total += node.inventory.GetAmount(ResourceType.Food)
                           + node.inventory.GetAmount(ResourceType.Bread)
                           + node.inventory.GetAmount(ResourceType.Meat)
                           + node.inventory.GetAmount(ResourceType.Vegetables)
                           + node.inventory.GetAmount(ResourceType.Eggs);
                }
            }
        }

        Inventory wpInv = VillageStockpile.ResolveMainInventory();
        if (wpInv != null && counted.Add(wpInv))
        {
            total += wpInv.GetAmount(ResourceType.Food)
                   + wpInv.GetAmount(ResourceType.Bread)
                   + wpInv.GetAmount(ResourceType.Meat)
                   + wpInv.GetAmount(ResourceType.Vegetables)
                   + wpInv.GetAmount(ResourceType.Eggs);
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

    public bool HasActiveBackyardFoodSource(BackyardExtensionType extType)
    {
        HouseBuilding[] houses = FindObjectsByType<HouseBuilding>();
        for (int i = 0; i < houses.Length; i++)
        {
            if (houses[i] != null && houses[i].isActiveAndEnabled && houses[i].ExtensionType == extType)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasActiveOrchardFoodSource() => HasActiveBackyardFoodSource(BackyardExtensionType.AppleOrchard);

    public bool HasActiveFishFoodSource()
    {
        for (int i = FishermanHutBuilding.ActiveHuts.Count - 1; i >= 0; i--)
        {
            FishermanHutBuilding hut = FishermanHutBuilding.ActiveHuts[i];
            if (hut == null)
            {
                FishermanHutBuilding.ActiveHuts.RemoveAt(i);
                continue;
            }

            if (hut.isActiveAndEnabled && (hut.ActiveFishermanCount > 0 || (hut.bufferInventory != null && hut.bufferInventory.GetAmount(ResourceType.Food) > 0)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Counts distinct active food sources in the village:
    /// 1) Farm Fields (Wheat), 2) Wild Berry Bushes (Berries), 3) Backyard Apple Orchards (Apples),
    /// 4) Fisherman's Huts (Fish), 5) Chicken Coops (Eggs), 6) Vegetable Gardens (Vegetables).
    /// </summary>
    public int GetActiveFoodSourceCount()
    {
        int sources = 0;

        FarmFieldPlot[] farms = FindObjectsByType<FarmFieldPlot>();
        for (int i = 0; i < farms.Length; i++)
        {
            if (farms[i] != null && farms[i].isActiveAndEnabled)
            {
                sources++;
                break;
            }
        }

        BerryBushRegrowth[] bushes = FindObjectsByType<BerryBushRegrowth>();
        for (int i = 0; i < bushes.Length; i++)
        {
            if (bushes[i] != null && bushes[i].isActiveAndEnabled)
            {
                sources++;
                break;
            }
        }

        if (HasActiveBackyardFoodSource(BackyardExtensionType.AppleOrchard)) sources++;
        if (HasActiveBackyardFoodSource(BackyardExtensionType.ChickenCoop)) sources++;
        if (HasActiveBackyardFoodSource(BackyardExtensionType.VegetableGarden)) sources++;
        if (HasActiveFishFoodSource()) sources++;
        if (VillageStockpile.GetTotal(ResourceType.Bread) > 0) sources++;
        if (VillageStockpile.GetTotal(ResourceType.Meat) > 0 || LivestockPastureBuilding.ActivePastures.Count > 0) sources++;
        if (VillageStockpile.GetTotal(ResourceType.Vegetables) > 0) sources++;
        if (VillageStockpile.GetTotal(ResourceType.Eggs) > 0) sources++;

        return sources;
    }

    public int GetDailyFirewoodDemand()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm == null || !tm.IsWinter || winterFirewoodPerHousePerDay <= 0)
        {
            return 0;
        }

        int occupiedHouses = 0;
        HouseBuilding[] houses = FindObjectsByType<HouseBuilding>();
        for (int i = 0; i < houses.Length; i++)
        {
            HouseBuilding h = houses[i];
            if (h != null && h.isActiveAndEnabled && h.OccupiedSlots > 0)
            {
                occupiedHouses++;
            }
        }

        int baseDemand = occupiedHouses * winterFirewoodPerHousePerDay;
        if (baseDemand > 0 && VillageStockpile.GetTotal(ResourceType.Clothing) >= occupiedHouses)
        {
            return Mathf.Max(1, Mathf.CeilToInt(baseDemand * 0.5f));
        }
        return baseDemand;
    }

    public int GetTotalVillageWood()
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
                    total += node.inventory.GetAmount(ResourceType.Wood);
                }
            }
        }

        Inventory wpInv = VillageStockpile.ResolveMainInventory();
        if (wpInv != null && counted.Add(wpInv))
        {
            total += wpInv.GetAmount(ResourceType.Wood);
        }

        return total;
    }

    private void HandleDayChanged(int month, int day)
    {
        ProcessDailyFoodUpkeep();
        ProcessDailyFirewoodUpkeep();
    }

    public void ProcessDailyFirewoodUpkeep()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm == null || !tm.IsWinter || winterFirewoodPerHousePerDay <= 0)
        {
            if (isFreezing)
            {
                isFreezing = false;
                lastDailyFirewoodConsumption = 0;
                OnFoodStateChanged?.Invoke();
            }
            return;
        }

        int neededWood = GetDailyFirewoodDemand();
        if (neededWood <= 0)
        {
            isFreezing = false;
            lastDailyFirewoodConsumption = 0;
            return;
        }

        int burned = ConsumeWoodFromVillageStorage(neededWood);
        lastDailyFirewoodConsumption = burned;

        if (burned < neededWood)
        {
            isFreezing = true;
            InventoryHUD.ShowStatusMessage("Cold Snap! Out of Firewood â€” chop Wood to heat houses!", 4.0f);
            VillageToastHUD.Push("Villagers Freezing!", "Out of Firewood â€” chop Wood to heat houses.", ToastCategory.Alert, Vector3.zero, duration: 9f, dedupeKey: "village_freezing", dedupeCooldownSeconds: 25f);
        }
        else
        {
            isFreezing = false;
            int remainingWood = GetTotalVillageWood();
            if (remainingWood < neededWood * 2)
            {
                InventoryHUD.ShowStatusMessage($"Low Firewood warning: {remainingWood} Wood left (-{neededWood}/day in Winter)", 3.0f);
            }
        }

        OnFoodStateChanged?.Invoke();
    }

    private int ConsumeWoodFromVillageStorage(int amountNeeded)
    {
        if (amountNeeded <= 0) return 0;

        int remaining = amountNeeded;
        List<Inventory> woodBuffers = new List<Inventory>();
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
                else if (node.Accepts(ResourceType.Wood) && !woodBuffers.Contains(node.inventory))
                {
                    woodBuffers.Add(node.inventory);
                }
            }
        }

        // Draw from Woodcutter buffers first, then fall back to main Woodpile.
        for (int i = 0; i < woodBuffers.Count && remaining > 0; i++)
        {
            int taken = woodBuffers[i].Remove(ResourceType.Wood, remaining);
            remaining -= taken;
        }

        if (remaining > 0)
        {
            if (woodpileInv == null)
            {
                woodpileInv = VillageStockpile.ResolveMainInventory();
            }

            if (woodpileInv != null)
            {
                int taken = woodpileInv.Remove(ResourceType.Wood, remaining);
                remaining -= taken;
            }
        }

        return amountNeeded - remaining;
    }

    public void ProcessDailyFoodUpkeep()
    {
        // Hunger disabled for current pass
        if (isStarving)
        {
            isStarving = false;
            consecutiveStarvingDays = 0;
            OnFoodStateChanged?.Invoke();
        }
        return;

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

            InventoryHUD.ShowStatusMessage("Famine! Out of Food â€” gather berries or build Farm Fields!", 4.2f);
            RTSVillager firstHungry = alive.Count > 0 ? alive[0] : null;
            Vector3 focusPos = firstHungry != null ? firstHungry.transform.position : Vector3.zero;
            VillageToastHUD.Push("Villagers Starving!", "Out of Food â€” gather food or build farms.", ToastCategory.Alert, focusPos, firstHungry, duration: 9f, dedupeKey: "village_starving", dedupeCooldownSeconds: 25f);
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

        // 1. Draw Bread, Meat, Vegetables, Eggs, and Food from dedicated Granaries / Pastures / Farms first.
        ResourceType[] edibleTypes = { ResourceType.Bread, ResourceType.Meat, ResourceType.Vegetables, ResourceType.Eggs, ResourceType.Food };
        for (int i = 0; i < granaries.Count && remaining > 0; i++)
        {
            for (int e = 0; e < edibleTypes.Length && remaining > 0; e++)
            {
                remaining -= granaries[i].Remove(edibleTypes[e], remaining);
            }
        }

        // 2. Fall back to main Woodpile stockpile (and any ProducerBuffers via VillageStockpile) if needed.
        for (int e = 0; e < edibleTypes.Length && remaining > 0; e++)
        {
            remaining -= VillageStockpile.Remove(edibleTypes[e], remaining, woodpileInv);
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
