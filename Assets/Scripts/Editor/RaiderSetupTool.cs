using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Generates Assets/Prefabs/Enemies/EnemyRaider.prefab using the SopaDopa URP medieval
/// character dressed in dark crimson & iron raider armor, with NavMeshAgent, Health,
/// VillagerToolController, VillagerProceduralRig, and EnemyUnit AI, then wires RaidManager
/// onto [Systems]/GameManager and creates [Units]/Enemies.
/// </summary>
public static class RaiderSetupTool
{
    private const string CharacterPrefabPath = "Assets/SopaDopa/URP_Medieval_Fantasy/Constructor_URP.prefab";
    private const string FreeColorClothMatPath = "Assets/SopaDopa/URP_Medieval_Fantasy/Cloth/Textures/Free_Color/Cloth_Free_Color_URP.mat";
    private const string RaiderClothMatPath = "Assets/Materials/M_RaiderClothCrimson.mat";
    private const string RaiderPrefabFolder = "Assets/Prefabs/Enemies";
    private const string RaiderPrefabPath = RaiderPrefabFolder + "/EnemyRaider.prefab";

    private const string SwordPrefabPath = "Assets/Prefabs/Tools/Tool_Sword.prefab";
    private const string AxePrefabPath = "Assets/Prefabs/Tools/Tool_Axe.prefab";

    private const float TargetRaiderHeight = 1.94f;
    private const float CapsuleFeetLocalY = -1.0f;

    private static readonly HashSet<string> RaiderParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Body_Base",
        "Body_Arms",
        "Body_Hands",
        "Body_Legs",
        "Body_Feet",
        "Lether_tunic",
        "Lether_cuiras_1",
        "Lether_pants",
        "Lether_boot(left)",
        "Lether_boot(right)",
        "Lether_wide_belt",
        "Lether_shold_1(left)",
        "Lether_shold_1(right)",
        "Steel_Healm_1",
        "Steel_bracer_1(left)",
        "Steel_bracer_1(right)",
        "Cape_2"
    };

    [MenuItem("Tools/MedievalSimulator/Setup Enemy Raiders")]
    public static void SetupEnemyRaiders()
    {
        EnsureFolder(RaiderPrefabFolder);

        GameObject raiderPrefab = BuildRaiderPrefab();
        if (raiderPrefab == null)
        {
            return;
        }

        // Create [Units]/Enemies hierarchy group.
        GameObject unitsGroup = GameObject.Find("[Units]");
        GameObject enemiesGroup = GameObject.Find("Enemies");
        if (enemiesGroup == null)
        {
            enemiesGroup = new GameObject("Enemies");
            if (unitsGroup != null)
            {
                enemiesGroup.transform.SetParent(unitsGroup.transform, false);
            }
        }

        // Wire RaidManager onto [Systems]/GameManager.
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            RaidManager raidMgr = gm.GetComponent<RaidManager>();
            if (raidMgr == null)
            {
                raidMgr = gm.AddComponent<RaidManager>();
            }

            raidMgr.raiderPrefab = raiderPrefab;
            raidMgr.enemiesParent = enemiesGroup.transform;
            EditorUtility.SetDirty(raidMgr);
            EditorUtility.SetDirty(gm);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[RaiderSetupTool] Built EnemyRaider.prefab and wired RaidManager onto GameManager.");
    }

    private static GameObject BuildRaiderPrefab()
    {
        GameObject charPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPrefabPath);
        if (charPrefab == null)
        {
            Debug.LogError($"[RaiderSetupTool] Missing character prefab at '{CharacterPrefabPath}'.");
            return null;
        }

        Material raiderClothMat = CreateOrUpdateRaiderClothMaterial();

        GameObject root = new GameObject("EnemyRaider");
        try
        {
            // CapsuleCollider on root for reliable right-click attack targeting.
            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.center = Vector3.zero;
            cap.radius = 0.55f;
            cap.height = 2.0f;

            NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.5f;
            agent.height = 2.0f;
            agent.baseOffset = 1.0f;
            agent.speed = 3.1f;
            agent.angularSpeed = 360f;
            agent.acceleration = 8f;
            agent.stoppingDistance = 0.75f;
            agent.autoBraking = true;

            Health health = root.AddComponent<Health>();
            health.baseMaxHealth = 90;
            health.maxHealth = 90;
            health.currentHealth = 90;
            health.defense = 2;
            health.enablePassiveRegen = false;
            health.destroyOnDeath = false;

            // Instantiate SopaDopa URP character visual child.
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(charPrefab, root.transform);
            if (PrefabUtility.IsPartOfAnyPrefab(visual))
            {
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            visual.name = "CharacterVisual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            foreach (Collider c in visual.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (Animator a in visual.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(a);

            // Toggle menacing dark iron & crimson raider outfit pieces.
            SkinnedMeshRenderer[] smrs = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                if (smr == null) continue;
                bool keep = RaiderParts.Contains(smr.gameObject.name);
                smr.gameObject.SetActive(keep);

                if (keep && smr.gameObject.name.Equals("Cape_2", StringComparison.OrdinalIgnoreCase) && raiderClothMat != null)
                {
                    smr.sharedMaterial = raiderClothMat;
                }
            }

            // Normalize height to ~1.94m and plant boots flush at local Y = -1.0.
            Bounds bodyBounds = ComputeBodyBounds(visual);
            float rawHeight = Mathf.Max(0.25f, bodyBounds.size.y);
            float scale = TargetRaiderHeight / rawHeight;
            visual.transform.localScale = Vector3.one * scale;

            Bounds scaledBounds = ComputeBodyBounds(visual);
            float localMinY = root.transform.InverseTransformPoint(new Vector3(0f, scaledBounds.min.y, 0f)).y;
            visual.transform.localPosition = new Vector3(0f, CapsuleFeetLocalY - localMinY, 0f);

            // Keep ToolAnchor parented to the 1x root (never under Blender's 100x game.rig!);
            // VillagerProceduralRig smoothly tracks DEF-hand.R position at true 1:1 world scale.
            GameObject anchorGo = new GameObject("ToolAnchor");
            anchorGo.transform.SetParent(root.transform, false);
            anchorGo.transform.localPosition = new Vector3(0.38f, -0.05f, 0.28f);
            anchorGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            anchorGo.transform.localScale = Vector3.one;

            VillagerToolController toolCtrl = root.AddComponent<VillagerToolController>();
            toolCtrl.toolAnchor = anchorGo.transform;
            toolCtrl.swordPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SwordPrefabPath);
            toolCtrl.axePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AxePrefabPath);

            VillagerProceduralRig rig = root.AddComponent<VillagerProceduralRig>();
            rig.characterVisualRoot = visual.transform;

            EnemyUnit enemy = root.AddComponent<EnemyUnit>();
            enemy.health = health;
            enemy.toolController = toolCtrl;
            enemy.attackDamage = 12;
            enemy.attackRange = 1.95f;
            enemy.attackCooldown = 1.35f;
            enemy.aggroRadius = 15f;
            enemy.weaponType = ToolType.Sword;

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, RaiderPrefabPath);
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static Material CreateOrUpdateRaiderClothMaterial()
    {
        Material source = AssetDatabase.LoadAssetAtPath<Material>(FreeColorClothMatPath);
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(RaiderClothMatPath);
        if (mat == null)
        {
            if (source != null)
            {
                mat = new Material(source);
            }
            else
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(lit);
            }

            AssetDatabase.CreateAsset(mat, RaiderClothMatPath);
        }

        // Deep dark blood-crimson raider cloak.
        Color raiderCrimson = new Color(0.36f, 0.06f, 0.07f, 1f);
        mat.SetColor("_BaseColor", raiderCrimson);
        mat.SetColor("_Color", raiderCrimson);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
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

        return combined;
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;
        string parent = System.IO.Path.GetDirectoryName(folderPath)?.Replace("\\", "/");
        string name = System.IO.Path.GetFileName(folderPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, name);
    }
}
