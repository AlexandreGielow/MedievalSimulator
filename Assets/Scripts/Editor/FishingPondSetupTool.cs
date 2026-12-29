using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Sets up the Stylized Woodland Water, Eastern Fishing Pond, Swimming Fish, and Fisherman's Hut:
/// 1. Ensures Depth Texture & Opaque Texture are enabled in URP Pipeline Assets for clean shore foam.
/// 2. Creates M_StylizedWoodlandWater.mat cloned from One Click Add Water - Stylized Water Shader,
///    tuned to a natural woodland river/pond palette, and applies it to RiverWater & PondWater.
/// 3. Carves a natural pond basin near the eastern valley with TL_RiverbedPebbles shoreline,
///    flat western/southern building bank, PondWater plane, PondNavBlocker (Not Walkable), and NavMesh rebake.
/// 4. Generates a lightweight low-poly fish mesh and spawns a school of 7 swimming fish under [Environment]/Pond/FishSchool.
/// 5. Builds the Fisherman's Hut prefab (8W 4S, wooden jetty/dock + Medieval Village Pack barrels/tubs/net props,
///    water-bank placement validation, FishermanHutBuilding, ProducerBuffer StorageNode) and registers it in BuildBarHUD & SaveGameManager.
/// </summary>
public static class FishingPondSetupTool
{
    private const string SourceWaterMatPath = "Assets/Houidisoft technology/One Click Add Water -Stylized Water Shader/Resources/water.mat";
    private const string WoodlandWaterMatPath = "Assets/Materials/M_StylizedWoodlandWater.mat";
    private const string CalmPondWaterMatPath = "Assets/Materials/M_CalmPondWater.mat";
    private const string PondWaterMeshPath = "Assets/Terrain/PondWaterMesh.asset";
    private const string FishMeshPath = "Assets/Meshes/Resources/Mesh_PondFish.asset";
    private const string PackPrefabsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP";
    private const string HutPrefabPath = "Assets/Prefabs/Buildings/FishermanHut.prefab";
    private const string HutDefPath = "Assets/Data/Buildings/FishermanHut.asset";

    private const float PondRadiusX = 11.8f;
    private const float PondRadiusZ = 10.4f;
    private const float PondBottomY = -1.95f;

    [MenuItem("Tools/MedievalSimulator/Setup Fishing Pond, Stylized Water & Fisherman Hut")]
    public static void SetupFishingPondSystem()
    {
        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Materials/Buildings");
        EnsureFolder("Assets/Materials/Resources");
        EnsureFolder("Assets/Meshes/Resources");
        EnsureFolder("Assets/Terrain");
        EnsureFolder("Assets/Prefabs/Buildings");
        EnsureFolder("Assets/Data/Buildings");

        // 1. Ensure Depth Texture is enabled in URP assets for shore foam.
        EnsureUrpDepthTexture("Assets/Settings/PC_RPAsset.asset");
        EnsureUrpDepthTexture("Assets/Settings/Mobile_RPAsset.asset");

        // 2. Create/tune flowing River water & calm Pond water materials using Custom/URP/RiverWaterURP.
        Material riverWaterMat = CreateOrUpdateFlowingWaterMaterial(WoodlandWaterMatPath, isRiver: true);
        Material pondWaterMat = CreateOrUpdateFlowingWaterMaterial(CalmPondWaterMatPath, isRiver: false);

        // 3. Apply flowing river water to [Environment]/River/RiverWater.
        ApplyMaterialToRiverWater(riverWaterMat);

        // 4. Carve pond basin into Terrain, paint pebble shoreline, build PondWater & PondNavBlocker.
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        int nudgedTrees = 0;
        if (terrain != null && terrain.terrainData != null)
        {
            CarvePondIntoTerrain(terrain);
            BuildPondWaterAndFish(pondWaterMat);
            BuildPondNavBlocker(terrain);
            nudgedTrees = NudgeTreesOutOfPond();

            GrassSpawner grass = Object.FindAnyObjectByType<GrassSpawner>();
            if (grass != null)
            {
                grass.RebuildGrass();
                EditorUtility.SetDirty(grass);
            }

            NavMeshSurface surface = terrain.GetComponent<NavMeshSurface>();
            if (surface != null)
            {
                surface.BuildNavMesh();
                EditorUtility.SetDirty(surface);
            }
        }

        // 5. Build Fisherman's Hut prefab & BuildingDefinition, register in GameManager, regenerate icons.
        GameObject hutPrefab = BuildFishermanHutPrefab();
        BuildingDefinition hutDef = CreateOrUpdateFishermanHutDefinition(hutPrefab);
        WireHutIntoGameManager(hutDef);
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[FishingPondSetupTool] Applied Stylized Woodland Water to River & Pond, carved pond at {TerrainUtility.PondCenter} (nudged {nudgedTrees} trees), spawned 7 swimming fish, and created Fisherman's Hut (8W 4S).");
    }

    private static void EnsureUrpDepthTexture(string assetPath)
    {
        UniversalRenderPipelineAsset urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
        if (urp == null) return;
        urp.supportsCameraDepthTexture = true;
        urp.supportsCameraOpaqueTexture = true;
        EditorUtility.SetDirty(urp);
    }

    private static Material CreateOrUpdateFlowingWaterMaterial(string matPath, bool isRiver)
    {
        Shader waterShader = Shader.Find("Custom/URP/RiverWaterURP") ?? Shader.Find("Universal Render Pipeline/Lit");
        Material targetMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);

        if (targetMat == null)
        {
            targetMat = new Material(waterShader);
            AssetDatabase.CreateAsset(targetMat, matPath);
        }
        else
        {
            targetMat.shader = waterShader;
        }

        if (isRiver)
        {
            // Flowing woodland river: richer opacity, visible downstream current streaks, soft pebbled shore foam, sky reflection.
            SetColorIfPresent(targetMat, "_ShallowColor", new Color(0.14f, 0.36f, 0.35f, 0.84f));
            SetColorIfPresent(targetMat, "_DeepColor", new Color(0.04f, 0.17f, 0.24f, 0.97f));
            SetColorIfPresent(targetMat, "_FoamColor", new Color(0.86f, 0.92f, 0.90f, 0.72f));
            SetFloatIfPresent(targetMat, "_DepthFadeDistance", 1.55f);
            SetFloatIfPresent(targetMat, "_ShoreFoamDepth", 0.30f);
            SetFloatIfPresent(targetMat, "_FlowSpeed", 1.45f);
            SetFloatIfPresent(targetMat, "_StreakStrength", 0.26f);
            SetFloatIfPresent(targetMat, "_WaveScale", 0.55f);
            SetFloatIfPresent(targetMat, "_WaveStrength", 0.36f);
            SetFloatIfPresent(targetMat, "_SpecularPower", 96f);
            SetFloatIfPresent(targetMat, "_SpecularIntensity", 0.85f);
            SetFloatIfPresent(targetMat, "_FresnelStrength", 0.52f);
        }
        else
        {
            // Calm woodland fishing pond: rich teal-blue, gentle slow ripples, clear enough to spot swimming fish.
            SetColorIfPresent(targetMat, "_ShallowColor", new Color(0.13f, 0.35f, 0.33f, 0.76f));
            SetColorIfPresent(targetMat, "_DeepColor", new Color(0.04f, 0.16f, 0.22f, 0.93f));
            SetColorIfPresent(targetMat, "_FoamColor", new Color(0.84f, 0.90f, 0.88f, 0.52f));
            SetFloatIfPresent(targetMat, "_DepthFadeDistance", 1.85f);
            SetFloatIfPresent(targetMat, "_ShoreFoamDepth", 0.24f);
            SetFloatIfPresent(targetMat, "_FlowSpeed", 0.22f);
            SetFloatIfPresent(targetMat, "_StreakStrength", 0.04f);
            SetFloatIfPresent(targetMat, "_WaveScale", 0.45f);
            SetFloatIfPresent(targetMat, "_WaveStrength", 0.24f);
            SetFloatIfPresent(targetMat, "_SpecularPower", 110f);
            SetFloatIfPresent(targetMat, "_SpecularIntensity", 0.78f);
            SetFloatIfPresent(targetMat, "_FresnelStrength", 0.55f);
        }

        EditorUtility.SetDirty(targetMat);
        return targetMat;
    }

    private static void ApplyMaterialToRiverWater(Material waterMat)
    {
        if (waterMat == null) return;
        GameObject riverWater = GameObject.Find("[Environment]/River/RiverWater");
        if (riverWater == null)
        {
            riverWater = GameObject.Find("RiverWater");
        }

        if (riverWater != null)
        {
            MeshRenderer mr = riverWater.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = waterMat;
                EditorUtility.SetDirty(mr);
            }
        }
    }

    private static void CarvePondIntoTerrain(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;
        int res = td.heightmapResolution;
        Vector3 center = TerrainUtility.PondCenter;

        float[,] heights = td.GetHeights(0, 0, res, res);

        for (int zIdx = 0; zIdx < res; zIdx++)
        {
            float tz = (float)zIdx / (res - 1);
            float worldZ = origin.z + tz * size.z;

            for (int xIdx = 0; xIdx < res; xIdx++)
            {
                float tx = (float)xIdx / (res - 1);
                float worldX = origin.x + tx * size.x;

                float dx = (worldX - center.x) / PondRadiusX;
                float dz = (worldZ - center.z) / PondRadiusZ;
                float normDist = Mathf.Sqrt(dx * dx + dz * dz);

                if (normDist > 2.4f) continue;

                // Subtle organic edge wobble.
                float edgeNoise = (Mathf.PerlinNoise(worldX * 0.25f + 13.7f, worldZ * 0.25f + 41.2f) - 0.5f) * 0.16f;
                float effDist = normDist + edgeNoise;

                float currentWorldY = origin.y + heights[zIdx, xIdx] * size.y;

                // Gently flatten a clean building bank around the pond perimeter (especially western/southern edge).
                float bankT = 1f - SmoothStep(1.05f, 2.2f, effDist);
                float bankTargetY = 0.14f;
                float gradedY = Mathf.Lerp(currentWorldY, bankTargetY, bankT * 0.85f);

                // Smooth natural pond basin down to PondBottomY.
                float basinT = 1f - SmoothStep(0.28f, 1.08f, effDist);
                float trough = Mathf.Pow(Mathf.Clamp01(basinT), 1.35f);
                float bedJitter = (Mathf.PerlinNoise(worldX * 0.3f, worldZ * 0.3f) - 0.5f) * 0.12f;
                float carvedY = Mathf.Lerp(gradedY, PondBottomY + bedJitter, trough);

                heights[zIdx, xIdx] = Mathf.Clamp01((carvedY - origin.y) / size.y);
            }
        }

        td.SetHeights(0, 0, heights);

        // Paint TL_RiverbedPebbles (Layer 2) onto pond bed & shoreline without wiping existing layers.
        int alphaRes = td.alphamapResolution;
        int layerCount = td.alphamapLayers;
        if (layerCount >= 3)
        {
            float[,,] alphamaps = td.GetAlphamaps(0, 0, alphaRes, alphaRes);
            for (int zIdx = 0; zIdx < alphaRes; zIdx++)
            {
                float nz = (zIdx + 0.5f) / alphaRes;
                float worldZ = origin.z + nz * size.z;

                for (int xIdx = 0; xIdx < alphaRes; xIdx++)
                {
                    float nx = (xIdx + 0.5f) / alphaRes;
                    float worldX = origin.x + nx * size.x;

                    float dx = (worldX - center.x) / PondRadiusX;
                    float dz = (worldZ - center.z) / PondRadiusZ;
                    float normDist = Mathf.Sqrt(dx * dx + dz * dz);
                    if (normDist > 1.55f) continue;

                    float edgeNoise = (Mathf.PerlinNoise(worldX * 0.25f + 13.7f, worldZ * 0.25f + 41.2f) - 0.5f) * 0.16f;
                    float pebbleW = 1f - SmoothStep(0.86f, 1.35f, normDist + edgeNoise);

                    float worldY = origin.y + td.GetInterpolatedHeight(nx, nz);
                    if (worldY < TerrainUtility.WaterSurfaceY + 0.12f)
                    {
                        pebbleW = Mathf.Max(pebbleW, 0.94f);
                    }

                    pebbleW = Mathf.Clamp01(pebbleW);
                    if (pebbleW <= 0.01f) continue;

                    float existingPebble = alphamaps[zIdx, xIdx, 2];
                    float targetPebble = Mathf.Max(existingPebble, pebbleW);
                    float otherSum = 0f;
                    for (int l = 0; l < layerCount; l++)
                    {
                        if (l != 2) otherSum += alphamaps[zIdx, xIdx, l];
                    }

                    float rem = Mathf.Max(0f, 1f - targetPebble);
                    for (int l = 0; l < layerCount; l++)
                    {
                        if (l == 2)
                        {
                            alphamaps[zIdx, xIdx, l] = targetPebble;
                        }
                        else
                        {
                            alphamaps[zIdx, xIdx, l] = otherSum > 0.0001f ? (alphamaps[zIdx, xIdx, l] / otherSum) * rem : 0f;
                        }
                    }
                }
            }

            td.SetAlphamaps(0, 0, alphamaps);
        }

        EditorUtility.SetDirty(td);
        terrain.Flush();
    }

    private static void BuildPondWaterAndFish(Material waterMat)
    {
        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform oldPond = envRoot.Find("Pond");
        if (oldPond != null)
        {
            Object.DestroyImmediate(oldPond.gameObject);
        }

        GameObject pondGroup = new GameObject("Pond");
        pondGroup.transform.SetParent(envRoot, false);
        pondGroup.transform.position = new Vector3(TerrainUtility.PondCenter.x, 0f, TerrainUtility.PondCenter.z);

        // 1. Subdivided elliptical pond water mesh so vertex waves & shore foam look silky smooth.
        Mesh pondMesh = CreatePondDiscMesh(PondRadiusX + 0.85f, PondRadiusZ + 0.85f, rings: 8, segments: 32);
        SaveMeshAsset(pondMesh, PondWaterMeshPath);
        Mesh savedPondMesh = AssetDatabase.LoadAssetAtPath<Mesh>(PondWaterMeshPath);

        GameObject waterGo = new GameObject("PondWater");
        waterGo.transform.SetParent(pondGroup.transform, false);
        waterGo.transform.localPosition = new Vector3(0f, TerrainUtility.WaterSurfaceY, 0f);
        MeshFilter mf = waterGo.AddComponent<MeshFilter>();
        mf.sharedMesh = savedPondMesh;
        MeshRenderer mr = waterGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = waterMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;

        // 2. Low-poly swimming fish school beneath the pond surface.
        Mesh fishMesh = CreateLowPolyFishMesh();
        SaveMeshAsset(fishMesh, FishMeshPath);
        Mesh savedFishMesh = AssetDatabase.LoadAssetAtPath<Mesh>(FishMeshPath);

        Material silverFishMat = LoadOrCreateUrpMat("Assets/Materials/Resources/M_PondFish_Silver.mat", new Color(0.54f, 0.62f, 0.58f), 0.55f, 0.35f);
        Material copperFishMat = LoadOrCreateUrpMat("Assets/Materials/Resources/M_PondFish_Copper.mat", new Color(0.76f, 0.46f, 0.24f), 0.45f, 0.20f);

        GameObject schoolGo = new GameObject("FishSchool");
        schoolGo.transform.SetParent(pondGroup.transform, false);
        schoolGo.transform.localPosition = Vector3.zero;
        SwimmingFishSchool school = schoolGo.AddComponent<SwimmingFishSchool>();

        const int fishCount = 14;
        SwimmingFishSchool.FishOrbit[] orbits = new SwimmingFishSchool.FishOrbit[fishCount];
        for (int i = 0; i < fishCount; i++)
        {
            GameObject fish = new GameObject($"PondFish_{i + 1}");
            fish.transform.SetParent(schoolGo.transform, false);
            float fishScale = 0.85f + (i % 3) * 0.22f;
            fish.transform.localScale = Vector3.one * fishScale;

            MeshFilter fmf = fish.AddComponent<MeshFilter>();
            fmf.sharedMesh = savedFishMesh;
            MeshRenderer fmr = fish.AddComponent<MeshRenderer>();
            fmr.sharedMaterial = (i % 3 == 0) ? copperFishMat : silverFishMat;
            fmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float dirSign = (i % 2 == 0) ? 1f : -1f;
            orbits[i] = new SwimmingFishSchool.FishOrbit
            {
                fishTransform = fish.transform,
                radiusX = 2.4f + (i % 5) * 1.45f,
                radiusZ = 2.0f + ((i + 2) % 5) * 1.25f,
                speed = dirSign * (0.28f + (i % 4) * 0.08f),
                phase = i * 0.68f,
                depthBelowSurface = 0.24f + (i % 3) * 0.12f,
                figureEightAmp = (i % 2 == 0) ? 0.55f : 0.25f,
                wiggleSpeed = 7.0f + (i % 3) * 1.4f,
                wiggleAngle = 10f
            };
        }

        school.fishOrbits = orbits;
    }

    private static void BuildPondNavBlocker(Terrain terrain)
    {
        Transform existing = terrain.transform.Find("PondNavBlocker");
        if (existing != null)
        {
            Object.DestroyImmediate(existing.gameObject);
        }

        GameObject blocker = new GameObject("PondNavBlocker");
        blocker.transform.SetParent(terrain.transform, false);
        blocker.transform.position = new Vector3(TerrainUtility.PondCenter.x, TerrainUtility.WaterSurfaceY, TerrainUtility.PondCenter.z);

        // Capsule/Cylinder collider covering the deep center while keeping the flat shoreline bank walkable.
        CapsuleCollider col = blocker.AddComponent<CapsuleCollider>();
        col.radius = 9.8f;
        col.height = 3.2f;
        col.direction = 1;

        NavMeshModifier mod = blocker.AddComponent<NavMeshModifier>();
        mod.overrideArea = true;
        mod.area = 1; // Not Walkable
    }

    private static int NudgeTreesOutOfPond()
    {
        int moved = 0;
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Vector3 center = TerrainUtility.PondCenter;

        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null) continue;

            Vector3 p = n.transform.position;
            float dx = (p.x - center.x) / (PondRadiusX + 2.4f);
            float dz = (p.z - center.z) / (PondRadiusZ + 2.4f);
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d < 1.0f)
            {
                Vector2 push = new Vector2(p.x - center.x, p.z - center.z);
                if (push.sqrMagnitude < 0.01f) push = Vector2.left;
                push.Normalize();
                Vector3 newPos = new Vector3(center.x + push.x * (PondRadiusX + 3.6f), 0f, center.z + push.y * (PondRadiusZ + 3.6f));
                newPos.y = TerrainUtility.SampleHeight(newPos);
                n.transform.position = newPos;
                EditorUtility.SetDirty(n.transform);
                moved++;
            }
        }

        return moved;
    }

    private static GameObject BuildFishermanHutPrefab()
    {
        Material dockTimberMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_DockTimber.mat", new Color(0.42f, 0.28f, 0.16f), 0.12f, 0.0f);
        Material netMat = LoadOrCreateUrpMat("Assets/Materials/Buildings/M_FishingNet.mat", new Color(0.72f, 0.66f, 0.52f), 0.06f, 0.0f);

        GameObject root = new GameObject("FishermanHut");
        try
        {
            Vector3 footprint = new Vector3(4.4f, 3.4f, 4.8f);
            GameObject visual = new GameObject("BuildingVisual");
            visual.transform.SetParent(root.transform, false);

            // Rustic waterside cottage shifted slightly back (-Z) so the wooden jetty extends out over the water (+Z).
            GameObject houseModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{PackPrefabsRoot}/House_9_URP.prefab");
            if (houseModel != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(houseModel, visual.transform);
                if (PrefabUtility.IsPartOfAnyPrefab(inst))
                {
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                inst.name = "Model";
                StripColliders(inst);
                Bounds raw = ComputeLocalBounds(visual.transform, inst);
                float scale = Mathf.Min((footprint.x * 0.78f) / Mathf.Max(0.1f, raw.size.x), (footprint.z * 0.56f) / Mathf.Max(0.1f, raw.size.z));
                inst.transform.localScale = Vector3.one * scale;
                Bounds scaled = ComputeLocalBounds(visual.transform, inst);
                inst.transform.localPosition += new Vector3(-scaled.center.x, -scaled.min.y, -0.78f - scaled.center.z);
            }

            // Wooden jetty / fishing dock extending forward (+Z) out over the water bank.
            AddBoxPart(visual.transform, "DockDeck", new Vector3(0f, 0.18f, 1.95f), Vector3.zero, new Vector3(2.35f, 0.14f, 2.35f), dockTimberMat);
            AddBoxPart(visual.transform, "DockPiling_FL", new Vector3(-1.02f, -0.35f, 2.95f), Vector3.zero, new Vector3(0.20f, 1.25f, 0.20f), dockTimberMat);
            AddBoxPart(visual.transform, "DockPiling_FR", new Vector3( 1.02f, -0.35f, 2.95f), Vector3.zero, new Vector3(0.20f, 1.25f, 0.20f), dockTimberMat);
            AddBoxPart(visual.transform, "DockPiling_BL", new Vector3(-1.02f, -0.25f, 1.05f), Vector3.zero, new Vector3(0.20f, 1.05f, 0.20f), dockTimberMat);
            AddBoxPart(visual.transform, "DockPiling_BR", new Vector3( 1.02f, -0.25f, 1.05f), Vector3.zero, new Vector3(0.20f, 1.05f, 0.20f), dockTimberMat);

            // Drying net frame beside the dock.
            AddBoxPart(visual.transform, "NetPostL", new Vector3(-1.55f, 0.72f, 1.25f), Vector3.zero, new Vector3(0.10f, 1.45f, 0.10f), dockTimberMat);
            AddBoxPart(visual.transform, "NetPostR", new Vector3(-1.55f, 0.72f, 2.35f), Vector3.zero, new Vector3(0.10f, 1.45f, 0.10f), dockTimberMat);
            AddBoxPart(visual.transform, "NetCrossbar", new Vector3(-1.55f, 1.38f, 1.80f), Vector3.zero, new Vector3(0.10f, 0.10f, 1.22f), dockTimberMat);
            AddBoxPart(visual.transform, "HangingNet", new Vector3(-1.55f, 0.85f, 1.80f), new Vector3(0f, 0f, 6f), new Vector3(0.05f, 0.98f, 0.98f), netMat);

            // Medieval Village Pack Vol.1 barrels & fish tub accent props.
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Barrel_URP.prefab", "FishBarrel_1", new Vector3(1.48f, 0f, 1.15f), 12f, 0.85f);
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Tub_URP.prefab", "FishTub", new Vector3(1.52f, 0f, 1.85f), -25f, 0.62f);
            AttachProp(visual.transform, $"{PackPrefabsRoot}/Wooden_Bucket_URP.prefab", "BaitBucket", new Vector3(0.85f, 0.25f, 2.65f), 40f, 0.44f);

            // 2 Fisherman standing spots on the bank/dock facing out over the water.
            Transform[] spots = new Transform[2];
            Vector3[] offsets =
            {
                new Vector3(-0.45f, 0f, 1.65f),
                new Vector3( 0.55f, 0f, 1.65f)
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                GameObject spot = new GameObject($"FishingSpot_{i + 1}");
                spot.transform.SetParent(root.transform, false);
                spot.transform.localPosition = offsets[i];
                spots[i] = spot.transform;
            }

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.65f, 0.25f);
            col.size = new Vector3(4.3f, 3.3f, 4.6f);

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, 1.4f, -0.65f);
            obs.size = new Vector3(3.8f, 2.8f, 2.8f);
            obs.carving = true;

            EntityLevel lvl = root.AddComponent<EntityLevel>();
            lvl.level = 1;
            lvl.maxLevel = 3;

            Inventory inv = root.AddComponent<Inventory>();
            inv.maxCapacity = 16;

            StorageNode storage = root.AddComponent<StorageNode>();
            storage.role = StorageRole.ProducerBuffer;
            storage.acceptedResources = new[] { ResourceType.Food };
            storage.inventory = inv;
            storage.minPickupItems = 2;
            storage.pickupFillRatio = 0.25f;

            LandmarkInfo lm = root.AddComponent<LandmarkInfo>();
            lm.displayName = "Fisherman's Hut";
            lm.buildingDefinitionName = "Fisherman's Hut";
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;
            lm.landmarkInventory = inv;
            lm.upgradeWoodCosts = new[] { 4, 8 };
            lm.upgradePlanksCosts = new[] { 4, 6 };
            lm.upgradeCutStoneCosts = new[] { 0, 2 };
            lm.storageCapacityPerLevel = new[] { 16, 32, 50 };

            FishermanHutBuilding hut = root.AddComponent<FishermanHutBuilding>();
            hut.entityLevel = lvl;
            hut.bufferInventory = inv;
            hut.storageNode = storage;
            hut.catchDurationSeconds = 9f;
            hut.fishPerCycle = 2;
            hut.winterSpeedMultiplier = 0.65f;
            hut.fishingSpots = spots;

            SaveableEntity save = root.AddComponent<SaveableEntity>();
            save.EnsureId();

            return PrefabUtility.SaveAsPrefabAsset(root, HutPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static BuildingDefinition CreateOrUpdateFishermanHutDefinition(GameObject prefab)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(HutDefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, HutDefPath);
        }

        def.buildingName = "Fisherman's Hut";
        def.category = BuildingCategory.Economy;
        def.description = "Must be placed along a pond or river bank. Assigned Fishermen catch Fish (Food) for your village and unlock the 4th Food Variety bonus.";
        def.woodCost = 8;
        def.stoneCost = 4;
        def.ironCost = 0;
        def.planksCost = 0;
        def.ironIngotCost = 0;
        def.cutStoneCost = 0;
        def.footprintSize = new Vector3(4.4f, 3.4f, 4.8f);
        def.prefab = prefab;
        def.requiresWaterCrossing = false;
        def.requiresWaterBank = true;
        def.hasInventory = true;
        def.baseStorageCapacity = 16;
        def.maxLevel = 3;
        def.requiredTechId = string.Empty;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void WireHutIntoGameManager(BuildingDefinition hutDef)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null) return;

        BuildBarHUD hud = gm.GetComponent<BuildBarHUD>();
        if (hud != null)
        {
            if (hud.buildings == null) hud.buildings = new List<BuildingDefinition>();
            if (!hud.buildings.Contains(hutDef)) hud.buildings.Add(hutDef);
            EditorUtility.SetDirty(hud);
        }

        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            if (saveMgr.buildingDefinitions == null) saveMgr.buildingDefinitions = new List<BuildingDefinition>();
            if (!saveMgr.buildingDefinitions.Contains(hutDef)) saveMgr.buildingDefinitions.Add(hutDef);
            EditorUtility.SetDirty(saveMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static Mesh CreatePondDiscMesh(float rx, float rz, int rings, int segments)
    {
        Mesh mesh = new Mesh { name = "PondWaterMesh" };
        int vertCount = 1 + rings * segments;
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        Vector3[] normals = new Vector3[vertCount];

        verts[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0.5f);
        normals[0] = Vector3.up;

        int vi = 1;
        for (int r = 1; r <= rings; r++)
        {
            float t = (float)r / rings;
            for (int s = 0; s < segments; s++)
            {
                float angle = (Mathf.PI * 2f * s) / segments;
                float x = Mathf.Cos(angle) * rx * t;
                float z = Mathf.Sin(angle) * rz * t;
                verts[vi] = new Vector3(x, 0f, z);
                uvs[vi] = new Vector2(x * 0.08f, z * 0.08f);
                normals[vi] = Vector3.up;
                vi++;
            }
        }

        List<int> tris = new List<int>(segments * 3 + (rings - 1) * segments * 6);
        for (int s = 0; s < segments; s++)
        {
            int next = (s + 1) % segments;
            tris.Add(0);
            tris.Add(1 + next);
            tris.Add(1 + s);
        }

        for (int r = 1; r < rings; r++)
        {
            int innerStart = 1 + (r - 1) * segments;
            int outerStart = 1 + r * segments;
            for (int s = 0; s < segments; s++)
            {
                int next = (s + 1) % segments;
                int a = innerStart + s;
                int b = innerStart + next;
                int c = outerStart + s;
                int d = outerStart + next;
                tris.Add(a); tris.Add(b); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.normals = normals;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateLowPolyFishMesh()
    {
        Mesh mesh = new Mesh { name = "Mesh_PondFish" };
        // Simple streamlined diamond fish pointing along +Z with a forked tail fin.
        Vector3[] verts =
        {
            new Vector3( 0.00f,  0.00f,  0.24f), // 0: Nose
            new Vector3( 0.00f,  0.07f,  0.04f), // 1: Top ridge
            new Vector3( 0.00f, -0.06f,  0.04f), // 2: Belly
            new Vector3(-0.055f, 0.00f,  0.05f), // 3: Left flank
            new Vector3( 0.055f, 0.00f,  0.05f), // 4: Right flank
            new Vector3( 0.00f,  0.00f, -0.16f), // 5: Tail root
            new Vector3( 0.00f,  0.085f,-0.28f), // 6: Tail top tip
            new Vector3( 0.00f, -0.075f,-0.28f)  // 7: Tail bottom tip
        };

        int[] tris =
        {
            // Front body
            0, 1, 3,
            0, 4, 1,
            0, 3, 2,
            0, 2, 4,
            // Rear body
            1, 5, 3,
            1, 4, 5,
            2, 3, 5,
            2, 5, 4,
            // Tail fin (double-sided)
            5, 6, 7,
            5, 7, 6
        };

        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void SaveMeshAsset(Mesh mesh, string path)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
        }
        else
        {
            AssetDatabase.CreateAsset(mesh, path);
        }
    }

    private static void SetColorIfPresent(Material mat, string prop, Color value)
    {
        if (mat != null && mat.HasProperty(prop)) mat.SetColor(prop, value);
    }

    private static void SetFloatIfPresent(Material mat, string prop, float value)
    {
        if (mat != null && mat.HasProperty(prop)) mat.SetFloat(prop, value);
    }

    private static void AttachProp(Transform parent, string prefabPath, string name, Vector3 offset, float yaw, float targetHeight)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        if (PrefabUtility.IsPartOfAnyPrefab(inst))
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }

        inst.name = name;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = Vector3.one;
        StripColliders(inst);

        Bounds b = ComputeLocalBounds(parent, inst);
        float scale = targetHeight / Mathf.Max(0.05f, b.size.y);
        inst.transform.localScale = Vector3.one * scale;
        Bounds sb = ComputeLocalBounds(parent, inst);
        inst.transform.localPosition = new Vector3(offset.x - sb.center.x, offset.y - sb.min.y, offset.z - sb.center.z);
    }

    private static void AddBoxPart(Transform parent, string name, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = pos;
        part.transform.localEulerAngles = euler;
        part.transform.localScale = scale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Rigidbody r in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(r);
        foreach (Animator a in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
    }

    private static Bounds ComputeLocalBounds(Transform space, GameObject target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        bool hasAny = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.one);
        for (int i = 0; i < renderers.Length; i++)
        {
            Bounds wb = renderers[i].bounds;
            for (int cx = 0; cx < 2; cx++)
                for (int cy = 0; cy < 2; cy++)
                    for (int cz = 0; cz < 2; cz++)
                    {
                        Vector3 pt = space.InverseTransformPoint(new Vector3(cx == 0 ? wb.min.x : wb.max.x, cy == 0 ? wb.min.y : wb.max.y, cz == 0 ? wb.min.z : wb.max.z));
                        if (!hasAny) { result = new Bounds(pt, Vector3.zero); hasAny = true; }
                        else result.Encapsulate(pt);
                    }
        }
        return result;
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
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath)) return;
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
