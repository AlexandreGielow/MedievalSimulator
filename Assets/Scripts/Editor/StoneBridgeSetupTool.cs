#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click, idempotent setup tool ([MenuItem("Tools/Buildings/Setup Stone Bridge (Center + Tech-Gated)")])
/// that sets up the Stone Bridge from Assets/Buildings/stone_bridge/:
/// 1. Builds a URP/Lit GPU-instanced material (base_color + normal, clamped <= 1024px).
/// 2. Creates Assets/Prefabs/Buildings/StoneBridge.prefab preserving WoodenBridge's NavMeshLink crossing logic.
/// 3. Creates Assets/Data/Buildings/StoneBridge.asset gated behind 'stone_masonry' tech (Keep Lv. 2).
/// 4. Places one default Stone Bridge right in the middle of the map (Z = 0) spanning the main river.
/// </summary>
public static class StoneBridgeSetupTool
{
    private const string BridgeDir = "Assets/Buildings/stone_bridge";
    private const string WoodenBridgePrefabPath = "Assets/Prefabs/Buildings/WoodenBridge.prefab";
    private const string StoneBridgePrefabPath = "Assets/Prefabs/Buildings/StoneBridge.prefab";
    private const string WoodenBridgeDefPath = "Assets/Data/Buildings/WoodenBridge.asset";
    private const string StoneBridgeDefPath = "Assets/Data/Buildings/StoneBridge.asset";
    private const string MatPath = "Assets/Materials/Buildings/MeshyBatch/M_Meshy_stone_bridge.mat";

    [MenuItem("Tools/Buildings/Setup Stone Bridge (Center + Tech-Gated)")]
    public static void SetupStoneBridge()
    {
        string fbxPath = FindFirstFileWithExtension(BridgeDir, ".fbx");
        if (string.IsNullOrEmpty(fbxPath))
        {
            Debug.LogError($"[StoneBridgeSetupTool] No .fbx found inside '{BridgeDir}'.");
            return;
        }

        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (modelAsset == null)
        {
            Debug.LogError($"[StoneBridgeSetupTool] Failed to load FBX at '{fbxPath}'.");
            return;
        }

        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder("Assets/Materials/Buildings/MeshyBatch");

        // 1. Create/update URP/Lit GPU-instanced material.
        Material mat = BuildStoneBridgeMaterial(BridgeDir);

        // 2. Create StoneBridge.prefab based on WoodenBridge.prefab (keeps NavMeshLink crossing!).
        GameObject woodenPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WoodenBridgePrefabPath);
        if (woodenPrefab == null)
        {
            Debug.LogError($"[StoneBridgeSetupTool] Missing template prefab '{WoodenBridgePrefabPath}'.");
            return;
        }

        Vector3 targetSize = new Vector3(13.0f, 3.4f, 5.2f);
        AssetDatabase.CopyAsset(WoodenBridgePrefabPath, StoneBridgePrefabPath);
        AssetDatabase.ImportAsset(StoneBridgePrefabPath);

        GameObject root = PrefabUtility.LoadPrefabContents(StoneBridgePrefabPath);
        try
        {
            // Remove old visual children while preserving NavMeshLink & anchors.
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform ch = root.transform.GetChild(i);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("link") || cn.Contains("spot") || cn.Contains("anchor")) continue;
                if (cn == "buildingvisual" || cn == "visualtiers" || ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            GameObject visualRoot = new GameObject("BuildingVisual");
            visualRoot.transform.SetParent(root.transform, false);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
            if (inst == null) inst = Object.Instantiate(modelAsset, visualRoot.transform);
            inst.name = "Meshy_StoneBridge";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = modelAsset.transform.localRotation;
            inst.transform.localScale = modelAsset.transform.localScale;

            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (mat != null) r.sharedMaterial = mat;
            }

            // Align longest horizontal dimension along local +X so GetRiverCrossingYaw(z) spans the river cleanly!
            Bounds raw = ComputeMeshBounds(visualRoot.transform);
            if (raw.size.z > raw.size.x * 1.15f)
            {
                inst.transform.localRotation *= Quaternion.Euler(0f, 90f, 0f);
                raw = ComputeMeshBounds(visualRoot.transform);
            }

            if (raw.size.x > 0.001f && raw.size.z > 0.001f)
            {
                float scale = targetSize.x / raw.size.x;
                inst.transform.localScale *= scale;
                Bounds fitted = ComputeMeshBounds(visualRoot.transform);
                inst.transform.localPosition = new Vector3(-fitted.center.x, -fitted.min.y - 0.55f, -fitted.center.z);
            }

            BoxCollider col = root.GetComponent<BoxCollider>();
            if (col != null)
            {
                col.size = new Vector3(targetSize.x * 0.92f, 1.4f, targetSize.z * 0.90f);
                col.center = new Vector3(0f, 0.25f, 0f);
            }

            LandmarkInfo lm = root.GetComponent<LandmarkInfo>();
            if (lm != null)
            {
                lm.displayName = "Stone Bridge";
                lm.buildingDefinitionName = "StoneBridge";
            }

            PrefabUtility.SaveAsPrefabAsset(root, StoneBridgePrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        // 3. Create/update BuildingDefinition gated behind 'stone_masonry' tech.
        BuildingDefinition woodenDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(WoodenBridgeDefPath);
        BuildingDefinition stoneDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(StoneBridgeDefPath);
        if (stoneDef == null)
        {
            stoneDef = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(stoneDef, StoneBridgeDefPath);
        }

        stoneDef.buildingName = "Stone Bridge";
        stoneDef.category = woodenDef != null ? woodenDef.category : BuildingCategory.Defense;
        stoneDef.description = "Durable stone arch bridge spanning the river. Requires Stone Masonry research.";
        stoneDef.woodCost = 0;
        stoneDef.stoneCost = 4;
        stoneDef.cutStoneCost = 6;
        stoneDef.requiresWaterCrossing = true;
        stoneDef.requiredKeepLevel = 2;
        stoneDef.requiredTechId = "stone_masonry";
        stoneDef.footprintSize = targetSize;
        stoneDef.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StoneBridgePrefabPath);
        if (stoneDef.icon == null && woodenDef != null && woodenDef.icon != null)
        {
            stoneDef.icon = woodenDef.icon;
        }
        stoneDef.maxLevel = 1;
        EditorUtility.SetDirty(stoneDef);

        // 4. Register StoneBridge into BuildingPlacer if present.
        RegisterBridgeInScene(stoneDef);

        // 5. Place one default Stone Bridge spanning the MIDDLE of the map (Z = 0).
        PlaceCentralDefaultStoneBridge();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[StoneBridgeSetupTool] Stone Bridge created (tech='stone_masonry', Keep Lv.2) and placed at the center of the map (Z=0)!");
    }

    private static void PlaceCentralDefaultStoneBridge()
    {
        GameObject bridgePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StoneBridgePrefabPath);
        if (bridgePrefab == null) return;

        GameObject buildingsRoot = GameObject.Find("[Buildings]") ?? new GameObject("[Buildings]");
        Transform existing = buildingsRoot.transform.Find("CentralStoneBridge");
        if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);

        float centerZ = 0f;
        float centerX = TerrainUtility.GetRiverCenterX(centerZ);
        float yaw = TerrainUtility.GetRiverCrossingYaw(centerZ);
        Vector3 pos = new Vector3(centerX, TerrainUtility.WaterSurfaceY + 0.15f, centerZ);

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(bridgePrefab, buildingsRoot.transform);
        if (inst == null) inst = Object.Instantiate(bridgePrefab, buildingsRoot.transform);
        inst.name = "CentralStoneBridge";
        inst.transform.position = pos;
        inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        Undo.RegisterCreatedObjectUndo(inst, "Place Central Stone Bridge");

        // Ensure it starts completed (no construction scaffolding).
        ConstructionSite cs = inst.GetComponent<ConstructionSite>();
        if (cs != null) Object.DestroyImmediate(cs);

        SaveableEntity se = inst.GetComponent<SaveableEntity>();
        if (se != null) se.EnsureId();

        EditorUtility.SetDirty(inst);
    }

    private static void RegisterBridgeInScene(BuildingDefinition stoneDef)
    {
        // 1. Register in BuildBarHUD.buildings right after WoodenBridge so it appears in the Defense Build Menu!
        BuildBarHUD buildBar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (buildBar != null)
        {
            if (buildBar.buildings == null) buildBar.buildings = new System.Collections.Generic.List<BuildingDefinition>();
            if (!buildBar.buildings.Contains(stoneDef))
            {
                int woodIdx = buildBar.buildings.FindIndex(b => b != null && b.name == "WoodenBridge");
                if (woodIdx >= 0) buildBar.buildings.Insert(woodIdx + 1, stoneDef);
                else buildBar.buildings.Add(stoneDef);
                EditorUtility.SetDirty(buildBar);
            }
        }

        // 2. Register in SaveGameManager so player-built Stone Bridges persist across F5/F9 saves!
        SaveGameManager sgm = Object.FindAnyObjectByType<SaveGameManager>();
        if (sgm != null)
        {
            SerializedObject sgmSo = new SerializedObject(sgm);
            SerializedProperty defsProp = sgmSo.FindProperty("buildingDefinitions");
            if (defsProp != null && defsProp.isArray)
            {
                bool found = false;
                for (int i = 0; i < defsProp.arraySize; i++)
                {
                    if (defsProp.GetArrayElementAtIndex(i).objectReferenceValue == stoneDef) { found = true; break; }
                }
                if (!found)
                {
                    defsProp.InsertArrayElementAtIndex(defsProp.arraySize);
                    defsProp.GetArrayElementAtIndex(defsProp.arraySize - 1).objectReferenceValue = stoneDef;
                    sgmSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(sgm);
                }
            }
        }

        // 3. Also register in BuildingPlacer if it has an availableBuildings array.
        BuildingPlacer placer = Object.FindAnyObjectByType<BuildingPlacer>();
        if (placer != null)
        {
            SerializedObject so = new SerializedObject(placer);
            SerializedProperty list = so.FindProperty("availableBuildings");
            if (list != null && list.isArray)
            {
                bool found = false;
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == stoneDef)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    list.InsertArrayElementAtIndex(list.arraySize);
                    list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = stoneDef;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(placer);
                }
            }
        }
    }

    private static Material BuildStoneBridgeMaterial(string folder)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            mat = new Material(urpLit);
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        string baseTexPath = FindTextureByHint(folder, normal: false);
        string normTexPath = FindTextureByHint(folder, normal: true);

        if (!string.IsNullOrEmpty(baseTexPath))
        {
            Texture2D bt = LoadAndClamp(baseTexPath, isNormal: false, 1024);
            if (bt != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", bt);
        }
        if (!string.IsNullOrEmpty(normTexPath))
        {
            Texture2D nt = LoadAndClamp(normTexPath, isNormal: true, 1024);
            if (nt != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", nt);
                mat.EnableKeyword("_NORMALMAP");
            }
        }

        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static string FindFirstFileWithExtension(string folder, string ext)
    {
        if (!Directory.Exists(folder)) return null;
        string[] files = Directory.GetFiles(folder, $"*{ext}", SearchOption.AllDirectories);
        return files.Length > 0 ? files[0].Replace('\\', '/') : null;
    }

    private static string FindTextureByHint(string folder, bool normal)
    {
        if (!Directory.Exists(folder)) return null;
        string[] files = Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories);
        for (int i = 0; i < files.Length; i++)
        {
            string low = Path.GetFileNameWithoutExtension(files[i]).ToLowerInvariant();
            if (normal && low.Contains("normal")) return files[i].Replace('\\', '/');
            if (!normal && !low.Contains("normal") && !low.Contains("rough") && !low.Contains("metal") && !low.Contains("emiss"))
                return files[i].Replace('\\', '/');
        }
        return null;
    }

    private static Texture2D LoadAndClamp(string path, bool isNormal, int maxSize)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null)
        {
            bool changed = false;
            if (imp.maxTextureSize > maxSize) { imp.maxTextureSize = maxSize; changed = true; }
            if (isNormal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
            if (changed) imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Bounds ComputeMeshBounds(Transform root)
    {
        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        Bounds acc = new Bounds();
        bool hasAny = false;
        Matrix4x4 worldToRoot = root.worldToLocalMatrix;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = worldToRoot * mf.transform.localToWorldMatrix;

            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasAny) { acc = new Bounds(pt, Vector3.zero); hasAny = true; }
                        else acc.Encapsulate(pt);
                    }
        }
        return hasAny ? acc : new Bounds(Vector3.zero, Vector3.one);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
#endif
