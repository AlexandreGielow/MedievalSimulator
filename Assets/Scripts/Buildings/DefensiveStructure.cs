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
    public EntityLevel entityLevel;

    [Header("Defense Configuration")]
    public DefenseType defenseType = DefenseType.Wall;
    public int[] healthPerLevel = new int[] { 100, 200, 350 };
    public int maxHealth = 100;
    public int currentHealth = 100;

    [Header("Tower Garrison")]
    public int[] towerGarrisonPerLevel = new int[] { 2, 3, 4 };
    public int maxGarrison = 0;
    public Transform garrisonAnchor;
    public List<RTSVillager> garrisonedUnits = new List<RTSVillager>();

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
        if (defenseType != DefenseType.Tower)
        {
            return false;
        }

        PruneNullGarrison();
        return garrisonedUnits.Count < maxGarrison;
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
        else
        {
            maxGarrison = 0;
        }

        OnHealthChanged?.Invoke(currentHealth, maxHealth);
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
