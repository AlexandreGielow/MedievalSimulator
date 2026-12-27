using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Wires the Crossbowman & Hybrid Cavalry assets cleanly into prefabs and SampleScene:
/// 1. Creates Tool_Crossbow.prefab and wires crossbowPrefab + HorseMount anchor onto Villager.prefab & scene villagers.
/// 2. Updates Blacksmith.prefab (and scene instances) StorageNode.acceptedResources to include ResourceType.Crossbow.
/// 3. Seeds Assets/Data/Tech/Tech_Crossbows.asset (prerequisite: Fletching) and registers it in TechManager.allTechs.
/// 4. Refreshes ArcheryRange, Stable, and Blacksmith BuildingDefinition descriptions.
/// </summary>
public static class CrossbowAndCavalrySetupTool
{
    private const string CrossbowPrefabPath = "Assets/Prefabs/Tools/Tool_Crossbow.prefab";
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string BlacksmithPrefabPath = "Assets/Prefabs/Buildings/Blacksmith.prefab";
    private const string CrossbowsTechPath = "Assets/Data/Tech/Tech_Crossbows.asset";
    private const string FletchingTechPath = "Assets/Data/Tech/Tech_Fletching.asset";

    [MenuItem("Tools/MedievalSimulator/Setup Crossbowman & Hybrid Cavalry")]
    public static void SetupCrossbowAndCavalry()
    {
        EnsureFolder("Assets/Prefabs/Tools");
        EnsureFolder("Assets/Materials/Tools");
        EnsureFolder("Assets/Data/Tech");

        Material woodMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_ToolWood.mat");
        if (woodMat == null)
        {
            woodMat = LoadOrCreateUrpMat("Assets/Materials/M_ToolWood.mat", new Color(0.45f, 0.28f, 0.14f), 0.14f, 0.0f);
        }

        Material steelMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Tools/M_SpearHead.mat");
        if (steelMat == null)
        {
            steelMat = LoadOrCreateUrpMat("Assets/Materials/Tools/M_CrossbowSteel.mat", new Color(0.72f, 0.75f, 0.80f), 0.68f, 0.85f);
        }

        Material stringMat = LoadOrCreateUrpMat("Assets/Materials/Tools/M_BowString.mat", new Color(0.84f, 0.78f, 0.64f), 0.08f, 0.0f);

        // 1. Build Tool_Crossbow.prefab and wire onto Villager.prefab + scene villagers (along with HorseMount anchor).
        GameObject crossbowPrefab = BuildCrossbowToolPrefab(woodMat, steelMat, stringMat);
        int villagersWired = WireVillagers(crossbowPrefab);

        // 2. Update Blacksmith.prefab & scene Blacksmiths to accept ResourceType.Crossbow.
        UpdateBlacksmithStorage();

        // 3. Seed Tech_Crossbows.asset and register it in TechManager.allTechs.
        TechDefinition crossbowsTech = CreateOrUpdateCrossbowsTech();
        WireTechIntoGameManager(crossbowsTech);

        // 4. Refresh building descriptions.
        UpdateBuildingDescriptions();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[CrossbowAndCavalrySetupTool] Built Tool_Crossbow.prefab, wired {villagersWired} scene villager(s) + Villager.prefab (Crossbow + HorseMount), updated Blacksmith storage, and seeded Tech_Crossbows.asset.");
    }

    private static GameObject BuildCrossbowToolPrefab(Material woodMat, Material steelMat, Material stringMat)
    {
        GameObject root = new GameObject("Tool_Crossbow");
        try
        {
            // Wooden tiller / stock pointing forward (+Z).
            AddPart(root.transform, "Stock", PrimitiveType.Cube,
                new Vector3(0f, 0.02f, 0.20f), Vector3.zero, new Vector3(0.085f, 0.095f, 0.68f), woodMat);
            // Steel bow prod mounted transversely near the front of the stock.
            AddPart(root.transform, "ProdLeft", PrimitiveType.Cube,
                new Vector3(-0.22f, 0.04f, 0.44f), new Vector3(0f, -14f, 0f), new Vector3(0.42f, 0.045f, 0.055f), steelMat);
            AddPart(root.transform, "ProdRight", PrimitiveType.Cube,
                new Vector3( 0.22f, 0.04f, 0.44f), new Vector3(0f,  14f, 0f), new Vector3(0.42f, 0.045f, 0.055f), steelMat);
            // Bowstring drawn back toward the nut.
            AddPart(root.transform, "StringLeft", PrimitiveType.Cube,
                new Vector3(-0.20f, 0.055f, 0.30f), new Vector3(0f,  26f, 0f), new Vector3(0.44f, 0.014f, 0.014f), stringMat);
            AddPart(root.transform, "StringRight", PrimitiveType.Cube,
                new Vector3( 0.20f, 0.055f, 0.30f), new Vector3(0f, -26f, 0f), new Vector3(0.44f, 0.014f, 0.014f), stringMat);
            // Loaded steel bolt resting on the groove.
            AddPart(root.transform, "Bolt", PrimitiveType.Cube,
                new Vector3(0f, 0.08f, 0.34f), Vector3.zero, new Vector3(0.032f, 0.032f, 0.44f), steelMat);

            return PrefabUtility.SaveAsPrefabAsset(root, CrossbowPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static int WireVillagers(GameObject crossbowPrefab)
    {
        int count = 0;
        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            RTSVillager v = sceneVillagers[i];
            if (v == null) continue;
            WireSingleVillager(v.gameObject, crossbowPrefab);
            EditorUtility.SetDirty(v.gameObject);
            count++;
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(VillagerPrefabPath))
            {
                WireSingleVillager(scope.prefabContentsRoot, crossbowPrefab);
            }
        }

        return count;
    }

    private static void WireSingleVillager(GameObject root, GameObject crossbowPrefab)
    {
        VillagerToolController toolCtrl = root.GetComponent<VillagerToolController>();
        if (toolCtrl != null)
        {
            toolCtrl.crossbowPrefab = crossbowPrefab;
            EditorUtility.SetDirty(toolCtrl);
        }

        RTSVillager villager = root.GetComponent<RTSVillager>();
        if (villager != null)
        {
            Transform mount = root.transform.Find("HorseMount");
            if (mount == null)
            {
                GameObject mountGo = new GameObject("HorseMount");
                mountGo.transform.SetParent(root.transform, false);
                mountGo.transform.localPosition = new Vector3(0f, -1.0f, 0f);
                mountGo.transform.localRotation = Quaternion.identity;
                mountGo.SetActive(false);
                mount = mountGo.transform;
            }
            villager.horseMountAnchor = mount;
            EditorUtility.SetDirty(villager);
        }
    }

    private static void UpdateBlacksmithStorage()
    {
        ResourceType[] allWeapons =
        {
            ResourceType.Sword,
            ResourceType.Bow,
            ResourceType.Spear,
            ResourceType.Crossbow
        };

        if (AssetDatabase.LoadAssetAtPath<GameObject>(BlacksmithPrefabPath) != null)
        {
            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(BlacksmithPrefabPath))
            {
                StorageNode node = scope.prefabContentsRoot.GetComponent<StorageNode>();
                if (node != null)
                {
                    node.acceptedResources = allWeapons;
                }
            }
        }

        BlacksmithProduction[] sceneSmithies = Object.FindObjectsByType<BlacksmithProduction>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneSmithies.Length; i++)
        {
            if (sceneSmithies[i] == null) continue;
            StorageNode node = sceneSmithies[i].GetComponent<StorageNode>();
            if (node != null)
            {
                node.acceptedResources = allWeapons;
                EditorUtility.SetDirty(node);
            }
        }
    }

    private static TechDefinition CreateOrUpdateCrossbowsTech()
    {
        TechDefinition tech = AssetDatabase.LoadAssetAtPath<TechDefinition>(CrossbowsTechPath);
        if (tech == null)
        {
            tech = ScriptableObject.CreateInstance<TechDefinition>();
            AssetDatabase.CreateAsset(tech, CrossbowsTechPath);
        }

        TechDefinition fletching = AssetDatabase.LoadAssetAtPath<TechDefinition>(FletchingTechPath);

        tech.techId = BlacksmithProduction.CrossbowsTechId;
        tech.displayName = "Crossbows";
        tech.description = "Steel-prod torsion crossbows unlock the Crossbow recipe at the Blacksmith and Crossbowman training at the Archery Range (high damage + armor penetration).";
        tech.category = TechCategory.Military;
        tech.woodCost = 8;
        tech.stoneCost = 0;
        tech.ironCost = 6;
        tech.foodCost = 0;
        tech.researchSeconds = 26f;
        tech.prerequisites = fletching != null ? new[] { fletching } : new TechDefinition[0];
        tech.unlocksBuildingId = "Crossbow & Crossbowman";

        EditorUtility.SetDirty(tech);
        return tech;
    }

    private static void WireTechIntoGameManager(TechDefinition crossbowsTech)
    {
        if (crossbowsTech == null) return;
        TechManager techMgr = Object.FindAnyObjectByType<TechManager>();
        if (techMgr == null) return;

        if (techMgr.allTechs == null)
        {
            techMgr.allTechs = new List<TechDefinition>();
        }

        if (!techMgr.allTechs.Contains(crossbowsTech))
        {
            techMgr.allTechs.Add(crossbowsTech);
            EditorUtility.SetDirty(techMgr);
        }
    }

    private static void UpdateBuildingDescriptions()
    {
        BuildingDefinition smithy = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/Data/Buildings/Blacksmith.asset");
        if (smithy != null)
        {
            smithy.description = "Forges Swords, Bows, Spears, and tech-gated Crossbows from Wood & Iron to arm villagers for military training.";
            EditorUtility.SetDirty(smithy);
        }

        BuildingDefinition archery = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/Data/Buildings/ArcheryRange.asset");
        if (archery != null)
        {
            archery.description = "Trains Archers (1 Bow) or armor-piercing Crossbowmen (1 Crossbow, requires Crossbows tech).";
            EditorUtility.SetDirty(archery);
        }

        BuildingDefinition stable = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/Data/Buildings/Stable.asset");
        if (stable != null)
        {
            stable.description = "Mounts any trained soldier (keeping their Sword, Bow, Spear, or Crossbow) for faster speed & charge/skirmish bonuses, or arms & mounts Recruits with a Spear/Sword.";
            EditorUtility.SetDirty(stable);
        }
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness, float metallic)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void AddPart(Transform parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;

        Collider col = part.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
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
