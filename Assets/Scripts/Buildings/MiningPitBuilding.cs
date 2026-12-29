using System;
using UnityEngine;

/// <summary>
/// Deep Mining Pit building that provides an unlimited supply of Stone, Iron, or Gold
/// once activated for 50 Gold. Uses an unlimited HarvestableNode so any right-clicked
/// villager can mine it indefinitely and haul ore to Woodpile / Ore Smelter / Stone Camp.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(HarvestableNode))]
public class MiningPitBuilding : MonoBehaviour
{
    [Header("References")]
    public EntityLevel entityLevel;
    public HarvestableNode harvestableNode;
    public Light shaftLanternLight;

    [Header("Activation Settings")]
    [Min(1)] public int activationGoldCost = 50;

    [Header("Runtime State")]
    [SerializeField] private bool isActivated;
    [SerializeField] private ResourceType minedResource = ResourceType.Iron;

    private Inventory _stockpileInventory;

    public bool IsActivated => isActivated;
    public ResourceType MinedResource => minedResource;

    public event Action OnMiningPitChanged;

    private void Awake()
    {
        ResolveReferences();
        SyncNodeState();
    }

    private void OnEnable()
    {
        ResolveReferences();
        SyncNodeState();
    }

    public bool CanAffordActivation()
    {
        if (isActivated) return false;
        ResolveStockpile();
        return VillageStockpile.Has(ResourceType.Gold, activationGoldCost, _stockpileInventory);
    }

    public bool TryActivatePit()
    {
        if (isActivated) return true;

        ResolveStockpile();
        if (!VillageStockpile.Has(ResourceType.Gold, activationGoldCost, _stockpileInventory))
        {
            InventoryHUD.ShowStatusMessage($"Need {activationGoldCost} Gold to activate the Mining Pit!", 2.8f);
            return false;
        }

        VillageStockpile.Remove(ResourceType.Gold, activationGoldCost, _stockpileInventory);
        isActivated = true;
        SyncNodeState();

        VillageAudioManager.PlaySfx(VillageSfx.CoinClink, transform.position, 0.9f);
        InventoryHUD.ShowStatusMessage($"Mining Pit activated! Unlimited {minedResource} vein unlocked.", 3.2f);
        OnMiningPitChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Called when placed directly on top of a Stone, Iron, or Gold deposit (50 Gold paid upfront in build cost).
    /// Locks the Mining Pit to that deposit's mineral and activates unlimited mining immediately.
    /// </summary>
    public void InitializeFromMineralDeposit(ResourceType depositResource)
    {
        if (depositResource == ResourceType.Stone || depositResource == ResourceType.Iron || depositResource == ResourceType.Gold)
        {
            minedResource = depositResource;
        }
        isActivated = true;
        SyncNodeState();
        OnMiningPitChanged?.Invoke();
    }

    public void SetMinedResource(ResourceType nextResource)
    {
        if (nextResource != ResourceType.Stone && nextResource != ResourceType.Iron && nextResource != ResourceType.Gold)
        {
            return;
        }

        minedResource = nextResource;
        SyncNodeState();
        OnMiningPitChanged?.Invoke();
    }

    public void RestoreState(bool savedActivated, int savedResourceType)
    {
        isActivated = savedActivated;
        ResourceType parsed = (ResourceType)savedResourceType;
        if (parsed == ResourceType.Stone || parsed == ResourceType.Iron || parsed == ResourceType.Gold)
        {
            minedResource = parsed;
        }
        SyncNodeState();
        OnMiningPitChanged?.Invoke();
    }

    private void SyncNodeState()
    {
        if (harvestableNode == null) harvestableNode = GetComponent<HarvestableNode>();
        if (harvestableNode != null)
        {
            harvestableNode.resourceType = minedResource;
            harvestableNode.requiredSkill = SkillType.Mining;
            harvestableNode.isUnlimited = true;
            if (harvestableNode.remainingYield <= 0)
            {
                harvestableNode.remainingYield = 999;
            }
        }

        if (shaftLanternLight != null)
        {
            shaftLanternLight.enabled = isActivated;
        }
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (harvestableNode == null) harvestableNode = GetComponent<HarvestableNode>();
        if (shaftLanternLight == null) shaftLanternLight = GetComponentInChildren<Light>(true);
    }

    private void ResolveStockpile()
    {
        if (_stockpileInventory != null) return;
        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null) _stockpileInventory = wp.GetComponent<Inventory>();
    }
}
