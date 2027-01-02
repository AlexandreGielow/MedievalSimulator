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
    public GameObject plantedTreePrefab;

    [Header("Auto-Save")]
    public const string PrefAutoSaveEnabled = "MS_AutoSave_Enabled";
    public const string PrefAutoSaveMinutes = "MS_AutoSave_Minutes";
    public bool autoSaveEnabled = true;
    [Min(1f)] public float autoSaveIntervalMinutes = 5f;
    private float _autoSaveTimer;

    public string SaveFilePath => Path.Combine(Application.persistentDataPath, "savegame.json");
    public string AutoSaveFilePath => Path.Combine(Application.persistentDataPath, "autosave.json");
    public string SavesDirectory => Path.Combine(Application.persistentDataPath, "Saves");

    public struct SaveSlotInfo
    {
        public string filePath;
        public string saveName;
        public string mapId;
        public string mapSceneName;
        public string mapDisplayName;
        public string savedAtDisplay;
        public long savedAtUtcTicks;
        public int currentMonth;
        public int currentDay;
        public int villagerCount;
        public string pacingProfileName;
        public bool isQuickSave;
        public bool isAutoSave;
    }

    [Serializable]
    private class SaveSlotHeaderProbe
    {
        public string saveName;
        public string mapId;
        public string mapSceneName;
        public string mapDisplayName;
        public string savedAtUtc;
        public int currentMonth = 1;
        public int currentDay = 1;
        public string pacingProfileName = "Single-Player";
        public List<VillagerSaveData> villagers;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        autoSaveEnabled = PlayerPrefs.GetInt(PrefAutoSaveEnabled, 1) != 0;
        autoSaveIntervalMinutes = Mathf.Clamp(PlayerPrefs.GetFloat(PrefAutoSaveMinutes, 5f), 1f, 30f);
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
        if (keyboard != null)
        {
            if (keyboard.f5Key.wasPressedThisFrame)
            {
                SaveGame();
            }
            else if (keyboard.f9Key.wasPressedThisFrame)
            {
                LoadGame();
            }
        }

        TickPeriodicAutoSave();
    }

    public void SetAutoSaveConfig(bool enabled, float intervalMinutes, bool persist = true)
    {
        autoSaveEnabled = enabled;
        autoSaveIntervalMinutes = Mathf.Clamp(intervalMinutes, 1f, 30f);
        _autoSaveTimer = 0f;
        if (persist)
        {
            PlayerPrefs.SetInt(PrefAutoSaveEnabled, autoSaveEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(PrefAutoSaveMinutes, autoSaveIntervalMinutes);
            PlayerPrefs.Save();
        }
    }

    private void TickPeriodicAutoSave()
    {
        if (!autoSaveEnabled) return;
        if (TitleScreenHUD.IsTitleActive) return;

        // Host-only in Co-op/LAN (never autosave while a guest client).
        if (CoopSessionManager.Instance != null && CoopSessionManager.Instance.Role == CoopSessionRole.Client)
        {
            return;
        }

        _autoSaveTimer += Time.unscaledDeltaTime;
        float intervalSec = Mathf.Max(60f, autoSaveIntervalMinutes * 60f);
        if (_autoSaveTimer < intervalSec) return;

        // Defer gently if the player is currently mid-placement, painting roads, or in the pause menu.
        if (BuildingPlacer.IsAnyPlacing || DirtRoadSystem.IsPaintingRoads || SettingsMenuHUD.IsMenuOpen)
        {
            return;
        }

        _autoSaveTimer = 0f;
        SaveAutoSaveSlot();
    }

    public void SaveAutoSaveSlot()
    {
        SaveData data = CaptureSaveData("Auto Save");
        if (data == null) return;

        try
        {
            string json = JsonUtility.ToJson(data, false);
            WriteAtomicText(AutoSaveFilePath, json);

            VillageToastHUD.Push("Game auto-saved", "Saved to Auto Save", ToastCategory.Info, duration: 3.5f, dedupeKey: "autosave_toast", dedupeCooldownSeconds: 10f);
            Debug.Log($"[SaveGameManager] Auto-saved to: {AutoSaveFilePath}");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveGameManager] Auto-save failed: {ex.Message}");
        }
    }

    public bool HasSaveFile()
    {
        if (File.Exists(SaveFilePath) || File.Exists(AutoSaveFilePath))
        {
            return true;
        }

        if (Directory.Exists(SavesDirectory))
        {
            try
            {
                string[] files = Directory.GetFiles(SavesDirectory, "*.json");
                if (files != null && files.Length > 0) return true;
            }
            catch
            {
                // Ignore IO errors while probing saves folder.
            }
        }

        return false;
    }

    public string GetDefaultNewSaveName()
    {
        MapCatalog.MapEntry map = MapCatalog.GetCurrentMap();
        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindAnyObjectByType<TimeManager>();
        int m = tm != null ? tm.currentMonth : 1;
        int d = tm != null ? tm.currentDay : 1;
        string shortMap = map.displayName;
        int paren = shortMap.IndexOf('(');
        if (paren > 0) shortMap = shortMap.Substring(0, paren).Trim();
        return $"{shortMap} - M{m} D{d}";
    }

    public List<SaveSlotInfo> ListSaveSlots()
    {
        List<SaveSlotInfo> slots = new List<SaveSlotInfo>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        TryAddSlotInfo(SaveFilePath, isQuickSave: true, isAutoSave: false, slots, seen);
        TryAddSlotInfo(AutoSaveFilePath, isQuickSave: false, isAutoSave: true, slots, seen);

        if (Directory.Exists(SavesDirectory))
        {
            try
            {
                string[] files = Directory.GetFiles(SavesDirectory, "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    TryAddSlotInfo(files[i], isQuickSave: false, isAutoSave: false, slots, seen);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveGameManager] Failed to list saves folder: {ex.Message}");
            }
        }

        slots.Sort((a, b) => b.savedAtUtcTicks.CompareTo(a.savedAtUtcTicks));
        return slots;
    }

    public bool SaveToNamedSlot(string slotName, string overwriteFilePath = null)
    {
        string cleanDisplayName = string.IsNullOrWhiteSpace(slotName) ? GetDefaultNewSaveName() : slotName.Trim();
        if (cleanDisplayName.Length > 48) cleanDisplayName = cleanDisplayName.Substring(0, 48).Trim();

        SaveData data = CaptureSaveData(cleanDisplayName);
        if (data == null) return false;

        string targetPath = overwriteFilePath;
        if (string.IsNullOrEmpty(targetPath))
        {
            string safeFile = SanitizeFileName(cleanDisplayName);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            targetPath = Path.Combine(SavesDirectory, $"{safeFile}_{stamp}.json");
        }

        try
        {
            string json = JsonUtility.ToJson(data, true);
            WriteAtomicText(targetPath, json);
            Debug.Log($"[SaveGameManager] Saved slot '{cleanDisplayName}' to: {targetPath}");
            InventoryHUD.ShowStatusMessage($"Saved: {cleanDisplayName}", 2.5f);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Failed to save slot '{cleanDisplayName}': {ex.Message}");
            InventoryHUD.ShowStatusMessage("Save failed!", 2f);
            return false;
        }
    }

    public bool DeleteSaveSlot(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;

        try
        {
            File.Delete(filePath);
            Debug.Log($"[SaveGameManager] Deleted save slot: {filePath}");
            InventoryHUD.ShowStatusMessage("Save deleted.", 2f);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Failed to delete save slot '{filePath}': {ex.Message}");
            return false;
        }
    }

    public void SaveGame()
    {
        SaveData data = CaptureSaveData("Quick Save");
        if (data == null) return;

        try
        {
            string json = JsonUtility.ToJson(data, true);
            WriteAtomicText(SaveFilePath, json);
            Debug.Log($"[SaveGameManager] Saved game to: {SaveFilePath}");
            InventoryHUD.ShowStatusMessage("Quick-saved!", 2f);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Failed to save game: {ex.Message}");
            InventoryHUD.ShowStatusMessage("Save failed!", 2f);
        }
    }

    private static void WriteAtomicText(string targetPath, string content)
    {
        string dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tmpPath = targetPath + ".tmp";
        File.WriteAllText(tmpPath, content);
        if (File.Exists(targetPath)) File.Delete(targetPath);
        File.Move(tmpPath, targetPath);
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "save";
        char[] invalid = Path.GetInvalidFileNameChars();
        System.Text.StringBuilder sb = new System.Text.StringBuilder(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            bool bad = c == ' ' || c == '.';
            if (!bad)
            {
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j]) { bad = true; break; }
                }
            }
            sb.Append(bad ? '_' : c);
        }
        string result = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(result) ? "save" : result;
    }

    private static void TryAddSlotInfo(string filePath, bool isQuickSave, bool isAutoSave, List<SaveSlotInfo> list, HashSet<string> seen)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
        string full = Path.GetFullPath(filePath);
        if (!seen.Add(full)) return;

        try
        {
            string json = File.ReadAllText(full);
            SaveSlotHeaderProbe probe = JsonUtility.FromJson<SaveSlotHeaderProbe>(json);
            DateTime fileUtc = File.GetLastWriteTimeUtc(full);
            DateTime parsedUtc = fileUtc;
            if (probe != null && !string.IsNullOrEmpty(probe.savedAtUtc) &&
                DateTime.TryParse(probe.savedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime dt))
            {
                parsedUtc = dt.ToUniversalTime();
            }

            MapCatalog.MapEntry map = MapCatalog.FindByIdOrScene(probe?.mapId, probe?.mapSceneName);
            string displayName = probe != null && !string.IsNullOrWhiteSpace(probe.saveName)
                ? probe.saveName.Trim()
                : (isQuickSave ? "Quick Save" : (isAutoSave ? "Auto Save" : Path.GetFileNameWithoutExtension(full)));

            list.Add(new SaveSlotInfo
            {
                filePath = full,
                saveName = displayName,
                mapId = !string.IsNullOrEmpty(probe?.mapId) ? probe.mapId : map.mapId,
                mapSceneName = !string.IsNullOrEmpty(probe?.mapSceneName) ? probe.mapSceneName : map.sceneName,
                mapDisplayName = !string.IsNullOrEmpty(probe?.mapDisplayName) ? probe.mapDisplayName : map.displayName,
                savedAtDisplay = parsedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                savedAtUtcTicks = parsedUtc.Ticks,
                currentMonth = probe != null ? Mathf.Max(1, probe.currentMonth) : 1,
                currentDay = probe != null ? Mathf.Max(1, probe.currentDay) : 1,
                villagerCount = probe != null && probe.villagers != null ? probe.villagers.Count : 0,
                pacingProfileName = !string.IsNullOrEmpty(probe?.pacingProfileName) ? probe.pacingProfileName : "Single-Player",
                isQuickSave = isQuickSave,
                isAutoSave = isAutoSave
            });
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveGameManager] Skipping unreadable save '{full}': {ex.Message}");
        }
    }

    /// <summary>
    /// Captures the entire live village state as compact single-line JSON for Co-op join-time snapshot sync.
    /// </summary>
    public string CaptureSnapshotJson()
    {
        SaveData data = CaptureSaveData();
        return data != null ? JsonUtility.ToJson(data, false) : string.Empty;
    }

    private SaveData CaptureSaveData(string saveDisplayName = "Quick Save")
    {
        ResolveReferences();

        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindAnyObjectByType<TimeManager>();
        ImmigrationManager imm = ImmigrationManager.Instance != null ? ImmigrationManager.Instance : FindAnyObjectByType<ImmigrationManager>();
        VillageApprovalManager approvalMgr = VillageApprovalManager.Instance != null ? VillageApprovalManager.Instance : FindAnyObjectByType<VillageApprovalManager>();
        RaidManager raidMgr = RaidManager.Instance != null ? RaidManager.Instance : FindAnyObjectByType<RaidManager>();

        WeatherManager wm = WeatherManager.Instance != null ? WeatherManager.Instance : FindAnyObjectByType<WeatherManager>();
        MapCatalog.MapEntry currentMap = MapCatalog.GetCurrentMap();

        SaveData data = new SaveData
        {
            saveVersion = "1.3",
            saveName = string.IsNullOrWhiteSpace(saveDisplayName) ? "Quick Save" : saveDisplayName.Trim(),
            mapId = currentMap.mapId,
            mapSceneName = currentMap.sceneName,
            mapDisplayName = currentMap.displayName,
            savedAtUtc = DateTime.UtcNow.ToString("o"),
            currentMonth = tm != null ? tm.currentMonth : 1,
            currentDay = tm != null ? tm.currentDay : 1,
            timeOfDay = tm != null ? tm.timeOfDay : 0.45f,
            currentWeather = wm != null ? (int)wm.CurrentWeather : 0,
            weatherTimerDays = wm != null ? wm.WeatherTimerDays : 0.85f,
            fogExploredBase64 = FogOfWarManager.Instance != null ? FogOfWarManager.Instance.CaptureExploredBase64() : string.Empty,
            pacingProfileName = GamePacingProfile.Active.profileName,
            nextVillagerNumber = imm != null ? imm.NextVillagerNumber : 4,
            taxLevel = approvalMgr != null ? (int)approvalMgr.currentTaxLevel : (int)TaxLevel.Normal,
            hasUnpaidUpkeep = approvalMgr != null && approvalMgr.HasUnpaidUpkeep,
            monthsSinceLastImmigrant = imm != null ? imm.MonthsSinceLastImmigrant : 0,
            daysSinceLastImmigrant = imm != null ? imm.DaysSinceLastImmigrant : 0,
            raidWaveNumber = raidMgr != null ? raidMgr.WaveNumber : 0,
            daysUntilNextRaid = raidMgr != null ? raidMgr.DaysUntilNextRaid : 4.0f,
            keepLevel = KeepBuilding.CurrentKeepLevel,
            keepHealth = KeepBuilding.Instance != null && KeepBuilding.Instance.health != null ? KeepBuilding.Instance.health.currentHealth : 400,
            totalRaidersDefeated = GameStateManager.Instance != null ? GameStateManager.Instance.TotalRaidersDefeated : 0,
            peakPopulation = GameStateManager.Instance != null ? GameStateManager.Instance.PeakPopulation : 3,
            endlessMode = GameStateManager.Instance != null && GameStateManager.Instance.IsEndlessMode
        };

        // 1. Global stockpile summary (Woodpile inventory).
        if (stockpileInventory != null)
        {
            data.globalResources = CaptureInventory(stockpileInventory);
        }

        // 2. All static harvestable resource nodes (trees, stone boulders, iron veins Ã¢â‚¬â€ include inactive)
        // and player-planted forestry saplings.
        HarvestableNode[] nodes = FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include);
        for (int i = 0; i < nodes.Length; i++)
        {
            HarvestableNode node = nodes[i];
            SaveableEntity entity = node.GetComponent<SaveableEntity>();
            if (entity == null)
            {
                continue;
            }

            PlantableTreeGrowth planted = node.GetComponent<PlantableTreeGrowth>();
            if (planted != null)
            {
                data.plantedTrees.Add(new PlantedTreeSaveData
                {
                    id = entity.Id,
                    position = node.transform.position,
                    rotation = node.transform.rotation,
                    growthDaysElapsed = planted.GrowthDaysElapsed,
                    remainingYield = node.remainingYield,
                    isActive = node.gameObject.activeSelf && !node.IsDepleted
                });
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
        LandmarkInfo[] landmarks = FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include);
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
            FarmFieldPlot farm = landmark.GetComponent<FarmFieldPlot>();
            HarvestableNode farmNode = farm != null ? farm.GetComponent<HarvestableNode>() : null;
            BlacksmithProduction blacksmith = landmark.GetComponent<BlacksmithProduction>();
            ArmorerProduction armorer = landmark.GetComponent<ArmorerProduction>();
            ShieldmakerProduction shieldmaker = landmark.GetComponent<ShieldmakerProduction>();
            RefineryProduction refinery = landmark.GetComponent<RefineryProduction>();
            FishermanHutBuilding fishermanHut = landmark.GetComponent<FishermanHutBuilding>();
            ForesterLodgeBuilding foresterLodge = landmark.GetComponent<ForesterLodgeBuilding>();
            MiningPitBuilding miningPit = landmark.GetComponent<MiningPitBuilding>();
            TradingPostBuilding tradingPost = landmark.GetComponent<TradingPostBuilding>();
            HouseBuilding house = landmark.GetComponent<HouseBuilding>();
            ConstructionSite construction = landmark.GetComponent<ConstructionSite>();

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
                isGateOpen = defense != null && defense.isOpen,
                hasFarmState = farm != null,
                farmGrowthProgress = farm != null ? farm.GrowthProgress : 0f,
                farmYield = farmNode != null ? farmNode.remainingYield : 0,
                hasBlacksmithState = blacksmith != null,
                blacksmithRecipe = blacksmith != null ? (int)blacksmith.activeRecipe : 0,
                blacksmithCraftingActive = blacksmith != null && blacksmith.IsCraftingActive,
                blacksmithProgress = blacksmith != null ? blacksmith.CraftingProgress : 0f,
                blacksmithLimit = blacksmith != null ? blacksmith.productionLimit : 0,
                blacksmithMinSource = blacksmith != null ? blacksmith.minSourceStock : 0,
                blacksmithInputStock = blacksmith != null ? blacksmith.CaptureLocalInputStock() : new List<ResourceEntryData>(),
                hasArmorerState = armorer != null,
                armorerRecipe = armorer != null ? (int)armorer.activeRecipe : 0,
                armorerActive = armorer != null && armorer.IsCraftingActive,
                armorerProgress = armorer != null ? armorer.CraftingProgress : 0f,
                armorerLimit = armorer != null ? armorer.productionLimit : 0,
                armorerMinSource = armorer != null ? armorer.minSourceStock : 0,
                armorerInputStock = armorer != null ? armorer.GetLocalInputStockCopy() : new List<ResourceEntryData>(),
                hasShieldmakerState = shieldmaker != null,
                shieldmakerRecipe = shieldmaker != null ? (int)shieldmaker.activeRecipe : 0,
                shieldmakerActive = shieldmaker != null && shieldmaker.IsCraftingActive,
                shieldmakerProgress = shieldmaker != null ? shieldmaker.CraftingProgress : 0f,
                shieldmakerLimit = shieldmaker != null ? shieldmaker.productionLimit : 0,
                shieldmakerMinSource = shieldmaker != null ? shieldmaker.minSourceStock : 0,
                shieldmakerInputStock = shieldmaker != null ? shieldmaker.CaptureInputStockEntries() : new List<ResourceEntryData>(),
                hasRefineryState = refinery != null,
                refineryActive = refinery != null && refinery.IsRefiningActive,
                refineryProgress = refinery != null ? refinery.RefiningProgress : 0f,
                refineryLimit = refinery != null ? refinery.productionLimit : 0,
                refineryMinSource = refinery != null ? refinery.minSourceStock : 0,
                refineryInputStock = refinery != null ? refinery.CaptureLocalInputStock() : new List<ResourceEntryData>(),
                hasFishermanHutState = fishermanHut != null,
                fishermanProgress = fishermanHut != null ? fishermanHut.FishingProgress : 0f,
                hasForesterLodgeState = foresterLodge != null,
                foresterTreesPlanted = foresterLodge != null ? foresterLodge.TreesPlantedCount : 0,
                hasMiningPitState = miningPit != null,
                miningPitActivated = miningPit != null && miningPit.IsActivated,
                miningPitResource = miningPit != null ? (int)miningPit.MinedResource : (int)ResourceType.Iron,
                hasTradingPostState = tradingPost != null,
                tradingMerchantPresent = tradingPost != null && tradingPost.IsMerchantPresent,
                tradingStateTimerDays = tradingPost != null ? tradingPost.StateTimerDays : 0f,
                tradingMerchantGold = tradingPost != null ? tradingPost.MerchantGoldReserve : 0,
                tradingMerchantIron = tradingPost != null ? tradingPost.MerchantIronStock : 0,
                tradingMerchantFood = tradingPost != null ? tradingPost.MerchantFoodStock : 0,
                hasHouseState = house != null,
                residentIds = house != null && house.residentIds != null ? new List<string>(house.residentIds) : new List<string>(),
                hasBackyardOrchard = house != null && house.HasBackyardOrchard,
                backyardExtensionType = house != null ? (int)house.ExtensionType : 0,
                orchardGrowthProgress = house != null ? house.OrchardGrowthProgress : 0f,
                orchardHarvestReady = house != null && house.OrchardHarvestReady,
                orchardApplesRemaining = house != null ? house.OrchardApplesRemaining : 0,
                orchardHarvestedThisAutumn = house != null && house.OrchardHarvestedThisAutumn,
                isUnderConstruction = construction != null && !construction.IsComplete,
                constructionProgress = construction != null ? construction.ProgressSeconds : 0f,
                constructionRequiredSeconds = construction != null ? construction.requiredWorkSeconds : 0f,
                isUpgrading = landmark.IsUpgrading,
                upgradeProgress = landmark.UpgradeProgress
            });
        }

        // 4. Villagers (Transform, carried Inventory, VillagerSkills).
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsInactive.Include);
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
            Health vHealth = villager.GetComponent<Health>();

            villager.SyncCitizenEquipment();
            data.villagers.Add(new VillagerSaveData
            {
                id = entity.Id,
                villagerName = villager.name,
                isDynamicallySpawned = villager.isDynamicallySpawned,
                assignedHouseId = villager.assignedHouseId ?? string.Empty,
                assignedExtensionId = villager.assignedExtensionId ?? string.Empty,
                assignedWorkplaceId = villager.assignedWorkplaceId ?? string.Empty,
                equipWeapon = villager.equipment != null ? (int)villager.equipment.weaponType : 0,
                equipShield = villager.equipment != null ? (int)villager.equipment.shieldType : 0,
                equipArmor = villager.equipment != null ? (int)villager.equipment.armorType : 0,
                isDrafted = villager.equipment != null && villager.equipment.isDrafted,
                tunicMaterialIndex = villager.tunicMaterialIndex,
                position = villager.transform.position,
                rotation = villager.transform.rotation,
                hasHealthState = vHealth != null,
                currentHealth = vHealth != null ? vHealth.currentHealth : 0,
                maxHealth = vHealth != null ? vHealth.maxHealth : 0,
                stamina = villager.currentStamina,
                isMustered = villager.IsMustered,
                isHoldingPosition = villager.IsHoldingPosition,
                committedBranch = (int)villager.CommittedBranch,
                isMounted = villager.IsMounted,
                hasShield = villager.HasShield,
                hasCartUpgrade = villager.HasCartUpgrade,
                pendingMilitaryBranch = (int)villager.PendingMilitaryBranch,
                pendingShield = villager.PendingShield,
                armorTier = villager.ArmorTier,
                carryingInventory = vInv != null ? CaptureInventory(vInv) : new List<ResourceEntryData>(),
                skills = vSkills != null ? CaptureSkills(vSkills) : new List<SkillSaveData>()
            });
        }

        // 5. Technology tree progression (unlocked techs, active research, and progress).
        TechManager techMgr = TechManager.Instance != null ? TechManager.Instance : FindAnyObjectByType<TechManager>();
        if (techMgr != null)
        {
            data.unlockedTechIds = techMgr.GetUnlockedTechIdsCopy();
            data.activeTechId = techMgr.ActiveTech != null ? techMgr.ActiveTech.techId : string.Empty;
            data.activeTechProgress = techMgr.ResearchProgress;
        }

        // 6. Player-painted & auto-stamped dirt road strokes.
        if (DirtRoadSystem.Instance != null)
        {
            data.roadStrokes = DirtRoadSystem.Instance.GetSavedStrokesCopy();
        }

        // 7. Built player Siege Engines (Battering Rams & Catapults).
        PlayerSiegeUnit[] siegeUnits = FindObjectsByType<PlayerSiegeUnit>();
        for (int i = 0; i < siegeUnits.Length; i++)
        {
            PlayerSiegeUnit su = siegeUnits[i];
            if (su == null || !su.IsAlive) continue;
            SaveableEntity se = su.GetComponent<SaveableEntity>();
            if (se == null) se = su.gameObject.AddComponent<SaveableEntity>();
            se.EnsureId();

            Health h = su.GetComponent<Health>();
            data.siegeUnits.Add(new SiegeUnitSaveData
            {
                id = se.Id,
                engineType = (int)su.engineType,
                factionId = su.factionId,
                unitTier = su.unitTier,
                position = su.transform.position,
                rotation = su.transform.rotation,
                currentHealth = h != null ? h.currentHealth : 240,
                maxHealth = h != null ? h.maxHealth : 240
            });
        }

        // 8. Active enemies (preserves unitTier, role & HP across mid-raid F5/F9 and LAN snapshots).
        EnemyUnit[] activeEnemies = FindObjectsByType<EnemyUnit>();
        for (int i = 0; i < activeEnemies.Length; i++)
        {
            EnemyUnit eu = activeEnemies[i];
            if (eu == null || !eu.IsAlive) continue;
            Health eh = eu.GetComponent<Health>();
            data.enemies.Add(new EnemyUnitSaveData
            {
                raiderRole = (int)eu.raiderRole,
                unitTier = eu.unitTier,
                isSiegeRam = eu.isSiegeRam,
                isLootCarrier = eu.isLootCarrier,
                carriedLootType = (int)eu.carriedLootType,
                carriedLootAmount = eu.carriedLootAmount,
                extractionPoint = eu.extractionPoint,
                factionId = eu.factionId,
                position = eu.transform.position,
                rotation = eu.transform.rotation,
                currentHealth = eh != null ? eh.currentHealth : 80,
                maxHealth = eh != null ? eh.maxHealth : 80
            });
        }

        for (int i = 0; i < DroppedLootPile.ActivePiles.Count; i++)
        {
            DroppedLootPile pile = DroppedLootPile.ActivePiles[i];
            if (pile == null || pile.RemainingAmount <= 0) continue;
            data.droppedLootPiles.Add(new DroppedLootPileSaveData
            {
                position = pile.transform.position,
                resourceType = (int)pile.resourceType,
                amount = pile.RemainingAmount
            });
        }

        return data;
    }

    public void LoadGame()
    {
        if (File.Exists(SaveFilePath))
        {
            LoadFromPath(SaveFilePath);
            return;
        }

        // Fall back to the newest available save slot if quick-save doesn't exist yet.
        List<SaveSlotInfo> slots = ListSaveSlots();
        if (slots.Count > 0)
        {
            LoadFromPath(slots[0].filePath);
            return;
        }

        Debug.LogWarning($"[SaveGameManager] No save file found at: {SaveFilePath}");
        InventoryHUD.ShowStatusMessage("No save file found!", 2f);
    }

    public bool LoadFromPath(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            Debug.LogWarning($"[SaveGameManager] Save file not found: {filePath}");
            InventoryHUD.ShowStatusMessage("Save file not found!", 2f);
            return false;
        }

        string json;
        try
        {
            json = File.ReadAllText(filePath);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Failed to read save file '{filePath}': {ex.Message}");
            InventoryHUD.ShowStatusMessage("Load failed!", 2f);
            return false;
        }

        // If this save belongs to a different future map scene, switch scenes first and apply on load.
        try
        {
            SaveSlotHeaderProbe probe = JsonUtility.FromJson<SaveSlotHeaderProbe>(json);
            if (probe != null && !string.IsNullOrEmpty(probe.mapSceneName) &&
                MapCatalog.LoadSaveOnSceneIfNeeded(probe.mapSceneName, json))
            {
                return true;
            }
        }
        catch
        {
            // Fall through to normal in-scene load.
        }

        return LoadFromSnapshotJson(json, showStatusToast: true);
    }

    /// <summary>
    /// Applies a JSON SaveData snapshot received over the Co-op network (or loaded from disk)
    /// so joining clients start on the exact same buildings, resources, trees, and villagers.
    /// </summary>
    public bool LoadFromSnapshotJson(string json, bool showStatusToast = false)
    {
        if (string.IsNullOrEmpty(json))
        {
            return false;
        }

        ResolveReferences();

        SaveData data;
        try
        {
            data = JsonUtility.FromJson<SaveData>(json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Failed to parse save snapshot: {ex.Message}");
            if (showStatusToast) InventoryHUD.ShowStatusMessage("Load failed!", 2f);
            return false;
        }

        if (data == null)
        {
            if (showStatusToast) InventoryHUD.ShowStatusMessage("Invalid save file!", 2f);
            return false;
        }

        // Cancel active placement & clear UI selections before modifying scene objects.
        if (BuildingPlacer.Instance != null)
        {
            BuildingPlacer.Instance.CancelPlacement();
        }

        RTSUnitSelector selector = FindAnyObjectByType<RTSUnitSelector>();
        if (selector != null)
        {
            selector.ClearAllSelections();
        }

        // Restore unlocked techs first so walls & villagers reflect tech bonuses immediately.
        TechManager techMgr = TechManager.Instance != null ? TechManager.Instance : FindAnyObjectByType<TechManager>();
        if (techMgr != null)
        {
            techMgr.RestoreTechState(data.unlockedTechIds, data.activeTechId, data.activeTechProgress);
        }

        StarterResources.SuppressAutoSeed = true;
        try
        {
            RestoreTrees(data.trees);
            RestorePlantedTrees(data.plantedTrees);
            RestoreBuildings(data.buildings);
        }
        finally
        {
            StarterResources.SuppressAutoSeed = false;
        }
        stockpileInventory = VillageStockpile.ResolveMainInventory();
        RestoreVillagers(data.villagers, data.nextVillagerNumber);
        RestoreSiegeUnits(data.siegeUnits);
        RestoreActiveEnemies(data.enemies);
        RestoreDroppedLootPiles(data.droppedLootPiles);

        WeatherManager loadedWeather = WeatherManager.Instance != null ? WeatherManager.Instance : WeatherManager.EnsureInstance();
        if (loadedWeather != null)
        {
            loadedWeather.RestoreWeatherState(data.currentWeather, data.weatherTimerDays);
        }

        FogOfWarManager loadedFog = FogOfWarManager.Instance != null ? FogOfWarManager.Instance : FogOfWarManager.EnsureInstance();
        if (loadedFog != null)
        {
            loadedFog.RestoreExploredBase64(data.fogExploredBase64);
        }

        if (!string.IsNullOrEmpty(data.pacingProfileName))
        {
            GamePacingProfile.SetActiveByName(data.pacingProfileName);
        }

        ImmigrationManager loadedImm = ImmigrationManager.Instance != null ? ImmigrationManager.Instance : FindAnyObjectByType<ImmigrationManager>();
        if (loadedImm != null)
        {
            loadedImm.MonthsSinceLastImmigrant = data.monthsSinceLastImmigrant;
            loadedImm.DaysSinceLastImmigrant = data.daysSinceLastImmigrant;
        }

        VillageApprovalManager loadedApproval = VillageApprovalManager.Instance != null ? VillageApprovalManager.Instance : FindAnyObjectByType<VillageApprovalManager>();
        if (loadedApproval != null)
        {
            loadedApproval.RestoreState(data.taxLevel, data.hasUnpaidUpkeep);
        }

        RaidManager loadedRaid = RaidManager.Instance != null ? RaidManager.Instance : FindAnyObjectByType<RaidManager>();
        if (loadedRaid != null)
        {
            loadedRaid.RestoreRaidState(data.raidWaveNumber, data.daysUntilNextRaid);
        }

        if (KeepBuilding.Instance != null)
        {
            KeepBuilding.Instance.RestoreKeepState(Mathf.Max(1, data.keepLevel), data.keepHealth);
        }

        GameStateManager gsm = GameStateManager.EnsureInstance();
        if (gsm != null)
        {
            gsm.RestoreTelemetry(data.totalRaidersDefeated, data.peakPopulation, data.endlessMode);
        }

        DirtRoadSystem roadSys = DirtRoadSystem.EnsureInstance();
        if (roadSys != null)
        {
            roadSys.RestoreRoadStrokes(data.roadStrokes);
        }

        TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : FindAnyObjectByType<TimeManager>();
        if (tm != null)
        {
            tm.SetDateAndTime(
                data.currentMonth > 0 ? data.currentMonth : 1,
                data.currentDay > 0 ? data.currentDay : 1,
                data.timeOfDay);
        }

        DayNightController dnc = DayNightController.Instance != null
            ? DayNightController.Instance
            : FindAnyObjectByType<DayNightController>();
        if (dnc != null)
        {
            dnc.ApplyLightingImmediate();
        }

        if (ImmigrationManager.Instance != null)
        {
            ImmigrationManager.Instance.AssignHomelessVillagersToOpenHouses();
        }
        ImmigrationManager.NotifyStateChanged();

        if (showStatusToast)
        {
            Debug.Log($"[SaveGameManager] Loaded game from: {SaveFilePath}");
            InventoryHUD.ShowStatusMessage("Game loaded!", 2f);
        }
        return true;
    }

    private void RestoreTrees(List<TreeSaveData> savedTrees)
    {
        if (savedTrees == null)
        {
            return;
        }

        Dictionary<string, HarvestableNode> sceneNodes = new Dictionary<string, HarvestableNode>();
        HarvestableNode[] allNodes = FindObjectsByType<HarvestableNode>(FindObjectsInactive.Include);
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

    private void RestorePlantedTrees(List<PlantedTreeSaveData> savedPlanted)
    {
        // Destroy previously dynamically planted saplings before recreating saved ones.
        PlantableTreeGrowth[] existingPlanted = FindObjectsByType<PlantableTreeGrowth>(FindObjectsInactive.Include);
        for (int i = 0; i < existingPlanted.Length; i++)
        {
            if (existingPlanted[i] != null)
            {
                Destroy(existingPlanted[i].gameObject);
            }
        }

        if (savedPlanted == null || savedPlanted.Count == 0)
        {
            return;
        }

        GameObject prefab = ResolvePlantedTreePrefab();
        if (prefab == null)
        {
            Debug.LogWarning("[SaveGameManager] Cannot restore planted trees: plantedTreePrefab is not assigned.");
            return;
        }

        GameObject treesObj = GameObject.Find("Trees");
        Transform treesParent = treesObj != null ? treesObj.transform : null;

        for (int i = 0; i < savedPlanted.Count; i++)
        {
            PlantedTreeSaveData saved = savedPlanted[i];
            if (saved == null) continue;

            GameObject go = Instantiate(prefab, saved.position, saved.rotation, treesParent);
            go.name = $"PlantedTree_{i + 1}";

            SaveableEntity entity = go.GetComponent<SaveableEntity>();
            if (entity == null)
            {
                entity = go.AddComponent<SaveableEntity>();
            }
            entity.SetId(saved.id);

            PlantableTreeGrowth growth = go.GetComponent<PlantableTreeGrowth>();
            if (growth != null)
            {
                growth.RestoreGrowthState(saved.growthDaysElapsed, saved.remainingYield, saved.isActive);
            }
        }
    }

    private GameObject ResolvePlantedTreePrefab()
    {
        if (plantedTreePrefab != null) return plantedTreePrefab;

        for (int i = 0; i < buildingDefinitions.Count; i++)
        {
            BuildingDefinition def = buildingDefinitions[i];
            if (def != null && def.prefab != null && def.prefab.GetComponent<PlantableTreeGrowth>() != null)
            {
                plantedTreePrefab = def.prefab;
                return plantedTreePrefab;
            }
        }

        return null;
    }

    private void RestoreBuildings(List<BuildingSaveData> savedBuildings)
    {
        if (savedBuildings == null)
        {
            return;
        }

        // Collect existing scene landmarks and destroy any previously player-placed buildings.
        Dictionary<string, LandmarkInfo> sceneLandmarks = new Dictionary<string, LandmarkInfo>();
        LandmarkInfo[] existingLandmarks = FindObjectsByType<LandmarkInfo>(FindObjectsInactive.Include);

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

        // Restore HouseBuilding orchard BEFORE Inventory so orchard buffer Inventory exists to load apples.
        HouseBuilding house = buildingObj.GetComponent<HouseBuilding>();
        if (house != null && saved.hasHouseState)
        {
            house.RestoreHouseState(
                saved.hasBackyardOrchard,
                saved.orchardGrowthProgress,
                saved.orchardHarvestReady,
                saved.orchardApplesRemaining,
                saved.orchardHarvestedThisAutumn,
                saved.residentIds,
                saved.backyardExtensionType);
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

        FarmFieldPlot farm = buildingObj.GetComponent<FarmFieldPlot>();
        if (farm != null && saved.hasFarmState)
        {
            farm.RestoreCropState(saved.farmGrowthProgress, saved.farmYield);
        }

        BlacksmithProduction blacksmith = buildingObj.GetComponent<BlacksmithProduction>();
        if (blacksmith != null && saved.hasBlacksmithState)
        {
            blacksmith.RestoreProductionState(saved.blacksmithRecipe, saved.blacksmithCraftingActive, saved.blacksmithProgress);
            blacksmith.RestoreLocalInputStock(saved.blacksmithInputStock);
            blacksmith.productionLimit = Mathf.Max(0, saved.blacksmithLimit);
            blacksmith.minSourceStock = Mathf.Max(0, saved.blacksmithMinSource);
        }

        ArmorerProduction armorer = buildingObj.GetComponent<ArmorerProduction>();
        if (armorer != null && saved.hasArmorerState)
        {
            armorer.RestoreArmorerState(saved.armorerRecipe, saved.armorerActive, saved.armorerProgress, saved.armorerLimit, saved.armorerMinSource, saved.armorerInputStock);
        }

        ShieldmakerProduction shieldmaker = buildingObj.GetComponent<ShieldmakerProduction>();
        if (shieldmaker != null && saved.hasShieldmakerState)
        {
            shieldmaker.RestoreShieldmakerState(saved.shieldmakerRecipe, saved.shieldmakerActive, saved.shieldmakerProgress, saved.shieldmakerLimit, saved.shieldmakerInputStock);
            shieldmaker.minSourceStock = Mathf.Max(0, saved.shieldmakerMinSource);
        }

        RefineryProduction refinery = buildingObj.GetComponent<RefineryProduction>();
        if (refinery != null && saved.hasRefineryState)
        {
            refinery.RestoreRefineryState(saved.refineryActive, saved.refineryProgress);
            refinery.RestoreLocalInputStock(saved.refineryInputStock);
            refinery.productionLimit = Mathf.Max(0, saved.refineryLimit);
            refinery.minSourceStock = Mathf.Max(0, saved.refineryMinSource);
        }

        FishermanHutBuilding fishermanHut = buildingObj.GetComponent<FishermanHutBuilding>();
        if (fishermanHut != null && saved.hasFishermanHutState)
        {
            fishermanHut.RestoreFishingState(saved.fishermanProgress);
        }

        ForesterLodgeBuilding foresterLodge = buildingObj.GetComponent<ForesterLodgeBuilding>();
        if (foresterLodge != null && saved.hasForesterLodgeState)
        {
            foresterLodge.RestoreState(saved.foresterTreesPlanted);
        }

        MiningPitBuilding miningPit = buildingObj.GetComponent<MiningPitBuilding>();
        if (miningPit != null && saved.hasMiningPitState)
        {
            miningPit.RestoreState(saved.miningPitActivated, saved.miningPitResource);
        }

        TradingPostBuilding tradingPost = buildingObj.GetComponent<TradingPostBuilding>();
        if (tradingPost != null && saved.hasTradingPostState)
        {
            tradingPost.RestoreTradeState(
                saved.tradingMerchantPresent,
                saved.tradingStateTimerDays,
                saved.tradingMerchantGold,
                saved.tradingMerchantIron,
                saved.tradingMerchantFood);
        }

        if (saved.isUnderConstruction && saved.constructionRequiredSeconds > 0.1f)
        {
            BuildingDefinition def = FindBuildingDefinition(saved.buildingDefinitionName);
            Vector3 footprint = def != null ? def.footprintSize : new Vector3(4f, 3f, 4f);
            ConstructionSite site = buildingObj.GetComponent<ConstructionSite>();
            if (site == null) site = buildingObj.AddComponent<ConstructionSite>();
            site.InitializeSite(footprint, saved.constructionRequiredSeconds, saved.constructionProgress);
        }

        LandmarkInfo restoredLandmark = buildingObj.GetComponent<LandmarkInfo>();
        if (restoredLandmark != null && saved.isUpgrading)
        {
            restoredLandmark.RestoreUpgradeState(true, saved.upgradeProgress);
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
        HouseBuilding[] allHouses = FindObjectsByType<HouseBuilding>(FindObjectsInactive.Include);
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
        RTSVillager[] existingVillagers = FindObjectsByType<RTSVillager>(FindObjectsInactive.Include);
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
            : FindAnyObjectByType<ImmigrationManager>();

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

            // Restore committed weapon branch, mount state, shield state, & skills first so derived combat stats & role sync cleanly.
            villager.RestoreCommittedBranch((MilitaryBranch)Mathf.Clamp(saved.committedBranch, 0, 4));
            villager.RestoreMountedState(saved.isMounted);
            villager.RestoreShieldState(saved.hasShield);
            villager.RestoreCartUpgrade(saved.hasCartUpgrade);
            villager.RestorePendingGearAndArmor(saved.pendingMilitaryBranch, saved.pendingShield, saved.armorTier);

            VillagerSkills skills = villager.GetComponent<VillagerSkills>();
            if (skills != null && saved.skills != null)
            {
                skills.LoadSkills(saved.skills);
            }

            VillagerCombatStats combatStats = villager.GetComponent<VillagerCombatStats>();
            if (combatStats != null)
            {
                combatStats.RecalculateStats(healHealthDelta: false);
            }

            Health vHealth = villager.GetComponent<Health>();
            if (vHealth != null && saved.hasHealthState)
            {
                if (saved.currentHealth <= 0)
                {
                    // Fallen villager from a previous battle Ã¢â‚¬â€ keep deactivated instead of spawning an uncommandable 0-HP ghost.
                    villager.gameObject.SetActive(false);
                    continue;
                }
                int targetMax = combatStats != null ? combatStats.DerivedMaxHealth : saved.maxHealth;
                vHealth.RestoreHealth(saved.currentHealth, targetMax);
            }

            Inventory inv = villager.GetComponent<Inventory>();
            if (inv != null && saved.carryingInventory != null)
            {
                inv.LoadEntries(saved.carryingInventory);
            }

            villager.assignedHouseId = saved.assignedHouseId ?? string.Empty;
            villager.assignedExtensionId = saved.assignedExtensionId ?? string.Empty;
            villager.RestoreStamina(saved.stamina > 0f ? saved.stamina : villager.maxStamina);
            villager.RestoreCitizenEquipment(saved.equipWeapon, saved.equipShield, saved.equipArmor, saved.isDrafted || saved.isMustered);
            if (!string.IsNullOrEmpty(villager.assignedHouseId) &&
                housesById.TryGetValue(villager.assignedHouseId, out HouseBuilding house))
            {
                house.TryAssignResident(villager);
            }

            // Teleport cleanly via NavMeshAgent.Warp and restore Idle or MusteredStandby.
            villager.ResetToIdleAfterLoad(saved.position, saved.rotation, saved.isMustered);
            if (saved.isHoldingPosition)
            {
                villager.CommandHoldPosition(true);
            }

            // Re-assign persisted workplace (Blacksmith or Dedicated Storage Hauler) if not mustered.
            if (!saved.isMustered && !string.IsNullOrEmpty(saved.assignedWorkplaceId))
            {
                ReassignSavedWorkplace(villager, saved.assignedWorkplaceId);
            }
        }

        if (imm != null && savedNextVillagerNumber > 0)
        {
            imm.NextVillagerNumber = savedNextVillagerNumber;
        }
    }

    private void RestoreSiegeUnits(List<SiegeUnitSaveData> savedSiegeUnits)
    {
        PlayerSiegeUnit[] existing = FindObjectsByType<PlayerSiegeUnit>();
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null) Destroy(existing[i].gameObject);
        }

        if (savedSiegeUnits == null || savedSiegeUnits.Count == 0) return;

        // Locate all 4 Siege Engine prefabs from SiegeWorkshopBuilding or Resources/Siege/ fallbacks.
        GameObject ramPrefab = null;
        GameObject mangonelPrefab = null;
        GameObject trebuchetPrefab = null;
        GameObject ballistaPrefab = null;
        SiegeWorkshopBuilding ws = FindAnyObjectByType<SiegeWorkshopBuilding>();
        if (ws != null)
        {
            ramPrefab = ws.batteringRamPrefab;
            mangonelPrefab = ws.mangonelPrefab;
            trebuchetPrefab = ws.trebuchetPrefab;
            ballistaPrefab = ws.ballistaPrefab;
        }
        if ((ramPrefab == null || mangonelPrefab == null || trebuchetPrefab == null || ballistaPrefab == null) && buildingDefinitions != null)
        {
            for (int i = 0; i < buildingDefinitions.Count; i++)
            {
                BuildingDefinition def = buildingDefinitions[i];
                if (def == null || def.prefab == null) continue;
                SiegeWorkshopBuilding defWs = def.prefab.GetComponent<SiegeWorkshopBuilding>();
                if (defWs != null)
                {
                    if (ramPrefab == null) ramPrefab = defWs.batteringRamPrefab;
                    if (mangonelPrefab == null) mangonelPrefab = defWs.mangonelPrefab;
                    if (trebuchetPrefab == null) trebuchetPrefab = defWs.trebuchetPrefab;
                    if (ballistaPrefab == null) ballistaPrefab = defWs.ballistaPrefab;
                    break;
                }
            }
        }
        if (ramPrefab == null) ramPrefab = Resources.Load<GameObject>("Siege/PlayerBatteringRam");
        if (mangonelPrefab == null) mangonelPrefab = Resources.Load<GameObject>("Siege/PlayerMangonel");
        if (trebuchetPrefab == null) trebuchetPrefab = Resources.Load<GameObject>("Siege/PlayerTrebuchet");
        if (ballistaPrefab == null) ballistaPrefab = Resources.Load<GameObject>("Siege/PlayerBallista");

        Transform unitsParent = GameObject.Find("[Units]")?.transform;
        for (int i = 0; i < savedSiegeUnits.Count; i++)
        {
            SiegeUnitSaveData s = savedSiegeUnits[i];
            if (s == null || s.currentHealth <= 0) continue;

            SiegeEngineType eType = (SiegeEngineType)Mathf.Clamp(s.engineType, 0, 3);
            GameObject prefab = eType == SiegeEngineType.Mangonel ? mangonelPrefab
                : (eType == SiegeEngineType.Trebuchet ? trebuchetPrefab
                   : (eType == SiegeEngineType.Ballista ? ballistaPrefab : ramPrefab));
            if (prefab == null) continue;

            GameObject spawned = Instantiate(prefab, s.position, s.rotation, unitsParent);
            spawned.name = $"{eType}_{i + 1}";

            SaveableEntity se = spawned.GetComponent<SaveableEntity>();
            if (se == null) se = spawned.AddComponent<SaveableEntity>();
            if (!string.IsNullOrEmpty(s.id)) se.SetId(s.id);

            PlayerSiegeUnit unit = spawned.GetComponent<PlayerSiegeUnit>();
            if (unit != null)
            {
                unit.engineType = eType;
                unit.factionId = s.factionId;
                unit.unitTier = Mathf.Clamp(s.unitTier, 1, 3);
                unit.ApplyTypeStats();
            }

            UnityEngine.AI.NavMeshAgent nav = spawned.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav != null) nav.Warp(s.position);

            Health h = spawned.GetComponent<Health>();
            if (h != null) h.RestoreHealth(s.currentHealth, Mathf.Max(s.maxHealth, s.currentHealth));
        }
    }

    private void RestoreActiveEnemies(List<EnemyUnitSaveData> savedEnemies)
    {
        EnemyUnit[] existing = FindObjectsByType<EnemyUnit>();
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null) Destroy(existing[i].gameObject);
        }

        if (savedEnemies == null || savedEnemies.Count == 0) return;

        RaidManager rm = RaidManager.Instance != null ? RaidManager.Instance : FindAnyObjectByType<RaidManager>();
        if (rm == null) return;

        for (int i = 0; i < savedEnemies.Count; i++)
        {
            EnemyUnitSaveData s = savedEnemies[i];
            if (s == null || s.currentHealth <= 0) continue;

            GameObject prefab = s.isSiegeRam ? rm.batteringRamPrefab : rm.raiderPrefab;
            if (prefab == null) continue;

            GameObject spawned = Instantiate(prefab, s.position, s.rotation, rm.enemiesParent);
            UnityEngine.AI.NavMeshAgent nav = spawned.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav != null) nav.Warp(s.position);

            EnemyUnit eu = spawned.GetComponent<EnemyUnit>();
            if (eu != null)
            {
                eu.factionId = s.factionId;
                if (s.isLootCarrier)
                {
                    eu.RestoreLootPayload((ResourceType)s.carriedLootType, s.carriedLootAmount, s.extractionPoint);
                }
                else if (!s.isSiegeRam)
                {
                    eu.ConfigureRole((RaiderRole)Mathf.Clamp(s.raiderRole, 0, 7));
                }
                eu.ApplyUnitTier(Mathf.Clamp(s.unitTier, 1, 3));
            }

            Health h = spawned.GetComponent<Health>();
            if (h != null) h.RestoreHealth(s.currentHealth, Mathf.Max(s.maxHealth, s.currentHealth));
        }
    }

    private void RestoreDroppedLootPiles(List<DroppedLootPileSaveData> savedPiles)
    {
        for (int i = DroppedLootPile.ActivePiles.Count - 1; i >= 0; i--)
        {
            if (DroppedLootPile.ActivePiles[i] != null)
            {
                Destroy(DroppedLootPile.ActivePiles[i].gameObject);
            }
        }
        DroppedLootPile.ActivePiles.Clear();

        if (savedPiles == null) return;
        for (int i = 0; i < savedPiles.Count; i++)
        {
            DroppedLootPileSaveData p = savedPiles[i];
            if (p != null && p.amount > 0)
            {
                DroppedLootPile.Spawn(p.position, (ResourceType)p.resourceType, p.amount);
            }
        }
    }

    private static void ReassignSavedWorkplace(RTSVillager villager, string workplaceId)
    {
        if (villager == null || string.IsNullOrEmpty(workplaceId)) return;

        SaveableEntity[] entities = FindObjectsByType<SaveableEntity>();
        for (int i = 0; i < entities.Length; i++)
        {
            SaveableEntity se = entities[i];
            if (se == null || se.Id != workplaceId) continue;

            BlacksmithProduction smithy = se.GetComponent<BlacksmithProduction>();
            if (smithy != null && smithy.isActiveAndEnabled)
            {
                villager.CommandWorkAtWorkshop(smithy);
                return;
            }

            ArmorerProduction armorer = se.GetComponent<ArmorerProduction>();
            if (armorer != null && armorer.isActiveAndEnabled)
            {
                villager.CommandWorkAtWorkshop(armorer);
                return;
            }

            LivestockPastureBuilding pasture = se.GetComponent<LivestockPastureBuilding>();
            if (pasture != null && pasture.isActiveAndEnabled)
            {
                pasture.TryRegisterWorker(villager);
                return;
            }

            StoneCampBuilding stoneCamp = se.GetComponent<StoneCampBuilding>();
            if (stoneCamp != null && stoneCamp.isActiveAndEnabled)
            {
                stoneCamp.TryRegisterMiner(villager);
                return;
            }

            ShieldmakerProduction shieldmaker = se.GetComponent<ShieldmakerProduction>();
            if (shieldmaker != null && shieldmaker.isActiveAndEnabled)
            {
                villager.CommandWorkAtWorkshop(shieldmaker);
                return;
            }

            RefineryProduction refinery = se.GetComponent<RefineryProduction>();
            if (refinery != null && refinery.isActiveAndEnabled)
            {
                villager.CommandWorkAtWorkshop(refinery);
                return;
            }

            FishermanHutBuilding fishermanHut = se.GetComponent<FishermanHutBuilding>();
            if (fishermanHut != null && fishermanHut.isActiveAndEnabled)
            {
                villager.CommandWorkAtFishermanHut(fishermanHut);
                return;
            }

            WoodcutterCampBuilding woodcutter = WoodcutterCampBuilding.ResolveOrAttach(se.gameObject);
            if (woodcutter != null && woodcutter.isActiveAndEnabled)
            {
                if (woodcutter.TryRegisterWoodcutter(villager))
                {
                    HarvestableNode tree = woodcutter.FindNearestMatureTree();
                    if (tree != null) villager.CommandGather(tree);
                }
                return;
            }

            ForesterLodgeBuilding foresterLodge = se.GetComponent<ForesterLodgeBuilding>();
            if (foresterLodge != null && foresterLodge.isActiveAndEnabled)
            {
                villager.CommandWorkAtForesterLodge(foresterLodge);
                return;
            }

            DefensiveStructure defense = se.GetComponent<DefensiveStructure>();
            if (defense != null && defense.isActiveAndEnabled && defense.SupportsGarrison)
            {
                villager.CommandGarrisonTower(defense);
                return;
            }

            StorageNode storage = se.GetComponent<StorageNode>();
            if (storage != null && storage.isActiveAndEnabled && storage.role == StorageRole.Deposit)
            {
                villager.CommandAssignStorageHauler(storage);
                return;
            }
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
            stockpileInventory = VillageStockpile.ResolveMainInventory();
        }

        if (buildingDefinitions == null || buildingDefinitions.Count == 0)
        {
            BuildBarHUD bar = FindAnyObjectByType<BuildBarHUD>();
            if (bar != null && bar.buildings != null && bar.buildings.Count > 0)
            {
                buildingDefinitions = new List<BuildingDefinition>(bar.buildings);
            }
        }
    }
}
