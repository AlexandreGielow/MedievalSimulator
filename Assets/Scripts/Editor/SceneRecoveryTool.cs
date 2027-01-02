#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click scene & terrain recovery tool ([MenuItem("Tools/World/Recover SampleScene & Rebuild 480m Valley")]).
/// Recreates a clean 480x480m VillageTerrainData.asset, restores all GameManager systems,
/// registers all BuildingDefinitions & TechDefinitions, expands to the two-side 480x480m valley,
/// and runs our entire world-building, river/pond, lighting, forest, rocks, bridge, veins, buildings
/// (including Sawpit), 2D icons, unit animations, and landscape polish pipeline cleanly.
/// </summary>
public static class SceneRecoveryTool
{
    private const string TerrainDataPath = "Assets/Terrain/VillageTerrainData.asset";
    private const string RaiderPrefabPath = "Assets/Prefabs/Enemies/EnemyRaider.prefab";

    [MenuItem("Tools/World/Recover SampleScene & Rebuild 480m Valley")]
    public static void RecoverSceneAndRebuildValley()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[SceneRecoveryTool] Exit Play Mode first!");
            return;
        }

        // 1. Ensure clean TerrainData exists and is wired to the scene Terrain.
        EnsureCleanTerrain();

        // 2. Ensure all core GameManager systems, TechDefinitions, and BuildingDefinitions are wired.
        EnsureAllGameManagers();
        RegisterAllBuildingDefinitions();

        // 3. Remove legacy pre-placed starter Campfire / Woodpile / Well if present (player places Town Center).
        RemoveLegacyStarterBuildings();

        // 4. Expand to two-side map (River, Ponds, EnemySpawnCamp, dual resources, P1 corner relocation).
        SafeRun("ExpandTwoSideMapTool.ExpandTwoSideMap", ExpandTwoSideMapTool.ExpandTwoSideMap);

        // 5. Run full 480x480m world-building + asset swap pipeline cleanly!
        SafeRun("TerrainSampleIntegratorTool.ApplyTerrainAssetPackLayers", TerrainSampleIntegratorTool.ApplyTerrainAssetPackLayers);
        SafeRun("TerrainSampleIntegratorTool.ApplyBarrenGroundToDirtRoad", TerrainSampleIntegratorTool.ApplyBarrenGroundToDirtRoad);
        SafeRun("TerrainRuleGeneratorTool.QuickApplyDefault", TerrainRuleGeneratorTool.QuickApplyDefault);
        SafeRun("MapBorderSkirtTool.BuildMapBorderAndSkirt", MapBorderSkirtTool.BuildMapBorderAndSkirt);
        SafeRun("MapBorderSkirtTool.RestoreCameraSkybox", MapBorderSkirtTool.RestoreCameraSkybox);
        SafeRun("StylizedLightingTuneTool.QuickApplyDefault", StylizedLightingTuneTool.QuickApplyDefault);
        SafeRun("ForestRuleGeneratorTool.QuickApplyDefault", ForestRuleGeneratorTool.QuickApplyDefault);
        SafeRun("HQBigRockScatterTool.ScatterHQBigRocks", HQBigRockScatterTool.ScatterHQBigRocks);
        SafeRun("StoneBridgeSetupTool.SetupStoneBridge", StoneBridgeSetupTool.SetupStoneBridge);
        SafeRun("ResourceVeinSwapTool.ReplaceAllResourceVeins", ResourceVeinSwapTool.ReplaceAllResourceVeins);
        SafeRun("BlueberryBushSwapTool.ReplaceAllBerryBushes", BlueberryBushSwapTool.ReplaceAllBerryBushes);
        SafeRun("MeshyBatchPrefabSwapTool.ApplyAllBatchMeshyBuildings", MeshyBatchPrefabSwapTool.ApplyAllBatchMeshyBuildings);
        SafeRun("ConceptIconAssignerTool.ApplyConceptIcons", ConceptIconAssignerTool.ApplyConceptIcons);
        SafeRun("UnitRoleModelsSetupTool.ApplyAllUnitModels", UnitRoleModelsSetupTool.ApplyAllUnitModels);
        SafeRun("LandscapeDepthPolishTool.ApplyLandscapeDepthPolish", LandscapeDepthPolishTool.ApplyLandscapeDepthPolish);

        // 6. Ensure RiverWater + RiverNavBlocker + P1 Starter Base exist cleanly, re-sync BuildingDefinitions, and focus camera.
        EnsureRiverAndStarterBase();
        RegisterAllBuildingDefinitions();
        FocusCameraOnPlayer1();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[SceneRecoveryTool] Full 480x480m valley, all managers, all Meshy buildings (including Sawpit), 2D icons, unit rigs, and landscape polish recovered and saved to SampleScene.unity!");
    }

    [MenuItem("Tools/World/Fix Missing River & Starter Base")]
    public static void FixMissingRiverAndStarterBase()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[SceneRecoveryTool] Exit Play Mode first!");
            return;
        }

        EnsureRiverAndStarterBase();
        FocusCameraOnPlayer1();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[SceneRecoveryTool] Restored RiverWater, RiverNavBlocker, NavMesh, and Player 1 Starter Base (VillageCamp)!");
    }

    [MenuItem("Tools/World/Carve Deep River & Fix Water (Backlog #1)")]
    public static void CarveDeepRiverAndFixWater()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[SceneRecoveryTool] Exit Play Mode first!");
            return;
        }

        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[SceneRecoveryTool] No active Terrain found!");
            return;
        }

        // Ensure Terrain Y origin sits below the carved riverbed (-4.0m) so negative river/pond depths are never clamped to 0.
        Vector3 pos = terrain.transform.position;
        if (pos.y > -4.0f)
        {
            terrain.transform.position = new Vector3(pos.x, -4.0f, pos.z);
            EditorUtility.SetDirty(terrain);
        }

        // Re-sculpt river (-2.60m), tributaries (-1.15m), ponds, and water meshes, then ensure WaterWorks URP materials.
        TerrainRuleGeneratorTool.QuickApplyDefault();
        EnsureRiverAndStarterBase();
        WaterWorksIntegratorTool.ApplyWaterWorks();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[SceneRecoveryTool] Backlog #1 complete: Carved deep river (-2.60m) & tributaries (-1.15m) with Terrain Y=-4.0m, applied WaterWorks URP river/pond materials, rebaked NavMesh, and saved SampleScene.unity!");
    }

    [MenuItem("Tools/World/Spawn Missing Gold Veins")]
    public static void SpawnMissingGoldVeins()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[SceneRecoveryTool] Exit Play Mode first!");
            return;
        }

        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        GameObject env = GameObject.Find("[Environment]");
        Transform resNodes = env != null ? env.transform.Find("ResourceNodes") : null;
        if (resNodes == null)
        {
            GameObject rn = new GameObject("ResourceNodes");
            if (env != null) rn.transform.SetParent(env.transform, false);
            resNodes = rn.transform;
        }

        Transform goldGroup = resNodes.Find("GoldVeins");
        if (goldGroup == null)
        {
            GameObject gg = new GameObject("GoldVeins");
            gg.transform.SetParent(resNodes, false);
            goldGroup = gg.transform;
        }

        // Remove any existing empty/old GoldVeins only if count == 0
        int existingGold = 0;
        HarvestableNode[] allNodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include);
        for (int i = 0; i < allNodes.Length; i++)
        {
            if (allNodes[i] != null && allNodes[i].resourceType == ResourceType.Gold) existingGold++;
        }

        Vector2[] goldCoords =
        {
            new Vector2(-105f, -95f),
            new Vector2(-78f,  -142f),
            new Vector2(-158f, -68f),
            new Vector2(-38f,   42f),
            new Vector2( 56f,  -44f),
            new Vector2( 105f,  95f),
            new Vector2( 78f,   142f),
            new Vector2( 158f,  68f)
        };

        int spawned = 0;
        for (int i = 0; i < goldCoords.Length; i++)
        {
            string nodeName = $"GoldVein_{i + 1}";
            if (goldGroup.Find(nodeName) != null) continue;

            Vector3 pos = new Vector3(goldCoords[i].x, 0f, goldCoords[i].y);
            if (terrain != null)
            {
                pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y;
            }

            GameObject go = new GameObject(nodeName);
            go.transform.SetParent(goldGroup, false);
            go.transform.position = pos;

            BoxCollider col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.0f, 0f);
            col.size = new Vector3(2.8f, 2.2f, 2.8f);

            HarvestableNode node = go.AddComponent<HarvestableNode>();
            node.resourceType = ResourceType.Gold;

            EnsureComponent<SaveableEntity>(go);
            EditorUtility.SetDirty(go);
            spawned++;
        }

        // Apply Meshy 3D GoldVein model (and keep Stone & Iron veins on Meshy models).
        ResourceVeinSwapTool.ReplaceAllResourceVeins();
        Debug.Log($"[SceneRecoveryTool] Existing Gold={existingGold}, Spawned={spawned} Gold veins and applied Meshy 3D GoldVein models!");
    }

    private static void EnsureRiverAndStarterBase()
    {
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();

        // 1. Ensure [Environment]/River/RiverWater exists with RiverWaterMesh.asset & M_WaterWorks_River.mat.
        GameObject env = GameObject.Find("[Environment]");
        Transform riverParent = env != null ? env.transform.Find("River") : null;
        if (riverParent == null)
        {
            GameObject rp = new GameObject("River");
            if (env != null) rp.transform.SetParent(env.transform, false);
            riverParent = rp.transform;
        }

        Mesh riverMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Terrain/RiverWaterMesh.asset");
        Material riverMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Water/M_WaterWorks_River.mat")
                         ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Water/M_WaterWorks_Pond.mat")
                         ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/WaterWorks/Materials/SSR_Water.mat");

        Transform existingRiver = riverParent.Find("RiverWater");
        GameObject riverGo = existingRiver != null ? existingRiver.gameObject : new GameObject("RiverWater");
        riverGo.transform.SetParent(riverParent, false);
        riverGo.transform.position = Vector3.zero;
        riverGo.transform.rotation = Quaternion.identity;
        riverGo.transform.localScale = Vector3.one;
        riverGo.SetActive(true);

        MeshFilter rmf = EnsureComponent<MeshFilter>(riverGo);
        if (riverMesh != null) rmf.sharedMesh = riverMesh;

        MeshRenderer rmr = EnsureComponent<MeshRenderer>(riverGo);
        rmr.enabled = true;
        if (riverMat != null) rmr.sharedMaterial = riverMat;
        rmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rmr.receiveShadows = true;
        EditorUtility.SetDirty(riverGo);

        // 2. Ensure RiverNavBlocker exists under VillageTerrain with RiverNavBlockerMesh.asset.
        Mesh blockerMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Terrain/RiverNavBlockerMesh.asset");
        Transform blockerParent = terrain != null ? terrain.transform : riverParent;
        Transform existingBlocker = blockerParent.Find("RiverNavBlocker");
        if (existingBlocker == null)
        {
            GameObject found = GameObject.Find("RiverNavBlocker");
            if (found != null) existingBlocker = found.transform;
        }
        GameObject blockerGo = existingBlocker != null ? existingBlocker.gameObject : new GameObject("RiverNavBlocker");
        blockerGo.transform.SetParent(blockerParent, false);
        blockerGo.transform.position = Vector3.zero;
        blockerGo.transform.rotation = Quaternion.identity;
        blockerGo.transform.localScale = Vector3.one;
        blockerGo.SetActive(true);

        MeshCollider bmc = EnsureComponent<MeshCollider>(blockerGo);
        if (blockerMesh != null) bmc.sharedMesh = blockerMesh;
        bmc.enabled = true;

        Unity.AI.Navigation.NavMeshModifier bmod = EnsureComponent<Unity.AI.Navigation.NavMeshModifier>(blockerGo);
        bmod.overrideArea = true;
        bmod.area = 1; // Not Walkable
        bmod.ignoreFromBuild = false;
        EditorUtility.SetDirty(blockerGo);

        // 3. Ensure Player 1 Starter Base (VillageCamp) exists at P1 clearing (-130, terrainY, -126).
        KeepBuilding existingKeep = null;
        KeepBuilding[] keeps = Object.FindObjectsByType<KeepBuilding>(FindObjectsInactive.Include);
        for (int i = 0; i < keeps.Length; i++)
        {
            if (keeps[i] != null && keeps[i].factionId == 0)
            {
                existingKeep = keeps[i];
                break;
            }
        }

        Vector3 p1Pos = new Vector3(-130f, 0f, -126f);
        if (terrain != null)
        {
            p1Pos.y = terrain.SampleHeight(p1Pos) + terrain.transform.position.y;
        }

        if (existingKeep == null)
        {
            GameObject campPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/VillageCamp.prefab");
            if (campPrefab != null)
            {
                GameObject buildingsRoot = GameObject.Find("PlacedBuildings") ?? GameObject.Find("[Buildings]");
                GameObject campGo = (GameObject)PrefabUtility.InstantiatePrefab(campPrefab);
                campGo.name = "VillageCamp_P1";
                if (buildingsRoot != null) campGo.transform.SetParent(buildingsRoot.transform, true);
                campGo.transform.position = p1Pos;
                campGo.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
                EditorUtility.SetDirty(campGo);
            }
        }

        // Ensure starter villagers are standing cleanly around the P1 starter base on the ground.
        GameObject villagersGroup = GameObject.Find("Villagers");
        if (villagersGroup != null)
        {
            Vector3[] offsets =
            {
                new Vector3(5.5f, 0f, 2.0f),
                new Vector3(4.0f, 0f, 5.0f),
                new Vector3(2.0f, 0f, 5.5f)
            };
            int idx = 0;
            foreach (Transform child in villagersGroup.transform)
            {
                Vector3 vPos = p1Pos + offsets[idx % offsets.Length];
                if (terrain != null) vPos.y = terrain.SampleHeight(vPos) + terrain.transform.position.y;
                child.position = vPos;
                EditorUtility.SetDirty(child);
                idx++;
            }
        }

        // 4. Rebake NavMeshSurfaces so RiverNavBlocker is respected and CentralStoneBridge connects both banks.
        Unity.AI.Navigation.NavMeshSurface[] surfaces = Object.FindObjectsByType<Unity.AI.Navigation.NavMeshSurface>(FindObjectsInactive.Exclude);
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null && surfaces[i].enabled)
            {
                surfaces[i].BuildNavMesh();
                EditorUtility.SetDirty(surfaces[i]);
            }
        }
    }

    private static void EnsureCleanTerrain()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Terrain"))
        {
            AssetDatabase.CreateFolder("Assets", "Terrain");
        }

        TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
        if (td == null)
        {
            td = new TerrainData
            {
                heightmapResolution = 513,
                alphamapResolution = 512,
                baseMapResolution = 512,
                size = new Vector3(480f, 60f, 480f)
            };
            td.SetDetailResolution(512, 16);
            AssetDatabase.CreateAsset(td, TerrainDataPath);
            AssetDatabase.SaveAssets();
        }

        Terrain terrain = Object.FindAnyObjectByType<Terrain>();
        if (terrain == null)
        {
            GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
            terrainGo.name = "VillageTerrain";
            Transform env = GameObject.Find("[Environment]")?.transform;
            if (env != null) terrainGo.transform.SetParent(env, false);
            terrain = terrainGo.GetComponent<Terrain>();
        }
        else
        {
            terrain.terrainData = td;
            TerrainCollider tc = terrain.GetComponent<TerrainCollider>();
            if (tc != null) tc.terrainData = td;
        }

        terrain.transform.position = new Vector3(-240f, -4.0f, -240f);
        terrain.detailObjectDistance = 70f;
        terrain.detailObjectDensity = 0.5f;
        EditorUtility.SetDirty(terrain);
    }

    private static void EnsureAllGameManagers()
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            gm = new GameObject("GameManager");
            GameObject sys = GameObject.Find("[Systems]");
            if (sys != null) gm.transform.SetParent(sys.transform, false);
        }

        EnsureComponent<GameStateManager>(gm);
        EnsureComponent<TechTreeHUD>(gm);
        EnsureComponent<VillageFoodManager>(gm);
        EnsureComponent<VillageApprovalManager>(gm);
        EnsureComponent<VillageAudioManager>(gm);
        EnsureComponent<VillageToastHUD>(gm);
        EnsureComponent<StylizedCloudLayer>(gm);
        EnsureComponent<MusterManager>(gm);
        EnsureComponent<ControlGroupManager>(gm);
        EnsureComponent<TacticalMinimapHUD>(gm);
        EnsureComponent<FogOfWarManager>(gm);
        EnsureComponent<DirtRoadSystem>(gm);
        EnsureComponent<SettingsMenuHUD>(gm);
        EnsureComponent<EndRunHUD>(gm);
        EnsureComponent<AmbientVillageLife>(gm);

        WeatherManager weather = EnsureComponent<WeatherManager>(gm);
        if (weather != null)
        {
            SerializedObject wso = new SerializedObject(weather);
            SerializedProperty rainProp = wso.FindProperty("enableRain");
            if (rainProp != null) { rainProp.boolValue = false; wso.ApplyModifiedPropertiesWithoutUndo(); }
            EditorUtility.SetDirty(weather);
        }

        TimeManager timeMgr = EnsureComponent<TimeManager>(gm);
        if (timeMgr != null)
        {
            timeMgr.nightEveryNDays = 4;
            EditorUtility.SetDirty(timeMgr);
        }

        // Wire TechManager with all TechDefinition assets.
        TechManager techMgr = EnsureComponent<TechManager>(gm);
        if (techMgr != null)
        {
            string[] techGuids = AssetDatabase.FindAssets("t:TechDefinition", new[] { "Assets/Data/Tech" });
            List<TechDefinition> techs = new List<TechDefinition>(techGuids.Length);
            for (int i = 0; i < techGuids.Length; i++)
            {
                TechDefinition td = AssetDatabase.LoadAssetAtPath<TechDefinition>(AssetDatabase.GUIDToAssetPath(techGuids[i]));
                if (td != null) techs.Add(td);
            }
            techMgr.allTechs = techs;
            EditorUtility.SetDirty(techMgr);
        }

        // Wire RaidManager with EnemyRaider prefab and [Units]/Enemies container.
        RaidManager raidMgr = EnsureComponent<RaidManager>(gm);
        if (raidMgr != null)
        {
            GameObject raiderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderPrefabPath);
            if (raiderPrefab != null) raidMgr.raiderPrefab = raiderPrefab;

            GameObject enemiesGroup = GameObject.Find("Enemies");
            if (enemiesGroup == null)
            {
                enemiesGroup = new GameObject("Enemies");
                GameObject unitsGroup = GameObject.Find("[Units]");
                if (unitsGroup != null) enemiesGroup.transform.SetParent(unitsGroup.transform, false);
            }
            raidMgr.enemiesParent = enemiesGroup.transform;
            EditorUtility.SetDirty(raidMgr);
        }

        EditorUtility.SetDirty(gm);
    }

    private static T EnsureComponent<T>(GameObject go) where T : Component
    {
        T comp = go.GetComponent<T>();
        if (comp == null) comp = go.AddComponent<T>();
        return comp;
    }

    private static void RemoveLegacyStarterBuildings()
    {
        string[] legacyNames = { "Campfire", "Woodpile", "Well" };
        for (int i = 0; i < legacyNames.Length; i++)
        {
            GameObject obj = GameObject.Find(legacyNames[i]);
            if (obj != null)
            {
                Object.DestroyImmediate(obj);
            }
        }
    }

    private static void RegisterAllBuildingDefinitions()
    {
        string[] guids = AssetDatabase.FindAssets("t:BuildingDefinition", new[] { "Assets/Data/Buildings" });
        List<BuildingDefinition> defs = new List<BuildingDefinition>(guids.Length);
        BuildingDefinition townCenter = null;
        BuildingDefinition well = null;

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
            if (def == null) continue;
            if (def.name == "VillageCamp") townCenter = def;
            else if (def.name == "Well") well = def;
            else defs.Add(def);
        }

        defs.Sort((a, b) => string.Compare(a.buildingName, b.buildingName, System.StringComparison.OrdinalIgnoreCase));
        if (well != null) defs.Insert(0, well);
        if (townCenter != null) defs.Insert(0, townCenter);

        BuildBarHUD bar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (bar != null)
        {
            bar.buildings = new List<BuildingDefinition>(defs);
            EditorUtility.SetDirty(bar);
        }

        SaveGameManager sgm = Object.FindAnyObjectByType<SaveGameManager>();
        if (sgm != null)
        {
            sgm.buildingDefinitions = new List<BuildingDefinition>(defs);
            EditorUtility.SetDirty(sgm);
        }
    }

    private static void FocusCameraOnPlayer1()
    {
        RTSCameraController cam = Object.FindAnyObjectByType<RTSCameraController>();
        if (cam != null)
        {
            Vector3 p = cam.transform.position;
            cam.transform.position = new Vector3(-130f, p.y, -126f);
            EditorUtility.SetDirty(cam.transform);
        }
    }

    private static void SafeRun(string label, System.Action action)
    {
        try
        {
            action?.Invoke();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[SceneRecoveryTool] {label} warning: {ex.Message}");
        }
    }
}
#endif
