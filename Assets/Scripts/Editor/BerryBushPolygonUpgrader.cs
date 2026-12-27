using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Generates organic polygon meshes for wild Berry Bushes (branching woody stems,
/// faceted multi-lobe foliage canopies A/B, outer alpha-clipped leaf frond cards,
/// and a single-draw-call polygon berry cluster mesh), saves them as reusable .asset
/// meshes under Assets/Meshes/Resources/, builds BerryBush.prefab, and upgrades all
/// scene BerryBushes in place while preserving HarvestableNode, BerryBushRegrowth,
/// and SaveableEntity IDs.
/// </summary>
public static class BerryBushPolygonUpgrader
{
    private const string MeshFolder = "Assets/Meshes/Resources";
    private const string PrefabFolder = "Assets/Prefabs/World";
    private const string StemsMeshPath = "Assets/Meshes/Resources/Mesh_BerryBush_Stems.asset";
    private const string CanopyAMeshPath = "Assets/Meshes/Resources/Mesh_BerryBush_Canopy_A.asset";
    private const string CanopyBMeshPath = "Assets/Meshes/Resources/Mesh_BerryBush_Canopy_B.asset";
    private const string LeafCardsMeshPath = "Assets/Meshes/Resources/Mesh_BerryBush_LeafCards.asset";
    private const string BerryClusterMeshPath = "Assets/Meshes/Resources/Mesh_BerryCluster.asset";
    private const string BushPrefabPath = "Assets/Prefabs/World/BerryBush.prefab";

    [MenuItem("Tools/MedievalSimulator/Upgrade Berry Bushes To Polygon Meshes")]
    public static void UpgradeAllBerryBushes()
    {
        EnsureFolder(MeshFolder);
        EnsureFolder(PrefabFolder);
        EnsureFolder("Assets/Materials");

        // 1. Generate and save polygon mesh assets.
        Mesh stemsMesh = SaveOrUpdateMesh(BuildWoodyStemsMesh(), StemsMeshPath);
        Mesh canopyAMesh = SaveOrUpdateMesh(BuildBushCanopyMesh(seed: 17), CanopyAMeshPath);
        Mesh canopyBMesh = SaveOrUpdateMesh(BuildBushCanopyMesh(seed: 43), CanopyBMeshPath);
        Mesh leafCardsMesh = SaveOrUpdateMesh(BuildOuterLeafCardsMesh(seed: 29), LeafCardsMeshPath);
        Mesh berryClusterMesh = SaveOrUpdateMesh(BuildBerryClustersMesh(seed: 71), BerryClusterMeshPath);

        // 2. Resolve clean URP Lit materials (reusing European Forests bark & alpha-clipped leaves where available).
        Material barkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Realistic Tree/Source/Materials/URP/Bark/Ash_Bark.mat");
        if (barkMat == null)
        {
            barkMat = LoadOrCreateUrpMat("Assets/Materials/M_BushBark.mat", new Color(0.28f, 0.20f, 0.13f), 0.08f, 0.0f);
        }

        Material foliageMat = LoadOrCreateUrpMat("Assets/Materials/M_BerryFoliage.mat", new Color(0.15f, 0.31f, 0.13f), 0.12f, 0.0f);
        Material leafCardMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Realistic Tree/Source/Materials/URP/Leaves/Ash/Ash_Leaves_1.mat");
        if (leafCardMat == null)
        {
            leafCardMat = foliageMat;
        }

        Material berryMat = LoadOrCreateUrpMat("Assets/Materials/M_BerryRed.mat", new Color(0.74f, 0.10f, 0.15f), 0.48f, 0.05f);

        // 3. Build/update reusable BerryBush.prefab.
        BuildBerryBushPrefab(stemsMesh, canopyAMesh, leafCardsMesh, berryClusterMesh, barkMat, foliageMat, leafCardMat, berryMat);

        // 4. Upgrade every scene BerryBush in place (preserving SaveableEntity IDs & transforms).
        BerryBushRegrowth[] sceneBushes = Object.FindObjectsByType<BerryBushRegrowth>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int upgraded = 0;
        for (int i = 0; i < sceneBushes.Length; i++)
        {
            BerryBushRegrowth regrowth = sceneBushes[i];
            if (regrowth == null) continue;

            Mesh chosenCanopy = (i % 2 == 0) ? canopyAMesh : canopyBMesh;
            RebuildBushVisualChildren(
                regrowth.gameObject,
                stemsMesh,
                chosenCanopy,
                leafCardsMesh,
                berryClusterMesh,
                barkMat,
                foliageMat,
                leafCardMat,
                berryMat);

            // Slight natural scale variation while keeping footprint readable.
            float scaleVar = 0.94f + (i % 3) * 0.07f;
            regrowth.transform.localScale = new Vector3(scaleVar, scaleVar * 0.98f, scaleVar);
            EditorUtility.SetDirty(regrowth.gameObject);
            EditorUtility.SetDirty(regrowth);
            upgraded++;
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[BerryBushPolygonUpgrader] Generated 5 polygon bush mesh assets, updated BerryBush.prefab, and upgraded {upgraded} scene Berry Bush(es).");
    }

    public static void RebuildBushVisualChildren(
        GameObject root,
        Mesh stemsMesh,
        Mesh canopyMesh,
        Mesh leafCardsMesh,
        Mesh berryClusterMesh,
        Material barkMat,
        Material foliageMat,
        Material leafCardMat,
        Material berryMat)
    {
        // Clear old primitive sphere children (BushMain, BushSideA, BushSideB, Berries, or previous polygon parts).
        for (int c = root.transform.childCount - 1; c >= 0; c--)
        {
            Object.DestroyImmediate(root.transform.GetChild(c).gameObject);
        }

        CreateMeshChild(root.transform, "Stems", stemsMesh, barkMat);
        CreateMeshChild(root.transform, "Canopy", canopyMesh, foliageMat);
        CreateMeshChild(root.transform, "LeafFronds", leafCardsMesh, leafCardMat);
        GameObject berriesGo = CreateMeshChild(root.transform, "Berries", berryClusterMesh, berryMat);

        BerryBushRegrowth regrowth = root.GetComponent<BerryBushRegrowth>();
        if (regrowth != null)
        {
            regrowth.berriesRoot = berriesGo.transform;
            if (regrowth.harvestableNode == null)
            {
                regrowth.harvestableNode = root.GetComponent<HarvestableNode>();
            }
            berriesGo.SetActive(regrowth.harvestableNode == null || regrowth.harvestableNode.remainingYield > 0);
        }
    }

    private static void BuildBerryBushPrefab(
        Mesh stemsMesh,
        Mesh canopyMesh,
        Mesh leafCardsMesh,
        Mesh berryClusterMesh,
        Material barkMat,
        Material foliageMat,
        Material leafCardMat,
        Material berryMat)
    {
        GameObject root = new GameObject("BerryBush");
        try
        {
            SphereCollider col = root.AddComponent<SphereCollider>();
            col.center = new Vector3(0f, 0.58f, 0f);
            col.radius = 1.15f;

            HarvestableNode node = root.AddComponent<HarvestableNode>();
            node.resourceType = ResourceType.Food;
            node.requiredSkill = SkillType.Farming;
            node.remainingYield = 5;

            BerryBushRegrowth regrowth = root.AddComponent<BerryBushRegrowth>();
            regrowth.harvestableNode = node;
            regrowth.regrowDays = 1.5f;
            regrowth.maxYield = 5;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            RebuildBushVisualChildren(root, stemsMesh, canopyMesh, leafCardsMesh, berryClusterMesh, barkMat, foliageMat, leafCardMat, berryMat);
            PrefabUtility.SaveAsPrefabAsset(root, BushPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static GameObject CreateMeshChild(Transform parent, string name, Mesh mesh, Material mat)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        return go;
    }

    /// <summary>
    /// Builds 6 gnarled woody stems radiating from the root crown into the canopy.
    /// </summary>
    private static Mesh BuildWoodyStemsMesh()
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        Vector3[] branchTips =
        {
            new Vector3( 0.04f, 0.72f,  0.03f),
            new Vector3( 0.52f, 0.56f,  0.28f),
            new Vector3(-0.48f, 0.58f, -0.24f),
            new Vector3(-0.26f, 0.52f,  0.46f),
            new Vector3( 0.34f, 0.48f, -0.44f),
            new Vector3( 0.08f, 0.44f,  0.54f)
        };

        for (int b = 0; b < branchTips.Length; b++)
        {
            Vector3 p0 = new Vector3(branchTips[b].x * 0.14f, -0.06f, branchTips[b].z * 0.14f);
            Vector3 p1 = new Vector3(branchTips[b].x * 0.58f, branchTips[b].y * 0.55f, branchTips[b].z * 0.58f);
            Vector3 p2 = branchTips[b];
            AppendTaperedTube(verts, uvs, tris, new[] { p0, p1, p2 }, new[] { 0.085f, 0.055f, 0.025f }, sides: 6);
        }

        Mesh mesh = new Mesh { name = "Mesh_BerryBush_Stems" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Builds an organic multi-lobe low-poly faceted bush canopy from displaced icosahedra.
    /// </summary>
    private static Mesh BuildBushCanopyMesh(int seed)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        (Vector3 center, Vector3 radii)[] lobes =
        {
            (new Vector3( 0.00f, 0.64f,  0.00f), new Vector3(0.76f, 0.56f, 0.72f)),
            (new Vector3( 0.54f, 0.48f,  0.30f), new Vector3(0.54f, 0.42f, 0.50f)),
            (new Vector3(-0.52f, 0.50f, -0.25f), new Vector3(0.56f, 0.44f, 0.52f)),
            (new Vector3(-0.24f, 0.46f,  0.50f), new Vector3(0.48f, 0.38f, 0.46f)),
            (new Vector3( 0.36f, 0.44f, -0.44f), new Vector3(0.50f, 0.38f, 0.48f)),
            (new Vector3( 0.06f, 0.86f,  0.04f), new Vector3(0.46f, 0.34f, 0.44f))
        };

        for (int i = 0; i < lobes.Length; i++)
        {
            AppendFacetedLobe(verts, uvs, tris, lobes[i].center, lobes[i].radii, subdivisions: 1, seed + i * 31, noiseAmp: 0.16f);
        }

        Mesh mesh = new Mesh { name = seed == 17 ? "Mesh_BerryBush_Canopy_A" : "Mesh_BerryBush_Canopy_B" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Builds outward-facing crossed leaf frond cards around the bush silhouette so it uses
    /// URP Alpha-Clipped foliage textures and blends naturally with the forest trees.
    /// </summary>
    private static Mesh BuildOuterLeafCardsMesh(int seed)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        System.Random rng = new System.Random(seed);
        int cardCount = 26;

        for (int i = 0; i < cardCount; i++)
        {
            float goldenAngle = i * 2.3999632f;
            float t = (i + 0.5f) / cardCount;
            float elev = Mathf.Lerp(0.18f, 1.05f, t);
            float radial = Mathf.Lerp(0.88f, 0.36f, t * t) * (0.88f + (float)rng.NextDouble() * 0.24f);

            Vector3 dir = new Vector3(Mathf.Cos(goldenAngle), 0f, Mathf.Sin(goldenAngle));
            Vector3 center = new Vector3(dir.x * radial, elev, dir.z * radial);

            float width = 0.58f + (float)rng.NextDouble() * 0.24f;
            float height = 0.54f + (float)rng.NextDouble() * 0.22f;

            Quaternion rot = Quaternion.LookRotation(dir + Vector3.up * (0.25f + t * 0.55f), Vector3.up)
                             * Quaternion.Euler((float)(rng.NextDouble() * 30.0 - 15.0), (float)(rng.NextDouble() * 40.0 - 20.0), (float)(rng.NextDouble() * 40.0 - 20.0));

            AppendLeafQuad(verts, uvs, tris, center, rot, width, height);
        }

        Mesh mesh = new Mesh { name = "Mesh_BerryBush_LeafCards" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Combines 9 realistic multi-berry clusters (27 faceted polygon berries) into 1 mesh
    /// under the Berries child so BerryBushRegrowth toggles all berries in a single draw call.
    /// </summary>
    private static Mesh BuildBerryClustersMesh(int seed)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        Vector3[] clusterCenters =
        {
            new Vector3( 0.52f, 0.84f,  0.34f),
            new Vector3(-0.46f, 0.80f,  0.42f),
            new Vector3( 0.14f, 1.06f, -0.24f),
            new Vector3( 0.82f, 0.58f, -0.06f),
            new Vector3(-0.76f, 0.60f, -0.30f),
            new Vector3( 0.06f, 0.72f,  0.74f),
            new Vector3( 0.44f, 0.58f, -0.68f),
            new Vector3(-0.34f, 0.94f, -0.32f),
            new Vector3(-0.62f, 0.54f,  0.34f)
        };

        Vector3[] subOffsets =
        {
            new Vector3( 0.00f,  0.03f,  0.00f),
            new Vector3( 0.07f, -0.03f,  0.05f),
            new Vector3(-0.06f, -0.04f,  0.04f)
        };

        for (int c = 0; c < clusterCenters.Length; c++)
        {
            for (int b = 0; b < subOffsets.Length; b++)
            {
                float r = 0.068f + ((c + b) % 3) * 0.010f;
                Vector3 pos = clusterCenters[c] + subOffsets[b];
                AppendFacetedLobe(verts, uvs, tris, pos, new Vector3(r, r * 0.95f, r), subdivisions: 0, seed + c * 11 + b, noiseAmp: 0.05f);
            }
        }

        Mesh mesh = new Mesh { name = "Mesh_BerryCluster" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AppendLeafQuad(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 center, Quaternion rot, float w, float h)
    {
        int baseIdx = verts.Count;
        float hw = w * 0.5f;
        float hh = h * 0.5f;
        // Slight V-fold along center for 3D depth.
        Vector3 v0 = center + rot * new Vector3(-hw, -hh, 0.04f);
        Vector3 v1 = center + rot * new Vector3( hw, -hh, 0.04f);
        Vector3 v2 = center + rot * new Vector3( hw,  hh, -0.04f);
        Vector3 v3 = center + rot * new Vector3(-hw,  hh, -0.04f);

        verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
        uvs.Add(new Vector2(0f, 0f));
        uvs.Add(new Vector2(1f, 0f));
        uvs.Add(new Vector2(1f, 1f));
        uvs.Add(new Vector2(0f, 1f));

        tris.Add(baseIdx + 0); tris.Add(baseIdx + 2); tris.Add(baseIdx + 1);
        tris.Add(baseIdx + 0); tris.Add(baseIdx + 3); tris.Add(baseIdx + 2);
    }

    private static void AppendTaperedTube(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3[] spine, float[] radii, int sides)
    {
        int startVert = verts.Count;
        for (int s = 0; s < spine.Length; s++)
        {
            Vector3 fwd = s < spine.Length - 1 ? (spine[s + 1] - spine[s]).normalized : (spine[s] - spine[s - 1]).normalized;
            Vector3 right = Vector3.Cross(fwd, Mathf.Abs(fwd.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(right, fwd).normalized;

            for (int i = 0; i < sides; i++)
            {
                float a = (Mathf.PI * 2f / sides) * i;
                Vector3 radial = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                verts.Add(spine[s] + radial * radii[s]);
                uvs.Add(new Vector2((float)i / sides, (float)s / (spine.Length - 1)));
            }
        }

        for (int s = 0; s < spine.Length - 1; s++)
        {
            int ringA = startVert + s * sides;
            int ringB = startVert + (s + 1) * sides;
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                tris.Add(ringA + i); tris.Add(ringB + i); tris.Add(ringB + next);
                tris.Add(ringA + i); tris.Add(ringB + next); tris.Add(ringA + next);
            }
        }
    }

    private static void AppendFacetedLobe(
        List<Vector3> outVerts,
        List<Vector2> outUvs,
        List<int> outTris,
        Vector3 center,
        Vector3 radii,
        int subdivisions,
        int seed,
        float noiseAmp)
    {
        // Build icosahedron vertices & triangles.
        float phi = (1f + Mathf.Sqrt(5f)) * 0.5f;
        List<Vector3> pts = new List<Vector3>
        {
            new Vector3(-1,  phi, 0).normalized, new Vector3( 1,  phi, 0).normalized,
            new Vector3(-1, -phi, 0).normalized, new Vector3( 1, -phi, 0).normalized,
            new Vector3(0, -1,  phi).normalized, new Vector3(0,  1,  phi).normalized,
            new Vector3(0, -1, -phi).normalized, new Vector3(0,  1, -phi).normalized,
            new Vector3( phi, 0, -1).normalized, new Vector3( phi, 0,  1).normalized,
            new Vector3(-phi, 0, -1).normalized, new Vector3(-phi, 0,  1).normalized
        };

        List<int> idx = new List<int>
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
            1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
            4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
        };

        for (int sub = 0; sub < subdivisions; sub++)
        {
            Dictionary<long, int> midCache = new Dictionary<long, int>();
            List<int> nextIdx = new List<int>(idx.Count * 4);
            for (int t = 0; t < idx.Count; t += 3)
            {
                int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                int ab = GetMidpoint(a, b, pts, midCache);
                int bc = GetMidpoint(b, c, pts, midCache);
                int ca = GetMidpoint(c, a, pts, midCache);
                nextIdx.Add(a);  nextIdx.Add(ab); nextIdx.Add(ca);
                nextIdx.Add(b);  nextIdx.Add(bc); nextIdx.Add(ab);
                nextIdx.Add(c);  nextIdx.Add(ca); nextIdx.Add(bc);
                nextIdx.Add(ab); nextIdx.Add(bc); nextIdx.Add(ca);
            }
            idx = nextIdx;
        }

        // Displace points deterministically for organic faceted foliage silhouette.
        Vector3[] displaced = new Vector3[pts.Count];
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 n = pts[i];
            float hash = Mathf.Sin(n.x * 12.7f + n.y * 19.3f + n.z * 23.1f + seed * 1.7f)
                       * Mathf.Cos(n.y * 11.1f - n.z * 15.9f + seed * 0.9f);
            float factor = 1f + hash * noiseAmp;
            Vector3 p = new Vector3(n.x * radii.x * factor, n.y * radii.y * factor, n.z * radii.z * factor);
            // Flatten underside slightly so bush sits solidly on stems.
            if (p.y < -radii.y * 0.45f) p.y = -radii.y * 0.45f;
            displaced[i] = center + p;
        }

        // Emit flat-shaded (split-vertex) triangles for crisp low-poly polygon facets.
        for (int t = 0; t < idx.Count; t += 3)
        {
            int bIdx = outVerts.Count;
            Vector3 va = displaced[idx[t]];
            Vector3 vb = displaced[idx[t + 1]];
            Vector3 vc = displaced[idx[t + 2]];

            outVerts.Add(va); outVerts.Add(vb); outVerts.Add(vc);
            outUvs.Add(new Vector2(va.x * 0.5f + 0.5f, va.z * 0.5f + 0.5f));
            outUvs.Add(new Vector2(vb.x * 0.5f + 0.5f, vb.z * 0.5f + 0.5f));
            outUvs.Add(new Vector2(vc.x * 0.5f + 0.5f, vc.z * 0.5f + 0.5f));

            outTris.Add(bIdx);
            outTris.Add(bIdx + 1);
            outTris.Add(bIdx + 2);
        }
    }

    private static int GetMidpoint(int a, int b, List<Vector3> pts, Dictionary<long, int> cache)
    {
        long key = a < b ? ((long)a << 32) + b : ((long)b << 32) + a;
        if (cache.TryGetValue(key, out int existing)) return existing;
        Vector3 mid = ((pts[a] + pts[b]) * 0.5f).normalized;
        int newIndex = pts.Count;
        pts.Add(mid);
        cache[key] = newIndex;
        return newIndex;
    }

    private static Mesh SaveOrUpdateMesh(Mesh generated, string assetPath)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            existing.Clear();
            existing.SetVertices(generated.vertices);
            existing.SetUVs(0, generated.uv);
            existing.SetTriangles(generated.triangles, 0);
            existing.RecalculateNormals();
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(generated);
            return existing;
        }

        AssetDatabase.CreateAsset(generated, assetPath);
        EditorUtility.SetDirty(generated);
        return generated;
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness, float metallic)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath)) return;
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
