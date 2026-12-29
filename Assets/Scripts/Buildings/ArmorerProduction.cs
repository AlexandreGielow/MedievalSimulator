using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum ArmorRecipeType
{
    LeatherArmor = 0, // 2 Leather -> 1 LeatherArmor (Age I+)
    MailArmor = 1     // 2 IronIngot + 1 Leather -> 1 MailArmor (Age II+, Keep Lv. 2)
}

/// <summary>
/// Dedicated Armorer workshop implementing IProductionWorkshop.
/// Splits Leather & Mail Armor crafting out of the Blacksmith into a dedicated artisan workshop
/// supporting worker slots, source reserves, output limits, wait-for-current-item recipe switching,
/// and LogisticsManager hauling.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class ArmorerProduction : MonoBehaviour, IProductionWorkshop
{
    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    [Header("Recipe & Timing")]
    public ArmorRecipeType activeRecipe = ArmorRecipeType.LeatherArmor;
    public float leatherArmorSeconds = 9.5f;
    public float mailArmorSeconds = 12.5f;
    public int xpPerArmorCrafted = 16;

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
    private ArmorRecipeType? _queuedNextRecipe;
    private float _sfxTimer;

    public bool IsCraftingActive => isCraftingActive;
    public float CraftingProgress => craftingProgress;
    public ArmorRecipeType? QueuedNextRecipe => _queuedNextRecipe;
    public float CurrentRecipeDuration => activeRecipe == ArmorRecipeType.MailArmor ? mailArmorSeconds : leatherArmorSeconds;
    public float NormalizedProgress => CurrentRecipeDuration > 0.01f ? Mathf.Clamp01(craftingProgress / CurrentRecipeDuration) : 0f;
    public bool IsAtProductionLimit => productionLimit > 0 && VillageStockpile.GetTotal(PrimaryOutputResource) >= productionLimit;
    public bool IsBelowMinSourceReserve => minSourceStock > 0 && VillageStockpile.GetTotal(PrimaryInputResource) <= minSourceStock;

    // IProductionWorkshop
    public Transform WorkshopTransform => transform;
    public string WorkshopName => gameObject.name;
    public string RoleDescription => "Crafts Leather Armor and Age II+ Mail Armor for militia.";
    public bool IsWorkshopActive => isActiveAndEnabled;
    public bool IsProducing => isCraftingActive;
    public int ActiveWorkerCount { get { PruneNullWorkers(); return activeWorkers.Count; } }
    public int MaxWorkers => maxWorkers;
    public StorageNode OutputStorageNode => storageNode;
    public ToolType PreferredWorkTool => ToolType.Pickaxe;
    public int MinSourceStock { get => minSourceStock; set { minSourceStock = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public int MaxOutputStock { get => productionLimit; set { productionLimit = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public ResourceType PrimaryInputResource => activeRecipe == ArmorRecipeType.MailArmor ? ResourceType.IronIngot : ResourceType.Leather;
    public ResourceType PrimaryOutputResource => activeRecipe == ArmorRecipeType.MailArmor ? ResourceType.MailArmor : ResourceType.LeatherArmor;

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
        int working = CountWorkingArmorers(out float avgSkillMult);
        if (working <= 0) return;

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;

        ResourceType outRes = PrimaryOutputResource;

        if (!isCraftingActive)
        {
            if (IsAtProductionLimit || IsBelowMinSourceReserve) return;
            if (!IsRecipeUnlocked(activeRecipe)) return;
            if (storageNode != null && !storageNode.HasSpaceFor(outRes, 1)) return;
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
        if (_sfxTimer >= 2.2f)
        {
            _sfxTimer = 0f;
            VillageAudioManager.PlaySfx(VillageSfx.AnvilClang, transform.position, 0.50f);
        }

        if (craftingProgress >= CurrentRecipeDuration)
        {
            CompleteBatch(outRes);
        }
    }

    public bool IsRecipeUnlocked(ArmorRecipeType recipe)
    {
        if (recipe == ArmorRecipeType.MailArmor)
        {
            return KeepBuilding.CurrentKeepLevel >= 2;
        }
        return true;
    }

    public void SelectRecipe(ArmorRecipeType recipe)
    {
        if (!IsRecipeUnlocked(recipe))
        {
            InventoryHUD.ShowStatusMessage("Mail Armor requires Keep Lv. 2 (Age II)!", 2.4f);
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

    public static void GetRecipeInputs(ArmorRecipeType recipe, out int leatherCost, out int ironIngotCost)
    {
        if (recipe == ArmorRecipeType.MailArmor)
        {
            leatherCost = 1;
            ironIngotCost = 2;
        }
        else
        {
            leatherCost = 2;
            ironIngotCost = 0;
        }
    }

    public static string GetRecipeLabel(ArmorRecipeType recipe)
    {
        return recipe == ArmorRecipeType.MailArmor
            ? "Mail Armor (2Ing 1Lth)"
            : "Leather Armor (2Lth)";
    }

    public bool TryRegisterWorker(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 2.2f;
        lookTarget = transform.position;
        if (villager == null || !villager.IsAlive) return false;

        PruneNullWorkers();
        if (!activeWorkers.Contains(villager))
        {
            if (activeWorkers.Count >= maxWorkers) return false;
            activeWorkers.Add(villager);
        }

        int slot = AssignSpotIndex(villager);
        if (workSpots != null && slot < workSpots.Length && workSpots[slot] != null)
        {
            standPosition = workSpots[slot].position;
        }
        else
        {
            float angle = (slot * 50f - 25f) * Mathf.Deg2Rad;
            Vector3 offset = transform.TransformDirection(new Vector3(Mathf.Sin(angle) * 2.0f, 0f, Mathf.Cos(angle) * 2.1f));
            standPosition = transform.position + offset;
            standPosition.y = TerrainUtility.SampleHeight(standPosition);
        }

        lookTarget = transform.position;
        OnProductionChanged?.Invoke();
        return true;
    }

    public void UnregisterWorker(RTSVillager villager)
    {
        if (villager == null) return;
        ReleaseIncomingInput(villager);
        activeWorkers.Remove(villager);
        _spotAssignments.Remove(villager);
        OnProductionChanged?.Invoke();
    }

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

    public bool TryGetMissingRecipeInput(RTSVillager worker, out ResourceType missingType, out int missingAmount)
    {
        missingType = ResourceType.Leather;
        missingAmount = 0;
        if (IsAtProductionLimit || IsBelowMinSourceReserve || !IsRecipeUnlocked(activeRecipe)) return false;

        GetRecipeInputs(activeRecipe, out int lCost, out int iCost);

        int localL = GetLocalInputAmount(ResourceType.Leather) + GetIncomingReservedAmount(ResourceType.Leather, worker);
        if (localL < lCost)
        {
            missingType = ResourceType.Leather;
            missingAmount = Mathf.Max(lCost, lCost * 2 - localL);
            return true;
        }

        if (iCost > 0)
        {
            int localI = GetLocalInputAmount(ResourceType.IronIngot) + GetIncomingReservedAmount(ResourceType.IronIngot, worker);
            if (localI < iCost)
            {
                missingType = ResourceType.IronIngot;
                missingAmount = Mathf.Max(iCost, iCost * 2 - localI);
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

    public List<ResourceEntryData> GetLocalInputStockCopy()
    {
        List<ResourceEntryData> list = new List<ResourceEntryData>();
        foreach (var kv in _localInputStock)
        {
            if (kv.Value > 0) list.Add(new ResourceEntryData { type = kv.Key, amount = kv.Value });
        }
        return list;
    }

    public void RestoreArmorerState(int recipeInt, bool crafting, float progress, int limit, int minSrc, List<ResourceEntryData> inputs)
    {
        activeRecipe = (ArmorRecipeType)Mathf.Clamp(recipeInt, 0, 1);
        isCraftingActive = crafting;
        craftingProgress = Mathf.Max(0f, progress);
        productionLimit = Mathf.Max(0, limit);
        minSourceStock = Mathf.Max(0, minSrc);
        _queuedNextRecipe = null;
        _localInputStock.Clear();
        if (inputs != null)
        {
            for (int i = 0; i < inputs.Count; i++)
            {
                if (inputs[i] != null && inputs[i].amount > 0)
                {
                    _localInputStock[inputs[i].type] = inputs[i].amount;
                }
            }
        }
        OnProductionChanged?.Invoke();
    }

    public string GetStatusSummary()
    {
        if (ActiveWorkerCount <= 0) return "Idle (assign Armorers with '+')";
        if (isCraftingActive)
        {
            int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
            string q = _queuedNextRecipe.HasValue ? $" -> Next: {_queuedNextRecipe.Value}" : string.Empty;
            return $"Crafting {activeRecipe} ({pct}%){q}";
        }
        if (IsAtProductionLimit) return $"Paused (Limit {productionLimit} reached)";
        if (IsBelowMinSourceReserve) return $"Paused (Reserve {minSourceStock} {PrimaryInputResource})";
        if (storageNode != null && !storageNode.HasSpaceFor(PrimaryOutputResource, 1)) return "Output full (waiting for Hauler)";
        return $"Waiting for {PrimaryInputResource}";
    }

    public string GetAssignedWorkersLabel()
    {
        PruneNullWorkers();
        if (activeWorkers.Count == 0) return "None";
        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < activeWorkers.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            RTSVillager v = activeWorkers[i];
            sb.Append(v.name);
            if (v.IsWorkingIndoors) sb.Append(" [Inside]");
        }
        return sb.ToString();
    }

    private void CompleteBatch(ResourceType outRes)
    {
        isCraftingActive = false;
        craftingProgress = 0f;

        if (bufferInventory != null)
        {
            bufferInventory.Add(outRes, 1);
        }

        for (int i = 0; i < activeWorkers.Count; i++)
        {
            RTSVillager v = activeWorkers[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing && v.villagerSkills != null)
            {
                v.villagerSkills.AddXp(SkillType.Crafting, xpPerArmorCrafted);
            }
        }

        FloatingTextHUD.SpawnResource(transform.position + Vector3.up * 2.2f, outRes, 1);

        if (_queuedNextRecipe.HasValue && IsRecipeUnlocked(_queuedNextRecipe.Value))
        {
            activeRecipe = _queuedNextRecipe.Value;
            _queuedNextRecipe = null;
        }

        OnProductionChanged?.Invoke();
    }

    private bool TryConsumeLocalInputs(ArmorRecipeType recipe)
    {
        GetRecipeInputs(recipe, out int lCost, out int iCost);
        if (GetLocalInputAmount(ResourceType.Leather) < lCost) return false;
        if (iCost > 0 && GetLocalInputAmount(ResourceType.IronIngot) < iCost) return false;

        _localInputStock[ResourceType.Leather] = GetLocalInputAmount(ResourceType.Leather) - lCost;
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

    private int CountWorkingArmorers(out float avgSkillMult)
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
        maxWorkers = 1 + lvl;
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
        if (storageNode != null)
        {
            storageNode.role = StorageRole.ProducerBuffer;
            storageNode.acceptedResources = new[] { ResourceType.LeatherArmor, ResourceType.MailArmor };
        }
    }
}
