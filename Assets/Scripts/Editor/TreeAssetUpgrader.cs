using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Upgrades European Forests - Realistic Trees materials for Unity 7 URP compatibility
/// (converting any Built-in or broken ShaderGraph materials to URP Lit with alpha clipping
/// and GPU Instancing), then swaps Tree_1–Tree_7 placeholder visuals while preserving
/// HarvestableTree, NavMeshObstacle, Collider, and SaveableEntity.
/// </summary>
public static class TreeAssetUpgrader
{
    private const string UrpMaterialsRoot = "Assets/Realistic Tree/Source/Materials/URP";

    private static readonly string[] TreePrefabMix =
    {
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Chestnut/Chestnut 1.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Spruce/Spruce 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Ash/Ash 3.prefab",
        "Assets/Realistic Tree/Prefabs/URP/Birch/Birch 3.prefab"
    };

    private static readonly float[] TargetHeights =
    {
        9.4f,  // Tree_1: Ash 1
        10.2f, // Tree_2: Spruce 1
        8.6f,  // Tree_3: Birch 1
        9.2f,  // Tree_4: Chestnut 1
        9.8f,  // Tree_5: Spruce 3
        8.9f,  // Tree_6: Ash 3
        8.2f   // Tree_7: Birch 3
    };

    private static readonly float[] YawRotations = { 18f, 112f, 205f, 287f, 64f, 155f, 330f };

    [MenuItem("Tools/MedievalSimulator/Upgrade Forest Trees (URP + Scene Swap)")]
    public static void UpgradeAllForestTrees()
    {
        int convertedCount = AuditAndUpgradeTreeMaterials();
        int swappedCount = SwapSceneTrees();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[TreeAssetUpgrader] Complete: audited/upgraded URP materials ({convertedCount} converted to URP Lit, GPU Instancing enabled on all), swapped {swappedCount} scene trees.");
    }

    private static int AuditAndUpgradeTreeMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[TreeAssetUpgrader] Could not find 'Universal Render Pipeline/Lit' shader.");
            return 0;
        }

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { UrpMaterialsRoot });
        int converted = 0;

        for (int i = 0; i < matGuids.Length; i++)
        {
            string matPath = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                continue;
            }

            bool isLeafMat = matPath.Contains("/Leaves/") || matPath.Contains("/Falling Leaves/");
            bool isBarkMat = matPath.Contains("/Bark/");
            string shaderName = mat.shader != null ? mat.shader.name : "NULL";

            bool hasShaderError = mat.shader == null
                || shaderName == "Hidden/InternalErrorShader"
                || !mat.shader.isSupported
                || ShaderUtil.ShaderHasError(mat.shader)
                || shaderName == "Standard"
                || shaderName.StartsWith("Legacy Shaders/")
                || shaderName.StartsWith("Nature/");

            if (hasShaderError)
            {
                ConvertMaterialToUrpLit(mat, urpLit, isLeafMat, isBarkMat);
                converted++;
                Debug.Log($"[TreeAssetUpgrader] Converted '{mat.name}' from '{shaderName}' -> URP Lit (leaf={isLeafMat}, alphaClip={isLeafMat}).");
            }
            else
            {
                Debug.Log($"[TreeAssetUpgrader] Material '{mat.name}' shader '{shaderName}' is valid on URP.");
            }

            // Enable GPU Instancing on all tree materials.
            if (!mat.enableInstancing)
            {
                mat.enableInstancing = true;
            }

            EditorUtility.SetDirty(mat);
        }

        return converted;
    }

    private static void ConvertMaterialToUrpLit(Material mat, Shader urpLit, bool isLeaf, bool isBark)
    {
        Texture mainTex = FindFirstTexture(mat,
            "_BaseMap",
            "_MainTex",
            "Texture2D_bfb8accc76d9413bad4df77aa898cfaf", // Leaves_Optimized_URP
            "Texture2D_cbb76ab1a4654e3198e3497297f67f4f"  // Bark_Optimized_URP
        );

        Texture normalTex = FindFirstTexture(mat,
            "_BumpMap",
            "Texture2D_ffdb7414286146bb8d61d59a32adb117", // Leaves normal
            "Texture2D_d7aaffda7b064d9d9ffe55ff95a3957f"  // Bark normal
        );

        float alphaClip = 0.42f;
        if (mat.HasProperty("Vector1_7c4b0ab460c949e098609f36717c4248"))
        {
            alphaClip = Mathf.Clamp(mat.GetFloat("Vector1_7c4b0ab460c949e098609f36717c4248"), 0.15f, 0.65f);
        }
        else if (mat.HasProperty("_Cutoff"))
        {
            alphaClip = Mathf.Clamp(mat.GetFloat("_Cutoff"), 0.15f, 0.65f);
        }

        mat.shader = urpLit;

        if (mainTex != null)
        {
            mat.SetTexture("_BaseMap", mainTex);
            mat.SetTexture("_MainTex", mainTex);
        }

        mat.SetColor("_BaseColor", Color.white);
        mat.SetColor("_Color", Color.white);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", isLeaf ? 0.15f : 0.18f);

        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", isBark ? 1.0f : 0.6f);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            mat.DisableKeyword("_NORMALMAP");
        }

        if (isLeaf)
        {
            mat.SetFloat("_Surface", 0f); // Opaque + Alpha Clip for crisp shadows
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", alphaClip);
            mat.SetFloat("_Cull", 0f); // Double-sided foliage
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }
        else
        {
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetFloat("_Cull", 2f);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        }

        mat.enableInstancing = true;
    }

    private static Texture FindFirstTexture(Material mat, params string[] propNames)
    {
        for (int i = 0; i < propNames.Length; i++)
        {
            if (mat.HasProperty(propNames[i]))
            {
                Texture tex = mat.GetTexture(propNames[i]);
                if (tex != null)
                {
                    return tex;
                }
            }
        }

        return null;
    }

    private static int SwapSceneTrees()
    {
        int swapped = 0;

        for (int i = 0; i < 7; i++)
        {
            string treeName = $"Tree_{i + 1}";
            GameObject treeRoot = GameObject.Find(treeName);
            if (treeRoot == null)
            {
                Debug.LogWarning($"[TreeAssetUpgrader] Could not find '{treeName}' in active scene.");
                continue;
            }

            string prefabPath = TreePrefabMix[i % TreePrefabMix.Length];
            GameObject treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (treePrefab == null)
            {
                Debug.LogWarning($"[TreeAssetUpgrader] Missing tree prefab at '{prefabPath}'.");
                continue;
            }

            // Ensure root scale is (1,1,1) so normalized child visual & collider/obstacle sizes are exact.
            treeRoot.transform.localScale = Vector3.one;

            // Remove old placeholder primitives (Trunk_X, Canopy_X) or any prior Visual_* child.
            List<GameObject> toDestroy = new List<GameObject>();
            for (int c = 0; c < treeRoot.transform.childCount; c++)
            {
                toDestroy.Add(treeRoot.transform.GetChild(c).gameObject);
            }

            for (int c = 0; c < toDestroy.Count; c++)
            {
                Object.DestroyImmediate(toDestroy[c]);
            }

            // Instantiate imported URP tree prefab as child of Tree_X.
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, treeRoot.transform);
            visual.name = $"Visual_{treePrefab.name}";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(0f, YawRotations[i % YawRotations.Length], 0f);
            visual.transform.localScale = Vector3.one;

            // Strip any child colliders so root CapsuleCollider handles right-click selection cleanly.
            foreach (Collider childCol in visual.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(childCol);
            }

            // Measure full visual bounds (prefer LOD0 renderers so LODGroup scaling is exact).
            Bounds visualBounds = ComputeVisualBounds(visual);
            float rawHeight = Mathf.Max(0.5f, visualBounds.size.y);
            float targetHeight = TargetHeights[i % TargetHeights.Length];
            float scaleFactor = targetHeight / rawHeight;

            visual.transform.localScale = Vector3.one * scaleFactor;

            // Ground the tree flush at y = 0 in Tree_X local space.
            Bounds scaledBounds = ComputeVisualBounds(visual);
            float bottomWorldY = scaledBounds.min.y;
            float rootWorldY = treeRoot.transform.position.y;
            float yOffset = rootWorldY - bottomWorldY;
            visual.transform.localPosition = new Vector3(0f, yOffset, 0f);

            // Measure lower trunk radius (between 0.2m and 2.2m above ground) for crisp NavMeshObstacle fitting.
            float trunkRadius = EstimateLowerTrunkRadius(visual, treeRoot.transform.position, 0.15f, 2.2f);
            float obstacleRadius = Mathf.Clamp(trunkRadius + 0.06f, 0.35f, 0.68f);
            float colliderRadius = Mathf.Clamp(trunkRadius + 0.22f, 0.55f, 0.90f);
            float colliderHeight = Mathf.Clamp(targetHeight * 0.78f, 4.5f, 9.0f);

            NavMeshObstacle obs = treeRoot.GetComponent<NavMeshObstacle>();
            if (obs == null)
            {
                obs = treeRoot.AddComponent<NavMeshObstacle>();
            }

            obs.shape = NavMeshObstacleShape.Capsule;
            obs.radius = obstacleRadius;
            obs.height = 3.6f;
            obs.center = new Vector3(0f, 1.8f, 0f);
            obs.carving = true;
            obs.enabled = true;

            CapsuleCollider cap = treeRoot.GetComponent<CapsuleCollider>();
            if (cap == null)
            {
                cap = treeRoot.AddComponent<CapsuleCollider>();
            }

            cap.radius = colliderRadius;
            cap.height = colliderHeight;
            cap.center = new Vector3(0f, colliderHeight * 0.5f, 0f);
            cap.enabled = true;

            // Verify LODGroup is present and enabled.
            LODGroup lodGroup = visual.GetComponentInChildren<LODGroup>(true);
            int lodCount = 0;
            if (lodGroup != null)
            {
                lodGroup.enabled = true;
                lodCount = lodGroup.lodCount;
            }

            EditorUtility.SetDirty(treeRoot);
            swapped++;

            Debug.Log($"[TreeAssetUpgrader] {treeName} -> '{treePrefab.name}' | rawH={rawHeight:F2}m -> {targetHeight:F1}m (scale={scaleFactor:F2}) | trunkR={trunkRadius:F2}m | obsR={obstacleRadius:F2}m | LODs={lodCount}");
        }

        return swapped;
    }

    private static Bounds ComputeVisualBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool hasBounds = false;
        Bounds combined = new Bounds(root.transform.position, Vector3.zero);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r is ParticleSystemRenderer)
            {
                continue;
            }

            // Prefer LOD0 meshes when calculating visual height so lower LODs don't skew bounds.
            if (r.name.Contains("_LOD1") || r.name.Contains("_LOD2") || r.name.Contains("_LOD3"))
            {
                continue;
            }

            if (!hasBounds)
            {
                combined = r.bounds;
                hasBounds = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }

        if (!hasBounds && renderers.Length > 0)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] is ParticleSystemRenderer) continue;
                if (!hasBounds) { combined = renderers[i].bounds; hasBounds = true; }
                else { combined.Encapsulate(renderers[i].bounds); }
            }
        }

        return combined;
    }

    private static float EstimateLowerTrunkRadius(GameObject visual, Vector3 treeWorldOrigin, float minY, float maxY)
    {
        MeshFilter[] filters = visual.GetComponentsInChildren<MeshFilter>(false);
        float maxDistSq = 0f;
        int sampleCount = 0;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf.sharedMesh == null)
            {
                continue;
            }

            string lowerName = mf.name.ToLowerInvariant();
            if (lowerName.Contains("leaf") || lowerName.Contains("leaves") ||
                lowerName.Contains("_lod1") || lowerName.Contains("_lod2") || lowerName.Contains("_lod3"))
            {
                continue;
            }

            Vector3[] verts = mf.sharedMesh.vertices;
            Matrix4x4 l2w = mf.transform.localToWorldMatrix;

            for (int v = 0; v < verts.Length; v++)
            {
                Vector3 wp = l2w.MultiplyPoint3x4(verts[v]);
                float relY = wp.y - treeWorldOrigin.y;
                if (relY < minY || relY > maxY)
                {
                    continue;
                }

                float dx = wp.x - treeWorldOrigin.x;
                float dz = wp.z - treeWorldOrigin.z;
                float distSq = dx * dx + dz * dz;
                if (distSq > maxDistSq)
                {
                    maxDistSq = distSq;
                }

                sampleCount++;
            }
        }

        if (sampleCount == 0 || maxDistSq <= 0.0001f)
        {
            return 0.42f;
        }

        return Mathf.Sqrt(maxDistSq);
    }
}
