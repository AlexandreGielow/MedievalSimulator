#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click editor tool ([MenuItem("Tools/World/Expand Two-Side Map")]) that expands
/// VillageTerrainData.asset to 256x256m with the river dividing the valley into two halves:
/// - West / Southwest (-58, 0, -52): Player 1 starter village clearing + nearby forest, veins & riverbank.
/// - East / Northeast (+72, 0, +52): Matching clearing with EnemySpawnCamp (factionId = 1 / future P2 Keep),
///   outer trees, and resource veins.
/// Updates RiverNavBlocker, TacticalMinimapHUD, RTSCameraController, BuildingPlacer, RaidManager,
/// refreshes dirt roads & GrassSpawner, and rebakes the NavMesh.
/// </summary>
public static class ExpandTwoSideMapTool
{
    private const float TargetMapSize = 360f;
    private const float RiverHalfWidth = 4.6f;
    private const float RiverbedBottomY = -1.90f;

    private static readonly Vector3 Player1Origin = new Vector3(-130f, 0f, -126f);
    private static readonly Vector3 EnemyOrigin = new Vector3(130f, 0f, 126f);

    private const string RiverWaterMeshPath = "Assets/Terrain/RiverWaterMesh.asset";
    private const string RiverNavBlockerMeshPath = "Assets/Terrain/RiverNavBlockerMesh.asset";
    private const string WestPondMeshPath = "Assets/Terrain/WestPondWaterMesh.asset";
    private const string EastPondMeshPath = "Assets/Terrain/EastPondWaterMesh.asset";

    [MenuItem("Tools/World/Expand Two-Side Map")]
    public static void ExpandTwoSideMap()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[ExpandTwoSideMapTool] No active Terrain found in the scene.");
            return;
        }

        Vector3 beforeSize = terrain.terrainData.size;
        Vector3 beforeOrigin = terrain.transform.position;

        // 1. Expand VillageTerrainData.asset to 256x256m with dual flat clearings & full-length river channel.
        ExpandTerrainAndCarveDualClearings(terrain);

        // 2. Rebuild RiverWater, RiverNavBlocker, both organic West & East fishing ponds, and AoE Earth Skirt border.
        RebuildRiverAndBlocker(terrain);
        RebuildOrganicPonds();
        MapBorderSkirtTool.BuildMapBorderAndSkirt();

        // 3. Relocate starter village (Keep/Campfire, Houses, Woodpile, Well, BerryBushes, Villagers) into West/SW clearing.
        int movedObjects = RelocateStarterVillageToPlayer1Corner();

        // 3b. Snap all existing harvestable trees/rocks to the new 360x360m terrain heights so nothing floats.
        SnapExistingResourceNodesToTerrain();

        // 4. Create / update EnemySpawnCamp in East/NE clearing + populate outer trees & veins on both sides.
        Transform enemyCamp = EnsureEnemySpawnCamp();
        int spawnedResources = EnsureDualSideResources();

        // 5. Ensure every starter building has a front-door RoadAnchor (no automatic dirt paths — player paints roads!).
        EnsureStarterBuildingRoadAnchors();

        // 6. Sync bounds across TacticalMinimapHUD, RTSCameraController, BuildingPlacer, GrassSpawner, and RaidManager.
        SyncSceneManagersAndBounds(enemyCamp);

        // 7. Rebake all NavMeshSurfaces in the scene.
        int rebakedNavMeshes = RebakeAllNavMeshes();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Vector3 afterSize = terrain.terrainData.size;
        Vector3 afterOrigin = terrain.transform.position;
        Debug.Log(
            $"[ExpandTwoSideMapTool] Expanded map BEFORE: size={beforeSize}, origin={beforeOrigin} -> " +
            $"AFTER: size={afterSize}, origin={afterOrigin} | Relocated {movedObjects} starter objects to P1 {Player1Origin}, " +
            $"EnemySpawnCamp at {EnemyOrigin}, added {spawnedResources} resource nodes/trees, rebaked {rebakedNavMeshes} NavMeshSurface(s). Hit Ctrl+S to save SampleScene.unity.");
    }

    private static void ExpandTerrainAndCarveDualClearings(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        int hRes = td.heightmapResolution;
        int aRes = td.alphamapResolution;
        int aLayers = td.alphamapLayers;

        float targetHeight = Mathf.Max(36f, td.size.y);
        Vector3 newSize = new Vector3(TargetMapSize, targetHeight, TargetMapSize);
        Vector3 newOrigin = new Vector3(-TargetMapSize * 0.5f, terrain.transform.position.y, -TargetMapSize * 0.5f);

        td.size = newSize;
        terrain.transform.position = newOrigin;

        float[,] heights = new float[hRes, hRes];
        for (int zIdx = 0; zIdx < hRes; zIdx++)
        {
            float tz = (float)zIdx / (hRes - 1);
            float wz = newOrigin.z + tz * newSize.z;

            for (int xIdx = 0; xIdx < hRes; xIdx++)
            {
                float tx = (float)xIdx / (hRes - 1);
                float wx = newOrigin.x + tx * newSize.x;

                // Gentle, walkable medieval rolling hills & overlooks (0m..~10m for High Ground bonuses without steep cliffs).
                float n1 = Mathf.PerlinNoise((wx + 160f) * 0.014f, (wz + 160f) * 0.014f);
                float n2 = Mathf.PerlinNoise((wx + 45f) * 0.036f, (wz + 85f) * 0.036f);
                float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise((wx + 310f) * 0.012f, (wz + 210f) * 0.012f) * 2f - 1f);
                float worldY = (n1 * 5.75f + n2 * 1.4f + ridge * ridge * 2.25f) - 0.6f;

                // Tactical highland plateaus in NW & SE quadrants and overlooking the central river valley.
                float nwHill = 1f - SmoothStep(18f, 68f, Vector2.Distance(new Vector2(wx, wz), new Vector2(-108f, 112f)));
                float seHill = 1f - SmoothStep(18f, 68f, Vector2.Distance(new Vector2(wx, wz), new Vector2(114f, -108f)));
                float westOverlook = 1f - SmoothStep(14f, 48f, Vector2.Distance(new Vector2(wx, wz), new Vector2(-38f, 42f)));
                float eastOverlook = 1f - SmoothStep(14f, 48f, Vector2.Distance(new Vector2(wx, wz), new Vector2(56f, -44f)));
                worldY += nwHill * 3.75f + seHill * 3.75f + westOverlook * 2.6f + eastOverlook * 2.6f;
                worldY = Mathf.Clamp(worldY, -0.2f, 10.2f);

                // Flatten Player 1 West/Southwest clearing (radius 24m flat, 52m smooth blend).
                float distP1 = Vector2.Distance(new Vector2(wx, wz), new Vector2(Player1Origin.x, Player1Origin.z));
                float flatP1 = 1f - SmoothStep(24f, 52f, distP1);
                worldY = Mathf.Lerp(worldY, 0f, flatP1);

                // Flatten Enemy / Player 2 East/Northeast clearing (radius 24m flat, 52m smooth blend).
                float distEnemy = Vector2.Distance(new Vector2(wx, wz), new Vector2(EnemyOrigin.x, EnemyOrigin.z));
                float flatEnemy = 1f - SmoothStep(24f, 52f, distEnemy);
                worldY = Mathf.Lerp(worldY, 0f, flatEnemy);

                // Carve river channel dividing West and East halves across full Z = -180..+180.
                float riverCenterX = TerrainUtility.GetRiverCenterX(wz);
                float distToRiver = Mathf.Abs(wx - riverCenterX);
                if (distToRiver < 24f)
                {
                    // Gentle flat bank shelf for Fisherman's Hut & Wooden Bridge approaches.
                    float bankT = 1f - SmoothStep(RiverHalfWidth + 1.4f, 23.5f, distToRiver);
                    worldY = Mathf.Lerp(worldY, Mathf.Min(worldY, 0.15f), bankT);

                    float chanT = 1f - SmoothStep(RiverHalfWidth * 0.35f, RiverHalfWidth + 1.8f, distToRiver);
                    worldY = Mathf.Lerp(worldY, RiverbedBottomY, Mathf.Pow(chanT, 1.35f));
                }

                // Carve both organic West & East fishing ponds with gentle grassy shoreline shelves.
                float signedPondDist = TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _);
                if (signedPondDist < 14f)
                {
                    float shoreShelfT = 1f - SmoothStep(1.2f, 13.5f, signedPondDist);
                    worldY = Mathf.Lerp(worldY, Mathf.Min(worldY, 0.18f), shoreShelfT);

                    float basinT = 1f - SmoothStep(-2.6f, 2.0f, signedPondDist);
                    worldY = Mathf.Lerp(worldY, RiverbedBottomY, Mathf.Pow(basinT, 1.25f));
                }

                float normY = Mathf.Clamp01((worldY - newOrigin.y) / newSize.y);
                heights[zIdx, xIdx] = normY;
            }
        }
        td.SetHeights(0, 0, heights);

        // Rebuild base splatmaps: grass on flats, rocky forest floor on elevated hills, wet pebbles along riverbanks.
        if (aLayers >= 3)
        {
            float[,,] alphas = new float[aRes, aRes, aLayers];
            for (int zIdx = 0; zIdx < aRes; zIdx++)
            {
                float tz = (float)zIdx / (aRes - 1);
                float wz = newOrigin.z + tz * newSize.z;

                for (int xIdx = 0; xIdx < aRes; xIdx++)
                {
                    float tx = (float)xIdx / (aRes - 1);
                    float wx = newOrigin.x + tx * newSize.x;

                    float hNorm = td.GetInterpolatedHeight(tx, tz) + newOrigin.y;
                    float steepness = td.GetSteepness(tx, tz);
                    float riverCenterX = TerrainUtility.GetRiverCenterX(wz);
                    float distToRiver = Mathf.Abs(wx - riverCenterX);

                    // Organic noise-modulated riverbank & pond shoreline splatmap falloff (no uniform dark stripe).
                    float shoreNoise = (Mathf.PerlinNoise((wx + 50f) * 0.09f, (wz + 90f) * 0.09f) - 0.5f) * 3.6f;
                    float riverPebbleW = 1f - SmoothStep(RiverHalfWidth - 0.4f, RiverHalfWidth + 8.2f + shoreNoise, distToRiver);
                    // Feather pebble opacity softly once above the waterline so grass blends into damp pebbles.
                    if (hNorm > TerrainUtility.WaterSurfaceY + 0.12f) riverPebbleW *= 0.62f;

                    float signedPondDist = TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _);
                    float pondPebbleW = 1f - SmoothStep(-0.4f, 6.8f + shoreNoise * 0.7f, signedPondDist);
                    if (hNorm > TerrainUtility.WaterSurfaceY + 0.12f) pondPebbleW *= 0.62f;

                    float pebbleW = Mathf.Max(riverPebbleW, pondPebbleW);
                    float elevRock = Mathf.Clamp01((hNorm - 5.0f) / 7.5f);
                    float slopeRock = Mathf.Clamp01((steepness - 14f) / 18f);
                    float rockW = Mathf.Clamp01(Mathf.Max(elevRock * 0.78f, slopeRock * 0.90f)) * (1f - pebbleW);
                    float grassW = Mathf.Max(0.05f, 1f - pebbleW - rockW);

                    float sum = grassW + rockW + pebbleW;
                    alphas[zIdx, xIdx, 0] = grassW / sum;
                    alphas[zIdx, xIdx, 1] = rockW / sum;
                    alphas[zIdx, xIdx, 2] = pebbleW / sum;
                    for (int l = 3; l < aLayers; l++) alphas[zIdx, xIdx, l] = 0f;
                }
            }
            td.SetAlphamaps(0, 0, alphas);
        }

        EditorUtility.SetDirty(td);
        EditorUtility.SetDirty(terrain);
    }

    private static void RebuildRiverAndBlocker(Terrain terrain)
    {
        float halfZ = TargetMapSize * 0.5f;

        Mesh waterMesh = BuildRiverRibbonMesh(-halfZ, halfZ, 240, 8, RiverHalfWidth + 1.6f, TerrainUtility.WaterSurfaceY);
        Mesh savedWater = SaveMeshAsset(waterMesh, RiverWaterMeshPath);

        // Reset parent [Environment]/River transform so RiverWater spans the exact world coordinates -180..+180.
        GameObject riverParent = GameObject.Find("[Environment]/River");
        if (riverParent != null)
        {
            riverParent.transform.position = Vector3.zero;
            riverParent.transform.rotation = Quaternion.identity;
            riverParent.transform.localScale = Vector3.one;
            EditorUtility.SetDirty(riverParent);
        }

        GameObject riverWater = GameObject.Find("[Environment]/River/RiverWater") ?? GameObject.Find("RiverWater");
        if (riverWater != null)
        {
            MeshFilter mf = riverWater.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = savedWater;
            riverWater.transform.position = Vector3.zero;
            riverWater.transform.rotation = Quaternion.identity;
            riverWater.transform.localScale = Vector3.one;
            EditorUtility.SetDirty(riverWater);
        }

        Mesh blockerMesh = BuildRiverRibbonMesh(-halfZ, halfZ, 180, 2, RiverHalfWidth + 0.1f, TerrainUtility.WaterSurfaceY);
        Mesh savedBlocker = SaveMeshAsset(blockerMesh, RiverNavBlockerMeshPath);

        Transform blockerT = terrain.transform.Find("RiverNavBlocker");
        if (blockerT == null)
        {
            GameObject existingBlocker = GameObject.Find("RiverNavBlocker");
            if (existingBlocker != null) blockerT = existingBlocker.transform;
        }
        if (blockerT != null)
        {
            MeshCollider mc = blockerT.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = savedBlocker;
            MeshFilter mf = blockerT.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = savedBlocker;
            blockerT.position = Vector3.zero;
            blockerT.rotation = Quaternion.identity;
            blockerT.localScale = Vector3.one;
            EditorUtility.SetDirty(blockerT);
        }
    }

    private static void RebuildOrganicPonds()
    {
        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform pondRoot = FindOrCreateGroup("Pond", envRoot);
        pondRoot.position = Vector3.zero;
        pondRoot.rotation = Quaternion.identity;
        pondRoot.localScale = Vector3.one;

        Material pondMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Water/M_WaterWorks_Pond.mat")
                        ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/WaterWorks/Materials/SSR_Water.mat");

        // 1. West Pond (reuses PondWater so existing references stay intact).
        Mesh westMesh = BuildOrganicPondMesh(TerrainUtility.PondCenter, isEastPond: false, TerrainUtility.WaterSurfaceY);
        Mesh savedWest = SaveMeshAsset(westMesh, WestPondMeshPath);
        GameObject westGo = EnsurePondSurfaceObject(pondRoot, "PondWater", savedWest, pondMat);

        // 2. East Pond (distinct organic tarn silhouette across the river).
        Mesh eastMesh = BuildOrganicPondMesh(TerrainUtility.EastPondCenter, isEastPond: true, TerrainUtility.WaterSurfaceY);
        Mesh savedEast = SaveMeshAsset(eastMesh, EastPondMeshPath);
        EnsurePondSurfaceObject(pondRoot, "EastPondWater", savedEast, pondMat);

        // 3. Relocate FishSchool into West Pond and mirror a school into East Pond.
        Transform westFish = pondRoot.Find("FishSchool");
        if (westFish != null)
        {
            westFish.position = new Vector3(TerrainUtility.PondCenter.x, TerrainUtility.WaterSurfaceY - 0.55f, TerrainUtility.PondCenter.z);
            EditorUtility.SetDirty(westFish);

            Transform eastFish = pondRoot.Find("EastFishSchool");
            if (eastFish == null)
            {
                GameObject eastFishGo = Object.Instantiate(westFish.gameObject, pondRoot);
                eastFishGo.name = "EastFishSchool";
                eastFish = eastFishGo.transform;
            }
            eastFish.position = new Vector3(TerrainUtility.EastPondCenter.x, TerrainUtility.WaterSurfaceY - 0.55f, TerrainUtility.EastPondCenter.z);
            EditorUtility.SetDirty(eastFish);
        }

        if (westGo != null) EditorUtility.SetDirty(westGo);
    }

    private static GameObject EnsurePondSurfaceObject(Transform pondRoot, string objName, Mesh mesh, Material mat)
    {
        Transform existing = pondRoot.Find(objName);
        GameObject go = existing != null ? existing.gameObject : new GameObject(objName);
        go.transform.SetParent(pondRoot, false);
        go.transform.position = Vector3.zero;
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        go.SetActive(true);

        MeshFilter mf = go.GetComponent<MeshFilter>();
        if (mf == null) mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr == null) mr = go.AddComponent<MeshRenderer>();
        mr.enabled = true;
        if (mat != null) mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;

        // Mark pond water surface Not Walkable for NavMesh so villagers walk around the shore.
        NavMeshModifier mod = go.GetComponent<NavMeshModifier>();
        if (mod == null) mod = go.AddComponent<NavMeshModifier>();
        mod.overrideArea = true;
        mod.area = 1; // Not Walkable
        mod.ignoreFromBuild = false;

        MeshCollider mc = go.GetComponent<MeshCollider>();
        if (mc == null) mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;

        EditorUtility.SetDirty(go);
        return go;
    }

    private static Mesh BuildOrganicPondMesh(Vector3 center, bool isEastPond, float yHeight)
    {
        const int radialSegments = 64;
        const int ringSegments = 6;
        Mesh mesh = new Mesh { name = isEastPond ? "EastOrganicPondMesh" : "WestOrganicPondMesh" };

        int vertCount = 1 + radialSegments * ringSegments;
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        Vector3[] normals = new Vector3[vertCount];

        verts[0] = new Vector3(center.x, yHeight, center.z);
        uvs[0] = new Vector2(0.5f, 0.5f);
        normals[0] = Vector3.up;

        int idx = 1;
        for (int r = 1; r <= ringSegments; r++)
        {
            float ringT = (float)r / ringSegments;
            for (int s = 0; s < radialSegments; s++)
            {
                float angle = (Mathf.PI * 2f * s) / radialSegments;
                // Extend 2.2m beyond nominal shoreline so the mesh tucks cleanly beneath every organic bank cove.
                float maxR = TerrainUtility.GetOrganicPondRadius(angle, isEastPond) + 2.2f;
                float dist = maxR * ringT;
                float wx = center.x + Mathf.Cos(angle) * dist;
                float wz = center.z + Mathf.Sin(angle) * dist;

                verts[idx] = new Vector3(wx, yHeight, wz);
                uvs[idx] = new Vector2(0.5f + Mathf.Cos(angle) * 0.5f * ringT, 0.5f + Mathf.Sin(angle) * 0.5f * ringT);
                normals[idx] = Vector3.up;
                idx++;
            }
        }

        List<int> tris = new List<int>(radialSegments * 3 + (ringSegments - 1) * radialSegments * 6);
        // Inner fan around center vertex 0 (CW looking from +Y -> normals point +Y).
        for (int s = 0; s < radialSegments; s++)
        {
            int next = (s + 1) % radialSegments;
            tris.Add(0);
            tris.Add(1 + next);
            tris.Add(1 + s);
        }

        // Outer concentric rings.
        for (int r = 1; r < ringSegments; r++)
        {
            int innerStart = 1 + (r - 1) * radialSegments;
            int outerStart = 1 + r * radialSegments;
            for (int s = 0; s < radialSegments; s++)
            {
                int next = (s + 1) % radialSegments;
                int i0 = innerStart + s;
                int i1 = innerStart + next;
                int o0 = outerStart + s;
                int o1 = outerStart + next;
                tris.Add(i0); tris.Add(i1); tris.Add(o0);
                tris.Add(i1); tris.Add(o1); tris.Add(o0);
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.normals = normals;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static int RelocateStarterVillageToPlayer1Corner()
    {
        Transform keepT = KeepBuilding.Instance != null ? KeepBuilding.Instance.transform : null;
        if (keepT == null)
        {
            KeepBuilding keepComp = Object.FindAnyObjectByType<KeepBuilding>();
            if (keepComp != null) keepT = keepComp.transform;
        }
        if (keepT == null)
        {
            GameObject cf = GameObject.Find("Campfire");
            if (cf != null) keepT = cf.transform;
        }

        if (keepT == null) return 0;

        Vector3 currentAnchor = new Vector3(keepT.position.x, 0f, keepT.position.z);
        Vector3 shift = Player1Origin - currentAnchor;
        shift.y = 0f;

        // Idempotent: if already relocated to Player 1's corner, only snap Y heights cleanly.
        if (shift.magnitude < 6f)
        {
            return 0;
        }

        int moved = 0;
        HashSet<Transform> movedSet = new HashSet<Transform>();

        // Move starter landmarks & placed buildings (except EnemySpawnCamp).
        GameObject buildingsGroup = GameObject.Find("[Buildings]");
        if (buildingsGroup != null)
        {
            for (int c = 0; c < buildingsGroup.transform.childCount; c++)
            {
                Transform sub = buildingsGroup.transform.GetChild(c);
                if (sub.name == "EnemySpawnCamp") continue;

                if (sub.name == "Landmarks" || sub.name == "PlacedBuildings")
                {
                    for (int i = 0; i < sub.childCount; i++)
                    {
                        Transform b = sub.GetChild(i);
                        if (b.name == "EnemySpawnCamp" || !movedSet.Add(b)) continue;
                        ShiftAndSnap(b, shift, yOffset: 0f);
                        moved++;
                    }
                }
                else if (movedSet.Add(sub))
                {
                    ShiftAndSnap(sub, shift, yOffset: 0f);
                    moved++;
                }
            }
        }

        // Move all starter RTSVillagers with the village.
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            if (villagers[i] == null || !movedSet.Add(villagers[i].transform)) continue;
            ShiftAndSnap(villagers[i].transform, shift, yOffset: 1.0f);
            villagers[i].factionId = FactionUtility.Player1FactionId;
            EditorUtility.SetDirty(villagers[i]);
            moved++;
        }

        // Move starter BerryBushes close to the old clearing so early food stays right beside the village.
        BerryBushRegrowth[] bushes = Object.FindObjectsByType<BerryBushRegrowth>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < bushes.Length; i++)
        {
            if (bushes[i] == null || !movedSet.Add(bushes[i].transform)) continue;
            ShiftAndSnap(bushes[i].transform, shift, yOffset: 0f);
            moved++;
        }

        return moved;
    }

    private static Transform EnsureEnemySpawnCamp()
    {
        Transform buildingsRoot = FindOrCreateGroup("[Buildings]", null);
        Transform existing = buildingsRoot.Find("EnemySpawnCamp");
        GameObject campGo = existing != null ? existing.gameObject : new GameObject("EnemySpawnCamp");
        campGo.transform.SetParent(buildingsRoot, false);

        Vector3 campPos = EnemyOrigin;
        campPos.y = TerrainUtility.SampleHeight(campPos);
        campGo.transform.position = campPos;

        SaveableEntity se = campGo.GetComponent<SaveableEntity>();
        if (se == null) se = campGo.AddComponent<SaveableEntity>();
        se.EnsureId();

        // Add/refresh a diegetic Raider Village Outpost (War Banner + 3 Timber Huts + Palisade arc) across the river.
        Transform oldVis = campGo.transform.Find("RaiderBannerVisual");
        if (oldVis != null) Object.DestroyImmediate(oldVis.gameObject);

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        GameObject vis = new GameObject("RaiderBannerVisual");
        vis.transform.SetParent(campGo.transform, false);

        Material darkWood = urpLit != null ? LoadOrCreateUrpMaterial("Assets/Materials/M_RaiderBannerWood.mat", urpLit, new Color(0.24f, 0.16f, 0.10f)) : null;
        Material crimson = urpLit != null ? LoadOrCreateUrpMaterial("Assets/Materials/M_RaiderBannerCloth.mat", urpLit, new Color(0.68f, 0.12f, 0.12f)) : null;
        Material thatch = urpLit != null ? LoadOrCreateUrpMaterial("Assets/Materials/M_RaiderHutRoof.mat", urpLit, new Color(0.36f, 0.28f, 0.18f)) : null;

        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "BannerPole";
        pole.transform.SetParent(vis.transform, false);
        pole.transform.localPosition = new Vector3(0f, 2.6f, 0f);
        pole.transform.localScale = new Vector3(0.16f, 2.6f, 0.16f);
        Object.DestroyImmediate(pole.GetComponent<Collider>());
        if (darkWood != null) pole.GetComponent<Renderer>().sharedMaterial = darkWood;

        GameObject cloth = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cloth.name = "BannerCloth";
        cloth.transform.SetParent(vis.transform, false);
        cloth.transform.localPosition = new Vector3(0.8f, 4.3f, 0f);
        cloth.transform.localScale = new Vector3(1.5f, 1.0f, 0.08f);
        Object.DestroyImmediate(cloth.GetComponent<Collider>());
        if (crimson != null) cloth.GetComponent<Renderer>().sharedMaterial = crimson;

        // 3 Raider Outpost Huts around the enemy clearing.
        Vector3[] hutOffsets = { new Vector3(-7.5f, 0f, 5.5f), new Vector3(7.0f, 0f, 6.0f), new Vector3(6.5f, 0f, -6.5f) };
        float[] hutYaws = { 135f, -145f, -45f };
        for (int h = 0; h < hutOffsets.Length; h++)
        {
            GameObject hut = new GameObject($"RaiderHut_{h + 1}");
            hut.transform.SetParent(vis.transform, false);
            hut.transform.localPosition = hutOffsets[h];
            hut.transform.localRotation = Quaternion.Euler(0f, hutYaws[h], 0f);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(hut.transform, false);
            body.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            body.transform.localScale = new Vector3(3.6f, 2.3f, 3.0f);
            if (darkWood != null) body.GetComponent<Renderer>().sharedMaterial = darkWood;

            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.transform.SetParent(hut.transform, false);
            roof.transform.localPosition = new Vector3(0f, 2.75f, 0f);
            roof.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            roof.transform.localScale = new Vector3(4.1f, 1.0f, 3.5f);
            Object.DestroyImmediate(roof.GetComponent<Collider>());
            if (thatch != null) roof.GetComponent<Renderer>().sharedMaterial = thatch;
        }

        EditorUtility.SetDirty(campGo);
        return campGo.transform;
    }

    private static int EnsureDualSideResources()
    {
        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform dualRoot = envRoot.Find("TwoSideResources");
        if (dualRoot != null)
        {
            Object.DestroyImmediate(dualRoot.gameObject);
        }

        GameObject go = new GameObject("TwoSideResources");
        go.transform.SetParent(envRoot, false);
        dualRoot = go.transform;

        // Collect all existing scene tree species & mineral vein templates so forests stay diverse & URP-ready.
        HarvestableNode[] existingNodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsSortMode.None);
        List<GameObject> treeTemplates = new List<GameObject>();
        GameObject stoneTemplate = null;
        GameObject ironTemplate = null;
        GameObject goldTemplate = null;

        for (int i = 0; i < existingNodes.Length; i++)
        {
            HarvestableNode n = existingNodes[i];
            if (n == null || n.GetComponent<PlantableTreeGrowth>() != null) continue;
            if (n.resourceType == ResourceType.Wood && treeTemplates.Count < 8) treeTemplates.Add(n.gameObject);
            else if (n.resourceType == ResourceType.Stone && stoneTemplate == null) stoneTemplate = n.gameObject;
            else if (n.resourceType == ResourceType.Iron && ironTemplate == null) ironTemplate = n.gameObject;
            else if (n.resourceType == ResourceType.Gold && goldTemplate == null) goldTemplate = n.gameObject;
        }

        GameObject pondObj = GameObject.Find("PondWater");
        Vector2 pondPos = pondObj != null ? new Vector2(pondObj.transform.position.x, pondObj.transform.position.z) : new Vector2(9999f, 9999f);

        int count = 0;

        // 1. Starter resource veins right around Player 1 (SW) and Enemy (NE) corners.
        count += SpawnCornerVeins(dualRoot, "P1", Player1Origin, stoneTemplate, ironTemplate, goldTemplate);
        count += SpawnCornerVeins(dualRoot, "East", EnemyOrigin, stoneTemplate, ironTemplate, goldTemplate);

        // 2. Map-wide mineral veins across all quadrants (NW, SE, mid-west, mid-east, river hills).
        Vector2[] worldStone = {
            new Vector2(-135f, 45f), new Vector2(-115f, 125f), new Vector2(-45f, 115f),
            new Vector2(-55f, -125f), new Vector2(65f, -110f), new Vector2(130f, -65f),
            new Vector2(125f, 25f), new Vector2(60f, 135f)
        };
        Vector2[] worldIron = {
            new Vector2(-145f, 90f), new Vector2(-65f, 55f), new Vector2(-45f, -60f),
            new Vector2(70f, -45f), new Vector2(140f, -120f), new Vector2(115f, -15f),
            new Vector2(55f, 75f)
        };
        Vector2[] worldGold = {
            new Vector2(-130f, 145f), new Vector2(-35f, 15f), new Vector2(55f, -135f),
            new Vector2(145f, -25f), new Vector2(45f, 40f)
        };

        for (int i = 0; i < worldStone.Length; i++)
            if (TrySpawnMapNode(stoneTemplate, dualRoot, $"Map_StoneVein_{i + 1}", worldStone[i], 1f, pondPos)) count++;
        for (int i = 0; i < worldIron.Length; i++)
            if (TrySpawnMapNode(ironTemplate, dualRoot, $"Map_IronVein_{i + 1}", worldIron[i], 1f, pondPos)) count++;
        for (int i = 0; i < worldGold.Length; i++)
            if (TrySpawnMapNode(goldTemplate, dualRoot, $"Map_GoldVein_{i + 1}", worldGold[i], 1f, pondPos)) count++;

        // 3. Map-wide dense forest scatter (~175 trees across all quadrants + ~100 extra dense corner trees).
        if (treeTemplates.Count > 0)
        {
            System.Random rng = new System.Random(20261228);
            int targetTrees = 175;
            int attempts = 0;
            int placedTrees = 0;
            while (placedTrees < targetTrees && attempts < 1400)
            {
                attempts++;
                float wx = (float)(rng.NextDouble() * 336.0 - 168.0);
                float wz = (float)(rng.NextDouble() * 336.0 - 168.0);
                Vector2 pt = new Vector2(wx, wz);

                if (Vector2.Distance(pt, new Vector2(Player1Origin.x, Player1Origin.z)) < 26f) continue;
                if (Vector2.Distance(pt, new Vector2(EnemyOrigin.x, EnemyOrigin.z)) < 26f) continue;
                if (TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _) < 5.5f) continue;
                if (Mathf.Abs(wx - TerrainUtility.GetRiverCenterX(wz)) < RiverHalfWidth + 6.0f) continue;

                GameObject tpl = treeTemplates[placedTrees % treeTemplates.Count];
                float scale = 0.85f + (float)rng.NextDouble() * 0.40f;
                if (CloneNodeAt(tpl, dualRoot, $"Map_Tree_{placedTrees + 1}", new Vector3(wx, 0f, wz), scale))
                {
                    placedTrees++;
                    count++;
                }
            }

            // 4. Dense woodland belts surrounding BOTH cities (SW Player 1 & NE Enemy/P2) for rich early timber & cozy framing.
            Vector2 desertNW = new Vector2(-174f, 174f);
            Vector2 desertSE = new Vector2(174f, -174f);
            Vector2[] cityCenters =
            {
                new Vector2(Player1Origin.x, Player1Origin.z),
                new Vector2(EnemyOrigin.x, EnemyOrigin.z)
            };

            for (int ci = 0; ci < cityCenters.Length; ci++)
            {
                int cityPlaced = 0;
                int cityAttempts = 0;
                while (cityPlaced < 95 && cityAttempts < 900)
                {
                    cityAttempts++;
                    float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                    float dist = 24f + Mathf.Pow((float)rng.NextDouble(), 0.85f) * 58f; // Dense 24m..82m forest ring
                    float wx = cityCenters[ci].x + Mathf.Cos(ang) * dist;
                    float wz = cityCenters[ci].y + Mathf.Sin(ang) * dist;
                    if (Mathf.Abs(wx) > 172f || Mathf.Abs(wz) > 172f) continue;

                    Vector2 pt = new Vector2(wx, wz);
                    if (Vector2.Distance(pt, new Vector2(Player1Origin.x, Player1Origin.z)) < 23.5f) continue;
                    if (Vector2.Distance(pt, new Vector2(EnemyOrigin.x, EnemyOrigin.z)) < 23.5f) continue;
                    if (Vector2.Distance(pt, desertNW) < 58f || Vector2.Distance(pt, desertSE) < 58f) continue;
                    if (TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _) < 5.5f) continue;
                    if (Mathf.Abs(wx - TerrainUtility.GetRiverCenterX(wz)) < RiverHalfWidth + 6.0f) continue;

                    GameObject tpl = treeTemplates[(placedTrees + cityPlaced + ci * 3) % treeTemplates.Count];
                    float scale = 0.86f + (float)rng.NextDouble() * 0.44f;
                    if (CloneNodeAt(tpl, dualRoot, $"City{ci + 1}_ForestTree_{cityPlaced + 1}", new Vector3(wx, 0f, wz), scale))
                    {
                        cityPlaced++;
                        count++;
                    }
                }
            }

            // 5. Dense outer woodlands behind SW & NE corners (skipping arid NW/SE desert edges).
            Vector2[] cornerMin = {
                new Vector2( 105f,  105f), // NE corner (behind Enemy camp)
                new Vector2(-174f, -174f)  // SW corner (behind P1 village)
            };
            Vector2[] cornerMax = {
                new Vector2( 174f,  174f),
                new Vector2(-105f, -105f)
            };

            for (int c = 0; c < cornerMin.Length; c++)
            {
                int cornerPlaced = 0;
                int cornerAttempts = 0;
                while (cornerPlaced < 42 && cornerAttempts < 380)
                {
                    cornerAttempts++;
                    float wx = Mathf.Lerp(cornerMin[c].x, cornerMax[c].x, (float)rng.NextDouble());
                    float wz = Mathf.Lerp(cornerMin[c].y, cornerMax[c].y, (float)rng.NextDouble());
                    Vector2 pt = new Vector2(wx, wz);

                    if (Vector2.Distance(pt, new Vector2(Player1Origin.x, Player1Origin.z)) < 24f) continue;
                    if (Vector2.Distance(pt, new Vector2(EnemyOrigin.x, EnemyOrigin.z)) < 24f) continue;
                    if (TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _) < 5.5f) continue;
                    if (Mathf.Abs(wx - TerrainUtility.GetRiverCenterX(wz)) < RiverHalfWidth + 6.0f) continue;

                    GameObject tpl = treeTemplates[(placedTrees + cornerPlaced) % treeTemplates.Count];
                    float scale = 0.88f + (float)rng.NextDouble() * 0.40f;
                    if (CloneNodeAt(tpl, dualRoot, $"Corner{c + 1}_Tree_{cornerPlaced + 1}", new Vector3(wx, 0f, wz), scale))
                    {
                        cornerPlaced++;
                        count++;
                    }
                }
            }
        }

        return count;
    }

    [MenuItem("Tools/World/Add Starter Gold Vein Near Base")]
    public static void AddStarterGoldVeinNearBase()
    {
        GameObject envGo = GameObject.Find("[Environment]") ?? new GameObject("[Environment]");
        Transform dualRoot = envGo.transform.Find("TwoSideResources") ?? envGo.transform;

        HarvestableNode[] existingNodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsSortMode.None);
        GameObject goldTpl = null;
        for (int i = 0; i < existingNodes.Length; i++)
        {
            if (existingNodes[i] != null && existingNodes[i].resourceType == ResourceType.Gold)
            {
                goldTpl = existingNodes[i].gameObject;
                break;
            }
        }
        if (goldTpl == null)
        {
            Debug.LogWarning("[ExpandTwoSideMapTool] No Gold vein template found in scene.");
            return;
        }

        Vector3 basePos = Player1Origin;
        KeepBuilding keep = Object.FindAnyObjectByType<KeepBuilding>();
        if (keep != null) basePos = keep.transform.position;

        Vector3 targetPos = basePos + new Vector3(16f, 0f, 18f);
        Transform existingStarter = dualRoot.Find("P1_StarterGoldVein");
        if (existingStarter != null) Object.DestroyImmediate(existingStarter.gameObject);

        if (CloneNodeAt(goldTpl, dualRoot, "P1_StarterGoldVein", targetPos, 1.05f))
        {
            if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[ExpandTwoSideMapTool] Placed P1_StarterGoldVein at {targetPos}.");
        }
    }

    private static int SpawnCornerVeins(Transform parent, string tag, Vector3 center, GameObject stoneTpl, GameObject ironTpl, GameObject goldTpl)
    {
        int spawned = 0;
        Vector2[] stoneOffsets = { new Vector2(-22f, 16f), new Vector2(18f, -20f) };
        Vector2[] ironOffsets = { new Vector2(-24f, -14f), new Vector2(22f, 18f) };
        Vector2[] goldOffsets = { new Vector2(16f, 18f), new Vector2(-28f, 4f) };

        for (int i = 0; i < stoneOffsets.Length; i++)
            if (CloneNodeAt(stoneTpl, parent, $"{tag}_StoneVein_{i + 1}", center + new Vector3(stoneOffsets[i].x, 0f, stoneOffsets[i].y), 1f)) spawned++;

        for (int i = 0; i < ironOffsets.Length; i++)
            if (CloneNodeAt(ironTpl, parent, $"{tag}_IronVein_{i + 1}", center + new Vector3(ironOffsets[i].x, 0f, ironOffsets[i].y), 1f)) spawned++;

        for (int i = 0; i < goldOffsets.Length; i++)
            if (CloneNodeAt(goldTpl, parent, $"{tag}_GoldVein_{i + 1}", center + new Vector3(goldOffsets[i].x, 0f, goldOffsets[i].y), 1f)) spawned++;

        return spawned;
    }

    private static bool TrySpawnMapNode(GameObject tpl, Transform parent, string nodeName, Vector2 xz, float scale, Vector2 pondPos)
    {
        if (tpl == null) return false;
        if (Vector2.Distance(xz, new Vector2(Player1Origin.x, Player1Origin.z)) < 26f) return false;
        if (Vector2.Distance(xz, new Vector2(EnemyOrigin.x, EnemyOrigin.z)) < 26f) return false;
        if (TerrainUtility.GetSignedDistanceToNearestPond(xz.x, xz.y, out _) < 6.5f) return false;
        if (Mathf.Abs(xz.x - TerrainUtility.GetRiverCenterX(xz.y)) < RiverHalfWidth + 7.5f) return false;
        return CloneNodeAt(tpl, parent, nodeName, new Vector3(xz.x, 0f, xz.y), scale);
    }

    private static bool CloneNodeAt(GameObject template, Transform parent, string nodeName, Vector3 pos, float scaleMult)
    {
        if (template == null) return false;
        pos.x = Mathf.Clamp(pos.x, -TargetMapSize * 0.46f, TargetMapSize * 0.46f);
        pos.z = Mathf.Clamp(pos.z, -TargetMapSize * 0.46f, TargetMapSize * 0.46f);
        pos.y = TerrainUtility.SampleHeight(pos);

        GameObject clone = Object.Instantiate(template, pos, Quaternion.Euler(0f, (pos.x * 17f + pos.z * 31f) % 360f, 0f), parent);
        clone.name = nodeName;
        clone.transform.localScale = template.transform.localScale * scaleMult;
        clone.SetActive(true);

        SaveableEntity se = clone.GetComponent<SaveableEntity>();
        if (se == null) se = clone.AddComponent<SaveableEntity>();
        se.SetId(System.Guid.NewGuid().ToString("N"));
        EditorUtility.SetDirty(clone);
        return true;
    }

    private static void EnsureStarterBuildingRoadAnchors()
    {
        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || lm.GetComponent<DefensiveStructure>() != null || lm.GetComponent<BridgeStructure>() != null) continue;
            if (lm.transform.Find("RoadAnchor") != null) continue;

            float forwardDist = 2.6f;
            Collider col = lm.GetComponentInChildren<Collider>();
            if (col != null)
            {
                forwardDist = Mathf.Clamp(Mathf.Max(col.bounds.extents.x, col.bounds.extents.z) + 1.0f, 1.8f, 4.5f);
            }

            GameObject anchor = new GameObject("RoadAnchor");
            anchor.transform.SetParent(lm.transform, false);
            anchor.transform.localPosition = new Vector3(0f, 0f, forwardDist);
            EditorUtility.SetDirty(lm.gameObject);
        }
    }

    private static void SyncSceneManagersAndBounds(Transform enemyCamp)
    {
        float halfExtent = TargetMapSize * 0.5f;

        TacticalMinimapHUD minimap = Object.FindAnyObjectByType<TacticalMinimapHUD>();
        if (minimap != null)
        {
            minimap.worldMinXZ = new Vector2(-halfExtent, -halfExtent);
            minimap.worldMaxXZ = new Vector2(halfExtent, halfExtent);
            EditorUtility.SetDirty(minimap);
        }

        RTSCameraController cam = Object.FindAnyObjectByType<RTSCameraController>();
        if (cam != null)
        {
            SerializedObject so = new SerializedObject(cam);
            SerializedProperty panProp = so.FindProperty("panBoundsHalfExtent");
            if (panProp != null) panProp.floatValue = 160f;
            SerializedProperty zoomProp = so.FindProperty("maxZoom");
            if (zoomProp != null) zoomProp.floatValue = 115f;
            so.ApplyModifiedPropertiesWithoutUndo();

            Vector3 camStart = Player1Origin;
            camStart.y = TerrainUtility.SampleHeight(camStart);
            cam.transform.position = camStart;
            EditorUtility.SetDirty(cam);
        }

        BuildingPlacer placer = Object.FindAnyObjectByType<BuildingPlacer>();
        if (placer != null)
        {
            SerializedObject so = new SerializedObject(placer);
            SerializedProperty mapProp = so.FindProperty("mapHalfExtent");
            if (mapProp != null) mapProp.floatValue = 160f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(placer);
        }

        RaidManager raidMgr = Object.FindAnyObjectByType<RaidManager>();
        if (raidMgr != null && enemyCamp != null)
        {
            raidMgr.enemySpawnCamp = enemyCamp;
            EditorUtility.SetDirty(raidMgr);
        }

        GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
        if (grass != null)
        {
            grass.areaHalfSize = halfExtent - 6f;
            grass.meadowTuftCount = 26000;
            grass.extraTuftsPerTree = 160;
            grass.accentRatio = 0.28f;
            grass.maxGrassSlopeDegrees = 32f;
            grass.widthRange = new Vector2(0.95f, 1.55f);
            grass.heightRange = new Vector2(0.85f, 1.45f);
            grass.RebuildGrass();
            EditorUtility.SetDirty(grass);
        }
    }

    private static int RebakeAllNavMeshes()
    {
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        int baked = 0;
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] == null) continue;
            surfaces[i].BuildNavMesh();
            EditorUtility.SetDirty(surfaces[i]);
            baked++;
        }
        return baked;
    }

    private static void SnapExistingResourceNodesToTerrain()
    {
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null) continue;
            Vector3 p = nodes[i].transform.position;
            // Nudge any existing tree/rock out of the P1 or Enemy flat clearings or river channel.
            float distP1 = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(Player1Origin.x, Player1Origin.z));
            if (distP1 < 22f && nodes[i].GetComponent<BerryBushRegrowth>() == null)
            {
                Vector2 dir = (new Vector2(p.x - Player1Origin.x, p.z - Player1Origin.z));
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
                dir.Normalize();
                p.x = Player1Origin.x + dir.x * 26f;
                p.z = Player1Origin.z + dir.y * 26f;
            }

            // Nudge any existing resource node out of the centered meandering river channel.
            float riverX = TerrainUtility.GetRiverCenterX(p.z);
            float riverDist = Mathf.Abs(p.x - riverX);
            if (riverDist < RiverHalfWidth + 6.5f)
            {
                float side = p.x >= riverX ? 1f : -1f;
                p.x = riverX + side * (RiverHalfWidth + 8.0f);
            }

            // Nudge any existing resource node out of both organic ponds.
            float pondSigned = TerrainUtility.GetSignedDistanceToNearestPond(p.x, p.z, out bool eastPond);
            if (pondSigned < 5.0f)
            {
                Vector3 pondC = eastPond ? TerrainUtility.EastPondCenter : TerrainUtility.PondCenter;
                Vector2 outDir = new Vector2(p.x - pondC.x, p.z - pondC.z);
                if (outDir.sqrMagnitude < 0.01f) outDir = Vector2.right;
                outDir.Normalize();
                float pushR = TerrainUtility.GetOrganicPondRadius(Mathf.Atan2(outDir.y, outDir.x), eastPond) + 6.5f;
                p.x = pondC.x + outDir.x * pushR;
                p.z = pondC.z + outDir.y * pushR;
            }
            p.y = TerrainUtility.SampleHeight(p);
            nodes[i].transform.position = p;
            EditorUtility.SetDirty(nodes[i].transform);
        }

        // Also re-ground all decorative environment props (ScenicRocks, ForestBushes, RiverFlora, Forest)
        // so nothing floats after terrain elevation changes or river recentering.
        string[] envGroups = { "ScenicRocks", "ForestBushes", "RiverFlora", "Forest", "JermesaRocks" };
        GameObject envGo = GameObject.Find("[Environment]");
        if (envGo != null)
        {
            for (int g = 0; g < envGroups.Length; g++)
            {
                Transform group = envGo.transform.Find(envGroups[g]);
                if (group == null) continue;
                bool isRockGroup = envGroups[g].Contains("Rock");

                for (int c = 0; c < group.childCount; c++)
                {
                    Transform item = group.GetChild(c);
                    if (item == null) continue;
                    Vector3 pos = item.position;

                    // Keep rocks and bushes out of the river channel and both organic ponds.
                    if (envGroups[g] != "RiverFlora")
                    {
                        float rX = TerrainUtility.GetRiverCenterX(pos.z);
                        if (Mathf.Abs(pos.x - rX) < RiverHalfWidth + 4.5f)
                        {
                            pos.x = rX + (pos.x >= rX ? 1f : -1f) * (RiverHalfWidth + 6.5f);
                        }

                        float pSigned = TerrainUtility.GetSignedDistanceToNearestPond(pos.x, pos.z, out bool isEast);
                        if (pSigned < 3.5f)
                        {
                            Vector3 pc = isEast ? TerrainUtility.EastPondCenter : TerrainUtility.PondCenter;
                            Vector2 outDir = new Vector2(pos.x - pc.x, pos.z - pc.z);
                            if (outDir.sqrMagnitude < 0.01f) outDir = Vector2.right;
                            outDir.Normalize();
                            float pushR = TerrainUtility.GetOrganicPondRadius(Mathf.Atan2(outDir.y, outDir.x), isEast) + 5.0f;
                            pos.x = pc.x + outDir.x * pushR;
                            pos.z = pc.z + outDir.y * pushR;
                        }
                    }

                    // Ground using renderer bounds bottom (sunk slightly on rocks so slopes never expose undersides).
                    float groundY = TerrainUtility.SampleHeight(pos);
                    Renderer rend = item.GetComponentInChildren<Renderer>();
                    float bottomOffset = rend != null ? (rend.bounds.min.y - item.position.y) : 0f;
                    pos.y = groundY - bottomOffset - (isRockGroup ? 0.18f : 0.02f);
                    item.position = pos;
                    EditorUtility.SetDirty(item);
                }
            }
        }
    }

    private static void ShiftAndSnap(Transform t, Vector3 shift, float yOffset)
    {
        Vector3 p = t.position + shift;
        p.y = TerrainUtility.SampleHeight(p) + yOffset;
        t.position = p;
        EditorUtility.SetDirty(t);
    }

    private static Mesh BuildRiverRibbonMesh(float minZ, float maxZ, int lengthSteps, int widthSteps, float halfW, float yHeight)
    {
        Mesh mesh = new Mesh { name = "RiverRibbonMesh256" };
        int cols = widthSteps + 1;
        int rows = lengthSteps + 1;
        Vector3[] verts = new Vector3[cols * rows];
        Vector2[] uvs = new Vector2[cols * rows];
        Vector3[] normals = new Vector3[cols * rows];

        for (int r = 0; r < rows; r++)
        {
            float tz = (float)r / lengthSteps;
            float wz = Mathf.Lerp(minZ, maxZ, tz);
            float cx = TerrainUtility.GetRiverCenterX(wz);

            // Compute perpendicular river cross-section vector so wide curves stay uniform width.
            float dXdZ = (TerrainUtility.GetRiverCenterX(wz + 0.5f) - TerrainUtility.GetRiverCenterX(wz - 0.5f));
            Vector2 perp = new Vector2(1f, -dXdZ).normalized;

            for (int c = 0; c < cols; c++)
            {
                float tx = (float)c / widthSteps;
                float across = Mathf.Lerp(-halfW, halfW, tx);
                float wx = cx + perp.x * across;
                float pz = wz + perp.y * across;
                int idx = r * cols + c;
                verts[idx] = new Vector3(wx, yHeight, pz);
                uvs[idx] = new Vector2(tx, tz * 24f);
                normals[idx] = Vector3.up;
            }
        }

        List<int> tris = new List<int>(lengthSteps * widthSteps * 6);
        for (int r = 0; r < lengthSteps; r++)
        {
            for (int c = 0; c < widthSteps; c++)
            {
                int a = r * cols + c;
                int b = a + 1;
                int d = a + cols;
                int e = d + 1;
                tris.Add(a); tris.Add(d); tris.Add(b);
                tris.Add(b); tris.Add(d); tris.Add(e);
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.normals = normals;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh SaveMeshAsset(Mesh mesh, string path)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            existing.Clear();
            existing.name = mesh.name;
            existing.vertices = mesh.vertices;
            existing.uv = mesh.uv;
            existing.normals = mesh.normals;
            existing.triangles = mesh.triangles;
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }
        else
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.0001f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }

    private static Material LoadOrCreateUrpMaterial(string assetPath, Shader urpLit, Color col)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            mat = new Material(urpLit) { color = col, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        else
        {
            mat.color = col;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }
        return mat;
    }

    private static Transform FindOrCreateGroup(string name, Transform parent)
    {
        if (parent == null)
        {
            GameObject existing = GameObject.Find(name);
            if (existing != null) return existing.transform;
            return new GameObject(name).transform;
        }
        Transform found = parent.Find(name);
        if (found != null) return found;
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child.transform;
    }
}
#endif
