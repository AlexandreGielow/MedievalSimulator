using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Cattle / Sheep Pasture building that produces Meat, Leather, and Wool into its local
/// StorageNode ProducerBuffer ONLY when at least 1 Herder worker is assigned (via '-' / '+'
/// Manor Lords worker selector or right-click). Scales with EntityLevel & slows in Winter.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class LivestockPastureBuilding : MonoBehaviour
{
    public static readonly List<LivestockPastureBuilding> ActivePastures = new List<LivestockPastureBuilding>(16);

    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    [Header("Production Settings")]
    [Min(2f)] public float meatCycleSeconds = 20f;
    [Min(1)] public int meatPerCycle = 2;
    [Min(1)] public int woolPerCycle = 2;

    [Header("Herder Worker Slots")]
    [Min(1)] public int maxWorkers = 2;
    public List<RTSVillager> activeWorkers = new List<RTSVillager>();

    [Header("Runtime State")]
    [SerializeField] private float productionProgress;

    public float NormalizedProgress => Mathf.Clamp01(productionProgress / Mathf.Max(1f, meatCycleSeconds));
    public int ActiveWorkerCount { get { PruneNullWorkers(); return activeWorkers.Count; } }

    public event Action OnPastureStateChanged;

    private void Awake()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (bufferInventory == null) bufferInventory = GetComponent<Inventory>();
        if (storageNode == null) storageNode = GetComponent<StorageNode>();
        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        if (!ActivePastures.Contains(this)) ActivePastures.Add(this);
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }
        SyncCapacityFromLevel();
    }

    private void OnDisable()
    {
        ActivePastures.Remove(this);
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    public bool TryRegisterWorker(RTSVillager villager)
    {
        if (villager == null || !villager.IsAlive) return false;
        SyncCapacityFromLevel();
        PruneNullWorkers();

        if (!activeWorkers.Contains(villager))
        {
            if (activeWorkers.Count >= maxWorkers) return false;
            activeWorkers.Add(villager);
        }

        SaveableEntity se = GetComponent<SaveableEntity>();
        if (se != null)
        {
            se.EnsureId();
            villager.assignedWorkplaceId = se.Id;
        }

        Vector3 standPos = transform.position + transform.forward * 2.4f;
        standPos.y = TerrainUtility.SampleHeight(standPos);
        villager.CommandMoveTo(standPos);
        OnPastureStateChanged?.Invoke();
        return true;
    }

    public bool TryReleaseOneWorker()
    {
        PruneNullWorkers();
        if (activeWorkers.Count == 0) return false;
        RTSVillager v = activeWorkers[activeWorkers.Count - 1];
        activeWorkers.RemoveAt(activeWorkers.Count - 1);
        if (v != null)
        {
            SaveableEntity se = GetComponent<SaveableEntity>();
            if (se != null && v.assignedWorkplaceId == se.Id) v.assignedWorkplaceId = string.Empty;
            if (v.IsAlive) v.ReleaseFromWorkplaceToIdle();
        }
        OnPastureStateChanged?.Invoke();
        return true;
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

    public string GetStatusSummary()
    {
        if (ActiveWorkerCount <= 0) return "No Worker Assigned (Paused)";
        if (storageNode != null && !storageNode.HasSpaceFor(ResourceType.Meat, 1) && !storageNode.HasSpaceFor(ResourceType.Wool, 1))
        {
            return "Buffer full (waiting for Hauler)";
        }
        int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
        return $"Tending herd ({pct}%) -> Meat, Leather, Wool";
    }

    private void Update()
    {
        PruneNullWorkers();
        if (activeWorkers.Count <= 0) return;

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;
        if (storageNode != null && !storageNode.HasSpaceFor(ResourceType.Meat, 1) && !storageNode.HasSpaceFor(ResourceType.Wool, 1)) return;

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float seasonMult = (tm != null && tm.IsWinter) ? 0.65f : 1.0f;
        float lvlMult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;
        float workerMult = 1f + Mathf.Max(0, activeWorkers.Count - 1) * 0.50f;

        productionProgress += Time.deltaTime * timeMult * seasonMult * lvlMult * workerMult * GamePacingProfile.Active.refiningSpeedMultiplier;
        if (productionProgress >= Mathf.Max(1f, meatCycleSeconds))
        {
            productionProgress -= Mathf.Max(1f, meatCycleSeconds);
            if (bufferInventory != null)
            {
                bufferInventory.Add(ResourceType.Meat, meatPerCycle);
                bufferInventory.Add(ResourceType.Leather, 1);
                bufferInventory.Add(ResourceType.Wool, woolPerCycle);
            }
        }
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
        OnPastureStateChanged?.Invoke();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? Mathf.Max(1, entityLevel.level) : 1;
        maxWorkers = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private void PruneNullWorkers()
    {
        for (int i = activeWorkers.Count - 1; i >= 0; i--)
        {
            if (activeWorkers[i] == null || !activeWorkers[i].IsAlive)
            {
                activeWorkers.RemoveAt(i);
            }
        }
    }
}
