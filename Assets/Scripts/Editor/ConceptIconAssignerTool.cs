#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Copies 2D concept art images from BuildingReferences/Processed (and BuildingReferences/)
/// into Assets/Textures/BuildingIcons/, configures them as crisp 256px UI textures,
/// and assigns them to matching BuildingDefinition.icon fields for the Build Menu.
/// </summary>
public static class ConceptIconAssignerTool
{
    private const string OutputDir = "Assets/Textures/BuildingIcons";

    private static readonly Dictionary<string, string> ConceptToDefinition = new Dictionary<string, string>
    {
        { "keep_lv1",          "VillageCamp" },
        { "well",              "Well" },
        { "blacksmith",        "Blacksmith" },
        { "house_lv1",         "House" },
        { "storage_house_lv1", "StorageHouse" },
        { "granary",           "Granary" },
        { "tavern",            "Tavern" },
        { "trading_post",      "TradingPost" },
        { "research_hall",     "ResearchHall" },
        { "woodcutter",        "Woodcutter" },
        { "forester_lodge",    "ForesterLodge" },
        { "foresters_lodge",   "ForesterLodge" },
        { "sawpit",            "Sawpit" },
        { "mining_camp",       "StoneCamp" },
        { "stone_camp",        "StoneCamp" },
        { "stonecutter",       "Stonecutter" },
        { "mining_pit",        "MiningPit" },
        { "ore_smelter",       "Smelter" },
        { "smelter",           "Smelter" },
        { "shieldmaker",       "Shieldmaker" },
        { "armorer",           "Armorer" },
        { "tailor_tannery",    "TailorTannery" },
        { "bakery_mill",       "BakeryMill" },
        { "farm_field",        "FarmField" },
        { "fisherman_hut",     "FishermanHut" },
        { "fishermans_hut",    "FishermanHut" },
        { "livestock_pasture", "LivestockPasture" },
        { "barracks",          "Barracks" },
        { "archery_range",     "ArcheryRange" },
        { "stable",            "Stable" },
        { "siege_workshop",    "SiegeWorkshop" },
        { "palisade_wall",     "PalisadeWall" },
        { "stone_wall",        "StoneWall" },
        { "wooden_gate",       "WoodenGate" },
        { "watchtower",        "Watchtower" },
        { "watchtower_lv1",    "Watchtower" },
        { "watchtower_lv2",    "StoneCorner90" },
        { "wooden_bridge",     "WoodenBridge" }
    };

    // Fallback icon reuse for variant definitions that share visual art until dedicated art lands.
    private static readonly Dictionary<string, string> FallbackIconFromDef = new Dictionary<string, string>
    {
        { "PalisadeCorner90", "Watchtower" },
        { "PalisadeCorner45", "Watchtower" },
        { "StoneCorner45",    "StoneCorner90" },
        { "StoneBridge",      "WoodenBridge" },
        { "WeaverWorkshop",   "TailorTannery" }
    };

    [MenuItem("Tools/UI/Apply 2D Concept Icons To Build Menu")]
    public static void ApplyConceptIcons()
    {
        EnsureFolder("Assets/Textures");
        EnsureFolder(OutputDir);

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string[] sourceDirs =
        {
            Path.Combine(projectRoot, "BuildingReferences", "Processed"),
            Path.Combine(projectRoot, "BuildingReferences")
        };

        int copied = 0;
        int assigned = 0;

        for (int d = 0; d < sourceDirs.Length; d++)
        {
            if (!Directory.Exists(sourceDirs[d])) continue;
            string[] files = Directory.GetFiles(sourceDirs[d]);
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".jpeg" && ext != ".png") continue;

                string stem = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                if (!ConceptToDefinition.TryGetValue(stem, out string defName)) continue;

                string destRel = $"{OutputDir}/Icon_{defName}{ext}";
                string destAbs = Path.Combine(projectRoot, destRel.Replace('/', Path.DirectorySeparatorChar));
                File.Copy(file, destAbs, overwrite: true);
                copied++;
            }
        }

        AssetDatabase.Refresh();

        foreach (var kvp in ConceptToDefinition)
        {
            string defName = kvp.Value;
            string defPath = $"Assets/Data/Buildings/{defName}.asset";
            BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(defPath);
            if (def == null) continue;

            string iconPath = File.Exists(Path.Combine(projectRoot, $"{OutputDir}/Icon_{defName}.jpg"))
                ? $"{OutputDir}/Icon_{defName}.jpg"
                : $"{OutputDir}/Icon_{defName}.png";

            TextureImporter imp = AssetImporter.GetAtPath(iconPath) as TextureImporter;
            if (imp == null) continue;

            imp.textureType = TextureImporterType.Default;
            imp.maxTextureSize = 256;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath);
            if (tex != null)
            {
                def.icon = tex;
                EditorUtility.SetDirty(def);
                assigned++;
            }
        }

        foreach (var kvp in FallbackIconFromDef)
        {
            BuildingDefinition targetDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>($"Assets/Data/Buildings/{kvp.Key}.asset");
            BuildingDefinition sourceDef = AssetDatabase.LoadAssetAtPath<BuildingDefinition>($"Assets/Data/Buildings/{kvp.Value}.asset");
            if (targetDef != null && sourceDef != null && sourceDef.icon != null)
            {
                targetDef.icon = sourceDef.icon;
                EditorUtility.SetDirty(targetDef);
                assigned++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[ConceptIconAssignerTool] Copied {copied} concept image(s) and assigned {assigned} Build Menu icon(s) (256px crisp UI).");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
#endif
