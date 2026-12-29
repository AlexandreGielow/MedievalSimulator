using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click Visual Polish & Environment Pass ([MenuItem("Tools/World/Apply Visual Polish Pass")]):
/// 1. Scatters shoreline reeds, clovers, and white flowers along the centered meandering river
///    and both organic ponds under [Environment]/RiverFlora to break up the riverbank border.
/// 2. Replaces isolated meadow boulders with natural grounded rock clusters (1 large + 2-3 smaller
///    stones sunk cleanly into slopes) biased toward riverbanks, hills, and forest edges.
/// 3. Desaturates and darkens bright green bush materials (keeping GPU Instancing enabled) so
///    bushes blend harmoniously with the European Forests trees.
/// </summary>
public static class VisualPolishPassTool
{
    private const float RiverHalfWidth = 4.6f;

    [MenuItem("Tools/World/Apply Visual Polish Pass")]
    public static void ApplyVisualPolishPass()
    {
        int floraCount = ScatterShorelineFlora();
        int rockCount = BuildNaturalRockClusters();
        int bushMatsTuned = DesaturateBushMaterials();

        AssetDatabase.SaveAssets();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[VisualPolishPassTool] Visual Polish complete! Placed {floraCount} shoreline reeds/clovers along river & ponds, formed {rockCount} grounded clustered rocks on banks/hills/forest edges, and tuned {bushMatsTuned} bush material(s).");
    }

    private static int ScatterShorelineFlora()
    {
        List<GameObject> reedPrefabs = FindPrefabsByNames("Reed", "SBF_Grass", "Clover", "WoodSorrel", "Flower");
        if (reedPrefabs.Count == 0)
        {
            Debug.LogWarning("[VisualPolishPassTool] No StylizedBeechForest shoreline flora prefabs found.");
            return 0;
        }

        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        Transform oldFlora = envRoot.Find("RiverFlora");
        if (oldFlora != null) Object.DestroyImmediate(oldFlora.gameObject);

        GameObject floraGo = new GameObject("RiverFlora");
        floraGo.transform.SetParent(envRoot, false);
        Transform floraRoot = floraGo.transform;

        System.Random rng = new System.Random(20261229);
        int placed = 0;

        // 1. Scatter reeds & clovers along both banks of the centered meandering river (-168..+168).
        for (float wz = -168f; wz <= 168f; wz += 4.2f)
        {
            float cx = TerrainUtility.GetRiverCenterX(wz);
            for (int side = -1; side <= 1; side += 2)
            {
                if (rng.NextDouble() < 0.25) continue;
                float dist = RiverHalfWidth + 0.7f + (float)rng.NextDouble() * 3.4f;
                float wx = cx + side * dist;
                float jz = wz + ((float)rng.NextDouble() - 0.5f) * 2.2f;

                GameObject prefab = reedPrefabs[rng.Next(reedPrefabs.Count)];
                if (PlaceGroundedProp(prefab, floraRoot, $"RiverFlora_{placed + 1}", wx, jz, 0.85f + (float)rng.NextDouble() * 0.55f, sink: 0.03f, rng))
                {
                    placed++;
                }
            }
        }

        // 2. Scatter shoreline flora around both organic fishing ponds (West & East).
        for (int p = 0; p < 2; p++)
        {
            bool isEast = p == 1;
            Vector3 center = isEast ? TerrainUtility.EastPondCenter : TerrainUtility.PondCenter;
            for (int a = 0; a < 28; a++)
            {
                float ang = (Mathf.PI * 2f * a) / 28f + ((float)rng.NextDouble() - 0.5f) * 0.14f;
                float r = TerrainUtility.GetOrganicPondRadius(ang, isEast) + 0.6f + (float)rng.NextDouble() * 2.4f;
                float wx = center.x + Mathf.Cos(ang) * r;
                float wz = center.z + Mathf.Sin(ang) * r;

                GameObject prefab = reedPrefabs[rng.Next(reedPrefabs.Count)];
                if (PlaceGroundedProp(prefab, floraRoot, $"PondFlora_{placed + 1}", wx, wz, 0.85f + (float)rng.NextDouble() * 0.5f, sink: 0.03f, rng))
                {
                    placed++;
                }
            }
        }

        return placed;
    }

    private static int BuildNaturalRockClusters()
    {
        List<GameObject> rockPrefabs = FindRockPrefabs();
        if (rockPrefabs.Count == 0)
        {
            Debug.LogWarning("[VisualPolishPassTool] No Jermesa/scenic rock prefabs found.");
            return 0;
        }

        Transform envRoot = FindOrCreateGroup("[Environment]", null);
        // Clear old isolated rock groups so no stray single boulders remain in open grass.
        string[] oldGroups = { "ScenicRocks", "JermesaRocks" };
        for (int i = 0; i < oldGroups.Length; i++)
        {
            Transform old = envRoot.Find(oldGroups[i]);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        GameObject rootGo = new GameObject("ScenicRocks");
        rootGo.transform.SetParent(envRoot, false);
        Transform rockRoot = rootGo.transform;

        System.Random rng = new System.Random(20261230);
        Vector2 p1 = new Vector2(-130f, -126f);
        Vector2 p2 = new Vector2(130f, 126f);

        int totalRocks = 0;
        int targetClusters = 36;
        int attempts = 0;
        int clustersPlaced = 0;

        while (clustersPlaced < targetClusters && attempts < 800)
        {
            attempts++;
            float wx, wz;

            // 50% biased near riverbanks, 50% biased toward elevated hills / forest edges (never flat open meadows).
            if (clustersPlaced % 2 == 0)
            {
                wz = (float)(rng.NextDouble() * 320.0 - 160.0);
                float cx = TerrainUtility.GetRiverCenterX(wz);
                float side = rng.Next(2) == 0 ? -1f : 1f;
                wx = cx + side * (RiverHalfWidth + 4.8f + (float)rng.NextDouble() * 9.5f);
            }
            else
            {
                wx = (float)(rng.NextDouble() * 330.0 - 165.0);
                wz = (float)(rng.NextDouble() * 330.0 - 165.0);
                float h = TerrainUtility.SampleHeight(new Vector3(wx, 0f, wz));
                if (h < 2.2f) continue; // Skip flat open grass meadows.
            }

            Vector2 pt = new Vector2(wx, wz);
            if (Vector2.Distance(pt, p1) < 30f || Vector2.Distance(pt, p2) < 30f) continue;
            if (Mathf.Abs(wx - TerrainUtility.GetRiverCenterX(wz)) < RiverHalfWidth + 3.5f) continue;
            if (TerrainUtility.GetSignedDistanceToNearestPond(wx, wz, out _) < 3.5f) continue;

            // Place 1 anchor boulder + 2-3 smaller companion stones tucked tightly around it.
            GameObject mainPrefab = rockPrefabs[rng.Next(rockPrefabs.Count)];
            float mainScale = 0.85f + (float)rng.NextDouble() * 0.55f;
            if (PlaceGroundedProp(mainPrefab, rockRoot, $"RockCluster_{clustersPlaced + 1}_Main", wx, wz, mainScale, sink: 0.24f, rng))
            {
                totalRocks++;
                int companions = 2 + rng.Next(2); // 2 or 3 smaller stones
                for (int c = 0; c < companions; c++)
                {
                    float ang = (Mathf.PI * 2f * c) / companions + (float)rng.NextDouble() * 0.8f;
                    float dist = 1.0f + (float)rng.NextDouble() * 1.6f;
                    float cx2 = wx + Mathf.Cos(ang) * dist;
                    float cz2 = wz + Mathf.Sin(ang) * dist;
                    if (Mathf.Abs(cx2 - TerrainUtility.GetRiverCenterX(cz2)) < RiverHalfWidth + 2.2f) continue;

                    GameObject subPrefab = rockPrefabs[rng.Next(rockPrefabs.Count)];
                    float subScale = mainScale * (0.35f + (float)rng.NextDouble() * 0.30f);
                    if (PlaceGroundedProp(subPrefab, rockRoot, $"RockCluster_{clustersPlaced + 1}_Sub{c + 1}", cx2, cz2, subScale, sink: 0.20f, rng))
                    {
                        totalRocks++;
                    }
                }
                clustersPlaced++;
            }
        }

        return totalRocks;
    }

    private static int DesaturateBushMaterials()
    {
        int tuned = 0;
        string[] guids = AssetDatabase.FindAssets("t:Material");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            string lower = path.ToLowerInvariant();
            if (!lower.Contains("bush") && !lower.Contains("berrycanopy") && !lower.Contains("forestbush")) continue;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            string colProp = mat.HasProperty("_BaseColor") ? "_BaseColor" : (mat.HasProperty("_Color") ? "_Color" : null);
            if (colProp != null)
            {
                Color c = mat.GetColor(colProp);
                Color.RGBToHSV(c, out float h, out float s, out float v);
                // Desaturate and deepen bright lime greens into cohesive woodland olive-forest green.
                s = Mathf.Min(s, 0.44f);
                v = Mathf.Clamp(v * 0.78f, 0.16f, 0.42f);
                Color adjusted = Color.HSVToRGB(h, s, v);
                adjusted.a = c.a;
                mat.SetColor(colProp, adjusted);
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                tuned++;
            }
        }
        return tuned;
    }

    private static bool PlaceGroundedProp(GameObject prefab, Transform parent, string objName, float wx, float wz, float scale, float sink, System.Random rng)
    {
        if (prefab == null) return false;
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        if (inst == null) inst = Object.Instantiate(prefab, parent);
        inst.name = objName;

        float groundY = TerrainUtility.SampleHeight(new Vector3(wx, 0f, wz));
        inst.transform.position = new Vector3(wx, groundY, wz);
        inst.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
        inst.transform.localScale = prefab.transform.localScale * scale;

        // Strip colliders on decorative props so they never block unit pathing or clicks.
        Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++) Object.DestroyImmediate(cols[i]);

        // Snap exact bottom of bounds flush with terrain (minus sink) so nothing ever floats.
        Renderer rend = inst.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            float bottomOffset = rend.bounds.min.y - inst.transform.position.y;
            inst.transform.position = new Vector3(wx, groundY - bottomOffset - sink, wz);
        }

        EditorUtility.SetDirty(inst);
        return true;
    }

    private static List<GameObject> FindPrefabsByNames(params string[] keywords)
    {
        List<GameObject> result = new List<GameObject>();
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!path.Contains("StylizedBeechForest") && !path.Contains("Beech")) continue;
            string file = System.IO.Path.GetFileNameWithoutExtension(path);
            for (int k = 0; k < keywords.Length; k++)
            {
                if (file.IndexOf(keywords[k], System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (go != null && !result.Contains(go)) result.Add(go);
                    break;
                }
            }
        }
        return result;
    }

    private static List<GameObject> FindRockPrefabs()
    {
        string[] explicitPaths =
        {
            "Assets/ZNS3D/MEDIEVAL_3D_GAME_PACK/PREFABS/Rock_1.prefab",
            "Assets/ZNS3D/MEDIEVAL_3D_GAME_PACK/PREFABS/Rock_2.prefab",
            "Assets/ZNS3D/MEDIEVAL_3D_GAME_PACK/PREFABS/Rock_3.prefab",
            "Assets/Mountain Terrain rocks and tree/Prefab/rock_set_01.prefab",
            "Assets/Mountain Terrain rocks and tree/Prefab/rock_set_02.prefab",
            "Assets/Mountain Terrain rocks and tree/Prefab/rock_set_03.prefab",
            "Assets/Mountain Terrain rocks and tree/Prefab/rock_set_04.prefab"
        };

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        List<GameObject> result = new List<GameObject>();
        for (int i = 0; i < explicitPaths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(explicitPaths[i]);
            if (go == null) continue;

            // Ensure every rock prefab material uses URP/Lit with GPU Instancing (prevents black/pink rocks).
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < rends.Length; r++)
            {
                Material[] mats = rends[r].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;
                    if (urpLit != null && (mat.shader == null || !mat.shader.name.Contains("Universal Render Pipeline")))
                    {
                        Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : (mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null);
                        Texture bumpTex = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                        Color col = mat.HasProperty("_Color") ? mat.GetColor("_Color") : new Color(0.48f, 0.46f, 0.43f, 1f);
                        mat.shader = urpLit;
                        if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
                        if (bumpTex != null) mat.SetTexture("_BumpMap", bumpTex);
                        mat.SetColor("_BaseColor", col);
                        mat.SetFloat("_Smoothness", 0.12f);
                    }
                    mat.enableInstancing = true;
                    EditorUtility.SetDirty(mat);
                }
            }

            result.Add(go);
        }
        return result;
    }

    private static Transform FindOrCreateGroup(string name, Transform parent)
    {
        if (parent == null)
        {
            GameObject existing = GameObject.Find(name);
            return existing != null ? existing.transform : new GameObject(name).transform;
        }
        Transform found = parent.Find(name);
        if (found != null) return found;
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child.transform;
    }
}
