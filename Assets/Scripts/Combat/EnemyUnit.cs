using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum RaiderRole
{
    Footman = 0,
    ShieldedRaider = 1,
    RaiderArcher = 2,
    RaiderCaptain = 3,
    RaiderSpearman = 4,
    RaiderCrossbowman = 5,
    RaiderCavalry = 6,
    LootCarrier = 7
}

/// <summary>
/// Simple autonomous enemy raider AI that marches toward the village (respecting river
/// choke points & bridges), engages militia/villagers in aggro range, and hacks through
/// blocking DefensiveStructures (Palisade Walls, closed Wooden Gates, Watchtowers) and the Central Keep.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Health))]
public class EnemyUnit : MonoBehaviour
{
    public static readonly List<EnemyUnit> ActiveEnemies = new List<EnemyUnit>(24);

    public enum EnemyState
    {
        Advancing,
        ChasingVillager,
        AttackingVillager,
        AttackingDefense,
        LootingStorage,
        RetreatingWithLoot,
        Dead
    }

    [Header("References")]
    public Health health;
    public VillagerToolController toolController;

    [Header("Combat Tuning")]
    public int factionId = FactionUtility.RaiderFactionId;
    [Range(1, 3)] public int unitTier = 1;
    public int attackDamage = 12;
    public float attackRange = 1.95f;
    public float attackCooldown = 1.35f;
    public float aggroRadius = 14f;
    public float defenseBreachRadius = 4.2f;
    public ToolType weaponType = ToolType.Sword;
    public RaiderRole raiderRole = RaiderRole.Footman;
    public bool isMounted = false;
    public bool hasShield = false;
    public int meleeArmor = 2;
    public int pierceArmor = 2;

    [Header("Slow Loot Carrier Extraction")]
    public bool isLootCarrier = false;
    public int lootCarryCapacity = 30;
    public float lootLoadDuration = 3.0f;
    [Range(0.35f, 0.85f)] public float loadedSpeedMultiplier = 0.58f;
    public Vector3 extractionPoint;
    public ResourceType carriedLootType = ResourceType.Food;
    public int carriedLootAmount = 0;

    private IResourceStorage _targetLootStorage;
    private float _lootLoadTimer;
    private float _baseCarrierMoveSpeed = 3.4f;
    private GameObject _lootSackProp;
    private static Material _lootSackMat;

    private bool _tierBonusApplied;

    public int EffectiveMeleeArmor => meleeArmor + (hasShield ? 2 : 0);
    public int EffectivePierceArmor => pierceArmor + (hasShield ? 5 : 0);

    public int PowerScore
    {
        get
        {
            int maxHp = health != null ? health.maxHealth : 80;
            int atk = isSiegeRam ? structureDamage : attackDamage;
            return Mathf.RoundToInt(maxHp * 0.35f + atk * 3.5f + (EffectiveMeleeArmor + EffectivePierceArmor) * 2.5f);
        }
    }

    public string GetTierRoman()
    {
        return unitTier >= 3 ? "III" : (unitTier == 2 ? "II" : "I");
    }

    public string GetTierBadgeHex()
    {
        return unitTier >= 3 ? "#FF5E45" : (unitTier == 2 ? "#FFD966" : "#D0D4DA");
    }

    public string GetTieredRoleName(bool includeBadge = true)
    {
        string baseName;
        if (isSiegeRam)
        {
            baseName = unitTier >= 3 ? "Heavy Battering Ram" : (unitTier == 2 ? "Ironclad Ram" : "Battering Ram");
        }
        else
        {
            switch (raiderRole)
            {
                case RaiderRole.ShieldedRaider:
                    baseName = unitTier >= 3 ? "Elite Shieldbearer" : "Shielded Raider";
                    break;
                case RaiderRole.RaiderArcher:
                    baseName = unitTier >= 3 ? "Elite Raider Archer" : (unitTier == 2 ? "Veteran Archer" : "Raider Archer");
                    break;
                case RaiderRole.RaiderCaptain:
                    baseName = "Raider Captain";
                    break;
                case RaiderRole.RaiderSpearman:
                    baseName = unitTier >= 3 ? "Elite Halberdier" : (unitTier == 2 ? "Veteran Pikeman" : "Raider Spearman");
                    break;
                case RaiderRole.RaiderCrossbowman:
                    baseName = unitTier >= 3 ? "Elite Arbalest" : "Raider Crossbowman";
                    break;
                case RaiderRole.RaiderCavalry:
                    baseName = unitTier >= 3 ? "Dark Knight" : (unitTier == 2 ? "Raider Cavalry" : "Raider Outrider");
                    break;
                case RaiderRole.LootCarrier:
                    baseName = carriedLootAmount > 0 ? $"Loot Carrier ({carriedLootAmount} {carriedLootType})" : "Loot Carrier";
                    break;
                default:
                    baseName = unitTier >= 3 ? "Elite Raider" : (unitTier == 2 ? "Veteran Raider" : "Raider");
                    break;
            }
        }

        return includeBadge ? $"{baseName} [{GetTierRoman()}]" : baseName;
    }

    /// <summary>
    /// Applies Age-equivalent Tier I / II / III scaling cleanly after ConfigureRole.
    /// </summary>
    public void ApplyUnitTier(int tier)
    {
        unitTier = Mathf.Clamp(tier, 1, 3);
        UnitTierVisualHook.Ensure(gameObject)?.ApplyTierVisual(unitTier, factionId, !isSiegeRam);
        if (_tierBonusApplied || unitTier <= 1) return;
        _tierBonusApplied = true;

        int hpBonus = unitTier == 3 ? 55 : 22;
        int atkBonus = unitTier == 3 ? 5 : 2;
        int armBonus = unitTier == 3 ? 3 : 1;

        if (isSiegeRam)
        {
            structureDamage += unitTier == 3 ? 24 : 10;
            hpBonus = unitTier == 3 ? 110 : 50;
        }
        else
        {
            attackDamage += atkBonus;
        }

        meleeArmor += armBonus;
        pierceArmor += armBonus;

        if (health != null)
        {
            health.SetMaxHealth(health.maxHealth + hpBonus, healDelta: true);
            health.SetArmor(EffectiveMeleeArmor, EffectivePierceArmor);
        }
    }

    public void ConfigureRole(RaiderRole role)
    {
        raiderRole = role;
        switch (role)
        {
            case RaiderRole.ShieldedRaider:
                weaponType = ToolType.Sword;
                hasShield = true;
                meleeArmor = 3;
                pierceArmor = 7;
                attackDamage = Mathf.Max(attackDamage, 13);
                AttachSimpleShieldVisual();
                break;

            case RaiderRole.RaiderArcher:
                weaponType = ToolType.Bow;
                hasShield = false;
                attackRange = 14.5f;
                aggroRadius = Mathf.Max(aggroRadius, 18.5f);
                attackCooldown = 1.65f;
                meleeArmor = 1;
                pierceArmor = 1;
                attackDamage = Mathf.Max(10, attackDamage - 1);
                break;

            case RaiderRole.RaiderCaptain:
                weaponType = ToolType.Sword;
                isMounted = true;
                hasShield = true;
                meleeArmor = 5;
                pierceArmor = 6;
                attackDamage = Mathf.RoundToInt(attackDamage * 1.45f);
                transform.localScale = Vector3.one * 1.18f;
                if (_agent != null) _agent.speed *= 1.32f;
                if (health != null) health.SetMaxHealth(Mathf.RoundToInt(health.maxHealth * 2.2f), healDelta: true);
                AttachSimpleShieldVisual();
                AttachSimpleMountVisual(isCaptain: true);
                break;

            case RaiderRole.RaiderSpearman:
                weaponType = ToolType.Spear;
                hasShield = false;
                attackRange = 2.25f;
                meleeArmor = 2;
                pierceArmor = 2;
                break;

            case RaiderRole.RaiderCrossbowman:
                weaponType = ToolType.Crossbow;
                hasShield = false;
                attackRange = 15.5f;
                aggroRadius = Mathf.Max(aggroRadius, 19.5f);
                attackCooldown = 2.35f;
                meleeArmor = 2;
                pierceArmor = 2;
                attackDamage = Mathf.Max(14, Mathf.RoundToInt(attackDamage * 1.35f));
                break;

            case RaiderRole.RaiderCavalry:
                weaponType = ToolType.Spear;
                isMounted = true;
                hasShield = false;
                attackRange = 2.25f;
                meleeArmor = 3;
                pierceArmor = 3;
                attackDamage = Mathf.RoundToInt(attackDamage * 1.15f);
                if (_agent != null) _agent.speed *= 1.38f;
                if (health != null) health.SetMaxHealth(Mathf.RoundToInt(health.maxHealth * 1.25f), healDelta: true);
                AttachSimpleMountVisual(isCaptain: false);
                break;
        }

        if (health != null)
        {
            health.SetArmor(meleeArmor + (hasShield ? 2 : 0), pierceArmor + (hasShield ? 5 : 0));
        }
        if (toolController != null)
        {
            toolController.EquipTool(weaponType);
        }
    }

    private void AttachSimpleShieldVisual()
    {
        if (transform.Find("RaiderShield") != null) return;
        GameObject shield = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shield.name = "RaiderShield";
        shield.transform.SetParent(transform, false);
        shield.transform.localPosition = new Vector3(-0.36f, 0.05f, 0.16f);
        shield.transform.localRotation = Quaternion.Euler(0f, -72f, 0f);
        shield.transform.localScale = new Vector3(0.42f, 0.62f, 0.06f);
        Destroy(shield.GetComponent<Collider>());
        Renderer r = shield.GetComponent<Renderer>();
        if (r != null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(lit);
            m.SetColor("_BaseColor", raiderRole == RaiderRole.RaiderCaptain ? new Color(0.55f, 0.14f, 0.12f) : new Color(0.28f, 0.24f, 0.20f));
            m.enableInstancing = true;
            r.sharedMaterial = m;
        }
    }

    private void AttachSimpleMountVisual(bool isCaptain)
    {
        if (transform.Find("RaiderMount") != null) return;
        GameObject mount = new GameObject("RaiderMount");
        mount.transform.SetParent(transform, false);
        mount.transform.localPosition = new Vector3(0f, -0.10f, 0f);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material coatMat = new Material(lit);
        coatMat.SetColor("_BaseColor", isCaptain ? new Color(0.14f, 0.12f, 0.13f) : new Color(0.32f, 0.20f, 0.12f));
        coatMat.enableInstancing = true;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "HorseBody";
        body.transform.SetParent(mount.transform, false);
        body.transform.localPosition = new Vector3(0f, 0.62f, 0.02f);
        body.transform.localScale = new Vector3(0.54f, 0.48f, 1.36f);
        Destroy(body.GetComponent<Collider>());
        body.GetComponent<Renderer>().sharedMaterial = coatMat;

        GameObject neck = GameObject.CreatePrimitive(PrimitiveType.Cube);
        neck.name = "HorseHead";
        neck.transform.SetParent(mount.transform, false);
        neck.transform.localPosition = new Vector3(0f, 1.02f, 0.64f);
        neck.transform.localRotation = Quaternion.Euler(28f, 0f, 0f);
        neck.transform.localScale = new Vector3(0.26f, 0.56f, 0.34f);
        Destroy(neck.GetComponent<Collider>());
        neck.GetComponent<Renderer>().sharedMaterial = coatMat;

        Vector3[] legOffsets =
        {
            new Vector3(-0.18f, 0.28f,  0.46f),
            new Vector3( 0.18f, 0.28f,  0.46f),
            new Vector3(-0.18f, 0.28f, -0.46f),
            new Vector3( 0.18f, 0.28f, -0.46f)
        };
        for (int i = 0; i < legOffsets.Length; i++)
        {
            GameObject leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leg.name = $"Leg_{i}";
            leg.transform.SetParent(mount.transform, false);
            leg.transform.localPosition = legOffsets[i];
            leg.transform.localScale = new Vector3(0.12f, 0.56f, 0.12f);
            Destroy(leg.GetComponent<Collider>());
            leg.GetComponent<Renderer>().sharedMaterial = coatMat;
        }

        // Lift the rider visual slightly onto the saddle.
        Transform charVis = transform.Find("CharacterVisual");
        if (charVis != null)
        {
            charVis.localPosition += new Vector3(0f, 0.42f, 0f);
        }
    }

    [Header("Siege Ram Mode")]
    public bool isSiegeRam = false;
    public int structureDamage = 48;
    public Transform ramBeamVisual;
    public Transform[] ramWheels;

    [Header("Stamina")]
    public float maxStamina = 100f;
    public float currentStamina = 100f;
    public bool IsFatigued => maxStamina > 0.01f && (currentStamina / maxStamina) < 0.30f;

    [Header("State (Read Only)")]
    [SerializeField] private EnemyState currentState = EnemyState.Advancing;

    private NavMeshAgent _agent;
    private RTSVillager _targetVillager;
    private DefensiveStructure _targetDefense;
    private Transform _villageHeart;
    private float _attackTimer;
    private float _scanTimer;
    private float _repathTimer;
    private Vector3 _ramBeamBaseLocalPos;
    private bool _capturedRamBeamPos;
    private float _ramStrikeAnimTimer;

    public EnemyState CurrentState => currentState;
    public bool IsAlive => currentState != EnemyState.Dead && (health == null || health.IsAlive);
    public bool IsRangedAttacker => (raiderRole == RaiderRole.RaiderArcher || raiderRole == RaiderRole.RaiderCrossbowman) && !isSiegeRam;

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
        if (health != null)
        {
            int effMelee = meleeArmor + (hasShield ? 2 : 0);
            int effPierce = pierceArmor + (hasShield ? 5 : 0);
            health.SetArmor(effMelee, effPierce);
        }
        if (ramBeamVisual != null)
        {
            _ramBeamBaseLocalPos = ramBeamVisual.localPosition;
            _capturedRamBeamPos = true;
        }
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

        // Stamina drain in sustained combat, recovery while advancing/idle.
        float stamDelta = (currentState == EnemyState.AttackingVillager || currentState == EnemyState.AttackingDefense)
            ? -3.5f * Time.deltaTime
            : 3.0f * Time.deltaTime;
        currentStamina = Mathf.Clamp(currentStamina + stamDelta, 0f, maxStamina);

        _scanTimer -= Time.deltaTime;
        _repathTimer -= Time.deltaTime;

        if (isSiegeRam)
        {
            UpdateSiegeVisuals();
        }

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

            case EnemyState.LootingStorage:
                UpdateLootingStorage();
                break;

            case EnemyState.RetreatingWithLoot:
                UpdateRetreatingWithLoot();
                break;
        }
    }

    public void ConfigureAsLootCarrier(Vector3 extractWorldPos, int capacity = 30)
    {
        raiderRole = RaiderRole.LootCarrier;
        isLootCarrier = true;
        lootCarryCapacity = Mathf.Clamp(capacity, 25, 40);
        extractionPoint = extractWorldPos;
        carriedLootAmount = 0;
        aggroRadius = 0f; // Cannot attack; dedicated slow loot carrier.

        if (_agent == null) _agent = GetComponent<NavMeshAgent>();
        if (_agent != null)
        {
            _baseCarrierMoveSpeed = Mathf.Max(2.6f, _agent.speed);
            _agent.speed = _baseCarrierMoveSpeed * 0.85f;
        }

        if (health != null)
        {
            health.SetMaxHealth(Mathf.Max(110, health.maxHealth), healDelta: true);
        }

        currentState = EnemyState.LootingStorage;
    }

    public void RestoreLootPayload(ResourceType type, int amount, Vector3 extractWorldPos)
    {
        isLootCarrier = true;
        raiderRole = RaiderRole.LootCarrier;
        extractionPoint = extractWorldPos;
        carriedLootType = type;
        carriedLootAmount = Mathf.Max(0, amount);
        aggroRadius = 0f;

        if (_agent == null) _agent = GetComponent<NavMeshAgent>();
        if (_agent != null) _baseCarrierMoveSpeed = Mathf.Max(2.6f, _agent.speed);

        if (carriedLootAmount > 0)
        {
            EnsureLootSackProp();
            currentState = EnemyState.RetreatingWithLoot;
        }
        else
        {
            currentState = EnemyState.LootingStorage;
        }
    }

    private void UpdateLootingStorage()
    {
        if (toolController != null) toolController.SetSwinging(false);

        if (_targetLootStorage == null || _targetLootStorage.StorageTransform == null || !_targetLootStorage.HasStealableResources)
        {
            _lootLoadTimer = 0f;
            _targetLootStorage = FindBestStealableStorage();
            if (_targetLootStorage == null)
            {
                // Nothing left to steal — retreat empty-handed.
                currentState = EnemyState.RetreatingWithLoot;
                return;
            }
        }

        Transform st = _targetLootStorage.StorageTransform;
        float dist = HorizontalDistance(transform.position, st.position);
        if (dist > 3.6f)
        {
            if (_repathTimer <= 0f)
            {
                _repathTimer = 0.6f;
                _agent.SetDestination(st.position);
            }
            return;
        }

        // Loading stolen goods from the storage building (~3.0s).
        if (_agent.hasPath) _agent.ResetPath();
        Vector3 lookDir = st.position - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir.normalized), Time.deltaTime * 8f);
        }

        _lootLoadTimer += Time.deltaTime;
        if (_lootLoadTimer >= Mathf.Max(0.5f, lootLoadDuration))
        {
            _lootLoadTimer = 0f;
            if (_targetLootStorage.TryStealBestResource(lootCarryCapacity, out ResourceType stolenType, out int stolenAmt) && stolenAmt > 0)
            {
                carriedLootType = stolenType;
                carriedLootAmount = stolenAmt;
                EnsureLootSackProp();

                string alert = $"-{stolenAmt} {stolenType} Raided from {_targetLootStorage.StorageName}!";
                InventoryHUD.ShowStatusMessage(alert, 4.0f);
                VillageToastHUD.Push("Storage Raided!", $"{alert} Intercept the slow Loot Carrier!", ToastCategory.Alert, st.position, duration: 8f);
                VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, st.position, 0.8f);
            }

            currentState = EnemyState.RetreatingWithLoot;
        }
    }

    private void UpdateRetreatingWithLoot()
    {
        if (toolController != null) toolController.SetSwinging(false);

        // Deliberately slow while loaded (~55-60% speed), slowing further if wounded (<50% HP).
        float woundedPenalty = (health != null && health.NormalizedHealth < 0.5f) ? 0.78f : 1.0f;
        float speedMult = carriedLootAmount > 0 ? loadedSpeedMultiplier * woundedPenalty : 0.85f;
        _agent.speed = _baseCarrierMoveSpeed * speedMult;

        if (_repathTimer <= 0f)
        {
            _repathTimer = 0.75f;
            _agent.SetDestination(extractionPoint);
        }

        if (HorizontalDistance(transform.position, extractionPoint) <= 4.0f)
        {
            if (carriedLootAmount > 0)
            {
                VillageToastHUD.Push("Loot Stolen!", $"Raiders escaped with {carriedLootAmount} {carriedLootType}!", ToastCategory.Alert, extractionPoint, duration: 7f);
                InventoryHUD.ShowStatusMessage($"Raiders escaped with {carriedLootAmount} {carriedLootType}!", 3.5f);
            }
            ActiveEnemies.Remove(this);
            Destroy(gameObject);
        }
    }

    private IResourceStorage FindBestStealableStorage()
    {
        LogisticsManager lm = LogisticsManager.Instance;
        if (lm == null) return null;

        IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
        IResourceStorage best = null;
        float bestScore = float.MinValue;

        for (int i = 0; i < nodes.Count; i++)
        {
            StorageNode n = nodes[i];
            if (n == null || !n.isActiveAndEnabled || !n.HasStealableResources) continue;
            if (!FactionUtility.IsHostile(factionId, n.factionId)) continue;
            if (n.GetComponent<DroppedLootPile>() != null) continue;

            float dist = HorizontalDistance(transform.position, n.transform.position);
            int items = n.inventory != null ? n.inventory.TotalItems : 0;
            float score = items * 2.5f - dist * 0.6f;
            if (score > bestScore)
            {
                bestScore = score;
                best = n;
            }
        }
        return best;
    }

    private EnemyUnit FindAlliedRetreatingCarrier()
    {
        for (int i = 0; i < ActiveEnemies.Count; i++)
        {
            EnemyUnit e = ActiveEnemies[i];
            if (e != null && e != this && e.IsAlive && e.isLootCarrier &&
                e.currentState == EnemyState.RetreatingWithLoot && e.carriedLootAmount > 0 &&
                e.factionId == factionId)
            {
                return e;
            }
        }
        return null;
    }

    private void EnsureLootSackProp()
    {
        if (_lootSackProp != null)
        {
            _lootSackProp.SetActive(true);
            return;
        }

        if (_lootSackMat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _lootSackMat = new Material(lit);
            _lootSackMat.SetColor("_BaseColor", new Color(0.76f, 0.64f, 0.36f));
            _lootSackMat.SetFloat("_Smoothness", 0.14f);
            _lootSackMat.enableInstancing = true;
        }

        _lootSackProp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _lootSackProp.name = "LootSackProp";
        _lootSackProp.transform.SetParent(transform, false);
        _lootSackProp.transform.localPosition = new Vector3(0f, 1.15f, -0.38f);
        _lootSackProp.transform.localScale = new Vector3(0.55f, 0.62f, 0.42f);
        Collider c = _lootSackProp.GetComponent<Collider>();
        if (c != null) Destroy(c);
        Renderer r = _lootSackProp.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = _lootSackMat;
    }

    private void UpdateAdvancing()
    {
        if (toolController != null) toolController.SetSwinging(false);

        if (_scanTimer <= 0f)
        {
            _scanTimer = 0.45f;

            if (isSiegeRam)
            {
                // Battering Rams single-mindedly hunt Wooden Gates first, then Palisade/Stone Walls.
                DefensiveStructure siegeTarget = FindPrioritySiegeTarget();
                if (siegeTarget != null)
                {
                    EngageDefense(siegeTarget);
                    return;
                }
            }

            // 1. Check for nearby reachable villagers / militia first.
            RTSVillager nearest = FindNearestVillager(aggroRadius);
            if (nearest != null)
            {
                EngageVillager(nearest);
                return;
            }

            // 1a. Escort AI: if an allied LootCarrier is retreating with stolen goods, guard & escort it back to base!
            if (!isSiegeRam && !isLootCarrier)
            {
                EnemyUnit carrier = FindAlliedRetreatingCarrier();
                if (carrier != null)
                {
                    if (_repathTimer <= 0f)
                    {
                        _repathTimer = 0.6f;
                        Vector3 escortPos = carrier.transform.position - carrier.transform.forward * 2.2f;
                        _agent.SetDestination(escortPos);
                    }
                    return;
                }
            }

            // 1b. Ranged raiders also spot occupied Watchtowers / Stone Wall battlements when no closer threat exists.
            if (IsRangedAttacker)
            {
                RTSVillager towerDefender = FindOccupiedTowerDefender(26f);
                if (towerDefender != null)
                {
                    EngageVillager(towerDefender);
                    return;
                }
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

        // Melee raiders cannot climb onto a Watchtower/battlement; breach the tower instead!
        if (!IsRangedAttacker && _targetVillager.IsGarrisoned)
        {
            DefensiveStructure tower = _targetVillager.GarrisonedTower;
            if (tower != null && tower.isActiveAndEnabled && tower.currentHealth > 0)
            {
                EngageDefense(tower);
                return;
            }
        }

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
            if (!IsRangedAttacker && (_agent.pathStatus == NavMeshPathStatus.PathPartial || _agent.pathStatus == NavMeshPathStatus.PathInvalid))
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
            Vector3 chaseDest = _targetVillager.transform.position;
            if (IsRangedAttacker && _targetVillager.IsGarrisoned && _targetVillager.GarrisonedTower != null)
            {
                // Move to a clear ground firing position within bow range of the Watchtower.
                Vector3 towerBase = _targetVillager.GarrisonedTower.transform.position;
                Vector3 dirFromTower = transform.position - towerBase;
                dirFromTower.y = 0f;
                if (dirFromTower.sqrMagnitude < 0.01f) dirFromTower = Vector3.forward;
                Vector3 firingSpot = towerBase + dirFromTower.normalized * Mathf.Max(4.5f, attackRange * 0.82f);
                firingSpot.y = TerrainUtility.SampleHeight(firingSpot);
                chaseDest = NavMesh.SamplePosition(firingSpot, out NavMeshHit navHit, 5f, NavMesh.AllAreas)
                    ? navHit.position
                    : towerBase;
            }
            _agent.SetDestination(chaseDest);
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
                bool isArcher = IsRangedAttacker;
                DamageType dmgType = isArcher ? DamageType.Pierce : DamageType.Melee;
                SkillType atkSkill = isArcher ? SkillType.Archery : SkillType.Combat;
                int baseAtk = IsFatigued ? Mathf.Max(1, Mathf.RoundToInt(attackDamage * 0.75f)) : attackDamage;
                int finalDmg = CombatMath.CalculateDamage(
                    gameObject,
                    _targetVillager.gameObject,
                    baseAtk,
                    dmgType,
                    atkSkill,
                    transform.position,
                    _targetVillager.transform.position,
                    applyTechBonus: false,
                    out float armorIgnore,
                    out bool hitShielded);

                // Garrisoned archers behind Watchtower / Stone Wall parapets gain 25% cover mitigation.
                if (_targetVillager.IsGarrisoned)
                {
                    finalDmg = Mathf.Max(1, Mathf.RoundToInt(finalDmg * 0.75f));
                }

                if (isArcher)
                {
                    bool isCrossbow = raiderRole == RaiderRole.RaiderCrossbowman;
                    int ap = isCrossbow ? 4 : 0;
                    Vector3 origin = transform.position + Vector3.up * 1.15f + transform.forward * 0.4f;
                    SimpleProjectile.SpawnArrow(origin, _targetVillager.health, finalDmg, gameObject, isCrossbow ? 32f : 24f, ap, isCrossbow, armorIgnore, hitShielded);
                }
                else
                {
                    _targetVillager.health.TakeDamage(finalDmg, gameObject, DamageType.Melee, armorIgnore, 0);
                    VillageAudioManager.PlaySfx(VillageSfx.SwordClash, _targetVillager.transform.position, 0.70f);
                }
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

        // Ranged raiders prioritize shooting archers allocated on top of the Watchtower / battlement!
        if (IsRangedAttacker && _targetDefense.SupportsGarrison && _targetDefense.GarrisonCount > 0)
        {
            for (int g = 0; g < _targetDefense.garrisonedUnits.Count; g++)
            {
                RTSVillager garrisoned = _targetDefense.garrisonedUnits[g];
                if (garrisoned != null && garrisoned.IsAlive && FactionUtility.IsHostile(factionId, garrisoned.factionId))
                {
                    EngageVillager(garrisoned);
                    return;
                }
            }
        }

        // Switch to nearby melee defender if one runs up to engage us (non-siege raiders only).
        if (!isSiegeRam && _scanTimer <= 0f)
        {
            _scanTimer = 0.65f;
            RTSVillager closeDefender = FindNearestVillager(IsRangedAttacker ? attackRange : 3.2f);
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
            int baseDmg = isSiegeRam ? Mathf.Max(attackDamage, structureDamage) : attackDamage;
            int finalDmg = CombatMath.ApplyElevationAdvantage(baseDmg, transform.position, _targetDefense.transform.position, out _);
            if (IsRangedAttacker)
            {
                // Enemy archers shoot arcing arrows at the tower/wall instead of chopping it in melee.
                DefensiveStructure shotDefense = _targetDefense;
                Vector3 origin = transform.position + Vector3.up * 1.15f + transform.forward * 0.4f;
                Vector3 targetPt = shotDefense.SupportsGarrison
                    ? shotDefense.GetGarrisonPlatformCenter()
                    : shotDefense.transform.position + Vector3.up * 1.4f;
                int arrowStructureDmg = Mathf.Max(1, Mathf.RoundToInt(finalDmg * 0.55f));
                SimpleProjectile.SpawnArrowAtPoint(origin, targetPt, () =>
                {
                    if (shotDefense != null && shotDefense.isActiveAndEnabled && shotDefense.currentHealth > 0)
                    {
                        shotDefense.TakeDamage(arrowStructureDmg);
                    }
                }, 24f);
            }
            else
            {
                _targetDefense.TakeDamage(finalDmg);
                if (isSiegeRam)
                {
                    _ramStrikeAnimTimer = 0.55f;
                    VillageAudioManager.PlaySfx(VillageSfx.RamImpact, _targetDefense.transform.position, 0.95f);
                }
                else
                {
                    VillageAudioManager.PlaySfx(VillageSfx.WoodChop, _targetDefense.transform.position, 0.75f);
                }
            }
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
        RTSVillager[] all = FindObjectsByType<RTSVillager>();
        RTSVillager best = null;
        float bestDistSq = maxRadius * maxRadius;

        for (int i = 0; i < all.Length; i++)
        {
            RTSVillager v = all[i];
            if (v == null || !v.IsAlive || !v.gameObject.activeInHierarchy) continue;
            if (!FactionUtility.IsHostile(factionId, v.factionId)) continue;

            // Only ranged raiders (RaiderArchers) can target archers garrisoned atop Watchtowers / battlements.
            if (v.IsGarrisoned && !IsRangedAttacker) continue;

            float dSq = HorizontalDistSq(transform.position, v.transform.position);
            // Cavalry flankers hunt ranged backline & unguarded villagers; archers prioritize tower defenders; infantry prioritize mustered militia.
            float weight = 1f;
            if (raiderRole == RaiderRole.RaiderCavalry)
            {
                bool isBackline = v.CommittedBranch == MilitaryBranch.Archer || v.CommittedBranch == MilitaryBranch.Crossbowman || !v.IsMustered;
                weight = isBackline ? 0.65f : 1.15f;
            }
            else if (v.IsGarrisoned)
            {
                weight = 0.70f;
            }
            else if (v.IsMustered)
            {
                weight = 0.75f;
            }

            float scoreSq = dSq * weight;
            if (dSq <= maxRadius * maxRadius && scoreSq < bestDistSq)
            {
                bestDistSq = scoreSq;
                best = v;
            }
        }

        return best;
    }

    private RTSVillager FindOccupiedTowerDefender(float maxRadius)
    {
        DefensiveStructure[] defenses = FindObjectsByType<DefensiveStructure>();
        RTSVillager best = null;
        float bestDistSq = maxRadius * maxRadius;

        for (int i = 0; i < defenses.Length; i++)
        {
            DefensiveStructure d = defenses[i];
            if (d == null || !d.isActiveAndEnabled || d.currentHealth <= 0 || !d.SupportsGarrison || d.GarrisonCount <= 0)
            {
                continue;
            }

            if (!FactionUtility.IsHostile(factionId, d.factionId)) continue;

            float dSq = HorizontalDistSq(transform.position, d.transform.position);
            if (dSq < bestDistSq)
            {
                for (int g = 0; g < d.garrisonedUnits.Count; g++)
                {
                    RTSVillager gv = d.garrisonedUnits[g];
                    if (gv != null && gv.IsAlive && FactionUtility.IsHostile(factionId, gv.factionId))
                    {
                        bestDistSq = dSq;
                        best = gv;
                        break;
                    }
                }
            }
        }

        return best;
    }

    private DefensiveStructure FindBlockingDefense()
    {
        DefensiveStructure[] defenses = FindObjectsByType<DefensiveStructure>();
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
            if (!FactionUtility.IsHostile(factionId, d.factionId)) continue;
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

    private DefensiveStructure FindPrioritySiegeTarget()
    {
        DefensiveStructure[] defenses = FindObjectsByType<DefensiveStructure>();
        if (defenses == null || defenses.Length == 0)
        {
            return null;
        }

        DefensiveStructure best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < defenses.Length; i++)
        {
            DefensiveStructure d = defenses[i];
            if (d == null || !d.isActiveAndEnabled || d.currentHealth <= 0) continue;
            if (!FactionUtility.IsHostile(factionId, d.factionId)) continue;
            if (d.defenseType == DefenseType.Gate && d.isOpen) continue;

            float dist = HorizontalDistance(transform.position, d.transform.position);
            if (dist > 85f) continue;

            // Strongly prioritize Wooden Gates, then Palisade/Stone Walls, then Watchtowers.
            float typeWeight = d.defenseType == DefenseType.Gate ? 0.55f
                : (d.defenseType == DefenseType.Wall ? 0.85f : 1.35f);
            float score = dist * typeWeight;
            if (score < bestScore)
            {
                bestScore = score;
                best = d;
            }
        }

        return best;
    }

    private void UpdateSiegeVisuals()
    {
        // Spin wooden carriage wheels proportionally to ground speed.
        if (ramWheels != null && ramWheels.Length > 0 && _agent != null)
        {
            float speed = _agent.velocity.magnitude;
            if (speed > 0.05f)
            {
                float spinDeg = (speed / 0.42f) * Mathf.Rad2Deg * Time.deltaTime;
                for (int i = 0; i < ramWheels.Length; i++)
                {
                    if (ramWheels[i] != null)
                    {
                        ramWheels[i].Rotate(spinDeg, 0f, 0f, Space.Self);
                    }
                }
            }
        }

        // Pull back and slam the hanging iron-capped timber ram beam on impact.
        if (ramBeamVisual != null && _capturedRamBeamPos)
        {
            float zOffset = 0f;
            if (_ramStrikeAnimTimer > 0f)
            {
                _ramStrikeAnimTimer = Mathf.Max(0f, _ramStrikeAnimTimer - Time.deltaTime);
                float t = 1f - (_ramStrikeAnimTimer / 0.55f); // 0 -> 1
                zOffset = t < 0.35f
                    ? Mathf.Lerp(0.55f, -0.35f, t / 0.35f) // recoil back after impact
                    : Mathf.Lerp(-0.35f, 0f, (t - 0.35f) / 0.65f);
            }
            else if (currentState == EnemyState.AttackingDefense && _attackTimer > 0f && _attackTimer < 0.65f)
            {
                // Wind-up pull-back right before slamming forward!
                float wind = 1f - (_attackTimer / 0.65f);
                zOffset = Mathf.Lerp(0f, -0.45f, wind);
            }

            ramBeamVisual.localPosition = _ramBeamBaseLocalPos + new Vector3(0f, 0f, zOffset);
        }
    }

    private void HandleDamaged(int effectiveDamage, GameObject attacker)
    {
        if (!IsAlive || attacker == null || isSiegeRam || isLootCarrier)
        {
            return;
        }

        RTSVillager attackingVillager = attacker.GetComponent<RTSVillager>();
        if (attackingVillager != null && attackingVillager.IsAlive)
        {
            if (attackingVillager.IsGarrisoned)
            {
                if (IsRangedAttacker)
                {
                    // Enemy archers immediately return arrow fire up at the Watchtower archer!
                    EngageVillager(attackingVillager);
                }
                else if (attackingVillager.GarrisonedTower != null && _targetDefense == null)
                {
                    // Melee raiders charge and hack at the Watchtower base to bring it down.
                    EngageDefense(attackingVillager.GarrisonedTower);
                }
                return;
            }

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
        GameStateManager.NotifyRaiderDefeated();

        if (isLootCarrier && carriedLootAmount > 0)
        {
            DroppedLootPile.Spawn(transform.position, carriedLootType, carriedLootAmount);
            string msg = $"Loot Carrier intercepted! Recover {carriedLootAmount} {carriedLootType}!";
            InventoryHUD.ShowStatusMessage(msg, 3.8f);
            VillageToastHUD.Push("Loot Dropped!", msg, ToastCategory.Success, transform.position, duration: 7f);
            carriedLootAmount = 0;
        }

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
