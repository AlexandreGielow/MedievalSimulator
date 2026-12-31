using System;
using UnityEngine;

/// <summary>
/// Data-driven game pacing profile allowing the exact same gameplay scripts to run
/// both a slow ~4-hour Single-Player progression loop and a fast ~30-minute 1v1 PvP LAN match.
/// </summary>
[CreateAssetMenu(fileName = "Pacing_Custom", menuName = "MedievalSimulator/Game Pacing Profile")]
public class GamePacingProfile : ScriptableObject
{
    private static GamePacingProfile _active;
    private static GamePacingProfile _fallbackSinglePlayer;
    private static GamePacingProfile _fallbackPvP;

    [Header("Identity")]
    public string profileName = "Single-Player";

    [Header("Economy & Production Speed Multipliers")]
    [Min(0.1f)] public float gatherSpeedMultiplier = 1.0f;
    [Min(0.1f)] public float refiningSpeedMultiplier = 1.0f;
    [Tooltip("Extra multiplier on Blacksmith & Iron Melter crafting/smelting speed (1.0 = exact base craft durations).")]
    [Min(0.1f)] public float metalForgeSpeedMultiplier = 1.0f;
    [Min(0.1f)] public float constructionSpeedMultiplier = 1.0f;

    [Header("Research & Military Pacing")]
    [Tooltip("Multiplier on research duration (1.0 = normal, 0.25 = 4x faster research).")]
    [Min(0.05f)] public float researchTimeMultiplier = 1.0f;
    [Tooltip("Multiplier on research resource costs (1.0 = normal, 0.55 = 45% cheaper).")]
    [Min(0.1f)] public float researchCostMultiplier = 1.0f;
    [Tooltip("Multiplier on military training duration (1.0 = normal, 0.30 = ~3.3x faster training).")]
    [Min(0.1f)] public float trainingTimeMultiplier = 1.0f;

    [Header("Population & Match Rules")]
    [Min(1f)] public float immigrationIntervalDays = 7f;
    [Min(1)] public int maxImmigrantsPerWave = 5;
    public bool enableScheduledRaids = true;
    [Tooltip("When true (SP), House Lv.2/3 upgrades require Clothing; when false (PvP), Clothing is a soft Approval/Winter bonus.")]
    public bool strictHousingNeeds = true;

    [Header("Starting Stockpile")]
    public int startingWood = 20;
    public int startingStone = 20;
    public int startingIron = 20;
    public int startingGold = 10;
    public int startingFood = 20;

    public static event Action<GamePacingProfile> OnActiveProfileChanged;

    public static GamePacingProfile Active
    {
        get
        {
            if (_active == null)
            {
                _active = GetDefaultSinglePlayer();
            }
            return _active;
        }
    }

    public static void SetActiveProfile(GamePacingProfile profile)
    {
        _active = profile != null ? profile : GetDefaultSinglePlayer();
        OnActiveProfileChanged?.Invoke(_active);
    }

    public static void SetActiveByName(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            SetActiveProfile(GetDefaultSinglePlayer());
            return;
        }

        GameStateManager gsm = GameStateManager.Instance != null
            ? GameStateManager.Instance
            : UnityEngine.Object.FindAnyObjectByType<GameStateManager>();
        if (gsm != null)
        {
            if (gsm.pvpPacingProfile != null && name.IndexOf("pvp", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetActiveProfile(gsm.pvpPacingProfile);
                return;
            }
            if (gsm.singlePlayerPacingProfile != null && name.IndexOf("single", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetActiveProfile(gsm.singlePlayerPacingProfile);
                return;
            }
        }

        if (name.IndexOf("pvp", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            SetActiveProfile(GetDefaultPvP());
        }
        else
        {
            SetActiveProfile(GetDefaultSinglePlayer());
        }
    }

    public int ScaleResearchCost(int baseCost)
    {
        if (baseCost <= 0) return 0;
        return Mathf.Max(1, Mathf.RoundToInt(baseCost * Mathf.Max(0.1f, researchCostMultiplier)));
    }

    public void ApplyStarterStockpile(Inventory stockpile)
    {
        if (stockpile == null) return;
        EnsureAtLeast(stockpile, ResourceType.Wood, startingWood);
        EnsureAtLeast(stockpile, ResourceType.Stone, startingStone);
        EnsureAtLeast(stockpile, ResourceType.Iron, startingIron);
        EnsureAtLeast(stockpile, ResourceType.Gold, startingGold);
        EnsureAtLeast(stockpile, ResourceType.Food, startingFood);
    }

    private static void EnsureAtLeast(Inventory inv, ResourceType type, int target)
    {
        if (target <= 0) return;
        int cur = inv.GetAmount(type);
        if (cur < target) inv.Add(type, target - cur);
    }

    public static GamePacingProfile GetDefaultSinglePlayer()
    {
        if (_fallbackSinglePlayer == null)
        {
            _fallbackSinglePlayer = CreateInstance<GamePacingProfile>();
            _fallbackSinglePlayer.profileName = "Single-Player";
            _fallbackSinglePlayer.gatherSpeedMultiplier = 1.0f;
            _fallbackSinglePlayer.refiningSpeedMultiplier = 1.0f;
            _fallbackSinglePlayer.metalForgeSpeedMultiplier = 1.0f;
            _fallbackSinglePlayer.constructionSpeedMultiplier = 1.0f;
            _fallbackSinglePlayer.researchTimeMultiplier = 1.0f;
            _fallbackSinglePlayer.researchCostMultiplier = 1.0f;
            _fallbackSinglePlayer.trainingTimeMultiplier = 1.0f;
            _fallbackSinglePlayer.immigrationIntervalDays = 15f;
            _fallbackSinglePlayer.enableScheduledRaids = true;
            _fallbackSinglePlayer.strictHousingNeeds = true;
            _fallbackSinglePlayer.startingWood = 20;
            _fallbackSinglePlayer.startingStone = 20;
            _fallbackSinglePlayer.startingIron = 20;
            _fallbackSinglePlayer.startingGold = 10;
            _fallbackSinglePlayer.startingFood = 20;
        }
        return _fallbackSinglePlayer;
    }

    public static GamePacingProfile GetDefaultPvP()
    {
        if (_fallbackPvP == null)
        {
            _fallbackPvP = CreateInstance<GamePacingProfile>();
            _fallbackPvP.profileName = "PvP 1v1";
            _fallbackPvP.gatherSpeedMultiplier = 1.50f;
            _fallbackPvP.refiningSpeedMultiplier = 1.50f;
            _fallbackPvP.metalForgeSpeedMultiplier = 1.0f;
            _fallbackPvP.constructionSpeedMultiplier = 1.50f;
            _fallbackPvP.researchTimeMultiplier = 0.65f;
            _fallbackPvP.researchCostMultiplier = 0.55f;
            _fallbackPvP.trainingTimeMultiplier = 0.67f;
            _fallbackPvP.immigrationIntervalDays = 3f;
            _fallbackPvP.enableScheduledRaids = false;
            _fallbackPvP.strictHousingNeeds = false;
            _fallbackPvP.startingWood = 60;
            _fallbackPvP.startingStone = 45;
            _fallbackPvP.startingIron = 35;
            _fallbackPvP.startingGold = 30;
            _fallbackPvP.startingFood = 50;
        }
        return _fallbackPvP;
    }
}
