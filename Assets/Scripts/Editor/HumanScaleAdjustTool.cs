#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Scales all human units (Villager.prefab, EnemyRaider.prefab, and any non-prefab scene humans)
/// down by 20% (0.80x) while keeping all building sizes completely untouched and preserving
/// boot grounding, ToolAnchor / ShieldAnchor proportions, and collider/agent heights.
/// </summary>
public static class HumanScaleAdjustTool
{
    private const float ScaleFactor = 0.80f;
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string EnemyRaiderPrefabPath = "Assets/Prefabs/Enemies/EnemyRaider.prefab";

    [MenuItem("Tools/Units/Scale Humans Down 20%")]
    public static void ScaleHumansDown20Percent()
    {
        int updatedPrefabs = 0;
        if (ScaleUnitPrefab(VillagerPrefabPath)) updatedPrefabs++;
        if (ScaleUnitPrefab(EnemyRaiderPrefabPath)) updatedPrefabs++;

        int updatedScene = 0;
        if (!Application.isPlaying)
        {
            RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < villagers.Length; i++)
            {
                if (villagers[i] == null) continue;
                // Skip prefab instances that already inherited the updated Villager.prefab scale.
                string srcPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(villagers[i].gameObject);
                if (srcPath == VillagerPrefabPath) continue;
                if (ScaleHumanHierarchy(villagers[i].gameObject))
                {
                    EditorUtility.SetDirty(villagers[i].gameObject);
                    updatedScene++;
                }
            }

            EnemyUnit[] enemies = Object.FindObjectsByType<EnemyUnit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] == null) continue;
                string srcPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(enemies[i].gameObject);
                if (srcPath == EnemyRaiderPrefabPath) continue;
                if (ScaleHumanHierarchy(enemies[i].gameObject))
                {
                    EditorUtility.SetDirty(enemies[i].gameObject);
                    updatedScene++;
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[HumanScaleAdjustTool] Scaled humans by {ScaleFactor:F2}x (-20%): {updatedPrefabs} prefab(s), {updatedScene} standalone scene unit(s). Building sizes untouched.");
    }

    private static bool ScaleUnitPrefab(string prefabPath)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return false;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            bool changed = ScaleHumanHierarchy(root);
            if (changed)
            {
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            return changed;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool ScaleHumanHierarchy(GameObject root)
    {
        if (root == null) return false;
        bool changed = false;

        Transform vis = root.transform.Find("CharacterVisual") ?? root.transform.Find("Visual") ?? root.transform.Find("Body");
        if (vis != null)
        {
            vis.localScale *= ScaleFactor;
            vis.localPosition = new Vector3(vis.localPosition.x * ScaleFactor, vis.localPosition.y * ScaleFactor, vis.localPosition.z * ScaleFactor);
            changed = true;
        }
        else
        {
            // Fallback: scale all direct renderer children (excluding SelectionRing / HorseMount).
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform ch = root.transform.GetChild(i);
                string cn = ch.name.ToLowerInvariant();
                if (cn.Contains("selection") || cn.Contains("ring") || cn.Contains("horse") || cn.Contains("mount") || cn.Contains("cart"))
                    continue;
                if (ch.GetComponentInChildren<Renderer>(true) != null)
                {
                    ch.localScale *= ScaleFactor;
                    ch.localPosition = new Vector3(ch.localPosition.x * ScaleFactor, ch.localPosition.y * ScaleFactor, ch.localPosition.z * ScaleFactor);
                    changed = true;
                }
            }
        }

        // Scale tool & shield anchors proportionally so weapons/tools stay in hand at the new human size.
        string[] anchorNames = { "ToolAnchor", "ShieldAnchor", "WeaponAnchor", "RightHandAnchor", "LeftHandAnchor" };
        for (int i = 0; i < anchorNames.Length; i++)
        {
            Transform a = root.transform.Find(anchorNames[i]);
            if (a != null)
            {
                a.localPosition *= ScaleFactor;
                a.localScale *= ScaleFactor;
            }
        }

        CapsuleCollider cap = root.GetComponent<CapsuleCollider>();
        if (cap != null)
        {
            cap.height *= ScaleFactor;
            cap.radius *= ScaleFactor;
            cap.center = new Vector3(cap.center.x, cap.height * 0.5f, cap.center.z);
        }

        NavMeshAgent agent = root.GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.height *= ScaleFactor;
            agent.radius *= ScaleFactor;
        }

        return changed;
    }
}
#endif
