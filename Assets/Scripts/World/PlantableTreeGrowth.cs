using System;
using UnityEngine;
using UnityEngine.AI;

public enum TreeGrowthStage
{
    Sapling,
    Young,
    Mature
}

/// <summary>
/// Manages player-planted forestry saplings tied to TimeManager.
/// Scales visibly through Sapling -> Young -> Mature over in-game days,
/// only becoming harvestable via HarvestableNode once Mature, and persists via SaveGameManager.
/// </summary>
[RequireComponent(typeof(HarvestableTree))]
[RequireComponent(typeof(SaveableEntity))]
public class PlantableTreeGrowth : MonoBehaviour
{
    [Header("References")]
    public Transform visualRoot;
    public HarvestableTree harvestableTree;
    public NavMeshObstacle navObstacle;
    public CapsuleCollider treeCollider;

    [Header("Growth Timing (In-Game Days)")]
    [Min(0.25f)] public float daysToYoung = 1.0f;
    [Min(0.5f)] public float daysToMature = 2.0f;

    [Header("Stage Visual Scales")]
    [Range(0.1f, 0.6f)] public float saplingScale = 0.22f;
    [Range(0.3f, 0.85f)] public float youngScale = 0.54f;
    public float matureScale = 1.0f;

    [Header("Mature Yield")]
    [Min(1)] public int matureWoodYield = 9;

    [Header("Runtime State")]
    [SerializeField] private float growthDaysElapsed = 0f;
    [SerializeField] private TreeGrowthStage currentStage = TreeGrowthStage.Sapling;

    private Vector3 _baseVisualScale = Vector3.one;
    private float _baseVisualLocalY = 0f;
    private float _baseObstacleRadius = 0.45f;
    private bool _capturedBase;

    public float GrowthDaysElapsed => growthDaysElapsed;
    public TreeGrowthStage CurrentStage => currentStage;
    public bool IsMature => currentStage == TreeGrowthStage.Mature;
    public float NormalizedProgress => daysToMature > 0.01f ? Mathf.Clamp01(growthDaysElapsed / daysToMature) : 1f;

    public event Action<TreeGrowthStage> OnStageChanged;

    private void Awake()
    {
        ResolveReferences();
        CaptureBaseVisual();
        ApplyGrowthVisualAndGameplay(notify: false);
    }

    private void Update()
    {
        if (IsMature || (harvestableTree != null && harvestableTree.IsDepleted))
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm == null || tm.IsPaused || tm.secondsPerDay <= 0f)
        {
            return;
        }

        float deltaDays = (Time.deltaTime * tm.speedMultiplier) / tm.secondsPerDay;
        if (deltaDays <= 0f)
        {
            return;
        }

        growthDaysElapsed = Mathf.Min(daysToMature, growthDaysElapsed + deltaDays);
        ApplyGrowthVisualAndGameplay(notify: true);
    }

    /// <summary>
    /// Restores saved growth progress and harvest state (used by SaveGameManager on F9 load).
    /// </summary>
    public void RestoreGrowthState(float savedDaysElapsed, int savedYield, bool savedActive)
    {
        ResolveReferences();
        CaptureBaseVisual();

        growthDaysElapsed = Mathf.Clamp(savedDaysElapsed, 0f, Mathf.Max(0.5f, daysToMature));
        ApplyGrowthVisualAndGameplay(notify: false);

        if (harvestableTree != null)
        {
            harvestableTree.RestoreState(savedYield, savedActive);
            // Keep NavMeshObstacle disabled if still a tiny Sapling.
            if (!IsMature && navObstacle != null && currentStage == TreeGrowthStage.Sapling)
            {
                navObstacle.enabled = false;
            }
        }
    }

    public string GetGrowthStatusLabel()
    {
        if (IsMature)
        {
            return "Mature Tree";
        }

        int pct = Mathf.RoundToInt(NormalizedProgress * 100f);
        return $"{currentStage} ({pct}%)";
    }

    private void ApplyGrowthVisualAndGameplay(bool notify)
    {
        TreeGrowthStage nextStage;
        if (growthDaysElapsed >= daysToMature)
        {
            nextStage = TreeGrowthStage.Mature;
        }
        else if (growthDaysElapsed >= daysToYoung)
        {
            nextStage = TreeGrowthStage.Young;
        }
        else
        {
            nextStage = TreeGrowthStage.Sapling;
        }

        bool stageChanged = nextStage != currentStage;
        currentStage = nextStage;

        // Smooth visual scale interpolation across Sapling -> Young -> Mature.
        float scaleFactor;
        if (currentStage == TreeGrowthStage.Mature)
        {
            scaleFactor = matureScale;
        }
        else if (currentStage == TreeGrowthStage.Young)
        {
            float t = Mathf.InverseLerp(daysToYoung, daysToMature, growthDaysElapsed);
            scaleFactor = Mathf.Lerp(youngScale, matureScale * 0.92f, t);
        }
        else
        {
            float t = daysToYoung > 0.01f ? Mathf.InverseLerp(0f, daysToYoung, growthDaysElapsed) : 1f;
            scaleFactor = Mathf.Lerp(saplingScale, youngScale * 0.92f, t);
        }

        if (visualRoot != null)
        {
            visualRoot.localScale = _baseVisualScale * scaleFactor;
            visualRoot.localPosition = new Vector3(
                visualRoot.localPosition.x,
                _baseVisualLocalY * scaleFactor,
                visualRoot.localPosition.z
            );
        }

        // Tiny saplings do not block NavMesh; Young & Mature trees carve normally.
        if (navObstacle != null)
        {
            bool shouldCarve = currentStage != TreeGrowthStage.Sapling &&
                               (harvestableTree == null || !harvestableTree.IsDepleted);
            navObstacle.enabled = shouldCarve;
            if (shouldCarve)
            {
                navObstacle.radius = currentStage == TreeGrowthStage.Mature
                    ? _baseObstacleRadius
                    : Mathf.Max(0.25f, _baseObstacleRadius * 0.65f);
            }
        }

        if (notify && stageChanged)
        {
            if (currentStage == TreeGrowthStage.Mature && harvestableTree != null && !harvestableTree.IsDepleted)
            {
                harvestableTree.remainingYield = Mathf.Max(harvestableTree.remainingYield, matureWoodYield);
            }
            OnStageChanged?.Invoke(currentStage);
        }
    }

    private void ResolveReferences()
    {
        if (harvestableTree == null) harvestableTree = GetComponent<HarvestableTree>();
        if (navObstacle == null) navObstacle = GetComponent<NavMeshObstacle>();
        if (treeCollider == null) treeCollider = GetComponent<CapsuleCollider>();

        if (visualRoot == null && transform.childCount > 0)
        {
            visualRoot = transform.GetChild(0);
        }
    }

    private void CaptureBaseVisual()
    {
        if (_capturedBase) return;
        _capturedBase = true;

        if (visualRoot != null)
        {
            _baseVisualScale = visualRoot.localScale;
            _baseVisualLocalY = visualRoot.localPosition.y;
        }

        if (navObstacle != null && navObstacle.radius > 0.05f)
        {
            _baseObstacleRadius = navObstacle.radius;
        }
    }
}
