using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Wires the reusable Health and VillagerCombatStats components onto all scene villagers
/// and the Villager.prefab template so existing and newly immigrated villagers have live
/// skill-derived HP, Attack, Defense, Range, and Combat Role.
/// </summary>
public static class VillagerHealthWiringTool
{
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";

    [MenuItem("Tools/MedievalSimulator/Wire Villager Health & Combat Stats")]
    public static void WireAllVillagers()
    {
        // Reload scene cleanly from disk if any unsaved stale MonoScript references exist in memory.
        string activePath = EditorSceneManager.GetActiveScene().path;
        if (!string.IsNullOrEmpty(activePath))
        {
            EditorSceneManager.OpenScene(activePath, OpenSceneMode.Single);
        }

        int sceneCount = 0;

        // 1. Wire all active & inactive villagers in the open scene.
        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (sceneVillagers.Length == 0)
        {
            Debug.LogError("[VillagerHealthWiringTool] Found 0 RTSVillager components after scene reload! Aborting without modifying scene or prefab.");
            return;
        }

        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            if (sceneVillagers[i] != null)
            {
                WireVillagerGameObject(sceneVillagers[i].gameObject);
                sceneCount++;
            }
        }

        // 2. Wire Villager.prefab so dynamically spawned immigrants automatically include Health & VillagerCombatStats.
        bool prefabWired = false;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(VillagerPrefabPath);
            try
            {
                WireVillagerGameObject(prefabRoot);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, VillagerPrefabPath);
                prefabWired = true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[VillagerHealthWiringTool] Wired Health + VillagerCombatStats on {sceneCount} scene villager(s) and Villager.prefab={prefabWired}.");
    }

    private static void WireVillagerGameObject(GameObject go)
    {
        Health health = go.GetComponent<Health>();
        if (health == null)
        {
            health = go.AddComponent<Health>();
        }

        health.baseMaxHealth = 80;
        health.maxHealth = 80;
        health.currentHealth = 80;
        health.defense = 1;
        health.enablePassiveRegen = true;
        health.regenDelayAfterDamage = 10f;
        health.regenPerSecond = 1.5f;
        health.destroyOnDeath = false;

        VillagerSkills skills = go.GetComponent<VillagerSkills>();
        VillagerCombatStats combatStats = go.GetComponent<VillagerCombatStats>();
        if (combatStats == null)
        {
            combatStats = go.AddComponent<VillagerCombatStats>();
        }

        combatStats.villagerSkills = skills;
        combatStats.health = health;
        combatStats.RecalculateStats(healHealthDelta: false);

        RTSVillager villager = go.GetComponent<RTSVillager>();
        if (villager != null)
        {
            villager.health = health;
            villager.combatStats = combatStats;
            EditorUtility.SetDirty(villager);
        }

        EditorUtility.SetDirty(health);
        EditorUtility.SetDirty(combatStats);
        EditorUtility.SetDirty(go);
    }
}
