using UnityEngine;

public enum BuildingAccentPreset
{
    ForgeGlow = 0,      // Blacksmith / Armorer: warm amber forge fire glow
    ScholarLantern = 1, // Research Hall: soft gold/cyan scholar lantern
    HearthFire = 2      // Keep / Campfire: cozy warm hearth glow (boosted at dusk/night)
}

/// <summary>
/// Lightweight storytelling accent light (shadowless so it never crowds URP's shadow atlas)
/// with gentle Perlin flicker and automatic dusk/night intensification via TimeManager.
/// </summary>
public class BuildingAccentLight : MonoBehaviour
{
    [Header("Preset & Light")]
    public BuildingAccentPreset preset = BuildingAccentPreset.ForgeGlow;
    public Light accentLight;
    public Vector3 localOffset = new Vector3(0f, 1.8f, 1.4f);

    [Header("Tuning")]
    public float dayIntensity = 0.85f;
    public float nightIntensity = 2.6f;
    public float baseRange = 6.5f;
    public float flickerAmplitude = 0.14f;
    public float flickerSpeed = 4.2f;

    private float _seed;

    private void Awake()
    {
        _seed = (transform.position.x * 0.37f + transform.position.z * 0.71f) % 100f;
        EnsureLight();
        ApplyPresetColors();
    }

    private void OnEnable()
    {
        EnsureLight();
        ApplyPresetColors();
    }

    public void ConfigurePreset(BuildingAccentPreset newPreset, Vector3 offset)
    {
        preset = newPreset;
        localOffset = offset;
        EnsureLight();
        ApplyPresetColors();
    }

    private void Update()
    {
        if (accentLight == null) return;

        float nightFactor = ComputeNightFactor();
        float targetBase = Mathf.Lerp(dayIntensity, nightIntensity, nightFactor);
        float noise = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed) * 2f - 1f;
        accentLight.intensity = Mathf.Max(0.05f, targetBase * (1f + noise * flickerAmplitude));
        accentLight.range = baseRange * (1f + nightFactor * 0.25f);
    }

    private float ComputeNightFactor()
    {
        TimeManager tm = TimeManager.Instance;
        if (tm == null) return 0.35f;
        float tod = tm.timeOfDay; // 0=midnight, 0.25=dawn, 0.5=noon, 0.75=dusk
        if (tod < 0.22f || tod > 0.78f) return 1f;
        if (tod < 0.32f) return Mathf.InverseLerp(0.32f, 0.22f, tod);
        if (tod > 0.68f) return Mathf.InverseLerp(0.68f, 0.78f, tod);
        return 0f;
    }

    private void EnsureLight()
    {
        if (accentLight != null) return;

        Transform existing = transform.Find("AccentStoryLight");
        GameObject lightGo;
        if (existing != null)
        {
            lightGo = existing.gameObject;
            accentLight = lightGo.GetComponent<Light>();
        }
        else
        {
            lightGo = new GameObject("AccentStoryLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = localOffset;
            accentLight = lightGo.AddComponent<Light>();
        }

        if (accentLight == null) accentLight = lightGo.AddComponent<Light>();
        accentLight.type = LightType.Point;
        accentLight.shadows = LightShadows.None; // Keep shadow atlas free for directional sun!
        accentLight.renderMode = LightRenderMode.Auto;
    }

    private void ApplyPresetColors()
    {
        if (accentLight == null) return;
        accentLight.transform.localPosition = localOffset;

        switch (preset)
        {
            case BuildingAccentPreset.ForgeGlow:
                accentLight.color = new Color(1.00f, 0.54f, 0.16f, 1f);
                dayIntensity = 1.15f;
                nightIntensity = 3.1f;
                baseRange = 6.2f;
                flickerAmplitude = 0.18f;
                flickerSpeed = 5.4f;
                break;

            case BuildingAccentPreset.ScholarLantern:
                accentLight.color = new Color(0.84f, 0.92f, 1.00f, 1f);
                dayIntensity = 0.55f;
                nightIntensity = 2.1f;
                baseRange = 5.5f;
                flickerAmplitude = 0.06f;
                flickerSpeed = 2.0f;
                break;

            case BuildingAccentPreset.HearthFire:
                accentLight.color = new Color(1.00f, 0.66f, 0.26f, 1f);
                dayIntensity = 0.90f;
                nightIntensity = 3.4f;
                baseRange = 8.5f;
                flickerAmplitude = 0.15f;
                flickerSpeed = 4.5f;
                break;
        }

        accentLight.intensity = dayIntensity;
        accentLight.range = baseRange;
    }
}
