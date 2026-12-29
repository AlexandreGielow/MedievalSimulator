using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Forester's Lodge building: assigned Forester villagers walk out into nearby open
/// ground around the lodge, plant TreeSapling prefabs (which grow via PlantableTreeGrowth
/// into mature HarvestableTree instances yielding >= 5 Wood), and earn Woodcutting XP.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class ForesterLodgeBuilding : MonoBehaviour
{
    [Header("References")]
    public EntityLevel entityLevel;
    public GameObject saplingPrefab;

    [Header("Planting Settings")]
    [Min(3f)] public float minPlantRadius = 5.5f;
    [Min(8f)] public float maxPlantRadius = 22f;
    [Min(2f)] public float minTreeSpacing = 3.8f;
    [Min(2f)] public float plantWorkSeconds = 4.5f;
    [Min(1)] public int xpPerSaplingPlanted = 10;

    [Header("Forester Slots")]
    [Min(1)] public int maxForesters = 2;
    public List<RTSVillager> activeForesters = new List<RTSVillager>();

    [Header("Runtime Stats")]
    [SerializeField] private int treesPlantedCount;

    public int TreesPlantedCount => treesPlantedCount;

    public int ActiveForesterCount
    {
        get
        {
            PruneNullForesters();
            return activeForesters.Count;
        }
    }

    public event Action OnForesterStateChanged;

    private void Awake()
    {
        ResolveReferences();
        SyncCapacityFromLevel();
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
            entityLevel.OnLevelChanged += HandleLevelChanged;
        }
        SyncCapacityFromLevel();
    }

    private void OnDisable()
    {
        if (entityLevel != null)
        {
            entityLevel.OnLevelChanged -= HandleLevelChanged;
        }
    }

    public bool TryRegisterForester(RTSVillager villager)
    {
        if (villager == null || !villager.IsAlive) return false;
        SyncCapacityFromLevel();
        PruneNullForesters();

        if (!activeForesters.Contains(villager))
        {
            if (activeForesters.Count >= maxForesters)
            {
                return false;
            }

            activeForesters.Add(villager);
        }

        OnForesterStateChanged?.Invoke();
        return true;
    }

    public void UnregisterForester(RTSVillager villager)
    {
        if (villager == null) return;
        activeForesters.Remove(villager);
        OnForesterStateChanged?.Invoke();
    }

    /// <summary>
    /// Finds a valid open terrain position around this Forester's Lodge suitable for planting a sapling.
    /// Avoids water, dirt roads, steep cliffs, village clearing center, buildings, ore nodes, and existing trees.
    /// </summary>
    public bool TryFindPlantSpot(out Vector3 spot)
    {
        spot = transform.position;
        ResolveSaplingPrefab();
        if (saplingPrefab == null) return false;

        float effectiveMaxRadius = maxPlantRadius + ((entityLevel != null ? entityLevel.level - 1 : 0) * 4f);

        float mapLimit = 168f;
        Terrain activeTerrain = Terrain.activeTerrain;
        if (activeTerrain != null && activeTerrain.terrainData != null)
        {
            mapLimit = Mathf.Min(activeTerrain.terrainData.size.x, activeTerrain.terrainData.size.z) * 0.5f - 10f;
        }

        Vector3 villageCenter = KeepBuilding.Instance != null ? KeepBuilding.Instance.transform.position : Vector3.zero;

        for (int attempt = 0; attempt < 28; attempt++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float dist = UnityEngine.Random.Range(minPlantRadius, effectiveMaxRadius);
            Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);

            if (Mathf.Abs(candidate.x) > mapLimit || Mathf.Abs(candidate.z) > mapLimit) continue;
            candidate.y = TerrainUtility.SampleHeight(candidate);

            // Keep village clearing center (Keep/Campfire hub) open.
            if (Vector2.Distance(new Vector2(candidate.x, candidate.z), new Vector2(villageCenter.x, villageCenter.z)) < 14.5f) continue;

            // Keep underwater, river, pond, dirt roads, and cliffs clear.
            if (TerrainUtility.IsUnderwater(candidate, 0.35f)) continue;
            if (Mathf.Abs(candidate.x - TerrainUtility.GetRiverCenterX(candidate.z)) < 6.4f) continue;
            if (Vector2.Distance(new Vector2(candidate.x, candidate.z), new Vector2(TerrainUtility.PondCenter.x, TerrainUtility.PondCenter.z)) < 7.6f) continue;
            if (DirtRoadSystem.GetRoadTierAt(candidate) != RoadTier.None) continue;
            if (TerrainUtility.SampleSlopeDegrees(candidate) > 22f) continue;

            if (!HasClearanceFromWorldObjects(candidate)) continue;

            spot = candidate;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Instantiates a new PlantableTreeGrowth sapling at the chosen terrain spot with a unique SaveableEntity ID.
    /// </summary>
    public bool PlantSaplingAt(Vector3 worldPos, RTSVillager planter)
    {
        ResolveSaplingPrefab();
        if (saplingPrefab == null) return false;

        worldPos.y = TerrainUtility.SampleHeight(worldPos);
        Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);

        Transform parent = FindOrCreatePlantedTreesParent();
        GameObject planted = Instantiate(saplingPrefab, worldPos, rot, parent);
        planted.name = $"ForesterSapling_{treesPlantedCount + 1}";

        SaveableEntity saveEntity = planted.GetComponent<SaveableEntity>();
        if (saveEntity == null)
        {
            saveEntity = planted.AddComponent<SaveableEntity>();
        }
        saveEntity.EnsureId();

        // Ensure planted trees yield at least 5+ Wood when mature.
        PlantableTreeGrowth growth = planted.GetComponent<PlantableTreeGrowth>();
        if (growth != null && growth.matureWoodYield < 5)
        {
            growth.matureWoodYield = 8;
        }

        treesPlantedCount++;

        if (planter != null && planter.villagerSkills != null)
        {
            planter.villagerSkills.AddXp(SkillType.Woodcutting, xpPerSaplingPlanted);
        }

        OnForesterStateChanged?.Invoke();
        return true;
    }

    public void RestoreState(int savedPlantedCount)
    {
        treesPlantedCount = Mathf.Max(0, savedPlantedCount);
        OnForesterStateChanged?.Invoke();
    }

    public string GetAssignedForestersLabel()
    {
        PruneNullForesters();
        if (activeForesters.Count == 0) return "None";
        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < activeForesters.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(activeForesters[i].name);
        }
        return sb.ToString();
    }

    public string GetStatusSummary()
    {
        if (ActiveForesterCount <= 0)
        {
            return "Idle (Right-click with villager to assign Forester)";
        }

        if (TimeManager.Instance != null && TimeManager.Instance.IsWinter)
        {
            return $"Standby (Ground frozen in Winter)  |  Planted: {treesPlantedCount}";
        }

        return $"Replanting forest nearby  |  Planted: {treesPlantedCount}";
    }

    private bool HasClearanceFromWorldObjects(Vector3 candidate)
    {
        float treeMinSq = minTreeSpacing * minTreeSpacing;
        List<HarvestableNode> woodNodes = HarvestableNode.ActiveWoodNodes;
        for (int i = 0; i < woodNodes.Count; i++)
        {
            HarvestableNode n = woodNodes[i];
            if (n == null || !n.isActiveAndEnabled) continue;
            Vector3 d = n.transform.position - candidate;
            d.y = 0f;
            if (d.sqrMagnitude < treeMinSq) return false;
        }

        // Check colliders (buildings, ore veins, stone boulders, farms).
        Collider[] hits = Physics.OverlapSphere(candidate + Vector3.up * 0.8f, 3.2f);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (c == null || TerrainUtility.IsGroundCollider(c)) continue;
            if (c.GetComponentInParent<RTSVillager>() != null) continue;
            if (c.GetComponentInParent<LandmarkInfo>() != null ||
                c.GetComponentInParent<HarvestableNode>() != null ||
                c.GetComponentInParent<DefensiveStructure>() != null)
            {
                return false;
            }
        }

        return true;
    }

    private void HandleLevelChanged(int newLevel)
    {
        SyncCapacityFromLevel();
    }

    private void SyncCapacityFromLevel()
    {
        int lvl = entityLevel != null ? entityLevel.level : 1;
        maxForesters = Mathf.Clamp(lvl + 1, 2, 4);
    }

    private void PruneNullForesters()
    {
        for (int i = activeForesters.Count - 1; i >= 0; i--)
        {
            if (activeForesters[i] == null || !activeForesters[i].IsAlive)
            {
                activeForesters.RemoveAt(i);
            }
        }
    }

    private void ResolveReferences()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
        ResolveSaplingPrefab();
    }

    private void ResolveSaplingPrefab()
    {
        if (saplingPrefab != null) return;
        SaveGameManager sgm = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
        if (sgm != null && sgm.plantedTreePrefab != null)
        {
            saplingPrefab = sgm.plantedTreePrefab;
        }
    }

    private static Transform FindOrCreatePlantedTreesParent()
    {
        GameObject env = GameObject.Find("[Environment]");
        if (env != null)
        {
            Transform planted = env.transform.Find("PlantedTrees");
            if (planted != null) return planted;
            GameObject group = new GameObject("PlantedTrees");
            group.transform.SetParent(env.transform, false);
            return group.transform;
        }

        GameObject fallback = GameObject.Find("PlantedTrees");
        return fallback != null ? fallback.transform : new GameObject("PlantedTrees").transform;
    }
}
