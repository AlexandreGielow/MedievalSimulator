using System;
using System.Collections.Generic;
using UnityEngine;

public enum WeaponRecipeType
{
    Sword = 0,
    Bow = 1,
    Spear = 2,
    Crossbow = 3
}

/// <summary>
/// Forge production component attached to the Blacksmith building.
/// Allows players to select a weapon recipe (Sword, Bow, Spear), assigns villager Smiths
/// to consume Wood/Iron from town storage, advances a TimeManager-driven crafting timer,
/// outputs finished weapons into the Blacksmith's StorageNode buffer, and awards SkillType.Crafting XP.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class BlacksmithProduction : MonoBehaviour
{
    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    public const string CrossbowsTechId = "crossbows";

    [Header("Recipe & Timing")]
    public WeaponRecipeType activeRecipe = WeaponRecipeType.Sword;
    public float swordCraftSeconds = 10f;
    public float bowCraftSeconds = 9f;
    public float spearCraftSeconds = 10f;
    public float crossbowCraftSeconds = 12f;
    public int xpPerWeaponCrafted = 15;

    [Header("Smith Slots")]
    public int maxSmiths = 2;
    public Transform[] smithSpots;
    public List<RTSVillager> activeSmiths = new List<RTSVillager>();

    [Header("Runtime State")]
    [SerializeField] private bool isCraftingActive;
    [SerializeField] private float craftingProgress;

    private readonly Dictionary<RTSVillager, int> _spotAssignments = new Dictionary<RTSVillager, int>();
    private Inventory _stockpileInventory;

    public bool IsCraftingActive => isCraftingActive;
    public float CraftingProgress => craftingProgress;
    public float CurrentRecipeDuration => GetRecipeDuration(activeRecipe);
    public float NormalizedProgress => CurrentRecipeDuration > 0.01f
        ? Mathf.Clamp01(craftingProgress / CurrentRecipeDuration)
        : 0f;

    public int ActiveSmithCount
    {
        get
        {
            PruneNullSmiths();
            return activeSmiths.Count;
        }
    }

    public event Action OnProductionChanged;

    private void Awake()
    {
        ResolveReferences();
        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        ResolveReferences();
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

    private void Update()
    {
        PruneNullSmiths();

        // Only advance crafting when at least one assigned smith is physically working at the forge.
        int workingSmiths = CountWorkingSmiths(out float avgSkillMult);
        if (workingSmiths <= 0)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        ResourceType outputWeapon = GetOutputResource(activeRecipe);

        // Start a new batch if idle, output buffer has room, and inputs are available.
        if (!isCraftingActive)
        {
            if (!IsRecipeUnlocked(activeRecipe))
            {
                return;
            }

            if (storageNode != null && !storageNode.HasSpaceFor(outputWeapon, 1))
            {
                return;
            }

            if (!TryConsumeRecipeInputs(activeRecipe))
            {
                return;
            }

            isCraftingActive = true;
            craftingProgress = 0f;
            OnProductionChanged?.Invoke();
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float levelMult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;
        float smithCountMult = 1f + Mathf.Max(0, workingSmiths - 1) * 0.55f;
        float rate = timeMult * levelMult * avgSkillMult * smithCountMult;

        craftingProgress += Time.deltaTime * rate;

        if (craftingProgress >= Mathf.Max(0.5f, CurrentRecipeDuration))
        {
            CompleteWeaponCraft(outputWeapon);
        }
    }

    public bool SetRecipe(WeaponRecipeType nextRecipe)
    {
        if (!IsRecipeUnlocked(nextRecipe))
        {
            string reqName = TechManager.FormatRequirementName(GetRecipeRequiredTechId(nextRecipe));
            InventoryHUD.ShowStatusMessage($"Requires {reqName} technology to forge {nextRecipe}s!", 2.8f);
            return false;
        }

        if (activeRecipe == nextRecipe)
        {
            return true;
        }

        // Refund materials if switching mid-forge.
        if (isCraftingActive)
        {
            RefundRecipeInputs(activeRecipe);
            isCraftingActive = false;
            craftingProgress = 0f;
        }

        activeRecipe = nextRecipe;
        OnProductionChanged?.Invoke();
        return true;
    }

    public static string GetRecipeRequiredTechId(WeaponRecipeType recipe)
    {
        return recipe == WeaponRecipeType.Crossbow ? CrossbowsTechId : string.Empty;
    }

    public static bool IsRecipeUnlocked(WeaponRecipeType recipe)
    {
        string reqTech = GetRecipeRequiredTechId(recipe);
        return string.IsNullOrEmpty(reqTech) || TechManager.CheckRequirement(reqTech);
    }

    public bool TryRegisterSmith(RTSVillager villager, out Vector3 standPosition, out Vector3 lookTarget)
    {
        standPosition = transform.position + transform.forward * 2.8f;
        lookTarget = transform.position;

        if (villager == null) return false;

        SyncCapacityFromLevel();
        PruneNullSmiths();

        if (!activeSmiths.Contains(villager))
        {
            if (activeSmiths.Count >= maxSmiths)
            {
                return false;
            }

            activeSmiths.Add(villager);
        }

        int spotIndex = AssignSpotIndex(villager);
        if (smithSpots != null && spotIndex >= 0 && spotIndex < smithSpots.Length && smithSpots[spotIndex] != null)
        {
            Transform spot = smithSpots[spotIndex];
            standPosition = spot.position;
            lookTarget = transform.position;
        }
        else
        {
            float angle = (Mathf.PI * 2f / Mathf.Max(1, maxSmiths)) * Mathf.Max(0, spotIndex);
            standPosition = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.9f;
            lookTarget = transform.position;
        }

        return true;
    }

    public void UnregisterSmith(RTSVillager villager)
    {
        if (villager == null) return;
        activeSmiths.Remove(villager);
        _spotAssignments.Remove(villager);
    }

    public string GetStatusSummary()
    {
        int working = CountWorkingSmiths(out _);
        ResourceType output = GetOutputResource(activeRecipe);

        if (isCraftingActive)
        {
            int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
            return working > 0
                ? $"Forging {output}... {pct}%"
                : $"Paused ({output} {pct}% — assign Smith)";
        }

        if (working <= 0)
        {
            return "Idle (Right-click with villager to assign Smith)";
        }

        if (!IsRecipeUnlocked(activeRecipe))
        {
            string reqName = TechManager.FormatRequirementName(GetRecipeRequiredTechId(activeRecipe));
            return $"Locked (Requires {reqName})";
        }

        if (storageNode != null && !storageNode.HasSpaceFor(output, 1))
        {
            return "Weapon rack full! Haul weapons to stockpile.";
        }

        GetRecipeCost(activeRecipe, out int woodCost, out int ironCost);
        if (!HasVillageInputs(woodCost, ironCost))
        {
            return $"Waiting for inputs ({ironCost}I {woodCost}W)";
        }

        return $"Preparing {output}...";
    }

    public void RestoreProductionState(int savedRecipeIndex, bool savedCraftingActive, float savedProgress)
    {
        activeRecipe = (WeaponRecipeType)Mathf.Clamp(savedRecipeIndex, 0, 3);
        isCraftingActive = savedCraftingActive;
        craftingProgress = Mathf.Clamp(savedProgress, 0f, Mathf.Max(0.5f, CurrentRecipeDuration));
        OnProductionChanged?.Invoke();
    }

    public static ResourceType GetOutputResource(WeaponRecipeType recipe)
    {
        switch (recipe)
        {
            case WeaponRecipeType.Bow: return ResourceType.Bow;
            case WeaponRecipeType.Spear: return ResourceType.Spear;
            case WeaponRecipeType.Crossbow: return ResourceType.Crossbow;
            default: return ResourceType.Sword;
        }
    }

    public static void GetRecipeCost(WeaponRecipeType recipe, out int woodCost, out int ironCost)
    {
        switch (recipe)
        {
            case WeaponRecipeType.Bow:
                woodCost = 2;
                ironCost = 1;
                break;
            case WeaponRecipeType.Spear:
                woodCost = 2;
                ironCost = 1;
                break;
            case WeaponRecipeType.Crossbow:
                woodCost = 2;
                ironCost = 2;
                break;
            default: // Sword
                woodCost = 1;
                ironCost = 2;
                break;
        }
    }

    public static string GetRecipeCostLabel(WeaponRecipeType recipe)
    {
        GetRecipeCost(recipe, out int w, out int i);
        return $"{i}I {w}W";
    }

    public float GetRecipeDuration(WeaponRecipeType recipe)
    {
        switch (recipe)
        {
            case WeaponRecipeType.Bow: return bowCraftSeconds;
            case WeaponRecipeType.Spear: return spearCraftSeconds;
            case WeaponRecipeType.Crossbow: return crossbowCraftSeconds;
            default: return swordCraftSeconds;
        }
    }

    /// <summary>
    /// Counts total available units of a weapon across all StorageNodes (Blacksmith buffers, Deposits, Woodpile).
    /// </summary>
    public static int GetTotalVillageWeaponCount(ResourceType weaponType)
    {
        int total = 0;
        HashSet<Inventory> visited = new HashSet<Inventory>();

        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                StorageNode node = nodes[i];
                if (node == null || !node.isActiveAndEnabled || node.inventory == null) continue;
                if (visited.Add(node.inventory))
                {
                    total += node.inventory.GetAmount(weaponType);
                }
            }
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            Inventory wpInv = wp.GetComponent<Inventory>();
            if (wpInv != null && visited.Add(wpInv))
            {
                total += wpInv.GetAmount(weaponType);
            }
        }

        return total;
    }

    /// <summary>
    /// Consumes 1 crafted weapon from village storage (checking Deposit/Woodpile and Blacksmith racks).
    /// </summary>
    public static bool TryConsumeVillageWeapon(ResourceType weaponType)
    {
        // 1. Check main Woodpile / Deposits first, then ProducerBuffers (Blacksmith racks).
        LogisticsManager lm = LogisticsManager.Instance;
        if (lm != null)
        {
            IReadOnlyList<StorageNode> nodes = lm.RegisteredNodes;
            for (int pass = 0; pass < 2; pass++)
            {
                StorageRole targetRole = pass == 0 ? StorageRole.Deposit : StorageRole.ProducerBuffer;
                for (int i = 0; i < nodes.Count; i++)
                {
                    StorageNode node = nodes[i];
                    if (node == null || !node.isActiveAndEnabled || node.inventory == null) continue;
                    if (node.role != targetRole) continue;
                    if (node.inventory.HasAmount(weaponType, 1))
                    {
                        node.inventory.Remove(weaponType, 1);
                        return true;
                    }
                }
            }
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            Inventory wpInv = wp.GetComponent<Inventory>();
            if (wpInv != null && wpInv.HasAmount(weaponType, 1))
            {
                wpInv.Remove(weaponType, 1);
                return true;
            }
        }

        return false;
    }

    private void CompleteWeaponCraft(ResourceType outputWeapon)
    {
        isCraftingActive = false;
        craftingProgress = 0f;

        if (bufferInventory != null)
        {
            bufferInventory.Add(outputWeapon, 1);
        }

        for (int i = 0; i < activeSmiths.Count; i++)
        {
            RTSVillager v = activeSmiths[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing && v.villagerSkills != null)
            {
                v.villagerSkills.AddXp(SkillType.Crafting, xpPerWeaponCrafted);
            }
        }

        OnProductionChanged?.Invoke();
    }

    private bool HasVillageInputs(int woodCost, int ironCost)
    {
        ResolveStockpile();
        if (_stockpileInventory == null) return false;
        return (woodCost <= 0 || _stockpileInventory.HasAmount(ResourceType.Wood, woodCost)) &&
               (ironCost <= 0 || _stockpileInventory.HasAmount(ResourceType.Iron, ironCost));
    }

    private bool TryConsumeRecipeInputs(WeaponRecipeType recipe)
    {
        GetRecipeCost(recipe, out int woodCost, out int ironCost);
        if (!HasVillageInputs(woodCost, ironCost))
        {
            return false;
        }

        if (woodCost > 0) _stockpileInventory.Remove(ResourceType.Wood, woodCost);
        if (ironCost > 0) _stockpileInventory.Remove(ResourceType.Iron, ironCost);
        return true;
    }

    private void RefundRecipeInputs(WeaponRecipeType recipe)
    {
        ResolveStockpile();
        if (_stockpileInventory == null) return;
        GetRecipeCost(recipe, out int woodCost, out int ironCost);
        if (woodCost > 0) _stockpileInventory.Add(ResourceType.Wood, woodCost);
        if (ironCost > 0) _stockpileInventory.Add(ResourceType.Iron, ironCost);
    }

    private int CountWorkingSmiths(out float averageSkillMultiplier)
    {
        int count = 0;
        float sum = 0f;

        for (int i = 0; i < activeSmiths.Count; i++)
        {
            RTSVillager v = activeSmiths[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Smithing)
            {
                count++;
                sum += v.villagerSkills != null ? v.villagerSkills.GetEfficiencyMultiplier(SkillType.Crafting) : 1f;
            }
        }

        averageSkillMultiplier = count > 0 ? sum / count : 1f;
        return count;
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        maxSmiths = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private int AssignSpotIndex(RTSVillager villager)
    {
        if (_spotAssignments.TryGetValue(villager, out int existing))
        {
            return existing;
        }

        int spotCount = smithSpots != null && smithSpots.Length > 0 ? smithSpots.Length : maxSmiths;
        for (int i = 0; i < spotCount; i++)
        {
            if (!_spotAssignments.ContainsValue(i))
            {
                _spotAssignments[villager] = i;
                return i;
            }
        }

        int fallback = Mathf.Max(0, activeSmiths.IndexOf(villager));
        _spotAssignments[villager] = fallback;
        return fallback;
    }

    private void PruneNullSmiths()
    {
        for (int i = activeSmiths.Count - 1; i >= 0; i--)
        {
            RTSVillager v = activeSmiths[i];
            if (v == null || !v.IsAlive)
            {
                if (v != null) _spotAssignments.Remove(v);
                activeSmiths.RemoveAt(i);
            }
        }
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (bufferInventory == null) bufferInventory = GetComponent<Inventory>();
        if (storageNode == null) storageNode = GetComponent<StorageNode>();
        ResolveStockpile();
    }

    private void ResolveStockpile()
    {
        if (_stockpileInventory != null) return;
        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null) _stockpileInventory = wp.GetComponent<Inventory>();
    }
}
