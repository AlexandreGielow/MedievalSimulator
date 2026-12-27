using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Selectable RTS villager unit supporting Move, Gather (Wood, Stone, Iron via HarvestableNode),
/// Haul (ProducerBuffer -> Deposit logistics), and Deposit commands.
/// Uses Inventory for carried items and VillagerSkills for per-skill specialization.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(VillagerSkills))]
[RequireComponent(typeof(VillagerToolController))]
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
        Training
    }

    [Header("References")]
    public Transform woodpile;
    public Inventory stockpileInventory;
    public Inventory villagerInventory;
    public VillagerSkills villagerSkills;
    public VillagerToolController toolController;
    public GameObject selectionRing;
    public GameObject carriedLog;
    public GameObject carriedOre;

    [Header("Carried Ore Visual Materials")]
    public Material stoneCarriedMaterial;
    public Material ironCarriedMaterial;
    public Material foodCarriedMaterial;

    [Header("State (Read Only)")]
    [SerializeField] private VillagerState currentState = VillagerState.Idle;

    [Header("Housing & Save Identity")]
    public bool isDynamicallySpawned;
    public string assignedHouseId;
    public int tunicMaterialIndex = -1;

    [Header("Work & Progression Settings")]
    public float baseChopDuration = 2.5f;
    public float pickupDuration = 0.35f;
    public float depositDuration = 0.35f;
    public int xpPerUnitDeposited = 10;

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

    private float _stateTimer;
    private float _chopAnimTime;
    private bool _isChopVisualActive;
    private Quaternion _chopBaseRotation;
    private Vector3 _chopBasePosition;
    private SkillType? _activeSkill;
    private Renderer _carriedOreRenderer;

    public VillagerState CurrentState => currentState;
    public bool IsSelected { get; private set; }
    public SkillType? ActiveSkill => _activeSkill;
    public MilitaryTrainingBuilding CurrentTrainingBuilding => _trainingBuilding;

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
        switch (currentState)
        {
            case VillagerState.Training:
                return _trainingBuilding != null ? $"Training at {_trainingBuilding.name}" : "Training";
            case VillagerState.WalkingToTraining:
                return _trainingBuilding != null ? $"Heading to {_trainingBuilding.name}" : "Heading to Training";
            case VillagerState.Chopping:
                return _gatheredSkill == SkillType.Mining ? "Mining" : "Chopping";
            case VillagerState.WalkingToTree:
                return _gatheredSkill == SkillType.Mining ? "Going to Mine" : "Going to Chop";
            case VillagerState.HaulingToWoodpile:
            case VillagerState.HaulingToDeposit:
                return "Hauling";
            case VillagerState.WalkingToPickup:
            case VillagerState.PickingUp:
                return "Picking Up";
            case VillagerState.Depositing:
                return "Depositing";
            case VillagerState.Moving:
                return "Moving";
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
        return baseChopDuration / mult;
    }

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();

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

        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();
    }

    private void Start()
    {
        ResolveStockpile();
        ApplyCarryCapacityForSkill(_gatheredSkill);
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

        // Cancel active work, keeping any carried items safely in villagerInventory.
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();

        Vector3 destination = SampleNavMeshPoint(point);
        _agent.SetDestination(destination);
        SetState(VillagerState.Moving, null);
    }

    public void CommandGather(HarvestableNode node)
    {
        if (node == null || node.IsDepleted || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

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
                _gatheredSkill = carriedType == ResourceType.Wood ? SkillType.Woodcutting : SkillType.Mining;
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

        RestoreChopVisuals();
        if (_trainingBuilding != null && _trainingBuilding != building)
        {
            LeaveTrainingBuilding();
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
        EquipTool(building.trainingTool, false);
        SetState(VillagerState.WalkingToTraining, building.trainedSkill);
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

        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();

        if (villagerInventory != null && TryGetPrimaryCarriedResource(out ResourceType carriedType))
        {
            _gatheredResourceType = carriedType;
            _gatheredSkill = carriedType == ResourceType.Wood ? SkillType.Woodcutting : SkillType.Mining;
            StartHaulingGatheredResource();
        }
        else if (woodpile != null)
        {
            CommandMoveTo(GetApproachPoint(woodpile.position, woodpileStopOffset));
        }
    }

    public void ResetToIdleAfterLoad(Vector3 position, Quaternion rotation)
    {
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        UnequipTool();
        ClearTaskTargets();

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
        SyncCarriedVisual();
        SetState(VillagerState.Idle, null);
    }

    private void Update()
    {
        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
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
        float swing = Mathf.Sin(_chopAnimTime * chopRockSpeed);
        transform.rotation = _chopBaseRotation * Quaternion.Euler(swing * chopRockAngle, 0f, 0f);

        Vector3 bobPos = _chopBasePosition;
        bobPos.y += Mathf.Abs(swing) * chopBobHeight;
        transform.position = bobPos;

        _stateTimer -= Time.deltaTime;
        if (_stateTimer > 0f)
        {
            return;
        }

        RestoreChopVisuals();

        bool harvested = _targetNode.HarvestOne();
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

        if (!HasArrived())
        {
            return;
        }

        _agent.ResetPath();
        Transform faceTarget = _targetDeposit != null ? _targetDeposit.transform : woodpile;
        if (faceTarget != null)
        {
            FaceTargetHorizontally(faceTarget.position);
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

        if (!HasArrived())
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

        if (!HasArrived())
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

        EquipTool(_trainingBuilding.trainingTool, _trainingBuilding.trainingTool != ToolType.None);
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

        if (targetInv == null && TryFindDepositFor(_gatheredResourceType, transform.position, out StorageNode bestDeposit))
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

        if (TryFindDepositFor(_gatheredResourceType, transform.position, out StorageNode bestDeposit))
        {
            _targetDeposit = bestDeposit;
            Vector3 dropPoint = GetBuildingApproachPoint(bestDeposit.transform, buildingStopOffset);
            _agent.SetDestination(dropPoint);
            SetState(VillagerState.HaulingToWoodpile, _gatheredSkill);
            return;
        }

        if (woodpile != null && stockpileInventory != null && !stockpileInventory.IsFull)
        {
            _targetDeposit = woodpile.GetComponent<StorageNode>();
            Vector3 dropPoint = GetApproachPoint(woodpile.position, woodpileStopOffset);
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
            : FindFirstObjectByType<LogisticsManager>();

        if (manager != null)
        {
            return manager.TryFindBestDeposit(type, fromPos, out deposit);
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
        _targetNode = null;
        _haulSource = null;
        _targetDeposit = null;
        _isHaulJob = false;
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
        if (skillLevel >= 4)
        {
            villagerInventory.maxCapacity = 3;
        }
        else if (skillLevel >= 2)
        {
            villagerInventory.maxCapacity = 2;
        }
        else
        {
            villagerInventory.maxCapacity = 1;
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
        if (villagerInventory == null)
        {
            if (carriedLog != null) carriedLog.SetActive(false);
            if (carriedOre != null) carriedOre.SetActive(false);
            return;
        }

        bool hasWood = villagerInventory.HasAmount(ResourceType.Wood, 1);
        bool hasStone = villagerInventory.HasAmount(ResourceType.Stone, 1);
        bool hasIron = villagerInventory.HasAmount(ResourceType.Iron, 1);
        bool hasFood = villagerInventory.HasAmount(ResourceType.Food, 1);

        if (hasWood)
        {
            if (carriedLog != null) carriedLog.SetActive(true);
            if (carriedOre != null) carriedOre.SetActive(false);
            return;
        }

        if (hasStone || hasIron || hasFood)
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
                    if (hasIron && ironCarriedMaterial != null)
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
        float offset = fallbackOffset;
        BoxCollider box = building.GetComponent<BoxCollider>();
        if (box != null)
        {
            float halfExtent = Mathf.Max(box.size.x * building.lossyScale.x, box.size.z * building.lossyScale.z) * 0.5f;
            offset = Mathf.Max(fallbackOffset, halfExtent + 0.85f);
        }

        return GetApproachPoint(building.position, offset);
    }

    private Vector3 GetApproachPoint(Vector3 targetCenter, float offsetDistance)
    {
        Vector3 toVillager = transform.position - targetCenter;
        toVillager.y = 0f;

        Vector3 dir = toVillager.sqrMagnitude > 0.01f ? toVillager.normalized : Vector3.back;
        Vector3 desired = targetCenter + dir * offsetDistance;

        return SampleNavMeshPoint(desired, targetCenter);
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
