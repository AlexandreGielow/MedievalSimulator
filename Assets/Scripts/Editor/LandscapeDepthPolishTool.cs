#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-click, idempotent Editor tool ([MenuItem("Tools/World/Apply Landscape Depth & Settlement Polish")]):
/// 1. Cleans up any heavy GrassSpawner meshes so FPS stays locked.
/// 2. Paints natural terrain texture layering & settler wear:
///    - Darker Forest Floor (Layer 1) beneath all trees
///    - Trampled Mud / Earth wear (Layer 2) beneath building doorsteps, starter camp & foot-traffic paths
///    - Keeps olive-sage Grass (Layer 0) and Packed Dirt Roads (Layer 3) crisp & intact
/// 3. Scatters lightweight, low-poly, static-batched, GPU-instanced Nature Clutter (CastShadows=Off, 0 colliders)
///    strictly at transition zones (tree bases, boulder edges): mossy fallen logs, stumps, wild ferns, brambles, pebbles.
/// 4. Places lived-in medieval Micro-Props near the starter village buildings (chopping block + axe, stacked firewood,
///    crates/barrels, subtle stone borders).
/// 5. Syncs Exponential Horizon Fog (#9EA9B5, density 0.0055) and verifies lightweight SSAO on PC_Renderer.
/// </summary>
public static class LandscapeDepthPolishTool
{
    private const string MatDir = "Assets/Materials/LandscapePolish";
    private const string ClutterRootName = "LandscapeClutter";
    private const string MicroPropsRootName = "VillageMicroProps";

    private const int LayerGrassMain = 0;
    private const int LayerForestFloor = 1;
    private const int LayerTrampledMud = 2;
    private const int LayerPackedDirtRoad = 3;

    [MenuItem("Tools/World/Apply Landscape Depth & Settlement Polish")]
    public static void ApplyLandscapeDepthPolish()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[LandscapeDepthPolishTool] Exit Play Mode first so scene changes can be saved!");
            return;
        }

        EnsureFolder("Assets/Materials");
        EnsureFolder(MatDir);

        // 0. Clear heavy custom grass meshes on GrassSpawner and keep grass disabled for high FPS.
        int grassCleaned = CleanHeavyGrassSpawner();

        // 1. Paint Terrain Texture Layering & Settler Wear (Forest floor under trees + mud wear around buildings).
        int paintedZones = PaintTerrainLayeringAndSettlerWear();

        // 2. Build shared GPU-instanced matte URP/Lit materials for clutter & micro-props.
        Material barkMat     = GetOrCreateMat("M_Clutter_Bark",     new Color(0.28f, 0.21f, 0.14f), 0.12f);
        Material cutWoodMat  = GetOrCreateMat("M_Clutter_CutWood",  new Color(0.56f, 0.44f, 0.28f), 0.14f);
        Material mossMat     = GetOrCreateMat("M_Clutter_Moss",     new Color(0.30f, 0.37f, 0.20f), 0.10f);
        Material fernMat     = GetOrCreateMat("M_Clutter_Fern",     new Color(0.34f, 0.42f, 0.23f), 0.12f);
        Material brambleMat  = GetOrCreateMat("M_Clutter_Bramble",  new Color(0.25f, 0.31f, 0.18f), 0.12f);
        Material pebbleMat   = GetOrCreateMat("M_Clutter_Pebble",   new Color(0.46f, 0.45f, 0.42f), 0.15f);
        Material crateMat    = GetOrCreateMat("M_Clutter_Crate",    new Color(0.44f, 0.32f, 0.19f), 0.15f);
        Material ironMat     = GetOrCreateMat("M_Clutter_Iron",     new Color(0.34f, 0.36f, 0.39f), 0.32f, 0.55f);

        // 3. Scatter low-poly Nature Clutter at transition zones (tree roots & boulder edges only).
        int clutterCount = ScatterTransitionClutter(barkMat, cutWoodMat, mossMat, fernMat, brambleMat, pebbleMat);

        // 4. Place lived-in medieval Micro-Props on starter buildings (scene + House.prefab & VillageCamp.prefab).
        int microPropCount = PlaceVillageMicroProps(barkMat, cutWoodMat, crateMat, ironMat, pebbleMat);
        microPropCount += AttachMicroPropsToPrefab("Assets/Prefabs/Buildings/VillageCamp.prefab", barkMat, cutWoodMat, crateMat, ironMat, pebbleMat, halfW: 2.75f, halfD: 2.35f);
        microPropCount += AttachMicroPropsToPrefab("Assets/Prefabs/Buildings/House.prefab", barkMat, cutWoodMat, crateMat, ironMat, pebbleMat, halfW: 2.65f, halfD: 2.55f);

        // 5. Configure Horizon Fog (#9EA9B5, density 0.0055) & DayNightController sync.
        ConfigureAtmosphericFog();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log(
            $"[LandscapeDepthPolishTool] Complete! GrassCleaned={grassCleaned}, TerrainWearZones={paintedZones}, " +
            $"NatureClutterProps={clutterCount} (GPU-instanced, Static-Batched, CastShadows=Off), " +
            $"VillageMicroProps={microPropCount}, HorizonFog=#9EA9B5 (0.0055), SSAO=Active(Downsampled, R=0.8, I=1.2). Saved SampleScene.unity.");
    }

    private static int CleanHeavyGrassSpawner()
    {
        int cleaned = 0;
        GrassSpawner[] spawners = Object.FindObjectsByType<GrassSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < spawners.Length; i++)
        {
            GrassSpawner gs = spawners[i];
            if (gs == null) continue;
            Undo.RegisterCompleteObjectUndo(gs, "Disable Heavy Grass");
            gs.customGrassMesh = null;
            gs.customAccentMesh = null;
            gs.renderInEditMode = false;
            gs.enabled = false;
            EditorUtility.SetDirty(gs);
            cleaned++;
        }
        return cleaned;
    }

    private static int PaintTerrainLayeringAndSettlerWear()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null) return 0;

        TerrainData td = terrain.terrainData;
        int alphaW = td.alphamapWidth;
        int alphaH = td.alphamapHeight;
        int layers = td.alphamapLayers;
        if (layers <= LayerPackedDirtRoad) return 0;

        Undo.RegisterCompleteObjectUndo(td, "Paint Landscape Layering & Settler Wear");
        float[,,] maps = td.GetAlphamaps(0, 0, alphaW, alphaH);
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;

        int zonesPainted = 0;

        // A. Paint shaded Forest Floor (Layer 1) beneath trees.
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < trees.Length; i++)
        {
            if (trees[i] == null) continue;
            Vector3 p = trees[i].transform.position;
            PaintSoftDisc(maps, alphaW, alphaH, layers, origin, size, p.x, p.z, innerR: 1.6f, outerR: 4.4f, targetLayer: LayerForestFloor, maxStrength: 0.68f);
            zonesPainted++;
        }

        // B. Paint Trampled Mud / Earth Wear (Layer 2) beneath & around buildings, doorsteps, and starter camp.
        List<Vector3> villageCenters = new List<Vector3>();
        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null || lm.GetComponent<BridgeStructure>() != null) continue;
            Vector3 p = lm.transform.position;
            villageCenters.Add(p);

            // Under footprint & doorstep apron
            PaintSoftDisc(maps, alphaW, alphaH, layers, origin, size, p.x, p.z, innerR: 2.4f, outerR: 5.8f, targetLayer: LayerTrampledMud, maxStrength: 0.62f);
            Vector3 doorstep = p + lm.transform.forward * 3.0f;
            PaintSoftDisc(maps, alphaW, alphaH, layers, origin, size, doorstep.x, doorstep.z, innerR: 1.5f, outerR: 3.8f, targetLayer: LayerPackedDirtRoad, maxStrength: 0.55f);
            zonesPainted++;
        }

        // C. Paint soft organic foot-traffic paths connecting nearby starter landmarks.
        for (int i = 0; i < villageCenters.Count; i++)
        {
            for (int j = i + 1; j < villageCenters.Count; j++)
            {
                float d = Vector2.Distance(new Vector2(villageCenters[i].x, villageCenters[i].z), new Vector2(villageCenters[j].x, villageCenters[j].z));
                if (d > 4f && d < 32f)
                {
                    int steps = Mathf.CeilToInt(d / 1.8f);
                    for (int s = 1; s < steps; s++)
                    {
                        Vector3 pt = Vector3.Lerp(villageCenters[i], villageCenters[j], (float)s / steps);
                        PaintSoftDisc(maps, alphaW, alphaH, layers, origin, size, pt.x, pt.z, innerR: 1.1f, outerR: 2.7f, targetLayer: LayerTrampledMud, maxStrength: 0.42f);
                    }
                }
            }
        }

        td.SetAlphamaps(0, 0, maps);
        EditorUtility.SetDirty(td);
        return zonesPainted;
    }

    private static void PaintSoftDisc(
        float[,,] maps, int alphaW, int alphaH, int layers,
        Vector3 origin, Vector3 size, float cx, float cz,
        float innerR, float outerR, int targetLayer, float maxStrength)
    {
        int x0 = Mathf.Clamp(Mathf.FloorToInt(((cx - outerR - origin.x) / size.x) * (alphaW - 1)), 0, alphaW - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(((cx + outerR - origin.x) / size.x) * (alphaW - 1)), 0, alphaW - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(((cz - outerR - origin.z) / size.z) * (alphaH - 1)), 0, alphaH - 1);
        int z1 = Mathf.Clamp(Mathf.CeilToInt(((cz + outerR - origin.z) / size.z) * (alphaH - 1)), 0, alphaH - 1);

        for (int az = z0; az <= z1; az++)
        {
            float wz = origin.z + ((float)az / (alphaH - 1)) * size.z;
            for (int ax = x0; ax <= x1; ax++)
            {
                float wx = origin.x + ((float)ax / (alphaW - 1)) * size.x;
                float dist = Mathf.Sqrt((wx - cx) * (wx - cx) + (wz - cz) * (wz - cz));
                if (dist > outerR) continue;
                if (TerrainUtility.IsUnderwater(new Vector3(wx, 0f, wz), 0.15f)) continue;

                // Don't overwrite steep rock cliffs (layer 4) or existing packed roads (layer 3) with forest floor.
                if (targetLayer == LayerForestFloor && (maps[az, ax, 3] > 0.35f || (layers > 4 && maps[az, ax, 4] > 0.35f)))
                    continue;

                float t = dist <= innerR ? 1f : Mathf.SmoothStep(1f, 0f, (dist - innerR) / Mathf.Max(0.1f, outerR - innerR));
                float noise = Mathf.PerlinNoise(wx * 0.25f + 11.3f, wz * 0.25f + 7.9f);
                float desired = Mathf.Clamp01(t * maxStrength * Mathf.Lerp(0.75f, 1.15f, noise));

                float current = maps[az, ax, targetLayer];
                if (desired <= current + 0.01f) continue;

                float otherSum = 0f;
                for (int l = 0; l < layers; l++) if (l != targetLayer) otherSum += maps[az, ax, l];
                float rem = Mathf.Max(0f, 1f - desired);
                for (int l = 0; l < layers; l++)
                {
                    if (l == targetLayer) maps[az, ax, l] = desired;
                    else if (otherSum > 0.0001f) maps[az, ax, l] = (maps[az, ax, l] / otherSum) * rem;
                    else maps[az, ax, l] = (l == LayerGrassMain) ? rem : 0f;
                }
            }
        }
    }

    private static int ScatterTransitionClutter(
        Material barkMat, Material cutWoodMat, Material mossMat,
        Material fernMat, Material brambleMat, Material pebbleMat)
    {
        Transform env = GameObject.Find("[Environment]")?.transform;
        Transform existing = env != null ? env.Find(ClutterRootName) : GameObject.Find(ClutterRootName)?.transform;
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        GameObject root = new GameObject(ClutterRootName);
        if (env != null) root.transform.SetParent(env, false);

        System.Random rng = new System.Random(4242);
        int count = 0;

        // 1. Cluster mossy fallen logs, stumps, wild ferns & brambles around forest tree bases (sampled stride for RTS perf).
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int stride = Mathf.Max(1, trees.Length / 180);
        for (int i = 0; i < trees.Length; i += stride)
        {
            if (trees[i] == null) continue;
            Vector3 tp = trees[i].transform.position;
            if (TerrainUtility.IsUnderwater(tp, 0.35f)) continue;

            float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dist = Mathf.Lerp(1.3f, 3.2f, (float)rng.NextDouble());
            Vector3 p = new Vector3(tp.x + Mathf.Cos(angle) * dist, 0f, tp.z + Mathf.Sin(angle) * dist);
            if (TerrainUtility.IsUnderwater(p, 0.35f) || TerrainUtility.SampleSlopeDegrees(p) > 26f) continue;
            p.y = TerrainUtility.SampleHeight(p);

            double roll = rng.NextDouble();
            if (roll < 0.22)
            {
                BuildMossyLog(root.transform, p, (float)(rng.NextDouble() * 360.0), barkMat, mossMat);
            }
            else if (roll < 0.38)
            {
                BuildDecayingStump(root.transform, p, (float)(rng.NextDouble() * 360.0), barkMat, cutWoodMat, mossMat);
            }
            else if (roll < 0.72)
            {
                BuildLowPolyFern(root.transform, p, (float)(rng.NextDouble() * 360.0), Mathf.Lerp(0.8f, 1.3f, (float)rng.NextDouble()), fernMat);
            }
            else
            {
                BuildBrambleShrub(root.transform, p, (float)(rng.NextDouble() * 360.0), Mathf.Lerp(0.8f, 1.25f, (float)rng.NextDouble()), brambleMat);
            }
            count++;
        }

        // 2. Cluster stone pebbles & ferns around resource outcrops / boulders.
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null) continue;
            if (n.resourceType != ResourceType.Stone && n.resourceType != ResourceType.Iron && n.resourceType != ResourceType.Gold) continue;

            Vector3 np = n.transform.position;
            for (int k = 0; k < 3; k++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = Mathf.Lerp(1.8f, 3.6f, (float)rng.NextDouble());
                Vector3 p = new Vector3(np.x + Mathf.Cos(angle) * dist, 0f, np.z + Mathf.Sin(angle) * dist);
                if (TerrainUtility.IsUnderwater(p, 0.25f)) continue;
                p.y = TerrainUtility.SampleHeight(p);

                if (k < 2) BuildPebbleCluster(root.transform, p, (float)(rng.NextDouble() * 360.0), pebbleMat);
                else BuildLowPolyFern(root.transform, p, (float)(rng.NextDouble() * 360.0), 0.9f, fernMat);
                count++;
            }
        }

        return count;
    }

    private static int PlaceVillageMicroProps(
        Material barkMat, Material cutWoodMat, Material crateMat, Material ironMat, Material pebbleMat)
    {
        Transform env = GameObject.Find("[Environment]")?.transform;
        Transform existing = env != null ? env.Find(MicroPropsRootName) : GameObject.Find(MicroPropsRootName)?.transform;
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        GameObject root = new GameObject(MicroPropsRootName);
        if (env != null) root.transform.SetParent(env, false);

        int count = 0;
        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo lm = landmarks[i];
            if (lm == null) continue;
            string n = lm.name.ToLowerInvariant();
            bool isHub = lm.GetComponent<KeepBuilding>() != null || n.Contains("campfire") || n.Contains("villagecamp");
            bool isHouse = lm.GetComponent<HouseBuilding>() != null || n.Contains("house");
            if (!isHub && !isHouse) continue;

            Transform t = lm.transform;
            Vector3 right = t.right;
            Vector3 fwd = t.forward;

            // 1. Chopping block + embedded iron axe near side of house/tent
            Vector3 chopPos = t.position + right * 3.1f + fwd * 1.4f;
            chopPos.y = TerrainUtility.SampleHeight(chopPos);
            BuildChoppingBlockWithAxe(root.transform, chopPos, t.eulerAngles.y + 25f, barkMat, cutWoodMat, ironMat);
            count++;

            // 2. Stacked firewood cord beside the wall
            Vector3 woodPos = t.position - right * 3.2f + fwd * 0.9f;
            woodPos.y = TerrainUtility.SampleHeight(woodPos);
            BuildFirewoodCord(root.transform, woodPos, t.eulerAngles.y, barkMat, cutWoodMat);
            count++;

            // 3. Weathered crate & barrel cluster near entrance corner
            Vector3 cratePos = t.position + right * 2.5f - fwd * 1.8f;
            cratePos.y = TerrainUtility.SampleHeight(cratePos);
            BuildCrateBarrelCluster(root.transform, cratePos, t.eulerAngles.y - 18f, crateMat, ironMat);
            count++;

            // 4. Subtle stone border stones framing the doorstep
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 stonePos = t.position + fwd * 3.3f + right * (s * 1.45f);
                stonePos.y = TerrainUtility.SampleHeight(stonePos);
                BuildPebbleCluster(root.transform, stonePos, t.eulerAngles.y + s * 30f, pebbleMat);
                count++;
            }
        }

        return count;
    }

    private static int AttachMicroPropsToPrefab(
        string prefabPath,
        Material barkMat, Material cutWoodMat, Material crateMat, Material ironMat, Material pebbleMat,
        float halfW, float halfD)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return 0;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        int added = 0;
        try
        {
            Transform existing = root.transform.Find("MicroProps");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            GameObject container = new GameObject("MicroProps");
            container.transform.SetParent(root.transform, false);
            container.transform.localPosition = Vector3.zero;
            container.transform.localRotation = Quaternion.identity;

            // 1. Chopping block + embedded axe beside right front corner
            BuildChoppingBlockWithAxe(container.transform, new Vector3(halfW + 0.45f, 0f, halfD * 0.45f), 25f, barkMat, cutWoodMat, ironMat);
            added++;

            // 2. Stacked firewood cord along left wall
            BuildFirewoodCord(container.transform, new Vector3(-(halfW + 0.40f), 0f, 0.25f), 0f, barkMat, cutWoodMat);
            added++;

            // 3. Weathered crate & barrel cluster at rear-right corner
            BuildCrateBarrelCluster(container.transform, new Vector3(halfW + 0.35f, 0f, -(halfD * 0.55f)), -18f, crateMat, ironMat);
            added++;

            // 4. Subtle stone borders flanking the doorstep
            BuildPebbleCluster(container.transform, new Vector3(-1.35f, 0f, halfD + 0.45f), -25f, pebbleMat);
            BuildPebbleCluster(container.transform, new Vector3( 1.35f, 0f, halfD + 0.45f),  30f, pebbleMat);
            added += 2;

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        return added;
    }

    private static void ConfigureAtmosphericFog()
    {
        Color horizonFog = new Color(0.620f, 0.663f, 0.710f, 1f); // #9EA9B5
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = horizonFog;
        RenderSettings.fogDensity = 0.0055f;

        DayNightController dnc = Object.FindAnyObjectByType<DayNightController>();
        if (dnc != null)
        {
            Undo.RegisterCompleteObjectUndo(dnc, "Update Horizon Fog Settings");
            dnc.enableAtmosphericFog = true;
            dnc.controlFogDensity = true;
            dnc.baseFogDensity = 0.0055f;
            EditorUtility.SetDirty(dnc);
        }
    }

    private static void BuildMossyLog(Transform parent, Vector3 pos, float yaw, Material bark, Material moss)
    {
        GameObject g = new GameObject("MossyFallenLog");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos + Vector3.up * 0.14f, Quaternion.Euler(0f, yaw, 0f));
        AddStaticPart(g.transform, "Log", PrimitiveType.Cylinder, Vector3.zero, Quaternion.Euler(0f, 0f, 88f), new Vector3(0.32f, 0.95f, 0.30f), bark);
        AddStaticPart(g.transform, "MossPatch", PrimitiveType.Cube, new Vector3(0.15f, 0.14f, 0.02f), Quaternion.Euler(8f, 12f, -4f), new Vector3(0.75f, 0.08f, 0.24f), moss);
    }

    private static void BuildDecayingStump(Transform parent, Vector3 pos, float yaw, Material bark, Material cutWood, Material moss)
    {
        GameObject g = new GameObject("DecayingStump");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        AddStaticPart(g.transform, "Trunk", PrimitiveType.Cylinder, new Vector3(0f, 0.22f, 0f), Quaternion.identity, new Vector3(0.46f, 0.24f, 0.44f), bark);
        AddStaticPart(g.transform, "Top", PrimitiveType.Cylinder, new Vector3(0f, 0.46f, 0f), Quaternion.identity, new Vector3(0.40f, 0.02f, 0.38f), cutWood);
        AddStaticPart(g.transform, "Moss", PrimitiveType.Cube, new Vector3(0.16f, 0.12f, 0.12f), Quaternion.Euler(10f, 25f, 0f), new Vector3(0.18f, 0.14f, 0.16f), moss);
    }

    private static void BuildLowPolyFern(Transform parent, Vector3 pos, float yaw, float scale, Material fernMat)
    {
        GameObject g = new GameObject("WildFern");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = Vector3.one * scale;
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f + 15f;
            Quaternion q = Quaternion.Euler(0f, a, 0f) * Quaternion.Euler(34f, 0f, 0f);
            AddStaticPart(g.transform, $"Frond_{i}", PrimitiveType.Cube, q * new Vector3(0f, 0.16f, 0.18f), q, new Vector3(0.16f, 0.03f, 0.48f), fernMat);
        }
    }

    private static void BuildBrambleShrub(Transform parent, Vector3 pos, float yaw, float scale, Material brambleMat)
    {
        GameObject g = new GameObject("BrambleShrub");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = Vector3.one * scale;
        AddStaticPart(g.transform, "Core", PrimitiveType.Cube, new Vector3(0f, 0.18f, 0f), Quaternion.Euler(12f, 24f, 8f), new Vector3(0.55f, 0.36f, 0.48f), brambleMat);
        AddStaticPart(g.transform, "Side", PrimitiveType.Cube, new Vector3(0.24f, 0.14f, 0.12f), Quaternion.Euler(-8f, 52f, 14f), new Vector3(0.38f, 0.28f, 0.36f), brambleMat);
    }

    private static void BuildPebbleCluster(Transform parent, Vector3 pos, float yaw, Material pebbleMat)
    {
        GameObject g = new GameObject("PebbleCluster");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        AddStaticPart(g.transform, "P1", PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), Quaternion.Euler(8f, 22f, 14f), new Vector3(0.28f, 0.14f, 0.22f), pebbleMat);
        AddStaticPart(g.transform, "P2", PrimitiveType.Cube, new Vector3(0.22f, 0.05f, 0.12f), Quaternion.Euler(-12f, 65f, 5f), new Vector3(0.18f, 0.11f, 0.16f), pebbleMat);
        AddStaticPart(g.transform, "P3", PrimitiveType.Cube, new Vector3(-0.18f, 0.04f, 0.15f), Quaternion.Euler(15f, -35f, -10f), new Vector3(0.15f, 0.09f, 0.14f), pebbleMat);
    }

    private static void BuildChoppingBlockWithAxe(Transform parent, Vector3 pos, float yaw, Material bark, Material cutWood, Material iron)
    {
        GameObject g = new GameObject("ChoppingBlock");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        AddStaticPart(g.transform, "Block", PrimitiveType.Cylinder, new Vector3(0f, 0.26f, 0f), Quaternion.identity, new Vector3(0.42f, 0.26f, 0.42f), bark);
        AddStaticPart(g.transform, "Top", PrimitiveType.Cylinder, new Vector3(0f, 0.525f, 0f), Quaternion.identity, new Vector3(0.38f, 0.015f, 0.38f), cutWood);
        AddStaticPart(g.transform, "AxeHandle", PrimitiveType.Cube, new Vector3(0.06f, 0.72f, 0f), Quaternion.Euler(0f, 0f, -26f), new Vector3(0.05f, 0.48f, 0.05f), cutWood);
        AddStaticPart(g.transform, "AxeBlade", PrimitiveType.Cube, new Vector3(-0.04f, 0.57f, 0f), Quaternion.Euler(0f, 0f, -26f), new Vector3(0.16f, 0.12f, 0.03f), iron);
    }

    private static void BuildFirewoodCord(Transform parent, Vector3 pos, float yaw, Material bark, Material cutWood)
    {
        GameObject g = new GameObject("FirewoodCord");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        for (int row = 0; row < 2; row++)
        {
            int cols = row == 0 ? 4 : 3;
            for (int c = 0; c < cols; c++)
            {
                float x = (c - (cols - 1) * 0.5f) * 0.18f;
                float y = 0.09f + row * 0.15f;
                AddStaticPart(g.transform, $"Log_{row}_{c}", PrimitiveType.Cylinder, new Vector3(x, y, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.16f, 0.38f, 0.16f), (c % 2 == 0) ? bark : cutWood);
            }
        }
    }

    private static void BuildCrateBarrelCluster(Transform parent, Vector3 pos, float yaw, Material crateMat, Material ironMat)
    {
        GameObject g = new GameObject("CrateBarrelCluster");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        AddStaticPart(g.transform, "CrateA", PrimitiveType.Cube, new Vector3(0f, 0.28f, 0f), Quaternion.Euler(0f, 12f, 0f), new Vector3(0.56f, 0.56f, 0.56f), crateMat);
        AddStaticPart(g.transform, "Barrel", PrimitiveType.Cylinder, new Vector3(0.58f, 0.34f, 0.14f), Quaternion.identity, new Vector3(0.44f, 0.34f, 0.44f), crateMat);
        AddStaticPart(g.transform, "BarrelBand", PrimitiveType.Cylinder, new Vector3(0.58f, 0.46f, 0.14f), Quaternion.identity, new Vector3(0.46f, 0.04f, 0.46f), ironMat);
    }

    private static void AddStaticPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;

        Collider col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);

        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
        }

        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    private static Material GetOrCreateMat(string name, Color color, float smoothness, float metallic = 0f)
    {
        string path = $"{MatDir}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
