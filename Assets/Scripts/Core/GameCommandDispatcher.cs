using System;
using System.Collections.Generic;
using UnityEngine;

public enum GameCommandType
{
    MoveUnits = 0,
    AttackTarget = 1,
    PlaceBuilding = 2,
    AssignWorkplace = 3,
    SetTradeRule = 4,
    Muster = 5,
    Garrison = 6,
    SetCitizenLoadout = 7,
    SetWorkshopConfig = 8,
    StartResearch = 9
}

public interface IGameCommand
{
    GameCommandType CommandType { get; }
    int SenderFactionId { get; }
}

[Serializable]
public struct MoveUnitsCmd : IGameCommand
{
    public int senderFactionId;
    public string[] unitEntityIds;
    public Vector3[] destinationSlots;
    [NonSerialized] public RTSVillager[] localUnits;

    public GameCommandType CommandType => GameCommandType.MoveUnits;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct AttackTargetCmd : IGameCommand
{
    public int senderFactionId;
    public string[] unitEntityIds;
    public Vector3[] approachOffsets;
    public string targetEntityId;
    [NonSerialized] public RTSVillager[] localUnits;
    [NonSerialized] public EnemyUnit localTarget;

    public GameCommandType CommandType => GameCommandType.AttackTarget;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct PlaceBuildingCmd : IGameCommand
{
    public int senderFactionId;
    public string buildingDefinitionName;
    public Vector3 position;
    public Quaternion rotation;
    [NonSerialized] public Action localExecuteAction;

    public GameCommandType CommandType => GameCommandType.PlaceBuilding;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct AssignWorkplaceCmd : IGameCommand
{
    public int senderFactionId;
    public string[] unitEntityIds;
    public string workplaceEntityId;
    [NonSerialized] public RTSVillager[] localUnits;
    [NonSerialized] public StorageNode localStorage;
    [NonSerialized] public ConstructionSite localConstructionSite;
    [NonSerialized] public WoodcutterCampBuilding localWoodcutter;

    public GameCommandType CommandType => GameCommandType.AssignWorkplace;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct SetTradeRuleCmd : IGameCommand
{
    public int senderFactionId;
    public string tradingPostEntityId;
    public ResourceType resource;
    public TradeRuleMode newMode;
    public int reserveLimit;
    [NonSerialized] public TradingPostBuilding localTradingPost;
    [NonSerialized] public AutoTradeRule localRule;

    public GameCommandType CommandType => GameCommandType.SetTradeRule;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct MusterCmd : IGameCommand
{
    public int senderFactionId;
    public bool standDown;
    public Vector3 rallyPoint;
    [NonSerialized] public MusterManager localMusterManager;

    public GameCommandType CommandType => GameCommandType.Muster;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct GarrisonCmd : IGameCommand
{
    public int senderFactionId;
    public string[] unitEntityIds;
    public string defenseEntityId;
    [NonSerialized] public RTSVillager[] localUnits;
    [NonSerialized] public DefensiveStructure localDefense;

    public GameCommandType CommandType => GameCommandType.Garrison;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct SetCitizenLoadoutCmd : IGameCommand
{
    public int senderFactionId;
    public string unitEntityId;
    public int weaponType;
    public int shieldType;
    public int armorType;
    public bool isDrafted;
    [NonSerialized] public RTSVillager localUnit;

    public GameCommandType CommandType => GameCommandType.SetCitizenLoadout;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct SetWorkshopConfigCmd : IGameCommand
{
    public int senderFactionId;
    public string workshopEntityId;
    public int recipeIndex;
    public int productionLimit;
    public bool changeRecipe;
    public bool changeLimit;
    [NonSerialized] public ShieldmakerProduction localShieldmaker;
    [NonSerialized] public RefineryProduction localRefinery;

    public GameCommandType CommandType => GameCommandType.SetWorkshopConfig;
    public int SenderFactionId => senderFactionId;
}

[Serializable]
public struct StartResearchCmd : IGameCommand
{
    public int senderFactionId;
    public string techId;

    public GameCommandType CommandType => GameCommandType.StartResearch;
    public int SenderFactionId => senderFactionId;
}

/// <summary>
/// Lightweight serializable Command Bus decoupling player inputs (RTSUnitSelector,
/// BuildingPlacer, InventoryHUD) from direct entity mutations.
/// Executes immediately in single-player while exposing an RPC intercept seam
/// (NetworkInterceptor / OnCommandDispatched) for Unity NGO or Mirror co-op/PvP.
/// </summary>
public static class GameCommandDispatcher
{
    public static int LocalPlayerFactionId = FactionUtility.Player1FactionId;

    /// <summary>
    /// Optional network bridge hook: if assigned and returns true, the bridge takes ownership
    /// of sending the command over RPC and calling ExecuteLocal when authorized by the host.
    /// </summary>
    public static Func<IGameCommand, bool> NetworkInterceptor;

    /// <summary>Fired after any command is dispatched locally (useful for logging, replays, or telemetry).</summary>
    public static event Action<IGameCommand> OnCommandDispatched;

    public static void Dispatch(MoveUnitsCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(AttackTargetCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(PlaceBuildingCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(AssignWorkplaceCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(SetTradeRuleCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(MusterCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(GarrisonCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(SetCitizenLoadoutCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(SetWorkshopConfigCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void Dispatch(StartResearchCmd cmd)
    {
        if (NetworkInterceptor != null && NetworkInterceptor(cmd)) return;
        ExecuteLocal(cmd);
        OnCommandDispatched?.Invoke(cmd);
    }

    public static void ExecuteLocal(MoveUnitsCmd cmd)
    {
        if (cmd.localUnits == null || cmd.destinationSlots == null) return;
        int count = Mathf.Min(cmd.localUnits.Length, cmd.destinationSlots.Length);
        if (count > 0) CommandPulseFX.Spawn(cmd.destinationSlots[0], CommandPulseKind.Move);
        for (int i = 0; i < count; i++)
        {
            if (cmd.localUnits[i] != null && cmd.localUnits[i].IsAlive)
            {
                cmd.localUnits[i].CommandMoveTo(cmd.destinationSlots[i]);
            }
        }
    }

    public static void ExecuteLocal(AttackTargetCmd cmd)
    {
        if (cmd.localUnits == null || cmd.localTarget == null) return;
        CommandPulseFX.Spawn(cmd.localTarget.transform.position, CommandPulseKind.Attack);
        for (int i = 0; i < cmd.localUnits.Length; i++)
        {
            RTSVillager unit = cmd.localUnits[i];
            if (unit == null || !unit.IsAlive) continue;
            if (cmd.approachOffsets != null && i < cmd.approachOffsets.Length && cmd.approachOffsets[i].sqrMagnitude > 0.0001f)
            {
                unit.CommandAttack(cmd.localTarget, cmd.approachOffsets[i]);
            }
            else
            {
                unit.CommandAttack(cmd.localTarget);
            }
        }
    }

    public static void ExecuteLocal(PlaceBuildingCmd cmd)
    {
        cmd.localExecuteAction?.Invoke();
    }

    public static void ExecuteLocal(AssignWorkplaceCmd cmd)
    {
        if (cmd.localUnits == null) return;
        Transform pulseT = cmd.localConstructionSite != null ? cmd.localConstructionSite.transform
            : (cmd.localWoodcutter != null ? cmd.localWoodcutter.transform
            : (cmd.localStorage != null ? cmd.localStorage.transform : null));
        if (pulseT != null) CommandPulseFX.Spawn(pulseT.position, CommandPulseKind.Work);
        for (int i = 0; i < cmd.localUnits.Length; i++)
        {
            RTSVillager v = cmd.localUnits[i];
            if (v == null || !v.IsAlive) continue;

            if (cmd.localConstructionSite != null)
            {
                v.CommandBuild(cmd.localConstructionSite);
            }
            else if (cmd.localWoodcutter != null)
            {
                if (cmd.localWoodcutter.TryRegisterWoodcutter(v))
                {
                    HarvestableNode tree = cmd.localWoodcutter.FindNearestMatureTree();
                    if (tree != null)
                    {
                        v.CommandGather(tree);
                    }
                    else
                    {
                        v.CommandMoveTo(cmd.localWoodcutter.transform.position + cmd.localWoodcutter.transform.forward * 2.5f);
                        InventoryHUD.ShowStatusMessage($"{v.name} assigned to Woodcutter (no nearby mature trees).", 2.2f);
                    }
                }
                else
                {
                    InventoryHUD.ShowStatusMessage("Woodcutter worker slots full!", 2.0f);
                }
            }
            else if (cmd.localStorage != null)
            {
                v.CommandAssignStorageHauler(cmd.localStorage);
            }
        }
    }

    public static void ExecuteLocal(SetTradeRuleCmd cmd)
    {
        if (cmd.localRule != null)
        {
            cmd.localRule.mode = cmd.newMode;
            cmd.localRule.reserveLimit = Mathf.Max(0, cmd.reserveLimit);
        }
    }

    public static void ExecuteLocal(MusterCmd cmd)
    {
        MusterManager mgr = cmd.localMusterManager != null ? cmd.localMusterManager : MusterManager.Instance;
        if (mgr == null) return;

        if (cmd.standDown)
        {
            mgr.StandDownAll();
        }
        else
        {
            mgr.BeginMusterTargeting();
        }
    }

    public static void ExecuteLocal(GarrisonCmd cmd)
    {
        if (cmd.localUnits == null || cmd.localDefense == null) return;
        CommandPulseFX.Spawn(cmd.localDefense.transform.position, CommandPulseKind.Work);
        for (int i = 0; i < cmd.localUnits.Length; i++)
        {
            RTSVillager v = cmd.localUnits[i];
            if (v != null && v.IsAlive)
            {
                v.CommandGarrisonTower(cmd.localDefense);
            }
        }
    }

    public static void ExecuteLocal(SetCitizenLoadoutCmd cmd)
    {
        if (cmd.localUnit == null || !cmd.localUnit.IsAlive) return;
        cmd.localUnit.ApplyCitizenLoadout(
            (CitizenWeaponType)Mathf.Clamp(cmd.weaponType, 0, 4),
            (CitizenShieldType)Mathf.Clamp(cmd.shieldType, 0, 1),
            (CitizenArmorType)Mathf.Clamp(cmd.armorType, 0, 3),
            cmd.isDrafted);
    }

    public static void ExecuteLocal(SetWorkshopConfigCmd cmd)
    {
        if (cmd.localShieldmaker != null)
        {
            if (cmd.changeRecipe) cmd.localShieldmaker.SelectRecipe((ShieldRecipeType)Mathf.Clamp(cmd.recipeIndex, 0, 1));
            if (cmd.changeLimit) cmd.localShieldmaker.SetProductionLimit(cmd.productionLimit);
        }
        if (cmd.localRefinery != null && cmd.changeRecipe)
        {
            cmd.localRefinery.SetTailorClothingMode(cmd.recipeIndex == 1);
        }
    }

    public static void ExecuteLocal(StartResearchCmd cmd)
    {
        if (TechManager.Instance != null && !string.IsNullOrEmpty(cmd.techId))
        {
            TechManager.Instance.StartResearchById(cmd.techId);
        }
    }

    public static string GetEntityId(Component c)
    {
        if (c == null) return string.Empty;
        SaveableEntity se = c.GetComponent<SaveableEntity>();
        return se != null ? se.Id : c.gameObject.name;
    }

    public static string[] CollectEntityIds(IReadOnlyList<RTSVillager> units)
    {
        if (units == null || units.Count == 0) return Array.Empty<string>();
        string[] ids = new string[units.Count];
        for (int i = 0; i < units.Count; i++)
        {
            ids[i] = GetEntityId(units[i]);
        }
        return ids;
    }
}
