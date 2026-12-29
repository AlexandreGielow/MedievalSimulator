using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Worker slot & assignment manager for the Woodcutter camp building.
/// Allows citizens to be assigned/unassigned to the Woodcutter, immediately dispatches
/// them to harvest the nearest mature trees around the camp and deliver Wood into its
/// StorageNode buffer, and syncs cleanly across LAN Co-op via GameCommandDispatcher.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(StorageNode))]
public class WoodcutterCampBuilding : MonoBehaviour
{
    [Header("References")]
    public EntityLevel entityLevel;
    public StorageNode storageNode;

    [Header("Woodcutter Slots")]
    [Min(1)] public int maxWoodcutters = 2;
    public List<RTSVillager> activeWoodcutters = new List<RTSVillager>();

    public int ActiveWoodcutterCount
    {
        get
        {
            PruneNullWoodcutters();
            return activeWoodcutters.Count;
        }
    }

    public event Action OnWoodcutterStateChanged;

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

    public bool TryRegisterWoodcutter(RTSVillager villager)
    {
        if (villager == null || !villager.IsAlive) return false;
        ResolveReferences();
        SyncCapacityFromLevel();
        PruneNullWoodcutters();

        if (!activeWoodcutters.Contains(villager))
        {
            if (activeWoodcutters.Count >= maxWoodcutters)
            {
                return false;
            }
            activeWoodcutters.Add(villager);
        }

        SaveableEntity se = GetComponent<SaveableEntity>();
        if (se != null)
        {
            se.EnsureId();
            villager.assignedWorkplaceId = se.Id;
        }

        OnWoodcutterStateChanged?.Invoke();
        return true;
    }

    public void UnregisterWoodcutter(RTSVillager villager)
    {
        if (villager == null) return;
        if (activeWoodcutters.Remove(villager))
        {
            SaveableEntity se = GetComponent<SaveableEntity>();
            if (se != null && villager.assignedWorkplaceId == se.Id)
            {
                villager.assignedWorkplaceId = string.Empty;
            }
            OnWoodcutterStateChanged?.Invoke();
        }
    }

    public void UnassignAllWoodcutters()
    {
        PruneNullWoodcutters();
        for (int i = activeWoodcutters.Count - 1; i >= 0; i--)
        {
            RTSVillager v = activeWoodcutters[i];
            if (v != null)
            {
                SaveableEntity se = GetComponent<SaveableEntity>();
                if (se != null && v.assignedWorkplaceId == se.Id)
                {
                    v.assignedWorkplaceId = string.Empty;
                }
                if (v.IsAlive)
                {
                    v.CommandMoveTo(transform.position + transform.forward * 2.5f);
                }
            }
        }
        activeWoodcutters.Clear();
        OnWoodcutterStateChanged?.Invoke();
    }

    public HarvestableNode FindNearestMatureTree(float searchRadius = 75f)
    {
        IReadOnlyList<HarvestableNode> all = HarvestableNode.AllActiveNodes;
        HarvestableNode best = null;
        float bestSq = searchRadius * searchRadius;

        for (int i = 0; i < all.Count; i++)
        {
            HarvestableNode n = all[i];
            if (n == null || !n.gameObject.activeInHierarchy || n.IsDepleted || !n.CanHarvest) continue;
            if (n.resourceType != ResourceType.Wood) continue;

            Vector3 d = n.transform.position - transform.position;
            d.y = 0f;
            float dSq = d.sqrMagnitude;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = n;
            }
        }
        return best;
    }

    public string GetAssignedWoodcuttersLabel()
    {
        PruneNullWoodcutters();
        if (activeWoodcutters.Count == 0) return "None";
        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < activeWoodcutters.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(activeWoodcutters[i].name);
        }
        return sb.ToString();
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
        OnWoodcutterStateChanged?.Invoke();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? Mathf.Max(1, entityLevel.level) : 1;
        maxWoodcutters = 1 + lvl; // Lv.1 = 2, Lv.2 = 3, Lv.3 = 4
    }

    private void PruneNullWoodcutters()
    {
        SaveableEntity se = GetComponent<SaveableEntity>();
        string myId = se != null ? se.Id : string.Empty;

        for (int i = activeWoodcutters.Count - 1; i >= 0; i--)
        {
            RTSVillager v = activeWoodcutters[i];
            if (v == null || !v.IsAlive ||
                (!string.IsNullOrEmpty(myId) && !string.IsNullOrEmpty(v.assignedWorkplaceId) && v.assignedWorkplaceId != myId))
            {
                activeWoodcutters.RemoveAt(i);
            }
        }
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (storageNode == null) storageNode = GetComponent<StorageNode>();
    }

    /// <summary>
    /// Ensures any existing Woodcutter landmark (prefab or placed in scene) has a WoodcutterCampBuilding component.
    /// </summary>
    public static WoodcutterCampBuilding ResolveOrAttach(GameObject buildingGo)
    {
        if (buildingGo == null) return null;
        WoodcutterCampBuilding existing = buildingGo.GetComponentInParent<WoodcutterCampBuilding>();
        if (existing != null) return existing;

        LandmarkInfo lm = buildingGo.GetComponentInParent<LandmarkInfo>();
        if (lm == null) return null;
        string n = ((lm.buildingDefinitionName ?? string.Empty) + " " + (lm.displayName ?? string.Empty) + " " + lm.name).ToLowerInvariant();
        if (!n.Contains("woodcutter")) return null;

        return lm.gameObject.AddComponent<WoodcutterCampBuilding>();
    }
}
