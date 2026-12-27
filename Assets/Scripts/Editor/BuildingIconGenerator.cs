using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Renders crisp 128x128 3D angled thumbnail PNG icons for every BuildingDefinition prefab
/// in Assets/Data/Buildings/ and populates clean medieval tooltip descriptions.
/// </summary>
public static class BuildingIconGenerator
{
    private const string BuildingsDataFolder = "Assets/Data/Buildings";
    private const string IconsFolder = "Assets/Data/Buildings/Icons";
    private const int IconResolution = 128;

    private static readonly Dictionary<string, string> BuildingDescriptions = new Dictionary<string, string>
    {
        { "House", "Cozy peasant cottage that houses villagers and enables monthly immigration." },
        { "Woodcutter", "Timber shed near the forest acting as a local Wood drop-off buffer." },
        { "Stone Camp", "Quarry camp near rocky outcrops acting as a local Stone drop-off buffer." },
        { "Granary", "Elevated timber storehouse protecting village Food reserves." },
        { "Barracks", "Training yard where villagers drill Melee Combat to become Infantry." },
        { "Archery Range", "Target range where villagers practice Archery to become ranged Archers." },
        { "Stable", "Paddock and shelter where villagers master Riding to become swift Cavalry." },
        { "Palisade Wall", "Sturdy timber fortification that snaps end-to-end to wall off approaches." },
        { "Wooden Gate", "Snapping double-door fortification that opens for villagers and blocks raiders." },
        { "Watchtower", "Elevated defensive tower overlooking walls, gates, and river crossings." },
        { "Wooden Bridge", "Timber-and-stone bridge spanning the river to create a defensible choke point." }
    };

    [MenuItem("Tools/MedievalSimulator/Generate Building Menu Icons")]
    public static void GenerateAllBuildingIcons()
    {
        EnsureFolder(IconsFolder);

        string[] guids = AssetDatabase.FindAssets("t:BuildingDefinition", new[] { BuildingsDataFolder });
        int generated = 0;

        // Render thumbnails in a clean isolated position far above the terrain.
        Vector3 stageOrigin = new Vector3(0f, 400f, 0f);
        GameObject camGo = new GameObject("__IconRenderCam");
        GameObject lightGo = new GameObject("__IconRenderLight");

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.14f, 0.12f, 0.09f, 1f);
            cam.fieldOfView = 32f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            cam.allowHDR = false;

            Light keyLight = lightGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.intensity = 1.4f;
            keyLight.color = new Color(1.0f, 0.95f, 0.86f);
            lightGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            RenderTexture rt = new RenderTexture(IconResolution, IconResolution, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;

            for (int i = 0; i < guids.Length; i++)
            {
                string defPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(defPath);
                if (def == null || def.prefab == null)
                {
                    continue;
                }

                // Populate clean tooltip description if empty.
                if (string.IsNullOrEmpty(def.description) && BuildingDescriptions.TryGetValue(def.buildingName, out string desc))
                {
                    def.description = desc;
                }

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(def.prefab);
                try
                {
                    instance.transform.position = stageOrigin;
                    instance.transform.rotation = Quaternion.Euler(0f, 25f, 0f);

                    Bounds bounds = ComputeRendererBounds(instance);
                    float radius = Mathf.Max(1.0f, bounds.extents.magnitude);
                    float dist = (radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * 0.96f;

                    Vector3 viewDir = new Vector3(0.68f, 0.52f, -0.78f).normalized;
                    cam.transform.position = bounds.center + viewDir * dist;
                    cam.transform.LookAt(bounds.center);

                    cam.Render();

                    RenderTexture prevActive = RenderTexture.active;
                    RenderTexture.active = rt;
                    Texture2D tex = new Texture2D(IconResolution, IconResolution, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, IconResolution, IconResolution), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prevActive;

                    string safeName = def.buildingName.Replace(" ", "");
                    string pngAssetPath = $"{IconsFolder}/Icon_{safeName}.png";
                    string fullDiskPath = Path.GetFullPath(pngAssetPath);
                    File.WriteAllBytes(fullDiskPath, tex.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tex);

                    AssetDatabase.ImportAsset(pngAssetPath, ImportAssetOptions.ForceUpdate);
                    TextureImporter importer = AssetImporter.GetAtPath(pngAssetPath) as TextureImporter;
                    if (importer != null)
                    {
                        importer.textureType = TextureImporterType.GUI;
                        importer.mipmapEnabled = false;
                        importer.maxTextureSize = 256;
                        importer.SaveAndReimport();
                    }

                    def.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(pngAssetPath);
                    EditorUtility.SetDirty(def);
                    generated++;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }

            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(lightGo);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[BuildingIconGenerator] Generated {generated} 3D building thumbnail icon(s) and updated BuildingDefinitions.");
    }

    private static Bounds ComputeRendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool has = false;
        Bounds b = new Bounds(root.transform.position, Vector3.one);

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            if (!has) { b = renderers[i].bounds; has = true; }
            else { b.Encapsulate(renderers[i].bounds); }
        }

        return b;
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;
        string parent = Path.GetDirectoryName(folderPath)?.Replace("\\", "/");
        string name = Path.GetFileName(folderPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, name);
    }
}
