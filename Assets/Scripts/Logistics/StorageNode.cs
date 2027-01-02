using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum StorageRole
{
    ProducerBuffer,
    Deposit
}

/// <summary>
/// Logistics wrapper around an Inventory component defining whether a building
/// acts as a ProducerBuffer (awaiting pickup) or Deposit (long-term storage),
/// which ResourceTypes it accepts, in-flight anti-double-fetch reservations,
/// and dedicated Storage Hauler worker slots (for Deposit buildings).
/// </summary>
[RequireComponent(typeof(Inventory))]
public class StorageNode : MonoBehaviour, IResourceStorage
{
    private struct ReservationEntry
    {
        public ResourceType type;
        public int amount;
    }

    [Header("Logistics Role")]
    public int factionId = FactionUtility.Player1FactionId;
    public StorageRole role = StorageRole.Deposit;
    public ResourceType[] acceptedResources = new ResourceType[] { ResourceType.Wood };

    [Header("References")]
    public Inventory inventory;

    [Header("Producer Pickup Threshold")]
    [Min(1)] public int minPickupItems = 2;
    [Range(0.1f, 1f)] public float pickupFillRatio = 0.5f;

    [Header("Handcart Hauling")]
    public bool supportsHandcartHauling = true;
    [Min(0)] public int handcartBonusCapacity = 4;

    [Header("Dedicated Storage Haulers (Deposits)")]
    [Min(1)] public int maxAssignedHaulers = 2;
    public List<RTSVillager> assignedHaulers = new List<RTSVillager>();

    private readonly Dictionary<RTSVillager, ReservationEntry> _outgoingReservations = new Dictionary<RTSVillager, ReservationEntry>();
    private readonly Dictionary<RTSVillager, ReservationEntry> _incomingReservations = new Dictionary<RTSVillager, ReservationEntry>();

    public int AssignedHaulerCount
    {
        get
        {
            PruneNullHaulers();
            return assignedHaulers.Count;
        }
    }

    // IResourceStorage implementation for physical raider looting
    public Transform StorageTransform => transform;
    public string StorageName
    {
        get
        {
            LandmarkInfo lm = GetComponent<LandmarkInfo>();
            return lm != null ? lm.DisplayName : gameObject.name;
        }
    }

    public bool HasStealableResources => inventory != null && inventory.TotalItems > 0;

    public bool TrySteal(ResourceType type, int maxAmount, out int stolenAmount)
    {
        stolenAmount = 0;
        if (inventory == null || maxAmount <= 0) return false;
        int available = inventory.GetAmount(type);
        if (available <= 0) return false;
        stolenAmount = inventory.Remove(type, Mathf.Min(maxAmount, available));
        return stolenAmount > 0;
    }

    public bool TryStealBestResource(int maxAmount, out ResourceType stolenType, out int stolenAmount)
    {
        stolenType = ResourceType.Food;
        stolenAmount = 0;
        if (inventory == null || maxAmount <= 0 || inventory.TotalItems <= 0) return false;

        // Prioritize each building's signature resource:
        // Granary -> Food/Bread/Meat; Trading Post / Keep -> Gold first; Storage House -> Wood/Stone/Iron/Planks.
        string lowerName = StorageName.ToLowerInvariant();
        ResourceType[] priority;
        if (lowerName.Contains("granary"))
        {
            priority = new[] { ResourceType.Food, ResourceType.Bread, ResourceType.Meat, ResourceType.Eggs };
        }
        else if (lowerName.Contains("trading") || GetComponent<KeepBuilding>() != null)
        {
            priority = new[] { ResourceType.Gold, ResourceType.Food, ResourceType.Wood, ResourceType.Stone, ResourceType.Iron, ResourceType.Planks };
        }
        else
        {
            priority = new[] { ResourceType.Wood, ResourceType.Stone, ResourceType.Iron, ResourceType.Planks, ResourceType.CutStone, ResourceType.IronIngot, ResourceType.Food, ResourceType.Gold };
        }

        for (int i = 0; i < priority.Length; i++)
        {
            if (TrySteal(priority[i], maxAmount, out stolenAmount))
            {
                stolenType = priority[i];
                return true;
            }
        }

        // Fallback: steal whichever resource type has the largest stack in this building.
        ResourceType[] allTypes = (ResourceType[])Enum.GetValues(typeof(ResourceType));
        ResourceType bestType = ResourceType.Wood;
        int bestHave = 0;
        for (int i = 0; i < allTypes.Length; i++)
        {
            int have = inventory.GetAmount(allTypes[i]);
            if (have > bestHave)
            {
                bestHave = have;
                bestType = allTypes[i];
            }
        }

        if (bestHave > 0 && TrySteal(bestType, maxAmount, out stolenAmount))
        {
            stolenType = bestType;
            return true;
        }

        return false;
    }

    private void Awake()
    {
        if (inventory == null)
        {
            inventory = GetComponent<Inventory>();
        }
        SyncHaulerCapacityFromLevel();
    }

    private void OnEnable()
    {
        if (inventory == null)
        {
            inventory = GetComponent<Inventory>();
        }

        SyncHaulerCapacityFromLevel();
        LogisticsManager.RegisterNode(this);
    }

    private void OnDisable()
    {
        _outgoingReservations.Clear();
        _incomingReservations.Clear();
        LogisticsManager.UnregisterNode(this);
    }

    public bool Accepts(ResourceType type)
    {
        if (acceptedResources == null || acceptedResources.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < acceptedResources.Length; i++)
        {
            if (acceptedResources[i] == type)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasSpaceFor(ResourceType type, int amount = 1)
    {
        if (inventory == null || amount <= 0 || !Accepts(type))
        {
            return false;
        }

        if (inventory.maxCapacity <= 0)
        {
            return true;
        }

        return inventory.TotalItems + amount <= inventory.maxCapacity;
    }

    public int GetRemainingCapacity(ResourceType type)
    {
        if (inventory == null || !Accepts(type))
        {
            return 0;
        }

        if (inventory.maxCapacity <= 0)
        {
            return int.MaxValue;
        }

        return Mathf.Max(0, inventory.maxCapacity - inventory.TotalItems);
    }

    // --- In-Flight Reservation Tracking (Anti-Double-Fetch / Anti-Deadlock) ---

    public int GetAvailableForPickup(ResourceType type, RTSVillager excludeWorker = null)
    {
        if (inventory == null) return 0;
        PruneDeadReservations(_outgoingReservations);

        int stored = inventory.GetAmount(type);
        int reserved = 0;
        foreach (KeyValuePair<RTSVillager, ReservationEntry> kvp in _outgoingReservations)
        {
            if (kvp.Key != excludeWorker && kvp.Value.type == type)
            {
                reserved += kvp.Value.amount;
            }
        }

        return Mathf.Max(0, stored - reserved);
    }

    public int GetAvailableSpace(ResourceType type, RTSVillager excludeWorker = null)
    {
        if (inventory == null || !Accepts(type)) return 0;
        if (inventory.maxCapacity <= 0) return int.MaxValue;

        PruneDeadReservations(_incomingReservations);

        int incomingTotal = 0;
        foreach (KeyValuePair<RTSVillager, ReservationEntry> kvp in _incomingReservations)
        {
            if (kvp.Key != excludeWorker)
            {
                incomingTotal += kvp.Value.amount;
            }
        }

        return Mathf.Max(0, inventory.maxCapacity - inventory.TotalItems - incomingTotal);
    }

    public int ReserveOutgoing(RTSVillager worker, ResourceType type, int desiredAmount)
    {
        if (worker == null || desiredAmount <= 0) return 0;
        int avail = GetAvailableForPickup(type, worker);
        int granted = Mathf.Min(avail, desiredAmount);
        if (granted <= 0)
        {
            _outgoingReservations.Remove(worker);
            return 0;
        }

        _outgoingReservations[worker] = new ReservationEntry { type = type, amount = granted };
        return granted;
    }

    public int ReserveIncoming(RTSVillager worker, ResourceType type, int desiredAmount)
    {
        if (worker == null || desiredAmount <= 0 || !Accepts(type)) return 0;
        int availSpace = GetAvailableSpace(type, worker);
        int granted = Mathf.Min(availSpace, desiredAmount);
        if (granted <= 0)
        {
            _incomingReservations.Remove(worker);
            return 0;
        }

        _incomingReservations[worker] = new ReservationEntry { type = type, amount = granted };
        return granted;
    }

    public void ReleaseReservationsFor(RTSVillager worker)
    {
        if (worker == null) return;
        _outgoingReservations.Remove(worker);
        _incomingReservations.Remove(worker);
    }

    // --- Dedicated Storage Hauler Worker Slots ---

    public bool TryRegisterHauler(RTSVillager villager)
    {
        if (villager == null || !villager.IsAlive || role != StorageRole.Deposit)
        {
            return false;
        }

        SyncHaulerCapacityFromLevel();
        PruneNullHaulers();

        if (assignedHaulers.Contains(villager))
        {
            return true;
        }

        if (assignedHaulers.Count >= maxAssignedHaulers)
        {
            return false;
        }

        assignedHaulers.Add(villager);
        return true;
    }

    public void UnregisterHauler(RTSVillager villager)
    {
        if (villager != null)
        {
            assignedHaulers.Remove(villager);
        }
    }

    public string GetAssignedHaulersLabel()
    {
        PruneNullHaulers();
        if (assignedHaulers.Count == 0) return "None";

        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < assignedHaulers.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(assignedHaulers[i].name);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Returns true for a ProducerBuffer when its unreserved stock meets the pickup threshold
    /// (>= minPickupItems OR >= pickupFillRatio of maxCapacity).
    /// </summary>
    public bool NeedsPickup(out ResourceType type, RTSVillager excludeWorker = null)
    {
        type = ResourceType.Wood;

        if (role != StorageRole.ProducerBuffer || inventory == null)
        {
            return false;
        }

        ResourceType bestType = ResourceType.Wood;
        int bestAmount = 0;

        foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
        {
            int count = GetAvailableForPickup(res, excludeWorker);
            if (count <= 0)
            {
                continue;
            }

            bool meetsCount = count >= minPickupItems;
            bool meetsRatio = inventory.maxCapacity > 0 && ((float)count / inventory.maxCapacity) >= pickupFillRatio;

            if ((meetsCount || meetsRatio) && count > bestAmount)
            {
                bestAmount = count;
                bestType = res;
            }
        }

        if (bestAmount > 0)
        {
            type = bestType;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Returns true if this node currently holds at least 1 unreserved unit of any resource (preferring accepted types).
    /// </summary>
    public bool TryGetAnyStoredResource(out ResourceType type, RTSVillager excludeWorker = null)
    {
        type = ResourceType.Wood;
        if (inventory == null)
        {
            return false;
        }

        if (acceptedResources != null)
        {
            for (int i = 0; i < acceptedResources.Length; i++)
            {
                if (GetAvailableForPickup(acceptedResources[i], excludeWorker) > 0)
                {
                    type = acceptedResources[i];
                    return true;
                }
            }
        }

        foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
        {
            if (GetAvailableForPickup(res, excludeWorker) > 0)
            {
                type = res;
                return true;
            }
        }

        return false;
    }

    public string GetRoleLabel()
    {
        return role == StorageRole.ProducerBuffer ? "Producer Buffer" : "Deposit";
    }

    public string GetAcceptedResourcesLabel()
    {
        if (acceptedResources == null || acceptedResources.Length == 0)
        {
            return "None";
        }

        if (acceptedResources.Length >= 8)
        {
            return "All Village Resources";
        }

        int showCount = Mathf.Min(acceptedResources.Length, 4);
        StringBuilder sb = new StringBuilder(48);
        for (int i = 0; i < showCount; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(acceptedResources[i]);
        }

        if (acceptedResources.Length > showCount)
        {
            sb.Append(" (+").Append(acceptedResources.Length - showCount).Append(" more)");
        }

        return sb.ToString();
    }

    private void SyncHaulerCapacityFromLevel()
    {
        EntityLevel lvl = GetComponent<EntityLevel>();
        if (lvl != null)
        {
            maxAssignedHaulers = Mathf.Clamp(lvl.level + 1, 2, 4);
        }
    }

    private void PruneNullHaulers()
    {
        for (int i = assignedHaulers.Count - 1; i >= 0; i--)
        {
            if (assignedHaulers[i] == null || !assignedHaulers[i].IsAlive)
            {
                assignedHaulers.RemoveAt(i);
            }
        }
    }

    private static void PruneDeadReservations(Dictionary<RTSVillager, ReservationEntry> map)
    {
        if (map.Count == 0) return;
        List<RTSVillager> stale = null;
        foreach (KeyValuePair<RTSVillager, ReservationEntry> kvp in map)
        {
            if (kvp.Key == null || !kvp.Key.IsAlive)
            {
                if (stale == null) stale = new List<RTSVillager>(2);
                stale.Add(kvp.Key);
            }
        }

        if (stale != null)
        {
            for (int i = 0; i < stale.Count; i++)
            {
                map.Remove(stale[i]);
            }
        }
    }
}
