using System;
using UnityEngine;

public enum CombatRole
{
    Recruit,
    Infantry,
    Archer,
    Cavalry,
    Crossbowman,
    Spearman
}

/// <summary>
/// Derives a villager's combat stats (Max Health, Attack, Defense, Range, Cooldown,
/// Move Speed Multiplier, Combat Role, and Best Weapon) directly from VillagerSkills
/// (Combat / Melee, Archery, Riding / Cavalry) and keeps the sibling Health component synced.
/// </summary>
[RequireComponent(typeof(VillagerSkills))]
[RequireComponent(typeof(Health))]
public class VillagerCombatStats : MonoBehaviour
{
    [Header("References")]
    public VillagerSkills villagerSkills;
    public Health health;

    [Header("Base Stat Tuning")]
    [SerializeField] private int baseMaxHealth = 80;
    [SerializeField] private int healthPerMeleeLevel = 20;
    [SerializeField] private int healthPerCavalryLevel = 15;
    [SerializeField] private int healthPerArcheryLevel = 8;

    [SerializeField] private int baseMeleeAttack = 8;
    [SerializeField] private int attackPerMeleeLevel = 5;
    [SerializeField] private int meleeBonusPerCavalryLevel = 2;

    [SerializeField] private int baseRangedAttack = 7;
    [SerializeField] private int attackPerArcheryLevel = 5;
    [SerializeField] private int baseCrossbowAttack = 13;
    [SerializeField] private int baseCrossbowArmorPenetration = 4;

    [SerializeField] private int baseDefense = 1;
    [SerializeField] private int defensePerMeleeLevel = 2;
    [SerializeField] private int defensePerCavalryLevel = 2;
    [SerializeField] private int defensePerArcheryLevel = 1;

    [SerializeField] private float meleeRange = 1.85f;
    [SerializeField] private float baseRangedRange = 12.5f;
    [SerializeField] private float crossbowRangeBonus = 1.0f;
    [SerializeField] private float rangePerArcheryLevel = 1.25f;

    [SerializeField] private float baseMeleeCooldown = 1.15f;
    [SerializeField] private float baseRangedCooldown = 1.45f;
    [SerializeField] private float baseCrossbowCooldown = 2.25f;

    [Header("Hybrid Cavalry Mount Bonuses")]
    [SerializeField] private float mountedSpeedBonus = 0.45f;
    [SerializeField] private int mountedHealthBonus = 20;
    [SerializeField] private int mountedDefenseBonus = 1;
    [SerializeField] private int mountedMeleeChargeBonus = 4;
    [SerializeField] private int mountedSkirmishRangedBonus = 2;
    [SerializeField] private float mountedSkirmishCooldownMult = 0.90f;

    [Header("Derived Stats (Read Only)")]
    [SerializeField] private CombatRole preferredRole = CombatRole.Recruit;
    [SerializeField] private int derivedMaxHealth = 80;
    [SerializeField] private int meleeAttack = 8;
    [SerializeField] private int rangedAttack = 7;
    [SerializeField] private int effectiveAttack = 8;
    [SerializeField] private int effectiveDefense = 1;
    [SerializeField] private int armorPenetration = 0;
    [SerializeField] private float attackRange = 1.85f;
    [SerializeField] private float attackCooldown = 1.15f;
    [SerializeField] private float speedMultiplier = 1f;

    public CombatRole PreferredRole => preferredRole;
    public int DerivedMaxHealth => derivedMaxHealth;
    public int MeleeAttack => meleeAttack;
    public int RangedAttack => rangedAttack;
    public int EffectiveAttack => effectiveAttack;
    public int EffectiveDefense => effectiveDefense;
    public int ArmorPenetration => armorPenetration;
    public float AttackRange => attackRange;
    public float AttackCooldown => attackCooldown;
    public float SpeedMultiplier => speedMultiplier;
    public bool IsRangedSpecialist => preferredRole == CombatRole.Archer || preferredRole == CombatRole.Crossbowman;
    public bool IsCrossbowSpecialist => preferredRole == CombatRole.Crossbowman;

    public event Action OnStatsChanged;

    private void Awake()
    {
        ResolveReferences();
        RecalculateStats(healHealthDelta: false);
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (villagerSkills != null)
        {
            villagerSkills.OnSkillLevelChanged -= HandleSkillLevelChanged;
            villagerSkills.OnSkillLevelChanged += HandleSkillLevelChanged;
        }

        RecalculateStats(healHealthDelta: false);
    }

    private void OnDisable()
    {
        if (villagerSkills != null)
        {
            villagerSkills.OnSkillLevelChanged -= HandleSkillLevelChanged;
        }
    }

    /// <summary>
    /// Returns the best weapon to equip when mustered or entering combat based on committed weapon branch or skills.
    /// </summary>
    public ToolType GetBestWeapon()
    {
        RTSVillager villager = GetComponent<RTSVillager>();
        if (villager != null)
        {
            switch (villager.CommittedBranch)
            {
                case MilitaryBranch.Crossbowman: return ToolType.Crossbow;
                case MilitaryBranch.Archer: return ToolType.Bow;
                case MilitaryBranch.Spearman: return ToolType.Spear;
                case MilitaryBranch.Swordsman: return ToolType.Sword;
            }
        }

        if (preferredRole == CombatRole.Crossbowman) return ToolType.Crossbow;
        if (preferredRole == CombatRole.Archer) return ToolType.Bow;
        if (preferredRole == CombatRole.Spearman || preferredRole == CombatRole.Cavalry) return ToolType.Spear;
        return ToolType.Sword;
    }

    public string GetRoleLabel()
    {
        RTSVillager villager = GetComponent<RTSVillager>();
        bool mounted = villager != null && villager.IsMounted;
        string baseLabel = preferredRole.ToString();
        return mounted ? $"Mounted {baseLabel}" : baseLabel;
    }

    public void RecalculateStats(bool healHealthDelta = true)
    {
        ResolveReferences();

        int meleeLvl = villagerSkills != null ? villagerSkills.GetLevel(SkillType.Combat) : 1;
        int archeryLvl = villagerSkills != null ? villagerSkills.GetLevel(SkillType.Archery) : 1;
        int cavalryLvl = villagerSkills != null ? villagerSkills.GetLevel(SkillType.Riding) : 1;

        int meleeExtra = Mathf.Max(0, meleeLvl - 1);
        int archeryExtra = Mathf.Max(0, archeryLvl - 1);
        int cavalryExtra = Mathf.Max(0, cavalryLvl - 1);

        // Respect permanently committed weapon branch first; otherwise infer from highest trained skill.
        RTSVillager villager = GetComponent<RTSVillager>();
        MilitaryBranch committed = villager != null ? villager.CommittedBranch : MilitaryBranch.None;
        bool isMounted = villager != null && villager.IsMounted;

        if (committed == MilitaryBranch.Swordsman)
        {
            preferredRole = CombatRole.Infantry;
        }
        else if (committed == MilitaryBranch.Archer)
        {
            preferredRole = CombatRole.Archer;
        }
        else if (committed == MilitaryBranch.Crossbowman)
        {
            preferredRole = CombatRole.Crossbowman;
        }
        else if (committed == MilitaryBranch.Spearman)
        {
            preferredRole = CombatRole.Spearman;
        }
        else if (meleeLvl <= 1 && archeryLvl <= 1 && cavalryLvl <= 1)
        {
            preferredRole = CombatRole.Recruit;
        }
        else if (archeryLvl > meleeLvl && archeryLvl >= cavalryLvl)
        {
            preferredRole = CombatRole.Archer;
        }
        else if (cavalryLvl > meleeLvl && cavalryLvl > archeryLvl)
        {
            preferredRole = CombatRole.Spearman;
        }
        else
        {
            preferredRole = CombatRole.Infantry;
        }

        derivedMaxHealth = baseMaxHealth
            + meleeExtra * healthPerMeleeLevel
            + cavalryExtra * healthPerCavalryLevel
            + archeryExtra * healthPerArcheryLevel
            + (isMounted ? mountedHealthBonus : 0);

        meleeAttack = baseMeleeAttack
            + meleeExtra * attackPerMeleeLevel
            + cavalryExtra * meleeBonusPerCavalryLevel
            + (isMounted ? mountedMeleeChargeBonus : 0);

        int baseRanged = preferredRole == CombatRole.Crossbowman ? baseCrossbowAttack : baseRangedAttack;
        rangedAttack = baseRanged
            + archeryExtra * attackPerArcheryLevel
            + (isMounted ? mountedSkirmishRangedBonus : 0);

        effectiveAttack = IsRangedSpecialist ? rangedAttack : meleeAttack;

        effectiveDefense = baseDefense
            + meleeExtra * defensePerMeleeLevel
            + cavalryExtra * defensePerCavalryLevel
            + archeryExtra * defensePerArcheryLevel
            + (isMounted ? mountedDefenseBonus : 0);

        armorPenetration = preferredRole == CombatRole.Crossbowman
            ? baseCrossbowArmorPenetration + (archeryExtra / 2)
            : 0;

        if (preferredRole == CombatRole.Crossbowman)
        {
            attackRange = baseRangedRange + crossbowRangeBonus + archeryExtra * rangePerArcheryLevel;
            attackCooldown = Mathf.Max(1.25f, baseCrossbowCooldown - archeryExtra * 0.12f);
            if (isMounted) attackCooldown *= mountedSkirmishCooldownMult;
        }
        else if (preferredRole == CombatRole.Archer)
        {
            attackRange = baseRangedRange + archeryExtra * rangePerArcheryLevel;
            attackCooldown = Mathf.Max(0.65f, baseRangedCooldown - archeryExtra * 0.10f);
            if (isMounted) attackCooldown *= mountedSkirmishCooldownMult;
        }
        else
        {
            attackRange = meleeRange;
            attackCooldown = Mathf.Max(0.60f, baseMeleeCooldown - meleeExtra * 0.08f);
        }

        speedMultiplier = 1f + (isMounted ? mountedSpeedBonus : 0f) + cavalryExtra * 0.12f;

        if (health != null)
        {
            health.baseMaxHealth = baseMaxHealth;
            health.SetDefense(effectiveDefense);
            health.SetMaxHealth(derivedMaxHealth, healHealthDelta);
        }

        OnStatsChanged?.Invoke();
    }

    private void HandleSkillLevelChanged(SkillType skill, int newLevel)
    {
        if (skill == SkillType.Combat || skill == SkillType.Archery || skill == SkillType.Riding)
        {
            RecalculateStats(healHealthDelta: true);
        }
    }

    private void ResolveReferences()
    {
        if (villagerSkills == null)
        {
            villagerSkills = GetComponent<VillagerSkills>();
        }

        if (health == null)
        {
            health = GetComponent<Health>();
        }
    }
}
