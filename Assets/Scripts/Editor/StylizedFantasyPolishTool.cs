#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One-click, idempotent stylized medieval fantasy visual polish pass
/// ([MenuItem("Tools/Graphics/Apply Stylized Fantasy Polish")]):
/// 1. Material Cohesion: Clamps Smoothness (0.10–0.22) on opaque URP/Lit building/wall/prop
///    materials, gently warms overly grey/washed-out albedos, and enables GPU Instancing.
///    Skips UI, WaterWorks/Water, Sky, Particles, Terrain, and FogOfWar materials.
/// 2. Medieval Fantasy Lighting & Atmosphere: Warm golden directional key + cool sky ambient
///    fill, subtle high-threshold Bloom (>= 1.05) for emissive accents, and horizon-matched fog.
/// 3. Faction Readability & Emissive Storytelling: Wires FactionTintHook & BuildingAccentLight
///    (ForgeGlow on Blacksmith/Armorer, ScholarLantern on ResearchHall, HearthFire on Keep/Campfire)
///    without touching gameplay logic or root components.
/// </summary>
public static class StylizedFantasyPolishTool
{
    private const string VolumeProfilePath = "Assets/Settings/PostProcessVolumeProfile.asset";
    private const float MinSmoothness = 0.10f;
    private const float MaxSmoothness = 0.22f;

    [MenuItem("Tools/Graphics/Apply Stylized Fantasy Polish")]
    public static void ApplyStylizedFantasyPolish()
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply Stylized Fantasy Polish");

        List<string> summary = new List<string>();

        // 1. Material Cohesion & Smoothness Pass
        int matScanned = 0, matSmoothClamped = 0, matWarmed = 0, matInstanced = 0;
        RunMaterialCohesionPass(ref matScanned, ref matSmoothClamped, ref matWarmed, ref matInstanced);
        summary.Add($"Materials ({matScanned} URP/Lit checked): Smoothness clamped={matSmoothClamped}, Albedo warmed={matWarmed}, GPU Instancing enabled={matInstanced}");

        // 2. Subtle Medieval Fantasy Lighting, Bloom & Fog
        string lightingSummary = RunLightingAndAtmospherePass();
        summary.Add(lightingSummary);

        // 3. Faction Readability & Emissive Building Storytelling
        int accentsUpdated = RunBuildingStorytellingAndFactionPass();
        summary.Add($"Storytelling & Faction Hooks: {accentsUpdated} prefab(s)/landmark(s) wired with BuildingAccentLight & FactionTintHook");

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[StylizedFantasyPolishTool] Completed Stylized Medieval Fantasy Polish:\n - " + string.Join("\n - ", summary));
    }

    private static void RunMaterialCohesionPass(ref int scanned, ref int smoothClamped, ref int warmed, ref int instanced)
    {
        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        for (int i = 0; i < matGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            if (ShouldSkipMaterialPath(path)) continue;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null) continue;

            string shaderName = mat.shader.name;
            if (!shaderName.Contains("Universal Render Pipeline/Lit")) continue;

            // Skip transparent / alpha-blended materials (e.g., glass, decals, water overlays).
            if (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") > 0.5f) continue;

            scanned++;
            bool dirty = false;

            // Enable GPU Instancing for fast rendering across the 360x360m map.
            if (!mat.enableInstancing)
            {
                Undo.RecordObject(mat, "Enable GPU Instancing");
                mat.enableInstancing = true;
                instanced++;
                dirty = true;
            }

            // Clamp Smoothness to matte medieval range (0.10–0.22) on non-metallic stone/wood/thatch/plaster/dirt.
            float metallic = mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0f;
            if (metallic < 0.55f && mat.HasProperty("_Smoothness"))
            {
                float curSmooth = mat.GetFloat("_Smoothness");
                float clamped = Mathf.Clamp(curSmooth, MinSmoothness, MaxSmoothness);
                if (!Mathf.Approximately(curSmooth, clamped))
                {
                    Undo.RecordObject(mat, "Clamp Material Smoothness");
                    mat.SetFloat("_Smoothness", clamped);
                    smoothClamped++;
                    dirty = true;
                }
            }

            // Conservative warm/saturation nudge (+6%) ONLY on washed-out grey untextured or tinted albedos.
            if (mat.HasProperty("_BaseColor"))
            {
                Color c = mat.GetColor("_BaseColor");
                Color.RGBToHSV(c, out float h, out float s, out float v);
                bool hasBaseTex = mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != null;
                // Keep pure white textured materials (s < 0.01, v > 0.96) and dark timber (v < 0.28) untouched.
                bool isWashedOutGrey = !hasBaseTex && s < 0.16f && v >= 0.28f && v <= 0.86f;
                if (isWashedOutGrey)
                {
                    Undo.RecordObject(mat, "Warm Washed-Out Albedo");
                    Color warm = new Color(
                        Mathf.Clamp01(c.r * 1.05f),
                        Mathf.Clamp01(c.g * 1.02f),
                        Mathf.Clamp01(c.b * 0.96f),
                        c.a);
                    mat.SetColor("_BaseColor", warm);
                    warmed++;
                    dirty = true;
                }
            }

            if (dirty)
            {
                EditorUtility.SetDirty(mat);
            }
        }
    }

    private static bool ShouldSkipMaterialPath(string path)
    {
        string p = path.ToLowerInvariant();
        return p.Contains("waterworks") ||
               p.Contains("water") ||
               p.Contains("/ui/") ||
               p.Contains("sky") ||
               p.Contains("particle") ||
               p.Contains("terrain") ||
               p.Contains("fogofwar") ||
               p.Contains("textmeshpro") ||
               p.Contains("grass") ||
               p.Contains("foliage") ||
               p.Contains("leaf") ||
               p.Contains("leaves");
    }

    private static string RunLightingAndAtmospherePass()
    {
        // 1. Directional Sun Key Light: warm golden daylight tint
        Light sun = null;
        Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null && lights[i].type == LightType.Directional)
            {
                sun = lights[i];
                break;
            }
        }

        if (sun != null)
        {
            Undo.RegisterCompleteObjectUndo(sun, "Tune Medieval Sun Key Light");
            sun.color = new Color(1.00f, 0.95f, 0.85f, 1f); // Soft golden daylight
            sun.shadows = LightShadows.Soft;
            EditorUtility.SetDirty(sun);
        }

        // 2. Cool Sky / Warm Ground Trilight Ambient Fill so silhouettes pop from RTS height
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.60f, 0.71f, 0.84f, 1f);     // Cool sky shadow fill
        RenderSettings.ambientEquatorColor = new Color(0.56f, 0.54f, 0.49f, 1f); // Warm neutral horizon
        RenderSettings.ambientGroundColor = new Color(0.30f, 0.27f, 0.22f, 1f);  // Earthy ground bounce

        // 3. Light Atmospheric Distance Fog matching warm-cool sky horizon
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0038f;
        RenderSettings.fogColor = new Color(0.72f, 0.77f, 0.81f, 1f);

        // 4. URP Post-Process Volume Profile (high-threshold Bloom >= 1.05 + ACES + subtle warmth)
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile != null)
        {
            Undo.RegisterCompleteObjectUndo(profile, "Tune Stylized Fantasy Volume Profile");

            if (!profile.TryGet(out Tonemapping tone)) tone = profile.Add<Tonemapping>(true);
            tone.active = true;
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.05f; // Strictly reserved for emissive flames, forges & lanterns
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.24f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.62f;

            if (!profile.TryGet(out ColorAdjustments ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.active = true;
            ca.contrast.overrideState = true;
            ca.contrast.value = 8f;
            ca.saturation.overrideState = true;
            ca.saturation.value = 7f;
            ca.colorFilter.overrideState = true;
            ca.colorFilter.value = new Color(1.00f, 0.98f, 0.94f, 1f);

            EditorUtility.SetDirty(profile);
        }

        return "Lighting & Atmosphere: Warm golden sun key + cool Trilight sky fill, Bloom(threshold=1.05, intensity=0.24), ACES, Fog(0.0038)";
    }

    private static int RunBuildingStorytellingAndFactionPass()
    {
        int updated = 0;

        // 1. Forge Glow on Blacksmith & Armorer prefabs
        if (AttachAccentLightToPrefab("Assets/Prefabs/Buildings/Blacksmith.prefab", BuildingAccentPreset.ForgeGlow, new Vector3(0f, 1.6f, 1.2f))) updated++;
        if (AttachAccentLightToPrefab("Assets/Prefabs/Buildings/Armorer.prefab", BuildingAccentPreset.ForgeGlow, new Vector3(0f, 1.6f, 1.2f))) updated++;

        // 2. Scholar Lantern on Research Hall prefab
        if (AttachAccentLightToPrefab("Assets/Prefabs/Buildings/ResearchHall.prefab", BuildingAccentPreset.ScholarLantern, new Vector3(0f, 2.2f, 1.6f))) updated++;

        // 3. FactionTintHook on key military & defensive prefabs
        if (AttachFactionHookToPrefab("Assets/Prefabs/Buildings/Barracks.prefab")) updated++;
        if (AttachFactionHookToPrefab("Assets/Prefabs/Buildings/ArcheryRange.prefab")) updated++;
        if (AttachFactionHookToPrefab("Assets/Prefabs/Buildings/Watchtower.prefab")) updated++;

        // 4. Cozy Hearth Fire & FactionTintHook on scene Keep / Campfire
        KeepBuilding[] keeps = Object.FindObjectsByType<KeepBuilding>(FindObjectsSortMode.None);
        for (int i = 0; i < keeps.Length; i++)
        {
            KeepBuilding k = keeps[i];
            if (k == null) continue;
            Undo.RegisterCompleteObjectUndo(k.gameObject, "Attach Keep Accent Light & Faction Hook");
            BuildingAccentLight al = k.GetComponent<BuildingAccentLight>();
            if (al == null) al = k.gameObject.AddComponent<BuildingAccentLight>();
            al.ConfigurePreset(BuildingAccentPreset.HearthFire, new Vector3(0f, 1.4f, 0f));

            FactionTintHook fth = k.GetComponent<FactionTintHook>();
            if (fth == null) fth = k.gameObject.AddComponent<FactionTintHook>();
            fth.ApplyFactionTint();
            EditorUtility.SetDirty(k.gameObject);
            updated++;
        }

        return updated;
    }

    private static bool AttachAccentLightToPrefab(string prefabPath, BuildingAccentPreset preset, Vector3 offset)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return false;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            BuildingAccentLight al = root.GetComponent<BuildingAccentLight>();
            if (al == null) al = root.AddComponent<BuildingAccentLight>();
            al.ConfigurePreset(preset, offset);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool AttachFactionHookToPrefab(string prefabPath)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return false;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            FactionTintHook fth = root.GetComponent<FactionTintHook>();
            if (fth == null) fth = root.AddComponent<FactionTintHook>();
            fth.autoResolveFromParent = true;
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
#endif
