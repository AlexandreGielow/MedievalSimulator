using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tracks per-skill level and XP progression for an individual villager,
/// rewarding task specialization with efficiency multipliers and capacity boosts.
/// </summary>
public class VillagerSkills : MonoBehaviour
{
    [Serializable]
    public class SkillProgress
    {
        [Min(1)] public int level = 1;
        [Min(1)] public int maxLevel = 5;
        [Min(0)] public int currentXp = 0;
        [Min(1)] public int xpToNextLevel = 300;

        public bool IsMaxLevel => level >= maxLevel;
    }

    [Serializable]
    public struct SkillDebugEntry
    {
        public SkillType skill;
        public SkillProgress progress;
    }

    [Header("Skill Progression Settings")]
    [Min(1)] public int defaultMaxLevel = 5;
    [Min(1)] public int baseXpToNextLevel = 300;
    [Min(0)] public int xpStepPerLevel = 200;
    [SerializeField] private float efficiencyStepPerLevel = 0.25f;

    private const int MinSlowdownBaseXp = 300;
    private const int MinSlowdownStepXp = 200;

    [Header("Inspector Debug View")]
    [SerializeField] private List<SkillDebugEntry> skillsDebug = new List<SkillDebugEntry>();

    private readonly Dictionary<SkillType, SkillProgress> _skills = new Dictionary<SkillType, SkillProgress>();
    private bool _initialized;

    public event Action<SkillType, int> OnSkillLevelChanged;
    public event Action<SkillType, SkillProgress> OnSkillXpChanged;

    private void Awake()
    {
        EnsureInitialized();
    }

    public void AddXp(SkillType skill, int amount)
    {
        EnsureInitialized();
        if (amount <= 0)
        {
            return;
        }

        SkillProgress progress = GetOrCreateProgress(skill);
        if (progress.IsMaxLevel)
        {
            return;
        }

        progress.currentXp += amount;

        while (!progress.IsMaxLevel && progress.currentXp >= progress.xpToNextLevel)
        {
            progress.currentXp -= progress.xpToNextLevel;
            progress.level++;
            progress.xpToNextLevel = CalculateXpForLevel(progress.level);
            OnSkillLevelChanged?.Invoke(skill, progress.level);
        }

        if (progress.IsMaxLevel)
        {
            progress.currentXp = 0;
        }

        SyncDebugList();
        OnSkillXpChanged?.Invoke(skill, progress);
    }

    public int GetLevel(SkillType skill)
    {
        EnsureInitialized();
        return GetOrCreateProgress(skill).level;
    }

    public SkillProgress GetProgress(SkillType skill)
    {
        EnsureInitialized();
        return GetOrCreateProgress(skill);
    }

    /// <summary>
    /// Returns efficiency multiplier for a skill (Lv.1 = 1.0x, Lv.2 = 1.25x, Lv.3 = 1.5x, ...).
    /// </summary>
    public float GetEfficiencyMultiplier(SkillType skill)
    {
        int level = GetLevel(skill);
        return 1f + Mathf.Max(0, level - 1) * efficiencyStepPerLevel;
    }

    public void LoadSkills(List<SkillSaveData> savedSkills)
    {
        EnsureInitialized();
        if (savedSkills == null)
        {
            return;
        }

        for (int i = 0; i < savedSkills.Count; i++)
        {
            SkillSaveData saved = savedSkills[i];
            if (saved == null)
            {
                continue;
            }

            SkillProgress prog = GetOrCreateProgress(saved.skill);
            prog.level = Mathf.Clamp(saved.level, 1, Mathf.Max(1, prog.maxLevel));
            prog.xpToNextLevel = saved.xpToNextLevel > 0 ? saved.xpToNextLevel : CalculateXpForLevel(prog.level);
            prog.currentXp = prog.IsMaxLevel ? 0 : Mathf.Max(0, saved.currentXp);

            OnSkillLevelChanged?.Invoke(saved.skill, prog.level);
            OnSkillXpChanged?.Invoke(saved.skill, prog);
        }

        SyncDebugList();
    }

    private int CalculateXpForLevel(int currentLevel)
    {
        return Mathf.Max(1, baseXpToNextLevel + Mathf.Max(0, currentLevel - 1) * xpStepPerLevel);
    }

    private void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        if (baseXpToNextLevel < MinSlowdownBaseXp) baseXpToNextLevel = MinSlowdownBaseXp;
        if (xpStepPerLevel < MinSlowdownStepXp) xpStepPerLevel = MinSlowdownStepXp;
        _skills.Clear();

        foreach (SkillType skill in Enum.GetValues(typeof(SkillType)))
        {
            _skills[skill] = new SkillProgress
            {
                level = 1,
                maxLevel = Mathf.Max(1, defaultMaxLevel),
                currentXp = 0,
                xpToNextLevel = CalculateXpForLevel(1)
            };
        }

        // Preserve any values pre-configured in Inspector debug entries if present.
        for (int i = 0; i < skillsDebug.Count; i++)
        {
            SkillDebugEntry entry = skillsDebug[i];
            if (entry.progress != null && entry.progress.level >= 1)
            {
                int maxLvl = Mathf.Max(1, entry.progress.maxLevel > 0 ? entry.progress.maxLevel : defaultMaxLevel);
                int lvl = Mathf.Clamp(entry.progress.level, 1, maxLvl);
                int minReq = CalculateXpForLevel(lvl);
                _skills[entry.skill] = new SkillProgress
                {
                    level = lvl,
                    maxLevel = maxLvl,
                    currentXp = Mathf.Max(0, entry.progress.currentXp),
                    xpToNextLevel = Mathf.Max(minReq, entry.progress.xpToNextLevel)
                };
            }
        }

        SyncDebugList();
    }

    private SkillProgress GetOrCreateProgress(SkillType skill)
    {
        if (!_skills.TryGetValue(skill, out SkillProgress progress))
        {
            progress = new SkillProgress
            {
                level = 1,
                maxLevel = Mathf.Max(1, defaultMaxLevel),
                currentXp = 0,
                xpToNextLevel = CalculateXpForLevel(1)
            };
            _skills[skill] = progress;
        }

        return progress;
    }

    private void SyncDebugList()
    {
        skillsDebug.Clear();
        foreach (SkillType skill in Enum.GetValues(typeof(SkillType)))
        {
            skillsDebug.Add(new SkillDebugEntry
            {
                skill = skill,
                progress = GetOrCreateProgress(skill)
            });
        }
    }
}
