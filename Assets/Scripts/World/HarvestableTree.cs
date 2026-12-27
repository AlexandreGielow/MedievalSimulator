using UnityEngine;

/// <summary>
/// Tree specialization of HarvestableNode (Wood / Woodcutting).
/// Keeps existing Tree_1–Tree_7 components and references compatible.
/// </summary>
public class HarvestableTree : HarvestableNode
{
    public int remainingLogs
    {
        get => remainingYield;
        set => remainingYield = value;
    }

    protected override void Awake()
    {
        resourceType = ResourceType.Wood;
        requiredSkill = SkillType.Woodcutting;
        base.Awake();
    }

    public bool HarvestLog()
    {
        return HarvestOne();
    }
}
