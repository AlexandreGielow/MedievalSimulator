#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click, idempotent cleanup tool ([MenuItem("Tools/World/Remove Jermesa Rocks From Map")])
/// that removes all placed Jermesa "Mountain Terrain, Rocks and Tree" scenic rock groups,
/// SpringRocks_* clusters, and any broken/missing-prefab Jermesa rock instances from the active scene
/// while strictly preserving all harvestable Stone / Iron / Gold resource nodes.
/// </summary>
public static class RemoveJermesaRocksTool
{
    [MenuItem("Tools/World/Remove Jermesa Rocks From Map")]
    public static void RemoveJermesaRocks()
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Remove Jermesa Rocks From Map");

        List<GameObject> toDestroy = new List<GameObject>();
        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            GameObject go = t.gameObject;

            // Never remove harvestable Stone / Iron / Gold resource nodes or buildings.
            if (go.GetComponent<HarvestableNode>() != null || go.GetComponentInParent<HarvestableNode>() != null) continue;
            if (go.GetComponent<LandmarkInfo>() != null || go.GetComponentInParent<LandmarkInfo>() != null) continue;

            string lower = go.name.ToLowerInvariant();
            bool isJermesaGroup = lower.Contains("jermesa") ||
                                  lower == "scenicrocks" ||
                                  lower.StartsWith("springrocks_") ||
                                  lower.StartsWith("springboulder_") ||
                                  lower.Contains("rock_set");

            bool isMissingRockPrefab = false;
            if (!isJermesaGroup && PrefabUtility.IsPrefabAssetMissing(go))
            {
                if (lower.Contains("rock") || lower.Contains("boulder") || lower.Contains("stone") || lower.Contains("mountain"))
                {
                    isMissingRockPrefab = true;
                }
            }

            if (isJermesaGroup || isMissingRockPrefab)
            {
                toDestroy.Add(go);
            }
        }

        // Remove only top-most objects in toDestroy so we don't double-destroy children.
        HashSet<GameObject> set = new HashSet<GameObject>(toDestroy);
        int removedCount = 0;
        for (int i = 0; i < toDestroy.Count; i++)
        {
            GameObject go = toDestroy[i];
            if (go == null) continue;

            bool hasMarkedAncestor = false;
            Transform p = go.transform.parent;
            while (p != null)
            {
                if (set.Contains(p.gameObject))
                {
                    hasMarkedAncestor = true;
                    break;
                }
                p = p.parent;
            }
            if (hasMarkedAncestor) continue;

            Undo.DestroyObjectImmediate(go);
            removedCount++;
        }

        Undo.CollapseUndoOperations(undoGroup);

        // Rebake NavMesh so cleared rock footprints become walkable again.
        int rebaked = 0;
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>();
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null && surfaces[i].isActiveAndEnabled)
            {
                surfaces[i].BuildNavMesh();
                EditorUtility.SetDirty(surfaces[i]);
                rebaked++;
            }
        }

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[RemoveJermesaRocksTool] Removed {removedCount} Jermesa rock object/group(s) from the map (harvestable Stone/Iron/Gold nodes preserved) and rebaked {rebaked} NavMeshSurface(s). Press Ctrl+S to save SampleScene.unity.");
    }
}
#endif
