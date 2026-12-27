using UnityEngine;

/// <summary>
/// Reactive village Point Light controller (Campfire flames, House windows).
/// Smoothly ramps intensity & range up at dusk/night with a gentle organic fire flicker.
/// </summary>
public class NightLightController : MonoBehaviour
{
    [Header("References")]
    public Light targetLight;

    [Header("Day / Night Intensities")]
    public float dayIntensity = 4.0f;
    public float nightIntensity = 9.5f;
    public float dayRange = 8.0f;
    public float nightRange = 13.5f;

    [Header("Flicker Settings")]
    public bool enableFlicker = true;
    [Range(0f, 0.35f)] public float flickerAmplitude = 0.10f;
    [Range(0.5f, 15f)] public float flickerSpeed = 5.5f;

    [Header("Transition")]
    [Min(0.5f)] public float blendSpeed = 2.5f;

    private float _nightBlend;
    private float _noiseSeed;

    private void Awake()
    {
        if (targetLight == null)
        {
            targetLight = GetComponentInChildren<Light>();
        }

        _noiseSeed = Random.Range(0f, 100f);
    }

    private void OnEnable()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm != null)
        {
            tm.OnNightStateChanged -= HandleNightStateChanged;
            tm.OnNightStateChanged += HandleNightStateChanged;
            _nightBlend = tm.IsNight ? 1f : 0f;
        }
    }

    private void Start()
    {
        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindFirstObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.OnNightStateChanged -= HandleNightStateChanged;
            tm.OnNightStateChanged += HandleNightStateChanged;
            _nightBlend = ComputeTargetNightFactor(tm.timeOfDay);
        }

        ApplyLightValues();
    }

    private void OnDisable()
    {
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnNightStateChanged -= HandleNightStateChanged;
        }
    }

    private void Update()
    {
        if (targetLight == null)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        float desiredBlend = tm != null ? ComputeTargetNightFactor(tm.timeOfDay) : 0f;
        _nightBlend = Mathf.MoveTowards(_nightBlend, desiredBlend, blendSpeed * Time.deltaTime);

        ApplyLightValues();
    }

    private void HandleNightStateChanged(bool isNight)
    {
        // Smoothly handled each frame via ComputeTargetNightFactor; hook kept for instant events.
    }

    private void ApplyLightValues()
    {
        if (targetLight == null)
        {
            return;
        }

        float baseIntensity = Mathf.Lerp(dayIntensity, nightIntensity, _nightBlend);
        float baseRange = Mathf.Lerp(dayRange, nightRange, _nightBlend);

        float flicker = 1f;
        if (enableFlicker && baseIntensity > 0.02f)
        {
            float n = Mathf.PerlinNoise(_noiseSeed, Time.time * flickerSpeed) * 2f - 1f;
            float s = Mathf.Sin(Time.time * (flickerSpeed * 1.4f) + _noiseSeed);
            flicker = 1f + (n * 0.65f + s * 0.35f) * flickerAmplitude;
        }

        float finalIntensity = Mathf.Max(0f, baseIntensity * flicker);
        targetLight.intensity = finalIntensity;
        targetLight.range = baseRange;
        targetLight.enabled = finalIntensity > 0.02f;
    }

    private static float ComputeTargetNightFactor(float t)
    {
        // Ramp smoothly from 0 -> 1 between 0.70 and 0.80 (dusk), and 1 -> 0 between 0.20 and 0.30 (dawn).
        if (t >= 0.30f && t <= 0.70f)
        {
            return 0f;
        }

        if (t > 0.70f && t < 0.80f)
        {
            return Mathf.SmoothStep(0f, 1f, (t - 0.70f) / 0.10f);
        }

        if (t > 0.20f && t < 0.30f)
        {
            return 1f - Mathf.SmoothStep(0f, 1f, (t - 0.20f) / 0.10f);
        }

        return 1f;
    }
}
