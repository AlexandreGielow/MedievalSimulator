using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Reusable harvestable world resource node (Trees, Stone Boulders, Iron Veins).
/// Tracks yield, resource type, harvester reservations, and required skill,
/// shrinking and hiding when depleted.
/// </summary>
public class HarvestableNode : MonoBehaviour
{
    public static readonly List<HarvestableNode> AllActiveNodes = new List<HarvestableNode>(512);
    public static readonly List<HarvestableNode> ActiveWoodNodes = new List<HarvestableNode>(256);

    [Header("Harvest Settings")]
    public ResourceType resourceType = ResourceType.Wood;
    public SkillType requiredSkill = SkillType.Woodcutting;
    [Min(0)] public int remainingYield = 3;
    [Tooltip("Renewable plots (Farm Fields, Berry Bushes, Backyard Orchards) stay in-scene when yield hits 0.")]
    public bool isRenewable = false;
    [Tooltip("Unlimited deep shafts (e.g. activated Mining Pit) never deplete when harvested.")]
    public bool isUnlimited = false;

    [SerializeField] protected float shrinkDuration = 0.4f;

    protected bool _isDepleting;
    protected Vector3 _initialScale = Vector3.one;
    protected bool _capturedScale;
    private int _maxYield;
    private readonly List<RTSVillager> _reservedHarvesters = new List<RTSVillager>(2);

    public int MaxYield => Mathf.Max(_maxYield, remainingYield);

    private void OnEnable()
    {
        if (!AllActiveNodes.Contains(this))
        {
            AllActiveNodes.Add(this);
        }
        if (resourceType == ResourceType.Wood && !ActiveWoodNodes.Contains(this))
        {
            ActiveWoodNodes.Add(this);
        }
    }

    private void OnDisable()
    {
        AllActiveNodes.Remove(this);
        ActiveWoodNodes.Remove(this);
        _reservedHarvesters.Clear();
    }

    public string GetDisplayLabel()
    {
        MiningPitBuilding pit = GetComponent<MiningPitBuilding>();
        if (pit != null) return "Mining Pit";
        FarmFieldPlot farm = GetComponent<FarmFieldPlot>();
        if (farm != null) return "Farm Field";
        BerryBushRegrowth berry = GetComponent<BerryBushRegrowth>();
        if (berry != null) return "Berry Bush";
        PlantableTreeGrowth sapling = GetComponent<PlantableTreeGrowth>();
        if (sapling != null && !sapling.IsMature) return "Tree Sapling";

        switch (resourceType)
        {
            case ResourceType.Wood: return "Timber Tree";
            case ResourceType.Stone: return "Stone Deposit";
            case ResourceType.Iron: return "Iron Vein";
            case ResourceType.Gold: return "Gold Vein";
            case ResourceType.Food: return "Food Source";
            default: return resourceType.ToString();
        }
    }

    public string GetStatusDetail()
    {
        MiningPitBuilding pit = GetComponent<MiningPitBuilding>();
        if (pit != null && !pit.IsActivated) return "Inactive (Click to activate for 50 Gold)";

        PlantableTreeGrowth sapling = GetComponent<PlantableTreeGrowth>();
        if (sapling != null && !sapling.IsMature) return "Growing (Wait for maturity)";

        FarmFieldPlot farm = GetComponent<FarmFieldPlot>();
        if (farm != null && !farm.IsRipe) return "Growing crops...";

        if (!isUnlimited && remainingYield <= 0)
        {
            return isRenewable ? "Regrowing..." : "Depleted";
        }

        int workers = GetReservedHarvesterCount();
        if (workers > 0)
        {
            return $"Active Harvesters: {workers}";
        }

        return isUnlimited ? "Unlimited Deep Vein" : "Right-click with villager to harvest";
    }

    public int GetReservedHarvesterCount(RTSVillager exclude = null)
    {
        int count = 0;
        for (int i = _reservedHarvesters.Count - 1; i >= 0; i--)
        {
            RTSVillager v = _reservedHarvesters[i];
            if (v == null || !v.IsAlive || !v.IsTargetingNode(this))
            {
                _reservedHarvesters.RemoveAt(i);
                continue;
            }

            if (v != exclude)
            {
                count++;
            }
        }
        return count;
    }

    public void ReserveHarvester(RTSVillager villager)
    {
        if (villager == null) return;
        if (!_reservedHarvesters.Contains(villager))
        {
            _reservedHarvesters.Add(villager);
        }
    }

    public void ReleaseHarvester(RTSVillager villager)
    {
        if (villager != null)
        {
            _reservedHarvesters.Remove(villager);
        }
    }

    public bool IsDepleted => !isUnlimited && (_isDepleting || remainingYield <= 0) || !gameObject.activeInHierarchy;

    /// <summary>
    /// True if this node is ready to be harvested (planted saplings must reach Mature stage first,
    /// and Mining Pits must be activated for 50 Gold first).
    /// </summary>
    public bool CanHarvest
    {
        get
        {
            if (IsDepleted) return false;
            MiningPitBuilding pit = GetComponent<MiningPitBuilding>();
            if (pit != null && !pit.IsActivated) return false;
            PlantableTreeGrowth growth = GetComponent<PlantableTreeGrowth>();
            if (growth != null && !growth.IsMature) return false;
            FarmFieldPlot farm = GetComponent<FarmFieldPlot>();
            if (farm != null && !farm.IsRipe) return false;
            return true;
        }
    }

    protected virtual void Awake()
    {
        CaptureInitialScale();
        if (resourceType == ResourceType.Wood && remainingYield > 0 && remainingYield < 5)
        {
            remainingYield = 5;
        }
        else if ((resourceType == ResourceType.Stone || resourceType == ResourceType.Iron || resourceType == ResourceType.Gold) &&
                 !isUnlimited && remainingYield > 0 && remainingYield < 250)
        {
            remainingYield = 250;
        }
        _maxYield = Mathf.Max(1, remainingYield);
    }

    public virtual bool HarvestOne()
    {
        return HarvestOne(Vector3.zero, false);
    }

    public virtual bool HarvestOne(Vector3 harvesterWorldPosition)
    {
        return HarvestOne(harvesterWorldPosition, true);
    }

    protected virtual bool HarvestOne(Vector3 harvesterWorldPosition, bool hasHarvesterPosition)
    {
        if (!CanHarvest)
        {
            return false;
        }

        if (!isUnlimited)
        {
            remainingYield--;
        }

        if (resourceType == ResourceType.Wood)
        {
            VillageAudioManager.PlaySfx(VillageSfx.WoodChop, transform.position, 0.75f);
        }
        else if (resourceType == ResourceType.Stone || resourceType == ResourceType.Iron || resourceType == ResourceType.Gold)
        {
            VillageAudioManager.PlaySfx(VillageSfx.StoneMine, transform.position, 0.72f);
        }

        if (!isUnlimited && remainingYield <= 0)
        {
            // Renewable Farm Fields, Berry Bushes, and Backyard Orchards stay in the scene and regrow automatically.
            if (isRenewable || GetComponent<FarmFieldPlot>() != null || GetComponent<BerryBushRegrowth>() != null)
            {
                return true;
            }

            _isDepleting = true;
            OnDepleted(harvesterWorldPosition, hasHarvesterPosition);
        }
        else
        {
            OnHarvestHit(harvesterWorldPosition, hasHarvesterPosition);
        }

        return true;
    }

    protected virtual void OnHarvestHit(Vector3 harvesterWorldPosition, bool hasHarvesterPosition)
    {
    }

    protected virtual void OnDepleted(Vector3 harvesterWorldPosition, bool hasHarvesterPosition)
    {
        NavMeshObstacle obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle != null)
        {
            obstacle.enabled = false;
        }

        Collider[] colliders = GetComponentsInChildren<Collider>();
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = false;
        }

        StartCoroutine(ShrinkAndHideRoutine());
    }

    public virtual void RestoreState(int yieldAmount, bool active)
    {
        StopAllCoroutines();
        CaptureInitialScale();

        remainingYield = Mathf.Max(0, yieldAmount);
        bool shouldBeActive = active && remainingYield > 0;
        _isDepleting = !shouldBeActive;

        transform.localScale = shouldBeActive ? _initialScale : Vector3.zero;

        NavMeshObstacle obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle != null)
        {
            obstacle.enabled = shouldBeActive;
        }

        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = shouldBeActive;
        }

        gameObject.SetActive(shouldBeActive);
    }

    protected void CaptureInitialScale()
    {
        if (!_capturedScale)
        {
            _capturedScale = true;
            _initialScale = transform.localScale;
        }
    }

    private IEnumerator ShrinkAndHideRoutine()
    {
        Vector3 initialScale = transform.localScale;
        float elapsed = 0f;

        while (elapsed < shrinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / shrinkDuration);
            transform.localScale = Vector3.Lerp(initialScale, Vector3.zero, t);
            yield return null;
        }

        gameObject.SetActive(false);
    }
}
