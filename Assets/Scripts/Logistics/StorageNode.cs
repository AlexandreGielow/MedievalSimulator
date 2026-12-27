using System;
using System.Text;
using UnityEngine;

public enum StorageRole
{
    ProducerBuffer,
    Deposit
}

/// <summary>
/// Logistics wrapper around an Inventory component defining whether a building
/// acts as a ProducerBuffer (awaiting pickup) or Deposit (long-term storage)
/// and which ResourceTypes it accepts.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class StorageNode : MonoBehaviour
{
    [Header("Logistics Role")]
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

    private void Awake()
    {
        if (inventory == null)
        {
            inventory = GetComponent<Inventory>();
        }
    }

    private void OnEnable()
    {
        if (inventory == null)
        {
            inventory = GetComponent<Inventory>();
        }

        LogisticsManager.RegisterNode(this);
    }

    private void OnDisable()
    {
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

    /// <summary>
    /// Returns true for a ProducerBuffer when its stock meets the pickup threshold
    /// (>= minPickupItems OR >= pickupFillRatio of maxCapacity).
    /// </summary>
    public bool NeedsPickup(out ResourceType type)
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
            int count = inventory.GetAmount(res);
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
    /// Returns true if this node currently holds at least 1 unit of any resource (preferring accepted types).
    /// </summary>
    public bool TryGetAnyStoredResource(out ResourceType type)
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
                if (inventory.GetAmount(acceptedResources[i]) > 0)
                {
                    type = acceptedResources[i];
                    return true;
                }
            }
        }

        foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
        {
            if (inventory.GetAmount(res) > 0)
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

        StringBuilder sb = new StringBuilder(32);
        for (int i = 0; i < acceptedResources.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(acceptedResources[i]);
        }

        return sb.ToString();
    }
}
