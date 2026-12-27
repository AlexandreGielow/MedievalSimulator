using System;
using UnityEngine;

/// <summary>
/// Reusable level and XP progression component shared by both landmarks and villagers.
/// </summary>
public class EntityLevel : MonoBehaviour
{
    [Header("Level")]
    [Min(1)] public int level = 1;
    [Min(1)] public int maxLevel = 3;

    [Header("Experience (Used by Villagers)")]
    [Min(0)] public int currentXp = 0;
    [Min(1)] public int xpToNextLevel = 30;

    [Header("Efficiency Scaling")]
    [SerializeField] private float efficiencyStepPerLevel = 0.25f;

    public event Action<int> OnLevelChanged;
    public event Action<int, int> OnXpChanged;

    public bool IsMaxLevel => level >= maxLevel;

    private void Awake()
    {
        level = Mathf.Clamp(level, 1, Mathf.Max(1, maxLevel));
        currentXp = Mathf.Max(0, currentXp);
        xpToNextLevel = Mathf.Max(1, xpToNextLevel);
    }

    public void AddXp(int amount)
    {
        if (amount <= 0 || IsMaxLevel)
        {
            return;
        }

        currentXp += amount;

        while (!IsMaxLevel && currentXp >= xpToNextLevel)
        {
            currentXp -= xpToNextLevel;
            level++;
            OnLevelChanged?.Invoke(level);
        }

        if (IsMaxLevel)
        {
            currentXp = 0;
        }

        OnXpChanged?.Invoke(currentXp, xpToNextLevel);
    }

    public bool TryLevelUp()
    {
        if (IsMaxLevel)
        {
            return false;
        }

        level++;
        currentXp = 0;
        OnLevelChanged?.Invoke(level);
        OnXpChanged?.Invoke(currentXp, xpToNextLevel);
        return true;
    }

    public void SetLevelDirect(int newLevel, int newXp = 0)
    {
        level = Mathf.Clamp(newLevel, 1, Mathf.Max(1, maxLevel));
        currentXp = IsMaxLevel ? 0 : Mathf.Max(0, newXp);
        OnLevelChanged?.Invoke(level);
        OnXpChanged?.Invoke(currentXp, xpToNextLevel);
    }

    /// <summary>
    /// Returns an efficiency multiplier based on level (Lv.1 = 1.0x, Lv.2 = 1.25x, Lv.3 = 1.5x, ...).
    /// </summary>
    public float GetEfficiencyMultiplier()
    {
        return 1f + Mathf.Max(0, level - 1) * efficiencyStepPerLevel;
    }
}
