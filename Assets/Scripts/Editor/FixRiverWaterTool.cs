#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One-click editor tool ([MenuItem("Tools/Water/Fix River UV Tiling & Shore")]):
/// 1. Measures [Environment]/River/RiverWater's world-space Bounds aspect ratio (length vs. width)
///    and creates/updates a dedicated M_StylizedWoodlandWater_River.mat with aspect-corrected
///    wave/normal/foam/caustics/refraction tiling so ripples and foam stay rounded instead of stretched.
/// 2. Softens the hard shoreline edge by increasing Depth Fade & Shore Foam distance and confirming
///    Depth Texture + Opaque Texture are enabled on the active URP Pipeline Asset.
/// 3. Assigns M_StylizedWoodlandWater_River.mat to RiverWater while keeping PondWater on
///    M_StylizedWoodlandWater.mat, and restores PondWater / PondNavBlocker to the exact carved
///    pond basin coordinates (TerrainUtility.PondCenter, WaterSurfaceY).
/// </summary>
public static class FixRiverWaterTool
{
    private const string BaseWaterMatPath = "Assets/Materials/M_StylizedWoodlandWater.mat";
    private const string RiverWaterMatPath = "Assets/Materials/M_StylizedWoodlandWater_River.mat";
    private const string FallbackPipelinePath = "Assets/Settings/PC_RPAsset.asset";

    private static readonly string[] TiledTextureProps =
    {
        "_normal_Texture1",
        "_normal_texture_2",
        "_foam_Texture",
        "_caustics_Texture",
        "_REFRACTION_TEXTURE"
    };

    [MenuItem("Tools/Water/Fix River UV Tiling & Shore")]
    public static void FixRiverUvTilingAndShore()
    {
        // 1. Confirm Depth Texture & Opaque Texture on active URP Pipeline Asset.
        bool depthEnabled = EnsureUrpDepthAndOpaqueTextures(out string urpName);

        // 2. Load base stylized water material.
        Material baseWaterMat = AssetDatabase.LoadAssetAtPath<Material>(BaseWaterMatPath);
        if (baseWaterMat == null)
        {
            Debug.LogError($"[FixRiverWaterTool] Base water material not found at '{BaseWaterMatPath}'.");
            return;
        }

        // 3. Find RiverWater and measure its world-space Bounds aspect ratio.
        GameObject riverGo = FindSceneObject("RiverWater", "[Environment]/River/RiverWater");
        if (riverGo == null)
        {
            Debug.LogError("[FixRiverWaterTool] Could not find '[Environment]/River/RiverWater' in the active scene.");
            return;
        }

        Renderer riverRenderer = riverGo.GetComponent<Renderer>();
        if (riverRenderer == null)
        {
            Debug.LogError("[FixRiverWaterTool] RiverWater has no Renderer component.");
            return;
        }

        Bounds bounds = riverRenderer.bounds;
        float sizeX = Mathf.Max(0.1f, bounds.size.x);
        float sizeZ = Mathf.Max(0.1f, bounds.size.z);
        bool longerAlongZ = sizeZ >= sizeX;
        float aspect = longerAlongZ ? (sizeZ / sizeX) : (sizeX / sizeZ);

        // Check existing mesh UV span so we don't over-compensate if UVs already tile along length.
        float effectiveRatio = aspect;
        MeshFilter mf = riverGo.GetComponent<MeshFilter>();
        Vector2 meshUvSpan = Vector2.one;
        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.uv != null && mf.sharedMesh.uv.Length > 0)
        {
            Vector2[] uvs = mf.sharedMesh.uv;
            float minU = float.MaxValue, maxU = float.MinValue;
            float minV = float.MaxValue, maxV = float.MinValue;
            for (int i = 0; i < uvs.Length; i++)
            {
                if (uvs[i].x < minU) minU = uvs[i].x;
                if (uvs[i].x > maxU) maxU = uvs[i].x;
                if (uvs[i].y < minV) minV = uvs[i].y;
                if (uvs[i].y > maxV) maxV = uvs[i].y;
            }
            meshUvSpan = new Vector2(Mathf.Max(0.01f, maxU - minU), Mathf.Max(0.01f, maxV - minV));
            float uvAspect = longerAlongZ ? (meshUvSpan.y / meshUvSpan.x) : (meshUvSpan.x / meshUvSpan.y);
            effectiveRatio = Mathf.Clamp(aspect / Mathf.Max(0.05f, uvAspect), 0.25f, 32f);
        }

        // 4. Create or update dedicated M_StylizedWoodlandWater_River.mat copy.
        Material riverMat = AssetDatabase.LoadAssetAtPath<Material>(RiverWaterMatPath);
        if (riverMat == null)
        {
            riverMat = new Material(baseWaterMat);
            riverMat.name = "M_StylizedWoodlandWater_River";
            AssetDatabase.CreateAsset(riverMat, RiverWaterMatPath);
        }
        else
        {
            riverMat.CopyPropertiesFromMaterial(baseWaterMat);
            riverMat.name = "M_StylizedWoodlandWater_River";
        }

        // Capture before values for Console log.
        Vector2 beforeNormal1 = riverMat.HasProperty("_normal_Texture1") ? riverMat.GetTextureScale("_normal_Texture1") : Vector2.one;
        Vector2 beforeFoam = riverMat.HasProperty("_foam_Texture") ? riverMat.GetTextureScale("_foam_Texture") : Vector2.one;
        float beforeDepthFade = riverMat.HasProperty("_DepthFadeDistance") ? riverMat.GetFloat("_DepthFadeDistance") : 0f;
        float beforeShoreFoam = riverMat.HasProperty("_ShoreFoamDepth") ? riverMat.GetFloat("_ShoreFoamDepth") : 0f;
        float beforeFoamDepth = riverMat.HasProperty("_Foam_depth") ? riverMat.GetFloat("_Foam_depth") : 0f;

        // Apply aspect-matched tiling to all wave/normal/foam/caustics/refraction textures.
        // Multiply the long axis tiling by effectiveRatio so ripples/foam remain rounded.
        Vector2 tileMult = longerAlongZ
            ? new Vector2(1.0f, effectiveRatio)
            : new Vector2(effectiveRatio, 1.0f);

        for (int i = 0; i < TiledTextureProps.Length; i++)
        {
            string prop = TiledTextureProps[i];
            if (riverMat.HasProperty(prop))
            {
                Vector2 orig = baseWaterMat.GetTextureScale(prop);
                if (orig.sqrMagnitude < 0.0001f) orig = Vector2.one;
                riverMat.SetTextureScale(prop, new Vector2(orig.x * tileMult.x, orig.y * tileMult.y));
            }
        }

        // Soften shoreline edge & foam blend on the river material (and gently on base pond material).
        ApplySoftShoreSettings(riverMat);
        ApplySoftShoreSettings(baseWaterMat);

        EditorUtility.SetDirty(riverMat);
        EditorUtility.SetDirty(baseWaterMat);

        // Assign dedicated river material to RiverWater.
        riverRenderer.sharedMaterial = riverMat;
        EditorUtility.SetDirty(riverRenderer);

        // 5. Fix PondWater position & ensure it uses M_StylizedWoodlandWater.mat.
        string pondSummary = FixPondPositionAndMaterial(baseWaterMat);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Vector2 afterNormal1 = riverMat.HasProperty("_normal_Texture1") ? riverMat.GetTextureScale("_normal_Texture1") : Vector2.one;
        Vector2 afterFoam = riverMat.HasProperty("_foam_Texture") ? riverMat.GetTextureScale("_foam_Texture") : Vector2.one;
        float afterDepthFade = riverMat.HasProperty("_DepthFadeDistance") ? riverMat.GetFloat("_DepthFadeDistance") : 0f;
        float afterShoreFoam = riverMat.HasProperty("_ShoreFoamDepth") ? riverMat.GetFloat("_ShoreFoamDepth") : 0f;
        float afterFoamDepth = riverMat.HasProperty("_Foam_depth") ? riverMat.GetFloat("_Foam_depth") : 0f;

        Debug.Log(
            $"[FixRiverWaterTool] Completed!\n" +
            $" - URP Pipeline ({urpName}): DepthTexture & OpaqueTexture = {(depthEnabled ? "ENABLED" : "NOT FOUND")}\n" +
            $" - RiverWater Bounds: {sizeX:0.0}m (X) x {sizeZ:0.0}m (Z) | Aspect={aspect:0.00}:1 | MeshUVSpan={meshUvSpan} | AppliedTileMult={tileMult}\n" +
            $" - River Material ({RiverWaterMatPath}):\n" +
            $"     _normal_Texture1 Scale: {beforeNormal1} -> {afterNormal1}\n" +
            $"     _foam_Texture Scale:    {beforeFoam} -> {afterFoam}\n" +
            $"     Shore Fade/Foam:        DepthFade {beforeDepthFade:0.00}->{afterDepthFade:0.00}, ShoreFoam {beforeShoreFoam:0.00}->{afterShoreFoam:0.00}, FoamDepth {beforeFoamDepth:0.00}->{afterFoamDepth:0.00}\n" +
            $" - {pondSummary}\n" +
            $" - Long-Term Shader Graph Tip: For any curved or arbitrarily scaled river mesh, switching the water Shader Graph's UV input to Position (World Space -> XZ) removes per-mesh aspect tiling entirely.");
    }

    private static void ApplySoftShoreSettings(Material mat)
    {
        if (mat == null) return;
        if (mat.HasProperty("_ENABLE_FOAM")) mat.SetFloat("_ENABLE_FOAM", 1f);
        if (mat.HasProperty("_DepthFadeDistance")) mat.SetFloat("_DepthFadeDistance", 2.45f);
        if (mat.HasProperty("_ShoreFoamDepth")) mat.SetFloat("_ShoreFoamDepth", 0.55f);
        if (mat.HasProperty("_Foam_depth")) mat.SetFloat("_Foam_depth", 0.34f);
        if (mat.HasProperty("_Depth")) mat.SetFloat("_Depth", 4.2f);
        mat.enableInstancing = true;
    }

    private static string FixPondPositionAndMaterial(Material pondMat)
    {
        Vector3 targetPondRootPos = new Vector3(TerrainUtility.PondCenter.x, 0f, TerrainUtility.PondCenter.z);
        Vector3 targetWaterWorldPos = new Vector3(TerrainUtility.PondCenter.x, TerrainUtility.WaterSurfaceY, TerrainUtility.PondCenter.z);

        GameObject pondGroup = FindSceneObject("Pond", "[Environment]/Pond");
        if (pondGroup != null)
        {
            pondGroup.transform.position = targetPondRootPos;
            pondGroup.transform.rotation = Quaternion.identity;
            pondGroup.transform.localScale = Vector3.one;
            EditorUtility.SetDirty(pondGroup.transform);
        }

        GameObject pondWater = FindSceneObject("PondWater", "[Environment]/Pond/PondWater");
        if (pondWater == null)
        {
            return "PondWater: Not found in scene";
        }

        Vector3 beforePos = pondWater.transform.position;
        pondWater.transform.position = targetWaterWorldPos;
        pondWater.transform.rotation = Quaternion.identity;
        pondWater.transform.localScale = Vector3.one;
        EditorUtility.SetDirty(pondWater.transform);

        Renderer pondRenderer = pondWater.GetComponent<Renderer>();
        if (pondRenderer != null)
        {
            pondRenderer.sharedMaterial = pondMat;
            EditorUtility.SetDirty(pondRenderer);
        }

        GameObject pondBlocker = FindSceneObject("PondNavBlocker", "[Environment]/Pond/PondNavBlocker");
        if (pondBlocker != null)
        {
            pondBlocker.transform.position = targetWaterWorldPos;
            pondBlocker.transform.rotation = Quaternion.identity;
            EditorUtility.SetDirty(pondBlocker.transform);
        }

        return $"PondWater restored: {beforePos} -> {targetWaterWorldPos} (using {pondMat.name})";
    }

    private static bool EnsureUrpDepthAndOpaqueTextures(out string assetName)
    {
        UniversalRenderPipelineAsset urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(FallbackPipelinePath);

        if (urp == null)
        {
            assetName = "None";
            return false;
        }

        urp.supportsCameraDepthTexture = true;
        urp.supportsCameraOpaqueTexture = true;
        EditorUtility.SetDirty(urp);
        assetName = urp.name;
        return true;
    }

    private static GameObject FindSceneObject(string shortName, string hierarchyPath)
    {
        GameObject byPath = GameObject.Find(hierarchyPath);
        if (byPath != null) return byPath;
        return GameObject.Find(shortName);
    }
}
#endif
