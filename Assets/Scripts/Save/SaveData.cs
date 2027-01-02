using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class SaveData
{
    public string saveVersion = "1.3";
    public string saveName = string.Empty;
    public string mapId = "river_valley";
    public string mapSceneName = "SampleScene";
    public string mapDisplayName = "River Valley (480x480)";
    public string savedAtUtc;
    public int currentMonth = 1;
    public int currentDay = 1;
    public float timeOfDay = 0.45f;
    public int currentWeather = 0;
    public float weatherTimerDays = 0.85f;
    public int nextVillagerNumber = 4;
    public int taxLevel = 2;
    public bool hasUnpaidUpkeep = false;
    public int monthsSinceLastImmigrant = 0;
    public int daysSinceLastImmigrant = 0;
    public int raidWaveNumber = 0;
    public float daysUntilNextRaid = 4.0f;
    public int keepLevel = 1;
    public int keepHealth = 400;
    public int totalRaidersDefeated = 0;
    public int peakPopulation = 3;
    public bool endlessMode = false;
    public List<ResourceEntryData> globalResources = new List<ResourceEntryData>();
    public List<TreeSaveData> trees = new List<TreeSaveData>();
    public List<PlantedTreeSaveData> plantedTrees = new List<PlantedTreeSaveData>();
    public List<BuildingSaveData> buildings = new List<BuildingSaveData>();
    public List<VillagerSaveData> villagers = new List<VillagerSaveData>();
    public List<string> unlockedTechIds = new List<string>();
    public string activeTechId = string.Empty;
    public float activeTechProgress = 0f;
    public List<RoadStrokeSaveData> roadStrokes = new List<RoadStrokeSaveData>();
    public List<SiegeUnitSaveData> siegeUnits = new List<SiegeUnitSaveData>();
    public List<EnemyUnitSaveData> enemies = new List<EnemyUnitSaveData>();
    public List<DroppedLootPileSaveData> droppedLootPiles = new List<DroppedLootPileSaveData>();
    public string fogExploredBase64 = string.Empty;
    public string pacingProfileName = "Single-Player";
}

[Serializable]
public class SiegeUnitSaveData
{
    public string id;
    public int engineType;
    public int factionId;
    public int unitTier = 1;
    public Vector3 position;
    public Quaternion rotation;
    public int currentHealth;
    public int maxHealth;
}

[Serializable]
public class EnemyUnitSaveData
{
    public int raiderRole;
    public int unitTier = 1;
    public bool isSiegeRam;
    public bool isLootCarrier;
    public int carriedLootType;
    public int carriedLootAmount;
    public Vector3 extractionPoint;
    public int factionId = FactionUtility.RaiderFactionId;
    public Vector3 position;
    public Quaternion rotation;
    public int currentHealth;
    public int maxHealth;
}

[Serializable]
public class DroppedLootPileSaveData
{
    public Vector3 position;
    public int resourceType;
    public int amount;
}

[Serializable]
public class RoadStrokeSaveData
{
    public Vector3 start;
    public Vector3 end;
    public float width;
    public bool isStoneRoad;
}

[Serializable]
public class TreeSaveData
{
    public string id;
    public int remainingLogs;
    public bool isActive;
}

[Serializable]
public class PlantedTreeSaveData
{
    public string id;
    public Vector3 position;
    public Quaternion rotation;
    public float growthDaysElapsed;
    public int remainingYield;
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
    public bool hasFarmState;
    public float farmGrowthProgress;
    public int farmYield;
    public bool hasBlacksmithState;
    public int blacksmithRecipe;
    public bool blacksmithCraftingActive;
    public float blacksmithProgress;
    public int blacksmithLimit;
    public int blacksmithMinSource;
    public List<ResourceEntryData> blacksmithInputStock = new List<ResourceEntryData>();
    public bool hasArmorerState;
    public int armorerRecipe;
    public bool armorerActive;
    public float armorerProgress;
    public int armorerLimit;
    public int armorerMinSource;
    public List<ResourceEntryData> armorerInputStock = new List<ResourceEntryData>();
    public bool hasShieldmakerState;
    public int shieldmakerRecipe;
    public bool shieldmakerActive;
    public float shieldmakerProgress;
    public int shieldmakerLimit;
    public int shieldmakerMinSource;
    public List<ResourceEntryData> shieldmakerInputStock = new List<ResourceEntryData>();
    public bool hasRefineryState;
    public bool refineryActive;
    public float refineryProgress;
    public int refineryLimit;
    public int refineryMinSource;
    public List<ResourceEntryData> refineryInputStock = new List<ResourceEntryData>();
    public bool hasFishermanHutState;
    public float fishermanProgress;
    public bool hasForesterLodgeState;
    public int foresterTreesPlanted;
    public bool hasMiningPitState;
    public bool miningPitActivated;
    public int miningPitResource;
    public bool hasTradingPostState;
    public bool tradingMerchantPresent;
    public float tradingStateTimerDays;
    public int tradingMerchantGold;
    public int tradingMerchantIron;
    public int tradingMerchantFood;
    public bool hasHouseState;
    public List<string> residentIds = new List<string>();
    public bool hasBackyardOrchard;
    public int backyardExtensionType;
    public float orchardGrowthProgress;
    public bool orchardHarvestReady;
    public int orchardApplesRemaining;
    public bool orchardHarvestedThisAutumn;
    public bool isUnderConstruction;
    public float constructionProgress;
    public float constructionRequiredSeconds;
    public bool isUpgrading;
    public float upgradeProgress;
}

[Serializable]
public class VillagerSaveData
{
    public string id;
    public string villagerName;
    public bool isDynamicallySpawned;
    public string assignedHouseId;
    public string assignedExtensionId;
    public string assignedWorkplaceId;
    public int equipWeapon;
    public int equipShield;
    public int equipArmor;
    public bool isDrafted;
    public int tunicMaterialIndex = -1;
    public Vector3 position;
    public Quaternion rotation;
    public bool hasHealthState;
    public int currentHealth;
    public int maxHealth;
    public float stamina = 100f;
    public bool isMustered;
    public bool isHoldingPosition;
    public int committedBranch;
    public bool isMounted;
    public bool hasShield;
    public bool hasCartUpgrade;
    public int pendingMilitaryBranch;
    public bool pendingShield;
    public int armorTier;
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
