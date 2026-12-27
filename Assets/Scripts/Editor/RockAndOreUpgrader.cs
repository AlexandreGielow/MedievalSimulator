using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Generates high-detail sculpted procedural rock & metallic iron ore crystal meshes
/// (subdivided icospheres with 3D ridged-fractal displacement, geological fracture planes,
/// grounded bases, UVs, and tangents for 4K URP normal mapping) and upgrades all Stone
/// and Iron HarvestableNode clusters in the active scene without altering SaveableEntity IDs.
/// </summary>
public static class RockAndOreUpgrader
{
    private const string MeshFolder = "Assets/Meshes/Resources";
    private const string MatFolder = "Assets/Materials/Resources";
    private const string RockDiffPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_diff_4k.jpg";
    private const string RockNormPath = "Assets/Textures/rocky_terrain_03_4k.blend/textures/rocky_terrain_03_nor_gl_4k.exr";

    [MenuItem("Tools/MedievalSimulator/Upgrade Stone & Iron Node Polygons")]
    public static void UpgradeAllRockAndIronNodes()
    {
        EnsureFolder("Assets/Meshes");
        EnsureFolder(MeshFolder);
        EnsureFolder("Assets/Materials");
        EnsureFolder(MatFolder);

        // 1. Create textured URP Lit materials with 4K stone albedo + normal map + GPU Instancing.
        Texture2D rockDiff = AssetDatabase.LoadAssetAtPath<Texture2D>(RockDiffPath);
        Texture2D rockNorm = AssetDatabase.LoadAssetAtPath<Texture2D>(RockNormPath);

        Material stoneMat = LoadOrCreateRockMat(
            $"{MatFolder}/M_SculptedStone.mat",
            new Color(0.84f, 0.83f, 0.79f),
            rockDiff, rockNorm, bumpScale: 1.15f, metallic: 0.04f, smoothness: 0.16f, tiling: 2.2f);

        Material ironHostMat = LoadOrCreateRockMat(
            $"{MatFolder}/M_SculptedIronHost.mat",
            new Color(0.32f, 0.34f, 0.38f),
            rockDiff, rockNorm, bumpScale: 1.30f, metallic: 0.22f, smoothness: 0.24f, tiling: 2.4f);

        Material ironVeinMat = LoadOrCreateRockMat(
            $"{MatFolder}/M_IronOreCrystal.mat",
            new Color(0.76f, 0.45f, 0.24f),
            null, rockNorm, bumpScale: 0.55f, metallic: 0.86f, smoothness: 0.70f, tiling: 3.0f);

        // 2. Generate reusable sculpted geological Mesh assets (subdivision 3 = 1,280 tris for main boulders,
        //    subdivision 2 = 320 tris for flanking chunks & jagged ore crystals).
        Mesh[] stoneMains =
        {
            CreateOrUpdateRockMesh($"{MeshFolder}/Mesh_StoneBoulder_A.asset", subdivisions: 3, seed: 101,
                scale: new Vector3(1.15f, 0.82f, 1.02f), ridgeStrength: 0.24f, planeCount: 7, sharpness: 1.15f),
            CreateOrUpdateRockMesh($"{MeshFolder}/Mesh_StoneBoulder_B.asset", subdivisions: 3, seed: 207,
                scale: new Vector3(1.08f, 0.90f, 1.18f), ridgeStrength: 0.27f, planeCount: 8, sharpness: 1.25f),
            CreateOrUpdateRockMesh($"{MeshFolder}/Mesh_StoneBoulder_C.asset", subdivisions: 3, seed: 319,
                scale: new Vector3(1.22f, 0.76f, 0.96f), ridgeStrength: 0.22f, planeCount: 6, sharpness: 1.10f)
        };

        Mesh[] rockChunks =
        {
            CreateOrUpdateRockMesh($"{MeshFolder}/Mesh_RockChunk_A.asset", subdivisions: 2, seed: 411,
                scale: new Vector3(0.72f, 0.56f, 0.68f), ridgeStrength: 0.26f, planeCount: 6, sharpness: 1.20f),
            CreateOrUpdateRockMesh($"{MeshFolder}/Mesh_RockChunk_B.asset", subdivisions: 2, seed: 523,
                scale: new Vector3(0.64f, 0.62f, 0.58f), ridgeStrength: 0.30f, planeCount: 7, sharpness: 1.35f)
        };

        Mesh[] ironHosts =
        {
            CreateOrUpdateRockMesh($"{MeshFolder}/Mesh_IronHost_A.asset", subdivisions: 3, seed: 617,
                scale: new Vector3(1.05f, 1.02f, 0.96f), ridgeStrength: 0.34f, planeCount: 10, sharpness: 1.65f),
            CreateOrUpdateRockMesh($"{MeshFolder}/Mesh_IronHost_B.asset", subdivisions: 3, seed: 733,
                scale: new Vector3(0.98f, 1.12f, 1.06f), ridgeStrength: 0.36f, planeCount: 11, sharpness: 1.75f)
        };

        Mesh[] ironCrystals =
        {
            CreateOrUpdateOreCrystalMesh($"{MeshFolder}/Mesh_IronCrystal_A.asset", seed: 809, radius: 0.24f, height: 0.62f),
            CreateOrUpdateOreCrystalMesh($"{MeshFolder}/Mesh_IronCrystal_B.asset", seed: 911, radius: 0.20f, height: 0.52f)
        };

        // 3. Upgrade all Stone and Iron HarvestableNodes in the active scene.
        HarvestableNode[] nodes = UnityEngine.Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include);
        int stoneUpgraded = 0;
        int ironUpgraded = 0;

        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode node = nodes[i];
            if (node == null) continue;
            if (node.resourceType != ResourceType.Stone && node.resourceType != ResourceType.Iron) continue;

            // Snap root flush to terrain so boulders sit grounded on hills.
            Vector3 pos = node.transform.position;
            pos.y = TerrainUtility.SampleHeight(pos);
            node.transform.position = pos;

            int hash = Mathf.Abs(node.name.GetHashCode());

            if (node.resourceType == ResourceType.Stone)
            {
                RebuildStoneCluster(node.gameObject, stoneMains, rockChunks, stoneMat, hash);
                stoneUpgraded++;
            }
            else
            {
                RebuildIronCluster(node.gameObject, ironHosts, rockChunks, ironCrystals, ironHostMat, ironVeinMat, hash);
                ironUpgraded++;
            }

            EditorUtility.SetDirty(node.gameObject);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[RockAndOreUpgrader] Generated sculpted geological rock & ore meshes in '{MeshFolder}' and upgraded {stoneUpgraded} Stone node(s) and {ironUpgraded} Iron node(s).");
    }

    private static void RebuildStoneCluster(GameObject root, Mesh[] mains, Mesh[] chunks, Material stoneMat, int hash)
    {
        ClearVisualChildren(root.transform);

        float baseYaw = (hash % 360);
        Mesh mainMesh = mains[hash % mains.Length];
        Mesh chunkA = chunks[hash % chunks.Length];
        Mesh chunkB = chunks[(hash + 1) % chunks.Length];

        // Primary sculpted granite boulder (sunk slightly so base hugs terrain slopes).
        AddMeshChild(root.transform, "BoulderMain", mainMesh, stoneMat,
            new Vector3(0f, 0.42f, 0f), new Vector3(0f, baseYaw, 0f), Vector3.one * 1.12f);

        // Two nestled flanking boulders.
        AddMeshChild(root.transform, "BoulderFlankA", chunkA, stoneMat,
            Quaternion.Euler(0f, baseYaw, 0f) * new Vector3(0.86f, 0.26f, 0.44f),
            new Vector3(8f, baseYaw + 54f, -6f), Vector3.one * 1.15f);

        AddMeshChild(root.transform, "BoulderFlankB", chunkB, stoneMat,
            Quaternion.Euler(0f, baseYaw, 0f) * new Vector3(-0.78f, 0.24f, -0.46f),
            new Vector3(-7f, baseYaw + 142f, 9f), Vector3.one * 1.08f);

        // Small scattered talus/rubble stones around the boulder skirt.
        AddMeshChild(root.transform, "Rubble_1", chunkB, stoneMat,
            Quaternion.Euler(0f, baseYaw, 0f) * new Vector3(0.45f, 0.10f, -0.92f),
            new Vector3(14f, baseYaw + 210f, 12f), new Vector3(0.55f, 0.42f, 0.52f));

        AddMeshChild(root.transform, "Rubble_2", chunkA, stoneMat,
            Quaternion.Euler(0f, baseYaw, 0f) * new Vector3(-0.98f, 0.09f, 0.48f),
            new Vector3(-10f, baseYaw + 288f, -14f), new Vector3(0.48f, 0.36f, 0.46f));
    }

    private static void RebuildIronCluster(
        GameObject root,
        Mesh[] hosts,
        Mesh[] chunks,
        Mesh[] crystals,
        Material hostMat,
        Material veinMat,
        int hash)
    {
        ClearVisualChildren(root.transform);

        float baseYaw = (hash % 360);
        Quaternion rotY = Quaternion.Euler(0f, baseYaw, 0f);
        Mesh hostMesh = hosts[hash % hosts.Length];
        Mesh chunkA = chunks[hash % chunks.Length];
        Mesh chunkB = chunks[(hash + 1) % chunks.Length];

        // Jagged dark ironstone host outcrop.
        AddMeshChild(root.transform, "OreHostMain", hostMesh, hostMat,
            new Vector3(0f, 0.48f, 0f), new Vector3(0f, baseYaw, 0f), Vector3.one * 1.08f);

        AddMeshChild(root.transform, "OreHostFlankA", chunkA, hostMat,
            rotY * new Vector3(0.76f, 0.28f, -0.36f),
            new Vector3(-12f, baseYaw + 72f, 14f), Vector3.one * 1.06f);

        AddMeshChild(root.transform, "OreHostFlankB", chunkB, hostMat,
            rotY * new Vector3(-0.72f, 0.26f, 0.42f),
            new Vector3(15f, baseYaw + 195f, -10f), Vector3.one * 1.04f);

        // 5 faceted gleaming metallic iron ore crystal clusters jutting out of rock fissures.
        Vector3[] veinPositions =
        {
            new Vector3( 0.28f, 0.88f,  0.34f),
            new Vector3(-0.42f, 0.76f, -0.26f),
            new Vector3( 0.54f, 0.56f, -0.18f),
            new Vector3(-0.18f, 0.96f,  0.14f),
            new Vector3( 0.10f, 0.54f,  0.64f)
        };
        Vector3[] veinEulers =
        {
            new Vector3( 26f,  18f, -22f),
            new Vector3(-30f,  68f,  28f),
            new Vector3( 22f, 140f, -38f),
            new Vector3(-14f, 220f,  16f),
            new Vector3( 42f, 310f, -18f)
        };
        float[] veinScales = { 1.15f, 1.02f, 0.95f, 1.08f, 0.88f };

        for (int v = 0; v < veinPositions.Length; v++)
        {
            Mesh crystalMesh = crystals[(hash + v) % crystals.Length];
            AddMeshChild(root.transform, $"IronVein_{v + 1}", crystalMesh, veinMat,
                rotY * veinPositions[v],
                veinEulers[v] + new Vector3(0f, baseYaw, 0f),
                Vector3.one * veinScales[v]);
        }
    }

    private static void ClearVisualChildren(Transform root)
    {
        List<GameObject> toDestroy = new List<GameObject>();
        for (int i = 0; i < root.childCount; i++)
        {
            toDestroy.Add(root.GetChild(i).gameObject);
        }
        for (int i = 0; i < toDestroy.Count; i++)
        {
            UnityEngine.Object.DestroyImmediate(toDestroy[i]);
        }
    }

    private static void AddMeshChild(
        Transform parent,
        string name,
        Mesh mesh,
        Material mat,
        Vector3 localPos,
        Vector3 localEuler,
        Vector3 localScale)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localEulerAngles = localEuler;
        go.transform.localScale = localScale;

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
    }

    // ---- Procedural Sculpted Geological Rock Mesh (Subdivided Icosphere + Ridged Noise + Fracture Planes) ----

    private static Mesh CreateOrUpdateRockMesh(
        string assetPath,
        int subdivisions,
        int seed,
        Vector3 scale,
        float ridgeStrength,
        int planeCount,
        float sharpness)
    {
        List<Vector3> verts;
        List<int> tris;
        BuildIcosphere(subdivisions, out verts, out tris);

        System.Random rng = new System.Random(seed);
        Vector3 noiseOffset = new Vector3(
            (float)rng.NextDouble() * 100f,
            (float)rng.NextDouble() * 100f,
            (float)rng.NextDouble() * 100f);

        // Generate random geological cleavage / fracture planes that chisel flat rock facets.
        Vector3[] planeNormals = new Vector3[planeCount];
        float[] planeDists = new float[planeCount];
        for (int p = 0; p < planeCount; p++)
        {
            Vector3 n = new Vector3(
                (float)(rng.NextDouble() * 2.0 - 1.0),
                (float)(rng.NextDouble() * 1.4 - 0.35),
                (float)(rng.NextDouble() * 2.0 - 1.0)).normalized;
            planeNormals[p] = n;
            planeDists[p] = 0.74f + (float)rng.NextDouble() * 0.24f;
        }

        Vector2[] uvs = new Vector2[verts.Count];

        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 dir = verts[i].normalized;

            // Multi-octave 3D ridged noise for natural rock stratification & granite crags.
            float n1 = RidgedNoise3D(dir * 1.65f + noiseOffset);
            float n2 = RidgedNoise3D(dir * 3.40f + noiseOffset * 1.7f) * 0.45f;
            float n3 = RidgedNoise3D(dir * 6.80f + noiseOffset * 2.3f) * 0.18f;
            float disp = 1.0f + ((n1 + n2 + n3) - 0.72f) * ridgeStrength * sharpness;

            Vector3 p = dir * disp;

            // Apply geological fracture plane flattening for realistic angular rock faces.
            for (int pl = 0; pl < planeCount; pl++)
            {
                float d = Vector3.Dot(p, planeNormals[pl]);
                if (d > planeDists[pl])
                {
                    p -= planeNormals[pl] * ((d - planeDists[pl]) * 0.62f);
                }
            }

            // Flatten underside slightly so boulders seat firmly into the ground.
            if (p.y < -0.35f)
            {
                p.y = Mathf.Lerp(p.y, -0.45f, 0.55f);
            }

            // Apply non-uniform boulder proportion scale.
            p = Vector3.Scale(p, scale);
            verts[i] = p;

            // Clean spherical-triplanar UV projection for 4K stone textures.
            float u = 0.5f + Mathf.Atan2(dir.z, dir.x) / (2f * Mathf.PI);
            float v = 0.5f - Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) / Mathf.PI;
            uvs[i] = new Vector2(u * 2f, v * 2f);
        }

        // Duplicate vertices per triangle only if we want ultra-crisp flat facets?
        // Actually keeping shared vertices at subdiv 3 (1,280 tris) with 4K normal map gives
        // smooth shading across curved rock shoulders AND crisp ridges along fracture planes!
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (mesh == null)
        {
            mesh = new Mesh();
            AssetDatabase.CreateAsset(mesh, assetPath);
        }
        else
        {
            mesh.Clear();
        }

        mesh.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.SetUVs(0, uvs);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    // ---- Faceted Metallic Iron Ore Crystal Cluster Mesh (Flat-Shaded Hexagonal Prism) ----

    private static Mesh CreateOrUpdateOreCrystalMesh(string assetPath, int seed, float radius, float height)
    {
        System.Random rng = new System.Random(seed);
        const int sides = 6;

        Vector3[] ringBottom = new Vector3[sides];
        Vector3[] ringTop = new Vector3[sides];
        Vector3 apex = new Vector3(
            (float)(rng.NextDouble() - 0.5) * radius * 0.35f,
            height,
            (float)(rng.NextDouble() - 0.5) * radius * 0.35f);

        for (int i = 0; i < sides; i++)
        {
            float angle = (i / (float)sides) * Mathf.PI * 2f;
            float rBot = radius * (0.85f + (float)rng.NextDouble() * 0.35f);
            float rTop = rBot * (0.68f + (float)rng.NextDouble() * 0.22f);
            float yTop = height * (0.62f + (float)rng.NextDouble() * 0.16f);

            ringBottom[i] = new Vector3(Mathf.Cos(angle) * rBot, -0.15f, Mathf.Sin(angle) * rBot);
            ringTop[i] = new Vector3(Mathf.Cos(angle) * rTop, yTop, Mathf.Sin(angle) * rTop);
        }

        // Flat-shaded vertices so metallic crystal facets catch sharp specular glints.
        List<Vector3> verts = new List<Vector3>(sides * 9);
        List<Vector2> uvs = new List<Vector2>(sides * 9);
        List<int> tris = new List<int>(sides * 9);

        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            AddFlatTri(verts, uvs, tris, ringBottom[i], ringTop[i], ringTop[next]);
            AddFlatTri(verts, uvs, tris, ringBottom[i], ringTop[next], ringBottom[next]);
            AddFlatTri(verts, uvs, tris, ringTop[i], apex, ringTop[next]);
        }

        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (mesh == null)
        {
            mesh = new Mesh();
            AssetDatabase.CreateAsset(mesh, assetPath);
        }
        else
        {
            mesh.Clear();
        }

        mesh.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.SetUVs(0, uvs);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static void AddFlatTri(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
    {
        int start = verts.Count;
        verts.Add(a);
        verts.Add(b);
        verts.Add(c);
        uvs.Add(new Vector2(0f, 0f));
        uvs.Add(new Vector2(0.5f, 1f));
        uvs.Add(new Vector2(1f, 0f));
        tris.Add(start);
        tris.Add(start + 1);
        tris.Add(start + 2);
    }

    private static void BuildIcosphere(int subdivisions, out List<Vector3> verts, out List<int> tris)
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        verts = new List<Vector3>
        {
            new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
            new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
            new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
            new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
            new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
            new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
        };

        tris = new List<int>
        {
            0,11,5,  0,5,1,  0,1,7,  0,7,10,  0,10,11,
            1,5,9,   5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4,   3,4,2,  3,2,6,  3,6,8,   3,8,9,
            4,9,5,   2,4,11, 6,2,10, 8,6,7,   9,8,1
        };

        for (int s = 0; s < subdivisions; s++)
        {
            Dictionary<long, int> midCache = new Dictionary<long, int>();
            List<int> nextTris = new List<int>(tris.Count * 4);

            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i];
                int b = tris[i + 1];
                int c = tris[i + 2];

                int ab = GetMidpointIndex(a, b, verts, midCache);
                int bc = GetMidpointIndex(b, c, verts, midCache);
                int ca = GetMidpointIndex(c, a, verts, midCache);

                nextTris.Add(a);  nextTris.Add(ab); nextTris.Add(ca);
                nextTris.Add(b);  nextTris.Add(bc); nextTris.Add(ab);
                nextTris.Add(c);  nextTris.Add(ca); nextTris.Add(bc);
                nextTris.Add(ab); nextTris.Add(bc); nextTris.Add(ca);
            }

            tris = nextTris;
        }
    }

    private static int GetMidpointIndex(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
    {
        long min = Mathf.Min(a, b);
        long max = Mathf.Max(a, b);
        long key = (min << 32) | (uint)max;
        if (cache.TryGetValue(key, out int existing))
        {
            return existing;
        }

        Vector3 mid = ((verts[a] + verts[b]) * 0.5f).normalized;
        int idx = verts.Count;
        verts.Add(mid);
        cache[key] = idx;
        return idx;
    }

    private static float RidgedNoise3D(Vector3 p)
    {
        float xy = Mathf.PerlinNoise(p.x, p.y);
        float yz = Mathf.PerlinNoise(p.y + 31.7f, p.z + 17.3f);
        float zx = Mathf.PerlinNoise(p.z + 59.1f, p.x + 11.9f);
        float avg = (xy + yz + zx) / 3f;
        return 1f - Mathf.Abs(avg * 2f - 1f);
    }

    private static Material LoadOrCreateRockMat(
        string path,
        Color tint,
        Texture2D albedo,
        Texture2D normal,
        float bumpScale,
        float metallic,
        float smoothness,
        float tiling)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", tint);
        mat.SetColor("_Color", tint);
        mat.SetTexture("_BaseMap", albedo);
        mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.EnableKeyword("_NORMALMAP");
        }
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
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
