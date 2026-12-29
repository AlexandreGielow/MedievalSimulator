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
    [Min(1)] public int xpToNextLevel = 1500;

    [Header("Efficiency Scaling")]
    [SerializeField] private float efficiencyStepPerLevel = 0.25f;

    [Header("Tech-Gated Upgrades")]
    [Tooltip("Optional techId required for each upgrade step (index 0 = Lv.2, index 1 = Lv.3, etc.). Empty = unlocked.")]
    public string[] upgradeRequiredTechIds = new string[0];

    public event Action<int> OnLevelChanged;
    public event Action<int, int> OnXpChanged;

    public bool IsMaxLevel => level >= maxLevel;

    /// <summary>
    /// Returns the optional techId required to upgrade from the current level to level + 1.
    /// </summary>
    public string GetRequiredTechIdForNextLevel()
    {
        if (IsMaxLevel || upgradeRequiredTechIds == null || upgradeRequiredTechIds.Length == 0)
        {
            return string.Empty;
        }

        int idx = level - 1;
        if (idx < 0 || idx >= upgradeRequiredTechIds.Length)
        {
            return string.Empty;
        }

        return upgradeRequiredTechIds[idx] ?? string.Empty;
    }

    public bool IsNextLevelTechUnlocked()
    {
        string reqId = GetRequiredTechIdForNextLevel();
        return TechManager.CheckRequirement(reqId);
    }

    public string GetNextLevelLockReason()
    {
        string reqId = GetRequiredTechIdForNextLevel();
        if (string.IsNullOrEmpty(reqId) || TechManager.CheckRequirement(reqId))
        {
            return string.Empty;
        }

        return $"Requires: {TechManager.FormatRequirementName(reqId)}";
    }

    private void Awake()
    {
        level = Mathf.Clamp(level, 1, Mathf.Max(1, maxLevel));
        currentXp = Mathf.Max(0, currentXp);
        // Slow down level evolution by 50x (upgrade legacy serialized 30 XP threshold -> 1500).
        if (xpToNextLevel < 500)
        {
            xpToNextLevel = Mathf.Max(1, xpToNextLevel) * 50;
        }
        xpToNextLevel = Mathf.Max(1, xpToNextLevel);
        ApplyTierVisual(level);
    }

    /// <summary>
    /// Toggles VisualTiers/Tier_1..Tier_3 child roots so only the active upgrade tier is visible.
    /// Called automatically on Awake, level-up, and SaveGameManager load (F5/F9).
    /// </summary>
    public void ApplyTierVisual(int targetLevel)
    {
        Transform visualTiers = transform.Find("VisualTiers");
        if (visualTiers == null) return;

        int clamped = Mathf.Clamp(targetLevel, 1, 3);
        Transform tier1 = visualTiers.Find("Tier_1");
        Transform tier2 = visualTiers.Find("Tier_2");
        Transform tier3 = visualTiers.Find("Tier_3");

        if (tier1 != null) tier1.gameObject.SetActive(clamped == 1);
        if (tier2 != null) tier2.gameObject.SetActive(clamped == 2);
        if (tier3 != null) tier3.gameObject.SetActive(clamped >= 3);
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
            ApplyTierVisual(level);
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
        ApplyTierVisual(level);
        OnLevelChanged?.Invoke(level);
        OnXpChanged?.Invoke(currentXp, xpToNextLevel);
        return true;
    }

    public void SetLevelDirect(int newLevel, int newXp = 0)
    {
        level = Mathf.Clamp(newLevel, 1, Mathf.Max(1, maxLevel));
        currentXp = IsMaxLevel ? 0 : Mathf.Max(0, newXp);
        ApplyTierVisual(level);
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
