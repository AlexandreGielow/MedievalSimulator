using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Saves and loads the entire village state (trees, landmarks, placed buildings,
/// inventories, villagers, and per-skill progression) as formatted JSON on disk.
/// Hotkeys: F5 = Quick Save, F9 = Quick Load.
/// </summary>
public class SaveGameManager : MonoBehaviour
{
    public static SaveGameManager Instance { get; private set; }

    [Header("Building Blueprint Registry")]
    public List<BuildingDefinition> buildingDefinitions = new List<BuildingDefinition>();

    [Header("References")]
    public Inventory stockpileInventory;
    public Transform placedBuildingsParent;

    public string SaveFilePath => Path.Combine(Application.persistentDataPath, "savegame.json");

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResolveReferences();
    }

    private void Start()
    {
        ResolveReferences();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.f5Key.wasPressedThisFrame)
        {
            SaveGame();
        }
        else if (keyboard.f9Key.wasPressedThisFrame)
        {
            LoadGame();
        }
    }

    public bool HasSaveFile()
    {
        return File.Exists(SaveFilePath);
    }

    public void SaveGame()
    {
        ResolveReferences();

        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindFirstObjectByType<TimeManager>();
        ImmigrationManager imm = ImmigrationManager.Instance != null ? ImmigrationManager.Instance : FindFirstObjectByType<ImmigrationManager>();

        SaveData data = new SaveData
        {
            saveVersion = "1.2",
            savedAtUtc = DateTime.UtcNow.ToString("o"),
            currentMonth = tm != null ? tm.currentMonth : 1,
            currentDay = tm != null ? tm.currentDay : 1,
            timeOfDay = tm != null ? tm.timeOfDay : 0.45f,
            nextVillagerNumber = imm != null ? imm.NextVillagerNumber : 4
        };

        // 1. Global stockpile summary (Woodpile inventory).
        if (stockpileInventory != null)
        {
            data.globalResources = CaptureInventory(stockpileInventory);
        }

        // 2. All harvestable resource nodes (trees, stone boulders, iron veins — include inactive).
        HarvestableNode[] nodes = FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode node = nodes[i];
            SaveableEntity entity = node.GetComponent<SaveableEntity>();
            if (entity == null)
            {
                continue;
            }

            data.trees.Add(new TreeSaveData
            {
                id = entity.Id,
                remainingLogs = node.remainingYield,
                isActive = node.gameObject.activeSelf && !node.IsDepleted
            });
        }

        // 3. Scene landmarks & player-placed buildings.
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < landmarks.Length; i++)
        {
            LandmarkInfo landmark = landmarks[i];
            SaveableEntity entity = landmark.GetComponent<SaveableEntity>();
            if (entity == null)
            {
                entity = landmark.gameObject.AddComponent<SaveableEntity>();
                entity.EnsureId();
            }

            EntityLevel lvl = landmark.GetComponent<EntityLevel>();
            Inventory inv = landmark.GetComponent<Inventory>();
            DefensiveStructure defense = landmark.GetComponent<DefensiveStructure>();

            data.buildings.Add(new BuildingSaveData
            {
                id = entity.Id,
                buildingDefinitionName = landmark.buildingDefinitionName ?? string.Empty,
                isPlacedBuilding = landmark.isPlacedBuilding,
                position = landmark.transform.position,
                rotation = landmark.transform.rotation,
                level = lvl != null ? lvl.level : 1,
                inventory = inv != null ? CaptureInventory(inv) : new List<ResourceEntryData>(),
                hasDefenseState = defense != null,
                currentHealth = defense != null ? defense.currentHealth : 0,
                isGateOpen = defense != null && defense.isOpen
            });
        }

        // 4. Villagers (Transform, carried Inventory, VillagerSkills).
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager villager = villagers[i];
            SaveableEntity entity = villager.GetComponent<SaveableEntity>();
            if (entity == null)
            {
                continue;
            }

            Inventory vInv = villager.GetComponent<Inventory>();
            VillagerSkills vSkills = villager.GetComponent<VillagerSkills>();

            data.villagers.Add(new VillagerSaveData
            {
                id = entity.Id,
                villagerName = villager.name,
                isDynamicallySpawned = villager.isDynamicallySpawned,
                assignedHouseId = villager.assignedHouseId ?? string.Empty,
                tunicMaterialIndex = villager.tunicMaterialIndex,
                position = villager.transform.position,
                rotation = villager.transform.rotation,
                carryingInventory = vInv != null ? CaptureInventory(vInv) : new List<ResourceEntryData>(),
                skills = vSkills != null ? CaptureSkills(vSkills) : new List<SkillSaveData>()
            });
        }

        try
        {
            string json = JsonUtility.ToJson(data, true);
            string dir = Path.GetDirectoryName(SaveFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(SaveFilePath, json);
            Debug.Log($"[SaveGameManager] Saved game to: {SaveFilePath}");
            InventoryHUD.ShowStatusMessage("Game saved!", 2f);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Failed to save game: {ex.Message}");
            InventoryHUD.ShowStatusMessage("Save failed!", 2f);
        }
    }

    public void LoadGame()
    {
        if (!File.Exists(SaveFilePath))
        {
            Debug.LogWarning($"[SaveGameManager] No save file found at: {SaveFilePath}");
            InventoryHUD.ShowStatusMessage("No save file found!", 2f);
            return;
        }

        ResolveReferences();

        SaveData data;
        try
        {
            string json = File.ReadAllText(SaveFilePath);
            data = JsonUtility.FromJson<SaveData>(json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Failed to read save file: {ex.Message}");
            InventoryHUD.ShowStatusMessage("Load failed!", 2f);
            return;
        }

        if (data == null)
        {
            InventoryHUD.ShowStatusMessage("Invalid save file!", 2f);
            return;
        }

        // Cancel active placement & clear UI selections before modifying scene objects.
        if (BuildingPlacer.Instance != null)
        {
            BuildingPlacer.Instance.CancelPlacement();
        }

        RTSUnitSelector selector = FindFirstObjectByType<RTSUnitSelector>();
        if (selector != null)
        {
            selector.ClearAllSelections();
        }

        RestoreTrees(data.trees);
        RestoreBuildings(data.buildings);
        RestoreVillagers(data.villagers, data.nextVillagerNumber);

        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindFirstObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.SetDateAndTime(
                data.currentMonth > 0 ? data.currentMonth : 1,
                data.currentDay > 0 ? data.currentDay : 1,
                data.timeOfDay);
        }

        DayNightController dnc = DayNightController.Instance != null
            ? DayNightController.Instance
            : FindFirstObjectByType<DayNightController>();
        if (dnc != null)
        {
            dnc.ApplyLightingImmediate();
        }

        ImmigrationManager.NotifyStateChanged();

        Debug.Log($"[SaveGameManager] Loaded game from: {SaveFilePath}");
        InventoryHUD.ShowStatusMessage("Game loaded!", 2f);
    }

    private void RestoreTrees(List<TreeSaveData> savedTrees)
    {
        if (savedTrees == null)
        {
            return;
        }

        Dictionary<string, HarvestableNode> sceneNodes = new Dictionary<string, HarvestableNode>();
        HarvestableNode[] allNodes = FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allNodes.Length; i++)
        {
            SaveableEntity entity = allNodes[i].GetComponent<SaveableEntity>();
            if (entity != null && !string.IsNullOrEmpty(entity.Id))
            {
                sceneNodes[entity.Id] = allNodes[i];
            }
        }

        for (int i = 0; i < savedTrees.Count; i++)
        {
            TreeSaveData saved = savedTrees[i];
            if (saved != null && sceneNodes.TryGetValue(saved.id, out HarvestableNode node))
            {
                node.RestoreState(saved.remainingLogs, saved.isActive);
            }
        }
    }

    private void RestoreBuildings(List<BuildingSaveData> savedBuildings)
    {
        if (savedBuildings == null)
        {
            return;
        }

        // Collect existing scene landmarks and destroy any previously player-placed buildings.
        Dictionary<string, LandmarkInfo> sceneLandmarks = new Dictionary<string, LandmarkInfo>();
        LandmarkInfo[] existingLandmarks = FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int i = 0; i < existingLandmarks.Length; i++)
        {
            LandmarkInfo lm = existingLandmarks[i];
            if (lm.isPlacedBuilding)
            {
                Destroy(lm.gameObject);
                continue;
            }

            SaveableEntity entity = lm.GetComponent<SaveableEntity>();
            if (entity != null && !string.IsNullOrEmpty(entity.Id))
            {
                sceneLandmarks[entity.Id] = lm;
            }
        }

        EnsurePlacedBuildingsParent();

        for (int i = 0; i < savedBuildings.Count; i++)
        {
            BuildingSaveData saved = savedBuildings[i];
            if (saved == null)
            {
                continue;
            }

            if (!saved.isPlacedBuilding && sceneLandmarks.TryGetValue(saved.id, out LandmarkInfo sceneLandmark))
            {
                ApplyBuildingState(sceneLandmark.gameObject, saved);
                continue;
            }

            if (saved.isPlacedBuilding)
            {
                BuildingDefinition def = FindBuildingDefinition(saved.buildingDefinitionName);
                if (def == null || def.prefab == null)
                {
                    Debug.LogWarning($"[SaveGameManager] Missing BuildingDefinition '{saved.buildingDefinitionName}' for saved building '{saved.id}'.");
                    continue;
                }

                GameObject spawned = Instantiate(def.prefab, saved.position, saved.rotation, placedBuildingsParent);
                spawned.name = def.buildingName;

                SaveableEntity entity = spawned.GetComponent<SaveableEntity>();
                if (entity == null)
                {
                    entity = spawned.AddComponent<SaveableEntity>();
                }

                entity.SetId(saved.id);

                LandmarkInfo lm = spawned.GetComponent<LandmarkInfo>();
                if (lm == null)
                {
                    lm = spawned.AddComponent<LandmarkInfo>();
                }

                lm.displayName = def.buildingName;
                lm.buildingDefinitionName = def.buildingName;
                lm.isPlacedBuilding = true;
                lm.stockpileInventory = stockpileInventory;

                ApplyBuildingState(spawned, saved);
            }
        }
    }

    private void ApplyBuildingState(GameObject buildingObj, BuildingSaveData saved)
    {
        // Restore EntityLevel first so LandmarkInfo updates maxCapacity before restoring Inventory.
        EntityLevel lvl = buildingObj.GetComponent<EntityLevel>();
        if (lvl != null)
        {
            lvl.SetLevelDirect(saved.level, 0);
        }

        Inventory inv = buildingObj.GetComponent<Inventory>();
        if (inv != null && saved.inventory != null)
        {
            inv.LoadEntries(saved.inventory);
        }

        DefensiveStructure defense = buildingObj.GetComponent<DefensiveStructure>();
        if (defense != null && saved.hasDefenseState)
        {
            defense.RestoreDefenseState(saved.currentHealth, saved.isGateOpen);
        }
    }

    private void RestoreVillagers(List<VillagerSaveData> savedVillagers, int savedNextVillagerNumber)
    {
        if (savedVillagers == null)
        {
            return;
        }

        // Index all houses by SaveableEntity ID and clear old resident assignments before relinking.
        Dictionary<string, HouseBuilding> housesById = new Dictionary<string, HouseBuilding>();
        HouseBuilding[] allHouses = FindObjectsByType<HouseBuilding>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allHouses.Length; i++)
        {
            allHouses[i].ClearResidents();
            SaveableEntity houseEntity = allHouses[i].GetComponent<SaveableEntity>();
            if (houseEntity != null && !string.IsNullOrEmpty(houseEntity.Id))
            {
                housesById[houseEntity.Id] = allHouses[i];
            }
        }

        // Keep pre-placed starter villagers; destroy previously dynamically-spawned immigrants.
        Dictionary<string, RTSVillager> sceneVillagers = new Dictionary<string, RTSVillager>();
        RTSVillager[] existingVillagers = FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < existingVillagers.Length; i++)
        {
            RTSVillager v = existingVillagers[i];
            if (v.isDynamicallySpawned)
            {
                Destroy(v.gameObject);
                continue;
            }

            v.assignedHouseId = string.Empty;
            SaveableEntity entity = v.GetComponent<SaveableEntity>();
            if (entity != null && !string.IsNullOrEmpty(entity.Id))
            {
                sceneVillagers[entity.Id] = v;
            }
        }

        ImmigrationManager imm = ImmigrationManager.Instance != null
            ? ImmigrationManager.Instance
            : FindFirstObjectByType<ImmigrationManager>();

        for (int i = 0; i < savedVillagers.Count; i++)
        {
            VillagerSaveData saved = savedVillagers[i];
            if (saved == null)
            {
                continue;
            }

            RTSVillager villager = null;
            if (!saved.isDynamicallySpawned && sceneVillagers.TryGetValue(saved.id, out RTSVillager existing))
            {
                villager = existing;
            }
            else if (saved.isDynamicallySpawned && imm != null)
            {
                villager = imm.SpawnSavedDynamicVillager(
                    saved.villagerName,
                    saved.id,
                    saved.position,
                    saved.rotation,
                    saved.tunicMaterialIndex);
            }

            if (villager == null)
            {
                continue;
            }

            // Restore skills first so carry capacity scales before restoring carried inventory.
            VillagerSkills skills = villager.GetComponent<VillagerSkills>();
            if (skills != null && saved.skills != null)
            {
                skills.LoadSkills(saved.skills);
            }

            Inventory inv = villager.GetComponent<Inventory>();
            if (inv != null && saved.carryingInventory != null)
            {
                inv.LoadEntries(saved.carryingInventory);
            }

            villager.assignedHouseId = saved.assignedHouseId ?? string.Empty;
            if (!string.IsNullOrEmpty(villager.assignedHouseId) &&
                housesById.TryGetValue(villager.assignedHouseId, out HouseBuilding house))
            {
                house.TryAssignResident(villager);
            }

            // Teleport cleanly via NavMeshAgent.Warp and reset to Idle.
            villager.ResetToIdleAfterLoad(saved.position, saved.rotation);
        }

        if (imm != null && savedNextVillagerNumber > 0)
        {
            imm.NextVillagerNumber = savedNextVillagerNumber;
        }
    }

    private BuildingDefinition FindBuildingDefinition(string defName)
    {
        if (string.IsNullOrEmpty(defName))
        {
            return null;
        }

        for (int i = 0; i < buildingDefinitions.Count; i++)
        {
            BuildingDefinition def = buildingDefinitions[i];
            if (def != null && (def.buildingName == defName || def.name == defName))
            {
                return def;
            }
        }

        return null;
    }

    private static List<ResourceEntryData> CaptureInventory(Inventory inv)
    {
        List<ResourceEntryData> list = new List<ResourceEntryData>();
        foreach (ResourceType res in Enum.GetValues(typeof(ResourceType)))
        {
            int amt = inv.GetAmount(res);
            if (amt > 0)
            {
                list.Add(new ResourceEntryData { type = res, amount = amt });
            }
        }

        return list;
    }

    private static List<SkillSaveData> CaptureSkills(VillagerSkills skills)
    {
        List<SkillSaveData> list = new List<SkillSaveData>();
        foreach (SkillType skill in Enum.GetValues(typeof(SkillType)))
        {
            VillagerSkills.SkillProgress prog = skills.GetProgress(skill);
            list.Add(new SkillSaveData
            {
                skill = skill,
                level = prog.level,
                currentXp = prog.currentXp,
                xpToNextLevel = prog.xpToNextLevel
            });
        }

        return list;
    }

    private void EnsurePlacedBuildingsParent()
    {
        if (placedBuildingsParent != null)
        {
            return;
        }

        GameObject existing = GameObject.Find("PlacedBuildings");
        if (existing != null)
        {
            placedBuildingsParent = existing.transform;
            return;
        }

        placedBuildingsParent = new GameObject("PlacedBuildings").transform;
    }

    private void ResolveReferences()
    {
        if (stockpileInventory == null)
        {
            GameObject wp = GameObject.Find("Woodpile");
            if (wp != null)
            {
                stockpileInventory = wp.GetComponent<Inventory>();
            }
        }

        if (buildingDefinitions == null || buildingDefinitions.Count == 0)
        {
            BuildBarHUD bar = FindFirstObjectByType<BuildBarHUD>();
            if (bar != null && bar.buildings != null && bar.buildings.Count > 0)
            {
                buildingDefinitions = new List<BuildingDefinition>(bar.buildings);
            }
        }
    }
}
