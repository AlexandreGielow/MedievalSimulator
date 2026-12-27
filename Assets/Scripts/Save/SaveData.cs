using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class SaveData
{
    public string saveVersion = "1.2";
    public string savedAtUtc;
    public int currentMonth = 1;
    public int currentDay = 1;
    public float timeOfDay = 0.45f;
    public int nextVillagerNumber = 4;
    public List<ResourceEntryData> globalResources = new List<ResourceEntryData>();
    public List<TreeSaveData> trees = new List<TreeSaveData>();
    public List<BuildingSaveData> buildings = new List<BuildingSaveData>();
    public List<VillagerSaveData> villagers = new List<VillagerSaveData>();
}

[Serializable]
public class TreeSaveData
{
    public string id;
    public int remainingLogs;
    public bool isActive;
}

[Serializable]
public class BuildingSaveData
{
    public string id;
    public string buildingDefinitionName;
    public bool isPlacedBuilding;
    public Vector3 position;
    public Quaternion rotation;
    public int level;
    public List<ResourceEntryData> inventory = new List<ResourceEntryData>();
    public bool hasDefenseState;
    public int currentHealth;
    public bool isGateOpen;
}

[Serializable]
public class VillagerSaveData
{
    public string id;
    public string villagerName;
    public bool isDynamicallySpawned;
    public string assignedHouseId;
    public int tunicMaterialIndex = -1;
    public Vector3 position;
    public Quaternion rotation;
    public List<ResourceEntryData> carryingInventory = new List<ResourceEntryData>();
    public List<SkillSaveData> skills = new List<SkillSaveData>();
}

[Serializable]
public class SkillSaveData
{
    public SkillType skill;
    public int level;
    public int currentXp;
    public int xpToNextLevel;
}

[Serializable]
public class ResourceEntryData
{
    public ResourceType type;
    public int amount;
}
