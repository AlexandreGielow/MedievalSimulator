using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Fisherman's Hut placed along a pond or river bank.
/// Assignable villager Fishermen stand at the wooden jetty/bank, fish on a
/// TimeManager-driven cycle (slowing down slightly in Winter), earn SkillType.Farming XP,
/// and deposit fresh Fish (ResourceType.Food) into the hut's StorageNode ProducerBuffer
/// for LogisticsManager / Dedicated Haulers while unlocking Fish as a 4th Food Variety source.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class FishermanHutBuilding : MonoBehaviour
{
    public static readonly List<FishermanHutBuilding> ActiveHuts = new List<FishermanHutBuilding>(8);

    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    [Header("Fishing Cycle")]
    [Min(2f)] public float catchDurationSeconds = 18f;
    [Min(1)] public int fishPerCycle = 2;
    [Range(0.25f, 1f)] public float winterSpeedMultiplier = 0.65f;
    [Min(1)] public int xpPerCatch = 10;

    [Header("Fisherman Slots")]
    [Min(1)] public int maxFishermen = 2;
    public Transform[] fishingSpots;
    public List<RTSVillager> activeFishermen = new List<RTSVillager>();

    [Header("Runtime State")]
    [SerializeField] private float fishingProgress;

    private readonly Dictionary<RTSVillager, int> _spotAssignments = new Dictionary<RTSVillager, int>();

    public float FishingProgress => fishingProgress;
    public float NormalizedProgress => catchDurationSeconds > 0.01f
        ? Mathf.Clamp01(fishingProgress / catchDurationSeconds)
        : 0f;

    public int ActiveFishermanCount
    {
        get
        {
            PruneNullFishermen();
            return activeFishermen.Count;
        }
    }

    public bool IsActivelyFishing => CountWorkingFishermen(out _) > 0 && HasOutputRoom();

    public event Action OnFishingChanged;

    private void Awake()
    {
        ResolveReferences();
        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (!ActiveHuts.Contains(this))
        {
            ActiveHuts.Add(this);
        }

        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }

        SyncCapacityFromLevel();
    }

    private void OnDisable()
    {
        ActiveHuts.Remove(this);
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    private void Update()
    {
        PruneNullFishermen();

        int workingCount = CountWorkingFishermen(out float avgSkillMult);
        if (workingCount <= 0)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        if (!HasOutputRoom())
        {
            return;
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float seasonMult = (tm != null && tm.IsWinter) ? winterSpeedMultiplier : 1f;
        float levelMult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;
        float workerMult = 1f + Mathf.Max(0, workingCount - 1) * 0.55f;

        fishingProgress += Time.deltaTime * timeMult * seasonMult * levelMult * avgSkillMult * workerMult;

        if (fishingProgress >= Mathf.Max(0.5f, catchDurationSeconds))
        {
            CompleteCatch();
        }
    }

    public bool TryRegisterFisherman(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 2.5f;
        lookTarget = transform.position + transform.forward * 6.0f;

        if (villager == null) return false;

        SyncCapacityFromLevel();
        PruneNullFishermen();

        if (!activeFishermen.Contains(villager))
        {
            if (activeFishermen.Count >= maxFishermen)
            {
                return false;
            }

            activeFishermen.Add(villager);
        }

        int spotIndex = AssignSpotIndex(villager);
        if (fishingSpots != null && spotIndex >= 0 && spotIndex < fishingSpots.Length && fishingSpots[spotIndex] != null)
        {
            standPosition = fishingSpots[spotIndex].position;
            lookTarget = standPosition + transform.forward * 4.5f;
        }
        else
        {
            float lateral = (spotIndex % 2 == 0 ? -0.9f : 0.9f);
            standPosition = transform.position + transform.forward * 2.3f + transform.right * lateral;
            lookTarget = standPosition + transform.forward * 4.5f;
        }

        return true;
    }

    public void UnregisterFisherman(RTSVillager villager)
    {
        if (villager == null) return;
        activeFishermen.Remove(villager);
        _spotAssignments.Remove(villager);
    }

    public void RestoreFishingState(float savedProgress)
    {
        fishingProgress = Mathf.Clamp(savedProgress, 0f, Mathf.Max(0.5f, catchDurationSeconds));
        OnFishingChanged?.Invoke();
    }

    public string GetAssignedFishermenLabel()
    {
        PruneNullFishermen();
        if (activeFishermen.Count == 0) return "None";
        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < activeFishermen.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(activeFishermen[i].name);
        }
        return sb.ToString();
    }

    public string GetStatusSummary()
    {
        if (ActiveFishermanCount <= 0)
        {
            return "Idle (Right-click with villager to assign Fisherman)";
        }

        if (!HasOutputRoom())
        {
            return "Fish barrels full! Haul Food to Granary/Stockpile.";
        }

        int working = CountWorkingFishermen(out _);
        int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
        bool isWinter = TimeManager.Instance != null && TimeManager.Instance.IsWinter;
        string winterTag = isWinter ? " (Winter -35%)" : string.Empty;

        return working > 0
            ? $"Fishing... {pct}%{winterTag}"
            : $"Heading to dock... ({pct}%)";
    }

    private void CompleteCatch()
    {
        fishingProgress = 0f;

        if (bufferInventory != null)
        {
            int space = storageNode != null ? storageNode.GetRemainingCapacity(ResourceType.Food) : fishPerCycle;
            int toAdd = Mathf.Min(fishPerCycle, Mathf.Max(0, space));
            if (toAdd > 0)
            {
                bufferInventory.Add(ResourceType.Food, toAdd);
            }
        }

        for (int i = 0; i < activeFishermen.Count; i++)
        {
            RTSVillager v = activeFishermen[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Fishing && v.villagerSkills != null)
            {
                v.villagerSkills.AddXp(SkillType.Farming, xpPerCatch);
            }
        }

        OnFishingChanged?.Invoke();
    }

    private bool HasOutputRoom()
    {
        return storageNode == null || storageNode.HasSpaceFor(ResourceType.Food, 1);
    }

    private int CountWorkingFishermen(out float averageSkillMultiplier)
    {
        int count = 0;
        float sum = 0f;

        for (int i = 0; i < activeFishermen.Count; i++)
        {
            RTSVillager v = activeFishermen[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Fishing)
            {
                count++;
                sum += v.villagerSkills != null ? v.villagerSkills.GetEfficiencyMultiplier(SkillType.Farming) : 1f;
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
        maxFishermen = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private int AssignSpotIndex(RTSVillager villager)
    {
        if (_spotAssignments.TryGetValue(villager, out int existing))
        {
            return existing;
        }

        int spotCount = fishingSpots != null && fishingSpots.Length > 0 ? fishingSpots.Length : maxFishermen;
        for (int i = 0; i < spotCount; i++)
        {
            if (!_spotAssignments.ContainsValue(i))
            {
                _spotAssignments[villager] = i;
                return i;
            }
        }

        int fallback = Mathf.Max(0, activeFishermen.IndexOf(villager));
        _spotAssignments[villager] = fallback;
        return fallback;
    }

    private void PruneNullFishermen()
    {
        for (int i = activeFishermen.Count - 1; i >= 0; i--)
        {
            RTSVillager v = activeFishermen[i];
            if (v == null || !v.IsAlive)
            {
                if (v != null) _spotAssignments.Remove(v);
                activeFishermen.RemoveAt(i);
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
