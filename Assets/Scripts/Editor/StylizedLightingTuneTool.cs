#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Part 2 of World-Building Architecture: Stylized Ground-Bounce Lighting & Atmospheric Depth.
/// Menu: Tools/Graphics/Tune Stylized Ground-Bounce Lighting
///
/// Implements Coding Quests' zero-GI stylized lighting recipe:
/// 1. Switches Environment Lighting Source to Trilight (Gradient) so shadows never go flat black:
///    - Sky Color: cool muted sky blue (fills upward-facing shadows).
///    - Equator Color: soft neutral horizon tint.
///    - Ground Color (Fake Bounce Light): warm earthy olive-brown so tree canopies, roofs,
///      and overhangs pick up subtle bounced light at zero extra GI cost.
/// 2. Tunes Directional Light to a golden afternoon angle (strong bright-vs-dark silhouettes).
/// 3. Configures light URP Atmospheric Distance Fog tinted toward the horizon sky color,
///    calibrated for the 480x480m valley so far hills read with depth while distant Watchtowers
///    and enemy keeps stay clearly visible.
/// 4. Syncs DayNightController so Edit Mode and Play Mode stay 100% consistent.
/// </summary>
public class StylizedLightingTuneTool : EditorWindow
{
    // --- Trilight Gradient Ambient ---
    private Color _skyColor = new Color(0.50f, 0.64f, 0.79f, 1f);     // Cool muted sky blue
    private Color _equatorColor = new Color(0.66f, 0.64f, 0.58f, 1f); // Soft neutral horizon
    private Color _groundColor = new Color(0.42f, 0.38f, 0.25f, 1f);  // Warm earthy olive-brown bounce

    // --- Directional Sun (Golden Afternoon Silhouette Angle) ---
    private float _sunPitch = 28f;
    private float _sunYaw = -42f;
    private Color _sunColor = new Color(1.00f, 0.93f, 0.80f, 1f);
    private float _sunIntensity = 1.45f;
    private float _shadowStrength = 0.78f;

    // --- Atmospheric Distance Fog ---
    private bool _enableFog = true;
    private Color _fogColor = new Color(0.71f, 0.78f, 0.84f, 1f);     // Horizon sky mist
    private float _fogDensity = 0.0026f;                               // Crisp across 480x480m valley

    // --- Runtime Sync ---
    private bool _syncDayNightController = true;

    [MenuItem("Tools/Graphics/Tune Stylized Ground-Bounce Lighting")]
    public static void ShowWindow()
    {
        StylizedLightingTuneTool win = GetWindow<StylizedLightingTuneTool>("Ground-Bounce Lighting");
        win.minSize = new Vector2(360f, 430f);
        win.Show();
    }

    [MenuItem("Tools/Graphics/Quick Apply Stylized Ground-Bounce Lighting")]
    public static void QuickApplyDefault()
    {
        StylizedLightingTuneTool temp = CreateInstance<StylizedLightingTuneTool>();
        try
        {
            temp.ApplyLightingPreset();
        }
        finally
        {
            DestroyImmediate(temp);
        }
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Stylized Ground-Bounce Lighting & Fog", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Sets Environment Lighting to Trilight (cool sky fill + warm earthy olive-brown ground bounce), " +
            "tunes the Directional Light to a golden afternoon silhouette angle, and adds light horizon-tinted " +
            "distance fog calibrated for 480x480m visibility.",
            MessageType.Info);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("1. Trilight Ambient (Fake Bounce Light)", EditorStyles.boldLabel);
        _skyColor = EditorGUILayout.ColorField("Sky Color (Cool Fill)", _skyColor);
        _equatorColor = EditorGUILayout.ColorField("Equator Color (Horizon)", _equatorColor);
        _groundColor = EditorGUILayout.ColorField("Ground Color (Olive Bounce)", _groundColor);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("2. Directional Sun (Golden Afternoon)", EditorStyles.boldLabel);
        _sunPitch = EditorGUILayout.Slider("Sun Pitch (deg)", _sunPitch, 15f, 55f);
        _sunYaw = EditorGUILayout.Slider("Sun Yaw (deg)", _sunYaw, -180f, 180f);
        _sunColor = EditorGUILayout.ColorField("Sun Color", _sunColor);
        _sunIntensity = EditorGUILayout.Slider("Sun Intensity", _sunIntensity, 0.6f, 2.5f);
        _shadowStrength = EditorGUILayout.Slider("Shadow Strength", _shadowStrength, 0.4f, 1.0f);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("3. Atmospheric Distance Fog", EditorStyles.boldLabel);
        _enableFog = EditorGUILayout.Toggle("Enable Distance Fog", _enableFog);
        using (new EditorGUI.DisabledScope(!_enableFog))
        {
            _fogColor = EditorGUILayout.ColorField("Horizon Fog Color", _fogColor);
            _fogDensity = EditorGUILayout.Slider("Fog Density (Exp2)", _fogDensity, 0.0005f, 0.006f);
        }

        EditorGUILayout.Space(6f);
        _syncDayNightController = EditorGUILayout.Toggle("Sync DayNightController", _syncDayNightController);

        EditorGUILayout.Space(12f);
        GUI.backgroundColor = new Color(0.95f, 0.78f, 0.42f);
        if (GUILayout.Button("Apply Ground-Bounce Lighting & Fog", GUILayout.Height(36f)))
        {
            ApplyLightingPreset();
        }
        GUI.backgroundColor = Color.white;
    }

    public void ApplyLightingPreset()
    {
        // 1. Trilight Environment Lighting (Zero-GI Ground Bounce)
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = _skyColor;
        RenderSettings.ambientEquatorColor = _equatorColor;
        RenderSettings.ambientGroundColor = _groundColor;

        // 2. Atmospheric Distance Fog
        RenderSettings.fog = _enableFog;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = _fogColor;
        RenderSettings.fogDensity = _fogDensity;

        // 3. Directional Sun Light (Golden Afternoon Angle)
        Light sun = FindMainDirectionalLight();
        bool tunedSun = false;
        if (sun != null)
        {
            Undo.RegisterCompleteObjectUndo(sun, "Tune Directional Sun");
            Undo.RecordObject(sun.transform, "Rotate Directional Sun");
            sun.transform.rotation = Quaternion.Euler(_sunPitch, _sunYaw, 0f);
            sun.useColorTemperature = false;
            sun.color = _sunColor;
            sun.intensity = _sunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = _shadowStrength;
            EditorUtility.SetDirty(sun);
            EditorUtility.SetDirty(sun.transform);
            tunedSun = true;
        }

        // 4. Sync DayNightController so Play Mode preserves Trilight ground bounce & 480m fog calibration
        bool syncedDayNight = false;
        if (_syncDayNightController)
        {
            DayNightController dnc = Object.FindAnyObjectByType<DayNightController>();
            if (dnc != null)
            {
                Undo.RegisterCompleteObjectUndo(dnc, "Sync DayNightController Ground Bounce");
                dnc.sunYawOffset = _sunYaw;
                dnc.enableAtmosphericFog = _enableFog;
                dnc.baseFogDensity = _fogDensity;
                dnc.trilightSkyTint = new Color(0.76f, 0.89f, 1.08f, 1f);
                dnc.trilightEquatorTint = new Color(0.96f, 0.94f, 0.89f, 1f);
                dnc.trilightGroundBounceTint = new Color(0.64f, 0.58f, 0.41f, 1f);
                EditorUtility.SetDirty(dnc);
                syncedDayNight = true;
            }
        }

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log(
            $"[StylizedLightingTuneTool] Applied Trilight Ground-Bounce Lighting | " +
            $"Sky={ColorUtility.ToHtmlStringRGB(_skyColor)}, Equator={ColorUtility.ToHtmlStringRGB(_equatorColor)}, " +
            $"GroundBounce={ColorUtility.ToHtmlStringRGB(_groundColor)} | " +
            $"Sun(tuned={tunedSun}, pitch={_sunPitch}Â°, yaw={_sunYaw}Â°, intensity={_sunIntensity:F2}) | " +
            $"Fog(on={_enableFog}, density={_fogDensity:F4}, color=#{ColorUtility.ToHtmlStringRGB(_fogColor)}) | " +
            $"DayNightSynced={syncedDayNight}.");
    }

    private static Light FindMainDirectionalLight()
    {
        if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
        {
            return RenderSettings.sun;
        }

        Light[] lights = Object.FindObjectsByType<Light>();
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null && lights[i].type == LightType.Directional)
            {
                return lights[i];
            }
        }

        return null;
    }
}
#endif
