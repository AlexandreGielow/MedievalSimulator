using System.Collections.Generic;
using UnityEngine;

public enum VillageSfx
{
    WoodChop,
    StoneMine,
    AnvilClang,
    BowTwang,
    CrossbowSnap,
    SwordClash,
    GateCreak,
    BuildHammer,
    RamImpact,
    CoinClink,
    ShieldBlock
}

/// <summary>
/// Lightweight procedural medieval audio & ambient forest wind manager.
/// Generates crisp, organic SFX AudioClips at startup (with optional Inspector AudioClip overrides),
/// plays them through a small spatialized AudioSource pool with pitch jitter & anti-spam throttling,
/// and loops a gentle seasonal forest wind ambience.
/// </summary>
public class VillageAudioManager : MonoBehaviour
{
    public static VillageAudioManager Instance { get; private set; }

    public const string PrefMasterKey = "MedievalSim_Audio_Master";
    public const string PrefSfxKey = "MedievalSim_Audio_SFX";
    public const string PrefWindKey = "MedievalSim_Audio_Wind";
    public const string PrefMutedKey = "MedievalSim_Audio_Muted";

    [Header("Master Volume")]
    public bool muted = false;
    [Range(0f, 1f)] public float masterVolume = 1.0f;
    [Range(0f, 1f)] public float masterSfxVolume = 0.65f;
    [Range(0f, 0.5f)] public float ambientWindVolume = 0.14f;

    [Header("Optional Custom Clip Overrides")]
    public AudioClip woodChopOverride;
    public AudioClip stoneMineOverride;
    public AudioClip anvilClangOverride;
    public AudioClip bowTwangOverride;
    public AudioClip crossbowSnapOverride;
    public AudioClip swordClashOverride;
    public AudioClip gateCreakOverride;
    public AudioClip buildHammerOverride;
    public AudioClip ramImpactOverride;
    public AudioClip coinClinkOverride;
    public AudioClip ambientWindOverride;

    private const int SfxPoolSize = 10;
    private readonly List<AudioSource> _sfxPool = new List<AudioSource>(SfxPoolSize);
    private readonly Dictionary<VillageSfx, AudioClip> _clips = new Dictionary<VillageSfx, AudioClip>();
    private readonly Dictionary<VillageSfx, float> _lastPlayedTime = new Dictionary<VillageSfx, float>();
    private readonly List<AudioClip> _proceduralClipsToDispose = new List<AudioClip>(12);

    private AudioSource _ambientSource;
    private AudioSource _rainSource;
    private float _rainAmbienceWeight;
    private int _poolCursor;

    public void SetRainAmbienceWeight(float weight)
    {
        _rainAmbienceWeight = Mathf.Clamp01(weight);
    }

    public static VillageAudioManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        VillageAudioManager existing = FindFirstObjectByType<VillageAudioManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            return gm.AddComponent<VillageAudioManager>();
        }

        return new GameObject("VillageAudioManager").AddComponent<VillageAudioManager>();
    }

    public static void PlaySfx(VillageSfx sfx, Vector3 worldPosition, float volumeScale = 1f)
    {
        if (!Application.isPlaying) return;
        VillageAudioManager mgr = Instance != null ? Instance : EnsureInstance();
        if (mgr != null)
        {
            mgr.PlaySfxInternal(sfx, worldPosition, volumeScale);
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        LoadAudioPrefs();
        BuildPool();
        BuildClips();
        StartAmbientWind();
    }

    public void LoadAudioPrefs()
    {
        if (PlayerPrefs.HasKey(PrefMasterKey)) masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterKey, 1.0f));
        if (PlayerPrefs.HasKey(PrefSfxKey)) masterSfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfxKey, 0.65f));
        if (PlayerPrefs.HasKey(PrefWindKey)) ambientWindVolume = Mathf.Clamp(PlayerPrefs.GetFloat(PrefWindKey, 0.14f), 0f, 0.5f);
        if (PlayerPrefs.HasKey(PrefMutedKey)) muted = PlayerPrefs.GetInt(PrefMutedKey, 0) != 0;
    }

    public void SaveAudioPrefs()
    {
        PlayerPrefs.SetFloat(PrefMasterKey, Mathf.Clamp01(masterVolume));
        PlayerPrefs.SetFloat(PrefSfxKey, Mathf.Clamp01(masterSfxVolume));
        PlayerPrefs.SetFloat(PrefWindKey, Mathf.Clamp(ambientWindVolume, 0f, 0.5f));
        PlayerPrefs.SetInt(PrefMutedKey, muted ? 1 : 0);
        PlayerPrefs.Save();
    }

    public void SetAudioVolumes(float master, float sfx, float wind, bool isMuted, bool persist = true)
    {
        masterVolume = Mathf.Clamp01(master);
        masterSfxVolume = Mathf.Clamp01(sfx);
        ambientWindVolume = Mathf.Clamp(wind, 0f, 0.5f);
        muted = isMuted;
        if (persist)
        {
            SaveAudioPrefs();
        }
    }

    private void OnDestroy()
    {
        for (int i = 0; i < _proceduralClipsToDispose.Count; i++)
        {
            if (_proceduralClipsToDispose[i] != null)
            {
                Destroy(_proceduralClipsToDispose[i]);
            }
        }
        _proceduralClipsToDispose.Clear();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (_ambientSource == null) return;

        if (muted || masterVolume <= 0.001f || ambientWindVolume <= 0.001f)
        {
            _ambientSource.volume = 0f;
            if (_rainSource != null) _rainSource.volume = 0f;
            return;
        }

        // Gentle organic wind swell, brisker in Autumn/Winter.
        float seasonMult = 1.0f;
        TimeManager tm = TimeManager.Instance;
        if (tm != null)
        {
            if (tm.CurrentSeason == Season.Winter) seasonMult = 1.35f;
            else if (tm.CurrentSeason == Season.Autumn) seasonMult = 1.18f;
        }

        float gust = 0.78f + 0.22f * Mathf.Sin(Time.time * 0.37f) * Mathf.Cos(Time.time * 0.19f);
        _ambientSource.volume = Mathf.Clamp01(masterVolume * ambientWindVolume * seasonMult * gust);
        _ambientSource.pitch = 0.94f + 0.08f * Mathf.Sin(Time.time * 0.23f);

        if (_rainSource != null)
        {
            float rainVol = Mathf.Clamp01(masterVolume * ambientWindVolume * 1.45f * _rainAmbienceWeight);
            _rainSource.volume = rainVol;
            if (rainVol > 0.002f && !_rainSource.isPlaying) _rainSource.Play();
            else if (rainVol <= 0.002f && _rainSource.isPlaying) _rainSource.Pause();
        }
    }

    private void PlaySfxInternal(VillageSfx sfx, Vector3 worldPosition, float volumeScale)
    {
        if (muted || masterVolume <= 0.001f || masterSfxVolume <= 0.001f || _sfxPool.Count == 0)
        {
            return;
        }

        float now = Time.unscaledTime;
        if (_lastPlayedTime.TryGetValue(sfx, out float lastTime) && now - lastTime < 0.07f)
        {
            return;
        }
        _lastPlayedTime[sfx] = now;

        if (!_clips.TryGetValue(sfx, out AudioClip clip) || clip == null)
        {
            return;
        }

        AudioSource src = _sfxPool[_poolCursor];
        _poolCursor = (_poolCursor + 1) % _sfxPool.Count;
        if (src == null) return;

        src.transform.position = worldPosition;
        src.pitch = Random.Range(0.92f, 1.08f);
        src.volume = Mathf.Clamp01(masterVolume * masterSfxVolume * volumeScale);
        src.PlayOneShot(clip);
    }

    private void BuildPool()
    {
        _sfxPool.Clear();
        for (int i = 0; i < SfxPoolSize; i++)
        {
            GameObject go = new GameObject($"SFXVoice_{i}");
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0.70f;
            src.minDistance = 8f;
            src.maxDistance = 54f;
            src.rolloffMode = AudioRolloffMode.Linear;
            _sfxPool.Add(src);
        }
    }

    private void BuildClips()
    {
        RegisterClip(VillageSfx.WoodChop, woodChopOverride, SynthesizeWoodChop());
        RegisterClip(VillageSfx.StoneMine, stoneMineOverride, SynthesizeStoneMine());
        RegisterClip(VillageSfx.AnvilClang, anvilClangOverride, SynthesizeAnvilClang());
        RegisterClip(VillageSfx.BowTwang, bowTwangOverride, SynthesizeBowTwang());
        RegisterClip(VillageSfx.CrossbowSnap, crossbowSnapOverride, SynthesizeCrossbowSnap());
        RegisterClip(VillageSfx.SwordClash, swordClashOverride, SynthesizeSwordClash());
        RegisterClip(VillageSfx.GateCreak, gateCreakOverride, SynthesizeGateCreak());
        RegisterClip(VillageSfx.BuildHammer, buildHammerOverride, SynthesizeBuildHammer());
        RegisterClip(VillageSfx.RamImpact, ramImpactOverride, SynthesizeRamImpact());
        RegisterClip(VillageSfx.CoinClink, coinClinkOverride, SynthesizeCoinClink());
        RegisterClip(VillageSfx.ShieldBlock, null, SynthesizeShieldBlock());
    }

    private void RegisterClip(VillageSfx sfx, AudioClip overrideClip, AudioClip proceduralClip)
    {
        if (overrideClip != null)
        {
            _clips[sfx] = overrideClip;
            if (proceduralClip != null) Destroy(proceduralClip);
        }
        else
        {
            _clips[sfx] = proceduralClip;
            if (proceduralClip != null) _proceduralClipsToDispose.Add(proceduralClip);
        }
    }

    private void StartAmbientWind()
    {
        GameObject go = new GameObject("AmbientForestWind");
        go.transform.SetParent(transform, false);
        _ambientSource = go.AddComponent<AudioSource>();
        _ambientSource.playOnAwake = false;
        _ambientSource.loop = true;
        _ambientSource.spatialBlend = 0f;
        _ambientSource.volume = ambientWindVolume;

        AudioClip windClip = ambientWindOverride != null ? ambientWindOverride : SynthesizeAmbientWind();
        if (ambientWindOverride == null && windClip != null)
        {
            _proceduralClipsToDispose.Add(windClip);
        }

        _ambientSource.clip = windClip;
        _ambientSource.Play();

        // Dedicated looping rain ambience source (volume driven smoothly by WeatherManager).
        GameObject rainGo = new GameObject("AmbientRain");
        rainGo.transform.SetParent(transform, false);
        _rainSource = rainGo.AddComponent<AudioSource>();
        _rainSource.playOnAwake = false;
        _rainSource.loop = true;
        _rainSource.spatialBlend = 0f;
        _rainSource.volume = 0f;

        AudioClip rainClip = SynthesizeAmbientRain();
        if (rainClip != null)
        {
            _proceduralClipsToDispose.Add(rainClip);
            _rainSource.clip = rainClip;
        }
    }

    private static AudioClip SynthesizeAmbientRain()
    {
        const int sr = 22050;
        int n = sr * 4;
        float[] samples = new float[n];
        System.Random rng = new System.Random(7731);
        float lp1 = 0f;
        float lp2 = 0f;

        for (int i = 0; i < n; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (white - lp1) * 0.18f;
            lp2 += (lp1 - lp2) * 0.06f;
            float rain = (lp1 - lp2 * 0.45f) * 0.42f;
            float fade = 1f;
            if (i < 440) fade = i / 440f;
            else if (i > n - 440) fade = (n - i) / 440f;
            samples[i] = Mathf.Clamp(rain * fade, -0.8f, 0.8f);
        }

        AudioClip clip = AudioClip.Create("Procedural_AmbientRain", n, 1, sr, false);
        clip.SetData(samples, 0);
        return clip;
    }

    // --- Lightweight Procedural Medieval Audio Synthesizers ---

    private static AudioClip SynthesizeWoodChop()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.16f);
        float[] d = new float[n];
        System.Random rng = new System.Random(101);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float env = Mathf.Exp(-t * 28f);
            float body = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(175f, 75f, t / 0.16f) * t) * 0.72f;
            float crack = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 55f) * 0.48f;
            d[i] = Mathf.Clamp((body + crack) * env, -1f, 1f);
        }

        return MakeClip("SFX_WoodChop", d, sr);
    }

    private static AudioClip SynthesizeStoneMine()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.22f);
        float[] d = new float[n];
        System.Random rng = new System.Random(202);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float ping = (Mathf.Sin(2f * Mathf.PI * 1680f * t) * 0.45f +
                          Mathf.Sin(2f * Mathf.PI * 2490f * t) * 0.30f) * Mathf.Exp(-t * 20f);
            float grit = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 42f) * 0.45f;
            d[i] = Mathf.Clamp(ping + grit, -1f, 1f);
        }

        return MakeClip("SFX_StoneMine", d, sr);
    }

    private static AudioClip SynthesizeAnvilClang()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.48f);
        float[] d = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float env = Mathf.Exp(-t * 6.5f);
            float ring =
                Mathf.Sin(2f * Mathf.PI * 980f * t) * 0.42f +
                Mathf.Sin(2f * Mathf.PI * 1540f * t) * 0.32f +
                Mathf.Sin(2f * Mathf.PI * 2310f * t) * 0.20f +
                Mathf.Sin(2f * Mathf.PI * 3420f * t) * 0.12f;
            d[i] = Mathf.Clamp(ring * env * 0.75f, -1f, 1f);
        }

        return MakeClip("SFX_AnvilClang", d, sr);
    }

    private static AudioClip SynthesizeBowTwang()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.20f);
        float[] d = new float[n];
        System.Random rng = new System.Random(303);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float freq = Mathf.Lerp(260f, 140f, t / 0.20f);
            float twang = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.55f +
                           Mathf.Sin(2f * Mathf.PI * freq * 2.02f * t) * 0.22f) * Mathf.Exp(-t * 18f);
            float whoosh = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 25f) * 0.18f;
            d[i] = Mathf.Clamp(twang + whoosh, -1f, 1f);
        }

        return MakeClip("SFX_BowTwang", d, sr);
    }

    private static AudioClip SynthesizeCrossbowSnap()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.14f);
        float[] d = new float[n];
        System.Random rng = new System.Random(404);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float click = Mathf.Sin(2f * Mathf.PI * 1250f * t) * Mathf.Exp(-t * 55f) * 0.55f;
            float snap = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 48f) * 0.55f;
            float body = Mathf.Sin(2f * Mathf.PI * 310f * t) * Mathf.Exp(-t * 28f) * 0.35f;
            d[i] = Mathf.Clamp(click + snap + body, -1f, 1f);
        }

        return MakeClip("SFX_CrossbowSnap", d, sr);
    }

    private static AudioClip SynthesizeSwordClash()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.24f);
        float[] d = new float[n];
        System.Random rng = new System.Random(505);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float metal = (Mathf.Sin(2f * Mathf.PI * 1820f * t) * 0.35f +
                           Mathf.Sin(2f * Mathf.PI * 2760f * t) * 0.28f +
                           Mathf.Sin(2f * Mathf.PI * 3910f * t) * 0.18f) * Mathf.Exp(-t * 14f);
            float impact = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 36f) * 0.42f;
            d[i] = Mathf.Clamp((metal + impact) * 0.8f, -1f, 1f);
        }

        return MakeClip("SFX_SwordClash", d, sr);
    }

    private static AudioClip SynthesizeGateCreak()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.55f);
        float[] d = new float[n];
        float phase = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float norm = t / 0.55f;
            float env = Mathf.Sin(norm * Mathf.PI);
            float freq = Mathf.Lerp(115f, 185f, norm) + Mathf.Sin(t * 42f) * 14f;
            phase += (2f * Mathf.PI * freq) / sr;
            float groan = Mathf.Sin(phase) * 0.48f + Mathf.Sin(phase * 2.5f) * 0.24f;
            d[i] = Mathf.Clamp(groan * env * 0.65f, -1f, 1f);
        }

        return MakeClip("SFX_GateCreak", d, sr);
    }

    private static AudioClip SynthesizeBuildHammer()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.14f);
        float[] d = new float[n];
        System.Random rng = new System.Random(606);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(210f, 95f, t / 0.14f) * t) * Mathf.Exp(-t * 32f) * 0.72f;
            float tap = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 65f) * 0.35f;
            d[i] = Mathf.Clamp(thud + tap, -1f, 1f);
        }

        return MakeClip("SFX_BuildHammer", d, sr);
    }

    private static AudioClip SynthesizeRamImpact()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.42f);
        float[] d = new float[n];
        System.Random rng = new System.Random(707);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 38f, t / 0.42f) * t) * Mathf.Exp(-t * 9f) * 0.85f;
            float splinter = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 22f) * 0.55f;
            d[i] = Mathf.Clamp(boom + splinter, -1f, 1f);
        }

        return MakeClip("SFX_RamImpact", d, sr);
    }

    private static AudioClip SynthesizeCoinClink()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.28f);
        float[] d = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float c1 = Mathf.Sin(2f * Mathf.PI * 2650f * t) * Mathf.Exp(-t * 16f) * 0.40f;
            float c2 = (t > 0.055f ? Mathf.Sin(2f * Mathf.PI * 3340f * (t - 0.055f)) * Mathf.Exp(-(t - 0.055f) * 14f) * 0.38f : 0f);
            d[i] = Mathf.Clamp(c1 + c2, -1f, 1f);
        }

        return MakeClip("SFX_CoinClink", d, sr);
    }

    private static AudioClip SynthesizeShieldBlock()
    {
        const int sr = 22050;
        int n = (int)(sr * 0.16f);
        float[] d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float env = Mathf.Exp(-t * 28f);
            float thud = Mathf.Sin(2f * Mathf.PI * (165f - t * 320f) * t) * 0.55f;
            float ring = Mathf.Sin(2f * Mathf.PI * 640f * t) * Mathf.Exp(-t * 42f) * 0.28f;
            float snap = (Random.value * 2f - 1f) * Mathf.Exp(-t * 75f) * 0.35f;
            d[i] = Mathf.Clamp((thud + ring + snap) * env, -0.9f, 0.9f);
        }
        return MakeClip("SFX_ShieldBlock", d, sr);
    }

    private static AudioClip SynthesizeAmbientWind()
    {
        const int sr = 22050;
        const float duration = 4.0f;
        int n = (int)(sr * duration);
        float[] d = new float[n];
        System.Random rng = new System.Random(909);

        // Simple 2-pole low-pass filtered noise for warm rustling forest breeze.
        float lp1 = 0f;
        float lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float white = (float)rng.NextDouble() * 2f - 1f;
            lp1 += 0.045f * (white - lp1);
            lp2 += 0.032f * (lp1 - lp2);
            d[i] = lp2 * 1.9f;
        }

        // Crossfade ends for a completely seamless loop.
        int fadeSamples = sr / 4;
        for (int i = 0; i < fadeSamples; i++)
        {
            float t = (float)i / fadeSamples;
            int tailIdx = n - fadeSamples + i;
            d[i] = Mathf.Lerp(d[tailIdx], d[i], t);
        }

        return MakeClip("Ambient_ForestWind", d, sr);
    }

    private static AudioClip MakeClip(string clipName, float[] samples, int sampleRate)
    {
        AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
