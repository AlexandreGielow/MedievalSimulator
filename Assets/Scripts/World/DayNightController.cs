using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Smooth URP Day/Night lighting controller driven by TimeManager.timeOfDay.
/// Animates Directional Light rotation, color, intensity (with playable moonlight),
/// ambient lighting, and fog color using Inspector-editable Gradients & Curves.
/// </summary>
public class DayNightController : MonoBehaviour
{
    public static DayNightController Instance { get; private set; }

    [Header("References")]
    public Light sunLight;
    public TimeManager timeManager;

    [Header("Sun Orientation")]
    public float sunYawOffset = -35f;
    public const string PrefDayNightCycleKey = "MS_Gameplay_DayNightCycle";
    [Tooltip("When disabled, locks visual lighting to bright golden afternoon daylight while calendar days still advance.")]
    public bool enableDayNightCycle = true;
    [Tooltip("Full night cycle runs only every Nth day (Day 4, 8, 12...). Other days stay in bright daylight / warm golden hour.")]
    [Min(1)] public int nightEveryNDays = 4;
    [Range(0.28f, 0.68f)] public float fixedDaylightTimeOfDay = 0.42f;

    public float EffectiveLightingTimeOfDay { get; private set; } = 0.45f;
    public bool IsFullNightDayActive { get; private set; }

    [Header("Lighting Curves & Gradients")]
    public Gradient sunColorGradient;
    public AnimationCurve sunIntensityCurve;
    public Gradient ambientColorGradient;
    public Gradient fogColorGradient;

    [Header("Seasonal Atmosphere")]
    public bool enableSeasonalTinting = true;
    public bool enableAtmosphericFog = true;
    public bool controlFogDensity = true;
    [Range(0.0005f, 0.015f)] public float baseFogDensity = 0.0055f;

    [Header("Stylized Trilight Ground-Bounce Tints")]
    public Color trilightSkyTint = new Color(0.76f, 0.89f, 1.08f, 1f);
    public Color trilightEquatorTint = new Color(0.96f, 0.94f, 0.89f, 1f);
    public Color trilightGroundBounceTint = new Color(0.64f, 0.58f, 0.41f, 1f);

    [Header("Moving Cloud Shadows (URP Light Cookie)")]
    public bool enableCloudShadows = true;
    [Range(30f, 180f)] public float cloudCookieSize = 72f;
    [Range(0f, 10f)] public float cloudScrollSpeed = 3.6f;
    [Range(0.05f, 0.70f)] public float cloudShadowStrength = 0.46f;

    public Color CurrentGrassTint { get; private set; } = Color.white;

    private TerrainLayer[] _cachedTerrainLayers;
    private Vector4[] _originalDiffuseRemapMax;
    private bool _capturedTerrainRemaps;
    private float _nextTerrainTintTime;
    private Texture2D _cloudCookieTex;
    private float[] _cloudCookieBaseField;
    private Color[] _cloudCookiePixels;
    private float _lastAppliedCloudCoverage = -1f;
    private UniversalAdditionalLightData _sunAdditionalData;
    private WindManager _cachedWind;
    private Vector2 _cloudCookieOffset;

    private static readonly Color NightFogColor = new Color(0.043f, 0.063f, 0.094f, 1f); // #0B1018 dark navy-charcoal
    private static readonly Color NightSkyTintColor = new Color(0.055f, 0.082f, 0.145f, 1f);
    private bool _capturedSkyboxDefaults;
    private Color _origSkyboxGroundColor = new Color(0.369f, 0.349f, 0.341f, 1f);
    private Color _origSkyboxSkyTint = new Color(0.5f, 0.5f, 0.5f, 1f);
    private float _origSkyboxExposure = 1.15f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        enableDayNightCycle = PlayerPrefs.GetInt(PrefDayNightCycleKey, 1) != 0;
        EnsureDefaultCurves();
        ResolveReferences();
    }

    public void SetDayNightCycleEnabled(bool enabled)
    {
        enableDayNightCycle = enabled;
        PlayerPrefs.SetInt(PrefDayNightCycleKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
        ApplyLightingImmediate();
    }

    private void Start()
    {
        ResolveReferences();
        if (sunLight != null)
        {
            // Drive color directly via Gradient so cool slate-blue moonlight isn't tinted orange.
            sunLight.useColorTemperature = false;
            sunLight.shadows = LightShadows.Soft;
            SetupCloudShadowCookie();
        }

        if (Application.isPlaying)
        {
            WeatherManager.EnsureInstance();
            StylizedCloudLayer.EnsureInstance();
            CommandPulseFX.EnsureInstance();
            AmbientVillageLife.EnsureInstance();
            FogOfWarManager.EnsureInstance();
        }

        ApplyLightingImmediate();
    }

    private void Reset()
    {
        EnsureDefaultCurves();
    }

    private void OnDestroy()
    {
        RestoreTerrainLayerTints();
        RestoreSkyboxDefaults();
        if (_cloudCookieTex != null)
        {
            if (sunLight != null && sunLight.cookie == _cloudCookieTex) sunLight.cookie = null;
            Destroy(_cloudCookieTex);
            _cloudCookieTex = null;
        }
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (timeManager == null)
        {
            timeManager = TimeManager.Instance;
            if (timeManager == null)
            {
                return;
            }
        }

        ApplyLighting(timeManager.timeOfDay);
    }

    public void ApplyLightingImmediate()
    {
        ResolveReferences();
        _nextTerrainTintTime = 0f;
        float t = timeManager != null ? timeManager.timeOfDay : 0.45f;
        ApplyLighting(t);
    }

    public void ApplyLighting(float t)
    {
        float rawT = Mathf.Repeat(t, 1f);
        bool isFullNightDay = true;
        if (timeManager != null)
        {
            timeManager.nightEveryNDays = Mathf.Max(1, nightEveryNDays);
            isFullNightDay = timeManager.IsNightScheduledToday;
        }
        IsFullNightDayActive = enableDayNightCycle && isFullNightDay;

        if (!enableDayNightCycle)
        {
            t = Mathf.Clamp01(fixedDaylightTimeOfDay);
        }
        else if (!isFullNightDay)
        {
            // Days 1, 2, 3 (and other non-4th days): stay in crisp daylight -> warm golden-hour -> bright morning
            // using a smooth continuous curve so there is never a harsh lighting jump at midnight.
            float dayWave = 0.5f - 0.5f * Mathf.Cos(rawT * Mathf.PI * 2f); // 0 at midnight/dawn, 1 at noon
            t = Mathf.Lerp(0.71f, 0.44f, dayWave); // 0.71 = warm golden-hour dusk, 0.44 = bright afternoon daylight
        }
        else
        {
            t = rawT;
        }

        EffectiveLightingTimeOfDay = t;

        GetSeasonalModifiers(
            out Color sunTint,
            out float sunIntensityMult,
            out Color ambientTint,
            out Color fogTint,
            out float fogDensityMult,
            out Color terrainTint,
            out Color grassTint);

        // Blend live WeatherManager modifiers (sun dimming, thicker mist/fog, subtle Winter snow ground tint).
        WeatherManager wm = WeatherManager.Instance;
        if (wm != null)
        {
            sunIntensityMult *= wm.SunIntensityMultiplier;
            fogDensityMult *= wm.FogDensityMultiplier;
            if (wm.RainIntensity > 0.01f)
            {
                fogTint = Color.Lerp(fogTint, new Color(0.76f, 0.82f, 0.88f, 1f), wm.RainIntensity * 0.55f);
            }
            if (wm.SnowIntensity > 0.01f)
            {
                float snowT = wm.SnowIntensity;
                fogTint = Color.Lerp(fogTint, new Color(0.90f, 0.94f, 0.98f, 1f), snowT * 0.65f);
                terrainTint = Color.Lerp(terrainTint, new Color(1.06f, 1.09f, 1.14f, 1f), snowT * 0.45f);
                grassTint = Color.Lerp(grassTint, new Color(0.88f, 0.93f, 0.98f, 1f), snowT * 0.55f);
            }
        }

        CurrentGrassTint = grassTint;

        if (sunLight != null)
        {
            // Keep daytime sun at a scenic 26-36 deg elevation arc (strong grounded tree/rock shadows
            // instead of flat overhead noon lighting) while sweeping smoothly east-to-west.
            float effectivePitch;
            float effectiveYaw;
            if (t >= 0.23f && t <= 0.77f)
            {
                float dayT = Mathf.InverseLerp(0.23f, 0.77f, t); // 0 = sunrise, 0.5 = midday, 1 = sunset
                effectivePitch = Mathf.Lerp(14f, 35f, Mathf.Sin(dayT * Mathf.PI));
                effectiveYaw = sunYawOffset + Mathf.Lerp(-55f, 55f, dayT);
                sunLight.shadowStrength = 0.78f;
            }
            else
            {
                float rawSunAngle = t * 360f - 90f;
                float moonAngle = rawSunAngle + 180f;
                if (moonAngle > 360f) moonAngle -= 360f;
                effectivePitch = Mathf.Clamp(moonAngle, 22f, 44f);
                effectiveYaw = sunYawOffset + 25f;
                sunLight.shadowStrength = 0.52f;
            }

            sunLight.transform.rotation = Quaternion.Euler(effectivePitch, effectiveYaw, 0f);
            // Pair warm golden directional sun with cooler sky ambient fill.
            sunLight.color = sunColorGradient.Evaluate(t) * sunTint * new Color(1.04f, 0.99f, 0.92f);
            sunLight.intensity = Mathf.Max(0.05f, sunIntensityCurve.Evaluate(t) * sunIntensityMult);

            UpdateCloudShadowScroll();
        }

        // Balance warm directional sunlight against cooler Trilight sky fill & warm earthy ground-bounce light.
        Color ambientBase = ambientColorGradient.Evaluate(t) * ambientTint;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientBase * trilightSkyTint;
        RenderSettings.ambientEquatorColor = ambientBase * trilightEquatorTint;
        RenderSettings.ambientGroundColor = ambientBase * trilightGroundBounceTint;

        float dayWeight = Mathf.Clamp01(Mathf.InverseLerp(0.20f, 0.34f, t) * (1f - Mathf.InverseLerp(0.68f, 0.82f, t)));

        RenderSettings.fog = enableAtmosphericFog;
        Color finalFogCol = NightFogColor;
        if (enableAtmosphericFog)
        {
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            Color dayFogCol = fogColorGradient.Evaluate(t) * fogTint;
            // Smoothly converge to dark navy-charcoal (#0B1018) at night so distant map edges dissolve into darkness
            // without any greenish-grey seasonal tint.
            finalFogCol = Color.Lerp(NightFogColor, dayFogCol, dayWeight);
            RenderSettings.fogColor = finalFogCol;
            if (controlFogDensity)
            {
                float nightDensity = Mathf.Clamp(baseFogDensity, 0.0048f, 0.0068f);
                RenderSettings.fogDensity = Mathf.Lerp(nightDensity, baseFogDensity, dayWeight) * fogDensityMult;
            }
        }

        // Dim skybox environment reflections at night so matte buildings & props never pick up
        // washed-out daytime skybox cubemap sheen after dusk.
        RenderSettings.reflectionIntensity = Mathf.Lerp(0.10f, 0.72f, dayWeight);

        if (RenderSettings.skybox != null)
        {
            CaptureSkyboxDefaults(RenderSettings.skybox);

            if (RenderSettings.skybox.HasProperty("_Exposure"))
            {
                RenderSettings.skybox.SetFloat("_Exposure", Mathf.Lerp(0.10f, _origSkyboxExposure, dayWeight));
            }
            if (RenderSettings.skybox.HasProperty("_GroundColor"))
            {
                RenderSettings.skybox.SetColor("_GroundColor", Color.Lerp(NightFogColor, _origSkyboxGroundColor, dayWeight));
            }
            if (RenderSettings.skybox.HasProperty("_SkyTint"))
            {
                RenderSettings.skybox.SetColor("_SkyTint", Color.Lerp(NightSkyTintColor, _origSkyboxSkyTint, dayWeight));
            }
        }

        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.backgroundColor = finalFogCol;
        }

        if (Application.isPlaying && enableSeasonalTinting && Time.unscaledTime >= _nextTerrainTintTime)
        {
            _nextTerrainTintTime = Time.unscaledTime + 0.5f;
            ApplyTerrainLayerTint(terrainTint);
        }
    }

    private void GetSeasonalModifiers(
        out Color sunTint,
        out float intensityMult,
        out Color ambientTint,
        out Color fogTint,
        out float fogDensityMult,
        out Color terrainTint,
        out Color grassTint)
    {
        if (!enableSeasonalTinting || timeManager == null)
        {
            sunTint = Color.white;
            intensityMult = 1f;
            ambientTint = Color.white;
            fogTint = Color.white;
            fogDensityMult = 1f;
            terrainTint = Color.white;
            grassTint = Color.white;
            return;
        }

        Season current = timeManager.CurrentSeason;
        Season next = (Season)(((int)current + 1) % 4);
        // Smoothly crossfade during the final 25% of each season.
        float blend = Mathf.InverseLerp(0.75f, 1.0f, timeManager.NormalizedSeasonProgress);

        GetSeasonPalette(current, out Color sA, out float iA, out Color aA, out Color fA, out float fdA, out Color tA, out Color gA);
        GetSeasonPalette(next, out Color sB, out float iB, out Color aB, out Color fB, out float fdB, out Color tB, out Color gB);

        sunTint = Color.Lerp(sA, sB, blend);
        intensityMult = Mathf.Lerp(iA, iB, blend);
        ambientTint = Color.Lerp(aA, aB, blend);
        fogTint = Color.Lerp(fA, fB, blend);
        fogDensityMult = Mathf.Lerp(fdA, fdB, blend);
        terrainTint = Color.Lerp(tA, tB, blend);
        grassTint = Color.Lerp(gA, gB, blend);
    }

    private static void GetSeasonPalette(
        Season season,
        out Color sunTint,
        out float intensityMult,
        out Color ambientTint,
        out Color fogTint,
        out float fogDensityMult,
        out Color terrainTint,
        out Color grassTint)
    {
        switch (season)
        {
            case Season.Spring:
                sunTint = new Color(0.99f, 1.02f, 0.96f);
                intensityMult = 1.00f;
                ambientTint = new Color(0.96f, 1.03f, 0.96f);
                // Fresh light mist in Spring
                fogTint = new Color(0.92f, 1.02f, 0.98f);
                fogDensityMult = 0.96f;
                terrainTint = new Color(0.97f, 1.03f, 0.95f);
                grassTint = new Color(0.92f, 1.08f, 0.88f);
                break;
            case Season.Summer:
                sunTint = new Color(1.04f, 0.99f, 0.90f);
                intensityMult = 1.08f;
                ambientTint = new Color(1.03f, 1.00f, 0.93f);
                // Clear pale blue in Summer
                fogTint = new Color(0.92f, 0.98f, 1.06f);
                fogDensityMult = 0.84f;
                terrainTint = new Color(1.02f, 1.00f, 0.94f);
                grassTint = new Color(1.02f, 1.00f, 0.88f);
                break;
            case Season.Autumn:
                sunTint = new Color(1.06f, 0.86f, 0.68f);
                intensityMult = 0.94f;
                ambientTint = new Color(1.04f, 0.88f, 0.74f);
                // Warm golden haze in Autumn
                fogTint = new Color(1.08f, 0.92f, 0.72f);
                fogDensityMult = 1.15f;
                terrainTint = new Color(1.10f, 0.88f, 0.68f);
                grassTint = new Color(1.12f, 0.82f, 0.52f);
                break;
            default: // Winter
                sunTint = new Color(0.84f, 0.93f, 1.08f);
                intensityMult = 0.84f;
                ambientTint = new Color(0.82f, 0.92f, 1.12f);
                // Crisp pale blue-white in Winter
                fogTint = new Color(0.94f, 0.98f, 1.08f);
                fogDensityMult = 1.32f;
                terrainTint = new Color(1.12f, 1.18f, 1.26f);
                grassTint = new Color(0.88f, 0.95f, 1.06f);
                break;
        }
    }

    private void ApplyTerrainLayerTint(Color terrainTint)
    {
        if (!_capturedTerrainRemaps)
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null) return;

            _cachedTerrainLayers = terrain.terrainData.terrainLayers;
            if (_cachedTerrainLayers == null || _cachedTerrainLayers.Length == 0) return;

            _originalDiffuseRemapMax = new Vector4[_cachedTerrainLayers.Length];
            for (int i = 0; i < _cachedTerrainLayers.Length; i++)
            {
                _originalDiffuseRemapMax[i] = _cachedTerrainLayers[i] != null
                    ? _cachedTerrainLayers[i].diffuseRemapMax
                    : Vector4.one;
            }
            _capturedTerrainRemaps = true;
        }

        if (_cachedTerrainLayers == null) return;

        for (int i = 0; i < _cachedTerrainLayers.Length; i++)
        {
            TerrainLayer layer = _cachedTerrainLayers[i];
            if (layer == null) continue;
            Vector4 orig = _originalDiffuseRemapMax[i];
            layer.diffuseRemapMax = new Vector4(
                orig.x * terrainTint.r,
                orig.y * terrainTint.g,
                orig.z * terrainTint.b,
                orig.w);
        }
    }

    private void CaptureSkyboxDefaults(Material skybox)
    {
        if (_capturedSkyboxDefaults || skybox == null) return;
        _capturedSkyboxDefaults = true;
        if (skybox.HasProperty("_GroundColor")) _origSkyboxGroundColor = skybox.GetColor("_GroundColor");
        if (skybox.HasProperty("_SkyTint")) _origSkyboxSkyTint = skybox.GetColor("_SkyTint");
        if (skybox.HasProperty("_Exposure")) _origSkyboxExposure = Mathf.Max(0.85f, skybox.GetFloat("_Exposure"));
    }

    private void RestoreSkyboxDefaults()
    {
        if (!_capturedSkyboxDefaults || RenderSettings.skybox == null) return;
        if (RenderSettings.skybox.HasProperty("_GroundColor")) RenderSettings.skybox.SetColor("_GroundColor", _origSkyboxGroundColor);
        if (RenderSettings.skybox.HasProperty("_SkyTint")) RenderSettings.skybox.SetColor("_SkyTint", _origSkyboxSkyTint);
        if (RenderSettings.skybox.HasProperty("_Exposure")) RenderSettings.skybox.SetFloat("_Exposure", _origSkyboxExposure);
        _capturedSkyboxDefaults = false;
    }

    private void RestoreTerrainLayerTints()
    {
        if (!_capturedTerrainRemaps || _cachedTerrainLayers == null || _originalDiffuseRemapMax == null)
        {
            return;
        }

        for (int i = 0; i < _cachedTerrainLayers.Length; i++)
        {
            if (_cachedTerrainLayers[i] != null)
            {
                _cachedTerrainLayers[i].diffuseRemapMax = _originalDiffuseRemapMax[i];
            }
        }
        _capturedTerrainRemaps = false;
    }

    private void ResolveReferences()
    {
        if (timeManager == null)
        {
            timeManager = TimeManager.Instance != null ? TimeManager.Instance : FindAnyObjectByType<TimeManager>();
        }

        if (sunLight == null)
        {
            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    sunLight = lights[i];
                    break;
                }
            }
        }
    }

    private void EnsureDefaultCurves()
    {
        if (sunColorGradient == null || sunColorGradient.colorKeys == null || sunColorGradient.colorKeys.Length < 2)
        {
            sunColorGradient = new Gradient();
            sunColorGradient.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.42f, 0.54f, 0.78f), 0.00f), // Midnight slate-blue
                    new GradientColorKey(new Color(0.55f, 0.50f, 0.72f), 0.21f), // Pre-dawn
                    new GradientColorKey(new Color(1.00f, 0.62f, 0.30f), 0.27f), // Sunrise amber
                    new GradientColorKey(new Color(1.00f, 0.96f, 0.88f), 0.50f), // Noon soft warm white
                    new GradientColorKey(new Color(1.00f, 0.58f, 0.28f), 0.73f), // Sunset orange-amber
                    new GradientColorKey(new Color(0.50f, 0.50f, 0.72f), 0.79f), // Dusk twilight
                    new GradientColorKey(new Color(0.42f, 0.54f, 0.78f), 1.00f)  // Midnight slate-blue
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 1f)
                }
            );
        }

        if (sunIntensityCurve == null || sunIntensityCurve.length < 2)
        {
            sunIntensityCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.24f),
                new Keyframe(0.20f, 0.20f),
                new Keyframe(0.23f, 0.14f),
                new Keyframe(0.29f, 1.05f),
                new Keyframe(0.50f, 1.45f),
                new Keyframe(0.71f, 1.05f),
                new Keyframe(0.77f, 0.14f),
                new Keyframe(0.80f, 0.20f),
                new Keyframe(1.00f, 0.24f)
            );
        }

        if (ambientColorGradient == null || ambientColorGradient.colorKeys == null || ambientColorGradient.colorKeys.Length < 2)
        {
            ambientColorGradient = new Gradient();
            ambientColorGradient.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.18f, 0.22f, 0.36f), 0.00f), // Cozy playable indigo
                    new GradientColorKey(new Color(0.24f, 0.24f, 0.36f), 0.21f),
                    new GradientColorKey(new Color(0.52f, 0.44f, 0.42f), 0.28f), // Warm sunrise ambient
                    new GradientColorKey(new Color(0.58f, 0.64f, 0.68f), 0.50f), // Warm daylight sky
                    new GradientColorKey(new Color(0.52f, 0.42f, 0.40f), 0.72f), // Warm sunset ambient
                    new GradientColorKey(new Color(0.22f, 0.23f, 0.36f), 0.79f),
                    new GradientColorKey(new Color(0.18f, 0.22f, 0.36f), 1.00f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 1f)
                }
            );
        }

        if (fogColorGradient == null || fogColorGradient.colorKeys == null || fogColorGradient.colorKeys.Length < 2)
        {
            fogColorGradient = new Gradient();
            fogColorGradient.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.12f, 0.15f, 0.26f), 0.00f),
                    new GradientColorKey(new Color(0.82f, 0.58f, 0.40f), 0.26f),
                    new GradientColorKey(new Color(0.620f, 0.663f, 0.710f), 0.50f), // #9EA9B5 cool horizon perspective fog
                    new GradientColorKey(new Color(0.84f, 0.54f, 0.36f), 0.74f),
                    new GradientColorKey(new Color(0.12f, 0.15f, 0.26f), 1.00f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 1f)
                }
            );
        }
    }

    private void SetupCloudShadowCookie()
    {
        if (!enableCloudShadows || sunLight == null) return;

        const int res = 128;
        if (_cloudCookieTex == null)
        {
            _cloudCookieTex = new Texture2D(res, res, TextureFormat.RGBA32, mipChain: false)
            {
                name = "ProceduralCloudCookie",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            _cloudCookieBaseField = new float[res * res];
            _cloudCookiePixels = new Color[res * res];

            // Tileable 3-octave periodic cloud pattern so UV scrolling across 480x480m has zero seams.
            for (int y = 0; y < res; y++)
            {
                float ny = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float nx = (float)x / res;
                    float c1 = TileableCloudWave(nx, ny, 2f, 3f, 0.4f);
                    float c2 = TileableCloudWave(nx, ny, 4f, 5f, 1.7f) * 0.5f;
                    float c3 = TileableCloudWave(nx, ny, 7f, 6f, 2.9f) * 0.25f;
                    _cloudCookieBaseField[y * res + x] = Mathf.Clamp01((c1 + c2 + c3) / 1.75f);
                }
            }

            _lastAppliedCloudCoverage = -1f;
            RebuildCloudCookieForCoverage(0.5f);
        }

        _sunAdditionalData = sunLight.GetComponent<UniversalAdditionalLightData>();
        if (_sunAdditionalData == null)
        {
            _sunAdditionalData = sunLight.gameObject.AddComponent<UniversalAdditionalLightData>();
        }
        _sunAdditionalData.lightCookieSize = new Vector2(cloudCookieSize, cloudCookieSize);
    }

    private void RebuildCloudCookieForCoverage(float coverage)
    {
        if (_cloudCookieTex == null || _cloudCookieBaseField == null || _cloudCookiePixels == null) return;
        _lastAppliedCloudCoverage = coverage;

        // Higher coverage -> lower threshold (wider cloud shadows) and deeper contrast.
        float strength = Mathf.Clamp(cloudShadowStrength, 0.05f, 0.70f) * Mathf.Lerp(0.35f, 1.0f, coverage);
        float minVal = 1f - strength;
        float lowEdge = Mathf.Lerp(0.68f, 0.28f, coverage);
        float highEdge = Mathf.Clamp01(lowEdge + 0.26f);

        for (int i = 0; i < _cloudCookieBaseField.Length; i++)
        {
            float shadowMask = Mathf.SmoothStep(lowEdge, highEdge, _cloudCookieBaseField[i]);
            float brightness = Mathf.Lerp(1f, minVal, shadowMask);
            _cloudCookiePixels[i] = new Color(brightness, brightness, brightness, brightness);
        }

        _cloudCookieTex.SetPixels(_cloudCookiePixels);
        _cloudCookieTex.Apply(false, makeNoLongerReadable: false);
    }

    private void UpdateCloudShadowScroll()
    {
        if (!enableCloudShadows || sunLight == null)
        {
            if (sunLight != null && sunLight.cookie == _cloudCookieTex) sunLight.cookie = null;
            return;
        }

        if (_cloudCookieTex == null)
        {
            SetupCloudShadowCookie();
        }
        if (_sunAdditionalData == null) return;

        float coverage = StylizedCloudLayer.Instance != null ? StylizedCloudLayer.Instance.CurrentCloudCoverage : 0.5f;
        if (coverage < 0.06f)
        {
            // Clear sky phase: disable cloud shadow cookie cleanly so sunlight is completely uninterrupted.
            if (sunLight.cookie == _cloudCookieTex) sunLight.cookie = null;
            return;
        }

        if (sunLight.cookie != _cloudCookieTex)
        {
            sunLight.cookie = _cloudCookieTex;
        }

        if (Mathf.Abs(coverage - _lastAppliedCloudCoverage) >= 0.05f)
        {
            RebuildCloudCookieForCoverage(coverage);
        }

        TimeManager tm = timeManager != null ? timeManager : TimeManager.Instance;
        if (tm != null && tm.IsPaused) return;
        float speedMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;

        if (_cachedWind == null) _cachedWind = FindAnyObjectByType<WindManager>();
        Vector2 windDir = (_cachedWind != null && _cachedWind.windDirection.sqrMagnitude > 0.001f)
            ? _cachedWind.windDirection.normalized
            : new Vector2(1f, 0.35f).normalized;
        float windFactor = _cachedWind != null ? Mathf.Clamp(_cachedWind.windStrength * 1.5f, 0.35f, 2.2f) : 1f;

        _cloudCookieOffset += windDir * (cloudScrollSpeed * windFactor * speedMult * Time.deltaTime);
        // Keep offset wrapped cleanly to avoid float precision drift over long sessions.
        float wrap = Mathf.Max(10f, cloudCookieSize);
        _cloudCookieOffset.x = Mathf.Repeat(_cloudCookieOffset.x, wrap);
        _cloudCookieOffset.y = Mathf.Repeat(_cloudCookieOffset.y, wrap);

        _sunAdditionalData.lightCookieSize = new Vector2(cloudCookieSize, cloudCookieSize);
        _sunAdditionalData.lightCookieOffset = _cloudCookieOffset;
    }

    private static float TileableCloudWave(float u, float v, float fx, float fy, float phase)
    {
        float a = u * Mathf.PI * 2f * fx + phase;
        float b = v * Mathf.PI * 2f * fy - phase * 0.7f;
        float w1 = Mathf.Sin(a + Mathf.Cos(b) * 0.65f);
        float w2 = Mathf.Cos(b + Mathf.Sin(a) * 0.65f);
        return (w1 * 0.5f + w2 * 0.5f) * 0.5f + 0.5f;
    }
}
