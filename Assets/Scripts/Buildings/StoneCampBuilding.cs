using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Worker slot & assignment manager for the Mining Camp building (formerly Stone Camp).
/// Allows citizens to be assigned/unassigned (via right-click or Manor Lords '+'/'-' buttons),
/// dispatches them to mine Stone, Iron Ore, and Gold Ore nodes around the camp (with optional
/// resource filter), and syncs cleanly across LAN Co-op via GameCommandDispatcher.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(StorageNode))]
public class StoneCampBuilding : MonoBehaviour
{
    public enum MiningTargetMode
    {
        Any = 0,
        Stone = 1,
        Iron = 2,
        Gold = 3
    }

    [Header("References")]
    public EntityLevel entityLevel;
    public StorageNode storageNode;

    [Header("Miner Slots & Target")]
    [Min(1)] public int maxMiners = 2;
    public MiningTargetMode targetMode = MiningTargetMode.Any;
    public List<RTSVillager> activeMiners = new List<RTSVillager>();

    public int ActiveMinerCount
    {
        get
        {
            PruneNullMiners();
            return activeMiners.Count;
        }
    }

    public event Action OnStoneCampStateChanged;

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

    public bool TryRegisterMiner(RTSVillager villager)
    {
        if (villager == null || !villager.IsAlive) return false;
        ResolveReferences();
        SyncCapacityFromLevel();
        PruneNullMiners();

        if (!activeMiners.Contains(villager))
        {
            if (activeMiners.Count >= maxMiners) return false;
            activeMiners.Add(villager);
        }

        SaveableEntity se = GetComponent<SaveableEntity>();
        if (se != null)
        {
            se.EnsureId();
            villager.assignedWorkplaceId = se.Id;
        }

        OnStoneCampStateChanged?.Invoke();
        return true;
    }

    public bool TryReleaseOneMiner()
    {
        PruneNullMiners();
        if (activeMiners.Count == 0) return false;
        RTSVillager v = activeMiners[activeMiners.Count - 1];
        activeMiners.RemoveAt(activeMiners.Count - 1);
        if (v != null)
        {
            SaveableEntity se = GetComponent<SaveableEntity>();
            if (se != null && v.assignedWorkplaceId == se.Id)
            {
                v.assignedWorkplaceId = string.Empty;
            }
            if (v.IsAlive) v.ReleaseFromWorkplaceToIdle();
        }
        OnStoneCampStateChanged?.Invoke();
        return true;
    }

    public void CycleTargetMode()
    {
        int next = ((int)targetMode + 1) % 4;
        targetMode = (MiningTargetMode)next;
        RedispatchActiveMiners();
        OnStoneCampStateChanged?.Invoke();
    }

    public string GetTargetModeLabel()
    {
        switch (targetMode)
        {
            case MiningTargetMode.Stone: return "Stone Only";
            case MiningTargetMode.Iron:  return "Iron Ore Only";
            case MiningTargetMode.Gold:  return "Gold Ore Only";
            default:                     return "All (Stone / Iron / Gold)";
        }
    }

    public void RedispatchActiveMiners()
    {
        PruneNullMiners();
        HarvestableNode node = FindNearestMineralNode();
        if (node == null) return;

        for (int i = 0; i < activeMiners.Count; i++)
        {
            RTSVillager v = activeMiners[i];
            if (v != null && v.IsAlive)
            {
                v.CommandGather(node);
            }
        }
    }

    public HarvestableNode FindNearestMineralNode(float searchRadius = 70f)
    {
        IReadOnlyList<HarvestableNode> all = HarvestableNode.AllActiveNodes;
        HarvestableNode best = null;
        float bestSq = searchRadius * searchRadius;

        for (int i = 0; i < all.Count; i++)
        {
            HarvestableNode n = all[i];
            if (n == null || !n.CanHarvest) continue;

            bool matches;
            switch (targetMode)
            {
                case MiningTargetMode.Stone:
                    matches = n.resourceType == ResourceType.Stone;
                    break;
                case MiningTargetMode.Iron:
                    matches = n.resourceType == ResourceType.Iron;
                    break;
                case MiningTargetMode.Gold:
                    matches = n.resourceType == ResourceType.Gold;
                    break;
                default:
                    matches = n.resourceType == ResourceType.Stone
                           || n.resourceType == ResourceType.Iron
                           || n.resourceType == ResourceType.Gold;
                    break;
            }

            if (!matches) continue;

            float dSq = (n.transform.position - transform.position).sqrMagnitude;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = n;
            }
        }

        return best;
    }

    public string GetAssignedMinersLabel()
    {
        PruneNullMiners();
        if (activeMiners.Count == 0) return "None";
        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < activeMiners.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(activeMiners[i].name);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Auto-resolves or attaches StoneCampBuilding to any Stone Camp landmark so both
    /// newly built and pre-existing Stone Camps support miner assignment seamlessly.
    /// </summary>
    public static StoneCampBuilding ResolveOrAttach(GameObject target)
    {
        if (target == null) return null;
        StoneCampBuilding existing = target.GetComponentInParent<StoneCampBuilding>();
        if (existing != null) return existing;

        LandmarkInfo lm = target.GetComponentInParent<LandmarkInfo>();
        if (lm == null) return null;
        if (lm.GetComponent<ConstructionSite>() != null && !lm.GetComponent<ConstructionSite>().IsComplete) return null;
        if (lm.GetComponent<RefineryProduction>() != null || lm.GetComponent<MiningPitBuilding>() != null) return null;

        string n = (lm.buildingDefinitionName + " " + lm.displayName + " " + lm.gameObject.name).ToLowerInvariant();
        if (n.Contains("mining camp") || n.Contains("miningcamp") || n.Contains("stone camp") || n.Contains("stonecamp") || n.Contains("quarry"))
        {
            return lm.gameObject.AddComponent<StoneCampBuilding>();
        }

        return null;
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
        OnStoneCampStateChanged?.Invoke();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? Mathf.Max(1, entityLevel.level) : 1;
        maxMiners = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private void PruneNullMiners()
    {
        for (int i = activeMiners.Count - 1; i >= 0; i--)
        {
            if (activeMiners[i] == null || !activeMiners[i].IsAlive)
            {
                activeMiners.RemoveAt(i);
            }
        }
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (storageNode == null) storageNode = GetComponent<StorageNode>();

        LandmarkInfo lm = GetComponent<LandmarkInfo>();
        if (lm != null && string.Equals(lm.displayName, "Stone Camp", StringComparison.OrdinalIgnoreCase))
        {
            lm.displayName = "Mining Camp";
        }
    }
}
