#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Idempotent Editor tool ([MenuItem("Tools/World/Attach Tree Resources")]) that scans all
/// placed tree objects in the active scene missing HarvestableNode / HarvestableTree (or Wood
/// resource setup), attaches the components + collider + SaveableEntity, and logs the fixed count.
/// </summary>
public static class TreeResourceFixTool
{
    [MenuItem("Tools/World/Attach Tree Resources")]
    public static void AttachTreeResources()
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Attach Tree Resources");

        int fixedCount = 0;
        int checkedCount = 0;

        Transform[] allTransforms = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t == null || !t.gameObject.activeInHierarchy) continue;
            if (!LooksLikeRootTreeObject(t)) continue;

            checkedCount++;
            GameObject go = t.gameObject;

            HarvestableNode node = go.GetComponent<HarvestableNode>();
            HarvestableTree tree = go.GetComponent<HarvestableTree>();
            bool needsFix = node == null || tree == null || node.resourceType != ResourceType.Wood || node.remainingYield < 5;
            if (!needsFix) continue;

            Undo.RegisterCompleteObjectUndo(go, "Attach Tree Resource Components");

            if (node == null) node = Undo.AddComponent<HarvestableNode>(go);
            node.resourceType = ResourceType.Wood;
            if (node.remainingYield < 8) node.remainingYield = 10;

            if (tree == null) Undo.AddComponent<HarvestableTree>(go);

            SaveableEntity se = go.GetComponent<SaveableEntity>();
            if (se == null)
            {
                se = Undo.AddComponent<SaveableEntity>(go);
                se.EnsureId();
            }

            if (go.GetComponent<Collider>() == null)
            {
                CapsuleCollider cc = Undo.AddComponent<CapsuleCollider>(go);
                cc.radius = 0.65f;
                cc.height = 4.2f;
                cc.center = new Vector3(0f, 2.1f, 0f);
            }

            EditorUtility.SetDirty(go);
            fixedCount++;
        }

        Undo.CollapseUndoOperations(undoGroup);
        if (fixedCount > 0 && !Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[TreeResourceFixTool] Scanned {checkedCount} scene tree(s) and attached/repaired HarvestableNode + HarvestableTree on {fixedCount} tree(s).");
    }

    private static bool LooksLikeRootTreeObject(Transform t)
    {
        // Skip children of already-configured trees or buildings/units.
        if (t.parent != null && (t.parent.GetComponentInParent<HarvestableNode>() != null || t.parent.GetComponentInParent<LandmarkInfo>() != null))
        {
            return false;
        }

        if (t.GetComponent<LandmarkInfo>() != null || t.GetComponent<RTSVillager>() != null || t.GetComponent<EnemyUnit>() != null)
        {
            return false;
        }

        if (t.GetComponentInChildren<Renderer>(true) == null) return false;

        string n = t.name.ToLowerInvariant();
        if (n.Contains("stump") || n.Contains("sapling") || n.Contains("bush") || n.Contains("grass") ||
            n.Contains("flower") || n.Contains("reed") || n.Contains("clover") || n.Contains("rock") ||
            n.Contains("vein") || n.Contains("leaf") || n.Contains("leaves") || n.Contains("trunk") ||
            n.Contains("lod") || n.Contains("mesh"))
        {
            return false;
        }

        return n.Contains("tree") || n.Contains("oak") || n.Contains("birch") ||
               n.Contains("spruce") || n.Contains("ash") || n.Contains("willow") ||
               n.Contains("beech") || n.Contains("pine") || n.Contains("chestnut");
    }
}
#endif
