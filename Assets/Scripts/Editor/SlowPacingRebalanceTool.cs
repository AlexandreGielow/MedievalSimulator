#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Applies the Cohesive Slow-Pacing Rebalance across all serialized ScriptableObjects,
/// building prefabs, villager prefab, and active scene villagers.
/// </summary>
public static class SlowPacingRebalanceTool
{
    [MenuItem("Tools/Medieval Simulator/Apply Cohesive Slow-Pacing Rebalance")]
    public static void ApplyRebalance()
    {
        int updatedAssets = 0;

        // 1. Pacing Profiles
        GamePacingProfile sp = AssetDatabase.LoadAssetAtPath<GamePacingProfile>("Assets/Data/Pacing/Pacing_SinglePlayer.asset");
        if (sp != null)
        {
            sp.gatherSpeedMultiplier = 1.0f;
            sp.refiningSpeedMultiplier = 1.0f;
            sp.metalForgeSpeedMultiplier = 1.0f;
            sp.constructionSpeedMultiplier = 1.0f;
            sp.researchTimeMultiplier = 1.0f;
            sp.trainingTimeMultiplier = 1.0f;
            EditorUtility.SetDirty(sp);
            updatedAssets++;
        }

        GamePacingProfile pvp = AssetDatabase.LoadAssetAtPath<GamePacingProfile>("Assets/Data/Pacing/Pacing_PvP.asset");
        if (pvp != null)
        {
            pvp.gatherSpeedMultiplier = 1.50f;
            pvp.refiningSpeedMultiplier = 1.50f;
            pvp.metalForgeSpeedMultiplier = 1.0f;
            pvp.constructionSpeedMultiplier = 1.50f;
            pvp.researchTimeMultiplier = 0.65f;
            pvp.trainingTimeMultiplier = 0.67f;
            EditorUtility.SetDirty(pvp);
            updatedAssets++;
        }

        // 2. All 14 TechDefinition assets
        var techTimings = new Dictionary<string, float>
        {
            { "crop_rotation", 45f },
            { "logging_efficiency", 45f },
            { "iron_axes", 50f },
            { "palisade_bracing", 50f },
            { "tailoring", 55f },
            { "fletching", 62f },
            { "forged_blades", 62f },
            { "reinforced_carts", 62f },
            { "stone_masonry", 68f },
            { "crossbows", 72f },
            { "deep_mining", 85f },
            { "guild_charters", 85f },
            { "heavy_forging", 92f },
            { "castellation", 100f }
        };

        string[] techGuids = AssetDatabase.FindAssets("t:TechDefinition", new[] { "Assets/Data/Tech" });
        int updatedTechs = 0;
        for (int i = 0; i < techGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(techGuids[i]);
            TechDefinition td = AssetDatabase.LoadAssetAtPath<TechDefinition>(path);
            if (td != null && techTimings.TryGetValue(td.techId, out float newSec))
            {
                td.researchSeconds = newSec;
                EditorUtility.SetDirty(td);
                updatedTechs++;
            }
        }

        // 3. Building Prefabs
        int updatedPrefabs = 0;
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/FarmField.prefab", root =>
        {
            var c = root.GetComponent<FarmFieldPlot>();
            if (c != null) c.daysToGrow = 2.5f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/FishermanHut.prefab", root =>
        {
            var c = root.GetComponent<FishermanHutBuilding>();
            if (c != null) c.catchDurationSeconds = 18f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/LivestockPasture.prefab", root =>
        {
            var c = root.GetComponent<LivestockPastureBuilding>();
            if (c != null) c.meatCycleSeconds = 42f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/ForesterLodge.prefab", root =>
        {
            var c = root.GetComponent<ForesterLodgeBuilding>();
            if (c != null) c.plantWorkSeconds = 9f;
        });

        // Refineries
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Sawpit.prefab", root =>
        {
            var c = root.GetComponent<RefineryProduction>();
            if (c != null) c.refineDurationSeconds = 16f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/BakeryMill.prefab", root =>
        {
            var c = root.GetComponent<RefineryProduction>();
            if (c != null) c.refineDurationSeconds = 16f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Smelter.prefab", root =>
        {
            var c = root.GetComponent<RefineryProduction>();
            if (c != null) c.refineDurationSeconds = 22f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Stonecutter.prefab", root =>
        {
            var c = root.GetComponent<RefineryProduction>();
            if (c != null) c.refineDurationSeconds = 20f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/WeaverWorkshop.prefab", root =>
        {
            var c = root.GetComponent<RefineryProduction>();
            if (c != null) c.refineDurationSeconds = 22f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/TailorTannery.prefab", root =>
        {
            var c = root.GetComponent<RefineryProduction>();
            if (c != null) c.refineDurationSeconds = c.outputResource == ResourceType.Clothing ? 22f : 24f;
        });

        // Weapons, Armor & Shields
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Blacksmith.prefab", root =>
        {
            var c = root.GetComponent<BlacksmithProduction>();
            if (c != null)
            {
                c.bowCraftSeconds = 22f;
                c.swordCraftSeconds = 26f;
                c.spearCraftSeconds = 26f;
                c.crossbowCraftSeconds = 32f;
                c.mailArmorCraftSeconds = 34f;
            }
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Armorer.prefab", root =>
        {
            var c = root.GetComponent<ArmorerProduction>();
            if (c != null)
            {
                c.leatherArmorSeconds = 24f;
                c.mailArmorSeconds = 34f;
            }
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Shieldmaker.prefab", root =>
        {
            var c = root.GetComponent<ShieldmakerProduction>();
            if (c != null)
            {
                c.woodenShieldSeconds = 22f;
                c.reinforcedShieldSeconds = 30f;
            }
        });

        // Military Training
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Barracks.prefab", root =>
        {
            var c = root.GetComponent<MilitaryTrainingBuilding>();
            if (c != null) c.cycleDuration = 16f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/ArcheryRange.prefab", root =>
        {
            var c = root.GetComponent<MilitaryTrainingBuilding>();
            if (c != null) c.cycleDuration = 16f;
        });
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Buildings/Stable.prefab", root =>
        {
            var c = root.GetComponent<MilitaryTrainingBuilding>();
            if (c != null) c.cycleDuration = 16f;
        });

        // Villager Prefab + Scene Villagers
        updatedPrefabs += UpdatePrefab("Assets/Prefabs/Villagers/Villager.prefab", root =>
        {
            var c = root.GetComponent<RTSVillager>();
            if (c != null) c.baseChopDuration = 5.0f;
        });

        int sceneVillagers = 0;
        RTSVillager[] activeVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include);
        for (int i = 0; i < activeVillagers.Length; i++)
        {
            if (activeVillagers[i] != null)
            {
                activeVillagers[i].baseChopDuration = 5.0f;
                EditorUtility.SetDirty(activeVillagers[i]);
                sceneVillagers++;
            }
        }

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        Debug.Log($"[SlowPacingRebalanceTool] Rebalance applied: {updatedAssets} pacing profiles, {updatedTechs} techs, {updatedPrefabs} prefabs, {sceneVillagers} scene villager(s).");
    }

    private static int UpdatePrefab(string prefabPath, System.Action<GameObject> mutator)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return 0;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            mutator(root);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return 1;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
#endif
