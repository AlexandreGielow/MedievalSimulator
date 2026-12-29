#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Integrates Roadside Tales Free - Modular Fence Narrative Pack (EmaceArt) into
/// PalisadeWall, StoneWall, and WoodenGate prefabs with 3 upgradeable visual tiers:
/// - Palisade Wall (Wood + Planks): Beam Logs (Lv.1) -> Planks (Lv.2) -> Solid Timber (Lv.3)
/// - Stone Wall (CutStone): Cobble Stone (Lv.1) -> Dressed Rock (Lv.2) -> Fortified Ashlar (Lv.3)
/// - Wooden Gate (Logs+Planks -> CutStone): Beam Gate (Lv.1) -> Plank Gate (Lv.2) -> Stone Arch Gate (Lv.3)
/// Converts pack materials to URP/Lit with GPU Instancing and regenerates Build Menu 3D icons.
/// </summary>
public static class RoadsideWallsSetupTool
{
    private const string EmaceRoot = "Assets/EmaceArt/Fences 2026";

    private const string PalisadePrefabPath = "Assets/Prefabs/Buildings/PalisadeWall.prefab";
    private const string StoneWallPrefabPath = "Assets/Prefabs/Buildings/StoneWall.prefab";
    private const string WoodenGatePrefabPath = "Assets/Prefabs/Buildings/WoodenGate.prefab";

    private const string PalisadeDefPath = "Assets/Data/Buildings/PalisadeWall.asset";
    private const string StoneWallDefPath = "Assets/Data/Buildings/StoneWall.asset";
    private const string WoodenGateDefPath = "Assets/Data/Buildings/WoodenGate.asset";

    [MenuItem("Tools/Defenses/Integrate Roadside Tales Walls")]
    public static void IntegrateRoadsideTalesWalls()
    {
        int matsConverted = ConvertEmaceArtMaterialsToUrp();

        bool palisadeOk = UpgradeWallPrefab(
            PalisadePrefabPath,
            new[]
            {
                $"{EmaceRoot}/Prefabs/Fence/Beam/PRE/EA03_Fence_Beam_01a_PRE.prefab",
                $"{EmaceRoot}/Prefabs/Fence/Plank/PRE/EA03_Fence_Plank_01a_PRE.prefab",
                $"{EmaceRoot}/Prefabs/Fence/SolidBeam/PRE/EA03_Fence_SolidBeam_01a_PRE.prefab"
            },
            targetWidth: 4.0f,
            targetHeights: new[] { 1.95f, 2.20f, 2.50f },
            healthPerLevel: new[] { 100, 220, 380 },
            upgradeWood: new[] { 2, 2 },
            upgradePlanks: new[] { 3, 6 },
            upgradeCutStone: new int[0],
            preserveGateDoors: false);

        bool stoneOk = UpgradeWallPrefab(
            StoneWallPrefabPath,
            new[]
            {
                $"{EmaceRoot}/Prefabs/Fence/Cobble/PRE/EA03_Fence_Cobble_01a_PRE.prefab",
                $"{EmaceRoot}/Prefabs/Fence/rockDesk/PRE/EA03_Fence_rockDesk_01a_PRE.prefab",
                $"{EmaceRoot}/Prefabs/Fence/SharpStoneDesk/PRE/EA03_Fence_SharpStoneDesk_01a_PRE.prefab"
            },
            targetWidth: 4.0f,
            targetHeights: new[] { 2.25f, 2.55f, 2.85f },
            healthPerLevel: new[] { 260, 440, 650 },
            upgradeWood: new[] { 0, 0 },
            upgradePlanks: new int[0],
            upgradeCutStone: new[] { 4, 6 },
            preserveGateDoors: false);

        bool gateOk = UpgradeWallPrefab(
            WoodenGatePrefabPath,
            new[]
            {
                $"{EmaceRoot}/Prefabs/Fence/Beam/Gate/EA03_Fence_Beam_Gate_01a_PRE.prefab",
                $"{EmaceRoot}/Prefabs/Fence/Plank/Gate/EA03_Fence_Plank_Gate_01a_PRE.prefab",
                $"{EmaceRoot}/Prefabs/Fence/RockGate/PRE/EA03_Fence_RockGate_01a_PRE.prefab"
            },
            targetWidth: 4.0f,
            targetHeights: new[] { 2.40f, 2.65f, 3.10f },
            healthPerLevel: new[] { 120, 240, 420 },
            upgradeWood: new[] { 2, 0 },
            upgradePlanks: new[] { 4, 0 },
            upgradeCutStone: new[] { 0, 4 },
            preserveGateDoors: true);

        UpdateBuildingDefinitionCosts();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Regenerate 3D Build Menu thumbnails so the new wall models show up in the Defense tab.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        Debug.Log($"[RoadsideWallsSetupTool] Done! Materials converted to URP/Lit: {matsConverted} | Palisade={palisadeOk}, StoneWall={stoneOk}, WoodenGate={gateOk}.");
    }

    private static int ConvertEmaceArtMaterialsToUrp()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogWarning("[RoadsideWallsSetupTool] URP/Lit shader not found.");
            return 0;
        }

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { EmaceRoot });
        int converted = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            bool needsShaderSwap = mat.shader == null || !mat.shader.name.Contains("Universal Render Pipeline");
            Texture mainTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            if (mainTex == null && mat.HasProperty("_MainTex")) mainTex = mat.GetTexture("_MainTex");

            Color baseCol = Color.white;
            if (mat.HasProperty("_BaseColor")) baseCol = mat.GetColor("_BaseColor");
            else if (mat.HasProperty("_Color")) baseCol = mat.GetColor("_Color");

            if (needsShaderSwap)
            {
                mat.shader = urpLit;
                converted++;
            }

            if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.18f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }

        return converted;
    }

    private static bool UpgradeWallPrefab(
        string prefabPath,
        string[] tierModelPaths,
        float targetWidth,
        float[] targetHeights,
        int[] healthPerLevel,
        int[] upgradeWood,
        int[] upgradePlanks,
        int[] upgradeCutStone,
        bool preserveGateDoors)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
        {
            Debug.LogWarning($"[RoadsideWallsSetupTool] Missing prefab at '{prefabPath}'.");
            return false;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            DefensiveStructure def = root.GetComponent<DefensiveStructure>();
            LandmarkInfo lm = root.GetComponent<LandmarkInfo>();
            EntityLevel el = root.GetComponent<EntityLevel>();

            // Collect transforms we must keep (garrisonAnchor, gate doors if gate).
            HashSet<Transform> keepRoots = new HashSet<Transform>();
            if (def != null)
            {
                if (def.garrisonAnchor != null) keepRoots.Add(def.garrisonAnchor);
                if (preserveGateDoors)
                {
                    if (def.gateLeft != null) keepRoots.Add(def.gateLeft);
                    if (def.gateRight != null) keepRoots.Add(def.gateRight);
                }
            }

            // Remove old placeholder visual children (and any previous Tier*_Visual).
            List<GameObject> toDestroy = new List<GameObject>();
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform child = root.transform.GetChild(i);
                if (keepRoots.Contains(child)) continue;
                toDestroy.Add(child.gameObject);
            }
            for (int i = 0; i < toDestroy.Count; i++)
            {
                Object.DestroyImmediate(toDestroy[i]);
            }

            // Instantiate 3 modular visual tiers fitted to targetWidth x targetHeight, grounded at Y=0.
            GameObject[] tiers = new GameObject[tierModelPaths.Length];
            for (int t = 0; t < tierModelPaths.Length; t++)
            {
                GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(tierModelPaths[t]);
                GameObject tierRoot = new GameObject($"Tier{t + 1}_Visual");
                tierRoot.transform.SetParent(root.transform, false);

                if (src != null)
                {
                    GameObject inst = PrefabUtility.InstantiatePrefab(src, tierRoot.transform) as GameObject;
                    if (inst != null)
                    {
                        inst.name = src.name;
                        inst.transform.localPosition = Vector3.zero;
                        inst.transform.localRotation = Quaternion.identity;
                        inst.transform.localScale = Vector3.one;

                        // Strip nested colliders so root BoxCollider + NavMeshObstacle remain authoritative.
                        Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
                        for (int c = 0; c < cols.Length; c++) Object.DestroyImmediate(cols[c]);

                        FitAndGroundWallSegment(inst, targetWidth, targetHeights[t]);
                    }
                }
                else
                {
                    Debug.LogWarning($"[RoadsideWallsSetupTool] Could not load tier asset '{tierModelPaths[t]}'.");
                }

                tierRoot.SetActive(t == 0);
                tiers[t] = tierRoot;
            }

            if (def != null)
            {
                def.levelVisualTiers = tiers;
                def.healthPerLevel = healthPerLevel;
                def.maxHealth = healthPerLevel[0];
                def.currentHealth = healthPerLevel[0];
                EditorUtility.SetDirty(def);
            }

            if (el != null)
            {
                el.maxLevel = 3;
                EditorUtility.SetDirty(el);
            }

            if (lm != null)
            {
                lm.upgradeWoodCosts = upgradeWood;
                lm.upgradePlanksCosts = upgradePlanks;
                lm.upgradeCutStoneCosts = upgradeCutStone;
                lm.upgradeIronIngotCosts = new int[0];
                lm.upgradeGoldCosts = new int[0];
                EditorUtility.SetDirty(lm);
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void FitAndGroundWallSegment(GameObject inst, float targetWidthX, float targetHeightY)
    {
        Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return;

        Bounds b = CalculateCombinedBounds(renderers);
        // If the imported fence runs along Z instead of X, rotate 90 degrees so length aligns along X.
        if (b.size.z > b.size.x * 1.15f)
        {
            inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            b = CalculateCombinedBounds(renderers);
        }

        float sizeX = Mathf.Max(0.05f, b.size.x);
        float sizeY = Mathf.Max(0.05f, b.size.y);
        float sizeZ = Mathf.Max(0.05f, b.size.z);

        float scaleX = targetWidthX / sizeX;
        // Use uniform scaling between X and Y (clamped gently to targetHeightY) so stone/brick courses
        // sit at the exact same height across all four faces without vertical texture stretching.
        float uniformScale = Mathf.Clamp(scaleX, (targetHeightY * 0.72f) / sizeY, (targetHeightY * 1.15f) / sizeY);
        float scaleY = uniformScale;
        float scaleZ = uniformScale;
        // Keep wall thickness reasonable (~0.55m - 1.15m) so it snaps cleanly without bloating.
        float resultingZ = sizeZ * scaleZ;
        if (resultingZ > 1.25f) scaleZ = 1.15f / sizeZ;

        inst.transform.localScale = new Vector3(scaleX, scaleY, scaleZ);

        // Re-measure after scaling and center X/Z + ground bottom at local Y = 0.
        Bounds scaled = CalculateCombinedBounds(renderers);
        Vector3 offset = new Vector3(-scaled.center.x, -scaled.min.y, -scaled.center.z);
        inst.transform.localPosition += offset;
    }

    private static Bounds CalculateCombinedBounds(Renderer[] renderers)
    {
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            if (renderers[i] != null) b.Encapsulate(renderers[i].bounds);
        }
        return b;
    }

    private static void UpdateBuildingDefinitionCosts()
    {
        BuildingDefinition palisade = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(PalisadeDefPath);
        if (palisade != null)
        {
            palisade.woodCost = 2;
            palisade.planksCost = 1;
            palisade.stoneCost = 0;
            palisade.cutStoneCost = 0;
            palisade.description = "Modular wooden wall (2W 1P). Upgrades with Logs & Planks into Plank & Solid Timber tiers.";
            EditorUtility.SetDirty(palisade);
        }

        BuildingDefinition stone = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(StoneWallDefPath);
        if (stone != null)
        {
            stone.woodCost = 0;
            stone.planksCost = 0;
            stone.stoneCost = 0;
            stone.cutStoneCost = 4;
            stone.description = "Modular stone battlement wall (4CS). Stations 1 archer & upgrades with Cut Stone.";
            EditorUtility.SetDirty(stone);
        }

        BuildingDefinition gate = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(WoodenGateDefPath);
        if (gate != null)
        {
            gate.woodCost = 3;
            gate.planksCost = 2;
            gate.stoneCost = 0;
            gate.cutStoneCost = 0;
            gate.description = "Modular gate (3W 2P). Upgrades to Plank Gatehouse & Stone Arch Gatehouse (Cut Stone).";
            EditorUtility.SetDirty(gate);
        }
    }
}
#endif
