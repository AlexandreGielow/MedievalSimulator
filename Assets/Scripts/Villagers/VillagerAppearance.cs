using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages modular SopaDopa Character Constructor clothing/armor parts and medieval cloth dye tints
/// on a villager via MaterialPropertyBlock (preserving GPU instancing and zero material leaks).
/// </summary>
public class VillagerAppearance : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private static readonly Color[] MedievalDyePalette =
    {
        new Color(0.56f, 0.16f, 0.18f, 1f), // Burgundy
        new Color(0.20f, 0.42f, 0.24f, 1f), // Forest Green
        new Color(0.18f, 0.28f, 0.48f, 1f), // Medieval Navy
        new Color(0.72f, 0.54f, 0.20f, 1f), // Warm Ochre
        new Color(0.66f, 0.32f, 0.20f, 1f), // Terracotta
        new Color(0.32f, 0.44f, 0.46f, 1f)  // Slate Teal
    };

    private static readonly string[] AlwaysVisibleBodyParts =
    {
        "Body_Base",
        "Body_Arms",
        "Body_Hands",
        "Body_Legs",
        "Body_Feet"
    };

    // Curated peasant/civilian modular outfit combinations (case-insensitive matching).
    private static readonly string[][] CivilianOutfits =
    {
        // 0: Classic Tunic & Boots
        new[] { "Cloth_tunic", "Cloth_pants", "Lether_boot(left)", "Lether_boot(right)", "Lether_belt", "Hood_down" },
        // 1: Hooded Peasant
        new[] { "Cloth_tunic", "Lether_pants", "Lether_boot(left)", "Lether_boot(right)", "Cloth_belt", "Hood_Cloth_1", "Cloth_bracer(left)", "Cloth_bracer(right)" },
        // 2: Woodsman / Forester
        new[] { "Lether_tunic", "Cloth_pants", "Lether_boot(left)", "Lether_boot(right)", "Lether_wide_belt", "Scarf", "Cloth_mantle" },
        // 3: Townsfolk Robe
        new[] { "Robe", "Cloth_pants", "Lether_boot(left)", "Lether_boot(right)", "CLoth_wide_Belt_1", "Hood_cloth_2" },
        // 4: Leather Jerkin
        new[] { "Feathered_jacket", "Lether_pants", "Lether_boot(left)", "Lether_boot(right)", "Lether_belt", "Hood_down" }
    };

    private static readonly HashSet<string> DyeableClothParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Cloth_tunic",
        "Robe",
        "Hood_Cloth_1",
        "Hood_cloth_2",
        "Hood_down",
        "Cloth_mantle",
        "Scarf",
        "Cloth_belt",
        "CLoth_wide_Belt_1",
        "Cloth_belt_cloth",
        "Cloth_bracer(left)",
        "Cloth_bracer(right)",
        "Cape_1",
        "Cape_2",
        "Cape_3"
    };

    [Header("References")]
    public Transform characterVisualRoot;
    public Material freeColorClothMaterial;

    [Header("Appearance State")]
    public int outfitPresetIndex = 0;
    public int dyeColorIndex = 0;

    private MaterialPropertyBlock _propBlock;

    private void Awake()
    {
        ResolveVisualRoot();
        ApplyAppearance(outfitPresetIndex, dyeColorIndex);
    }

    public void ApplyPresetAndTint(int index)
    {
        if (index < 0)
        {
            index = Mathf.Abs(name.GetHashCode());
        }

        outfitPresetIndex = index % CivilianOutfits.Length;
        dyeColorIndex = index % MedievalDyePalette.Length;
        ApplyAppearance(outfitPresetIndex, dyeColorIndex);
    }

    public void ApplyAppearance(int presetIndex, int colorIndex, CombatRole? militaryOverlayRole = null)
    {
        ResolveVisualRoot();
        if (characterVisualRoot == null)
        {
            return;
        }

        outfitPresetIndex = Mathf.Abs(presetIndex) % CivilianOutfits.Length;
        dyeColorIndex = Mathf.Abs(colorIndex) % MedievalDyePalette.Length;

        HashSet<string> enabledParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < AlwaysVisibleBodyParts.Length; i++)
        {
            enabledParts.Add(AlwaysVisibleBodyParts[i]);
        }

        string[] outfit = CivilianOutfits[outfitPresetIndex];
        for (int i = 0; i < outfit.Length; i++)
        {
            enabledParts.Add(outfit[i]);
        }

        // Optional armor overlay when mustered into militia combat.
        if (militaryOverlayRole.HasValue)
        {
            switch (militaryOverlayRole.Value)
            {
                case CombatRole.Infantry:
                case CombatRole.Spearman:
                    enabledParts.Remove("Hood_Cloth_1");
                    enabledParts.Remove("Hood_cloth_2");
                    enabledParts.Add("Chain_Mail_Chest");
                    enabledParts.Add("Steel_Healm_1");
                    enabledParts.Add("Steel_bracer_1(left)");
                    enabledParts.Add("Steel_bracer_1(right)");
                    break;

                case CombatRole.Archer:
                    enabledParts.Add("Lether_cuiras_1");
                    enabledParts.Add("Lether_bracer_1(left)");
                    enabledParts.Add("Lether_bracer_1(right)");
                    break;

                case CombatRole.Crossbowman:
                    enabledParts.Remove("Hood_Cloth_1");
                    enabledParts.Remove("Hood_cloth_2");
                    enabledParts.Add("Lether_cuiras_1");
                    enabledParts.Add("Steel_Healm_1");
                    enabledParts.Add("Lether_bracer_1(left)");
                    enabledParts.Add("Lether_bracer_1(right)");
                    break;

                case CombatRole.Cavalry:
                    enabledParts.Remove("Hood_Cloth_1");
                    enabledParts.Remove("Hood_cloth_2");
                    enabledParts.Add("Steel_cuirass_1");
                    enabledParts.Add("Steel_healm_2");
                    enabledParts.Add("Cape_1");
                    break;
            }

            // Mounted hybrid riders wear a flowing cape over their weapon branch armor.
            RTSVillager villager = GetComponent<RTSVillager>();
            if (villager != null && villager.IsMounted)
            {
                enabledParts.Add("Cape_1");
            }
        }

        if (_propBlock == null)
        {
            _propBlock = new MaterialPropertyBlock();
        }

        Color dye = MedievalDyePalette[dyeColorIndex];

        SkinnedMeshRenderer[] renderers = characterVisualRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        if (renderers.Length == 0)
        {
            return;
        }

        // Only run SopaDopa modular part toggling if this visual actually uses SopaDopa body parts.
        // Custom/Meshy character models use their own unified mesh and PBR materials.
        bool isSopaDopaModular = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && string.Equals(renderers[i].gameObject.name, "Body_Base", StringComparison.OrdinalIgnoreCase))
            {
                isSopaDopaModular = true;
                break;
            }
        }
        if (!isSopaDopaModular)
        {
            return;
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            SkinnedMeshRenderer smr = renderers[i];
            if (smr == null) continue;

            string partName = smr.gameObject.name;
            bool shouldEnable = enabledParts.Contains(partName);
            smr.gameObject.SetActive(shouldEnable);

            if (shouldEnable && DyeableClothParts.Contains(partName))
            {
                if (freeColorClothMaterial != null)
                {
                    smr.sharedMaterial = freeColorClothMaterial;
                }

                smr.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorId, dye);
                _propBlock.SetColor(ColorId, dye);
                smr.SetPropertyBlock(_propBlock);
            }
        }
    }

    private void ResolveVisualRoot()
    {
        if (characterVisualRoot == null)
        {
            Transform found = transform.Find("CharacterVisual");
            if (found != null)
            {
                characterVisualRoot = found;
            }
        }
    }
}
