using System;
using UnityEngine;

/// <summary>
/// In-game calendar, continuous time-of-day (0..1), and monthly tick driver.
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
    [Min(1f)] public float secondsPerDay = 240f;
    [Min(1)] public int daysPerMonth = 10;
    [Range(0f, 10f)] public float speedMultiplier = 1f;

    [Header("Night Thresholds")]
    [Range(0f, 0.5f)] public float dawnThreshold = 0.22f;
    [Range(0.5f, 1f)] public float duskThreshold = 0.78f;

    public event Action<int, int> OnDayChanged;
    public event Action<int> OnNewMonth;
    public event Action<bool> OnNightStateChanged;
    public event Action<float> OnTimeOfDayChanged;

    private bool _wasNight;

    public bool IsNight => timeOfDay < dawnThreshold || timeOfDay > duskThreshold;
    public bool IsPaused => speedMultiplier <= 0.001f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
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
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (speedMultiplier <= 0f || secondsPerDay <= 0f)
        {
            return;
        }

        timeOfDay += (Time.deltaTime * speedMultiplier) / secondsPerDay;

        while (timeOfDay >= 1f)
        {
            timeOfDay -= 1f;
            AdvanceDay();
        }

        CheckNightStateTransition();
        OnTimeOfDayChanged?.Invoke(timeOfDay);
    }

    /// <summary>
    /// Cycles playback speed: 1x -> 4x -> Pause (0x) -> 1x.
    /// </summary>
    public void CycleSpeed()
    {
        if (IsPaused)
        {
            speedMultiplier = 1f;
        }
        else if (speedMultiplier < 2.5f)
        {
            speedMultiplier = 4f;
        }
        else
        {
            speedMultiplier = 0f;
        }
    }

    public string GetSpeedLabel()
    {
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
        currentMonth = Mathf.Max(1, month);
        currentDay = Mathf.Clamp(day, 1, Mathf.Max(1, daysPerMonth));
        timeOfDay = Mathf.Repeat(normalizedTimeOfDay, 1f);

        OnDayChanged?.Invoke(currentMonth, currentDay);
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
            OnDayChanged?.Invoke(currentMonth, currentDay);
            OnNewMonth?.Invoke(currentMonth);
        }
        else
        {
            OnDayChanged?.Invoke(currentMonth, currentDay);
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
