using UnityEngine;

/// <summary>
/// Attached to wild Berry Bushes alongside HarvestableNode (Food / Farming).
/// When berries are picked down to 0, keeps the bush visible without berries and
/// regrows a fresh batch of berries over regrowDays in-game days.
/// </summary>
[RequireComponent(typeof(HarvestableNode))]
public class BerryBushRegrowth : MonoBehaviour
{
    [Header("References")]
    public Transform berriesRoot;
    public HarvestableNode harvestableNode;

    [Header("Regrowth Settings")]
    [Min(0.25f)] public float regrowDays = 1.5f;
    [Min(1)] public int maxYield = 5;

    [SerializeField] private float regrowTimerDays = 0f;

    public bool HasBerries => harvestableNode != null && harvestableNode.remainingYield > 0;

    private void Awake()
    {
        ResolveReferences();
        SyncVisual();
    }

    private void Update()
    {
        ResolveReferences();
        if (harvestableNode == null) return;

        if (harvestableNode.remainingYield > 0)
        {
            SyncVisual();
            return;
        }

        SyncVisual();

        TimeManager tm = TimeManager.Instance;
        if (tm == null || tm.IsPaused || tm.secondsPerDay <= 0f)
        {
            return;
        }

        float deltaDays = (Time.deltaTime * tm.speedMultiplier) / tm.secondsPerDay;
        regrowTimerDays += deltaDays * tm.GetCropGrowthMultiplier();
        if (regrowTimerDays >= regrowDays)
        {
            regrowTimerDays = 0f;
            harvestableNode.remainingYield = maxYield;
            SyncVisual();
        }
    }

    private void SyncVisual()
    {
        if (berriesRoot != null)
        {
            berriesRoot.gameObject.SetActive(HasBerries);
        }
    }

    private void ResolveReferences()
    {
        if (harvestableNode == null) harvestableNode = GetComponent<HarvestableNode>();
        if (berriesRoot == null)
        {
            Transform found = transform.Find("Berries");
            if (found != null) berriesRoot = found;
        }
    }
}
