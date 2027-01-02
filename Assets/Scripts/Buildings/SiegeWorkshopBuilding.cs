using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Buildable Military Siege Workshop that constructs player-controlled Battering Rams
/// and Mangonel Catapults using Planks, Iron Ingots / Cut Stone, and Gold.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class SiegeWorkshopBuilding : MonoBehaviour
{
    public const int RamPlanksCost = 10;
    public const int RamIngotsCost = 4;
    public const int RamGoldCost = 20;
    public const float RamBuildSeconds = 42f;

    public const int MangonelPlanksCost = 12;
    public const int MangonelCutStoneCost = 6;
    public const int MangonelGoldCost = 30;
    public const float MangonelBuildSeconds = 55f;

    public const int TrebuchetPlanksCost = 18;
    public const int TrebuchetCutStoneCost = 10;
    public const int TrebuchetGoldCost = 45;
    public const float TrebuchetBuildSeconds = 65f;

    public const int BallistaPlanksCost = 8;
    public const int BallistaIngotsCost = 4;
    public const int BallistaGoldCost = 20;
    public const float BallistaBuildSeconds = 32f;

    [Header("References")]
    public EntityLevel entityLevel;
    public Transform spawnPoint;
    public GameObject batteringRamPrefab;
    public GameObject mangonelPrefab;
    public GameObject trebuchetPrefab;
    public GameObject ballistaPrefab;

    [Header("Runtime Queue State")]
    [SerializeField] private bool isBuilding;
    [SerializeField] private SiegeEngineType buildingType;
    [SerializeField] private float buildProgress;
    [SerializeField] private float buildDuration = 12f;

    private Inventory _stockpile;

    public bool IsBuilding => isBuilding;
    public SiegeEngineType BuildingType => buildingType;
    public float NormalizedProgress => buildDuration > 0.01f ? Mathf.Clamp01(buildProgress / buildDuration) : 0f;

    private void Awake()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        if (spawnPoint == null) spawnPoint = transform.Find("SpawnPoint");
        ResolveStockpile();
    }

    private void Update()
    {
        if (!isBuilding) return;

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;
        float speedMult = tm != null ? Mathf.Max(0.1f, tm.speedMultiplier) : 1f;
        float levelBonus = 1f + ((entityLevel != null ? entityLevel.level - 1 : 0) * 0.20f);

        buildProgress += Time.deltaTime * speedMult * levelBonus;
        if (buildProgress >= buildDuration)
        {
            CompleteBuild();
        }
    }

    public bool CanAfford(SiegeEngineType type)
    {
        ResolveStockpile();
        switch (type)
        {
            case SiegeEngineType.Mangonel:
                return VillageStockpile.Has(ResourceType.Planks, MangonelPlanksCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.CutStone, MangonelCutStoneCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.Gold, MangonelGoldCost, _stockpile);
            case SiegeEngineType.Trebuchet:
                return VillageStockpile.Has(ResourceType.Planks, TrebuchetPlanksCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.CutStone, TrebuchetCutStoneCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.Gold, TrebuchetGoldCost, _stockpile);
            case SiegeEngineType.Ballista:
                return VillageStockpile.Has(ResourceType.Planks, BallistaPlanksCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.IronIngot, BallistaIngotsCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.Gold, BallistaGoldCost, _stockpile);
            default:
                return VillageStockpile.Has(ResourceType.Planks, RamPlanksCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.IronIngot, RamIngotsCost, _stockpile)
                    && VillageStockpile.Has(ResourceType.Gold, RamGoldCost, _stockpile);
        }
    }

    public bool TryStartBuild(SiegeEngineType type)
    {
        if (isBuilding)
        {
            InventoryHUD.ShowStatusMessage("Siege Workshop is already constructing an engine!", 2.0f);
            return false;
        }

        if (!CanAfford(type))
        {
            string need;
            switch (type)
            {
                case SiegeEngineType.Mangonel:  need = $"{MangonelPlanksCost} Planks, {MangonelCutStoneCost} Cut Stone, {MangonelGoldCost} Gold"; break;
                case SiegeEngineType.Trebuchet: need = $"{TrebuchetPlanksCost} Planks, {TrebuchetCutStoneCost} Cut Stone, {TrebuchetGoldCost} Gold"; break;
                case SiegeEngineType.Ballista:  need = $"{BallistaPlanksCost} Planks, {BallistaIngotsCost} Iron Ingots, {BallistaGoldCost} Gold"; break;
                default:                        need = $"{RamPlanksCost} Planks, {RamIngotsCost} Iron Ingots, {RamGoldCost} Gold"; break;
            }
            InventoryHUD.ShowStatusMessage($"Need {need} to build {type}!", 2.6f);
            return false;
        }

        ResolveStockpile();
        switch (type)
        {
            case SiegeEngineType.Mangonel:
                VillageStockpile.Remove(ResourceType.Planks, MangonelPlanksCost, _stockpile);
                VillageStockpile.Remove(ResourceType.CutStone, MangonelCutStoneCost, _stockpile);
                VillageStockpile.Remove(ResourceType.Gold, MangonelGoldCost, _stockpile);
                buildDuration = MangonelBuildSeconds;
                break;
            case SiegeEngineType.Trebuchet:
                VillageStockpile.Remove(ResourceType.Planks, TrebuchetPlanksCost, _stockpile);
                VillageStockpile.Remove(ResourceType.CutStone, TrebuchetCutStoneCost, _stockpile);
                VillageStockpile.Remove(ResourceType.Gold, TrebuchetGoldCost, _stockpile);
                buildDuration = TrebuchetBuildSeconds;
                break;
            case SiegeEngineType.Ballista:
                VillageStockpile.Remove(ResourceType.Planks, BallistaPlanksCost, _stockpile);
                VillageStockpile.Remove(ResourceType.IronIngot, BallistaIngotsCost, _stockpile);
                VillageStockpile.Remove(ResourceType.Gold, BallistaGoldCost, _stockpile);
                buildDuration = BallistaBuildSeconds;
                break;
            default:
                VillageStockpile.Remove(ResourceType.Planks, RamPlanksCost, _stockpile);
                VillageStockpile.Remove(ResourceType.IronIngot, RamIngotsCost, _stockpile);
                VillageStockpile.Remove(ResourceType.Gold, RamGoldCost, _stockpile);
                buildDuration = RamBuildSeconds;
                break;
        }

        buildingType = type;
        buildProgress = 0f;
        isBuilding = true;
        VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.85f);
        InventoryHUD.ShowStatusMessage($"Siege Workshop started constructing {type}!", 2.2f);
        return true;
    }

    public GameObject ResolvePrefab(SiegeEngineType type)
    {
        switch (type)
        {
            case SiegeEngineType.Mangonel:  return mangonelPrefab != null ? mangonelPrefab : Resources.Load<GameObject>("Siege/PlayerMangonel");
            case SiegeEngineType.Trebuchet: return trebuchetPrefab != null ? trebuchetPrefab : Resources.Load<GameObject>("Siege/PlayerTrebuchet");
            case SiegeEngineType.Ballista:  return ballistaPrefab != null ? ballistaPrefab : Resources.Load<GameObject>("Siege/PlayerBallista");
            default:                        return batteringRamPrefab != null ? batteringRamPrefab : Resources.Load<GameObject>("Siege/PlayerBatteringRam");
        }
    }

    private void CompleteBuild()
    {
        isBuilding = false;
        buildProgress = 0f;

        GameObject prefab = ResolvePrefab(buildingType);
        if (prefab == null)
        {
            Debug.LogWarning($"[SiegeWorkshopBuilding] Missing prefab for {buildingType}.");
            return;
        }

        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : (transform.position + transform.forward * 4.2f);
        spawnPos.y = TerrainUtility.SampleHeight(spawnPos);
        if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            spawnPos = hit.position;
        }

        Transform unitsParent = GameObject.Find("[Units]")?.transform;
        GameObject spawned = Instantiate(prefab, spawnPos, transform.rotation, unitsParent);
        spawned.name = $"{buildingType}_{PlayerSiegeUnit.ActiveSiegeUnits.Count + 1}";

        PlayerSiegeUnit siege = spawned.GetComponent<PlayerSiegeUnit>();
        if (siege != null)
        {
            siege.engineType = buildingType;
            siege.factionId = GameCommandDispatcher.LocalPlayerFactionId;
            siege.ApplyTypeStats();
        }

        SaveableEntity se = spawned.GetComponent<SaveableEntity>();
        if (se == null) se = spawned.AddComponent<SaveableEntity>();
        se.EnsureId();

        NavMeshAgent agent = spawned.GetComponent<NavMeshAgent>();
        if (agent != null) agent.Warp(spawnPos);

        VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, spawnPos, 0.95f);
        VillageToastHUD.Push("Siege Engine Ready!", $"{buildingType} rolled out of the Siege Workshop.", ToastCategory.Info, spawnPos, duration: 7f);
    }

    private void ResolveStockpile()
    {
        if (_stockpile != null) return;
        _stockpile = VillageStockpile.ResolveMainInventory();
    }
}
