#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click idempotent VFX setup tool ([MenuItem("Tools/VFX/Setup Chimney & Forge Smoke")]):
/// 1. Generates a soft radial-gradient cloud sprite texture (Assets/Materials/T_SoftSmokePuff.png).
/// 2. Creates URP/Particles/Unlit transparent materials M_ChimneySmoke_URP.mat (#EAE4D8)
///    and M_ForgeSmoke_URP.mat (#5E5A56) + M_ForgeEmber_URP.mat.
/// 3. Builds Assets/Prefabs/VFX/ChimneySmoke.prefab and Assets/Prefabs/VFX/ForgeSmoke.prefab
///    (with subtle upward ember sparks and ChimneySmokeController).
/// 4. Attaches ChimneyAnchor + smoke prefab cleanly onto House, Blacksmith, Armorer, and Smelter prefabs.
/// </summary>
public static class ChimneySmokeSetupTool
{
    private const string SmokeTexPath = "Assets/Materials/T_SoftSmokePuff.png";
    private const string ChimneyMatPath = "Assets/Materials/M_ChimneySmoke_URP.mat";
    private const string ForgeMatPath = "Assets/Materials/M_ForgeSmoke_URP.mat";
    private const string EmberMatPath = "Assets/Materials/M_ForgeEmber_URP.mat";
    private const string ChimneyPrefabPath = "Assets/Prefabs/VFX/ChimneySmoke.prefab";
    private const string ForgePrefabPath = "Assets/Prefabs/VFX/ForgeSmoke.prefab";

    [MenuItem("Tools/VFX/Setup Chimney & Forge Smoke")]
    public static void SetupChimneyAndForgeSmoke()
    {
        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Prefabs/VFX");

        Texture2D puffTex = CreateOrLoadSoftSmokeTexture();
        Material chimneyMat = CreateOrUpdateParticleMat(ChimneyMatPath, puffTex, new Color(0.918f, 0.894f, 0.847f, 0.85f), enableSoftParticles: true);
        Material forgeMat = CreateOrUpdateParticleMat(ForgeMatPath, puffTex, new Color(0.369f, 0.353f, 0.337f, 0.90f), enableSoftParticles: true);
        Material emberMat = CreateOrUpdateParticleMat(EmberMatPath, puffTex, new Color(1.00f, 0.56f, 0.14f, 1.00f), enableSoftParticles: false);

        GameObject chimneyPrefab = CreateOrUpdateSmokePrefab(ChimneyPrefabPath, chimneyMat, null, activeRate: 3.0f, startSizeMin: 0.35f, startSizeMax: 0.55f, isForge: false);
        GameObject forgePrefab = CreateOrUpdateSmokePrefab(ForgePrefabPath, forgeMat, emberMat, activeRate: 4.5f, startSizeMin: 0.45f, startSizeMax: 0.72f, isForge: true);

        int wired = 0;
        if (AttachSmokeToBuildingPrefab("Assets/Prefabs/Buildings/House.prefab", chimneyPrefab, new Vector3(0.6f, 4.1f, 0.2f))) wired++;
        if (AttachSmokeToBuildingPrefab("Assets/Prefabs/Buildings/Blacksmith.prefab", forgePrefab, new Vector3(0.9f, 4.3f, 0.5f))) wired++;
        if (AttachSmokeToBuildingPrefab("Assets/Prefabs/Buildings/Armorer.prefab", forgePrefab, new Vector3(0.9f, 4.2f, 0.5f))) wired++;
        if (AttachSmokeToBuildingPrefab("Assets/Prefabs/Buildings/Smelter.prefab", forgePrefab, new Vector3(0.0f, 5.1f, 0.0f))) wired++;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[ChimneySmokeSetupTool] Created/updated URP smoke materials, ChimneySmoke & ForgeSmoke prefabs, and wired ChimneyAnchor onto {wired} building prefab(s).");
    }

    private static Texture2D CreateOrLoadSoftSmokeTexture()
    {
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexPath);
        if (existing != null) return existing;

        const int res = 64;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        Color[] px = new Color[res * res];
        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float dx = (x - res * 0.5f) / (res * 0.5f);
                float dy = (y - res * 0.5f) / (res * 0.5f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float n = Mathf.PerlinNoise(x * 0.14f + 2.3f, y * 0.14f + 5.1f) * 0.18f;
                float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.18f, 0.96f, d + n));
                px[y * res + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(Path.GetFullPath(SmokeTexPath), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(SmokeTexPath, ImportAssetOptions.ForceUpdate);
        TextureImporter ti = AssetImporter.GetAtPath(SmokeTexPath) as TextureImporter;
        if (ti != null)
        {
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexPath);
    }

    private static Material CreateOrUpdateParticleMat(string matPath, Texture2D tex, Color tint, bool enableSoftParticles)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }

        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", tint);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3000;

        if (enableSoftParticles && mat.HasProperty("_SoftParticlesEnabled"))
        {
            mat.SetFloat("_SoftParticlesEnabled", 1f);
            mat.EnableKeyword("_SOFTPARTICLES_ON");
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static GameObject CreateOrUpdateSmokePrefab(string prefabPath, Material smokeMat, Material emberMat, float activeRate, float startSizeMin, float startSizeMax, bool isForge)
    {
        GameObject root = new GameObject(isForge ? "ForgeSmoke" : "ChimneySmoke");
        try
        {
            ParticleSystem ps = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.0f, 6.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(startSizeMin, startSizeMax);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = isForge ? 32 : 20;

            var em = ps.emission;
            em.rateOverTime = activeRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.2f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.55f, 1.55f), new Keyframe(1f, 2.2f));
            sol.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(isForge ? 0.68f : 0.55f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-15f * Mathf.Deg2Rad, 15f * Mathf.Deg2Rad);

            ParticleSystemRenderer psr = root.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = smokeMat;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;

            ChimneySmokeController ctrl = root.AddComponent<ChimneySmokeController>();
            ctrl.smokeParticles = ps;
            ctrl.activeSmokeRate = activeRate;
            ctrl.requireActivelyProducing = isForge;

            if (isForge && emberMat != null)
            {
                GameObject embersGo = new GameObject("ForgeEmbers");
                embersGo.transform.SetParent(root.transform, false);
                ParticleSystem eps = embersGo.AddComponent<ParticleSystem>();
                eps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                var eMain = eps.main;
                eMain.loop = true;
                eMain.playOnAwake = true;
                eMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
                eMain.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 2.0f);
                eMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
                eMain.simulationSpace = ParticleSystemSimulationSpace.World;
                eMain.maxParticles = 16;

                var eEm = eps.emission;
                eEm.rateOverTime = 2.4f;

                var eShape = eps.shape;
                eShape.shapeType = ParticleSystemShapeType.Cone;
                eShape.angle = 16f;
                eShape.radius = 0.18f;

                ParticleSystemRenderer epsr = embersGo.GetComponent<ParticleSystemRenderer>();
                epsr.sharedMaterial = emberMat;
                epsr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                epsr.receiveShadows = false;

                ctrl.emberParticles = eps;
            }

            return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static bool AttachSmokeToBuildingPrefab(string buildingPrefabPath, GameObject smokePrefab, Vector3 defaultAnchorPos)
    {
        if (smokePrefab == null || AssetDatabase.LoadAssetAtPath<GameObject>(buildingPrefabPath) == null) return false;
        GameObject root = PrefabUtility.LoadPrefabContents(buildingPrefabPath);
        try
        {
            // Remove legacy BuildingFXSetupTool smoke/spark children so old smoke never doubles up!
            Transform oldFxSmoke = root.transform.Find("FX_ChimneySmoke");
            if (oldFxSmoke != null) Object.DestroyImmediate(oldFxSmoke.gameObject);
            Transform oldFxSparks = root.transform.Find("FX_ForgeSparks");
            if (oldFxSparks != null) Object.DestroyImmediate(oldFxSparks.gameObject);
            BuildingFXController oldFxCtrl = root.GetComponent<BuildingFXController>();
            if (oldFxCtrl != null) Object.DestroyImmediate(oldFxCtrl);

            Transform anchor = root.transform.Find("ChimneyAnchor");
            if (anchor == null)
            {
                GameObject aGo = new GameObject("ChimneyAnchor");
                aGo.transform.SetParent(root.transform, false);
                aGo.transform.localPosition = defaultAnchorPos;
                anchor = aGo.transform;
            }

            // Replace any old smoke child cleanly for idempotency.
            for (int i = anchor.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(anchor.GetChild(i).gameObject);
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(smokePrefab, anchor);
            if (inst == null) inst = Object.Instantiate(smokePrefab, anchor);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // Cone emits straight +Y upward!

            PrefabUtility.SaveAsPrefabAsset(root, buildingPrefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void EnsureFolder(string assetPath)
    {
        string[] parts = assetPath.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }
}
#endif
