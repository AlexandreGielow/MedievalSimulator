using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click idempotent setup tool ([MenuItem("Tools/Economy/Setup Armorer")]):
/// 1. Creates/updates Assets/Prefabs/Buildings/Armorer.prefab (reusing modular Blacksmith shell
///    with ArmorerProduction + ProducerBuffer StorageNode for LeatherArmor & MailArmor).
/// 2. Creates/updates Assets/Data/Buildings/Armorer.asset (8W 4S, Economy category).
/// 3. Registers Armorer.asset in BuildBarHUD & SaveGameManager and regenerates 3D Build Menu icons.
/// </summary>
public static class ArmorerSetupTool
{
    private const string PrefabPath = "Assets/Prefabs/Buildings/Armorer.prefab";
    private const string DefPath = "Assets/Data/Buildings/Armorer.asset";
    private const string SourceWorkshopPrefab = "Assets/Prefabs/Buildings/Blacksmith.prefab";

    [MenuItem("Tools/Economy/Setup Armorer")]
    public static void SetupArmorer()
    {
        GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourceWorkshopPrefab);
        if (sourcePrefab == null)
        {
            Debug.LogError($"[ArmorerSetupTool] Could not find template prefab {SourceWorkshopPrefab}.");
            return;
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
        if (instance == null) instance = Object.Instantiate(sourcePrefab);
        instance.name = "Armorer";

        try
        {
            BlacksmithProduction oldBs = instance.GetComponent<BlacksmithProduction>();
            if (oldBs != null) Object.DestroyImmediate(oldBs);

            ShieldmakerProduction oldSm = instance.GetComponent<ShieldmakerProduction>();
            if (oldSm != null) Object.DestroyImmediate(oldSm);

            ArmorerProduction arm = instance.GetComponent<ArmorerProduction>();
            if (arm == null) arm = instance.AddComponent<ArmorerProduction>();

            EntityLevel el = instance.GetComponent<EntityLevel>();
            if (el == null) el = instance.AddComponent<EntityLevel>();
            arm.entityLevel = el;

            Inventory inv = instance.GetComponent<Inventory>();
            if (inv == null) inv = instance.AddComponent<Inventory>();
            arm.bufferInventory = inv;

            StorageNode sn = instance.GetComponent<StorageNode>();
            if (sn == null) sn = instance.AddComponent<StorageNode>();
            sn.role = StorageRole.ProducerBuffer;
            sn.acceptedResources = new[] { ResourceType.LeatherArmor, ResourceType.MailArmor };
            arm.storageNode = sn;

            LandmarkInfo lm = instance.GetComponent<LandmarkInfo>();
            if (lm == null) lm = instance.AddComponent<LandmarkInfo>();
            lm.displayName = "Armorer";
            lm.buildingDefinitionName = "Armorer";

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

        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(DefPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, DefPath);
        }

        def.buildingName = "Armorer";
        def.category = BuildingCategory.Industry;
        def.description = "Artisan armorer crafting Leather Armor (2 Leather) and Age II+ Mail Armor (2 Iron Ingots + 1 Leather).";
        def.prefab = savedPrefab;
        def.woodCost = 8;
        def.stoneCost = 4;
        def.planksCost = 0;
        def.ironCost = 0;
        def.goldCost = 0;
        def.requiredKeepLevel = 1;
        def.footprintSize = new Vector3(4.5f, 3.2f, 4.5f);
        def.maxLevel = 3;
        EditorUtility.SetDirty(def);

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
        BuildingIconGenerator.GenerateAllBuildingIcons();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log("[ArmorerSetupTool] Created/updated Armorer prefab, BuildingDefinition, BuildBarHUD/SaveGameManager registry, and 3D Build Menu icon.");
    }
}
