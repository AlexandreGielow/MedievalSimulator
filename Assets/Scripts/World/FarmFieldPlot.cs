using UnityEngine;

/// <summary>
/// Manages crop growth and automatic replanting on a buildable Farm Field.
/// Tied to TimeManager: crops visibly grow from shoots to tall golden wheat over
/// daysToGrow in-game days, become harvestable via HarvestableNode (ResourceType.Food,
/// SkillType.Farming), and automatically replant once harvested down to 0.
/// </summary>
[RequireComponent(typeof(HarvestableNode))]
public class FarmFieldPlot : MonoBehaviour
{
    [Header("References")]
    public Transform cropsRoot;
    public HarvestableNode harvestableNode;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    [Header("Crop & Coop Tuning")]
    [Min(0.25f)] public float daysToGrow = 2.5f;
    [Min(1)] public int yieldPerHarvest = 5;
    [Min(1)] public int eggsPerCycle = 3;
    [Range(0.1f, 0.5f)] public float sproutScaleY = 0.18f;

    [Header("Runtime State")]
    [SerializeField] private float growthProgress = 0.35f; // Starts partially sprouted on placement
    [SerializeField] private bool isRipe = false;

    public float GrowthProgress => growthProgress;
    public bool IsRipe => isRipe;

    private void Awake()
    {
        ResolveReferences();
        SyncCropVisuals();
    }

    private void Update()
    {
        ResolveReferences();

        // If the previous harvest was fully picked, reset and begin regrowing a fresh crop.
        if (isRipe && harvestableNode != null && harvestableNode.remainingYield <= 0)
        {
            StartNewCropCycle();
            return;
        }

        if (isRipe)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm == null || tm.IsPaused || tm.secondsPerDay <= 0f)
        {
            return;
        }

        float deltaDays = (Time.deltaTime * tm.speedMultiplier) / tm.secondsPerDay;
        float seasonMult = tm.GetCropGrowthMultiplier();
        float weatherMult = WeatherManager.Instance != null ? WeatherManager.Instance.FarmGrowthMultiplier : 1f;
        growthProgress = Mathf.Clamp01(growthProgress + (deltaDays * seasonMult * weatherMult) / Mathf.Max(0.25f, daysToGrow));

        if (growthProgress >= 1f)
        {
            BecomeRipe();
        }
        else
        {
            SyncCropVisuals();
        }
    }

    public string GetStatusLabel()
    {
        if (isRipe)
        {
            int left = harvestableNode != null ? harvestableNode.remainingYield : 0;
            int eggs = bufferInventory != null ? bufferInventory.GetAmount(ResourceType.Eggs) : 0;
            return $"Ripe Farm ({left} Veg, {eggs} Eggs)";
        }

        string seasonNote = (TimeManager.Instance != null && TimeManager.Instance.IsWinter) ? " - Winter Slow" : string.Empty;
        return $"Growing Vegetables & Eggs ({Mathf.RoundToInt(growthProgress * 100f)}%{seasonNote})";
    }

    public void RestoreCropState(float savedProgress, int savedYield)
    {
        ResolveReferences();
        growthProgress = Mathf.Clamp01(savedProgress);
        isRipe = growthProgress >= 1f && savedYield > 0;

        if (harvestableNode != null)
        {
            harvestableNode.remainingYield = isRipe ? Mathf.Max(1, savedYield) : 0;
        }

        SyncCropVisuals();
    }

    private void BecomeRipe()
    {
        isRipe = true;
        growthProgress = 1f;

        if (harvestableNode != null)
        {
            harvestableNode.resourceType = ResourceType.Vegetables;
            harvestableNode.remainingYield = yieldPerHarvest;
        }

        if (bufferInventory != null)
        {
            bufferInventory.Add(ResourceType.Eggs, eggsPerCycle);
            bufferInventory.Add(ResourceType.Vegetables, Mathf.Max(1, yieldPerHarvest / 2));
        }

        SyncCropVisuals();
    }

    private void StartNewCropCycle()
    {
        isRipe = false;
        growthProgress = 0.05f;

        if (harvestableNode != null)
        {
            harvestableNode.remainingYield = 0;
        }

        SyncCropVisuals();
    }

    private void SyncCropVisuals()
    {
        if (cropsRoot == null)
        {
            return;
        }

        float scaleY = Mathf.Lerp(sproutScaleY, 1.0f, growthProgress);
        cropsRoot.localScale = new Vector3(1f, scaleY, 1f);
        cropsRoot.gameObject.SetActive(growthProgress > 0.02f);
    }

    private void ResolveReferences()
    {
        if (harvestableNode == null)
        {
            harvestableNode = GetComponent<HarvestableNode>();
        }
        if (bufferInventory == null)
        {
            bufferInventory = GetComponent<Inventory>();
        }
        if (storageNode == null)
        {
            storageNode = GetComponent<StorageNode>();
        }

        if (cropsRoot == null)
        {
            Transform found = transform.Find("CropsRoot");
            if (found != null) cropsRoot = found;
        }
    }
}
