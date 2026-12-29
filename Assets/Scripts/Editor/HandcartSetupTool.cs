using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Wires VillagerHandcartVisual and URP handcart materials onto Villager.prefab
/// and all existing villagers in SampleScene.
/// </summary>
public static class HandcartSetupTool
{
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string WoodenCartPrefabPath = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP/Wooden_Cart_URP.prefab";

    [MenuItem("Tools/MedievalSimulator/Setup Handcarts on Villagers")]
    public static void SetupHandcarts()
    {
        EnsureFolder("Assets/Materials/Tools");
        Material woodMat = LoadOrCreateUrpMat("Assets/Materials/Tools/M_HandcartWood.mat", new Color(0.46f, 0.30f, 0.16f), 0.10f, 0.0f);
        Material ironMat = LoadOrCreateUrpMat("Assets/Materials/Tools/M_HandcartIron.mat", new Color(0.24f, 0.25f, 0.28f), 0.52f, 0.78f);
        GameObject cartModelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WoodenCartPrefabPath);

        int sceneCount = 0;
        RTSVillager[] sceneVillagers = UnityEngine.Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            RTSVillager v = sceneVillagers[i];
            if (v == null) continue;
            VillagerHandcartVisual cart = v.GetComponent<VillagerHandcartVisual>();
            if (cart == null) cart = v.gameObject.AddComponent<VillagerHandcartVisual>();
            cart.cartModelPrefab = cartModelPrefab;
            cart.cartWoodMaterial = woodMat;
            cart.cartIronMaterial = ironMat;
            EditorUtility.SetDirty(cart);
            sceneCount++;
        }

        bool prefabWired = false;
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath);
        if (prefab != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(VillagerPrefabPath))
            {
                VillagerHandcartVisual cart = scope.prefabContentsRoot.GetComponent<VillagerHandcartVisual>();
                if (cart == null) cart = scope.prefabContentsRoot.AddComponent<VillagerHandcartVisual>();
                cart.cartModelPrefab = cartModelPrefab;
                cart.cartWoodMaterial = woodMat;
                cart.cartIronMaterial = ironMat;
                prefabWired = true;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[HandcartSetupTool] Wired Wooden_Cart_URP handcart ({(cartModelPrefab != null ? "loaded" : "fallback")}) onto {sceneCount} scene villager(s), Villager.prefab wired: {prefabWired}.");
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness, float metallic)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            mat = new Material(s);
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath)) return;
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
