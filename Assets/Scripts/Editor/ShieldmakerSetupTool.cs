using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click idempotent setup tool ([MenuItem("Tools/Economy/Setup Shieldmaker")]):
/// 1. Creates/updates Assets/Prefabs/Buildings/Shieldmaker.prefab (cloning Blacksmith visual shell
///    so it blends cleanly with our ZNS3D medieval village until a custom Meshy FBX is swapped in,
///    replacing BlacksmithProduction with ShieldmakerProduction + ProducerBuffer StorageNode).
/// 2. Creates/updates Assets/Data/Buildings/Shieldmaker.asset (6W 2P, Economy/Industry tab).
/// 3. Registers Shieldmaker.asset in BuildingPlacer & SaveGameManager and regenerates 3D Build Menu icons.
/// </summary>
public static class ShieldmakerSetupTool
{
    private const string PrefabPath = "Assets/Prefabs/Buildings/Shieldmaker.prefab";
    private const string DefPath = "Assets/Data/Buildings/Shieldmaker.asset";
    private const string SourceWorkshopPrefab = "Assets/Prefabs/Buildings/Blacksmith.prefab";

    [MenuItem("Tools/Economy/Setup Shieldmaker & Trading Post")]
    public static void SetupShieldmaker()
    {
        // Also ensure Trading Post & Traveling Merchant is registered in BuildBarHUD & SaveGameManager.
        if (AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/Data/Buildings/TradingPost.asset") == null)
        {
            TradingPostSetupTool.SetupTradingPost();
        }

        GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourceWorkshopPrefab);
        if (sourcePrefab == null)
        {
            Debug.LogError($"[ShieldmakerSetupTool] Could not find template prefab {SourceWorkshopPrefab}.");
            return;
        }

        // 1. Build or update Assets/Prefabs/Buildings/Shieldmaker.prefab
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
        if (instance == null) instance = Object.Instantiate(sourcePrefab);
        instance.name = "Shieldmaker";

        try
        {
            BlacksmithProduction oldBs = instance.GetComponent<BlacksmithProduction>();
            if (oldBs != null) Object.DestroyImmediate(oldBs);

            ShieldmakerProduction sm = instance.GetComponent<ShieldmakerProduction>();
            if (sm == null) sm = instance.AddComponent<ShieldmakerProduction>();

            EntityLevel el = instance.GetComponent<EntityLevel>();
            if (el == null) el = instance.AddComponent<EntityLevel>();
            sm.entityLevel = el;

            Inventory inv = instance.GetComponent<Inventory>();
            if (inv == null) inv = instance.AddComponent<Inventory>();
            sm.bufferInventory = inv;

            StorageNode sn = instance.GetComponent<StorageNode>();
            if (sn == null) sn = instance.AddComponent<StorageNode>();
            sn.role = StorageRole.ProducerBuffer;
            sm.storageNode = sn;

            LandmarkInfo lm = instance.GetComponent<LandmarkInfo>();
            if (lm == null) lm = instance.AddComponent<LandmarkInfo>();
            lm.displayName = "Shieldmaker";
            lm.buildingDefinitionName = "Shieldmaker";

            SaveableEntity se = instance.GetComponent<SaveableEntity>();
            if (se == null) se = instance.AddComponent<SaveableEntity>();

            BoxCollider bc = instance.GetComponent<BoxCollider>();
            if (bc == null)
            {
                bc = instance.AddComponent<BoxCollider>();
                bc.size = new Vector3(4.5f, 3.2f, 4.5f);
                bc.center = new Vector3(0f, 1.6f, 0f);
            }

            NavMeshObstacle obs = instance.GetComponent<NavMeshObstacle>();
            if (obs == null)
            {
                obs = instance.AddComponent<NavMeshObstacle>();
                obs.carving = true;
                obs.size = new Vector3(4.2f, 3.0f, 4.2f);
            }

            PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }

        GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        // 2. Create or update BuildingDefinition (6W + 2P, Economy/Industry category)
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(DefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, DefPath);
        }

        def.buildingName = "Shieldmaker";
        def.category = BuildingCategory.Industry;
        def.description = "Joiner workshop crafting Wooden Shields (2 Planks) and Lv. 2 Reinforced Shield batches (2 Planks + 1 Iron Ingot -> 2 Shields).";
        def.prefab = savedPrefab;
        def.woodCost = 6;
        def.planksCost = 2;
        def.stoneCost = 0;
        def.ironCost = 0;
        def.goldCost = 0;
        def.footprintSize = new Vector3(4.5f, 3.2f, 4.5f);
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);

        // 3. Register in BuildBarHUD & SaveGameManager in the active scene
        BuildBarHUD bar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (bar != null && bar.buildings != null && !bar.buildings.Contains(def))
        {
            bar.buildings.Add(def);
            EditorUtility.SetDirty(bar);
        }

        SaveGameManager sgm = Object.FindAnyObjectByType<SaveGameManager>();
        if (sgm != null && sgm.buildingDefinitions != null && !sgm.buildingDefinitions.Contains(def))
        {
            sgm.buildingDefinitions.Add(def);
            EditorUtility.SetDirty(sgm);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. Regenerate 3D Build Menu icons so Shieldmaker has a crisp 128x128 thumbnail
        BuildingIconGenerator.GenerateAllBuildingIcons();

        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[ShieldmakerSetupTool] Created/updated {PrefabPath} & {DefPath} (6W 2P), registered in BuildingPlacer & SaveGameManager, and regenerated 3D icons.");
    }
}
