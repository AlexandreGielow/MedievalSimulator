using UnityEngine;

/// <summary>
/// Seeds the initial village stockpile with starter resources once on a fresh session.
/// Does not overwrite values restored by SaveGameManager.LoadGame().
/// </summary>
public class StarterResources : MonoBehaviour
{
    public static StarterResources Instance { get; private set; }
    public static bool SuppressAutoSeed { get; set; }

    [Header("References")]
    public Inventory stockpileInventory;

    [Header("Starting Stockpile Amounts")]
    [Min(0)] public int startingWood = 20;
    [Min(0)] public int startingStone = 20;
    [Min(0)] public int startingIron = 20;
    [Min(0)] public int startingFood = 20;
    [Min(0)] public int startingGold = 10;

    private static bool _hasPendingNewGameOverride;
    private static int _pendingWood;
    private static int _pendingStone;
    private static int _pendingIron;
    private static int _pendingFood;
    private static int _pendingGold;

    private bool _hasSeeded;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// Records the resource amounts chosen in the New Game setup dialog so that
    /// either an existing stockpile or the player's newly placed Town Center receives them.
    /// </summary>
    public static void SetNewGameAmounts(int wood, int stone, int iron, int food, int gold)
    {
        _hasPendingNewGameOverride = true;
        _pendingWood = Mathf.Max(0, wood);
        _pendingStone = Mathf.Max(0, stone);
        _pendingIron = Mathf.Max(0, iron);
        _pendingFood = Mathf.Max(0, food);
        _pendingGold = Mathf.Max(0, gold);

        StarterResources sr = Instance != null ? Instance : FindAnyObjectByType<StarterResources>();
        if (sr != null)
        {
            sr.startingWood = _pendingWood;
            sr.startingStone = _pendingStone;
            sr.startingIron = _pendingIron;
            sr.startingFood = _pendingFood;
            sr.startingGold = _pendingGold;
            sr._hasSeeded = false;
        }

        // If a main stockpile already exists (e.g., Town Center already in scene), apply immediately.
        Inventory existing = VillageStockpile.ResolveMainInventory();
        if (existing != null)
        {
#if UNITY_EDITOR
            FillAllResourcesForEditor(existing);
#else
            ApplyExactAmounts(existing, _pendingWood, _pendingStone, _pendingIron, _pendingFood, _pendingGold);
#endif
            _hasPendingNewGameOverride = false;
            if (sr != null) sr._hasSeeded = true;
        }
    }

    private void Start()
    {
        if (_hasSeeded || SuppressAutoSeed)
        {
            return;
        }

        Inventory target = stockpileInventory != null
            ? stockpileInventory
            : VillageStockpile.ResolveMainInventory();

        if (target != null)
        {
            SeedInventory(target);
        }
    }

    /// <summary>
    /// Called when the player places their Town Center on a fresh game so the initial
    /// resources (including any New Game setup preset) are stocked directly inside the Town Center.
    /// </summary>
    public static void TrySeedIfNeeded(Inventory targetInventory)
    {
        if (SuppressAutoSeed || targetInventory == null)
        {
            return;
        }

#if UNITY_EDITOR
        FillAllResourcesForEditor(targetInventory);
        _hasPendingNewGameOverride = false;
        StarterResources editorSr = Instance != null ? Instance : FindAnyObjectByType<StarterResources>();
        if (editorSr != null)
        {
            editorSr.stockpileInventory = targetInventory;
            editorSr._hasSeeded = true;
        }
        return;
#endif

        if (_hasPendingNewGameOverride)
        {
            int totalNeeded = _pendingWood + _pendingStone + _pendingIron + _pendingFood + _pendingGold;
            if (targetInventory.maxCapacity < totalNeeded)
            {
                targetInventory.maxCapacity = Mathf.Max(600, totalNeeded + 100);
            }
            ApplyExactAmounts(targetInventory, _pendingWood, _pendingStone, _pendingIron, _pendingFood, _pendingGold);
            _hasPendingNewGameOverride = false;

            StarterResources srInst = Instance != null ? Instance : FindAnyObjectByType<StarterResources>();
            if (srInst != null)
            {
                srInst.stockpileInventory = targetInventory;
                srInst._hasSeeded = true;
            }
            return;
        }

        StarterResources sr = Instance != null ? Instance : FindAnyObjectByType<StarterResources>();
        if (sr != null)
        {
            sr.SeedInventory(targetInventory);
            return;
        }

        // Fallback defaults if no StarterResources component is present in the scene.
        if (targetInventory.TotalItems <= 0)
        {
            if (targetInventory.maxCapacity < 200) targetInventory.maxCapacity = 600;
            targetInventory.Add(ResourceType.Wood, 20);
            targetInventory.Add(ResourceType.Stone, 20);
            targetInventory.Add(ResourceType.Iron, 20);
            targetInventory.Add(ResourceType.Food, 20);
            targetInventory.Add(ResourceType.Gold, 10);
        }
    }

    private void SeedInventory(Inventory targetInventory)
    {
        if (_hasSeeded || targetInventory == null)
        {
            return;
        }

        _hasSeeded = true;
        stockpileInventory = targetInventory;

        // Only seed on a clean/empty new session.
        if (targetInventory.TotalItems > 0)
        {
            return;
        }

#if UNITY_EDITOR
        FillAllResourcesForEditor(targetInventory);
        return;
#endif

        int totalNeeded = startingWood + startingStone + startingIron + startingFood + startingGold;
        if (targetInventory.maxCapacity < totalNeeded)
        {
            targetInventory.maxCapacity = Mathf.Max(600, totalNeeded + 100);
        }

        if (startingWood > 0) targetInventory.Add(ResourceType.Wood, startingWood);
        if (startingStone > 0) targetInventory.Add(ResourceType.Stone, startingStone);
        if (startingIron > 0) targetInventory.Add(ResourceType.Iron, startingIron);
        if (startingFood > 0) targetInventory.Add(ResourceType.Food, startingFood);
        if (startingGold > 0) targetInventory.Add(ResourceType.Gold, startingGold);
    }

    private static void ApplyExactAmounts(Inventory inv, int wood, int stone, int iron, int food, int gold)
    {
        SetAmount(inv, ResourceType.Wood, wood);
        SetAmount(inv, ResourceType.Stone, stone);
        SetAmount(inv, ResourceType.Iron, iron);
        SetAmount(inv, ResourceType.Food, food);
        SetAmount(inv, ResourceType.Gold, gold);
    }

    private static void SetAmount(Inventory inv, ResourceType type, int target)
    {
        int cur = inv.GetAmount(type);
        if (target > cur) inv.Add(type, target - cur);
        else if (cur > target) inv.Remove(type, cur - target);
    }

#if UNITY_EDITOR
    private static void FillAllResourcesForEditor(Inventory inv)
    {
        if (inv == null) return;
        const int editorAmount = 999;
        var allTypes = (ResourceType[])System.Enum.GetValues(typeof(ResourceType));
        int requiredCapacity = Mathf.Max(50000, allTypes.Length * editorAmount + 5000);
        if (inv.maxCapacity < requiredCapacity)
        {
            inv.maxCapacity = requiredCapacity;
        }

        for (int i = 0; i < allTypes.Length; i++)
        {
            SetAmount(inv, allTypes[i], editorAmount);
        }
    }
#endif
}
