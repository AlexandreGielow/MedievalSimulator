using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Simple autonomous enemy raider AI that marches toward the village (respecting river
/// choke points & bridges), engages militia/villagers in aggro range, and hacks through
/// blocking DefensiveStructures (Palisade Walls, closed Wooden Gates, Watchtowers).
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Health))]
[RequireComponent(typeof(VillagerToolController))]
public class EnemyUnit : MonoBehaviour
{
    public static readonly List<EnemyUnit> ActiveEnemies = new List<EnemyUnit>(24);

    public enum EnemyState
    {
        Advancing,
        ChasingVillager,
        AttackingVillager,
        AttackingDefense,
        Dead
    }

    [Header("References")]
    public Health health;
    public VillagerToolController toolController;

    [Header("Combat Tuning")]
    public int attackDamage = 12;
    public float attackRange = 1.95f;
    public float attackCooldown = 1.35f;
    public float aggroRadius = 14f;
    public float defenseBreachRadius = 4.2f;
    public ToolType weaponType = ToolType.Sword;

    [Header("State (Read Only)")]
    [SerializeField] private EnemyState currentState = EnemyState.Advancing;

    private NavMeshAgent _agent;
    private RTSVillager _targetVillager;
    private DefensiveStructure _targetDefense;
    private Transform _villageHeart;
    private float _attackTimer;
    private float _scanTimer;
    private float _repathTimer;

    public EnemyState CurrentState => currentState;
    public bool IsAlive => currentState != EnemyState.Dead && (health == null || health.IsAlive);

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        if (health == null) health = GetComponent<Health>();
        if (toolController == null) toolController = GetComponent<VillagerToolController>();
    }

    private void OnEnable()
    {
        if (!ActiveEnemies.Contains(this))
        {
            ActiveEnemies.Add(this);
        }

        if (health != null)
        {
            health.OnDamaged -= HandleDamaged;
            health.OnDamaged += HandleDamaged;
            health.OnDied -= HandleDied;
            health.OnDied += HandleDied;
        }
    }

    private void Start()
    {
        ResolveVillageHeart();
        if (toolController != null)
        {
            toolController.EquipTool(weaponType);
            toolController.SetSwinging(false);
        }

        MoveTowardVillageHeart();
    }

    private void OnDisable()
    {
        ActiveEnemies.Remove(this);

        if (health != null)
        {
            health.OnDamaged -= HandleDamaged;
            health.OnDied -= HandleDied;
        }
    }

    private void Update()
    {
        if (!IsAlive || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        if (_attackTimer > 0f)
        {
            _attackTimer -= Time.deltaTime;
        }

        _scanTimer -= Time.deltaTime;
        _repathTimer -= Time.deltaTime;

        switch (currentState)
        {
            case EnemyState.Advancing:
                UpdateAdvancing();
                break;

            case EnemyState.ChasingVillager:
                UpdateChasingVillager();
                break;

            case EnemyState.AttackingVillager:
                UpdateAttackingVillager();
                break;

            case EnemyState.AttackingDefense:
                UpdateAttackingDefense();
                break;
        }
    }

    private void UpdateAdvancing()
    {
        if (toolController != null) toolController.SetSwinging(false);

        if (_scanTimer <= 0f)
        {
            _scanTimer = 0.45f;

            // 1. Check for nearby reachable villagers / militia first.
            RTSVillager nearest = FindNearestVillager(aggroRadius);
            if (nearest != null)
            {
                EngageVillager(nearest);
                return;
            }

            // 2. Check if a defensive wall/gate/tower blocks our path or is right in front of us.
            DefensiveStructure blocking = FindBlockingDefense();
            if (blocking != null)
            {
                EngageDefense(blocking);
                return;
            }
        }

        if (_repathTimer <= 0f)
        {
            _repathTimer = 1.2f;
            MoveTowardVillageHeart();
        }
    }

    private void UpdateChasingVillager()
    {
        if (_targetVillager == null || !_targetVillager.IsAlive || !_targetVillager.gameObject.activeInHierarchy)
        {
            _targetVillager = null;
            currentState = EnemyState.Advancing;
            MoveTowardVillageHeart();
            return;
        }

        if (toolController != null) toolController.SetSwinging(false);

        float dist = HorizontalDistance(transform.position, _targetVillager.transform.position);
        if (dist <= attackRange)
        {
            _agent.ResetPath();
            currentState = EnemyState.AttackingVillager;
            return;
        }

        // If a defensive structure sits directly between us and the villager, breach it first.
        if (_scanTimer <= 0f)
        {
            _scanTimer = 0.6f;
            if (_agent.pathStatus == NavMeshPathStatus.PathPartial || _agent.pathStatus == NavMeshPathStatus.PathInvalid)
            {
                DefensiveStructure blocking = FindBlockingDefense();
                if (blocking != null)
                {
                    EngageDefense(blocking);
                    return;
                }
            }
        }

        if (_repathTimer <= 0f)
        {
            _repathTimer = 0.35f;
            _agent.SetDestination(_targetVillager.transform.position);
        }
    }

    private void UpdateAttackingVillager()
    {
        if (_targetVillager == null || !_targetVillager.IsAlive || !_targetVillager.gameObject.activeInHierarchy)
        {
            _targetVillager = null;
            if (toolController != null) toolController.SetSwinging(false);
            currentState = EnemyState.Advancing;
            MoveTowardVillageHeart();
            return;
        }

        float dist = HorizontalDistance(transform.position, _targetVillager.transform.position);
        if (dist > attackRange + 0.55f)
        {
            if (toolController != null) toolController.SetSwinging(false);
            currentState = EnemyState.ChasingVillager;
            _agent.SetDestination(_targetVillager.transform.position);
            return;
        }

        FaceTarget(_targetVillager.transform.position);
        if (toolController != null) toolController.SetSwinging(true);

        if (_attackTimer <= 0f)
        {
            _attackTimer = attackCooldown;
            if (_targetVillager.health != null)
            {
                int finalDmg = CombatMath.ApplyElevationAdvantage(attackDamage, transform.position, _targetVillager.transform.position, out _);
                _targetVillager.health.TakeDamage(finalDmg, gameObject);
            }
        }
    }

    private void UpdateAttackingDefense()
    {
        if (_targetDefense == null || !_targetDefense.isActiveAndEnabled || _targetDefense.currentHealth <= 0 ||
            (_targetDefense.defenseType == DefenseType.Gate && _targetDefense.isOpen))
        {
            _targetDefense = null;
            if (toolController != null) toolController.SetSwinging(false);
            currentState = EnemyState.Advancing;
            MoveTowardVillageHeart();
            return;
        }

        // Switch to nearby melee defender if one runs up to engage us!
        if (_scanTimer <= 0f)
        {
            _scanTimer = 0.65f;
            RTSVillager closeDefender = FindNearestVillager(3.2f);
            if (closeDefender != null)
            {
                EngageVillager(closeDefender);
                return;
            }
        }

        Collider col = _targetDefense.GetComponent<Collider>();
        Vector3 hitPoint = col != null && col.enabled ? col.ClosestPoint(transform.position) : _targetDefense.transform.position;
        float dist = HorizontalDistance(transform.position, hitPoint);

        if (dist > attackRange + 0.45f)
        {
            if (toolController != null) toolController.SetSwinging(false);
            if (_repathTimer <= 0f)
            {
                _repathTimer = 0.5f;
                Vector3 approach = hitPoint + (transform.position - hitPoint).normalized * 0.9f;
                approach.y = TerrainUtility.SampleHeight(approach);
                if (NavMesh.SamplePosition(approach, out NavMeshHit navHit, 4f, NavMesh.AllAreas))
                {
                    _agent.SetDestination(navHit.position);
                }
            }

            return;
        }

        _agent.ResetPath();
        FaceTarget(_targetDefense.transform.position);
        if (toolController != null) toolController.SetSwinging(true);

        if (_attackTimer <= 0f)
        {
            _attackTimer = attackCooldown;
            int finalDmg = CombatMath.ApplyElevationAdvantage(attackDamage, transform.position, _targetDefense.transform.position, out _);
            _targetDefense.TakeDamage(finalDmg);
        }
    }

    private void EngageVillager(RTSVillager villager)
    {
        _targetVillager = villager;
        _targetDefense = null;
        currentState = EnemyState.ChasingVillager;
        _repathTimer = 0.35f;
        _agent.SetDestination(villager.transform.position);
    }

    private void EngageDefense(DefensiveStructure defense)
    {
        _targetDefense = defense;
        _targetVillager = null;
        currentState = EnemyState.AttackingDefense;
        _repathTimer = 0f;
    }

    private void MoveTowardVillageHeart()
    {
        ResolveVillageHeart();
        Vector3 dest = _villageHeart != null ? _villageHeart.position : Vector3.zero;
        if (NavMesh.SamplePosition(dest, out NavMeshHit hit, 6f, NavMesh.AllAreas))
        {
            _agent.SetDestination(hit.position);
        }
        else
        {
            _agent.SetDestination(dest);
        }
    }

    private RTSVillager FindNearestVillager(float maxRadius)
    {
        RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        RTSVillager best = null;
        float bestDistSq = maxRadius * maxRadius;

        for (int i = 0; i < all.Length; i++)
        {
            RTSVillager v = all[i];
            if (v == null || !v.IsAlive || !v.gameObject.activeInHierarchy) continue;

            float dSq = HorizontalDistSq(transform.position, v.transform.position);
            // Slightly prioritize mustered militia over civilians.
            float scoreSq = v.IsMustered ? dSq * 0.75f : dSq;
            if (dSq <= maxRadius * maxRadius && scoreSq < bestDistSq)
            {
                bestDistSq = scoreSq;
                best = v;
            }
        }

        return best;
    }

    private DefensiveStructure FindBlockingDefense()
    {
        DefensiveStructure[] defenses = FindObjectsByType<DefensiveStructure>(FindObjectsSortMode.None);
        if (defenses == null || defenses.Length == 0)
        {
            return null;
        }

        bool pathBlocked = _agent.pathStatus == NavMeshPathStatus.PathPartial || _agent.pathStatus == NavMeshPathStatus.PathInvalid;
        float searchRadius = pathBlocked ? 18f : defenseBreachRadius;
        float bestDistSq = searchRadius * searchRadius;
        DefensiveStructure best = null;

        for (int i = 0; i < defenses.Length; i++)
        {
            DefensiveStructure d = defenses[i];
            if (d == null || !d.isActiveAndEnabled || d.currentHealth <= 0) continue;
            if (d.defenseType == DefenseType.Gate && d.isOpen) continue;

            Collider col = d.GetComponent<Collider>();
            Vector3 nearest = col != null && col.enabled ? col.ClosestPoint(transform.position) : d.transform.position;
            float dSq = HorizontalDistSq(transform.position, nearest);

            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = d;
            }
        }

        return best;
    }

    private void HandleDamaged(int effectiveDamage, GameObject attacker)
    {
        if (!IsAlive || attacker == null)
        {
            return;
        }

        RTSVillager attackingVillager = attacker.GetComponent<RTSVillager>();
        if (attackingVillager != null && attackingVillager.IsAlive)
        {
            // Retaliate against attackers if not already in melee range of another defender.
            if (_targetVillager == null || HorizontalDistance(transform.position, _targetVillager.transform.position) > attackRange + 1.0f)
            {
                EngageVillager(attackingVillager);
            }
        }
    }

    private void HandleDied(GameObject killer)
    {
        currentState = EnemyState.Dead;
        ActiveEnemies.Remove(this);

        if (toolController != null)
        {
            toolController.SetSwinging(false);
        }

        if (_agent != null)
        {
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _agent.enabled = false;
        }

        Collider col = GetComponent<Collider>();
        if (col != null) col.enabled = false;

        if (ActiveEnemies.Count == 0)
        {
            InventoryHUD.ShowStatusMessage("Raid defeated!", 3.2f);
        }

        Destroy(gameObject, 0.35f);
    }

    private void FaceTarget(Vector3 targetPos)
    {
        Vector3 dir = targetPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
    }

    private void ResolveVillageHeart()
    {
        if (_villageHeart != null) return;
        GameObject cf = GameObject.Find("Campfire");
        if (cf != null) _villageHeart = cf.transform;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        return Mathf.Sqrt(HorizontalDistSq(a, b));
    }

    private static float HorizontalDistSq(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return dx * dx + dz * dz;
    }
}
