using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Attached to the Research Hall / University building.
/// Enables technology research when built and allows villagers to be stationed
/// as Scholars (right-click) to accelerate active research progress.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class ResearchHallBuilding : MonoBehaviour
{
    public static readonly List<ResearchHallBuilding> ActiveHalls = new List<ResearchHallBuilding>();

    [Header("References")]
    public EntityLevel entityLevel;

    [Header("Scholar Configuration")]
    public int maxScholars = 2;
    public float speedBonusPerScholar = 0.50f;
    public float speedBonusPerExtraLevel = 0.20f;
    public Transform[] scholarSpots;
    public List<RTSVillager> activeScholars = new List<RTSVillager>();

    private readonly Dictionary<RTSVillager, int> _spotAssignments = new Dictionary<RTSVillager, int>();

    public int ActiveScholarCount
    {
        get
        {
            PruneNullScholars();
            return activeScholars.Count;
        }
    }

    private void Awake()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }

        SyncCapacityFromLevel();
        if (!ActiveHalls.Contains(this))
        {
            ActiveHalls.Add(this);
        }
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }

        ActiveHalls.Remove(this);
    }

    public float GetSpeedBonusContribution()
    {
        PruneNullScholars();
        int level = entityLevel != null ? entityLevel.level : 1;
        float levelBonus = Mathf.Max(0, level - 1) * speedBonusPerExtraLevel;
        return levelBonus + activeScholars.Count * speedBonusPerScholar;
    }

    public bool TryRegisterScholar(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 3.0f;
        lookTarget = transform.position;

        if (villager == null) return false;

        SyncCapacityFromLevel();
        PruneNullScholars();

        if (!activeScholars.Contains(villager))
        {
            if (activeScholars.Count >= maxScholars)
            {
                return false;
            }

            activeScholars.Add(villager);
        }

        int spotIndex = AssignSpotIndex(villager);
        if (scholarSpots != null && spotIndex >= 0 && spotIndex < scholarSpots.Length && scholarSpots[spotIndex] != null)
        {
            Transform spot = scholarSpots[spotIndex];
            standPosition = spot.position;
            lookTarget = transform.position;
        }
        else
        {
            float angle = (Mathf.PI * 2f / Mathf.Max(1, maxScholars)) * Mathf.Max(0, spotIndex);
            standPosition = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 3.1f;
            lookTarget = transform.position;
        }

        return true;
    }

    public void UnregisterScholar(RTSVillager villager)
    {
        if (villager == null) return;
        activeScholars.Remove(villager);
        _spotAssignments.Remove(villager);
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        maxScholars = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private int AssignSpotIndex(RTSVillager villager)
    {
        if (_spotAssignments.TryGetValue(villager, out int existing))
        {
            return existing;
        }

        int spotCount = scholarSpots != null && scholarSpots.Length > 0 ? scholarSpots.Length : maxScholars;
        for (int i = 0; i < spotCount; i++)
        {
            if (!_spotAssignments.ContainsValue(i))
            {
                _spotAssignments[villager] = i;
                return i;
            }
        }

        int fallback = activeScholars.IndexOf(villager);
        _spotAssignments[villager] = Mathf.Max(0, fallback);
        return Mathf.Max(0, fallback);
    }

    private void PruneNullScholars()
    {
        for (int i = activeScholars.Count - 1; i >= 0; i--)
        {
            RTSVillager v = activeScholars[i];
            if (v == null || !v.IsAlive)
            {
                if (v != null) _spotAssignments.Remove(v);
                activeScholars.RemoveAt(i);
            }
        }
    }
}
