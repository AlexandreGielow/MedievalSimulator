using System;
using UnityEngine;

public enum RunOutcome
{
    Playing = 0,
    Victory = 1,
    Defeat = 2
}

/// <summary>
/// Monitors endgame Victory and Defeat conditions and tracks run telemetry
/// (Days Survived, Peak Population, Raiders Defeated, Keep Tier, Treasury Gold).
/// Victory: Repel Wave 10 OR reach Lv. 3 Stone Keep and repel Wave 7+ Boss Siege.
/// Defeat: Central Keep destroyed OR living villager count reaches 0.
/// </summary>
public class GameStateManager : MonoBehaviour
{
    public static GameStateManager Instance { get; private set; }

    [Header("Endgame Conditions")]
    public int victoryWaveTarget = 10;
    public int bossKeepVictoryWave = 7;

    [Header("Game Pacing Profiles")]
    public GamePacingProfile singlePlayerPacingProfile;
    public GamePacingProfile pvpPacingProfile;

    [Header("Run Telemetry")]
    [SerializeField] private RunOutcome currentOutcome = RunOutcome.Playing;
    [SerializeField] private bool endlessMode;
    [SerializeField] private int totalRaidersDefeated;
    [SerializeField] private int peakPopulation = 3;

    private float _nextCheckTime;

    public RunOutcome CurrentOutcome => currentOutcome;
    public bool IsEndlessMode => endlessMode;
    public int TotalRaidersDefeated => totalRaidersDefeated;
    public int PeakPopulation => peakPopulation;

    public event Action<RunOutcome> OnOutcomeChanged;

    public static GameStateManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        GameStateManager existing = FindAnyObjectByType<GameStateManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<GameStateManager>();
        return new GameObject("GameStateManager").AddComponent<GameStateManager>();
    }

    public static void NotifyRaiderDefeated()
    {
        if (Instance != null) Instance.totalRaidersDefeated++;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextCheckTime) return;
        _nextCheckTime = Time.unscaledTime + 1.0f;

        if (ImmigrationManager.Instance != null)
        {
            peakPopulation = Mathf.Max(peakPopulation, ImmigrationManager.Instance.CurrentPopulation);
        }

        if (currentOutcome != RunOutcome.Playing) return;

        // 1. Defeat check: Keep destroyed OR 0 living villagers.
        bool keepDestroyed = KeepBuilding.Instance != null && KeepBuilding.Instance.IsDestroyed;
        int alivePop = ImmigrationManager.Instance != null ? ImmigrationManager.Instance.CurrentPopulation : 1;
        if (keepDestroyed || alivePop <= 0)
        {
            TriggerOutcome(RunOutcome.Defeat);
            return;
        }

        // 2. Victory check (skipped once player chooses Continue Endless).
        if (!endlessMode && RaidManager.Instance != null && RaidManager.Instance.ActiveRaiderCount == 0)
        {
            int wave = RaidManager.Instance.WaveNumber;
            bool wonByWaves = wave >= victoryWaveTarget;
            bool wonByKeepBoss = KeepBuilding.CurrentKeepLevel >= 3 && wave >= bossKeepVictoryWave;
            if (wonByWaves || wonByKeepBoss)
            {
                TriggerOutcome(RunOutcome.Victory);
            }
        }
    }

    public void ContinueEndless()
    {
        endlessMode = true;
        currentOutcome = RunOutcome.Playing;
        if (TimeManager.Instance != null && TimeManager.Instance.IsPaused)
        {
            TimeManager.Instance.speedMultiplier = 1f;
        }
        OnOutcomeChanged?.Invoke(currentOutcome);
    }

    public void RestoreTelemetry(int savedDefeated, int savedPeakPop, bool savedEndless)
    {
        totalRaidersDefeated = Mathf.Max(0, savedDefeated);
        peakPopulation = Mathf.Max(1, savedPeakPop);
        endlessMode = savedEndless;
        currentOutcome = RunOutcome.Playing;
        OnOutcomeChanged?.Invoke(currentOutcome);
    }

    public int GetDaysSurvived()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm == null) return 1;
        return ((Mathf.Max(1, tm.currentMonth) - 1) * Mathf.Max(1, tm.daysPerMonth)) + Mathf.Max(1, tm.currentDay);
    }

    private void TriggerOutcome(RunOutcome outcome)
    {
        currentOutcome = outcome;
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.speedMultiplier = 0f;
        }
        OnOutcomeChanged?.Invoke(outcome);
    }
}
