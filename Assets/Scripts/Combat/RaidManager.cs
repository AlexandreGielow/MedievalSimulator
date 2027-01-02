using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public enum RaidDifficulty
{
    Easy = 0,   // 75% of current village army force
    Medium = 1, // 100% of current village army force
    Hard = 2    // 125% of current village army force
}

/// <summary>
/// Spawns escalating enemy raider squads on a TimeManager-driven schedule (configured in
/// months and scaled to current village army force by Easy 75% / Medium 100% / Hard 125%)
/// or on demand via HUD 'Raid!' button / F8 hotkey.
/// Plays a synthesized medieval war horn cue and raises a directional banner alert so
/// players can jump the camera to the threatened flank and muster defenses.
/// </summary>
public class RaidManager : MonoBehaviour
{
    public static RaidManager Instance { get; private set; }

    [Header("References")]
    public GameObject raiderPrefab;
    public GameObject batteringRamPrefab;
    public Transform enemiesParent;
    public Transform enemySpawnCamp;

    [Header("Wave Settings")]
    public int baseRaidersPerWave = 3;
    public int maxRaidersPerWave = 18;
    [Min(1)] public int firstSiegeWave = 3;
    public bool enableScheduledRaids = true;
    [Tooltip("Months between scheduled raids (0 = Off / Manual only).")]
    [Min(0)] public int raidFrequencyMonths = 2;
    public RaidDifficulty raidDifficulty = RaidDifficulty.Medium;
    [Min(1f)] public float daysBetweenScheduledRaids = 20.0f;
    [Min(0.5f)] public float bannerAlertDurationSeconds = 12f;

    [Header("Audio")]
    public bool playWarHornCue = true;
    [Range(0f, 1f)] public float warHornVolume = 0.55f;

    [Header("Runtime State")]
    [SerializeField] private int waveNumber = 0;
    [SerializeField] private float daysUntilNextRaid = 4.0f;

    private AudioSource _hornSource;
    private AudioClip _hornClip;
    private float _lastSampledGameDays = -1f;
    private float _bannerExpiresAt;
    private bool _scoutWarningSent;
    private Vector3 _lastRaidSpawnPosition;
    private string _lastRaidDirectionLabel = string.Empty;
    private int _lastRaidWaveSize;
    private Inventory _stockpileInventory;

    [Header("Post-Raid Auto-Repair")]
    public bool autoRepairDefenses = true;

    private bool _wasRaidActive;
    private float _autoRepairScanTimer;

    public int WaveNumber => waveNumber;
    public int ActiveRaiderCount => EnemyUnit.ActiveEnemies.Count;
    public float DaysUntilNextRaid => Mathf.Max(0f, daysUntilNextRaid);
    public bool IsRaidBannerActive => (Time.unscaledTime < _bannerExpiresAt || ActiveRaiderCount > 0) && waveNumber > 0;
    public Vector3 LastRaidSpawnPosition => _lastRaidSpawnPosition;
    public string LastRaidDirectionLabel => _lastRaidDirectionLabel;
    public int LastRaidWaveSize => _lastRaidWaveSize;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        SyncScheduledIntervalFromMonths();
        daysUntilNextRaid = Mathf.Max(1f, daysBetweenScheduledRaids);
        EnsureEnemiesParent();
        EnsureHornAudio();
    }

    public static float GetDifficultyMultiplier(RaidDifficulty diff)
    {
        switch (diff)
        {
            case RaidDifficulty.Easy:   return 0.75f;
            case RaidDifficulty.Hard:   return 1.25f;
            default:                    return 1.00f;
        }
    }

    public void SetRaidConfig(int frequencyMonths, RaidDifficulty difficulty, bool clampCurrentTimer = true)
    {
        raidFrequencyMonths = Mathf.Max(0, frequencyMonths);
        raidDifficulty = difficulty;
        enableScheduledRaids = raidFrequencyMonths > 0;
        SyncScheduledIntervalFromMonths();

        if (clampCurrentTimer && enableScheduledRaids)
        {
            if (daysUntilNextRaid > daysBetweenScheduledRaids || daysUntilNextRaid <= 0.1f)
            {
                daysUntilNextRaid = daysBetweenScheduledRaids;
            }
        }
    }

    private void SyncScheduledIntervalFromMonths()
    {
        int dpm = TimeManager.Instance != null ? Mathf.Max(1, TimeManager.Instance.daysPerMonth) : 10;
        if (raidFrequencyMonths > 0)
        {
            daysBetweenScheduledRaids = raidFrequencyMonths * dpm;
        }
    }

    /// <summary>
    /// Estimates current village military force in equivalent baseline-raider units,
    /// accounting for trained soldiers, stats, mounts, shields, and active towers.
    /// </summary>
    public float ComputeVillageArmyForce(out int trainedSoldierCount)
    {
        trainedSoldierCount = 0;
        float baselineRaiderPower = 100f * (12f * 0.5f + 1f); // 700 baseline power
        float totalPower = 0f;

        RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive || !v.gameObject.activeInHierarchy) continue;
            if (v.CommittedBranch == MilitaryBranch.None && !v.IsMustered) continue;

            trainedSoldierCount++;
            float hp = v.health != null ? v.health.maxHealth : 100f;
            float atk = v.combatStats != null ? v.combatStats.EffectiveAttack : 10f;
            float power = hp * (atk * 0.5f + 1f);
            if (v.IsMounted) power *= 1.25f;
            if (v.HasShield) power *= 1.15f;
            if (v.CommittedBranch == MilitaryBranch.Crossbowman) power *= 1.15f;
            totalPower += power;
        }

        return totalPower / Mathf.Max(1f, baselineRaiderPower);
    }

    private void OnEnable()
    {
        _lastSampledGameDays = SampleTotalGameDays();
    }

    private void Start()
    {
        ResolveStockpile();
        _lastSampledGameDays = SampleTotalGameDays();
    }

    private void OnDestroy()
    {
        if (_hornClip != null)
        {
            Destroy(_hornClip);
            _hornClip = null;
        }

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

        TickScheduledRaidTimer();
    }

    public void RestoreRaidState(int savedWaveNumber, float savedDaysUntilNextRaid)
    {
        waveNumber = Mathf.Max(0, savedWaveNumber);
        daysUntilNextRaid = savedDaysUntilNextRaid > 0.05f
            ? savedDaysUntilNextRaid
            : Mathf.Max(1f, daysBetweenScheduledRaids);
        _scoutWarningSent = daysUntilNextRaid <= 0.35f;
        _lastSampledGameDays = SampleTotalGameDays();
    }

    public string GetNextRaidCountdownLabel()
    {
        if (ActiveRaiderCount > 0)
        {
            return $"RAID! ({ActiveRaiderCount})";
        }

        if (!enableScheduledRaids || !GamePacingProfile.Active.enableScheduledRaids || raidFrequencyMonths <= 0)
        {
            return "Raids: Off";
        }

        float d = DaysUntilNextRaid;
        if (d < 1f)
        {
            return $"Next Raid: {Mathf.Max(0.1f, d * 24f):0.0}h";
        }

        int dpm = TimeManager.Instance != null ? Mathf.Max(1, TimeManager.Instance.daysPerMonth) : 10;
        int totalWholeDays = Mathf.FloorToInt(d);
        int remHours = Mathf.FloorToInt((d - totalWholeDays) * 24f);

        if (totalWholeDays >= dpm)
        {
            int months = totalWholeDays / dpm;
            int remDays = totalWholeDays - months * dpm;
            return $"Next Raid: {months}m {remDays}d {remHours}h";
        }

        return $"Next Raid: {totalWholeDays}d {remHours}h";
    }

    public void FocusCameraOnLastRaid()
    {
        if (waveNumber <= 0)
        {
            return;
        }

        Vector3 targetPos = _lastRaidSpawnPosition;
        if (EnemyUnit.ActiveEnemies.Count > 0 && EnemyUnit.ActiveEnemies[0] != null)
        {
            targetPos = EnemyUnit.ActiveEnemies[0].transform.position;
        }

        RTSCameraController camCtrl = FindAnyObjectByType<RTSCameraController>();
        if (camCtrl != null)
        {
            camCtrl.FocusOnPosition(targetPos);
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
        ResolveStockpile();

        waveNumber++;
        int villageGold = _stockpileInventory != null ? _stockpileInventory.GetAmount(ResourceType.Gold) : 0;
        float diffMult = GetDifficultyMultiplier(raidDifficulty);
        float armyForceEquiv = ComputeVillageArmyForce(out int trainedSoldiers);

        int count;
        float statScale = 1f;
        if (trainedSoldiers > 0)
        {
            float targetRaiders = armyForceEquiv * diffMult;
            count = Mathf.Clamp(Mathf.RoundToInt(targetRaiders), 1, maxRaidersPerWave);
            if (targetRaiders > maxRaidersPerWave)
            {
                statScale = Mathf.Clamp(targetRaiders / maxRaidersPerWave, 1f, 2.0f);
            }
        }
        else
        {
            // Early village with no trained soldiers yet: minimum 5 raiders so early raids are meaningful.
            count = Mathf.Clamp(Mathf.Max(5, Mathf.RoundToInt(5 * diffMult)), 5, maxRaidersPerWave);
        }

        Vector3 spawnOrigin = PickRaidSpawnOrigin(out bool isBridgeFlank);
        string directionLabel = ComputeDirectionLabel(spawnOrigin, isBridgeFlank);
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
                // Combined-arms medieval warband composition scaling across waves (tests the full AoE Counter Matrix!).
                RaiderRole assignedRole = SelectWaveRaiderRole(waveNumber, i, count);
                if (assignedRole == RaiderRole.RaiderCaptain)
                {
                    go.name = $"RaiderCaptain_W{waveNumber}";
                }
                else if (assignedRole == RaiderRole.Footman)
                {
                    enemy.weaponType = (i % 2 == 1) ? ToolType.Axe : ToolType.Sword;
                }

                // Apply difficulty, early-game opening wave forgiveness (when no trained army exists yet), & overflow stat scaling.
                float openingWaveMult = (waveNumber == 1 && trainedSoldiers == 0) ? 0.78f : 1.0f;
                float perUnitMult = statScale * openingWaveMult * (raidDifficulty == RaidDifficulty.Easy ? 0.90f : (raidDifficulty == RaidDifficulty.Hard ? 1.10f : 1.0f));
                enemy.attackDamage = Mathf.Max(4, Mathf.RoundToInt(enemy.attackDamage * perUnitMult));
                if (enemy.health != null)
                {
                    int scaledHp = Mathf.Max(30, Mathf.RoundToInt(enemy.health.maxHealth * perUnitMult));
                    enemy.health.SetMaxHealth(scaledHp, healDelta: true);
                }

                enemy.ConfigureRole(assignedRole);
                int assignedTier = (waveNumber >= 7 || assignedRole == RaiderRole.RaiderCaptain) ? 3 : (waveNumber >= 4 ? 2 : 1);
                enemy.ApplyUnitTier(assignedTier);
            }

            spawned++;
        }

        // Coordinated Loot Extraction: dispatch 1 dedicated slow LootCarrier alongside the raiding party.
        if (raiderPrefab != null && LogisticsManager.Instance != null)
        {
            Vector3 carrierCandidate = spawnOrigin + new Vector3(0f, 0f, -2.2f);
            carrierCandidate.y = TerrainUtility.SampleHeight(carrierCandidate);
            Vector3 carrierPos = carrierCandidate;
            if (NavMesh.SamplePosition(carrierCandidate, out NavMeshHit cHit, 10f, NavMesh.AllAreas))
            {
                carrierPos = cHit.position;
            }

            GameObject carrierGo = Instantiate(raiderPrefab, carrierPos, Quaternion.identity, enemiesParent);
            carrierGo.name = $"LootCarrier_W{waveNumber}";
            NavMeshAgent carrierNav = carrierGo.GetComponent<NavMeshAgent>();
            if (carrierNav != null) carrierNav.Warp(carrierPos);

            EnemyUnit carrierUnit = carrierGo.GetComponent<EnemyUnit>();
            if (carrierUnit != null)
            {
                int capacity = Mathf.Clamp(25 + waveNumber * 3, 25, 40);
                carrierUnit.ConfigureAsLootCarrier(spawnOrigin, capacity);
            }
        }

        // Mid-to-late game siege threat: spawn Battering Ram(s) starting at firstSiegeWave (or Wave 2+ if defenses exist).
        int ramsSpawned = 0;
        if (batteringRamPrefab != null)
        {
            bool hasDefenses = FindObjectsByType<DefensiveStructure>().Length > 0;
            bool shouldSpawnRam = waveNumber >= firstSiegeWave || (hasDefenses && waveNumber >= 2);
            if (shouldSpawnRam)
            {
                int ramCount = waveNumber >= firstSiegeWave + 3 ? 2 : 1;
                for (int r = 0; r < ramCount; r++)
                {
                    Vector3 ramOffset = new Vector3((r - (ramCount - 1) * 0.5f) * 3.4f, 0f, -2.6f);
                    Vector3 ramCandidate = spawnOrigin + ramOffset;
                    ramCandidate.y = TerrainUtility.SampleHeight(ramCandidate);

                    Vector3 ramPos = ramCandidate;
                    if (NavMesh.SamplePosition(ramCandidate, out NavMeshHit ramHit, 12f, NavMesh.AllAreas))
                    {
                        ramPos = ramHit.position;
                    }

                    GameObject ramGo = Instantiate(batteringRamPrefab, ramPos, Quaternion.identity, enemiesParent);
                    ramGo.name = $"BatteringRam_W{waveNumber}_{r + 1}";

                    NavMeshAgent ramAgent = ramGo.GetComponent<NavMeshAgent>();
                    if (ramAgent != null)
                    {
                        ramAgent.Warp(ramPos);
                    }

                    EnemyUnit ramEnemy = ramGo.GetComponent<EnemyUnit>();
                    if (ramEnemy != null)
                    {
                        int ramTier = waveNumber >= 7 ? 3 : (waveNumber >= 4 ? 2 : 1);
                        ramEnemy.ApplyUnitTier(ramTier);
                    }

                    ramsSpawned++;
                    spawned++;
                }
            }
        }

        if (spawned > 0)
        {
            _lastRaidSpawnPosition = spawnOrigin;
            _lastRaidDirectionLabel = directionLabel;
            _lastRaidWaveSize = spawned;
            _bannerExpiresAt = Time.unscaledTime + bannerAlertDurationSeconds;
            _scoutWarningSent = false;

            // Reset scheduled timer directly from the configured monthly cadence.
            SyncScheduledIntervalFromMonths();
            daysUntilNextRaid = Mathf.Max(1f, daysBetweenScheduledRaids);

            PlayWarHorn();
            string siegeSuffix = ramsSpawned > 0 ? $" + {ramsSpawned} Battering Ram{(ramsSpawned > 1 ? "s" : "")}!" : "!";
            InventoryHUD.ShowStatusMessage($"RAID WAVE {waveNumber} ({raidDifficulty}): {spawned - ramsSpawned} raiders{siegeSuffix} ({directionLabel})", 4.5f);
            VillageToastHUD.Push($"Raid Wave {waveNumber} ({raidDifficulty})!", $"{spawned - ramsSpawned} raiders{siegeSuffix} ({directionLabel})", ToastCategory.Alert, spawnOrigin, duration: 10f, dedupeKey: $"raid_wave_{waveNumber}");
            Debug.Log($"[RaidManager] Spawned Wave {waveNumber} ({raidDifficulty}, armyForce={armyForceEquiv:0.0}, {spawned - ramsSpawned} raiders, {ramsSpawned} ram(s)) from {directionLabel} near {spawnOrigin}.");
        }
    }

    /// <summary>
    /// Builds a balanced, escalating combined-arms warband across waves so raiders aren't just Footmen:
    /// - Wave 1: Footmen + Raider Archers + Spearmen
    /// - Wave 2Ã¢â‚¬â€œ3: Adds Shielded Raiders frontline + Archers + Spearmen
    /// - Wave 4: Adds AP Raider Crossbowmen (Tier II+)
    /// - Wave 5+: Adds fast Raider Cavalry flankers
    /// - Wave 7+: Led by a mounted Tier III Raider Captain
    /// </summary>
    private static RaiderRole SelectWaveRaiderRole(int wave, int index, int totalCount)
    {
        if (wave >= 7 && index == 0)
        {
            return RaiderRole.RaiderCaptain;
        }

        if (wave <= 1)
        {
            if (index == 1) return RaiderRole.RaiderArcher;
            if (index == 2) return RaiderRole.RaiderSpearman;
            if (index == totalCount - 1 && totalCount >= 5) return RaiderRole.RaiderArcher;
            return RaiderRole.Footman;
        }

        if (wave <= 3)
        {
            switch (index % 5)
            {
                case 0: return RaiderRole.ShieldedRaider;
                case 1: return RaiderRole.RaiderArcher;
                case 2: return RaiderRole.RaiderSpearman;
                case 3: return RaiderRole.RaiderArcher;
                default: return RaiderRole.Footman;
            }
        }

        if (wave == 4)
        {
            switch (index % 6)
            {
                case 0: return RaiderRole.ShieldedRaider;
                case 1: return RaiderRole.RaiderCrossbowman;
                case 2: return RaiderRole.RaiderSpearman;
                case 3: return RaiderRole.RaiderArcher;
                case 4: return RaiderRole.ShieldedRaider;
                default: return RaiderRole.Footman;
            }
        }

        // Wave 5+: Full combined-arms medieval warband (Shielded frontline, Spearmen, Archers, Crossbowmen, Cavalry).
        switch (index % 7)
        {
            case 0: return RaiderRole.ShieldedRaider;
            case 1: return RaiderRole.RaiderCrossbowman;
            case 2: return RaiderRole.RaiderSpearman;
            case 3: return RaiderRole.RaiderCavalry;
            case 4: return RaiderRole.RaiderArcher;
            case 5: return RaiderRole.ShieldedRaider;
            default: return RaiderRole.Footman;
        }
    }

    private void TickScheduledRaidTimer()
    {
        if (!enableScheduledRaids || !GamePacingProfile.Active.enableScheduledRaids)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm == null || tm.IsPaused)
        {
            _lastSampledGameDays = SampleTotalGameDays();
            return;
        }

        float deltaDays = (Time.deltaTime * Mathf.Max(0f, tm.speedMultiplier)) / Mathf.Max(1f, tm.secondsPerDay);
        _lastSampledGameDays = SampleTotalGameDays();
        if (deltaDays <= 0f)
        {
            return;
        }

        // Pause countdown while an active raid is still fighting in the valley.
        if (ActiveRaiderCount > 0)
        {
            _wasRaidActive = true;
            return;
        }

        // Post-raid hook: when the last raider falls, automatically dispatch idle builders to repair defenses!
        if (_wasRaidActive)
        {
            _wasRaidActive = false;
            if (autoRepairDefenses)
            {
                int dispatched = DispatchIdleBuildersToRepairDefenses();
                if (dispatched > 0)
                {
                    InventoryHUD.ShowStatusMessage($"Raid repelled! {dispatched} builder(s) dispatched to repair defenses.", 3.4f);
                }
            }
        }
        else if (autoRepairDefenses)
        {
            _autoRepairScanTimer -= Time.deltaTime;
            if (_autoRepairScanTimer <= 0f)
            {
                _autoRepairScanTimer = 4.0f;
                DispatchIdleBuildersToRepairDefenses();
            }
        }

        daysUntilNextRaid -= deltaDays;
        if (!_scoutWarningSent && daysUntilNextRaid <= 0.35f && daysUntilNextRaid > 0f)
        {
            _scoutWarningSent = true;
            InventoryHUD.ShowStatusMessage("Scouts report raiders gathering beyond the hills! Prepare defenses.", 3.5f);
            VillageToastHUD.Push("Raid Warning!", "Scouts spotted raiders beyond the hills.", ToastCategory.Alert, _lastRaidSpawnPosition, duration: 8.5f, dedupeKey: "raid_warning", dedupeCooldownSeconds: 20f);
        }

        if (daysUntilNextRaid <= 0f)
        {
            SpawnRaiderWave();
        }
    }

    public int DispatchIdleBuildersToRepairDefenses()
    {
        if (ActiveRaiderCount > 0) return 0;

        DefensiveStructure[] defenses = FindObjectsByType<DefensiveStructure>();
        List<DefensiveStructure> damaged = new List<DefensiveStructure>(8);
        for (int i = 0; i < defenses.Length; i++)
        {
            DefensiveStructure d = defenses[i];
            if (d != null && d.isActiveAndEnabled && d.NeedsRepair)
            {
                damaged.Add(d);
            }
        }

        if (damaged.Count == 0) return 0;

        RTSVillager[] villagers = FindObjectsByType<RTSVillager>();
        int dispatched = 0;

        for (int i = 0; i < villagers.Length && dispatched < damaged.Count * 2; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive || v.IsMustered) continue;
            if (v.CurrentState != RTSVillager.VillagerState.Idle) continue;
            if (!string.IsNullOrEmpty(v.assignedWorkplaceId)) continue;

            DefensiveStructure nearest = null;
            float bestDistSq = float.MaxValue;
            for (int d = 0; d < damaged.Count; d++)
            {
                float distSq = (damaged[d].transform.position - v.transform.position).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    nearest = damaged[d];
                }
            }

            if (nearest != null)
            {
                v.CommandRepairDefense(nearest);
                dispatched++;
            }
        }

        return dispatched;
    }

    private Vector3 PickRaidSpawnOrigin(out bool isBridgeFlank)
    {
        isBridgeFlank = false;

        // 1. Two-Side 256x256m Map: spawn from EnemySpawnCamp across the river so raiders march toward the nearest bridge/crossing.
        if (enemySpawnCamp == null)
        {
            GameObject campGo = GameObject.Find("EnemySpawnCamp");
            if (campGo != null) enemySpawnCamp = campGo.transform;
        }

        BridgeStructure[] bridges = FindObjectsByType<BridgeStructure>();
        bool hasBridge = bridges != null && bridges.Length > 0 && bridges[0] != null;

        // 1. Only spawn across the river at EnemySpawnCamp when a Wooden Bridge connects both banks.
        if (hasBridge && enemySpawnCamp != null)
        {
            Vector3 campPos = enemySpawnCamp.position;
            campPos.x += Random.Range(-4f, 4f);
            campPos.z += Random.Range(-4f, 4f);
            campPos.y = TerrainUtility.SampleHeight(campPos);
            if (NavMesh.SamplePosition(campPos, out NavMeshHit campHit, 16f, NavMesh.AllAreas))
            {
                isBridgeFlank = true;
                return campHit.position;
            }
            isBridgeFlank = true;
            return campPos;
        }

        // 2. Legacy bridge flank spawn if a Wooden Bridge exists without an EnemySpawnCamp.
        if (hasBridge)
        {
            Vector3 bridgePos = bridges[0].transform.position;
            float eastX = Mathf.Clamp(bridgePos.x + 16f, 38f, 150f);
            float eastZ = Mathf.Clamp(bridgePos.z + Random.Range(-10f, 10f), -140f, 140f);
            Vector3 eastCandidate = new Vector3(eastX, TerrainUtility.SampleHeight(new Vector3(eastX, 0f, eastZ)), eastZ);
            if (NavMesh.SamplePosition(eastCandidate, out NavMeshHit hit, 12f, NavMesh.AllAreas))
            {
                isBridgeFlank = true;
                return hit.position;
            }
        }

        // 3. No bridge yet: spawn on the SAME side (West side) of the river relative to Player 1's village!
        Vector3 villageCenter = KeepBuilding.Instance != null ? KeepBuilding.Instance.transform.position : Vector3.zero;
        if (KeepBuilding.Instance == null)
        {
            GameObject cf = GameObject.Find("Campfire");
            if (cf != null) villageCenter = cf.transform.position;
        }

        float mapBound = 162f;
        Terrain activeTerrain = Terrain.activeTerrain;
        if (activeTerrain != null && activeTerrain.terrainData != null)
        {
            mapBound = Mathf.Min(activeTerrain.terrainData.size.x, activeTerrain.terrainData.size.z) * 0.5f - 14f;
        }

        Vector3[] westRelativeOffsets =
        {
            new Vector3(  0f, 0f,  64f), // North of village (same bank)
            new Vector3( 46f, 0f,  46f), // Northeast hills (west of river)
            new Vector3( 58f, 0f,   6f), // East approach (west of river)
            new Vector3(-34f, 0f,  58f)  // Northwest treeline
        };

        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector3 offset = westRelativeOffsets[(attempt + Random.Range(0, westRelativeOffsets.Length)) % westRelativeOffsets.Length];
            Vector3 candidate = villageCenter + offset + new Vector3(Random.Range(-8f, 8f), 0f, Random.Range(-8f, 8f));
            candidate.z = Mathf.Clamp(candidate.z, -mapBound, mapBound);

            // Guarantee spawn stays strictly on the West side of the river channel so raiders can walk to the village.
            float riverWestLimit = TerrainUtility.GetRiverCenterX(candidate.z) - 11f;
            candidate.x = Mathf.Clamp(candidate.x, -mapBound, riverWestLimit);
            candidate.y = TerrainUtility.SampleHeight(candidate);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit westHit, 16f, NavMesh.AllAreas))
            {
                if (westHit.position.x < riverWestLimit + 2f)
                {
                    return westHit.position;
                }
            }
        }

        Vector3 fallback = villageCenter + new Vector3(0f, 0f, 48f);
        fallback.x = Mathf.Min(fallback.x, TerrainUtility.GetRiverCenterX(fallback.z) - 11f);
        fallback.y = TerrainUtility.SampleHeight(fallback);
        return fallback;
    }

    private static string ComputeDirectionLabel(Vector3 spawnPos, bool isBridgeFlank)
    {
        if (isBridgeFlank)
        {
            return "East (River Bridge)";
        }

        GameObject campfire = GameObject.Find("Campfire");
        Vector3 center = campfire != null ? campfire.transform.position : Vector3.zero;
        Vector2 dir = new Vector2(spawnPos.x - center.x, spawnPos.z - center.z);
        if (dir.sqrMagnitude < 0.01f)
        {
            return "Hills";
        }

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg; // 0 = East, 90 = North, -90 = South, 180 = West
        if (angle >= -22.5f && angle < 22.5f) return "East";
        if (angle >= 22.5f && angle < 67.5f) return "Northeast";
        if (angle >= 67.5f && angle < 112.5f) return "North";
        if (angle >= 112.5f && angle < 157.5f) return "Northwest";
        if (angle >= -67.5f && angle < -22.5f) return "Southeast";
        if (angle >= -112.5f && angle < -67.5f) return "South";
        if (angle >= -157.5f && angle < -112.5f) return "Southwest";
        return "West";
    }

    private void PlayWarHorn()
    {
        if (!playWarHornCue)
        {
            return;
        }

        EnsureHornAudio();
        if (_hornSource != null && _hornClip != null)
        {
            _hornSource.volume = warHornVolume;
            _hornSource.PlayOneShot(_hornClip);
        }
    }

    private void EnsureHornAudio()
    {
        if (_hornSource == null)
        {
            _hornSource = GetComponent<AudioSource>();
            if (_hornSource == null)
            {
                _hornSource = gameObject.AddComponent<AudioSource>();
            }
            _hornSource.playOnAwake = false;
            _hornSource.spatialBlend = 0f;
        }

        if (_hornClip == null)
        {
            _hornClip = CreateMedievalWarHornClip();
        }
    }

    /// <summary>
    /// Procedurally synthesizes a resonant low medieval war horn blast (no external audio assets required).
    /// </summary>
    private static AudioClip CreateMedievalWarHornClip()
    {
        const int sampleRate = 22050;
        const float duration = 2.1f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        float baseFreq = 138.59f; // Deep brass C#3
        float phase = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float norm = t / duration;

            // Gentle pitch bend up on attack, then steady resonant hold with slight vibrato.
            float pitchMult = norm < 0.12f
                ? Mathf.Lerp(0.92f, 1.0f, norm / 0.12f)
                : 1.0f + Mathf.Sin(t * 28f) * 0.004f;
            float freq = baseFreq * pitchMult;
            phase += (2f * Mathf.PI * freq) / sampleRate;

            // Brass harmonic stack (fundamental + 2nd + 3rd + 5th).
            float raw =
                Mathf.Sin(phase) * 0.55f +
                Mathf.Sin(phase * 2f) * 0.28f +
                Mathf.Sin(phase * 3f) * 0.16f +
                Mathf.Sin(phase * 5f) * 0.06f;

            // Smooth swell envelope.
            float env;
            if (norm < 0.14f)
            {
                env = norm / 0.14f;
            }
            else if (norm < 0.68f)
            {
                env = 1.0f;
            }
            else
            {
                env = Mathf.Pow(Mathf.Clamp01(1f - (norm - 0.68f) / 0.32f), 1.6f);
            }

            samples[i] = Mathf.Clamp(raw * env * 0.85f, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create("ProceduralWarHorn", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static float SampleTotalGameDays()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm == null) return 0f;
        int dpm = Mathf.Max(1, tm.daysPerMonth);
        return ((tm.currentMonth - 1) * dpm) + (tm.currentDay - 1) + Mathf.Clamp01(tm.timeOfDay);
    }

    private void ResolveStockpile()
    {
        if (_stockpileInventory != null) return;
        GameObject wp = GameObject.Find("Woodpile");
        if (wp != null) _stockpileInventory = wp.GetComponent<Inventory>();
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
