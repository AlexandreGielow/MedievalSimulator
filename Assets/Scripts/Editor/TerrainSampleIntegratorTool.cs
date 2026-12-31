#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click, idempotent integrator ([MenuItem("Tools/Graphics/Apply Unity Terrain Asset Pack Layers")])
/// that upgrades our 7 VillageTerrainData layers (preserving Layer 3 TL_DirtRoad for DirtRoadSystem!)
/// using textures from Unity Technologies' "Terrain Asset Pack | Terrain Sample 3.0.0":
/// - Layer 0 (GrassMeadow)     <- Grass_A_TerrainLayer
/// - Layer 1 (ForestFloor)     <- Grass_Moss_TerrainLayer
/// - Layer 2 (RiverbedPebbles) <- Pebbles_A_TerrainLayer
/// - Layer 3 (DirtRoad)        <- Muddy_TerrainLayer (preserved at index 3 for DirtRoadSystem!)
/// - Layer 4 (CliffRock)       <- Rock_TerrainLayer
/// - Layer 5 (DryGrass)        <- Grass_Dry_TerrainLayer
/// - Layer 6 (DesertSand)      <- Sand_TerrainLayer
/// Clamps imported textures to <= 1024px for crisp URP performance and preserves WaterWorks & FogOfWarManager.
/// </summary>
public static class TerrainSampleIntegratorTool
{
    private const string PackLayersDir = "Assets/Terrain Asset Pack/TerrainLayers";

    private struct LayerMapping
    {
        public int Index;
        public string SourceLayerName;
        public Vector2 TileSize;
        public float Smoothness;
        public float NormalScale;
    }

    private static readonly LayerMapping[] Mappings =
    {
        new LayerMapping { Index = 0, SourceLayerName = "Grass_A_TerrainLayer",   TileSize = new Vector2(12f, 12f), Smoothness = 0.10f, NormalScale = 0.80f },
        new LayerMapping { Index = 1, SourceLayerName = "Grass_Moss_TerrainLayer",TileSize = new Vector2(10f, 10f), Smoothness = 0.12f, NormalScale = 0.85f },
        new LayerMapping { Index = 2, SourceLayerName = "Pebbles_A_TerrainLayer", TileSize = new Vector2(8f,  8f),  Smoothness = 0.30f, NormalScale = 0.90f },
        new LayerMapping { Index = 3, SourceLayerName = "Muddy_TerrainLayer",     TileSize = new Vector2(6f,  6f),  Smoothness = 0.12f, NormalScale = 0.75f },
        new LayerMapping { Index = 4, SourceLayerName = "Rock_TerrainLayer",      TileSize = new Vector2(12f, 12f), Smoothness = 0.16f, NormalScale = 1.00f },
        new LayerMapping { Index = 5, SourceLayerName = "Grass_Dry_TerrainLayer", TileSize = new Vector2(12f, 12f), Smoothness = 0.08f, NormalScale = 0.75f },
        new LayerMapping { Index = 6, SourceLayerName = "Sand_TerrainLayer",      TileSize = new Vector2(14f, 14f), Smoothness = 0.08f, NormalScale = 0.70f }
    };

    [MenuItem("Tools/Graphics/Apply Unity Terrain Asset Pack Layers")]
    public static void ApplyTerrainAssetPackLayers()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[TerrainSampleIntegratorTool] No active Terrain found in the scene.");
            return;
        }

        if (!AssetDatabase.IsValidFolder(PackLayersDir))
        {
            Debug.LogError($"[TerrainSampleIntegratorTool] Could not find '{PackLayersDir}'. Import 'Terrain Asset Pack | Terrain Sample' first.");
            return;
        }

        TerrainData td = terrain.terrainData;
        Undo.RegisterCompleteObjectUndo(td, "Apply Unity Terrain Asset Pack Layers");

        TerrainLayer[] currentLayers = td.terrainLayers;
        if (currentLayers == null || currentLayers.Length < 7)
        {
            Debug.LogWarning("[TerrainSampleIntegratorTool] Terrain has fewer than 7 layers; run Tools/Graphics/Paint Terrain Biomes first to create all 7 slots.");
            return;
        }

        int layersUpdated = 0;
        int texturesClamped = 0;

        for (int i = 0; i < Mappings.Length; i++)
        {
            LayerMapping m = Mappings[i];
            if (m.Index >= currentLayers.Length || currentLayers[m.Index] == null) continue;

            string srcPath = $"{PackLayersDir}/{m.SourceLayerName}.terrainlayer";
            TerrainLayer src = AssetDatabase.LoadAssetAtPath<TerrainLayer>(srcPath);
            if (src == null)
            {
                Debug.LogWarning($"[TerrainSampleIntegratorTool] Source layer missing: {srcPath}");
                continue;
            }

            TerrainLayer dst = currentLayers[m.Index];
            Undo.RegisterCompleteObjectUndo(dst, $"Update TerrainLayer {dst.name}");

            if (src.diffuseTexture != null)
            {
                if (ClampTextureSize(src.diffuseTexture, 1024)) texturesClamped++;
                dst.diffuseTexture = src.diffuseTexture;
            }
            if (src.normalMapTexture != null)
            {
                if (ClampTextureSize(src.normalMapTexture, 1024)) texturesClamped++;
                dst.normalMapTexture = src.normalMapTexture;
            }
            if (src.maskMapTexture != null)
            {
                if (ClampTextureSize(src.maskMapTexture, 1024)) texturesClamped++;
                dst.maskMapTexture = src.maskMapTexture;
            }

            dst.tileSize = m.TileSize;
            dst.tileOffset = Vector2.zero;
            dst.normalScale = m.NormalScale;
            dst.metallic = 0f;
            dst.smoothness = m.Smoothness;
            dst.diffuseRemapMin = Vector4.zero;
            dst.diffuseRemapMax = Vector4.one;

            EditorUtility.SetDirty(dst);
            layersUpdated++;
        }

        td.terrainLayers = currentLayers;
        EditorUtility.SetDirty(td);
        terrain.Flush();

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log(
            $"[TerrainSampleIntegratorTool] Upgraded {layersUpdated}/7 terrain layers using Unity Terrain Asset Pack " +
            $"(clamped {texturesClamped} texture(s) <= 1024px, Layer 3 TL_DirtRoad preserved).");
    }

    [MenuItem("Tools/Graphics/Apply Barren Ground To Dirt Road")]
    public static void ApplyBarrenGroundToDirtRoad()
    {
        const string baseTexPath = "Assets/Textures/BarrenGround/Meshy_AI_Windswept_Barren_Ground_20261101_texture_fbx/Meshy_AI_Windswept_Barren_Ground_20261101_texture.png";
        const string normTexPath = "Assets/Textures/BarrenGround/Meshy_AI_Windswept_Barren_Ground_20261101_texture_fbx/Meshy_AI_Windswept_Barren_Ground_20261101_texture_normal.png";
        const string layerPath = "Assets/Terrain/TL_DirtRoad.terrainlayer";

        TerrainLayer roadLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
        if (roadLayer == null)
        {
            Debug.LogError($"[TerrainSampleIntegratorTool] Missing '{layerPath}'.");
            return;
        }

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath);
        Texture2D normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normTexPath);
        if (baseTex != null)
        {
            ClampTextureSize(baseTex, 1024);
            roadLayer.diffuseTexture = baseTex;
        }
        if (normTex != null)
        {
            TextureImporter imp = AssetImporter.GetAtPath(normTexPath) as TextureImporter;
            if (imp != null && (imp.textureType != TextureImporterType.NormalMap || imp.maxTextureSize > 1024))
            {
                imp.textureType = TextureImporterType.NormalMap;
                imp.maxTextureSize = 1024;
                imp.SaveAndReimport();
            }
            roadLayer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(normTexPath);
        }

        roadLayer.tileSize = new Vector2(6f, 6f);
        roadLayer.tileOffset = Vector2.zero;
        roadLayer.normalScale = 0.85f;
        roadLayer.metallic = 0f;
        roadLayer.smoothness = 0.08f;
        roadLayer.diffuseRemapMin = Vector4.zero;
        roadLayer.diffuseRemapMax = Vector4.one;

        EditorUtility.SetDirty(roadLayer);
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain != null) terrain.Flush();

        AssetDatabase.SaveAssets();
        Debug.Log("[TerrainSampleIntegratorTool] Updated Layer 3 (TL_DirtRoad) with Barren_Ground texture & normal map (<= 1024px).");
    }

    [MenuItem("Tools/Graphics/Apply Ancient Stone Path To Stone Road")]
    public static void ApplyAncientStonePathToStoneRoad()
    {
        const string baseTexPath = "Assets/Textures/AncientStonePath/Meshy_AI_Ancient_Stone_Path_20261116_texture_fbx/Meshy_AI_Ancient_Stone_Path_20261116_texture.png";
        const string normTexPath = "Assets/Textures/AncientStonePath/Meshy_AI_Ancient_Stone_Path_20261116_texture_fbx/Meshy_AI_Ancient_Stone_Path_20261116_texture_normal.png";
        const string matPath = "Assets/Materials/M_StoneRoad_AncientPath.mat";

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(urpLit);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath);
        if (baseTex != null)
        {
            ClampTextureSize(baseTex, 1024);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
        }

        TextureImporter imp = AssetImporter.GetAtPath(normTexPath) as TextureImporter;
        if (imp != null && (imp.textureType != TextureImporterType.NormalMap || imp.maxTextureSize > 1024))
        {
            imp.textureType = TextureImporterType.NormalMap;
            imp.maxTextureSize = 1024;
            imp.SaveAndReimport();
        }
        Texture2D normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normTexPath);
        if (normTex != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normTex);
            mat.EnableKeyword("_NORMALMAP");
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.90f);
        }

        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.14f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);

        // Build normalized 3D Ancient Stone Path road segment prefab from the Meshy FBX.
        const string fbxPath = "Assets/Textures/AncientStonePath/Meshy_AI_Ancient_Stone_Path_20261116_texture_fbx/Meshy_AI_Ancient_Stone_Path_20261116_texture.fbx";
        const string segPrefabPath = "Assets/Prefabs/World/AncientStonePathSegment.prefab";
        GameObject segPrefab = null;
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset != null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs/World"))
            {
                AssetDatabase.CreateFolder("Assets/Prefabs", "World");
            }

            GameObject root = new GameObject("AncientStonePathSegment");
            try
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                if (inst == null) inst = Object.Instantiate(fbxAsset, root.transform);
                inst.name = "Mesh";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = fbxAsset.transform.localRotation;
                inst.transform.localScale = fbxAsset.transform.localScale;

                foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = true;
                }

                // Measure local bounds and fit cleanly to width ~2.7m (X), length ~1.8m (Z), flat height ~0.16m (Y).
                MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
                Bounds acc = new Bounds();
                bool hasAny = false;
                Matrix4x4 w2r = root.transform.worldToLocalMatrix;
                for (int i = 0; i < filters.Length; i++)
                {
                    if (filters[i] == null || filters[i].sharedMesh == null) continue;
                    Bounds mb = filters[i].sharedMesh.bounds;
                    Matrix4x4 m = w2r * filters[i].transform.localToWorldMatrix;
                    Vector3 c = mb.center, e = mb.extents;
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sy = -1; sy <= 1; sy += 2)
                            for (int sz = -1; sz <= 1; sz += 2)
                            {
                                Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                                if (!hasAny) { acc = new Bounds(pt, Vector3.zero); hasAny = true; }
                                else acc.Encapsulate(pt);
                            }
                }

                if (hasAny && acc.size.x > 0.001f && acc.size.z > 0.001f)
                {
                    // Rotate 90 deg if X is longer than Z so path runs cleanly along +Z.
                    if (acc.size.x > acc.size.z * 1.15f)
                    {
                        inst.transform.localRotation *= Quaternion.Euler(0f, 90f, 0f);
                    }

                    // Re-measure after optional rotation.
                    acc = new Bounds();
                    hasAny = false;
                    for (int i = 0; i < filters.Length; i++)
                    {
                        if (filters[i] == null || filters[i].sharedMesh == null) continue;
                        Bounds mb = filters[i].sharedMesh.bounds;
                        Matrix4x4 m = w2r * filters[i].transform.localToWorldMatrix;
                        Vector3 c = mb.center, e = mb.extents;
                        for (int sx = -1; sx <= 1; sx += 2)
                            for (int sy = -1; sy <= 1; sy += 2)
                                for (int sz = -1; sz <= 1; sz += 2)
                                {
                                    Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                                    if (!hasAny) { acc = new Bounds(pt, Vector3.zero); hasAny = true; }
                                    else acc.Encapsulate(pt);
                                }
                    }

                    float scaleX = 2.75f / Mathf.Max(0.001f, acc.size.x);
                    float scaleZ = 1.85f / Mathf.Max(0.001f, acc.size.z);
                    float scaleY = 0.16f / Mathf.Max(0.001f, acc.size.y);
                    inst.transform.localScale = new Vector3(
                        inst.transform.localScale.x * scaleX,
                        inst.transform.localScale.y * scaleY,
                        inst.transform.localScale.z * scaleZ);

                    // Center XZ and embed bottom slightly (-0.04m) so stones hug slopes cleanly.
                    acc = new Bounds();
                    hasAny = false;
                    for (int i = 0; i < filters.Length; i++)
                    {
                        if (filters[i] == null || filters[i].sharedMesh == null) continue;
                        Bounds mb = filters[i].sharedMesh.bounds;
                        Matrix4x4 m = w2r * filters[i].transform.localToWorldMatrix;
                        Vector3 c = mb.center, e = mb.extents;
                        for (int sx = -1; sx <= 1; sx += 2)
                            for (int sy = -1; sy <= 1; sy += 2)
                                for (int sz = -1; sz <= 1; sz += 2)
                                {
                                    Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                                    if (!hasAny) { acc = new Bounds(pt, Vector3.zero); hasAny = true; }
                                    else acc.Encapsulate(pt);
                                }
                    }
                    inst.transform.localPosition = new Vector3(-acc.center.x, -acc.min.y - 0.04f, -acc.center.z);
                }

                segPrefab = PrefabUtility.SaveAsPrefabAsset(root, segPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // Wire BOTH material and 3D segment prefab directly onto the scene's DirtRoadSystem!
        DirtRoadSystem roadSys = Object.FindAnyObjectByType<DirtRoadSystem>();
        if (roadSys != null)
        {
            Undo.RecordObject(roadSys, "Wire Ancient Stone Path onto DirtRoadSystem");
            roadSys.customStoneRoadMaterial = mat;
            roadSys.customStoneRoadSegmentPrefab = segPrefab;
            EditorUtility.SetDirty(roadSys);
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }
        Debug.Log($"[TerrainSampleIntegratorTool] Built AncientStonePathSegment.prefab + M_StoneRoad_AncientPath.mat and wired onto DirtRoadSystem (found={roadSys != null}).");
    }

    private static bool ClampTextureSize(Texture2D tex, int maxSize)
    {
        if (tex == null) return false;
        string path = AssetDatabase.GetAssetPath(tex);
        if (string.IsNullOrEmpty(path)) return false;

        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return false;

        if (importer.maxTextureSize > maxSize)
        {
            importer.maxTextureSize = maxSize;
            importer.SaveAndReimport();
            return true;
        }
        return false;
    }
}
#endif
