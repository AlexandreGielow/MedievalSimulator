using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Central registry of playable maps shown in the New Game dropdown and tracked in SaveData.
/// Add future maps by appending a new MapEntry here and including its scene in Build Settings.
/// </summary>
public static class MapCatalog
{
    public readonly struct MapEntry
    {
        public readonly string mapId;
        public readonly string displayName;
        public readonly string sceneName;
        public readonly string description;
        public readonly int maxPlayers;

        public MapEntry(string id, string name, string scene, string desc, int players = 4)
        {
            mapId = id;
            displayName = name;
            sceneName = scene;
            description = desc;
            maxPlayers = players;
        }
    }

    private static readonly MapEntry[] _maps =
    {
        new MapEntry(
            id: "river_valley",
            name: "River Valley (480x480)",
            scene: "SampleScene",
            desc: "4-corner cliff plateaus, central meandering river, and twin creek canyons.",
            players: 4)
    };

    public static IReadOnlyList<MapEntry> Maps => _maps;

    /// <summary>
    /// Pending New Game settings carried across SceneManager.LoadScene when launching a different map.
    /// </summary>
    public sealed class PendingNewGameLaunch
    {
        public string pacingProfileName;
        public int startingResources;
        public bool fogOfWarEnabled;
        public bool scheduledRaidsEnabled;
    }

    public static PendingNewGameLaunch PendingLaunch { get; private set; }
    public static string PendingSaveJsonToLoad { get; private set; }
    public static bool SkipTitleOnNextSceneLoad { get; private set; }

    private static bool _sceneHookRegistered;

    public static MapEntry GetCurrentMap()
    {
        string activeScene = SceneManager.GetActiveScene().name;
        for (int i = 0; i < _maps.Length; i++)
        {
            if (string.Equals(_maps[i].sceneName, activeScene, StringComparison.OrdinalIgnoreCase))
            {
                return _maps[i];
            }
        }
        return _maps[0];
    }

    public static MapEntry FindByIdOrScene(string mapId, string sceneName)
    {
        if (!string.IsNullOrEmpty(mapId))
        {
            for (int i = 0; i < _maps.Length; i++)
            {
                if (string.Equals(_maps[i].mapId, mapId, StringComparison.OrdinalIgnoreCase))
                {
                    return _maps[i];
                }
            }
        }

        if (!string.IsNullOrEmpty(sceneName))
        {
            for (int i = 0; i < _maps.Length; i++)
            {
                if (string.Equals(_maps[i].sceneName, sceneName, StringComparison.OrdinalIgnoreCase))
                {
                    return _maps[i];
                }
            }
        }

        return _maps[0];
    }

    public static bool IsSceneInBuildSettings(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return false;
        return Application.CanStreamedLevelBeLoaded(sceneName);
    }

    /// <summary>
    /// Launches a New Game on the specified map. If the map is a different scene than the currently
    /// loaded one, loads that scene first and automatically applies setup + dismisses TitleScreenHUD.
    /// Returns true if a scene load was triggered (caller should not also dismiss immediately).
    /// </summary>
    public static bool LaunchNewGameOnMap(MapEntry map, PendingNewGameLaunch setup)
    {
        string activeScene = SceneManager.GetActiveScene().name;
        if (string.Equals(activeScene, map.sceneName, StringComparison.OrdinalIgnoreCase))
        {
            PendingLaunch = null;
            SkipTitleOnNextSceneLoad = false;
            return false;
        }

        if (!IsSceneInBuildSettings(map.sceneName))
        {
            Debug.LogWarning($"[MapCatalog] Scene '{map.sceneName}' is not in Build Settings; staying on '{activeScene}'.");
            PendingLaunch = null;
            SkipTitleOnNextSceneLoad = false;
            return false;
        }

        EnsureSceneHook();
        PendingLaunch = setup;
        PendingSaveJsonToLoad = null;
        SkipTitleOnNextSceneLoad = true;
        SceneManager.LoadScene(map.sceneName);
        return true;
    }

    /// <summary>
    /// Loads a saved game JSON on its target map scene. If the save belongs to a different scene than
    /// the currently active one, switches scenes first and applies the snapshot automatically on load.
    /// Returns true if a scene transition was triggered.
    /// </summary>
    public static bool LoadSaveOnSceneIfNeeded(string targetSceneName, string saveJson)
    {
        string activeScene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(targetSceneName) ||
            string.Equals(activeScene, targetSceneName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!IsSceneInBuildSettings(targetSceneName))
        {
            Debug.LogWarning($"[MapCatalog] Save target scene '{targetSceneName}' is not in Build Settings; loading into current scene '{activeScene}'.");
            return false;
        }

        EnsureSceneHook();
        PendingLaunch = null;
        PendingSaveJsonToLoad = saveJson;
        SkipTitleOnNextSceneLoad = true;
        SceneManager.LoadScene(targetSceneName);
        return true;
    }

    public static bool ConsumeSkipTitleFlag()
    {
        if (!SkipTitleOnNextSceneLoad) return false;
        SkipTitleOnNextSceneLoad = false;
        return true;
    }

    private static void EnsureSceneHook()
    {
        if (_sceneHookRegistered) return;
        _sceneHookRegistered = true;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (PendingLaunch != null)
        {
            PendingNewGameLaunch setup = PendingLaunch;
            PendingLaunch = null;

            GamePacingProfile.SetActiveByName(setup.pacingProfileName);
            StarterResources.SetNewGameAmounts(
                wood: setup.startingResources,
                stone: setup.startingResources,
                iron: setup.startingResources,
                food: setup.startingResources,
                gold: setup.startingResources / 2);

            FogOfWarManager fow = FogOfWarManager.Instance != null ? FogOfWarManager.Instance : FogOfWarManager.EnsureInstance();
            if (fow != null) fow.SetFogOfWarEnabled(setup.fogOfWarEnabled);

            RaidManager raidMgr = RaidManager.Instance != null ? RaidManager.Instance : UnityEngine.Object.FindAnyObjectByType<RaidManager>();
            if (raidMgr != null) raidMgr.enableScheduledRaids = setup.scheduledRaidsEnabled;

            TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : UnityEngine.Object.FindAnyObjectByType<TimeManager>();
            if (tm != null) tm.speedMultiplier = 1f;

            InventoryHUD.ShowStatusMessage($"Settling {GetCurrentMap().displayName}!", 3.5f);
        }
        else if (!string.IsNullOrEmpty(PendingSaveJsonToLoad))
        {
            string json = PendingSaveJsonToLoad;
            PendingSaveJsonToLoad = null;

            SaveGameManager saveMgr = SaveGameManager.Instance != null ? SaveGameManager.Instance : UnityEngine.Object.FindAnyObjectByType<SaveGameManager>();
            if (saveMgr != null)
            {
                saveMgr.LoadFromSnapshotJson(json, showStatusToast: true);
            }

            TimeManager tm = TimeManager.Instance != null ? TimeManager.Instance : UnityEngine.Object.FindAnyObjectByType<TimeManager>();
            if (tm != null) tm.speedMultiplier = 1f;
        }
    }
}
