using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Replaces primitive capsule meshes on Villager_1..3 and Villager.prefab with
/// modular SopaDopa URP Medieval Fantasy characters (male & female), preserving
/// all root RTS gameplay components and wiring VillagerAppearance + VillagerProceduralRig.
/// </summary>
public static class VillagerCharacterUpgrader
{
    private const string MalePrefabPath = "Assets/SopaDopa/URP_Medieval_Fantasy/Constructor_URP.prefab";
    private const string FemalePrefabPath = "Assets/SopaDopa/URP_Medieval_Fantasy/Constructor_fem_1.prefab";
    private const string FreeColorClothMatPath = "Assets/SopaDopa/URP_Medieval_Fantasy/Cloth/Textures/Free_Color/Cloth_Free_Color_URP.mat";
    private const string UrpMaterialsRoot = "Assets/SopaDopa/URP_Medieval_Fantasy";
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";

    private const float TargetCharacterHeight = 1.88f;
    private const float CapsuleFeetLocalY = -1.0f;

    [MenuItem("Tools/MedievalSimulator/Upgrade Villagers To Medieval Characters")]
    public static void UpgradeAllVillagersToCharacters()
    {
        GameObject malePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MalePrefabPath);
        GameObject femalePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FemalePrefabPath);
        Material freeColorCloth = AssetDatabase.LoadAssetAtPath<Material>(FreeColorClothMatPath);

        if (malePrefab == null)
        {
            Debug.LogError($"[VillagerCharacterUpgrader] Missing male character prefab at '{MalePrefabPath}'.");
            return;
        }

        if (femalePrefab == null)
        {
            femalePrefab = malePrefab;
        }

        // Enable GPU Instancing across all URP character materials for smooth multi-villager performance.
        EnableInstancingOnCharacterMaterials();

        // 1. Upgrade scene villagers (Villager_1 = Male Burgundy, Villager_2 = Female Forest Green, Villager_3 = Male Navy).
        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int upgradedScene = 0;

        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            RTSVillager v = sceneVillagers[i];
            if (v == null) continue;

            int idx = ParseVillagerIndex(v.name, i);
            bool useFemale = (idx % 2 == 1); // Villager_2 -> Female, Villager_1 & Villager_3 -> Male
            GameObject chosenPrefab = useFemale ? femalePrefab : malePrefab;

            UpgradeVillagerGameObject(v.gameObject, chosenPrefab, freeColorCloth, presetIndex: idx, dyeIndex: idx);
            v.tunicMaterialIndex = idx;
            EditorUtility.SetDirty(v);
            upgradedScene++;
        }

        // 2. Upgrade Villager.prefab so dynamically spawned immigrants are full 3D medieval villagers too.
        bool upgradedPrefab = false;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(VillagerPrefabPath);
            try
            {
                UpgradeVillagerGameObject(prefabRoot, malePrefab, freeColorCloth, presetIndex: 0, dyeIndex: 3);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, VillagerPrefabPath);
                upgradedPrefab = true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[VillagerCharacterUpgrader] Upgraded {upgradedScene} scene villager(s) and Villager.prefab={upgradedPrefab} to SopaDopa URP Medieval Characters.");
    }

    private static void UpgradeVillagerGameObject(
        GameObject root,
        GameObject characterPrefab,
        Material freeColorCloth,
        int presetIndex,
        int dyeIndex)
    {
        // Hide old placeholder Capsule renderer on root (keep CapsuleCollider + all gameplay components intact!).
        MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
        if (rootMr != null)
        {
            rootMr.enabled = false;
            EditorUtility.SetDirty(rootMr);
        }

        // Preserve any existing ToolAnchor before replacing CharacterVisual.
        VillagerToolController toolCtrl = root.GetComponent<VillagerToolController>();
        Transform toolAnchor = toolCtrl != null ? toolCtrl.toolAnchor : root.transform.Find("ToolAnchor");
        if (toolAnchor != null && toolAnchor.parent != root.transform)
        {
            toolAnchor.SetParent(root.transform, false);
        }

        // Remove any previous CharacterVisual child so rerunning is cleanly idempotent.
        Transform oldVisual = root.transform.Find("CharacterVisual");
        if (oldVisual != null)
        {
            Object.DestroyImmediate(oldVisual.gameObject);
        }

        // Instantiate modular character prefab as child and unpack cleanly.
        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(characterPrefab, root.transform);
        if (PrefabUtility.IsPartOfAnyPrefab(visual))
        {
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }

        visual.name = "CharacterVisual";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale = Vector3.one;

        // Strip any child colliders or empty Animator components so root CapsuleCollider & VillagerProceduralRig control everything.
        foreach (Collider col in visual.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(col);
        }

        foreach (Animator anim in visual.GetComponentsInChildren<Animator>(true))
        {
            Object.DestroyImmediate(anim);
        }

        // Measure base body height and normalize cleanly to ~1.88m tall, grounded at local Y = -1.0 (boots on terrain).
        Bounds bodyBounds = ComputeBodyBounds(visual);
        float rawHeight = Mathf.Max(0.25f, bodyBounds.size.y);
        float scale = TargetCharacterHeight / rawHeight;
        visual.transform.localScale = Vector3.one * scale;

        Bounds scaledBounds = ComputeBodyBounds(visual);
        float localMinY = root.transform.InverseTransformPoint(new Vector3(root.transform.position.x, scaledBounds.min.y, root.transform.position.z)).y;
        float yOffset = CapsuleFeetLocalY - localMinY;
        visual.transform.localPosition = new Vector3(0f, yOffset, 0f);

        // Attach & apply VillagerAppearance (modular peasant clothes + medieval dye tint).
        VillagerAppearance appearance = root.GetComponent<VillagerAppearance>();
        if (appearance == null)
        {
            appearance = root.AddComponent<VillagerAppearance>();
        }

        appearance.characterVisualRoot = visual.transform;
        appearance.freeColorClothMaterial = freeColorCloth;
        appearance.ApplyAppearance(presetIndex, dyeIndex);
        EditorUtility.SetDirty(appearance);

        // Attach & wire VillagerProceduralRig (drops arms out of T-pose + animates walk/work cycles).
        VillagerProceduralRig rig = root.GetComponent<VillagerProceduralRig>();
        if (rig == null)
        {
            rig = root.AddComponent<VillagerProceduralRig>();
        }

        rig.characterVisualRoot = visual.transform;
        EditorUtility.SetDirty(rig);

        // Keep ToolAnchor parented to the 1x root (never under Blender's 100x game.rig!);
        // VillagerProceduralRig tracks DEF-hand.R position cleanly at 1:1 world scale.
        if (toolAnchor != null)
        {
            toolAnchor.SetParent(root.transform, false);
            toolAnchor.localPosition = new Vector3(0.36f, -0.05f, 0.28f);
            toolAnchor.localRotation = Quaternion.Euler(14f, 0f, 0f);
            toolAnchor.localScale = Vector3.one;

            if (toolCtrl != null)
            {
                toolCtrl.toolAnchor = toolAnchor;
                EditorUtility.SetDirty(toolCtrl);
            }
        }

        // Adjust CarriedLog & CarriedOre slightly so they sit nicely in front of the character's chest.
        Transform carriedLog = root.transform.Find("CarriedLog");
        if (carriedLog != null)
        {
            carriedLog.localPosition = new Vector3(0f, 0.12f, 0.45f);
            EditorUtility.SetDirty(carriedLog);
        }

        Transform carriedOre = root.transform.Find("CarriedOre");
        if (carriedOre != null)
        {
            carriedOre.localPosition = new Vector3(0f, 0.12f, 0.45f);
            EditorUtility.SetDirty(carriedOre);
        }

        EditorUtility.SetDirty(root);
    }

    private static Bounds ComputeBodyBounds(GameObject visual)
    {
        SkinnedMeshRenderer[] smrs = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        bool hasBounds = false;
        Bounds combined = new Bounds(visual.transform.position, Vector3.zero);

        // First try measuring only Body_* meshes so tall helmets/capes don't skew character height.
        for (int i = 0; i < smrs.Length; i++)
        {
            SkinnedMeshRenderer r = smrs[i];
            if (r == null) continue;
            if (!r.gameObject.name.StartsWith("Body_", System.StringComparison.OrdinalIgnoreCase)) continue;

            bool prevActive = r.gameObject.activeSelf;
            if (!prevActive) r.gameObject.SetActive(true);
            Bounds b = r.bounds;
            if (!prevActive) r.gameObject.SetActive(false);

            if (!hasBounds) { combined = b; hasBounds = true; }
            else { combined.Encapsulate(b); }
        }

        if (!hasBounds)
        {
            for (int i = 0; i < smrs.Length; i++)
            {
                if (smrs[i] == null || !smrs[i].gameObject.activeInHierarchy) continue;
                if (!hasBounds) { combined = smrs[i].bounds; hasBounds = true; }
                else { combined.Encapsulate(smrs[i].bounds); }
            }
        }

        return combined;
    }

    private static int ParseVillagerIndex(string goName, int fallback)
    {
        if (!string.IsNullOrEmpty(goName) && goName.StartsWith("Villager_", System.StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(goName.Substring("Villager_".Length), out int parsed) && parsed >= 1)
            {
                return parsed - 1;
            }
        }

        return fallback;
    }

    private static void EnableInstancingOnCharacterMaterials()
    {
        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { UrpMaterialsRoot });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null && !mat.enableInstancing)
            {
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }
        }
    }
}
