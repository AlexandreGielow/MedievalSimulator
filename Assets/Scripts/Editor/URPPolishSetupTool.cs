#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One-click URP Graphics Polish Pass ([MenuItem("Tools/Graphics/Apply URP Polish Pass")]):
/// 1. Anti-Aliasing: 4x MSAA on active URP Pipeline Asset (preserving Depth & Opaque Textures
///    for stylized water) + SMAA (Medium) and Post-Processing on the Main Camera.
/// 2. SSAO: Enables or adds ScreenSpaceAmbientOcclusion on the active URP Renderer Data asset
///    (Intensity 0.45, Radius 0.35, Source = DepthNormals) to ground buildings, trees, and props.
/// 3. Post-Processing: Creates/updates [Lighting & Camera]/PostProcessVolume (isGlobal = true)
///    with a VolumeProfile in Assets/Settings/ (ACES Tonemapping, ColorAdjustments +10 contrast / +5 saturation,
///    light Bloom threshold 1.1 / intensity 0.2).
/// 4. Seasonal Atmospheric Fog: Enables ExponentialSquared fog (density 0.0045) and configures
///    DayNightController seasonal fog tints.
/// </summary>
public static class URPPolishSetupTool
{
    private const string FallbackPipelinePath = "Assets/Settings/PC_RPAsset.asset";
    private const string FallbackRendererPath = "Assets/Settings/PC_Renderer.asset";
    private const string VolumeProfilePath = "Assets/Settings/PostProcessVolumeProfile.asset";

    [MenuItem("Tools/Graphics/Apply URP Polish Pass")]
    public static void ApplyUrpPolishPass()
    {
        List<string> summary = new List<string>();

        // 1. URP Pipeline Asset: MSAA 4x + Depth & Opaque Textures
        UniversalRenderPipelineAsset urpAsset = ResolveActivePipelineAsset();
        if (urpAsset != null)
        {
            urpAsset.msaaSampleCount = 4;
            urpAsset.supportsCameraDepthTexture = true;
            urpAsset.supportsCameraOpaqueTexture = true;
            EditorUtility.SetDirty(urpAsset);
            summary.Add($"URP Pipeline ({urpAsset.name}): MSAA=4x, DepthTexture=ON, OpaqueTexture=ON");
        }
        else
        {
            summary.Add("URP Pipeline: Not found (skipped MSAA/Depth/Opaque)");
        }

        // 2. Main Camera: SMAA (Medium) + Post-Processing
        string camSummary = ConfigureMainCamera();
        summary.Add(camSummary);

        // 3. Active URP Renderer Data: SSAO (Intensity 0.45, Radius 0.35, Source = DepthNormals)
        ScriptableRendererData rendererData = ResolveActiveRendererData(urpAsset);
        string ssaoSummary = ConfigureSsao(rendererData);
        summary.Add(ssaoSummary);

        // 4. Global Volume: [Lighting & Camera]/PostProcessVolume + VolumeProfile in Assets/Settings/
        VolumeProfile profile = CreateOrUpdateVolumeProfile();
        EnsurePostProcessVolumeInScene(profile);
        summary.Add($"Global Volume ([Lighting & Camera]/PostProcessVolume -> {VolumeProfilePath}): ACES, Contrast=+10, Saturation=+5, Bloom(1.1 / 0.2)");

        // 5. Seasonal Atmospheric Fog & DayNightController
        ConfigureAtmosphericFog();
        summary.Add("Atmospheric Fog: Enabled (ExponentialSquared, Density=0.0045) + DayNightController seasonal tints synced");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[URPPolishSetupTool] Applied URP Polish Pass:\n - " + string.Join("\n - ", summary));
    }

    private static UniversalRenderPipelineAsset ResolveActivePipelineAsset()
    {
        UniversalRenderPipelineAsset asset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        if (asset == null)
        {
            asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        }
        if (asset == null)
        {
            asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(FallbackPipelinePath);
        }
        return asset;
    }

    private static ScriptableRendererData ResolveActiveRendererData(UniversalRenderPipelineAsset urpAsset)
    {
        if (urpAsset != null)
        {
            SerializedObject so = new SerializedObject(urpAsset);
            SerializedProperty listProp = so.FindProperty("m_RendererDataList");
            SerializedProperty defaultIdxProp = so.FindProperty("m_DefaultRendererIndex");
            if (listProp != null && listProp.isArray && listProp.arraySize > 0)
            {
                int idx = defaultIdxProp != null ? Mathf.Clamp(defaultIdxProp.intValue, 0, listProp.arraySize - 1) : 0;
                ScriptableRendererData data = listProp.GetArrayElementAtIndex(idx).objectReferenceValue as ScriptableRendererData;
                if (data != null) return data;
            }
        }

        return AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(FallbackRendererPath);
    }

    private static string ConfigureMainCamera()
    {
        Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
        if (cam == null)
        {
            return "Main Camera: Not found in scene";
        }

        UniversalAdditionalCameraData urpCam = cam.GetComponent<UniversalAdditionalCameraData>();
        if (urpCam == null)
        {
            urpCam = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        }

        urpCam.renderPostProcessing = true;
        urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        urpCam.antialiasingQuality = AntialiasingQuality.Medium;
        EditorUtility.SetDirty(urpCam);

        return $"Main Camera ({cam.name}): PostProcessing=ON, Antialiasing=SMAA (Medium)";
    }

    private static string ConfigureSsao(ScriptableRendererData rendererData)
    {
        if (rendererData == null)
        {
            return "SSAO: Active URP Renderer Data asset not found";
        }

        string rendererPath = AssetDatabase.GetAssetPath(rendererData);
        ScriptableRendererFeature ssaoFeature = null;

        if (rendererData.rendererFeatures != null)
        {
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                ScriptableRendererFeature feat = rendererData.rendererFeatures[i];
                if (feat != null && feat.GetType().Name.Contains("ScreenSpaceAmbientOcclusion"))
                {
                    ssaoFeature = feat;
                    break;
                }
            }
        }

        bool createdNew = false;
        if (ssaoFeature == null)
        {
            Type ssaoType = FindTypeByName("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
            if (ssaoType != null)
            {
                ssaoFeature = ScriptableObject.CreateInstance(ssaoType) as ScriptableRendererFeature;
                if (ssaoFeature != null)
                {
                    ssaoFeature.name = "ScreenSpaceAmbientOcclusion";
                    AssetDatabase.AddObjectToAsset(ssaoFeature, rendererData);

                    SerializedObject rendererSo = new SerializedObject(rendererData);
                    SerializedProperty featuresProp = rendererSo.FindProperty("m_RendererFeatures");
                    SerializedProperty mapProp = rendererSo.FindProperty("m_RendererFeatureMap");
                    if (featuresProp != null && featuresProp.isArray)
                    {
                        int newIdx = featuresProp.arraySize;
                        featuresProp.InsertArrayElementAtIndex(newIdx);
                        featuresProp.GetArrayElementAtIndex(newIdx).objectReferenceValue = ssaoFeature;
                    }
                    if (mapProp != null && mapProp.isArray)
                    {
                        if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssaoFeature, out _, out long localId))
                        {
                            int newMapIdx = mapProp.arraySize;
                            mapProp.InsertArrayElementAtIndex(newMapIdx);
                            mapProp.GetArrayElementAtIndex(newMapIdx).longValue = localId;
                        }
                    }
                    rendererSo.ApplyModifiedPropertiesWithoutUndo();
                    createdNew = true;
                }
            }
        }

        if (ssaoFeature == null)
        {
            return $"SSAO: Could not locate or create ScreenSpaceAmbientOcclusion on '{rendererPath}'";
        }

        SerializedObject ssaoSo = new SerializedObject(ssaoFeature);
        SerializedProperty activeProp = ssaoSo.FindProperty("m_Active");
        if (activeProp != null) activeProp.boolValue = true;

        SerializedProperty settings = ssaoSo.FindProperty("m_Settings");
        string sourceLabel = "DepthNormals";
        if (settings != null)
        {
            SetFloatProp(settings, "Intensity", 0.45f);
            SetFloatProp(settings, "Radius", 0.35f);
            SetFloatProp(settings, "DirectLightingStrength", 0.15f);
            SetBoolProp(settings, "AfterOpaque", false);

            // Set Source = DepthNormals safely by matching enum name.
            SerializedProperty sourceProp = settings.FindPropertyRelative("Source");
            if (sourceProp != null && sourceProp.propertyType == SerializedPropertyType.Enum)
            {
                string[] names = sourceProp.enumNames;
                for (int i = 0; i < names.Length; i++)
                {
                    if (names[i].IndexOf("DepthNormals", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        sourceProp.enumValueIndex = i;
                        sourceLabel = names[i];
                        break;
                    }
                }
            }
        }

        ssaoSo.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ssaoFeature);
        EditorUtility.SetDirty(rendererData);

        string action = createdNew ? "Added & enabled" : "Enabled & tuned";
        return $"SSAO ({rendererData.name}): {action} (Intensity=0.45, Radius=0.35, Source={sourceLabel})";
    }

    private static VolumeProfile CreateOrUpdateVolumeProfile()
    {
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Settings"))
            {
                AssetDatabase.CreateFolder("Assets", "Settings");
            }
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);
        }

        // 1. Tonemapping: ACES
        if (!profile.TryGet(out Tonemapping tonemapping))
        {
            tonemapping = profile.Add<Tonemapping>(true);
        }
        tonemapping.active = true;
        tonemapping.mode.overrideState = true;
        tonemapping.mode.value = TonemappingMode.ACES;

        // 2. ColorAdjustments: subtle contrast (+10) and gentle saturation (+5)
        if (!profile.TryGet(out ColorAdjustments colorAdj))
        {
            colorAdj = profile.Add<ColorAdjustments>(true);
        }
        colorAdj.active = true;
        colorAdj.contrast.overrideState = true;
        colorAdj.contrast.value = 10f;
        colorAdj.saturation.overrideState = true;
        colorAdj.saturation.value = 5f;

        // 3. Bloom: very light (threshold = 1.1, intensity = 0.2)
        if (!profile.TryGet(out Bloom bloom))
        {
            bloom = profile.Add<Bloom>(true);
        }
        bloom.active = true;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 1.1f;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.2f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.50f;

        // Keep Motion Blur off for crisp RTS camera movement.
        if (profile.TryGet(out MotionBlur mb))
        {
            mb.active = false;
        }

        EditorUtility.SetDirty(profile);
        return profile;
    }

    private static void EnsurePostProcessVolumeInScene(VolumeProfile profile)
    {
        Transform lightRoot = FindOrCreateGroup("[Lighting & Camera]");
        Transform existingChild = lightRoot.Find("PostProcessVolume");
        Volume volume = existingChild != null ? existingChild.GetComponent<Volume>() : null;

        if (volume == null)
        {
            // Reuse an existing Global Volume in the scene if present and rename/reparent cleanly.
            Volume anyVol = UnityEngine.Object.FindAnyObjectByType<Volume>();
            if (anyVol != null)
            {
                volume = anyVol;
                volume.gameObject.name = "PostProcessVolume";
                volume.transform.SetParent(lightRoot, false);
            }
            else
            {
                GameObject go = new GameObject("PostProcessVolume");
                go.transform.SetParent(lightRoot, false);
                volume = go.AddComponent<Volume>();
            }
        }

        volume.isGlobal = true;
        volume.priority = 1f;
        volume.weight = 1f;
        volume.sharedProfile = profile;
        EditorUtility.SetDirty(volume);
    }

    private static void ConfigureAtmosphericFog()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0045f;
        RenderSettings.fogColor = new Color(0.76f, 0.84f, 0.88f, 1f);

        DayNightController dnc = UnityEngine.Object.FindAnyObjectByType<DayNightController>();
        if (dnc != null)
        {
            dnc.enableSeasonalTinting = true;
            dnc.controlFogDensity = true;
            dnc.baseFogDensity = 0.0045f;
            dnc.ApplyLightingImmediate();
            EditorUtility.SetDirty(dnc);
        }
    }

    private static Type FindTypeByName(string fullName)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Type t = assemblies[i].GetType(fullName);
            if (t != null) return t;
        }
        return null;
    }

    private static void SetFloatProp(SerializedProperty parent, string name, float val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null && p.propertyType == SerializedPropertyType.Float) p.floatValue = val;
    }

    private static void SetBoolProp(SerializedProperty parent, string name, bool val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null && p.propertyType == SerializedPropertyType.Boolean) p.boolValue = val;
    }

    private static Transform FindOrCreateGroup(string name)
    {
        GameObject existing = GameObject.Find(name);
        if (existing != null) return existing.transform;
        return new GameObject(name).transform;
    }
}
#endif
