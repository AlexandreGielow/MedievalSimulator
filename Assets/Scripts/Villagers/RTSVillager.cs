using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum MilitaryBranch
{
    None = 0,
    Swordsman = 1,
    Archer = 2,
    Spearman = 3,
    Crossbowman = 4
}

/// <summary>
/// Selectable RTS villager unit supporting Move, Gather (Wood, Stone, Iron via HarvestableNode),
/// Haul (ProducerBuffer -> Deposit logistics), and Deposit commands.
/// Uses Inventory for carried items and VillagerSkills for per-skill specialization.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(VillagerSkills))]
[RequireComponent(typeof(VillagerToolController))]
[RequireComponent(typeof(Health))]
[RequireComponent(typeof(VillagerCombatStats))]
public class RTSVillager : MonoBehaviour
{
    public enum VillagerState
    {
        Idle,
        Moving,
        WalkingToTree,
        Chopping,
        HaulingToWoodpile,
        WalkingToPickup,
        PickingUp,
        HaulingToDeposit,
        Depositing,
        WalkingToTraining,
        Training,
        WalkingToResearch,
        Researching,
        WalkingToSmith,
        Smithing,
        WalkingToBuild,
        Building,
        MusteredMoving,
        MusteredStandby,
        ChasingEnemy,
        AttackingEnemy
    }

    [Header("References")]
    public Transform woodpile;
    public Inventory stockpileInventory;
    public Inventory villagerInventory;
    public VillagerSkills villagerSkills;
    public VillagerToolController toolController;
    public Health health;
    public VillagerCombatStats combatStats;
    public GameObject selectionRing;
    public GameObject carriedLog;
    public GameObject carriedOre;

    [Header("Carried Ore Visual Materials")]
    public Material stoneCarriedMaterial;
    public Material ironCarriedMaterial;
    public Material foodCarriedMaterial;
    public Material goldCarriedMaterial;

    [Header("State (Read Only)")]
    [SerializeField] private VillagerState currentState = VillagerState.Idle;
    [SerializeField] private MilitaryBranch committedBranch = MilitaryBranch.None;
    [SerializeField] private bool isMounted = false;

    [Header("Hybrid Cavalry Mount")]
    public Transform horseMountAnchor;

    [Header("Housing & Save Identity")]
    public bool isDynamicallySpawned;
    public string assignedHouseId;
    public int tunicMaterialIndex = -1;

    [Header("Work & Progression Settings")]
    public float baseChopDuration = 2.5f;
    public float pickupDuration = 0.35f;
    public float depositDuration = 0.35f;
    public int xpPerUnitDeposited = 10;
    public int xpPerCombatHit = 5;
    public float musterAutoEngageRadius = 15f;
    public int defaultHandcartCarryBonus = 4;

    [Header("Navigation & Visual Feedback")]
    [SerializeField] private float nodeStopOffset = 1.65f;
    [SerializeField] private float buildingStopOffset = 2.0f;
    [SerializeField] private float woodpileStopOffset = 1.7f;
    [SerializeField] private float navMeshSampleRadius = 4f;
    [SerializeField] private float arrivalTolerance = 0.35f;
    [SerializeField] private float chopRockAngle = 14f;
    [SerializeField] private float chopRockSpeed = 10f;
    [SerializeField] private float chopBobHeight = 0.08f;

    private NavMeshAgent _agent;
    private HarvestableNode _targetNode;
    private ResourceType _gatheredResourceType = ResourceType.Wood;
    private SkillType _gatheredSkill = SkillType.Woodcutting;

    private StorageNode _haulSource;
    private StorageNode _targetDeposit;
    private ResourceType _haulResourceType = ResourceType.Wood;
    private bool _isHaulJob;

    private MilitaryTrainingBuilding _trainingBuilding;
    private Vector3 _trainingLookTarget;
    private float _trainingCycleTimer;
    private ResearchHallBuilding _researchHall;
    private Vector3 _researchLookTarget;
    private BlacksmithProduction _blacksmith;
    private Vector3 _blacksmithLookTarget;
    private ConstructionSite _constructionSite;
    private Quaternion _musterTargetFacing = Quaternion.identity;
    private bool _hasMusterFacing;
    private bool _isMustered;
    private VillagerAppearance _appearance;
    private EnemyUnit _targetEnemy;
    private EnemyUnit _attackOffsetEnemy;
    private Vector3 _attackApproachOffset;
    private float _combatAttackTimer;
    private float _combatScanTimer;
    private float _combatRepathTimer;

    private float _stateTimer;
    private float _chopAnimTime;
    private bool _isChopVisualActive;
    private Quaternion _chopBaseRotation;
    private Vector3 _chopBasePosition;
    private SkillType? _activeSkill;
    private Renderer _carriedOreRenderer;
    private VillagerProceduralRig _proceduralRig;
    private VillagerHandcartVisual _handcartVisual;
    private float _baseAgentSpeed = 3.5f;

    public VillagerState CurrentState => currentState;
    public bool IsSelected { get; private set; }
    public SkillType? ActiveSkill => _activeSkill;
    public MilitaryTrainingBuilding CurrentTrainingBuilding => _trainingBuilding;
    public bool IsAlive => health == null || health.IsAlive;
    public bool IsMustered => _isMustered;
    public MilitaryBranch CommittedBranch => committedBranch;
    public bool IsMounted => isMounted;

    private GameObject _horseVisual;
    private static Material _sharedHorseCoatMat;
    private static Material _sharedHorseManeMat;
    private static Material _sharedHorseSaddleMat;

    public void SetMounted(bool mounted)
    {
        if (isMounted == mounted)
        {
            SyncMountVisuals();
            return;
        }

        isMounted = mounted;
        SyncMountVisuals();
        if (combatStats != null)
        {
            combatStats.RecalculateStats(healHealthDelta: mounted);
        }
        HandleCombatStatsChanged();
        if (_isMustered)
        {
            ApplyMusterGear(true);
        }
        OnStatusChanged?.Invoke();
    }

    public void RestoreMountedState(bool mounted)
    {
        isMounted = mounted;
        SyncMountVisuals();
        if (combatStats != null)
        {
            combatStats.RecalculateStats(healHealthDelta: false);
        }
        HandleCombatStatsChanged();
        OnStatusChanged?.Invoke();
    }

    private void SyncMountVisuals()
    {
        if (horseMountAnchor == null)
        {
            Transform existing = transform.Find("HorseMount");
            if (existing != null)
            {
                horseMountAnchor = existing;
            }
            else
            {
                GameObject anchorGo = new GameObject("HorseMount");
                anchorGo.transform.SetParent(transform, false);
                anchorGo.transform.localPosition = new Vector3(0f, -1.0f, 0f);
                anchorGo.transform.localRotation = Quaternion.identity;
                horseMountAnchor = anchorGo.transform;
            }
        }

        if (isMounted && _horseVisual == null)
        {
            Transform existingHorse = horseMountAnchor.Find("HorseVisual");
            _horseVisual = existingHorse != null ? existingHorse.gameObject : BuildLightweightHorseVisual(horseMountAnchor);
        }

        horseMountAnchor.gameObject.SetActive(isMounted);
    }

    private static GameObject BuildLightweightHorseVisual(Transform parent)
    {
        if (_sharedHorseCoatMat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _sharedHorseCoatMat = new Material(lit);
            _sharedHorseCoatMat.SetColor("_BaseColor", new Color(0.42f, 0.25f, 0.13f, 1f));
            _sharedHorseCoatMat.SetFloat("_Smoothness", 0.22f);
            _sharedHorseCoatMat.enableInstancing = true;

            _sharedHorseManeMat = new Material(lit);
            _sharedHorseManeMat.SetColor("_BaseColor", new Color(0.14f, 0.09f, 0.06f, 1f));
            _sharedHorseManeMat.SetFloat("_Smoothness", 0.12f);
            _sharedHorseManeMat.enableInstancing = true;

            _sharedHorseSaddleMat = new Material(lit);
            _sharedHorseSaddleMat.SetColor("_BaseColor", new Color(0.28f, 0.14f, 0.08f, 1f));
            _sharedHorseSaddleMat.SetFloat("_Smoothness", 0.28f);
            _sharedHorseSaddleMat.enableInstancing = true;
        }

        GameObject root = new GameObject("HorseVisual");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;

        // Barrel torso
        AddHorsePart(root.transform, "Body", PrimitiveType.Cube, new Vector3(0f, 0.96f, 0.0f), Vector3.zero, new Vector3(0.56f, 0.52f, 1.38f), _sharedHorseCoatMat);
        // Saddle blanket + leather saddle
        AddHorsePart(root.transform, "Saddle", PrimitiveType.Cube, new Vector3(0f, 1.24f, -0.02f), Vector3.zero, new Vector3(0.60f, 0.10f, 0.56f), _sharedHorseSaddleMat);
        // Neck & head
        AddHorsePart(root.transform, "Neck", PrimitiveType.Cube, new Vector3(0f, 1.34f, 0.66f), new Vector3(32f, 0f, 0f), new Vector3(0.26f, 0.62f, 0.30f), _sharedHorseCoatMat);
        AddHorsePart(root.transform, "Head", PrimitiveType.Cube, new Vector3(0f, 1.56f, 0.96f), new Vector3(18f, 0f, 0f), new Vector3(0.24f, 0.24f, 0.52f), _sharedHorseCoatMat);
        AddHorsePart(root.transform, "Mane", PrimitiveType.Cube, new Vector3(0f, 1.44f, 0.56f), new Vector3(32f, 0f, 0f), new Vector3(0.09f, 0.56f, 0.12f), _sharedHorseManeMat);
        // Tail
        AddHorsePart(root.transform, "Tail", PrimitiveType.Cube, new Vector3(0f, 0.88f, -0.76f), new Vector3(-20f, 0f, 0f), new Vector3(0.11f, 0.54f, 0.11f), _sharedHorseManeMat);
        // Four grounded legs
        AddHorsePart(root.transform, "LegFL", PrimitiveType.Cube, new Vector3(-0.20f, 0.40f,  0.48f), Vector3.zero, new Vector3(0.13f, 0.80f, 0.14f), _sharedHorseCoatMat);
        AddHorsePart(root.transform, "LegFR", PrimitiveType.Cube, new Vector3( 0.20f, 0.40f,  0.48f), Vector3.zero, new Vector3(0.13f, 0.80f, 0.14f), _sharedHorseCoatMat);
        AddHorsePart(root.transform, "LegBL", PrimitiveType.Cube, new Vector3(-0.20f, 0.40f, -0.48f), Vector3.zero, new Vector3(0.14f, 0.80f, 0.16f), _sharedHorseCoatMat);
        AddHorsePart(root.transform, "LegBR", PrimitiveType.Cube, new Vector3( 0.20f, 0.40f, -0.48f), Vector3.zero, new Vector3(0.14f, 0.80f, 0.16f), _sharedHorseCoatMat);

        return root;
    }

    private static void AddHorsePart(Transform parent, string partName, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = partName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;
        Collider col = part.GetComponent<Collider>();
        if (col != null) Destroy(col);
        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    public bool CommitToMilitaryBranch(MilitaryBranch branch)
    {
        if (branch == MilitaryBranch.None)
        {
            return true;
        }

        if (committedBranch != MilitaryBranch.None && committedBranch != branch)
        {
            return false;
        }

        if (committedBranch != branch)
        {
            committedBranch = branch;
            if (combatStats != null)
            {
                combatStats.RecalculateStats(healHealthDelta: false);
            }
            OnStatusChanged?.Invoke();
        }

        return true;
    }

    public void RestoreCommittedBranch(MilitaryBranch branch)
    {
        committedBranch = branch;
        if (combatStats != null)
        {
            combatStats.RecalculateStats(healHealthDelta: false);
        }
        OnStatusChanged?.Invoke();
    }

    public ToolType GetBestWeapon()
    {
        return combatStats != null ? combatStats.GetBestWeapon() : ToolType.Sword;
    }

    public bool CanDepositCarriedInto(StorageNode node)
    {
        if (node == null || villagerInventory == null || villagerInventory.TotalItems <= 0)
        {
            return false;
        }

        return TryFindCarriedResourceForDeposit(node, out ResourceType carriedType) && node.HasSpaceFor(carriedType, 1);
    }

    public int HighestCombatSkillLevel
    {
        get
        {
            if (villagerSkills == null)
            {
                return 1;
            }

            int melee = villagerSkills.GetLevel(SkillType.Combat);
            int archery = villagerSkills.GetLevel(SkillType.Archery);
            int riding = villagerSkills.GetLevel(SkillType.Riding);
            return Mathf.Max(melee, Mathf.Max(archery, riding));
        }
    }

    public bool IsMilitiaTrained => HighestCombatSkillLevel >= 2;

    public string GetCombatRank()
    {
        int highest = HighestCombatSkillLevel;
        if (highest >= 4) return "Veteran";
        if (highest >= 2) return "Militia";
        return "Recruit";
    }

    public string GetStatusLabel()
    {
        if (_combatAttackTimer > 0f)
        {
            _combatAttackTimer -= Time.deltaTime;
        }

        switch (currentState)
        {
            case VillagerState.Training:
                return _trainingBuilding != null ? $"Training at {_trainingBuilding.name}" : "Training";
            case VillagerState.WalkingToTraining:
                return _trainingBuilding != null ? $"Heading to {_trainingBuilding.name}" : "Heading to Training";
            case VillagerState.Researching:
                return _researchHall != null ? $"Researching at {_researchHall.name}" : "Researching";
            case VillagerState.WalkingToResearch:
                return _researchHall != null ? $"Heading to {_researchHall.name}" : "Heading to Research";
            case VillagerState.Smithing:
                return _blacksmith != null ? $"Forging at {_blacksmith.name}" : "Smithing";
            case VillagerState.WalkingToSmith:
                return _blacksmith != null ? $"Heading to {_blacksmith.name}" : "Heading to Blacksmith";
            case VillagerState.Building:
                return _constructionSite != null ? $"Building {_constructionSite.name}" : "Building";
            case VillagerState.WalkingToBuild:
                return _constructionSite != null ? $"Going to Build {_constructionSite.name}" : "Going to Build";
            case VillagerState.Chopping:
                if (_gatheredSkill == SkillType.Farming) return "Farming";
                return _gatheredSkill == SkillType.Mining ? "Mining" : "Chopping";
            case VillagerState.WalkingToTree:
                if (_gatheredSkill == SkillType.Farming) return "Going to Farm";
                return _gatheredSkill == SkillType.Mining ? "Going to Mine" : "Going to Chop";
            case VillagerState.HaulingToWoodpile:
                return "Hauling";
            case VillagerState.HaulingToDeposit:
                return _isHaulJob ? "Hauling (Handcart)" : "Hauling";
            case VillagerState.WalkingToPickup:
            case VillagerState.PickingUp:
                return _isHaulJob ? "Fetching (Handcart)" : "Picking Up";
            case VillagerState.Depositing:
                return "Depositing";
            case VillagerState.Moving:
                return "Moving";
            case VillagerState.MusteredMoving:
                return "Mustered (Advancing)";
            case VillagerState.MusteredStandby:
                return "Mustered (Ready)";
            case VillagerState.ChasingEnemy:
                return "Engaging Enemy";
            case VillagerState.AttackingEnemy:
                return "Fighting!";
            default:
                return "Idle";
        }
    }

    public event Action<SkillType?> OnActiveSkillChanged;
    public event Action OnStatusChanged;

    private float GetEffectiveGatherDuration(SkillType skill)
    {
        float mult = villagerSkills != null
            ? Mathf.Max(0.1f, villagerSkills.GetEfficiencyMultiplier(skill))
            : 1f;

        if (TechManager.Instance != null)
        {
            ResourceType resType = _targetNode != null
                ? _targetNode.resourceType
                : GetResourceForGatherSkill(skill);
            mult *= Mathf.Max(0.1f, TechManager.Instance.GetGatherMultiplier(resType));
        }

        if (skill == SkillType.Mining)
        {
            mult *= SmelterBuilding.GetGlobalOreSpeedMultiplier();
        }

        return baseChopDuration / mult;
    }

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        if (_agent != null && _agent.speed > 0.1f)
        {
            _baseAgentSpeed = _agent.speed;
        }

        if (villagerInventory == null)
        {
            villagerInventory = GetComponent<Inventory>();
        }

        if (villagerSkills == null)
        {
            villagerSkills = GetComponent<VillagerSkills>();
        }

        if (toolController == null)
        {
            toolController = GetComponent<VillagerToolController>();
        }

        if (health == null)
        {
            health = GetComponent<Health>();
        }

        if (combatStats == null)
        {
            combatStats = GetComponent<VillagerCombatStats>();
        }

        _proceduralRig = GetComponent<VillagerProceduralRig>();
        _appearance = GetComponent<VillagerAppearance>();

        if (selectionRing == null)
        {
            Transform ring = transform.Find("SelectionRing");
            if (ring != null)
            {
                selectionRing = ring.gameObject;
            }
        }

        if (carriedLog == null)
        {
            Transform log = transform.Find("CarriedLog");
            if (log != null)
            {
                carriedLog = log.gameObject;
            }
        }

        if (carriedOre == null)
        {
            Transform ore = transform.Find("CarriedOre");
            if (ore != null)
            {
                carriedOre = ore.gameObject;
            }
        }

        if (carriedOre != null)
        {
            _carriedOreRenderer = carriedOre.GetComponent<Renderer>();
        }

        ApplyCarryCapacityForSkill(SkillType.Woodcutting);
        SetSelected(false);
        SyncCarriedVisual();
    }

    private void OnEnable()
    {
        if (villagerInventory != null)
        {
            villagerInventory.OnInventoryChanged -= HandleVillagerInventoryChanged;
            villagerInventory.OnInventoryChanged += HandleVillagerInventoryChanged;
        }

        if (villagerSkills != null)
        {
            villagerSkills.OnSkillLevelChanged -= HandleSkillLevelChanged;
            villagerSkills.OnSkillLevelChanged += HandleSkillLevelChanged;
        }

        if (health != null)
        {
            health.OnDamaged -= HandleDamaged;
            health.OnDamaged += HandleDamaged;
            health.OnDied -= HandleDied;
            health.OnDied += HandleDied;
        }

        if (combatStats != null)
        {
            combatStats.OnStatsChanged -= HandleCombatStatsChanged;
            combatStats.OnStatsChanged += HandleCombatStatsChanged;
            HandleCombatStatsChanged();
        }

        if (TechManager.Instance != null)
        {
            TechManager.Instance.OnTechUnlocked -= HandleTechUnlocked;
            TechManager.Instance.OnTechUnlocked += HandleTechUnlocked;
        }

        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();
    }

    private void Start()
    {
        ResolveStockpile();
        SyncMountVisuals();
        ApplyCarryCapacityForSkill(_gatheredSkill);
        HandleCombatStatsChanged();
        SyncCarriedVisual();
    }

    private void OnDisable()
    {
        RestoreChopVisuals();
        LeaveTrainingBuilding();

        if (villagerInventory != null)
        {
            villagerInventory.OnInventoryChanged -= HandleVillagerInventoryChanged;
        }

        if (villagerSkills != null)
        {
            villagerSkills.OnSkillLevelChanged -= HandleSkillLevelChanged;
        }

        if (health != null)
        {
            health.OnDamaged -= HandleDamaged;
            health.OnDied -= HandleDied;
        }

        if (combatStats != null)
        {
            combatStats.OnStatsChanged -= HandleCombatStatsChanged;
        }

        if (TechManager.Instance != null)
        {
            TechManager.Instance.OnTechUnlocked -= HandleTechUnlocked;
        }
    }

    public void SetSelected(bool selected)
    {
        IsSelected = selected;
        if (selectionRing != null)
        {
            selectionRing.SetActive(selected);
        }
    }

    public void CommandMoveTo(Vector3 point)
    {
        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        // If already mustered, keep weapons & armor equipped while repositioning.
        if (_isMustered)
        {
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            Quaternion facing = dir.sqrMagnitude > 0.04f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : transform.rotation;
            CommandMusterMove(point, facing);
            return;
        }

        // Cancel active work, keeping any carried items safely in villagerInventory.
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();

        Vector3 destination = SampleNavMeshPoint(point);
        _agent.SetDestination(destination);
        SetState(VillagerState.Moving, null);
    }

    /// <summary>
    /// Pulls this villager off civilian work/training, equips their best weapon + military armor overlay,
    /// and marches them into a formation slot facing the target orientation.
    /// </summary>
    public void CommandMusterMove(Vector3 formationPoint, Quaternion facing)
    {
        if (!IsAlive || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        _targetEnemy = null;
        _isMustered = true;
        _musterTargetFacing = facing;
        _hasMusterFacing = true;

        ApplyMusterGear(true);
        SyncCarriedVisual();

        Vector3 destination = SampleNavMeshPoint(formationPoint);
        _agent.SetDestination(destination);
        SetState(VillagerState.MusteredMoving, GetPrimaryCombatSkill());
    }

    /// <summary>
    /// Orders this villager to equip their best weapon/armor and attack the given enemy raider.
    /// </summary>
    public void CommandAttack(EnemyUnit enemy, Vector3? approachOffset = null)
    {
        if (!IsAlive || enemy == null || !enemy.IsAlive || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        _isMustered = true;
        _targetEnemy = enemy;
        _combatRepathTimer = 0f;

        // Group attack orders spread units around the target instead of stacking on one point.
        _attackOffsetEnemy = approachOffset.HasValue ? enemy : null;
        _attackApproachOffset = approachOffset ?? Vector3.zero;

        ApplyMusterGear(true);
        SyncCarriedVisual();

        SetState(VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
    }

    /// <summary>
    /// Pulls this villager into mustered readiness in place (equipping best weapon & armor).
    /// </summary>
    public void CommandMusterInPlace()
    {
        if (!IsAlive)
        {
            return;
        }

        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        if (_agent != null && _agent.isOnNavMesh)
        {
            _agent.ResetPath();
        }

        _isMustered = true;
        _hasMusterFacing = false;
        ApplyMusterGear(true);
        SyncCarriedVisual();
        SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
    }

    /// <summary>
    /// Stands down from military muster, sheathing weapon and returning to civilian clothes.
    /// </summary>
    public void StandDown(bool setIdle = true)
    {
        if (!_isMustered)
        {
            return;
        }

        _isMustered = false;
        _hasMusterFacing = false;
        _targetEnemy = null;
        ApplyMusterGear(false);
        UnequipTool();
        SyncCarriedVisual();

        if (setIdle)
        {
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.ResetPath();
            }

            SetState(VillagerState.Idle, null);
        }
    }

    public void CommandGather(HarvestableNode node)
    {
        if (node == null || !node.CanHarvest || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        _targetNode = node;
        _gatheredResourceType = node.resourceType;
        _gatheredSkill = node.requiredSkill;
        ApplyCarryCapacityForSkill(_gatheredSkill);

        // If already carrying full items (e.g., interrupted mid-haul earlier), deposit first then gather this node.
        if (villagerInventory != null && villagerInventory.IsFull && villagerInventory.TotalItems > 0)
        {
            if (TryGetPrimaryCarriedResource(out ResourceType carriedType))
            {
                _gatheredResourceType = carriedType;
                _gatheredSkill = GetGatherSkillForResource(carriedType);
            }

            StartHaulingGatheredResource();
            return;
        }

        MoveToTargetNode();
    }

    public void CommandTrain(MilitaryTrainingBuilding building)
    {
        if (building == null || !building.isActiveAndEnabled || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        // 1. Enforce permanent weapon branch compatibility (Stable accepts ANY weapon branch as a mount layer).
        if (!building.CanAcceptBranch(committedBranch))
        {
            InventoryHUD.ShowStatusMessage($"{name}: Already committed as {committedBranch} — cannot retrain!", 2.8f);
            return;
        }

        // 2. Check open slot before consuming a weapon or mounting.
        bool alreadyRegisteredHere = _trainingBuilding == building;
        if (!alreadyRegisteredHere && !building.HasOpenSlot())
        {
            InventoryHUD.ShowStatusMessage("Training building full!");
            return;
        }

        // 3. Handle Stable (Hybrid Cavalry mount layer) vs. Barracks / Archery Range weapon commitment.
        if (building.IsStable)
        {
            int mountGold = !isMounted ? building.GetRequiredGoldToCommit() : 0;
            if (mountGold > 0 && !MilitaryTrainingBuilding.HasTreasuryGold(mountGold))
            {
                InventoryHUD.ShowStatusMessage($"Need {mountGold} Gold in Treasury to mount warhorse!", 3.0f);
                return;
            }

            if (committedBranch == MilitaryBranch.None)
            {
                if (!building.TryConsumeStableStarterWeapon(out MilitaryBranch grantedBranch, out ResourceType usedWeapon))
                {
                    InventoryHUD.ShowStatusMessage("Need 1 Spear or Sword (craft at Blacksmith) to arm & mount recruit!", 3.0f);
                    return;
                }

                if (mountGold > 0) MilitaryTrainingBuilding.TryConsumeTreasuryGold(mountGold);
                CommitToMilitaryBranch(grantedBranch);
                SetMounted(true);
                InventoryHUD.ShowStatusMessage($"{name} armed with {usedWeapon} & mounted as Mounted {grantedBranch}!", 2.8f);
            }
            else if (!isMounted)
            {
                if (mountGold > 0) MilitaryTrainingBuilding.TryConsumeTreasuryGold(mountGold);
                SetMounted(true);
                InventoryHUD.ShowStatusMessage($"{name} mounted up as Mounted {committedBranch}!", 2.8f);
            }
        }
        else if (committedBranch == MilitaryBranch.None)
        {
            MilitaryBranch targetBranch = building.GetMilitaryBranch();
            if (targetBranch == MilitaryBranch.Crossbowman && !TechManager.CheckRequirement(BlacksmithProduction.CrossbowsTechId))
            {
                string reqName = TechManager.FormatRequirementName(BlacksmithProduction.CrossbowsTechId);
                InventoryHUD.ShowStatusMessage($"Requires {reqName} technology to train Crossbowmen!", 3.0f);
                return;
            }

            int goldReq = building.GetRequiredGoldToCommit();
            if (goldReq > 0 && !MilitaryTrainingBuilding.HasTreasuryGold(goldReq))
            {
                InventoryHUD.ShowStatusMessage($"Need {goldReq} Gold in Treasury to train as {targetBranch}!", 3.0f);
                return;
            }

            if (building.requiresWeaponToCommit)
            {
                ResourceType reqWeapon = building.GetRequiredWeapon();
                if (!building.TryConsumeRequiredWeapon())
                {
                    InventoryHUD.ShowStatusMessage($"Need 1 {reqWeapon} (craft at Blacksmith) to train as {targetBranch}!", 3.0f);
                    return;
                }

                if (goldReq > 0) MilitaryTrainingBuilding.TryConsumeTreasuryGold(goldReq);
                CommitToMilitaryBranch(targetBranch);
                InventoryHUD.ShowStatusMessage($"{name} armed with {reqWeapon} — committed as {targetBranch}!", 2.8f);
            }
        }

        StandDown(false);
        RestoreChopVisuals();
        if (_trainingBuilding != null && _trainingBuilding != building)
        {
            LeaveTrainingBuilding();
        }
        else
        {
            LeaveResearchHall();
            LeaveBlacksmith();
        }

        // Keep any carried items safely in villagerInventory while leaving civilian jobs.
        ClearTaskTargets();

        if (!building.TryRegisterTrainee(this, out Vector3 standPos, out Vector3 lookTarget))
        {
            InventoryHUD.ShowStatusMessage("Training building full!");
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        _trainingBuilding = building;
        _trainingLookTarget = lookTarget;

        Vector3 destination = SampleNavMeshPoint(standPos, building.transform.position);
        _agent.SetDestination(destination);
        // Keep the villager's committed weapon equipped (including when mounting up at the Stable!).
        ToolType equipWeapon = committedBranch != MilitaryBranch.None ? GetBestWeapon() : building.GetBranchWeaponTool();
        EquipTool(equipWeapon, false);
        SetState(VillagerState.WalkingToTraining, building.trainedSkill);
    }

    public void CommandWorkAtBlacksmith(BlacksmithProduction smithy)
    {
        if (smithy == null || !smithy.isActiveAndEnabled || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        if (_trainingBuilding != null)
        {
            _trainingBuilding.UnregisterTrainee(this);
            _trainingBuilding = null;
        }
        LeaveResearchHall();
        if (_blacksmith != null && _blacksmith != smithy)
        {
            LeaveBlacksmith();
        }

        ClearTaskTargets();

        if (!smithy.TryRegisterSmith(this, out Vector3 standPos, out Vector3 lookTarget))
        {
            InventoryHUD.ShowStatusMessage("Blacksmith forge slots full!");
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        _blacksmith = smithy;
        _blacksmithLookTarget = lookTarget;

        Vector3 destination = SampleNavMeshPoint(standPos, smithy.transform.position);
        _agent.SetDestination(destination);
        EquipTool(ToolType.Pickaxe, false);
        SetState(VillagerState.WalkingToSmith, SkillType.Crafting);
    }

    public void CommandBuild(ConstructionSite site)
    {
        if (site == null || site.IsComplete || !site.isActiveAndEnabled || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        if (_trainingBuilding != null)
        {
            _trainingBuilding.UnregisterTrainee(this);
            _trainingBuilding = null;
        }
        LeaveResearchHall();
        LeaveBlacksmith();
        if (_constructionSite != null && _constructionSite != site)
        {
            LeaveConstructionSite();
        }

        ClearTaskTargets();

        _constructionSite = site;
        _constructionSite.RegisterBuilder(this);

        Vector3 destination = GetBuildingApproachPoint(site.transform, buildingStopOffset);
        _agent.SetDestination(destination);
        EquipTool(ToolType.Axe, false);
        SetState(VillagerState.WalkingToBuild, SkillType.Building);
    }

    public void NotifyConstructionComplete(ConstructionSite site)
    {
        if (_constructionSite != site) return;
        _constructionSite = null;
        UnequipTool();
        if (_agent != null && _agent.isOnNavMesh)
        {
            _agent.ResetPath();
        }
        SetState(VillagerState.Idle, null);
    }

    public void CommandResearch(ResearchHallBuilding hall)
    {
        if (hall == null || !hall.isActiveAndEnabled || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        if (_trainingBuilding != null)
        {
            _trainingBuilding.UnregisterTrainee(this);
            _trainingBuilding = null;
        }

        if (_researchHall != null && _researchHall != hall)
        {
            LeaveResearchHall();
        }

        ClearTaskTargets();
        UnequipTool();

        if (!hall.TryRegisterScholar(this, out Vector3 standPos, out Vector3 lookTarget))
        {
            InventoryHUD.ShowStatusMessage("Research Hall scholar slots full!");
            SetState(VillagerState.Idle, null);
            return;
        }

        _researchHall = hall;
        _researchLookTarget = lookTarget;

        Vector3 destination = SampleNavMeshPoint(standPos, hall.transform.position);
        _agent.SetDestination(destination);
        SetState(VillagerState.WalkingToResearch, null);
    }

    public void CommandHaul(StorageNode source)
    {
        if (source == null || source.role != StorageRole.ProducerBuffer || source.inventory == null)
        {
            return;
        }

        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();

        if (!source.NeedsPickup(out ResourceType resType) && !source.TryGetAnyStoredResource(out resType))
        {
            InventoryHUD.ShowStatusMessage($"{source.name} buffer is empty.");
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!TryFindDepositFor(resType, source.transform.position, out StorageNode bestDeposit))
        {
            InventoryHUD.ShowStatusMessage("Storage full!");
            SetState(VillagerState.Idle, null);
            return;
        }

        _isHaulJob = true;
        _haulSource = source;
        _targetDeposit = bestDeposit;
        _haulResourceType = resType;
        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();

        if (villagerInventory != null && villagerInventory.IsFull && villagerInventory.HasAmount(resType, 1))
        {
            StartHaulingToDeposit(_targetDeposit);
            return;
        }

        MoveToPickupSource(_haulSource);
    }

    public void CommandDepositTo(StorageNode deposit)
    {
        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();

        if (deposit == null)
        {
            CommandDeposit();
            return;
        }

        if (villagerInventory != null && TryFindCarriedResourceForDeposit(deposit, out ResourceType carriedType))
        {
            if (!deposit.HasSpaceFor(carriedType, 1))
            {
                InventoryHUD.ShowStatusMessage("Storage full!");
                SetState(VillagerState.Idle, null);
                return;
            }

            _isHaulJob = true;
            _haulResourceType = carriedType;
            _targetDeposit = deposit;
            StartHaulingToDeposit(deposit);
            return;
        }

        Vector3 near = GetBuildingApproachPoint(deposit.transform, buildingStopOffset);
        _agent.SetDestination(near);
        SetState(VillagerState.Moving, null);
    }

    public void CommandDeposit()
    {
        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();

        if (villagerInventory != null && TryGetPrimaryCarriedResource(out ResourceType carriedType))
        {
            _gatheredResourceType = carriedType;
            _gatheredSkill = GetGatherSkillForResource(carriedType);
            StartHaulingGatheredResource();
        }
        else if (woodpile != null)
        {
            CommandMoveTo(GetApproachPoint(woodpile.position, woodpileStopOffset));
        }
    }

    public void ResetToIdleAfterLoad(Vector3 position, Quaternion rotation, bool restoreMustered = false)
    {
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        _isMustered = restoreMustered;
        _hasMusterFacing = false;

        if (_agent != null)
        {
            if (_agent.isOnNavMesh)
            {
                _agent.ResetPath();
            }

            _agent.Warp(position);
            _agent.updateRotation = true;
        }
        else
        {
            transform.position = position;
        }

        transform.rotation = rotation;
        ApplyCarryCapacityForSkill(SkillType.Woodcutting);

        if (_isMustered)
        {
            ApplyMusterGear(true);
            SyncCarriedVisual();
            SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
        }
        else
        {
            ApplyMusterGear(false);
            UnequipTool();
            SyncCarriedVisual();
            SetState(VillagerState.Idle, null);
        }
    }

    private void Update()
    {
        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        if (_combatAttackTimer > 0f)
        {
            _combatAttackTimer -= Time.deltaTime;
        }

        switch (currentState)
        {
            case VillagerState.Idle:
                break;

            case VillagerState.Moving:
                UpdateMoving();
                break;

            case VillagerState.WalkingToTree:
                UpdateWalkingToNode();
                break;

            case VillagerState.Chopping:
                UpdateGathering();
                break;

            case VillagerState.HaulingToWoodpile:
                UpdateHaulingGathered();
                break;

            case VillagerState.WalkingToPickup:
                UpdateWalkingToPickup();
                break;

            case VillagerState.PickingUp:
                UpdatePickingUp();
                break;

            case VillagerState.HaulingToDeposit:
                UpdateHaulingToDeposit();
                break;

            case VillagerState.Depositing:
                UpdateDepositing();
                break;

            case VillagerState.WalkingToTraining:
                UpdateWalkingToTraining();
                break;

            case VillagerState.Training:
                UpdateTraining();
                break;

            case VillagerState.WalkingToResearch:
                UpdateWalkingToResearch();
                break;

            case VillagerState.Researching:
                UpdateResearching();
                break;

            case VillagerState.WalkingToSmith:
                UpdateWalkingToSmith();
                break;

            case VillagerState.Smithing:
                UpdateSmithing();
                break;

            case VillagerState.WalkingToBuild:
                UpdateWalkingToBuild();
                break;

            case VillagerState.Building:
                UpdateBuilding();
                break;

            case VillagerState.MusteredMoving:
                UpdateMusteredMoving();
                break;

            case VillagerState.MusteredStandby:
                UpdateMusteredStandby();
                break;

            case VillagerState.ChasingEnemy:
                UpdateChasingEnemy();
                break;

            case VillagerState.AttackingEnemy:
                UpdateAttackingEnemy();
                break;
        }
    }

    private void UpdateMusteredStandby()
    {
        if (toolController != null)
        {
            toolController.SetSwinging(false);
        }

        _combatScanTimer -= Time.deltaTime;
        if (_combatScanTimer > 0f)
        {
            return;
        }

        _combatScanTimer = 0.4f;
        float range = combatStats != null && combatStats.IsRangedSpecialist
            ? Mathf.Max(musterAutoEngageRadius, combatStats.AttackRange + 2.5f)
            : musterAutoEngageRadius;

        EnemyUnit nearest = FindNearestActiveEnemy(range);
        if (nearest != null)
        {
            _targetEnemy = nearest;
            _combatRepathTimer = 0f;
            SetState(VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
        }
    }

    private void UpdateChasingEnemy()
    {
        if (_targetEnemy == null || !_targetEnemy.IsAlive)
        {
            _targetEnemy = FindNearestActiveEnemy(musterAutoEngageRadius);
            if (_targetEnemy == null)
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                if (toolController != null) toolController.SetSwinging(false);
                SetState(_isMustered ? VillagerState.MusteredStandby : VillagerState.Idle, _isMustered ? GetPrimaryCombatSkill() : (SkillType?)null);
                return;
            }
        }

        if (toolController != null)
        {
            toolController.SetSwinging(false);
        }

        float attackRange = combatStats != null ? combatStats.AttackRange : 1.85f;
        Vector3 delta = _targetEnemy.transform.position - transform.position;
        delta.y = 0f;
        if (delta.magnitude <= attackRange)
        {
            _agent.ResetPath();
            SetState(VillagerState.AttackingEnemy, GetPrimaryCombatSkill());
            return;
        }

        _combatRepathTimer -= Time.deltaTime;
        if (_combatRepathTimer <= 0f)
        {
            _combatRepathTimer = 0.3f;
            Vector3 chaseTarget = _targetEnemy.transform.position;
            if (_attackOffsetEnemy == _targetEnemy)
            {
                chaseTarget += _attackApproachOffset;
                chaseTarget.y = TerrainUtility.SampleHeight(chaseTarget);
                chaseTarget = SampleNavMeshPoint(chaseTarget, _targetEnemy.transform.position);
            }
            _agent.SetDestination(chaseTarget);
        }
    }

    private void UpdateAttackingEnemy()
    {
        if (_targetEnemy == null || !_targetEnemy.IsAlive)
        {
            if (toolController != null) toolController.SetSwinging(false);
            _targetEnemy = FindNearestActiveEnemy(musterAutoEngageRadius);
            if (_targetEnemy != null)
            {
                _combatRepathTimer = 0f;
                SetState(VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
            }
            else
            {
                SetState(_isMustered ? VillagerState.MusteredStandby : VillagerState.Idle, _isMustered ? GetPrimaryCombatSkill() : (SkillType?)null);
            }
            return;
        }

        float attackRange = combatStats != null ? combatStats.AttackRange : 1.85f;
        Vector3 delta = _targetEnemy.transform.position - transform.position;
        delta.y = 0f;
        if (delta.magnitude > attackRange + 0.75f)
        {
            if (toolController != null) toolController.SetSwinging(false);
            _combatRepathTimer = 0f;
            SetState(VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
            return;
        }

        FaceTargetHorizontally(_targetEnemy.transform.position);
        if (toolController != null)
        {
            toolController.SetSwinging(true);
        }

        if (_combatAttackTimer <= 0f)
        {
            float cd = combatStats != null ? combatStats.AttackCooldown : 1.15f;
            int baseDmg = combatStats != null ? combatStats.EffectiveAttack : 8;
            int armorPen = combatStats != null ? combatStats.ArmorPenetration : 0;
            SkillType attackSkill = GetPrimaryCombatSkill();
            int dmg = CombatMath.ApplyCombatModifiers(baseDmg, attackSkill, transform.position, _targetEnemy.transform.position, out _);
            bool isRanged = combatStats != null && combatStats.IsRangedSpecialist;
            bool isCrossbow = combatStats != null && combatStats.IsCrossbowSpecialist;
            _combatAttackTimer = cd;

            if (_targetEnemy.health != null)
            {
                if (isRanged)
                {
                    float mountHeight = isMounted ? 0.72f : 0f;
                    Vector3 spawnOrigin = transform.position + Vector3.up * (0.45f + mountHeight) + transform.forward * 0.4f;
                    SimpleProjectile.SpawnArrow(spawnOrigin, _targetEnemy.health, dmg, gameObject, isCrossbow ? 32f : 24f, armorPen, isCrossbow);
                }
                else
                {
                    _targetEnemy.health.TakeDamage(dmg, gameObject, armorPen);
                }

                if (villagerSkills != null && xpPerCombatHit > 0)
                {
                    villagerSkills.AddXp(GetPrimaryCombatSkill(), xpPerCombatHit);
                }
            }
        }
    }

    private EnemyUnit FindNearestActiveEnemy(float maxRadius)
    {
        float bestSq = maxRadius * maxRadius;
        EnemyUnit best = null;
        IReadOnlyList<EnemyUnit> enemies = EnemyUnit.ActiveEnemies;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyUnit e = enemies[i];
            if (e == null || !e.IsAlive) continue;

            Vector3 d = e.transform.position - transform.position;
            d.y = 0f;
            float dSq = d.sqrMagnitude;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = e;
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

        // Auto-defend against attacking raiders if idle or not already fighting another raider.
        EnemyUnit attackingEnemy = attacker.GetComponent<EnemyUnit>();
        if (attackingEnemy != null && attackingEnemy.IsAlive &&
            currentState != VillagerState.AttackingEnemy &&
            currentState != VillagerState.ChasingEnemy)
        {
            CommandAttack(attackingEnemy);
        }
    }

    private void UpdateMusteredMoving()
    {
        if (HasArrived())
        {
            _agent.ResetPath();
            if (_hasMusterFacing)
            {
                transform.rotation = _musterTargetFacing;
            }

            SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
        }
    }

    private void UpdateMoving()
    {
        if (HasArrived())
        {
            _agent.ResetPath();
            SetState(VillagerState.Idle, null);
        }
    }

    private void UpdateWalkingToNode()
    {
        if (_targetNode == null || _targetNode.IsDepleted)
        {
            _targetNode = null;
            _agent.ResetPath();

            if (villagerInventory != null && villagerInventory.TotalItems > 0)
            {
                StartHaulingGatheredResource();
            }
            else
            {
                SetState(VillagerState.Idle, null);
            }

            return;
        }

        if (!HasArrived())
        {
            return;
        }

        _agent.ResetPath();
        FaceTargetHorizontally(_targetNode.transform.position);

        _chopBasePosition = transform.position;
        _chopBaseRotation = transform.rotation;
        _chopAnimTime = 0f;
        _isChopVisualActive = true;
        _agent.updateRotation = false;

        _stateTimer = GetEffectiveGatherDuration(_gatheredSkill);
        EquipToolForSkill(_gatheredSkill, true);
        SetState(VillagerState.Chopping, _gatheredSkill);
    }

    private void UpdateGathering()
    {
        if (_targetNode == null || _targetNode.IsDepleted)
        {
            RestoreChopVisuals();
            _targetNode = null;

            if (villagerInventory != null && villagerInventory.TotalItems > 0)
            {
                StartHaulingGatheredResource();
            }
            else
            {
                SetState(VillagerState.Idle, null);
            }

            return;
        }

        _chopAnimTime += Time.deltaTime;
        // If using a skeletal rig, let VillagerProceduralRig animate the torso & arms without tipping the whole capsule.
        if (_proceduralRig == null)
        {
            float swing = Mathf.Sin(_chopAnimTime * chopRockSpeed);
            transform.rotation = _chopBaseRotation * Quaternion.Euler(swing * chopRockAngle, 0f, 0f);

            Vector3 bobPos = _chopBasePosition;
            bobPos.y += Mathf.Abs(swing) * chopBobHeight;
            transform.position = bobPos;
        }

        _stateTimer -= Time.deltaTime;
        if (_stateTimer > 0f)
        {
            return;
        }

        RestoreChopVisuals();

        bool harvested = _targetNode.HarvestOne(transform.position);
        if (!harvested)
        {
            _targetNode = null;
            if (villagerInventory != null && villagerInventory.TotalItems > 0)
            {
                StartHaulingGatheredResource();
            }
            else
            {
                SetState(VillagerState.Idle, null);
            }

            return;
        }

        if (villagerInventory != null)
        {
            villagerInventory.Add(_targetNode.resourceType, 1);
        }

        // If villager can carry more (Lv.2+ = 2, Lv.4+ = 3) and node still has yield, keep gathering.
        if (villagerInventory != null && !villagerInventory.IsFull && !_targetNode.IsDepleted)
        {
            _chopBasePosition = transform.position;
            _chopBaseRotation = transform.rotation;
            _chopAnimTime = 0f;
            _isChopVisualActive = true;
            _agent.updateRotation = false;
            _stateTimer = GetEffectiveGatherDuration(_gatheredSkill);
            EquipToolForSkill(_gatheredSkill, true);
            return;
        }

        UnequipTool();
        StartHaulingGatheredResource();
    }

    private void UpdateHaulingGathered()
    {
        if (_targetDeposit != null && !_targetDeposit.isActiveAndEnabled)
        {
            _targetDeposit = null;
        }

        Transform dropTransform = _targetDeposit != null ? _targetDeposit.transform : woodpile;
        if (!HasArrivedAtBuilding(dropTransform))
        {
            return;
        }

        _agent.ResetPath();
        if (dropTransform != null)
        {
            FaceTargetHorizontally(dropTransform.position);
        }

        _stateTimer = depositDuration;
        SetState(VillagerState.Depositing, _gatheredSkill);
    }

    private void UpdateWalkingToPickup()
    {
        if (_haulSource == null || !_haulSource.isActiveAndEnabled || _haulSource.inventory == null)
        {
            ClearTaskTargets();
            _agent.ResetPath();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!HasArrivedAtBuilding(_haulSource.transform))
        {
            return;
        }

        _agent.ResetPath();
        FaceTargetHorizontally(_haulSource.transform.position);
        _stateTimer = pickupDuration;
        SetState(VillagerState.PickingUp, null);
    }

    private void UpdatePickingUp()
    {
        _stateTimer -= Time.deltaTime;
        if (_stateTimer > 0f)
        {
            return;
        }

        if (_haulSource == null || _haulSource.inventory == null || villagerInventory == null)
        {
            ClearTaskTargets();
            SetState(VillagerState.Idle, null);
            return;
        }

        int availableInBuffer = _haulSource.inventory.GetAmount(_haulResourceType);
        if (availableInBuffer <= 0 && !_haulSource.TryGetAnyStoredResource(out _haulResourceType))
        {
            if (villagerInventory.TotalItems > 0 && TryFindDepositFor(_haulResourceType, transform.position, out StorageNode existingDeposit))
            {
                _targetDeposit = existingDeposit;
                StartHaulingToDeposit(_targetDeposit);
                return;
            }

            ClearTaskTargets();
            SetState(VillagerState.Idle, null);
            return;
        }

        availableInBuffer = _haulSource.inventory.GetAmount(_haulResourceType);
        int freeCapacity = villagerInventory.maxCapacity > 0
            ? Mathf.Max(0, villagerInventory.maxCapacity - villagerInventory.TotalItems)
            : availableInBuffer;

        int toTake = Mathf.Min(availableInBuffer, freeCapacity);
        if (toTake > 0)
        {
            int removed = _haulSource.inventory.Remove(_haulResourceType, toTake);
            if (removed > 0)
            {
                int added = villagerInventory.Add(_haulResourceType, removed);
                if (added < removed)
                {
                    _haulSource.inventory.Add(_haulResourceType, removed - added);
                }
            }
        }

        if (villagerInventory.GetAmount(_haulResourceType) <= 0)
        {
            ClearTaskTargets();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!TryFindDepositFor(_haulResourceType, transform.position, out StorageNode bestDeposit))
        {
            InventoryHUD.ShowStatusMessage("Storage full!");
            ClearTaskTargets();
            SetState(VillagerState.Idle, null);
            return;
        }

        _targetDeposit = bestDeposit;
        StartHaulingToDeposit(_targetDeposit);
    }

    private void UpdateHaulingToDeposit()
    {
        if (_targetDeposit == null || !_targetDeposit.isActiveAndEnabled)
        {
            if (TryFindDepositFor(_haulResourceType, transform.position, out StorageNode fallbackDeposit))
            {
                _targetDeposit = fallbackDeposit;
                StartHaulingToDeposit(_targetDeposit);
                return;
            }

            InventoryHUD.ShowStatusMessage("Storage full!");
            ClearTaskTargets();
            _agent.ResetPath();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!HasArrivedAtBuilding(_targetDeposit.transform))
        {
            return;
        }

        _agent.ResetPath();
        FaceTargetHorizontally(_targetDeposit.transform.position);
        _stateTimer = depositDuration;
        SetState(VillagerState.Depositing, null);
    }

    private void UpdateDepositing()
    {
        _stateTimer -= Time.deltaTime;
        if (_stateTimer > 0f)
        {
            return;
        }

        if (_isHaulJob)
        {
            CompleteLogisticsDeposit();
            return;
        }

        CompleteGatheredDeposit();
    }

    private void UpdateWalkingToTraining()
    {
        if (_trainingBuilding == null || !_trainingBuilding.isActiveAndEnabled)
        {
            LeaveTrainingBuilding();
            UnequipTool();
            _agent.ResetPath();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!HasArrived())
        {
            return;
        }

        _agent.ResetPath();
        FaceTargetHorizontally(_trainingLookTarget);

        _chopBasePosition = transform.position;
        _chopBaseRotation = transform.rotation;
        _chopAnimTime = 0f;
        _isChopVisualActive = true;
        _agent.updateRotation = false;

        ToolType activeTrainWeapon = committedBranch != MilitaryBranch.None
            ? GetBestWeapon()
            : _trainingBuilding.GetBranchWeaponTool();
        EquipTool(activeTrainWeapon, activeTrainWeapon != ToolType.None);
        _trainingCycleTimer = Mathf.Max(0.5f, _trainingBuilding.cycleDuration);
        SetState(VillagerState.Training, _trainingBuilding.trainedSkill);
    }

    private void UpdateTraining()
    {
        if (_trainingBuilding == null || !_trainingBuilding.isActiveAndEnabled)
        {
            RestoreChopVisuals();
            LeaveTrainingBuilding();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        _chopAnimTime += Time.deltaTime;
        if (_proceduralRig == null)
        {
            if (_trainingBuilding.trainingTool == ToolType.Bow)
            {
                float aimSway = Mathf.Sin(_chopAnimTime * 2.2f);
                transform.rotation = _chopBaseRotation * Quaternion.Euler(aimSway * 2.5f, aimSway * 4f, 0f);
                Vector3 bobPos = _chopBasePosition;
                bobPos.y += Mathf.Abs(aimSway) * 0.02f;
                transform.position = bobPos;
            }
            else if (_trainingBuilding.trainingTool == ToolType.Sword)
            {
                float drill = Mathf.Sin(_chopAnimTime * 8.5f);
                transform.rotation = _chopBaseRotation * Quaternion.Euler(drill * 11f, 0f, 0f);
                Vector3 bobPos = _chopBasePosition;
                bobPos.y += Mathf.Abs(drill) * 0.06f;
                transform.position = bobPos;
            }
            else
            {
                float ride = Mathf.Sin(_chopAnimTime * 6.5f);
                transform.rotation = _chopBaseRotation * Quaternion.Euler(ride * 6f, 0f, 0f);
                Vector3 bobPos = _chopBasePosition;
                bobPos.y += Mathf.Abs(ride) * 0.08f;
                transform.position = bobPos;
            }
        }

        _trainingCycleTimer -= Time.deltaTime;
        if (_trainingCycleTimer <= 0f)
        {
            if (villagerSkills != null)
            {
                int xpGain = _trainingBuilding.GetEffectiveXpPerCycle();
                villagerSkills.AddXp(_trainingBuilding.trainedSkill, xpGain);
            }

            _trainingCycleTimer = Mathf.Max(0.5f, _trainingBuilding.cycleDuration);
        }
    }

    private void LeaveTrainingBuilding()
    {
        if (_trainingBuilding != null)
        {
            _trainingBuilding.UnregisterTrainee(this);
            _trainingBuilding = null;
        }

        LeaveResearchHall();
        LeaveBlacksmith();
        LeaveConstructionSite();
    }

    private void LeaveConstructionSite()
    {
        if (_constructionSite != null)
        {
            _constructionSite.UnregisterBuilder(this);
            _constructionSite = null;
        }
    }

    private void UpdateWalkingToBuild()
    {
        if (_constructionSite == null || _constructionSite.IsComplete || !_constructionSite.isActiveAndEnabled)
        {
            LeaveConstructionSite();
            _agent.ResetPath();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (HasArrivedAtBuilding(_constructionSite.transform))
        {
            _agent.ResetPath();
            FaceTargetHorizontally(_constructionSite.transform.position);
            EquipTool(ToolType.Axe, true);
            SetState(VillagerState.Building, SkillType.Building);
        }
    }

    private void UpdateBuilding()
    {
        if (_constructionSite == null || _constructionSite.IsComplete || !_constructionSite.isActiveAndEnabled)
        {
            LeaveConstructionSite();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        FaceTargetHorizontally(_constructionSite.transform.position);
        if (toolController != null)
        {
            toolController.SetSwinging(true);
        }
    }

    private void LeaveBlacksmith()
    {
        if (_blacksmith != null)
        {
            _blacksmith.UnregisterSmith(this);
            _blacksmith = null;
        }
    }

    private void UpdateWalkingToSmith()
    {
        if (_blacksmith == null || !_blacksmith.isActiveAndEnabled)
        {
            LeaveBlacksmith();
            _agent.ResetPath();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (HasArrived())
        {
            _agent.ResetPath();
            FaceTargetHorizontally(_blacksmithLookTarget);
            EquipTool(ToolType.Pickaxe, _blacksmith.IsCraftingActive);
            SetState(VillagerState.Smithing, SkillType.Crafting);
        }
    }

    private void UpdateSmithing()
    {
        if (_blacksmith == null || !_blacksmith.isActiveAndEnabled)
        {
            LeaveBlacksmith();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        FaceTargetHorizontally(_blacksmithLookTarget);
        if (toolController != null)
        {
            toolController.SetSwinging(_blacksmith.IsCraftingActive);
        }
    }

    private void LeaveResearchHall()
    {
        if (_researchHall != null)
        {
            _researchHall.UnregisterScholar(this);
            _researchHall = null;
        }
    }

    private void UpdateWalkingToResearch()
    {
        if (_researchHall == null || !_researchHall.isActiveAndEnabled)
        {
            LeaveResearchHall();
            _agent.ResetPath();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (HasArrived())
        {
            _agent.ResetPath();
            FaceTargetHorizontally(_researchLookTarget);
            SetState(VillagerState.Researching, null);
        }
    }

    private void UpdateResearching()
    {
        if (_researchHall == null || !_researchHall.isActiveAndEnabled)
        {
            LeaveResearchHall();
            SetState(VillagerState.Idle, null);
            return;
        }

        FaceTargetHorizontally(_researchLookTarget);
    }

    private void CompleteLogisticsDeposit()
    {
        Inventory depositInv = _targetDeposit != null ? _targetDeposit.inventory : null;
        if (depositInv == null || villagerInventory == null || !_targetDeposit.HasSpaceFor(_haulResourceType, 1))
        {
            if (TryFindDepositFor(_haulResourceType, transform.position, out StorageNode altDeposit))
            {
                _targetDeposit = altDeposit;
                StartHaulingToDeposit(_targetDeposit);
                return;
            }

            InventoryHUD.ShowStatusMessage("Storage full!");
            ClearTaskTargets();
            SetState(VillagerState.Idle, null);
            return;
        }

        int carried = villagerInventory.GetAmount(_haulResourceType);
        if (carried > 0)
        {
            int removed = villagerInventory.Remove(_haulResourceType, carried);
            if (removed > 0)
            {
                int added = depositInv.Add(_haulResourceType, removed);
                if (added < removed)
                {
                    villagerInventory.Add(_haulResourceType, removed - added);
                    InventoryHUD.ShowStatusMessage("Storage full!");
                }
            }
        }

        if (_haulSource != null && _haulSource.isActiveAndEnabled && _haulSource.TryGetAnyStoredResource(out ResourceType nextType))
        {
            if (TryFindDepositFor(nextType, _haulSource.transform.position, out StorageNode nextDeposit))
            {
                _haulResourceType = nextType;
                _targetDeposit = nextDeposit;
                MoveToPickupSource(_haulSource);
                return;
            }

            InventoryHUD.ShowStatusMessage("Storage full!");
        }

        ClearTaskTargets();
        SetState(VillagerState.Idle, null);
    }

    private void CompleteGatheredDeposit()
    {
        ResolveStockpile();

        Inventory targetInv = _targetDeposit != null && _targetDeposit.HasSpaceFor(_gatheredResourceType, 1)
            ? _targetDeposit.inventory
            : null;

        if (targetInv == null && TryFindGatherDropoffFor(_gatheredResourceType, transform.position, out StorageNode bestDeposit))
        {
            _targetDeposit = bestDeposit;
            targetInv = bestDeposit.inventory;
        }

        if (targetInv == null)
        {
            targetInv = stockpileInventory;
        }

        int depositedAmount = 0;
        if (villagerInventory != null && targetInv != null)
        {
            int carried = villagerInventory.GetAmount(_gatheredResourceType);
            if (carried > 0)
            {
                int removed = villagerInventory.Remove(_gatheredResourceType, carried);
                if (removed > 0)
                {
                    depositedAmount = targetInv.Add(_gatheredResourceType, removed);
                    if (depositedAmount < removed)
                    {
                        villagerInventory.Add(_gatheredResourceType, removed - depositedAmount);
                    }
                }
            }
        }

        if (depositedAmount > 0 && villagerSkills != null && xpPerUnitDeposited > 0)
        {
            villagerSkills.AddXp(_gatheredSkill, xpPerUnitDeposited * depositedAmount);
        }

        if (depositedAmount <= 0 && villagerInventory != null && villagerInventory.IsFull)
        {
            InventoryHUD.ShowStatusMessage("Storage full!");
            _targetNode = null;
            _targetDeposit = null;
            SetState(VillagerState.Idle, null);
            return;
        }

        // Automatically return to the same resource node until depleted or re-ordered.
        if (_targetNode != null && !_targetNode.IsDepleted)
        {
            _gatheredResourceType = _targetNode.resourceType;
            _gatheredSkill = _targetNode.requiredSkill;
            ApplyCarryCapacityForSkill(_gatheredSkill);
            MoveToTargetNode();
        }
        else
        {
            _targetNode = null;
            _targetDeposit = null;
            SetState(VillagerState.Idle, null);
        }
    }

    private void StartHaulingGatheredResource()
    {
        UnequipTool();
        ResolveStockpile();

        // Deliver gathered resources to the closest accepting StorageNode (including Woodcutter / Stone Camp buffers OR Woodpile / Granary).
        if (TryFindGatherDropoffFor(_gatheredResourceType, transform.position, out StorageNode bestDropoff))
        {
            _targetDeposit = bestDropoff;
            Vector3 dropPoint = GetBuildingApproachPoint(bestDropoff.transform, buildingStopOffset);
            _agent.SetDestination(dropPoint);
            SetState(VillagerState.HaulingToWoodpile, _gatheredSkill);
            return;
        }

        if (woodpile != null && stockpileInventory != null && !stockpileInventory.IsFull)
        {
            _targetDeposit = woodpile.GetComponent<StorageNode>();
            Vector3 dropPoint = GetBuildingApproachPoint(woodpile, woodpileStopOffset);
            _agent.SetDestination(dropPoint);
            SetState(VillagerState.HaulingToWoodpile, _gatheredSkill);
            return;
        }

        InventoryHUD.ShowStatusMessage("Storage full!");
        _targetNode = null;
        _targetDeposit = null;
        SetState(VillagerState.Idle, null);
    }

    private void MoveToTargetNode()
    {
        EquipToolForSkill(_gatheredSkill, false);
        float stopDistance = GetNodeApproachDistance(_targetNode);
        Vector3 approachPoint = GetApproachPoint(_targetNode.transform.position, stopDistance);
        _agent.SetDestination(approachPoint);
        SetState(VillagerState.WalkingToTree, _gatheredSkill);
    }

    private float GetNodeApproachDistance(HarvestableNode node)
    {
        if (node == null)
        {
            return nodeStopOffset;
        }

        NavMeshObstacle obs = node.GetComponent<NavMeshObstacle>();
        if (obs != null)
        {
            float obsRadius = obs.shape == NavMeshObstacleShape.Capsule
                ? obs.radius * Mathf.Max(node.transform.lossyScale.x, node.transform.lossyScale.z)
                : Mathf.Max(obs.size.x * node.transform.lossyScale.x, obs.size.z * node.transform.lossyScale.z) * 0.5f;
            float agentRadius = _agent != null ? _agent.radius : 0.5f;
            return Mathf.Clamp(obsRadius + agentRadius + 0.15f, 0.95f, nodeStopOffset + 0.5f);
        }

        return nodeStopOffset;
    }

    private void MoveToPickupSource(StorageNode source)
    {
        Vector3 approach = GetBuildingApproachPoint(source.transform, buildingStopOffset);
        _agent.SetDestination(approach);
        SetState(VillagerState.WalkingToPickup, null);
    }

    private void StartHaulingToDeposit(StorageNode deposit)
    {
        Vector3 approach = GetBuildingApproachPoint(deposit.transform, buildingStopOffset);
        _agent.SetDestination(approach);
        SetState(VillagerState.HaulingToDeposit, null);
    }

    private bool TryFindDepositFor(ResourceType type, Vector3 fromPos, out StorageNode deposit)
    {
        deposit = null;
        LogisticsManager manager = LogisticsManager.Instance != null
            ? LogisticsManager.Instance
            : FindAnyObjectByType<LogisticsManager>();

        if (manager != null)
        {
            return manager.TryFindBestDeposit(type, fromPos, out deposit);
        }

        return false;
    }

    private bool TryFindGatherDropoffFor(ResourceType type, Vector3 fromPos, out StorageNode dropoff)
    {
        dropoff = null;
        LogisticsManager manager = LogisticsManager.Instance != null
            ? LogisticsManager.Instance
            : FindAnyObjectByType<LogisticsManager>();

        if (manager != null)
        {
            return manager.TryFindBestGatherDropoff(type, fromPos, out dropoff);
        }

        return false;
    }

    private bool TryFindCarriedResourceForDeposit(StorageNode deposit, out ResourceType type)
    {
        type = ResourceType.Wood;
        if (villagerInventory == null || deposit == null)
        {
            return false;
        }

        foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
        {
            if (villagerInventory.HasAmount(res, 1) && deposit.Accepts(res))
            {
                type = res;
                return true;
            }
        }

        return false;
    }

    private bool TryGetPrimaryCarriedResource(out ResourceType type)
    {
        type = ResourceType.Wood;
        if (villagerInventory == null)
        {
            return false;
        }

        foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
        {
            if (villagerInventory.HasAmount(res, 1))
            {
                type = res;
                return true;
            }
        }

        return false;
    }

    private void ClearTaskTargets()
    {
        bool wasHauling = _isHaulJob;
        _targetNode = null;
        _haulSource = null;
        _targetDeposit = null;
        _isHaulJob = false;

        if (wasHauling)
        {
            ApplyCarryCapacityForSkill(_gatheredSkill);
            SyncCarriedVisual();
        }
    }

    private void HandleSkillLevelChanged(SkillType skill, int newLevel)
    {
        if (skill == _gatheredSkill)
        {
            ApplyCarryCapacityForSkill(skill);
        }
    }

    private void ApplyCarryCapacityForSkill(SkillType skill)
    {
        if (villagerInventory == null || villagerSkills == null)
        {
            return;
        }

        int skillLevel = villagerSkills.GetLevel(skill);
        int baseCap;
        if (skillLevel >= 4)
        {
            baseCap = 3;
        }
        else if (skillLevel >= 2)
        {
            baseCap = 2;
        }
        else
        {
            baseCap = 1;
        }

        int techBonus = TechManager.Instance != null ? TechManager.Instance.GetCarryCapacityBonus() : 0;
        int handcartBonus = 0;
        if (_isHaulJob)
        {
            if (_haulSource != null && _haulSource.supportsHandcartHauling)
            {
                handcartBonus = _haulSource.handcartBonusCapacity;
            }
            else
            {
                handcartBonus = defaultHandcartCarryBonus;
            }
        }

        villagerInventory.maxCapacity = baseCap + techBonus + handcartBonus;
    }

    private void HandleTechUnlocked(TechDefinition tech)
    {
        if (tech != null && tech.carryCapacityBonus > 0)
        {
            ApplyCarryCapacityForSkill(_gatheredSkill);
        }
    }

    private static ResourceType GetResourceForGatherSkill(SkillType skill)
    {
        switch (skill)
        {
            case SkillType.Woodcutting: return ResourceType.Wood;
            case SkillType.Farming: return ResourceType.Food;
            default: return ResourceType.Stone;
        }
    }

    private void SetState(VillagerState newState, SkillType? activeSkill)
    {
        currentState = newState;
        if (newState == VillagerState.Idle || newState == VillagerState.Moving)
        {
            UnequipTool();
        }

        if (_activeSkill != activeSkill)
        {
            _activeSkill = activeSkill;
            OnActiveSkillChanged?.Invoke(_activeSkill);
        }

        OnStatusChanged?.Invoke();
    }

    private void EquipToolForSkill(SkillType skill, bool swinging)
    {
        ToolType tool = skill == SkillType.Mining ? ToolType.Pickaxe : ToolType.Axe;
        EquipTool(tool, swinging);
    }

    private void EquipTool(ToolType tool, bool swinging)
    {
        if (toolController == null)
        {
            return;
        }

        toolController.EquipTool(tool);
        toolController.SetSwinging(swinging);
    }

    private void UnequipTool()
    {
        if (toolController != null)
        {
            toolController.SetSwinging(false);
            toolController.EquipTool(ToolType.None);
        }
    }

    private void ResolveStockpile()
    {
        if (woodpile == null)
        {
            GameObject wp = GameObject.Find("Woodpile");
            if (wp != null)
            {
                woodpile = wp.transform;
            }
        }

        if (stockpileInventory == null && woodpile != null)
        {
            stockpileInventory = woodpile.GetComponent<Inventory>();
        }
    }

    private void HandleVillagerInventoryChanged(ResourceType type, int newAmount)
    {
        SyncCarriedVisual();
    }

    private void SyncCarriedVisual()
    {
        if (_handcartVisual == null)
        {
            _handcartVisual = GetComponent<VillagerHandcartVisual>();
        }

        if (villagerInventory == null || _isMustered)
        {
            if (carriedLog != null) carriedLog.SetActive(false);
            if (carriedOre != null) carriedOre.SetActive(false);
            if (_handcartVisual != null) _handcartVisual.SetHandcartState(false, false, ResourceType.Wood);
            return;
        }

        bool useHandcart = _isHaulJob || villagerInventory.TotalItems > 3;
        if (useHandcart && _handcartVisual != null)
        {
            if (carriedLog != null) carriedLog.SetActive(false);
            if (carriedOre != null) carriedOre.SetActive(false);
            bool hasCargo = TryGetPrimaryCarriedResource(out ResourceType cargoType);
            _handcartVisual.SetHandcartState(true, hasCargo, hasCargo ? cargoType : _haulResourceType);
            return;
        }

        if (_handcartVisual != null)
        {
            _handcartVisual.SetHandcartState(false, false, ResourceType.Wood);
        }

        bool hasWood = villagerInventory.HasAmount(ResourceType.Wood, 1);
        bool hasStone = villagerInventory.HasAmount(ResourceType.Stone, 1);
        bool hasIron = villagerInventory.HasAmount(ResourceType.Iron, 1);
        bool hasFood = villagerInventory.HasAmount(ResourceType.Food, 1);
        bool hasGold = villagerInventory.HasAmount(ResourceType.Gold, 1);

        if (hasWood)
        {
            if (carriedLog != null) carriedLog.SetActive(true);
            if (carriedOre != null) carriedOre.SetActive(false);
            return;
        }

        if (hasStone || hasIron || hasFood || hasGold)
        {
            if (carriedLog != null) carriedLog.SetActive(false);
            if (carriedOre != null)
            {
                carriedOre.SetActive(true);
                if (_carriedOreRenderer == null)
                {
                    _carriedOreRenderer = carriedOre.GetComponent<Renderer>();
                }

                if (_carriedOreRenderer != null)
                {
                    if (hasGold && goldCarriedMaterial != null)
                    {
                        _carriedOreRenderer.sharedMaterial = goldCarriedMaterial;
                    }
                    else if (hasIron && ironCarriedMaterial != null)
                    {
                        _carriedOreRenderer.sharedMaterial = ironCarriedMaterial;
                    }
                    else if (hasStone && stoneCarriedMaterial != null)
                    {
                        _carriedOreRenderer.sharedMaterial = stoneCarriedMaterial;
                    }
                    else if (hasFood && foodCarriedMaterial != null)
                    {
                        _carriedOreRenderer.sharedMaterial = foodCarriedMaterial;
                    }
                }
            }

            return;
        }

        if (carriedLog != null) carriedLog.SetActive(false);
        if (carriedOre != null) carriedOre.SetActive(false);
    }

    private Vector3 GetBuildingApproachPoint(Transform building, float fallbackOffset)
    {
        if (building == null)
        {
            return transform.position;
        }

        float agentRadius = _agent != null ? _agent.radius : 0.5f;
        Collider col = building.GetComponent<Collider>();
        if (col != null && col.enabled)
        {
            // Project cleanly outside the closest face of the building's collider (works for rotated & upgraded buildings).
            Vector3 closest = col.ClosestPoint(transform.position);
            Vector3 outDir = transform.position - closest;
            outDir.y = 0f;
            if (outDir.sqrMagnitude < 0.0025f)
            {
                outDir = transform.position - building.position;
                outDir.y = 0f;
            }

            if (outDir.sqrMagnitude < 0.0025f)
            {
                outDir = Vector3.back;
            }
            else
            {
                outDir.Normalize();
            }

            Vector3 desired = closest + outDir * (agentRadius + 0.55f);
            desired.y = TerrainUtility.SampleHeight(desired);
            return SampleNavMeshPoint(desired, building.position);
        }

        return GetApproachPoint(building.position, fallbackOffset);
    }

    private Vector3 GetApproachPoint(Vector3 targetCenter, float offsetDistance)
    {
        Vector3 toVillager = transform.position - targetCenter;
        toVillager.y = 0f;

        Vector3 dir = toVillager.sqrMagnitude > 0.01f ? toVillager.normalized : Vector3.back;
        Vector3 desired = targetCenter + dir * offsetDistance;
        desired.y = TerrainUtility.SampleHeight(desired);

        return SampleNavMeshPoint(desired, targetCenter);
    }

    private bool HasArrivedAtBuilding(Transform building)
    {
        if (HasArrived())
        {
            return true;
        }

        if (building == null || _agent == null || _agent.pathPending)
        {
            return false;
        }

        // Also treat villager as arrived if they reached the building perimeter and slowed down
        // (prevents crowding deadlocks when multiple villagers deliver to the same building).
        Collider col = building.GetComponent<Collider>();
        Vector3 nearest = col != null && col.enabled ? col.ClosestPoint(transform.position) : building.position;
        Vector3 delta = transform.position - nearest;
        delta.y = 0f;

        float reachDist = col != null && col.enabled ? 1.65f : 2.35f;
        if (delta.sqrMagnitude <= reachDist * reachDist)
        {
            bool slowed = !_agent.hasPath || _agent.velocity.sqrMagnitude < 0.30f || _agent.remainingDistance <= 1.35f;
            if (slowed)
            {
                return true;
            }
        }

        return false;
    }

    private Vector3 SampleNavMeshPoint(Vector3 desired, Vector3? fallbackCenter = null)
    {
        if (NavMesh.SamplePosition(desired, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
        {
            return hit.position;
        }

        if (fallbackCenter.HasValue &&
            NavMesh.SamplePosition(fallbackCenter.Value, out hit, navMeshSampleRadius * 2f, NavMesh.AllAreas))
        {
            return hit.position;
        }

        return desired;
    }

    private bool HasArrived()
    {
        if (_agent.pathPending)
        {
            return false;
        }

        if (_agent.remainingDistance > _agent.stoppingDistance + arrivalTolerance)
        {
            return false;
        }

        return !_agent.hasPath || _agent.velocity.sqrMagnitude < 0.05f;
    }

    private void FaceTargetHorizontally(Vector3 targetPosition)
    {
        Vector3 lookDir = targetPosition - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
        }
    }

    private static SkillType GetGatherSkillForResource(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.Wood: return SkillType.Woodcutting;
            case ResourceType.Food: return SkillType.Farming;
            default: return SkillType.Mining;
        }
    }

    private SkillType GetPrimaryCombatSkill()
    {
        if (combatStats != null)
        {
            switch (combatStats.PreferredRole)
            {
                case CombatRole.Archer:
                case CombatRole.Crossbowman:
                    return SkillType.Archery;
                case CombatRole.Spearman:
                case CombatRole.Cavalry:
                    return isMounted ? SkillType.Riding : SkillType.Combat;
                default:
                    return SkillType.Combat;
            }
        }

        return SkillType.Combat;
    }

    private void ApplyMusterGear(bool mustered)
    {
        if (mustered)
        {
            EquipTool(GetBestWeapon(), false);
            if (_appearance == null) _appearance = GetComponent<VillagerAppearance>();
            if (_appearance != null)
            {
                CombatRole role = combatStats != null ? combatStats.PreferredRole : CombatRole.Recruit;
                _appearance.ApplyAppearance(_appearance.outfitPresetIndex, _appearance.dyeColorIndex, role);
            }
        }
        else
        {
            if (_appearance == null) _appearance = GetComponent<VillagerAppearance>();
            if (_appearance != null)
            {
                _appearance.ApplyAppearance(_appearance.outfitPresetIndex, _appearance.dyeColorIndex, null);
            }
        }
    }

    private void HandleCombatStatsChanged()
    {
        if (_agent != null && combatStats != null)
        {
            _agent.speed = _baseAgentSpeed * Mathf.Max(0.5f, combatStats.SpeedMultiplier);
        }
    }

    private void HandleDied(GameObject killer)
    {
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();
        SetSelected(false);

        if (_agent != null && _agent.isOnNavMesh)
        {
            _agent.ResetPath();
        }

        InventoryHUD.ShowStatusMessage($"{name} has fallen!", 3f);
        gameObject.SetActive(false);
        ImmigrationManager.NotifyStateChanged();
    }

    private void RestoreChopVisuals()
    {
        if (!_isChopVisualActive)
        {
            return;
        }

        transform.position = _chopBasePosition;
        transform.rotation = _chopBaseRotation;
        if (_agent != null)
        {
            _agent.updateRotation = true;
        }

        if (toolController != null)
        {
            toolController.SetSwinging(false);
        }

        _isChopVisualActive = false;
    }
}
