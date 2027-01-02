using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum DefenseType
{
    Wall,
    Gate,
    Tower
}

/// <summary>
/// Reusable defense & durability component for medieval fortifications
/// (Palisade Wall, Wooden Gate, Watchtower). Scales health and tower garrison
/// with EntityLevel and toggles gate doors + NavMeshObstacle carving cleanly.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class DefensiveStructure : MonoBehaviour
{
    [Header("References")]
    public int factionId = FactionUtility.Player1FactionId;
    public EntityLevel entityLevel;

    [Header("Defense Configuration")]
    public DefenseType defenseType = DefenseType.Wall;
    [Tooltip("0 = straight wall, 45 = 45-degree corner bend, 90 = 90-degree corner bend.")]
    public int wallCornerAngle = 0;
    [Tooltip("Distance from pivot (0,0,0) to each wall snap port for corner pieces.")]
    public float cornerArmLength = 2.0f;
    // Temp corner visual: Watchtower until dedicated corner FBX lands
    [Tooltip("Temp corner visual: uses Watchtower bastion mesh with deterministic 0/90/180/270 visual Y-rotation until dedicated corner FBX lands.")]
    public bool useTempWatchtowerVisual = false;
    public int[] healthPerLevel = new int[] { 100, 200, 350 };
    public int maxHealth = 100;
    public int currentHealth = 100;

    public bool IsWallCorner => defenseType == DefenseType.Wall && (wallCornerAngle == 45 || wallCornerAngle == 90);

    /// <summary>
    /// Returns local-space snap port positions and outward unit directions for modular wall/corner/tower assembly.
    /// Straight walls: -X and +X.
    /// 90-degree corners: -X and +Z.
    /// 45-degree corners: -X and (+cos45, 0, +sin45).
    /// </summary>
    public void GetSnapPortsLocal(Vector3 fallbackFootprint, out Vector3[] portPositions, out Vector3[] portOutwardDirs)
    {
        if (defenseType == DefenseType.Wall && wallCornerAngle == 90)
        {
            float arm = Mathf.Max(0.5f, cornerArmLength);
            portPositions = new[]
            {
                new Vector3(-arm, 0f, 0f),
                new Vector3(0f, 0f, arm)
            };
            portOutwardDirs = new[]
            {
                Vector3.left,
                Vector3.forward
            };
            return;
        }

        if (defenseType == DefenseType.Wall && wallCornerAngle == 45)
        {
            float arm = Mathf.Max(0.5f, cornerArmLength);
            const float invSqrt2 = 0.70710678f;
            Vector3 diagDir = new Vector3(invSqrt2, 0f, invSqrt2);
            portPositions = new[]
            {
                new Vector3(-arm, 0f, 0f),
                diagDir * arm
            };
            portOutwardDirs = new[]
            {
                Vector3.left,
                diagDir
            };
            return;
        }

        float halfW = Mathf.Max(0.25f, fallbackFootprint.x * 0.5f);
        float halfD = Mathf.Max(0.25f, fallbackFootprint.z * 0.5f);
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null)
        {
            halfW = Mathf.Max(0.25f, box.size.x * Mathf.Abs(transform.lossyScale.x) * 0.5f);
            halfD = Mathf.Max(0.25f, box.size.z * Mathf.Abs(transform.lossyScale.z) * 0.5f);
        }

        if (defenseType == DefenseType.Tower)
        {
            // Tuck tower snap ports slightly inward so the Watchtower embeds cleanly into wall lines/corners
            // with its stair/ladder accessible from inside the walls.
            float towerSnapW = Mathf.Max(0.45f, halfW - 0.50f);
            float towerSnapD = Mathf.Max(0.45f, halfD - 0.50f);
            portPositions = new[]
            {
                new Vector3( towerSnapW, 0f, 0f),
                new Vector3(-towerSnapW, 0f, 0f),
                new Vector3(0f, 0f,  towerSnapD),
                new Vector3(0f, 0f, -towerSnapD)
            };
            portOutwardDirs = new[]
            {
                Vector3.right,
                Vector3.left,
                Vector3.forward,
                Vector3.back
            };
            return;
        }

        // Tuck straight wall snap ports inward so adjacent masonry/palisade ends interlock seamlessly
        // with zero daylight gap (Stone Walls have tapered edges and need slightly tighter tuck than Palisades).
        float endTuck = IsStoneWall ? 0.22f : 0.15f;
        float straightSnapHalfW = defenseType == DefenseType.Wall
            ? Mathf.Max(0.25f, halfW - endTuck)
            : halfW;

        portPositions = new[]
        {
            new Vector3( straightSnapHalfW, 0f, 0f),
            new Vector3(-straightSnapHalfW, 0f, 0f)
        };
        portOutwardDirs = new[]
        {
            Vector3.right,
            Vector3.left
        };
    }

    [Header("Upgrade Visual Tiers (Lv. 1 / Lv. 2 / Lv. 3)")]
    public GameObject[] levelVisualTiers;

    public bool HasVisualTiers => levelVisualTiers != null && levelVisualTiers.Length > 0;

    [Header("Tower & Stone Wall Battlement Garrison")]
    public bool supportsWallBattlement = false;
    public int[] towerGarrisonPerLevel = new int[] { 2, 3, 4 };
    public int maxGarrison = 0;
    public Transform garrisonAnchor;
    public float towerBaseRange = 18f;
    public float towerRangeBonus = 5f;
    public List<RTSVillager> garrisonedUnits = new List<RTSVillager>();

    public bool IsStoneWall
    {
        get
        {
            if (supportsWallBattlement) return true;
            LandmarkInfo lm = GetComponent<LandmarkInfo>();
            if (lm != null && ((lm.buildingDefinitionName != null && lm.buildingDefinitionName.Contains("Stone Wall")) ||
                               (lm.displayName != null && lm.displayName.Contains("Stone Wall"))))
            {
                return true;
            }
            return gameObject.name.Contains("StoneWall") || gameObject.name.Contains("Stone Wall");
        }
    }

    public bool SupportsGarrison => defenseType == DefenseType.Tower || (defenseType == DefenseType.Wall && IsStoneWall);
    public bool NeedsRepair => currentHealth > 0 && currentHealth < maxHealth;

    public ResourceType GetRepairResourceType()
    {
        return IsStoneWall ? ResourceType.CutStone : ResourceType.Wood;
    }

    /// <summary>
    /// Consumes 1 unit of repair material (Wood for wooden defenses, CutStone or fallback Stone for Stone Walls)
    /// from village StorageNodes / Woodpile.
    /// </summary>
    public bool TryConsumeRepairMaterial()
    {
        ResourceType primary = GetRepairResourceType();
        if (TryTakeFromVillageStorage(primary, 1))
        {
            return true;
        }

        if (primary == ResourceType.CutStone && TryTakeFromVillageStorage(ResourceType.Stone, 1))
        {
            return true;
        }

        return false;
    }

    private static bool TryTakeFromVillageStorage(ResourceType type, int amount)
    {
        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int pass = 0; pass < 2; pass++)
            {
                StorageRole role = pass == 0 ? StorageRole.Deposit : StorageRole.ProducerBuffer;
                for (int i = 0; i < nodes.Count; i++)
                {
                    StorageNode n = nodes[i];
                    if (n == null || !n.isActiveAndEnabled || n.role != role || n.inventory == null) continue;
                    if (n.inventory.HasAmount(type, amount))
                    {
                        n.inventory.Remove(type, amount);
                        return true;
                    }
                }
            }
        }

        Inventory wpInv = VillageStockpile.ResolveMainInventory();
        if (wpInv != null && wpInv.HasAmount(type, amount))
        {
            wpInv.Remove(type, amount);
            return true;
        }

        return false;
    }

    [Header("Gate Controls")]
    public bool isOpen = false;
    public Transform gateLeft;
    public Transform gateRight;
    public NavMeshObstacle gateObstacle;
    [SerializeField] private float openDoorAngle = 82f;
    [SerializeField] private float doorSwingSpeed = 6f;

    private float _currentDoorAngle;
    private float _targetDoorAngle;
    private bool _initialized;

    public int GarrisonCount
    {
        get
        {
            PruneNullGarrison();
            return garrisonedUnits.Count;
        }
    }

    public event Action<int, int> OnHealthChanged;
    public event Action<bool> OnGateStateChanged;

    private void Awake()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        if (defenseType == DefenseType.Gate && gateObstacle == null)
        {
            gateObstacle = GetComponent<NavMeshObstacle>();
        }

        SyncStatsFromLevel(false);
        ApplyGateState(isOpen, true);
        _initialized = true;
    }

    private void Start()
    {
        ApplyTempCornerVisualRotation();
    }

    private void ApplyTempCornerVisualRotation()
    {
        // Temp corner visual: Watchtower until dedicated corner FBX lands
        if (!useTempWatchtowerVisual || !IsWallCorner) return;

        Transform visual = transform.Find("BuildingVisual");
        if (visual == null) return;

        // Deterministic 0/90/180/270 rotation from world XZ so adjacent corner bastions vary
        // identically across Single-Player, LAN Co-op, and F5/F9 save/load without shifting snap ports.
        int step = Mathf.Abs(Mathf.RoundToInt(transform.position.x * 73f + transform.position.z * 137f)) % 4;
        visual.localRotation = Quaternion.Euler(0f, step * 90f, 0f);
    }

    private void OnEnable()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }

        if (TechManager.Instance != null)
        {
            TechManager.Instance.OnTechUnlocked -= HandleTechUnlocked;
            TechManager.Instance.OnTechUnlocked += HandleTechUnlocked;
        }

        if (!_initialized)
        {
            SyncStatsFromLevel(false);
            ApplyGateState(isOpen, true);
            _initialized = true;
        }
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }

        if (TechManager.Instance != null)
        {
            TechManager.Instance.OnTechUnlocked -= HandleTechUnlocked;
        }
    }

    private void Update()
    {
        if (defenseType != DefenseType.Gate)
        {
            return;
        }

        if (Mathf.Abs(_currentDoorAngle - _targetDoorAngle) > 0.05f)
        {
            _currentDoorAngle = Mathf.Lerp(_currentDoorAngle, _targetDoorAngle, Time.deltaTime * doorSwingSpeed);
            if (Mathf.Abs(_currentDoorAngle - _targetDoorAngle) <= 0.1f)
            {
                _currentDoorAngle = _targetDoorAngle;
            }

            ApplyDoorRotations(_currentDoorAngle);
        }
    }

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || currentHealth <= 0)
        {
            return;
        }

        int next = Mathf.Max(0, currentHealth - amount);
        if (next != currentHealth)
        {
            currentHealth = next;
            OnHealthChanged?.Invoke(currentHealth, maxHealth);

            if (currentHealth <= 0)
            {
                UngarrisonAll();
                InventoryHUD.ShowStatusMessage($"{name} was breached!", 3f);
                Destroy(gameObject);
            }
        }
    }

    public void Repair(int amount)
    {
        if (amount <= 0 || currentHealth >= maxHealth)
        {
            return;
        }

        int next = Mathf.Min(maxHealth, currentHealth + amount);
        if (next != currentHealth)
        {
            currentHealth = next;
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }
    }

    public void ToggleGate()
    {
        if (defenseType != DefenseType.Gate)
        {
            return;
        }

        SetGateOpen(!isOpen, false);
    }

    public void SetGateOpen(bool open, bool immediate = false)
    {
        if (defenseType != DefenseType.Gate)
        {
            return;
        }

        isOpen = open;
        ApplyGateState(isOpen, immediate);
        if (!immediate)
        {
            VillageAudioManager.PlaySfx(VillageSfx.GateCreak, transform.position, 0.85f);
        }
        OnGateStateChanged?.Invoke(isOpen);
    }

    public void RestoreDefenseState(int savedHealth, bool savedIsOpen)
    {
        SyncStatsFromLevel(false);
        currentHealth = savedHealth >= 0 ? Mathf.Clamp(savedHealth, 0, maxHealth) : maxHealth;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        if (defenseType == DefenseType.Gate)
        {
            SetGateOpen(savedIsOpen, true);
        }
    }

    public bool HasOpenGarrisonSlot()
    {
        if (!SupportsGarrison)
        {
            return false;
        }

        PruneNullGarrison();
        return garrisonedUnits.Count < maxGarrison;
    }

    public bool TryGarrisonUnit(RTSVillager villager, out Vector3 slotWorldPos)
    {
        slotWorldPos = GetGarrisonPlatformCenter();
        if (!SupportsGarrison || villager == null || !villager.IsAlive)
        {
            return false;
        }

        PruneNullGarrison();
        int idx = garrisonedUnits.IndexOf(villager);
        if (idx < 0)
        {
            if (garrisonedUnits.Count >= maxGarrison)
            {
                return false;
            }
            garrisonedUnits.Add(villager);
            idx = garrisonedUnits.Count - 1;
        }

        slotWorldPos = GetGarrisonSlotPosition(idx);
        return true;
    }

    public void UngarrisonUnit(RTSVillager villager)
    {
        if (villager != null)
        {
            garrisonedUnits.Remove(villager);
        }
    }

    public void UngarrisonAll()
    {
        PruneNullGarrison();
        for (int i = garrisonedUnits.Count - 1; i >= 0; i--)
        {
            RTSVillager v = garrisonedUnits[i];
            if (v != null)
            {
                v.ExitGarrisonToBase(this);
            }
        }
        garrisonedUnits.Clear();
    }

    public float GetEffectiveTowerRange(float unitBaseRange)
    {
        int lvl = entityLevel != null ? Mathf.Max(1, entityLevel.level) : 1;
        // Garrisoned archers atop Watchtowers / battlements gain +20% range (+2m per tower level).
        float scaledRange = unitBaseRange * 1.20f + (lvl - 1) * 2.0f;
        float minTowerRange = towerBaseRange * 1.20f + (lvl - 1) * 2.0f;
        return Mathf.Max(minTowerRange, scaledRange);
    }

    public string GetGarrisonedNamesLabel()
    {
        PruneNullGarrison();
        if (garrisonedUnits.Count == 0) return "None";
        System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
        for (int i = 0; i < garrisonedUnits.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(garrisonedUnits[i].name);
        }
        return sb.ToString();
    }

    public Vector3 GetGarrisonPlatformCenter()
    {
        if (garrisonAnchor != null)
        {
            return garrisonAnchor.position;
        }
        float defaultHeight = defenseType == DefenseType.Tower ? 3.38f : 2.45f;
        return transform.position + Vector3.up * defaultHeight;
    }

    private Vector3 GetGarrisonSlotPosition(int index)
    {
        Vector3 center = GetGarrisonPlatformCenter();
        if (defenseType != DefenseType.Tower)
        {
            return center;
        }

        // Place archers at the 4 open railing midpoints (clear of the 4 corner roof support posts!).
        Vector3[] offsets =
        {
            new Vector3( 0.00f, 0f,  0.42f),
            new Vector3( 0.00f, 0f, -0.42f),
            new Vector3(-0.42f, 0f,  0.00f),
            new Vector3( 0.42f, 0f,  0.00f)
        };
        Vector3 localOff = offsets[Mathf.Abs(index) % offsets.Length];
        return center + transform.rotation * localOff;
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncStatsFromLevel(true);
    }

    private void HandleTechUnlocked(TechDefinition tech)
    {
        if (tech != null && tech.wallHpBonus > 0.001f)
        {
            SyncStatsFromLevel(true);
        }
    }

    private void SyncStatsFromLevel(bool addHealthDelta)
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        int prevMax = maxHealth;
        float wallMult = TechManager.Instance != null ? TechManager.Instance.GetWallHpMultiplier() : 1f;
        int newMax = Mathf.Max(1, Mathf.RoundToInt(GetHealthForLevel(lvl) * wallMult));

        maxHealth = newMax;
        if (addHealthDelta && newMax > prevMax)
        {
            currentHealth = Mathf.Clamp(currentHealth + (newMax - prevMax), 0, maxHealth);
        }
        else if (!_initialized)
        {
            currentHealth = maxHealth;
        }
        else
        {
            currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);
        }

        if (defenseType == DefenseType.Tower)
        {
            maxGarrison = GetGarrisonForLevel(lvl);
        }
        else if (IsStoneWall)
        {
            maxGarrison = 1;
        }
        else
        {
            maxGarrison = 0;
        }

        SyncVisualTier(lvl);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    private void SyncVisualTier(int level)
    {
        if (levelVisualTiers == null || levelVisualTiers.Length == 0)
        {
            return;
        }

        int activeIdx = Mathf.Clamp(level - 1, 0, levelVisualTiers.Length - 1);
        for (int i = 0; i < levelVisualTiers.Length; i++)
        {
            if (levelVisualTiers[i] != null)
            {
                levelVisualTiers[i].SetActive(i == activeIdx);
            }
        }
    }

    private int GetHealthForLevel(int level)
    {
        if (healthPerLevel != null && healthPerLevel.Length > 0)
        {
            int idx = Mathf.Clamp(level - 1, 0, healthPerLevel.Length - 1);
            return Mathf.Max(1, healthPerLevel[idx]);
        }

        return level * 100;
    }

    private int GetGarrisonForLevel(int level)
    {
        if (towerGarrisonPerLevel != null && towerGarrisonPerLevel.Length > 0)
        {
            int idx = Mathf.Clamp(level - 1, 0, towerGarrisonPerLevel.Length - 1);
            return Mathf.Max(1, towerGarrisonPerLevel[idx]);
        }

        return Mathf.Max(1, level + 1);
    }

    private void ApplyGateState(bool open, bool immediate)
    {
        if (defenseType != DefenseType.Gate)
        {
            return;
        }

        if (gateObstacle != null)
        {
            gateObstacle.carving = !open;
            gateObstacle.enabled = !open;
        }

        _targetDoorAngle = open ? openDoorAngle : 0f;
        if (immediate)
        {
            _currentDoorAngle = _targetDoorAngle;
            ApplyDoorRotations(_currentDoorAngle);
        }
    }

    private void ApplyDoorRotations(float angle)
    {
        if (gateLeft != null)
        {
            gateLeft.localRotation = Quaternion.Euler(0f, -angle, 0f);
        }

        if (gateRight != null)
        {
            gateRight.localRotation = Quaternion.Euler(0f, angle, 0f);
        }
    }

    private void PruneNullGarrison()
    {
        for (int i = garrisonedUnits.Count - 1; i >= 0; i--)
        {
            if (garrisonedUnits[i] == null)
            {
                garrisonedUnits.RemoveAt(i);
            }
        }
    }
}
