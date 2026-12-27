using UnityEngine;
using UnityEngine.Rendering;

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

    [Header("Lighting Curves & Gradients")]
    public Gradient sunColorGradient;
    public AnimationCurve sunIntensityCurve;
    public Gradient ambientColorGradient;
    public Gradient fogColorGradient;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureDefaultCurves();
        ResolveReferences();
    }

    private void Start()
    {
        ResolveReferences();
        if (sunLight != null)
        {
            // Drive color directly via Gradient so cool slate-blue moonlight isn't tinted orange.
            sunLight.useColorTemperature = false;
        }

        ApplyLightingImmediate();
    }

    private void Reset()
    {
        EnsureDefaultCurves();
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
        float t = timeManager != null ? timeManager.timeOfDay : 0.45f;
        ApplyLighting(t);
    }

    public void ApplyLighting(float t)
    {
        t = Mathf.Repeat(t, 1f);

        if (sunLight != null)
        {
            // Rotate from -90 deg (midnight) through 0 deg (sunrise), 90 deg (noon), 180 deg (sunset) to 270 deg.
            float rawSunAngle = t * 360f - 90f;

            // Keep light above the horizon during night as gentle angled moonlight so the village stays playable.
            float effectivePitch;
            if (t >= 0.23f && t <= 0.77f)
            {
                effectivePitch = rawSunAngle;
            }
            else
            {
                float moonAngle = rawSunAngle + 180f;
                if (moonAngle > 360f) moonAngle -= 360f;
                effectivePitch = Mathf.Clamp(moonAngle, 15f, 165f);
            }

            sunLight.transform.rotation = Quaternion.Euler(effectivePitch, sunYawOffset, 0f);
            sunLight.color = sunColorGradient.Evaluate(t);
            sunLight.intensity = Mathf.Max(0.05f, sunIntensityCurve.Evaluate(t));
        }

        Color ambient = ambientColorGradient.Evaluate(t);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = ambient;

        Color fogCol = fogColorGradient.Evaluate(t);
        if (RenderSettings.fog)
        {
            RenderSettings.fogColor = fogCol;
        }
    }

    private void ResolveReferences()
    {
        if (timeManager == null)
        {
            timeManager = TimeManager.Instance != null ? TimeManager.Instance : FindFirstObjectByType<TimeManager>();
        }

        if (sunLight == null)
        {
            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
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
                    new GradientColorKey(new Color(0.78f, 0.84f, 0.88f), 0.50f),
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
}
