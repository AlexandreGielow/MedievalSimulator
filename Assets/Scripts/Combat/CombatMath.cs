using UnityEngine;

/// <summary>
/// Shared combat math utilities, including High Ground / Elevation Advantage
/// damage multipliers for hillside skirmishes and Watchtower defense.
/// </summary>
public static class CombatMath
{
    public const float BonusPerMeter = 0.10f;
    public const float DeadzoneMeters = 0.40f;
    public const float MinElevationMultiplier = 0.75f; // Max -25% penalty attacking uphill
    public const float MaxElevationMultiplier = 1.35f; // Max +35% bonus attacking from high ground

    /// <summary>
    /// Computes the clamped elevation damage multiplier based on (attacker.y - target.y).
    /// Flat terrain within +/-0.40m returns 1.0x; hills and towers grant up to +35% bonus
    /// while attacking uphill incurs up to -25% penalty.
    /// </summary>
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

    /// <summary>
    /// Applies elevation advantage to baseDamage, guaranteeing at least 1 damage for positive hits.
    /// </summary>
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

    /// <summary>
    /// Applies both unlocked Technology damage multipliers (Forged Blades / Fletching)
    /// and Elevation Advantage for player villager combat attacks.
    /// </summary>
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
    /// Estimates a unit's tactical elevation bonus relative to the flat village valley (Y = 0).
    /// </summary>
    public static int GetHighGroundBonusPercent(Vector3 unitPosition)
    {
        float groundY = TerrainUtility.SampleHeight(unitPosition);
        float mult = GetElevationMultiplier(new Vector3(0f, groundY, 0f), Vector3.zero);
        return Mathf.RoundToInt((mult - 1f) * 100f);
    }
}
