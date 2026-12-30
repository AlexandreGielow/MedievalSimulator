using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum SiegeEngineType
{
    BatteringRam = 0,
    Mangonel = 1
}

/// <summary>
/// Player-controlled medieval siege engine (Battering Ram or Mangonel Catapult).
/// Uses DamageType.Siege for heavy anti-fortification & AoE bombardment damage,
/// respects FactionUtility.IsHostile for both Single-Player raids and 1v1 LAN matches,
/// and supports direct RTS left-click selection + right-click move/attack orders.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Health))]
public class PlayerSiegeUnit : MonoBehaviour
{
    public static readonly List<PlayerSiegeUnit> ActiveSiegeUnits = new List<PlayerSiegeUnit>(16);

    [Header("Identity & Faction")]
    public SiegeEngineType engineType = SiegeEngineType.BatteringRam;
    public int factionId = FactionUtility.Player1FactionId;
    [Range(1, 3)] public int unitTier = 1;

    [Header("References")]
    public Health health;
    public GameObject selectionRing;
    public Transform animatedPart; // Swinging ram beam or catapult throwing arm

    [Header("Combat Stats")]
    public int siegeDamage = 45;
    public float attackRange = 3.2f;
    public float attackCooldown = 2.6f;
    public float splashRadius = 0f; // > 0 for Mangonel AoE boulder splash
    public float autoAggroRadius = 18f;

    private NavMeshAgent _agent;
    private GameObject _attackTarget;
    private float _nextAttackTime;
    private float _animTimer;
    private Quaternion _animatedBaseRot = Quaternion.identity;
    private Vector3 _animatedBasePos;
    private bool _isSelected;
    private bool _isAttackMoving;
    private Vector3 _attackMoveDest;
    private bool _isHoldingPosition;

    public bool IsAlive => health == null || health.IsAlive;
    public bool IsSelected => _isSelected;
    public bool IsHoldingPosition => _isHoldingPosition;
    public bool IsAttackMoving => _isAttackMoving;
    public string DisplayName => engineType == SiegeEngineType.Mangonel ? "Catapult" : "Battering Ram";
    public string GetTierRoman() => unitTier >= 3 ? "III" : (unitTier == 2 ? "II" : "I");
    public string GetTierBadgeHex() => unitTier >= 3 ? "#FF5E45" : (unitTier == 2 ? "#FFD966" : "#D0D4DA");
    public string GetTieredDisplayName(bool includeBadge = true) => includeBadge ? $"{DisplayName} [{GetTierRoman()}]" : DisplayName;

    public int PowerScore
    {
        get
        {
            int maxHp = health != null ? health.maxHealth : (engineType == SiegeEngineType.Mangonel ? 240 : 450);
            int mArm = health != null ? health.meleeArmor : 4;
            int pArm = health != null ? health.pierceArmor : 8;
            return Mathf.RoundToInt(maxHp * 0.35f + siegeDamage * 3.5f + (mArm + pArm) * 2.5f);
        }
    }

    public void ApplyUnitTier(int tier)
    {
        unitTier = Mathf.Clamp(tier, 1, 3);
        ApplyTypeStats();
    }

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        if (health == null) health = GetComponent<Health>();

        if (animatedPart != null)
        {
            _animatedBaseRot = animatedPart.localRotation;
            _animatedBasePos = animatedPart.localPosition;
        }

        ApplyTypeStats();
        SetSelected(false);
    }

    private void OnEnable()
    {
        if (!ActiveSiegeUnits.Contains(this)) ActiveSiegeUnits.Add(this);
        if (health != null)
        {
            health.OnDied -= HandleDied;
            health.OnDied += HandleDied;
        }
    }

    private void OnDisable()
    {
        ActiveSiegeUnits.Remove(this);
        if (health != null) health.OnDied -= HandleDied;
    }

    public void ApplyTypeStats()
    {
        if (unitTier <= 1)
        {
            unitTier = Mathf.Clamp(KeepBuilding.CurrentKeepLevel, 1, 3);
        }

        float dmgMult = unitTier >= 3 ? 1.32f : (unitTier == 2 ? 1.15f : 1f);
        float hpMult = unitTier >= 3 ? 1.35f : (unitTier == 2 ? 1.15f : 1f);
        int armBonus = unitTier >= 3 ? 2 : (unitTier == 2 ? 1 : 0);

        if (engineType == SiegeEngineType.Mangonel)
        {
            siegeDamage = Mathf.RoundToInt(38 * dmgMult);
            attackRange = 24f;
            attackCooldown = 3.8f;
            splashRadius = 3.8f;
            autoAggroRadius = 26f;
            if (_agent != null) _agent.speed = 2.1f;
            if (health != null)
            {
                health.SetMaxHealth(Mathf.RoundToInt(240 * hpMult), healDelta: false);
                health.SetArmor(2 + armBonus, 4 + armBonus);
            }
        }
        else
        {
            siegeDamage = Mathf.RoundToInt(48 * dmgMult);
            attackRange = 3.2f;
            attackCooldown = 2.4f;
            splashRadius = 0f;
            autoAggroRadius = 16f;
            if (_agent != null) _agent.speed = 2.4f;
            if (health != null)
            {
                health.SetMaxHealth(Mathf.RoundToInt(450 * hpMult), healDelta: false);
                health.SetArmor(6 + armBonus, 12 + armBonus); // Heavy arrow-resistant roof canopy
            }
        }
    }

    public void SetSelected(bool selected)
    {
        _isSelected = selected;
        if (selectionRing != null) selectionRing.SetActive(selected);
    }

    public void CommandMoveTo(Vector3 destination)
    {
        if (!IsAlive || _agent == null || !_agent.isOnNavMesh) return;
        _attackTarget = null;
        _isAttackMoving = false;
        _isHoldingPosition = false;
        _agent.isStopped = false;
        _agent.stoppingDistance = 0.8f;
        _agent.SetDestination(destination);
    }

    public void CommandAttackMove(Vector3 destination)
    {
        if (!IsAlive || _agent == null || !_agent.isOnNavMesh) return;
        _attackTarget = null;
        _isHoldingPosition = false;
        _isAttackMoving = true;
        _attackMoveDest = destination;
        _agent.isStopped = false;
        _agent.stoppingDistance = 0.8f;
        _agent.SetDestination(destination);
    }

    public void CommandHoldPosition(bool hold)
    {
        _isHoldingPosition = hold;
        if (hold)
        {
            _isAttackMoving = false;
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.ResetPath();
                _agent.isStopped = true;
            }
        }
    }

    public void CommandAttack(GameObject target)
    {
        if (!IsAlive || target == null) return;
        _isHoldingPosition = false;
        _isAttackMoving = false;
        _attackTarget = target;
        if (_agent != null && _agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.stoppingDistance = Mathf.Max(1.2f, attackRange * 0.85f);
            _agent.SetDestination(target.transform.position);
        }
    }

    private void Update()
    {
        if (!IsAlive) return;

        UpdatePartAnimation();

        // Drop dead/destroyed targets cleanly.
        if (_attackTarget != null && !IsTargetAlive(_attackTarget))
        {
            _attackTarget = null;
        }

        // During Attack-Move, scan for hostiles along the march and resume marching when cleared.
        if (_attackTarget == null)
        {
            bool atRest = _agent == null || !_agent.hasPath || _agent.remainingDistance < 1.2f;
            if (_isAttackMoving || atRest || _isHoldingPosition)
            {
                GameObject cand = FindNearestHostileTarget();
                if (cand != null)
                {
                    if (!_isHoldingPosition || HorizontalDist(transform.position, GetTargetHitPoint(cand)) <= attackRange + 0.5f)
                    {
                        _attackTarget = cand;
                    }
                }
            }

            if (_attackTarget == null && _isAttackMoving && _agent != null && _agent.isOnNavMesh)
            {
                if (HorizontalDist(transform.position, _attackMoveDest) <= 1.6f)
                {
                    _isAttackMoving = false;
                    _agent.ResetPath();
                }
                else if (!_agent.hasPath || _agent.isStopped)
                {
                    _agent.isStopped = false;
                    _agent.stoppingDistance = 0.8f;
                    _agent.SetDestination(_attackMoveDest);
                }
            }
        }

        if (_attackTarget == null) return;

        Vector3 targetPos = GetTargetHitPoint(_attackTarget);
        float dist = HorizontalDist(transform.position, targetPos);

        if (dist <= attackRange + 0.5f)
        {
            if (_agent != null && _agent.isOnNavMesh) _agent.isStopped = true;

            Vector3 look = targetPos - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 6f);
            }

            if (Time.time >= _nextAttackTime)
            {
                _nextAttackTime = Time.time + attackCooldown;
                _animTimer = 0.65f;
                FireSiegeStrike(_attackTarget, targetPos);
            }
        }
        else if (_isHoldingPosition)
        {
            // Hold Position: do not chase targets outside attack range.
            _attackTarget = null;
        }
        else if (_agent != null && _agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.SetDestination(targetPos);
        }
    }

    private void FireSiegeStrike(GameObject target, Vector3 targetPos)
    {
        if (engineType == SiegeEngineType.Mangonel)
        {
            // Launch a visible high-arcing stone boulder that triggers AoE splash damage on impact!
            StartCoroutine(FlyCatapultBoulder(targetPos));
            VillageAudioManager.PlaySfx(VillageSfx.RamImpact, transform.position, 0.75f);
        }
        else
        {
            ApplyDirectSiegeDamage(target, siegeDamage);
            VillageAudioManager.PlaySfx(VillageSfx.RamImpact, targetPos, 0.95f);
        }
    }

    private System.Collections.IEnumerator FlyCatapultBoulder(Vector3 impactPos)
    {
        Vector3 startPos = animatedPart != null ? animatedPart.position + Vector3.up * 1.8f : transform.position + Vector3.up * 2.2f;
        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.name = "CatapultBoulder";
        rock.transform.position = startPos;
        rock.transform.localScale = Vector3.one * 0.52f;
        Collider c = rock.GetComponent<Collider>();
        if (c != null) Destroy(c);

        float dist = HorizontalDist(startPos, impactPos);
        float flightTime = Mathf.Clamp(dist / 16f, 0.55f, 1.45f);
        float arcHeight = Mathf.Clamp(dist * 0.30f, 3.2f, 8.5f);

        float elapsed = 0f;
        while (elapsed < flightTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / flightTime);
            Vector3 p = Vector3.Lerp(startPos, impactPos, t);
            p.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
            if (rock != null) rock.transform.position = p;
            yield return null;
        }

        if (rock != null) Destroy(rock);
        if (this == null || !IsAlive) yield break;

        VillageAudioManager.PlaySfx(VillageSfx.RamImpact, impactPos, 1.0f);
        FloatingTextHUD.SpawnCombatBadge(impactPos, "SIEGE!", new Color(1f, 0.56f, 0.22f, 1f));
        ApplyAoESplash(impactPos);
    }

    private void ApplyAoESplash(Vector3 center)
    {
        // Damage all hostile EnemyUnits in splash radius.
        IReadOnlyList<EnemyUnit> enemies = EnemyUnit.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyUnit e = enemies[i];
            if (e == null || !e.IsAlive) continue;
            if (!FactionUtility.IsHostile(factionId, e.factionId)) continue;
            if (HorizontalDist(center, e.transform.position) <= splashRadius)
            {
                ApplyDirectSiegeDamage(e.gameObject, siegeDamage);
            }
        }

        // In 1v1 PvP mode, also damage hostile villagers & defensive structures in splash radius.
        if (!FactionUtility.CoopAlliedPlayers)
        {
            RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
            for (int i = 0; i < villagers.Length; i++)
            {
                RTSVillager v = villagers[i];
                if (v == null || !v.IsAlive || !FactionUtility.IsHostile(factionId, v.factionId)) continue;
                if (HorizontalDist(center, v.transform.position) <= splashRadius)
                {
                    ApplyDirectSiegeDamage(v.gameObject, siegeDamage);
                }
            }
        }

        DefensiveStructure[] defs = FindObjectsByType<DefensiveStructure>();
        for (int i = 0; i < defs.Length; i++)
        {
            DefensiveStructure d = defs[i];
            if (d == null || d.currentHealth <= 0 || !FactionUtility.IsHostile(factionId, d.factionId)) continue;
            if (HorizontalDist(center, d.transform.position) <= splashRadius + 1.5f)
            {
                d.TakeDamage(siegeDamage);
            }
        }
    }

    private void ApplyDirectSiegeDamage(GameObject target, int rawDmg)
    {
        if (target == null) return;

        int finalDmg = CombatMath.CalculateDamage(
            gameObject, target, rawDmg, DamageType.Siege, SkillType.Combat,
            transform.position, target.transform.position, applyTechBonus: false,
            out float armorIgnore, out _);

        Health h = target.GetComponentInParent<Health>();
        if (h != null && h.IsAlive)
        {
            h.TakeDamage(finalDmg, gameObject, DamageType.Siege, armorIgnore, flatArmorPenetration: 4);
            return;
        }

        DefensiveStructure def = target.GetComponentInParent<DefensiveStructure>();
        if (def != null && def.currentHealth > 0)
        {
            def.TakeDamage(finalDmg);
        }
    }

    private void SpawnBoulderImpact(Vector3 impactPos)
    {
        // Lightweight short-lived boulder visual at impact point.
        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.name = "MangonelBoulderImpact";
        rock.transform.position = impactPos + Vector3.up * 0.4f;
        rock.transform.localScale = Vector3.one * 0.65f;
        Collider c = rock.GetComponent<Collider>();
        if (c != null) Destroy(c);
        FloatingTextHUD.SpawnCombatBadge(impactPos, "SIEGE!", new Color(1f, 0.56f, 0.22f, 1f));
        Destroy(rock, 0.45f);
    }

    private void UpdatePartAnimation()
    {
        if (animatedPart == null || _animTimer <= 0f) return;
        _animTimer = Mathf.Max(0f, _animTimer - Time.deltaTime);
        float t = _animTimer / 0.65f;

        if (engineType == SiegeEngineType.Mangonel)
        {
            float swing = Mathf.Sin(t * Mathf.PI) * 65f;
            animatedPart.localRotation = _animatedBaseRot * Quaternion.Euler(-swing, 0f, 0f);
        }
        else
        {
            float thrust = Mathf.Sin(t * Mathf.PI) * 0.55f;
            animatedPart.localPosition = _animatedBasePos + Vector3.forward * thrust;
        }
    }

    private GameObject FindNearestHostileTarget()
    {
        GameObject best = null;
        float bestSq = autoAggroRadius * autoAggroRadius;

        IReadOnlyList<EnemyUnit> enemies = EnemyUnit.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyUnit e = enemies[i];
            if (e == null || !e.IsAlive || !FactionUtility.IsHostile(factionId, e.factionId)) continue;
            float dSq = HorizontalDistSq(transform.position, e.transform.position);
            if (dSq < bestSq) { bestSq = dSq; best = e.gameObject; }
        }

        return best;
    }

    private static bool IsTargetAlive(GameObject target)
    {
        if (target == null || !target.activeInHierarchy) return false;
        Health h = target.GetComponentInParent<Health>();
        if (h != null) return h.IsAlive;
        DefensiveStructure d = target.GetComponentInParent<DefensiveStructure>();
        if (d != null) return d.currentHealth > 0;
        return false;
    }

    private static Vector3 GetTargetHitPoint(GameObject target)
    {
        Collider col = target.GetComponentInChildren<Collider>();
        return col != null ? col.bounds.center : target.transform.position;
    }

    private void HandleDied(GameObject killer)
    {
        SetSelected(false);
        InventoryHUD.ShowStatusMessage($"{DisplayName} destroyed!", 2.5f);
        Destroy(gameObject, 0.25f);
    }

    private static float HorizontalDist(Vector3 a, Vector3 b) => Mathf.Sqrt(HorizontalDistSq(a, b));
    private static float HorizontalDistSq(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return dx * dx + dz * dz;
    }
}
