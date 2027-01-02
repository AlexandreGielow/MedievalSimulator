using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Main / Pause & Settings Menu toggled via Esc or the top-right 'Menu (Esc)' button.
/// Includes tabs for:
/// - General & Audio: Master / SFX / Ambient Wind sliders (PlayerPrefs), Mute, Test SFX, Game Speed.
/// - Graphics: Live URP Anti-Aliasing (Off / FXAA / SMAA Low-Med-High), MSAA (Off / 2x / 4x),
///   Post-Processing toggle, Bloom toggle, Atmospheric Fog toggle & density slider (all persisted in PlayerPrefs).
/// Always displays Save Game [F5], Load Game [F9], Resume [Esc], and Quit at the bottom.
/// </summary>
public class SettingsMenuHUD : MonoBehaviour
{
    public static SettingsMenuHUD Instance { get; private set; }
    public static bool IsMenuOpen => Instance != null && Instance._isOpen;

    private const string PrefAaMode = "MS_Gfx_AAMode";
    private const string PrefMsaa = "MS_Gfx_MSAA";
    private const string PrefPostProcess = "MS_Gfx_PostProcess";
    private const string PrefBloom = "MS_Gfx_Bloom";
    private const string PrefFogEnabled = "MS_Gfx_FogEnabled";
    private const string PrefFogDensity = "MS_Gfx_FogDensity";
    private const string PrefDisplayMode = "MS_Gfx_DisplayMode";
    private const string PrefResWidth = "MS_Gfx_ResWidth";
    private const string PrefResHeight = "MS_Gfx_ResHeight";
    private const string PrefRaidFreqMonths = "MS_Raid_FreqMonths";
    private const string PrefRaidDifficulty = "MS_Raid_Difficulty";

    // AA modes: 0=Off, 1=FXAA, 2=SMAA Low, 3=SMAA Med, 4=SMAA High
    private static readonly string[] AaLabels = { "Off", "FXAA", "SMAA (Low)", "SMAA (Med)", "SMAA (High)" };
    private static readonly int[] MsaaValues = { 1, 2, 4 };
    private static readonly string[] MsaaLabels = { "Off", "2x", "4x" };
    private static readonly string[] DisplayModeLabels = { "Fullscreen", "Borderless", "Windowed" };
    private static readonly FullScreenMode[] DisplayModeValues =
    {
        FullScreenMode.ExclusiveFullScreen,
        FullScreenMode.FullScreenWindow,
        FullScreenMode.Windowed
    };
    private static readonly int[] RaidMonthOptions = { 0, 1, 2, 3, 4, 6 };
    private static readonly string[] RaidMonthLabels = { "Off (Manual)", "Every 1 Month", "Every 2 Months", "Every 3 Months", "Every 4 Months", "Every 6 Months" };
    private static readonly string[] RaidDiffLabels = { "Easy (75%)", "Medium (100%)", "Hard (125%)" };

    private bool _isOpen;
    private int _activeTab; // 0 = Audio, 1 = Gameplay & Raids, 2 = Graphics
    private int _saveLoadMode; // 0 = Main Settings, 1 = Save Slots, 2 = Load Slots
    private string _newSaveNameInput = string.Empty;
    private List<SaveGameManager.SaveSlotInfo> _cachedSaveSlots = new List<SaveGameManager.SaveSlotInfo>();
    private Vector2 _saveLoadScroll;
    private string _confirmDeletePath;
    private float _speedBeforePause = 1f;
    private bool _userChangedSpeedInMenu;

    // Runtime Graphics & Raid Config state (persisted in PlayerPrefs)
    private int _aaModeIndex = 3; // Default: SMAA (Med)
    private int _msaaIndex = 2;   // Default: 4x
    private bool _postProcessingEnabled = true;
    private bool _bloomEnabled = true;
    private bool _fogEnabled = true;
    private float _fogDensity = 0.0026f;
    private bool _grassEnabled = false;
    private bool _cloudsEnabled = true;
    private int _displayModeIndex = 1; // 0=Fullscreen, 1=Borderless, 2=Windowed
    private readonly List<Vector2Int> _availableResolutions = new List<Vector2Int>();
    private int _resolutionIndex = 0;
    private int _raidFreqIndex = 2; // Default: Every 2 Months
    private int _raidDiffIndex = 1; // Default: Medium (100%)

    private GUIStyle _panelStyle;
    private GUIStyle _titleStyle;
    private GUIStyle _sectionStyle;
    private GUIStyle _labelStyle;
    private GUIStyle _buttonStyle;
    private GUIStyle _slotTitleStyle;
    private GUIStyle _slotMetaStyle;
    private Texture2D _backdropTex;
    private Texture2D _panelBgTex;
    private Texture2D _slotBgTex;
    private Texture2D _goldBorderTex;

    public static SettingsMenuHUD EnsureInstance()
    {
        if (Instance != null) return Instance;
        SettingsMenuHUD existing = FindAnyObjectByType<SettingsMenuHUD>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            return gm.AddComponent<SettingsMenuHUD>();
        }

        return new GameObject("SettingsMenuHUD").AddComponent<SettingsMenuHUD>();
    }

    public static bool IsPointerOverHUD(Vector2 screenPosition)
    {
        return IsMenuOpen;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        LoadGraphicsPrefs();
    }

    private void Start()
    {
        ApplyGraphicsSettings(persist: false);
        ApplyRaidSettings(persist: false);
#if !UNITY_EDITOR
        ApplyDisplaySettings(persist: false);
#endif
    }

    private void OnDestroy()
    {
        DestroyTex(ref _backdropTex);
        DestroyTex(ref _panelBgTex);
        DestroyTex(ref _slotBgTex);
        DestroyTex(ref _goldBorderTex);

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || !kb.escapeKey.wasPressedThisFrame)
        {
            return;
        }

        if (_isOpen)
        {
            CloseMenu();
            return;
        }

        // Only open Menu when Esc isn't canceling an active mode or closing another panel.
        if (BuildingPlacer.IsAnyPlacing ||
            DirtRoadSystem.IsPaintingRoads ||
            MusterManager.IsAwaitingMusterTarget ||
            RTSUnitSelector.IsAttackMoveMode)
        {
            return;
        }

        BuildBarHUD buildBar = FindAnyObjectByType<BuildBarHUD>();
        if (buildBar != null && buildBar.IsMenuOpen)
        {
            return;
        }

        if (TechTreeHUD.Instance != null && TechTreeHUD.Instance.IsOpen)
        {
            return;
        }

        if (TitleScreenHUD.IsTitleActive)
        {
            return;
        }

        OpenMenu();
    }

    public void ToggleMenu()
    {
        if (_isOpen) CloseMenu();
        else OpenMenu();
    }

    public void OpenMenu()
    {
        if (_isOpen) return;
        _isOpen = true;
        _saveLoadMode = 0;
        _confirmDeletePath = null;
        _userChangedSpeedInMenu = false;

        TimeManager tm = TimeManager.Instance;
        if (tm != null && !TimeManager.IsSpeedLockedByLan)
        {
            _speedBeforePause = tm.speedMultiplier;
            tm.speedMultiplier = 0f;
        }
    }

    public void CloseMenu()
    {
        if (!_isOpen) return;
        _isOpen = false;
        _saveLoadMode = 0;
        _confirmDeletePath = null;

        TimeManager tm = TimeManager.Instance;
        if (tm != null && !TimeManager.IsSpeedLockedByLan && !_userChangedSpeedInMenu && _speedBeforePause > 0f)
        {
            tm.speedMultiplier = _speedBeforePause;
        }

        if (VillageAudioManager.Instance != null)
        {
            VillageAudioManager.Instance.SaveAudioPrefs();
        }
        SaveGraphicsPrefs();
    }

    private void LoadGraphicsPrefs()
    {
        _aaModeIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefAaMode, 3), 0, AaLabels.Length - 1);
        _msaaIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefMsaa, 2), 0, MsaaValues.Length - 1);
        _postProcessingEnabled = PlayerPrefs.GetInt(PrefPostProcess, 1) != 0;
        _bloomEnabled = PlayerPrefs.GetInt(PrefBloom, 1) != 0;
        _fogEnabled = PlayerPrefs.GetInt(PrefFogEnabled, 1) != 0;
        _fogDensity = Mathf.Clamp(PlayerPrefs.GetFloat(PrefFogDensity, 0.0026f), 0f, 0.012f);
        _grassEnabled = GrassSpawner.LoadGrassEnabledPref();
        _cloudsEnabled = StylizedCloudLayer.LoadCloudsEnabledPref();

        BuildAvailableResolutions();
        int defaultMode = Screen.fullScreenMode == FullScreenMode.Windowed ? 2
            : (Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen ? 0 : 1);
        _displayModeIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefDisplayMode, defaultMode), 0, DisplayModeValues.Length - 1);

        int savedW = PlayerPrefs.GetInt(PrefResWidth, Screen.width);
        int savedH = PlayerPrefs.GetInt(PrefResHeight, Screen.height);
        _resolutionIndex = FindClosestResolutionIndex(savedW, savedH);

        int savedMonths = PlayerPrefs.GetInt(PrefRaidFreqMonths, 2);
        _raidFreqIndex = 2;
        for (int i = 0; i < RaidMonthOptions.Length; i++)
        {
            if (RaidMonthOptions[i] == savedMonths)
            {
                _raidFreqIndex = i;
                break;
            }
        }
        _raidDiffIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefRaidDifficulty, 1), 0, 2);
    }

    private void SaveGraphicsPrefs()
    {
        PlayerPrefs.SetInt(PrefAaMode, _aaModeIndex);
        PlayerPrefs.SetInt(PrefMsaa, _msaaIndex);
        PlayerPrefs.SetInt(PrefPostProcess, _postProcessingEnabled ? 1 : 0);
        PlayerPrefs.SetInt(PrefBloom, _bloomEnabled ? 1 : 0);
        PlayerPrefs.SetInt(PrefFogEnabled, _fogEnabled ? 1 : 0);
        PlayerPrefs.SetFloat(PrefFogDensity, _fogDensity);
        PlayerPrefs.SetInt(PrefDisplayMode, _displayModeIndex);
        if (_availableResolutions.Count > 0 && _resolutionIndex >= 0 && _resolutionIndex < _availableResolutions.Count)
        {
            PlayerPrefs.SetInt(PrefResWidth, _availableResolutions[_resolutionIndex].x);
            PlayerPrefs.SetInt(PrefResHeight, _availableResolutions[_resolutionIndex].y);
        }
        PlayerPrefs.SetInt(PrefRaidFreqMonths, RaidMonthOptions[_raidFreqIndex]);
        PlayerPrefs.SetInt(PrefRaidDifficulty, _raidDiffIndex);
        PlayerPrefs.Save();
    }

    private void ApplyRaidSettings(bool persist)
    {
        RaidManager rm = RaidManager.Instance != null ? RaidManager.Instance : FindAnyObjectByType<RaidManager>();
        if (rm != null)
        {
            rm.SetRaidConfig(RaidMonthOptions[_raidFreqIndex], (RaidDifficulty)_raidDiffIndex, clampCurrentTimer: true);
        }

        if (persist)
        {
            SaveGraphicsPrefs();
        }
    }

    private void ResetGraphicsDefaults()
    {
        _aaModeIndex = 3; // SMAA (Med)
        _msaaIndex = 2;   // 4x
        _postProcessingEnabled = true;
        _bloomEnabled = true;
        _fogEnabled = true;
        _fogDensity = 0.0026f;
        _grassEnabled = false;
        _cloudsEnabled = true;
        ApplyGraphicsSettings(persist: true);
    }

    private void BuildAvailableResolutions()
    {
        _availableResolutions.Clear();
        HashSet<long> seen = new HashSet<long>();

        Resolution[] sysRes = Screen.resolutions;
        if (sysRes != null)
        {
            for (int i = 0; i < sysRes.Length; i++)
            {
                int w = sysRes[i].width;
                int h = sysRes[i].height;
                if (w < 1024 || h < 600) continue;
                long key = ((long)w << 32) | (uint)h;
                if (seen.Add(key))
                {
                    _availableResolutions.Add(new Vector2Int(w, h));
                }
            }
        }

        // Guarantee common 16:9 desktop presets are always available (e.g. inside Editor or VMs).
        Vector2Int[] fallbacks =
        {
            new Vector2Int(1280, 720),
            new Vector2Int(1600, 900),
            new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440),
            new Vector2Int(3840, 2160)
        };
        for (int i = 0; i < fallbacks.Length; i++)
        {
            long key = ((long)fallbacks[i].x << 32) | (uint)fallbacks[i].y;
            if (seen.Add(key))
            {
                _availableResolutions.Add(fallbacks[i]);
            }
        }

        _availableResolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
    }

    private int FindClosestResolutionIndex(int targetW, int targetH)
    {
        if (_availableResolutions.Count == 0) return 0;
        int bestIdx = 0;
        long bestDiff = long.MaxValue;
        for (int i = 0; i < _availableResolutions.Count; i++)
        {
            long dw = _availableResolutions[i].x - targetW;
            long dh = _availableResolutions[i].y - targetH;
            long diff = dw * dw + dh * dh;
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private void ApplyDisplaySettings(bool persist)
    {
        if (_availableResolutions.Count == 0) BuildAvailableResolutions();
        Vector2Int res = _availableResolutions[Mathf.Clamp(_resolutionIndex, 0, _availableResolutions.Count - 1)];
        FullScreenMode mode = DisplayModeValues[Mathf.Clamp(_displayModeIndex, 0, DisplayModeValues.Length - 1)];

        Screen.SetResolution(res.x, res.y, mode);
        if (persist)
        {
            SaveGraphicsPrefs();
            InventoryHUD.ShowStatusMessage($"Display: {res.x}×{res.y} ({DisplayModeLabels[_displayModeIndex]})", 2.2f);
        }
    }

    private void ApplyGraphicsSettings(bool persist)
    {
        // 1. MSAA on active URP Pipeline Asset
        UniversalRenderPipelineAsset urpAsset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        if (urpAsset == null)
        {
            urpAsset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        }
        if (urpAsset != null)
        {
            urpAsset.msaaSampleCount = MsaaValues[_msaaIndex];
        }

        // 2. Camera Anti-Aliasing & Post-Processing
        Camera cam = Camera.main ?? FindAnyObjectByType<Camera>();
        if (cam != null)
        {
            UniversalAdditionalCameraData urpCam = cam.GetComponent<UniversalAdditionalCameraData>();
            if (urpCam != null)
            {
                urpCam.renderPostProcessing = _postProcessingEnabled;
                switch (_aaModeIndex)
                {
                    case 0:
                        urpCam.antialiasing = AntialiasingMode.None;
                        break;
                    case 1:
                        urpCam.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                        break;
                    case 2:
                        urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        urpCam.antialiasingQuality = AntialiasingQuality.Low;
                        break;
                    case 3:
                        urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        urpCam.antialiasingQuality = AntialiasingQuality.Medium;
                        break;
                    default:
                        urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        urpCam.antialiasingQuality = AntialiasingQuality.High;
                        break;
                }
            }
        }

        // 3. Global Volume & Bloom toggle
        Volume vol = FindAnyObjectByType<Volume>();
        if (vol != null)
        {
            vol.enabled = _postProcessingEnabled;
            VolumeProfile profile = vol.sharedProfile != null ? vol.sharedProfile : vol.profile;
            if (profile != null && profile.TryGet(out Bloom bloom))
            {
                bloom.active = _bloomEnabled;
            }
        }

        // 4. Atmospheric Fog toggle & density
        DayNightController dnc = DayNightController.Instance != null ? DayNightController.Instance : FindAnyObjectByType<DayNightController>();
        if (dnc != null)
        {
            dnc.enableAtmosphericFog = _fogEnabled;
            dnc.controlFogDensity = true;
            dnc.baseFogDensity = _fogDensity;
            dnc.ApplyLightingImmediate();
        }
        else
        {
            RenderSettings.fog = _fogEnabled;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = _fogDensity;
        }

        GrassSpawner.SetGrassEnabled(_grassEnabled);
        StylizedCloudLayer.SetCloudsEnabled(_cloudsEnabled);

        if (persist)
        {
            SaveGraphicsPrefs();
        }
    }

    private void OnGUI()
    {
        if (!_isOpen) return;

        EnsureStyles();

        // Dim full-screen backdrop.
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _backdropTex);

        if (_saveLoadMode != 0)
        {
            DrawSaveLoadSlotsPanel();
            return;
        }

        const float panelW = 440f;
        const float panelH = 568f;
        float px = (Screen.width - panelW) * 0.5f;
        float py = (Screen.height - panelH) * 0.5f;

        Rect borderRect = new Rect(px - 2f, py - 2f, panelW + 4f, panelH + 4f);
        Rect panelRect = new Rect(px, py, panelW, panelH);

        GUI.DrawTexture(borderRect, _goldBorderTex);
        GUI.Box(panelRect, GUIContent.none, _panelStyle);

        float y = py + 14f;
        GUI.Label(new Rect(px + 16f, y, panelW - 32f, 26f), "MAIN MENU  —  PAUSED", _titleStyle);
        y += 34f;

        // Tab Switcher: Audio | Gameplay & Raids | Graphics
        string[] tabNames = { "Audio", "Gameplay & Raids", "Graphics" };
        float tabW = (panelW - 40f - 12f) / 3f;
        Color prevTabBg = GUI.backgroundColor;
        for (int t = 0; t < tabNames.Length; t++)
        {
            GUI.backgroundColor = _activeTab == t ? new Color(0.95f, 0.78f, 0.34f) : new Color(0.75f, 0.75f, 0.78f);
            if (GUI.Button(new Rect(px + 20f + t * (tabW + 6f), y, tabW, 28f), tabNames[t], _buttonStyle))
            {
                _activeTab = t;
            }
        }
        GUI.backgroundColor = prevTabBg;
        y += 38f;

        VillageAudioManager audio = VillageAudioManager.EnsureInstance();

        if (_activeTab == 0)
        {
            DrawAudioTab(px, y, panelW, audio);
        }
        else if (_activeTab == 1)
        {
            DrawGameplayAndRaidsTab(px, y, panelW);
        }
        else
        {
            DrawGraphicsTab(px, y, panelW);
        }

        // Fixed bottom footer: Save / Load / Resume / Quit
        float footerY = py + panelH - 128f;
        SaveGameManager saveMgr = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
        float halfBtnW = (panelW - 40f - 8f) * 0.5f;

        if (GUI.Button(new Rect(px + 20f, footerY, halfBtnW, 32f), "Save Game...", _buttonStyle))
        {
            if (saveMgr != null)
            {
                _cachedSaveSlots = saveMgr.ListSaveSlots();
                _newSaveNameInput = saveMgr.GetDefaultNewSaveName();
                _saveLoadScroll = Vector2.zero;
                _confirmDeletePath = null;
                _saveLoadMode = 1;
            }
            return;
        }

        bool prevEnabled = GUI.enabled;
        GUI.enabled = saveMgr != null && saveMgr.HasSaveFile();
        if (GUI.Button(new Rect(px + 20f + halfBtnW + 8f, footerY, halfBtnW, 32f), "Load Game...", _buttonStyle))
        {
            _cachedSaveSlots = saveMgr.ListSaveSlots();
            _saveLoadScroll = Vector2.zero;
            _confirmDeletePath = null;
            _saveLoadMode = 2;
            return;
        }
        GUI.enabled = prevEnabled;
        footerY += 40f;

        Color prevResumeBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.36f, 0.68f, 0.40f);
        if (GUI.Button(new Rect(px + 20f, footerY, panelW - 40f, 34f), "Resume Game  [Esc]", _buttonStyle))
        {
            CloseMenu();
            return;
        }
        GUI.backgroundColor = prevResumeBg;
        footerY += 40f;

        Color prevQuitBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.72f, 0.28f, 0.24f);
        if (GUI.Button(new Rect(px + 20f, footerY, panelW - 40f, 30f), "Quit Game", _buttonStyle))
        {
            audio.SaveAudioPrefs();
            SaveGraphicsPrefs();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        GUI.backgroundColor = prevQuitBg;
    }

    private void DrawAudioTab(float px, float y, float panelW, VillageAudioManager audio)
    {
        GUI.Label(new Rect(px + 20f, y, panelW - 40f, 22f), "Audio Mixer", _sectionStyle);
        y += 28f;

        float master = audio.masterVolume;
        float sfx = audio.masterSfxVolume;
        float windNorm = Mathf.Clamp01(audio.ambientWindVolume / 0.5f);
        bool muted = audio.muted;

        float nextMaster = DrawPercentSlider(px + 20f, y, panelW - 40f, "Master", master);
        y += 34f;
        float nextSfx = DrawPercentSlider(px + 20f, y, panelW - 40f, "SFX", sfx);
        y += 34f;
        float nextWindNorm = DrawPercentSlider(px + 20f, y, panelW - 40f, "Ambient Wind", windNorm);
        y += 38f;

        bool nextMuted = GUI.Toggle(new Rect(px + 20f, y, 140f, 24f), muted, "  Mute All Audio");
        if (GUI.Button(new Rect(px + panelW - 132f, y - 2f, 112f, 26f), "Test SFX", _buttonStyle))
        {
            Camera cam = Camera.main;
            Vector3 pos = cam != null ? cam.transform.position : Vector3.zero;
            VillageAudioManager.PlaySfx(VillageSfx.CoinClink, pos, 0.9f);
        }

        if (!Mathf.Approximately(nextMaster, master) ||
            !Mathf.Approximately(nextSfx, sfx) ||
            !Mathf.Approximately(nextWindNorm, windNorm) ||
            nextMuted != muted)
        {
            audio.SetAudioVolumes(nextMaster, nextSfx, nextWindNorm * 0.5f, nextMuted, persist: true);
        }
    }

    private void DrawGameplayAndRaidsTab(float px, float y, float panelW)
    {
        bool lanLocked = TimeManager.IsSpeedLockedByLan;
        GUI.Label(new Rect(px + 20f, y, panelW - 40f, 22f), lanLocked ? "Game Speed (Locked to 1x in LAN)" : "Game Speed", _sectionStyle);
        y += 26f;

        TimeManager tm = TimeManager.Instance;
        float[] speeds = { 0f, 1f, 2f, 4f };
        string[] speedLabels = { "Pause", "1x", "2x", "4x" };
        float sBtnW = (panelW - 40f - 18f) / 4f;
        bool prevSpdEnabled = GUI.enabled;
        GUI.enabled = !lanLocked;
        for (int i = 0; i < speeds.Length; i++)
        {
            bool active = tm != null && Mathf.Approximately(tm.speedMultiplier, speeds[i]);
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = active ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
            if (GUI.Button(new Rect(px + 20f + i * (sBtnW + 6f), y, sBtnW, 28f), speedLabels[i], _buttonStyle))
            {
                if (tm != null && !lanLocked)
                {
                    tm.speedMultiplier = speeds[i];
                    _userChangedSpeedInMenu = true;
                    if (speeds[i] > 0f) _speedBeforePause = speeds[i];
                }
            }
            GUI.backgroundColor = prevBg;
        }
        GUI.enabled = prevSpdEnabled;
        y += 42f;

        GUI.Label(new Rect(px + 20f, y, panelW - 40f, 22f), "Raider Waves & Difficulty", _sectionStyle);
        y += 28f;

        bool raidChanged = false;

        // Raid Frequency (Every X Months)
        GUI.Label(new Rect(px + 20f, y + 3f, 136f, 22f), "Raid Frequency", _labelStyle);
        if (GUI.Button(new Rect(px + 160f, y, panelW - 180f, 26f), RaidMonthLabels[_raidFreqIndex], _buttonStyle))
        {
            _raidFreqIndex = (_raidFreqIndex + 1) % RaidMonthOptions.Length;
            raidChanged = true;
        }
        y += 36f;

        // Raid Strength (Easy 75% / Medium 100% / Hard 125% of current army force)
        GUI.Label(new Rect(px + 20f, y, panelW - 40f, 20f), "Raid Strength (% of Current Army Force)", _labelStyle);
        y += 24f;

        float dBtnW = (panelW - 40f - 12f) / 3f;
        for (int i = 0; i < RaidDiffLabels.Length; i++)
        {
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = _raidDiffIndex == i ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
            if (GUI.Button(new Rect(px + 20f + i * (dBtnW + 6f), y, dBtnW, 28f), RaidDiffLabels[i], _buttonStyle))
            {
                if (_raidDiffIndex != i)
                {
                    _raidDiffIndex = i;
                    raidChanged = true;
                }
            }
            GUI.backgroundColor = prevBg;
        }
        y += 38f;

        if (raidChanged)
        {
            ApplyRaidSettings(persist: true);
        }

        RaidManager rm = RaidManager.Instance != null ? RaidManager.Instance : FindAnyObjectByType<RaidManager>();
        if (rm != null)
        {
            float armyEquiv = rm.ComputeVillageArmyForce(out int soldiers);
            string info = $"{rm.GetNextRaidCountdownLabel()}  |  Army: {soldiers} soldier(s) (~{armyEquiv:0.0} force)";
            GUI.Label(new Rect(px + 20f, y, panelW - 40f, 22f), info, _labelStyle);
            y += 26f;
        }

        ImmigrationManager imm = ImmigrationManager.Instance != null ? ImmigrationManager.Instance : FindAnyObjectByType<ImmigrationManager>();
        if (imm != null)
        {
            imm.enableDailyRoutine = GUI.Toggle(new Rect(px + 20f, y, panelW - 40f, 22f), imm.enableDailyRoutine, "  Villager Dusk/Night Daily Routine");
            y += 24f;
        }

        bool nextFloating = GUI.Toggle(new Rect(px + 20f, y, panelW - 40f, 22f), FloatingTextHUD.ShowFloatingNumbers, "  Show Floating Combat & Harvest Numbers");
        if (nextFloating != FloatingTextHUD.ShowFloatingNumbers)
        {
            FloatingTextHUD.ShowFloatingNumbers = nextFloating;
        }
        y += 24f;

        FogOfWarManager fow = FogOfWarManager.Instance;
        if (fow != null)
        {
            bool nextFow = GUI.Toggle(new Rect(px + 20f, y, panelW - 40f, 22f), fow.fogOfWarEnabled, "  RTS Fog of War (Unexplored Shroud)");
            if (nextFow != fow.fogOfWarEnabled)
            {
                fow.SetFogOfWarEnabled(nextFow);
            }
            y += 24f;
        }

        DayNightController dnc = DayNightController.Instance != null ? DayNightController.Instance : FindAnyObjectByType<DayNightController>();
        if (dnc != null)
        {
            bool nextDayNight = GUI.Toggle(new Rect(px + 20f, y, panelW - 40f, 22f), dnc.enableDayNightCycle, "  Day / Night Lighting Cycle (Off = Permanent Daylight)");
            if (nextDayNight != dnc.enableDayNightCycle)
            {
                dnc.SetDayNightCycleEnabled(nextDayNight);
            }
            y += 24f;
        }

        SaveGameManager sgm = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
        if (sgm != null)
        {
            bool nextAuto = GUI.Toggle(new Rect(px + 20f, y, 200f, 22f), sgm.autoSaveEnabled, "  Periodic Auto-Save");
            if (nextAuto != sgm.autoSaveEnabled)
            {
                sgm.SetAutoSaveConfig(nextAuto, sgm.autoSaveIntervalMinutes, persist: true);
            }

            if (sgm.autoSaveEnabled)
            {
                if (GUI.Button(new Rect(px + 224f, y - 2f, panelW - 244f, 24f), $"Every {Mathf.RoundToInt(sgm.autoSaveIntervalMinutes)} min", _buttonStyle))
                {
                    float nextMins = sgm.autoSaveIntervalMinutes < 4f ? 5f : (sgm.autoSaveIntervalMinutes < 9f ? 10f : 2f);
                    sgm.SetAutoSaveConfig(true, nextMins, persist: true);
                }
            }
        }
    }

    private void DrawGraphicsTab(float px, float y, float panelW)
    {
        string gpuInfo = $"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})";
        GUI.Label(new Rect(px + 20f, y, panelW - 40f, 20f), gpuInfo, _labelStyle);
        y += 22f;

        GUI.Label(new Rect(px + 20f, y, panelW - 40f, 22f), "Display, Resolution & URP Graphics", _sectionStyle);
        y += 24f;

        // 0a. Display Mode (Fullscreen / Borderless / Windowed)
        GUI.Label(new Rect(px + 20f, y + 3f, 118f, 22f), "Display Mode", _labelStyle);
        float dBtnW = (panelW - 166f - 12f) / 3f;
        for (int i = 0; i < DisplayModeLabels.Length; i++)
        {
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = _displayModeIndex == i ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
            if (GUI.Button(new Rect(px + 146f + i * (dBtnW + 6f), y, dBtnW, 24f), DisplayModeLabels[i], _buttonStyle))
            {
                if (_displayModeIndex != i)
                {
                    _displayModeIndex = i;
                    ApplyDisplaySettings(persist: true);
                }
            }
            GUI.backgroundColor = prevBg;
        }
        y += 30f;

        // 0b. Resolution Selector (< WxH > + Apply)
        if (_availableResolutions.Count == 0) BuildAvailableResolutions();
        Vector2Int curRes = _availableResolutions[Mathf.Clamp(_resolutionIndex, 0, _availableResolutions.Count - 1)];
        GUI.Label(new Rect(px + 20f, y + 3f, 118f, 22f), "Resolution", _labelStyle);
        if (GUI.Button(new Rect(px + 146f, y, 28f, 24f), "<", _buttonStyle))
        {
            _resolutionIndex = (_resolutionIndex - 1 + _availableResolutions.Count) % _availableResolutions.Count;
        }
        GUI.Label(new Rect(px + 178f, y + 3f, 116f, 22f), $"{curRes.x} × {curRes.y}", _labelStyle);
        if (GUI.Button(new Rect(px + 296f, y, 28f, 24f), ">", _buttonStyle))
        {
            _resolutionIndex = (_resolutionIndex + 1) % _availableResolutions.Count;
        }
        if (GUI.Button(new Rect(px + 330f, y, panelW - 350f, 24f), "Apply", _buttonStyle))
        {
            ApplyDisplaySettings(persist: true);
        }
        y += 34f;

        bool changed = false;

        // 1. Camera Anti-Aliasing cycle (Off / FXAA / SMAA Low-Med-High)
        GUI.Label(new Rect(px + 20f, y + 3f, 140f, 22f), "Anti-Aliasing", _labelStyle);
        if (GUI.Button(new Rect(px + 168f, y, panelW - 188f, 26f), AaLabels[_aaModeIndex], _buttonStyle))
        {
            _aaModeIndex = (_aaModeIndex + 1) % AaLabels.Length;
            changed = true;
        }
        y += 34f;

        // 2. MSAA cycle (Off / 2x / 4x)
        GUI.Label(new Rect(px + 20f, y + 3f, 140f, 22f), "MSAA Quality", _labelStyle);
        float mBtnW = (panelW - 188f - 12f) / 3f;
        for (int i = 0; i < MsaaLabels.Length; i++)
        {
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = _msaaIndex == i ? new Color(0.95f, 0.78f, 0.34f) : Color.white;
            if (GUI.Button(new Rect(px + 168f + i * (mBtnW + 6f), y, mBtnW, 26f), MsaaLabels[i], _buttonStyle))
            {
                if (_msaaIndex != i)
                {
                    _msaaIndex = i;
                    changed = true;
                }
            }
            GUI.backgroundColor = prevBg;
        }
        y += 36f;

        // 3. Post-Processing & Bloom toggles
        bool nextPP = GUI.Toggle(new Rect(px + 20f, y, 180f, 24f), _postProcessingEnabled, "  Post-Processing (ACES)");
        bool nextBloom = GUI.Toggle(new Rect(px + 220f, y, 160f, 24f), _bloomEnabled, "  Soft Bloom");
        if (nextPP != _postProcessingEnabled || nextBloom != _bloomEnabled)
        {
            _postProcessingEnabled = nextPP;
            _bloomEnabled = nextBloom;
            changed = true;
        }
        y += 32f;

        // 4. Seasonal Atmospheric Fog, 3D Grass Foliage (default OFF) & Sky Clouds
        bool nextFog = GUI.Toggle(new Rect(px + 20f, y, 140f, 24f), _fogEnabled, "  Atmos. Fog");
        bool nextGrass = GUI.Toggle(new Rect(px + 162f, y, 126f, 24f), _grassEnabled, "  3D Grass");
        bool nextClouds = GUI.Toggle(new Rect(px + 292f, y, 118f, 24f), _cloudsEnabled, "  Sky Clouds");
        if (nextFog != _fogEnabled || nextGrass != _grassEnabled || nextClouds != _cloudsEnabled)
        {
            _fogEnabled = nextFog;
            _grassEnabled = nextGrass;
            _cloudsEnabled = nextClouds;
            changed = true;
        }
        y += 30f;

        bool prevEnabled = GUI.enabled;
        GUI.enabled = _fogEnabled;
        GUI.Label(new Rect(px + 20f, y, 108f, 22f), "Fog Density", _labelStyle);
        float sliderX = px + 130f;
        float sliderW = panelW - 210f;
        float nextDensity = GUI.HorizontalSlider(new Rect(sliderX, y + 6f, sliderW, 18f), _fogDensity, 0.0005f, 0.010f);
        GUI.Label(new Rect(sliderX + sliderW + 8f, y, 54f, 22f), nextDensity.ToString("0.0000"), _labelStyle);
        GUI.enabled = prevEnabled;
        if (!Mathf.Approximately(nextDensity, _fogDensity))
        {
            _fogDensity = nextDensity;
            changed = true;
        }
        y += 36f;

        if (GUI.Button(new Rect(px + 20f, y, 164f, 26f), "Reset Graphics Defaults", _buttonStyle))
        {
            ResetGraphicsDefaults();
            return;
        }

        if (changed)
        {
            ApplyGraphicsSettings(persist: true);
        }
    }

    private float DrawPercentSlider(float x, float y, float width, string label, float value)
    {
        GUI.Label(new Rect(x, y, 108f, 22f), label, _labelStyle);
        float sliderX = x + 110f;
        float sliderW = width - 160f;
        float next = GUI.HorizontalSlider(new Rect(sliderX, y + 6f, sliderW, 18f), value, 0f, 1f);
        GUI.Label(new Rect(sliderX + sliderW + 8f, y, 42f, 22f), $"{Mathf.RoundToInt(next * 100f)}%", _labelStyle);
        return next;
    }

    private void DrawSaveLoadSlotsPanel()
    {
        bool isSaveMode = _saveLoadMode == 1;
        const float panelW = 520f;
        const float panelH = 490f;
        float px = (Screen.width - panelW) * 0.5f;
        float py = (Screen.height - panelH) * 0.5f;

        GUI.DrawTexture(new Rect(px - 2f, py - 2f, panelW + 4f, panelH + 4f), _goldBorderTex);
        GUI.Box(new Rect(px, py, panelW, panelH), GUIContent.none, _panelStyle);

        float bx = px + 20f;
        float contentW = panelW - 40f;
        float y = py + 14f;

        GUI.Label(new Rect(px + 16f, y, panelW - 32f, 26f), isSaveMode ? "SAVE SETTLEMENT" : "LOAD SAVED SETTLEMENT", _titleStyle);
        y += 34f;

        SaveGameManager saveMgr = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
        Color prevBg = GUI.backgroundColor;

        if (isSaveMode)
        {
            GUI.Label(new Rect(bx, y, contentW, 20f), "New Save Name:", _sectionStyle);
            y += 22f;

            _newSaveNameInput = GUI.TextField(new Rect(bx, y, contentW - 148f, 28f), _newSaveNameInput ?? string.Empty, 48);
            GUI.backgroundColor = new Color(0.34f, 0.68f, 0.38f);
            if (GUI.Button(new Rect(bx + contentW - 140f, y, 140f, 28f), "Save New Slot", _buttonStyle))
            {
                if (saveMgr != null && saveMgr.SaveToNamedSlot(_newSaveNameInput))
                {
                    _cachedSaveSlots = saveMgr.ListSaveSlots();
                    _newSaveNameInput = saveMgr.GetDefaultNewSaveName();
                }
            }
            GUI.backgroundColor = prevBg;
            y += 34f;

            GUI.backgroundColor = new Color(0.86f, 0.70f, 0.30f);
            if (GUI.Button(new Rect(bx, y, contentW, 26f), "Quick Save [F5] (Overwrites Quick Save)", _buttonStyle))
            {
                if (saveMgr != null)
                {
                    saveMgr.SaveGame();
                    _cachedSaveSlots = saveMgr.ListSaveSlots();
                }
            }
            GUI.backgroundColor = prevBg;
            y += 34f;
        }

        float listH = (py + panelH - 52f) - y;
        Rect scrollViewRect = new Rect(bx, y, contentW, listH);
        const float rowH = 54f;
        float innerH = Mathf.Max(listH - 4f, _cachedSaveSlots.Count * (rowH + 6f));

        _saveLoadScroll = GUI.BeginScrollView(scrollViewRect, _saveLoadScroll, new Rect(0f, 0f, contentW - 20f, innerH));
        if (_cachedSaveSlots.Count == 0)
        {
            GUI.Label(new Rect(0f, 20f, contentW - 20f, 24f), "No saved games yet.", _labelStyle);
        }
        else
        {
            float rowW = contentW - 24f;
            for (int i = 0; i < _cachedSaveSlots.Count; i++)
            {
                SaveGameManager.SaveSlotInfo slot = _cachedSaveSlots[i];
                float ry = i * (rowH + 6f);
                GUI.DrawTexture(new Rect(0f, ry, rowW, rowH), _slotBgTex);

                string badge = slot.isQuickSave ? " [Quick]" : (slot.isAutoSave ? " [Auto]" : string.Empty);
                GUI.Label(new Rect(10f, ry + 5f, rowW - 170f, 22f), slot.saveName + badge, _slotTitleStyle);
                string meta = $"{slot.mapDisplayName}  |  M{slot.currentMonth} D{slot.currentDay}  |  {slot.villagerCount} Pop  |  {slot.savedAtDisplay}";
                GUI.Label(new Rect(10f, ry + 27f, rowW - 170f, 20f), meta, _slotMetaStyle);

                if (isSaveMode)
                {
                    GUI.backgroundColor = new Color(0.86f, 0.70f, 0.30f);
                    if (GUI.Button(new Rect(rowW - 156f, ry + 11f, 84f, 32f), "Overwrite", _buttonStyle))
                    {
                        if (saveMgr != null && saveMgr.SaveToNamedSlot(slot.saveName, slot.filePath))
                        {
                            _cachedSaveSlots = saveMgr.ListSaveSlots();
                        }
                    }
                }
                else
                {
                    GUI.backgroundColor = new Color(0.34f, 0.68f, 0.38f);
                    if (GUI.Button(new Rect(rowW - 156f, ry + 11f, 84f, 32f), "Load", _buttonStyle))
                    {
                        GUI.backgroundColor = prevBg;
                        GUI.EndScrollView();
                        CloseMenu();
                        saveMgr?.LoadFromPath(slot.filePath);
                        return;
                    }
                }

                bool confirming = string.Equals(_confirmDeletePath, slot.filePath, System.StringComparison.OrdinalIgnoreCase);
                GUI.backgroundColor = confirming ? new Color(0.92f, 0.22f, 0.18f) : new Color(0.58f, 0.26f, 0.24f);
                if (GUI.Button(new Rect(rowW - 68f, ry + 11f, 62f, 32f), confirming ? "Sure?" : "Del", _buttonStyle))
                {
                    if (confirming)
                    {
                        if (saveMgr != null && saveMgr.DeleteSaveSlot(slot.filePath))
                        {
                            _cachedSaveSlots = saveMgr.ListSaveSlots();
                        }
                        _confirmDeletePath = null;
                        GUI.backgroundColor = prevBg;
                        GUI.EndScrollView();
                        return;
                    }
                    else
                    {
                        _confirmDeletePath = slot.filePath;
                    }
                }
                GUI.backgroundColor = prevBg;
            }
        }
        GUI.EndScrollView();

        GUI.backgroundColor = new Color(0.50f, 0.52f, 0.56f);
        if (GUI.Button(new Rect(bx, py + panelH - 42f, contentW, 30f), "Back to Menu", _buttonStyle))
        {
            _saveLoadMode = 0;
            _confirmDeletePath = null;
        }
        GUI.backgroundColor = prevBg;
    }

    private void EnsureStyles()
    {
        if (_backdropTex == null) _backdropTex = MakeTex(new Color(0.03f, 0.02f, 0.02f, 0.58f));
        if (_panelBgTex == null) _panelBgTex = MakeTex(new Color(0.11f, 0.09f, 0.07f, 0.96f));
        if (_slotBgTex == null) _slotBgTex = MakeTex(new Color(0.18f, 0.16f, 0.14f, 0.92f));
        if (_goldBorderTex == null) _goldBorderTex = MakeTex(new Color(0.66f, 0.52f, 0.26f, 0.92f));

        if (_panelStyle == null)
        {
            _panelStyle = new GUIStyle(GUI.skin.box);
            _panelStyle.normal.background = _panelBgTex;
        }

        if (_titleStyle == null)
        {
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _titleStyle.normal.textColor = new Color(1.0f, 0.90f, 0.64f, 1f);
        }

        if (_sectionStyle == null)
        {
            _sectionStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };
            _sectionStyle.normal.textColor = new Color(0.92f, 0.82f, 0.58f, 1f);
        }

        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13
            };
            _labelStyle.normal.textColor = new Color(0.92f, 0.90f, 0.84f, 1f);
        }

        if (_buttonStyle == null)
        {
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };
        }

        if (_slotTitleStyle == null)
        {
            _slotTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _slotTitleStyle.normal.textColor = new Color(0.96f, 0.88f, 0.62f, 1f);
        }

        if (_slotMetaStyle == null)
        {
            _slotMetaStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft
            };
            _slotMetaStyle.normal.textColor = new Color(0.80f, 0.79f, 0.76f, 1f);
        }
    }

    private static Texture2D MakeTex(Color color)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }

    private static void DestroyTex(ref Texture2D tex)
    {
        if (tex != null)
        {
            Destroy(tex);
            tex = null;
        }
    }
}
