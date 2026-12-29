using UnityEngine;

/// <summary>
/// Runtime controller for ambient medieval building particle effects:
/// - Chimney Smoke (House when occupied & boosted in Winter, Blacksmith, Ore Smelter, Bakery Mill, Tavern)
/// - Forge Sparks (Blacksmith & Ore Smelter while actively producing)
/// - Water Ripples (Fisherman's Hut dock)
/// Automatically stays off while ConstructionSite is incomplete and scales simulation speed with TimeManager.
/// </summary>
public class BuildingAmbientFX : MonoBehaviour
{
    [Header("Particle Systems")]
    public ParticleSystem chimneySmoke;
    public ParticleSystem forgeSparks;
    public ParticleSystem waterRipples;

    [Header("Base Emission Rates")]
    public float baseSmokeRate = 4.5f;
    public float winterSmokeMultiplier = 2.0f;
    public float baseSparkRate = 7.0f;
    public float baseRippleRate = 0.85f;

    private ConstructionSite _construction;
    private HouseBuilding _house;
    private BlacksmithProduction _blacksmith;
    private RefineryProduction _refinery;
    private TavernBuilding _tavern;
    private FishermanHutBuilding _fisherman;
    private float _nextCheckTime;

    private void Awake()
    {
        _construction = GetComponent<ConstructionSite>();
        _house = GetComponent<HouseBuilding>();
        _blacksmith = GetComponent<BlacksmithProduction>();
        _refinery = GetComponent<RefineryProduction>();
        _tavern = GetComponent<TavernBuilding>();
        _fisherman = GetComponent<FishermanHutBuilding>();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextCheckTime) return;
        _nextCheckTime = Time.unscaledTime + 0.35f;

        TimeManager tm = TimeManager.Instance;
        bool paused = tm != null && tm.IsPaused;
        float simSpeed = paused ? 0f : (tm != null ? Mathf.Clamp(tm.speedMultiplier, 0.25f, 4f) : 1f);
        bool underConstruction = _construction != null && !_construction.IsComplete;

        bool smokeActive = false;
        float smokeRate = baseSmokeRate;
        bool sparksActive = false;
        bool ripplesActive = false;

        if (!underConstruction)
        {
            if (_house != null)
            {
                smokeActive = _house.OccupiedSlots > 0;
                if (tm != null && tm.IsWinter) smokeRate *= winterSmokeMultiplier;
            }
            else if (_blacksmith != null)
            {
                smokeActive = _blacksmith.IsProducing || _blacksmith.ActiveSmithCount > 0;
                sparksActive = _blacksmith.IsProducing;
            }
            else if (_refinery != null)
            {
                smokeActive = _refinery.IsProducing || _refinery.ActiveWorkerCount > 0;
                sparksActive = _refinery.IsProducing && _refinery.outputResource == ResourceType.IronIngot;
            }
            else if (_tavern != null)
            {
                smokeActive = _tavern.IsServing;
                if (tm != null && tm.IsWinter) smokeRate *= 1.5f;
            }
            else if (_fisherman != null)
            {
                ripplesActive = true;
            }
        }

        UpdateParticle(chimneySmoke, smokeActive, smokeRate, simSpeed);
        UpdateParticle(forgeSparks, sparksActive, baseSparkRate, simSpeed);
        UpdateParticle(waterRipples, ripplesActive, baseRippleRate, simSpeed);
    }

    private static void UpdateParticle(ParticleSystem ps, bool emit, float rate, float simSpeed)
    {
        if (ps == null) return;

        var main = ps.main;
        main.simulationSpeed = simSpeed;

        var emission = ps.emission;
        emission.enabled = emit;
        if (emit)
        {
            emission.rateOverTime = rate;
            if (!ps.isPlaying) ps.Play();
        }
    }
}
