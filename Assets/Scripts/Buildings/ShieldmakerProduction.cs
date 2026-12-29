using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum ShieldRecipeType
{
    WoodenShield = 0,     // 2 Planks -> 1 Shield (early-game, no Iron bottleneck)
    ReinforcedShield = 1  // 2 Planks + 1 IronIngot -> 2 Shields (Lv. 2+ high-efficiency batch)
}

/// <summary>
/// Joiner / Shieldmaker workshop implementing IProductionWorkshop.
/// Assigned joiners self-fetch Planks (and IronIngots for Reinforced batches), Dedicated Storage
/// Haulers supply inputs & collect finished Shields via LogisticsManager, and recipe switches
/// wait cleanly for the current shield batch to finish.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class ShieldmakerProduction : MonoBehaviour, IProductionWorkshop
{
    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    [Header("Recipe & Timing")]
    public ShieldRecipeType activeRecipe = ShieldRecipeType.WoodenShield;
    public float woodenShieldSeconds = 8.5f;
    public float reinforcedShieldSeconds = 11.0f;
    public int xpPerBatchCrafted = 14;

    [Header("Stock Thresholds (0 = Unlimited / No Reserve)")]
    [Min(0)] public int minSourceStock = 0;
    [Min(0)] public int productionLimit = 0;

    [Header("Worker Slots")]
    [Min(1)] public int maxWorkers = 2;
    public Transform[] workSpots;
    public List<RTSVillager> activeWorkers = new List<RTSVillager>();

    [Header("Runtime State")]
    [SerializeField] private bool isCraftingActive;
    [SerializeField] private float craftingProgress;

    private readonly Dictionary<RTSVillager, int> _spotAssignments = new Dictionary<RTSVillager, int>();
    private readonly Dictionary<ResourceType, int> _localInputStock = new Dictionary<ResourceType, int>();
    private readonly Dictionary<RTSVillager, KeyValuePair<ResourceType, int>> _incomingReservations = new Dictionary<RTSVillager, KeyValuePair<ResourceType, int>>();
    private ShieldRecipeType? _queuedNextRecipe;
    private float _sfxTimer;

    public bool IsCraftingActive => isCraftingActive;
    public float CraftingProgress => craftingProgress;
    public ShieldRecipeType? QueuedNextRecipe => _queuedNextRecipe;
    public float CurrentRecipeDuration => activeRecipe == ShieldRecipeType.ReinforcedShield ? reinforcedShieldSeconds : woodenShieldSeconds;
    public float NormalizedProgress => CurrentRecipeDuration > 0.01f ? Mathf.Clamp01(craftingProgress / CurrentRecipeDuration) : 0f;
    public bool IsAtProductionLimit => productionLimit > 0 && BlacksmithProduction.GetTotalVillageWeaponCount(ResourceType.Shield) >= productionLimit;
    public bool IsBelowMinSourceReserve => minSourceStock > 0 && VillageStockpile.GetTotal(ResourceType.Planks) <= minSourceStock;

    // IProductionWorkshop
    public Transform WorkshopTransform => transform;
    public string WorkshopName => gameObject.name;
    public string RoleDescription => "Joiner workshop crafting Wooden & Reinforced Shields.";
    public bool IsWorkshopActive => isActiveAndEnabled;
    public bool IsProducing => isCraftingActive;
    public int ActiveWorkerCount { get { PruneNullWorkers(); return activeWorkers.Count; } }
    public int MaxWorkers => maxWorkers;
    public StorageNode OutputStorageNode => storageNode;
    public ToolType PreferredWorkTool => ToolType.Axe;
    public int MinSourceStock { get => minSourceStock; set { minSourceStock = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public int MaxOutputStock { get => productionLimit; set { productionLimit = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public ResourceType PrimaryInputResource => ResourceType.Planks;
    public ResourceType PrimaryOutputResource => ResourceType.Shield;

    public bool TryReleaseOneWorker()
    {
        PruneNullWorkers();
        if (activeWorkers.Count == 0) return false;
        RTSVillager v = activeWorkers[activeWorkers.Count - 1];
        if (v != null)
        {
            v.ReleaseFromWorkplaceToIdle();
            return true;
        }
        return false;
    }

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
        PruneNullWorkers();
        int working = CountWorkingJoiners(out float avgSkillMult);
        if (working <= 0) return;

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;

        int outputAmt = GetOutputAmount(activeRecipe);

        if (!isCraftingActive)
        {
            if (IsAtProductionLimit || IsBelowMinSourceReserve) return;
            if (!IsRecipeUnlocked(activeRecipe)) return;
            if (storageNode != null && !storageNode.HasSpaceFor(ResourceType.Shield, outputAmt)) return;
            if (!TryConsumeLocalInputs(activeRecipe)) return;

            isCraftingActive = true;
            craftingProgress = 0f;
            OnProductionChanged?.Invoke();
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float levelMult = entityLevel != null ? (1f + Mathf.Max(0, entityLevel.level - 1) * 0.25f) : 1f;
        float teamMult = 1f + Mathf.Max(0, working - 1) * 0.65f;
        float pacingMult = GamePacingProfile.Active.refiningSpeedMultiplier;

        craftingProgress += Time.deltaTime * timeMult * levelMult * avgSkillMult * teamMult * pacingMult;
        _sfxTimer += Time.deltaTime * timeMult;
        if (_sfxTimer >= 2.1f)
        {
            _sfxTimer = 0f;
            VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.55f);
        }

        if (craftingProgress >= CurrentRecipeDuration)
        {
            CompleteBatch(outputAmt);
        }
    }

    public bool IsRecipeUnlocked(ShieldRecipeType recipe)
    {
        if (recipe == ShieldRecipeType.ReinforcedShield)
        {
            int lvl = entityLevel != null ? entityLevel.level : 1;
            return lvl >= 2;
        }
        return true;
    }

    public void SelectRecipe(ShieldRecipeType recipe)
    {
        if (!IsRecipeUnlocked(recipe))
        {
            InventoryHUD.ShowStatusMessage("Reinforced Shield batch requires Shieldmaker Lv. 2!", 2.2f);
            return;
        }

        if (isCraftingActive)
        {
            if (recipe == activeRecipe) _queuedNextRecipe = null;
            else _queuedNextRecipe = recipe;
            OnProductionChanged?.Invoke();
            return;
        }

        activeRecipe = recipe;
        _queuedNextRecipe = null;
        craftingProgress = 0f;
        OnProductionChanged?.Invoke();
    }

    public void SetProductionLimit(int limit)
    {
        productionLimit = Mathf.Max(0, limit);
        OnProductionChanged?.Invoke();
    }

    public static void GetRecipeInputs(ShieldRecipeType recipe, out int plankCost, out int ironIngotCost)
    {
        if (recipe == ShieldRecipeType.ReinforcedShield)
        {
            plankCost = 2;
            ironIngotCost = 1;
        }
        else
        {
            plankCost = 2;
            ironIngotCost = 0;
        }
    }

    public static int GetOutputAmount(ShieldRecipeType recipe)
    {
        return recipe == ShieldRecipeType.ReinforcedShield ? 2 : 1;
    }

    public static string GetRecipeLabel(ShieldRecipeType recipe)
    {
        return recipe == ShieldRecipeType.ReinforcedShield
            ? "Reinforced (2P 1Ing -> 2)"
            : "Wooden (2P -> 1)";
    }

    public bool TryRegisterWorker(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 2.4f;
        lookTarget = transform.position;
        if (villager == null || !villager.IsAlive) return false;

        ResolveReferences();
        SyncCapacityFromLevel();
        PruneNullWorkers();

        if (!activeWorkers.Contains(villager))
        {
            if (activeWorkers.Count >= maxWorkers) return false;
            activeWorkers.Add(villager);
        }

        int spotIdx = AssignSpotIndex(villager);
        if (workSpots != null && spotIdx >= 0 && spotIdx < workSpots.Length && workSpots[spotIdx] != null)
        {
            standPosition = workSpots[spotIdx].position;
        }
        else
        {
            float angle = (spotIdx * 1.15f + 0.35f);
            standPosition = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.4f;
        }
        standPosition.y = TerrainUtility.SampleHeight(standPosition);

        OnProductionChanged?.Invoke();
        return true;
    }

    public void UnregisterWorker(RTSVillager villager)
    {
        if (villager == null) return;
        ReleaseIncomingInput(villager);
        _spotAssignments.Remove(villager);
        if (activeWorkers.Remove(villager))
        {
            OnProductionChanged?.Invoke();
        }
    }

    public bool TryGetMissingRecipeInput(RTSVillager worker, out ResourceType missingType, out int missingAmount)
    {
        missingType = ResourceType.Planks;
        missingAmount = 0;
        if (IsAtProductionLimit || !IsRecipeUnlocked(activeRecipe)) return false;

        GetRecipeInputs(activeRecipe, out int plankCost, out int ironCost);

        int havePlanks = GetLocalInputAmount(ResourceType.Planks) + GetIncomingReservedAmount(ResourceType.Planks, worker);
        if (havePlanks < plankCost)
        {
            missingType = ResourceType.Planks;
            missingAmount = plankCost - havePlanks;
            return true;
        }

        if (ironCost > 0)
        {
            int haveIron = GetLocalInputAmount(ResourceType.IronIngot) + GetIncomingReservedAmount(ResourceType.IronIngot, worker);
            if (haveIron < ironCost)
            {
                missingType = ResourceType.IronIngot;
                missingAmount = ironCost - haveIron;
                return true;
            }
        }

        return false;
    }

    public void ReserveIncomingInput(RTSVillager worker, ResourceType type, int amount)
    {
        if (worker == null || amount <= 0) return;
        _incomingReservations[worker] = new KeyValuePair<ResourceType, int>(type, amount);
    }

    public void ReleaseIncomingInput(RTSVillager worker)
    {
        if (worker != null) _incomingReservations.Remove(worker);
    }

    public void AddLocalInput(ResourceType type, int amount)
    {
        if (amount <= 0) return;
        _localInputStock[type] = GetLocalInputAmount(type) + amount;
        OnProductionChanged?.Invoke();
    }

    public int GetLocalInputAmount(ResourceType type)
    {
        return _localInputStock.TryGetValue(type, out int amt) ? amt : 0;
    }

    public List<ResourceEntryData> CaptureInputStockEntries()
    {
        List<ResourceEntryData> list = new List<ResourceEntryData>();
        foreach (var kv in _localInputStock)
        {
            if (kv.Value > 0) list.Add(new ResourceEntryData { type = kv.Key, amount = kv.Value });
        }
        return list;
    }

    public void RestoreShieldmakerState(int savedRecipe, bool savedActive, float savedProgress, int savedLimit, List<ResourceEntryData> savedInputs)
    {
        activeRecipe = (ShieldRecipeType)Mathf.Clamp(savedRecipe, 0, 1);
        isCraftingActive = savedActive;
        craftingProgress = Mathf.Max(0f, savedProgress);
        productionLimit = Mathf.Max(0, savedLimit);
        _queuedNextRecipe = null;
        _localInputStock.Clear();
        if (savedInputs != null)
        {
            for (int i = 0; i < savedInputs.Count; i++)
            {
                if (savedInputs[i].amount > 0)
                {
                    _localInputStock[savedInputs[i].type] = savedInputs[i].amount;
                }
            }
        }
        OnProductionChanged?.Invoke();
    }

    public string GetStatusSummary()
    {
        if (IsAtProductionLimit) return $"Limit Reached ({productionLimit} Shields)";
        if (isCraftingActive)
        {
            int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
            string nextNote = _queuedNextRecipe.HasValue ? $" [Next: {_queuedNextRecipe.Value}]" : string.Empty;
            return $"Joining Shields... {pct}%{nextNote}";
        }
        GetRecipeInputs(activeRecipe, out int pReq, out int iReq);
        int pHave = GetLocalInputAmount(ResourceType.Planks);
        int iHave = GetLocalInputAmount(ResourceType.IronIngot);
        return iReq > 0
            ? $"Waiting Inputs (Planks {pHave}/{pReq}, Ingots {iHave}/{iReq})"
            : $"Waiting Inputs (Planks {pHave}/{pReq})";
    }

    public string GetAssignedWorkersLabel()
    {
        PruneNullWorkers();
        if (activeWorkers.Count == 0) return "None";
        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < activeWorkers.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(activeWorkers[i].name);
        }
        return sb.ToString();
    }

    private void CompleteBatch(int outputAmt)
    {
        isCraftingActive = false;
        craftingProgress = 0f;

        if (bufferInventory != null)
        {
            bufferInventory.Add(ResourceType.Shield, outputAmt);
            FloatingTextHUD.SpawnResource(transform.position + Vector3.up * 2.2f, ResourceType.Shield, outputAmt);
        }

        for (int i = 0; i < activeWorkers.Count; i++)
        {
            RTSVillager v = activeWorkers[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing && v.villagerSkills != null)
            {
                v.villagerSkills.AddXp(SkillType.Crafting, xpPerBatchCrafted);
            }
        }

        if (_queuedNextRecipe.HasValue)
        {
            activeRecipe = _queuedNextRecipe.Value;
            _queuedNextRecipe = null;
        }

        OnProductionChanged?.Invoke();
    }

    private bool TryConsumeLocalInputs(ShieldRecipeType recipe)
    {
        GetRecipeInputs(recipe, out int pCost, out int iCost);
        if (GetLocalInputAmount(ResourceType.Planks) < pCost) return false;
        if (iCost > 0 && GetLocalInputAmount(ResourceType.IronIngot) < iCost) return false;

        _localInputStock[ResourceType.Planks] = GetLocalInputAmount(ResourceType.Planks) - pCost;
        if (iCost > 0) _localInputStock[ResourceType.IronIngot] = GetLocalInputAmount(ResourceType.IronIngot) - iCost;
        return true;
    }

    private int GetIncomingReservedAmount(ResourceType type, RTSVillager excludeWorker)
    {
        int sum = 0;
        foreach (var kv in _incomingReservations)
        {
            if (kv.Key == null || !kv.Key.IsAlive || kv.Key == excludeWorker) continue;
            if (kv.Value.Key == type) sum += kv.Value.Value;
        }
        return sum;
    }

    private int CountWorkingJoiners(out float avgSkillMult)
    {
        int count = 0;
        float sum = 0f;
        for (int i = 0; i < activeWorkers.Count; i++)
        {
            RTSVillager v = activeWorkers[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing)
            {
                count++;
                sum += v.villagerSkills != null ? v.villagerSkills.GetEfficiencyMultiplier(SkillType.Crafting) : 1f;
            }
        }
        avgSkillMult = count > 0 ? sum / count : 1f;
        return count;
    }

    private int AssignSpotIndex(RTSVillager villager)
    {
        if (_spotAssignments.TryGetValue(villager, out int existing)) return existing;
        for (int i = 0; i < maxWorkers; i++)
        {
            if (!_spotAssignments.ContainsValue(i))
            {
                _spotAssignments[villager] = i;
                return i;
            }
        }
        int idx = activeWorkers.IndexOf(villager);
        _spotAssignments[villager] = Mathf.Max(0, idx);
        return _spotAssignments[villager];
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
        OnProductionChanged?.Invoke();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? Mathf.Max(1, entityLevel.level) : 1;
        maxWorkers = 1 + lvl; // Lv.1 = 2, Lv.2 = 3, Lv.3 = 4
    }

    private void PruneNullWorkers()
    {
        for (int i = activeWorkers.Count - 1; i >= 0; i--)
        {
            if (activeWorkers[i] == null || !activeWorkers[i].IsAlive)
            {
                if (activeWorkers[i] != null) _spotAssignments.Remove(activeWorkers[i]);
                activeWorkers.RemoveAt(i);
            }
        }
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (bufferInventory == null) bufferInventory = GetComponent<Inventory>();
        if (storageNode == null) storageNode = GetComponent<StorageNode>();
    }
}
