using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Swaps primitive placeholder meshes on our buildable prefabs with the URP medieval models
/// from Free Medieval Village Pack Vol.1 (MyDreamGameStudio), preserving all root gameplay
/// components (BoxCollider, NavMeshObstacle, EntityLevel, LandmarkInfo, StorageNode,
/// HouseBuilding, MilitaryTrainingBuilding, ResearchHallBuilding, BlacksmithProduction,
/// SaveableEntity) and non-visual functional child spots/lights.
/// </summary>
public static class BuildingAssetSwapper
{
    private const string PackPrefabsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Prefabs/URP";
    private const string PackMaterialsRoot = "Assets/MyDreamGameStudio/Medieval Village Pack Vol.1/Materials/URP";

    private struct PropPlacement
    {
        public string prefabFile;
        public Vector3 normalizedOffset; // x,z as fraction of footprint half-extent; y=0 grounded
        public float yawDegrees;
        public float targetHeight;

        public PropPlacement(string prefabFile, float nx, float nz, float yawDegrees, float targetHeight)
        {
            this.prefabFile = prefabFile;
            this.normalizedOffset = new Vector3(nx, 0f, nz);
            this.yawDegrees = yawDegrees;
            this.targetHeight = targetHeight;
        }
    }

    private struct BuildingSwapSpec
    {
        public string targetPrefabPath;
        public string definitionPath;
        public string sourceModelFile;
        public float yawDegrees;
        public float footprintFillRatio;
        public PropPlacement[] props;
    }

    [MenuItem("Tools/MedievalSimulator/Swap Building Assets (Medieval Village Pack)")]
    public static void SwapAllBuildingAssets()
    {
        EnableInstancingOnPackMaterials();

        BuildingSwapSpec[] specs =
        {
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/House.prefab",
                definitionPath = "Assets/Data/Buildings/House.asset",
                sourceModelFile = "House_1_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.94f,
                props = new[]
                {
                    new PropPlacement("Wooden_Barrel_URP.prefab", 0.78f, 0.72f, 20f, 0.78f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/Blacksmith.prefab",
                definitionPath = "Assets/Data/Buildings/Blacksmith.asset",
                sourceModelFile = "Blacksmith_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.92f,
                props = new[]
                {
                    new PropPlacement("Anvil_URP.prefab", 0.15f, 0.86f, 0f, 0.78f),
                    new PropPlacement("Weapon_Stand_URP.prefab", 0.78f, 0.78f, -25f, 1.15f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/Stable.prefab",
                definitionPath = "Assets/Data/Buildings/Stable.asset",
                sourceModelFile = "Animal_Shed_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.94f,
                props = new[]
                {
                    new PropPlacement("Wooden_Barrel_URP.prefab", -0.82f, 0.75f, 15f, 0.78f),
                    new PropPlacement("Wooden_Bucket_URP.prefab", -0.60f, 0.82f, 0f, 0.45f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/Granary.prefab",
                definitionPath = "Assets/Data/Buildings/Granary.asset",
                sourceModelFile = "WindMill_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.92f,
                props = new[]
                {
                    new PropPlacement("Wooden_Barrel_URP.prefab", 0.76f, 0.72f, 0f, 0.75f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/ResearchHall.prefab",
                definitionPath = "Assets/Data/Buildings/ResearchHall.asset",
                sourceModelFile = "Tavern_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.94f,
                props = new[]
                {
                    new PropPlacement("Wooden_Table_URP.prefab", 0.78f, 0.76f, 10f, 0.82f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/Barracks.prefab",
                definitionPath = "Assets/Data/Buildings/Barracks.asset",
                sourceModelFile = "House_8_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.94f,
                props = new[]
                {
                    new PropPlacement("Weapon_Stand_URP.prefab", 0.78f, 0.78f, -15f, 1.20f),
                    new PropPlacement("Shield_URP.prefab", -0.74f, 0.82f, 15f, 0.85f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/ArcheryRange.prefab",
                definitionPath = "Assets/Data/Buildings/ArcheryRange.asset",
                sourceModelFile = "House_5_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.90f,
                props = new[]
                {
                    new PropPlacement("Weapon_Stand_URP.prefab", -0.78f, 0.76f, 20f, 1.15f),
                    new PropPlacement("Wooden_Barrel_URP.prefab", 0.78f, 0.76f, 0f, 0.78f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/Woodcutter.prefab",
                definitionPath = "Assets/Data/Buildings/Woodcutter.asset",
                sourceModelFile = "House_3_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.90f,
                props = new[]
                {
                    new PropPlacement("Stump_A_URP.prefab", 0.78f, 0.76f, 30f, 0.62f),
                    new PropPlacement("Wooden_Cart_URP.prefab", -0.82f, 0.65f, 25f, 0.95f)
                }
            },
            new BuildingSwapSpec
            {
                targetPrefabPath = "Assets/Prefabs/Buildings/StoneCamp.prefab",
                definitionPath = "Assets/Data/Buildings/StoneCamp.asset",
                sourceModelFile = "House_7_URP.prefab",
                yawDegrees = 0f,
                footprintFillRatio = 0.90f,
                props = new[]
                {
                    new PropPlacement("Wooden_Cart_URP.prefab", 0.80f, 0.70f, -20f, 0.95f),
                    new PropPlacement("Wooden_Tub_URP.prefab", -0.74f, 0.78f, 0f, 0.55f)
                }
            }
        };

        int swappedCount = 0;
        for (int i = 0; i < specs.Length; i++)
        {
            if (SwapSingleBuildingPrefab(specs[i]))
            {
                swappedCount++;
            }
        }

        // Regenerate crisp 3D Build Menu thumbnails so the UI reflects the new medieval buildings.
        BuildingIconGenerator.GenerateAllBuildingIcons();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[BuildingAssetSwapper] Swapped {swappedCount}/{specs.Length} building prefabs to Medieval Village Pack Vol.1 URP models and regenerated Build Menu 3D icons.");
    }

    private static bool SwapSingleBuildingPrefab(BuildingSwapSpec spec)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(spec.targetPrefabPath) == null)
        {
            Debug.LogWarning($"[BuildingAssetSwapper] Target prefab not found: {spec.targetPrefabPath}");
            return false;
        }

        string sourcePath = $"{PackPrefabsRoot}/{spec.sourceModelFile}";
        GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
        if (sourcePrefab == null)
        {
            Debug.LogWarning($"[BuildingAssetSwapper] Source URP model not found: {sourcePath}");
            return false;
        }

        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(spec.definitionPath);
        Vector3 footprint = def != null ? def.footprintSize : new Vector3(4.2f, 3.5f, 4.0f);

        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(spec.targetPrefabPath))
        {
            GameObject root = scope.prefabContentsRoot;

            // Remove old visual children while preserving non-visual gameplay markers (spots, lights, anchors).
            List<GameObject> toRemove = new List<GameObject>();
            for (int c = 0; c < root.transform.childCount; c++)
            {
                Transform child = root.transform.GetChild(c);
                if (IsFunctionalMarkerChild(child))
                {
                    continue;
                }

                if (child.name == "BuildingVisual" || child.GetComponentInChildren<Renderer>(true) != null)
                {
                    toRemove.Add(child.gameObject);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                Object.DestroyImmediate(toRemove[i]);
            }

            // Create clean BuildingVisual container grounded at local (0, 0, 0).
            GameObject visualContainer = new GameObject("BuildingVisual");
            visualContainer.transform.SetParent(root.transform, false);
            visualContainer.transform.localPosition = Vector3.zero;
            visualContainer.transform.localRotation = Quaternion.identity;
            visualContainer.transform.localScale = Vector3.one;

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab, visualContainer.transform);
            if (PrefabUtility.IsPartOfAnyPrefab(model))
            {
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, spec.yawDegrees, 0f);
            model.transform.localScale = Vector3.one;

            StripChildCollidersAndRigging(model);

            // Fit model uniformly into footprint X/Z and ground bounds.min.y at local Y = 0.
            float visualHeight = FitAndGroundModel(model, footprint, spec.footprintFillRatio);

            // Add optional accent props neatly around the front/side within the footprint.
            if (spec.props != null)
            {
                for (int p = 0; p < spec.props.Length; p++)
                {
                    AttachAccentProp(visualContainer.transform, spec.props[p], footprint);
                }
            }

            // Keep root BoxCollider height synced with the new medieval roof height for crisp clicking.
            BoxCollider boxCol = root.GetComponent<BoxCollider>();
            if (boxCol != null && visualHeight > 0.5f)
            {
                float colH = Mathf.Clamp(visualHeight, 2.2f, 8.0f);
                boxCol.center = new Vector3(boxCol.center.x, colH * 0.5f, boxCol.center.z);
                boxCol.size = new Vector3(
                    Mathf.Max(boxCol.size.x, footprint.x * 0.92f),
                    colH,
                    Mathf.Max(boxCol.size.z, footprint.z * 0.92f));
            }
        }

        return true;
    }

    private static bool IsFunctionalMarkerChild(Transform child)
    {
        if (child == null) return false;
        string n = child.name;
        if (n.StartsWith("TrainingSpot") ||
            n.StartsWith("SmithSpot") ||
            n.StartsWith("ScholarSpot") ||
            n.StartsWith("Anchor") ||
            n.Contains("Light"))
        {
            return true;
        }

        // Preserve any non-renderer utility child (e.g. lights, spawn points).
        return child.GetComponentInChildren<Renderer>(true) == null && child.name != "BuildingVisual";
    }

    private static float FitAndGroundModel(GameObject model, Vector3 footprint, float fillRatio)
    {
        Bounds rawBounds = ComputeLocalRendererBounds(model.transform.parent, model);
        float rawX = Mathf.Max(0.1f, rawBounds.size.x);
        float rawZ = Mathf.Max(0.1f, rawBounds.size.z);

        // If rotating 90 degrees matches the footprint aspect ratio significantly better, auto-rotate.
        float targetX = footprint.x * fillRatio;
        float targetZ = footprint.z * fillRatio;
        float scaleNoRot = Mathf.Min(targetX / rawX, targetZ / rawZ);
        float scaleRot90 = Mathf.Min(targetX / rawZ, targetZ / rawX);
        if (scaleRot90 > scaleNoRot * 1.15f)
        {
            model.transform.localRotation *= Quaternion.Euler(0f, 90f, 0f);
            rawBounds = ComputeLocalRendererBounds(model.transform.parent, model);
            rawX = Mathf.Max(0.1f, rawBounds.size.x);
            rawZ = Mathf.Max(0.1f, rawBounds.size.z);
        }

        float uniformScale = Mathf.Min(targetX / rawX, targetZ / rawZ);
        model.transform.localScale = Vector3.one * uniformScale;

        Bounds scaledBounds = ComputeLocalRendererBounds(model.transform.parent, model);
        Vector3 shift = new Vector3(-scaledBounds.center.x, -scaledBounds.min.y, -scaledBounds.center.z);
        model.transform.localPosition += shift;

        return scaledBounds.size.y;
    }

    private static void AttachAccentProp(Transform parent, PropPlacement prop, Vector3 footprint)
    {
        string propPath = $"{PackPrefabsRoot}/{prop.prefabFile}";
        GameObject propPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(propPath);
        if (propPrefab == null) return;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(propPrefab, parent);
        if (PrefabUtility.IsPartOfAnyPrefab(inst))
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }

        inst.name = prop.prefabFile.Replace("_URP.prefab", "");
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.Euler(0f, prop.yawDegrees, 0f);
        inst.transform.localScale = Vector3.one;

        StripChildCollidersAndRigging(inst);

        Bounds b = ComputeLocalRendererBounds(parent, inst);
        float rawH = Mathf.Max(0.05f, b.size.y);
        float scale = prop.targetHeight / rawH;
        inst.transform.localScale = Vector3.one * scale;

        Bounds sb = ComputeLocalRendererBounds(parent, inst);
        float px = prop.normalizedOffset.x * (footprint.x * 0.5f);
        float pz = prop.normalizedOffset.z * (footprint.z * 0.5f);
        inst.transform.localPosition = new Vector3(px - sb.center.x, -sb.min.y, pz - sb.center.z);
    }

    private static void StripChildCollidersAndRigging(GameObject go)
    {
        foreach (Collider col in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(col);
        }

        foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true))
        {
            Object.DestroyImmediate(rb);
        }

        foreach (Animator anim in go.GetComponentsInChildren<Animator>(true))
        {
            Object.DestroyImmediate(anim);
        }
    }

    private static Bounds ComputeLocalRendererBounds(Transform referenceSpace, GameObject target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        bool hasAny = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.one);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;

            Bounds wb = r.bounds;
            Vector3 min = wb.min;
            Vector3 max = wb.max;

            // Transform all 8 corners into referenceSpace so rotation/scale are exact.
            for (int cx = 0; cx < 2; cx++)
            {
                for (int cy = 0; cy < 2; cy++)
                {
                    for (int cz = 0; cz < 2; cz++)
                    {
                        Vector3 corner = new Vector3(cx == 0 ? min.x : max.x, cy == 0 ? min.y : max.y, cz == 0 ? min.z : max.z);
                        Vector3 localPt = referenceSpace != null ? referenceSpace.InverseTransformPoint(corner) : corner;
                        if (!hasAny)
                        {
                            result = new Bounds(localPt, Vector3.zero);
                            hasAny = true;
                        }
                        else
                        {
                            result.Encapsulate(localPt);
                        }
                    }
                }
            }
        }

        return result;
    }

    private static void EnableInstancingOnPackMaterials()
    {
        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { PackMaterialsRoot });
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
