using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds a classic Age of Empires-style tabletop map border around the Terrain:
/// 1. Vertical stratified rocky-earth skirt following the exact terrain edge heights (including river cutouts).
/// 2. Translucent deep-water end-caps at the North/South river mouths so the river reads like a sliced diorama.
/// 3. Wide matte-black void surround planes extending 400m outward below the earth skirt so the camera
///    never exposes the skybox underside at map edges.
/// </summary>
public static class MapBorderSkirtTool
{
    private const string SkirtMeshPath = "Assets/Terrain/MapEarthSkirtMesh.asset";
    private const string EarthMatPath = "Assets/Materials/M_MapEarthSkirt.mat";
    private const string VoidMatPath = "Assets/Materials/M_MapBlackVoid.mat";
    private const string WaterCapMatPath = "Assets/Materials/M_MapRiverCap.mat";

    private const float SkirtBottomY = -18f;
    private const float VoidMargin = 420f;
    private const int SamplesPerEdge = 180;

    [MenuItem("Tools/World/Build AoE Map Border & Earth Skirt")]
    public static void BuildMapBorderAndSkirt()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[MapBorderSkirtTool] No active Terrain found.");
            return;
        }

        Vector3 origin = terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        float minX = origin.x;
        float maxX = origin.x + size.x;
        float minZ = origin.z;
        float maxZ = origin.z + size.z;

        EnsureFolder("Assets/Terrain");
        EnsureFolder("Assets/Materials");

        Material earthMat = LoadOrCreateLitMat(EarthMatPath, new Color(0.07f, 0.055f, 0.045f, 1f), smoothness: 0.0f);
        earthMat.SetFloat("_Metallic", 0f);
        if (earthMat.HasProperty("_EnvironmentReflections")) earthMat.SetFloat("_EnvironmentReflections", 0f);
        if (earthMat.HasProperty("_SpecularHighlights")) earthMat.SetFloat("_SpecularHighlights", 0f);
        earthMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        earthMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(earthMat);

        Material voidMat  = LoadOrCreateUnlitMat(VoidMatPath, new Color(0.015f, 0.020f, 0.030f, 1f));
        if (voidMat.HasProperty("_Smoothness")) voidMat.SetFloat("_Smoothness", 0f);
        EditorUtility.SetDirty(voidMat);

        Material capMat   = LoadOrCreateLitMat(WaterCapMatPath, new Color(0.07f, 0.18f, 0.25f, 1f), smoothness: 0.30f);

        GameObject envGo = GameObject.Find("[Environment]") ?? new GameObject("[Environment]");
        Transform existing = envGo.transform.Find("MapBorderSkirt");
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        GameObject root = new GameObject("MapBorderSkirt");
        root.transform.SetParent(envGo.transform, false);
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        // 1. Build combined 4-sided vertical earth skirt matching exact terrain heights along every edge.
        Mesh skirtMesh = BuildFourEdgeSkirtMesh(terrain, minX, maxX, minZ, maxZ);
        Mesh savedSkirt = SaveMeshAsset(skirtMesh, SkirtMeshPath);

        GameObject skirtGo = new GameObject("EarthSkirt");
        skirtGo.transform.SetParent(root.transform, false);
        MeshFilter mf = skirtGo.AddComponent<MeshFilter>();
        mf.sharedMesh = savedSkirt;
        MeshRenderer mr = skirtGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = earthMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // 2. Build North & South river mouth cross-section water caps (so river looks cleanly sliced).
        CreateRiverMouthCap(root.transform, "RiverCap_South", minZ, capMat, facingSouth: true);
        CreateRiverMouthCap(root.transform, "RiverCap_North", maxZ, capMat, facingSouth: false);

        // 3. Build 4 wide matte-black AoE void apron planes extending 420m outward around the slab.
        float totalW = size.x + VoidMargin * 2f;
        float voidY = SkirtBottomY + 0.15f;

        CreateVoidPlane(root.transform, "Void_North", new Vector3((minX + maxX) * 0.5f, voidY, maxZ + VoidMargin * 0.5f), new Vector3(totalW, 1f, VoidMargin), voidMat);
        CreateVoidPlane(root.transform, "Void_South", new Vector3((minX + maxX) * 0.5f, voidY, minZ - VoidMargin * 0.5f), new Vector3(totalW, 1f, VoidMargin), voidMat);
        CreateVoidPlane(root.transform, "Void_West",  new Vector3(minX - VoidMargin * 0.5f, voidY, (minZ + maxZ) * 0.5f), new Vector3(VoidMargin, 1f, size.z), voidMat);
        CreateVoidPlane(root.transform, "Void_East",  new Vector3(maxX + VoidMargin * 0.5f, voidY, (minZ + maxZ) * 0.5f), new Vector3(VoidMargin, 1f, size.z), voidMat);

        // Subtle dark base beneath the entire map so zero skybox ever leaks through riverbeds or seams.
        CreateVoidPlane(root.transform, "Void_UnderBase", new Vector3((minX + maxX) * 0.5f, SkirtBottomY - 0.1f, (minZ + maxZ) * 0.5f), new Vector3(size.x + 2f, 1f, size.z + 2f), voidMat);

        // Keep Main Camera rendering the Procedural Medieval Skybox so close-up Manor Lords tilt shows the sky!
        RestoreCameraSkybox();

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[MapBorderSkirtTool] Built AoE-style Earth Skirt ({SamplesPerEdge} samples/edge, drop to Y={SkirtBottomY}) + Skybox Camera around {size.x}x{size.z}m map.");
    }

    [MenuItem("Tools/Lighting/Restore Skybox On Camera")]
    public static void RestoreCameraSkybox()
    {
        Material skyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_MedievalValleySky.mat");
        if (skyMat != null)
        {
            RenderSettings.skybox = skyMat;
        }

        Camera mainCam = Camera.main ?? Object.FindAnyObjectByType<Camera>();
        if (mainCam != null)
        {
            mainCam.clearFlags = CameraClearFlags.Skybox;
            mainCam.backgroundColor = new Color(0.54f, 0.70f, 0.86f, 1f);
            EditorUtility.SetDirty(mainCam);
        }

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }
        Debug.Log($"[MapBorderSkirtTool] Restored CameraClearFlags.Skybox on {(mainCam != null ? mainCam.name : "none")} with skybox={(RenderSettings.skybox != null ? RenderSettings.skybox.name : "null")}.");
    }

    private static Mesh BuildFourEdgeSkirtMesh(Terrain terrain, float minX, float maxX, float minZ, float maxZ)
    {
        List<Vector3> verts = new List<Vector3>(SamplesPerEdge * 8 + 16);
        List<Vector3> norms = new List<Vector3>(SamplesPerEdge * 8 + 16);
        List<Vector2> uvs   = new List<Vector2>(SamplesPerEdge * 8 + 16);
        List<int> tris      = new List<int>(SamplesPerEdge * 24);

        // South edge (Z = minZ, X: minX -> maxX, outward normal -Z)
        AddEdgeStrip(terrain, new Vector3(minX, 0f, minZ), new Vector3(maxX, 0f, minZ), Vector3.back, verts, norms, uvs, tris);
        // East edge (X = maxX, Z: minZ -> maxZ, outward normal +X)
        AddEdgeStrip(terrain, new Vector3(maxX, 0f, minZ), new Vector3(maxX, 0f, maxZ), Vector3.right, verts, norms, uvs, tris);
        // North edge (Z = maxZ, X: maxX -> minX, outward normal +Z)
        AddEdgeStrip(terrain, new Vector3(maxX, 0f, maxZ), new Vector3(minX, 0f, maxZ), Vector3.forward, verts, norms, uvs, tris);
        // West edge (X = minX, Z: maxZ -> minZ, outward normal -X)
        AddEdgeStrip(terrain, new Vector3(minX, 0f, maxZ), new Vector3(minX, 0f, minZ), Vector3.left, verts, norms, uvs, tris);

        Mesh m = new Mesh { name = "MapEarthSkirtMesh" };
        m.SetVertices(verts);
        m.SetNormals(norms);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        return m;
    }

    private static void AddEdgeStrip(
        Terrain terrain,
        Vector3 startXZ,
        Vector3 endXZ,
        Vector3 outwardNormal,
        List<Vector3> verts,
        List<Vector3> norms,
        List<Vector2> uvs,
        List<int> tris)
    {
        int baseIdx = verts.Count;
        float edgeLen = Vector3.Distance(startXZ, endXZ);

        for (int i = 0; i <= SamplesPerEdge; i++)
        {
            float t = (float)i / SamplesPerEdge;
            Vector3 p = Vector3.Lerp(startXZ, endXZ, t);
            float topY = terrain.SampleHeight(p) + terrain.transform.position.y + 0.04f;

            verts.Add(new Vector3(p.x, topY, p.z));
            verts.Add(new Vector3(p.x, SkirtBottomY, p.z));

            norms.Add(outwardNormal);
            norms.Add(outwardNormal);

            float u = (t * edgeLen) * 0.05f;
            uvs.Add(new Vector2(u, 1f));
            uvs.Add(new Vector2(u, 0f));

            if (i < SamplesPerEdge)
            {
                int a = baseIdx + i * 2;
                int b = a + 1;
                int c = a + 2;
                int d = a + 3;
                // Outward-facing quad (CW from outside looking in).
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }
    }

    private static void CreateRiverMouthCap(Transform parent, string capName, float edgeZ, Material mat, bool facingSouth)
    {
        float cx = TerrainUtility.GetRiverCenterX(edgeZ);
        float topY = TerrainUtility.WaterSurfaceY;
        float bottomY = -2.1f;
        float h = Mathf.Max(0.2f, topY - bottomY);

        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Quad);
        cap.name = capName;
        cap.transform.SetParent(parent, false);
        cap.transform.position = new Vector3(cx, bottomY + h * 0.5f, edgeZ + (facingSouth ? -0.04f : 0.04f));
        cap.transform.rotation = Quaternion.Euler(0f, facingSouth ? 0f : 180f, 0f);
        cap.transform.localScale = new Vector3(11.5f, h, 1f);

        Object.DestroyImmediate(cap.GetComponent<Collider>());
        Renderer r = cap.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    private static void CreateVoidPlane(Transform parent, string name, Vector3 pos, Vector3 scaleXZ, Material mat)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = name;
        quad.transform.SetParent(parent, false);
        quad.transform.position = pos;
        quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        quad.transform.localScale = new Vector3(scaleXZ.x, scaleXZ.z, 1f);

        Object.DestroyImmediate(quad.GetComponent<Collider>());
        Renderer r = quad.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    private static Mesh SaveMeshAsset(Mesh mesh, string path)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            existing.Clear();
            existing.name = mesh.name;
            existing.vertices = mesh.vertices;
            existing.normals = mesh.normals;
            existing.uv = mesh.uv;
            existing.triangles = mesh.triangles;
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static Material LoadOrCreateLitMat(string path, Color color, float smoothness)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(s);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = s;
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material LoadOrCreateUnlitMat(string path, Color color)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(s);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = s;
        }
        mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
