using System;
using UnityEngine;

public enum Season
{
    Spring = 0,
    Summer = 1,
    Autumn = 2,
    Winter = 3
}

/// <summary>
/// In-game calendar, continuous time-of-day (0..1), seasonal cycle (Spring/Summer/Autumn/Winter),
/// and monthly tick driver.
/// 0.0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset, 1.0 = next midnight.
/// </summary>
public class TimeManager : MonoBehaviour
{
    public static TimeManager Instance { get; private set; }

    [Header("Calendar & Time of Day")]
    [Min(1)] public int currentDay = 1;
    [Min(1)] public int currentMonth = 1;
    [Range(0f, 1f)] public float timeOfDay = 0.45f;

    [Header("Clock Settings")]
    [Min(1f)] public float secondsPerDay = 600f;
    [Min(1)] public int daysPerMonth = 10;
    [Range(0f, 10f)] public float speedMultiplier = 1f;

    [Header("Night Thresholds")]
    [Range(0f, 0.5f)] public float dawnThreshold = 0.22f;
    [Range(0.5f, 1f)] public float duskThreshold = 0.78f;
    [Tooltip("Full dark night only occurs every Nth calendar day (e.g. 4 = Day 4, 8, 12...). Other days stay bright/golden-hour.")]
    [Min(1)] public int nightEveryNDays = 4;

    public event Action<int, int> OnDayChanged;
    public event Action<int> OnNewMonth;
    public event Action<Season> OnSeasonChanged;
    public event Action<bool> OnNightStateChanged;
    public event Action<float> OnTimeOfDayChanged;

    private bool _wasNight;

    public int TotalDayNumber => (Mathf.Max(1, currentMonth) - 1) * Mathf.Max(1, daysPerMonth) + Mathf.Max(1, currentDay);
    public bool IsNightScheduledToday => nightEveryNDays <= 1 || (TotalDayNumber % nightEveryNDays == 0);
    public bool IsNight => IsNightScheduledToday && (timeOfDay < dawnThreshold || timeOfDay > duskThreshold);
    public bool IsPaused => speedMultiplier <= 0.001f;
    public static bool IsSpeedLockedByLan =>
        CoopSessionManager.Instance != null && CoopSessionManager.Instance.IsConnected;
    public Season CurrentSeason => (Season)((Mathf.Max(1, currentMonth) - 1) % 4);
    public int CurrentYear => ((Mathf.Max(1, currentMonth) - 1) / 4) + 1;
    public bool IsWinter => CurrentSeason == Season.Winter;
    public float NormalizedSeasonProgress => Mathf.Clamp01(((Mathf.Max(1, currentDay) - 1) + Mathf.Repeat(timeOfDay, 1f)) / Mathf.Max(1, daysPerMonth));

    public float GetCropGrowthMultiplier()
    {
        switch (CurrentSeason)
        {
            case Season.Spring: return 1.10f;
            case Season.Summer: return 1.00f;
            case Season.Autumn: return 0.85f;
            case Season.Winter: return 0.30f;
            default: return 1.00f;
        }
    }

    public string GetSeasonLabel()
    {
        return CurrentSeason.ToString();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        // Ensure legacy fast scene values upgrade cleanly to the relaxed 10-minute/day default.
        if (secondsPerDay < 480f)
        {
            secondsPerDay = 600f;
        }
        currentDay = Mathf.Max(1, currentDay);
        currentMonth = Mathf.Max(1, currentMonth);
        timeOfDay = Mathf.Repeat(timeOfDay, 1f);
        _wasNight = IsNight;
    }

    private void Start()
    {
        _wasNight = IsNight;
        OnNightStateChanged?.Invoke(_wasNight);
        OnTimeOfDayChanged?.Invoke(timeOfDay);
    }

    private void OnDestroy()
    {
        Time.timeScale = 1f;
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (IsSpeedLockedByLan)
        {
            speedMultiplier = 1f;
        }

        // Sync Unity's simulation Time.timeScale so villager movement, harvesting, crafting,
        // building, combat, and animations all scale in lockstep with the chosen game speed.
        if (TitleScreenHUD.IsTitleActive)
        {
            Time.timeScale = 1f;
            return;
        }

        float clampedScale = Mathf.Clamp(speedMultiplier, 0f, 4f);
        if (!Mathf.Approximately(Time.timeScale, clampedScale))
        {
            Time.timeScale = clampedScale;
        }

        if (clampedScale <= 0f || secondsPerDay <= 0f)
        {
            return;
        }

        // Time.deltaTime is already scaled by Time.timeScale, so do NOT multiply by speedMultiplier again.
        timeOfDay += Time.deltaTime / secondsPerDay;

        while (timeOfDay >= 1f)
        {
            timeOfDay -= 1f;
            AdvanceDay();
        }

        CheckNightStateTransition();
        OnTimeOfDayChanged?.Invoke(timeOfDay);
    }

    /// <summary>
    /// Cycles playback speed: 1x -> 2x -> 4x -> Pause (0x) -> 1x.
    /// Locked to 1x in LAN / Co-op mode so all peers stay synchronized.
    /// </summary>
    public void CycleSpeed()
    {
        if (IsSpeedLockedByLan)
        {
            speedMultiplier = 1f;
            Time.timeScale = 1f;
            InventoryHUD.ShowStatusMessage("Game speed is locked to 1x in LAN mode.", 2.2f);
            return;
        }

        if (IsPaused)
        {
            speedMultiplier = 1f;
        }
        else if (speedMultiplier < 1.5f)
        {
            speedMultiplier = 2f;
        }
        else if (speedMultiplier < 3.0f)
        {
            speedMultiplier = 4f;
        }
        else
        {
            speedMultiplier = 0f;
        }

        Time.timeScale = Mathf.Clamp(speedMultiplier, 0f, 4f);
    }

    public string GetSpeedLabel()
    {
        if (IsSpeedLockedByLan) return "1x (LAN)";
        return IsPaused ? "Paused" : $"{speedMultiplier:0.#}x";
    }

    public string GetFormattedClock()
    {
        int totalMinutes = Mathf.FloorToInt(Mathf.Repeat(timeOfDay, 1f) * 24f * 60f);
        int hours = (totalMinutes / 60) % 24;
        int minutes = totalMinutes % 60;
        return $"{hours:00}:{minutes:00}";
    }

    public string GetPhaseLabel()
    {
        if (timeOfDay < 0.21f || timeOfDay >= 0.81f) return "Night";
        if (timeOfDay < 0.30f) return "Dawn";
        if (timeOfDay < 0.70f) return "Day";
        return "Dusk";
    }

    public void SetDate(int month, int day)
    {
        SetDateAndTime(month, day, timeOfDay);
    }

    public void SetDateAndTime(int month, int day, float normalizedTimeOfDay)
    {
        Season prevSeason = CurrentSeason;
        currentMonth = Mathf.Max(1, month);
        currentDay = Mathf.Clamp(day, 1, Mathf.Max(1, daysPerMonth));
        timeOfDay = Mathf.Repeat(normalizedTimeOfDay, 1f);

        OnDayChanged?.Invoke(currentMonth, currentDay);
        if (CurrentSeason != prevSeason)
        {
            OnSeasonChanged?.Invoke(CurrentSeason);
        }
        OnTimeOfDayChanged?.Invoke(timeOfDay);
        CheckNightStateTransition(true);
    }

    private void AdvanceDay()
    {
        currentDay++;
        if (currentDay > daysPerMonth)
        {
            currentDay = 1;
            currentMonth++;
            Season nextSeason = CurrentSeason;
            OnDayChanged?.Invoke(currentMonth, currentDay);
            OnNewMonth?.Invoke(currentMonth);
            OnSeasonChanged?.Invoke(nextSeason);
            NotifySeasonArrival(nextSeason);
        }
        else
        {
            OnDayChanged?.Invoke(currentMonth, currentDay);
        }
    }

    private static void NotifySeasonArrival(Season season)
    {
        switch (season)
        {
            case Season.Spring:
                InventoryHUD.ShowStatusMessage("Spring has arrived! Crops flourish (+10% growth).", 3.5f);
                break;
            case Season.Summer:
                InventoryHUD.ShowStatusMessage("Summer has arrived! Warm days ahead.", 3.0f);
                break;
            case Season.Autumn:
                InventoryHUD.ShowStatusMessage("Autumn has arrived! Stockpile Food & Wood before Winter.", 3.5f);
                break;
            case Season.Winter:
                InventoryHUD.ShowStatusMessage("Winter has arrived! Crops slow & houses require daily Firewood.", 4.2f);
                break;
        }
    }

    private void CheckNightStateTransition(bool forceNotify = false)
    {
        bool nowNight = IsNight;
        if (forceNotify || nowNight != _wasNight)
        {
            _wasNight = nowNight;
            OnNightStateChanged?.Invoke(nowNight);
        }
    }
}
