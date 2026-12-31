#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-click, idempotent Editor tool ([MenuItem("Tools/Combat/Activate Modular Medieval Weapons")])
/// that integrates Black Rose Developers' "Free Low Poly Modular Medieval Weapons 3D" pack into our URP game:
/// 1. Converts all pack materials to Universal Render Pipeline/Lit + GPU Instancing (preserving _MainTex -> _BaseMap).
/// 2. Replaces Tool_Sword.prefab, Tool_Spear.prefab, and Tool_Axe.prefab visuals IN-PLACE (preserving GUIDs so
///    Villager.prefab, EnemyRaider.prefab, and VillagerToolController pick them up automatically).
/// 3. Creates Tool_Shield.prefab from the pack's stylized shield and wires it onto Villager.prefab & scene villagers.
/// 4. Auto-orients each weapon's longest axis along +Y, scales to crisp stylized RTS proportions, and aligns the grip pivot.
/// </summary>
public static class ModularWeaponsActivatorTool
{
    private const string PackRoot = "Assets/New folder/Low Poly Modular Medieval Weapons";

    private const string SrcSwordPath = PackRoot + "/Sample Weapons/Sword.prefab";
    private const string SrcSwordFallbackPath = PackRoot + "/Sample Weapons/sword-1.prefab";
    private const string SrcSpearPath = PackRoot + "/Sample Weapons/spear-1.prefab";
    private const string SrcSpearFallbackPath = PackRoot + "/Sample Weapons/spear-3.prefab";
    private const string SrcAxePath = PackRoot + "/Sample Weapons/Axe.prefab";
    private const string SrcAxeFallbackPath = PackRoot + "/Sample Weapons/axe-1.prefab";
    private const string SrcShieldPath = PackRoot + "/Prefabs/shield/shield 1.prefab";
    private const string SrcShieldFallbackPath = PackRoot + "/Prefabs/shield/shield.prefab";

    private const string ToolSwordPath = "Assets/Prefabs/Tools/Tool_Sword.prefab";
    private const string ToolSpearPath = "Assets/Prefabs/Tools/Tool_Spear.prefab";
    private const string ToolAxePath = "Assets/Prefabs/Tools/Tool_Axe.prefab";
    private const string ToolShieldPath = "Assets/Prefabs/Tools/Tool_Shield.prefab";

    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string RaiderPrefabPath = "Assets/Prefabs/Enemies/EnemyRaider.prefab";

    [MenuItem("Tools/Combat/Activate Modular Medieval Weapons")]
    public static void ActivateModularWeapons()
    {
        if (!AssetDatabase.IsValidFolder(PackRoot))
        {
            Debug.LogError($"[ModularWeaponsActivatorTool] Weapon pack folder not found at '{PackRoot}'.");
            return;
        }

        // 1. Convert all pack materials from Built-in Standard -> URP/Lit + GPU Instancing.
        int matsConverted = UpgradePackMaterialsToUrp();

        // 2. Replace Tool_Sword, Tool_Spear, and Tool_Axe prefabs in-place (scaled proportionally for 1.08m humans!).
        int weaponsSwapped = 0;
        if (SwapWeaponPrefabInPlace(ToolSwordPath, LoadFirstPrefab(SrcSwordPath, SrcSwordFallbackPath), targetLength: 0.56f, gripFractionFromBottom: 0.16f))
            weaponsSwapped++;
        if (SwapWeaponPrefabInPlace(ToolSpearPath, LoadFirstPrefab(SrcSpearPath, SrcSpearFallbackPath), targetLength: 1.18f, gripFractionFromBottom: 0.36f))
            weaponsSwapped++;
        if (SwapWeaponPrefabInPlace(ToolAxePath, LoadFirstPrefab(SrcAxePath, SrcAxeFallbackPath), targetLength: 0.50f, gripFractionFromBottom: 0.18f))
            weaponsSwapped++;

        // 3. Build/update stylized Tool_Shield.prefab and wire onto Villager.prefab & scene villagers.
        GameObject shieldSrc = LoadFirstPrefab(SrcShieldPath, SrcShieldFallbackPath);
        GameObject shieldPrefab = BuildOrUpdateShieldPrefab(ToolShieldPath, shieldSrc, targetSize: 0.38f);

        int villagersWired = 0;
        if (shieldPrefab != null)
        {
            villagersWired += WireShieldOnVillagerPrefab(VillagerPrefabPath, shieldPrefab);
            villagersWired += WireShieldOnSceneVillagers(shieldPrefab);
        }

        // 4. Refresh VillagerToolController references on Villager.prefab, EnemyRaider.prefab, and scene units.
        GameObject swordTool = AssetDatabase.LoadAssetAtPath<GameObject>(ToolSwordPath);
        GameObject spearTool = AssetDatabase.LoadAssetAtPath<GameObject>(ToolSpearPath);
        GameObject axeTool = AssetDatabase.LoadAssetAtPath<GameObject>(ToolAxePath);

        int unitsRefreshed = 0;
        unitsRefreshed += RefreshUnitPrefabTools(VillagerPrefabPath, swordTool, spearTool, axeTool);
        unitsRefreshed += RefreshUnitPrefabTools(RaiderPrefabPath, swordTool, spearTool, axeTool);
        unitsRefreshed += RefreshSceneUnitTools(swordTool, spearTool, axeTool);

        // 5. Align ToolAnchor & ShieldAnchor to 1.08m human hand height (relative to -0.96m boot ground).
        AlignToolAnchorsOnPrefab(VillagerPrefabPath);
        AlignToolAnchorsOnPrefab(RaiderPrefabPath);
        AlignToolAnchorsInScene();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        Debug.Log(
            $"[ModularWeaponsActivatorTool] Activated Low Poly Modular Medieval Weapons! " +
            $"URP Materials Converted={matsConverted}, Tool Prefabs Swapped={weaponsSwapped}/3 (Sword/Spear/Axe), " +
            $"Shield Wired={villagersWired}, Units Refreshed={unitsRefreshed}.");
    }

    private static int UpgradePackMaterialsToUrp()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogWarning("[ModularWeaponsActivatorTool] URP/Lit shader not found!");
            return 0;
        }

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { PackRoot });
        int count = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            if (mainTex == null && mat.HasProperty("_BaseMap")) mainTex = mat.GetTexture("_BaseMap");
            Color baseCol = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
            if (mat.HasProperty("_BaseColor")) baseCol = mat.GetColor("_BaseColor");

            if (mat.shader == null || mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            if (mainTex != null && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", mainTex);
            }
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", baseCol);
            }
            if (mat.HasProperty("_Smoothness"))
            {
                mat.SetFloat("_Smoothness", 0.28f);
            }
            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", 0.18f);
            }

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            count++;
        }

        return count;
    }

    private static bool SwapWeaponPrefabInPlace(string targetToolPrefabPath, GameObject sourceWeaponPrefab, float targetLength, float gripFractionFromBottom)
    {
        if (sourceWeaponPrefab == null)
        {
            Debug.LogWarning($"[ModularWeaponsActivatorTool] Source weapon missing for {targetToolPrefabPath}.");
            return false;
        }

        GameObject existingAsset = AssetDatabase.LoadAssetAtPath<GameObject>(targetToolPrefabPath);
        if (existingAsset == null)
        {
            GameObject created = new GameObject(System.IO.Path.GetFileNameWithoutExtension(targetToolPrefabPath));
            AttachNormalizedWeaponVisual(created, sourceWeaponPrefab, targetLength, gripFractionFromBottom);
            PrefabUtility.SaveAsPrefabAsset(created, targetToolPrefabPath);
            Object.DestroyImmediate(created);
            return true;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(targetToolPrefabPath);
        try
        {
            // Clear old primitive children while keeping the root GameObject & prefab GUID intact.
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }

            // Strip any stray MeshFilter/MeshRenderer on root itself.
            MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
            if (rootMr != null) Object.DestroyImmediate(rootMr);
            MeshFilter rootMf = root.GetComponent<MeshFilter>();
            if (rootMf != null) Object.DestroyImmediate(rootMf);

            AttachNormalizedWeaponVisual(root, sourceWeaponPrefab, targetLength, gripFractionFromBottom);
            PrefabUtility.SaveAsPrefabAsset(root, targetToolPrefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void AttachNormalizedWeaponVisual(GameObject root, GameObject sourcePrefab, float targetLength, float gripFractionFromBottom)
    {
        GameObject pivot = new GameObject("WeaponVisual");
        pivot.transform.SetParent(root.transform, false);
        pivot.transform.localPosition = Vector3.zero;
        pivot.transform.localRotation = Quaternion.identity;
        pivot.transform.localScale = Vector3.one;

        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab, pivot.transform);
        if (model == null) model = Object.Instantiate(sourcePrefab, pivot.transform);
        if (PrefabUtility.IsPartOfAnyPrefab(model))
        {
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        // Strip colliders & enable clean shadows on weapon meshes.
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
        }

        // Measure local mesh bounds relative to pivot.
        Bounds raw = ComputeLocalMeshBounds(pivot.transform);
        Vector3 sz = raw.size;

        // Orient longest axis to +Y so all ToolAnchor swings align cleanly.
        if (sz.x > sz.y && sz.x >= sz.z)
        {
            model.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
        else if (sz.z > sz.y && sz.z > sz.x)
        {
            model.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        }

        // Recompute bounds after orientation and scale to exact targetLength along Y.
        Bounds oriented = ComputeLocalMeshBounds(pivot.transform);
        float maxAxis = Mathf.Max(0.01f, oriented.size.y);
        float scaleFactor = targetLength / maxAxis;
        pivot.transform.localScale = Vector3.one * scaleFactor;

        // Center X/Z and place gripFractionFromBottom at local Y = 0 (hand grip!).
        Bounds finalB = ComputeLocalMeshBounds(root.transform);
        float gripY = Mathf.Lerp(finalB.min.y, finalB.max.y, Mathf.Clamp01(gripFractionFromBottom));
        pivot.transform.localPosition = new Vector3(-finalB.center.x, -gripY, -finalB.center.z);
    }

    private static GameObject BuildOrUpdateShieldPrefab(string targetShieldPath, GameObject sourceShield, float targetSize)
    {
        if (sourceShield == null) return null;

        GameObject root = new GameObject("Tool_Shield");
        try
        {
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(sourceShield, root.transform);
            if (model == null) model = Object.Instantiate(sourceShield, root.transform);
            if (PrefabUtility.IsPartOfAnyPrefab(model))
            {
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }

            Bounds raw = ComputeLocalMeshBounds(root.transform);
            float maxDim = Mathf.Max(0.01f, Mathf.Max(raw.size.x, Mathf.Max(raw.size.y, raw.size.z)));
            float scaleFactor = targetSize / maxDim;
            model.transform.localScale *= scaleFactor;

            Bounds finalB = ComputeLocalMeshBounds(root.transform);
            model.transform.localPosition = -finalB.center;

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, targetShieldPath);
            return saved;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static int WireShieldOnVillagerPrefab(string prefabPath, GameObject shieldPrefab)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return 0;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            RTSVillager v = root.GetComponent<RTSVillager>();
            if (v != null)
            {
                v.shieldVisualPrefab = shieldPrefab;
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return 1;
            }
            return 0;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static int WireShieldOnSceneVillagers(GameObject shieldPrefab)
    {
        int count = 0;
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>();
        for (int i = 0; i < villagers.Length; i++)
        {
            if (villagers[i] == null) continue;
            villagers[i].shieldVisualPrefab = shieldPrefab;
            EditorUtility.SetDirty(villagers[i]);
            count++;
        }
        return count;
    }

    private static int RefreshUnitPrefabTools(string prefabPath, GameObject sword, GameObject spear, GameObject axe)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return 0;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            VillagerToolController tc = root.GetComponent<VillagerToolController>();
            if (tc != null)
            {
                if (sword != null) tc.swordPrefab = sword;
                if (spear != null) tc.spearPrefab = spear;
                if (axe != null) tc.axePrefab = axe;
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return 1;
            }
            return 0;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static int RefreshSceneUnitTools(GameObject sword, GameObject spear, GameObject axe)
    {
        int count = 0;
        VillagerToolController[] controllers = Object.FindObjectsByType<VillagerToolController>();
        for (int i = 0; i < controllers.Length; i++)
        {
            VillagerToolController tc = controllers[i];
            if (tc == null) continue;
            if (sword != null) tc.swordPrefab = sword;
            if (spear != null) tc.spearPrefab = spear;
            if (axe != null) tc.axePrefab = axe;
            EditorUtility.SetDirty(tc);
            count++;
        }
        return count;
    }

    private static GameObject LoadFirstPrefab(params string[] paths)
    {
        for (int i = 0; i < paths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (go != null) return go;
        }
        return null;
    }

    private static Bounds ComputeLocalMeshBounds(Transform root)
    {
        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        Bounds acc = new Bounds();
        bool hasAny = false;
        Matrix4x4 worldToRoot = root.worldToLocalMatrix;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = worldToRoot * mf.transform.localToWorldMatrix;

            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasAny) { acc = new Bounds(pt, Vector3.zero); hasAny = true; }
                        else acc.Encapsulate(pt);
                    }
                }
            }
        }

        return hasAny ? acc : new Bounds(Vector3.zero, Vector3.one * 0.5f);
    }

    private static void AlignToolAnchorsOnPrefab(string prefabPath)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            AlignAnchorsOnRoot(root);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void AlignToolAnchorsInScene()
    {
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            if (villagers[i] == null) continue;
            AlignAnchorsOnRoot(villagers[i].gameObject);
            EditorUtility.SetDirty(villagers[i].gameObject);
        }
    }

    private static void AlignAnchorsOnRoot(GameObject root)
    {
        if (root == null) return;
        float bootY = -0.96f;
        Transform ring = root.transform.Find("SelectionRing");
        if (ring != null) bootY = ring.localPosition.y;

        // Hand height for a 1.08m human is ~0.50m above boot soles.
        float handY = bootY + 0.50f;
        Transform toolAnchor = root.transform.Find("ToolAnchor");
        if (toolAnchor != null)
        {
            toolAnchor.localPosition = new Vector3(0.24f, handY, 0.20f);
            toolAnchor.localScale = Vector3.one;
        }

        Transform shieldAnchor = root.transform.Find("ShieldAnchor");
        if (shieldAnchor != null)
        {
            shieldAnchor.localPosition = new Vector3(-0.24f, handY + 0.04f, 0.16f);
            shieldAnchor.localScale = Vector3.one;
        }
    }
}
#endif
