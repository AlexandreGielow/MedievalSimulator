using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Military training component attached to Barracks, Archery Range, and Stable.
/// Scales maxTrainees and XP gain with EntityLevel and assigns villagers to neat standing spots.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class MilitaryTrainingBuilding : MonoBehaviour
{
    [Header("References")]
    public EntityLevel entityLevel;

    [Header("Training Configuration")]
    public SkillType trainedSkill = SkillType.Combat;
    public ToolType trainingTool = ToolType.Sword;
    public bool requiresWeaponToCommit = true;
    [Tooltip("Archery Range only: when true, new recruits commit as Crossbowman (1 Crossbow) instead of Archer (1 Bow).")]
    public bool trainCrossbowman = false;
    [Tooltip("Barracks only: when true, new recruits commit as Spearman (1 Spear) instead of Swordsman (1 Sword).")]
    public bool trainSpearman = false;
    [Header("Treasury Gold Costs")]
    [Min(0)] public int commitGoldCost = 0;
    [Min(0)] public int crossbowGoldCost = 2;
    [Min(0)] public int mountGoldCost = 2;
    public int maxTrainees = 2;
    public float xpPerCycle = 15f;
    public float cycleDuration = 4f;

    public bool IsStable => trainedSkill == SkillType.Riding;
    public bool IsArcheryRange => trainedSkill == SkillType.Archery;
    public bool IsBarracks => trainedSkill == SkillType.Combat;

    [Header("Trainee Slots")]
    public Transform[] trainingSpots;
    public List<RTSVillager> activeTrainees = new List<RTSVillager>();

    private readonly Dictionary<RTSVillager, int> _spotAssignments = new Dictionary<RTSVillager, int>();

    public int ActiveTraineeCount
    {
        get
        {
            PruneNullTrainees();
            return activeTrainees.Count;
        }
    }

    private void Awake()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        SyncCapacityFromLevel();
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

        SyncCapacityFromLevel();
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    public bool HasOpenSlot()
    {
        SyncCapacityFromLevel();
        PruneNullTrainees();
        return activeTrainees.Count < maxTrainees;
    }

    public bool TryRegisterTrainee(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 2.5f;
        lookTarget = transform.position;

        if (villager == null)
        {
            return false;
        }

        SyncCapacityFromLevel();
        PruneNullTrainees();

        if (!activeTrainees.Contains(villager))
        {
            if (activeTrainees.Count >= maxTrainees)
            {
                return false;
            }

            activeTrainees.Add(villager);
        }

        int spotIndex = AssignSpotIndex(villager);
        if (trainingSpots != null && spotIndex >= 0 && spotIndex < trainingSpots.Length && trainingSpots[spotIndex] != null)
        {
            Transform spot = trainingSpots[spotIndex];
            standPosition = spot.position;
            lookTarget = spot.position + spot.forward * 3f;
        }
        else
        {
            float angle = (Mathf.PI * 2f / Mathf.Max(1, maxTrainees)) * Mathf.Max(0, spotIndex);
            standPosition = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.8f;
            lookTarget = transform.position;
        }

        return true;
    }

    public void UnregisterTrainee(RTSVillager villager)
    {
        if (villager == null)
        {
            return;
        }

        activeTrainees.Remove(villager);
        _spotAssignments.Remove(villager);
    }

    public bool SetTrainCrossbowman(bool enable)
    {
        if (!IsArcheryRange) return false;

        if (enable && !TechManager.CheckRequirement(BlacksmithProduction.CrossbowsTechId))
        {
            string reqName = TechManager.FormatRequirementName(BlacksmithProduction.CrossbowsTechId);
            InventoryHUD.ShowStatusMessage($"Requires {reqName} technology to train Crossbowmen!", 2.8f);
            return false;
        }

        trainCrossbowman = enable;
        trainingTool = enable ? ToolType.Crossbow : ToolType.Bow;
        return true;
    }

    public MilitaryBranch GetMilitaryBranch()
    {
        switch (trainedSkill)
        {
            case SkillType.Archery:
                return trainCrossbowman ? MilitaryBranch.Crossbowman : MilitaryBranch.Archer;
            case SkillType.Riding:
                return MilitaryBranch.Spearman;
            default:
                return trainSpearman ? MilitaryBranch.Spearman : MilitaryBranch.Swordsman;
        }
    }

    public void SetTrainSpearman(bool enable)
    {
        if (!IsBarracks) return;
        trainSpearman = enable;
        trainingTool = enable ? ToolType.Spear : ToolType.Sword;
    }

    public ResourceType GetRequiredWeapon()
    {
        switch (trainedSkill)
        {
            case SkillType.Archery:
                return trainCrossbowman ? ResourceType.Crossbow : ResourceType.Bow;
            case SkillType.Riding:
                return ResourceType.Spear;
            default:
                return trainSpearman ? ResourceType.Spear : ResourceType.Sword;
        }
    }

    public ToolType GetBranchWeaponTool()
    {
        switch (trainedSkill)
        {
            case SkillType.Archery:
                return trainCrossbowman ? ToolType.Crossbow : ToolType.Bow;
            case SkillType.Riding:
                return ToolType.Spear;
            default:
                return trainSpearman ? ToolType.Spear : ToolType.Sword;
        }
    }

    public bool CanAcceptBranch(MilitaryBranch currentBranch)
    {
        if (currentBranch == MilitaryBranch.None)
        {
            return true;
        }

        if (IsStable)
        {
            // Hybrid Cavalry: any weapon branch can mount up and train Riding at the Stable.
            return true;
        }

        if (IsArcheryRange)
        {
            return currentBranch == MilitaryBranch.Archer || currentBranch == MilitaryBranch.Crossbowman;
        }

        // Barracks trains melee combat for Swordsmen and Spearmen without changing their weapon branch.
        return currentBranch == MilitaryBranch.Swordsman || currentBranch == MilitaryBranch.Spearman;
    }

    public int GetRequiredGoldToCommit()
    {
        if (IsStable) return Mathf.Max(0, mountGoldCost);
        if (IsArcheryRange && trainCrossbowman) return Mathf.Max(0, crossbowGoldCost);
        return Mathf.Max(0, commitGoldCost);
    }

    public static int GetTreasuryGoldCount()
    {
        GameObject wp = GameObject.Find("Woodpile");
        Inventory inv = wp != null ? wp.GetComponent<Inventory>() : null;
        return inv != null ? inv.GetAmount(ResourceType.Gold) : 0;
    }

    public static bool HasTreasuryGold(int amount)
    {
        return amount <= 0 || GetTreasuryGoldCount() >= amount;
    }

    public static bool TryConsumeTreasuryGold(int amount)
    {
        if (amount <= 0) return true;
        GameObject wp = GameObject.Find("Woodpile");
        Inventory inv = wp != null ? wp.GetComponent<Inventory>() : null;
        if (inv == null || !inv.HasAmount(ResourceType.Gold, amount))
        {
            return false;
        }

        return inv.Remove(ResourceType.Gold, amount) >= amount;
    }

    public bool TryConsumeRequiredWeapon()
    {
        if (!requiresWeaponToCommit)
        {
            return true;
        }

        return BlacksmithProduction.TryConsumeVillageWeapon(GetRequiredWeapon());
    }

    /// <summary>
    /// For uncommitted villagers sent to the Stable: arms them with a Spear (Spearman) or Sword (Swordsman)
    /// while mounting them up.
    /// </summary>
    public bool TryConsumeStableStarterWeapon(out MilitaryBranch grantedBranch, out ResourceType consumedWeapon)
    {
        grantedBranch = MilitaryBranch.Spearman;
        consumedWeapon = ResourceType.Spear;

        if (!requiresWeaponToCommit)
        {
            return true;
        }

        if (BlacksmithProduction.TryConsumeVillageWeapon(ResourceType.Spear))
        {
            grantedBranch = MilitaryBranch.Spearman;
            consumedWeapon = ResourceType.Spear;
            return true;
        }

        if (BlacksmithProduction.TryConsumeVillageWeapon(ResourceType.Sword))
        {
            grantedBranch = MilitaryBranch.Swordsman;
            consumedWeapon = ResourceType.Sword;
            return true;
        }

        return false;
    }

    public int GetEffectiveXpPerCycle()
    {
        float mult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;
        return Mathf.Max(1, Mathf.RoundToInt(xpPerCycle * mult));
    }

    public string GetTrainedSkillLabel()
    {
        switch (trainedSkill)
        {
            case SkillType.Combat:
                return "Melee Combat";
            case SkillType.Archery:
                return "Archery";
            case SkillType.Riding:
                return "Cavalry / Riding";
            default:
                return trainedSkill.ToString();
        }
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        // Lv.1 = 2, Lv.2 = 4, Lv.3 = 6
        maxTrainees = Mathf.Clamp(lvl, 1, 3) * 2;
    }

    private int AssignSpotIndex(RTSVillager villager)
    {
        if (_spotAssignments.TryGetValue(villager, out int existing))
        {
            return existing;
        }

        int spotCount = trainingSpots != null && trainingSpots.Length > 0 ? trainingSpots.Length : maxTrainees;
        for (int i = 0; i < spotCount; i++)
        {
            if (!_spotAssignments.ContainsValue(i))
            {
                _spotAssignments[villager] = i;
                return i;
            }
        }

        int fallback = activeTrainees.IndexOf(villager);
        _spotAssignments[villager] = fallback;
        return fallback;
    }

    private void PruneNullTrainees()
    {
        for (int i = activeTrainees.Count - 1; i >= 0; i--)
        {
            if (activeTrainees[i] == null)
            {
                activeTrainees.RemoveAt(i);
            }
        }

        List<RTSVillager> deadKeys = null;
        foreach (KeyValuePair<RTSVillager, int> kvp in _spotAssignments)
        {
            if (kvp.Key == null || !activeTrainees.Contains(kvp.Key))
            {
                if (deadKeys == null) deadKeys = new List<RTSVillager>();
                deadKeys.Add(kvp.Key);
            }
        }

        if (deadKeys != null)
        {
            for (int i = 0; i < deadKeys.Count; i++)
            {
                _spotAssignments.Remove(deadKeys[i]);
            }
        }
    }
}
