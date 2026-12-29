using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Scene-level logistics coordinator tracking all active StorageNodes, matching
/// ProducerBuffers to Deposits, sourcing missing ingredients for workshops
/// (preferring Deposits, falling back to ProducerBuffers), and managing
/// in-flight reservation cleanup so workers never double-fetch.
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
    /// Releases every outgoing and incoming reservation held by a villager across all StorageNodes.
    /// Called on Muster, Reassign, Death, or Cancel to prevent deadlocks.
    /// </summary>
    public void ReleaseAllReservationsFor(RTSVillager worker)
    {
        if (worker == null) return;
        for (int i = RegisteredNodesList.Count - 1; i >= 0; i--)
        {
            StorageNode node = RegisteredNodesList[i];
            if (node == null)
            {
                RegisteredNodesList.RemoveAt(i);
                continue;
            }
            node.ReleaseReservationsFor(worker);
        }
    }

    /// <summary>
    /// Finds the nearest active StorageNode holding at least minAmount unreserved units of type.
    /// Prefers Deposit buildings (Woodpile / Storehouse / Granary) first, falling back to ProducerBuffers.
    /// </summary>
    public bool TryFindSourceForResource(
        ResourceType type,
        int minAmount,
        Vector3 fromPosition,
        RTSVillager worker,
        out StorageNode source,
        StorageNode excludeNode = null)
    {
        source = null;
        int needed = Mathf.Max(1, minAmount);

        for (int pass = 0; pass < 2; pass++)
        {
            StorageRole targetRole = pass == 0 ? StorageRole.Deposit : StorageRole.ProducerBuffer;
            float bestDistSq = float.MaxValue;

            for (int i = RegisteredNodesList.Count - 1; i >= 0; i--)
            {
                StorageNode node = RegisteredNodesList[i];
                if (node == null)
                {
                    RegisteredNodesList.RemoveAt(i);
                    continue;
                }

                if (!node.isActiveAndEnabled || node == excludeNode || node.role != targetRole)
                {
                    continue;
                }

                if (node.GetAvailableForPickup(type, worker) < needed)
                {
                    continue;
                }

                float distSq = (node.transform.position - fromPosition).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    source = node;
                }
            }

            if (source != null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Priority 1 for Dedicated Storage Haulers: finds an active production building
    /// (Blacksmith, Sawpit, Ore Smelter, Stonecutter) that is short on recipe ingredients
    /// and pairs it with an available source (preferring homeStorage).
    /// </summary>
    public bool TryFindSupplyDemandJob(
        StorageNode homeStorage,
        RTSVillager worker,
        out StorageNode source,
        out IProductionWorkshop targetWorkshop,
        out ResourceType neededType,
        out int neededAmount)
    {
        source = null;
        targetWorkshop = null;
        neededType = ResourceType.Iron;
        neededAmount = 0;

        float bestDistSq = float.MaxValue;
        Vector3 origin = homeStorage != null ? homeStorage.transform.position : (worker != null ? worker.transform.position : Vector3.zero);

        BlacksmithProduction[] blacksmiths = FindObjectsByType<BlacksmithProduction>(FindObjectsSortMode.None);
        EvaluateWorkshopSupplyDemand(blacksmiths, homeStorage, worker, origin, ref bestDistSq, ref source, ref targetWorkshop, ref neededType, ref neededAmount);

        RefineryProduction[] refineries = FindObjectsByType<RefineryProduction>(FindObjectsSortMode.None);
        EvaluateWorkshopSupplyDemand(refineries, homeStorage, worker, origin, ref bestDistSq, ref source, ref targetWorkshop, ref neededType, ref neededAmount);

        ShieldmakerProduction[] shieldmakers = FindObjectsByType<ShieldmakerProduction>(FindObjectsSortMode.None);
        EvaluateWorkshopSupplyDemand(shieldmakers, homeStorage, worker, origin, ref bestDistSq, ref source, ref targetWorkshop, ref neededType, ref neededAmount);

        ArmorerProduction[] armorers = FindObjectsByType<ArmorerProduction>(FindObjectsSortMode.None);
        EvaluateWorkshopSupplyDemand(armorers, homeStorage, worker, origin, ref bestDistSq, ref source, ref targetWorkshop, ref neededType, ref neededAmount);

        return source != null && targetWorkshop != null && neededAmount > 0;
    }

    private void EvaluateWorkshopSupplyDemand<T>(
        T[] workshops,
        StorageNode homeStorage,
        RTSVillager worker,
        Vector3 origin,
        ref float bestDistSq,
        ref StorageNode bestSource,
        ref IProductionWorkshop bestWorkshop,
        ref ResourceType bestType,
        ref int bestAmount) where T : MonoBehaviour, IProductionWorkshop
    {
        if (workshops == null || workshops.Length == 0)
        {
            return;
        }

        for (int i = 0; i < workshops.Length; i++)
        {
            IProductionWorkshop ws = workshops[i];
            if (ws == null || !ws.IsWorkshopActive || ws.ActiveWorkerCount <= 0)
            {
                continue;
            }

            if (!ws.TryGetMissingRecipeInput(worker, out ResourceType reqType, out int reqAmt))
            {
                continue;
            }

            StorageNode candidateSource = null;
            if (homeStorage != null && homeStorage != ws.OutputStorageNode && homeStorage.GetAvailableForPickup(reqType, worker) >= 1)
            {
                candidateSource = homeStorage;
            }
            else if (TryFindSourceForResource(reqType, 1, origin, worker, out StorageNode altSource, excludeNode: ws.OutputStorageNode))
            {
                candidateSource = altSource;
            }

            if (candidateSource == null)
            {
                continue;
            }

            float distSq = (ws.WorkshopTransform.position - origin).sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestSource = candidateSource;
                bestWorkshop = ws;
                bestType = reqType;
                bestAmount = reqAmt;
            }
        }
    }

    /// <summary>
    /// Priority 2 for Dedicated Storage Haulers: finds the nearest ProducerBuffer (camps, refineries,
    /// backyard orchards, weapon racks) holding unreserved surplus that homeDeposit accepts and has room for.
    /// </summary>
    public bool TryFindSurplusPickupForDeposit(
        StorageNode homeDeposit,
        Vector3 fromPosition,
        RTSVillager worker,
        out StorageNode source,
        out ResourceType resType)
    {
        source = null;
        resType = ResourceType.Wood;

        if (homeDeposit == null || !homeDeposit.isActiveAndEnabled)
        {
            return false;
        }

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

            if (!node.NeedsPickup(out ResourceType candidateType, worker) &&
                !node.TryGetAnyStoredResource(out candidateType, worker))
            {
                continue;
            }

            if (!homeDeposit.Accepts(candidateType) || homeDeposit.GetAvailableSpace(candidateType, worker) < 1)
            {
                continue;
            }

            float distSq = (node.transform.position - fromPosition).sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                source = node;
                resType = candidateType;
            }
        }

        return source != null;
    }

    /// <summary>
    /// Finds the nearest active Deposit node that accepts the given ResourceType and has remaining capacity.
    /// </summary>
    public bool TryFindBestDeposit(ResourceType type, Vector3 fromPosition, out StorageNode deposit, RTSVillager worker = null)
    {
        return TryFindBestStorage(type, fromPosition, allowProducerBuffers: false, out deposit, worker);
    }

    /// <summary>
    /// Finds the nearest active StorageNode (ProducerBuffer like Woodcutter/Stone Camp OR Deposit like Woodpile/Granary)
    /// that accepts the gathered ResourceType and has remaining space.
    /// </summary>
    public bool TryFindBestGatherDropoff(ResourceType type, Vector3 fromPosition, out StorageNode dropoff)
    {
        return TryFindBestStorage(type, fromPosition, allowProducerBuffers: true, out dropoff, null);
    }

    private bool TryFindBestStorage(ResourceType type, Vector3 fromPosition, bool allowProducerBuffers, out StorageNode bestNode, RTSVillager worker)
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

            if (node.GetAvailableSpace(type, worker) < 1)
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
    public bool TryFindHaulJob(Vector3 fromPosition, out StorageNode source, out StorageNode destination, out ResourceType type, RTSVillager worker = null)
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

            if (!node.NeedsPickup(out ResourceType resType, worker))
            {
                continue;
            }

            if (!TryFindBestDeposit(resType, node.transform.position, out StorageNode bestDest, worker))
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
