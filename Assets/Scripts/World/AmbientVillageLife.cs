using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Lightweight ambient village life & nighttime warmth:
/// 1. Warm flickering point-light brazier glow on Campfire / KeepBuilding at dusk & night (zero shadow cost).
/// 2. Subtle ground dust puffs behind moving cavalry (IsMounted) and handcart haulers.
/// 3. Small flock of 6 circling woodland birds soaring gently above forest canopies.
/// 4. Stamps faction-colored pennants on Keeps, Watchtowers, Barracks, and Archery Ranges.
/// </summary>
public class AmbientVillageLife : MonoBehaviour
{
    public static AmbientVillageLife Instance { get; private set; }

    private sealed class CirclingBird
    {
        public Transform Root;
        public Transform LeftWing;
        public Transform RightWing;
        public Vector3 Center;
        public float Radius;
        public float Height;
        public float Speed;
        public float Angle;
        public float FlapPhase;
    }

    private readonly List<Light> _brazierLights = new List<Light>(4);
    private readonly List<CirclingBird> _birds = new List<CirclingBird>(6);
    private readonly Dictionary<RTSVillager, float> _nextDustByUnit = new Dictionary<RTSVillager, float>(16);

    private Material _birdMat;
    private Material _dustMat;
    private float _nextBannerRefreshTime;
    private float _nextDustScanTime;

    public static AmbientVillageLife EnsureInstance()
    {
        if (Instance != null) return Instance;
        AmbientVillageLife existing = FindAnyObjectByType<AmbientVillageLife>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<AmbientVillageLife>();
        return new GameObject("AmbientVillageLife").AddComponent<AmbientVillageLife>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        SetupCampfireAndKeepBraziers();
        SpawnCirclingBirds();
        RefreshFactionBanners();
    }

    private void OnDestroy()
    {
        if (_birdMat != null) Destroy(_birdMat);
        if (_dustMat != null) Destroy(_dustMat);
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        TimeManager tm = TimeManager.Instance;
        bool isPaused = tm != null && tm.IsPaused;
        float speedMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float tod = tm != null ? tm.timeOfDay : 0.45f;

        UpdateBrazierGlow(tod);

        if (!isPaused)
        {
            UpdateCirclingBirds(Time.deltaTime * Mathf.Clamp(speedMult, 0.5f, 2.5f));
            if (Time.unscaledTime >= _nextDustScanTime)
            {
                _nextDustScanTime = Time.unscaledTime + 0.35f;
                UpdateUnitDustKicks();
            }
        }

        if (Time.unscaledTime >= _nextBannerRefreshTime)
        {
            _nextBannerRefreshTime = Time.unscaledTime + 4.0f;
            RefreshFactionBanners();
        }
    }

    private void SetupCampfireAndKeepBraziers()
    {
        _brazierLights.Clear();

        KeepBuilding[] keeps = FindObjectsByType<KeepBuilding>(FindObjectsSortMode.None);
        for (int i = 0; i < keeps.Length; i++)
        {
            if (keeps[i] != null) AttachBrazierLight(keeps[i].transform, new Vector3(0f, 2.1f, 0f));
        }

        if (_brazierLights.Count == 0)
        {
            GameObject cf = GameObject.Find("Campfire");
            if (cf != null) AttachBrazierLight(cf.transform, new Vector3(0f, 1.8f, 0f));
        }
    }

    private void AttachBrazierLight(Transform parent, Vector3 localOffset)
    {
        Transform existing = parent.Find("NightBrazierLight");
        Light lightComp;
        if (existing != null)
        {
            lightComp = existing.GetComponent<Light>();
        }
        else
        {
            GameObject go = new GameObject("NightBrazierLight");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localOffset;
            lightComp = go.AddComponent<Light>();
            lightComp.type = LightType.Point;
            lightComp.color = new Color(1.0f, 0.56f, 0.22f);
            lightComp.range = 16f;
            lightComp.intensity = 0f;
            lightComp.shadows = LightShadows.None; // Zero shadow-atlas overhead!
        }

        if (lightComp != null && !_brazierLights.Contains(lightComp))
        {
            _brazierLights.Add(lightComp);
        }
    }

    private void UpdateBrazierGlow(float tod)
    {
        // Smooth dusk (0.68..0.78) -> night -> dawn (0.20..0.28) intensity envelope.
        float nightWeight = 0f;
        if (tod >= 0.78f || tod <= 0.20f) nightWeight = 1f;
        else if (tod > 0.68f && tod < 0.78f) nightWeight = Mathf.InverseLerp(0.68f, 0.78f, tod);
        else if (tod > 0.20f && tod < 0.28f) nightWeight = 1f - Mathf.InverseLerp(0.20f, 0.28f, tod);

        for (int i = 0; i < _brazierLights.Count; i++)
        {
            Light l = _brazierLights[i];
            if (l == null) continue;
            if (nightWeight <= 0.01f)
            {
                l.enabled = false;
                continue;
            }
            l.enabled = true;
            float flicker = 0.88f + 0.12f * Mathf.Sin(Time.time * 7.3f + i * 2.1f) * Mathf.Cos(Time.time * 13.1f + i);
            l.intensity = 5.5f * nightWeight * flicker;
        }
    }

    private void SpawnCirclingBirds()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        _birdMat = new Material(lit);
        _birdMat.SetColor("_BaseColor", new Color(0.14f, 0.13f, 0.12f, 1f));
        _birdMat.SetFloat("_Smoothness", 0.05f);
        _birdMat.enableInstancing = true;

        GameObject flockRoot = new GameObject("AmbientBirds");
        flockRoot.transform.SetParent(transform, false);

        Vector3[] centers =
        {
            new Vector3(-95f, 0f, -90f),
            new Vector3(-55f, 0f, 45f),
            new Vector3(15f, 0f, -20f),
            new Vector3(75f, 0f, 70f),
            new Vector3(-120f, 0f, 80f),
            new Vector3(95f, 0f, -85f)
        };

        for (int i = 0; i < centers.Length; i++)
        {
            GameObject birdGo = new GameObject($"Bird_{i + 1}");
            birdGo.transform.SetParent(flockRoot.transform, false);

            Transform lw = CreateWing(birdGo.transform, "LeftWing", -0.26f);
            Transform rw = CreateWing(birdGo.transform, "RightWing", 0.26f);

            _birds.Add(new CirclingBird
            {
                Root = birdGo.transform,
                LeftWing = lw,
                RightWing = rw,
                Center = centers[i],
                Radius = 18f + (i % 3) * 8f,
                Height = 18f + (i % 4) * 3f,
                Speed = (i % 2 == 0 ? 1f : -1f) * (0.22f + (i % 3) * 0.06f),
                Angle = i * 1.15f,
                FlapPhase = i * 0.9f
            });
        }
    }

    private Transform CreateWing(Transform parent, string name, float xOffset)
    {
        GameObject pivot = new GameObject(name);
        pivot.transform.SetParent(parent, false);
        GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blade.transform.SetParent(pivot.transform, false);
        blade.transform.localPosition = new Vector3(xOffset, 0f, 0f);
        blade.transform.localScale = new Vector3(0.52f, 0.03f, 0.16f);
        Destroy(blade.GetComponent<Collider>());
        Renderer r = blade.GetComponent<Renderer>();
        r.sharedMaterial = _birdMat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return pivot.transform;
    }

    private void UpdateCirclingBirds(float dt)
    {
        for (int i = 0; i < _birds.Count; i++)
        {
            CirclingBird b = _birds[i];
            if (b.Root == null) continue;

            b.Angle += b.Speed * dt;
            b.FlapPhase += dt * 6.5f;

            float x = b.Center.x + Mathf.Cos(b.Angle) * b.Radius;
            float z = b.Center.z + Mathf.Sin(b.Angle) * b.Radius;
            float y = TerrainUtility.SampleHeight(new Vector3(x, 0f, z)) + b.Height + Mathf.Sin(b.Angle * 2f) * 1.2f;

            Vector3 prevPos = b.Root.position;
            Vector3 nextPos = new Vector3(x, y, z);
            b.Root.position = nextPos;
            Vector3 vel = nextPos - prevPos;
            if (vel.sqrMagnitude > 0.0001f)
            {
                b.Root.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up);
            }

            float flap = Mathf.Sin(b.FlapPhase) * 24f;
            if (b.LeftWing != null) b.LeftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
            if (b.RightWing != null) b.RightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
        }
    }

    private void UpdateUnitDustKicks()
    {
        RTSVillager[] villagers = FindObjectsByType<RTSVillager>(FindObjectsSortMode.None);
        float now = Time.unscaledTime;

        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            if (v == null || !v.IsAlive) continue;
            if (!v.IsMounted && !v.HasCartUpgrade) continue;

            UnityEngine.AI.NavMeshAgent nav = v.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav == null || nav.velocity.sqrMagnitude < 1.2f) continue;

            if (_nextDustByUnit.TryGetValue(v, out float nextAt) && now < nextAt) continue;
            _nextDustByUnit[v] = now + (v.IsMounted ? 0.42f : 0.75f);

            SpawnDustPuff(v.transform.position - v.transform.forward * 0.45f);
        }
    }

    private void SpawnDustPuff(Vector3 worldPos)
    {
        if (_dustMat == null)
        {
            Shader psShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
            _dustMat = new Material(psShader);
            _dustMat.SetColor("_BaseColor", new Color(0.80f, 0.72f, 0.58f, 0.48f));
            if (_dustMat.HasProperty("_Surface")) _dustMat.SetFloat("_Surface", 1f);
        }

        GameObject go = new GameObject("UnitDustKick");
        go.transform.position = worldPos + Vector3.up * 0.12f;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.45f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
        main.startColor = new Color(0.82f, 0.74f, 0.60f, 0.45f);
        main.gravityModifier = -0.04f;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 4) });

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = _dustMat;
        psr.shadowCastingMode = ShadowCastingMode.Off;

        ps.Play();
        Destroy(go, 0.85f);
    }

    private void RefreshFactionBanners()
    {
        KeepBuilding[] keeps = FindObjectsByType<KeepBuilding>(FindObjectsSortMode.None);
        for (int i = 0; i < keeps.Length; i++)
        {
            if (keeps[i] != null) FactionUtility.AttachOrUpdateBannerPennant(keeps[i].transform, keeps[i].factionId, new Vector3(1.1f, 3.2f, 0f));
        }

        DefensiveStructure[] defs = FindObjectsByType<DefensiveStructure>(FindObjectsSortMode.None);
        for (int i = 0; i < defs.Length; i++)
        {
            DefensiveStructure d = defs[i];
            if (d != null && d.SupportsGarrison && d.name.ToLowerInvariant().Contains("watchtower"))
            {
                FactionUtility.AttachOrUpdateBannerPennant(d.transform, d.factionId, new Vector3(0.7f, 4.4f, 0f));
            }
        }

        MilitaryTrainingBuilding[] mil = FindObjectsByType<MilitaryTrainingBuilding>(FindObjectsSortMode.None);
        for (int i = 0; i < mil.Length; i++)
        {
            if (mil[i] != null)
            {
                int fid = FactionUtility.GetFactionId(mil[i].gameObject);
                FactionUtility.AttachOrUpdateBannerPennant(mil[i].transform, fid, new Vector3(1.2f, 3.4f, 0f));
            }
        }
    }
}
