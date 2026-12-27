using UnityEngine;

/// <summary>
/// Seeds the initial village stockpile with starter resources once on a fresh session.
/// Does not overwrite values restored by SaveGameManager.LoadGame().
/// </summary>
public class StarterResources : MonoBehaviour
{
    [Header("References")]
    public Inventory stockpileInventory;

    [Header("Starting Stockpile Amounts")]
    [Min(0)] public int startingWood = 20;
    [Min(0)] public int startingStone = 20;
    [Min(0)] public int startingIron = 20;
    [Min(0)] public int startingFood = 20;

    private bool _hasSeeded;

    private void Start()
    {
        if (_hasSeeded)
        {
            return;
        }

        _hasSeeded = true;

        if (stockpileInventory == null)
        {
            GameObject wp = GameObject.Find("Woodpile");
            if (wp != null)
            {
                stockpileInventory = wp.GetComponent<Inventory>();
            }
        }

        if (stockpileInventory == null)
        {
            return;
        }

        // Only seed on a clean/empty new session.
        if (stockpileInventory.TotalItems > 0)
        {
            return;
        }

        if (startingWood > 0) stockpileInventory.Add(ResourceType.Wood, startingWood);
        if (startingStone > 0) stockpileInventory.Add(ResourceType.Stone, startingStone);
        if (startingIron > 0) stockpileInventory.Add(ResourceType.Iron, startingIron);
        if (startingFood > 0) stockpileInventory.Add(ResourceType.Food, startingFood);
    }
}
