using System;
using System.Collections.Generic;
using UnityEngine;

public enum WeaponRecipeType
{
    Sword = 0,
    Bow = 1,
    Spear = 2,
    Crossbow = 3,
    MailArmor = 5
}

/// <summary>
/// Forge production component attached to the Blacksmith building.
/// Allows players to select a weapon recipe (Sword, Bow, Spear), assigns villager Smiths
/// to consume Wood/Iron from town storage, advances a TimeManager-driven crafting timer,
/// outputs finished weapons into the Blacksmith's StorageNode buffer, and awards SkillType.Crafting XP.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class BlacksmithProduction : MonoBehaviour, IProductionWorkshop
{
    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    public const string CrossbowsTechId = "crossbows";

    [Header("Recipe & Timing")]
    public WeaponRecipeType activeRecipe = WeaponRecipeType.Sword;
    public float swordCraftSeconds = 10f;
    public float bowCraftSeconds = 9f;
    public float spearCraftSeconds = 10f;
    public float crossbowCraftSeconds = 12f;
    public float mailArmorCraftSeconds = 12f;
    public int xpPerWeaponCrafted = 15;

    [Header("Smith Slots")]
    public int maxSmiths = 2;
    public Transform[] smithSpots;
    public List<RTSVillager> activeSmiths = new List<RTSVillager>();

    [Header("Runtime State")]
    [SerializeField] private bool isCraftingActive;
    [SerializeField] private float craftingProgress;

    private readonly Dictionary<RTSVillager, int> _spotAssignments = new Dictionary<RTSVillager, int>();
    private readonly Dictionary<ResourceType, int> _localInputStock = new Dictionary<ResourceType, int>();
    private readonly Dictionary<RTSVillager, KeyValuePair<ResourceType, int>> _incomingInputReservations = new Dictionary<RTSVillager, KeyValuePair<ResourceType, int>>();
    private Inventory _stockpileInventory;
    private float _anvilSfxTimer;

    public bool IsCraftingActive => isCraftingActive;
    public float CraftingProgress => craftingProgress;
    public float CurrentRecipeDuration => GetRecipeDuration(activeRecipe);
    public float NormalizedProgress => CurrentRecipeDuration > 0.01f
        ? Mathf.Clamp01(craftingProgress / CurrentRecipeDuration)
        : 0f;

    public int ActiveSmithCount
    {
        get
        {
            PruneNullSmiths();
            return activeSmiths.Count;
        }
    }

    // IProductionWorkshop implementation
    public Transform WorkshopTransform => transform;
    public string WorkshopName => gameObject.name;
    public string RoleDescription => "Forges melee & ranged weapons (Swords, Bows, Spears, Crossbows).";
    public bool IsWorkshopActive => isActiveAndEnabled;
    public bool IsProducing => isCraftingActive;
    public int ActiveWorkerCount => ActiveSmithCount;
    public int MaxWorkers => maxSmiths;
    public StorageNode OutputStorageNode => storageNode;
    public ToolType PreferredWorkTool => ToolType.Pickaxe;
    public int MinSourceStock { get => minSourceStock; set { minSourceStock = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public int MaxOutputStock { get => productionLimit; set { productionLimit = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public ResourceType PrimaryInputResource
    {
        get
        {
            GetRecipeInputs(activeRecipe, out ResourceType metalType, out int metalCost, out ResourceType timberType, out _);
            return metalCost > 0 ? metalType : timberType;
        }
    }
    public ResourceType PrimaryOutputResource => GetOutputResource(activeRecipe);
    public bool TryRegisterWorker(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget) => TryRegisterSmith(villager, out standPosition, out lookTarget);
    public void UnregisterWorker(RTSVillager villager) => UnregisterSmith(villager);
    public string GetAssignedWorkersLabel() => GetAssignedSmithsLabel();

    public bool TryReleaseOneWorker()
    {
        PruneNullSmiths();
        if (activeSmiths.Count == 0) return false;
        RTSVillager v = activeSmiths[activeSmiths.Count - 1];
        if (v != null)
        {
            v.ReleaseFromWorkplaceToIdle();
            return true;
        }
        return false;
    }

    [Header("Stock Thresholds (0 = Unlimited / No Reserve)")]
    [Min(0)] public int minSourceStock = 0;
    [Min(0)] public int productionLimit = 0;

    private WeaponRecipeType? _queuedNextRecipe;

    public WeaponRecipeType? QueuedNextRecipe => _queuedNextRecipe;
    public bool IsAtProductionLimit => productionLimit > 0 && GetTotalVillageWeaponCount(GetOutputResource(activeRecipe)) >= productionLimit;
    public bool IsBelowMinSourceReserve => minSourceStock > 0 && VillageStockpile.GetTotal(PrimaryInputResource) <= minSourceStock;

    public event Action OnProductionChanged;

    private void Awake()
    {
        ResolveReferences();
        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }

        SyncCapacityFromLevel();
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    private void Update()
    {
        PruneNullSmiths();

        // Only advance crafting when at least one assigned smith is physically working at the forge.
        int workingSmiths = CountWorkingSmiths(out float avgSkillMult);
        if (workingSmiths <= 0)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        ResourceType outputWeapon = GetOutputResource(activeRecipe);

        // Start a new batch if idle, under production limit, above source reserve, output buffer has room, and inputs are available.
        if (!isCraftingActive)
        {
            if (activeRecipe == WeaponRecipeType.MailArmor)
            {
                // Armor crafting moved to the dedicated Armorer workshop.
                activeRecipe = WeaponRecipeType.Sword;
            }

            if (IsAtProductionLimit || IsBelowMinSourceReserve)
            {
                return;
            }

            if (!IsRecipeUnlocked(activeRecipe))
            {
                return;
            }

            if (storageNode != null && !storageNode.HasSpaceFor(outputWeapon, 1))
            {
                return;
            }

            if (!TryConsumeRecipeInputs(activeRecipe))
            {
                if (_incomingInputReservations.Count == 0)
                {
                    VillageToastHUD.Push(
                        "Workshop Out of Input",
                        $"Blacksmith needs {GetRecipeCostLabel(activeRecipe)} for {activeRecipe}.",
                        ToastCategory.Warning,
                        transform.position,
                        duration: 7f,
                        dedupeKey: $"bs_input_{GetEntityId()}",
                        dedupeCooldownSeconds: 45f);
                }
                return;
            }

            isCraftingActive = true;
            craftingProgress = 0f;
            OnProductionChanged?.Invoke();
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float levelMult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;
        float smithCountMult = 1f + Mathf.Max(0, workingSmiths - 1) * 0.55f;
        float rate = timeMult * levelMult * avgSkillMult * smithCountMult;

        craftingProgress += Time.deltaTime * rate * GamePacingProfile.Active.refiningSpeedMultiplier * GamePacingProfile.Active.metalForgeSpeedMultiplier;

        _anvilSfxTimer += Time.deltaTime;
        if (_anvilSfxTimer >= 2.4f)
        {
            _anvilSfxTimer = 0f;
            VillageAudioManager.PlaySfx(VillageSfx.AnvilClang, transform.position, 0.55f);
        }

        if (craftingProgress >= Mathf.Max(0.5f, CurrentRecipeDuration))
        {
            CompleteWeaponCraft(outputWeapon);
        }
    }

    public bool SetRecipe(WeaponRecipeType nextRecipe)
    {
        if (!IsRecipeUnlocked(nextRecipe))
        {
            string reqName = TechManager.FormatRequirementName(GetRecipeRequiredTechId(nextRecipe));
            InventoryHUD.ShowStatusMessage($"Requires {reqName} technology to forge {nextRecipe}s!", 2.8f);
            return false;
        }

        if (activeRecipe == nextRecipe)
        {
            if (_queuedNextRecipe.HasValue)
            {
                _queuedNextRecipe = null;
                OnProductionChanged?.Invoke();
            }
            return true;
        }

        // Wait for the current item to finish forging before switching to the newly selected recipe.
        if (isCraftingActive && craftingProgress > 0.01f)
        {
            _queuedNextRecipe = nextRecipe;
            InventoryHUD.ShowStatusMessage($"Queued {nextRecipe} — will switch after current {activeRecipe} finishes.", 2.4f);
            OnProductionChanged?.Invoke();
            return true;
        }

        _queuedNextRecipe = null;
        activeRecipe = nextRecipe;
        OnProductionChanged?.Invoke();
        return true;
    }

    public static string GetRecipeRequiredTechId(WeaponRecipeType recipe)
    {
        return recipe == WeaponRecipeType.Crossbow ? CrossbowsTechId : string.Empty;
    }

    public static bool IsRecipeUnlocked(WeaponRecipeType recipe)
    {
        string reqTech = GetRecipeRequiredTechId(recipe);
        return string.IsNullOrEmpty(reqTech) || TechManager.CheckRequirement(reqTech);
    }

    public bool TryRegisterSmith(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 2.8f;
        lookTarget = transform.position;

        if (villager == null) return false;

        SyncCapacityFromLevel();
        PruneNullSmiths();

        if (!activeSmiths.Contains(villager))
        {
            if (activeSmiths.Count >= maxSmiths)
            {
                return false;
            }

            activeSmiths.Add(villager);
        }

        int spotIndex = AssignSpotIndex(villager);
        if (smithSpots != null && spotIndex >= 0 && spotIndex < smithSpots.Length && smithSpots[spotIndex] != null)
        {
            Transform spot = smithSpots[spotIndex];
            standPosition = spot.position;
            lookTarget = transform.position;
        }
        else
        {
            float angle = (Mathf.PI * 2f / Mathf.Max(1, maxSmiths)) * Mathf.Max(0, spotIndex);
            standPosition = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.9f;
            lookTarget = transform.position;
        }

        return true;
    }

    public void UnregisterSmith(RTSVillager villager)
    {
        if (villager == null) return;
        activeSmiths.Remove(villager);
        _spotAssignments.Remove(villager);
        _incomingInputReservations.Remove(villager);
    }

    public int GetLocalInputAmount(ResourceType type)
    {
        return _localInputStock.TryGetValue(type, out int amt) ? amt : 0;
    }

    public void AddLocalInput(ResourceType type, int amount)
    {
        if (amount <= 0) return;
        _localInputStock[type] = GetLocalInputAmount(type) + amount;
        if (_queuedNextRecipe.HasValue)
        {
            activeRecipe = _queuedNextRecipe.Value;
            _queuedNextRecipe = null;
            InventoryHUD.ShowStatusMessage($"Blacksmith switched to forging {activeRecipe}s.", 2.0f);
        }

        OnProductionChanged?.Invoke();
    }

    public void ReserveIncomingInput(RTSVillager worker, ResourceType type, int amount)
    {
        if (worker == null || amount <= 0) return;
        _incomingInputReservations[worker] = new KeyValuePair<ResourceType, int>(type, amount);
    }

    public void ReleaseIncomingInput(RTSVillager worker)
    {
        if (worker == null) return;
        _incomingInputReservations.Remove(worker);
    }

    public int GetPendingIncomingInput(ResourceType type, RTSVillager excludeWorker = null)
    {
        int total = 0;
        List<RTSVillager> stale = null;
        foreach (KeyValuePair<RTSVillager, KeyValuePair<ResourceType, int>> kvp in _incomingInputReservations)
        {
            RTSVillager w = kvp.Key;
            bool activeFetch = w != null && w.IsAlive &&
                               (w.CurrentState == RTSVillager.VillagerState.WalkingToFetchInput ||
                                w.CurrentState == RTSVillager.VillagerState.ReturningWithInput ||
                                w.CurrentState == RTSVillager.VillagerState.HaulingSupplyToWorkshop);
            if (!activeFetch)
            {
                if (stale == null) stale = new List<RTSVillager>();
                stale.Add(w);
                continue;
            }

            if (w != excludeWorker && kvp.Value.Key == type)
            {
                total += kvp.Value.Value;
            }
        }

        if (stale != null)
        {
            for (int i = 0; i < stale.Count; i++) _incomingInputReservations.Remove(stale[i]);
        }

        return total;
    }

    /// <summary>
    /// Checks if this workshop's local input buffer (plus in-flight reservations) lacks
    /// Wood or Iron for its active recipe, returning the missing ResourceType and desired batch amount.
    /// </summary>
    public bool TryGetMissingRecipeInput(RTSVillager worker, out ResourceType missingType, out int missingAmount)
    {
        missingType = ResourceType.Iron;
        missingAmount = 0;

        if (!IsRecipeUnlocked(activeRecipe))
        {
            return false;
        }

        ResourceType outputWeapon = GetOutputResource(activeRecipe);
        if (storageNode != null && !storageNode.HasSpaceFor(outputWeapon, 1))
        {
            return false;
        }

        GetRecipeInputs(activeRecipe, out ResourceType metalType, out int metalCost, out ResourceType timberType, out int timberCost);

        bool needMetal = false;
        int metalNeedAmt = 0;
        if (metalCost > 0)
        {
            int have = GetLocalInputAmount(metalType) + GetPendingIncomingInput(metalType, worker);
            if (have < metalCost)
            {
                needMetal = true;
                metalNeedAmt = Mathf.Max(1, metalCost * 2 - have);
            }
        }

        bool needTimber = false;
        int timberNeedAmt = 0;
        if (timberCost > 0)
        {
            int have = GetLocalInputAmount(timberType) + GetPendingIncomingInput(timberType, worker);
            if (have < timberCost)
            {
                needTimber = true;
                timberNeedAmt = Mathf.Max(1, timberCost * 2 - have);
            }
        }

        if (!needMetal && !needTimber)
        {
            return false;
        }

        // If both ingredients are needed, prefer whichever one is actually available in town storage
        // so the smith never deadlocks waiting on missing IronIngots while Planks are sitting ready.
        LogisticsManager lm = LogisticsManager.Instance;
        if (needMetal && needTimber && lm != null)
        {
            bool metalAvail = lm.TryFindSourceForResource(metalType, 1, transform.position, worker, out _, excludeNode: storageNode);
            bool timberAvail = lm.TryFindSourceForResource(timberType, 1, transform.position, worker, out _, excludeNode: storageNode);

            if (!metalAvail && timberAvail)
            {
                missingType = timberType;
                missingAmount = timberNeedAmt;
                return true;
            }
        }

        if (needMetal)
        {
            missingType = metalType;
            missingAmount = metalNeedAmt;
            return true;
        }

        missingType = timberType;
        missingAmount = timberNeedAmt;
        return true;
    }

    public string GetAssignedSmithsLabel()
    {
        PruneNullSmiths();
        if (activeSmiths.Count == 0) return "None";
        System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
        for (int i = 0; i < activeSmiths.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(activeSmiths[i].name);
        }
        return sb.ToString();
    }

    public List<ResourceEntryData> CaptureLocalInputStock()
    {
        List<ResourceEntryData> list = new List<ResourceEntryData>();
        foreach (KeyValuePair<ResourceType, int> kvp in _localInputStock)
        {
            if (kvp.Value > 0)
            {
                list.Add(new ResourceEntryData { type = kvp.Key, amount = kvp.Value });
            }
        }
        return list;
    }

    public void RestoreLocalInputStock(List<ResourceEntryData> savedInputs)
    {
        _localInputStock.Clear();
        _incomingInputReservations.Clear();
        if (savedInputs == null) return;
        for (int i = 0; i < savedInputs.Count; i++)
        {
            if (savedInputs[i] != null && savedInputs[i].amount > 0)
            {
                _localInputStock[savedInputs[i].type] = savedInputs[i].amount;
            }
        }
    }

    public string GetStatusSummary()
    {
        int working = CountWorkingSmiths(out _);
        ResourceType output = GetOutputResource(activeRecipe);

        if (isCraftingActive)
        {
            int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
            return working > 0
                ? $"Crafting {output}... {pct}%"
                : $"Paused ({output} {pct}% — assign Smith)";
        }

        // Check if an assigned smith is actively out fetching missing ingredients!
        for (int i = 0; i < activeSmiths.Count; i++)
        {
            RTSVillager v = activeSmiths[i];
            if (v != null && v.IsAlive &&
                (v.CurrentState == RTSVillager.VillagerState.WalkingToFetchInput ||
                 v.CurrentState == RTSVillager.VillagerState.ReturningWithInput))
            {
                ResourceType ft = v.FetchResourceType;
                int haveLocal = GetLocalInputAmount(ft);
                GetRecipeInputs(activeRecipe, out ResourceType mType, out int mReq, out ResourceType tType, out int tReq);
                int req = ft == mType ? mReq : (ft == tType ? tReq : 1);
                return $"Fetching {ft} ({haveLocal}/{req}) -> Crafting {output}";
            }
        }

        if (ActiveSmithCount <= 0)
        {
            return "Idle (Right-click with villager to assign Smith)";
        }

        if (!IsRecipeUnlocked(activeRecipe))
        {
            string reqName = TechManager.FormatRequirementName(GetRecipeRequiredTechId(activeRecipe));
            return $"Locked (Requires {reqName})";
        }

        if (storageNode != null && !storageNode.HasSpaceFor(output, 1))
        {
            return "Weapon rack full! Haul weapons to stockpile.";
        }

        GetRecipeInputs(activeRecipe, out ResourceType metalType, out int metalCost, out ResourceType timberType, out int timberCost);
        int localMetal = GetLocalInputAmount(metalType);
        int localTimber = GetLocalInputAmount(timberType);
        if (localMetal < metalCost)
        {
            return $"Needs {metalType} ({localMetal}/{metalCost}) — waiting for fetch/supply";
        }
        if (localTimber < timberCost)
        {
            return $"Needs {timberType} ({localTimber}/{timberCost}) — waiting for fetch/supply";
        }

        return $"Preparing {output}...";
    }

    public void RestoreProductionState(int savedRecipeIndex, bool savedCraftingActive, float savedProgress)
    {
        activeRecipe = (WeaponRecipeType)Mathf.Clamp(savedRecipeIndex, 0, 4);
        isCraftingActive = savedCraftingActive;
        craftingProgress = Mathf.Clamp(savedProgress, 0f, Mathf.Max(0.5f, CurrentRecipeDuration));
        if (_queuedNextRecipe.HasValue)
        {
            activeRecipe = _queuedNextRecipe.Value;
            _queuedNextRecipe = null;
            InventoryHUD.ShowStatusMessage($"Blacksmith switched to forging {activeRecipe}s.", 2.0f);
        }

        OnProductionChanged?.Invoke();
    }

    public static ResourceType GetOutputResource(WeaponRecipeType recipe)
    {
        switch (recipe)
        {
            case WeaponRecipeType.Bow: return ResourceType.Bow;
            case WeaponRecipeType.Spear: return ResourceType.Spear;
            case WeaponRecipeType.Crossbow: return ResourceType.Crossbow;
            case WeaponRecipeType.MailArmor: return ResourceType.MailArmor;
            default: return ResourceType.Sword;
        }
    }

    public static void GetRecipeInputs(
        WeaponRecipeType recipe,
        out ResourceType metalType,
        out int metalCost,
        out ResourceType timberType,
        out int timberCost)
    {
        switch (recipe)
        {
            case WeaponRecipeType.Bow:
                metalType = ResourceType.Iron;
                metalCost = 1;
                timberType = ResourceType.Wood;
                timberCost = 2;
                break;
            case WeaponRecipeType.Spear:
                metalType = ResourceType.IronIngot;
                metalCost = 1;
                timberType = ResourceType.Planks;
                timberCost = 2;
                break;
            case WeaponRecipeType.Crossbow:
                metalType = ResourceType.IronIngot;
                metalCost = 2;
                timberType = ResourceType.Planks;
                timberCost = 2;
                break;
            case WeaponRecipeType.MailArmor:
                metalType = ResourceType.IronIngot;
                metalCost = 2;
                timberType = ResourceType.Leather;
                timberCost = 1;
                break;
            default: // Sword
                metalType = ResourceType.IronIngot;
                metalCost = 2;
                timberType = ResourceType.Planks;
                timberCost = 1;
                break;
        }
    }

    public static void GetRecipeCost(WeaponRecipeType recipe, out int woodCost, out int ironCost)
    {
        GetRecipeInputs(recipe, out _, out ironCost, out _, out woodCost);
    }

    public static string GetRecipeCostLabel(WeaponRecipeType recipe)
    {
        GetRecipeInputs(recipe, out ResourceType mType, out int mCost, out ResourceType tType, out int tCost);
        string mTok = mType == ResourceType.IronIngot ? "Ing" : "I";
        string tTok = tType == ResourceType.Planks ? "P" : "W";
        return $"{mCost}{mTok} {tCost}{tTok}";
    }

    public float GetRecipeDuration(WeaponRecipeType recipe)
    {
        switch (recipe)
        {
            case WeaponRecipeType.Bow: return bowCraftSeconds;
            case WeaponRecipeType.Spear: return spearCraftSeconds;
            case WeaponRecipeType.Crossbow: return crossbowCraftSeconds;
            case WeaponRecipeType.MailArmor: return mailArmorCraftSeconds;
            default: return swordCraftSeconds;
        }
    }

    /// <summary>
    /// Counts total available units of a weapon across all StorageNodes (Blacksmith buffers, Deposits, Woodpile).
    /// </summary>
    public static int GetTotalVillageWeaponCount(ResourceType weaponType)
    {
        int total = 0;
        HashSet<Inventory> visited = new HashSet<Inventory>();

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                StorageNode node = nodes[i];
                if (node == null || !node.isActiveAndEnabled || node.inventory == null) continue;
                if (visited.Add(node.inventory))
                {
                    total += node.inventory.GetAmount(weaponType);
                }
            }
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            Inventory wpInv = wp.GetComponent<Inventory>();
            if (wpInv != null && visited.Add(wpInv))
            {
                total += wpInv.GetAmount(weaponType);
            }
        }

        return total;
    }

    /// <summary>
    /// Consumes 1 crafted weapon from village storage (checking Deposit/Woodpile and Blacksmith racks).
    /// </summary>
    public static bool TryConsumeVillageWeapon(ResourceType weaponType)
    {
        // 1. Check main Woodpile / Deposits first, then ProducerBuffers (Blacksmith racks).
        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int pass = 0; pass < 2; pass++)
            {
                StorageRole targetRole = pass == 0 ? StorageRole.Deposit : StorageRole.ProducerBuffer;
                for (int i = 0; i < nodes.Count; i++)
                {
                    StorageNode node = nodes[i];
                    if (node == null || !node.isActiveAndEnabled || node.inventory == null) continue;
                    if (node.role != targetRole) continue;
                    if (node.inventory.HasAmount(weaponType, 1))
                    {
                        node.inventory.Remove(weaponType, 1);
                        return true;
                    }
                }
            }
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            Inventory wpInv = wp.GetComponent<Inventory>();
            if (wpInv != null && wpInv.HasAmount(weaponType, 1))
            {
                wpInv.Remove(weaponType, 1);
                return true;
            }
        }

        return false;
    }

    private void CompleteWeaponCraft(ResourceType outputWeapon)
    {
        isCraftingActive = false;
        craftingProgress = 0f;

        VillageAudioManager.PlaySfx(VillageSfx.AnvilClang, transform.position, 0.85f);

        if (bufferInventory != null)
        {
            bufferInventory.Add(outputWeapon, 1);
        }

        for (int i = 0; i < activeSmiths.Count; i++)
        {
            RTSVillager v = activeSmiths[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing && v.villagerSkills != null)
            {
                v.villagerSkills.AddXp(SkillType.Crafting, xpPerWeaponCrafted);
            }
        }

        if (_queuedNextRecipe.HasValue)
        {
            activeRecipe = _queuedNextRecipe.Value;
            _queuedNextRecipe = null;
            InventoryHUD.ShowStatusMessage($"Blacksmith switched to forging {activeRecipe}s.", 2.0f);
        }

        OnProductionChanged?.Invoke();
    }

    private bool HasLocalInputs(ResourceType metalType, int metalCost, ResourceType timberType, int timberCost)
    {
        return (timberCost <= 0 || GetLocalInputAmount(timberType) >= timberCost) &&
               (metalCost <= 0 || GetLocalInputAmount(metalType) >= metalCost);
    }

    private bool TryConsumeRecipeInputs(WeaponRecipeType recipe)
    {
        GetRecipeInputs(recipe, out ResourceType metalType, out int metalCost, out ResourceType timberType, out int timberCost);
        if (!HasLocalInputs(metalType, metalCost, timberType, timberCost))
        {
            return false;
        }

        if (timberCost > 0) _localInputStock[timberType] = Mathf.Max(0, GetLocalInputAmount(timberType) - timberCost);
        if (metalCost > 0) _localInputStock[metalType] = Mathf.Max(0, GetLocalInputAmount(metalType) - metalCost);
        return true;
    }

    private void RefundRecipeInputs(WeaponRecipeType recipe)
    {
        GetRecipeInputs(recipe, out ResourceType metalType, out int metalCost, out ResourceType timberType, out int timberCost);
        if (timberCost > 0) AddLocalInput(timberType, timberCost);
        if (metalCost > 0) AddLocalInput(metalType, metalCost);
    }

    private int CountWorkingSmiths(out float averageSkillMultiplier)
    {
        int count = 0;
        float sum = 0f;

        for (int i = 0; i < activeSmiths.Count; i++)
        {
            RTSVillager v = activeSmiths[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing)
            {
                count++;
                sum += v.villagerSkills != null ? v.villagerSkills.GetEfficiencyMultiplier(SkillType.Crafting) : 1f;
            }
        }

        averageSkillMultiplier = count > 0 ? sum / count : 1f;
        return count;
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        maxSmiths = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private int AssignSpotIndex(RTSVillager villager)
    {
        if (_spotAssignments.TryGetValue(villager, out int existing))
        {
            return existing;
        }

        int spotCount = smithSpots != null && smithSpots.Length > 0 ? smithSpots.Length : maxSmiths;
        for (int i = 0; i < spotCount; i++)
        {
            if (!_spotAssignments.ContainsValue(i))
            {
                _spotAssignments[villager] = i;
                return i;
            }
        }

        int fallback = Mathf.Max(0, activeSmiths.IndexOf(villager));
        _spotAssignments[villager] = fallback;
        return fallback;
    }

    private void PruneNullSmiths()
    {
        for (int i = activeSmiths.Count - 1; i >= 0; i--)
        {
            RTSVillager v = activeSmiths[i];
            if (v == null || !v.IsAlive)
            {
                if (v != null) _spotAssignments.Remove(v);
                activeSmiths.RemoveAt(i);
            }
        }
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (bufferInventory == null) bufferInventory = GetComponent<Inventory>();
        if (storageNode == null) storageNode = GetComponent<StorageNode>();
        if (storageNode != null && !storageNode.Accepts(ResourceType.MailArmor))
        {
            storageNode.acceptedResources = new[]
            {
                ResourceType.Sword,
                ResourceType.Bow,
                ResourceType.Spear,
                ResourceType.Crossbow,
                ResourceType.Shield,
                ResourceType.MailArmor
            };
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
