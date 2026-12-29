using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Normalizes CharacterVisual scale, foot grounding, SelectionRing size/offset, and ToolAnchor
/// height across all scene RTSVillagers, Villager.prefab, and EnemyRaider.prefab so units sit
/// at a realistic ~1.74m (villagers) / ~1.80m (raiders) relative to Medieval Village Pack Vol.1
/// doorways, barrels, and woodpiles without modifying root CapsuleColliders or NavMeshAgents.
/// </summary>
public static class UnitScaleNormalizationTool
{
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string RaiderPrefabPath = "Assets/Prefabs/Enemies/EnemyRaider.prefab";

    private const float TargetVillagerHeight = 1.32f;
    private const float TargetRaiderHeight = 1.38f;
    private const float CapsuleFeetLocalY = -1.0f;

    [MenuItem("Tools/MedievalSimulator/Normalize Unit-to-Building Scale (1.32m)")]
    public static void NormalizeAllUnitScales()
    {
        int sceneVillagersNormalized = 0;
        RTSVillager[] sceneVillagers = UnityEngine.Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            if (sceneVillagers[i] == null) continue;
            if (NormalizeCharacterRoot(sceneVillagers[i].gameObject, TargetVillagerHeight))
            {
                EditorUtility.SetDirty(sceneVillagers[i].gameObject);
                sceneVillagersNormalized++;
            }
        }

        int sceneRaidersNormalized = 0;
        EnemyUnit[] sceneEnemies = UnityEngine.Object.FindObjectsByType<EnemyUnit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneEnemies.Length; i++)
        {
            EnemyUnit e = sceneEnemies[i];
            if (e == null || e.isSiegeRam) continue;
            if (NormalizeCharacterRoot(e.gameObject, TargetRaiderHeight))
            {
                EditorUtility.SetDirty(e.gameObject);
                sceneRaidersNormalized++;
            }
        }

        bool villagerPrefabOk = NormalizePrefabAsset(VillagerPrefabPath, TargetVillagerHeight);
        bool raiderPrefabOk = NormalizePrefabAsset(RaiderPrefabPath, TargetRaiderHeight);

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        Debug.Log($"[UnitScaleNormalizationTool] Normalized {sceneVillagersNormalized} scene villager(s), {sceneRaidersNormalized} scene raider(s), Villager.prefab={villagerPrefabOk}, EnemyRaider.prefab={raiderPrefabOk} to ~1.32m / ~1.38m.");
    }

    private static bool NormalizePrefabAsset(string prefabPath, float targetHeight)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
        {
            return false;
        }

        bool changed = false;
        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
        {
            changed = NormalizeCharacterRoot(scope.prefabContentsRoot, targetHeight);
        }

        return changed;
    }

    private static bool NormalizeCharacterRoot(GameObject root, float targetHeight)
    {
        if (root == null) return false;

        Transform visual = root.transform.Find("CharacterVisual");
        if (visual == null) return false;

        // Reset local scale to 1 to measure raw body bounds accurately (idempotent).
        visual.localScale = Vector3.one;
        visual.localPosition = Vector3.zero;

        Bounds bodyBounds = ComputeBodyBounds(visual.gameObject);
        float rawHeight = Mathf.Max(0.25f, bodyBounds.size.y);
        float scale = targetHeight / rawHeight;
        visual.localScale = Vector3.one * scale;

        Bounds scaledBounds = ComputeBodyBounds(visual.gameObject);
        float localMinY = root.transform.InverseTransformPoint(new Vector3(root.transform.position.x, scaledBounds.min.y, root.transform.position.z)).y;
        visual.localPosition = new Vector3(0f, CapsuleFeetLocalY - localMinY, 0f);

        // Normalize SelectionRing to hug grounded boots cleanly at the 1.74m scale.
        Transform ring = root.transform.Find("SelectionRing");
        if (ring != null)
        {
            ring.localPosition = new Vector3(0f, CapsuleFeetLocalY + 0.04f, 0f);
            ring.localScale = new Vector3(1.05f, 0.03f, 1.05f);
        }

        // Normalize ToolAnchor height for realistic hand placement.
        Transform toolAnchor = root.transform.Find("ToolAnchor");
        if (toolAnchor != null)
        {
            toolAnchor.localPosition = new Vector3(0.34f, -0.10f, 0.25f);
        }

        return true;
    }

    private static Bounds ComputeBodyBounds(GameObject visual)
    {
        SkinnedMeshRenderer[] smrs = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        bool hasBounds = false;
        Bounds combined = new Bounds(visual.transform.position, Vector3.zero);

        for (int i = 0; i < smrs.Length; i++)
        {
            SkinnedMeshRenderer r = smrs[i];
            if (r == null) continue;
            if (!r.gameObject.name.StartsWith("Body_", StringComparison.OrdinalIgnoreCase)) continue;
            if (!hasBounds) { combined = r.bounds; hasBounds = true; }
            else { combined.Encapsulate(r.bounds); }
        }

        if (!hasBounds)
        {
            Renderer[] all = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (!hasBounds) { combined = all[i].bounds; hasBounds = true; }
                else { combined.Encapsulate(all[i].bounds); }
            }
        }

        return combined;
    }
}
