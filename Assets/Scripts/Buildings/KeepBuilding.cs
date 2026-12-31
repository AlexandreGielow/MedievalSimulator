using System;
using UnityEngine;

/// <summary>
/// Central 3-tier upgradeable Town Hall / Keep centerpiece on the Campfire clearing:
/// Lv. 1 = Campfire (400 HP) -> Lv. 2 = Wooden Hall (900 HP) -> Lv. 3 = Stone Keep (1600 HP).
/// Acts as the village heart breach target for late-wave raiders and gates Victory/Defeat in GameStateManager.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Health))]
public class KeepBuilding : MonoBehaviour
{
    public static KeepBuilding Instance { get; private set; }

    [Header("References")]
    public int factionId = FactionUtility.Player1FactionId;
    public EntityLevel entityLevel;
    public Health health;

    [Header("Tier Configuration")]
    public int[] healthPerLevel = { 400, 900, 1600 };
    public int[] meleeArmorPerLevel = { 4, 6, 8 };
    public int[] pierceArmorPerLevel = { 6, 8, 12 };
    public GameObject[] tierVisuals;

    public static int CurrentKeepLevel => Instance != null && Instance.entityLevel != null ? Instance.entityLevel.level : 1;
    public int Level => entityLevel != null ? entityLevel.level : 1;
    public bool IsDestroyed => health != null && health.IsDead;

    public static event Action<KeepBuilding> OnKeepSpawned;
    public event Action<int> OnKeepLevelChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (health == null) health = GetComponent<Health>();
        if (health != null)
        {
            health.destroyOnDeath = false;
            health.enablePassiveRegen = true;
            health.regenPerSecond = 2f;
        }
        SyncFromLevel(healDelta: false);
    }

    private void Start()
    {
        // Only register as main village stockpile & seed starter resources for the real placed Keep (not placement ghosts).
        if (Instance != this) return;

        Inventory inv = GetComponent<Inventory>();
        if (inv != null)
        {
            VillageStockpile.SetMainInventory(inv);
            StarterResources.TrySeedIfNeeded(inv);
        }

        LandmarkInfo lm = GetComponent<LandmarkInfo>();
        if (lm != null && inv != null)
        {
            lm.landmarkInventory = inv;
            lm.stockpileInventory = inv;
        }

        OnKeepSpawned?.Invoke(this);
    }

    private void OnEnable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public string GetTierName()
    {
        switch (Level)
        {
            case 2: return "Wooden Hall";
            case 3: return "Stone Keep";
            default: return "Town Center";
        }
    }

    public void RestoreKeepState(int savedLevel, int savedHealth)
    {
        if (entityLevel != null)
        {
            entityLevel.level = Mathf.Clamp(savedLevel, 1, Mathf.Max(1, entityLevel.maxLevel));
        }
        SyncFromLevel(healDelta: false);
        if (health != null && savedHealth > 0)
        {
            health.RestoreHealth(savedHealth, health.maxHealth);
        }
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncFromLevel(healDelta: true);
        LandmarkInfo lm = GetComponent<LandmarkInfo>();
        if (lm != null) lm.displayName = GetTierName();

        // Promote all living militia of this faction to the new Age tier!
        RefreshFactionMilitiaStats(healDelta: true);

        string roman = VillagerCombatStats.GetRomanTier((MilitiaTier)Mathf.Clamp(newLevel, 1, 3));
        VillageToastHUD.Push(
            $"Age {roman} Reached!",
            $"{GetTierName()} built â€” Militia upgraded to Tier {roman}!",
            ToastCategory.Success,
            transform.position,
            duration: 9f);
        OnKeepLevelChanged?.Invoke(newLevel);
    }

    private void RefreshFactionMilitiaStats(bool healDelta)
    {
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive || v.factionId != factionId) continue;
            if (v.combatStats != null)
            {
                v.combatStats.RecalculateStats(healHealthDelta: healDelta);
                UnitTierVisualHook.Ensure(v.gameObject)?.ApplyTierVisual(
                    (int)v.combatStats.CurrentMilitiaTier,
                    v.factionId,
                    v.IsMustered || v.CommittedBranch != MilitaryBranch.None);
            }
        }
    }

    private void SyncFromLevel(bool healDelta)
    {
        int lvl = Level;
        int idx = Mathf.Clamp(lvl - 1, 0, Mathf.Max(0, healthPerLevel.Length - 1));

        if (health != null && healthPerLevel.Length > 0)
        {
            int mArm = meleeArmorPerLevel.Length > idx ? meleeArmorPerLevel[idx] : 4;
            int pArm = pierceArmorPerLevel.Length > idx ? pierceArmorPerLevel[idx] : 6;
            health.SetArmor(mArm, pArm);
            health.SetMaxHealth(healthPerLevel[idx], healDelta);
        }

        if (tierVisuals != null && tierVisuals.Length > 0)
        {
            int vIdx = Mathf.Clamp(lvl - 1, 0, tierVisuals.Length - 1);
            for (int i = 0; i < tierVisuals.Length; i++)
            {
                if (tierVisuals[i] != null) tierVisuals[i].SetActive(i == vIdx);
            }
        }
    }
}
