#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Integrates ZNS3D MEDIEVAL_3D_GAME_PACK (modular buildings, walls, well, props) and
/// Jermesa Mountain Terrain Rocks (rock_set_01..04 ONLY — keeping our existing European Forests trees!):
/// - Converts materials in both packs to URP/Lit + GPU Instancing and clamps textures to <= 1024.
/// - Upgrades village building prefabs & scene Well/Houses while preserving all root RTS components.
/// - Scatters ~45 scenic Jermesa rock formations across hills, ridges & overlooks, then rebakes NavMesh.
/// </summary>
public static class ZNS3DAndRocksIntegratorTool
{
    private const string ZnsRoot = "Assets/ZNS3D";
    private const string ZnsPrefabs = "Assets/ZNS3D/MEDIEVAL_3D_GAME_PACK/PREFABS";
    private const string JermesaRoot = "Assets/Mountain Terrain rocks and tree";
    private const string JermesaPrefabs = "Assets/Mountain Terrain rocks and tree/Prefab";

    private static readonly Vector3 Player1Origin = new Vector3(-130f, 0f, -126f);
    private static readonly Vector3 EnemyOrigin = new Vector3(130f, 0f, 126f);

    [MenuItem("Tools/World/Integrate ZNS3D Buildings & Jermesa Rocks")]
    public static void IntegrateZnsAndRocks()
    {
        int matsConverted = 0;
        int texClamped = 0;
        UpgradeFolderMaterialsAndClampTextures(ZnsRoot, ref matsConverted, ref texClamped);
        UpgradeFolderMaterialsAndClampTextures(JermesaRoot, ref matsConverted, ref texClamped);

        int buildingsUpgraded = UpgradeVillageBuildingPrefabsAndScene();
        int rocksPlaced = ScatterJermesaScenicRocks();

        // Rebake NavMesh so villagers & raiders navigate cleanly around new scenic boulders.
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null)
            {
                surfaces[i].BuildNavMesh();
                EditorUtility.SetDirty(surfaces[i]);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log(
            $"[ZNS3DAndRocksIntegratorTool] Complete! Converted {matsConverted} material(s) to URP/Lit+Instancing, " +
            $"clamped {texClamped} texture(s) <= 1024, upgraded {buildingsUpgraded} building(s)/wall(s)/well(s) with ZNS3D assets, " +
            $"and placed {rocksPlaced} Jermesa rock formations (existing trees untouched).");
    }

    private static void UpgradeFolderMaterialsAndClampTextures(string folder, ref int matsConverted, ref int texClamped)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return;

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { folder });
        for (int i = 0; i < matGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) continue;

            bool changed = false;
            Texture hdrpAlbedo = ReadSavedTextureFromMaterial(m, "_BaseColorMap");
            Texture hdrpNormal = ReadSavedTextureFromMaterial(m, "_NormalMap");

            if (urpLit != null && (m.shader == null || !m.shader.name.Contains("Universal Render Pipeline")))
            {
                Texture mainTex = hdrpAlbedo ?? (m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null);
                Texture bumpTex = hdrpNormal ?? (m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null);
                Color col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);

                m.shader = urpLit;
                if (mainTex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", mainTex);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                if (bumpTex != null && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", bumpTex);
                    m.EnableKeyword("_NORMALMAP");
                }
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.22f);
                changed = true;
                matsConverted++;
            }
            else if (urpLit != null && m.shader != null && m.shader.name.Contains("Universal Render Pipeline"))
            {
                // Repair previously converted HDRP materials whose _BaseMap / _BumpMap were left null.
                if (hdrpAlbedo != null && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") == null)
                {
                    m.SetTexture("_BaseMap", hdrpAlbedo);
                    changed = true;
                    matsConverted++;
                }
                if (hdrpNormal != null && m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") == null)
                {
                    m.SetTexture("_BumpMap", hdrpNormal);
                    m.EnableKeyword("_NORMALMAP");
                    changed = true;
                }
                if (m.HasProperty("_Smoothness") && m.GetFloat("_Smoothness") > 0.35f)
                {
                    m.SetFloat("_Smoothness", 0.22f);
                    changed = true;
                }
            }

            if (!m.enableInstancing)
            {
                m.enableInstancing = true;
                changed = true;
            }

            if (changed) EditorUtility.SetDirty(m);
        }

        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        for (int i = 0; i < texGuids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(texGuids[i]);
            TextureImporter ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti != null && (ti.maxTextureSize > 1024 || ti.isReadable))
            {
                ti.maxTextureSize = 1024;
                ti.isReadable = false;
                ti.SaveAndReimport();
                texClamped++;
            }
        }
    }

    private static int UpgradeVillageBuildingPrefabsAndScene()
    {
        int count = 0;

        // 1. Upgrade scene Well landmark with ZNS3D Draw_Well.prefab.
        GameObject drawWell = LoadZns("Draw_Well.prefab");
        GameObject sceneWell = GameObject.Find("Well");
        if (drawWell != null && sceneWell != null)
        {
            if (ReplaceVisualWithSinglePrefab(sceneWell, drawWell, targetWidth: 2.2f, targetHeight: 2.5f))
            {
                EditorUtility.SetDirty(sceneWell);
                count++;
            }
        }

        // 2. Upgrade PalisadeWall.prefab & StoneWall.prefab with ZNS3D walls/fences (exact 3.2m snap width).
        if (UpgradeWallPrefab("Assets/Prefabs/Buildings/PalisadeWall.prefab",
                LoadZns("Fence.prefab"), LoadZns("Wall_Wood_1.prefab"), LoadZns("Wall_Wood_2.prefab"),
                targetWidth: 3.2f, targetHeight: 2.2f))
        {
            count++;
        }

        if (UpgradeWallPrefab("Assets/Prefabs/Buildings/StoneWall.prefab",
                LoadZns("Wall_Stone_1.prefab"), LoadZns("Wall_Stone_2.prefab"), LoadZns("Wall_Stone_3.prefab"),
                targetWidth: 3.2f, targetHeight: 2.8f))
        {
            count++;
        }

        // 3. Upgrade modular medieval buildings (preserving all root gameplay scripts, colliders & RoadAnchors).
        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/House.prefab",
                LoadZns("Wall_Concrete_1.prefab"), LoadZns("Roof_Terracotta.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Barrel.prefab"), LoadZns("Clothes_Rack.prefab"), 4.2f, 3.8f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/Tavern.prefab",
                LoadZns("Wall_Concrete_2.prefab"), LoadZns("Roof_Terracotta_2.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Table.prefab"), LoadZns("Barrel_2.prefab"), 5.6f, 4.4f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/StorageHouse.prefab",
                LoadZns("Store_Wall.prefab"), LoadZns("Store_Roof.prefab"), null,
                LoadZns("Crate.prefab"), LoadZns("Wooden_Cart.prefab"), 5.4f, 4.0f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/Granary.prefab",
                LoadZns("Wall_Wood_3.prefab"), LoadZns("Roof_Wood_2.prefab"), null,
                LoadZns("Sack.prefab"), LoadZns("Hay.prefab"), 4.6f, 3.8f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/Barracks.prefab",
                LoadZns("Wall_Stone_1.prefab"), LoadZns("Roof_Wood.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Dummy.prefab"), LoadZns("Shield.prefab"), 5.8f, 4.4f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/ArcheryRange.prefab",
                LoadZns("Wall_Wood_1.prefab"), LoadZns("Roof_Wood_3.prefab"), null,
                LoadZns("Arrow_Target.prefab"), LoadZns("Arrow_Bag.prefab"), 5.4f, 3.8f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/Blacksmith.prefab",
                LoadZns("Wall_Stone_2.prefab"), LoadZns("Roof_Terracotta_3.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Crate_2.prefab"), LoadZns("Barrel.prefab"), 5.0f, 4.1f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/ResearchHall.prefab",
                LoadZns("Wall_Concrete_3.prefab"), LoadZns("Roof_Terracotta_4.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Bench.prefab"), LoadZns("Box.prefab"), 5.2f, 4.2f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/TailorTannery.prefab",
                LoadZns("Wall_Wood_2.prefab"), LoadZns("Roof_Wood_4.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Clothes_Rack.prefab"), LoadZns("Sack_2.prefab"), 4.6f, 3.8f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/BakeryMill.prefab",
                LoadZns("Wall_Concrete_4.prefab"), LoadZns("Roof_Terracotta_5.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Sack_3.prefab"), LoadZns("Barrel_2.prefab"), 4.8f, 4.0f)) count++;

        if (UpgradeModularBuildingPrefab("Assets/Prefabs/Buildings/ForesterLodge.prefab",
                LoadZns("Wall_Wood_1.prefab"), LoadZns("Roof_Wood.prefab"), LoadZns("Chimney.prefab"),
                LoadZns("Log_Big.prefab"), LoadZns("Shovel.prefab"), 4.2f, 3.6f)) count++;

        return count;
    }

    private static bool UpgradeWallPrefab(string prefabPath, GameObject tier1, GameObject tier2, GameObject tier3, float targetWidth, float targetHeight)
    {
        if (tier1 == null || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return false;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            ClearOldVisualChildren(root);

            GameObject visRoot = new GameObject("BuildingVisual");
            visRoot.transform.SetParent(root.transform, false);

            GameObject[] tierPrefabs = { tier1, tier2 ?? tier1, tier3 ?? tier2 ?? tier1 };
            GameObject[] tierNodes = new GameObject[3];

            for (int t = 0; t < 3; t++)
            {
                GameObject tierGo = new GameObject($"Tier_{t + 1}");
                tierGo.transform.SetParent(visRoot.transform, false);

                GameObject piece = PrefabUtility.InstantiatePrefab(tierPrefabs[t], tierGo.transform) as GameObject;
                if (piece != null)
                {
                    StripColliders(piece);
                    FitToTargetWidthAndHeight(piece.transform, targetWidth, targetHeight * (1f + t * 0.10f));
                }

                tierGo.SetActive(t == 0);
                tierNodes[t] = tierGo;
            }

            DefensiveStructure def = root.GetComponent<DefensiveStructure>();
            if (def != null)
            {
                def.levelVisualTiers = tierNodes;
                EditorUtility.SetDirty(def);
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool UpgradeModularBuildingPrefab(
        string prefabPath,
        GameObject wallPrefab,
        GameObject roofPrefab,
        GameObject chimneyPrefab,
        GameObject propA,
        GameObject propB,
        float targetWidth,
        float targetHeight)
    {
        if (wallPrefab == null || roofPrefab == null || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
        {
            return false;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            ClearOldVisualChildren(root);

            GameObject vis = new GameObject("BuildingVisual");
            vis.transform.SetParent(root.transform, false);

            // Assemble 2x2 enclosed medieval cottage shell (2 modular wall panels per side = 8 walls total).
            float panelW = targetWidth * 0.48f;
            float wallH = targetHeight * 0.54f;
            float fittedPanelW = panelW;
            float actualWallH = wallH;
            Material wallMat = null;

            // Measure first panel to get exact fitted width & height so all 8 panels lock together tightly.
            GameObject probePivot = new GameObject("WallPivot_1");
            probePivot.transform.SetParent(vis.transform, false);
            GameObject probeW = PrefabUtility.InstantiatePrefab(wallPrefab, probePivot.transform) as GameObject;
            if (probeW != null)
            {
                StripColliders(probeW);
                FitCenteredAlongX(probeW.transform, panelW, wallH, out fittedPanelW, out actualWallH);
                Renderer wr = probeW.GetComponentInChildren<Renderer>(true);
                if (wr != null) wallMat = wr.sharedMaterial;
            }

            float halfSide = fittedPanelW * 0.96f; // Total side length = 2 * fittedPanelW
            float offsetAlong = fittedPanelW * 0.49f;

            // Position first panel on Front-Left (+Z, -X)
            probePivot.transform.localPosition = new Vector3(-offsetAlong, 0f, halfSide);
            probePivot.transform.localRotation = Quaternion.identity;

            // Remaining 7 panels completing the 2x2 perimeter (Front-R, Back-L/R, East-L/R, West-L/R).
            (Vector3 pos, float yaw)[] otherPanels =
            {
                (new Vector3( offsetAlong, 0f,  halfSide),   0f),
                (new Vector3(-offsetAlong, 0f, -halfSide), 180f),
                (new Vector3( offsetAlong, 0f, -halfSide), 180f),
                (new Vector3( halfSide,    0f, -offsetAlong),  90f),
                (new Vector3( halfSide,    0f,  offsetAlong),  90f),
                (new Vector3(-halfSide,    0f, -offsetAlong), -90f),
                (new Vector3(-halfSide,    0f,  offsetAlong), -90f)
            };

            for (int i = 0; i < otherPanels.Length; i++)
            {
                GameObject pivot = new GameObject($"WallPivot_{i + 2}");
                pivot.transform.SetParent(vis.transform, false);
                pivot.transform.localPosition = otherPanels[i].pos;
                pivot.transform.localRotation = Quaternion.Euler(0f, otherPanels[i].yaw, 0f);

                GameObject w = PrefabUtility.InstantiatePrefab(wallPrefab, pivot.transform) as GameObject;
                if (w == null) continue;
                StripColliders(w);
                FitCenteredAlongX(w.transform, panelW, wallH, out _, out _);
            }

            float fullW = halfSide * 2f;

            // Solid interior core matching the wall material so zero seams show between panels.
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            core.name = "InteriorCore";
            core.transform.SetParent(vis.transform, false);
            core.transform.localPosition = new Vector3(0f, actualWallH * 0.48f, 0f);
            core.transform.localScale = new Vector3(fullW * 0.96f, actualWallH * 0.96f, fullW * 0.96f);
            Object.DestroyImmediate(core.GetComponent<Collider>());
            if (wallMat != null) core.GetComponent<Renderer>().sharedMaterial = wallMat;

            // Place ZNS3D pitched roof cleanly centered atop the 2x2 walls.
            float roofH = targetHeight * 0.48f;
            GameObject roofPivot = new GameObject("RoofPivot");
            roofPivot.transform.SetParent(vis.transform, false);
            roofPivot.transform.localPosition = new Vector3(0f, actualWallH * 0.94f, 0f);

            GameObject roof = PrefabUtility.InstantiatePrefab(roofPrefab, roofPivot.transform) as GameObject;
            float roofRidgeAxisYaw = 0f;
            if (roof != null)
            {
                StripColliders(roof);
                FitCenteredRoof(roof.transform, fullW * 1.14f, roofH);
                if (TryComputeBoundsInSpace(roof.transform, roofPivot.transform, out Bounds rb) && rb.size.x > rb.size.z * 1.05f)
                {
                    roofRidgeAxisYaw = 90f;
                }
            }

            // Triangular gable infill prism closing BOTH open triangular ends under the pitched roof!
            Mesh gableMesh = GetOrCreateGablePrismMesh();
            if (gableMesh != null)
            {
                GameObject gable = new GameObject("RoofGableInfill");
                gable.transform.SetParent(vis.transform, false);
                gable.transform.localPosition = new Vector3(0f, actualWallH * 0.94f, 0f);
                gable.transform.localRotation = Quaternion.Euler(0f, roofRidgeAxisYaw, 0f);
                gable.transform.localScale = new Vector3(fullW * 0.96f, roofH * 0.94f, fullW * 0.96f);
                gable.AddComponent<MeshFilter>().sharedMesh = gableMesh;
                MeshRenderer gmr = gable.AddComponent<MeshRenderer>();
                if (wallMat != null) gmr.sharedMaterial = wallMat;
            }

            float halfW = halfSide;

            // Optional Chimney for smoke FX alignment.
            if (chimneyPrefab != null)
            {
                GameObject chimPivot = new GameObject("ChimneyPivot");
                chimPivot.transform.SetParent(vis.transform, false);
                chimPivot.transform.localPosition = new Vector3(halfW * 0.55f, actualWallH * 0.95f, -halfW * 0.35f);
                GameObject chim = PrefabUtility.InstantiatePrefab(chimneyPrefab, chimPivot.transform) as GameObject;
                if (chim != null)
                {
                    StripColliders(chim);
                    FitCenteredAlongX(chim.transform, 0.80f, 1.55f, out _, out _);
                }
            }

            // Courtyard accent props beside the front entrance.
            if (propA != null)
            {
                GameObject paPivot = new GameObject("PropPivot_A");
                paPivot.transform.SetParent(vis.transform, false);
                paPivot.transform.localPosition = new Vector3(-halfW * 0.80f, 0f, halfW + 0.72f);
                GameObject pa = PrefabUtility.InstantiatePrefab(propA, paPivot.transform) as GameObject;
                if (pa != null)
                {
                    StripColliders(pa);
                    FitToTargetHeight(pa.transform, 1.05f);
                }
            }

            if (propB != null)
            {
                GameObject pbPivot = new GameObject("PropPivot_B");
                pbPivot.transform.SetParent(vis.transform, false);
                pbPivot.transform.localPosition = new Vector3(halfW * 0.80f, 0f, halfW + 0.72f);
                GameObject pb = PrefabUtility.InstantiatePrefab(propB, pbPivot.transform) as GameObject;
                if (pb != null)
                {
                    StripColliders(pb);
                    FitToTargetHeight(pb.transform, 1.05f);
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool ReplaceVisualWithSinglePrefab(GameObject targetRoot, GameObject assetPrefab, float targetWidth, float targetHeight)
    {
        if (targetRoot == null || assetPrefab == null) return false;
        ClearOldVisualChildren(targetRoot);

        GameObject vis = new GameObject("BuildingVisual");
        vis.transform.SetParent(targetRoot.transform, false);

        GameObject inst = PrefabUtility.InstantiatePrefab(assetPrefab, vis.transform) as GameObject;
        if (inst == null) return false;
        StripColliders(inst);
        FitToTargetWidthAndHeight(inst.transform, targetWidth, targetHeight);
        return true;
    }

    private static int ScatterJermesaScenicRocks()
    {
        List<GameObject> rockPrefabs = new List<GameObject>(4);
        for (int i = 1; i <= 4; i++)
        {
            GameObject rock = AssetDatabase.LoadAssetAtPath<GameObject>($"{JermesaPrefabs}/rock_set_0{i}.prefab");
            if (rock != null) rockPrefabs.Add(rock);
        }
        if (rockPrefabs.Count == 0)
        {
            Debug.LogWarning("[ZNS3DAndRocksIntegratorTool] No Jermesa rock_set_01..04 prefabs found.");
            return 0;
        }

        GameObject envGo = GameObject.Find("[Environment]") ?? new GameObject("[Environment]");
        Transform existing = envGo.transform.Find("ScenicRocks");
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        GameObject rockRoot = new GameObject("ScenicRocks");
        rockRoot.transform.SetParent(envGo.transform, false);

        GameObject pondObj = GameObject.Find("PondWater");
        Vector2 pondPos = pondObj != null ? new Vector2(pondObj.transform.position.x, pondObj.transform.position.z) : new Vector2(9999f, 9999f);

        System.Random rng = new System.Random(20261299);
        int placed = 0;
        int attempts = 0;
        while (placed < 48 && attempts < 600)
        {
            attempts++;
            float wx = (float)(rng.NextDouble() * 336.0 - 168.0);
            float wz = (float)(rng.NextDouble() * 336.0 - 168.0);
            Vector2 pt = new Vector2(wx, wz);

            if (Vector2.Distance(pt, new Vector2(Player1Origin.x, Player1Origin.z)) < 32f) continue;
            if (Vector2.Distance(pt, new Vector2(EnemyOrigin.x, EnemyOrigin.z)) < 32f) continue;
            if (Vector2.Distance(pt, pondPos) < 20f) continue;
            if (Mathf.Abs(wx - TerrainUtility.GetRiverCenterX(wz)) < 11.5f) continue;

            float wy = TerrainUtility.SampleHeight(new Vector3(wx, 0f, wz));
            // Prefer elevated hills, ridges & cliffs (or occasional valley outcrop).
            if (wy < 2.2f && rng.NextDouble() < 0.72) continue;

            GameObject tpl = rockPrefabs[placed % rockPrefabs.Count];
            GameObject inst = PrefabUtility.InstantiatePrefab(tpl, rockRoot.transform) as GameObject;
            if (inst == null) continue;

            inst.name = $"ScenicRock_{placed + 1}";
            float scale = 0.70f + (float)rng.NextDouble() * 0.95f;
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            inst.transform.position = new Vector3(wx, wy - 0.35f, wz);
            EditorUtility.SetDirty(inst);
            placed++;
        }

        return placed;
    }

    private static void ClearOldVisualChildren(GameObject root)
    {
        // Preserve gameplay anchors & functional child objects (RoadAnchor, SpawnPoint, GarrisonAnchor, etc.).
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            Transform ch = root.transform.GetChild(i);
            string n = ch.name;
            if (n.Contains("Anchor") || n.Contains("Spawn") || n.Contains("Door") || n.Contains("Backyard") || n.Contains("FX"))
            {
                continue;
            }
            if (n == "BuildingVisual" || n.StartsWith("Tier_") || ch.GetComponentInChildren<Renderer>(true) != null)
            {
                Object.DestroyImmediate(ch.gameObject);
            }
        }

        // Disable any primitive MeshRenderer left directly on the root itself.
        MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
        if (rootMr != null) rootMr.enabled = false;
    }

    private static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }
    }

    private static void FitCenteredAlongX(Transform t, float targetWidthX, float targetHeightY, out float fittedWidthX, out float fittedHeightY)
    {
        fittedWidthX = targetWidthX;
        fittedHeightY = targetHeightY;
        if (!TryComputeBoundsInSpace(t, t.parent, out Bounds raw)) return;

        // Rotate 90° around Y whenever the wall's wide face runs along Z instead of X in parent space.
        if (raw.size.z > raw.size.x)
        {
            t.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }

        // Measure in parent space after rotation, scale width/height cleanly, then center at (0, 0, 0).
        if (!TryComputeBoundsInSpace(t, t.parent, out Bounds b)) return;
        float sx = targetWidthX / Mathf.Max(0.01f, b.size.x);
        float sy = targetHeightY / Mathf.Max(0.01f, b.size.y);
        float s = Mathf.Min(sx, sy * 1.15f);
        t.localScale = t.localScale * s;

        if (TryComputeBoundsInSpace(t, t.parent, out Bounds sb))
        {
            t.localPosition -= new Vector3(sb.center.x, sb.min.y, sb.center.z);
            fittedWidthX = sb.size.x;
            fittedHeightY = sb.size.y;
        }
    }

    private static void FitCenteredRoof(Transform t, float targetFootprintXZ, float targetHeightY)
    {
        if (!TryComputeBoundsInSpace(t, t.parent, out Bounds b)) return;
        float sx = targetFootprintXZ / Mathf.Max(0.01f, b.size.x);
        float sz = targetFootprintXZ / Mathf.Max(0.01f, b.size.z);
        float sy = targetHeightY / Mathf.Max(0.01f, b.size.y);
        t.localScale = new Vector3(t.localScale.x * sx, t.localScale.y * sy, t.localScale.z * sz);

        if (TryComputeBoundsInSpace(t, t.parent, out Bounds sb))
        {
            t.localPosition -= new Vector3(sb.center.x, sb.min.y, sb.center.z);
        }
    }

    private static bool TryComputeBoundsInSpace(Transform target, Transform spaceRoot, out Bounds bounds)
    {
        bounds = default;
        if (target == null || spaceRoot == null) return false;
        bool hasAny = false;
        Matrix4x4 inv = spaceRoot.worldToLocalMatrix;
        MeshFilter[] mfs = target.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < mfs.Length; i++)
        {
            if (mfs[i] == null || mfs[i].sharedMesh == null) continue;
            Bounds mb = mfs[i].sharedMesh.bounds;
            Matrix4x4 m = inv * mfs[i].transform.localToWorldMatrix;
            Vector3 min = mb.min;
            Vector3 max = mb.max;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                Vector3 c = m.MultiplyPoint3x4(new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z));
                if (!hasAny) { bounds = new Bounds(c, Vector3.zero); hasAny = true; }
                else bounds.Encapsulate(c);
            }
        }
        return hasAny && bounds.size.y > 0.001f;
    }

    private static void FitToTargetHeight(Transform t, float targetHeight)
    {
        if (!TryComputeLocalBounds(t, out Bounds b)) return;
        float s = targetHeight / Mathf.Max(0.01f, b.size.y);
        t.localScale = Vector3.one * s;
        t.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
    }

    private static void FitToTargetWidthAndHeight(Transform t, float targetWidth, float targetHeight)
    {
        if (!TryComputeLocalBounds(t, out Bounds b)) return;
        float horiz = Mathf.Max(b.size.x, b.size.z);
        float sx = targetWidth / Mathf.Max(0.01f, horiz);
        float sy = targetHeight / Mathf.Max(0.01f, b.size.y);
        float s = Mathf.Min(sx, sy * 1.25f);
        t.localScale = Vector3.one * s;
        t.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
    }

    private static bool TryComputeLocalBounds(Transform root, out Bounds localBounds)
    {
        localBounds = default;
        bool hasAny = false;
        Matrix4x4 inv = root.worldToLocalMatrix;
        MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < mfs.Length; i++)
        {
            if (mfs[i] == null || mfs[i].sharedMesh == null) continue;
            Bounds mb = mfs[i].sharedMesh.bounds;
            Matrix4x4 m = inv * mfs[i].transform.localToWorldMatrix;
            Vector3 min = mb.min;
            Vector3 max = mb.max;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                Vector3 c = m.MultiplyPoint3x4(new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z));
                if (!hasAny) { localBounds = new Bounds(c, Vector3.zero); hasAny = true; }
                else localBounds.Encapsulate(c);
            }
        }
        return hasAny && localBounds.size.y > 0.001f;
    }

    private static Texture ReadSavedTextureFromMaterial(Material mat, string propertyName)
    {
        if (mat == null || string.IsNullOrEmpty(propertyName)) return null;
        if (mat.HasProperty(propertyName))
        {
            Texture direct = mat.GetTexture(propertyName);
            if (direct != null) return direct;
        }

        SerializedObject so = new SerializedObject(mat);
        SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
        if (texEnvs == null || !texEnvs.isArray) return null;

        for (int i = 0; i < texEnvs.arraySize; i++)
        {
            SerializedProperty entry = texEnvs.GetArrayElementAtIndex(i);
            SerializedProperty keyProp = entry.FindPropertyRelative("first");
            if (keyProp != null && keyProp.stringValue == propertyName)
            {
                SerializedProperty texProp = entry.FindPropertyRelative("second.m_Texture");
                if (texProp != null && texProp.objectReferenceValue is Texture tex)
                {
                    return tex;
                }
            }
        }
        return null;
    }

    private static Mesh GetOrCreateGablePrismMesh()
    {
        const string meshPath = "Assets/Meshes/ZNS3D_GablePrism.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing != null) return existing;

        if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
        {
            AssetDatabase.CreateFolder("Assets", "Meshes");
        }

        // Unit triangular prism: width 1 (-0.5..0.5 on X), height 1 (0..1 on Y), depth 1 (-0.5..0.5 on Z), ridge along Z.
        Mesh m = new Mesh { name = "ZNS3D_GablePrism" };
        Vector3[] verts =
        {
            // Front triangle (+Z)
            new Vector3(-0.5f, 0f,  0.5f), new Vector3( 0.5f, 0f,  0.5f), new Vector3(0f, 1f,  0.5f),
            // Back triangle (-Z)
            new Vector3( 0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, -0.5f), new Vector3(0f, 1f, -0.5f),
            // Left slope
            new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f,  0.5f), new Vector3(0f, 1f,  0.5f), new Vector3(0f, 1f, -0.5f),
            // Right slope
            new Vector3( 0.5f, 0f,  0.5f), new Vector3( 0.5f, 0f, -0.5f), new Vector3(0f, 1f, -0.5f), new Vector3(0f, 1f,  0.5f)
        };
        Vector2[] uvs =
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f),
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f),
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f)
        };
        int[] tris =
        {
            0, 2, 1,
            3, 5, 4,
            6, 7, 8, 6, 8, 9,
            10, 11, 12, 10, 12, 13
        };
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, meshPath);
        return m;
    }

    private static GameObject LoadZns(string prefabFile)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"{ZnsPrefabs}/{prefabFile}");
    }
}
#endif
