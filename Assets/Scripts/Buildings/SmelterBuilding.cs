using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Attached to the buildable Mine / Smelter building.
/// Acts as a forward ore ProducerBuffer (Gold, Iron, Stone) and grants a village-wide
/// ore mining & smelting speed bonus that scales with EntityLevel.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class SmelterBuilding : MonoBehaviour
{
    public static readonly List<SmelterBuilding> ActiveSmelters = new List<SmelterBuilding>(8);

    [Header("References")]
    public EntityLevel entityLevel;

    [Header("Ore Processing Bonus")]
    [Tooltip("Base mining/smelting speed bonus per Lv.1 Smelter (0.25 = +25%).")]
    [Min(0.05f)] public float baseOreSpeedBonus = 0.25f;

    private void Awake()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }
    }

    private void OnEnable()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        if (!ActiveSmelters.Contains(this))
        {
            ActiveSmelters.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveSmelters.Remove(this);
    }

    public float GetSpeedBonusContribution()
    {
        float levelMult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;
        return baseOreSpeedBonus * levelMult;
    }

    /// <summary>
    /// Returns the combined village ore mining & smelting speed multiplier (1.0x with no Smelters, up to 2.25x).
    /// </summary>
    public static float GetGlobalOreSpeedMultiplier()
    {
        float bonus = 0f;
        for (int i = ActiveSmelters.Count - 1; i >= 0; i--)
        {
            SmelterBuilding s = ActiveSmelters[i];
            if (s == null)
            {
                ActiveSmelters.RemoveAt(i);
                continue;
            }

            if (s.isActiveAndEnabled)
            {
                bonus += s.GetSpeedBonusContribution();
            }
        }

        return Mathf.Clamp(1f + bonus, 1f, 2.25f);
    }
}
