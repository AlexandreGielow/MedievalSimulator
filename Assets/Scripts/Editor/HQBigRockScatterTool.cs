#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-click, idempotent Editor tool ([MenuItem("Tools/World/Scatter HQ Big Rocks (Springs & Map)")])
/// for NOT_Lonely's "HQ Big Rock" pack:
/// 1. Auto-locates the HQ Big Rock prefab/FBX anywhere under Assets/ and upgrades its material(s) to
///    URP/Lit + GPU Instancing (clamped <= 1024px, matte stone smoothness 0.18).
/// 2. Places rocky spring grottos (random sizes & rotations) at the start of all 3 small tributary rivers
///    (WestCreek, EastCreek, SouthwestBrook) so water emerges naturally from boulders.
/// 3. Scatters random-sized & random-rotated boulders along riverbanks, pond shores, and elevated highland
///    ridges across the 480x480m valley (sunk cleanly into terrain, excluding camps, roads & buildings).
/// 4. Rebakes NavMeshSurface cleanly.
/// </summary>
public static class HQBigRockScatterTool
{
    private const string GroupName = "HQBigRocks";
    private static readonly Vector2 Player1CampXZ = new Vector2(-130f, -126f);
    private static readonly Vector2 Player2CampXZ = new Vector2(130f, 126f);

    [MenuItem("Tools/World/Scatter HQ Big Rocks (Springs & Map)")]
    public static void ScatterHQBigRocks()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[HQBigRockScatterTool] No active Terrain found.");
            return;
        }

        List<GameObject> rockAssets = FindHQBigRockAssets(out string foundFolder);
        if (rockAssets.Count == 0)
        {
            Debug.LogError("[HQBigRockScatterTool] Could not find 'HQ Big Rock' prefab/mesh in Assets/. Click 'Import 1.0 to project' in Package Manager first!");
            return;
        }

        int matsConverted = UpgradeRockMaterialsToUrp(foundFolder);

        GameObject envGo = GameObject.Find("[Environment]") ?? new GameObject("[Environment]");
        Transform existing = envGo.transform.Find(GroupName);
        if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);

        GameObject rootGroup = new GameObject(GroupName);
        Undo.RegisterCreatedObjectUndo(rootGroup, "Scatter HQ Big Rocks");
        rootGroup.transform.SetParent(envGo.transform, false);

        // Pre-measure base mesh height/radius so our target world sizes (0.8m..4.2m) stay accurate regardless of FBX scale!
        float baseSpan = EstimateAssetSpan(rockAssets[0]);
        float normScale = 2.0f / Mathf.Max(0.25f, baseSpan);

        System.Random rng = new System.Random(7331);
        int springRocks = PlaceTributarySpringRocks(rootGroup.transform, terrain, rockAssets, normScale, rng);
        int creekBedRocks = ScatterTributaryBedRocks(rootGroup.transform, terrain, rockAssets, normScale, rng);
        int mapRocks = ScatterValleyAndRiverbankRocks(rootGroup.transform, terrain, rockAssets, normScale, rng);

        // Rebake NavMesh so units navigate cleanly around larger highland/bank boulders.
        int rebaked = 0;
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>();
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null && surfaces[i].isActiveAndEnabled)
            {
                surfaces[i].BuildNavMesh();
                EditorUtility.SetDirty(surfaces[i]);
                rebaked++;
            }
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log(
            $"[HQBigRockScatterTool] Placed {springRocks} spring boulders + {creekBedRocks} small-river bed/bank rocks + {mapRocks} main-river/highland boulders " +
            $"(URP mats upgraded={matsConverted}, NavMesh rebaked={rebaked}). Press Ctrl+S to save SampleScene.unity.");
    }

    private static int PlaceTributarySpringRocks(
        Transform parent,
        Terrain terrain,
        List<GameObject> rockAssets,
        float normScale,
        System.Random rng)
    {
        int placed = 0;
        TerrainUtility.TributaryDef[] tribs = TerrainUtility.Tributaries;
        Vector3 origin = terrain.transform.position;

        for (int i = 0; i < tribs.Length; i++)
        {
            TerrainUtility.TributaryDef trib = tribs[i];
            GameObject springGroup = new GameObject("SpringRocks_" + trib.Name);
            springGroup.transform.SetParent(parent, false);

            Vector2 src = TerrainUtility.EvaluateTributaryXZ(trib, 0f);
            Vector2 ahead = TerrainUtility.EvaluateTributaryXZ(trib, 0.04f);
            Vector2 fwd = (ahead - src).normalized;
            Vector2 right = new Vector2(fwd.y, -fwd.x);

            // Dense, overlapping rocky grotto (24 boulders per spring) completely hiding the rectangular water start!
            // (forwardOffset, rightOffset, minSizeM, maxSizeM, sinkFrac)
            (float f, float r, float sMin, float sMax, float sink)[] slots =
            {
                // Massive overlapping headwall boulders directly over the rectangular water start (f = -1.5..+1.5)
                ( 0.0f,  0.0f, 4.8f, 6.2f, 0.36f),
                (-1.2f, -1.6f, 4.2f, 5.5f, 0.34f),
                (-1.1f,  1.7f, 4.2f, 5.5f, 0.34f),
                (-2.8f,  0.1f, 4.6f, 5.8f, 0.36f),
                ( 1.2f, -1.4f, 3.2f, 4.4f, 0.34f),
                ( 1.3f,  1.5f, 3.2f, 4.4f, 0.34f),
                // Mid-layer gorge boulders framing the canyon walls tightly
                (-2.6f, -3.2f, 3.4f, 4.6f, 0.32f),
                (-2.5f,  3.3f, 3.4f, 4.6f, 0.32f),
                ( 0.6f, -3.1f, 3.0f, 4.2f, 0.30f),
                ( 0.8f,  3.2f, 3.0f, 4.2f, 0.30f),
                ( 2.8f, -2.6f, 2.5f, 3.6f, 0.30f),
                ( 2.9f,  2.7f, 2.5f, 3.6f, 0.30f),
                ( 4.6f, -2.8f, 2.0f, 3.1f, 0.28f),
                ( 4.8f,  2.9f, 2.0f, 3.1f, 0.28f),
                ( 6.8f, -2.6f, 1.8f, 2.8f, 0.28f),
                ( 7.0f,  2.7f, 1.8f, 2.8f, 0.28f),
                // Smaller cascading stream stones right at the water emergence & shallow bed
                ( 1.8f, -0.4f, 1.5f, 2.3f, 0.36f),
                ( 2.2f,  0.7f, 1.4f, 2.1f, 0.36f),
                ( 3.6f, -1.2f, 1.4f, 2.2f, 0.34f),
                ( 3.9f,  1.3f, 1.4f, 2.2f, 0.34f),
                ( 5.8f, -1.5f, 1.3f, 2.0f, 0.34f),
                ( 6.1f,  1.6f, 1.3f, 2.0f, 0.34f),
                (-4.2f, -1.8f, 3.2f, 4.4f, 0.34f),
                (-4.1f,  1.9f, 3.2f, 4.4f, 0.34f)
            };

            for (int k = 0; k < slots.Length; k++)
            {
                var slot = slots[k];
                float jf = ((float)rng.NextDouble() - 0.5f) * 0.55f;
                float jr = ((float)rng.NextDouble() - 0.5f) * 0.55f;
                Vector2 xz = src + fwd * (slot.f + jf) + right * (slot.r + jr);

                float groundY = terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + origin.y;
                float targetSize = Mathf.Lerp(slot.sMin, slot.sMax, (float)rng.NextDouble());
                float y = Mathf.Max(groundY, TerrainUtility.WaterSurfaceY - 0.15f) - targetSize * slot.sink;

                SpawnRockInstance(springGroup.transform, $"SpringRock_{k + 1:00}", rockAssets[rng.Next(rockAssets.Count)],
                    new Vector3(xz.x, y, xz.y), targetSize * 0.5f * normScale, rng, fullRandomRotation: true, stripCollider: true);
                placed++;
            }
        }

        return placed;
    }

    /// <summary>
    /// Lines all 3 small crossable tributary river beds and banks with dense clusters of weathered rocks
    /// (colliders stripped on shallow bed stones so units continue wading freely across!).
    /// </summary>
    private static int ScatterTributaryBedRocks(
        Transform parent,
        Terrain terrain,
        List<GameObject> rockAssets,
        float normScale,
        System.Random rng)
    {
        GameObject creekGroup = new GameObject("SmallRiverBedRocks");
        creekGroup.transform.SetParent(parent, false);

        Vector3 origin = terrain.transform.position;
        TerrainUtility.TributaryDef[] tribs = TerrainUtility.Tributaries;
        int placed = 0;

        for (int i = 0; i < tribs.Length; i++)
        {
            TerrainUtility.TributaryDef trib = tribs[i];
            const int samplesPerCreek = 48;

            for (int s = 2; s < samplesPerCreek; s++)
            {
                float t = (float)s / samplesPerCreek;
                Vector2 pt = TerrainUtility.EvaluateTributaryXZ(trib, t);
                Vector2 ahead = TerrainUtility.EvaluateTributaryXZ(trib, Mathf.Min(1f, t + 0.02f));
                Vector2 fwd = (ahead - pt).normalized;
                Vector2 right = new Vector2(fwd.y, -fwd.x);
                float halfW = Mathf.Lerp(trib.SourceHalfWidth, trib.MouthHalfWidth, t);

                // Place 1-2 bank rocks + occasional shallow stepping stone per segment
                for (int sideIdx = -1; sideIdx <= 1; sideIdx += 2)
                {
                    if (rng.NextDouble() > 0.72) continue;

                    float bankDist = halfW + Mathf.Lerp(-0.35f, 1.85f, (float)rng.NextDouble());
                    Vector2 xz = pt + right * (sideIdx * bankDist) + fwd * (((float)rng.NextDouble() - 0.5f) * 1.4f);

                    if (TerrainUtility.SampleLayerWeight(new Vector3(xz.x, 0f, xz.y), 3) > 0.12f) continue;

                    float groundY = terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + origin.y;
                    float targetSize = Mathf.Lerp(0.95f, 2.55f, (float)rng.NextDouble());
                    float y = groundY - targetSize * 0.32f;

                    SpawnRockInstance(creekGroup.transform, $"CreekRock_{placed + 1:000}", rockAssets[rng.Next(rockAssets.Count)],
                        new Vector3(xz.x, y, xz.y), targetSize * 0.5f * normScale, rng, fullRandomRotation: true, stripCollider: true);
                    placed++;
                }

                // Occasional low flat-ish stepping stone right in the shallow creek bed
                if (rng.NextDouble() < 0.28)
                {
                    Vector2 xz = pt + right * (((float)rng.NextDouble() - 0.5f) * halfW * 1.1f);
                    float groundY = terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + origin.y;
                    float targetSize = Mathf.Lerp(0.85f, 1.75f, (float)rng.NextDouble());
                    float y = Mathf.Max(groundY, TerrainUtility.WaterSurfaceY - 0.38f) - targetSize * 0.28f;

                    SpawnRockInstance(creekGroup.transform, $"CreekBedStone_{placed + 1:000}", rockAssets[rng.Next(rockAssets.Count)],
                        new Vector3(xz.x, y, xz.y), targetSize * 0.5f * normScale, rng, fullRandomRotation: true, stripCollider: true);
                    placed++;
                }
            }
        }

        return placed;
    }

    private static int ScatterValleyAndRiverbankRocks(
        Transform parent,
        Terrain terrain,
        List<GameObject> rockAssets,
        float normScale,
        System.Random rng)
    {
        GameObject mapGroup = new GameObject("ValleyAndRiverbankRocks");
        mapGroup.transform.SetParent(parent, false);

        TerrainData td = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;
        float halfX = size.x * 0.5f - 14f;
        float halfZ = size.z * 0.5f - 14f;

        List<Vector2> blocked = CollectBlockedPositions();
        List<Vector2> placedXZ = new List<Vector2>();

        int riverbankPlaced = 0;
        int highlandPlaced = 0;
        const int targetRiverbank = 165;
        const int targetHighland = 85;

        // 1. Dense main river bed edges & bank boulders (hugging the 480m meandering river!)
        for (int attempt = 0; attempt < 2600 && riverbankPlaced < targetRiverbank; attempt++)
        {
            float wz = Mathf.Lerp(-halfZ, halfZ, (float)rng.NextDouble());
            float riverX = TerrainUtility.GetRiverCenterX(wz);
            float side = rng.NextDouble() < 0.5 ? -1f : 1f;
            float offset = Mathf.Lerp(4.2f, 9.8f, (float)rng.NextDouble());
            float wx = riverX + side * offset;

            Vector2 pt = new Vector2(wx, wz);
            if (!IsSpotValid(pt, terrain, blocked, placedXZ, minRockSpacing: 3.4f)) continue;

            float groundY = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + origin.y;
            if (groundY < TerrainUtility.WaterSurfaceY - 0.65f) continue;

            float targetSize = Mathf.Lerp(1.1f, 3.6f, (float)rng.NextDouble());
            float y = groundY - targetSize * 0.30f;

            SpawnRockInstance(mapGroup.transform, $"RiverbankRock_{riverbankPlaced + 1:000}", rockAssets[rng.Next(rockAssets.Count)],
                new Vector3(wx, y, wz), targetSize * 0.5f * normScale, rng, fullRandomRotation: true, stripCollider: targetSize < 2.2f);
            placedXZ.Add(pt);
            riverbankPlaced++;
        }

        // 2. Elevated highlands, ridges, slopes & outer valley outcrops
        for (int attempt = 0; attempt < 2000 && highlandPlaced < targetHighland; attempt++)
        {
            float wx = Mathf.Lerp(-halfX, halfX, (float)rng.NextDouble());
            float wz = Mathf.Lerp(-halfZ, halfZ, (float)rng.NextDouble());
            Vector2 pt = new Vector2(wx, wz);

            float groundY = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + origin.y;
            float nx = Mathf.Clamp01((wx - origin.x) / size.x);
            float nz = Mathf.Clamp01((wz - origin.z) / size.z);
            float slope = td.GetSteepness(nx, nz);

            // Favor hills, plateaus, and sloped ridges (skip flat central buildable meadows mostly).
            if (groundY < 2.2f && slope < 10f && rng.NextDouble() < 0.85) continue;
            if (groundY < TerrainUtility.WaterSurfaceY + 0.40f) continue;

            if (!IsSpotValid(pt, terrain, blocked, placedXZ, minRockSpacing: 8.0f)) continue;

            float targetSize = Mathf.Lerp(2.0f, 5.4f, (float)rng.NextDouble());
            float y = groundY - targetSize * 0.32f;

            SpawnRockInstance(mapGroup.transform, $"HighlandRock_{highlandPlaced + 1:00}", rockAssets[rng.Next(rockAssets.Count)],
                new Vector3(wx, y, wz), targetSize * 0.5f * normScale, rng, fullRandomRotation: true, stripCollider: false);
            placedXZ.Add(pt);
            highlandPlaced++;
        }

        return riverbankPlaced + highlandPlaced;
    }

    private static void SpawnRockInstance(
        Transform parent,
        string rockName,
        GameObject asset,
        Vector3 worldPos,
        float baseScale,
        System.Random rng,
        bool fullRandomRotation,
        bool stripCollider = false)
    {
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        if (inst == null) inst = Object.Instantiate(asset, parent);

        inst.name = rockName;
        inst.transform.position = worldPos;

        float yaw = (float)rng.NextDouble() * 360f;
        float pitch = fullRandomRotation ? ((float)rng.NextDouble() - 0.5f) * 38f : 0f;
        float roll = fullRandomRotation ? ((float)rng.NextDouble() - 0.5f) * 38f : 0f;
        inst.transform.rotation = Quaternion.Euler(pitch, yaw, roll);

        // Organic non-uniform rock proportions so no two boulders look identical.
        float sx = baseScale * Mathf.Lerp(0.82f, 1.25f, (float)rng.NextDouble());
        float sy = baseScale * Mathf.Lerp(0.72f, 1.18f, (float)rng.NextDouble());
        float sz = baseScale * Mathf.Lerp(0.82f, 1.25f, (float)rng.NextDouble());
        inst.transform.localScale = new Vector3(sx, sy, sz);

        if (stripCollider)
        {
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }
        }

        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
        }

        EditorUtility.SetDirty(inst);
    }

    private static bool IsSpotValid(Vector2 pt, Terrain terrain, List<Vector2> blocked, List<Vector2> placed, float minRockSpacing)
    {
        if (Vector2.Distance(pt, Player1CampXZ) < 36f) return false;
        if (Vector2.Distance(pt, Player2CampXZ) < 36f) return false;

        // Keep clear of Layer 3 Dirt Roads
        if (TerrainUtility.SampleLayerWeight(new Vector3(pt.x, 0f, pt.y), 3) > 0.10f) return false;

        // Keep clear of ponds & small tributary waterways
        if (TerrainUtility.GetSignedDistanceToNearestPond(pt.x, pt.y, out _) < 2.2f) return false;
        float tribDist = TerrainUtility.GetNearestTributaryDistance(pt.x, pt.y, out float tribHalfW, out _);
        if (tribDist < tribHalfW + 1.5f) return false;

        for (int i = 0; i < blocked.Count; i++)
        {
            if ((blocked[i] - pt).sqrMagnitude < 49f) return false; // 7m clearance from buildings & nodes
        }

        float rSq = minRockSpacing * minRockSpacing;
        for (int i = 0; i < placed.Count; i++)
        {
            if ((placed[i] - pt).sqrMagnitude < rSq) return false;
        }

        return true;
    }

    private static List<Vector2> CollectBlockedPositions()
    {
        List<Vector2> list = new List<Vector2>();
        foreach (LandmarkInfo lm in Object.FindObjectsByType<LandmarkInfo>())
        {
            if (lm != null) list.Add(new Vector2(lm.transform.position.x, lm.transform.position.z));
        }
        foreach (HarvestableNode n in Object.FindObjectsByType<HarvestableNode>())
        {
            if (n != null && n.resourceType != ResourceType.Wood)
            {
                list.Add(new Vector2(n.transform.position.x, n.transform.position.z));
            }
        }
        return list;
    }

    private static List<GameObject> FindHQBigRockAssets(out string foundFolder)
    {
        foundFolder = string.Empty;
        List<GameObject> results = new List<GameObject>();

        // Prefer prefabs first, then FBX models matching NOT_Lonely / HQ Big Rock / BigRock.
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab");
        for (int i = 0; i < prefabGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
            string low = p.ToLowerInvariant();
            if (low.Contains("not_lonely") || low.Contains("hq big rock") || low.Contains("bigrock") || low.Contains("big_rock"))
            {
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go != null && go.GetComponentInChildren<MeshFilter>(true) != null)
                {
                    results.Add(go);
                    if (string.IsNullOrEmpty(foundFolder)) foundFolder = System.IO.Path.GetDirectoryName(p).Replace('\\', '/');
                }
            }
        }

        if (results.Count > 0) return results;

        string[] modelGuids = AssetDatabase.FindAssets("t:Model");
        for (int i = 0; i < modelGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
            string low = p.ToLowerInvariant();
            if (low.Contains("not_lonely") || low.Contains("hq big rock") || low.Contains("bigrock") || low.Contains("big_rock"))
            {
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go != null && go.GetComponentInChildren<MeshFilter>(true) != null)
                {
                    results.Add(go);
                    if (string.IsNullOrEmpty(foundFolder)) foundFolder = System.IO.Path.GetDirectoryName(p).Replace('\\', '/');
                }
            }
        }

        return results;
    }

    private static int UpgradeRockMaterialsToUrp(string folder)
    {
        if (string.IsNullOrEmpty(folder)) return 0;
        // Walk up one parent folder if inside Prefabs/Models so we catch Materials/ too.
        string searchRoot = folder;
        int lastSlash = folder.LastIndexOf('/');
        if (lastSlash > "Assets".Length)
        {
            string parent = folder.Substring(0, lastSlash);
            if (parent.ToLowerInvariant().Contains("rock") || parent.ToLowerInvariant().Contains("not_lonely"))
            {
                searchRoot = parent;
            }
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null || !AssetDatabase.IsValidFolder(searchRoot)) return 0;

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { searchRoot });
        int count = 0;
        for (int i = 0; i < matGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null) continue;

            Texture albedo = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            if (albedo == null && mat.HasProperty("_BaseMap")) albedo = mat.GetTexture("_BaseMap");
            Texture normal = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;

            ClampTexture(albedo as Texture2D, 2048);
            ClampTexture(normal as Texture2D, 2048);

            if (mat.shader != urpLit) mat.shader = urpLit;
            if (albedo != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
            if (normal != null && mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", normal);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.80f, 0.80f, 0.76f, 1f));
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            count++;
        }
        return count;
    }

    private static void ClampTexture(Texture2D tex, int maxSize)
    {
        if (tex == null) return;
        string path = AssetDatabase.GetAssetPath(tex);
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null && imp.maxTextureSize > maxSize)
        {
            imp.maxTextureSize = maxSize;
            imp.SaveAndReimport();
        }
    }

    private static float EstimateAssetSpan(GameObject asset)
    {
        MeshFilter[] filters = asset.GetComponentsInChildren<MeshFilter>(true);
        Bounds acc = new Bounds();
        bool hasAny = false;
        for (int i = 0; i < filters.Length; i++)
        {
            if (filters[i] == null || filters[i].sharedMesh == null) continue;
            Bounds b = filters[i].sharedMesh.bounds;
            if (!hasAny) { acc = b; hasAny = true; }
            else acc.Encapsulate(b);
        }
        if (!hasAny) return 2f;
        return Mathf.Max(acc.size.x, Mathf.Max(acc.size.y, acc.size.z));
    }
}
#endif
