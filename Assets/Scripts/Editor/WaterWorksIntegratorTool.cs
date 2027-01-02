using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One-click integrator that applies WaterWorks URP (SSR_Water.shadergraph) to the
/// scene's River and Pond water surfaces with dedicated River (flowing) and Pond (calm)
/// material instances, and verifies URP Depth + Opaque textures are enabled.
/// </summary>
public static class WaterWorksIntegratorTool
{
    private const string SourceMatPath = "Assets/WaterWorks/Materials/SSR_Water.mat";
    private const string OutputDir = "Assets/Materials/Water";
    private const string RiverMatPath = "Assets/Materials/Water/M_WaterWorks_River.mat";
    private const string PondMatPath = "Assets/Materials/Water/M_WaterWorks_Pond.mat";

    [MenuItem("Tools/Water/Apply WaterWorks URP Water")]
    public static void ApplyWaterWorks()
    {
        Material sourceMat = AssetDatabase.LoadAssetAtPath<Material>(SourceMatPath);
        if (sourceMat == null)
        {
            Debug.LogError($"[WaterWorksIntegratorTool] Could not find {SourceMatPath}. Make sure WaterWorks is imported.");
            return;
        }

        // 1. Ensure URP Pipeline Asset has Depth + Opaque Texture enabled for SSR & Refraction.
        UniversalRenderPipelineAsset urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urpAsset != null)
        {
            urpAsset.supportsCameraDepthTexture = true;
            urpAsset.supportsCameraOpaqueTexture = true;
            EditorUtility.SetDirty(urpAsset);
        }

        EnsureFolder("Assets/Materials");
        EnsureFolder(OutputDir);

        // 2. Create/update dedicated River (flowing) & Pond (calm) WaterWorks materials.
        Material riverMat = CreateOrUpdateWaterMaterial(sourceMat, RiverMatPath, isRiver: true);
        Material pondMat  = CreateOrUpdateWaterMaterial(sourceMat, PondMatPath,  isRiver: false);

        // 3. Assign to scene River & Pond water renderers.
        int riverCount = 0;
        int pondCount = 0;

        MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null) continue;

            string goName = mr.gameObject.name.ToLowerInvariant();
            string parentName = mr.transform.parent != null ? mr.transform.parent.name.ToLowerInvariant() : string.Empty;

            bool isPond = goName.Contains("pondwater") || (parentName.Contains("pond") && goName.Contains("water"));
            bool isRiver = !isPond && (goName.Contains("riverwater") || (parentName.Contains("river") && goName.Contains("water")) || goName == "water_plane");

            if (isRiver)
            {
                mr.gameObject.SetActive(true);
                mr.enabled = true;
                mr.sharedMaterial = riverMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                EditorUtility.SetDirty(mr);
                riverCount++;
            }
            else if (isPond)
            {
                mr.gameObject.SetActive(true);
                mr.enabled = true;
                mr.sharedMaterial = pondMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                EditorUtility.SetDirty(mr);
                pondCount++;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[WaterWorksIntegratorTool] Applied WaterWorks SSR_Water! Updated {riverCount} river surface(s) ({RiverMatPath}) and {pondCount} pond surface(s) ({PondMatPath}). URP Depth & Opaque textures verified ON.");
    }

    private static Material CreateOrUpdateWaterMaterial(Material template, string targetPath, bool isRiver)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
        if (mat == null)
        {
            mat = new Material(template);
            AssetDatabase.CreateAsset(mat, targetPath);
        }
        else
        {
            mat.shader = template.shader;
        }

        // Rich medieval valley woodland water (deep teal-blue center, lighter readable shallow shore edge, crisp SSR reflections).
        SetColorIfExists(mat, "_Color",      isRiver ? new Color(0.11f, 0.28f, 0.36f, 1f) : new Color(0.10f, 0.26f, 0.32f, 1f));
        SetColorIfExists(mat, "_EdgeColor",  new Color(0.32f, 0.48f, 0.44f, 1f));
        SetColorIfExists(mat, "_Edge_Color", new Color(0.32f, 0.48f, 0.44f, 1f));
        SetColorIfExists(mat, "_FoamColor",  new Color(0.75f, 0.82f, 0.85f, 1f));
        SetColorIfExists(mat, "_Foam_Color", new Color(0.75f, 0.82f, 0.85f, 1f));

        // Keep wave distance/frequency denominators strictly non-zero (avoids NaN in SSR_Water.shadergraph),
        // while turning off concentric beach-wave foam lines cleanly via _UseFoam/_Use_Foam = 0.
        SetFloatIfExists(mat, "_UseFoam",              0f);
        SetFloatIfExists(mat, "_Use_Foam",             0f);
        SetFloatIfExists(mat, "_MaxDist",              250f);
        SetFloatIfExists(mat, "_MaxWaveDist",          250f);
        SetFloatIfExists(mat, "_WaveDist",             5f);
        SetFloatIfExists(mat, "_WaveFrequency",        3f);
        SetFloatIfExists(mat, "_WaveSpeed",            0.01f);
        SetFloatIfExists(mat, "_Wave_Speed",           0.15f);
        SetFloatIfExists(mat, "_CutoffSpeed",          0.0f);
        SetFloatIfExists(mat, "_Foam_Cutoff",          0.0f);
        SetFloatIfExists(mat, "_Cutoff",               0.0f);
        SetFloatIfExists(mat, "_MaxCutoff",            0.0f);
        SetFloatIfExists(mat, "_Offset",               0.0f);

        // Smooth directional river current & fine surface ripples (no choppy ocean swells).
        SetFloatIfExists(mat, "_Tiling",               isRiver ? 0.22f : 0.20f);
        SetFloatIfExists(mat, "_Speed",                isRiver ? 0.45f : 0.10f);
        SetFloatIfExists(mat, "_Frequency",            isRiver ? 10f   : 6f);
        SetFloatIfExists(mat, "_NormalStrength",       isRiver ? 0.16f : 0.08f);
        SetFloatIfExists(mat, "_Normal_Strength",      isRiver ? 0.16f : 0.08f);
        SetFloatIfExists(mat, "_Displacement_Amount",  0.0f); // Keep flat so bridges/shorelines never clip.
        SetFloatIfExists(mat, "_Transparency",         isRiver ? 0.92f : 0.90f);
        SetFloatIfExists(mat, "_Edge_Offset",          0.0f);
        SetFloatIfExists(mat, "_Caustic_Strength",     1.0f);
        SetFloatIfExists(mat, "_ScreenSpaceReflections", 1f);
        SetFloatIfExists(mat, "_ScreenSpaceReflectionsContributeTransparent", 1f);

        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void SetColorIfExists(Material mat, string prop, Color value)
    {
        if (mat.HasProperty(prop)) mat.SetColor(prop, value);
    }

    private static void SetFloatIfExists(Material mat, string prop, float value)
    {
        if (mat.HasProperty(prop)) mat.SetFloat(prop, value);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
