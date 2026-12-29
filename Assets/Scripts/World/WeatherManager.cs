using System;
using UnityEngine;

public enum WeatherType
{
    Clear = 0,
    Overcast = 1,
    Rain = 2,
    Snow = 3
}

/// <summary>
/// Dynamic season-driven weather system (Clear, Overcast, Rain, Snow) with
/// camera-attached viewport particle rigs, smooth lighting/fog/snow-tint blend weights,
/// TimeManager pause/speed scaling, Rain farm boost, Snow off-road slowdown,
/// and SaveGameManager / LAN Co-op sync.
/// </summary>
public class WeatherManager : MonoBehaviour
{
    public static WeatherManager Instance { get; private set; }

    [Header("Weather State")]
    [SerializeField] private WeatherType currentWeather = WeatherType.Clear;
    [SerializeField] private float weatherTimerDays = 0.85f;
    [SerializeField] private float transitionSpeed = 0.22f;

    [Header("Smoothed Blend Weights (0..1)")]
    [SerializeField] private float overcastIntensity;
    [SerializeField] private float rainIntensity;
    [SerializeField] private float snowIntensity;

    private ParticleSystem _rainPs;
    private ParticleSystem _snowPs;
    private Transform _weatherRigRoot;
    private Material _rainMat;
    private Material _snowMat;
    private WindManager _cachedWind;
    private RTSCameraController _cachedRtsCam;

    public WeatherType CurrentWeather => currentWeather;
    public float WeatherTimerDays => weatherTimerDays;
    public float OvercastIntensity => overcastIntensity;
    public float RainIntensity => rainIntensity;
    public float SnowIntensity => snowIntensity;
    public bool IsRaining => rainIntensity > 0.25f;
    public bool IsSnowing => snowIntensity > 0.25f;

    public float SunIntensityMultiplier => Mathf.Lerp(1.0f, 0.64f, Mathf.Max(overcastIntensity, Mathf.Max(rainIntensity, snowIntensity * 0.85f)));
    public float FogDensityMultiplier => 1.0f + overcastIntensity * 0.35f + rainIntensity * 0.65f + snowIntensity * 0.75f;
    public float FarmGrowthMultiplier => 1.0f + rainIntensity * 0.25f; // +25% crop growth in Rain
    public float OffRoadMoveSpeedMultiplier => 1.0f - snowIntensity * 0.12f; // -12% off-road speed in heavy Snow

    public event Action<WeatherType> OnWeatherChanged;

    public static WeatherManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        WeatherManager existing = FindAnyObjectByType<WeatherManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<WeatherManager>();
        return new GameObject("WeatherManager").AddComponent<WeatherManager>();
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

    private void Start()
    {
        BuildViewportParticleRigs();
        ApplyInstantWeightsForCurrentWeather();
    }

    private void OnDestroy()
    {
        if (_weatherRigRoot != null) Destroy(_weatherRigRoot.gameObject);
        if (_rainMat != null) Destroy(_rainMat);
        if (_snowMat != null) Destroy(_snowMat);
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        TimeManager tm = TimeManager.Instance;
        bool isPaused = tm != null && tm.IsPaused;
        float speedMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;

        // 1. Advance seasonal weather schedule (host / single-player only; LAN clients receive weather from host clock).
        bool isLanClient = CoopSessionManager.Instance != null && CoopSessionManager.Instance.Role == CoopSessionRole.Client;
        if (!isLanClient && !isPaused && tm != null && tm.secondsPerDay > 0f)
        {
            float deltaDays = (Time.deltaTime * speedMult) / tm.secondsPerDay;
            weatherTimerDays -= deltaDays;
            if (weatherTimerDays <= 0f)
            {
                PickNextSeasonalWeather(tm.CurrentSeason);
            }
        }

        // 2. Smoothly blend overcast / rain / snow intensities.
        float targetOvercast = currentWeather == WeatherType.Clear ? 0f : 1f;
        float targetRain = currentWeather == WeatherType.Rain ? 1f : 0f;
        float targetSnow = currentWeather == WeatherType.Snow ? 1f : 0f;

        float step = Time.deltaTime * transitionSpeed * (isPaused ? 0.25f : Mathf.Clamp(speedMult, 0.5f, 3f));
        overcastIntensity = Mathf.MoveTowards(overcastIntensity, targetOvercast, step);
        rainIntensity = Mathf.MoveTowards(rainIntensity, targetRain, step);
        snowIntensity = Mathf.MoveTowards(snowIntensity, targetSnow, step);

        // 3. Keep particle rigs centered over the active camera viewport & sync TimeManager speed.
        UpdateParticleRigs(isPaused, speedMult);

        // 4. Drive ambient rain audio loop on VillageAudioManager.
        if (VillageAudioManager.Instance != null)
        {
            VillageAudioManager.Instance.SetRainAmbienceWeight(rainIntensity);
        }
    }

    public void SetWeather(WeatherType nextWeather, float durationDays = -1f)
    {
        if (currentWeather == nextWeather && durationDays < 0f) return;
        currentWeather = nextWeather;
        if (durationDays > 0f)
        {
            weatherTimerDays = durationDays;
        }
        OnWeatherChanged?.Invoke(currentWeather);
    }

    public void RestoreWeatherState(int savedWeather, float savedTimerDays)
    {
        currentWeather = (WeatherType)Mathf.Clamp(savedWeather, 0, 3);
        weatherTimerDays = Mathf.Clamp(savedTimerDays, 0.1f, 3.0f);
        ApplyInstantWeightsForCurrentWeather();
        OnWeatherChanged?.Invoke(currentWeather);
    }

    public string GetShortHudLabel()
    {
        switch (currentWeather)
        {
            case WeatherType.Rain:     return "Rain";
            case WeatherType.Snow:     return "Snow";
            case WeatherType.Overcast: return "Cloudy";
            default:                   return string.Empty;
        }
    }

    private void PickNextSeasonalWeather(Season season)
    {
        float roll = UnityEngine.Random.value;
        WeatherType next;

        switch (season)
        {
            case Season.Winter:
                if (roll < 0.30f) next = WeatherType.Clear;
                else if (roll < 0.55f) next = WeatherType.Overcast;
                else next = WeatherType.Snow;
                break;

            case Season.Summer:
                if (roll < 0.65f) next = WeatherType.Clear;
                else if (roll < 0.85f) next = WeatherType.Overcast;
                else next = WeatherType.Rain;
                break;

            case Season.Autumn:
                if (roll < 0.35f) next = WeatherType.Clear;
                else if (roll < 0.65f) next = WeatherType.Overcast;
                else next = WeatherType.Rain;
                break;

            default: // Spring
                if (roll < 0.40f) next = WeatherType.Clear;
                else if (roll < 0.65f) next = WeatherType.Overcast;
                else next = WeatherType.Rain;
                break;
        }

        weatherTimerDays = UnityEngine.Random.Range(0.55f, 1.35f);
        SetWeather(next);
    }

    private void ApplyInstantWeightsForCurrentWeather()
    {
        overcastIntensity = currentWeather == WeatherType.Clear ? 0f : 1f;
        rainIntensity = currentWeather == WeatherType.Rain ? 1f : 0f;
        snowIntensity = currentWeather == WeatherType.Snow ? 1f : 0f;
    }

    private void BuildViewportParticleRigs()
    {
        if (_weatherRigRoot != null) return;

        GameObject root = new GameObject("WeatherViewportRig");
        DontDestroyOnLoad(root);
        _weatherRigRoot = root.transform;

        Shader psShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                       ?? Shader.Find("Particles/Standard Unlit")
                       ?? Shader.Find("Universal Render Pipeline/Lit");

        _rainMat = new Material(psShader);
        _rainMat.SetColor("_BaseColor", new Color(0.76f, 0.86f, 0.96f, 0.42f));
        if (_rainMat.HasProperty("_Surface")) _rainMat.SetFloat("_Surface", 1f);

        _snowMat = new Material(psShader);
        _snowMat.SetColor("_BaseColor", new Color(0.95f, 0.97f, 1.0f, 0.85f));
        if (_snowMat.HasProperty("_Surface")) _snowMat.SetFloat("_Surface", 1f);

        // 1. Rain particle rig
        GameObject rainGo = new GameObject("RainParticles");
        rainGo.transform.SetParent(_weatherRigRoot, false);
        _rainPs = rainGo.AddComponent<ParticleSystem>();
        var rMain = _rainPs.main;
        rMain.loop = true;
        rMain.playOnAwake = true;
        rMain.simulationSpace = ParticleSystemSimulationSpace.World;
        rMain.maxParticles = 900;
        rMain.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.5f);
        rMain.startSpeed = new ParticleSystem.MinMaxCurve(22f, 28f);
        rMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.10f);
        rMain.startColor = new Color(0.78f, 0.87f, 0.96f, 0.45f);

        var rEmission = _rainPs.emission;
        rEmission.rateOverTime = 0f;

        var rShape = _rainPs.shape;
        rShape.shapeType = ParticleSystemShapeType.Box;
        rShape.scale = new Vector3(58f, 2f, 58f);
        rShape.rotation = new Vector3(90f, 0f, 0f);

        var rVel = _rainPs.velocityOverLifetime;
        rVel.enabled = true;
        rVel.x = 2.4f;
        rVel.y = -24f;
        rVel.z = 0.8f;

        ParticleSystemRenderer rRend = rainGo.GetComponent<ParticleSystemRenderer>();
        rRend.renderMode = ParticleSystemRenderMode.Stretch;
        rRend.lengthScale = 6.5f;
        rRend.velocityScale = 0.06f;
        rRend.sharedMaterial = _rainMat;
        rRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // 2. Snow particle rig
        GameObject snowGo = new GameObject("SnowParticles");
        snowGo.transform.SetParent(_weatherRigRoot, false);
        _snowPs = snowGo.AddComponent<ParticleSystem>();
        var sMain = _snowPs.main;
        sMain.loop = true;
        sMain.playOnAwake = true;
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.maxParticles = 800;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 8.5f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.22f);
        sMain.startColor = new Color(0.96f, 0.98f, 1.0f, 0.88f);

        var sEmission = _snowPs.emission;
        sEmission.rateOverTime = 0f;

        var sShape = _snowPs.shape;
        sShape.shapeType = ParticleSystemShapeType.Box;
        sShape.scale = new Vector3(62f, 3f, 62f);
        sShape.rotation = new Vector3(90f, 0f, 0f);

        var sVel = _snowPs.velocityOverLifetime;
        sVel.enabled = true;
        sVel.x = 1.6f;
        sVel.y = -3.2f;
        sVel.z = 0.6f;

        ParticleSystemRenderer sRend = snowGo.GetComponent<ParticleSystemRenderer>();
        sRend.renderMode = ParticleSystemRenderMode.Billboard;
        sRend.sharedMaterial = _snowMat;
        sRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void UpdateParticleRigs(bool isPaused, float speedMult)
    {
        if (_weatherRigRoot == null) return;

        // Anchor the rig above the camera focus point so particles stay strictly inside the active viewport.
        if (_cachedRtsCam == null) _cachedRtsCam = FindAnyObjectByType<RTSCameraController>();
        if (_cachedRtsCam != null)
        {
            Vector3 p = _cachedRtsCam.transform.position;
            _weatherRigRoot.position = new Vector3(p.x, p.y + 24f, p.z);
        }
        else if (Camera.main != null)
        {
            Vector3 p = Camera.main.transform.position + Camera.main.transform.forward * 18f;
            _weatherRigRoot.position = new Vector3(p.x, p.y + 18f, p.z);
        }

        if (_cachedWind == null) _cachedWind = FindAnyObjectByType<WindManager>();
        Vector2 windDir = (_cachedWind != null && _cachedWind.windDirection.sqrMagnitude > 0.001f)
            ? _cachedWind.windDirection.normalized * Mathf.Max(0.4f, _cachedWind.windStrength * 2.5f)
            : new Vector2(1.2f, 0.4f);

        float simSpeed = isPaused ? 0f : Mathf.Clamp(speedMult, 0.5f, 3f);

        if (_rainPs != null)
        {
            var main = _rainPs.main;
            main.simulationSpeed = simSpeed;
            var em = _rainPs.emission;
            em.rateOverTime = rainIntensity > 0.02f ? rainIntensity * 340f : 0f;
            var vel = _rainPs.velocityOverLifetime;
            vel.x = windDir.x * 2.2f;
            vel.z = windDir.y * 2.2f;
        }

        if (_snowPs != null)
        {
            var main = _snowPs.main;
            main.simulationSpeed = simSpeed;
            var em = _snowPs.emission;
            em.rateOverTime = snowIntensity > 0.02f ? snowIntensity * 220f : 0f;
            var vel = _snowPs.velocityOverLifetime;
            vel.x = windDir.x * 1.3f;
            vel.z = windDir.y * 1.3f;
        }
    }
}
