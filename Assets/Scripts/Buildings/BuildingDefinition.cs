using UnityEngine;

public enum BuildingCategory
{
    Economy,
    Storage,
    Military,
    Housing,
    Defense
}

/// <summary>
/// Data-driven blueprint defining a buildable medieval landmark.
/// </summary>
[CreateAssetMenu(fileName = "NewBuildingDefinition", menuName = "MedievalSimulator/Building Definition")]
public class BuildingDefinition : ScriptableObject
{
    [Header("Identity")]
    public string buildingName = "New Building";
    public BuildingCategory category = BuildingCategory.Economy;

    [Header("Construction Cost")]
    [Min(0)] public int woodCost = 4;
    [Min(0)] public int stoneCost = 0;

    [Header("Placement & Prefab")]
    public Vector3 footprintSize = new Vector3(3f, 2.5f, 3f);
    public GameObject prefab;

    [Header("Storage & Progression")]
    public bool hasInventory = false;
    [Min(0)] public int baseStorageCapacity = 20;
    [Min(1)] public int maxLevel = 3;

    public bool CanAfford(Inventory stockpile)
    {
        if (stockpile == null)
        {
            return false;
        }

        if (woodCost > 0 && !stockpile.HasAmount(ResourceType.Wood, woodCost))
        {
            return false;
        }

        if (stoneCost > 0 && !stockpile.HasAmount(ResourceType.Stone, stoneCost))
        {
            return false;
        }

        return true;
    }

    public bool ConsumeCost(Inventory stockpile)
    {
        if (!CanAfford(stockpile))
        {
            return false;
        }

        if (woodCost > 0)
        {
            stockpile.Remove(ResourceType.Wood, woodCost);
        }

        if (stoneCost > 0)
        {
            stockpile.Remove(ResourceType.Stone, stoneCost);
        }

        return true;
    }

    public string GetCostLabel()
    {
        if (woodCost > 0 && stoneCost > 0)
        {
            return $"{woodCost}W {stoneCost}S";
        }

        if (stoneCost > 0)
        {
            return $"{stoneCost}S";
        }

        return $"{woodCost}W";
    }
}
