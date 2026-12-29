using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cattle / Sheep Pasture building that steadily produces Meat into its local StorageNode
/// ProducerBuffer for haulers and village food variety. Scales output rate with EntityLevel
/// and slows slightly during Winter.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(StorageNode))]
public class LivestockPastureBuilding : MonoBehaviour
{
    public static readonly List<LivestockPastureBuilding> ActivePastures = new List<LivestockPastureBuilding>(16);

    [Header("References")]
    public EntityLevel entityLevel;
    public Inventory bufferInventory;
    public StorageNode storageNode;

    [Header("Production Settings")]
    [Min(2f)] public float meatCycleSeconds = 20f;
    [Min(1)] public int meatPerCycle = 2;
    [Min(1)] public int woolPerCycle = 2;

    [Header("Runtime State")]
    [SerializeField] private float productionProgress;

    public float NormalizedProgress => Mathf.Clamp01(productionProgress / Mathf.Max(1f, meatCycleSeconds));

    private void Awake()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (bufferInventory == null) bufferInventory = GetComponent<Inventory>();
        if (storageNode == null) storageNode = GetComponent<StorageNode>();
    }

    private void OnEnable()
    {
        if (!ActivePastures.Contains(this)) ActivePastures.Add(this);
    }

    private void OnDisable()
    {
        ActivePastures.Remove(this);
    }

    private void Update()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;
        if (storageNode != null && !storageNode.HasSpaceFor(ResourceType.Meat, 1) && !storageNode.HasSpaceFor(ResourceType.Wool, 1)) return;

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float seasonMult = (tm != null && tm.IsWinter) ? 0.65f : 1.0f;
        float lvlMult = entityLevel != null ? entityLevel.GetEfficiencyMultiplier() : 1f;

        productionProgress += Time.deltaTime * timeMult * seasonMult * lvlMult;
        if (productionProgress >= Mathf.Max(1f, meatCycleSeconds))
        {
            productionProgress -= Mathf.Max(1f, meatCycleSeconds);
            if (bufferInventory != null)
            {
                bufferInventory.Add(ResourceType.Meat, meatPerCycle);
                bufferInventory.Add(ResourceType.Leather, 1);
                bufferInventory.Add(ResourceType.Wool, woolPerCycle);
            }
        }
    }
}
