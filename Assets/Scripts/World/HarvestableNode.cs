using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Reusable harvestable world resource node (Trees, Stone Boulders, Iron Veins).
/// Tracks yield, resource type, and required skill, shrinking and hiding when depleted.
/// </summary>
public class HarvestableNode : MonoBehaviour
{
    [Header("Harvest Settings")]
    public ResourceType resourceType = ResourceType.Wood;
    public SkillType requiredSkill = SkillType.Woodcutting;
    [Min(0)] public int remainingYield = 3;

    [SerializeField] protected float shrinkDuration = 0.4f;

    protected bool _isDepleting;
    protected Vector3 _initialScale = Vector3.one;
    protected bool _capturedScale;

    public bool IsDepleted => _isDepleting || remainingYield <= 0 || !gameObject.activeInHierarchy;

    /// <summary>
    /// True if this node is ready to be harvested (planted saplings must reach Mature stage first).
    /// </summary>
    public bool CanHarvest
    {
        get
        {
            if (IsDepleted) return false;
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

        remainingYield--;

        if (remainingYield <= 0)
        {
            // Renewable Farm Fields and Berry Bushes stay in the scene and regrow automatically.
            if (GetComponent<FarmFieldPlot>() != null || GetComponent<BerryBushRegrowth>() != null)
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
