using UnityEngine;

/// <summary>
/// Shared contract for active production workshops (Blacksmith, Sawpit, Ore Smelter, Stonecutter)
/// so assigned workers, self-fetching, Dedicated Storage Haulers, and LogisticsManager
/// interact with every refining and crafting building uniformly.
/// </summary>
public interface IProductionWorkshop
{
    Transform WorkshopTransform { get; }
    string WorkshopName { get; }
    string RoleDescription { get; }
    bool IsWorkshopActive { get; }
    bool IsProducing { get; }
    int ActiveWorkerCount { get; }
    int MaxWorkers { get; }
    StorageNode OutputStorageNode { get; }
    ToolType PreferredWorkTool { get; }
    int MinSourceStock { get; set; }
    int MaxOutputStock { get; set; }
    ResourceType PrimaryInputResource { get; }
    ResourceType PrimaryOutputResource { get; }

    bool TryRegisterWorker(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget);
    void UnregisterWorker(RTSVillager villager);
    bool TryReleaseOneWorker();
    bool TryGetMissingRecipeInput(RTSVillager worker, out ResourceType missingType, out int missingAmount);
    void ReserveIncomingInput(RTSVillager worker, ResourceType type, int amount);
    void ReleaseIncomingInput(RTSVillager worker);
    void AddLocalInput(ResourceType type, int amount);
    int GetLocalInputAmount(ResourceType type);
    string GetStatusSummary();
    string GetAssignedWorkersLabel();
}
