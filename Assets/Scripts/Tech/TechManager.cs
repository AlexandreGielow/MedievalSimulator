using System;
using System.Collections.Generic;
using UnityEngine;

public enum TechState
{
    Locked,
    Available,
    Researching,
    Unlocked
}

/// <summary>
/// Central technology progression manager on [Systems]/GameManager.
/// Tracks unlocked tech IDs, active research progress tied to TimeManager
/// (accelerated by Scholars stationed at Research Halls), and exposes clean
/// modifier getters for gathering, carrying, combat damage, and wall HP.
/// </summary>
public class TechManager : MonoBehaviour
{
    public static TechManager Instance { get; private set; }

    [Header("Registered Technologies")]
    public List<TechDefinition> allTechs = new List<TechDefinition>();

    [Header("References")]
    public Inventory stockpileInventory;

    [Header("Research Settings")]
    [Range(0f, 1f)] public float cancelRefundFraction = 1.0f;

    [Header("Runtime State")]
    [SerializeField] private TechDefinition activeTech;
    [SerializeField] private float researchProgress;

    private readonly HashSet<string> _unlockedTechIds = new HashSet<string>();
    private readonly Dictionary<string, TechDefinition> _techById = new Dictionary<string, TechDefinition>();

    public TechDefinition ActiveTech => activeTech;
    public float ResearchProgress => researchProgress;
    public float NormalizedProgress => activeTech != null && activeTech.EffectiveResearchSeconds > 0.01f
        ? Mathf.Clamp01(researchProgress / activeTech.EffectiveResearchSeconds)
        : 0f;
    public float RemainingResearchSeconds
    {
        get
        {
            if (activeTech == null) return 0f;
            float speed = Mathf.Max(0.1f, GetResearchSpeedMultiplier());
            return Mathf.Max(0f, (activeTech.EffectiveResearchSeconds - researchProgress) / speed);
        }
    }

    public string GetFormattedRemainingTime()
    {
        int totalSec = Mathf.CeilToInt(RemainingResearchSeconds);
        int mins = totalSec / 60;
        int secs = totalSec % 60;
        return $"{mins:00}:{secs:00}";
    }
    public int UnlockedCount => _unlockedTechIds.Count;
    public bool HasResearchHall
    {
        get
        {
            for (int i = ResearchHallBuilding.ActiveHalls.Count - 1; i >= 0; i--)
            {
                if (ResearchHallBuilding.ActiveHalls[i] == null) ResearchHallBuilding.ActiveHalls.RemoveAt(i);
            }
            if (ResearchHallBuilding.ActiveHalls.Count > 0) return true;
            ResearchHallBuilding any = FindAnyObjectByType<ResearchHallBuilding>();
            return any != null && any.isActiveAndEnabled;
        }
    }

    public event Action<TechDefinition> OnTechUnlocked;
    public event Action OnTechStateChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        RebuildLookup();
        ResolveReferences();
    }

    private void Start()
    {
        RebuildLookup();
        ResolveReferences();
#if UNITY_EDITOR
        UnlockAllTechsForEditor();
#endif
    }

#if UNITY_EDITOR
    private void UnlockAllTechsForEditor()
    {
        if (allTechs == null || allTechs.Count == 0) return;

        bool changed = false;
        for (int i = 0; i < allTechs.Count; i++)
        {
            TechDefinition td = allTechs[i];
            if (td != null && !string.IsNullOrEmpty(td.techId) && _unlockedTechIds.Add(td.techId))
            {
                changed = true;
            }
        }

        if (changed)
        {
            activeTech = null;
            researchProgress = 0f;
            OnTechStateChanged?.Invoke();
        }
    }
#endif

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (activeTech == null)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float speedMult = GetResearchSpeedMultiplier();
        researchProgress += Time.deltaTime * timeMult * speedMult;

        if (researchProgress >= Mathf.Max(0.1f, activeTech.EffectiveResearchSeconds))
        {
            CompleteActiveResearch();
        }
    }

    public float GetResearchSpeedMultiplier()
    {
        // 1.0x with 0-1 scholar, +20% per additional scholar across active Research Halls.
        int scholars = GetTotalActiveScholars();
        float mult = 1.0f + Mathf.Max(0, scholars - 1) * 0.20f;
        return Mathf.Clamp(mult, 1.0f, 5.0f);
    }

    /// <summary>
    /// Cancels the currently active technology research and refunds the configured fraction of its costs.
    /// </summary>
    public bool CancelActiveResearch(float refundFractionOverride = -1f)
    {
        if (activeTech == null)
        {
            return false;
        }

        TechDefinition canceled = activeTech;
        float refund = refundFractionOverride >= 0f
            ? Mathf.Clamp01(refundFractionOverride)
            : Mathf.Clamp01(cancelRefundFraction);

        activeTech = null;
        researchProgress = 0f;

        Inventory inv = VillageStockpile.ResolveMainInventory(stockpileInventory);
        if (inv != null && refund > 0.001f)
        {
            GamePacingProfile pacing = GamePacingProfile.Active;
            int w = Mathf.FloorToInt(pacing.ScaleResearchCost(canceled.woodCost) * refund);
            int s = Mathf.FloorToInt(pacing.ScaleResearchCost(canceled.stoneCost) * refund);
            int i = Mathf.FloorToInt(pacing.ScaleResearchCost(canceled.ironCost) * refund);
            int f = Mathf.FloorToInt(pacing.ScaleResearchCost(canceled.foodCost) * refund);
            int g = Mathf.FloorToInt(pacing.ScaleResearchCost(canceled.goldCost) * refund);

            if (w > 0) inv.Add(ResourceType.Wood, w);
            if (s > 0) inv.Add(ResourceType.Stone, s);
            if (i > 0) inv.Add(ResourceType.Iron, i);
            if (f > 0) inv.Add(ResourceType.Food, f);
            if (g > 0) inv.Add(ResourceType.Gold, g);
        }

        int pct = Mathf.RoundToInt(refund * 100f);
        InventoryHUD.ShowStatusMessage($"Canceled {canceled.displayName} ({pct}% refunded).", 2.4f);
        OnTechStateChanged?.Invoke();
        return true;
    }

    public int GetTotalActiveScholars()
    {
        int total = 0;
        for (int i = 0; i < ResearchHallBuilding.ActiveHalls.Count; i++)
        {
            ResearchHallBuilding hall = ResearchHallBuilding.ActiveHalls[i];
            if (hall != null)
            {
                total += hall.ActiveScholarCount;
            }
        }
        return total;
    }

    public float GetTradeAndTaxBonusMultiplier()
    {
        float bonus = 0f;
        for (int i = 0; i < allTechs.Count; i++)
        {
            TechDefinition td = allTechs[i];
            if (td != null && IsTechUnlocked(td.techId)) bonus += td.tradeAndTaxBonus;
        }
        return 1f + bonus;
    }

    public bool StartResearchById(string techId)
    {
        if (string.IsNullOrEmpty(techId)) return false;
        if (_techById.Count == 0) RebuildLookup();
        if (_techById.TryGetValue(techId, out TechDefinition tech) && tech != null)
        {
            return StartResearch(tech);
        }
        return false;
    }

    public bool IsTechUnlocked(string techId)
    {
        return !string.IsNullOrEmpty(techId) && _unlockedTechIds.Contains(techId);
    }

    public bool IsTechUnlocked(TechDefinition tech)
    {
        return tech != null && IsTechUnlocked(tech.techId);
    }

    /// <summary>
    /// Single source of truth for optional tech locks on buildings, upgrades, and tool tiers.
    /// Returns true if requiredTechId is null/empty or already unlocked.
    /// </summary>
    public bool IsRequirementMet(string requiredTechId)
    {
        if (string.IsNullOrEmpty(requiredTechId))
        {
            return true;
        }

        return _unlockedTechIds.Contains(requiredTechId);
    }

    /// <summary>
    /// Resolves a human-readable technology name (e.g., "Stone Masonry") from its techId for UI tooltips.
    /// </summary>
    public string GetRequirementDisplayName(string requiredTechId)
    {
        if (string.IsNullOrEmpty(requiredTechId))
        {
            return string.Empty;
        }

        if (_techById.Count == 0 && allTechs != null && allTechs.Count > 0)
        {
            RebuildLookup();
        }

        if (_techById.TryGetValue(requiredTechId, out TechDefinition tech) && tech != null && !string.IsNullOrEmpty(tech.displayName))
        {
            return tech.displayName;
        }

        return FormatTechIdFallback(requiredTechId);
    }

    public static bool CheckRequirement(string requiredTechId)
    {
        if (string.IsNullOrEmpty(requiredTechId))
        {
            return true;
        }

        return Instance != null && Instance.IsRequirementMet(requiredTechId);
    }

    public static string FormatRequirementName(string requiredTechId)
    {
        if (string.IsNullOrEmpty(requiredTechId))
        {
            return string.Empty;
        }

        if (Instance != null)
        {
            return Instance.GetRequirementDisplayName(requiredTechId);
        }

        return FormatTechIdFallback(requiredTechId);
    }

    private static string FormatTechIdFallback(string techId)
    {
        string[] parts = techId.Split('_');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0)
            {
                parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
            }
        }
        return string.Join(" ", parts);
    }

    public bool IsKeepLevelMet(TechDefinition tech)
    {
        if (tech == null) return false;
        return KeepBuilding.CurrentKeepLevel >= Mathf.Clamp(tech.requiredKeepLevel, 1, 3);
    }

    public bool ArePrerequisitesMet(TechDefinition tech)
    {
        if (tech == null) return false;
        if (!IsKeepLevelMet(tech)) return false;
        if (tech.prerequisites == null || tech.prerequisites.Length == 0) return true;

        for (int i = 0; i < tech.prerequisites.Length; i++)
        {
            TechDefinition prereq = tech.prerequisites[i];
            if (prereq != null && !IsTechUnlocked(prereq.techId))
            {
                return false;
            }
        }

        return true;
    }

    public TechState GetTechState(TechDefinition tech)
    {
        if (tech == null) return TechState.Locked;
        if (IsTechUnlocked(tech.techId)) return TechState.Unlocked;
        if (activeTech == tech) return TechState.Researching;
        if (!ArePrerequisitesMet(tech)) return TechState.Locked;
        return TechState.Available;
    }

    public bool CanStartResearch(TechDefinition tech, out string reason)
    {
        reason = string.Empty;
        ResolveReferences();

        if (tech == null)
        {
            reason = "Invalid technology.";
            return false;
        }

        if (!HasResearchHall)
        {
            reason = "Build a Research Hall first!";
            return false;
        }

        if (IsTechUnlocked(tech.techId))
        {
            reason = "Already researched.";
            return false;
        }

        if (activeTech != null)
        {
            reason = $"Already researching {activeTech.displayName}.";
            return false;
        }

        if (!IsKeepLevelMet(tech))
        {
            reason = $"Requires Keep Lv. {tech.requiredKeepLevel} ({tech.GetAgeLabel()})!";
            return false;
        }

        if (!ArePrerequisitesMet(tech))
        {
            reason = "Prerequisites not met.";
            return false;
        }

        if (!tech.CanAfford(stockpileInventory, VillageFoodManager.Instance))
        {
            reason = $"Need {tech.GetCostLabel()}";
            return false;
        }

        return true;
    }

    public bool StartResearch(TechDefinition tech)
    {
        if (!CanStartResearch(tech, out string reason))
        {
            if (!string.IsNullOrEmpty(reason))
            {
                InventoryHUD.ShowStatusMessage(reason, 2.2f);
            }
            return false;
        }

        if (!tech.ConsumeCost(stockpileInventory, VillageFoodManager.Instance))
        {
            return false;
        }

        activeTech = tech;
        researchProgress = 0f;
        InventoryHUD.ShowStatusMessage($"Researching: {tech.displayName}...", 2.4f);
        OnTechStateChanged?.Invoke();
        return true;
    }

    public void CancelActiveResearch(bool refund = true)
    {
        if (activeTech == null) return;

        ResolveReferences();
        string cancelledName = activeTech.displayName;
        if (refund)
        {
            activeTech.RefundCost(stockpileInventory);
        }

        activeTech = null;
        researchProgress = 0f;
        InventoryHUD.ShowStatusMessage($"Cancelled {cancelledName} (resources refunded)", 2.2f);
        OnTechStateChanged?.Invoke();
    }

    // ---- Decoupled Gameplay Modifier Getters ----

    public float GetGatherMultiplier(ResourceType resourceType)
    {
        float bonus = 0f;
        foreach (string id in _unlockedTechIds)
        {
            if (!_techById.TryGetValue(id, out TechDefinition tech) || tech == null) continue;
            bonus += tech.gatherSpeedBonus;
            switch (resourceType)
            {
                case ResourceType.Wood:
                    bonus += tech.woodGatherSpeedBonus;
                    break;
                case ResourceType.Stone:
                case ResourceType.Iron:
                    bonus += tech.miningGatherSpeedBonus;
                    break;
                case ResourceType.Food:
                    bonus += tech.foodGatherSpeedBonus;
                    break;
            }
        }

        return 1f + Mathf.Max(0f, bonus);
    }

    public int GetCarryCapacityBonus()
    {
        int bonus = 0;
        foreach (string id in _unlockedTechIds)
        {
            if (_techById.TryGetValue(id, out TechDefinition tech) && tech != null)
            {
                bonus += tech.carryCapacityBonus;
            }
        }

        return Mathf.Max(0, bonus);
    }

    public float GetDamageMultiplier(SkillType skill)
    {
        float bonus = 0f;
        bool isRanged = skill == SkillType.Archery;

        foreach (string id in _unlockedTechIds)
        {
            if (!_techById.TryGetValue(id, out TechDefinition tech) || tech == null) continue;
            bonus += isRanged ? tech.rangedDamageBonus : tech.meleeDamageBonus;
        }

        return 1f + Mathf.Max(0f, bonus);
    }

    public float GetWallHpMultiplier()
    {
        float bonus = 0f;
        foreach (string id in _unlockedTechIds)
        {
            if (_techById.TryGetValue(id, out TechDefinition tech) && tech != null)
            {
                bonus += tech.wallHpBonus;
            }
        }

        return 1f + Mathf.Max(0f, bonus);
    }

    public bool IsBuildingUnlocked(string buildingId)
    {
        if (string.IsNullOrEmpty(buildingId)) return true;

        // If any tech explicitly lists this building as its unlock target, require that tech.
        bool gatedByAnyTech = false;
        for (int i = 0; i < allTechs.Count; i++)
        {
            TechDefinition tech = allTechs[i];
            if (tech != null && string.Equals(tech.unlocksBuildingId, buildingId, StringComparison.OrdinalIgnoreCase))
            {
                gatedByAnyTech = true;
                if (IsTechUnlocked(tech.techId))
                {
                    return true;
                }
            }
        }

        return !gatedByAnyTech;
    }

    // ---- Save / Load API ----

    public List<string> GetUnlockedTechIdsCopy()
    {
        return new List<string>(_unlockedTechIds);
    }

    public void RestoreTechState(List<string> savedUnlockedIds, string savedActiveTechId, float savedProgress)
    {
        RebuildLookup();
        _unlockedTechIds.Clear();

        if (savedUnlockedIds != null)
        {
            for (int i = 0; i < savedUnlockedIds.Count; i++)
            {
                string id = savedUnlockedIds[i];
                if (!string.IsNullOrEmpty(id))
                {
                    _unlockedTechIds.Add(id);
                }
            }
        }

        activeTech = null;
        researchProgress = 0f;

        if (!string.IsNullOrEmpty(savedActiveTechId) &&
            !_unlockedTechIds.Contains(savedActiveTechId) &&
            _techById.TryGetValue(savedActiveTechId, out TechDefinition restoredActive))
        {
            activeTech = restoredActive;
            researchProgress = Mathf.Clamp(savedProgress, 0f, Mathf.Max(0.1f, activeTech.researchSeconds));
        }

        // Notify listeners for every restored tech so villagers, walls, and tools immediately reflect unlocked bonuses.
        foreach (string id in _unlockedTechIds)
        {
            if (_techById.TryGetValue(id, out TechDefinition unlockedTech) && unlockedTech != null)
            {
                OnTechUnlocked?.Invoke(unlockedTech);
            }
        }

        OnTechStateChanged?.Invoke();
        Debug.Log($"[TechManager] Restored {_unlockedTechIds.Count} unlocked tech(s) from save.");
    }

    private void CompleteActiveResearch()
    {
        TechDefinition completed = activeTech;
        activeTech = null;
        researchProgress = 0f;

        if (completed == null) return;

        if (!string.IsNullOrEmpty(completed.techId))
        {
            _unlockedTechIds.Add(completed.techId);
            _techById[completed.techId] = completed;
        }

        InventoryHUD.ShowStatusMessage($"Research Complete: {completed.displayName} ({completed.GetBonusSummary()})!", 4.0f);
        OnTechUnlocked?.Invoke(completed);
        OnTechStateChanged?.Invoke();
    }

    private void RebuildLookup()
    {
        _techById.Clear();
        if (allTechs == null) return;

        for (int i = 0; i < allTechs.Count; i++)
        {
            TechDefinition tech = allTechs[i];
            if (tech != null && !string.IsNullOrEmpty(tech.techId))
            {
                _techById[tech.techId] = tech;
            }
        }
    }

    private void ResolveReferences()
    {
        if (stockpileInventory == null)
        {
            stockpileInventory = VillageStockpile.ResolveMainInventory();
        }
    }
}
