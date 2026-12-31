using UnityEngine;

/// <summary>
/// Lightweight stylized chimney & forge smoke controller.
/// Polls parent building activity every 0.5s (IProductionWorkshop, HouseBuilding, or alwaysEmit),
/// drives emission.rateOverTime cleanly to 0 when idle so existing puffs fade naturally,
/// and aligns horizontal smoke drift with WindManager.
/// </summary>
public class ChimneySmokeController : MonoBehaviour
{
    private const float PollInterval = 0.5f;

    [Header("Particle Systems")]
    public ParticleSystem smokeParticles;
    public ParticleSystem emberParticles;

    [Header("Emission Rates")]
    public float activeSmokeRate = 3.0f;
    public float activeEmberRate = 2.4f;
    public float windDriftScale = 1.65f;
    public bool alwaysEmit = false;
    public bool requireActivelyProducing = false;

    [Header("Optional Tier Anchors")]
    [Tooltip("If populated, automatically snaps ChimneyAnchor to the matching EntityLevel tier (1-based).")]
    public Vector3[] tierLocalPositions;

    private IProductionWorkshop _workshop;
    private HouseBuilding _house;
    private ConstructionSite _constructionSite;
    private EntityLevel _entityLevel;
    private WindManager _wind;
    private float _nextPollTime;

    private void Awake()
    {
        if (smokeParticles == null) smokeParticles = GetComponent<ParticleSystem>();
        ResolveParentTargets();
    }

    private void OnEnable()
    {
        ResolveParentTargets();
        _nextPollTime = 0f;
        EvaluateStateAndWind();
    }

    private void Update()
    {
        if (Time.time < _nextPollTime) return;
        _nextPollTime = Time.time + PollInterval;
        EvaluateStateAndWind();
    }

    private void ResolveParentTargets()
    {
        if (_workshop == null) _workshop = GetComponentInParent<IProductionWorkshop>();
        if (_house == null) _house = GetComponentInParent<HouseBuilding>();
        if (_constructionSite == null) _constructionSite = GetComponentInParent<ConstructionSite>();
        if (_entityLevel == null) _entityLevel = GetComponentInParent<EntityLevel>();
        if (_wind == null) _wind = FindAnyObjectByType<WindManager>();
    }

    private void EvaluateStateAndWind()
    {
        if (smokeParticles == null) return;

        if (tierLocalPositions != null && tierLocalPositions.Length > 0 && _entityLevel != null)
        {
            int idx = Mathf.Clamp(_entityLevel.level - 1, 0, tierLocalPositions.Length - 1);
            Transform anchor = transform.parent != null && transform.parent.name == "ChimneyAnchor"
                ? transform.parent
                : transform;
            anchor.localPosition = tierLocalPositions[idx];
        }

        bool isUnderConstruction = _constructionSite != null && !_constructionSite.IsComplete;
        bool shouldEmit = false;

        if (!isUnderConstruction)
        {
            if (alwaysEmit)
            {
                shouldEmit = true;
            }
            else if (_workshop != null)
            {
                shouldEmit = requireActivelyProducing
                    ? _workshop.IsProducing
                    : (_workshop.IsProducing || _workshop.ActiveWorkerCount > 0);
            }
            else if (_house != null)
            {
                shouldEmit = _house.OccupiedSlots > 0;
            }
        }

        // Toggle emission rate cleanly (never Stop()) so existing puffs dissipate naturally.
        var em = smokeParticles.emission;
        em.rateOverTime = shouldEmit ? activeSmokeRate : 0f;

        if (emberParticles != null)
        {
            var emberEm = emberParticles.emission;
            bool emitEmbers = shouldEmit && (_workshop == null || _workshop.IsProducing || alwaysEmit);
            emberEm.rateOverTime = emitEmbers ? activeEmberRate : 0f;
        }

        // Align horizontal World-space smoke drift with WindManager.
        Vector2 windDir = new Vector2(0.85f, 0.35f);
        float windStr = 0.45f;
        if (_wind != null)
        {
            windDir = _wind.windDirection.sqrMagnitude > 0.0001f ? _wind.windDirection.normalized : Vector2.right;
            windStr = Mathf.Max(0.15f, _wind.windStrength + _wind.gustStrength * 0.35f);
        }

        var vel = smokeParticles.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(windDir.x * windStr * windDriftScale);
        vel.y = new ParticleSystem.MinMaxCurve(0.25f);
        vel.z = new ParticleSystem.MinMaxCurve(windDir.y * windStr * windDriftScale);
    }
}
