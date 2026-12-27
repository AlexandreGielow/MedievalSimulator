using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reusable inventory component shared by village stockpiles and individual villagers.
/// Backed by a Dictionary<ResourceType, int> with Inspector-visible debug entries
/// and an event-driven OnInventoryChanged callback.
/// </summary>
public class Inventory : MonoBehaviour
{
    [Serializable]
    public struct ResourceEntry
    {
        public ResourceType type;
        public int amount;
    }

    [Header("Capacity (0 = Unlimited)")]
    [Min(0)]
    public int maxCapacity = 0;

    [Header("Inspector Debug View")]
    [SerializeField] private List<ResourceEntry> entries = new List<ResourceEntry>();

    private readonly Dictionary<ResourceType, int> _items = new Dictionary<ResourceType, int>();
    private bool _initialized;

    public event Action<ResourceType, int> OnInventoryChanged;

    public int TotalItems
    {
        get
        {
            EnsureInitialized();
            int total = 0;
            foreach (KeyValuePair<ResourceType, int> kvp in _items)
            {
                total += kvp.Value;
            }

            return total;
        }
    }

    public bool IsFull => maxCapacity > 0 && TotalItems >= maxCapacity;

    private void Awake()
    {
        EnsureInitialized();
    }

    public int Add(ResourceType type, int amount)
    {
        EnsureInitialized();
        if (amount <= 0)
        {
            return 0;
        }

        int amountToAdd = amount;
        if (maxCapacity > 0)
        {
            int remainingSpace = Mathf.Max(0, maxCapacity - TotalItems);
            amountToAdd = Mathf.Min(amount, remainingSpace);
            if (amountToAdd <= 0)
            {
                return 0;
            }
        }

        int current = GetAmount(type);
        int updated = current + amountToAdd;
        _items[type] = updated;

        SyncDebugEntries();
        OnInventoryChanged?.Invoke(type, updated);
        return amountToAdd;
    }

    public int Remove(ResourceType type, int amount)
    {
        EnsureInitialized();
        if (amount <= 0)
        {
            return 0;
        }

        int current = GetAmount(type);
        if (current <= 0)
        {
            return 0;
        }

        int amountToRemove = Mathf.Min(current, amount);
        int updated = current - amountToRemove;
        _items[type] = updated;

        SyncDebugEntries();
        OnInventoryChanged?.Invoke(type, updated);
        return amountToRemove;
    }

    public int GetAmount(ResourceType type)
    {
        EnsureInitialized();
        return _items.TryGetValue(type, out int count) ? count : 0;
    }

    public bool HasAmount(ResourceType type, int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        return GetAmount(type) >= amount;
    }

    public void Clear()
    {
        EnsureInitialized();

        List<ResourceType> modifiedTypes = new List<ResourceType>();
        foreach (KeyValuePair<ResourceType, int> kvp in _items)
        {
            if (kvp.Value != 0)
            {
                modifiedTypes.Add(kvp.Key);
            }
        }

        for (int i = 0; i < modifiedTypes.Count; i++)
        {
            _items[modifiedTypes[i]] = 0;
        }

        SyncDebugEntries();

        for (int i = 0; i < modifiedTypes.Count; i++)
        {
            OnInventoryChanged?.Invoke(modifiedTypes[i], 0);
        }
    }

    public void LoadEntries(List<ResourceEntryData> savedEntries)
    {
        EnsureInitialized();
        Clear();

        if (savedEntries == null)
        {
            return;
        }

        for (int i = 0; i < savedEntries.Count; i++)
        {
            if (savedEntries[i] != null && savedEntries[i].amount > 0)
            {
                Add(savedEntries[i].type, savedEntries[i].amount);
            }
        }
    }

    private void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _items.Clear();

        foreach (ResourceType type in Enum.GetValues(typeof(ResourceType)))
        {
            _items[type] = 0;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].amount > 0)
            {
                _items[entries[i].type] = entries[i].amount;
            }
        }

        SyncDebugEntries();
    }

    private void SyncDebugEntries()
    {
        entries.Clear();
        foreach (ResourceType type in Enum.GetValues(typeof(ResourceType)))
        {
            int count = _items.TryGetValue(type, out int val) ? val : 0;
            entries.Add(new ResourceEntry { type = type, amount = count });
        }
    }
}
