#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Idempotent one-click Editor tool ([MenuItem("Tools/Buildings/Standardize Modular Buildings")])
/// that standardizes village building prefabs using the ZNS3D/ZNS3 MEDIEVAL_3D_GAME_PACK:
/// 1. Normalizes the 7 core ZNS3 materials to URP/Lit + GPU Instancing (preserving albedo/normal maps).
/// 2. Organizes 3-tier modular building visuals under VisualTiers/Tier_1 (Timber), Tier_2 (Plaster/Terracotta),
///    and Tier_3 (Fortified Stone), grounded at local Y = 0 and fitted to each BuildingDefinition.footprintSize.
/// 3. Dresses category-specific grounded ZNS3 props under Props/ around the building perimeter without blocking
///    doorways or WorkSpot/DropSpot/SpawnPoint anchors.
/// 4. Strips nested colliders so only root BoxColliders handle raycasts, hooks EntityLevel.ApplyTierVisual,
///    and regenerates all 128x128 3D Build Menu icons via BuildingIconGenerator.
/// Does NOT modify SampleScene.unity lighting, terrain, or non-ZNS3 materials.
/// </summary>
public static class ModularBuildingStandardizer
{
    private static readonly string[] CandidatePackRoots =
    {
        "Assets/ZNS3D/MEDIEVAL_3D_GAME_PACK",
        "Assets/ZNS3/MEDIEVAL_3D_GAME_PACK"
    };

    private static readonly string[] TargetMaterialFiles =
    {
        "MAT_WALLS_HOUSE.mat",
        "MAT_ROOFS_HOUSE_1.mat",
        "MAT_ROOFS_HOUSE_2.mat",
        "MAT_PROPS_1.mat",
        "MAT_PROPS_2.mat",
        "MAT_PROPS_3.mat",
        "MAT_BARN_STORE_GROUND.mat"
    };

    private struct BuildingSpec
    {
        public string prefabFile;
        public string defAssetName;
        public bool heatedChimney;
        public bool isPasture;
        public string tier1Wall;
        public string tier1Roof;
        public string tier2Wall;
        public string tier2Roof;
        public string tier3Wall;
        public string tier3Roof;
        public string[] props;
    }

    private static readonly BuildingSpec[] Specs =
    {
        new BuildingSpec
        {
            prefabFile = "House.prefab", defAssetName = "House", heatedChimney = true,
            tier1Wall = "Wall_Wood_1.prefab", tier1Roof = "Roof_Wood.prefab",
            tier2Wall = "Wall_Concrete_1.prefab", tier2Roof = "Roof_Terracotta.prefab",
            tier3Wall = "Wall_Stone_1.prefab", tier3Roof = "Roof_Terracotta_2.prefab",
            props = new[] { "Clothes_Rack.prefab", "Pot.prefab", "Pot_2.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "StorageHouse.prefab", defAssetName = "StorageHouse", heatedChimney = false,
            tier1Wall = "Store_Wall.prefab", tier1Roof = "Store_Roof.prefab",
            tier2Wall = "Wall_Concrete_2.prefab", tier2Roof = "Roof_Terracotta.prefab",
            tier3Wall = "Wall_Stone_2.prefab", tier3Roof = "Roof_Terracotta_3.prefab",
            props = new[] { "Crate.prefab", "Crate_2.prefab", "Barrel.prefab", "Wooden_Cart.prefab", "Wooden_Shelf.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "TradingPost.prefab", defAssetName = "TradingPost", heatedChimney = false,
            tier1Wall = "Store_Wall_2.prefab", tier1Roof = "Store_Roof_2.prefab",
            tier2Wall = "Wall_Concrete_3.prefab", tier2Roof = "Roof_Terracotta_2.prefab",
            tier3Wall = "Wall_Stone_3.prefab", tier3Roof = "Roof_Terracotta_4.prefab",
            props = new[] { "Crate.prefab", "Barrel_2.prefab", "Box.prefab", "Wooden_Cart.prefab", "Wooden_Shelf.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "Granary.prefab", defAssetName = "Granary", heatedChimney = false,
            tier1Wall = "Wall_Wood_2.prefab", tier1Roof = "Roof_Wood_2.prefab",
            tier2Wall = "Wall_Concrete_4.prefab", tier2Roof = "Roof_Terracotta_2.prefab",
            tier3Wall = "Wall_Stone_1.prefab", tier3Roof = "Roof_Terracotta_3.prefab",
            props = new[] { "Sack.prefab", "Sack_2.prefab", "Sack_3.prefab", "Table.prefab", "Apple.prefab", "Potato.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "BakeryMill.prefab", defAssetName = "BakeryMill", heatedChimney = true,
            tier1Wall = "Wall_Wood_3.prefab", tier1Roof = "Roof_Wood_3.prefab",
            tier2Wall = "Wall_Concrete_5.prefab", tier2Roof = "Roof_Terracotta_3.prefab",
            tier3Wall = "Wall_Stone_2.prefab", tier3Roof = "Roof_Terracotta_5.prefab",
            props = new[] { "Sack_4.prefab", "Sack_5.prefab", "Table.prefab", "Tomato.prefab", "Lemon.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "Barracks.prefab", defAssetName = "Barracks", heatedChimney = false,
            tier1Wall = "Wall_Wood_4.prefab", tier1Roof = "Roof_Wood_4.prefab",
            tier2Wall = "Wall_Concrete_6.prefab", tier2Roof = "Roof_Terracotta_4.prefab",
            tier3Wall = "Wall_Stone_3.prefab", tier3Roof = "Roof_Terracotta_5.prefab",
            props = new[] { "Dummy.prefab", "Shield.prefab", "Axe.prefab", "Barrel.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "ArcheryRange.prefab", defAssetName = "ArcheryRange", heatedChimney = false,
            tier1Wall = "Wall_Wood_1.prefab", tier1Roof = "Roof_Wood_5.prefab",
            tier2Wall = "Wall_Concrete_2.prefab", tier2Roof = "Roof_Terracotta_2.prefab",
            tier3Wall = "Wall_Stone_4.prefab", tier3Roof = "Roof_Terracotta_4.prefab",
            props = new[] { "Arrow_Target.prefab", "Arrow_Bag.prefab", "Bow.prefab", "Arrow.prefab", "Dummy.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "SiegeWorkshop.prefab", defAssetName = "SiegeWorkshop", heatedChimney = false,
            tier1Wall = "Store_Wall_3.prefab", tier1Roof = "Store_Roof_3.prefab",
            tier2Wall = "Wall_Concrete_7.prefab", tier2Roof = "Roof_Terracotta_3.prefab",
            tier3Wall = "Wall_Stone_4.prefab", tier3Roof = "Roof_Terracotta_5.prefab",
            props = new[] { "Wooden_Wheel.prefab", "Wooden_Cart.prefab", "Log_Big.prefab", "Crate.prefab", "Axe.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "Sawpit.prefab", defAssetName = "Sawpit", heatedChimney = false,
            tier1Wall = "Wall_Wood_2.prefab", tier1Roof = "Roof_Wood.prefab",
            tier2Wall = "Wall_Concrete_1.prefab", tier2Roof = "Roof_Terracotta.prefab",
            tier3Wall = "Wall_Stone_1.prefab", tier3Roof = "Roof_Terracotta_2.prefab",
            props = new[] { "Log_Big.prefab", "Log_Big_2.prefab", "Log_Small.prefab", "Axe.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "ForesterLodge.prefab", defAssetName = "ForesterLodge", heatedChimney = false,
            tier1Wall = "Wall_Wood_3.prefab", tier1Roof = "Roof_Wood_2.prefab",
            tier2Wall = "Wall_Concrete_3.prefab", tier2Roof = "Roof_Terracotta_2.prefab",
            tier3Wall = "Wall_Stone_2.prefab", tier3Roof = "Roof_Terracotta_3.prefab",
            props = new[] { "Log_Big.prefab", "Log_Small_2.prefab", "Log_Small_3.prefab", "Axe.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "Woodcutter.prefab", defAssetName = "Woodcutter", heatedChimney = false,
            tier1Wall = "Wall_Wood_1.prefab", tier1Roof = "Roof_Wood_3.prefab",
            tier2Wall = "Wall_Concrete_4.prefab", tier2Roof = "Roof_Terracotta.prefab",
            tier3Wall = "Wall_Stone_1.prefab", tier3Roof = "Roof_Terracotta_2.prefab",
            props = new[] { "Log_Big_2.prefab", "Log_Small.prefab", "Axe.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "LivestockPasture.prefab", defAssetName = "LivestockPasture", heatedChimney = false, isPasture = true,
            tier1Wall = "Fence.prefab", tier1Roof = "Roof_Wood.prefab",
            tier2Wall = "Fence_2.prefab", tier2Roof = "Roof_Terracotta.prefab",
            tier3Wall = "Fence_3.prefab", tier3Roof = "Roof_Terracotta_2.prefab",
            props = new[] { "Hay.prefab", "Bucket.prefab", "Scarecrow.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "Tavern.prefab", defAssetName = "Tavern", heatedChimney = true,
            tier1Wall = "Wall_Wood_4.prefab", tier1Roof = "Roof_Wood_4.prefab",
            tier2Wall = "Wall_Concrete_5.prefab", tier2Roof = "Roof_Terracotta_4.prefab",
            tier3Wall = "Wall_Stone_3.prefab", tier3Roof = "Roof_Terracotta_5.prefab",
            props = new[] { "Table.prefab", "Bench.prefab", "Stool.prefab", "Beer_Mug.prefab", "Bottle_1.prefab", "Bottle_2.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "TailorTannery.prefab", defAssetName = "TailorTannery", heatedChimney = false,
            tier1Wall = "Wall_Wood_2.prefab", tier1Roof = "Roof_Wood_5.prefab",
            tier2Wall = "Wall_Concrete_6.prefab", tier2Roof = "Roof_Terracotta_3.prefab",
            tier3Wall = "Wall_Stone_2.prefab", tier3Roof = "Roof_Terracotta_4.prefab",
            props = new[] { "Clothes_Rack.prefab", "Pot_3.prefab", "Pot_4.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "Blacksmith.prefab", defAssetName = "Blacksmith", heatedChimney = true,
            tier1Wall = "Wall_Wood_3.prefab", tier1Roof = "Roof_Wood_2.prefab",
            tier2Wall = "Wall_Concrete_7.prefab", tier2Roof = "Roof_Terracotta_3.prefab",
            tier3Wall = "Wall_Stone_4.prefab", tier3Roof = "Roof_Terracotta_5.prefab",
            props = new[] { "Crate_2.prefab", "Barrel.prefab", "Axe.prefab", "Shield.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "Smelter.prefab", defAssetName = "Smelter", heatedChimney = true,
            tier1Wall = "Wall_Wood_4.prefab", tier1Roof = "Roof_Wood_3.prefab",
            tier2Wall = "Wall_Concrete_3.prefab", tier2Roof = "Roof_Terracotta_4.prefab",
            tier3Wall = "Wall_Stone_3.prefab", tier3Roof = "Roof_Terracotta_5.prefab",
            props = new[] { "Crate.prefab", "Barrel_2.prefab", "Log_Small.prefab" }
        },
        new BuildingSpec
        {
            prefabFile = "ResearchHall.prefab", defAssetName = "ResearchHall", heatedChimney = false,
            tier1Wall = "Wall_Wood_1.prefab", tier1Roof = "Roof_Wood_4.prefab",
            tier2Wall = "Wall_Concrete_2.prefab", tier2Roof = "Roof_Terracotta_5.prefab",
            tier3Wall = "Wall_Stone_4.prefab", tier3Roof = "Roof_Terracotta_5.prefab",
            props = new[] { "Bench.prefab", "Table.prefab", "Box.prefab" }
        }
    };

    [MenuItem("Tools/Buildings/Standardize Modular Buildings")]
    public static void StandardizeModularBuildings()
    {
        string packRoot = ResolvePackRoot();
        if (string.IsNullOrEmpty(packRoot))
        {
            Debug.LogError("[ModularBuildingStandardizer] Could not find ZNS3D/ZNS3 MEDIEVAL_3D_GAME_PACK under Assets/.");
            return;
        }

        string prefabsDir = $"{packRoot}/PREFABS";
        string materialsDir = $"{packRoot}/MATERIALS";

        // 1. Normalize the 7 core ZNS3 materials to URP/Lit + GPU Instancing.
        int normalizedMats = NormalizeCoreMaterials(materialsDir);

        // 2. Build a lookup of BuildingDefinition footprints so every tier fits its blueprint cleanly.
        Dictionary<string, Vector3> footprints = LoadBuildingFootprints();

        // 3. Standardize each building prefab with VisualTiers/Tier_1..3 + Props/.
        List<string> updatedPrefabs = new List<string>(Specs.Length);
        GameObject chimneyPrefab = LoadPrefab(prefabsDir, "Chimney.prefab");
        Mesh gableMesh = GetOrCreateGablePrismMesh();

        for (int i = 0; i < Specs.Length; i++)
        {
            BuildingSpec spec = Specs[i];
            string targetPrefabPath = $"Assets/Prefabs/Buildings/{spec.prefabFile}";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(targetPrefabPath) == null) continue;

            Vector3 footprint = footprints.TryGetValue(spec.defAssetName.ToLowerInvariant(), out Vector3 fp)
                ? fp
                : new Vector3(4.4f, 3.8f, 4.4f);

            if (StandardizeSinglePrefab(targetPrefabPath, prefabsDir, spec, footprint, chimneyPrefab, gableMesh))
            {
                updatedPrefabs.Add(spec.prefabFile);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. Regenerate all 128x128 3D Build Menu thumbnails so icons show the standardized Tier_1 visuals!
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        Debug.Log(
            $"[ModularBuildingStandardizer] Standardized {updatedPrefabs.Count} building prefab(s) " +
            $"({string.Join(", ", updatedPrefabs)}) and verified {normalizedMats} core ZNS3 URP/Lit GPU-instanced material(s). " +
            $"Regenerated 128x128 Build Menu icons. Press Ctrl+S to save any open scene changes.");
    }

    private static string ResolvePackRoot()
    {
        for (int i = 0; i < CandidatePackRoots.Length; i++)
        {
            if (AssetDatabase.IsValidFolder(CandidatePackRoots[i]))
            {
                return CandidatePackRoots[i];
            }
        }
        return string.Empty;
    }

    private static int NormalizeCoreMaterials(string materialsDir)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return 0;

        int verified = 0;
        for (int i = 0; i < TargetMaterialFiles.Length; i++)
        {
            string path = $"{materialsDir}/{TargetMaterialFiles[i]}";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) continue;

            Texture hdrpAlbedo = ReadSavedTexture(m, "_BaseColorMap");
            Texture hdrpNormal = ReadSavedTexture(m, "_NormalMap");

            if (m.shader == null || !m.shader.name.Contains("Universal Render Pipeline"))
            {
                Texture fallbackMain = hdrpAlbedo ?? (m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null);
                Texture fallbackBump = hdrpNormal ?? (m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null);
                m.shader = urpLit;
                if (fallbackMain != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", fallbackMain);
                if (fallbackBump != null && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", fallbackBump);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            else
            {
                if (hdrpAlbedo != null && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") == null)
                    m.SetTexture("_BaseMap", hdrpAlbedo);
                if (hdrpNormal != null && m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") == null)
                {
                    m.SetTexture("_BumpMap", hdrpNormal);
                    m.EnableKeyword("_NORMALMAP");
                }
            }

            if (m.HasProperty("_Smoothness") && m.GetFloat("_Smoothness") > 0.35f)
                m.SetFloat("_Smoothness", 0.22f);

            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            verified++;
        }

        return verified;
    }

    private static bool StandardizeSinglePrefab(
        string prefabPath,
        string prefabsDir,
        BuildingSpec spec,
        Vector3 footprint,
        GameObject chimneyPrefab,
        Mesh gableMesh)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            ClearOldVisualsPreservingAnchors(root);

            GameObject visualTiers = new GameObject("VisualTiers");
            visualTiers.transform.SetParent(root.transform, false);

            float targetWidth = Mathf.Clamp(Mathf.Min(footprint.x, footprint.z), 3.4f, 6.4f);
            float targetHeight = Mathf.Clamp(footprint.y, 3.2f, 4.8f);

            // Build Tier_1 (Lv.1 Timber), Tier_2 (Lv.2 Plaster & Terracotta), Tier_3 (Lv.3 Fortified Stone).
            GameObject t1 = BuildTierShell(visualTiers.transform, "Tier_1", prefabsDir, spec.tier1Wall, spec.tier1Roof, null, gableMesh, targetWidth, targetHeight, spec.isPasture);
            GameObject t2 = BuildTierShell(visualTiers.transform, "Tier_2", prefabsDir, spec.tier2Wall, spec.tier2Roof, spec.heatedChimney ? chimneyPrefab : null, gableMesh, targetWidth, targetHeight * 1.06f, spec.isPasture);
            GameObject t3 = BuildTierShell(visualTiers.transform, "Tier_3", prefabsDir, spec.tier3Wall, spec.tier3Roof, chimneyPrefab, gableMesh, targetWidth, targetHeight * 1.12f, spec.isPasture);

            if (t1 != null) t1.SetActive(true);
            if (t2 != null) t2.SetActive(false);
            if (t3 != null) t3.SetActive(false);

            // Dress grounded category props under Props/ around the building perimeter (keeping front +Z entrance clear!).
            BuildPerimeterProps(root.transform, prefabsDir, spec.props, targetWidth);

            // Ensure EntityLevel exists and applies initial Tier_1 visual cleanly.
            EntityLevel lvl = root.GetComponent<EntityLevel>();
            if (lvl != null)
            {
                lvl.ApplyTierVisual(lvl.level);
                EditorUtility.SetDirty(lvl);
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static GameObject BuildTierShell(
        Transform parent,
        string tierName,
        string prefabsDir,
        string wallFile,
        string roofFile,
        GameObject chimneyPrefab,
        Mesh gableMesh,
        float targetWidth,
        float targetHeight,
        bool isPasture)
    {
        GameObject tierRoot = new GameObject(tierName);
        tierRoot.transform.SetParent(parent, false);

        GameObject wallPrefab = LoadPrefab(prefabsDir, wallFile);
        GameObject roofPrefab = LoadPrefab(prefabsDir, roofFile);
        if (wallPrefab == null) return tierRoot;

        if (isPasture)
        {
            // LivestockPasture: fenced paddock perimeter using ZNS3 Fence/Fence_2/Fence_3 + compact corner shelter.
            float fenceSpan = targetWidth * 0.48f;
            float fenceH = 1.25f;
            float halfSide = targetWidth * 0.48f;
            float along = targetWidth * 0.24f;
            (Vector3 pos, float yaw)[] fenceLayout =
            {
                (new Vector3(-along, 0f, -halfSide), 180f),
                (new Vector3( along, 0f, -halfSide), 180f),
                (new Vector3( halfSide, 0f, -along),  90f),
                (new Vector3( halfSide, 0f,  along),  90f),
                (new Vector3(-halfSide, 0f, -along), -90f),
                (new Vector3(-halfSide, 0f,  along), -90f),
                (new Vector3(-along, 0f,  halfSide),   0f) // Leave Front-Right open as pasture gate
            };
            for (int i = 0; i < fenceLayout.Length; i++)
            {
                GameObject p = new GameObject($"FencePivot_{i + 1}");
                p.transform.SetParent(tierRoot.transform, false);
                p.transform.localPosition = fenceLayout[i].pos;
                p.transform.localRotation = Quaternion.Euler(0f, fenceLayout[i].yaw, 0f);
                GameObject inst = PrefabUtility.InstantiatePrefab(wallPrefab, p.transform) as GameObject;
                if (inst == null) continue;
                StripColliders(inst);
                FitCenteredAlongX(inst.transform, fenceSpan, fenceH, out _, out _);
            }
            return tierRoot;
        }

        // Standard 2x2 enclosed medieval structure (8 walls + solid core + pitched roof + sealed gable prism).
        float panelW = targetWidth * 0.46f;
        float wallH = targetHeight * 0.54f;
        float fittedPanelW = panelW;
        float actualWallH = wallH;
        Material wallMat = null;

        GameObject probePivot = new GameObject("WallPivot_1");
        probePivot.transform.SetParent(tierRoot.transform, false);
        GameObject probeW = PrefabUtility.InstantiatePrefab(wallPrefab, probePivot.transform) as GameObject;
        if (probeW != null)
        {
            StripColliders(probeW);
            FitCenteredAlongX(probeW.transform, panelW, wallH, out fittedPanelW, out actualWallH);
            Renderer wr = probeW.GetComponentInChildren<Renderer>(true);
            if (wr != null) wallMat = wr.sharedMaterial;
        }

        float halfSideW = fittedPanelW * 0.96f;
        float offsetAlong = fittedPanelW * 0.49f;
        probePivot.transform.localPosition = new Vector3(-offsetAlong, 0f, halfSideW);

        (Vector3 pos, float yaw)[] otherPanels =
        {
            (new Vector3( offsetAlong, 0f,  halfSideW),   0f),
            (new Vector3(-offsetAlong, 0f, -halfSideW), 180f),
            (new Vector3( offsetAlong, 0f, -halfSideW), 180f),
            (new Vector3( halfSideW,    0f, -offsetAlong),  90f),
            (new Vector3( halfSideW,    0f,  offsetAlong),  90f),
            (new Vector3(-halfSideW,    0f, -offsetAlong), -90f),
            (new Vector3(-halfSideW,    0f,  offsetAlong), -90f)
        };

        for (int i = 0; i < otherPanels.Length; i++)
        {
            GameObject pivot = new GameObject($"WallPivot_{i + 2}");
            pivot.transform.SetParent(tierRoot.transform, false);
            pivot.transform.localPosition = otherPanels[i].pos;
            pivot.transform.localRotation = Quaternion.Euler(0f, otherPanels[i].yaw, 0f);

            GameObject w = PrefabUtility.InstantiatePrefab(wallPrefab, pivot.transform) as GameObject;
            if (w == null) continue;
            StripColliders(w);
            FitCenteredAlongX(w.transform, panelW, wallH, out _, out _);
        }

        float fullW = halfSideW * 2f;

        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
        core.name = "InteriorCore";
        core.transform.SetParent(tierRoot.transform, false);
        core.transform.localPosition = new Vector3(0f, actualWallH * 0.48f, 0f);
        core.transform.localScale = new Vector3(fullW * 0.96f, actualWallH * 0.96f, fullW * 0.96f);
        Object.DestroyImmediate(core.GetComponent<Collider>());
        if (wallMat != null) core.GetComponent<Renderer>().sharedMaterial = wallMat;

        float roofH = targetHeight * 0.46f;
        float ridgeYaw = 0f;
        if (roofPrefab != null)
        {
            GameObject roofPivot = new GameObject("RoofPivot");
            roofPivot.transform.SetParent(tierRoot.transform, false);
            roofPivot.transform.localPosition = new Vector3(0f, actualWallH * 0.94f, 0f);

            GameObject roof = PrefabUtility.InstantiatePrefab(roofPrefab, roofPivot.transform) as GameObject;
            if (roof != null)
            {
                StripColliders(roof);
                FitCenteredRoof(roof.transform, fullW * 1.14f, roofH);
                if (TryComputeBoundsInSpace(roof.transform, roofPivot.transform, out Bounds rb) && rb.size.x > rb.size.z * 1.05f)
                {
                    ridgeYaw = 90f;
                }
            }
        }

        if (gableMesh != null)
        {
            GameObject gable = new GameObject("RoofGableInfill");
            gable.transform.SetParent(tierRoot.transform, false);
            gable.transform.localPosition = new Vector3(0f, actualWallH * 0.94f, 0f);
            gable.transform.localRotation = Quaternion.Euler(0f, ridgeYaw, 0f);
            gable.transform.localScale = new Vector3(fullW * 0.96f, roofH * 0.94f, fullW * 0.96f);
            gable.AddComponent<MeshFilter>().sharedMesh = gableMesh;
            MeshRenderer gmr = gable.AddComponent<MeshRenderer>();
            if (wallMat != null) gmr.sharedMaterial = wallMat;
        }

        if (chimneyPrefab != null)
        {
            GameObject chimPivot = new GameObject("ChimneyPivot");
            chimPivot.transform.SetParent(tierRoot.transform, false);
            chimPivot.transform.localPosition = new Vector3(halfSideW * 0.55f, actualWallH * 0.95f, -halfSideW * 0.35f);
            GameObject chim = PrefabUtility.InstantiatePrefab(chimneyPrefab, chimPivot.transform) as GameObject;
            if (chim != null)
            {
                StripColliders(chim);
                FitCenteredAlongX(chim.transform, 0.78f, 1.50f, out _, out _);
            }
        }

        return tierRoot;
    }

    private static void BuildPerimeterProps(Transform root, string prefabsDir, string[] propFiles, float targetWidth)
    {
        if (propFiles == null || propFiles.Length == 0) return;

        GameObject propsRoot = new GameObject("Props");
        propsRoot.transform.SetParent(root, false);

        float edge = targetWidth * 0.52f + 0.52f;
        // Curated perimeter slots flanking the left, right, and rear (keeping front +Z door / RoadAnchor clear).
        Vector3[] slots =
        {
            new Vector3(-edge, 0f,  edge * 0.45f),
            new Vector3( edge, 0f,  edge * 0.45f),
            new Vector3(-edge, 0f, -edge * 0.25f),
            new Vector3( edge, 0f, -edge * 0.25f),
            new Vector3(-edge * 0.45f, 0f, -edge),
            new Vector3( edge * 0.45f, 0f, -edge)
        };
        float[] yaws = { 25f, -25f, 80f, -80f, 165f, -165f };

        for (int i = 0; i < propFiles.Length && i < slots.Length; i++)
        {
            GameObject propPrefab = LoadPrefab(prefabsDir, propFiles[i]);
            if (propPrefab == null) continue;

            GameObject pivot = new GameObject($"Prop_{i + 1}_{propPrefab.name}");
            pivot.transform.SetParent(propsRoot.transform, false);
            pivot.transform.localPosition = slots[i];
            pivot.transform.localRotation = Quaternion.Euler(0f, yaws[i], 0f);

            GameObject inst = PrefabUtility.InstantiatePrefab(propPrefab, pivot.transform) as GameObject;
            if (inst == null) continue;
            StripColliders(inst);

            float desiredH = GetPropTargetHeight(propPrefab.name);
            FitPropGrounded(inst.transform, desiredH);
        }
    }

    private static float GetPropTargetHeight(string propName)
    {
        string n = propName.ToLowerInvariant();
        if (n.Contains("apple") || n.Contains("tomato") || n.Contains("potato") || n.Contains("lemon") || n.Contains("mug") || n.Contains("bottle"))
            return 0.32f;
        if (n.Contains("pot") || n.Contains("bucket") || n.Contains("sack") || n.Contains("stool") || n.Contains("box") || n.Contains("axe") || n.Contains("bow") || n.Contains("arrow"))
            return 0.65f;
        if (n.Contains("cart") || n.Contains("rack") || n.Contains("dummy") || n.Contains("target") || n.Contains("scarecrow") || n.Contains("shelf"))
            return 1.35f;
        return 0.90f;
    }

    private static void ClearOldVisualsPreservingAnchors(GameObject root)
    {
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            Transform ch = root.transform.GetChild(i);
            string n = ch.name;
            if (n.Contains("Anchor") || n.Contains("Spot") || n.Contains("Spawn") || n.Contains("Door") || n.Contains("Backyard") || n.Contains("FX"))
            {
                continue;
            }
            if (n == "BuildingVisual" || n == "VisualTiers" || n == "Props" || n.StartsWith("Tier_") || ch.GetComponentInChildren<Renderer>(true) != null)
            {
                Object.DestroyImmediate(ch.gameObject);
            }
        }

        MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
        if (rootMr != null) rootMr.enabled = false;
    }

    private static Dictionary<string, Vector3> LoadBuildingFootprints()
    {
        Dictionary<string, Vector3> map = new Dictionary<string, Vector3>();
        string[] guids = AssetDatabase.FindAssets("t:BuildingDefinition", new[] { "Assets/Data/Buildings" });
        for (int i = 0; i < guids.Length; i++)
        {
            string p = AssetDatabase.GUIDToAssetPath(guids[i]);
            BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(p);
            if (def == null) continue;
            map[def.name.ToLowerInvariant()] = def.footprintSize;
            if (!string.IsNullOrEmpty(def.buildingName))
                map[def.buildingName.Replace(" ", "").ToLowerInvariant()] = def.footprintSize;
        }
        return map;
    }

    private static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(c);
    }

    private static void FitPropGrounded(Transform t, float targetHeight)
    {
        if (!TryComputeBoundsInSpace(t, t.parent, out Bounds b)) return;
        float s = targetHeight / Mathf.Max(0.01f, b.size.y);
        t.localScale = t.localScale * s;
        if (TryComputeBoundsInSpace(t, t.parent, out Bounds sb))
        {
            t.localPosition -= new Vector3(sb.center.x, sb.min.y, sb.center.z);
        }
    }

    private static void FitCenteredAlongX(Transform t, float targetWidthX, float targetHeightY, out float fittedWidthX, out float fittedHeightY)
    {
        fittedWidthX = targetWidthX;
        fittedHeightY = targetHeightY;
        if (!TryComputeBoundsInSpace(t, t.parent, out Bounds raw)) return;

        if (raw.size.z > raw.size.x)
            t.localRotation = Quaternion.Euler(0f, 90f, 0f);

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

    private static Mesh GetOrCreateGablePrismMesh()
    {
        const string meshPath = "Assets/Meshes/ZNS3D_GablePrism.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing != null) return existing;

        if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
            AssetDatabase.CreateFolder("Assets", "Meshes");

        Mesh m = new Mesh { name = "ZNS3D_GablePrism" };
        Vector3[] verts =
        {
            new Vector3(-0.5f, 0f,  0.5f), new Vector3( 0.5f, 0f,  0.5f), new Vector3(0f, 1f,  0.5f),
            new Vector3( 0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, -0.5f), new Vector3(0f, 1f, -0.5f),
            new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f,  0.5f), new Vector3(0f, 1f,  0.5f), new Vector3(0f, 1f, -0.5f),
            new Vector3( 0.5f, 0f,  0.5f), new Vector3( 0.5f, 0f, -0.5f), new Vector3(0f, 1f, -0.5f), new Vector3(0f, 1f,  0.5f)
        };
        Vector2[] uvs =
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f),
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f),
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f)
        };
        int[] tris = { 0, 2, 1, 3, 5, 4, 6, 7, 8, 6, 8, 9, 10, 11, 12, 10, 12, 13 };
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, meshPath);
        return m;
    }

    private static Texture ReadSavedTexture(Material mat, string propertyName)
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
                if (texProp != null && texProp.objectReferenceValue is Texture tex) return tex;
            }
        }
        return null;
    }

    private static GameObject LoadPrefab(string prefabsDir, string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        return AssetDatabase.LoadAssetAtPath<GameObject>($"{prefabsDir}/{fileName}");
    }
}
#endif
