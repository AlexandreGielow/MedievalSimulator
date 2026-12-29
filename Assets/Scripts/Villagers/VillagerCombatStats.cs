using System;
using UnityEngine;

public enum MilitiaTier
{
    Tier1 = 1,
    Tier2 = 2,
    Tier3 = 3
}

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
    private RTSVillager _villager;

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

    [Header("Shield Armor Bonuses")]
    [SerializeField] private int shieldMeleeArmorBonus = 2;
    [SerializeField] private int shieldPierceArmorBonus = 6;

    [Header("Derived Stats (Read Only)")]
    [SerializeField] private CombatRole preferredRole = CombatRole.Recruit;
    [SerializeField] private int derivedMaxHealth = 80;
    [SerializeField] private int meleeAttack = 8;
    [SerializeField] private int rangedAttack = 7;
    [SerializeField] private int effectiveAttack = 8;
    [SerializeField] private int effectiveDefense = 1;
    [SerializeField] private int meleeArmor = 1;
    [SerializeField] private int pierceArmor = 1;
    [SerializeField] private int armorPenetration = 0;
    [SerializeField] private float attackRange = 1.85f;
    [SerializeField] private float attackCooldown = 1.15f;
    [SerializeField] private float speedMultiplier = 1f;

    public CombatRole PreferredRole => preferredRole;
    public int DerivedMaxHealth => derivedMaxHealth;
    public int MeleeAttack => meleeAttack;
    public int RangedAttack => rangedAttack;
    public int EffectiveAttack => _villager != null && _villager.IsFatigued
        ? Mathf.Max(1, Mathf.RoundToInt(effectiveAttack * _villager.StaminaAttackMultiplier))
        : effectiveAttack;
    public int EffectiveDefense => effectiveDefense;
    public int MeleeArmor => meleeArmor;
    public int PierceArmor => pierceArmor;
    public int ArmorPenetration => armorPenetration;
    public float AttackRange => attackRange;
    public float AttackCooldown => attackCooldown;
    public float SpeedMultiplier => speedMultiplier * (_villager != null ? _villager.StaminaSpeedMultiplier : 1f);
    public MilitiaTier CurrentMilitiaTier => (MilitiaTier)Mathf.Clamp(KeepBuilding.CurrentKeepLevel, 1, 3);
    public int PowerScore => Mathf.RoundToInt(derivedMaxHealth * 0.35f + EffectiveAttack * 3.5f + (meleeArmor + pierceArmor) * 2.5f + armorPenetration * 2f);
    public bool IsRangedSpecialist => preferredRole == CombatRole.Archer || preferredRole == CombatRole.Crossbowman;
    public bool IsCrossbowSpecialist => preferredRole == CombatRole.Crossbowman;

    public event Action OnStatsChanged;

    private void Awake()
    {
        ResolveReferences();
        if (_villager == null) _villager = GetComponent<RTSVillager>();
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

    public static string GetRomanTier(MilitiaTier tier)
    {
        if (tier == MilitiaTier.Tier3) return "III";
        if (tier == MilitiaTier.Tier2) return "II";
        return "I";
    }

    public static string GetTieredRoleTitle(MilitaryBranch branch, MilitiaTier tier, bool isMounted = false)
    {
        string title;
        switch (branch)
        {
            case MilitaryBranch.Swordsman:
                title = tier == MilitiaTier.Tier3 ? "Champion" : (tier == MilitiaTier.Tier2 ? "Men-at-Arms" : "Levy Swordsman");
                break;
            case MilitaryBranch.Spearman:
                title = tier == MilitiaTier.Tier3 ? "Halberdier" : (tier == MilitiaTier.Tier2 ? "Trained Pikeman" : "Militia Spearman");
                break;
            case MilitaryBranch.Archer:
                title = tier == MilitiaTier.Tier3 ? "Master Bowman" : (tier == MilitiaTier.Tier2 ? "Longbowman" : "Village Archer");
                break;
            case MilitaryBranch.Crossbowman:
                title = tier == MilitiaTier.Tier3 ? "Arbalest" : "Crossbowman";
                break;
            default:
                title = "Villager";
                break;
        }
        return isMounted ? $"Mounted {title}" : title;
    }

    public string GetRoleLabel()
    {
        RTSVillager villager = GetComponent<RTSVillager>();
        bool mounted = villager != null && villager.IsMounted;
        MilitaryBranch branch = villager != null ? villager.CommittedBranch : MilitaryBranch.None;
        if (branch != MilitaryBranch.None)
        {
            MilitiaTier tier = CurrentMilitiaTier;
            return $"{GetTieredRoleTitle(branch, tier, mounted)} [{GetRomanTier(tier)}]";
        }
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

        // Age-Tiered Militia scaling (Tier I = baseline, Tier II = Keep Lv.2, Tier III = Keep Lv.3).
        int ageTier = committed != MilitaryBranch.None ? Mathf.Clamp(KeepBuilding.CurrentKeepLevel, 1, 3) : 1;
        int tierHpBonus = ageTier == 3 ? 60 : (ageTier == 2 ? 25 : 0);
        int tierAtkBonus = ageTier == 3 ? 7 : (ageTier == 2 ? 3 : 0);
        int tierArmorBonus = ageTier == 3 ? 4 : (ageTier == 2 ? 2 : 0);

        derivedMaxHealth = baseMaxHealth
            + meleeExtra * healthPerMeleeLevel
            + cavalryExtra * healthPerCavalryLevel
            + archeryExtra * healthPerArcheryLevel
            + (isMounted ? mountedHealthBonus : 0)
            + tierHpBonus;

        meleeAttack = baseMeleeAttack
            + meleeExtra * attackPerMeleeLevel
            + cavalryExtra * meleeBonusPerCavalryLevel
            + (isMounted ? mountedMeleeChargeBonus : 0)
            + tierAtkBonus;

        int baseRanged = preferredRole == CombatRole.Crossbowman ? baseCrossbowAttack : baseRangedAttack;
        rangedAttack = baseRanged
            + archeryExtra * attackPerArcheryLevel
            + (isMounted ? mountedSkirmishRangedBonus : 0)
            + tierAtkBonus;

        effectiveAttack = IsRangedSpecialist ? rangedAttack : meleeAttack;

        bool hasShield = villager != null && villager.HasShield;
        int armorTier = villager != null ? villager.ArmorTier : 0;
        int armorTierMelee = armorTier >= 2 ? 4 : (armorTier == 1 ? 2 : 0);
        int armorTierPierce = armorTier >= 2 ? 3 : (armorTier == 1 ? 1 : 0);

        meleeArmor = baseDefense
            + meleeExtra * defensePerMeleeLevel
            + cavalryExtra * defensePerCavalryLevel
            + archeryExtra * defensePerArcheryLevel
            + (isMounted ? mountedDefenseBonus : 0)
            + (hasShield ? shieldMeleeArmorBonus : 0)
            + armorTierMelee
            + tierArmorBonus;

        pierceArmor = baseDefense
            + meleeExtra
            + cavalryExtra
            + archeryExtra
            + (isMounted ? 1 : 0)
            + (hasShield ? shieldPierceArmorBonus : 0)
            + armorTierPierce
            + tierArmorBonus;

        effectiveDefense = meleeArmor;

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
            health.SetArmor(meleeArmor, pierceArmor);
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
