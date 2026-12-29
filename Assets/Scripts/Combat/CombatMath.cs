using UnityEngine;

public enum DamageType
{
    Melee = 0,
    Pierce = 1,
    Siege = 2
}

/// <summary>
/// Centralized AoE-style dynamic combat math combining:
/// - High Ground / Elevation Advantage (+10%/m up to +35%, -10%/m down to -25%)
/// - Technology damage bonuses (Forged Blades / Fletching)
/// - Dynamic Counter Matrix (Spearman -> Mounted +60%, Mounted -> Ranged +40%,
///   Swordsman -> Spearman +25%, Archer -> Shielded -40%, Archer -> Unshielded +25%)
/// - Split MeleeArmor / PierceArmor with Crossbowman 50% armor/shield pierce.
/// </summary>
public static class CombatMath
{
    public const float BonusPerMeter = 0.10f;
    public const float DeadzoneMeters = 0.40f;
    public const float MinElevationMultiplier = 0.75f; // Max -25% penalty attacking uphill
    public const float MaxElevationMultiplier = 1.35f; // Max +35% bonus attacking from high ground

    public static float GetElevationMultiplier(Vector3 attackerPos, Vector3 targetPos)
    {
        float deltaY = attackerPos.y - targetPos.y;
        if (Mathf.Abs(deltaY) <= DeadzoneMeters)
        {
            return 1f;
        }

        float effectiveDelta = deltaY > 0f ? (deltaY - DeadzoneMeters) : (deltaY + DeadzoneMeters);
        return Mathf.Clamp(1f + effectiveDelta * BonusPerMeter, MinElevationMultiplier, MaxElevationMultiplier);
    }

    public static int ApplyElevationAdvantage(int baseDamage, Vector3 attackerPos, Vector3 targetPos, out float multiplier)
    {
        if (baseDamage <= 0)
        {
            multiplier = 1f;
            return 0;
        }

        multiplier = GetElevationMultiplier(attackerPos, targetPos);
        return Mathf.Max(1, Mathf.RoundToInt(baseDamage * multiplier));
    }

    public static int ApplyCombatModifiers(int baseDamage, SkillType attackSkill, Vector3 attackerPos, Vector3 targetPos, out float elevationMultiplier)
    {
        if (baseDamage <= 0)
        {
            elevationMultiplier = 1f;
            return 0;
        }

        float techMult = TechManager.Instance != null
            ? TechManager.Instance.GetDamageMultiplier(attackSkill)
            : 1f;
        elevationMultiplier = GetElevationMultiplier(attackerPos, targetPos);
        return Mathf.Max(1, Mathf.RoundToInt(baseDamage * techMult * elevationMultiplier));
    }

    /// <summary>
    /// Computes the full AoE-style counter multiplier between attacker and target GameObjects.
    /// </summary>
    public static float GetCounterMultiplier(GameObject attackerObj, GameObject targetObj, DamageType damageType, out bool isCrossbowPierce, out bool targetHasShield)
    {
        isCrossbowPierce = false;
        targetHasShield = false;

        MilitaryBranch attBranch = MilitaryBranch.None;
        bool attMounted = false;
        if (attackerObj != null)
        {
            RTSVillager av = attackerObj.GetComponent<RTSVillager>();
            if (av != null)
            {
                attBranch = av.CommittedBranch;
                attMounted = av.IsMounted;
                if (attBranch == MilitaryBranch.None && av.combatStats != null)
                {
                    attBranch = MapRoleToBranch(av.combatStats.PreferredRole);
                }
            }
            else
            {
                EnemyUnit ae = attackerObj.GetComponent<EnemyUnit>();
                if (ae != null)
                {
                    attMounted = ae.isMounted;
                    attBranch = MapRaiderRoleToBranch(ae.raiderRole);
                }
            }
        }

        MilitaryBranch tgtBranch = MilitaryBranch.None;
        bool tgtMounted = false;
        if (targetObj != null)
        {
            RTSVillager tv = targetObj.GetComponent<RTSVillager>();
            if (tv != null)
            {
                tgtBranch = tv.CommittedBranch;
                tgtMounted = tv.IsMounted;
                targetHasShield = tv.HasShield;
                if (tgtBranch == MilitaryBranch.None && tv.combatStats != null)
                {
                    tgtBranch = MapRoleToBranch(tv.combatStats.PreferredRole);
                }
            }
            else
            {
                EnemyUnit te = targetObj.GetComponent<EnemyUnit>();
                if (te != null)
                {
                    targetHasShield = te.hasShield;
                    tgtMounted = te.isMounted;
                    tgtBranch = MapRaiderRoleToBranch(te.raiderRole);
                }
            }
        }

        float mult = 1f;

        // 1. Spearman -> Mounted (+60%)
        if (attBranch == MilitaryBranch.Spearman && tgtMounted)
        {
            mult *= 1.60f;
        }

        // 2. Mounted -> Archer / Crossbowman (+40%)
        if (attMounted && (tgtBranch == MilitaryBranch.Archer || tgtBranch == MilitaryBranch.Crossbowman))
        {
            mult *= 1.40f;
        }

        // 3. Swordsman -> Spearman (+25%)
        if (attBranch == MilitaryBranch.Swordsman && tgtBranch == MilitaryBranch.Spearman)
        {
            mult *= 1.25f;
        }

        // 4. Ranged Pierce vs Shielded / Unshielded
        if (damageType == DamageType.Pierce)
        {
            if (attBranch == MilitaryBranch.Crossbowman)
            {
                // Crossbow bolts pierce 50% of PierceArmor/shield reduction instead of suffering Archer's -40% shield penalty.
                isCrossbowPierce = true;
            }
            else
            {
                // Standard Archer arrows: -40% vs Shielded, +25% vs Unshielded.
                mult *= targetHasShield ? 0.60f : 1.25f;
            }
        }

        return mult;
    }

    private static MilitaryBranch MapRaiderRoleToBranch(RaiderRole role)
    {
        switch (role)
        {
            case RaiderRole.RaiderArcher: return MilitaryBranch.Archer;
            case RaiderRole.RaiderCrossbowman: return MilitaryBranch.Crossbowman;
            case RaiderRole.RaiderSpearman: return MilitaryBranch.Spearman;
            case RaiderRole.RaiderCavalry: return MilitaryBranch.Spearman;
            case RaiderRole.Footman:
            case RaiderRole.ShieldedRaider:
            case RaiderRole.RaiderCaptain:
                return MilitaryBranch.Swordsman;
            default:
                return MilitaryBranch.None;
        }
    }

    /// <summary>
    /// Centralized damage pipeline combining Tech bonus, Elevation Advantage, and Dynamic Counter Matrix.
    /// </summary>
    public static int CalculateDamage(
        GameObject attackerObj,
        GameObject targetObj,
        int baseDamage,
        DamageType damageType,
        SkillType attackSkill,
        Vector3 attackerPos,
        Vector3 targetPos,
        bool applyTechBonus,
        out float armorIgnoreFraction,
        out bool hitShieldedTarget)
    {
        armorIgnoreFraction = 0f;
        hitShieldedTarget = false;
        if (baseDamage <= 0) return 0;

        float techMult = (applyTechBonus && TechManager.Instance != null)
            ? TechManager.Instance.GetDamageMultiplier(attackSkill)
            : 1f;
        float elevMult = GetElevationMultiplier(attackerPos, targetPos);
        float counterMult = GetCounterMultiplier(attackerObj, targetObj, damageType, out bool isXbowPierce, out bool targetShield);

        armorIgnoreFraction = isXbowPierce ? 0.50f : 0f;
        hitShieldedTarget = damageType == DamageType.Pierce && targetShield;

        if (isXbowPierce && targetShield)
        {
            FloatingTextHUD.SpawnCombatBadge(targetPos, "AP!", new Color(0.55f, 0.90f, 1f, 1f));
        }
        else if (hitShieldedTarget)
        {
            FloatingTextHUD.SpawnCombatBadge(targetPos, "BLOCKED!", new Color(0.75f, 0.85f, 0.98f, 1f));
        }
        else if (counterMult >= 1.55f)
        {
            FloatingTextHUD.SpawnCombatBadge(targetPos, "+60% vs CAV", new Color(1f, 0.80f, 0.25f, 1f));
        }
        else if (counterMult >= 1.35f)
        {
            FloatingTextHUD.SpawnCombatBadge(targetPos, "+40% vs RNG", new Color(1f, 0.80f, 0.25f, 1f));
        }
        else if (counterMult >= 1.22f && damageType == DamageType.Melee)
        {
            FloatingTextHUD.SpawnCombatBadge(targetPos, "+25% vs SPR", new Color(1f, 0.85f, 0.35f, 1f));
        }

        return Mathf.Max(1, Mathf.RoundToInt(baseDamage * techMult * elevMult * counterMult));
    }

    public static int GetHighGroundBonusPercent(Vector3 unitPosition)
    {
        float groundY = TerrainUtility.SampleHeight(unitPosition);
        float mult = GetElevationMultiplier(new Vector3(0f, groundY, 0f), Vector3.zero);
        return Mathf.RoundToInt((mult - 1f) * 100f);
    }

    private static MilitaryBranch MapRoleToBranch(CombatRole role)
    {
        switch (role)
        {
            case CombatRole.Archer: return MilitaryBranch.Archer;
            case CombatRole.Crossbowman: return MilitaryBranch.Crossbowman;
            case CombatRole.Spearman:
            case CombatRole.Cavalry: return MilitaryBranch.Spearman;
            case CombatRole.Infantry: return MilitaryBranch.Swordsman;
            default: return MilitaryBranch.None;
        }
    }
}
