using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click idempotent setup tool ([MenuItem("Tools/Tech/Setup Expanded Tech Tree")]):
/// 1. Seeds/updates all 12 Age-tiered TechDefinitions in Assets/Data/Tech/:
///    - Age I (Keep Lv. 1): Logging Efficiency, Crop Rotation, Palisade Bracing
///    - Age II (Keep Lv. 2): Stone Masonry, Crossbows, Fletching, Reinforced Carts, Tailoring
///    - Age III (Keep Lv. 3): Heavy Forging, Deep Mining, Castellation, Guild Charters
/// 2. Registers all 12 in TechManager.allTechs.
/// 3. Applies Keep-level Age gates on major Age II/III buildings (Stone Wall, Tailor Tannery, Siege Workshop).
/// </summary>
public static class TechTreeExpansionSetupTool
{
    private const string TechDir = "Assets/Data/Tech";
    private const string BuildingsDir = "Assets/Data/Buildings";

    [MenuItem("Tools/Tech/Setup Expanded Tech Tree")]
    public static void SetupExpandedTechTree()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(TechDir)) AssetDatabase.CreateFolder("Assets/Data", "Tech");

        // --- Age I (Keep Lv. 1 — Campfire) ---
        TechDefinition logging = UpsertTech("Tech_LoggingEfficiency", "logging_efficiency", "Logging Efficiency",
            "Sharper axes increase woodcutting speed by +25%.", TechCategory.Economy, keepLvl: 1,
            w: 10, s: 0, i: 0, f: 4, g: 0, sec: 18f, woodBonus: 0.25f);

        TechDefinition cropRot = UpsertTech("Tech_CropRotation", "crop_rotation", "Crop Rotation",
            "Improved fields boost farming & food gathering speed by +25%.", TechCategory.Economy, keepLvl: 1,
            w: 8, s: 0, i: 0, f: 6, g: 0, sec: 18f, foodBonus: 0.25f);

        TechDefinition palisade = UpsertTech("Tech_PalisadeBracing", "palisade_bracing", "Palisade Bracing",
            "Reinforced timber stakes grant +25% HP to all walls, gates, and towers.", TechCategory.Defense, keepLvl: 1,
            w: 12, s: 4, i: 0, f: 0, g: 0, sec: 20f, wallHpBonus: 0.25f);

        // --- Age II (Keep Lv. 2 — Wooden Hall) ---
        TechDefinition masonry = UpsertTech("Tech_StoneMasonry", "stone_masonry", "Stone Masonry",
            "Unlocks Stone Walls & Lv. 2 fortified upgrades (+25% defense HP).", TechCategory.Defense, keepLvl: 2,
            w: 10, s: 14, i: 0, f: 0, g: 8, sec: 26f, wallHpBonus: 0.25f, unlocksBldg: "Stone Wall", prereqs: new[] { palisade });

        TechDefinition crossbows = UpsertTech("Tech_Crossbows", "crossbows", "Crossbows",
            "Unlocks armor-piercing Crossbows at the Blacksmith & Archery Range.", TechCategory.Military, keepLvl: 2,
            w: 12, s: 0, i: 10, f: 0, g: 10, sec: 28f, rangedBonus: 0.15f);

        TechDefinition fletching = UpsertTech("Tech_Fletching", "fletching", "Fletching",
            "Balanced shafts boost Archer & Crossbowman damage by +20%.", TechCategory.Military, keepLvl: 2,
            w: 12, s: 0, i: 6, f: 0, g: 8, sec: 24f, rangedBonus: 0.20f);

        TechDefinition carts = UpsertTech("Tech_ReinforcedCarts", "reinforced_carts", "Reinforced Carts",
            "Sturdier axles grant +3 carry capacity to every villager & hauler.", TechCategory.Civic, keepLvl: 2,
            w: 14, s: 4, i: 4, f: 0, g: 8, sec: 24f, carryBonus: 3, prereqs: new[] { logging });

        TechDefinition tailoring = UpsertTech("Tech_Tailoring", "tailoring", "Tailoring",
            "Unlocks Wool Clothing at Tailor Tannery (House Lv. 2+ upgrades, +Approval & Winter warmth).", TechCategory.Civic, keepLvl: 2,
            w: 10, s: 0, i: 0, f: 8, g: 8, sec: 22f, prereqs: new[] { cropRot });

        // --- Age III (Keep Lv. 3 — Stone Keep) ---
        TechDefinition heavyForging = UpsertTech("Tech_HeavyForging", "heavy_forging", "Heavy Forging",
            "Master metallurgy grants +25% Melee damage & stronger Mail/Siege craft.", TechCategory.Military, keepLvl: 3,
            w: 10, s: 0, i: 18, f: 0, g: 16, sec: 34f, meleeBonus: 0.25f, prereqs: new[] { crossbows });

        TechDefinition deepMining = UpsertTech("Tech_DeepMining", "deep_mining", "Deep Mining",
            "Timbered shafts boost Stone, Iron, and Gold mining speed by +35%.", TechCategory.Economy, keepLvl: 3,
            w: 16, s: 12, i: 10, f: 0, g: 14, sec: 32f, miningBonus: 0.35f, prereqs: new[] { masonry });

        TechDefinition castellation = UpsertTech("Tech_Castellation", "castellation", "Castellation",
            "Fortress engineering grants +40% HP to Stone Walls, Gates, and Watchtowers.", TechCategory.Defense, keepLvl: 3,
            w: 12, s: 22, i: 8, f: 0, g: 16, sec: 36f, wallHpBonus: 0.40f, prereqs: new[] { masonry });

        TechDefinition guildCharters = UpsertTech("Tech_GuildCharters", "guild_charters", "Guild Charters",
            "Royal trade privileges boost monthly house taxes & merchant trade yields by +20%.", TechCategory.Civic, keepLvl: 3,
            w: 8, s: 8, i: 0, f: 10, g: 20, sec: 32f, tradeTaxBonus: 0.20f, prereqs: new[] { tailoring, carts });

        List<TechDefinition> ordered = new List<TechDefinition>
        {
            logging, cropRot, palisade,
            masonry, crossbows, fletching, carts, tailoring,
            heavyForging, deepMining, castellation, guildCharters
        };

        // Register all 12 in TechManager in the active scene.
        TechManager techMgr = Object.FindAnyObjectByType<TechManager>();
        if (techMgr != null)
        {
            techMgr.allTechs = ordered;
            EditorUtility.SetDirty(techMgr);
        }

        // Apply Keep-level Age gates on major Age II / Age III structures.
        SetBuildingKeepGate("StoneWall", 2);
        SetBuildingKeepGate("TailorTannery", 2);
        SetBuildingKeepGate("SiegeWorkshop", 3);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[TechTreeExpansionSetupTool] Seeded & registered {ordered.Count} Age-tiered technologies (Age I: 3, Age II: 5, Age III: 4) and gated StoneWall/TailorTannery (Keep Lv.2) & SiegeWorkshop (Keep Lv.3).");
    }

    private static TechDefinition UpsertTech(
        string assetFileName,
        string techId,
        string displayName,
        string desc,
        TechCategory category,
        int keepLvl,
        int w, int s, int i, int f, int g,
        float sec,
        float woodBonus = 0f,
        float miningBonus = 0f,
        float foodBonus = 0f,
        int carryBonus = 0,
        float meleeBonus = 0f,
        float rangedBonus = 0f,
        float wallHpBonus = 0f,
        float tradeTaxBonus = 0f,
        string unlocksBldg = "",
        TechDefinition[] prereqs = null)
    {
        string path = $"{TechDir}/{assetFileName}.asset";
        TechDefinition td = AssetDatabase.LoadAssetAtPath<TechDefinition>(path);
        if (td == null)
        {
            td = ScriptableObject.CreateInstance<TechDefinition>();
            AssetDatabase.CreateAsset(td, path);
        }

        td.techId = techId;
        td.displayName = displayName;
        td.description = desc;
        td.category = category;
        td.requiredKeepLevel = keepLvl;
        td.woodCost = w;
        td.stoneCost = s;
        td.ironCost = i;
        td.foodCost = f;
        td.goldCost = g;
        td.researchSeconds = sec;
        td.woodGatherSpeedBonus = woodBonus;
        td.miningGatherSpeedBonus = miningBonus;
        td.foodGatherSpeedBonus = foodBonus;
        td.carryCapacityBonus = carryBonus;
        td.meleeDamageBonus = meleeBonus;
        td.rangedDamageBonus = rangedBonus;
        td.wallHpBonus = wallHpBonus;
        td.tradeAndTaxBonus = tradeTaxBonus;
        td.unlocksBuildingId = unlocksBldg ?? string.Empty;
        td.prerequisites = prereqs ?? new TechDefinition[0];

        EditorUtility.SetDirty(td);
        return td;
    }

    private static void SetBuildingKeepGate(string assetName, int requiredKeepLevel)
    {
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>($"{BuildingsDir}/{assetName}.asset");
        if (def != null)
        {
            def.requiredKeepLevel = requiredKeepLevel;
            EditorUtility.SetDirty(def);
        }
    }
}
