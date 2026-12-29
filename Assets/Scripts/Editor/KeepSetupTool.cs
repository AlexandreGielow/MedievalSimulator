#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click editor setup ([MenuItem("Tools/World/Setup Central Keep")]) that upgrades the scene's
/// central Campfire clearing into a 3-tier KeepBuilding (Lv.1 Campfire -> Lv.2 Wooden Hall -> Lv.3 Stone Keep)
/// with Health, SaveableEntity, and refined LandmarkInfo upgrade costs.
/// </summary>
public static class KeepSetupTool
{
    [MenuItem("Tools/World/Setup Central Keep")]
    public static void SetupCentralKeep()
    {
        GameObject campfire = GameObject.Find("Campfire");
        if (campfire == null)
        {
            Debug.LogError("[KeepSetupTool] Could not find 'Campfire' in the active scene.");
            return;
        }

        EntityLevel el = campfire.GetComponent<EntityLevel>() ?? campfire.AddComponent<EntityLevel>();
        el.maxLevel = 3;
        el.level = Mathf.Clamp(el.level, 1, 3);

        Health h = campfire.GetComponent<Health>() ?? campfire.AddComponent<Health>();
        h.baseMaxHealth = 400;
        h.maxHealth = 400;
        h.currentHealth = 400;
        h.destroyOnDeath = false;

        SaveableEntity se = campfire.GetComponent<SaveableEntity>() ?? campfire.AddComponent<SaveableEntity>();
        se.EnsureId();

        LandmarkInfo lm = campfire.GetComponent<LandmarkInfo>() ?? campfire.AddComponent<LandmarkInfo>();
        lm.displayName = "Village Campfire";
        lm.entityLevel = el;
        lm.upgradeWoodCosts = new[] { 0, 0 };
        lm.upgradePlanksCosts = new[] { 12, 20 };
        lm.upgradeCutStoneCosts = new[] { 8, 20 };
        lm.upgradeIronIngotCosts = new[] { 0, 10 };
        lm.upgradeGoldCosts = new[] { 15, 40 };

        KeepBuilding keep = campfire.GetComponent<KeepBuilding>() ?? campfire.AddComponent<KeepBuilding>();
        keep.entityLevel = el;
        keep.health = h;

        // Build Tier 2 (Wooden Hall) and Tier 3 (Stone Keep) visuals as toggleable children.
        GameObject tier2 = EnsureTierVisual(campfire.transform, "Tier2_WoodenHall",
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/Tavern_URP.prefab", 6.2f, active: false);
        GameObject tier3 = EnsureTierVisual(campfire.transform, "Tier3_StoneKeep",
            "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/House_8_URP.prefab", 7.8f, active: false);

        // Keep existing campfire visuals always active (or wrap null at index 0 so Tier 1 uses existing children).
        keep.tierVisuals = new GameObject[] { null, tier2, tier3 };

        EditorUtility.SetDirty(campfire);
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log("[KeepSetupTool] Configured Central Keep on 'Campfire' (Lv.1 Campfire -> Lv.2 Wooden Hall -> Lv.3 Stone Keep).");
    }

    private static GameObject EnsureTierVisual(Transform parent, string childName, string prefabPath, float targetWidth, bool active)
    {
        Transform existing = parent.Find(childName);
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        GameObject holder = new GameObject(childName);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = Vector3.zero;

        GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (src != null)
        {
            GameObject inst = PrefabUtility.InstantiatePrefab(src, holder.transform) as GameObject;
            if (inst != null)
            {
                foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
                if (rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                    float s = targetWidth / Mathf.Max(0.1f, Mathf.Max(b.size.x, b.size.z));
                    inst.transform.localScale = Vector3.one * Mathf.Clamp(s, 0.35f, 3.5f);
                    Bounds sb = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) sb.Encapsulate(rends[i].bounds);
                    inst.transform.localPosition += new Vector3(-sb.center.x, -sb.min.y, -sb.center.z);
                }
            }
        }

        holder.SetActive(active);
        return holder;
    }
}
#endif
