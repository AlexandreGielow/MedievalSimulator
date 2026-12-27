using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Tracks village population vs. total housing capacity and spawns new immigrant
/// villagers each new month (or on pressing 'I' for quick testing) when housing is available.
/// </summary>
public class ImmigrationManager : MonoBehaviour
{
    private static readonly List<HouseBuilding> RegisteredHouses = new List<HouseBuilding>();

    public static ImmigrationManager Instance { get; private set; }

    [Header("Spawning References")]
    public GameObject villagerPrefab;
    public Transform villagersParent;
    public Transform spawnAnchor;
    public Material[] tunicMaterials;

    [Header("Spawn Settings")]
    [SerializeField] private float spawnOffsetRadius = 3.0f;
    [SerializeField] private float navMeshSampleRadius = 6.0f;

    [Header("Runtime Counter")]
    [SerializeField] private int nextVillagerNumber = 4;

    public event Action OnPopulationOrHousingChanged;

    public int NextVillagerNumber
    {
        get => nextVillagerNumber;
        set => nextVillagerNumber = Mathf.Max(1, value);
    }

    public int CurrentPopulation
    {
        get
        {
            RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
            return all.Length;
        }
    }

    public int TotalHousingCapacity
    {
        get
        {
            int cap = 0;
            for (int i = RegisteredHouses.Count - 1; i >= 0; i--)
            {
                HouseBuilding h = RegisteredHouses[i];
                if (h == null)
                {
                    RegisteredHouses.RemoveAt(i);
                    continue;
                }

                if (h.isActiveAndEnabled)
                {
                    cap += h.maxResidents;
                }
            }

            return cap;
        }
    }

    public int TotalFreeSlots
    {
        get
        {
            int free = 0;
            for (int i = RegisteredHouses.Count - 1; i >= 0; i--)
            {
                HouseBuilding h = RegisteredHouses[i];
                if (h == null)
                {
                    RegisteredHouses.RemoveAt(i);
                    continue;
                }

                if (h.isActiveAndEnabled)
                {
                    free += h.GetFreeSlots();
                }
            }

            return free;
        }
    }

    public static void RegisterHouse(HouseBuilding house)
    {
        if (house != null && !RegisteredHouses.Contains(house))
        {
            RegisteredHouses.Add(house);
            NotifyStateChanged();
        }
    }

    public static void UnregisterHouse(HouseBuilding house)
    {
        if (house != null && RegisteredHouses.Remove(house))
        {
            NotifyStateChanged();
        }
    }

    public static void NotifyStateChanged()
    {
        if (Instance != null)
        {
            Instance.OnPopulationOrHousingChanged?.Invoke();
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResolveReferences();
    }

    private void OnEnable()
    {
        BindTimeManager();
    }

    private void Start()
    {
        ResolveReferences();
        BindTimeManager();
        SyncNextVillagerNumberFromScene();
        NotifyStateChanged();
    }

    private void OnDisable()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnNewMonth -= HandleNewMonth;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.iKey.wasPressedThisFrame)
        {
            DebugSpawnImmigrant();
        }
    }

    [ContextMenu("Debug Spawn Immigrant")]
    public void DebugSpawnImmigrant()
    {
        TrySpawnImmigrant(true);
    }

    private void HandleNewMonth(int newMonth)
    {
        TrySpawnImmigrant(false);
    }

    public bool TrySpawnImmigrant(bool showToastWhenFull)
    {
        ResolveReferences();

        if (VillageFoodManager.Instance != null && VillageFoodManager.Instance.IsStarving)
        {
            if (showToastWhenFull)
            {
                InventoryHUD.ShowStatusMessage("Cannot attract immigrants while starving!", 2.5f);
            }
            return false;
        }

        HouseBuilding targetHouse = FindFirstHouseWithOpenSlot();
        if (targetHouse == null)
        {
            Debug.Log("[ImmigrationManager] No free housing for immigration.");
            if (showToastWhenFull)
            {
                InventoryHUD.ShowStatusMessage("No free housing for immigration!", 2.5f);
            }

            return false;
        }

        if (villagerPrefab == null)
        {
            Debug.LogWarning("[ImmigrationManager] Cannot spawn immigrant: villagerPrefab is not assigned.");
            return false;
        }

        Vector3 spawnPos = FindSpawnPositionNearCampfire();
        string villagerName = $"Villager_{nextVillagerNumber}";
        nextVillagerNumber++;

        int tunicIdx = PickRandomTunicIndex();
        RTSVillager spawned = SpawnVillagerInternal(villagerName, spawnPos, Quaternion.identity, null, tunicIdx, true);
        if (spawned == null)
        {
            return false;
        }

        targetHouse.TryAssignResident(spawned);
        NotifyStateChanged();

        string msg = $"New villager arrived! ({villagerName})";
        Debug.Log($"[ImmigrationManager] {msg}");
        InventoryHUD.ShowStatusMessage(msg, 3f);
        return true;
    }

    public RTSVillager SpawnSavedDynamicVillager(
        string villagerName,
        string savedId,
        Vector3 position,
        Quaternion rotation,
        int tunicMaterialIndex)
    {
        ResolveReferences();
        if (villagerPrefab == null)
        {
            Debug.LogWarning("[ImmigrationManager] Cannot restore dynamic villager: villagerPrefab is not assigned.");
            return null;
        }

        RTSVillager spawned = SpawnVillagerInternal(villagerName, position, rotation, savedId, tunicMaterialIndex, true);
        SyncNextVillagerNumberFromScene();
        NotifyStateChanged();
        return spawned;
    }

    private RTSVillager SpawnVillagerInternal(
        string villagerName,
        Vector3 spawnPos,
        Quaternion spawnRot,
        string forcedId,
        int tunicIdx,
        bool isDynamic)
    {
        EnsureVillagersParent();

        GameObject go = Instantiate(villagerPrefab, spawnPos, spawnRot, villagersParent);
        go.name = string.IsNullOrEmpty(villagerName) ? $"Villager_{nextVillagerNumber++}" : villagerName;

        SaveableEntity saveEntity = go.GetComponent<SaveableEntity>();
        if (saveEntity == null)
        {
            saveEntity = go.AddComponent<SaveableEntity>();
        }

        if (!string.IsNullOrEmpty(forcedId))
        {
            saveEntity.SetId(forcedId);
        }
        else
        {
            saveEntity.EnsureId();
        }

        RTSVillager villager = go.GetComponent<RTSVillager>();
        if (villager != null)
        {
            villager.isDynamicallySpawned = isDynamic;
            villager.tunicMaterialIndex = tunicIdx;
        }

        ApplyTunicMaterial(go, tunicIdx);

        NavMeshAgent agent = go.GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.Warp(spawnPos);
        }

        return villager;
    }

    public void ApplyTunicMaterial(GameObject villagerGo, int index)
    {
        if (villagerGo == null)
        {
            return;
        }

        VillagerAppearance appearance = villagerGo.GetComponent<VillagerAppearance>();
        if (appearance != null)
        {
            appearance.ApplyPresetAndTint(index);
            return;
        }

        if (tunicMaterials == null || tunicMaterials.Length == 0)
        {
            return;
        }

        int clamped = Mathf.Clamp(index, 0, tunicMaterials.Length - 1);
        Material mat = tunicMaterials[clamped];
        if (mat == null)
        {
            return;
        }

        MeshRenderer renderer = villagerGo.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = mat;
        }
    }

    private int PickRandomTunicIndex()
    {
        if (tunicMaterials == null || tunicMaterials.Length == 0)
        {
            return -1;
        }

        return UnityEngine.Random.Range(0, tunicMaterials.Length);
    }

    private HouseBuilding FindFirstHouseWithOpenSlot()
    {
        for (int i = RegisteredHouses.Count - 1; i >= 0; i--)
        {
            HouseBuilding h = RegisteredHouses[i];
            if (h == null)
            {
                RegisteredHouses.RemoveAt(i);
                continue;
            }

            if (h.isActiveAndEnabled && h.HasAvailableSlot())
            {
                return h;
            }
        }

        return null;
    }

    private Vector3 FindSpawnPositionNearCampfire()
    {
        Vector3 anchor = spawnAnchor != null ? spawnAnchor.position : Vector3.zero;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float dist = UnityEngine.Random.Range(2.2f, spawnOffsetRadius + 1.5f);
            Vector3 candidate = anchor + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
            {
                return new Vector3(hit.position.x, hit.position.y + 1.0f, hit.position.z);
            }
        }

        return new Vector3(anchor.x + 2.5f, 1.0f, anchor.z - 2.5f);
    }

    private void SyncNextVillagerNumberFromScene()
    {
        int highest = 3;
        RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            string n = all[i].name;
            if (n.StartsWith("Villager_", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(n.Substring("Villager_".Length), out int parsed) &&
                parsed > highest)
            {
                highest = parsed;
            }
        }

        nextVillagerNumber = Mathf.Max(nextVillagerNumber, highest + 1);
    }

    private void BindTimeManager()
    {
        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindFirstObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.OnNewMonth -= HandleNewMonth;
            tm.OnNewMonth += HandleNewMonth;
        }
    }

    private void EnsureVillagersParent()
    {
        if (villagersParent != null)
        {
            return;
        }

        GameObject existing = GameObject.Find("Villagers");
        if (existing != null)
        {
            villagersParent = existing.transform;
            return;
        }

        villagersParent = new GameObject("Villagers").transform;
    }

    private void ResolveReferences()
    {
        if (spawnAnchor == null)
        {
            GameObject cf = GameObject.Find("Campfire");
            if (cf != null)
            {
                spawnAnchor = cf.transform;
            }
        }

        if (villagersParent == null)
        {
            GameObject vp = GameObject.Find("Villagers");
            if (vp != null)
            {
                villagersParent = vp.transform;
            }
        }
    }
}
