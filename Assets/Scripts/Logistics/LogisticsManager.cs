using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Scene-level logistics coordinator tracking all active StorageNodes and
/// matching ProducerBuffers needing pickup to the nearest valid Deposit.
/// </summary>
public class LogisticsManager : MonoBehaviour
{
    private static readonly List<StorageNode> RegisteredNodesList = new List<StorageNode>();

    public static LogisticsManager Instance { get; private set; }

    public IReadOnlyList<StorageNode> RegisteredNodes => RegisteredNodesList;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public static void RegisterNode(StorageNode node)
    {
        if (node != null && !RegisteredNodesList.Contains(node))
        {
            RegisteredNodesList.Add(node);
        }
    }

    public static void UnregisterNode(StorageNode node)
    {
        if (node != null)
        {
            RegisteredNodesList.Remove(node);
        }
    }

    /// <summary>
    /// Finds the nearest active Deposit node that accepts the given ResourceType and has remaining capacity.
    /// </summary>
    public bool TryFindBestDeposit(ResourceType type, Vector3 fromPosition, out StorageNode deposit)
    {
        return TryFindBestStorage(type, fromPosition, allowProducerBuffers: false, out deposit);
    }

    /// <summary>
    /// Finds the nearest active StorageNode (ProducerBuffer like Woodcutter/Stone Camp OR Deposit like Woodpile/Granary)
    /// that accepts the gathered ResourceType and has remaining space.
    /// </summary>
    public bool TryFindBestGatherDropoff(ResourceType type, Vector3 fromPosition, out StorageNode dropoff)
    {
        return TryFindBestStorage(type, fromPosition, allowProducerBuffers: true, out dropoff);
    }

    private bool TryFindBestStorage(ResourceType type, Vector3 fromPosition, bool allowProducerBuffers, out StorageNode bestNode)
    {
        bestNode = null;
        float bestDistSq = float.MaxValue;

        for (int i = RegisteredNodesList.Count - 1; i >= 0; i--)
        {
            StorageNode node = RegisteredNodesList[i];
            if (node == null)
            {
                RegisteredNodesList.RemoveAt(i);
                continue;
            }

            if (!node.isActiveAndEnabled)
            {
                continue;
            }

            if (!allowProducerBuffers && node.role != StorageRole.Deposit)
            {
                continue;
            }

            if (!node.HasSpaceFor(type, 1))
            {
                continue;
            }

            float distSq = (node.transform.position - fromPosition).sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestNode = node;
            }
        }

        return bestNode != null;
    }

    /// <summary>
    /// Finds the nearest ProducerBuffer that needs pickup and pairs it with the nearest valid Deposit.
    /// </summary>
    public bool TryFindHaulJob(Vector3 fromPosition, out StorageNode source, out StorageNode destination, out ResourceType type)
    {
        source = null;
        destination = null;
        type = ResourceType.Wood;

        float bestDistSq = float.MaxValue;

        for (int i = RegisteredNodesList.Count - 1; i >= 0; i--)
        {
            StorageNode node = RegisteredNodesList[i];
            if (node == null)
            {
                RegisteredNodesList.RemoveAt(i);
                continue;
            }

            if (!node.isActiveAndEnabled || node.role != StorageRole.ProducerBuffer)
            {
                continue;
            }

            if (!node.NeedsPickup(out ResourceType resType))
            {
                continue;
            }

            if (!TryFindBestDeposit(resType, node.transform.position, out StorageNode bestDest))
            {
                continue;
            }

            float distSq = (node.transform.position - fromPosition).sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                source = node;
                destination = bestDest;
                type = resType;
            }
        }

        return source != null && destination != null;
    }
}
