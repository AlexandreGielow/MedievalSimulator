using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages medieval building construction via a reusable staged ConstructionRig
/// (0-35% foundation pad + corner stakes + stone/log piles -> 35-99% wooden scaffolding
/// frame + smooth Y-rise + periodic dust puffs -> 100% scaffolding pop-off + elastic
/// settle bounce + dust burst), builder registration, and SkillType.Building XP awards.
/// Temporarily disables functional building components until construction reaches 100%.
/// </summary>
public class ConstructionSite : MonoBehaviour
{
    [Header("Construction Settings")]
    public float requiredWorkSeconds = 8f;
    public Vector3 footprintSize = new Vector3(4f, 3f, 4f);
    public int xpPerWorkTick = 6;
    public int completionBonusXp = 15;
    public float xpTickInterval = 2.5f;

    [Header("Reusable Construction Rig")]
    [Tooltip("Optional prefab with FoundationStage and FramingStage child roots (1x1x1 unit normalized). Falls back to procedural ConstructionRig if unassigned.")]
    public GameObject constructionRigPrefab;
    public float dustPuffInterval = 1.35f;

    [Header("Runtime State")]
    [SerializeField] private float progressSeconds;
    [SerializeField] private bool isComplete;

    private readonly List<RTSVillager> _activeBuilders = new List<RTSVillager>();
    private readonly List<Transform> _buildingVisualChildren = new List<Transform>();
    private readonly List<Vector3> _origChildScales = new List<Vector3>();
    private readonly List<Vector3> _origChildPositions = new List<Vector3>();
    private readonly List<MonoBehaviour> _disabledBehaviours = new List<MonoBehaviour>();

    private GameObject _scaffoldingRoot;
    private Transform _foundationStage;
    private Transform _framingStage;
    private Vector3 _framingOrigScale = Vector3.one;
    private float _xpTickAccumulator;
    private float _dustPuffAccumulator;
    private bool _framingRevealed;
    private bool _initialized;

    private static Material _scaffoldTimberMat;
    private static Material _scaffoldPlankMat;
    private static Material _foundationPadMat;
    private static Material _stakeRopeMat;
    private static Material _stonePileMat;
    private static Material _dustParticleMat;

    public bool IsComplete => isComplete;
    public float ProgressSeconds => progressSeconds;
    public float NormalizedProgress => requiredWorkSeconds > 0.01f
        ? Mathf.Clamp01(progressSeconds / requiredWorkSeconds)
        : 1f;

    public int ActiveBuilderCount
    {
        get
        {
            PruneNullBuilders();
            return _activeBuilders.Count;
        }
    }

    public event Action<ConstructionSite> OnConstructionCompleted;

    public void InitializeSite(Vector3 size, float buildSeconds, float initialProgress = 0f)
    {
        footprintSize = new Vector3(
            Mathf.Max(1.5f, size.x),
            Mathf.Max(1.2f, size.y),
            Mathf.Max(1.5f, size.z));
        requiredWorkSeconds = Mathf.Max(2.5f, buildSeconds);
        progressSeconds = Mathf.Clamp(initialProgress, 0f, requiredWorkSeconds);

        if (progressSeconds >= requiredWorkSeconds)
        {
            isComplete = true;
            return;
        }

        if (!_initialized)
        {
            _initialized = true;
            CaptureOriginalVisuals();
            DisableFunctionalComponents();
            BuildScaffoldingVisual();
        }

        ApplyVisualProgress();
    }

    private void Update()
    {
        if (isComplete || !_initialized)
        {
            return;
        }

        PruneNullBuilders();
        int workingCount = CountWorkingBuilders(out float avgSkillMult);
        if (workingCount <= 0)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        float timeMult = tm != null ? Mathf.Max(0f, tm.speedMultiplier) : 1f;
        float teamMult = 1f + Mathf.Max(0, workingCount - 1) * 0.65f;
        float pacingMult = GamePacingProfile.Active.constructionSpeedMultiplier;
        float deltaWork = Time.deltaTime * timeMult * avgSkillMult * teamMult * pacingMult;

        progressSeconds += deltaWork;
        _xpTickAccumulator += Time.deltaTime * timeMult;
        _dustPuffAccumulator += Time.deltaTime * timeMult;

        if (_xpTickAccumulator >= xpTickInterval)
        {
            _xpTickAccumulator -= xpTickInterval;
            AwardBuildingXp(xpPerWorkTick);
            VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.65f);
        }

        if (_dustPuffAccumulator >= dustPuffInterval)
        {
            _dustPuffAccumulator = 0f;
            SpawnDustBurst(transform.position, footprintSize, isCompletionBurst: false);
        }

        ApplyVisualProgress();

        if (progressSeconds >= requiredWorkSeconds)
        {
            CompleteConstruction();
        }
    }

    public void RegisterBuilder(RTSVillager villager)
    {
        if (villager == null || isComplete) return;
        PruneNullBuilders();
        if (!_activeBuilders.Contains(villager))
        {
            _activeBuilders.Add(villager);
        }
    }

    public void UnregisterBuilder(RTSVillager villager)
    {
        if (villager == null) return;
        _activeBuilders.Remove(villager);
    }

    public void CompleteConstruction()
    {
        if (isComplete) return;
        isComplete = true;
        progressSeconds = requiredWorkSeconds;

        RestoreOriginalVisuals();

        if (_scaffoldingRoot != null)
        {
            Destroy(_scaffoldingRoot);
            _scaffoldingRoot = null;
            _foundationStage = null;
            _framingStage = null;
        }

        SpawnDustBurst(transform.position, footprintSize, isCompletionBurst: true);
        if (gameObject.activeInHierarchy)
        {
            StartCoroutine(PlayCompletionBounceRoutine());
        }

        ReenableFunctionalComponents();
        AwardBuildingXp(completionBonusXp);

        // Notify builders to return to Idle cleanly.
        for (int i = _activeBuilders.Count - 1; i >= 0; i--)
        {
            RTSVillager v = _activeBuilders[i];
            if (v != null)
            {
                v.NotifyConstructionComplete(this);
            }
        }
        _activeBuilders.Clear();

        BridgeStructure bridge = GetComponent<BridgeStructure>();
        if (bridge != null)
        {
            bridge.RefreshBridgeLink();
        }

        if (GetComponent<HouseBuilding>() != null)
        {
            ImmigrationManager.NotifyStateChanged();
            if (ImmigrationManager.Instance != null)
            {
                ImmigrationManager.Instance.AssignHomelessVillagersToOpenHouses();
            }
        }

        LandmarkInfo lm = GetComponent<LandmarkInfo>();
        string label = lm != null ? lm.DisplayName : gameObject.name;
        VillageAudioManager.PlaySfx(VillageSfx.BuildHammer, transform.position, 0.85f);
        InventoryHUD.ShowStatusMessage($"{label} construction complete!", 2.5f);
        VillageToastHUD.Push("Building Finished", $"{label} is ready for use.", ToastCategory.Success, transform.position);

        OnConstructionCompleted?.Invoke(this);
    }

    private void AwardBuildingXp(int xpAmount)
    {
        if (xpAmount <= 0) return;
        for (int i = 0; i < _activeBuilders.Count; i++)
        {
            RTSVillager v = _activeBuilders[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Building && v.villagerSkills != null)
            {
                v.villagerSkills.AddXp(SkillType.Building, xpAmount);
            }
        }
    }

    private int CountWorkingBuilders(out float avgSkillMult)
    {
        int count = 0;
        float sum = 0f;

        for (int i = 0; i < _activeBuilders.Count; i++)
        {
            RTSVillager v = _activeBuilders[i];
            if (v != null && v.IsAlive && v.CurrentState == RTSVillager.VillagerState.Building)
            {
                count++;
                sum += v.villagerSkills != null ? v.villagerSkills.GetEfficiencyMultiplier(SkillType.Building) : 1f;
            }
        }

        avgSkillMult = count > 0 ? sum / count : 1f;
        return count;
    }

    private void CaptureOriginalVisuals()
    {
        _buildingVisualChildren.Clear();
        _origChildScales.Clear();
        _origChildPositions.Clear();

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name == "ScaffoldingVisual") continue;
            _buildingVisualChildren.Add(child);
            _origChildScales.Add(child.localScale);
            _origChildPositions.Add(child.localPosition);
        }
    }

    private void ApplyVisualProgress()
    {
        float t = NormalizedProgress;
        bool inFramingPhase = t >= 0.35f;

        if (_foundationStage != null)
        {
            _foundationStage.gameObject.SetActive(true);
        }

        if (_framingStage != null)
        {
            if (inFramingPhase && !_framingRevealed)
            {
                _framingRevealed = true;
                SpawnDustBurst(transform.position, footprintSize, isCompletionBurst: false);
            }

            _framingStage.gameObject.SetActive(inFramingPhase);
            if (inFramingPhase)
            {
                float framePop = Mathf.Clamp01(Mathf.InverseLerp(0.35f, 0.46f, t));
                float frameY = Mathf.Lerp(0.2f, 1.0f, framePop);
                _framingStage.localScale = new Vector3(_framingOrigScale.x, _framingOrigScale.y * frameY, _framingOrigScale.z);
            }
        }

        // 0-35%: keep building tucked low inside the foundation pad while stakes & materials are laid.
        // 35-100%: smoothly raise building from 0.14 -> 1.0 inside the scaffolding frame.
        float yScale = inFramingPhase
            ? Mathf.Lerp(0.14f, 1.0f, Mathf.InverseLerp(0.35f, 1.0f, t))
            : Mathf.Lerp(0.03f, 0.14f, Mathf.InverseLerp(0f, 0.35f, t));

        for (int i = 0; i < _buildingVisualChildren.Count; i++)
        {
            Transform child = _buildingVisualChildren[i];
            if (child == null) continue;

            Vector3 origScale = _origChildScales[i];
            Vector3 origPos = _origChildPositions[i];

            child.localScale = new Vector3(origScale.x, origScale.y * yScale, origScale.z);
            child.localPosition = new Vector3(origPos.x, origPos.y * yScale, origPos.z);
        }
    }

    private IEnumerator PlayCompletionBounceRoutine()
    {
        const float duration = 0.28f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(elapsed / duration);
            // Elastic overshoot: 1.0 -> 1.07 -> 0.985 -> 1.0
            float bounce = 1f + Mathf.Sin(u * Mathf.PI * 1.5f) * (1f - u) * 0.085f;
            float xzScale = 1f / Mathf.Sqrt(Mathf.Max(0.85f, bounce));

            for (int i = 0; i < _buildingVisualChildren.Count; i++)
            {
                Transform child = _buildingVisualChildren[i];
                if (child == null) continue;
                Vector3 orig = _origChildScales[i];
                child.localScale = new Vector3(orig.x * xzScale, orig.y * bounce, orig.z * xzScale);
            }

            yield return null;
        }

        RestoreOriginalVisuals();
    }

    private void RestoreOriginalVisuals()
    {
        for (int i = 0; i < _buildingVisualChildren.Count; i++)
        {
            Transform child = _buildingVisualChildren[i];
            if (child == null) continue;
            child.localScale = _origChildScales[i];
            child.localPosition = _origChildPositions[i];
        }
    }

    private void DisableFunctionalComponents()
    {
        _disabledBehaviours.Clear();
        TryDisableComponent<StorageNode>();
        TryDisableComponent<HouseBuilding>();
        TryDisableComponent<MilitaryTrainingBuilding>();
        TryDisableComponent<ResearchHallBuilding>();
        TryDisableComponent<BlacksmithProduction>();
        TryDisableComponent<ShieldmakerProduction>();
        TryDisableComponent<RefineryProduction>();
        TryDisableComponent<FishermanHutBuilding>();
        TryDisableComponent<ForesterLodgeBuilding>();
        TryDisableComponent<WoodcutterCampBuilding>();
        TryDisableComponent<SiegeWorkshopBuilding>();
        TryDisableComponent<MiningPitBuilding>();
        TryDisableComponent<SmelterBuilding>();
        TryDisableComponent<TradingPostBuilding>();
        TryDisableComponent<FarmFieldPlot>();
        TryDisableComponent<BridgeStructure>();
    }

    private void TryDisableComponent<T>() where T : MonoBehaviour
    {
        T comp = GetComponent<T>();
        if (comp != null && comp.enabled)
        {
            comp.enabled = false;
            _disabledBehaviours.Add(comp);
        }
    }

    private void ReenableFunctionalComponents()
    {
        for (int i = 0; i < _disabledBehaviours.Count; i++)
        {
            if (_disabledBehaviours[i] != null)
            {
                _disabledBehaviours[i].enabled = true;
            }
        }
        _disabledBehaviours.Clear();
    }

    private void BuildScaffoldingVisual()
    {
        EnsureScaffoldMaterials();

        // Derive tight footprint from BoxCollider if available so the rig always hugs the building.
        BoxCollider bc = GetComponent<BoxCollider>();
        if (bc != null && bc.size.x > 0.5f && bc.size.z > 0.5f)
        {
            footprintSize = new Vector3(
                Mathf.Max(footprintSize.x, bc.size.x),
                Mathf.Max(footprintSize.y, bc.size.y),
                Mathf.Max(footprintSize.z, bc.size.z));
        }

        if (constructionRigPrefab != null)
        {
            _scaffoldingRoot = Instantiate(constructionRigPrefab, transform);
            _scaffoldingRoot.name = "ScaffoldingVisual";
            _scaffoldingRoot.transform.localPosition = Vector3.zero;
            _scaffoldingRoot.transform.localRotation = Quaternion.identity;
            _scaffoldingRoot.transform.localScale = new Vector3(
                Mathf.Max(1.5f, footprintSize.x),
                Mathf.Clamp(footprintSize.y, 1.6f, 4.8f),
                Mathf.Max(1.5f, footprintSize.z));

            _foundationStage = _scaffoldingRoot.transform.Find("FoundationStage");
            _framingStage = _scaffoldingRoot.transform.Find("FramingStage");
            _framingOrigScale = _framingStage != null ? _framingStage.localScale : Vector3.one;
            return;
        }

        _scaffoldingRoot = new GameObject("ScaffoldingVisual");
        _scaffoldingRoot.transform.SetParent(transform, false);

        GameObject foundationGo = new GameObject("FoundationStage");
        foundationGo.transform.SetParent(_scaffoldingRoot.transform, false);
        _foundationStage = foundationGo.transform;

        GameObject framingGo = new GameObject("FramingStage");
        framingGo.transform.SetParent(_scaffoldingRoot.transform, false);
        _framingStage = framingGo.transform;
        _framingOrigScale = Vector3.one;

        float hw = Mathf.Max(0.8f, footprintSize.x * 0.5f + 0.16f);
        float hd = Mathf.Max(0.8f, footprintSize.z * 0.5f + 0.16f);
        float h = Mathf.Clamp(footprintSize.y * 0.92f, 1.6f, 4.6f);

        // --- Stage 1: Foundation Pad + 4 Corner Stakes + Rope Lines + Stacked Logs & Stones ---
        AddRigPart(_foundationStage, "FoundationPad", new Vector3(0f, 0.025f, 0f), Vector3.zero,
            new Vector3(hw * 2.12f, 0.05f, hd * 2.12f), _foundationPadMat);

        Vector3[] stakeCorners =
        {
            new Vector3(-hw - 0.14f, 0.34f, -hd - 0.14f),
            new Vector3( hw + 0.14f, 0.34f, -hd - 0.14f),
            new Vector3(-hw - 0.14f, 0.34f,  hd + 0.14f),
            new Vector3( hw + 0.14f, 0.34f,  hd + 0.14f)
        };
        for (int i = 0; i < stakeCorners.Length; i++)
        {
            AddRigPart(_foundationStage, $"Stake_{i + 1}", stakeCorners[i], Vector3.zero,
                new Vector3(0.11f, 0.68f, 0.11f), _scaffoldTimberMat);
        }

        // Perimeter layout rope connecting the 4 corner stakes.
        float ropeY = 0.52f;
        AddRigPart(_foundationStage, "RopeFront", new Vector3(0f, ropeY,  hd + 0.14f), Vector3.zero, new Vector3((hw + 0.14f) * 2f, 0.03f, 0.03f), _stakeRopeMat);
        AddRigPart(_foundationStage, "RopeBack",  new Vector3(0f, ropeY, -hd - 0.14f), Vector3.zero, new Vector3((hw + 0.14f) * 2f, 0.03f, 0.03f), _stakeRopeMat);
        AddRigPart(_foundationStage, "RopeLeft",  new Vector3(-hw - 0.14f, ropeY, 0f), Vector3.zero, new Vector3(0.03f, 0.03f, (hd + 0.14f) * 2f), _stakeRopeMat);
        AddRigPart(_foundationStage, "RopeRight", new Vector3( hw + 0.14f, ropeY, 0f), Vector3.zero, new Vector3(0.03f, 0.03f, (hd + 0.14f) * 2f), _stakeRopeMat);

        // Stacked timber logs near front-left corner of the foundation pad.
        Vector3 logBase = new Vector3(-hw * 0.52f, 0.14f, hd * 0.55f);
        AddRigPart(_foundationStage, "LogPile_1", logBase + new Vector3(0f, 0f, -0.14f), new Vector3(0f, 0f, 90f), new Vector3(0.16f, 0.72f, 0.16f), _scaffoldTimberMat, PrimitiveType.Cylinder);
        AddRigPart(_foundationStage, "LogPile_2", logBase + new Vector3(0f, 0f,  0.14f), new Vector3(0f, 0f, 90f), new Vector3(0.16f, 0.72f, 0.16f), _scaffoldTimberMat, PrimitiveType.Cylinder);
        AddRigPart(_foundationStage, "LogPile_3", logBase + new Vector3(0f, 0.14f, 0f),  new Vector3(0f, 0f, 90f), new Vector3(0.16f, 0.72f, 0.16f), _scaffoldPlankMat, PrimitiveType.Cylinder);

        // Stacked foundation stones near front-right corner of the pad.
        Vector3 stoneBase = new Vector3(hw * 0.52f, 0.16f, hd * 0.55f);
        AddRigPart(_foundationStage, "StonePile_1", stoneBase + new Vector3(-0.18f, 0f, 0f), new Vector3(0f, 18f, 0f), new Vector3(0.36f, 0.24f, 0.30f), _stonePileMat);
        AddRigPart(_foundationStage, "StonePile_2", stoneBase + new Vector3( 0.18f, -0.02f, 0.08f), new Vector3(0f, -24f, 0f), new Vector3(0.32f, 0.20f, 0.28f), _stonePileMat);
        AddRigPart(_foundationStage, "StonePile_3", stoneBase + new Vector3(0f, 0.18f, 0.02f), new Vector3(0f, 35f, 0f), new Vector3(0.28f, 0.20f, 0.24f), _stonePileMat);

        // --- Stage 2: Timber Framing & Scaffolding (35% - 99%) ---
        Vector3[] corners =
        {
            new Vector3(-hw, h * 0.5f, -hd),
            new Vector3( hw, h * 0.5f, -hd),
            new Vector3(-hw, h * 0.5f,  hd),
            new Vector3( hw, h * 0.5f,  hd)
        };

        for (int i = 0; i < corners.Length; i++)
        {
            AddRigPart(_framingStage, $"Pole_{i + 1}", corners[i], Vector3.zero, new Vector3(0.14f, h, 0.14f), _scaffoldTimberMat);
        }

        // Horizontal ledger rails at mid-height and top.
        float[] railHeights = { h * 0.45f, h * 0.88f };
        for (int r = 0; r < railHeights.Length; r++)
        {
            float ry = railHeights[r];
            AddRigPart(_framingStage, $"RailFront_{r}", new Vector3(0f, ry,  hd), Vector3.zero, new Vector3(hw * 2f + 0.18f, 0.10f, 0.10f), _scaffoldTimberMat);
            AddRigPart(_framingStage, $"RailBack_{r}",  new Vector3(0f, ry, -hd), Vector3.zero, new Vector3(hw * 2f + 0.18f, 0.10f, 0.10f), _scaffoldTimberMat);
            AddRigPart(_framingStage, $"RailLeft_{r}",  new Vector3(-hw, ry, 0f), Vector3.zero, new Vector3(0.10f, 0.10f, hd * 2f + 0.18f), _scaffoldTimberMat);
            AddRigPart(_framingStage, $"RailRight_{r}", new Vector3( hw, ry, 0f), Vector3.zero, new Vector3(0.10f, 0.10f, hd * 2f + 0.18f), _scaffoldTimberMat);
        }

        // Raised wooden walkway planks on front and back scaffolding tiers.
        AddRigPart(_framingStage, "PlankFront", new Vector3(0f, h * 0.48f, hd + 0.18f), Vector3.zero, new Vector3(hw * 2.05f, 0.08f, 0.48f), _scaffoldPlankMat);
        AddRigPart(_framingStage, "PlankBack",  new Vector3(0f, h * 0.48f, -hd - 0.18f), Vector3.zero, new Vector3(hw * 2.05f, 0.08f, 0.48f), _scaffoldPlankMat);

        // Diagonal cross-braces on left & right sides.
        float diagLen = Mathf.Sqrt((hd * 2f) * (hd * 2f) + (h * 0.82f) * (h * 0.82f));
        float diagAngle = Mathf.Atan2(h * 0.82f, hd * 2f) * Mathf.Rad2Deg;
        AddRigPart(_framingStage, "BraceL", new Vector3(-hw - 0.04f, h * 0.46f, 0f), new Vector3(diagAngle, 0f, 0f), new Vector3(0.08f, 0.08f, diagLen), _scaffoldTimberMat);
        AddRigPart(_framingStage, "BraceR", new Vector3( hw + 0.04f, h * 0.46f, 0f), new Vector3(-diagAngle, 0f, 0f), new Vector3(0.08f, 0.08f, diagLen), _scaffoldTimberMat);
    }

    private static void AddRigPart(Transform parent, string partName, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat, PrimitiveType primitive = PrimitiveType.Cube)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = partName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static void SpawnDustBurst(Vector3 center, Vector3 footprint, bool isCompletionBurst)
    {
        EnsureScaffoldMaterials();

        GameObject fx = new GameObject(isCompletionBurst ? "ConstructionCompleteDust" : "ConstructionDustPuff");
        fx.transform.position = center + Vector3.up * 0.25f;

        ParticleSystem ps = fx.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = isCompletionBurst ? 1.1f : 0.75f;
        main.startLifetime = isCompletionBurst ? new ParticleSystem.MinMaxCurve(0.65f, 1.15f) : new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        main.startSpeed = isCompletionBurst ? new ParticleSystem.MinMaxCurve(1.1f, 2.4f) : new ParticleSystem.MinMaxCurve(0.4f, 1.0f);
        main.startSize = isCompletionBurst ? new ParticleSystem.MinMaxCurve(0.55f, 1.15f) : new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
        main.startColor = new Color(0.84f, 0.76f, 0.62f, 0.68f);
        main.gravityModifier = -0.06f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[]
        {
            new ParticleSystem.Burst(0f, (short)(isCompletionBurst ? 22 : 7))
        });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(
            Mathf.Max(1.2f, footprint.x * 0.9f),
            0.25f,
            Mathf.Max(1.2f, footprint.z * 0.9f));

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        AnimationCurve sizeCurve = new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.45f, 1.15f),
            new Keyframe(1f, 1.45f));
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(0.86f, 0.78f, 0.64f), 0f), new GradientColorKey(new Color(0.78f, 0.72f, 0.62f), 1f) },
            new[] { new GradientAlphaKey(0.68f, 0f), new GradientAlphaKey(0.42f, 0.55f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = grad;

        ParticleSystemRenderer psr = fx.GetComponent<ParticleSystemRenderer>();
        if (psr != null && _dustParticleMat != null)
        {
            psr.sharedMaterial = _dustParticleMat;
        }

        ps.Play();
        Destroy(fx, isCompletionBurst ? 1.8f : 1.2f);
    }

    private void PruneNullBuilders()
    {
        for (int i = _activeBuilders.Count - 1; i >= 0; i--)
        {
            RTSVillager v = _activeBuilders[i];
            if (v == null || !v.IsAlive)
            {
                _activeBuilders.RemoveAt(i);
            }
        }
    }

    private static void EnsureScaffoldMaterials()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) lit = Shader.Find("Standard");

        if (_scaffoldTimberMat == null)
        {
            _scaffoldTimberMat = new Material(lit);
            _scaffoldTimberMat.SetColor("_BaseColor", new Color(0.56f, 0.40f, 0.22f));
            _scaffoldTimberMat.SetFloat("_Smoothness", 0.08f);
            _scaffoldTimberMat.enableInstancing = true;
        }

        if (_scaffoldPlankMat == null)
        {
            _scaffoldPlankMat = new Material(lit);
            _scaffoldPlankMat.SetColor("_BaseColor", new Color(0.70f, 0.55f, 0.34f));
            _scaffoldPlankMat.SetFloat("_Smoothness", 0.10f);
            _scaffoldPlankMat.enableInstancing = true;
        }

        if (_foundationPadMat == null)
        {
            _foundationPadMat = new Material(lit);
            _foundationPadMat.SetColor("_BaseColor", new Color(0.42f, 0.35f, 0.25f));
            _foundationPadMat.SetFloat("_Smoothness", 0.04f);
            _foundationPadMat.enableInstancing = true;
        }

        if (_stakeRopeMat == null)
        {
            _stakeRopeMat = new Material(lit);
            _stakeRopeMat.SetColor("_BaseColor", new Color(0.76f, 0.67f, 0.48f));
            _stakeRopeMat.SetFloat("_Smoothness", 0.05f);
            _stakeRopeMat.enableInstancing = true;
        }

        if (_stonePileMat == null)
        {
            _stonePileMat = new Material(lit);
            _stonePileMat.SetColor("_BaseColor", new Color(0.55f, 0.54f, 0.52f));
            _stonePileMat.SetFloat("_Smoothness", 0.12f);
            _stonePileMat.enableInstancing = true;
        }

        if (_dustParticleMat == null)
        {
            Shader psShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (psShader == null) psShader = Shader.Find("Particles/Standard Unlit");
            if (psShader == null) psShader = lit;
            _dustParticleMat = new Material(psShader);
            _dustParticleMat.SetColor("_BaseColor", new Color(0.86f, 0.78f, 0.64f, 0.65f));
            if (_dustParticleMat.HasProperty("_Surface")) _dustParticleMat.SetFloat("_Surface", 1f); // Transparent
        }
    }
}
