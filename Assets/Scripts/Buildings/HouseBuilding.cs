using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Residential house component whose resident capacity scales with EntityLevel
/// (Lv.1 = 1 villager, Lv.2 = 2 villagers, Lv.3 = 3 villagers).
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class HouseBuilding : MonoBehaviour
{
    [Header("References")]
    public EntityLevel entityLevel;

    [Header("Residents")]
    public int maxResidents = 1;
    public List<RTSVillager> residents = new List<RTSVillager>();

    private void Awake()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }

        SyncCapacityFromLevel();
        ImmigrationManager.RegisterHouse(this);
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }

        ImmigrationManager.UnregisterHouse(this);
    }

    public int OccupiedSlots
    {
        get
        {
            PruneNullResidents();
            return residents.Count;
        }
    }

    public int GetFreeSlots()
    {
        SyncCapacityFromLevel();
        PruneNullResidents();
        return Mathf.Max(0, maxResidents - residents.Count);
    }

    public bool HasAvailableSlot()
    {
        return GetFreeSlots() > 0;
    }

    public bool TryAssignResident(RTSVillager villager)
    {
        if (villager == null)
        {
            return false;
        }

        PruneNullResidents();
        if (residents.Contains(villager))
        {
            return true;
        }

        if (!HasAvailableSlot())
        {
            return false;
        }

        residents.Add(villager);

        SaveableEntity houseEntity = GetComponent<SaveableEntity>();
        if (houseEntity != null)
        {
            villager.assignedHouseId = houseEntity.Id;
        }

        ImmigrationManager.NotifyStateChanged();
        return true;
    }

    public void RemoveResident(RTSVillager villager)
    {
        if (villager != null && residents.Remove(villager))
        {
            ImmigrationManager.NotifyStateChanged();
        }
    }

    public void ClearResidents()
    {
        residents.Clear();
        ImmigrationManager.NotifyStateChanged();
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
        ImmigrationManager.NotifyStateChanged();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        maxResidents = Mathf.Clamp(lvl, 1, 3);
    }

    private void PruneNullResidents()
    {
        for (int i = residents.Count - 1; i >= 0; i--)
        {
            if (residents[i] == null)
            {
                residents.RemoveAt(i);
            }
        }
    }
}
