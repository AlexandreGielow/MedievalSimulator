#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click editor helper to wire left-hand ShieldAnchor transforms and Shield_URP visual prefabs
/// onto Villager.prefab and scene villagers, plus ensure Blacksmith & Woodpile StorageNodes accept Shield.
/// </summary>
public static class ShieldAnchorSetupTool
{
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string BlacksmithPrefabPath = "Assets/Prefabs/Buildings/Blacksmith.prefab";
    private const string DefaultShieldPrefabPath = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/Shield_URP.prefab";

    [MenuItem("Tools/Combat/Wire Shield Anchors")]
    public static void WireShieldAnchors()
    {
        GameObject shieldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultShieldPrefabPath);
        if (shieldPrefab == null)
        {
            string[] guids = AssetDatabase.FindAssets("Shield_URP t:Prefab");
            if (guids != null && guids.Length > 0)
            {
                shieldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }
        }

        int prefabsUpdated = 0;
        int sceneVillagersUpdated = 0;
        int storagesUpdated = 0;

        // 1. Wire Villager.prefab
        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(VillagerPrefabPath);
            if (WireVillagerObject(root, shieldPrefab))
            {
                PrefabUtility.SaveAsPrefabAsset(root, VillagerPrefabPath);
                prefabsUpdated++;
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        // 2. Wire Blacksmith.prefab StorageNode to accept Shield
        if (AssetDatabase.LoadAssetAtPath<GameObject>(BlacksmithPrefabPath) != null)
        {
            GameObject bsRoot = PrefabUtility.LoadPrefabContents(BlacksmithPrefabPath);
            StorageNode bsStorage = bsRoot.GetComponent<StorageNode>();
            if (EnsureAcceptsResource(bsStorage, ResourceType.Shield))
            {
                PrefabUtility.SaveAsPrefabAsset(bsRoot, BlacksmithPrefabPath);
                storagesUpdated++;
            }
            PrefabUtility.UnloadPrefabContents(bsRoot);
        }

        // 3. Wire all scene RTSVillagers
        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            RTSVillager v = sceneVillagers[i];
            if (v == null) continue;
            if (WireVillagerObject(v.gameObject, shieldPrefab))
            {
                EditorUtility.SetDirty(v);
                sceneVillagersUpdated++;
            }
        }

        // 4. Wire scene Blacksmiths & Woodpile StorageNodes to accept Shield
        BlacksmithProduction[] sceneSmiths = Object.FindObjectsByType<BlacksmithProduction>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneSmiths.Length; i++)
        {
            StorageNode sn = sceneSmiths[i] != null ? sceneSmiths[i].GetComponent<StorageNode>() : null;
            if (EnsureAcceptsResource(sn, ResourceType.Shield))
            {
                EditorUtility.SetDirty(sn);
                storagesUpdated++;
            }
        }

        GameObject woodpile = GameObject.Find("Woodpile");
        if (woodpile != null)
        {
            StorageNode wpStorage = woodpile.GetComponent<StorageNode>();
            if (EnsureAcceptsResource(wpStorage, ResourceType.Shield))
            {
                EditorUtility.SetDirty(wpStorage);
                storagesUpdated++;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        string prefabNote = shieldPrefab != null ? shieldPrefab.name : "Procedural fallback (Shield_URP not found)";
        Debug.Log($"[ShieldAnchorSetupTool] Done! Prefabs updated: {prefabsUpdated}, Scene villagers wired: {sceneVillagersUpdated}, StorageNodes updated: {storagesUpdated}. Shield visual: {prefabNote}.");
    }

    private static bool WireVillagerObject(GameObject go, GameObject shieldPrefab)
    {
        if (go == null) return false;
        RTSVillager villager = go.GetComponent<RTSVillager>();
        if (villager == null) return false;

        Transform anchor = go.transform.Find("ShieldAnchor");
        if (anchor == null)
        {
            GameObject anchorGo = new GameObject("ShieldAnchor");
            anchorGo.transform.SetParent(go.transform, false);
            anchorGo.transform.localPosition = new Vector3(-0.34f, 0.05f, 0.16f);
            anchorGo.transform.localRotation = Quaternion.Euler(0f, -72f, 0f);
            anchorGo.SetActive(villager.HasShield);
            anchor = anchorGo.transform;
        }

        villager.shieldAnchor = anchor;
        if (shieldPrefab != null)
        {
            villager.shieldVisualPrefab = shieldPrefab;
        }

        return true;
    }

    private static bool EnsureAcceptsResource(StorageNode node, ResourceType resource)
    {
        if (node == null) return false;
        if (node.acceptedResources == null || node.acceptedResources.Length == 0)
        {
            return false; // Empty array means accepts all resources already.
        }

        for (int i = 0; i < node.acceptedResources.Length; i++)
        {
            if (node.acceptedResources[i] == resource) return false;
        }

        List<ResourceType> list = new List<ResourceType>(node.acceptedResources) { resource };
        node.acceptedResources = list.ToArray();
        return true;
    }
}
#endif
