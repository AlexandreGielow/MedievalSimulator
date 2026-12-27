using UnityEngine;

/// <summary>
/// Selectable village landmark (Woodpile, Campfire, Well) with level-based
/// wood upgrades, optional storage capacity scaling, and subtle visual growth.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class LandmarkInfo : MonoBehaviour
{
    [Header("Identity")]
    public string displayName;
    public string buildingDefinitionName;
    public bool isPlacedBuilding;

    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory landmarkInventory;
    public Inventory stockpileInventory;

    [Header("Upgrade Costs (Wood)")]
    public int[] upgradeWoodCosts = new int[] { 5, 12 };

    [Header("Storage Capacity Per Level (When Inventory Present)")]
    public int[] storageCapacityPerLevel = new int[] { 20, 50, 100 };

    [Header("Visual Feedback")]
    [SerializeField] private float scaleBoostPerLevel = 0.12f;

    private Vector3 _baseScale;
    private Light _childLight;
    private float _baseLightRange;
    private float _baseLightIntensity;
    private bool _capturedBaseVisuals;

    public string DisplayName => string.IsNullOrEmpty(displayName) ? gameObject.name : displayName;

    private void Awake()
    {
        if (entityLevel == null)
        {
            entityLevel = GetComponent<EntityLevel>();
        }

        if (landmarkInventory == null)
        {
            landmarkInventory = GetComponent<Inventory>();
        }

        CaptureBaseVisuals();
    }

    private void OnEnable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }
    }

    private void Start()
    {
        ResolveStockpile();
        ApplyLevelEffects();
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    public int GetNextUpgradeCost()
    {
        if (entityLevel == null || entityLevel.IsMaxLevel)
        {
            return 0;
        }

        if (upgradeWoodCosts == null || upgradeWoodCosts.Length == 0)
        {
            return 5 * entityLevel.level;
        }

        int index = Mathf.Clamp(entityLevel.level - 1, 0, upgradeWoodCosts.Length - 1);
        return upgradeWoodCosts[index];
    }

    public bool CanUpgrade()
    {
        if (entityLevel == null || entityLevel.IsMaxLevel)
        {
            return false;
        }

        ResolveStockpile();
        if (stockpileInventory == null)
        {
            return false;
        }

        int cost = GetNextUpgradeCost();
        return cost > 0 && stockpileInventory.HasAmount(ResourceType.Wood, cost);
    }

    public bool UpgradeLandmark()
    {
        if (!CanUpgrade())
        {
            return false;
        }

        int cost = GetNextUpgradeCost();
        int removed = stockpileInventory.Remove(ResourceType.Wood, cost);
        if (removed < cost)
        {
            if (removed > 0)
            {
                stockpileInventory.Add(ResourceType.Wood, removed);
            }

            return false;
        }

        if (!entityLevel.TryLevelUp())
        {
            stockpileInventory.Add(ResourceType.Wood, removed);
            return false;
        }

        return true;
    }

    private void HandleLevelChanged(int newLevel)
    {
        ApplyLevelEffects();
    }

    private void ApplyLevelEffects()
    {
        if (entityLevel == null)
        {
            return;
        }

        CaptureBaseVisuals();

        // Scale storage capacity if this landmark has an Inventory (e.g., Woodpile: 20 -> 50 -> 100).
        if (landmarkInventory != null && storageCapacityPerLevel != null && storageCapacityPerLevel.Length > 0)
        {
            int idx = Mathf.Clamp(entityLevel.level - 1, 0, storageCapacityPerLevel.Length - 1);
            landmarkInventory.maxCapacity = storageCapacityPerLevel[idx];
        }

        // Woodpile acts as the village's starting Storehouse Deposit accepting all core resources.
        StorageNode storageNode = GetComponent<StorageNode>();
        if (storageNode != null && gameObject.name == "Woodpile")
        {
            storageNode.acceptedResources = new ResourceType[]
            {
                ResourceType.Wood,
                ResourceType.Stone,
                ResourceType.Iron,
                ResourceType.Food
            };
        }

        // Subtle visual growth cue per level.
        float scaleFactor = 1f + Mathf.Max(0, entityLevel.level - 1) * scaleBoostPerLevel;
        transform.localScale = _baseScale * scaleFactor;

        // If this landmark has a cozy light (e.g., Campfire), brighten its warmth slightly on upgrade.
        if (_childLight != null)
        {
            float lightBoost = 1f + Mathf.Max(0, entityLevel.level - 1) * 0.25f;
            _childLight.range = _baseLightRange * lightBoost;
            _childLight.intensity = _baseLightIntensity * lightBoost;
        }
    }

    private void CaptureBaseVisuals()
    {
        if (_capturedBaseVisuals)
        {
            return;
        }

        _capturedBaseVisuals = true;
        _baseScale = transform.localScale;
        _childLight = GetComponentInChildren<Light>();
        if (_childLight != null)
        {
            _baseLightRange = _childLight.range;
            _baseLightIntensity = _childLight.intensity;
        }
    }

    private void ResolveStockpile()
    {
        if (stockpileInventory != null)
        {
            return;
        }

        if (landmarkInventory != null && gameObject.name == "Woodpile")
        {
            stockpileInventory = landmarkInventory;
            return;
        }

        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null)
        {
            stockpileInventory = wp.GetComponent<Inventory>();
        }
    }
}
