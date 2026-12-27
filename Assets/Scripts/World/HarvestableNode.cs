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
    private Vector3 _initialScale = Vector3.one;
    private bool _capturedScale;

    public bool IsDepleted => _isDepleting || remainingYield <= 0 || !gameObject.activeInHierarchy;

    protected virtual void Awake()
    {
        CaptureInitialScale();
    }

    public virtual bool HarvestOne()
    {
        if (IsDepleted)
        {
            return false;
        }

        remainingYield--;

        if (remainingYield <= 0)
        {
            _isDepleting = true;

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

        return true;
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

    private void CaptureInitialScale()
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
