using UnityEngine;

/// <summary>
/// Per-building resource storage hook allowing enemy LootCarriers to steal
/// physically stored resources from Granaries, Storage Houses, Trading Posts, and Keeps.
/// </summary>
public interface IResourceStorage
{
    Transform StorageTransform { get; }
    string StorageName { get; }
    bool HasStealableResources { get; }
    bool TrySteal(ResourceType type, int maxAmount, out int stolenAmount);
    bool TryStealBestResource(int maxAmount, out ResourceType stolenType, out int stolenAmount);
}
