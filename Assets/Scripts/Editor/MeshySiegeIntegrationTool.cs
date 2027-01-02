#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click Editor tool ([MenuItem("Tools/Units/Integrate 4 Meshy Siege Engines")]):
/// 1. Imports & configures textures (Max Size 1024, Normal Maps) for all 4 Meshy siege assets
///    under Assets/Units/Siege/{Ballista,Mangonel,Trebuchet,BatteringRam}.
/// 2. Creates matte URP/Lit GPU-Instanced materials (Smoothness 0.14-0.18), desaturating/darkening
///    the Trebuchet's bright yellow plating into weathered bronze/dark iron.
/// 3. Builds/updates all 4 playable prefabs in Assets/Prefabs/Units/ AND Assets/Resources/Siege/
///    scaled relative to our 1.75m villager height, bottom-center pivoted, with LODGroup,
///    SiegeAnimator + FirePoint, Health, NavMeshAgent, BoxCollider, SelectionRing, and PlayerSiegeUnit.
/// 4. Links all 4 prefabs onto Assets/Prefabs/Buildings/SiegeWorkshop.prefab.
/// </summary>
public static class MeshySiegeIntegrationTool
{
    private const string SiegeSourceRoot = "Assets/Units/Siege";
    private const string PrefabsOutDir = "Assets/Prefabs/Units";
    private const string ResourcesSiegeDir = "Assets/Resources/Siege";
    private const string MaterialsOutDir = "Assets/Materials";
    private const string SiegeWorkshopPrefabPath = "Assets/Prefabs/Buildings/SiegeWorkshop.prefab";

    private struct SiegeSpec
    {
        public string folderName;
        public string prefabName;
        public SiegeEngineType engineType;
        public float targetHeight;
        public Vector3 firePointLocal;
        public float agentRadius;
        public Color baseTint;
        public float smoothness;
    }

    private static readonly SiegeSpec[] Specs =
    {
        new SiegeSpec
        {
            folderName = "BatteringRam",
            prefabName = "PlayerBatteringRam",
            engineType = SiegeEngineType.BatteringRam,
            targetHeight = 2.45f,
            firePointLocal = new Vector3(0f, 1.15f, 1.65f),
            agentRadius = 1.15f,
            baseTint = new Color(0.92f, 0.90f, 0.87f, 1f),
            smoothness = 0.15f
        },
        new SiegeSpec
        {
            folderName = "Mangonel",
            prefabName = "PlayerMangonel",
            engineType = SiegeEngineType.Mangonel,
            targetHeight = 2.55f,
            firePointLocal = new Vector3(0f, 2.35f, 0.55f),
            agentRadius = 1.15f,
            baseTint = new Color(0.92f, 0.90f, 0.88f, 1f),
            smoothness = 0.16f
        },
        new SiegeSpec
        {
            folderName = "Trebuchet",
            prefabName = "PlayerTrebuchet",
            engineType = SiegeEngineType.Trebuchet,
            targetHeight = 3.90f,
            firePointLocal = new Vector3(0f, 3.65f, 0.70f),
            agentRadius = 1.35f,
            // Slightly darkened & desaturated weathered bronze/iron tint to tone down bright yellow plating.
            baseTint = new Color(0.76f, 0.72f, 0.66f, 1f),
            smoothness = 0.14f
        },
        new SiegeSpec
        {
            folderName = "Ballista",
            prefabName = "PlayerBallista",
            engineType = SiegeEngineType.Ballista,
            targetHeight = 1.95f,
            firePointLocal = new Vector3(0f, 1.45f, 1.25f),
            agentRadius = 0.90f,
            baseTint = new Color(0.92f, 0.90f, 0.88f, 1f),
            smoothness = 0.17f
        }
    };

    [MenuItem("Tools/Units/Integrate 4 Meshy Siege Engines")]
    public static void IntegrateAllSiegeEngines()
    {
        EnsureFolder("Assets/Prefabs");
        EnsureFolder(PrefabsOutDir);
        EnsureFolder("Assets/Resources");
        EnsureFolder(ResourcesSiegeDir);
        EnsureFolder(MaterialsOutDir);

        GameObject ramPrefab = null;
        GameObject mangonelPrefab = null;
        GameObject trebuchetPrefab = null;
        GameObject ballistaPrefab = null;

        int built = 0;
        for (int i = 0; i < Specs.Length; i++)
        {
            GameObject pf = BuildSiegePrefab(Specs[i]);
            if (pf == null) continue;
            built++;

            switch (Specs[i].engineType)
            {
                case SiegeEngineType.BatteringRam: ramPrefab = pf; break;
                case SiegeEngineType.Mangonel:     mangonelPrefab = pf; break;
                case SiegeEngineType.Trebuchet:    trebuchetPrefab = pf; break;
                case SiegeEngineType.Ballista:     ballistaPrefab = pf; break;
            }
        }

        // Wire all 4 prefabs onto SiegeWorkshop.prefab.
        if (File.Exists(SiegeWorkshopPrefabPath))
        {
            GameObject wsContents = PrefabUtility.LoadPrefabContents(SiegeWorkshopPrefabPath);
            if (wsContents != null)
            {
                SiegeWorkshopBuilding ws = wsContents.GetComponent<SiegeWorkshopBuilding>();
                if (ws != null)
                {
                    if (ramPrefab != null) ws.batteringRamPrefab = ramPrefab;
                    if (mangonelPrefab != null) ws.mangonelPrefab = mangonelPrefab;
                    if (trebuchetPrefab != null) ws.trebuchetPrefab = trebuchetPrefab;
                    if (ballistaPrefab != null) ws.ballistaPrefab = ballistaPrefab;
                    EditorUtility.SetDirty(ws);
                }
                PrefabUtility.SaveAsPrefabAsset(wsContents, SiegeWorkshopPrefabPath);
                PrefabUtility.UnloadPrefabContents(wsContents);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[MeshySiegeIntegrationTool] Integrated {built}/4 Meshy siege engine prefabs (URP Lit matte, 1024px textures, LODGroup, SiegeAnimator + FirePoint) and linked onto SiegeWorkshop.prefab.");
    }

    private static GameObject BuildSiegePrefab(SiegeSpec spec)
    {
        string folder = $"{SiegeSourceRoot}/{spec.folderName}";
        if (!AssetDatabase.IsValidFolder(folder))
        {
            Debug.LogWarning($"[MeshySiegeIntegrationTool] Missing folder: {folder}");
            return null;
        }

        string fbxPath = FindFirstFileWithExtension(folder, ".fbx");
        if (string.IsNullOrEmpty(fbxPath))
        {
            Debug.LogWarning($"[MeshySiegeIntegrationTool] No FBX found under {folder}");
            return null;
        }

        string albedoPath = FindTexturePath(folder, isNormal: false);
        string normalPath = FindTexturePath(folder, isNormal: true);

        ConfigureTexture(albedoPath, isNormal: false);
        ConfigureTexture(normalPath, isNormal: true);

        string matPath = $"{MaterialsOutDir}/M_Siege_{spec.folderName}_URP.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, matPath);
        }

        Texture2D albedo = !string.IsNullOrEmpty(albedoPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath) : null;
        Texture2D normal = !string.IsNullOrEmpty(normalPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null;
        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
        }
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.85f);
        }
        mat.SetColor("_BaseColor", spec.baseTint);
        mat.SetFloat("_Metallic", 0.04f);
        mat.SetFloat("_Smoothness", spec.smoothness);
        mat.DisableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", Color.black);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);

        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbx == null) return null;

        GameObject root = new GameObject(spec.prefabName);

        // Neutral unrotated VisualModel wrapper so SiegeAnimator and scaling work in clean root space.
        GameObject visualRoot = new GameObject("VisualModel");
        visualRoot.transform.SetParent(root.transform, false);

        GameObject meshInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visualRoot.transform);
        if (meshInst == null) meshInst = UnityEngine.Object.Instantiate(fbx, visualRoot.transform);
        meshInst.name = "SiegeMesh";

        foreach (Collider c in meshInst.GetComponentsInChildren<Collider>(true))
        {
            UnityEngine.Object.DestroyImmediate(c);
        }

        Renderer[] rends = meshInst.GetComponentsInChildren<Renderer>(true);
        Bounds rawBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool hasBounds = false;
        for (int i = 0; i < rends.Length; i++)
        {
            rends[i].sharedMaterial = mat;
            if (!hasBounds) { rawBounds = rends[i].bounds; hasBounds = true; }
            else rawBounds.Encapsulate(rends[i].bounds);
        }

        // Orient longest horizontal axis along local +Z (forward).
        if (hasBounds && rawBounds.size.x > rawBounds.size.z * 1.15f)
        {
            visualRoot.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            rawBounds = ComputeBounds(visualRoot);
        }

        if (hasBounds && rawBounds.size.y > 0.01f)
        {
            float uniformScale = spec.targetHeight / rawBounds.size.y;
            visualRoot.transform.localScale = Vector3.one * uniformScale;

            Bounds fitted = ComputeBounds(visualRoot);
            visualRoot.transform.localPosition -= new Vector3(fitted.center.x, fitted.min.y, fitted.center.z);
        }

        // Add LODGroup to cull distant siege meshes cleanly during large battles.
        LODGroup lod = visualRoot.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(0.025f, rends) });
        lod.RecalculateBounds();

        // FirePoint child inside visualRoot so projectile spawns track recoil/aim cleanly.
        GameObject firePointGo = new GameObject("FirePoint");
        firePointGo.transform.SetParent(visualRoot.transform, false);
        firePointGo.transform.position = spec.firePointLocal;

        // Selection ring at ground level.
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "SelectionRing";
        ring.transform.SetParent(root.transform, false);
        ring.transform.localPosition = new Vector3(0f, 0.04f, 0f);
        ring.transform.localScale = new Vector3(spec.agentRadius * 2.2f, 0.02f, spec.agentRadius * 2.2f);
        Collider ringCol = ring.GetComponent<Collider>();
        if (ringCol != null) UnityEngine.Object.DestroyImmediate(ringCol);
        Renderer ringRend = ring.GetComponent<Renderer>();
        if (ringRend != null)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material ringMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_SiegeSelectionRing.mat");
            if (ringMat == null)
            {
                ringMat = new Material(unlit);
                ringMat.SetColor("_BaseColor", new Color(0.96f, 0.80f, 0.25f, 0.85f));
                ringMat.SetColor("_Color", new Color(0.96f, 0.80f, 0.25f, 0.85f));
                AssetDatabase.CreateAsset(ringMat, "Assets/Materials/M_SiegeSelectionRing.mat");
            }
            ringRend.sharedMaterial = ringMat;
            ringRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        ring.SetActive(false);

        // Physics & Navigation
        Bounds finalBounds = ComputeBounds(visualRoot);
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, Mathf.Max(0.8f, finalBounds.size.y * 0.5f), 0f);
        box.size = new Vector3(
            Mathf.Clamp(finalBounds.size.x, 1.4f, 3.6f),
            Mathf.Clamp(finalBounds.size.y, 1.5f, 4.0f),
            Mathf.Clamp(finalBounds.size.z, 1.8f, 4.6f));

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.radius = spec.agentRadius;
        agent.height = Mathf.Clamp(finalBounds.size.y, 1.8f, 4.0f);
        agent.angularSpeed = 140f;
        agent.acceleration = 6f;
        agent.stoppingDistance = 0.8f;

        Health hp = root.AddComponent<Health>();
        SiegeAnimator anim = root.AddComponent<SiegeAnimator>();
        anim.visualRoot = visualRoot.transform;
        anim.firePoint = firePointGo.transform;

        PlayerSiegeUnit psu = root.AddComponent<PlayerSiegeUnit>();
        psu.engineType = spec.engineType;
        psu.health = hp;
        psu.selectionRing = ring;
        psu.siegeAnimator = anim;

        root.AddComponent<SaveableEntity>();

        string prefabPath = $"{PrefabsOutDir}/{spec.prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

        string resourcePath = $"{ResourcesSiegeDir}/{spec.prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, resourcePath);

        UnityEngine.Object.DestroyImmediate(root);
        return AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
    }

    private static string FindFirstFileWithExtension(string folder, string ext)
    {
        string abs = Path.GetFullPath(folder);
        if (!Directory.Exists(abs)) return null;
        string[] files = Directory.GetFiles(abs, "*" + ext, SearchOption.AllDirectories);
        if (files.Length == 0) return null;
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        return files[0].Substring(projRoot.Length + 1).Replace('\\', '/');
    }

    private static string FindTexturePath(string folder, bool isNormal)
    {
        string abs = Path.GetFullPath(folder);
        if (!Directory.Exists(abs)) return null;
        string[] files = Directory.GetFiles(abs, "*.png", SearchOption.AllDirectories);
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        for (int i = 0; i < files.Length; i++)
        {
            string lower = Path.GetFileNameWithoutExtension(files[i]).ToLowerInvariant();
            if (isNormal && lower.Contains("normal"))
            {
                return files[i].Substring(projRoot.Length + 1).Replace('\\', '/');
            }
            if (!isNormal && !lower.Contains("normal") && !lower.Contains("metallic") && !lower.Contains("roughness"))
            {
                return files[i].Substring(projRoot.Length + 1).Replace('\\', '/');
            }
        }
        return null;
    }

    private static Bounds ComputeBounds(GameObject go)
    {
        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool hasAny = false;
        for (int i = 0; i < rends.Length; i++)
        {
            if (!hasAny) { b = rends[i].bounds; hasAny = true; }
            else b.Encapsulate(rends[i].bounds);
        }
        return b;
    }

    private static void ConfigureTexture(string assetPath, bool isNormal)
    {
        if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath)) return;
        TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (ti == null) return;

        bool dirty = false;
        TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
        if (ti.sRGBTexture != !isNormal) { ti.sRGBTexture = !isNormal; dirty = true; }
        if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
        if (dirty) ti.SaveAndReimport();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string leaf = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
#endif
