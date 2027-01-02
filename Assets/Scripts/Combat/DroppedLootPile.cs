using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Recoverable loot pile dropped when a loaded enemy LootCarrier is intercepted and killed.
/// Exposes a local Inventory + StorageNode (ProducerBuffer) so idle villagers and Dedicated
/// Haulers automatically haul the stolen goods straight back to village storage.
/// </summary>
public class DroppedLootPile : MonoBehaviour
{
    public static readonly List<DroppedLootPile> ActivePiles = new List<DroppedLootPile>(8);

    public ResourceType resourceType = ResourceType.Food;
    public int initialAmount;

    private Inventory _inventory;
    private StorageNode _storageNode;

    private static Material _crateWoodMat;
    private static Material _sackClothMat;
    private static Material _goldTrimMat;

    public int RemainingAmount => _inventory != null ? _inventory.GetAmount(resourceType) : 0;

    public static DroppedLootPile Spawn(Vector3 worldPos, ResourceType type, int amount)
    {
        if (amount <= 0) return null;

        worldPos.y = TerrainUtility.SampleHeight(worldPos);
        GameObject go = new GameObject($"DroppedLootPile_{type}_{amount}");
        go.transform.position = worldPos;

        DroppedLootPile pile = go.AddComponent<DroppedLootPile>();
        pile.Initialize(type, amount);
        return pile;
    }

    private void Initialize(ResourceType type, int amount)
    {
        resourceType = type;
        initialAmount = amount;

        _inventory = gameObject.AddComponent<Inventory>();
        _inventory.maxCapacity = Mathf.Max(50, amount);
        _inventory.Add(type, amount);
        _inventory.OnInventoryChanged += HandleInventoryChanged;

        _storageNode = gameObject.AddComponent<StorageNode>();
        _storageNode.factionId = FactionUtility.Player1FactionId;
        _storageNode.role = StorageRole.ProducerBuffer;
        _storageNode.inventory = _inventory;
        _storageNode.acceptedResources = new[] { type };
        _storageNode.minPickupItems = 1;
        _storageNode.pickupFillRatio = 0.05f;

        BoxCollider col = gameObject.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.35f, 0f);
        col.size = new Vector3(1.4f, 0.7f, 1.4f);
        col.isTrigger = true;

        BuildPileVisual();
    }

    private void OnEnable()
    {
        if (!ActivePiles.Contains(this)) ActivePiles.Add(this);
    }

    private void OnDisable()
    {
        ActivePiles.Remove(this);
    }

    private void OnDestroy()
    {
        ActivePiles.Remove(this);
        if (_inventory != null)
        {
            _inventory.OnInventoryChanged -= HandleInventoryChanged;
        }
    }

    private void HandleInventoryChanged(ResourceType _, int __)
    {
        if (_inventory == null || _inventory.TotalItems <= 0)
        {
            InventoryHUD.ShowStatusMessage($"Recovered all stolen {resourceType}!", 2.4f);
            Destroy(gameObject);
        }
    }

    private void BuildPileVisual()
    {
        EnsureMaterials();

        SpawnProp("LootCrate_1", PrimitiveType.Cube, new Vector3(-0.28f, 0.24f,  0.12f), new Vector3(0f, 18f, 0f), new Vector3(0.55f, 0.48f, 0.48f), _crateWoodMat);
        SpawnProp("LootCrate_2", PrimitiveType.Cube, new Vector3( 0.28f, 0.20f, -0.14f), new Vector3(0f, -26f, 0f), new Vector3(0.48f, 0.40f, 0.44f), _crateWoodMat);
        SpawnProp("LootSack_1", PrimitiveType.Sphere, new Vector3( 0.05f, 0.56f,  0.04f), Vector3.zero, new Vector3(0.52f, 0.38f, 0.46f), _sackClothMat);
        SpawnProp("LootBeaconRing", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), Vector3.zero, new Vector3(1.45f, 0.02f, 1.45f), _goldTrimMat);
    }

    private void SpawnProp(string propName, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = propName;
        part.transform.SetParent(transform, false);
        part.transform.localPosition = pos;
        part.transform.localEulerAngles = euler;
        part.transform.localScale = scale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static void EnsureMaterials()
    {
        if (_crateWoodMat != null) return;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        _crateWoodMat = new Material(lit);
        _crateWoodMat.SetColor("_BaseColor", new Color(0.54f, 0.38f, 0.21f));
        _crateWoodMat.SetFloat("_Smoothness", 0.14f);
        _crateWoodMat.enableInstancing = true;

        _sackClothMat = new Material(lit);
        _sackClothMat.SetColor("_BaseColor", new Color(0.76f, 0.68f, 0.48f));
        _sackClothMat.SetFloat("_Smoothness", 0.12f);
        _sackClothMat.enableInstancing = true;

        _goldTrimMat = new Material(lit);
        _goldTrimMat.SetColor("_BaseColor", new Color(0.92f, 0.74f, 0.22f));
        _goldTrimMat.SetFloat("_Smoothness", 0.22f);
        _goldTrimMat.enableInstancing = true;
    }
}
