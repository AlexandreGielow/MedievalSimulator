using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Spawns enemy raider squads on demand (HUD 'Raid!' button or F8 hotkey) or optionally on a schedule.
/// If a Wooden Bridge spans the river, raiders spawn across the eastern hills to test bridge choke points;
/// otherwise they emerge from the northern/western treeline toward the village defenses.
/// </summary>
public class RaidManager : MonoBehaviour
{
    public static RaidManager Instance { get; private set; }

    [Header("References")]
    public GameObject raiderPrefab;
    public Transform enemiesParent;

    [Header("Wave Settings")]
    public int baseRaidersPerWave = 3;
    public int maxRaidersPerWave = 7;
    public bool enableScheduledRaids = false;
    public int daysBetweenScheduledRaids = 4;

    [Header("Runtime State")]
    [SerializeField] private int waveNumber = 0;

    public int WaveNumber => waveNumber;
    public int ActiveRaiderCount => EnemyUnit.ActiveEnemies.Count;

    private int _daysSinceLastRaid;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureEnemiesParent();
    }

    private void OnEnable()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
            TimeManager.Instance.OnDayChanged += HandleDayChanged;
        }
    }

    private void Start()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
            TimeManager.Instance.OnDayChanged += HandleDayChanged;
        }
    }

    private void OnDisable()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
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
        if (keyboard != null && keyboard.f8Key.wasPressedThisFrame)
        {
            SpawnRaiderWave();
        }
    }

    [ContextMenu("Spawn Raider Wave")]
    public void SpawnRaiderWave()
    {
        if (raiderPrefab == null)
        {
            Debug.LogWarning("[RaidManager] Cannot spawn raid: raiderPrefab is not assigned.");
            InventoryHUD.ShowStatusMessage("Missing Raider prefab!", 2.5f);
            return;
        }

        EnsureEnemiesParent();
        waveNumber++;
        int count = Mathf.Clamp(baseRaidersPerWave + (waveNumber - 1), 1, maxRaidersPerWave);

        Vector3 spawnOrigin = PickRaidSpawnOrigin();
        int spawned = 0;

        for (int i = 0; i < count; i++)
        {
            float angle = (Mathf.PI * 2f / count) * i;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.2f;
            Vector3 candidate = spawnOrigin + offset;
            candidate.y = TerrainUtility.SampleHeight(candidate);

            Vector3 finalPos = candidate;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 10f, NavMesh.AllAreas))
            {
                finalPos = new Vector3(hit.position.x, hit.position.y + 1.0f, hit.position.z);
            }
            else
            {
                finalPos.y += 1.0f;
            }

            GameObject go = Instantiate(raiderPrefab, finalPos, Quaternion.identity, enemiesParent);
            go.name = $"Raider_W{waveNumber}_{i + 1}";

            NavMeshAgent agent = go.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.Warp(finalPos);
            }

            EnemyUnit enemy = go.GetComponent<EnemyUnit>();
            if (enemy != null)
            {
                // Slight mix of swords and axes across raiders.
                enemy.weaponType = (i % 3 == 2) ? ToolType.Axe : ToolType.Sword;
            }

            spawned++;
        }

        if (spawned > 0)
        {
            string flank = spawnOrigin.x > 25f ? "across the eastern river!" : "from the forest hills!";
            InventoryHUD.ShowStatusMessage($"Raid Wave {waveNumber}: {spawned} raiders approaching {flank}", 4.0f);
            Debug.Log($"[RaidManager] Spawned Wave {waveNumber} ({spawned} raiders) near {spawnOrigin}.");
        }
    }

    private Vector3 PickRaidSpawnOrigin()
    {
        // If the player built a Wooden Bridge across the river, spawn raiders on the eastern hills
        // so they naturally funnel across the bridge choke point!
        BridgeStructure[] bridges = FindObjectsByType<BridgeStructure>(FindObjectsSortMode.None);
        if (bridges != null && bridges.Length > 0 && bridges[0] != null)
        {
            Vector3 bridgePos = bridges[0].transform.position;
            float eastX = Mathf.Clamp(bridgePos.x + 16f, 38f, 54f);
            float eastZ = Mathf.Clamp(bridgePos.z + Random.Range(-10f, 10f), -42f, 42f);
            Vector3 eastCandidate = new Vector3(eastX, TerrainUtility.SampleHeight(new Vector3(eastX, 0f, eastZ)), eastZ);
            if (NavMesh.SamplePosition(eastCandidate, out NavMeshHit hit, 12f, NavMesh.AllAreas))
            {
                return hit.position;
            }
        }

        // Otherwise spawn from the northern/western rolling treeline (west of the river).
        Vector3[] westFlanks =
        {
            new Vector3(-36f, 0f,  26f),
            new Vector3(-38f, 0f, -18f),
            new Vector3(-10f, 0f,  38f),
            new Vector3( -8f, 0f, -38f)
        };

        Vector3 chosen = westFlanks[Random.Range(0, westFlanks.Length)];
        chosen.y = TerrainUtility.SampleHeight(chosen);
        if (NavMesh.SamplePosition(chosen, out NavMeshHit westHit, 12f, NavMesh.AllAreas))
        {
            return westHit.position;
        }

        return chosen;
    }

    private void HandleDayChanged(int month, int day)
    {
        if (!enableScheduledRaids)
        {
            return;
        }

        _daysSinceLastRaid++;
        if (_daysSinceLastRaid >= Mathf.Max(1, daysBetweenScheduledRaids))
        {
            _daysSinceLastRaid = 0;
            SpawnRaiderWave();
        }
    }

    private void EnsureEnemiesParent()
    {
        if (enemiesParent != null)
        {
            return;
        }

        GameObject existing = GameObject.Find("Enemies");
        if (existing != null)
        {
            enemiesParent = existing.transform;
            return;
        }

        GameObject unitsGroup = GameObject.Find("[Units]");
        GameObject enemiesGo = new GameObject("Enemies");
        if (unitsGroup != null)
        {
            enemiesGo.transform.SetParent(unitsGroup.transform, false);
        }

        enemiesParent = enemiesGo.transform;
    }
}
