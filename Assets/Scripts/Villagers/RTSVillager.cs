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
        WalkingToFetchWeapon,
        Training,
        WalkingToResearch,
        Researching,
        WalkingToSmith,
        Smithing,
        WalkingToFetchInput,
        ReturningWithInput,
        AssignedHaulerIdle,
        HaulingSupplyToWorkshop,
        WalkingToFish,
        Fishing,
        ForesterSeekingSpot,
        WalkingToPlantTree,
        PlantingTree,
        WalkingToGarrison,
        Garrisoned,
        WalkingToRepair,
        RepairingDefense,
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
    [SerializeField] private bool hasShield = false;
    [SerializeField] private bool hasCartUpgrade = false;
    [SerializeField] private MilitaryBranch pendingMilitaryBranch = MilitaryBranch.None;
    [SerializeField] private bool pendingShield = false;
    [SerializeField] private int armorTier = 0;

    private MilitaryTrainingBuilding _pendingTrainingBuilding;
    private StorageNode _reservedWeaponNode;
    private ResourceType _reservedWeaponType;

    [Header("Hybrid Cavalry Mount")]
    public Transform horseMountAnchor;

    [Header("Shield Equipment")]
    public Transform shieldAnchor;
    public GameObject shieldVisualPrefab;

    [Header("Housing & Save Identity")]
    public int factionId = FactionUtility.Player1FactionId;
    public bool isDynamicallySpawned;
    public string assignedHouseId;
    public string assignedExtensionId;
    public string assignedWorkplaceId;
    public CitizenEquipment equipment = new CitizenEquipment();
    public int tunicMaterialIndex = -1;

    private float _nextBackyardTendTime;

    public string AssignedBuildingId => assignedWorkplaceId;
    public ResourceType FetchResourceType => _fetchResourceType;
    public StorageNode AssignedStorage => _assignedStorage;

    [Header("Work & Progression Settings")]
    public float baseChopDuration = 5.0f;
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
    private StorageNode _lastWoodDeliveryNode;
    private ResourceType _haulResourceType = ResourceType.Wood;
    private bool _isHaulJob;

    private MilitaryTrainingBuilding _trainingBuilding;
    private Vector3 _trainingLookTarget;
    private float _trainingCycleTimer;
    private ResearchHallBuilding _researchHall;
    private Vector3 _researchLookTarget;
    private IProductionWorkshop _blacksmith;
    private Vector3 _blacksmithLookTarget;
    private FishermanHutBuilding _fishermanHut;
    private Vector3 _fishermanLookTarget;
    private ForesterLodgeBuilding _foresterLodge;
    private Vector3 _foresterPlantSpot;
    private float _foresterScanTimer;
    private DefensiveStructure _garrisonedTower;
    private Vector3 _garrisonSlotPos;
    private DefensiveStructure _repairTarget;
    private StorageNode _assignedStorage;
    private IProductionWorkshop _supplyTargetWorkshop;
    private ResourceType _fetchResourceType;
    private int _fetchTargetAmount;
    private float _haulerScanTimer;
    private float _smithFetchScanTimer;
    private ConstructionSite _constructionSite;
    private Quaternion _musterTargetFacing = Quaternion.identity;
    private bool _hasMusterFacing;
    private bool _isMustered;
    private VillagerAppearance _appearance;
    private EnemyUnit _targetEnemy;
    private EnemyUnit _attackOffsetEnemy;
    private Vector3 _attackApproachOffset;
    private float _combatAttackTimer;
    private float _navStuckTimer;
    private int _navStuckRetries;
    private Vector3 _navLastPos;
    private float _nextRoutineCheckTime;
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
    public bool IsGarrisoned => currentState == VillagerState.Garrisoned && _garrisonedTower != null;
    public DefensiveStructure GarrisonedTower => _garrisonedTower;

    [Header("Stamina")]
    public float maxStamina = 100f;
    public float currentStamina = 100f;
    private bool _wasFatigued;
    private bool _isWorkingIndoors;
    private GameObject _outdoorToolProp;

    public float StaminaNormalized => maxStamina > 0.01f ? Mathf.Clamp01(currentStamina / maxStamina) : 1f;
    public bool IsFatigued => StaminaNormalized < 0.30f;
    public float StaminaAttackMultiplier => IsFatigued ? 0.70f : 1f;
    public float StaminaSpeedMultiplier => IsFatigued ? 0.85f : 1f;
    public bool IsWorkingIndoors => _isWorkingIndoors;

    public void RestoreStamina(float saved)
    {
        currentStamina = Mathf.Clamp(saved, 0f, maxStamina);
        _wasFatigued = IsFatigued;
        SyncAgentMoveSpeed();
    }

    public void SetWorkingIndoors(bool indoors)
    {
        if (_isWorkingIndoors == indoors) return;
        _isWorkingIndoors = indoors;

        Transform charVis = transform.Find("CharacterVisual");
        if (charVis != null)
        {
            charVis.gameObject.SetActive(!indoors);
        }
        else
        {
            Renderer[] rends = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] != null) rends[i].enabled = !indoors;
            }
        }

        if (selectionRing != null)
        {
            selectionRing.SetActive(false);
        }

        UpdateOutdoorToolProp(indoors);
    }

    /// <summary>
    /// Leaves a lightweight static tool prop resting outside the workplace door while the worker
    /// is actively producing indoors, and hides it when they step back out.
    /// </summary>
    private void UpdateOutdoorToolProp(bool show)
    {
        if (!show)
        {
            if (_outdoorToolProp != null) _outdoorToolProp.SetActive(false);
            return;
        }

        if (_outdoorToolProp == null)
        {
            _outdoorToolProp = new GameObject("OutdoorToolProp");
            _outdoorToolProp.transform.SetParent(transform, false);
            _outdoorToolProp.transform.localPosition = new Vector3(0.32f, -0.55f, 0.25f);
            _outdoorToolProp.transform.localRotation = Quaternion.Euler(14f, 25f, -18f);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material woodMat = new Material(lit);
            woodMat.SetColor("_BaseColor", new Color(0.46f, 0.30f, 0.16f, 1f));
            woodMat.SetFloat("_Smoothness", 0.14f);
            woodMat.enableInstancing = true;

            Material ironMat = new Material(lit);
            ironMat.SetColor("_BaseColor", new Color(0.44f, 0.47f, 0.52f, 1f));
            ironMat.SetFloat("_Metallic", 0.55f);
            ironMat.SetFloat("_Smoothness", 0.22f);
            ironMat.enableInstancing = true;

            // Wooden handle leaning outside the door
            GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            handle.name = "ToolHandle";
            handle.transform.SetParent(_outdoorToolProp.transform, false);
            handle.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            handle.transform.localScale = new Vector3(0.055f, 0.44f, 0.055f);
            Destroy(handle.GetComponent<Collider>());
            handle.GetComponent<Renderer>().sharedMaterial = woodMat;

            // Iron hammer / axe head
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = "ToolHead";
            head.transform.SetParent(_outdoorToolProp.transform, false);
            head.transform.localPosition = new Vector3(0.06f, 0.80f, 0f);
            head.transform.localScale = new Vector3(0.24f, 0.14f, 0.09f);
            Destroy(head.GetComponent<Collider>());
            head.GetComponent<Renderer>().sharedMaterial = ironMat;
        }

        _outdoorToolProp.SetActive(true);
    }

    public void ReleaseFromWorkplaceToIdle()
    {
        LeaveBlacksmith();
        LeaveAssignedStorage();
        LeaveFishermanHut();
        LeaveForesterLodge();
        LeaveResearchHall();
        assignedWorkplaceId = string.Empty;
        SetWorkingIndoors(false);
        UnequipTool();
        SetState(VillagerState.Idle, null);
    }

    /// <summary>
    /// Finds the nearest available (unassigned, non-mustered, alive) friendly villager for Manor Lords-style '+' worker allocation.
    /// </summary>
    public static RTSVillager FindNearestAvailableWorker(Vector3 nearPos, int requiredFactionId)
    {
        RTSVillager[] all = FindObjectsByType<RTSVillager>();
        RTSVillager best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < all.Length; i++)
        {
            RTSVillager v = all[i];
            if (v == null || !v.IsAlive || !v.gameObject.activeInHierarchy) continue;
            if (v.factionId != requiredFactionId) continue;
            if (v.IsMustered || v.IsGarrisoned) continue;
            if (!string.IsNullOrEmpty(v.assignedWorkplaceId)) continue;
            if (v.CurrentState != VillagerState.Idle && v.CurrentState != VillagerState.Moving) continue;

            float dSq = (v.transform.position - nearPos).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = v;
            }
        }

        return best;
    }

    private void TickStamina(float dt)
    {
        if (dt <= 0f) return;

        bool draining = false;
        float delta = 0f;

        if (currentState == VillagerState.AttackingEnemy || currentState == VillagerState.ChasingEnemy)
        {
            draining = true;
            delta = -4.2f * dt;
        }
        else if (_isMustered && _agent != null && _agent.velocity.sqrMagnitude > 0.35f)
        {
            draining = true;
            delta = -2.2f * dt;
        }
        else if ((currentState == VillagerState.HaulingToDeposit || currentState == VillagerState.HaulingSupplyToWorkshop) && hasCartUpgrade)
        {
            draining = true;
            delta = -1.4f * dt;
        }

        if (!draining)
        {
            float regenRate = (currentState == VillagerState.Garrisoned || _isWorkingIndoors || currentState == VillagerState.Idle) ? 7.5f : 4.0f;
            delta = regenRate * dt;
        }

        currentStamina = Mathf.Clamp(currentStamina + delta, 0f, maxStamina);
        bool nowFatigued = IsFatigued;
        if (nowFatigued != _wasFatigued)
        {
            _wasFatigued = nowFatigued;
            SyncAgentMoveSpeed();
            OnStatusChanged?.Invoke();
        }
    }
    public MilitaryBranch CommittedBranch => committedBranch;
    public bool IsMounted => isMounted;
    public bool HasShield => hasShield;
    public bool HasCartUpgrade => hasCartUpgrade;
    public MilitaryBranch PendingMilitaryBranch => pendingMilitaryBranch;
    public bool PendingShield => pendingShield;
    public int ArmorTier => armorTier;
    public bool CanUseShield => committedBranch == MilitaryBranch.Swordsman || committedBranch == MilitaryBranch.Spearman;

    public bool TryEquipArmorFromTownStorage()
    {
        if (armorTier < 2 && VillageStockpile.Has(ResourceType.MailArmor, 1, stockpileInventory))
        {
            VillageStockpile.Remove(ResourceType.MailArmor, 1, stockpileInventory);
            armorTier = 2;
            combatStats?.RecalculateStats(healHealthDelta: false);
            OnStatusChanged?.Invoke();
            return true;
        }
        if (armorTier < 1 && VillageStockpile.Has(ResourceType.LeatherArmor, 1, stockpileInventory))
        {
            VillageStockpile.Remove(ResourceType.LeatherArmor, 1, stockpileInventory);
            armorTier = 1;
            combatStats?.RecalculateStats(healHealthDelta: false);
            OnStatusChanged?.Invoke();
            return true;
        }
        return false;
    }

    public void RestorePendingGearAndArmor(int savedPendingBranch, bool savedPendingShield, int savedArmorTier)
    {
        pendingMilitaryBranch = (MilitaryBranch)Mathf.Clamp(savedPendingBranch, 0, 4);
        pendingShield = savedPendingShield;
        armorTier = Mathf.Clamp(savedArmorTier, 0, 2);
        combatStats?.RecalculateStats(healHealthDelta: false);
        OnStatusChanged?.Invoke();
    }

    public const int CartUpgradePlanksCost = 2;
    public const int CartUpgradeWoodFallbackCost = 4;

    public bool CanAffordCartUpgrade()
    {
        if (hasCartUpgrade) return false;
        return VillageStockpile.Has(ResourceType.Planks, CartUpgradePlanksCost, stockpileInventory) ||
               VillageStockpile.Has(ResourceType.Wood, CartUpgradeWoodFallbackCost, stockpileInventory);
    }

    public bool TryPurchaseCartUpgrade()
    {
        if (hasCartUpgrade) return false;

        if (VillageStockpile.Has(ResourceType.Planks, CartUpgradePlanksCost, stockpileInventory))
        {
            VillageStockpile.Remove(ResourceType.Planks, CartUpgradePlanksCost, stockpileInventory);
        }
        else if (VillageStockpile.Has(ResourceType.Wood, CartUpgradeWoodFallbackCost, stockpileInventory))
        {
            VillageStockpile.Remove(ResourceType.Wood, CartUpgradeWoodFallbackCost, stockpileInventory);
        }
        else
        {
            InventoryHUD.ShowStatusMessage($"Need {CartUpgradePlanksCost} Planks (or {CartUpgradeWoodFallbackCost} Wood) for Handcart!", 2.5f);
            return false;
        }

        hasCartUpgrade = true;
        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();
        VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.75f);
        InventoryHUD.ShowStatusMessage($"{name} equipped a Handcart (3x carrying capacity)!", 2.6f);
        OnStatusChanged?.Invoke();
        return true;
    }

    public void RestoreCartUpgrade(bool upgraded)
    {
        hasCartUpgrade = upgraded;
        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();
        OnStatusChanged?.Invoke();
    }

    private GameObject _horseVisual;
    private GameObject _shieldVisual;
    private static Material _sharedHorseCoatMat;
    private static Material _sharedHorseManeMat;
    private static Material _sharedHorseSaddleMat;
    private static Material _sharedShieldWoodMat;
    private static Material _sharedShieldIronMat;

    public bool TryEquipShieldFromTownStorage(bool showStatusMessage = false)
    {
        if (hasShield || !CanUseShield)
        {
            return false;
        }

        if (!BlacksmithProduction.TryConsumeVillageWeapon(ResourceType.Shield))
        {
            return false;
        }

        hasShield = true;
        SyncShieldVisual();
        if (combatStats != null)
        {
            combatStats.RecalculateStats(healHealthDelta: false);
        }
        HandleCombatStatsChanged();
        OnStatusChanged?.Invoke();

        if (showStatusMessage)
        {
            InventoryHUD.ShowStatusMessage($"{name} equipped a Shield (+6 Pierce DEF, +2 Melee DEF)!", 2.4f);
        }

        return true;
    }

    public void RestoreShieldState(bool equipped)
    {
        hasShield = equipped;
        SyncShieldVisual();
        if (combatStats != null)
        {
            combatStats.RecalculateStats(healHealthDelta: false);
        }
        HandleCombatStatsChanged();
        OnStatusChanged?.Invoke();
    }

    public void SyncShieldVisual()
    {
        if (shieldAnchor == null)
        {
            Transform existing = transform.Find("ShieldAnchor");
            if (existing != null)
            {
                shieldAnchor = existing;
            }
            else
            {
                GameObject anchorGo = new GameObject("ShieldAnchor");
                anchorGo.transform.SetParent(transform, false);
                anchorGo.transform.localPosition = new Vector3(-0.34f, 0.05f, 0.16f);
                anchorGo.transform.localRotation = Quaternion.Euler(0f, -72f, 0f);
                shieldAnchor = anchorGo.transform;
            }
        }

        if (hasShield && _shieldVisual == null)
        {
            Transform existingVis = shieldAnchor.Find("ShieldVisual");
            if (existingVis != null)
            {
                _shieldVisual = existingVis.gameObject;
            }
            else if (shieldVisualPrefab != null)
            {
                _shieldVisual = Instantiate(shieldVisualPrefab, shieldAnchor);
                _shieldVisual.name = "ShieldVisual";
                _shieldVisual.transform.localPosition = Vector3.zero;
                _shieldVisual.transform.localRotation = Quaternion.identity;
                _shieldVisual.transform.localScale = Vector3.one * 0.72f;
                Collider[] cols = _shieldVisual.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
            }
            else
            {
                _shieldVisual = BuildFallbackShieldVisual(shieldAnchor, factionId);
            }
        }

        bool showShield = hasShield && (_isMustered || _targetEnemy != null || currentState == VillagerState.ChasingEnemy || currentState == VillagerState.MusteredMoving || currentState == VillagerState.MusteredStandby);
        shieldAnchor.gameObject.SetActive(showShield);
        SyncCitizenEquipment();
    }

    public void SyncCitizenEquipment()
    {
        if (equipment == null) equipment = new CitizenEquipment();
        equipment.weaponType = CitizenEquipment.FromMilitaryBranch(committedBranch);
        equipment.shieldType = hasShield ? CitizenShieldType.WoodenShield : CitizenShieldType.None;
        equipment.armorType = (CitizenArmorType)Mathf.Clamp(armorTier, 0, 3);
        equipment.isDrafted = _isMustered;
    }

    public void RestoreCitizenEquipment(int weapon, int shield, int armor, bool drafted)
    {
        if (equipment == null) equipment = new CitizenEquipment();
        equipment.weaponType = (CitizenWeaponType)Mathf.Clamp(weapon, 0, 4);
        equipment.shieldType = (CitizenShieldType)Mathf.Clamp(shield, 0, 1);
        equipment.armorType = (CitizenArmorType)Mathf.Clamp(armor, 0, 3);
        equipment.isDrafted = drafted;

        if (equipment.shieldType != CitizenShieldType.None && !hasShield)
        {
            hasShield = true;
        }
        if ((int)equipment.armorType > armorTier)
        {
            armorTier = (int)equipment.armorType;
        }
        SyncShieldVisual();

        int tierNum = combatStats != null ? (int)combatStats.CurrentMilitiaTier : 1;
        bool showTrim = _isMustered || committedBranch != MilitaryBranch.None;
        UnitTierVisualHook.Ensure(gameObject)?.ApplyTierVisual(tierNum, factionId, showTrim);
    }

    public void ApplyCitizenLoadout(CitizenWeaponType weapon, CitizenShieldType shield, CitizenArmorType armor, bool drafted)
    {
        if (!IsAlive) return;
        if (equipment == null) equipment = new CitizenEquipment();

        // 1. Weapon selection (pull from town storage when switching to a new weapon type).
        MilitaryBranch targetBranch = MilitaryBranch.None;
        ResourceType requiredWeaponRes = ResourceType.Sword;
        bool needsWeaponItem = false;
        switch (weapon)
        {
            case CitizenWeaponType.Sword:    targetBranch = MilitaryBranch.Swordsman;   requiredWeaponRes = ResourceType.Sword;    needsWeaponItem = true; break;
            case CitizenWeaponType.Spear:    targetBranch = MilitaryBranch.Spearman;    requiredWeaponRes = ResourceType.Spear;    needsWeaponItem = true; break;
            case CitizenWeaponType.Bow:      targetBranch = MilitaryBranch.Archer;      requiredWeaponRes = ResourceType.Bow;      needsWeaponItem = true; break;
            case CitizenWeaponType.Crossbow: targetBranch = MilitaryBranch.Crossbowman; requiredWeaponRes = ResourceType.Crossbow; needsWeaponItem = true; break;
        }

        if (targetBranch != committedBranch)
        {
            if (needsWeaponItem)
            {
                if (VillageStockpile.GetTotal(requiredWeaponRes) > 0 && VillageStockpile.Remove(requiredWeaponRes, 1) > 0)
                {
                    committedBranch = targetBranch;
                }
                else
                {
                    InventoryHUD.ShowStatusMessage($"No {requiredWeaponRes} in town storage for {name}!", 2.2f);
                    weapon = CitizenEquipment.FromMilitaryBranch(committedBranch);
                }
            }
            else
            {
                committedBranch = MilitaryBranch.None;
            }
        }

        // 2. Shield selection (pull from town storage if equipping a new shield).
        if (shield == CitizenShieldType.WoodenShield)
        {
            if (!hasShield)
            {
                if (!CanUseShield)
                {
                    InventoryHUD.ShowStatusMessage("Only Swordsmen & Spearmen can equip Shields!", 2.0f);
                    shield = CitizenShieldType.None;
                }
                else if (!TryEquipShieldFromTownStorage(showStatusMessage: false))
                {
                    InventoryHUD.ShowStatusMessage($"No Shield in town storage for {name}!", 2.2f);
                    shield = CitizenShieldType.None;
                }
            }
        }
        else if (hasShield)
        {
            hasShield = false;
        }

        // 3. Armor tier selection (must exist in town storage unless unequipping or already worn).
        int desiredArmor = Mathf.Clamp((int)armor, 0, 3);
        if (desiredArmor != armorTier)
        {
            if (desiredArmor == 0)
            {
                armorTier = 0;
            }
            else
            {
                ResourceType armorRes = desiredArmor == 1 ? ResourceType.LeatherArmor : ResourceType.MailArmor;
                if (VillageStockpile.GetTotal(armorRes) > 0 && VillageStockpile.Remove(armorRes, 1) > 0)
                {
                    armorTier = desiredArmor;
                }
                else
                {
                    InventoryHUD.ShowStatusMessage($"No {armorRes} in town storage for {name}!", 2.2f);
                    desiredArmor = armorTier;
                }
            }
        }
        equipment.weaponType = weapon;
        equipment.shieldType = hasShield ? CitizenShieldType.WoodenShield : CitizenShieldType.None;
        equipment.armorType = (CitizenArmorType)armorTier;
        equipment.isDrafted = drafted;

        if (combatStats != null)
        {
            combatStats.RecalculateStats(healHealthDelta: false);
        }
        HandleCombatStatsChanged();

        // 4. Draft / Stand Down toggle without losing household or workplace assignments.
        if (drafted && !_isMustered)
        {
            CommandMusterInPlace();
        }
        else if (!drafted && _isMustered)
        {
            StandDown(setIdle: true);
        }
        else
        {
            ApplyMusterGear(_isMustered);
        }

        SyncCitizenEquipment();
        OnStatusChanged?.Invoke();
    }

    private static GameObject BuildFallbackShieldVisual(Transform parent, int factionId)
    {
        if (_sharedShieldWoodMat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _sharedShieldWoodMat = new Material(lit);
            _sharedShieldWoodMat.SetColor("_BaseColor", new Color(0.46f, 0.27f, 0.14f, 1f));
            _sharedShieldWoodMat.SetFloat("_Smoothness", 0.25f);
            _sharedShieldWoodMat.enableInstancing = true;
        }
        if (_sharedShieldIronMat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _sharedShieldIronMat = new Material(lit);
            _sharedShieldIronMat.SetColor("_BaseColor", new Color(0.48f, 0.50f, 0.54f, 1f));
            _sharedShieldIronMat.SetFloat("_Metallic", 0.65f);
            _sharedShieldIronMat.SetFloat("_Smoothness", 0.45f);
            _sharedShieldIronMat.enableInstancing = true;
        }

        GameObject root = new GameObject("ShieldVisual");
        root.transform.SetParent(parent, false);

        // Faction heraldry crest painted onto the shield face (P1 Royal Blue, P2/Enemy Crimson).
        GameObject crest = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        crest.name = "FactionCrest";
        crest.transform.SetParent(root.transform, false);
        crest.transform.localPosition = new Vector3(0f, 0f, 0.045f);
        crest.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        crest.transform.localScale = new Vector3(0.36f, 0.02f, 0.36f);
        Destroy(crest.GetComponent<Collider>());
        crest.GetComponent<Renderer>().sharedMaterial = FactionUtility.GetFactionBannerMaterial(factionId);

        GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = "ShieldBoard";
        board.transform.SetParent(root.transform, false);
        board.transform.localScale = new Vector3(0.42f, 0.62f, 0.06f);
        Destroy(board.GetComponent<Collider>());
        board.GetComponent<Renderer>().sharedMaterial = _sharedShieldWoodMat;

        GameObject boss = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        boss.name = "ShieldBoss";
        boss.transform.SetParent(root.transform, false);
        boss.transform.localPosition = new Vector3(0f, 0.04f, 0.035f);
        boss.transform.localScale = new Vector3(0.16f, 0.16f, 0.08f);
        Destroy(boss.GetComponent<Collider>());
        boss.GetComponent<Renderer>().sharedMaterial = _sharedShieldIronMat;

        return root;
    }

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

    private static GameObject _cachedWarHorsePrefab;
    private static bool _warHorsePrefabLoaded;
    public Animator HorseAnimator { get; private set; }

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
                anchorGo.transform.localPosition = new Vector3(0f, -0.96f, 0f);
                anchorGo.transform.localRotation = Quaternion.identity;
                horseMountAnchor = anchorGo.transform;
            }
        }
        else
        {
            horseMountAnchor.localPosition = new Vector3(0f, -0.96f, 0f);
        }

        if (isMounted && _horseVisual == null)
        {
            Transform existingHorse = horseMountAnchor.Find("HorseVisual");
            if (existingHorse != null && existingHorse.GetComponentInChildren<SkinnedMeshRenderer>(true) == null)
            {
                // Replace legacy procedural cube horse if the real 3D WarHorseMount prefab is available.
                if (TryGetWarHorsePrefab() != null)
                {
                    Destroy(existingHorse.gameObject);
                    existingHorse = null;
                }
            }

            if (existingHorse != null)
            {
                _horseVisual = existingHorse.gameObject;
            }
            else
            {
                GameObject horsePrefab = TryGetWarHorsePrefab();
                if (horsePrefab != null)
                {
                    _horseVisual = Instantiate(horsePrefab, horseMountAnchor);
                    _horseVisual.name = "HorseVisual";
                    _horseVisual.transform.localPosition = Vector3.zero;
                    _horseVisual.transform.localRotation = Quaternion.identity;
                }
                else
                {
                    _horseVisual = BuildLightweightHorseVisual(horseMountAnchor);
                }
            }

            HorseAnimator = _horseVisual != null ? _horseVisual.GetComponentInChildren<Animator>(true) : null;
        }

        horseMountAnchor.gameObject.SetActive(isMounted);
    }

    private static GameObject TryGetWarHorsePrefab()
    {
        if (!_warHorsePrefabLoaded)
        {
            _warHorsePrefabLoaded = true;
            _cachedWarHorsePrefab = Resources.Load<GameObject>("WarHorseMount");
        }
        return _cachedWarHorsePrefab;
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
        if (!IsAlive)
        {
            return "Fallen";
        }

        switch (currentState)
        {
            case VillagerState.Training:
                return _trainingBuilding != null ? $"Training at {_trainingBuilding.name}" : "Training";
            case VillagerState.WalkingToTraining:
                return _trainingBuilding != null ? $"Heading to {_trainingBuilding.name}" : "Heading to Training";
            case VillagerState.WalkingToFetchWeapon:
                return $"Fetching {_reservedWeaponType} for {pendingMilitaryBranch}";
            case VillagerState.Researching:
                return _researchHall != null ? $"Researching at {_researchHall.name}" : "Researching";
            case VillagerState.WalkingToResearch:
                return _researchHall != null ? $"Heading to {_researchHall.name}" : "Heading to Research";
            case VillagerState.Smithing:
                return _blacksmith != null ? $"Working at {_blacksmith.WorkshopName}" : "Crafting";
            case VillagerState.WalkingToFetchInput:
                return $"Fetching {_fetchResourceType} (0/{Mathf.Max(1, _fetchTargetAmount)})";
            case VillagerState.ReturningWithInput:
                return $"Carrying {_fetchResourceType} to {(_blacksmith != null ? _blacksmith.WorkshopName : "Workshop")}";
            case VillagerState.AssignedHaulerIdle:
                return _assignedStorage != null ? $"Hauler at {_assignedStorage.name}" : "Hauler Standby";
            case VillagerState.HaulingSupplyToWorkshop:
                return $"Delivering {_fetchResourceType} to {(_supplyTargetWorkshop != null ? _supplyTargetWorkshop.WorkshopName : "Workshop")}";
            case VillagerState.WalkingToSmith:
                return _blacksmith != null ? $"Heading to {_blacksmith.WorkshopName}" : "Heading to Workshop";
            case VillagerState.WalkingToFish:
                return _fishermanHut != null ? $"Heading to {_fishermanHut.name}" : "Heading to Dock";
            case VillagerState.Fishing:
                return _fishermanHut != null ? $"Fishing at {_fishermanHut.name}" : "Fishing";
            case VillagerState.ForesterSeekingSpot:
                return _foresterLodge != null ? $"Forester at {_foresterLodge.name}" : "Forester Standby";
            case VillagerState.WalkingToPlantTree:
                return "Heading to plant sapling";
            case VillagerState.PlantingTree:
                return "Planting sapling";
            case VillagerState.WalkingToGarrison:
                return _garrisonedTower != null ? $"Heading to {_garrisonedTower.name}" : "Heading to Watchtower";
            case VillagerState.Garrisoned:
                return _garrisonedTower != null ? $"Garrisoned in {_garrisonedTower.name}" : "Garrisoned";
            case VillagerState.WalkingToRepair:
                return _repairTarget != null ? $"Heading to repair {_repairTarget.name}" : "Heading to Repair";
            case VillagerState.RepairingDefense:
                return _repairTarget != null ? $"Repairing {_repairTarget.name}" : "Repairing";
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

        float pacingGather = Mathf.Max(0.1f, GamePacingProfile.Active.gatherSpeedMultiplier);
        return baseChopDuration / (mult * pacingGather);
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
        SyncShieldVisual();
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
            selectionRing.SetActive(false);
        }
    }

    private bool _isHoldingPosition;
    private bool _isAttackMoving;
    private Vector3 _attackMoveDest;
    private Health _targetHostileHealth;

    public bool IsHoldingPosition => _isHoldingPosition;
    public bool IsAttackMoving => _isAttackMoving;
    public Vector3 AttackMoveDestination => _attackMoveDest;

    public void CommandMoveTo(Vector3 point)
    {
        _isHoldingPosition = false;
        _isAttackMoving = false;
        _targetHostileHealth = null;
        if (_garrisonedTower != null) LeaveGarrison();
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
        _isHoldingPosition = false;
        _isAttackMoving = false;
        _targetHostileHealth = null;
        if (_garrisonedTower != null) LeaveGarrison();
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

        TryEquipShieldFromTownStorage(showStatusMessage: false);
        ApplyMusterGear(true);
        SyncCarriedVisual();

        Vector3 destination = SampleNavMeshPoint(formationPoint);
        _agent.SetDestination(destination);
        SetState(VillagerState.MusteredMoving, GetPrimaryCombatSkill());
    }

    /// <summary>
    /// Attack-Move ('A' + LMB): marches in formation toward destination, auto-engaging any
    /// hostile EnemyUnit, rival RTSVillager (1v1 LAN), or hostile PlayerSiegeUnit encountered
    /// along the way, and resumes marching once the threat is cleared.
    /// </summary>
    public void CommandAttackMove(Vector3 destination)
    {
        if (_garrisonedTower != null) LeaveGarrison();
        if (!IsAlive || _agent == null || !_agent.isOnNavMesh) return;

        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        _isHoldingPosition = false;
        _isAttackMoving = true;
        _attackMoveDest = SampleNavMeshPoint(destination);
        _targetEnemy = null;
        _targetHostileHealth = null;
        _isMustered = true;
        _hasMusterFacing = false;
        _combatScanTimer = 0f;

        TryEquipShieldFromTownStorage(showStatusMessage: false);
        ApplyMusterGear(true);
        SyncCarriedVisual();

        _agent.SetDestination(_attackMoveDest);
        SetState(VillagerState.MusteredMoving, GetPrimaryCombatSkill());
    }

    /// <summary>
    /// Hold Position ('H'): stands ground and refuses to chase enemies outside current attack range.
    /// Melee fights only adjacent threats; ranged units fire at anything in weapon range without stepping forward.
    /// </summary>
    public void CommandHoldPosition(bool hold)
    {
        if (!IsAlive) return;
        _isHoldingPosition = hold;
        if (hold)
        {
            _isAttackMoving = false;
            if (_garrisonedTower == null && _agent != null && _agent.isOnNavMesh)
            {
                _agent.ResetPath();
            }

            if (!_isMustered && _garrisonedTower == null)
            {
                RestoreChopVisuals();
                LeaveTrainingBuilding();
                ClearTaskTargets();
                _isMustered = true;
                TryEquipShieldFromTownStorage(showStatusMessage: false);
                ApplyMusterGear(true);
                SyncCarriedVisual();
                SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
            }
            else if (currentState == VillagerState.ChasingEnemy || currentState == VillagerState.MusteredMoving)
            {
                SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
            }
        }
        OnStatusChanged?.Invoke();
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

        _isHoldingPosition = false;
        _isAttackMoving = false;
        _targetHostileHealth = enemy.health;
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
        TryEquipShieldFromTownStorage(showStatusMessage: false);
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

    public bool IsTargetingNode(HarvestableNode node)
    {
        return node != null && _targetNode == node;
    }

    private void SetTargetNode(HarvestableNode nextNode)
    {
        if (_targetNode != null && _targetNode != nextNode)
        {
            _targetNode.ReleaseHarvester(this);
        }

        _targetNode = nextNode;
        if (_targetNode != null)
        {
            _targetNode.ReserveHarvester(this);
        }
    }

    public void CommandGather(HarvestableNode node)
    {
        if (_garrisonedTower != null) LeaveGarrison();
        if (node == null || !node.CanHarvest || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        SetTargetNode(node);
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
            InventoryHUD.ShowStatusMessage($"{name}: Already committed as {committedBranch} â€” cannot retrain!", 2.8f);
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
                bool gotShield = TryEquipShieldFromTownStorage(showStatusMessage: false);
                InventoryHUD.ShowStatusMessage(
                    gotShield
                        ? $"{name} armed with {usedWeapon} + Shield & mounted as Mounted {grantedBranch}!"
                        : $"{name} armed with {usedWeapon} & mounted as Mounted {grantedBranch}!",
                    2.8f);
            }
            else if (!isMounted)
            {
                if (mountGold > 0) MilitaryTrainingBuilding.TryConsumeTreasuryGold(mountGold);
                SetMounted(true);
                TryEquipShieldFromTownStorage(showStatusMessage: false);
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
                // Physical Weapon Pickup Pipeline: reserve the weapon in storage and walk to pick it up before training!
                if (LogisticsManager.Instance != null &&
                    LogisticsManager.Instance.TryFindSourceForResource(reqWeapon, 1, transform.position, this, out StorageNode weaponSource))
                {
                    if (goldReq > 0) MilitaryTrainingBuilding.TryConsumeTreasuryGold(goldReq);
                    StandDown(false);
                    RestoreChopVisuals();
                    LeaveResearchHall();
                    LeaveBlacksmith();
                    ClearTaskTargets();

                    weaponSource.ReserveOutgoing(this, reqWeapon, 1);
                    _reservedWeaponNode = weaponSource;
                    _reservedWeaponType = reqWeapon;
                    pendingMilitaryBranch = targetBranch;
                    pendingShield = (targetBranch == MilitaryBranch.Swordsman || targetBranch == MilitaryBranch.Spearman);
                    _pendingTrainingBuilding = building;

                    Vector3 pickupDest = GetBuildingApproachPoint(weaponSource.transform, buildingStopOffset);
                    _agent.SetDestination(pickupDest);
                    SetState(VillagerState.WalkingToFetchWeapon, null);
                    InventoryHUD.ShowStatusMessage($"{name} heading to pick up {reqWeapon} for {targetBranch} training!", 2.4f);
                    return;
                }

                if (!building.TryConsumeRequiredWeapon())
                {
                    InventoryHUD.ShowStatusMessage($"Need 1 {reqWeapon} (craft at Blacksmith) to train as {targetBranch}!", 3.0f);
                    return;
                }

                if (goldReq > 0) MilitaryTrainingBuilding.TryConsumeTreasuryGold(goldReq);
                CommitToMilitaryBranch(targetBranch);
                bool gotShield = TryEquipShieldFromTownStorage(showStatusMessage: false);
                TryEquipArmorFromTownStorage();
                InventoryHUD.ShowStatusMessage(
                    gotShield
                        ? $"{name} armed with {reqWeapon} + Shield â€” committed as {targetBranch}!"
                        : $"{name} armed with {reqWeapon} â€” committed as {targetBranch}!",
                    2.8f);
            }
        }
        else
        {
            TryEquipShieldFromTownStorage(showStatusMessage: true);
            TryEquipArmorFromTownStorage();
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
        CommandWorkAtWorkshop(smithy);
    }

    public void CommandWorkAtWorkshop(IProductionWorkshop workshop)
    {
        if (workshop == null || !workshop.IsWorkshopActive || _agent == null || !_agent.isOnNavMesh)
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
        LeaveAssignedStorage();
        LeaveFishermanHut();
        LeaveForesterLodge();
        if (_blacksmith != null && _blacksmith != workshop)
        {
            LeaveBlacksmith();
        }

        ClearTaskTargets();

        if (!workshop.TryRegisterWorker(this, out Vector3 standPos, out Vector3 lookTarget))
        {
            InventoryHUD.ShowStatusMessage($"{workshop.WorkshopName} worker slots full!");
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        _blacksmith = workshop;
        _blacksmithLookTarget = lookTarget;
        SaveableEntity wsSave = workshop.WorkshopTransform != null ? workshop.WorkshopTransform.GetComponent<SaveableEntity>() : null;
        assignedWorkplaceId = wsSave != null ? wsSave.Id : string.Empty;

        Vector3 destination = SampleNavMeshPoint(standPos, workshop.WorkshopTransform.position);
        _agent.SetDestination(destination);
        EquipTool(workshop.PreferredWorkTool, false);
        SetState(VillagerState.WalkingToSmith, SkillType.Crafting);
    }

    public void CommandWorkAtFishermanHut(FishermanHutBuilding hut)
    {
        if (hut == null || !hut.isActiveAndEnabled || _agent == null || !_agent.isOnNavMesh)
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
        LeaveAssignedStorage();
        if (_fishermanHut != null && _fishermanHut != hut)
        {
            LeaveFishermanHut();
        }

        ClearTaskTargets();

        if (!hut.TryRegisterFisherman(this, out Vector3 standPos, out Vector3 lookTarget))
        {
            InventoryHUD.ShowStatusMessage("Fisherman's Hut slots full!");
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        _fishermanHut = hut;
        _fishermanLookTarget = lookTarget;
        SaveableEntity hutSave = hut.GetComponent<SaveableEntity>();
        assignedWorkplaceId = hutSave != null ? hutSave.Id : string.Empty;

        Vector3 destination = SampleNavMeshPoint(standPos, hut.transform.position);
        _agent.SetDestination(destination);
        UnequipTool();
        SetState(VillagerState.WalkingToFish, SkillType.Farming);
    }

    public void CommandWorkAtForesterLodge(ForesterLodgeBuilding lodge)
    {
        if (lodge == null || !lodge.isActiveAndEnabled || _agent == null || !_agent.isOnNavMesh)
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
        LeaveAssignedStorage();
        LeaveFishermanHut();
        if (_foresterLodge != null && _foresterLodge != lodge)
        {
            LeaveForesterLodge();
        }

        ClearTaskTargets();

        if (!lodge.TryRegisterForester(this))
        {
            InventoryHUD.ShowStatusMessage("Forester's Lodge slots full!");
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        _foresterLodge = lodge;
        _foresterScanTimer = 0f;
        SaveableEntity lodgeSave = lodge.GetComponent<SaveableEntity>();
        assignedWorkplaceId = lodgeSave != null ? lodgeSave.Id : string.Empty;

        Vector3 standbyPos = GetBuildingApproachPoint(lodge.transform, buildingStopOffset);
        _agent.SetDestination(standbyPos);
        UnequipTool();
        SetState(VillagerState.ForesterSeekingSpot, SkillType.Woodcutting);
    }

    public void CommandGarrisonTower(DefensiveStructure tower)
    {
        if (tower == null || !tower.isActiveAndEnabled || !tower.SupportsGarrison)
        {
            return;
        }

        if (_garrisonedTower != null && _garrisonedTower != tower)
        {
            LeaveGarrison();
        }

        if (_agent == null || !_agent.isOnNavMesh)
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
        LeaveAssignedStorage();
        LeaveFishermanHut();
        LeaveForesterLodge();
        ClearTaskTargets();

        if (!tower.TryGarrisonUnit(this, out Vector3 slotWorldPos))
        {
            InventoryHUD.ShowStatusMessage("Watchtower garrison full!");
            SetState(VillagerState.Idle, null);
            return;
        }

        _garrisonedTower = tower;
        _garrisonSlotPos = slotWorldPos;
        SaveableEntity towerSave = tower.GetComponent<SaveableEntity>();
        assignedWorkplaceId = towerSave != null ? towerSave.Id : string.Empty;

        Vector3 baseApproach = GetBuildingApproachPoint(tower.transform, buildingStopOffset);
        _agent.SetDestination(baseApproach);
        ToolType rangedTool = committedBranch == MilitaryBranch.Crossbowman ? ToolType.Crossbow : ToolType.Bow;
        EquipTool(rangedTool, false);
        SetState(VillagerState.WalkingToGarrison, SkillType.Archery);
    }

    public void ExitGarrisonToBase(DefensiveStructure tower)
    {
        if (_garrisonedTower != tower && _garrisonedTower != null)
        {
            return;
        }

        LeaveGarrison();
        UnequipTool();
        SetState(VillagerState.Idle, null);
    }

    public void CommandRepairDefense(DefensiveStructure defense)
    {
        if (_garrisonedTower != null) LeaveGarrison();
        if (defense == null || !defense.isActiveAndEnabled || !defense.NeedsRepair || _agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        StandDown(false);
        RestoreChopVisuals();
        LeaveTrainingBuilding();
        ClearTaskTargets();

        _repairTarget = defense;
        Vector3 approach = GetBuildingApproachPoint(defense.transform, buildingStopOffset);
        _agent.SetDestination(approach);
        EquipTool(ToolType.Axe, false);
        SetState(VillagerState.WalkingToRepair, SkillType.Building);
    }

    /// <summary>
    /// Assigns this villager as a Dedicated Storage / Granary Hauler at a Deposit StorageNode.
    /// Equips the handcart and continuously shuttles workshop inputs (Supply Demand) and
    /// camp/refinery/orchard surpluses (Collect Surplus).
    /// </summary>
    public void CommandAssignStorageHauler(StorageNode deposit)
    {
        if (deposit == null || !deposit.isActiveAndEnabled || deposit.role != StorageRole.Deposit || _agent == null || !_agent.isOnNavMesh)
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
        LeaveConstructionSite();
        if (_assignedStorage != null && _assignedStorage != deposit)
        {
            LeaveAssignedStorage();
        }

        ClearTaskTargets();
        UnequipTool();

        if (!deposit.TryRegisterHauler(this))
        {
            InventoryHUD.ShowStatusMessage($"{deposit.name} hauler slots full!");
            SetState(VillagerState.Idle, null);
            return;
        }

        _assignedStorage = deposit;
        SaveableEntity depSave = deposit.GetComponent<SaveableEntity>();
        assignedWorkplaceId = depSave != null ? depSave.Id : string.Empty;
        _haulerScanTimer = 0f;

        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();

        Vector3 standbyPos = GetBuildingApproachPoint(deposit.transform, buildingStopOffset + 0.6f);
        _agent.SetDestination(standbyPos);
        SetState(VillagerState.AssignedHaulerIdle, null);
        InventoryHUD.ShowStatusMessage($"{name} assigned as Hauler at {deposit.name}!", 2.2f);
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

        // Immediately chain to the next unfinished construction site on the map so builders
        // never stop early while queued/active buildings remain.
        if (TryChainToNextConstructionSite())
        {
            return;
        }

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
        if (_combatAttackTimer > 0f)
        {
            _combatAttackTimer -= Time.deltaTime;
        }

        // Guard against any 0-HP zombie villager (e.g., loaded from an older save or missed death callback).
        if (!IsAlive)
        {
            HandleDied(null);
            return;
        }

        // Garrisoned archers/crossbowmen disable NavMeshAgent to stand atop Watchtowers & Stone Walls,
        // so UpdateGarrisoned MUST run before the _agent.isOnNavMesh guard!
        TickStamina(Time.deltaTime);

        if (currentState == VillagerState.Garrisoned)
        {
            UpdateGarrisoned();
            return;
        }

        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        if (Time.time >= _nextRoadCheckTime)
        {
            _nextRoadCheckTime = Time.time + 0.25f;
            RoadTier tier = DirtRoadSystem.GetRoadTierAt(transform.position);
            if (tier != _currentRoadTier)
            {
                _currentRoadTier = tier;
                SyncAgentMoveSpeed();
                OnStatusChanged?.Invoke();
            }
        }

        switch (currentState)
        {
            case VillagerState.Idle:
                UpdateIdleDailyRoutine();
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

            case VillagerState.WalkingToFetchWeapon:
                UpdateWalkingToFetchWeapon();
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

            case VillagerState.WalkingToFetchInput:
                UpdateWalkingToFetchInput();
                break;

            case VillagerState.ReturningWithInput:
                UpdateReturningWithInput();
                break;

            case VillagerState.AssignedHaulerIdle:
                UpdateAssignedHaulerIdle();
                break;

            case VillagerState.HaulingSupplyToWorkshop:
                UpdateHaulingSupplyToWorkshop();
                break;

            case VillagerState.WalkingToFish:
                UpdateWalkingToFish();
                break;

            case VillagerState.Fishing:
                UpdateFishing();
                break;

            case VillagerState.ForesterSeekingSpot:
                UpdateForesterSeekingSpot();
                break;

            case VillagerState.WalkingToPlantTree:
                UpdateWalkingToPlantTree();
                break;

            case VillagerState.PlantingTree:
                UpdatePlantingTree();
                break;

            case VillagerState.WalkingToGarrison:
                UpdateWalkingToGarrison();
                break;

            case VillagerState.Garrisoned:
                UpdateGarrisoned();
                break;

            case VillagerState.WalkingToRepair:
                UpdateWalkingToRepair();
                break;

            case VillagerState.RepairingDefense:
                UpdateRepairingDefense();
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

        _combatScanTimer = 0.35f;
        float attackRange = combatStats != null ? combatStats.AttackRange : 1.85f;
        float scanRange = _isHoldingPosition
            ? attackRange + 0.35f
            : (combatStats != null && combatStats.IsRangedSpecialist
                ? Mathf.Max(musterAutoEngageRadius, attackRange + 2.5f)
                : musterAutoEngageRadius);

        Health hostile = FindNearestHostileHealth(scanRange, out EnemyUnit asEnemy);
        if (hostile != null)
        {
            _targetHostileHealth = hostile;
            _targetEnemy = asEnemy;
            _combatRepathTimer = 0f;
            if (_isHoldingPosition)
            {
                // Hold Position: engage immediately in place without moving/chasing.
                SetState(VillagerState.AttackingEnemy, GetPrimaryCombatSkill());
            }
            else
            {
                SetState(VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
            }
        }
        else if (_isAttackMoving && !_isHoldingPosition && _agent != null && _agent.isOnNavMesh)
        {
            // Resume Attack-Move march toward destination once area is clear!
            Vector3 toDest = _attackMoveDest - transform.position;
            toDest.y = 0f;
            if (toDest.magnitude > 1.8f)
            {
                _agent.SetDestination(_attackMoveDest);
                SetState(VillagerState.MusteredMoving, GetPrimaryCombatSkill());
            }
            else
            {
                _isAttackMoving = false;
            }
        }
    }

    private void UpdateChasingEnemy()
    {
        if (_isHoldingPosition)
        {
            if (_agent != null && _agent.isOnNavMesh) _agent.ResetPath();
            SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
            return;
        }

        Health activeTarget = ResolveActiveCombatTarget();
        if (activeTarget == null || !activeTarget.IsAlive)
        {
            activeTarget = FindNearestHostileHealth(musterAutoEngageRadius, out EnemyUnit nextEnemy);
            _targetHostileHealth = activeTarget;
            _targetEnemy = nextEnemy;
            if (activeTarget == null)
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                if (toolController != null) toolController.SetSwinging(false);
                if (_isAttackMoving)
                {
                    ResumeAttackMoveOrStandby();
                }
                else
                {
                    SetState(_isMustered ? VillagerState.MusteredStandby : VillagerState.Idle, _isMustered ? GetPrimaryCombatSkill() : (SkillType?)null);
                }
                return;
            }
        }

        if (toolController != null)
        {
            toolController.SetSwinging(false);
        }

        float attackRange = combatStats != null ? combatStats.AttackRange : 1.85f;
        Vector3 delta = activeTarget.transform.position - transform.position;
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
            Vector3 chaseTarget = activeTarget.transform.position;
            if (_targetEnemy != null && _attackOffsetEnemy == _targetEnemy)
            {
                chaseTarget += _attackApproachOffset;
                chaseTarget.y = TerrainUtility.SampleHeight(chaseTarget);
                chaseTarget = SampleNavMeshPoint(chaseTarget, activeTarget.transform.position);
            }
            _agent.SetDestination(chaseTarget);
        }
    }

    private void UpdateAttackingEnemy()
    {
        Health activeTarget = ResolveActiveCombatTarget();
        if (activeTarget == null || !activeTarget.IsAlive)
        {
            if (toolController != null) toolController.SetSwinging(false);
            float attackRangeCheck = combatStats != null ? combatStats.AttackRange : 1.85f;
            float rescanRange = _isHoldingPosition ? attackRangeCheck + 0.35f : musterAutoEngageRadius;
            activeTarget = FindNearestHostileHealth(rescanRange, out EnemyUnit nextEnemy);
            _targetHostileHealth = activeTarget;
            _targetEnemy = nextEnemy;
            if (activeTarget != null)
            {
                _combatRepathTimer = 0f;
                SetState(_isHoldingPosition ? VillagerState.AttackingEnemy : VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
            }
            else if (_isAttackMoving && !_isHoldingPosition)
            {
                ResumeAttackMoveOrStandby();
            }
            else
            {
                SetState(_isMustered ? VillagerState.MusteredStandby : VillagerState.Idle, _isMustered ? GetPrimaryCombatSkill() : (SkillType?)null);
            }
            return;
        }

        float attackRange = combatStats != null ? combatStats.AttackRange : 1.85f;
        Vector3 delta = activeTarget.transform.position - transform.position;
        delta.y = 0f;
        if (delta.magnitude > attackRange + 0.75f)
        {
            if (toolController != null) toolController.SetSwinging(false);
            if (_isHoldingPosition)
            {
                // Hold Position: target moved out of range, drop it instead of chasing.
                _targetEnemy = null;
                _targetHostileHealth = null;
                SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
                return;
            }
            _combatRepathTimer = 0f;
            SetState(VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
            return;
        }

        FaceTargetHorizontally(activeTarget.transform.position);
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
            bool isRanged = combatStats != null && combatStats.IsRangedSpecialist;
            bool isCrossbow = combatStats != null && combatStats.IsCrossbowSpecialist;
            DamageType dmgType = isRanged ? DamageType.Pierce : DamageType.Melee;
            int dmg = CombatMath.CalculateDamage(
                gameObject,
                activeTarget.gameObject,
                baseDmg,
                dmgType,
                attackSkill,
                transform.position,
                activeTarget.transform.position,
                applyTechBonus: true,
                out float armorIgnoreFrac,
                out bool hitShielded);
            _combatAttackTimer = cd;
            GetComponent<UnitRoleVisualSwitcher>()?.TriggerAttackAnimation(isRanged);

            if (isRanged)
            {
                float mountHeight = isMounted ? 0.72f : 0f;
                Vector3 spawnOrigin = transform.position + Vector3.up * (0.45f + mountHeight) + transform.forward * 0.4f;
                SimpleProjectile.SpawnArrow(spawnOrigin, activeTarget, dmg, gameObject, isCrossbow ? 32f : 24f, armorPen, isCrossbow, armorIgnoreFrac, hitShielded);
            }
            else
            {
                activeTarget.TakeDamage(dmg, gameObject, dmgType, armorIgnoreFrac, armorPen);
                VillageAudioManager.PlaySfx(VillageSfx.SwordClash, activeTarget.transform.position, 0.75f);
            }

            if (villagerSkills != null && xpPerCombatHit > 0)
            {
                villagerSkills.AddXp(GetPrimaryCombatSkill(), xpPerCombatHit);
            }
        }
    }

    private Health ResolveActiveCombatTarget()
    {
        if (_targetHostileHealth != null && _targetHostileHealth.IsAlive) return _targetHostileHealth;
        if (_targetEnemy != null && _targetEnemy.IsAlive && _targetEnemy.health != null) return _targetEnemy.health;
        return null;
    }

    private void ResumeAttackMoveOrStandby()
    {
        Vector3 toDest = _attackMoveDest - transform.position;
        toDest.y = 0f;
        if (_isAttackMoving && toDest.magnitude > 1.8f && _agent != null && _agent.isOnNavMesh)
        {
            _agent.SetDestination(_attackMoveDest);
            SetState(VillagerState.MusteredMoving, GetPrimaryCombatSkill());
        }
        else
        {
            _isAttackMoving = false;
            SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
        }
    }

    /// <summary>
    /// Unified hostile scan supporting EnemyUnit raiders, rival RTSVillagers (1v1 LAN),
    /// and hostile PlayerSiegeUnits.
    /// </summary>
    private Health FindNearestHostileHealth(float maxRadius, out EnemyUnit asEnemy)
    {
        asEnemy = null;
        float bestSq = maxRadius * maxRadius;
        Health best = null;

        // 1. Hostile EnemyUnit raiders
        IReadOnlyList<EnemyUnit> enemies = EnemyUnit.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyUnit e = enemies[i];
            if (e == null || !e.IsAlive || e.health == null) continue;
            if (!FactionUtility.IsHostile(factionId, e.factionId)) continue;
            Vector3 d = e.transform.position - transform.position;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq < bestSq)
            {
                bestSq = sq;
                best = e.health;
                asEnemy = e;
            }
        }

        // 2. Hostile rival RTSVillagers (1v1 LAN)
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || v == this || !v.IsAlive || v.health == null) continue;
            if (!FactionUtility.IsHostile(factionId, v.factionId)) continue;
            Vector3 d = v.transform.position - transform.position;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq < bestSq)
            {
                bestSq = sq;
                best = v.health;
                asEnemy = null;
            }
        }

        // 3. Hostile PlayerSiegeUnits (1v1 LAN)
        IReadOnlyList<PlayerSiegeUnit> sieges = PlayerSiegeUnit.ActiveSiegeUnits;
        for (int i = 0; i < sieges.Count; i++)
        {
            PlayerSiegeUnit s = sieges[i];
            if (s == null || !s.IsAlive || s.health == null) continue;
            if (!FactionUtility.IsHostile(factionId, s.factionId)) continue;
            Vector3 d = s.transform.position - transform.position;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq < bestSq)
            {
                bestSq = sq;
                best = s.health;
                asEnemy = null;
            }
        }

        return best;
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
            if (!FactionUtility.IsHostile(factionId, e.factionId)) continue;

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
        // During Attack-Move, scan continuously for nearby hostiles to intercept mid-march!
        if (_isAttackMoving)
        {
            _combatScanTimer -= Time.deltaTime;
            if (_combatScanTimer <= 0f)
            {
                _combatScanTimer = 0.25f;
                float attackRange = combatStats != null ? combatStats.AttackRange : 1.85f;
                float scanRange = combatStats != null && combatStats.IsRangedSpecialist
                    ? Mathf.Max(musterAutoEngageRadius, attackRange + 2.5f)
                    : musterAutoEngageRadius;

                Health hostile = FindNearestHostileHealth(scanRange, out EnemyUnit asEnemy);
                if (hostile != null)
                {
                    _targetHostileHealth = hostile;
                    _targetEnemy = asEnemy;
                    _combatRepathTimer = 0f;
                    SetState(VillagerState.ChasingEnemy, GetPrimaryCombatSkill());
                    return;
                }
            }
        }

        if (HasArrived())
        {
            _agent.ResetPath();
            _isAttackMoving = false;
            if (_hasMusterFacing)
            {
                transform.rotation = _musterTargetFacing;
            }

            SetState(VillagerState.MusteredStandby, GetPrimaryCombatSkill());
        }
    }

    private void UpdateIdleDailyRoutine()
    {
        if (_isMustered || Time.unscaledTime < _nextRoutineCheckTime) return;
        _nextRoutineCheckTime = Time.unscaledTime + 4.5f;

        ImmigrationManager imm = ImmigrationManager.Instance;
        if (imm == null || !imm.enableDailyRoutine) return;

        TimeManager tm = TimeManager.Instance;
        if (tm == null || tm.IsPaused) return;

        float tod = tm.timeOfDay;
        bool isDusk = tod >= 0.72f && tod < 0.82f;
        bool isNight = tod >= 0.82f || tod < 0.22f;

        // Daytime peace-mode loop: citizens without an external job tend their house's Backyard Extension.
        if (!isDusk && !isNight)
        {
            if (string.IsNullOrEmpty(assignedWorkplaceId) &&
                !string.IsNullOrEmpty(assignedHouseId) &&
                Time.unscaledTime >= _nextBackyardTendTime)
            {
                HouseBuilding home = ImmigrationManager.FindHouseById(assignedHouseId);
                if (home != null && home.HasBackyardExtension)
                {
                    assignedExtensionId = home.ExtensionId;
                    Vector3 workSpot = home.GetBackyardWorkSpot(this);
                    Vector3 delta = workSpot - transform.position;
                    delta.y = 0f;
                    if (delta.sqrMagnitude <= 2.4f * 2.4f)
                    {
                        home.ApplyResidentTendingBoost(this);
                        _nextBackyardTendTime = Time.unscaledTime + 16f;
                    }
                    else
                    {
                        Vector3 dest = SampleNavMeshPoint(workSpot, home.transform.position);
                        _agent.SetDestination(dest);
                        SetState(VillagerState.Moving, SkillType.Farming);
                        _nextBackyardTendTime = Time.unscaledTime + 5.5f;
                    }
                }
            }
            return;
        }

        Vector3? gatherTarget = null;
        if (isNight && !string.IsNullOrEmpty(assignedHouseId))
        {
            HouseBuilding[] houses = FindObjectsByType<HouseBuilding>();
            for (int i = 0; i < houses.Length; i++)
            {
                SaveableEntity se = houses[i] != null ? houses[i].GetComponent<SaveableEntity>() : null;
                if (se != null && se.Id == assignedHouseId)
                {
                    gatherTarget = houses[i].transform.position;
                    break;
                }
            }
        }

        if (!gatherTarget.HasValue && isDusk && TavernBuilding.ActiveTaverns.Count > 0 && TavernBuilding.ActiveTaverns[0] != null)
        {
            gatherTarget = TavernBuilding.ActiveTaverns[0].transform.position;
        }

        if (!gatherTarget.HasValue)
        {
            GameObject cf = GameObject.Find("Campfire");
            if (cf != null) gatherTarget = cf.transform.position;
        }

        if (gatherTarget.HasValue)
        {
            Vector3 d = gatherTarget.Value - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 6.5f * 6.5f)
            {
                float ang = (Mathf.Abs(name.GetHashCode()) % 360) * Mathf.Deg2Rad;
                Vector3 standSpot = gatherTarget.Value + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 3.4f;
                Vector3 dest = SampleNavMeshPoint(standSpot, gatherTarget.Value);
                _agent.SetDestination(dest);
                SetState(VillagerState.Moving, null);
            }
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
            SetTargetNode(null);
            _agent.ResetPath();

            if (villagerInventory != null && villagerInventory.TotalItems > 0)
            {
                StartHaulingGatheredResource();
            }
            else if (_gatheredResourceType == ResourceType.Wood && TryRetargetNextWoodTree())
            {
                return;
            }
            else
            {
                SetState(VillagerState.Idle, null);
            }

            return;
        }

        if (!HasArrivedAtNode(_targetNode))
        {
            // Recover automatically if NavMeshAgent stalls, loses path, or gets wedged near trees.
            Vector3 moved = transform.position - _navLastPos;
            moved.y = 0f;
            if (moved.sqrMagnitude > 0.04f)
            {
                _navLastPos = transform.position;
                _navStuckTimer = 0f;
                _navStuckRetries = 0;
            }
            else
            {
                _navStuckTimer += Time.deltaTime;
                if ((!_agent.hasPath && !_agent.pathPending) || _navStuckTimer >= 2.0f)
                {
                    _navStuckTimer = 0f;
                    _navStuckRetries++;
                    if (_navStuckRetries >= 2 && _gatheredResourceType == ResourceType.Wood && TryRetargetNextWoodTree())
                    {
                        _navStuckRetries = 0;
                        return;
                    }
                    MoveToTargetNode();
                }
            }
            return;
        }

        _navStuckTimer = 0f;
        _navStuckRetries = 0;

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
            SetTargetNode(null);

            if (villagerInventory != null && villagerInventory.TotalItems > 0)
            {
                StartHaulingGatheredResource();
            }
            else if (_gatheredResourceType == ResourceType.Wood && TryRetargetNextWoodTree())
            {
                return;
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
            SetTargetNode(null);
            if (villagerInventory != null && villagerInventory.TotalItems > 0)
            {
                StartHaulingGatheredResource();
            }
            else if (_gatheredResourceType == ResourceType.Wood && TryRetargetNextWoodTree())
            {
                return;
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
            if (dropTransform != null && !_agent.pathPending && !_agent.hasPath)
            {
                _agent.SetDestination(GetBuildingApproachPoint(dropTransform, buildingStopOffset));
            }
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

    private void UpdateWalkingToFetchWeapon()
    {
        if (_reservedWeaponNode == null || !_reservedWeaponNode.isActiveAndEnabled || _reservedWeaponNode.inventory == null)
        {
            ReleaseReservedWeapon();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!HasArrivedAtBuilding(_reservedWeaponNode.transform))
        {
            return;
        }

        _agent.ResetPath();
        int taken = _reservedWeaponNode.inventory.Remove(_reservedWeaponType, 1);
        _reservedWeaponNode.ReleaseReservationsFor(this);
        _reservedWeaponNode = null;

        if (taken <= 0)
        {
            InventoryHUD.ShowStatusMessage($"{name}: {_reservedWeaponType} was no longer in storage.", 2.4f);
            pendingMilitaryBranch = MilitaryBranch.None;
            pendingShield = false;
            _pendingTrainingBuilding = null;
            SetState(VillagerState.Idle, null);
            return;
        }

        MilitaryBranch branchToCommit = pendingMilitaryBranch;
        MilitaryTrainingBuilding targetBuilding = _pendingTrainingBuilding;
        pendingMilitaryBranch = MilitaryBranch.None;
        pendingShield = false;
        _pendingTrainingBuilding = null;

        CommitToMilitaryBranch(branchToCommit);
        bool gotShield = TryEquipShieldFromTownStorage(showStatusMessage: false);
        bool gotArmor = TryEquipArmorFromTownStorage();
        EquipTool(GetBestWeapon(), false);

        string gearNote = gotShield ? " + Shield" : "";
        if (gotArmor) gearNote += armorTier >= 2 ? " + Mail" : " + Leather";
        InventoryHUD.ShowStatusMessage($"{name} equipped {_reservedWeaponType}{gearNote} â€” heading to train!", 2.5f);

        if (targetBuilding != null && targetBuilding.isActiveAndEnabled)
        {
            CommandTrain(targetBuilding);
        }
        else
        {
            SetState(VillagerState.Idle, null);
        }
    }

    private void ReleaseReservedWeapon()
    {
        if (_reservedWeaponNode != null)
        {
            _reservedWeaponNode.ReleaseReservationsFor(this);
            _reservedWeaponNode = null;
        }
        pendingMilitaryBranch = MilitaryBranch.None;
        pendingShield = false;
        _pendingTrainingBuilding = null;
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
        _trainingCycleTimer = Mathf.Max(0.35f, _trainingBuilding.cycleDuration * GamePacingProfile.Active.trainingTimeMultiplier);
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

            _trainingCycleTimer = Mathf.Max(0.35f, _trainingBuilding.cycleDuration * GamePacingProfile.Active.trainingTimeMultiplier);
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
        LeaveFishermanHut();
        LeaveForesterLodge();
        LeaveGarrison();
        LeaveConstructionSite();
        LeaveAssignedStorage();
    }

    private void LeaveAssignedStorage()
    {
        if (_assignedStorage != null)
        {
            _assignedStorage.UnregisterHauler(this);
            _assignedStorage = null;
        }

        if (_supplyTargetWorkshop != null)
        {
            _supplyTargetWorkshop.ReleaseIncomingInput(this);
            _supplyTargetWorkshop = null;
        }

        if (_blacksmith == null && _fishermanHut == null)
        {
            assignedWorkplaceId = string.Empty;
        }
    }

    private void LeaveFishermanHut()
    {
        if (_fishermanHut != null)
        {
            _fishermanHut.UnregisterFisherman(this);
            _fishermanHut = null;
        }

        if (_blacksmith == null && _assignedStorage == null && _foresterLodge == null)
        {
            assignedWorkplaceId = string.Empty;
        }
    }

    private void LeaveForesterLodge()
    {
        if (_foresterLodge != null)
        {
            _foresterLodge.UnregisterForester(this);
            _foresterLodge = null;
        }

        if (_blacksmith == null && _assignedStorage == null && _fishermanHut == null)
        {
            assignedWorkplaceId = string.Empty;
        }
    }

    private void UpdateForesterSeekingSpot()
    {
        if (_foresterLodge == null || !_foresterLodge.isActiveAndEnabled)
        {
            LeaveForesterLodge();
            SetState(VillagerState.Idle, null);
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && (tm.IsPaused || tm.IsWinter))
        {
            return;
        }

        _foresterScanTimer -= Time.deltaTime;
        if (_foresterScanTimer > 0f)
        {
            return;
        }

        _foresterScanTimer = 2.0f;
        if (_foresterLodge.TryFindPlantSpot(out Vector3 plantSpot))
        {
            _foresterPlantSpot = plantSpot;
            Vector3 dest = SampleNavMeshPoint(plantSpot, _foresterLodge.transform.position);
            _agent.SetDestination(dest);
            SetState(VillagerState.WalkingToPlantTree, SkillType.Woodcutting);
        }
    }

    private void UpdateWalkingToPlantTree()
    {
        if (_foresterLodge == null || !_foresterLodge.isActiveAndEnabled)
        {
            LeaveForesterLodge();
            _agent.ResetPath();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!HasArrived())
        {
            return;
        }

        _agent.ResetPath();
        FaceTargetHorizontally(_foresterPlantSpot);
        float skillMult = villagerSkills != null ? villagerSkills.GetEfficiencyMultiplier(SkillType.Woodcutting) : 1f;
        _stateTimer = Mathf.Max(1.5f, _foresterLodge.plantWorkSeconds / Mathf.Max(0.5f, skillMult));
        EquipTool(ToolType.Axe, true);
        SetState(VillagerState.PlantingTree, SkillType.Woodcutting);
    }

    private void UpdatePlantingTree()
    {
        if (_foresterLodge == null || !_foresterLodge.isActiveAndEnabled)
        {
            LeaveForesterLodge();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        _stateTimer -= Time.deltaTime * timeMult;
        if (_stateTimer > 0f)
        {
            return;
        }

        UnequipTool();
        _foresterLodge.PlantSaplingAt(_foresterPlantSpot, this);
        _foresterScanTimer = 1.6f;
        SetState(VillagerState.ForesterSeekingSpot, SkillType.Woodcutting);
    }

    private void LeaveGarrison()
    {
        if (_garrisonedTower == null)
        {
            return;
        }

        DefensiveStructure oldTower = _garrisonedTower;
        _garrisonedTower = null;
        oldTower.UngarrisonUnit(this);

        if (_agent != null && !_agent.enabled)
        {
            Vector3 exitPos = oldTower != null
                ? GetBuildingApproachPoint(oldTower.transform, buildingStopOffset + 0.5f)
                : transform.position;
            exitPos.y = TerrainUtility.SampleHeight(exitPos);
            transform.position = exitPos;
            _agent.enabled = true;
            if (_agent.isOnNavMesh)
            {
                _agent.Warp(exitPos);
                _agent.ResetPath();
            }
        }

        if (_blacksmith == null && _assignedStorage == null && _fishermanHut == null && _foresterLodge == null)
        {
            assignedWorkplaceId = string.Empty;
        }
    }

    private void UpdateWalkingToGarrison()
    {
        if (_garrisonedTower == null || !_garrisonedTower.isActiveAndEnabled)
        {
            LeaveGarrison();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!HasArrivedAtBuilding(_garrisonedTower.transform))
        {
            return;
        }

        if (_agent != null)
        {
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _agent.enabled = false;
        }

        transform.position = _garrisonSlotPos;
        if (_handcartVisual != null) _handcartVisual.SetHandcartState(false, false, ResourceType.Wood);
        ToolType rangedTool = committedBranch == MilitaryBranch.Crossbowman ? ToolType.Crossbow : ToolType.Bow;
        EquipTool(rangedTool, false);
        SetState(VillagerState.Garrisoned, SkillType.Archery);
    }

    private void UpdateGarrisoned()
    {
        if (_garrisonedTower == null || !_garrisonedTower.isActiveAndEnabled)
        {
            LeaveGarrison();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        transform.position = _garrisonSlotPos;
        if (_handcartVisual != null) _handcartVisual.SetHandcartState(false, false, ResourceType.Wood);

        float baseRange = combatStats != null ? combatStats.AttackRange : 12f;
        float towerRange = _garrisonedTower.GetEffectiveTowerRange(baseRange);
        EnemyUnit target = FindNearestActiveEnemy(towerRange);
        if (target == null || target.health == null || !target.health.IsAlive)
        {
            if (toolController != null) toolController.SetSwinging(false);
            return;
        }

        FaceTargetHorizontally(target.transform.position);

        if (_combatAttackTimer > 0f)
        {
            return;
        }

        bool isCrossbow = committedBranch == MilitaryBranch.Crossbowman;
        float cooldown = combatStats != null ? combatStats.AttackCooldown : (isCrossbow ? 1.85f : 1.35f);
        _combatAttackTimer = Mathf.Max(0.45f, cooldown * 0.92f);

        Vector3 fireOrigin = transform.position + Vector3.up * 1.15f;
        int rawDamage = combatStats != null ? Mathf.Max(10, combatStats.EffectiveAttack) : 12;
        int armorPen = combatStats != null ? combatStats.ArmorPenetration : (isCrossbow ? 4 : 0);
        int finalDamage = CombatMath.CalculateDamage(
            gameObject,
            target.gameObject,
            rawDamage,
            DamageType.Pierce,
            SkillType.Archery,
            fireOrigin,
            target.transform.position,
            applyTechBonus: true,
            out float armorIgnoreFrac,
            out bool hitShielded);

        if (toolController != null) toolController.SetSwinging(true);
        SimpleProjectile.SpawnArrow(fireOrigin, target.health, finalDamage, gameObject, isCrossbow ? 34f : 26f, armorPen, isCrossbow, armorIgnoreFrac, hitShielded);

        if (villagerSkills != null)
        {
            villagerSkills.AddXp(SkillType.Archery, 5);
        }
    }

    private void UpdateWalkingToRepair()
    {
        if (_repairTarget == null || !_repairTarget.isActiveAndEnabled || !_repairTarget.NeedsRepair)
        {
            _repairTarget = null;
            if (!TryChainNextDamagedDefense())
            {
                _agent.ResetPath();
                UnequipTool();
                SetState(VillagerState.Idle, null);
            }
            return;
        }

        if (!HasArrivedAtBuilding(_repairTarget.transform))
        {
            return;
        }

        _agent.ResetPath();
        FaceTargetHorizontally(_repairTarget.transform.position);
        float buildMult = villagerSkills != null ? villagerSkills.GetEfficiencyMultiplier(SkillType.Building) : 1f;
        _stateTimer = Mathf.Max(0.8f, 2.2f / Mathf.Max(0.5f, buildMult));
        EquipTool(ToolType.Axe, true);
        SetState(VillagerState.RepairingDefense, SkillType.Building);
    }

    private void UpdateRepairingDefense()
    {
        if (_repairTarget == null || !_repairTarget.isActiveAndEnabled || !_repairTarget.NeedsRepair)
        {
            _repairTarget = null;
            UnequipTool();
            if (!TryChainNextDamagedDefense())
            {
                SetState(VillagerState.Idle, null);
            }
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;

        FaceTargetHorizontally(_repairTarget.transform.position);
        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        _stateTimer -= Time.deltaTime * timeMult;
        if (_stateTimer > 0f) return;

        if (!_repairTarget.TryConsumeRepairMaterial())
        {
            ResourceType needed = _repairTarget.GetRepairResourceType();
            InventoryHUD.ShowStatusMessage($"Paused repairs â€” need {needed}!", 2.5f);
            _repairTarget = null;
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        _repairTarget.Repair(35);
        VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, _repairTarget.transform.position, 0.72f);
        if (villagerSkills != null)
        {
            villagerSkills.AddXp(SkillType.Building, 6);
        }

        if (!_repairTarget.NeedsRepair)
        {
            _repairTarget = null;
            UnequipTool();
            if (!TryChainNextDamagedDefense())
            {
                SetState(VillagerState.Idle, null);
            }
            return;
        }

        float buildMult = villagerSkills != null ? villagerSkills.GetEfficiencyMultiplier(SkillType.Building) : 1f;
        _stateTimer = Mathf.Max(0.8f, 2.2f / Mathf.Max(0.5f, buildMult));
    }

    private bool TryChainNextDamagedDefense()
    {
        if (_agent == null || !_agent.isOnNavMesh || !IsAlive || _isMustered) return false;
        DefensiveStructure[] defenses = FindObjectsByType<DefensiveStructure>();
        DefensiveStructure best = null;
        float bestDistSq = 45f * 45f;

        for (int i = 0; i < defenses.Length; i++)
        {
            DefensiveStructure d = defenses[i];
            if (d == null || !d.isActiveAndEnabled || !d.NeedsRepair) continue;
            float distSq = (d.transform.position - transform.position).sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = d;
            }
        }

        if (best == null) return false;

        _repairTarget = best;
        Vector3 approach = GetBuildingApproachPoint(best.transform, buildingStopOffset);
        _agent.SetDestination(approach);
        EquipTool(ToolType.Axe, false);
        SetState(VillagerState.WalkingToRepair, SkillType.Building);
        return true;
    }

    private void UpdateWalkingToFish()
    {
        if (_fishermanHut == null || !_fishermanHut.isActiveAndEnabled)
        {
            LeaveFishermanHut();
            _agent.ResetPath();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (HasArrived())
        {
            _agent.ResetPath();
            FaceTargetHorizontally(_fishermanLookTarget);
            UnequipTool();
            SetState(VillagerState.Fishing, SkillType.Farming);
        }
    }

    private void UpdateFishing()
    {
        if (_fishermanHut == null || !_fishermanHut.isActiveAndEnabled)
        {
            LeaveFishermanHut();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        FaceTargetHorizontally(_fishermanLookTarget);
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
            if (TryChainToNextConstructionSite())
            {
                return;
            }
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
            return;
        }

        // Recover cleanly if NavMesh carving from a newly placed adjacent wall/building interrupted the path.
        if (_agent != null && _agent.isOnNavMesh && !_agent.pathPending && !_agent.hasPath)
        {
            Vector3 destination = GetBuildingApproachPoint(_constructionSite.transform, buildingStopOffset);
            _agent.SetDestination(destination);
        }
    }

    private void UpdateBuilding()
    {
        if (_constructionSite == null || _constructionSite.IsComplete || !_constructionSite.isActiveAndEnabled)
        {
            LeaveConstructionSite();

            if (TryChainToNextConstructionSite())
            {
                return;
            }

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

    private bool TryChainToNextConstructionSite()
    {
        if (!IsAlive || IsMustered || _agent == null || !_agent.isOnNavMesh)
        {
            return false;
        }

        ConstructionSite nextSite = FindNearestIncompleteConstructionSite(float.PositiveInfinity);
        if (nextSite != null)
        {
            CommandBuild(nextSite);
            return true;
        }

        return false;
    }

    private ConstructionSite FindNearestIncompleteConstructionSite(float maxRadius)
    {
        ConstructionSite[] sites = FindObjectsByType<ConstructionSite>();
        ConstructionSite best = null;
        float bestDistSq = float.IsInfinity(maxRadius) ? float.MaxValue : maxRadius * maxRadius;
        for (int i = 0; i < sites.Length; i++)
        {
            ConstructionSite s = sites[i];
            if (s == null || !s.isActiveAndEnabled || s.IsComplete) continue;
            if (FactionUtility.IsHostile(factionId, FactionUtility.GetFactionId(s.gameObject))) continue;
            float dSq = (s.transform.position - transform.position).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = s;
            }
        }
        return best;
    }

    private void LeaveBlacksmith()
    {
        if (_blacksmith != null)
        {
            _blacksmith.UnregisterWorker(this);
            _blacksmith = null;
        }

        if (_assignedStorage == null)
        {
            assignedWorkplaceId = string.Empty;
        }
    }

    private void UpdateWalkingToSmith()
    {
        if (_blacksmith == null || !_blacksmith.IsWorkshopActive)
        {
            LeaveBlacksmith();
            _agent.ResetPath();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (HasArrived() || HasArrivedAtBuilding(_blacksmith.WorkshopTransform))
        {
            _agent.ResetPath();
            FaceTargetHorizontally(_blacksmithLookTarget);
            _smithFetchScanTimer = 0.05f;
            EquipTool(_blacksmith.PreferredWorkTool, _blacksmith.IsProducing);
            SetState(VillagerState.Smithing, SkillType.Crafting);
        }
    }

    private void UpdateSmithing()
    {
        if (_blacksmith == null || !_blacksmith.IsWorkshopActive)
        {
            LeaveBlacksmith();
            UnequipTool();
            SetState(VillagerState.Idle, null);
            return;
        }

        FaceTargetHorizontally(_blacksmithLookTarget);
        if (toolController != null)
        {
            toolController.SetSwinging(_blacksmith.IsProducing);
        }

        // Self-fetching: if workshop lacks recipe ingredients, walk to storage, reserve & haul them back!
        if (!_blacksmith.IsProducing)
        {
            _smithFetchScanTimer -= Time.deltaTime;
            if (_smithFetchScanTimer <= 0f)
            {
                _smithFetchScanTimer = 0.75f;
                TryStartSmithSelfFetch();
            }
        }
    }

    private void TryStartSmithSelfFetch()
    {
        if (_blacksmith == null || LogisticsManager.Instance == null || villagerInventory == null)
        {
            return;
        }

        if (!_blacksmith.TryGetMissingRecipeInput(this, out ResourceType missingType, out int missingAmt))
        {
            // If workshop output buffer is full, self-haul finished outputs to the nearest Deposit so production never stalls!
            StorageNode outNode = _blacksmith.OutputStorageNode;
            if (outNode != null && outNode.inventory != null && outNode.inventory.maxCapacity > 0 &&
                outNode.inventory.TotalItems >= outNode.inventory.maxCapacity &&
                outNode.TryGetAnyStoredResource(out ResourceType outRes) &&
                TryFindDepositFor(outRes, transform.position, out StorageNode outDeposit))
            {
                int freeCap = villagerInventory.maxCapacity > 0
                    ? Mathf.Max(0, villagerInventory.maxCapacity - villagerInventory.TotalItems)
                    : outNode.inventory.GetAmount(outRes);
                int toTake = Mathf.Min(outNode.inventory.GetAmount(outRes), Mathf.Max(1, freeCap));
                if (toTake > 0)
                {
                    int taken = outNode.inventory.Remove(outRes, toTake);
                    if (taken > 0)
                    {
                        villagerInventory.Add(outRes, taken);
                        _haulResourceType = outRes;
                        _targetDeposit = outDeposit;
                        _isHaulJob = true;
                        UnequipTool();
                        SyncCarriedVisual();
                        StartHaulingToDeposit(outDeposit);
                    }
                }
            }
            return;
        }

        if (!LogisticsManager.Instance.TryFindSourceForResource(missingType, 1, transform.position, this, out StorageNode source, excludeNode: _blacksmith.OutputStorageNode))
        {
            return;
        }

        int desired = Mathf.Max(1, missingAmt);
        int reserved = source.ReserveOutgoing(this, missingType, desired);
        if (reserved <= 0)
        {
            return;
        }

        _blacksmith.ReserveIncomingInput(this, missingType, reserved);
        _haulSource = source;
        _supplyTargetWorkshop = _blacksmith;
        _fetchResourceType = missingType;
        _fetchTargetAmount = reserved;
        _isHaulJob = reserved > 2;
        ApplyCarryCapacityForSkill(_gatheredSkill);
        UnequipTool();
        SyncCarriedVisual();

        Vector3 approach = GetBuildingApproachPoint(source.transform, buildingStopOffset);
        _agent.SetDestination(approach);
        SetState(VillagerState.WalkingToFetchInput, null);
    }

    private void UpdateWalkingToFetchInput()
    {
        IProductionWorkshop targetWs = _supplyTargetWorkshop != null ? _supplyTargetWorkshop : _blacksmith;
        if (_haulSource == null || !_haulSource.isActiveAndEnabled || targetWs == null || !targetWs.IsWorkshopActive)
        {
            ReleaseLogisticsReservations();
            ReturnToWorkplaceAfterLogistics();
            return;
        }

        if (!HasArrivedAtBuilding(_haulSource.transform))
        {
            return;
        }

        _agent.ResetPath();
        FaceTargetHorizontally(_haulSource.transform.position);

        // If the villager still holds unrelated items from a prior task, drop them into the storage first so they don't block fetching.
        if (villagerInventory != null && villagerInventory.maxCapacity > 0 && villagerInventory.TotalItems >= villagerInventory.maxCapacity)
        {
            Inventory dropTarget = (_haulSource.role == StorageRole.Deposit && _haulSource.inventory != null)
                ? _haulSource.inventory
                : stockpileInventory;
            if (dropTarget != null)
            {
                foreach (ResourceType rt in System.Enum.GetValues(typeof(ResourceType)))
                {
                    int held = villagerInventory.GetAmount(rt);
                    if (held > 0)
                    {
                        int moved = dropTarget.Add(rt, held);
                        if (moved > 0) villagerInventory.Remove(rt, moved);
                    }
                }
            }
        }

        int cap = villagerInventory != null && villagerInventory.maxCapacity > 0
            ? Mathf.Max(0, villagerInventory.maxCapacity - villagerInventory.TotalItems)
            : _fetchTargetAmount;
        int toTake = Mathf.Min(Mathf.Max(1, _fetchTargetAmount), cap);
        int taken = (toTake > 0 && _haulSource.inventory != null) ? _haulSource.inventory.Remove(_fetchResourceType, toTake) : 0;
        _haulSource.ReleaseReservationsFor(this);
        _haulSource = null;

        if (taken <= 0)
        {
            targetWs.ReleaseIncomingInput(this);
            ReturnToWorkplaceAfterLogistics();
            return;
        }

        if (villagerInventory != null)
        {
            villagerInventory.Add(_fetchResourceType, taken);
        }
        _fetchTargetAmount = taken;
        SyncCarriedVisual();

        Vector3 wsPos = GetBuildingApproachPoint(targetWs.WorkshopTransform, buildingStopOffset);
        _agent.SetDestination(wsPos);

        if (_assignedStorage != null && _blacksmith == null)
        {
            SetState(VillagerState.HaulingSupplyToWorkshop, null);
        }
        else
        {
            SetState(VillagerState.ReturningWithInput, null);
        }
    }

    private void UpdateReturningWithInput()
    {
        if (_blacksmith == null || !_blacksmith.IsWorkshopActive)
        {
            ReleaseLogisticsReservations();
            LeaveBlacksmith();
            SetState(VillagerState.Idle, null);
            return;
        }

        if (!HasArrivedAtBuilding(_blacksmith.WorkshopTransform))
        {
            return;
        }

        _agent.ResetPath();
        DeliverCarriedInputToWorkshop(_blacksmith);

        // Resume crafting/refining automatically (trigger immediate re-check for multi-ingredient recipes).
        _isHaulJob = false;
        _supplyTargetWorkshop = null;
        _smithFetchScanTimer = 0.05f;
        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();
        FaceTargetHorizontally(_blacksmithLookTarget);
        EquipTool(_blacksmith.PreferredWorkTool, _blacksmith.IsProducing);
        SetState(VillagerState.Smithing, SkillType.Crafting);
    }

    private void UpdateHaulingSupplyToWorkshop()
    {
        if (_supplyTargetWorkshop == null || !_supplyTargetWorkshop.IsWorkshopActive)
        {
            ReleaseLogisticsReservations();
            ReturnToWorkplaceAfterLogistics();
            return;
        }

        if (!HasArrivedAtBuilding(_supplyTargetWorkshop.WorkshopTransform))
        {
            return;
        }

        _agent.ResetPath();
        DeliverCarriedInputToWorkshop(_supplyTargetWorkshop);
        _supplyTargetWorkshop = null;
        ReturnToWorkplaceAfterLogistics();
    }

    private void DeliverCarriedInputToWorkshop(IProductionWorkshop ws)
    {
        if (ws == null) return;
        ws.ReleaseIncomingInput(this);

        if (villagerInventory != null)
        {
            int carried = villagerInventory.GetAmount(_fetchResourceType);
            if (carried > 0)
            {
                int removed = villagerInventory.Remove(_fetchResourceType, carried);
                if (removed > 0)
                {
                    ws.AddLocalInput(_fetchResourceType, removed);
                }
            }
        }
        SyncCarriedVisual();
    }

    private void UpdateAssignedHaulerIdle()
    {
        if (_assignedStorage == null || !_assignedStorage.isActiveAndEnabled)
        {
            LeaveAssignedStorage();
            SetState(VillagerState.Idle, null);
            return;
        }

        _haulerScanTimer -= Time.deltaTime;
        if (_haulerScanTimer > 0f)
        {
            return;
        }
        _haulerScanTimer = 0.9f;

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm == null) return;

        // Priority 1: Supply Demand â€” deliver missing ingredients to any active workshop!
        if (lm.TryFindSupplyDemandJob(_assignedStorage, this, out StorageNode supplySource, out IProductionWorkshop targetWs, out ResourceType reqType, out int reqAmt))
        {
            _isHaulJob = true;
            ApplyCarryCapacityForSkill(_gatheredSkill);
            int maxCarry = villagerInventory != null && villagerInventory.maxCapacity > 0 ? villagerInventory.maxCapacity : reqAmt;
            int reserved = supplySource.ReserveOutgoing(this, reqType, Mathf.Min(reqAmt, maxCarry));
            if (reserved > 0)
            {
                targetWs.ReserveIncomingInput(this, reqType, reserved);
                _haulSource = supplySource;
                _supplyTargetWorkshop = targetWs;
                _fetchResourceType = reqType;
                _fetchTargetAmount = reserved;
                SyncCarriedVisual();

                Vector3 approach = GetBuildingApproachPoint(supplySource.transform, buildingStopOffset);
                _agent.SetDestination(approach);
                SetState(VillagerState.WalkingToFetchInput, null);
                return;
            }
        }

        // Priority 2: Collect Surplus â€” haul finished goods from camps/orchards/workshops back to assigned storage!
        if (lm.TryFindSurplusPickupForDeposit(_assignedStorage, transform.position, this, out StorageNode surplusSource, out ResourceType surplusType))
        {
            _isHaulJob = true;
            ApplyCarryCapacityForSkill(_gatheredSkill);
            int maxCarry = villagerInventory != null && villagerInventory.maxCapacity > 0 ? villagerInventory.maxCapacity : 8;
            int reservedOut = surplusSource.ReserveOutgoing(this, surplusType, maxCarry);
            if (reservedOut > 0)
            {
                _assignedStorage.ReserveIncoming(this, surplusType, reservedOut);
                _haulSource = surplusSource;
                _targetDeposit = _assignedStorage;
                _haulResourceType = surplusType;
                SyncCarriedVisual();
                MoveToPickupSource(_haulSource);
                return;
            }
        }
    }

    private void ReturnToWorkplaceAfterLogistics()
    {
        _isHaulJob = false;
        _haulSource = null;
        _targetDeposit = null;

        if (_assignedStorage != null && _assignedStorage.isActiveAndEnabled)
        {
            _haulerScanTimer = 0.35f;
            ApplyCarryCapacityForSkill(_gatheredSkill);
            SyncCarriedVisual();
            Vector3 standbyPos = GetBuildingApproachPoint(_assignedStorage.transform, buildingStopOffset + 0.6f);
            _agent.SetDestination(standbyPos);
            SetState(VillagerState.AssignedHaulerIdle, null);
            return;
        }

        if (_blacksmith != null && _blacksmith.IsWorkshopActive)
        {
            ApplyCarryCapacityForSkill(_gatheredSkill);
            SyncCarriedVisual();
            Vector3 smithPos = GetBuildingApproachPoint(_blacksmith.WorkshopTransform, buildingStopOffset);
            _agent.SetDestination(smithPos);
            SetState(VillagerState.WalkingToSmith, SkillType.Crafting);
            return;
        }

        ApplyCarryCapacityForSkill(_gatheredSkill);
        SyncCarriedVisual();
        SetState(VillagerState.Idle, null);
    }

    private void ReleaseLogisticsReservations()
    {
        if (LogisticsManager.Instance != null)
        {
            LogisticsManager.Instance.ReleaseAllReservationsFor(this);
        }

        if (_blacksmith != null)
        {
            _blacksmith.ReleaseIncomingInput(this);
        }

        if (_supplyTargetWorkshop != null)
        {
            _supplyTargetWorkshop.ReleaseIncomingInput(this);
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

        ReleaseLogisticsReservations();

        // Dedicated Storage Haulers immediately loop back to scan for Supply Demand & Collect Surplus!
        if (_assignedStorage != null && _assignedStorage.isActiveAndEnabled)
        {
            ReturnToWorkplaceAfterLogistics();
            return;
        }

        // Assigned workshop workers (Ore Smelter / Sawpit / Stonecutter / Blacksmith) return to resume production!
        if (_blacksmith != null && _blacksmith.IsWorkshopActive)
        {
            ReturnToWorkplaceAfterLogistics();
            return;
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

        if (depositedAmount > 0)
        {
            FloatingTextHUD.SpawnResource(transform.position, _gatheredResourceType, depositedAmount);
            if (villagerSkills != null && xpPerUnitDeposited > 0)
            {
                villagerSkills.AddXp(_gatheredSkill, xpPerUnitDeposited * depositedAmount);
            }
        }

        if (depositedAmount <= 0 && villagerInventory != null && villagerInventory.IsFull)
        {
            InventoryHUD.ShowStatusMessage("Storage full!");
            _targetNode = null;
            _targetDeposit = null;
            SetState(VillagerState.Idle, null);
            return;
        }

        // Remember the delivery building used for Wood so smart re-targeting clears outward from it.
        if (_gatheredResourceType == ResourceType.Wood && _targetDeposit != null && _targetDeposit.isActiveAndEnabled)
        {
            _lastWoodDeliveryNode = _targetDeposit;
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
            SetTargetNode(null);
            _targetDeposit = null;
            if (_gatheredResourceType == ResourceType.Wood && TryRetargetNextWoodTree())
            {
                return;
            }
            SetState(VillagerState.Idle, null);
        }
    }

    /// <summary>
    /// Smart auto-continue woodcutting: after felling a tree, automatically targets the next
    /// closest mature HarvestableTree scored primarily by distance to the active delivery building
    /// (Woodcutter camp / Woodpile / Storehouse) with a spread penalty for already-reserved trees.
    /// </summary>
    private bool TryRetargetNextWoodTree(float maxSearchRadius = 60f)
    {
        if (_agent == null || !_agent.isOnNavMesh || !IsAlive || _isMustered)
        {
            return false;
        }

        Vector3 deliveryAnchor = ResolveWoodDeliveryAnchor();
        float maxRadiusSq = maxSearchRadius * maxSearchRadius;

        HarvestableNode bestTree = null;
        float bestScore = float.MaxValue;

        List<HarvestableNode> woodNodes = HarvestableNode.ActiveWoodNodes;
        for (int i = woodNodes.Count - 1; i >= 0; i--)
        {
            HarvestableNode candidate = woodNodes[i];
            if (candidate == null)
            {
                woodNodes.RemoveAt(i);
                continue;
            }

            if (!candidate.isActiveAndEnabled || candidate.resourceType != ResourceType.Wood || !candidate.CanHarvest)
            {
                continue;
            }

            Vector3 cPos = candidate.transform.position;
            float distDeliverySq = (cPos - deliveryAnchor).sqrMagnitude;
            float distSelfSq = (cPos - transform.position).sqrMagnitude;
            if (distDeliverySq > maxRadiusSq && distSelfSq > maxRadiusSq)
            {
                continue;
            }

            float distDelivery = Mathf.Sqrt(distDeliverySq);
            float distSelf = Mathf.Sqrt(distSelfSq);
            int otherWorkers = candidate.GetReservedHarvesterCount(this);

            // Primary weight: distance to delivery building; small tie-breaker: distance from villager;
            // spread penalty: prefer unreserved trees so multiple woodcutters fan out cleanly.
            float score = distDelivery + (distSelf * 0.18f) + (otherWorkers * 12.0f);
            if (score < bestScore)
            {
                bestScore = score;
                bestTree = candidate;
            }
        }

        if (bestTree == null)
        {
            return false;
        }

        SetTargetNode(bestTree);
        _gatheredResourceType = ResourceType.Wood;
        _gatheredSkill = SkillType.Woodcutting;
        ApplyCarryCapacityForSkill(SkillType.Woodcutting);
        MoveToTargetNode();
        return true;
    }

    private Vector3 ResolveWoodDeliveryAnchor()
    {
        if (_lastWoodDeliveryNode != null && _lastWoodDeliveryNode.isActiveAndEnabled && _lastWoodDeliveryNode.Accepts(ResourceType.Wood))
        {
            return _lastWoodDeliveryNode.transform.position;
        }

        if (TryFindGatherDropoffFor(ResourceType.Wood, transform.position, out StorageNode nearestDrop))
        {
            _lastWoodDeliveryNode = nearestDrop;
            return nearestDrop.transform.position;
        }

        ResolveStockpile();
        if (woodpile != null)
        {
            return woodpile.position;
        }

        return transform.position;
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
        ReleaseLogisticsReservations();
        SetTargetNode(null);
        _repairTarget = null;
        _haulSource = null;
        _targetDeposit = null;
        _supplyTargetWorkshop = null;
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
        int totalCap = baseCap + techBonus;
        if (hasCartUpgrade)
        {
            totalCap *= 3;
        }

        villagerInventory.maxCapacity = Mathf.Max(1, totalCap);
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
        SetWorkingIndoors(newState == VillagerState.Smithing);
        if (newState == VillagerState.Garrisoned && _handcartVisual != null)
        {
            _handcartVisual.SetHandcartState(false, false, ResourceType.Wood);
        }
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

        if (villagerInventory == null || _isMustered || currentState == VillagerState.Garrisoned || _garrisonedTower != null)
        {
            if (carriedLog != null) carriedLog.SetActive(false);
            if (carriedOre != null) carriedOre.SetActive(false);
            if (_handcartVisual != null) _handcartVisual.SetHandcartState(false, false, ResourceType.Wood);
            return;
        }

        bool useHandcart = hasCartUpgrade;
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

        bool hasWood = villagerInventory.HasAmount(ResourceType.Wood, 1) || villagerInventory.HasAmount(ResourceType.Planks, 1);
        bool hasStone = villagerInventory.HasAmount(ResourceType.Stone, 1) || villagerInventory.HasAmount(ResourceType.CutStone, 1);
        bool hasIron = villagerInventory.HasAmount(ResourceType.Iron, 1) || villagerInventory.HasAmount(ResourceType.IronIngot, 1);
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

    private bool HasArrivedAtNode(HarvestableNode node)
    {
        if (HasArrived())
        {
            return true;
        }

        if (node == null || _agent == null || _agent.pathPending)
        {
            return false;
        }

        Collider col = node.GetComponent<Collider>();
        Vector3 nearest = col != null && col.enabled ? col.ClosestPoint(transform.position) : node.transform.position;
        Vector3 delta = transform.position - nearest;
        delta.y = 0f;

        float reachDist = 1.95f;
        if (delta.sqrMagnitude <= reachDist * reachDist)
        {
            bool slowed = !_agent.hasPath || _agent.velocity.sqrMagnitude < 0.35f || _agent.remainingDistance <= 1.35f;
            if (slowed)
            {
                return true;
            }
        }

        return false;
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
            SyncCitizenEquipment();
            ToolType weapon = equipment != null && equipment.weaponType != CitizenWeaponType.None
                ? equipment.ToToolType()
                : GetBestWeapon();
            EquipTool(weapon, false);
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
        SyncShieldVisual();

        int tierNum = combatStats != null ? (int)combatStats.CurrentMilitiaTier : 1;
        bool showTrim = mustered || committedBranch != MilitaryBranch.None;
        UnitTierVisualHook.Ensure(gameObject)?.ApplyTierVisual(tierNum, factionId, showTrim);
    }

    private float _nextRoadCheckTime;
    private RoadTier _currentRoadTier;

    public bool IsOnDirtRoad => _currentRoadTier != RoadTier.None;
    public RoadTier CurrentRoadTier => _currentRoadTier;
    public string HomeHouseId => assignedHouseId;

    public string GetHomeDisplayName()
    {
        if (string.IsNullOrEmpty(assignedHouseId))
        {
            return "Homeless";
        }

        HouseBuilding house = ImmigrationManager.FindHouseById(assignedHouseId);
        if (house == null)
        {
            return "Homeless";
        }

        LandmarkInfo lm = house.GetComponent<LandmarkInfo>();
        return lm != null && !string.IsNullOrEmpty(lm.DisplayName) ? lm.DisplayName : house.name;
    }

    private void HandleCombatStatsChanged()
    {
        SyncAgentMoveSpeed();
    }

    private void SyncAgentMoveSpeed()
    {
        if (_agent == null) return;
        float statMult = combatStats != null ? Mathf.Max(0.5f, combatStats.SpeedMultiplier) : 1f;
        float roadMult = DirtRoadSystem.GetRoadSpeedMultiplier(_currentRoadTier);
        float snowMult = (_currentRoadTier == RoadTier.None && WeatherManager.Instance != null)
            ? WeatherManager.Instance.OffRoadMoveSpeedMultiplier
            : 1f;
        _agent.speed = _baseAgentSpeed * statMult * roadMult * snowMult;
    }

    private void HandleDied(GameObject killer)
    {
        ReleaseReservedWeapon();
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
