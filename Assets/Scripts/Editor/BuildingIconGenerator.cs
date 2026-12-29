using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Generates crisp 128x128 medieval heraldic emblem icons for every BuildingDefinition
/// in Assets/Data/Buildings/ with burnished gold/iron borders, category-tinted crests,
/// and anti-aliased custom silhouettes (guaranteed zero blank thumbnails).
/// </summary>
public static class BuildingIconGenerator
{
    private const string BuildingsDataFolder = "Assets/Data/Buildings";
    private const string IconsFolder = "Assets/Data/Buildings/Icons";
    private const int Size = 128;

    private static readonly Dictionary<string, string> BuildingDescriptions = new Dictionary<string, string>
    {
        { "House", "Cozy peasant cottage that houses villagers and enables immigration." },
        { "Woodcutter", "Timber camp near the forest dispatching woodcutters to fell trees." },
        { "Stone Camp", "Quarry camp near rocky outcrops acting as a local Stone drop-off buffer." },
        { "Granary", "Elevated timber storehouse protecting village Food reserves." },
        { "Barracks", "Training yard where villagers drill Melee Combat to become Swordsmen or Spearmen." },
        { "Archery Range", "Target range where villagers practice Archery to become Archers or Crossbowmen." },
        { "Stable", "Paddock and shelter where trained soldiers mount warhorses for swift Cavalry." },
        { "Palisade Wall", "Sturdy timber fortification that snaps end-to-end to wall off approaches." },
        { "Wooden Gate", "Snapping double-door fortification that opens for villagers and blocks raiders." },
        { "Watchtower", "Elevated defensive tower garrisoning archers with high-ground range." },
        { "Wooden Bridge", "Timber-and-stone bridge spanning the river to create a defensible choke point." }
    };

    [MenuItem("Tools/MedievalSimulator/Generate Building Menu Icons")]
    public static void GenerateAllBuildingIcons()
    {
        EnsureFolder(IconsFolder);

        string[] guids = AssetDatabase.FindAssets("t:BuildingDefinition", new[] { BuildingsDataFolder });
        int generated = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string defPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(defPath);
            if (def == null) continue;

            if (string.IsNullOrEmpty(def.description) && BuildingDescriptions.TryGetValue(def.buildingName, out string desc))
            {
                def.description = desc;
            }

            Texture2D tex = RenderMedievalIcon(def);
            string safeName = def.buildingName.Replace(" ", "").Replace("'", "");
            string pngAssetPath = $"{IconsFolder}/Icon_{safeName}.png";
            File.WriteAllBytes(Path.GetFullPath(pngAssetPath), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(pngAssetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(pngAssetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.GUI;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 256;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }

            def.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(pngAssetPath);
            EditorUtility.SetDirty(def);
            generated++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[BuildingIconGenerator] Generated {generated} medieval heraldic building icon(s) and updated BuildingDefinitions.");
    }

    private static Texture2D RenderMedievalIcon(BuildingDefinition def)
    {
        Color[] buf = new Color[Size * Size];
        BuildBarHUD.MenuTab tab = BuildBarHUD.MapBuildingToTab(def);
        GetTabPalette(tab, out Color bgCenter, out Color bgEdge, out Color trimGold);

        // 1. Heraldic parchment/oak medallion backdrop + burnished iron & gold frame + corner rivets.
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float nx = (x - Size * 0.5f) / (Size * 0.5f);
                float ny = (y - Size * 0.5f) / (Size * 0.5f);
                float rad = Mathf.Sqrt(nx * nx + ny * ny);

                // Subtle aged parchment grain
                float grain = Mathf.PerlinNoise(x * 0.14f + 3.1f, y * 0.14f + 7.7f) * 0.08f - 0.04f;
                float topGlow = Mathf.Clamp01((ny + 0.6f) * 0.5f) * 0.09f;

                Color c = Color.Lerp(bgCenter, bgEdge, Mathf.Clamp01(rad * 0.95f));
                c.r = Mathf.Clamp01(c.r + grain + topGlow);
                c.g = Mathf.Clamp01(c.g + grain + topGlow * 0.85f);
                c.b = Mathf.Clamp01(c.b + grain * 0.8f + topGlow * 0.6f);
                c.a = 1f;

                // Subtle inner circular crest halo
                float ringDist = Mathf.Abs(rad - 0.72f);
                if (ringDist < 0.028f)
                {
                    float t = 1f - ringDist / 0.028f;
                    c = Color.Lerp(c, trimGold * 0.65f, t * 0.35f);
                }

                // Frame borders (dark iron outer, burnished gold inner)
                int edge = Mathf.Min(Mathf.Min(x, Size - 1 - x), Mathf.Min(y, Size - 1 - y));
                if (edge < 3)
                {
                    c = new Color(0.11f, 0.09f, 0.07f, 1f);
                }
                else if (edge < 6)
                {
                    float bevel = (y > x) ? 1.12f : 0.82f;
                    c = new Color(
                        Mathf.Clamp01(trimGold.r * bevel),
                        Mathf.Clamp01(trimGold.g * bevel),
                        Mathf.Clamp01(trimGold.b * bevel),
                        1f);
                }
                else if (edge == 6)
                {
                    c = new Color(0.16f, 0.12f, 0.08f, 1f);
                }

                buf[y * Size + x] = c;
            }
        }

        // 4 corner bronze rivets
        Color rivetCol = new Color(0.86f, 0.72f, 0.38f, 1f);
        DrawCircle(buf, 11f, 11f, 3.0f, rivetCol);
        DrawCircle(buf, Size - 12f, 11f, 3.0f, rivetCol);
        DrawCircle(buf, 11f, Size - 12f, 3.0f, rivetCol);
        DrawCircle(buf, Size - 12f, Size - 12f, 3.0f, rivetCol);

        // 2. Custom medieval emblem based on building name
        string n = (def.buildingName ?? string.Empty).ToLowerInvariant();
        if (n.Contains("blacksmith")) DrawEmblemBlacksmith(buf);
        else if (n.Contains("armorer") || n.Contains("armory")) DrawEmblemArmorer(buf);
        else if (n.Contains("shieldmaker") || n.Contains("joiner")) DrawEmblemShieldmaker(buf);
        else if (n.Contains("smelter")) DrawEmblemSmelter(buf);
        else if (n.Contains("sawpit")) DrawEmblemSawpit(buf);
        else if (n.Contains("stonecutter")) DrawEmblemStonecutter(buf);
        else if (n.Contains("tailor") || n.Contains("tannery")) DrawEmblemTailor(buf);
        else if (n.Contains("barracks")) DrawEmblemBarracks(buf);
        else if (n.Contains("archery")) DrawEmblemArchery(buf);
        else if (n.Contains("stable")) DrawEmblemStable(buf);
        else if (n.Contains("siege")) DrawEmblemSiege(buf);
        else if (n.Contains("watchtower") || n.Contains("tower")) DrawEmblemTower(buf);
        else if (n.Contains("gate")) DrawEmblemGate(buf);
        else if (n.Contains("stone wall")) DrawEmblemStoneWall(buf);
        else if (n.Contains("palisade") || n.Contains("wall")) DrawEmblemPalisade(buf);
        else if (n.Contains("bridge")) DrawEmblemBridge(buf);
        else if (n.Contains("trading") || n.Contains("market")) DrawEmblemTradingPost(buf);
        else if (n.Contains("research")) DrawEmblemResearchHall(buf);
        else if (n.Contains("tavern")) DrawEmblemTavern(buf);
        else if (n.Contains("storage") || n.Contains("storehouse")) DrawEmblemStorage(buf);
        else if (n.Contains("granary") || n.Contains("bakery") || n.Contains("mill")) DrawEmblemMill(buf);
        else if (n.Contains("farm")) DrawEmblemFarm(buf);
        else if (n.Contains("pasture") || n.Contains("livestock")) DrawEmblemPasture(buf);
        else if (n.Contains("fisher")) DrawEmblemFisherman(buf);
        else if (n.Contains("forester") || n.Contains("sapling")) DrawEmblemSapling(buf);
        else if (n.Contains("woodcutter")) DrawEmblemWoodcutter(buf);
        else if (n.Contains("mining") || n.Contains("mine") || n.Contains("stone camp")) DrawEmblemMine(buf);
        else DrawEmblemHouse(buf);

        Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.SetPixels(buf);
        tex.Apply();
        return tex;
    }

    private static void GetTabPalette(BuildBarHUD.MenuTab tab, out Color center, out Color edge, out Color gold)
    {
        gold = new Color(0.76f, 0.59f, 0.28f, 1f);
        switch (tab)
        {
            case BuildBarHUD.MenuTab.Industry:
                center = new Color(0.32f, 0.19f, 0.12f, 1f);
                edge   = new Color(0.13f, 0.08f, 0.05f, 1f);
                break;
            case BuildBarHUD.MenuTab.Military:
                center = new Color(0.38f, 0.13f, 0.12f, 1f);
                edge   = new Color(0.16f, 0.05f, 0.05f, 1f);
                break;
            case BuildBarHUD.MenuTab.Defense:
                center = new Color(0.18f, 0.25f, 0.34f, 1f);
                edge   = new Color(0.08f, 0.11f, 0.16f, 1f);
                break;
            case BuildBarHUD.MenuTab.HousingCivic:
                center = new Color(0.36f, 0.28f, 0.16f, 1f);
                edge   = new Color(0.16f, 0.12f, 0.07f, 1f);
                break;
            default: // Harvesting & Food/Store
                center = new Color(0.18f, 0.29f, 0.15f, 1f);
                edge   = new Color(0.08f, 0.14f, 0.07f, 1f);
                break;
        }
    }

    // ==================== MEDIEVAL EMBLEMS ====================

    private static readonly Color SteelLight = new Color(0.84f, 0.87f, 0.92f, 1f);
    private static readonly Color SteelMid   = new Color(0.56f, 0.60f, 0.66f, 1f);
    private static readonly Color SteelDark  = new Color(0.30f, 0.33f, 0.38f, 1f);
    private static readonly Color GoldBright = new Color(0.96f, 0.80f, 0.32f, 1f);
    private static readonly Color GoldDark   = new Color(0.66f, 0.48f, 0.16f, 1f);
    private static readonly Color WoodLight  = new Color(0.76f, 0.54f, 0.30f, 1f);
    private static readonly Color WoodDark   = new Color(0.45f, 0.28f, 0.14f, 1f);
    private static readonly Color EmberGlow  = new Color(1.00f, 0.56f, 0.16f, 1f);
    private static readonly Color RoofRed    = new Color(0.76f, 0.27f, 0.18f, 1f);
    private static readonly Color Parchment  = new Color(0.92f, 0.85f, 0.68f, 1f);
    private static readonly Color LeafGreen  = new Color(0.38f, 0.72f, 0.30f, 1f);
    private static readonly Color LeafDark   = new Color(0.20f, 0.46f, 0.18f, 1f);
    private static readonly Color WaterBlue  = new Color(0.28f, 0.62f, 0.86f, 1f);
    private static readonly Color ShadowCol  = new Color(0.05f, 0.04f, 0.03f, 0.55f);

    private static void DrawEmblemBlacksmith(Color[] b)
    {
        // Forge ember glow behind anvil
        DrawCircle(b, 64f, 64f, 36f, new Color(1f, 0.45f, 0.10f, 0.22f));
        // Anvil shadow + base + waist + horn
        DrawRect(b, 34f, 26f, 60f, 12f, SteelDark);
        DrawRect(b, 46f, 38f, 36f, 18f, SteelMid);
        DrawRect(b, 36f, 54f, 58f, 16f, SteelLight);
        DrawTriangle(b, new Vector2(36f, 70f), new Vector2(36f, 54f), new Vector2(18f, 65f), SteelLight);
        DrawRect(b, 38f, 66f, 54f, 4f, Color.white * 0.9f);
        // Hammer angled above anvil
        DrawCapsule(b, new Vector2(56f, 74f), new Vector2(92f, 104f), 4.2f, WoodLight);
        DrawCapsule(b, new Vector2(40f, 84f), new Vector2(64f, 68f), 7.5f, SteelLight);
        // Glowing sparks
        DrawCircle(b, 30f, 82f, 3.2f, EmberGlow);
        DrawCircle(b, 86f, 80f, 2.5f, GoldBright);
    }

    private static void DrawEmblemArmorer(Color[] b)
    {
        // Medieval Great Helm with gold visor cross
        DrawCircle(b, 64f, 68f, 36f, new Color(0.95f, 0.82f, 0.45f, 0.15f));
        DrawRect(b, 38f, 26f, 52f, 52f, SteelMid);
        DrawCircle(b, 64f, 78f, 26f, SteelMid);
        // Left steel highlight
        DrawRect(b, 42f, 30f, 14f, 48f, SteelLight);
        // Visor slit (dark iron)
        DrawRect(b, 42f, 62f, 44f, 8f, new Color(0.10f, 0.10f, 0.12f, 1f));
        // Breathing holes
        DrawCircle(b, 48f, 46f, 2.5f, ShadowCol);
        DrawCircle(b, 54f, 40f, 2.5f, ShadowCol);
        DrawCircle(b, 80f, 46f, 2.5f, ShadowCol);
        DrawCircle(b, 74f, 40f, 2.5f, ShadowCol);
        // Gold heraldic cross trim
        DrawRect(b, 61f, 26f, 6f, 76f, GoldBright);
        DrawRect(b, 38f, 63f, 52f, 5f, GoldBright);
        DrawRect(b, 36f, 24f, 56f, 6f, GoldDark);
    }

    private static void DrawEmblemShieldmaker(Color[] b)
    {
        // Heraldic Heater Shield (gold rim, oak/crimson field, central iron boss)
        DrawHeaterShield(b, 64f, 64f, 38f, 44f, GoldBright);
        DrawHeaterShield(b, 64f, 64f, 32f, 38f, WoodDark);
        DrawHeaterShield(b, 64f, 64f, 28f, 34f, WoodLight);
        // Vertical iron reinforcement bands
        DrawRect(b, 61f, 26f, 6f, 74f, SteelMid);
        DrawRect(b, 34f, 68f, 60f, 6f, SteelMid);
        // Central steel shield boss
        DrawCircle(b, 64f, 70f, 11f, SteelDark);
        DrawCircle(b, 64f, 70f, 8f, SteelLight);
        DrawCircle(b, 62f, 72f, 3f, Color.white);
    }

    private static void DrawEmblemSmelter(Color[] b)
    {
        // Stone blast furnace dome + chimney + glowing molten mouth
        DrawRect(b, 50f, 74f, 28f, 30f, SteelDark);
        DrawCircle(b, 64f, 52f, 34f, SteelMid);
        DrawRect(b, 30f, 22f, 68f, 34f, SteelDark);
        // Molten furnace opening
        DrawCircle(b, 64f, 42f, 16f, EmberGlow);
        DrawRect(b, 48f, 24f, 32f, 18f, EmberGlow);
        DrawCircle(b, 64f, 38f, 9f, GoldBright);
        // Smoke puffs
        DrawCircle(b, 60f, 108f, 7f, new Color(0.85f, 0.85f, 0.88f, 0.55f));
        DrawCircle(b, 72f, 113f, 6f, new Color(0.85f, 0.85f, 0.88f, 0.45f));
    }

    private static void DrawEmblemSawpit(Color[] b)
    {
        // Timber log resting on sawhorse + steel sawblade
        DrawCapsule(b, new Vector2(30f, 34f), new Vector2(98f, 74f), 11f, WoodDark);
        DrawCapsule(b, new Vector2(30f, 36f), new Vector2(98f, 76f), 8f, WoodLight);
        DrawCircle(b, 30f, 35f, 9.5f, Parchment);
        DrawCircle(b, 30f, 35f, 5.5f, WoodDark);
        // Steel saw across the log
        DrawCapsule(b, new Vector2(34f, 96f), new Vector2(94f, 36f), 4.5f, SteelLight);
        DrawCircle(b, 32f, 98f, 7f, WoodLight);
        DrawCircle(b, 96f, 34f, 7f, WoodLight);
    }

    private static void DrawEmblemStonecutter(Color[] b)
    {
        // Chiseled ashlar stone blocks + mason mallet
        DrawRect(b, 26f, 24f, 44f, 26f, SteelMid);
        DrawRect(b, 28f, 44f, 40f, 4f, SteelLight);
        DrawRect(b, 56f, 24f, 44f, 26f, SteelDark);
        DrawRect(b, 40f, 52f, 46f, 26f, SteelLight);
        // Mallet
        DrawCapsule(b, new Vector2(68f, 64f), new Vector2(102f, 100f), 4f, WoodLight);
        DrawCapsule(b, new Vector2(54f, 94f), new Vector2(78f, 76f), 8f, WoodDark);
    }

    private static void DrawEmblemTailor(Color[] b)
    {
        // Medieval cloth tunic + gold collar trim
        DrawRect(b, 44f, 28f, 40f, 64f, new Color(0.32f, 0.52f, 0.78f, 1f));
        DrawCapsule(b, new Vector2(46f, 84f), new Vector2(24f, 64f), 9f, new Color(0.28f, 0.46f, 0.72f, 1f));
        DrawCapsule(b, new Vector2(82f, 84f), new Vector2(104f, 64f), 9f, new Color(0.28f, 0.46f, 0.72f, 1f));
        // Belt & gold trim
        DrawRect(b, 44f, 54f, 40f, 7f, WoodDark);
        DrawRect(b, 59f, 53f, 10f, 9f, GoldBright);
        DrawCircle(b, 64f, 92f, 9f, GoldBright);
    }

    private static void DrawEmblemBarracks(Color[] b)
    {
        // Crossed broadswords
        DrawCapsule(b, new Vector2(28f, 28f), new Vector2(96f, 96f), 4.5f, SteelLight);
        DrawCapsule(b, new Vector2(100f, 28f), new Vector2(32f, 96f), 4.5f, SteelLight);
        // Crossguards & pommels
        DrawCapsule(b, new Vector2(30f, 52f), new Vector2(52f, 30f), 4f, GoldBright);
        DrawCapsule(b, new Vector2(98f, 52f), new Vector2(76f, 30f), 4f, GoldBright);
        DrawCircle(b, 26f, 26f, 5.5f, GoldBright);
        DrawCircle(b, 102f, 26f, 5.5f, GoldBright);
    }

    private static void DrawEmblemArchery(Color[] b)
    {
        // Bullseye target on right + curved bow on left
        DrawCircle(b, 76f, 64f, 30f, Parchment);
        DrawCircle(b, 76f, 64f, 22f, RoofRed);
        DrawCircle(b, 76f, 64f, 13f, Parchment);
        DrawCircle(b, 76f, 64f, 6f, GoldBright);
        // Arrow stuck in bullseye
        DrawCapsule(b, new Vector2(24f, 40f), new Vector2(74f, 64f), 2.8f, WoodLight);
        DrawTriangle(b, new Vector2(78f, 66f), new Vector2(68f, 68f), new Vector2(71f, 58f), SteelLight);
    }

    private static void DrawEmblemStable(Color[] b)
    {
        // Golden horseshoe + proud steed silhouette
        DrawCircle(b, 64f, 64f, 34f, GoldBright);
        DrawCircle(b, 64f, 68f, 23f, new Color(0.28f, 0.10f, 0.09f, 1f));
        DrawRect(b, 48f, 76f, 32f, 26f, new Color(0.28f, 0.10f, 0.09f, 1f));
        // Horse head silhouette in center
        DrawCapsule(b, new Vector2(58f, 44f), new Vector2(64f, 74f), 11f, WoodLight);
        DrawCapsule(b, new Vector2(64f, 76f), new Vector2(82f, 66f), 7f, WoodLight);
        DrawTriangle(b, new Vector2(56f, 80f), new Vector2(64f, 80f), new Vector2(58f, 94f), WoodLight);
    }

    private static void DrawEmblemSiege(Color[] b)
    {
        // Heavy spoked siege wheel + catapult arm & stone boulder
        DrawCapsule(b, new Vector2(28f, 36f), new Vector2(96f, 36f), 6f, WoodDark);
        DrawCapsule(b, new Vector2(56f, 40f), new Vector2(92f, 92f), 5f, WoodLight);
        DrawCircle(b, 94f, 94f, 11f, SteelLight);
        // Spoked wooden wheel
        DrawCircle(b, 46f, 38f, 19f, WoodDark);
        DrawCircle(b, 46f, 38f, 13f, SteelDark);
        DrawCircle(b, 46f, 38f, 6f, GoldBright);
        DrawCircle(b, 84f, 36f, 14f, WoodDark);
        DrawCircle(b, 84f, 36f, 7f, GoldBright);
    }

    private static void DrawEmblemTower(Color[] b)
    {
        // Tall crenellated watchtower + crimson pennant
        DrawRect(b, 44f, 22f, 40f, 64f, SteelMid);
        DrawRect(b, 36f, 78f, 56f, 16f, SteelLight);
        // Crenellations
        DrawRect(b, 36f, 94f, 12f, 10f, SteelLight);
        DrawRect(b, 58f, 94f, 12f, 10f, SteelLight);
        DrawRect(b, 80f, 94f, 12f, 10f, SteelLight);
        // Arrow slit
        DrawRect(b, 61f, 48f, 6f, 18f, ShadowCol);
        // Pennant flag
        DrawRect(b, 63f, 94f, 3f, 22f, WoodLight);
        DrawTriangle(b, new Vector2(66f, 116f), new Vector2(66f, 104f), new Vector2(90f, 110f), RoofRed);
    }

    private static void DrawEmblemGate(Color[] b)
    {
        // Fortified stone archway + wooden gate doors + iron portcullis
        DrawRect(b, 26f, 22f, 76f, 72f, SteelMid);
        DrawRect(b, 26f, 94f, 16f, 10f, SteelLight);
        DrawRect(b, 56f, 94f, 16f, 10f, SteelLight);
        DrawRect(b, 86f, 94f, 16f, 10f, SteelLight);
        // Archway doors
        DrawRect(b, 44f, 22f, 40f, 44f, WoodDark);
        DrawCircle(b, 64f, 64f, 20f, WoodDark);
        // Iron bars
        DrawRect(b, 62f, 22f, 4f, 62f, SteelDark);
        DrawRect(b, 44f, 48f, 40f, 4f, SteelDark);
        DrawCircle(b, 54f, 42f, 3.5f, GoldBright);
        DrawCircle(b, 74f, 42f, 3.5f, GoldBright);
    }

    private static void DrawEmblemStoneWall(Color[] b)
    {
        DrawRect(b, 20f, 26f, 88f, 52f, SteelMid);
        DrawRect(b, 20f, 78f, 18f, 14f, SteelLight);
        DrawRect(b, 55f, 78f, 18f, 14f, SteelLight);
        DrawRect(b, 90f, 78f, 18f, 14f, SteelLight);
        // Mortar lines
        DrawRect(b, 20f, 44f, 88f, 3f, SteelDark);
        DrawRect(b, 20f, 62f, 88f, 3f, SteelDark);
        DrawRect(b, 48f, 26f, 3f, 18f, SteelDark);
        DrawRect(b, 78f, 44f, 3f, 18f, SteelDark);
    }

    private static void DrawEmblemPalisade(Color[] b)
    {
        for (int i = 0; i < 5; i++)
        {
            float sx = 24f + i * 17f;
            DrawRect(b, sx, 24f, 13f, 60f, i % 2 == 0 ? WoodLight : WoodDark);
            DrawTriangle(b, new Vector2(sx, 84f), new Vector2(sx + 13f, 84f), new Vector2(sx + 6.5f, 100f), WoodLight);
        }
        DrawRect(b, 20f, 44f, 88f, 8f, WoodDark);
        DrawRect(b, 20f, 68f, 88f, 8f, WoodDark);
    }

    private static void DrawEmblemBridge(Color[] b)
    {
        // Blue river below + arched timber bridge above
        DrawRect(b, 14f, 18f, 100f, 34f, WaterBlue);
        DrawCircle(b, 64f, 26f, 44f, WoodLight);
        DrawCircle(b, 64f, 16f, 34f, WaterBlue);
        // Deck & railing posts
        DrawRect(b, 20f, 66f, 88f, 8f, WoodDark);
        DrawRect(b, 28f, 74f, 6f, 18f, WoodLight);
        DrawRect(b, 61f, 74f, 6f, 20f, WoodLight);
        DrawRect(b, 94f, 74f, 6f, 18f, WoodLight);
        DrawRect(b, 26f, 88f, 76f, 5f, WoodLight);
    }

    private static void DrawEmblemTradingPost(Color[] b)
    {
        // Gold balance scales & stacked gold coins
        DrawRect(b, 61f, 26f, 6f, 72f, GoldBright);
        DrawRect(b, 44f, 24f, 40f, 8f, GoldDark);
        DrawRect(b, 28f, 86f, 72f, 6f, GoldBright);
        // Pans
        DrawCapsule(b, new Vector2(32f, 86f), new Vector2(32f, 56f), 2f, GoldDark);
        DrawCapsule(b, new Vector2(96f, 86f), new Vector2(96f, 56f), 2f, GoldDark);
        DrawCircle(b, 32f, 54f, 12f, GoldBright);
        DrawCircle(b, 96f, 54f, 12f, GoldBright);
    }

    private static void DrawEmblemResearchHall(Color[] b)
    {
        // Illuminated parchment scroll + quill
        DrawRect(b, 34f, 28f, 56f, 68f, Parchment);
        DrawCircle(b, 34f, 96f, 8f, GoldDark);
        DrawCircle(b, 90f, 96f, 8f, GoldDark);
        DrawCircle(b, 34f, 28f, 8f, GoldDark);
        DrawCircle(b, 90f, 28f, 8f, GoldDark);
        // Ink lines
        DrawRect(b, 44f, 76f, 34f, 4f, WoodDark);
        DrawRect(b, 44f, 64f, 38f, 4f, WoodDark);
        DrawRect(b, 44f, 52f, 28f, 4f, WoodDark);
        // White feather quill
        DrawCapsule(b, new Vector2(68f, 40f), new Vector2(102f, 102f), 5f, Color.white);
        DrawCapsule(b, new Vector2(64f, 34f), new Vector2(72f, 46f), 2.5f, GoldBright);
    }

    private static void DrawEmblemTavern(Color[] b)
    {
        // Foaming wooden ale tankard
        DrawRect(b, 38f, 26f, 46f, 58f, WoodLight);
        DrawRect(b, 38f, 36f, 46f, 7f, GoldBright);
        DrawRect(b, 38f, 68f, 46f, 7f, GoldBright);
        // Handle
        DrawCircle(b, 86f, 56f, 14f, WoodDark);
        DrawCircle(b, 86f, 56f, 8f, new Color(0.26f, 0.20f, 0.12f, 1f));
        // Foam head
        DrawCircle(b, 48f, 88f, 12f, Parchment);
        DrawCircle(b, 62f, 92f, 14f, Color.white);
        DrawCircle(b, 76f, 88f, 11f, Parchment);
    }

    private static void DrawEmblemStorage(Color[] b)
    {
        // Reinforced wooden crate + iron corner straps
        DrawRect(b, 28f, 26f, 72f, 68f, WoodLight);
        DrawRect(b, 28f, 26f, 72f, 10f, WoodDark);
        DrawRect(b, 28f, 84f, 72f, 10f, WoodDark);
        DrawRect(b, 28f, 26f, 10f, 68f, WoodDark);
        DrawRect(b, 90f, 26f, 10f, 68f, WoodDark);
        DrawCapsule(b, new Vector2(36f, 34f), new Vector2(92f, 86f), 5f, WoodDark);
        DrawRect(b, 58f, 54f, 12f, 12f, GoldBright);
    }

    private static void DrawEmblemMill(Color[] b)
    {
        // Windmill tower + 4 diagonal wooden sails
        DrawRect(b, 48f, 22f, 32f, 52f, Parchment);
        DrawTriangle(b, new Vector2(44f, 74f), new Vector2(84f, 74f), new Vector2(64f, 94f), RoofRed);
        DrawCapsule(b, new Vector2(26f, 38f), new Vector2(102f, 110f), 4.5f, WoodLight);
        DrawCapsule(b, new Vector2(102f, 38f), new Vector2(26f, 110f), 4.5f, WoodLight);
        DrawCircle(b, 64f, 74f, 7f, GoldBright);
    }

    private static void DrawEmblemFarm(Color[] b)
    {
        // Golden wheat sheaf
        DrawCapsule(b, new Vector2(64f, 24f), new Vector2(64f, 100f), 5.5f, GoldBright);
        DrawCapsule(b, new Vector2(60f, 26f), new Vector2(36f, 94f), 5f, GoldBright);
        DrawCapsule(b, new Vector2(68f, 26f), new Vector2(92f, 94f), 5f, GoldBright);
        DrawRect(b, 48f, 44f, 32f, 9f, RoofRed);
    }

    private static void DrawEmblemPasture(Color[] b)
    {
        // Fence rails + fluffy cream sheep
        DrawRect(b, 20f, 28f, 88f, 7f, WoodDark);
        DrawRect(b, 20f, 46f, 88f, 7f, WoodDark);
        DrawCircle(b, 56f, 66f, 18f, Parchment);
        DrawCircle(b, 74f, 64f, 16f, Color.white);
        DrawCircle(b, 42f, 72f, 10f, SteelDark);
        DrawRect(b, 48f, 34f, 6f, 18f, SteelDark);
        DrawRect(b, 76f, 34f, 6f, 18f, SteelDark);
    }

    private static void DrawEmblemFisherman(Color[] b)
    {
        // Rippling water + leaping silver-blue fish
        DrawRect(b, 16f, 20f, 96f, 26f, WaterBlue);
        DrawCircle(b, 62f, 72f, 20f, SteelLight);
        DrawCircle(b, 74f, 72f, 14f, WaterBlue);
        DrawTriangle(b, new Vector2(30f, 86f), new Vector2(30f, 58f), new Vector2(48f, 72f), WaterBlue);
        DrawCircle(b, 76f, 76f, 3f, ShadowCol);
    }

    private static void DrawEmblemSapling(Color[] b)
    {
        // Sprouting woodland sapling + golden sunlight
        DrawRect(b, 60f, 24f, 8f, 48f, WoodLight);
        DrawCircle(b, 46f, 72f, 18f, LeafGreen);
        DrawCircle(b, 82f, 72f, 18f, LeafGreen);
        DrawCircle(b, 64f, 88f, 20f, LeafDark);
        DrawCircle(b, 64f, 92f, 14f, LeafGreen);
    }

    private static void DrawEmblemWoodcutter(Color[] b)
    {
        // Pine tree + woodcutter axe
        DrawRect(b, 44f, 24f, 12f, 32f, WoodDark);
        DrawTriangle(b, new Vector2(22f, 48f), new Vector2(78f, 48f), new Vector2(50f, 98f), LeafDark);
        DrawTriangle(b, new Vector2(28f, 64f), new Vector2(72f, 64f), new Vector2(50f, 104f), LeafGreen);
        // Axe on right
        DrawCapsule(b, new Vector2(74f, 26f), new Vector2(96f, 92f), 4f, WoodLight);
        DrawTriangle(b, new Vector2(92f, 86f), new Vector2(68f, 92f), new Vector2(74f, 70f), SteelLight);
    }

    private static void DrawEmblemMine(Color[] b)
    {
        // Timber mine arch + pickaxe + gold ore sparkles
        DrawRect(b, 26f, 24f, 76f, 58f, SteelDark);
        DrawCircle(b, 64f, 62f, 26f, new Color(0.08f, 0.07f, 0.08f, 1f));
        DrawRect(b, 38f, 24f, 52f, 38f, new Color(0.08f, 0.07f, 0.08f, 1f));
        // Timber support beams
        DrawRect(b, 30f, 24f, 9f, 56f, WoodLight);
        DrawRect(b, 89f, 24f, 9f, 56f, WoodLight);
        DrawRect(b, 26f, 76f, 76f, 10f, WoodLight);
        // Gold ore nuggets
        DrawCircle(b, 54f, 40f, 5f, GoldBright);
        DrawCircle(b, 72f, 48f, 6f, GoldBright);
        DrawCircle(b, 64f, 34f, 4f, EmberGlow);
    }

    private static void DrawEmblemHouse(Color[] b)
    {
        // Medieval timber-framed cottage with pitched terracotta roof & glowing window
        DrawRect(b, 32f, 24f, 64f, 46f, Parchment);
        // Timber crossbeams
        DrawRect(b, 32f, 24f, 64f, 6f, WoodDark);
        DrawRect(b, 32f, 64f, 64f, 6f, WoodDark);
        DrawRect(b, 32f, 24f, 6f, 46f, WoodDark);
        DrawRect(b, 90f, 24f, 6f, 46f, WoodDark);
        // Chimney
        DrawRect(b, 76f, 76f, 12f, 26f, SteelMid);
        // Pitched roof
        DrawTriangle(b, new Vector2(20f, 66f), new Vector2(108f, 66f), new Vector2(64f, 104f), RoofRed);
        // Door & warm glowing window
        DrawRect(b, 56f, 24f, 16f, 28f, WoodDark);
        DrawRect(b, 40f, 42f, 12f, 12f, GoldBright);
        DrawRect(b, 76f, 42f, 12f, 12f, GoldBright);
    }

    // ==================== ANTI-ALIASED DRAWING PRIMITIVES ====================

    private static void BlendPixel(Color[] buf, int x, int y, Color src, float alphaScale = 1f)
    {
        if (x < 0 || x >= Size || y < 0 || y >= Size) return;
        float a = Mathf.Clamp01(src.a * alphaScale);
        if (a <= 0.001f) return;
        int idx = y * Size + x;
        Color dst = buf[idx];
        buf[idx] = new Color(
            Mathf.Lerp(dst.r, src.r, a),
            Mathf.Lerp(dst.g, src.g, a),
            Mathf.Lerp(dst.b, src.b, a),
            1f);
    }

    private static void DrawCircle(Color[] buf, float cx, float cy, float r, Color col)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r - 2));
        int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(cx + r + 2));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r - 2));
        int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(cy + r + 2));

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) - r;
                if (d < 1f) BlendPixel(buf, x, y, col, Mathf.Clamp01(1f - d));
            }
        }
    }

    private static void DrawRect(Color[] buf, float rx, float ry, float rw, float rh, Color col)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt(rx));
        int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(rx + rw));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(ry));
        int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(ry + rh));

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                BlendPixel(buf, x, y, col, 1f);
            }
        }
    }

    private static void DrawCapsule(Color[] buf, Vector2 a, Vector2 b, float r, Color col)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r - 2));
        int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r + 2));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r - 2));
        int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r + 2));

        Vector2 ab = b - a;
        float abLenSq = Mathf.Max(0.0001f, ab.sqrMagnitude);

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(x, y);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLenSq);
                float d = Vector2.Distance(p, a + ab * t) - r;
                if (d < 1f) BlendPixel(buf, x, y, col, Mathf.Clamp01(1f - d));
            }
        }
    }

    private static void DrawTriangle(Color[] buf, Vector2 a, Vector2 b, Vector2 c, Color col)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - 1));
        int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 1));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - 1));
        int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + 1));

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(x, y);
                if (PointInTri(p, a, b, c)) BlendPixel(buf, x, y, col, 1f);
            }
        }
    }

    private static void DrawHeaterShield(Color[] buf, float cx, float cy, float hw, float hh, Color col)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - hw - 1));
        int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(cx + hw + 1));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - hh - 1));
        int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(cy + hh + 1));

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float nx = Mathf.Abs(x - cx) / hw;
                float ny = (y - cy) / hh; // -1 bottom tip, +1 top flat
                if (ny > 1f || ny < -1f) continue;
                float maxW = ny >= 0.15f ? 1f : Mathf.Pow(Mathf.Clamp01((ny + 1f) / 1.15f), 0.72f);
                if (nx <= maxW) BlendPixel(buf, x, y, col, 1f);
            }
        }
    }

    private static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Sign(p, a, b);
        float d2 = Sign(p, b, c);
        float d3 = Sign(p, c, a);
        bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
        bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
        return !(hasNeg && hasPos);
    }

    private static float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
    }

    private static void EnsureFolder(string assetPath)
    {
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
