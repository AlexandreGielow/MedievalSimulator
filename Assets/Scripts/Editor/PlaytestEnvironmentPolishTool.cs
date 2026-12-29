#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One-click idempotent playtest visual & resource polish tool
/// ([MenuItem("Tools/World/Apply Playtest Visual & Resource Polish")]):
/// 1. Upgrades Rocks, Iron Veins, Gold Veins, and Food Bushes with cohesive stylized
///    medieval matte URP/Lit GPU-instanced materials (Smoothness 0.08–0.20).
/// 2. Scales up Cut Stone props on Stonecutter.prefab for crisp RTS readability.
/// 3. Enlarges Lv. 1 House visual & synced BoxCollider/NavMeshObstacle/ChimneyAnchor.
/// 4. Replaces the starter Campfire centerpiece visual with a medieval Starter Tent
///    (preserving KeepBuilding / StorageNode / drop-off anchors + cozy side lantern).
/// </summary>
public static class PlaytestEnvironmentPolishTool
{
    [MenuItem("Tools/World/Apply Playtest Visual & Resource Polish")]
    public static void ApplyPlaytestPolish()
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply Playtest Visual & Resource Polish");

        int nodesPolished = UpgradeResourceNodeMaterials();
        bool cutStoneScaled = ScaleUpCutStoneProps();
        bool houseScaled = EnlargeLv1HousePrefab();
        bool tentApplied = ReplaceStarterCampfireWithTent();

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[PlaytestEnvironmentPolishTool] Completed: ResourceNodes={nodesPolished}, CutStoneScaled={cutStoneScaled}, HouseLv1Enlarged={houseScaled}, StarterTentApplied={tentApplied}.");
    }

    private static int UpgradeResourceNodeMaterials()
    {
        EnsureFolder("Assets/Materials/Resources");
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        Material rockMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StylizedRock_URP.mat", urpLit, new Color(0.62f, 0.64f, 0.67f, 1f), metallic: 0.02f, smoothness: 0.14f);
        Material ironMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StylizedIronVein_URP.mat", urpLit, new Color(0.24f, 0.27f, 0.31f, 1f), metallic: 0.45f, smoothness: 0.18f);
        Material goldMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StylizedGoldVein_URP.mat", urpLit, new Color(0.84f, 0.65f, 0.22f, 1f), metallic: 0.48f, smoothness: 0.20f);
        Material bushLeafMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StylizedBerryFoliage_URP.mat", urpLit, new Color(0.19f, 0.39f, 0.15f, 1f), metallic: 0.0f, smoothness: 0.12f);
        Material berryMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StylizedBerries_URP.mat", urpLit, new Color(0.78f, 0.13f, 0.24f, 1f), metallic: 0.0f, smoothness: 0.18f);

        int count = 0;
        HarvestableNode[] nodes = Object.FindObjectsByType<HarvestableNode>(FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode n = nodes[i];
            if (n == null) continue;

            if (n.resourceType == ResourceType.Stone || n.resourceType == ResourceType.Iron || n.resourceType == ResourceType.Gold)
            {
                Material targetMat = n.resourceType == ResourceType.Gold ? goldMat
                    : (n.resourceType == ResourceType.Iron ? ironMat : rockMat);
                Renderer[] rends = n.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < rends.Length; r++)
                {
                    if (rends[r] == null) continue;
                    Undo.RecordObject(rends[r], "Update Resource Node Material");
                    rends[r].sharedMaterial = targetMat;
                    EditorUtility.SetDirty(rends[r]);
                }
                count++;
            }
            else if (n.GetComponent<BerryBushRegrowth>() != null)
            {
                Renderer[] rends = n.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < rends.Length; r++)
                {
                    if (rends[r] == null) continue;
                    string rn = rends[r].gameObject.name.ToLowerInvariant();
                    Undo.RecordObject(rends[r], "Update Berry Bush Material");
                    if (rn.Contains("berry") || rn.Contains("fruit"))
                    {
                        rends[r].sharedMaterial = berryMat;
                    }
                    else if (!rn.Contains("stem"))
                    {
                        rends[r].sharedMaterial = bushLeafMat;
                    }
                    EditorUtility.SetDirty(rends[r]);
                }
                count++;
            }
        }

        return count;
    }

    private static bool ScaleUpCutStoneProps()
    {
        const string scPath = "Assets/Prefabs/Buildings/Stonecutter.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(scPath) == null) return false;

        GameObject root = PrefabUtility.LoadPrefabContents(scPath);
        try
        {
            // Ensure a bold, clearly readable Cut Stone yard stack sits beside the Stonecutter.
            Transform existingStack = root.transform.Find("CutStoneYardStack");
            if (existingStack != null) Object.DestroyImmediate(existingStack.gameObject);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material cutStoneMat = CreateOrUpdateMat("Assets/Materials/Resources/M_CutStoneBlock_URP.mat", lit, new Color(0.74f, 0.75f, 0.76f, 1f), metallic: 0.02f, smoothness: 0.14f);

            GameObject stack = new GameObject("CutStoneYardStack");
            stack.transform.SetParent(root.transform, false);
            stack.transform.localPosition = new Vector3(2.35f, 0f, 1.55f);

            Vector3[] blockPositions =
            {
                new Vector3(-0.36f, 0.24f,  0.00f),
                new Vector3( 0.36f, 0.24f,  0.00f),
                new Vector3( 0.00f, 0.70f,  0.02f)
            };
            for (int i = 0; i < blockPositions.Length; i++)
            {
                GameObject blk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blk.name = $"CutStoneBlock_{i + 1}";
                blk.transform.SetParent(stack.transform, false);
                blk.transform.localPosition = blockPositions[i];
                blk.transform.localScale = new Vector3(0.68f, 0.46f, 0.56f);
                Object.DestroyImmediate(blk.GetComponent<Collider>());
                blk.GetComponent<Renderer>().sharedMaterial = cutStoneMat;
            }

            PrefabUtility.SaveAsPrefabAsset(root, scPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool EnlargeLv1HousePrefab()
    {
        const string housePath = "Assets/Prefabs/Buildings/House.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(housePath) == null) return false;

        GameObject root = PrefabUtility.LoadPrefabContents(housePath);
        try
        {
            Transform tier1 = root.transform.Find("VisualTiers/Tier_1");
            if (tier1 != null && tier1.localScale.x < 1.12f)
            {
                tier1.localScale = Vector3.one * 1.15f;
            }

            BoxCollider col = root.GetComponent<BoxCollider>();
            if (col != null)
            {
                col.size = new Vector3(6.4f, 4.2f, 5.8f);
                col.center = new Vector3(0f, 2.1f, 0f);
            }

            NavMeshObstacle obs = root.GetComponent<NavMeshObstacle>();
            if (obs != null)
            {
                obs.size = new Vector3(6.1f, 4.0f, 5.5f);
                obs.center = new Vector3(0f, 2.0f, 0f);
            }

            Transform chimney = root.transform.Find("ChimneyAnchor");
            if (chimney != null)
            {
                chimney.localPosition = new Vector3(0.75f, 4.6f, 0.25f);
            }

            PrefabUtility.SaveAsPrefabAsset(root, housePath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool ReplaceStarterCampfireWithTent()
    {
        GameObject campfire = GameObject.Find("Campfire");
        if (campfire == null) return false;

        Undo.RegisterCompleteObjectUndo(campfire, "Replace Starter Campfire Visual With Tent");

        // Hide old fireplace stones/flame visuals while keeping root KeepBuilding, StorageNode & anchors intact.
        for (int i = 0; i < campfire.transform.childCount; i++)
        {
            Transform ch = campfire.transform.GetChild(i);
            string cn = ch.name.ToLowerInvariant();
            if (cn.Contains("tent") || cn.Contains("accent") || cn.Contains("spot") || cn.Contains("anchor") || cn.Contains("pennant")) continue;
            if (ch.GetComponentInChildren<Renderer>(true) != null)
            {
                ch.gameObject.SetActive(false);
            }
        }

        Transform oldTent = campfire.transform.Find("StarterMedievalTent");
        if (oldTent != null) Object.DestroyImmediate(oldTent.gameObject);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material canvasMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StarterTentCanvas_URP.mat", lit, new Color(0.86f, 0.80f, 0.67f, 1f), 0f, 0.12f);
        Material timberMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StarterTentTimber_URP.mat", lit, new Color(0.36f, 0.23f, 0.12f, 1f), 0f, 0.14f);
        Material trimBlueMat = CreateOrUpdateMat("Assets/Materials/Resources/M_StarterTentTrim_URP.mat", lit, new Color(0.18f, 0.38f, 0.76f, 1f), 0f, 0.14f);

        GameObject tent = new GameObject("StarterMedievalTent");
        tent.transform.SetParent(campfire.transform, false);
        tent.transform.localPosition = Vector3.zero;

        // Pitched A-frame canvas panels
        AddTentPart(tent.transform, "LeftSlope", PrimitiveType.Cube, new Vector3(-0.78f, 1.05f, 0f), new Vector3(0f, 0f, 32f), new Vector3(0.10f, 2.35f, 3.1f), canvasMat);
        AddTentPart(tent.transform, "RightSlope", PrimitiveType.Cube, new Vector3(0.78f, 1.05f, 0f), new Vector3(0f, 0f, -32f), new Vector3(0.10f, 2.35f, 3.1f), canvasMat);
        AddTentPart(tent.transform, "BackWall", PrimitiveType.Cube, new Vector3(0f, 0.90f, -1.48f), Vector3.zero, new Vector3(2.2f, 1.75f, 0.08f), canvasMat);
        // Oak ridgepole & support posts
        AddTentPart(tent.transform, "RidgePole", PrimitiveType.Cylinder, new Vector3(0f, 2.04f, 0f), new Vector3(90f, 0f, 0f), new Vector3(0.12f, 1.72f, 0.12f), timberMat);
        AddTentPart(tent.transform, "FrontPost", PrimitiveType.Cylinder, new Vector3(0f, 1.05f, 1.56f), Vector3.zero, new Vector3(0.11f, 1.10f, 0.11f), timberMat);
        AddTentPart(tent.transform, "BackPost", PrimitiveType.Cylinder, new Vector3(0f, 1.05f, -1.56f), Vector3.zero, new Vector3(0.11f, 1.10f, 0.11f), timberMat);
        // Faction blue banner trim along ridge
        AddTentPart(tent.transform, "FlagTrim", PrimitiveType.Cube, new Vector3(0f, 2.16f, 0f), Vector3.zero, new Vector3(0.16f, 0.16f, 3.12f), trimBlueMat);
        // Cozy lantern post beside entrance
        AddTentPart(tent.transform, "LanternPost", PrimitiveType.Cylinder, new Vector3(1.55f, 0.72f, 1.35f), Vector3.zero, new Vector3(0.08f, 0.72f, 0.08f), timberMat);
        Material lanternGlow = CreateOrUpdateMat("Assets/Materials/Resources/M_TentLantern_URP.mat", lit, new Color(1f, 0.80f, 0.36f, 1f), 0f, 0.20f);
        lanternGlow.SetColor("_EmissionColor", new Color(1.6f, 1.05f, 0.35f, 1f));
        lanternGlow.EnableKeyword("_EMISSION");
        AddTentPart(tent.transform, "LanternOrb", PrimitiveType.Sphere, new Vector3(1.55f, 1.48f, 1.35f), Vector3.zero, Vector3.one * 0.24f, lanternGlow);

        BuildingAccentLight al = campfire.GetComponent<BuildingAccentLight>();
        if (al == null) al = campfire.AddComponent<BuildingAccentLight>();
        al.ConfigurePreset(BuildingAccentPreset.HearthFire, new Vector3(1.55f, 1.55f, 1.35f));

        EditorUtility.SetDirty(campfire);
        return true;
    }

    private static void AddTentPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Material CreateOrUpdateMat(string path, Shader shader, Color baseColor, float metallic, float smoothness)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        else
        {
            m.shader = shader;
        }
        m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void EnsureFolder(string assetPath)
    {
        string[] parts = assetPath.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }
}
#endif
