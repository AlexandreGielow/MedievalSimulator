using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Lightweight material transformation workshop (Sawpit: Wood -> Planks,
/// Ore Smelter: Iron -> IronIngot, Stonecutter: Stone -> CutStone).
/// Reuses the BlacksmithProduction + StorageNode ProducerBuffer pattern so assigned
/// workers self-fetch raw inputs, LogisticsManager haulers supply inputs & haul
/// refined outputs out, and workers earn SkillType.Crafting XP.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class RefineryProduction : MonoBehaviour, IProductionWorkshop
{
    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    [Header("Refining Recipe")]
    public string workshopDisplayName = "Sawpit";
    public ResourceType inputResource = ResourceType.Wood;
    [Min(1)] public int inputAmount = 1;
    public ResourceType outputResource = ResourceType.Planks;
    [Min(1)] public int outputAmount = 5;
    [Min(1f)] public float refineDurationSeconds = 7f;
    [Min(1)] public int xpPerBatch = 10;

    [Header("Worker Presentation")]
    public ToolType workTool = ToolType.Axe;
    public VillageSfx workSfx = VillageSfx.WoodChop;

    [Header("Worker Slots")]
    [Min(1)] public int maxWorkers = 2;
    public Transform[] workerSpots;
    public List<RTSVillager> activeWorkers = new List<RTSVillager>();

    [Header("Stock Thresholds (0 = Unlimited / No Reserve)")]
    [Min(0)] public int minSourceStock = 0;
    [Min(0)] public int productionLimit = 0;

    [Header("Runtime State")]
    [SerializeField] private bool isRefiningActive;
    [SerializeField] private float refiningProgress;

    public bool IsAtProductionLimit => productionLimit > 0 && VillageStockpile.GetTotal(outputResource) >= productionLimit;
    public bool IsBelowMinSourceReserve => minSourceStock > 0 && VillageStockpile.GetTotal(inputResource) <= minSourceStock;
    public bool IsTailorWorkshop => outputResource == ResourceType.LeatherArmor || outputResource == ResourceType.Clothing || (workshopDisplayName != null && workshopDisplayName.ToLowerInvariant().Contains("tailor"));

    public void SetTailorClothingMode(bool produceClothing)
    {
        if (!IsTailorWorkshop) return;
        if (produceClothing)
        {
            if (!TechManager.CheckRequirement("tailoring"))
            {
                InventoryHUD.ShowStatusMessage("Research Tailoring (Age II) to craft Clothing!", 2.4f);
                return;
            }
            inputResource = ResourceType.Wool;
            inputAmount = 2;
            outputResource = ResourceType.Clothing;
            outputAmount = 1;
            refineDurationSeconds = 8.5f;
        }
        else
        {
            inputResource = ResourceType.Leather;
            inputAmount = 2;
            outputResource = ResourceType.LeatherArmor;
            outputAmount = 1;
            refineDurationSeconds = 9.5f;
        }
        isRefiningActive = false;
        refiningProgress = 0f;
        OnProductionChanged?.Invoke();
    }

    private readonly Dictionary<RTSVillager, int> _spotAssignments = new Dictionary<RTSVillager, int>();
    private readonly Dictionary<ResourceType, int> _localInputStock = new Dictionary<ResourceType, int>();
    private readonly Dictionary<RTSVillager, KeyValuePair<ResourceType, int>> _incomingInputReservations = new Dictionary<RTSVillager, KeyValuePair<ResourceType, int>>();
    private float _sfxTimer;

    // IProductionWorkshop
    public Transform WorkshopTransform => transform;
    public string WorkshopName => string.IsNullOrEmpty(workshopDisplayName) ? gameObject.name : workshopDisplayName;
    public string RoleDescription => $"Transforms {inputAmount} {inputResource} into {outputAmount} {outputResource}.";
    public bool IsWorkshopActive => isActiveAndEnabled;
    public bool IsProducing => isRefiningActive;
    public int ActiveWorkerCount
    {
        get
        {
            PruneNullWorkers();
            return activeWorkers.Count;
        }
    }
    public int MaxWorkers => maxWorkers;
    public StorageNode OutputStorageNode => storageNode;
    public ToolType PreferredWorkTool => workTool;
    public int MinSourceStock { get => minSourceStock; set { minSourceStock = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public int MaxOutputStock { get => productionLimit; set { productionLimit = Mathf.Max(0, value); OnProductionChanged?.Invoke(); } }
    public ResourceType PrimaryInputResource => inputResource;
    public ResourceType PrimaryOutputResource => outputResource;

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

    public bool IsRefiningActive => isRefiningActive;
    public float RefiningProgress => refiningProgress;
    public float NormalizedProgress => refineDurationSeconds > 0.01f
        ? Mathf.Clamp01(refiningProgress / refineDurationSeconds)
        : 0f;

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

        int workingCount = CountWorkingWorkers(out float avgSkillMult);
        if (workingCount <= 0)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        if (!isRefiningActive)
        {
            if (IsAtProductionLimit || IsBelowMinSourceReserve)
            {
                return;
            }

            if (storageNode != null && !storageNode.HasSpaceFor(outputResource, outputAmount))
            {
                return;
            }

            if (GetLocalInputAmount(inputResource) < inputAmount)
            {
                if (_incomingInputReservations.Count == 0)
                {
                    string shopName = !string.IsNullOrEmpty(workshopDisplayName) ? workshopDisplayName : gameObject.name;
                    VillageToastHUD.Push(
                        "Workshop Out of Input",
                        $"{shopName} needs {inputResource} for {outputResource}.",
                        ToastCategory.Warning,
                        transform.position,
                        duration: 7f,
                        dedupeKey: $"ref_input_{GetEntityId()}",
                        dedupeCooldownSeconds: 45f);
                }
                return;
            }

            _localInputStock[inputResource] = Mathf.Max(0, GetLocalInputAmount(inputResource) - inputAmount);
            isRefiningActive = true;
            refiningProgress = 0f;
            OnProductionChanged?.Invoke();
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float levelMult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;
        float workerMult = 1f + Mathf.Max(0, workingCount - 1) * 0.55f;
        float rate = timeMult * levelMult * avgSkillMult * workerMult;

        float metalSlowdown = outputResource == ResourceType.IronIngot ? GamePacingProfile.Active.metalForgeSpeedMultiplier : 1f;
        refiningProgress += Time.deltaTime * rate * GamePacingProfile.Active.refiningSpeedMultiplier * metalSlowdown;

        _sfxTimer += Time.deltaTime;
        if (_sfxTimer >= 2.2f)
        {
            _sfxTimer = 0f;
            VillageAudioManager.PlaySfx(workSfx, transform.position, 0.5f);
        }

        if (refiningProgress >= Mathf.Max(0.5f, refineDurationSeconds))
        {
            CompleteBatch();
        }
    }

    public bool TryRegisterWorker(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 2.6f;
        lookTarget = transform.position;

        if (villager == null) return false;

        SyncCapacityFromLevel();
        PruneNullWorkers();

        if (!activeWorkers.Contains(villager))
        {
            if (activeWorkers.Count >= maxWorkers)
            {
                return false;
            }

            activeWorkers.Add(villager);
        }

        int spotIndex = AssignSpotIndex(villager);
        if (workerSpots != null && spotIndex >= 0 && spotIndex < workerSpots.Length && workerSpots[spotIndex] != null)
        {
            standPosition = workerSpots[spotIndex].position;
            lookTarget = transform.position;
        }
        else
        {
            float angle = (Mathf.PI * 2f / Mathf.Max(1, maxWorkers)) * Mathf.Max(0, spotIndex);
            standPosition = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.75f;
            lookTarget = transform.position;
        }

        return true;
    }

    public void UnregisterWorker(RTSVillager villager)
    {
        if (villager == null) return;
        activeWorkers.Remove(villager);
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

    public bool TryGetMissingRecipeInput(RTSVillager worker, out ResourceType missingType, out int missingAmount)
    {
        missingType = inputResource;
        missingAmount = 0;

        if (storageNode != null && !storageNode.HasSpaceFor(outputResource, outputAmount))
        {
            return false;
        }

        int have = GetLocalInputAmount(inputResource) + GetPendingIncomingInput(inputResource, worker);
        if (have < inputAmount)
        {
            missingType = inputResource;
            // Fetch up to 2 batches so workers make practical trips.
            missingAmount = Mathf.Max(1, inputAmount * 2 - have);
            return true;
        }

        return false;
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

    public string GetRecipeSummary()
    {
        return $"{inputAmount} {inputResource} -> {outputAmount} {outputResource}";
    }

    public string GetStatusSummary()
    {
        int working = CountWorkingWorkers(out _);
        if (isRefiningActive)
        {
            int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
            return working > 0
                ? $"Refining {outputResource}... {pct}%"
                : $"Paused ({outputResource} {pct}% — assign worker)";
        }

        for (int i = 0; i < activeWorkers.Count; i++)
        {
            RTSVillager v = activeWorkers[i];
            if (v != null && v.IsAlive &&
                (v.CurrentState == RTSVillager.VillagerState.WalkingToFetchInput ||
                 v.CurrentState == RTSVillager.VillagerState.ReturningWithInput))
            {
                int haveLocal = GetLocalInputAmount(inputResource);
                return $"Fetching {inputResource} ({haveLocal}/{inputAmount}) -> {outputResource}";
            }
        }

        if (ActiveWorkerCount <= 0)
        {
            return "Idle (Right-click with villager to assign)";
        }

        if (storageNode != null && !storageNode.HasSpaceFor(outputResource, outputAmount))
        {
            return $"Output buffer full! Haul {outputResource} to stockpile.";
        }

        int localIn = GetLocalInputAmount(inputResource);
        if (localIn < inputAmount)
        {
            return $"Needs {inputResource} ({localIn}/{inputAmount}) — waiting for fetch/supply";
        }

        return $"Preparing {outputResource}...";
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

    public void RestoreRefineryState(bool savedRefiningActive, float savedProgress)
    {
        isRefiningActive = savedRefiningActive;
        refiningProgress = Mathf.Clamp(savedProgress, 0f, Mathf.Max(0.5f, refineDurationSeconds));
        OnProductionChanged?.Invoke();
    }

    private void CompleteBatch()
    {
        isRefiningActive = false;
        refiningProgress = 0f;

        VillageAudioManager.PlaySfx(workSfx, transform.position, 0.72f);

        if (bufferInventory != null)
        {
            bufferInventory.Add(outputResource, outputAmount);
        }

        for (int i = 0; i < activeWorkers.Count; i++)
        {
            RTSVillager v = activeWorkers[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing && v.villagerSkills != null)
            {
                v.villagerSkills.AddXp(SkillType.Crafting, xpPerBatch);
            }
        }

        OnProductionChanged?.Invoke();
    }

    private int CountWorkingWorkers(out float averageSkillMultiplier)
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
        maxWorkers = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private int AssignSpotIndex(RTSVillager villager)
    {
        if (_spotAssignments.TryGetValue(villager, out int existing))
        {
            return existing;
        }

        int spotCount = workerSpots != null && workerSpots.Length > 0 ? workerSpots.Length : maxWorkers;
        for (int i = 0; i < spotCount; i++)
        {
            if (!_spotAssignments.ContainsValue(i))
            {
                _spotAssignments[villager] = i;
                return i;
            }
        }

        int fallback = Mathf.Max(0, activeWorkers.IndexOf(villager));
        _spotAssignments[villager] = fallback;
        return fallback;
    }

    private void PruneNullWorkers()
    {
        for (int i = activeWorkers.Count - 1; i >= 0; i--)
        {
            RTSVillager v = activeWorkers[i];
            if (v == null || !v.IsAlive)
            {
                if (v != null) _spotAssignments.Remove(v);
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
