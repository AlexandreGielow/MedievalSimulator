using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Automated QA & Multiplayer Pre-Flight Verification tool
/// ([MenuItem("Tools/QA/Verify Batch 10 & LAN Readiness")]).
/// Audits the 360x360m map, centered river, dual organic ponds, Woodcutter/ConstructionRig/Siege prefabs,
/// SaveGameManager definitions, NavMesh, and missing script references in one click.
/// </summary>
public static class Batch10QAVerifierTool
{
    [MenuItem("Tools/QA/Verify Batch 10 & LAN Readiness")]
    public static void RunVerification()
    {
        int passed = 0;
        int failed = 0;
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[Batch10QAVerifier] === Pre-Flight QA Report ===");

        void Check(string label, bool ok, string detail)
        {
            if (ok)
            {
                passed++;
                report.AppendLine($"  [PASS] {label}: {detail}");
            }
            else
            {
                failed++;
                report.AppendLine($"  [FAIL] {label}: {detail}");
            }
        }

        // 1. 360x360m Terrain & Centered River
        Terrain terrain = Terrain.activeTerrain ?? Object.FindAnyObjectByType<Terrain>();
        Check("Terrain Size", terrain != null && terrain.terrainData != null && terrain.terrainData.size.x >= 359f,
            terrain != null && terrain.terrainData != null ? $"{terrain.terrainData.size}" : "Missing Terrain");

        GameObject riverWater = GameObject.Find("[Environment]/River/RiverWater") ?? GameObject.Find("RiverWater");
        MeshRenderer riverMr = riverWater != null ? riverWater.GetComponent<MeshRenderer>() : null;
        Check("RiverWater & WaterWorks Mat", riverMr != null && riverMr.enabled && riverMr.sharedMaterial != null && riverMr.sharedMaterial.name.Contains("WaterWorks"),
            riverMr != null && riverMr.sharedMaterial != null ? riverMr.sharedMaterial.name : "Missing or unassigned");

        // 2. Dual Organic Ponds & Swimming Fish
        GameObject westPond = GameObject.Find("[Environment]/Pond/PondWater");
        GameObject eastPond = GameObject.Find("[Environment]/Pond/EastPondWater");
        GameObject westFish = GameObject.Find("[Environment]/Pond/FishSchool");
        GameObject eastFish = GameObject.Find("[Environment]/Pond/EastFishSchool");
        Check("Dual Organic Ponds", westPond != null && eastPond != null,
            $"West={(westPond != null ? "OK" : "MISSING")}, East={(eastPond != null ? "OK" : "MISSING")}");
        Check("Pond Fish Schools", westFish != null && eastFish != null,
            $"WestFish={(westFish != null ? "OK" : "MISSING")}, EastFish={(eastFish != null ? "OK" : "MISSING")}");

        // 3. EnemySpawnCamp & NavMesh
        GameObject enemyCamp = GameObject.Find("[Buildings]/EnemySpawnCamp");
        Check("EnemySpawnCamp (NE P2 Anchor)", enemyCamp != null,
            enemyCamp != null ? $"{enemyCamp.transform.position}" : "Missing");

        NavMeshSurface[] navSurfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        bool hasBakedNav = false;
        for (int i = 0; i < navSurfaces.Length; i++)
            if (navSurfaces[i] != null && navSurfaces[i].navMeshData != null) hasBakedNav = true;
        Check("NavMesh Baked", hasBakedNav, $"{navSurfaces.Length} surface(s) found");

        // 4. Core Prefabs: ConstructionRig, Woodcutter, SiegeWorkshop
        GameObject rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/ConstructionRig.prefab");
        Check("ConstructionRig Prefab", rigPrefab != null && rigPrefab.transform.Find("FoundationStage") != null && rigPrefab.transform.Find("FramingStage") != null,
            rigPrefab != null ? "FoundationStage + FramingStage OK" : "Missing ConstructionRig.prefab");

        GameObject woodcutterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/Woodcutter.prefab");
        Check("Woodcutter Prefab Worker Component", woodcutterPrefab != null && woodcutterPrefab.GetComponent<WoodcutterCampBuilding>() != null,
            woodcutterPrefab != null ? "WoodcutterCampBuilding attached" : "Missing Woodcutter.prefab");

        GameObject siegePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/SiegeWorkshop.prefab");
        SiegeWorkshopBuilding swb = siegePrefab != null ? siegePrefab.GetComponent<SiegeWorkshopBuilding>() : null;
        Check("SiegeWorkshop Prefab (Ram + Catapult)", swb != null && swb.batteringRamPrefab != null && swb.mangonelPrefab != null,
            swb != null ? $"Ram={(swb.batteringRamPrefab != null ? "OK" : "NULL")}, Catapult={(swb.mangonelPrefab != null ? "OK" : "NULL")}" : "Missing SiegeWorkshop.prefab");

        // 5. SaveGameManager & DayNightController
        SaveGameManager sgm = Object.FindAnyObjectByType<SaveGameManager>();
        Check("SaveGameManager", sgm != null && sgm.buildingDefinitions != null && sgm.buildingDefinitions.Count >= 12,
            sgm != null ? $"{sgm.buildingDefinitions.Count} BuildingDefinitions registered" : "Missing SaveGameManager");

        DayNightController dnc = Object.FindAnyObjectByType<DayNightController>();
        Check("DayNightController + Cloud Shadows", dnc != null && dnc.sunLight != null && dnc.enableCloudShadows,
            dnc != null ? $"sunLight={(dnc.sunLight != null ? dnc.sunLight.name : "NULL")}, clouds={dnc.enableCloudShadows}" : "Missing DayNightController");

        // 6. Missing Scripts Audit across active scene
        int missingScripts = 0;
        GameObject[] allGos = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allGos.Length; i++)
        {
            missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(allGos[i]);
        }
        Check("Zero Missing Scripts in Scene", missingScripts == 0, $"{missingScripts} missing script(s) across {allGos.Length} objects");

        report.AppendLine($"[Batch10QAVerifier] Summary: {passed} PASSED, {failed} FAILED.");
        if (failed > 0) Debug.LogWarning(report.ToString());
        else Debug.Log(report.ToString());
    }
}
