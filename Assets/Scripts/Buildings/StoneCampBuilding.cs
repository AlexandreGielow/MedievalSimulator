using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Worker slot & assignment manager for the Stone Camp building.
/// Allows citizens to be assigned/unassigned (via right-click or Manor Lords '+'/'-' buttons),
/// immediately dispatches them to mine the nearest Stone/Iron/Gold node around the camp,
/// and syncs cleanly across LAN Co-op via GameCommandDispatcher.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(StorageNode))]
public class StoneCampBuilding : MonoBehaviour
{
    [Header("References")]
    public EntityLevel entityLevel;
    public StorageNode storageNode;

    [Header("Miner Slots")]
    [Min(1)] public int maxMiners = 2;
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

    public HarvestableNode FindNearestMineralNode(float searchRadius = 60f)
    {
        IReadOnlyList<HarvestableNode> all = HarvestableNode.AllActiveNodes;
        HarvestableNode bestStone = null;
        float bestStoneSq = searchRadius * searchRadius;
        HarvestableNode bestAnyOre = null;
        float bestAnyOreSq = searchRadius * searchRadius;

        for (int i = 0; i < all.Count; i++)
        {
            HarvestableNode n = all[i];
            if (n == null || !n.CanHarvest) continue;
            bool isStone = n.resourceType == ResourceType.Stone;
            bool isOre = n.resourceType == ResourceType.Iron || n.resourceType == ResourceType.Gold;
            if (!isStone && !isOre) continue;

            float dSq = (n.transform.position - transform.position).sqrMagnitude;
            if (isStone && dSq < bestStoneSq)
            {
                bestStoneSq = dSq;
                bestStone = n;
            }
            else if (isOre && dSq < bestAnyOreSq)
            {
                bestAnyOreSq = dSq;
                bestAnyOre = n;
            }
        }

        return bestStone != null ? bestStone : bestAnyOre;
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
        if (n.Contains("stone camp") || n.Contains("stonecamp") || n.Contains("quarry"))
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
    }
}
