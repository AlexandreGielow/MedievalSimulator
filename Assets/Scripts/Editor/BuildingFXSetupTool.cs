#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click editor tool ([MenuItem("Tools/Visuals/Setup Building FX")]) that creates soft URP
/// particle materials and wires Chimney Smoke, Forge Sparks, and Water Ripples onto village
/// building prefabs (House, Blacksmith, Smelter, BakeryMill, Tavern, FishermanHut).
/// </summary>
public static class BuildingFXSetupTool
{
    private const string SmokeMatPath = "Assets/Materials/M_FX_ChimneySmoke.mat";
    private const string SparkMatPath = "Assets/Materials/M_FX_ForgeSparks.mat";
    private const string RippleMatPath = "Assets/Materials/M_FX_WaterRipple.mat";

    [MenuItem("Tools/Visuals/Setup Building FX")]
    public static void SetupAllBuildingFX()
    {
        Material smokeMat = CreateOrLoadParticleMat(SmokeMatPath, new Color(0.84f, 0.84f, 0.86f, 0.38f), additive: false);
        Material sparkMat = CreateOrLoadParticleMat(SparkMatPath, new Color(1.00f, 0.58f, 0.14f, 0.92f), additive: true);
        Material rippleMat = CreateOrLoadParticleMat(RippleMatPath, new Color(0.82f, 0.92f, 0.96f, 0.45f), additive: false);

        int updated = 0;
        if (WireBuildingPrefab("Assets/Prefabs/Buildings/House.prefab", true, false, false, new Vector3(0.8f, 3.8f, 0.4f), Vector3.zero, smokeMat, sparkMat, rippleMat)) updated++;
        if (WireBuildingPrefab("Assets/Prefabs/Buildings/Blacksmith.prefab", true, true, false, new Vector3(0.9f, 3.9f, -0.4f), new Vector3(0.0f, 1.1f, 1.3f), smokeMat, sparkMat, rippleMat)) updated++;
        if (WireBuildingPrefab("Assets/Prefabs/Buildings/Smelter.prefab", true, true, false, new Vector3(0.6f, 3.7f, 0.0f), new Vector3(0.0f, 1.0f, 1.2f), smokeMat, sparkMat, rippleMat)) updated++;
        if (WireBuildingPrefab("Assets/Prefabs/Buildings/BakeryMill.prefab", true, false, false, new Vector3(0.7f, 4.6f, 0.3f), Vector3.zero, smokeMat, sparkMat, rippleMat)) updated++;
        if (WireBuildingPrefab("Assets/Prefabs/Buildings/Tavern.prefab", true, false, false, new Vector3(1.1f, 4.3f, 0.2f), Vector3.zero, smokeMat, sparkMat, rippleMat)) updated++;
        if (WireBuildingPrefab("Assets/Prefabs/Buildings/FishermanHut.prefab", false, false, true, Vector3.zero, new Vector3(0f, -0.25f, 2.6f), smokeMat, sparkMat, rippleMat)) updated++;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[BuildingFXSetupTool] Wired ambient Building FX (Chimney Smoke, Forge Sparks, Water Ripples) onto {updated} building prefab(s).");
    }

    private static bool WireBuildingPrefab(
        string prefabPath, bool addSmoke, bool addSparks, bool addRipples,
        Vector3 smokePos, Vector3 secondaryPos,
        Material smokeMat, Material sparkMat, Material rippleMat)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return false;

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            BuildingAmbientFX fx = root.GetComponent<BuildingAmbientFX>();
            if (fx == null) fx = root.AddComponent<BuildingAmbientFX>();

            if (addSmoke)
            {
                fx.chimneySmoke = EnsureChildParticle(root.transform, "FX_ChimneySmoke", smokePos, smokeMat, isSmoke: true, isSpark: false, isRipple: false);
            }
            if (addSparks)
            {
                fx.forgeSparks = EnsureChildParticle(root.transform, "FX_ForgeSparks", secondaryPos, sparkMat, isSmoke: false, isSpark: true, isRipple: false);
            }
            if (addRipples)
            {
                fx.waterRipples = EnsureChildParticle(root.transform, "FX_WaterRipples", secondaryPos, rippleMat, isSmoke: false, isSpark: false, isRipple: true);
            }

            EditorUtility.SetDirty(fx);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static ParticleSystem EnsureChildParticle(
        Transform parent, string childName, Vector3 localPos, Material mat,
        bool isSmoke, bool isSpark, bool isRipple)
    {
        Transform existing = parent.Find(childName);
        GameObject go = existing != null ? existing.gameObject : new GameObject(childName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = isRipple ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.Euler(-90f, 0f, 0f);

        ParticleSystem ps = go.GetComponent<ParticleSystem>();
        if (ps == null) ps = go.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var shape = ps.shape;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;

        if (isSmoke)
        {
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.55f);
            main.startColor = new Color(0.84f, 0.84f, 0.86f, 0.34f);
            main.maxParticles = 32;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 0.16f;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.4f));
        }
        else if (isSpark)
        {
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.10f);
            main.startColor = new Color(1.0f, 0.62f, 0.16f, 0.95f);
            main.gravityModifier = 0.55f;
            main.maxParticles = 24;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.18f;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
        }
        else if (isRipple)
        {
            main.startLifetime = 2.6f;
            main.startSpeed = 0f;
            main.startSize = 0.55f;
            main.startColor = new Color(0.85f, 0.94f, 0.98f, 0.42f);
            main.maxParticles = 8;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.65f;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 2.6f));
        }

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        if (renderer != null && mat != null)
        {
            renderer.sharedMaterial = mat;
            renderer.renderMode = isRipple ? ParticleSystemRenderMode.HorizontalBillboard : ParticleSystemRenderMode.Billboard;
        }

        return ps;
    }

    private static Material CreateOrLoadParticleMat(string path, Color color, bool additive)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
        mat.renderQueue = 3000;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
