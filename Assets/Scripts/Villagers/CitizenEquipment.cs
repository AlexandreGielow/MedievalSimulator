using System;

public enum CitizenWeaponType
{
    None = 0,
    Sword = 1,
    Spear = 2,
    Bow = 3,
    Crossbow = 4
}

public enum CitizenShieldType
{
    None = 0,
    WoodenShield = 1
}

public enum CitizenArmorType
{
    None = 0,
    Leather = 1,
    Mail = 2,
    Plate = 3
}

/// <summary>
/// Persisted per-citizen militia loadout model. In peace mode, citizens wear civilian clothes
/// and tend their household backyard extension; when drafted (isDrafted == true), they equip
/// their weapon on ToolAnchor, shield on ShieldAnchor, and armor overlay.
/// </summary>
[Serializable]
public class CitizenEquipment
{
    public CitizenWeaponType weaponType = CitizenWeaponType.None;
    public CitizenShieldType shieldType = CitizenShieldType.None;
    public CitizenArmorType armorType = CitizenArmorType.None;
    public bool isDrafted = false;

    public bool HasAnyGear =>
        weaponType != CitizenWeaponType.None ||
        shieldType != CitizenShieldType.None ||
        armorType != CitizenArmorType.None;

    public ToolType ToToolType()
    {
        switch (weaponType)
        {
            case CitizenWeaponType.Sword:    return ToolType.Sword;
            case CitizenWeaponType.Spear:    return ToolType.Spear;
            case CitizenWeaponType.Bow:      return ToolType.Bow;
            case CitizenWeaponType.Crossbow: return ToolType.Crossbow;
            default:                         return ToolType.None;
        }
    }

    public static CitizenWeaponType FromMilitaryBranch(MilitaryBranch branch)
    {
        switch (branch)
        {
            case MilitaryBranch.Swordsman:   return CitizenWeaponType.Sword;
            case MilitaryBranch.Spearman:    return CitizenWeaponType.Spear;
            case MilitaryBranch.Archer:      return CitizenWeaponType.Bow;
            case MilitaryBranch.Crossbowman: return CitizenWeaponType.Crossbow;
            default:                         return CitizenWeaponType.None;
        }
    }

    public string GetSummaryLabel()
    {
        string weapon = weaponType != CitizenWeaponType.None ? weaponType.ToString() : "Unarmed";
        string shield = shieldType != CitizenShieldType.None ? " + Shield" : string.Empty;
        string armor = armorType != CitizenArmorType.None ? $" ({armorType})" : string.Empty;
        string status = isDrafted ? "[Drafted]" : "[Peace]";
        return $"{weapon}{shield}{armor} {status}";
    }
}
