#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Creates/updates modular 90-degree and 45-degree Wall Corner prefabs & BuildingDefinitions
/// for both Palisade and Stone Walls.
/// Temp corner visual: Watchtower (Tier_1 wood for Palisade, Tier_2 stone for Stone) until
/// dedicated corner FBX meshes land. Preserves each corner's cost, build time, HP, collider,
/// and BuildingDefinition/save-data identity.
/// </summary>
public static class WallCornerSetupTool
{
    private const string WatchtowerPrefabPath = "Assets/Prefabs/Buildings/Watchtower.prefab";
    private const float PalisadeBastionScale = 0.85f;
    private const float StoneBastionScale = 0.88f;
    private const float WallSeamTuckOverlap = 0.42f; // Tuck straight wall ends ~0.35m-0.50m inside tower footprint

    [MenuItem("Tools/Medieval Simulator/Setup 90° & 45° Wall Corners")]
    public static void SetupWallCorners()
    {
        GameObject watchtowerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WatchtowerPrefabPath);
        if (watchtowerPrefab == null)
        {
            Debug.LogError($"[WallCornerSetupTool] Watchtower prefab not found at {WatchtowerPrefabPath}.");
            return;
        }

        var updatedLog = new System.Text.StringBuilder();

        BuildingDefinition palisade90 = UpdateOrCreateCorner(
            watchtowerPrefab,
            prefabPath: "Assets/Prefabs/Buildings/PalisadeCorner90.prefab",
            defPath: "Assets/Data/Buildings/PalisadeCorner90.asset",
            buildingName: "Palisade Corner 90°",
            description: "90° wooden palisade corner bastion (2W 1P). Snaps flush to Palisade walls at mandatory 45°/90° angles.",
            cornerAngle: 90,
            isStone: false,
            updatedLog);

        BuildingDefinition palisade45 = UpdateOrCreateCorner(
            watchtowerPrefab,
            prefabPath: "Assets/Prefabs/Buildings/PalisadeCorner45.prefab",
            defPath: "Assets/Data/Buildings/PalisadeCorner45.asset",
            buildingName: "Palisade Corner 45°",
            description: "45° wooden palisade corner bastion (2W 1P). Snaps flush to Palisade walls at mandatory 45°/90° angles.",
            cornerAngle: 45,
            isStone: false,
            updatedLog);

        BuildingDefinition stone90 = UpdateOrCreateCorner(
            watchtowerPrefab,
            prefabPath: "Assets/Prefabs/Buildings/StoneCorner90.prefab",
            defPath: "Assets/Data/Buildings/StoneCorner90.asset",
            buildingName: "Stone Corner 90°",
            description: "90° stone battlement corner bastion (4CS). Snaps flush to Stone Walls at mandatory 45°/90° angles.",
            cornerAngle: 90,
            isStone: true,
            updatedLog);

        BuildingDefinition stone45 = UpdateOrCreateCorner(
            watchtowerPrefab,
            prefabPath: "Assets/Prefabs/Buildings/StoneCorner45.prefab",
            defPath: "Assets/Data/Buildings/StoneCorner45.asset",
            buildingName: "Stone Corner 45°",
            description: "45° stone battlement corner bastion (4CS). Snaps flush to Stone Walls at mandatory 45°/90° angles.",
            cornerAngle: 45,
            isStone: true,
            updatedLog);

        BuildingDefinition[] created = { palisade90, palisade45, stone90, stone45 };

        BuildBarHUD bar = Object.FindAnyObjectByType<BuildBarHUD>();
        if (bar != null && bar.buildings != null)
        {
            for (int i = 0; i < created.Length; i++)
            {
                if (created[i] != null && !bar.buildings.Contains(created[i]))
                {
                    bar.buildings.Add(created[i]);
                }
            }
            EditorUtility.SetDirty(bar);
        }

        SaveGameManager sgm = Object.FindAnyObjectByType<SaveGameManager>();
        if (sgm != null && sgm.buildingDefinitions != null)
        {
            for (int i = 0; i < created.Length; i++)
            {
                if (created[i] != null && !sgm.buildingDefinitions.Contains(created[i]))
                {
                    sgm.buildingDefinitions.Add(created[i]);
                }
            }
            EditorUtility.SetDirty(sgm);
        }

        AssetDatabase.SaveAssets();
        BuildingIconGenerator.GenerateAllBuildingIcons();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        Debug.Log($"[WallCornerSetupTool] Swapped temporary Watchtower bastion visuals onto 4 corner prefabs:\n{updatedLog}");
    }

    private static BuildingDefinition UpdateOrCreateCorner(
        GameObject watchtowerPrefab,
        string prefabPath,
        string defPath,
        string buildingName,
        string description,
        int cornerAngle,
        bool isStone,
        System.Text.StringBuilder log)
    {
        float fallbackHeight = isStone ? 3.1f : 2.5f;
        float bastionScale = isStone ? StoneBastionScale : PalisadeBastionScale;

        bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null;
        GameObject root = existing
            ? PrefabUtility.LoadPrefabContents(prefabPath)
            : new GameObject(System.IO.Path.GetFileNameWithoutExtension(prefabPath));

        try
        {
            EntityLevel lvl = root.GetComponent<EntityLevel>() ?? root.AddComponent<EntityLevel>();
            if (!existing)
            {
                lvl.level = 1;
                lvl.maxLevel = 3;
            }

            DefensiveStructure ds = root.GetComponent<DefensiveStructure>() ?? root.AddComponent<DefensiveStructure>();
            ds.defenseType = DefenseType.Wall;
            ds.wallCornerAngle = cornerAngle;
            ds.supportsWallBattlement = isStone;
            // Temp corner visual: Watchtower until dedicated corner FBX lands
            ds.useTempWatchtowerVisual = true;
            if (!existing)
            {
                ds.healthPerLevel = isStone ? new[] { 260, 460, 720 } : new[] { 100, 200, 350 };
                ds.maxHealth = ds.healthPerLevel[0];
                ds.currentHealth = ds.maxHealth;
            }

            LandmarkInfo lm = root.GetComponent<LandmarkInfo>() ?? root.AddComponent<LandmarkInfo>();
            lm.displayName = buildingName;
            lm.buildingDefinitionName = buildingName;
            lm.isPlacedBuilding = true;
            lm.entityLevel = lvl;

            if (root.GetComponent<SaveableEntity>() == null)
            {
                root.AddComponent<SaveableEntity>();
            }

            // Replace old visual/tiers with upgraded Meshy Watchtower tiers (Lv.1 wood -> Lv.2/3 stone for Palisade corners; stone for Stone corners).
            Transform existingVisual = root.transform.Find("BuildingVisual");
            if (existingVisual != null) Object.DestroyImmediate(existingVisual.gameObject);
            Transform existingTiers = root.transform.Find("VisualTiers");
            if (existingTiers != null) Object.DestroyImmediate(existingTiers.gameObject);

            GameObject visual = new GameObject("BuildingVisual");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            Transform srcLv1 = watchtowerPrefab.transform.Find("VisualTiers/Tier_1") ?? watchtowerPrefab.transform;
            Transform srcLv2 = watchtowerPrefab.transform.Find("VisualTiers/Tier_2") ?? srcLv1;

            GameObject tier1 = CloneBastionTier(visual.transform, "Tier_1", isStone ? srcLv2 : srcLv1, bastionScale, active: true);
            GameObject tier2 = CloneBastionTier(visual.transform, "Tier_2", srcLv2, bastionScale * (isStone ? 1.04f : 1.0f), active: false);
            GameObject tier3 = CloneBastionTier(visual.transform, "Tier_3", srcLv2, bastionScale * 1.08f, active: false);
            ds.levelVisualTiers = new[] { tier1, tier2, tier3 };

            GameObject[] allTiers = { tier1, tier2, tier3 };
            float measuredHalfRadius = 1.25f;
            float measuredHeight = fallbackHeight;

            for (int ti = 0; ti < allTiers.Length; ti++)
            {
                GameObject tGo = allTiers[ti];
                bool wasActive = tGo.activeSelf;
                tGo.SetActive(true);
                Renderer[] renderers = tGo.GetComponentsInChildren<Renderer>(true);
                Bounds combined = new Bounds(Vector3.zero, Vector3.zero);
                bool hasBounds = false;
                for (int r = 0; r < renderers.Length; r++)
                {
                    if (renderers[r] is MeshRenderer || renderers[r] is SkinnedMeshRenderer)
                    {
                        if (!hasBounds) { combined = renderers[r].bounds; hasBounds = true; }
                        else combined.Encapsulate(renderers[r].bounds);
                    }
                }
                if (hasBounds)
                {
                    tGo.transform.localPosition = new Vector3(-combined.center.x, -combined.min.y, -combined.center.z);
                    if (ti == 0)
                    {
                        measuredHalfRadius = Mathf.Min(combined.extents.x, combined.extents.z);
                        measuredHeight = Mathf.Max(fallbackHeight, combined.size.y);
                    }
                }
                tGo.SetActive(wasActive);
            }

            // Tuck straight wall ends ~0.42m inside the tower footprint so no daylight leaks at oblique RTS angles.
            float snapArm = Mathf.Clamp(measuredHalfRadius - WallSeamTuckOverlap, 0.65f, 1.45f);
            ds.cornerArmLength = snapArm;

            // Keep collider & carving NavMeshObstacle compact enough to never block snapped wall ends.
            float colSizeXZ = Mathf.Clamp(snapArm * 1.85f, 1.4f, 2.2f);
            BoxCollider box = root.GetComponent<BoxCollider>();
            if (box == null) box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, measuredHeight * 0.5f, 0f);
            box.size = new Vector3(colSizeXZ, measuredHeight, colSizeXZ);

            NavMeshObstacle obs = root.GetComponent<NavMeshObstacle>();
            if (obs == null) obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = box.center;
            obs.size = new Vector3(colSizeXZ * 0.92f, measuredHeight, colSizeXZ * 0.92f);
            obs.carving = true;

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

            log.AppendLine($"  - {buildingName}: tiers=3 (Meshy Lv1->Lv3), scale={bastionScale:F2}x, towerHalfR={measuredHalfRadius:F2}m, snapArm={snapArm:F2}m (tuck={measuredHalfRadius - snapArm:F2}m), height={measuredHeight:F2}m");
        }
        finally
        {
            if (existing)
                PrefabUtility.UnloadPrefabContents(root);
            else
                Object.DestroyImmediate(root);
        }

        GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(defPath);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, defPath);
        }

        // Preserve existing cost, build time, and tech/keep requirements; update description & compact footprint.
        def.buildingName = buildingName;
        def.category = BuildingCategory.Defense;
        def.description = description;
        def.prefab = savedPrefab;
        def.footprintSize = new Vector3(1.5f, fallbackHeight, 1.5f);
        EditorUtility.SetDirty(def);

        return def;
    }

    private static GameObject CloneBastionTier(Transform parent, string name, Transform sourceTier, float scale, bool active)
    {
        GameObject clone = Object.Instantiate(sourceTier.gameObject, parent);
        clone.name = name;
        clone.SetActive(active);
        clone.transform.localPosition = Vector3.zero;
        clone.transform.localRotation = Quaternion.identity;
        clone.transform.localScale = Vector3.one * scale;

        foreach (Collider c in clone.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(c);
        foreach (NavMeshObstacle o in clone.GetComponentsInChildren<NavMeshObstacle>(true))
            Object.DestroyImmediate(o);

        return clone;
    }
}
#endif
