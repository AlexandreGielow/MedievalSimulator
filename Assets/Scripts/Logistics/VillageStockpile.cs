using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Village-wide resource pool aggregating the main Woodpile stockpile plus every registered
/// StorageNode (Woodcutter Lodge, Stone Camp, Granary, Sawpit / Smelter / Stonecutter output buffers, etc.),
/// so construction, upgrades, and activations can spend resources wherever they are stored
/// instead of requiring them to be hauled into the main Woodpile first.
/// </summary>
public static class VillageStockpile
{
    private static Inventory _mainInventory;
    private static readonly HashSet<Inventory> _visited = new HashSet<Inventory>();

    /// <summary>
    /// Resolves the village's primary stockpile Inventory:
    /// Town Center (KeepBuilding) first, then legacy Woodpile, then any registered Deposit StorageNode.
    /// </summary>
    public static Inventory ResolveMainInventory(Inventory hint = null)
    {
        if (hint != null) return hint;

        if (KeepBuilding.Instance != null)
        {
            Inventory keepInv = KeepBuilding.Instance.GetComponent<Inventory>();
            if (keepInv != null)
            {
                _mainInventory = keepInv;
                return _mainInventory;
            }
        }

        if (_mainInventory != null)
        {
            return _mainInventory;
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            _mainInventory = wp.GetComponent<Inventory>();
            if (_mainInventory != null) return _mainInventory;
        }

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                StorageNode n = nodes[i];
                if (n != null && n.isActiveAndEnabled && n.role == StorageRole.Deposit && n.inventory != null)
                {
                    return n.inventory;
                }
            }
        }

        return null;
    }

    public static void SetMainInventory(Inventory inv)
    {
        _mainInventory = inv;
    }

    private static Inventory ResolveMain(Inventory hint)
    {
        return ResolveMainInventory(hint);
    }

    public static int GetTotal(ResourceType type, Inventory mainHint = null)
    {
        Inventory main = ResolveMain(mainHint);
        _visited.Clear();
        int total = 0;

        if (main != null && _visited.Add(main))
        {
            total += main.GetAmount(type);
        }

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                StorageNode n = nodes[i];
                if (n == null || !n.isActiveAndEnabled || n.inventory == null) continue;
                if (!_visited.Add(n.inventory)) continue;
                total += n.inventory.GetAmount(type);
            }
        }

        return total;
    }

    public static bool Has(ResourceType type, int amount, Inventory mainHint = null)
    {
        return amount <= 0 || GetTotal(type, mainHint) >= amount;
    }

    /// <summary>
    /// Removes up to 'amount' of a resource: main Woodpile first, then Deposit nodes, then ProducerBuffers.
    /// Returns the amount actually removed.
    /// </summary>
    public static int Remove(ResourceType type, int amount, Inventory mainHint = null)
    {
        if (amount <= 0) return 0;

        Inventory main = ResolveMain(mainHint);
        int remaining = amount;
        _visited.Clear();

        if (main != null && _visited.Add(main))
        {
            remaining -= main.Remove(type, Mathf.Min(remaining, main.GetAmount(type)));
        }

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null && remaining > 0)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int pass = 0; pass < 2 && remaining > 0; pass++)
            {
                StorageRole role = pass == 0 ? StorageRole.Deposit : StorageRole.ProducerBuffer;
                for (int i = 0; i < nodes.Count && remaining > 0; i++)
                {
                    StorageNode n = nodes[i];
                    if (n == null || !n.isActiveAndEnabled || n.role != role || n.inventory == null) continue;
                    if (!_visited.Add(n.inventory)) continue;

                    int have = n.inventory.GetAmount(type);
                    if (have <= 0) continue;
                    remaining -= n.inventory.Remove(type, Mathf.Min(remaining, have));
                }
            }
        }

        return amount - Mathf.Max(0, remaining);
    }
}
