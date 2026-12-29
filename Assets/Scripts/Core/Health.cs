using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reusable health, defense mitigation, out-of-combat regeneration, and death component.
/// Attachable to villagers, enemy raiders, wildlife, or structures (composition over inheritance).
/// </summary>
public class Health : MonoBehaviour
{
    public static readonly List<Health> ActiveInstances = new List<Health>(32);
    [Header("Health Settings")]
    [Min(1)] public int baseMaxHealth = 80;
    [Min(1)] public int maxHealth = 80;
    [Min(0)] public int currentHealth = 80;
    [Min(0)] public int defense = 1;
    [Min(0)] public int meleeArmor = 1;
    [Min(0)] public int pierceArmor = 1;

    [Header("Out-of-Combat Regeneration")]
    public bool enablePassiveRegen = true;
    [Min(0f)] public float regenDelayAfterDamage = 10f;
    [Min(0f)] public float regenPerSecond = 1.5f;

    [Header("Death Behavior")]
    public bool destroyOnDeath = false;

    private float _lastDamagedTime = -999f;
    private float _regenAccumulator;
    private bool _hasDied;
    private bool _initialized;

    public bool IsAlive => currentHealth > 0;
    public bool IsDead => currentHealth <= 0;
    public float NormalizedHealth => maxHealth > 0 ? Mathf.Clamp01((float)currentHealth / maxHealth) : 0f;

    /// <summary>Fired whenever currentHealth or maxHealth changes: (currentHealth, maxHealth).</summary>
    public event Action<int, int> OnHealthChanged;

    /// <summary>Fired when effective damage is taken: (effectiveDamage, attacker).</summary>
    public event Action<int, GameObject> OnDamaged;

    /// <summary>Fired when healed: (healedAmount).</summary>
    public event Action<int> OnHealed;

    /// <summary>Fired once when health reaches 0: (killer).</summary>
    public event Action<GameObject> OnDied;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        EnsureInitialized();
        if (!ActiveInstances.Contains(this))
        {
            ActiveInstances.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveInstances.Remove(this);
    }

    private void Update()
    {
        if (!enablePassiveRegen || IsDead || currentHealth >= maxHealth || regenPerSecond <= 0f)
        {
            return;
        }

        if (Time.time - _lastDamagedTime < regenDelayAfterDamage)
        {
            return;
        }

        _regenAccumulator += regenPerSecond * Time.deltaTime;
        if (_regenAccumulator >= 1f)
        {
            int whole = Mathf.FloorToInt(_regenAccumulator);
            _regenAccumulator -= whole;
            Heal(whole);
        }
    }

    /// <summary>
    /// Applies raw damage reduced by defense (minus optional armorPenetration, minimum 1 damage for any positive hit).
    /// Returns the actual effective damage dealt.
    /// </summary>
    public int TakeDamage(int rawDamage, GameObject attacker = null, int armorPenetration = 0)
    {
        return TakeDamage(rawDamage, attacker, DamageType.Melee, 0f, armorPenetration);
    }

    /// <summary>
    /// Applies raw damage using split MeleeArmor / PierceArmor (with optional fractional armor pierce
    /// such as Crossbowman bolts ignoring 50% of PierceArmor/shield reduction).
    /// </summary>
    public int TakeDamage(int rawDamage, GameObject attacker, DamageType damageType, float armorIgnoreFraction = 0f, int flatArmorPenetration = 0)
    {
        EnsureInitialized();
        if (rawDamage <= 0 || IsDead)
        {
            return 0;
        }

        int baseArmor;
        if (damageType == DamageType.Pierce)
        {
            baseArmor = Mathf.Max(0, pierceArmor);
        }
        else if (damageType == DamageType.Siege)
        {
            baseArmor = Mathf.Max(0, meleeArmor / 2);
        }
        else
        {
            baseArmor = Mathf.Max(0, meleeArmor > 0 ? meleeArmor : defense);
        }

        float afterFrac = baseArmor * (1f - Mathf.Clamp01(armorIgnoreFraction));
        int effectiveDefense = Mathf.Max(0, Mathf.RoundToInt(afterFrac) - Mathf.Max(0, flatArmorPenetration));
        int effectiveDamage = Mathf.Max(1, rawDamage - effectiveDefense);
        int prev = currentHealth;
        currentHealth = Mathf.Max(0, currentHealth - effectiveDamage);
        int dealt = prev - currentHealth;

        _lastDamagedTime = Time.time;
        _regenAccumulator = 0f;

        if (dealt > 0)
        {
            bool isPlayerSide = GetComponent<EnemyUnit>() == null;
            FloatingTextHUD.SpawnDamage(transform.position, dealt, isPlayerSide);
            OnDamaged?.Invoke(dealt, attacker);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        if (currentHealth <= 0 && !_hasDied)
        {
            _hasDied = true;
            OnDied?.Invoke(attacker);

            if (destroyOnDeath)
            {
                Destroy(gameObject);
            }
        }

        return dealt;
    }

    /// <summary>
    /// Restores health up to maxHealth. Returns actual HP healed.
    /// </summary>
    public int Heal(int amount)
    {
        EnsureInitialized();
        if (amount <= 0 || IsDead || currentHealth >= maxHealth)
        {
            return 0;
        }

        int prev = currentHealth;
        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        int healed = currentHealth - prev;

        if (healed > 0)
        {
            OnHealed?.Invoke(healed);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        return healed;
    }

    /// <summary>
    /// Updates maxHealth (e.g., when combat skills level up), optionally adding any increase to currentHealth.
    /// </summary>
    public void SetMaxHealth(int newMaxHealth, bool healDelta = true)
    {
        EnsureInitialized();
        int clampedMax = Mathf.Max(1, newMaxHealth);
        if (clampedMax == maxHealth)
        {
            return;
        }

        int prevMax = maxHealth;
        maxHealth = clampedMax;

        if (IsAlive)
        {
            if (healDelta && clampedMax > prevMax)
            {
                currentHealth = Mathf.Min(maxHealth, currentHealth + (clampedMax - prevMax));
            }
            else
            {
                currentHealth = Mathf.Min(maxHealth, currentHealth);
            }
        }

        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    public void SetDefense(int newDefense)
    {
        defense = Mathf.Max(0, newDefense);
        meleeArmor = defense;
        pierceArmor = defense;
    }

    public void SetArmor(int newMeleeArmor, int newPierceArmor)
    {
        meleeArmor = Mathf.Max(0, newMeleeArmor);
        pierceArmor = Mathf.Max(0, newPierceArmor);
        defense = meleeArmor;
    }

    /// <summary>
    /// Directly restores saved health state (used by SaveGameManager on Quick Load).
    /// </summary>
    public void RestoreHealth(int savedCurrentHealth, int savedMaxHealth = -1)
    {
        EnsureInitialized();
        if (savedMaxHealth > 0)
        {
            maxHealth = Mathf.Max(1, savedMaxHealth);
        }

        currentHealth = Mathf.Clamp(savedCurrentHealth, 0, maxHealth);
        _hasDied = currentHealth <= 0;
        _regenAccumulator = 0f;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    private void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        maxHealth = Mathf.Max(1, maxHealth > 0 ? maxHealth : baseMaxHealth);
        currentHealth = Mathf.Clamp(currentHealth > 0 ? currentHealth : maxHealth, 0, maxHealth);
        _hasDied = currentHealth <= 0;
    }
}
