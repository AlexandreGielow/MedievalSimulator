using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Lightweight, GPU-cheap stylized cloud dome overhead (zero raymarching, zero shadows).
/// Follows the camera XZ so players never reach the edge across the 480x480m valley,
/// drifts smoothly with WindManager, and tints dynamically by time-of-day
/// (warm white daytime, peach/gold sunset, cool soft slate-blue at night).
/// </summary>
public class StylizedCloudLayer : MonoBehaviour
{
    public static StylizedCloudLayer Instance { get; private set; }

    [Header("Cloud Layout")]
    [Min(50f)] public float domeRadius = 420f;
    [Min(20f)] public float cloudAltitude = 115f;

    [Header("Cloud Appearance & Motion")]
    [Range(0f, 0.2f)] public float cloudSpeed = 0.018f;
    [Range(0.15f, 0.80f)] public float cloudDensity = 0.48f;
    [Range(0.8f, 6.0f)] public float cloudScale = 2.4f;
    [Range(0.1f, 1.0f)] public float cloudOpacity = 0.80f;

    [Header("Cloud Coverage Cycle (None -> Less -> More)")]
    [Tooltip("Smoothly cycles between clear sky (no clouds), scattered light clouds, and fuller cloud cover.")]
    public bool enableCloudCycle = true;
    [Min(0.25f)] public float cycleDurationDays = 1.5f;
    [Range(0f, 1f)] public float manualCloudCoverage = 0.50f;

    /// <summary>Live normalized cloud coverage (0 = no clouds, 0.45 = light/scattered, 1 = heavy clouds).</summary>
    public float CurrentCloudCoverage { get; private set; } = 0.5f;

    [Header("Time-of-Day Cloud Tints")]
    public Color daySunlitColor = new Color(1.00f, 0.985f, 0.94f, 1f);
    public Color dayShadowColor = new Color(0.76f, 0.82f, 0.89f, 1f);
    public Color sunsetSunlitColor = new Color(1.00f, 0.74f, 0.50f, 1f);
    public Color sunsetShadowColor = new Color(0.64f, 0.50f, 0.56f, 1f);
    public Color nightSunlitColor = new Color(0.42f, 0.50f, 0.64f, 1f);
    public Color nightShadowColor = new Color(0.22f, 0.28f, 0.38f, 1f);

    private Mesh _domeMesh;
    private Material _cloudMat;
    private MeshRenderer _renderer;
    private Vector2 _windOffset;
    private WindManager _cachedWind;

    private static readonly int PropCloudColor = Shader.PropertyToID("_CloudColor");
    private static readonly int PropShadowColor = Shader.PropertyToID("_ShadowColor");
    private static readonly int PropCloudScale = Shader.PropertyToID("_CloudScale");
    private static readonly int PropCloudDensity = Shader.PropertyToID("_CloudDensity");
    private static readonly int PropCloudOpacity = Shader.PropertyToID("_CloudOpacity");
    private static readonly int PropWindOffset = Shader.PropertyToID("_WindOffset");

    public static StylizedCloudLayer EnsureInstance()
    {
        if (Instance != null) return Instance;
        StylizedCloudLayer existing = FindAnyObjectByType<StylizedCloudLayer>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("StylizedCloudDome");
        Transform lightingParent = GameObject.Find("[Lighting]")?.transform;
        if (lightingParent != null) go.transform.SetParent(lightingParent, false);
        return go.AddComponent<StylizedCloudLayer>();
    }

    public const string PrefCloudsEnabledKey = "MS_Graphics_CloudsEnabled";
    public static bool IsCloudsEnabled { get; private set; } = true;

    public static bool LoadCloudsEnabledPref()
    {
        IsCloudsEnabled = PlayerPrefs.GetInt(PrefCloudsEnabledKey, 1) != 0;
        return IsCloudsEnabled;
    }

    public static void SetCloudsEnabled(bool enabled)
    {
        IsCloudsEnabled = enabled;
        PlayerPrefs.SetInt(PrefCloudsEnabledKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
        if (Instance != null && Instance._renderer != null)
        {
            Instance._renderer.enabled = enabled;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        LoadCloudsEnabledPref();
        BuildCloudDome();
    }

    private void OnDestroy()
    {
        if (_domeMesh != null) Destroy(_domeMesh);
        if (_cloudMat != null) Destroy(_cloudMat);
        if (Instance == this) Instance = null;
    }

    private void LateUpdate()
    {
        if (_cloudMat == null) return;
        if (!IsCloudsEnabled)
        {
            if (_renderer != null && _renderer.enabled) _renderer.enabled = false;
            CurrentCloudCoverage = 0f;
            return;
        }

        // Keep dome centered over camera XZ so the horizon cloud cover is seamless across the 480x480m map.
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 cp = cam.transform.position;
            transform.position = new Vector3(cp.x, cloudAltitude - domeRadius * 0.28f, cp.z);
        }

        // Scroll clouds gently with WindManager and TimeManager speed.
        TimeManager tm = TimeManager.Instance;
        float speedMult = (tm != null && !tm.IsPaused) ? Mathf.Clamp(tm.speedMultiplier, 0.25f, 4f) : 0.25f;
        if (_cachedWind == null) _cachedWind = FindAnyObjectByType<WindManager>();
        Vector2 windDir = (_cachedWind != null && _cachedWind.windDirection.sqrMagnitude > 0.001f)
            ? _cachedWind.windDirection.normalized
            : new Vector2(0.85f, 0.52f);

        _windOffset += windDir * (cloudSpeed * speedMult * Time.deltaTime);

        // Compute dynamic cloud tint from effective lighting time-of-day.
        float t = DayNightController.Instance != null
            ? DayNightController.Instance.EffectiveLightingTimeOfDay
            : (tm != null ? tm.timeOfDay : 0.45f);

        // 0 = night, 1 = full day
        float dayWeight = Mathf.Clamp01(Mathf.InverseLerp(0.20f, 0.34f, t) * (1f - Mathf.InverseLerp(0.66f, 0.80f, t)));
        // Peak peach/gold around sunrise (0.26) and sunset/golden-hour (0.72)
        float sunrisePeak = Mathf.Exp(-Mathf.Pow((t - 0.26f) / 0.075f, 2f));
        float sunsetPeak = Mathf.Exp(-Mathf.Pow((t - 0.72f) / 0.085f, 2f));
        float goldenWeight = Mathf.Clamp01(Mathf.Max(sunrisePeak, sunsetPeak));

        Color sunlit = Color.Lerp(nightSunlitColor, daySunlitColor, dayWeight);
        Color shadow = Color.Lerp(nightShadowColor, dayShadowColor, dayWeight);
        sunlit = Color.Lerp(sunlit, sunsetSunlitColor, goldenWeight * 0.85f);
        shadow = Color.Lerp(shadow, sunsetShadowColor, goldenWeight * 0.75f);

        // Compute natural cloud coverage cycle (no clouds -> less clouds -> more clouds) synced to TimeManager clock.
        float coverage = manualCloudCoverage;
        if (enableCloudCycle)
        {
            float continuousDays = tm != null
                ? (tm.TotalDayNumber - 1) + Mathf.Repeat(tm.timeOfDay, 1f)
                : Time.time / 120f;
            float phase = (continuousDays / Mathf.Max(0.25f, cycleDurationDays)) * Mathf.PI * 2f;
            // Smooth wave with clear-sky plateaus (0), scattered phases (~0.45), and fuller cloud banks (~0.95).
            float rawWave = 0.5f + 0.5f * Mathf.Sin(phase) * 0.78f + 0.22f * Mathf.Cos(phase * 0.47f + 1.1f);
            coverage = Mathf.Clamp01(Mathf.InverseLerp(0.16f, 0.92f, rawWave));
        }

        // Slightly fuller clouds when WeatherManager is Overcast or Snowing.
        WeatherManager wm = WeatherManager.Instance;
        if (wm != null)
        {
            float weatherMin = Mathf.Max(wm.OvercastIntensity * 0.65f, wm.SnowIntensity * 0.80f);
            coverage = Mathf.Max(coverage, weatherMin);
            sunlit = Color.Lerp(sunlit, shadow * 1.08f, wm.OvercastIntensity * 0.35f);
        }

        CurrentCloudCoverage = coverage;

        // Smoothly fade opacity & density to 0 during clear-sky phases, up to rich cloud cover during heavy phases.
        float effectiveDensity = Mathf.Lerp(0.14f, Mathf.Clamp(cloudDensity + 0.24f, 0.45f, 0.82f), coverage);
        float effectiveOpacity = cloudOpacity * Mathf.SmoothStep(0.02f, 0.28f, coverage);

        if (_renderer != null)
        {
            _renderer.enabled = effectiveOpacity > 0.005f;
        }

        _cloudMat.SetColor(PropCloudColor, sunlit);
        _cloudMat.SetColor(PropShadowColor, shadow);
        _cloudMat.SetFloat(PropCloudScale, cloudScale);
        _cloudMat.SetFloat(PropCloudDensity, effectiveDensity);
        _cloudMat.SetFloat(PropCloudOpacity, effectiveOpacity);
        _cloudMat.SetVector(PropWindOffset, new Vector4(_windOffset.x, _windOffset.y, 0f, 0f));
    }

    private void BuildCloudDome()
    {
        Shader shader = Shader.Find("MedievalSimulator/StylizedMedievalClouds");
        if (shader == null)
        {
            Debug.LogWarning("[StylizedCloudLayer] Shader 'MedievalSimulator/StylizedMedievalClouds' not found.");
            return;
        }

        _cloudMat = new Material(shader);
        _domeMesh = CreateHemisphereCapMesh(domeRadius, 24, 10);

        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null) mf = gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh = _domeMesh;

        _renderer = GetComponent<MeshRenderer>();
        if (_renderer == null) _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _cloudMat;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.lightProbeUsage = LightProbeUsage.Off;
        _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    private static Mesh CreateHemisphereCapMesh(float radius, int lonSegments, int latSegments)
    {
        Mesh mesh = new Mesh { name = "StylizedCloudDomeMesh" };
        int vertCount = (lonSegments + 1) * (latSegments + 1);
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[lonSegments * latSegments * 6];

        int v = 0;
        for (int lat = 0; lat <= latSegments; lat++)
        {
            // Elevation from 2° (horizon) to 90° (zenith)
            float latT = (float)lat / latSegments;
            float phi = Mathf.Lerp(0.03f, Mathf.PI * 0.5f, latT);
            float y = Mathf.Sin(phi) * radius * 0.42f;
            float r = Mathf.Cos(phi) * radius;

            for (int lon = 0; lon <= lonSegments; lon++)
            {
                float lonT = (float)lon / lonSegments;
                float theta = lonT * Mathf.PI * 2f;
                verts[v] = new Vector3(Mathf.Cos(theta) * r, y, Mathf.Sin(theta) * r);
                uvs[v] = new Vector2(lonT, latT);
                v++;
            }
        }

        int ti = 0;
        int stride = lonSegments + 1;
        for (int lat = 0; lat < latSegments; lat++)
        {
            for (int lon = 0; lon < lonSegments; lon++)
            {
                int a = lat * stride + lon;
                int b = a + stride;
                int c = b + 1;
                int d = a + 1;

                // Inward-facing winding (viewed from underneath)
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = a; tris[ti++] = d; tris[ti++] = c;
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (radius * 2.5f));
        return mesh;
    }
}
