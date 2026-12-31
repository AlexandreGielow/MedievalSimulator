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

    [Header("Feature Toggles")]
    [Tooltip("When false, disables all rain precipitation, ground wetness sheen, and rain audio without deleting rain rigs/hooks.")]
    [SerializeField] private bool enableRain = false;

    [Header("Weather State")]
    [SerializeField] private WeatherType currentWeather = WeatherType.Clear;
    [SerializeField] private float weatherTimerDays = 0.85f;
    [SerializeField] private float transitionSpeed = 0.22f;

    [Header("Smoothed Blend Weights (0..1)")]
    [SerializeField] private float overcastIntensity;
    [SerializeField] private float rainIntensity;
    [SerializeField] private float snowIntensity;

    private ParticleSystem _rainPs;
    private ParticleSystem _rainSplashPs;
    private ParticleSystem _snowPs;
    private Transform _weatherRigRoot;
    private Material _rainMat;
    private Material _snowMat;
    private WindManager _cachedWind;
    private RTSCameraController _cachedRtsCam;
    private float _groundWetness;
    private float[] _originalLayerSmoothness;
    private TerrainLayer[] _trackedTerrainLayers;

    public bool EnableRain
    {
        get => enableRain;
        set
        {
            if (enableRain == value) return;
            enableRain = value;
            if (!enableRain) EnforceRainDisabled();
        }
    }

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
        RestoreDryTerrainSmoothness();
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

        if (!enableRain)
        {
            EnforceRainDisabled();
        }

        // 2. Smoothly blend overcast / rain / snow intensities.
        float targetOvercast = currentWeather == WeatherType.Clear ? 0f : 1f;
        float targetRain = (enableRain && currentWeather == WeatherType.Rain) ? 1f : 0f;
        float targetSnow = currentWeather == WeatherType.Snow ? 1f : 0f;

        float step = Time.deltaTime * transitionSpeed * (isPaused ? 0.25f : Mathf.Clamp(speedMult, 0.5f, 3f));
        overcastIntensity = Mathf.MoveTowards(overcastIntensity, targetOvercast, step);
        rainIntensity = enableRain ? Mathf.MoveTowards(rainIntensity, targetRain, step) : 0f;
        snowIntensity = Mathf.MoveTowards(snowIntensity, targetSnow, step);

        // 3. Keep particle rigs centered over the active camera viewport & sync TimeManager speed.
        UpdateParticleRigs(isPaused, speedMult);

        // 4. Smoothly blend terrain/ground wetness sheen during rain and dry back to matte when clear.
        UpdateGroundWetness(isPaused, speedMult);

        // 5. Drive ambient rain audio loop on VillageAudioManager.
        if (VillageAudioManager.Instance != null)
        {
            VillageAudioManager.Instance.SetRainAmbienceWeight(enableRain ? rainIntensity : 0f);
        }
    }

    public void SetWeather(WeatherType nextWeather, float durationDays = -1f)
    {
        if (!enableRain && nextWeather == WeatherType.Rain)
        {
            nextWeather = WeatherType.Overcast;
        }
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
        WeatherType restored = (WeatherType)Mathf.Clamp(savedWeather, 0, 3);
        if (!enableRain && restored == WeatherType.Rain)
        {
            restored = WeatherType.Overcast;
        }
        currentWeather = restored;
        weatherTimerDays = Mathf.Clamp(savedTimerDays, 0.1f, 3.0f);
        ApplyInstantWeightsForCurrentWeather();
        if (!enableRain) EnforceRainDisabled();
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

        if (!enableRain && next == WeatherType.Rain)
        {
            next = WeatherType.Overcast;
        }

        weatherTimerDays = UnityEngine.Random.Range(0.55f, 1.35f);
        SetWeather(next);
    }

    private void ApplyInstantWeightsForCurrentWeather()
    {
        if (!enableRain && currentWeather == WeatherType.Rain)
        {
            currentWeather = WeatherType.Overcast;
        }
        overcastIntensity = currentWeather == WeatherType.Clear ? 0f : 1f;
        rainIntensity = (enableRain && currentWeather == WeatherType.Rain) ? 1f : 0f;
        snowIntensity = currentWeather == WeatherType.Snow ? 1f : 0f;
    }

    private void EnforceRainDisabled()
    {
        if (currentWeather == WeatherType.Rain)
        {
            currentWeather = WeatherType.Overcast;
        }
        rainIntensity = 0f;
        if (_rainPs != null)
        {
            var em = _rainPs.emission;
            em.rateOverTime = 0f;
            if (_rainPs.particleCount > 0) _rainPs.Clear();
        }
        if (_rainSplashPs != null)
        {
            var em = _rainSplashPs.emission;
            em.rateOverTime = 0f;
            if (_rainSplashPs.particleCount > 0) _rainSplashPs.Clear();
        }
        if (_groundWetness > 0f)
        {
            _groundWetness = 0f;
            RestoreDryTerrainSmoothness();
        }
        if (VillageAudioManager.Instance != null)
        {
            VillageAudioManager.Instance.SetRainAmbienceWeight(0f);
        }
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
        rMain.startSize = new ParticleSystem.MinMaxCurve(0.065f, 0.11f);
        rMain.startColor = new Color(0.84f, 0.91f, 0.98f, 0.52f);

        var rEmission = _rainPs.emission;
        rEmission.rateOverTime = 0f;

        var rShape = _rainPs.shape;
        rShape.shapeType = ParticleSystemShapeType.Box;
        rShape.scale = new Vector3(58f, 2f, 58f);
        rShape.rotation = new Vector3(90f, 0f, 0f);

        var rVel = _rainPs.velocityOverLifetime;
        rVel.enabled = true;
        rVel.x = 2.4f;
        rVel.y = -26f;
        rVel.z = 0.8f;

        ParticleSystemRenderer rRend = rainGo.GetComponent<ParticleSystemRenderer>();
        rRend.renderMode = ParticleSystemRenderMode.Stretch;
        rRend.lengthScale = 8.5f;
        rRend.velocityScale = 0.065f;
        rRend.sharedMaterial = _rainMat;
        rRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // 1b. Subtle ground rain splash ripples
        GameObject splashGo = new GameObject("RainGroundSplashes");
        splashGo.transform.SetParent(_weatherRigRoot, false);
        splashGo.transform.localPosition = new Vector3(0f, -23.6f, 0f);
        _rainSplashPs = splashGo.AddComponent<ParticleSystem>();
        _rainSplashPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var spMain = _rainSplashPs.main;
        spMain.loop = true;
        spMain.playOnAwake = true;
        spMain.simulationSpace = ParticleSystemSimulationSpace.World;
        spMain.maxParticles = 180;
        spMain.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.30f);
        spMain.startSpeed = 0f;
        spMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        spMain.startColor = new Color(0.82f, 0.90f, 0.98f, 0.42f);
        var spEm = _rainSplashPs.emission;
        spEm.rateOverTime = 0f;
        var spShape = _rainSplashPs.shape;
        spShape.shapeType = ParticleSystemShapeType.Box;
        spShape.scale = new Vector3(48f, 0.4f, 48f);
        var spSol = _rainSplashPs.sizeOverLifetime;
        spSol.enabled = true;
        spSol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1.85f)));
        ParticleSystemRenderer spRend = splashGo.GetComponent<ParticleSystemRenderer>();
        spRend.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        spRend.sharedMaterial = _rainMat;
        spRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _rainSplashPs.Play();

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

        if (_rainSplashPs != null)
        {
            var main = _rainSplashPs.main;
            main.simulationSpeed = simSpeed;
            var em = _rainSplashPs.emission;
            em.rateOverTime = rainIntensity > 0.05f ? rainIntensity * 68f : 0f;
            Vector3 rigPos = _weatherRigRoot.position;
            float groundY = TerrainUtility.SampleHeight(new Vector3(rigPos.x, 0f, rigPos.z));
            _rainSplashPs.transform.position = new Vector3(rigPos.x, groundY + 0.12f, rigPos.z);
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

    private void UpdateGroundWetness(bool isPaused, float speedMult)
    {
        float targetWet = (enableRain && rainIntensity > 0.05f) ? rainIntensity : 0f;
        float rate = targetWet > _groundWetness ? 0.18f : 0.08f; // Wets faster than it dries
        float nextWet = Mathf.MoveTowards(_groundWetness, targetWet, Time.deltaTime * rate * (isPaused ? 0.1f : Mathf.Clamp(speedMult, 0.5f, 3f)));
        if (Mathf.Approximately(nextWet, _groundWetness)) return;
        _groundWetness = nextWet;

        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null || terrain.terrainData == null) return;

        if (_trackedTerrainLayers == null)
        {
            _trackedTerrainLayers = terrain.terrainData.terrainLayers;
            if (_trackedTerrainLayers == null || _trackedTerrainLayers.Length == 0) return;
            _originalLayerSmoothness = new float[_trackedTerrainLayers.Length];
            for (int i = 0; i < _trackedTerrainLayers.Length; i++)
            {
                _originalLayerSmoothness[i] = _trackedTerrainLayers[i] != null ? _trackedTerrainLayers[i].smoothness : 0.12f;
            }
        }

        for (int i = 0; i < _trackedTerrainLayers.Length; i++)
        {
            TerrainLayer layer = _trackedTerrainLayers[i];
            if (layer == null) continue;
            // Dirt roads (layer 3) & packed stone catch stronger wet sky sheen than grassy slopes.
            float wetPeak = (i == 3) ? 0.72f : 0.48f;
            layer.smoothness = Mathf.Lerp(_originalLayerSmoothness[i], wetPeak, _groundWetness);
        }
    }

    private void RestoreDryTerrainSmoothness()
    {
        if (_trackedTerrainLayers == null || _originalLayerSmoothness == null) return;
        for (int i = 0; i < _trackedTerrainLayers.Length && i < _originalLayerSmoothness.Length; i++)
        {
            if (_trackedTerrainLayers[i] != null)
            {
                _trackedTerrainLayers[i].smoothness = _originalLayerSmoothness[i];
            }
        }
    }
}
