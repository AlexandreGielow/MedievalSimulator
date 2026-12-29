#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click editor helper ([MenuItem("Tools/Units/Swap Meshy Villager Models")]) to integrate
/// imported Meshy .fbx medieval villager models:
/// - Configures FBX ModelImporter as Humanoid rig with clean scale.
/// - Clamps textures in the model's folder to <= 1024 and converts materials to URP/Lit + GPU Instancing.
/// - Swaps CharacterVisual on Villager.prefab and scene villagers while keeping root colliders,
///   NavMeshAgent, ToolAnchor, ShieldAnchor, SelectionRing, and HorseMount intact.
/// </summary>
public static class MeshyVillagerSwapTool
{
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const float TargetVillagerHeight = 1.35f;

    [MenuItem("Tools/Units/Swap Meshy Villager Models")]
    public static void SwapMeshyVillagerModels()
    {
        string[] guids = AssetDatabase.FindAssets("Meshy t:Model", new[] { "Assets" });
        if (guids == null || guids.Length == 0)
        {
            // Also check any model placed directly inside Assets/Meshy/
            if (AssetDatabase.IsValidFolder("Assets/Meshy"))
            {
                guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Meshy" });
            }
        }

        if (guids == null || guids.Length == 0)
        {
            Debug.LogWarning("[MeshyVillagerSwapTool] No Meshy .fbx models found under Assets/. Drop your Meshy FBX model(s) into Assets/Meshy/ and click this menu item again.");
            return;
        }

        string fbxPath = AssetDatabase.GUIDToAssetPath(guids[0]);
        string folder = Path.GetDirectoryName(fbxPath)?.Replace("\\", "/");
        ConfigureFbxImporter(fbxPath);
        Material meshyUrpMat = EnsureMeshyUrpMaterialAndClampTextures(folder, Path.GetFileNameWithoutExtension(fbxPath));

        GameObject meshyModel = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (meshyModel == null)
        {
            Debug.LogError($"[MeshyVillagerSwapTool] Could not load model at '{fbxPath}'.");
            return;
        }

        int swappedPrefabs = 0;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(VillagerPrefabPath);
            if (SwapCharacterVisual(root, meshyModel, meshyUrpMat))
            {
                PrefabUtility.SaveAsPrefabAsset(root, VillagerPrefabPath);
                swappedPrefabs++;
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        int swappedScene = 0;
        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            if (sceneVillagers[i] != null && SwapCharacterVisual(sceneVillagers[i].gameObject, meshyModel, meshyUrpMat))
            {
                EditorUtility.SetDirty(sceneVillagers[i].gameObject);
                swappedScene++;
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        string matInfo = meshyUrpMat != null ? meshyUrpMat.name : "embedded";
        Debug.Log($"[MeshyVillagerSwapTool] Swapped Meshy model '{meshyModel.name}' (material: {matInfo}) onto {swappedPrefabs} prefab(s) and {swappedScene} scene villager(s) while preserving all anchors & gameplay components.");
    }

    [MenuItem("Tools/Units/Flip Meshy Villager Facing 180")]
    public static void FlipMeshyVillagerFacing()
    {
        int flipped = 0;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(VillagerPrefabPath);
            Transform vis = root.transform.Find("CharacterVisual");
            if (vis != null)
            {
                vis.localRotation = Quaternion.Euler(0f, (vis.localEulerAngles.y + 180f) % 360f, 0f);
                PrefabUtility.SaveAsPrefabAsset(root, VillagerPrefabPath);
                flipped++;
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            if (sceneVillagers[i] == null) continue;
            Transform vis = sceneVillagers[i].transform.Find("CharacterVisual");
            if (vis != null)
            {
                vis.localRotation = Quaternion.Euler(0f, (vis.localEulerAngles.y + 180f) % 360f, 0f);
                EditorUtility.SetDirty(sceneVillagers[i].gameObject);
                flipped++;
            }
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[MeshyVillagerSwapTool] Flipped CharacterVisual facing 180° on {flipped} villager(s).");
    }

    private static void ConfigureFbxImporter(string fbxPath)
    {
        ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null) return;

        // Only use Humanoid if the FBX actually has rigged bones; static Meshy image-to-3D exports
        // have no skeleton and fail avatar generation when forced to Humanoid.
        GameObject loaded = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        bool hasRiggedMesh = loaded != null && loaded.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0;
        ModelImporterAnimationType desiredType = hasRiggedMesh ? ModelImporterAnimationType.Human : ModelImporterAnimationType.None;

        bool dirty = false;
        if (importer.animationType != desiredType)
        {
            importer.animationType = desiredType;
            dirty = true;
        }
        if (dirty) importer.SaveAndReimport();
    }

    private static Material EnsureMeshyUrpMaterialAndClampTextures(string folder, string modelBaseName)
    {
        if (string.IsNullOrEmpty(folder)) return null;

        Texture2D albedoTex = null;
        Texture2D normalTex = null;

        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            string lower = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
            bool isNormal = lower.Contains("_normal") || lower.EndsWith("normal");
            bool isMetallic = lower.Contains("_metallic") || lower.EndsWith("metallic");
            bool isRoughness = lower.Contains("_roughness") || lower.EndsWith("roughness");

            TextureImporter ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti != null)
            {
                bool dirty = false;
                if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
                if (ti.isReadable) { ti.isReadable = false; dirty = true; }
                if (isNormal && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                else if ((isMetallic || isRoughness) && ti.sRGBTexture)
                {
                    ti.sRGBTexture = false;
                    dirty = true;
                }
                if (dirty) ti.SaveAndReimport();
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (tex == null) continue;
            if (isNormal && normalTex == null) normalTex = tex;
            else if (!isNormal && !isMetallic && !isRoughness && albedoTex == null) albedoTex = tex;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return null;

        // Upgrade any existing .mat files in the folder too.
        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { folder });
        for (int i = 0; i < matGuids.Length; i++)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(matGuids[i]));
            if (m == null) continue;
            if (m.shader == null || !m.shader.name.Contains("Universal Render Pipeline"))
            {
                Texture tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                m.shader = urpLit;
                if (tex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }

        // Create or update a dedicated URP/Lit PBR material wired with Meshy's albedo + normal maps.
        string matPath = $"{folder}/M_MeshyVillager_URP.mat";
        Material meshyMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (meshyMat == null)
        {
            meshyMat = new Material(urpLit);
            AssetDatabase.CreateAsset(meshyMat, matPath);
        }
        else if (meshyMat.shader != urpLit)
        {
            meshyMat.shader = urpLit;
        }

        if (albedoTex != null && meshyMat.HasProperty("_BaseMap"))
        {
            meshyMat.SetTexture("_BaseMap", albedoTex);
        }
        if (meshyMat.HasProperty("_BaseColor"))
        {
            meshyMat.SetColor("_BaseColor", Color.white);
        }
        if (normalTex != null && meshyMat.HasProperty("_BumpMap"))
        {
            meshyMat.SetTexture("_BumpMap", normalTex);
            if (meshyMat.HasProperty("_BumpScale")) meshyMat.SetFloat("_BumpScale", 1.0f);
            meshyMat.EnableKeyword("_NORMALMAP");
        }
        // Matte medieval wool/leather finish (avoids glossy plastic sheen when no packed MaskMap is used).
        if (meshyMat.HasProperty("_Metallic")) meshyMat.SetFloat("_Metallic", 0.05f);
        if (meshyMat.HasProperty("_Smoothness")) meshyMat.SetFloat("_Smoothness", 0.22f);
        meshyMat.enableInstancing = true;
        EditorUtility.SetDirty(meshyMat);
        return meshyMat;
    }

    private static bool SwapCharacterVisual(GameObject villagerRoot, GameObject meshyModel, Material meshyUrpMat)
    {
        if (villagerRoot == null || meshyModel == null) return false;

        Transform oldVis = villagerRoot.transform.Find("CharacterVisual");
        if (oldVis != null) Object.DestroyImmediate(oldVis.gameObject);

        GameObject newVis = PrefabUtility.InstantiatePrefab(meshyModel, villagerRoot.transform) as GameObject;
        if (newVis == null) return false;
        newVis.name = "CharacterVisual";
        newVis.transform.localPosition = Vector3.zero;
        newVis.transform.localRotation = Quaternion.identity;
        newVis.transform.localScale = Vector3.one;

        foreach (Collider c in newVis.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        // Apply the URP/Lit PBR material to all sub-renderers so Meshy textures always render cleanly.
        Renderer[] rends = newVis.GetComponentsInChildren<Renderer>(true);
        if (meshyUrpMat != null)
        {
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                Material[] mats = rends[i].sharedMaterials;
                int count = Mathf.Max(1, mats != null ? mats.Length : 1);
                Material[] assigned = new Material[count];
                for (int m = 0; m < count; m++) assigned[m] = meshyUrpMat;
                rends[i].sharedMaterials = assigned;
            }
        }

        // Compute exact mesh bounds in newVis unscaled local space (never relies on uninitialized Renderer.bounds inside LoadPrefabContents).
        if (TryComputeLocalBounds(newVis.transform, out Bounds rawBounds))
        {
            float scale = TargetVillagerHeight / Mathf.Max(0.0001f, rawBounds.size.y);
            newVis.transform.localScale = Vector3.one * scale;

            float bootTargetLocalY = -0.96f;
            Transform ring = villagerRoot.transform.Find("SelectionRing");
            if (ring != null) bootTargetLocalY = ring.localPosition.y;

            newVis.transform.localPosition = new Vector3(
                -rawBounds.center.x * scale,
                bootTargetLocalY - rawBounds.min.y * scale,
                -rawBounds.center.z * scale
            );

            bool hasBones = newVis.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0;
            Debug.Log($"[MeshyVillagerSwapTool] '{villagerRoot.name}': rawHeight={rawBounds.size.y:F4}, scale={scale:F3}, targetHeight={TargetVillagerHeight:F2}m, rigged={hasBones}");
        }

        VillagerProceduralRig rig = villagerRoot.GetComponent<VillagerProceduralRig>();
        if (rig != null)
        {
            rig.characterVisualRoot = newVis.transform;
            EditorUtility.SetDirty(rig);
        }

        VillagerAppearance appearance = villagerRoot.GetComponent<VillagerAppearance>();
        if (appearance != null)
        {
            appearance.characterVisualRoot = newVis.transform;
            EditorUtility.SetDirty(appearance);
        }

        return true;
    }

    private static bool TryComputeLocalBounds(Transform root, out Bounds localBounds)
    {
        localBounds = default;
        bool hasAny = false;
        Matrix4x4 rootWorldToLocal = root.worldToLocalMatrix;

        MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < mfs.Length; i++)
        {
            if (mfs[i] == null || mfs[i].sharedMesh == null) continue;
            EncapsulateBounds(mfs[i].sharedMesh.bounds, rootWorldToLocal * mfs[i].transform.localToWorldMatrix, ref localBounds, ref hasAny);
        }

        SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < smrs.Length; i++)
        {
            if (smrs[i] == null || smrs[i].sharedMesh == null) continue;
            EncapsulateBounds(smrs[i].sharedMesh.bounds, rootWorldToLocal * smrs[i].transform.localToWorldMatrix, ref localBounds, ref hasAny);
        }

        return hasAny && localBounds.size.y > 0.001f;
    }

    private static void EncapsulateBounds(Bounds meshBounds, Matrix4x4 toRootLocal, ref Bounds acc, ref bool hasAny)
    {
        Vector3 min = meshBounds.min;
        Vector3 max = meshBounds.max;
        for (int xi = 0; xi < 2; xi++)
        {
            for (int yi = 0; yi < 2; yi++)
            {
                for (int zi = 0; zi < 2; zi++)
                {
                    Vector3 corner = new Vector3(
                        xi == 0 ? min.x : max.x,
                        yi == 0 ? min.y : max.y,
                        zi == 0 ? min.z : max.z
                    );
                    Vector3 localCorner = toRootLocal.MultiplyPoint3x4(corner);
                    if (!hasAny)
                    {
                        acc = new Bounds(localCorner, Vector3.zero);
                        hasAny = true;
                    }
                    else
                    {
                        acc.Encapsulate(localCorner);
                    }
                }
            }
        }
    }
}
#endif
