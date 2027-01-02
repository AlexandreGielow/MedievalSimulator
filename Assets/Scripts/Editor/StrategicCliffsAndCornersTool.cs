#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click idempotent Editor tool ([MenuItem("Tools/World/Setup Strategic Cliffs & 4-Corner Villages")]):
/// 1. Builds Assets/Prefabs/Environment/CraggyDetailedWideCliff.prefab from Meshy_AI_Detailed_Wide_Cliff
///    using a neutral CliffVisual scale holder (preventing -90 deg FBX axis-swap distortion) so its
///    sheer craggy face points along +Z and its flat top edge sits flush along -Z at +5.35m.
/// 2. Sculpts terraced elevated corner plateaus (NW, NE, SW) leveled flush with the back top of each
///    cliff wall, with smooth ~14 deg walkable ramps in the gaps between cliff segments, plus elevated
///    canyon bluffs behind the West Creek & East Creek cliff lines (leaving creek beds open).
/// 3. Paints slope-based CliffRock / Earth splatmaps on steep sculpted slopes so ramp shoulders blend
///    naturally without stretched vertical grass.
/// 4. Chains CraggyDetailedWideCliff modules along all 13 red-line tactical segments consistently facing
///    outward toward the lower terrain, clears overlapping trees, re-snaps all scene trees/nodes/landmarks
///    onto the sculpted terrain, relocates P1/P2 bases into the corners, rebakes NavMeshSurface, and saves.
/// </summary>
public static class StrategicCliffsAndCornersTool
{
    private const string CliffFbxDir = "Assets/Environment/Rocks/Detailed_Wide_Cliff_20261213_texture_fbx/Meshy_AI_Detailed_Wide_Cliff_20261213_texture_fbx";
    private const string CliffFbxPath = CliffFbxDir + "/Meshy_AI_Detailed_Wide_Cliff_20261213_texture.fbx";
    private const string CliffAlbedoPath = CliffFbxDir + "/Meshy_AI_Detailed_Wide_Cliff_20261213_texture.png";
    private const string CliffNormalPath = CliffFbxDir + "/Meshy_AI_Detailed_Wide_Cliff_20261213_texture_normal.png";

    private const string CliffMatPath = "Assets/Materials/M_CraggyDetailedWideCliff_URP.mat";
    private const string CliffPrefabDir = "Assets/Prefabs/Environment";
    private const string CliffPrefabPath = CliffPrefabDir + "/CraggyDetailedWideCliff.prefab";

    // Balanced retaining-wall proportions (world-space X=width, Y=height, Z=front-to-back thickness).
    private const float ModuleLength = 16.0f;
    private const float ModuleHeight = 6.2f;
    private const float ModuleDepth = 6.0f;
    private const float EmbedDepth = 0.85f;

    // Flat top of cliff sits at (ModuleHeight - EmbedDepth) = +5.35m above seatY.
    // Terrain behind the cliff is leveled flush at +5.20m (15cm stone lip, zero Z-fighting).
    private const float TerraceStepHeight = 5.20f;

    private struct CliffSegmentSpec
    {
        public string name;
        public Vector2 startXZ;
        public Vector2 endXZ;
        public Vector2 lowerSideHintXZ; // Point on the LOWER (valley/creek) side so +Z sheer face points toward it.
        public int cornerGroup;         // 0=NW, 1=NE, 2=SW, -1=Creek canyon wall

        public CliffSegmentSpec(string n, Vector2 a, Vector2 b, Vector2 lowerHint, int group)
        {
            name = n;
            startXZ = a;
            endXZ = b;
            lowerSideHintXZ = lowerHint;
            cornerGroup = group;
        }
    }

    // Exact 13 red-line cliff segments mapped from the 480x480m Tactical Map (worldMin=-228, worldMax=+228).
    private static readonly CliffSegmentSpec[] RedLineCliffSegments =
    {
        // NW Corner defensive arc (enclosing P3 NW plateau at -178, +192) -> faces valley (0,0)
        new CliffSegmentSpec("NW_Arc_1", new Vector2(-219f,  155f), new Vector2(-185f,  155f), Vector2.zero, 0),
        new CliffSegmentSpec("NW_Arc_2", new Vector2(-176f,  164f), new Vector2(-153f,  182f), Vector2.zero, 0),
        new CliffSegmentSpec("NW_Arc_3", new Vector2(-130f,  187f), new Vector2(-130f,  223f), Vector2.zero, 0),

        // NE Corner defensive arc (enclosing P2 NE plateau at +178, +192) -> faces valley (0,0)
        new CliffSegmentSpec("NE_Arc_1", new Vector2( 112f,  205f), new Vector2( 128f,  182f), Vector2.zero, 1),
        new CliffSegmentSpec("NE_Arc_2", new Vector2( 144f,  173f), new Vector2( 176f,  169f), Vector2.zero, 1),
        new CliffSegmentSpec("NE_Arc_3", new Vector2( 185f,  150f), new Vector2( 226f,  146f), Vector2.zero, 1),

        // SW Corner defensive arc (enclosing P1 SW plateau at -178, -192) -> faces valley (0,0)
        new CliffSegmentSpec("SW_Arc_1", new Vector2(-214f, -166f), new Vector2(-182f, -166f), Vector2.zero, 2),
        new CliffSegmentSpec("SW_Arc_2", new Vector2(-146f, -178f), new Vector2(-128f, -196f), Vector2.zero, 2),
        new CliffSegmentSpec("SW_Arc_3", new Vector2(-107f, -192f), new Vector2( -98f, -223f), Vector2.zero, 2),

        // West Creek canyon walls (flanking SouthwestBrook near left edge; channel stays low & open)
        new CliffSegmentSpec("WestCreek_North", new Vector2(-207f, -14f), new Vector2(-173f, -21f), new Vector2(-190f, -24f), -1),
        new CliffSegmentSpec("WestCreek_South", new Vector2(-205f, -27f), new Vector2(-178f, -36f), new Vector2(-190f, -24f), -1),

        // East Creek canyon walls (flanking EastCreek near right edge; channel stays low & open)
        new CliffSegmentSpec("EastCreek_North", new Vector2( 180f, -84f), new Vector2( 210f, -84f), new Vector2( 195f, -92f), -1),
        new CliffSegmentSpec("EastCreek_South", new Vector2( 180f, -100f), new Vector2( 210f, -100f), new Vector2( 195f, -92f), -1),
    };

    private struct PolySeg
    {
        public Vector2 a;
        public Vector2 b;
        public bool isCliff;

        public PolySeg(Vector2 start, Vector2 end, bool cliff)
        {
            a = start;
            b = end;
            isCliff = cliff;
        }
    }

    private struct CornerPlateauSpec
    {
        public string name;
        public Vector2 mapCornerXZ;
        public PolySeg[] boundarySegments; // Ordered from map-edge-1 to map-edge-2
        public Vector2[] closedPolygon;    // Closed polygon enclosing the raised corner plateau
    }

    private static CornerPlateauSpec[] BuildCornerPlateauSpecs()
    {
        // NW Corner (-240, +240)
        PolySeg[] nwSegs =
        {
            new PolySeg(new Vector2(-244f, 155f), new Vector2(-219f, 155f), false),
            new PolySeg(new Vector2(-219f, 155f), new Vector2(-185f, 155f), true),   // NW_Arc_1
            new PolySeg(new Vector2(-185f, 155f), new Vector2(-176f, 164f), false),  // Ramp 1
            new PolySeg(new Vector2(-176f, 164f), new Vector2(-153f, 182f), true),   // NW_Arc_2
            new PolySeg(new Vector2(-153f, 182f), new Vector2(-130f, 187f), false),  // Ramp 2
            new PolySeg(new Vector2(-130f, 187f), new Vector2(-130f, 223f), true),   // NW_Arc_3
            new PolySeg(new Vector2(-130f, 223f), new Vector2(-130f, 244f), false),
        };

        // NE Corner (+240, +240)
        PolySeg[] neSegs =
        {
            new PolySeg(new Vector2(112f, 244f), new Vector2(112f, 205f), false),
            new PolySeg(new Vector2(112f, 205f), new Vector2(128f, 182f), true),     // NE_Arc_1
            new PolySeg(new Vector2(128f, 182f), new Vector2(144f, 173f), false),    // Ramp 1
            new PolySeg(new Vector2(144f, 173f), new Vector2(176f, 169f), true),     // NE_Arc_2
            new PolySeg(new Vector2(176f, 169f), new Vector2(185f, 150f), false),    // Ramp 2
            new PolySeg(new Vector2(185f, 150f), new Vector2(226f, 146f), true),     // NE_Arc_3
            new PolySeg(new Vector2(226f, 146f), new Vector2(244f, 146f), false),
        };

        // SW Corner (-240, -240)
        PolySeg[] swSegs =
        {
            new PolySeg(new Vector2(-244f, -166f), new Vector2(-214f, -166f), false),
            new PolySeg(new Vector2(-214f, -166f), new Vector2(-182f, -166f), true), // SW_Arc_1
            new PolySeg(new Vector2(-182f, -166f), new Vector2(-146f, -178f), false),// Ramp 1
            new PolySeg(new Vector2(-146f, -178f), new Vector2(-128f, -196f), true), // SW_Arc_2
            new PolySeg(new Vector2(-128f, -196f), new Vector2(-107f, -192f), false),// Ramp 2
            new PolySeg(new Vector2(-107f, -192f), new Vector2( -98f, -223f), true), // SW_Arc_3
            new PolySeg(new Vector2( -98f, -223f), new Vector2( -98f, -244f), false),
        };

        return new[]
        {
            MakeCornerSpec("NW_Plateau", new Vector2(-244f,  244f), nwSegs),
            MakeCornerSpec("NE_Plateau", new Vector2( 244f,  244f), neSegs),
            MakeCornerSpec("SW_Plateau", new Vector2(-244f, -244f), swSegs),
        };
    }

    private static CornerPlateauSpec MakeCornerSpec(string name, Vector2 cornerPt, PolySeg[] segs)
    {
        List<Vector2> poly = new List<Vector2>(segs.Length + 2);
        for (int i = 0; i < segs.Length; i++)
        {
            poly.Add(segs[i].a);
        }
        poly.Add(segs[segs.Length - 1].b);
        poly.Add(cornerPt);

        return new CornerPlateauSpec
        {
            name = name,
            mapCornerXZ = cornerPt,
            boundarySegments = segs,
            closedPolygon = poly.ToArray()
        };
    }

    [MenuItem("Tools/World/Setup Strategic Cliffs & 4-Corner Villages")]
    public static void SetupCliffsAndCorners()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[StrategicCliffsAndCornersTool] Exit Play Mode before modifying scene cliffs and corners!");
            return;
        }

        // 1. Build/update modular CraggyDetailedWideCliff prefab (fixed axis scale + flush top).
        GameObject cliffPrefab = BuildOrUpdateCliffPrefab();
        if (cliffPrefab == null) return;

        // 2. Sculpt terraced corner plateaus (NW, NE, SW) + canyon bluffs behind West/East creeks + SE base.
        float[] segmentSeatY = SculptTerracedCliffTerrain();

        // 3. Place cliff chains flush with the terraced rim, all facing outward toward lower terrain.
        int placedModules = PlaceStrategicCliffs(cliffPrefab, segmentSeatY);

        // 4. Relocate P1 starter villagers to SW plateau, P2 EnemySpawnCamp to NE plateau, seed corner veins & ground all props/rocks.
        RelocateVillagesToCorners();
        int seededVeins = SeedCornerBaseResourceVeins();
        int snappedProps = ResnapAllSceneObjectsToTerrain();

        // 5. Rebake NavMesh across the 480x480m map.
        int rebaked = 0;
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Exclude);
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null && surfaces[i].isActiveAndEnabled)
            {
                surfaces[i].BuildNavMesh();
                rebaked++;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log($"[StrategicCliffsAndCornersTool] Complete! Built CraggyDetailedWideCliff.prefab, sculpted terraced plateaus flush behind all {RedLineCliffSegments.Length} cliff lines ({placedModules} cliff modules), seeded {seededVeins} corner resource vein(s), grounded {snappedProps} rocks/props/trees, relocated P1/P2 bases into corners, and rebaked {rebaked} NavMeshSurface(s).");
    }

    [MenuItem("Tools/World/Fix Floating Rocks & Seed Corner Base Veins")]
    public static void FixFloatingRocksAndSeedCornerVeins()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[StrategicCliffsAndCornersTool] Exit Play Mode before grounding rocks and seeding corner veins!");
            return;
        }

        int seeded = SeedCornerBaseResourceVeins();
        int snapped = ResnapAllSceneObjectsToTerrain();

        int rebaked = 0;
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Exclude);
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null && surfaces[i].isActiveAndEnabled)
            {
                surfaces[i].BuildNavMesh();
                rebaked++;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log($"[StrategicCliffsAndCornersTool] Grounded {snapped} rocks/props/nodes/trees (zero floating rocks), seeded {seeded} corner resource vein(s) (Stone/Iron/Gold near all 4 player bases), and rebaked {rebaked} NavMeshSurface(s).");
    }

    private static GameObject BuildOrUpdateCliffPrefab()
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(CliffFbxPath);
        if (fbx == null)
        {
            Debug.LogError($"[StrategicCliffsAndCornersTool] Missing Detailed Wide Cliff FBX at {CliffFbxPath}.");
            return null;
        }

        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Prefabs");
        EnsureFolder(CliffPrefabDir);

        ConfigureTexture(CliffAlbedoPath, isNormal: false);
        ConfigureTexture(CliffNormalPath, isNormal: true);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(CliffMatPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, CliffMatPath);
        }

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(CliffAlbedoPath);
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(CliffNormalPath);
        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
        }
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.90f);
        }
        mat.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.90f, 1f));
        mat.SetFloat("_Metallic", 0.02f);
        mat.SetFloat("_Smoothness", 0.14f);
        mat.DisableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", Color.black);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);

        GameObject root = new GameObject("CraggyDetailedWideCliff");
        root.isStatic = true;

        // Neutral unrotated scale holder prevents Blender -90 deg X FBX local-axis swap between Y and Z.
        GameObject visualHolder = new GameObject("CliffVisual");
        visualHolder.transform.SetParent(root.transform, false);
        visualHolder.isStatic = true;

        GameObject meshInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visualHolder.transform);
        if (meshInst == null) meshInst = Object.Instantiate(fbx, visualHolder.transform);
        meshInst.name = "CliffMesh";
        meshInst.isStatic = true;

        foreach (Collider c in meshInst.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        Renderer[] rends = meshInst.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            rends[i].sharedMaterial = mat;
            rends[i].gameObject.isStatic = true;
        }

        Bounds rawBounds = ComputeBounds(visualHolder);
        bool hasBounds = rawBounds.size.sqrMagnitude > 0.0001f;

        // Ensure widest horizontal axis sits along local +X so chaining modules end-to-end is clean.
        if (hasBounds && rawBounds.size.z > rawBounds.size.x * 1.15f)
        {
            visualHolder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            rawBounds = ComputeBounds(visualHolder);
        }

        if (hasBounds && rawBounds.size.x > 0.01f && rawBounds.size.y > 0.01f && rawBounds.size.z > 0.01f)
        {
            visualHolder.transform.localScale = new Vector3(
                ModuleLength / rawBounds.size.x,
                ModuleHeight / rawBounds.size.y,
                ModuleDepth / rawBounds.size.z);

            Bounds fitted = ComputeBounds(visualHolder);
            // Embed EmbedDepth (0.85m) below root Y=0 so flat cliff top sits at +5.35m and underside never floats.
            visualHolder.transform.localPosition -= new Vector3(
                fitted.center.x,
                fitted.min.y + EmbedDepth,
                fitted.center.z);
        }

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, (ModuleHeight - EmbedDepth) * 0.5f, 0f);
        box.size = new Vector3(ModuleLength * 0.96f, ModuleHeight, ModuleDepth * 0.92f);

        // Carve NavMesh across the cliff face & drop-off while leaving the rear plateau rim cleanly walkable.
        NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = new Vector3(0f, (ModuleHeight - EmbedDepth) * 0.5f, ModuleDepth * 0.08f);
        obs.size = new Vector3(ModuleLength * 0.98f, ModuleHeight, ModuleDepth * 0.80f);
        obs.carving = true;
        obs.carveOnlyStationary = true;

        PrefabUtility.SaveAsPrefabAsset(root, CliffPrefabPath);
        Object.DestroyImmediate(root);

        return AssetDatabase.LoadAssetAtPath<GameObject>(CliffPrefabPath);
    }

    /// <summary>
    /// Sculpts:
    /// - 3 elevated corner citadel plateaus (NW, NE, SW) leveled flush with the top of each cliff wall,
    ///   with smooth ~14 deg walkable ramps in the gaps between cliff arcs.
    /// - Elevated canyon bluffs behind the 4 West/East creek cliff lines (leaving creek beds carved low).
    /// - A clean buildable plateau for the SE corner (P4).
    /// - Slope-based CliffRock/Earth splatmap repaint across the newly sculpted slopes.
    /// Returns the lower-floor seatY for each of the 13 cliff segments so every rock top sits flush!
    /// </summary>
    private static float[] SculptTerracedCliffTerrain()
    {
        float[] segmentSeatY = new float[RedLineCliffSegments.Length];
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null) return segmentSeatY;

        TerrainData td = terrain.terrainData;
        int res = td.heightmapResolution;
        float[,] origHeights = td.GetHeights(0, 0, res, res);
        float[,] newHeights = (float[,])origHeights.Clone();
        Vector3 origin = terrain.transform.position;
        Vector3 size = td.size;
        float invMaxY = 1f / Mathf.Max(0.01f, size.y);

        // --- A. Sculpt NW, NE, SW Corner Citadel Plateaus ---
        CornerPlateauSpec[] corners = BuildCornerPlateauSpecs();
        float[] cornerLowerY = new float[corners.Length];

        for (int c = 0; c < corners.Length; c++)
        {
            CornerPlateauSpec spec = corners[c];

            // Sample untouched valley elevation ~24m in front of each cliff arc (idempotent across runs!).
            float sumY = 0f;
            int countY = 0;
            for (int s = 0; s < spec.boundarySegments.Length; s++)
            {
                if (!spec.boundarySegments[s].isCliff) continue;
                Vector2 mid = 0.5f * (spec.boundarySegments[s].a + spec.boundarySegments[s].b);
                Vector2 outward = ComputeOutwardNormal(spec.boundarySegments[s].a, spec.boundarySegments[s].b, Vector2.zero);
                Vector2 probe = mid + outward * 24f;
                float py = SampleGridHeight(origHeights, res, origin, size, probe.x, probe.y);
                if (py > TerrainUtility.WaterSurfaceY + 0.3f)
                {
                    sumY += py;
                    countY++;
                }
            }

            float lowerY = countY > 0 ? Mathf.Clamp(sumY / countY, 1.2f, 10.5f) : 3.2f;
            float plateauY = lowerY + TerraceStepHeight;
            cornerLowerY[c] = lowerY;

            // Compute padded bounding box around closed corner polygon.
            float minWX = float.MaxValue, maxWX = float.MinValue;
            float minWZ = float.MaxValue, maxWZ = float.MinValue;
            for (int i = 0; i < spec.closedPolygon.Length; i++)
            {
                Vector2 v = spec.closedPolygon[i];
                if (v.x < minWX) minWX = v.x;
                if (v.x > maxWX) maxWX = v.x;
                if (v.y < minWZ) minWZ = v.y;
                if (v.y > maxWZ) maxWZ = v.y;
            }
            const float pad = 34f;
            int ixMin = Mathf.Max(0, Mathf.FloorToInt(((minWX - pad) - origin.x) / size.x * (res - 1)));
            int ixMax = Mathf.Min(res - 1, Mathf.CeilToInt(((maxWX + pad) - origin.x) / size.x * (res - 1)));
            int izMin = Mathf.Max(0, Mathf.FloorToInt(((minWZ - pad) - origin.z) / size.z * (res - 1)));
            int izMax = Mathf.Min(res - 1, Mathf.CeilToInt(((maxWZ + pad) - origin.z) / size.z * (res - 1)));

            for (int iz = izMin; iz <= izMax; iz++)
            {
                float wz = origin.z + ((float)iz / (res - 1)) * size.z;
                for (int ix = ixMin; ix <= ixMax; ix++)
                {
                    float wx = origin.x + ((float)ix / (res - 1)) * size.x;
                    Vector2 p = new Vector2(wx, wz);

                    float origY = origin.y + origHeights[iz, ix] * size.y;
                    // Never fill in river/pond/creek water channels.
                    if (origY < TerrainUtility.WaterSurfaceY + 0.15f) continue;

                    bool isInside = IsPointInPolygon(p, spec.closedPolygon);

                    // Compute shortest distance to boundary polyline + smooth Gaussian-blended transition width
                    // (1.5m razor drop hidden inside cliff rocks; 11.5m gentle ramp through open gaps!).
                    float minDist = float.MaxValue;
                    float wSum = 0f;
                    float halfTransSum = 0f;
                    const float sigmaSq = 28.0f; // ~5.3m smooth shoulder blend where cliff ends meet ramps

                    for (int s = 0; s < spec.boundarySegments.Length; s++)
                    {
                        PolySeg seg = spec.boundarySegments[s];
                        float d = DistancePointToSegment(p, seg.a, seg.b);
                        if (d < minDist) minDist = d;

                        float w = Mathf.Exp(-(d * d) / (2f * sigmaSq));
                        float segHalfTrans = seg.isCliff ? 1.55f : 11.5f;
                        wSum += w;
                        halfTransSum += w * segHalfTrans;
                    }

                    if (!isInside && minDist > pad) continue;

                    float halfTrans = wSum > 0.0001f ? (halfTransSum / wSum) : 6.0f;
                    float signedDist = isInside ? minDist : -minDist;

                    // 1.0 = flat upper plateau behind cliffs; 0.0 = lower valley apron in front of cliffs.
                    float plateauT = SmoothStep(-halfTrans, +halfTrans, signedDist);
                    float targetY = Mathf.Lerp(lowerY, plateauY, plateauT);

                    // Full sculpt everywhere inside the plateau and along the cliff/ramp apron,
                    // then smoothly fade back into existing valley hills outward from the cliff foot.
                    float effectMask = isInside
                        ? 1.0f
                        : 1.0f - SmoothStep(halfTrans + 3.0f, halfTrans + 20.0f, minDist);

                    if (effectMask <= 0.0001f) continue;

                    float finalY = Mathf.Lerp(origY, targetY, effectMask);
                    newHeights[iz, ix] = Mathf.Clamp01((finalY - origin.y) * invMaxY);
                }
            }
        }

        // --- B. Sculpt Elevated Canyon Bluffs Behind West Creek & East Creek Cliff Walls ---
        for (int s = 0; s < RedLineCliffSegments.Length; s++)
        {
            CliffSegmentSpec seg = RedLineCliffSegments[s];
            if (seg.cornerGroup >= 0)
            {
                segmentSeatY[s] = cornerLowerY[seg.cornerGroup];
                continue;
            }

            // Creek bank lower elevation sits cleanly above creek water (-0.35m) on the dry bank ledge.
            float lowerY = 0.45f;
            float bluffY = lowerY + TerraceStepHeight;
            segmentSeatY[s] = lowerY;

            Vector2 delta = seg.endXZ - seg.startXZ;
            float segLen = delta.magnitude;
            if (segLen < 0.5f) continue;
            Vector2 dir = delta / segLen;
            Vector2 outward = ComputeOutwardNormal(seg.startXZ, seg.endXZ, seg.lowerSideHintXZ);
            Vector2 inward = -outward; // Behind the cliff rock, away from the creek!

            // Bounding box around segment extending 38m behind (highland side) and 8m in front (creek bank).
            float minWX = Mathf.Min(seg.startXZ.x, seg.endXZ.x) - 42f;
            float maxWX = Mathf.Max(seg.startXZ.x, seg.endXZ.x) + 42f;
            float minWZ = Mathf.Min(seg.startXZ.y, seg.endXZ.y) - 42f;
            float maxWZ = Mathf.Max(seg.startXZ.y, seg.endXZ.y) + 42f;

            int ixMin = Mathf.Max(0, Mathf.FloorToInt((minWX - origin.x) / size.x * (res - 1)));
            int ixMax = Mathf.Min(res - 1, Mathf.CeilToInt((maxWX - origin.x) / size.x * (res - 1)));
            int izMin = Mathf.Max(0, Mathf.FloorToInt((minWZ - origin.z) / size.z * (res - 1)));
            int izMax = Mathf.Min(res - 1, Mathf.CeilToInt((maxWZ - origin.z) / size.z * (res - 1)));

            for (int iz = izMin; iz <= izMax; iz++)
            {
                float wz = origin.z + ((float)iz / (res - 1)) * size.z;
                for (int ix = ixMin; ix <= ixMax; ix++)
                {
                    float wx = origin.x + ((float)ix / (res - 1)) * size.x;

                    // Keep the shallow crossable creek channel completely unobstructed!
                    float tribDist = TerrainUtility.GetNearestTributaryDistance(wx, wz, out float tribHalfW, out _);
                    if (tribDist < tribHalfW + 1.4f) continue;

                    Vector2 rel = new Vector2(wx, wz) - seg.startXZ;
                    float along = Vector2.Dot(rel, dir);
                    float backDist = Vector2.Dot(rel, inward); // >0 = behind cliff (high bluff), <0 = toward creek

                    if (backDist < -5.0f || backDist > 36.0f) continue;
                    if (along < -15.0f || along > segLen + 15.0f) continue;

                    // Smooth longitudinal envelope tapering nicely past cliff endcaps.
                    float endOvershoot = along < 0f ? -along : (along > segLen ? along - segLen : 0f);
                    float alongEnv = 1f - SmoothStep(0.5f, 14.0f, endOvershoot);
                    if (alongEnv <= 0.001f) continue;

                    // Sharp rise hidden inside the 6m rock body (backDist -1.5m -> +1.5m),
                    // flat terrace behind (+1.5m -> +15m), then smooth blend back into highland rim (+15m -> +36m).
                    float riseT = SmoothStep(-1.5f, 1.5f, backDist);
                    float backFade = 1f - SmoothStep(15.0f, 36.0f, backDist);
                    float creekSafe = SmoothStep(tribHalfW + 1.4f, tribHalfW + 3.2f, tribDist);

                    float targetY = Mathf.Lerp(lowerY, bluffY, riseT);
                    float weight = alongEnv * backFade * creekSafe;
                    if (backDist < 0f)
                    {
                        weight *= (1f - SmoothStep(1.8f, 4.8f, -backDist));
                    }

                    if (weight <= 0.001f) continue;

                    float currY = origin.y + newHeights[iz, ix] * size.y;
                    float finalY = Mathf.Lerp(currY, targetY, weight);
                    newHeights[iz, ix] = Mathf.Clamp01((finalY - origin.y) * invMaxY);
                }
            }
        }

        // --- C. Flatten Clean Buildable Plateau for P4 SE Corner (+178, -192) ---
        {
            Vector2 seCenter = new Vector2(FactionUtility.Player4CornerXZ.x, FactionUtility.Player4CornerXZ.z);
            float seTargetY = Mathf.Max(1.0f, SampleGridHeight(newHeights, res, origin, size, seCenter.x, seCenter.y));
            float seNorm = Mathf.Clamp01((seTargetY - origin.y) * invMaxY);
            const float flatR = 26f;
            const float blendR = 46f;

            int ixMin = Mathf.Max(0, Mathf.FloorToInt(((seCenter.x - blendR) - origin.x) / size.x * (res - 1)));
            int ixMax = Mathf.Min(res - 1, Mathf.CeilToInt(((seCenter.x + blendR) - origin.x) / size.x * (res - 1)));
            int izMin = Mathf.Max(0, Mathf.FloorToInt(((seCenter.y - blendR) - origin.z) / size.z * (res - 1)));
            int izMax = Mathf.Min(res - 1, Mathf.CeilToInt(((seCenter.y + blendR) - origin.z) / size.z * (res - 1)));

            for (int iz = izMin; iz <= izMax; iz++)
            {
                float wz = origin.z + ((float)iz / (res - 1)) * size.z;
                for (int ix = ixMin; ix <= ixMax; ix++)
                {
                    float wx = origin.x + ((float)ix / (res - 1)) * size.x;
                    float d = Vector2.Distance(new Vector2(wx, wz), seCenter);
                    if (d >= blendR) continue;
                    float w = d <= flatR ? 1f : 1f - SmoothStep(flatR, blendR, d);
                    newHeights[iz, ix] = Mathf.Lerp(newHeights[iz, ix], seNorm, w);
                }
            }
        }

        Undo.RegisterCompleteObjectUndo(td, "Sculpt Terraced Cliff Plateaus");
        td.SetHeights(0, 0, newHeights);
        terrain.Flush();

        // --- D. Paint CliffRock & Earth on Newly Sculpted Steep Slopes (No Stretched Grass!) ---
        PaintCliffSlopeTextures(terrain);
        EditorUtility.SetDirty(td);

        return segmentSeatY;
    }

    private static void PaintCliffSlopeTextures(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        int aRes = td.alphamapResolution;
        int layers = td.alphamapLayers;
        if (layers <= 4) return; // Need Layer 4 (TL_CliffRock)

        float[,,] alphas = td.GetAlphamaps(0, 0, aRes, aRes);
        bool hasEarth = layers > 5;

        for (int z = 0; z < aRes; z++)
        {
            float tz = (z + 0.5f) / aRes;
            for (int x = 0; x < aRes; x++)
            {
                float tx = (x + 0.5f) / aRes;
                float slope = td.GetSteepness(tx, tz);
                if (slope < 13f) continue;

                // Preserve Layer 3 (DirtRoad) if painted.
                float roadW = alphas[z, x, 3];
                float avail = Mathf.Max(0f, 1f - roadW);
                if (avail <= 0.02f) continue;

                float cliffW = SmoothStep(18f, 29f, slope) * 0.94f;
                float earthW = hasEarth ? SmoothStep(13f, 21f, slope) * (1f - cliffW) * 0.55f : 0f;
                float blendIn = Mathf.Clamp01(cliffW + earthW);
                if (blendIn <= 0.01f) continue;

                // Blend existing non-road layers down and inject CliffRock (layer 4) & Earth (layer 5).
                float keepScale = 1f - blendIn;
                for (int l = 0; l < layers; l++)
                {
                    if (l == 3) continue;
                    alphas[z, x, l] *= keepScale;
                }
                alphas[z, x, 4] += cliffW * avail;
                if (hasEarth) alphas[z, x, 5] += earthW * avail;

                // Normalize non-road weights to exact avail.
                float sum = 0f;
                for (int l = 0; l < layers; l++)
                {
                    if (l == 3) continue;
                    sum += alphas[z, x, l];
                }
                if (sum > 0.0001f)
                {
                    float inv = avail / sum;
                    for (int l = 0; l < layers; l++)
                    {
                        if (l == 3) continue;
                        alphas[z, x, l] *= inv;
                    }
                }
            }
        }

        td.SetAlphamaps(0, 0, alphas);
        terrain.Flush();
    }

    private static int PlaceStrategicCliffs(GameObject cliffPrefab, float[] segmentSeatY)
    {
        GameObject envRoot = GameObject.Find("[Environment]");
        Transform existing = envRoot != null
            ? envRoot.transform.Find("StrategicCliffs")
            : GameObject.Find("StrategicCliffs")?.transform;

        if (existing != null)
        {
            Object.DestroyImmediate(existing.gameObject);
        }

        GameObject container = new GameObject("StrategicCliffs");
        if (envRoot != null) container.transform.SetParent(envRoot.transform, false);
        container.isStatic = true;

        System.Random rng = new System.Random(20270102);
        int totalPlaced = 0;

        for (int s = 0; s < RedLineCliffSegments.Length; s++)
        {
            CliffSegmentSpec seg = RedLineCliffSegments[s];
            Vector2 delta = seg.endXZ - seg.startXZ;
            float segLen = delta.magnitude;
            if (segLen < 1f) continue;

            // Chain modules with ~2.2m overlap so cliff walls are airtight with zero daylight seams.
            float step = ModuleLength - 2.2f;
            int count = Mathf.Max(1, Mathf.CeilToInt(segLen / step));
            float actualStep = segLen / count;

            // Outward normal points from raised plateau toward lower valley/creek -> matches prefab +Z sheer face!
            Vector2 outward = ComputeOutwardNormal(seg.startXZ, seg.endXZ, seg.lowerSideHintXZ);
            Quaternion baseRot = Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y), Vector3.up);

            float seatY = (segmentSeatY != null && s < segmentSeatY.Length)
                ? segmentSeatY[s]
                : TerrainUtility.SampleHeight(new Vector3(seg.startXZ.x, 0f, seg.startXZ.y));

            GameObject segGroup = new GameObject(seg.name);
            segGroup.transform.SetParent(container.transform, false);
            segGroup.isStatic = true;

            for (int i = 0; i < count; i++)
            {
                float frac = (i + 0.5f) / count;
                Vector2 pt = Vector2.Lerp(seg.startXZ, seg.endXZ, frac);

                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(cliffPrefab, segGroup.transform);
                inst.name = $"{seg.name}_{i + 1}";
                inst.isStatic = true;

                // Keep EVERY module facing outward (no 180 deg flip!) and uniform Y-height so the flat top
                // forms one continuous level rim flush with the raised plateau behind it.
                float jitterYaw = (float)(rng.NextDouble() * 2.4 - 1.2);
                float scaleX = Mathf.Max(0.88f, (actualStep + 2.4f) / ModuleLength);
                float scaleY = 1.0f + (float)(rng.NextDouble() * 0.03 - 0.015);
                float scaleZ = 1.0f + (float)(rng.NextDouble() * 0.08 - 0.04);

                inst.transform.position = new Vector3(pt.x, seatY, pt.y);
                inst.transform.rotation = baseRot * Quaternion.Euler(0f, jitterYaw, 0f);
                inst.transform.localScale = new Vector3(scaleX, scaleY, scaleZ);

                ClearTreesNear(new Vector3(pt.x, seatY, pt.y), 7.5f);
                totalPlaced++;
            }
        }

        return totalPlaced;
    }

    private static void RelocateVillagesToCorners()
    {
        Vector3 p1Pos = FactionUtility.GetCornerBasePosition(FactionUtility.Player1FactionId);
        Vector3 p2Pos = FactionUtility.GetCornerBasePosition(FactionUtility.Player2FactionId);
        Vector3 p3Pos = FactionUtility.GetCornerBasePosition(FactionUtility.Player3FactionId);
        Vector3 p4Pos = FactionUtility.GetCornerBasePosition(FactionUtility.Player4FactionId);

        // Clear trees inside each corner clearing so players have clean flat space to build Town Center & houses.
        ClearTreesNear(p1Pos, 22f);
        ClearTreesNear(p2Pos, 22f);
        ClearTreesNear(p3Pos, 22f);
        ClearTreesNear(p4Pos, 22f);

        // Create/update 4-player corner anchors for future 4P multiplayer.
        GameObject envRoot = GameObject.Find("[Environment]");
        Transform anchorRoot = envRoot != null ? envRoot.transform.Find("SpawnAnchors") : GameObject.Find("SpawnAnchors")?.transform;
        if (anchorRoot == null)
        {
            GameObject ar = new GameObject("SpawnAnchors");
            if (envRoot != null) ar.transform.SetParent(envRoot.transform, false);
            anchorRoot = ar.transform;
        }
        UpsertAnchor(anchorRoot, "P1_Corner_SW", p1Pos);
        UpsertAnchor(anchorRoot, "P2_Corner_NE", p2Pos);
        UpsertAnchor(anchorRoot, "P3_Corner_NW", p3Pos);
        UpsertAnchor(anchorRoot, "P4_Corner_SE", p4Pos);

        // Move starter P1 villagers onto the SW elevated plateau.
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include);
        Vector3[] offsets =
        {
            new Vector3(-2.4f, 0f, -1.8f),
            new Vector3( 2.4f, 0f, -1.6f),
            new Vector3( 0.0f, 0f,  2.4f),
            new Vector3(-2.8f, 0f,  2.0f),
            new Vector3( 2.8f, 0f,  2.0f)
        };
        int p1Idx = 0;
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || v.factionId != FactionUtility.Player1FactionId) continue;
            Vector3 dest = p1Pos + offsets[p1Idx % offsets.Length];
            dest.y = TerrainUtility.SampleHeight(dest) + 0.96f;
            v.transform.position = dest;
            EditorUtility.SetDirty(v.transform);
            p1Idx++;
        }

        // Move P2 EnemySpawnCamp onto the NE elevated plateau.
        GameObject enemyCamp = GameObject.Find("EnemySpawnCamp");
        if (enemyCamp != null)
        {
            enemyCamp.transform.position = p2Pos;
            EditorUtility.SetDirty(enemyCamp.transform);
        }

        // Update RTSCameraController starting position to focus P1's SW corner plateau.
        RTSCameraController camCtrl = Object.FindAnyObjectByType<RTSCameraController>();
        if (camCtrl != null)
        {
            camCtrl.transform.position = p1Pos;
            EditorUtility.SetDirty(camCtrl.transform);
        }
    }

    private static int SeedCornerBaseResourceVeins()
    {
        GameObject envRoot = GameObject.Find("[Environment]");
        Transform existing = envRoot != null
            ? envRoot.transform.Find("CornerBaseResources")
            : GameObject.Find("CornerBaseResources")?.transform;
        if (existing != null)
        {
            Object.DestroyImmediate(existing.gameObject);
        }

        // Find clean Stone, Iron, and Gold HarvestableNode templates already in the scene.
        HarvestableNode stoneTemplate = null;
        HarvestableNode ironTemplate = null;
        HarvestableNode goldTemplate = null;

        HarvestableNode[] allNodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Exclude);
        for (int i = 0; i < allNodes.Length; i++)
        {
            HarvestableNode n = allNodes[i];
            if (n == null || n.GetComponent<HarvestableTree>() != null) continue;
            if (n.resourceType == ResourceType.Stone && stoneTemplate == null) stoneTemplate = n;
            else if (n.resourceType == ResourceType.Iron && ironTemplate == null) ironTemplate = n;
            else if (n.resourceType == ResourceType.Gold && goldTemplate == null) goldTemplate = n;
            if (stoneTemplate != null && ironTemplate != null && goldTemplate != null) break;
        }

        if (stoneTemplate == null || ironTemplate == null || goldTemplate == null)
        {
            Debug.LogWarning($"[StrategicCliffsAndCornersTool] Missing resource vein template(s) (Stone={stoneTemplate != null}, Iron={ironTemplate != null}, Gold={goldTemplate != null}).");
        }

        GameObject container = new GameObject("CornerBaseResources");
        if (envRoot != null) container.transform.SetParent(envRoot.transform, false);

        // Symmetric resource spots on each of the 4 elevated corner plateaus (Stone, Iron, Gold).
        (string tag, Vector2 stoneXZ, Vector2 ironXZ, Vector2 goldXZ)[] cornerSpots =
        {
            ("P1_SW", new Vector2(-202f, -186f), new Vector2(-198f, -212f), new Vector2(-158f, -212f)),
            ("P2_NE", new Vector2( 202f,  186f), new Vector2( 198f,  212f), new Vector2( 158f,  212f)),
            ("P3_NW", new Vector2(-202f,  186f), new Vector2(-198f,  212f), new Vector2(-158f,  212f)),
            ("P4_SE", new Vector2( 202f, -186f), new Vector2( 198f, -212f), new Vector2( 158f, -212f)),
        };

        System.Random rng = new System.Random(20270103);
        int seeded = 0;

        for (int c = 0; c < cornerSpots.Length; c++)
        {
            var spot = cornerSpots[c];
            seeded += SpawnCornerVein(container.transform, stoneTemplate, $"{spot.tag}_Stone", spot.stoneXZ, (float)rng.NextDouble() * 360f);
            seeded += SpawnCornerVein(container.transform, ironTemplate,  $"{spot.tag}_Iron",  spot.ironXZ,  (float)rng.NextDouble() * 360f);
            seeded += SpawnCornerVein(container.transform, goldTemplate,  $"{spot.tag}_Gold",  spot.goldXZ,  (float)rng.NextDouble() * 360f);
        }

        return seeded;
    }

    private static int SpawnCornerVein(Transform parent, HarvestableNode template, string nodeName, Vector2 xz, float yaw)
    {
        if (template == null) return 0;

        Vector3 pos = new Vector3(xz.x, TerrainUtility.SampleHeight(new Vector3(xz.x, 0f, xz.y)), xz.y);
        ClearTreesNear(pos, 4.5f);

        GameObject clone = Object.Instantiate(template.gameObject, parent);
        clone.name = nodeName;
        clone.transform.position = pos;
        clone.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        SaveableEntity se = clone.GetComponent<SaveableEntity>();
        if (se == null) se = clone.AddComponent<SaveableEntity>();
        se.SetId("CornerVein_" + nodeName);

        GroundObjectByBounds(clone.transform, embedDepth: 0.22f);
        EditorUtility.SetDirty(clone);
        return 1;
    }

    private static int ResnapAllSceneObjectsToTerrain()
    {
        int snapped = 0;

        // 1. Ground all HarvestableTrees cleanly to terrain.
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include);
        for (int i = 0; i < trees.Length; i++)
        {
            if (trees[i] == null) continue;
            if (GroundObjectByPivot(trees[i].transform, embedDepth: 0.08f)) snapped++;
        }

        // 2. Ground all HarvestableNodes (Stone, Iron, Gold, Berry Bushes) using lowest-footprint renderer bounds.
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null || nodes[i].GetComponent<HarvestableTree>() != null) continue;
            if (GroundObjectByBounds(nodes[i].transform, embedDepth: 0.22f)) snapped++;
        }

        // 3. Ground all decorative rocks, clutter boulders, and micro-props under [Environment] containers!
        GameObject envRoot = GameObject.Find("[Environment]");
        string[] propContainers = { "HQBigRocks", "LandscapeClutter", "VillageMicroProps" };
        for (int c = 0; c < propContainers.Length; c++)
        {
            Transform container = envRoot != null
                ? envRoot.transform.Find(propContainers[c])
                : GameObject.Find(propContainers[c])?.transform;
            if (container == null) continue;

            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                if (child == null) continue;
                // Deeper embed (0.30m) for big/tilted decorative boulders so sloped hillsides never reveal undersides.
                float embed = propContainers[c] == "HQBigRocks" ? 0.45f : 0.26f;
                if (GroundObjectByBounds(child, embedDepth: embed)) snapped++;
            }
        }

        // 4. Ground all non-bridge Landmarks.
        LandmarkInfo[] landmarks = Object.FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include);
        for (int i = 0; i < landmarks.Length; i++)
        {
            if (landmarks[i] == null) continue;
            if (landmarks[i].gameObject.name.ToLowerInvariant().Contains("bridge")) continue;
            if (GroundObjectByPivot(landmarks[i].transform, embedDepth: 0.0f)) snapped++;
        }

        return snapped;
    }

    private static bool GroundObjectByPivot(Transform tr, float embedDepth)
    {
        Vector3 p = tr.position;
        float gy = TerrainUtility.SampleHeight(p) - embedDepth;
        if (Mathf.Abs(p.y - gy) <= 0.02f) return false;
        p.y = gy;
        tr.position = p;
        EditorUtility.SetDirty(tr);
        return true;
    }

    private static bool GroundObjectByBounds(Transform tr, float embedDepth)
    {
        Bounds b = ComputeBounds(tr.gameObject);
        Vector3 p = tr.position;
        if (b.size.sqrMagnitude <= 0.0001f)
        {
            return GroundObjectByPivot(tr, embedDepth);
        }

        // Sample center + 4 footprint corners and seat the mesh bottom below the LOWEST ground point
        // so tilted boulders on sloped hillsides never have a floating underside!
        float rx = Mathf.Min(b.extents.x * 0.75f, 3.0f);
        float rz = Mathf.Min(b.extents.z * 0.75f, 3.0f);
        float minGroundY = TerrainUtility.SampleHeight(new Vector3(b.center.x, 0f, b.center.z));
        minGroundY = Mathf.Min(minGroundY, TerrainUtility.SampleHeight(new Vector3(b.center.x - rx, 0f, b.center.z - rz)));
        minGroundY = Mathf.Min(minGroundY, TerrainUtility.SampleHeight(new Vector3(b.center.x + rx, 0f, b.center.z - rz)));
        minGroundY = Mathf.Min(minGroundY, TerrainUtility.SampleHeight(new Vector3(b.center.x - rx, 0f, b.center.z + rz)));
        minGroundY = Mathf.Min(minGroundY, TerrainUtility.SampleHeight(new Vector3(b.center.x + rx, 0f, b.center.z + rz)));

        float targetBottomY = minGroundY - embedDepth;
        float deltaY = targetBottomY - b.min.y;
        if (Mathf.Abs(deltaY) <= 0.02f) return false;

        p.y += deltaY;
        tr.position = p;
        EditorUtility.SetDirty(tr);
        return true;
    }

    private static Vector2 ComputeOutwardNormal(Vector2 a, Vector2 b, Vector2 lowerSideHint)
    {
        Vector2 delta = b - a;
        if (delta.sqrMagnitude < 0.0001f) return Vector2.up;
        Vector2 perp = new Vector2(-delta.y, delta.x).normalized;
        Vector2 mid = 0.5f * (a + b);
        if (Vector2.Dot(perp, lowerSideHint - mid) < 0f)
        {
            perp = -perp;
        }
        return perp;
    }

    private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.00001f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    private static bool IsPointInPolygon(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        int n = poly.Length;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            Vector2 vi = poly[i];
            Vector2 vj = poly[j];
            bool intersect = ((vi.y > p.y) != (vj.y > p.y)) &&
                             (p.x < (vj.x - vi.x) * (p.y - vi.y) / ((vj.y - vi.y) + 1e-7f) + vi.x);
            if (intersect) inside = !inside;
        }
        return inside;
    }

    private static float SampleGridHeight(float[,] heights, int res, Vector3 origin, Vector3 size, float wx, float wz)
    {
        float tx = Mathf.Clamp01((wx - origin.x) / size.x);
        float tz = Mathf.Clamp01((wz - origin.z) / size.z);
        int ix = Mathf.Clamp(Mathf.RoundToInt(tx * (res - 1)), 0, res - 1);
        int iz = Mathf.Clamp(Mathf.RoundToInt(tz * (res - 1)), 0, res - 1);
        return origin.y + heights[iz, ix] * size.y;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        if (Mathf.Approximately(edge0, edge1)) return x < edge0 ? 0f : 1f;
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private static void UpsertAnchor(Transform parent, string anchorName, Vector3 pos)
    {
        Transform t = parent.Find(anchorName);
        if (t == null)
        {
            GameObject go = new GameObject(anchorName);
            go.transform.SetParent(parent, false);
            t = go.transform;
        }
        t.position = pos;
    }

    private static void ClearTreesNear(Vector3 center, float radius)
    {
        float rSq = radius * radius;
        HarvestableTree[] trees = Object.FindObjectsByType<HarvestableTree>(FindObjectsInactive.Include);
        for (int i = trees.Length - 1; i >= 0; i--)
        {
            if (trees[i] == null) continue;
            Vector3 d = trees[i].transform.position - center;
            d.y = 0f;
            if (d.sqrMagnitude <= rSq)
            {
                Object.DestroyImmediate(trees[i].gameObject);
            }
        }
    }

    private static Bounds ComputeBounds(GameObject go)
    {
        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool hasAny = false;
        for (int i = 0; i < rends.Length; i++)
        {
            if (!hasAny) { b = rends[i].bounds; hasAny = true; }
            else b.Encapsulate(rends[i].bounds);
        }
        return b;
    }

    private static void ConfigureTexture(string assetPath, bool isNormal)
    {
        if (!File.Exists(assetPath)) return;
        TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (ti == null) return;

        bool dirty = false;
        TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
        if (ti.sRGBTexture != !isNormal) { ti.sRGBTexture = !isNormal; dirty = true; }
        if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
        if (dirty) ti.SaveAndReimport();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string leaf = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
#endif
