using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages medieval building construction via a bottom-to-top URP progressive
/// build-reveal shader (0-20% floor & stone base -> 20-55% pillars -> 55-85% walls
/// with perimeter dust puffs -> 85-100% roof & chimney -> 100% original URP/Lit
/// material restoration + elastic settle bounce + dust burst).
/// Cleanly falls back to legacy Y-rise scaling if a material lacks _BaseMap or
/// Custom/BuildingBuildRevealURP is unavailable.
/// Temporarily disables functional building components until construction reaches 100%.
/// </summary>
public class ConstructionSite : MonoBehaviour
{
    private const string BuildRevealShaderName = "Custom/BuildingBuildRevealURP";
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
    private static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
    private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    private static readonly int BuildCutoffYId = Shader.PropertyToID("_BuildCutoffY");
    private static readonly int EdgeBandHeightId = Shader.PropertyToID("_EdgeBandHeight");
    private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");

    private struct CachedRendererMaterials
    {
        public Renderer renderer;
        public Material[] originalSharedMaterials;
    }

    [Header("Construction Settings")]
    public float requiredWorkSeconds = 8f;
    public Vector3 footprintSize = new Vector3(4f, 3f, 4f);
    public int xpPerWorkTick = 6;
    public int completionBonusXp = 15;
    public float xpTickInterval = 2.5f;

    [Header("Construction FX")]
    public float dustPuffInterval = 1.35f;

    [Header("Progressive Build Reveal Shader")]
    [Tooltip("Optional shader override for Custom/BuildingBuildRevealURP. Auto-resolved via Shader.Find when unassigned.")]
    public Shader buildRevealShader;
    public float edgeBandHeight = 0.18f;
    public Color edgeGlowColor = new Color(1.35f, 0.88f, 0.36f, 1f);

    [Header("Runtime State")]
    [SerializeField] private float progressSeconds;
    [SerializeField] private bool isComplete;

    private readonly List<RTSVillager> _activeBuilders = new List<RTSVillager>();
    private readonly List<Transform> _buildingVisualChildren = new List<Transform>();
    private readonly List<Vector3> _origChildScales = new List<Vector3>();
    private readonly List<Vector3> _origChildPositions = new List<Vector3>();
    private readonly List<MonoBehaviour> _disabledBehaviours = new List<MonoBehaviour>();
    private readonly List<CachedRendererMaterials> _cachedRendererMaterials = new List<CachedRendererMaterials>();
    private readonly List<Material> _tempRevealMaterials = new List<Material>();

    private float _xpTickAccumulator;
    private float _dustPuffAccumulator;
    private bool _initialized;
    private bool _useShaderReveal;
    private float _buildMinYOffset;
    private float _buildMaxYOffset;
    private float _currentBuildCutoffY;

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
            if (_initialized)
            {
                RestoreOriginalVisuals();
                ReenableFunctionalComponents();
            }
            return;
        }

        if (!_initialized)
        {
            _initialized = true;

            // Ensure any sloped-terrain stone foundation skirt is built BEFORE capturing visuals & reveal bounds,
            // so the skirt is included in the bottom-to-top shader reveal from ground level.
            BuildingFoundation foundation = GetComponent<BuildingFoundation>();
            if (foundation != null && !foundation.isGhostPreview)
            {
                foundation.ConfigureAndBuild(footprintSize, seatTransformToHighestCorner: false);
            }

            CaptureOriginalVisuals();
            SetupBuildRevealMaterials();
            DisableFunctionalComponents();
        }

        ApplyVisualProgress();
    }

    private void OnDestroy()
    {
        DestroyTemporaryRevealMaterialsOnly();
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
        float teamMult = 1f + Mathf.Max(0, workingCount - 1) * 0.50f;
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

        float effectiveDustInterval = (_useShaderReveal && NormalizedProgress >= 0.55f && NormalizedProgress < 0.85f)
            ? dustPuffInterval * 0.72f
            : dustPuffInterval;

        if (_dustPuffAccumulator >= effectiveDustInterval)
        {
            _dustPuffAccumulator = 0f;
            if (_useShaderReveal && NormalizedProgress >= 0.55f && NormalizedProgress < 0.85f)
            {
                SpawnPerimeterWallDustPuff(transform.position, footprintSize, _currentBuildCutoffY);
            }
            else
            {
                SpawnDustBurst(transform.position, footprintSize, isCompletionBurst: false);
            }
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

    /// <summary>
    /// Cleanly releases all active builders and destroys temporary reveal materials when this site is demolished.
    /// </summary>
    public void ReleaseBuildersOnDemolish()
    {
        isComplete = true;
        for (int i = _activeBuilders.Count - 1; i >= 0; i--)
        {
            RTSVillager v = _activeBuilders[i];
            if (v != null)
            {
                v.NotifyConstructionComplete(this);
            }
        }
        _activeBuilders.Clear();
        DestroyTemporaryRevealMaterialsOnly();
    }

    public void CompleteConstruction()
    {
        if (isComplete) return;
        isComplete = true;
        progressSeconds = requiredWorkSeconds;

        RestoreOriginalVisuals();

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

    private void SetupBuildRevealMaterials()
    {
        RestoreAndCleanupRevealMaterials();

        Shader revealShader = buildRevealShader != null ? buildRevealShader : Shader.Find(BuildRevealShaderName);
        if (revealShader == null)
        {
            _useShaderReveal = false;
            return;
        }

        List<Renderer> eligibleRenderers = new List<Renderer>();
        Renderer rootRenderer = GetComponent<Renderer>();
        if (IsEligibleBuildingRenderer(rootRenderer))
        {
            eligibleRenderers.Add(rootRenderer);
        }

        for (int i = 0; i < _buildingVisualChildren.Count; i++)
        {
            Transform child = _buildingVisualChildren[i];
            if (child == null) continue;

            Renderer[] childRenderers = child.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int r = 0; r < childRenderers.Length; r++)
            {
                if (IsEligibleBuildingRenderer(childRenderers[r]))
                {
                    eligibleRenderers.Add(childRenderers[r]);
                }
            }
        }

        if (eligibleRenderers.Count == 0)
        {
            _useShaderReveal = false;
            return;
        }

        // Verify all building materials expose _BaseMap; otherwise cleanly fall back to Y-rise.
        float minY = float.MaxValue;
        float maxY = float.MinValue;
        for (int i = 0; i < eligibleRenderers.Count; i++)
        {
            Renderer rend = eligibleRenderers[i];
            Material[] sharedMats = rend.sharedMaterials;
            if (sharedMats == null || sharedMats.Length == 0)
            {
                _useShaderReveal = false;
                return;
            }

            for (int m = 0; m < sharedMats.Length; m++)
            {
                Material srcMat = sharedMats[m];
                if (srcMat == null || !srcMat.HasProperty(BaseMapId))
                {
                    _useShaderReveal = false;
                    return;
                }
            }

            Bounds b = rend.bounds;
            if (b.size.sqrMagnitude > 0.0001f)
            {
                if (b.min.y < minY) minY = b.min.y;
                if (b.max.y > maxY) maxY = b.max.y;
            }
        }

        if (minY == float.MaxValue || maxY <= minY + 0.05f)
        {
            minY = transform.position.y;
            maxY = transform.position.y + Mathf.Max(1.2f, footprintSize.y);
        }

        // If a BuildingFoundation skirt extends underground below the downhill terrain edge,
        // start the reveal at the visible ground level so construction begins visibly at 0% instead of buried underground.
        BuildingFoundation foundationComp = GetComponent<BuildingFoundation>();
        if (foundationComp != null && foundationComp.LastMetrics.needsSkirt)
        {
            float visibleGroundMinY = foundationComp.LastMetrics.minHeight - 0.04f;
            if (minY < visibleGroundMinY && visibleGroundMinY < maxY - 0.25f)
            {
                minY = visibleGroundMinY;
            }
        }

        _buildMinYOffset = minY - transform.position.y;
        _buildMaxYOffset = maxY - transform.position.y;

        for (int i = 0; i < eligibleRenderers.Count; i++)
        {
            Renderer rend = eligibleRenderers[i];
            Material[] originalShared = rend.sharedMaterials;
            Material[] originalCopy = new Material[originalShared.Length];
            Material[] tempMats = new Material[originalShared.Length];

            for (int m = 0; m < originalShared.Length; m++)
            {
                Material srcMat = originalShared[m];
                originalCopy[m] = srcMat;

                Material tempMat = new Material(revealShader);
                tempMat.name = $"{srcMat.name}_BuildRevealTemp";
                tempMat.enableInstancing = true;

                Texture baseMap = srcMat.GetTexture(BaseMapId);
                tempMat.SetTexture(BaseMapId, baseMap);
                tempMat.SetTextureScale(BaseMapId, srcMat.GetTextureScale(BaseMapId));
                tempMat.SetTextureOffset(BaseMapId, srcMat.GetTextureOffset(BaseMapId));

                if (srcMat.HasProperty(BaseColorId))
                {
                    tempMat.SetColor(BaseColorId, srcMat.GetColor(BaseColorId));
                }

                if (srcMat.HasProperty(BumpMapId))
                {
                    Texture bumpMap = srcMat.GetTexture(BumpMapId);
                    if (bumpMap != null)
                    {
                        tempMat.SetTexture(BumpMapId, bumpMap);
                        tempMat.SetTextureScale(BumpMapId, srcMat.GetTextureScale(BumpMapId));
                        tempMat.SetTextureOffset(BumpMapId, srcMat.GetTextureOffset(BumpMapId));
                    }
                }

                if (srcMat.HasProperty(BumpScaleId))
                {
                    tempMat.SetFloat(BumpScaleId, srcMat.GetFloat(BumpScaleId));
                }

                if (srcMat.HasProperty(MetallicId))
                {
                    tempMat.SetFloat(MetallicId, srcMat.GetFloat(MetallicId));
                }

                float srcSmoothness = srcMat.HasProperty(SmoothnessId) ? srcMat.GetFloat(SmoothnessId) : 0.16f;
                tempMat.SetFloat(SmoothnessId, Mathf.Clamp(srcSmoothness, 0.10f, 0.22f));

                tempMat.SetFloat(EdgeBandHeightId, Mathf.Max(0.01f, edgeBandHeight));
                tempMat.SetColor(EdgeColorId, edgeGlowColor);
                tempMat.SetFloat(BuildCutoffYId, minY);

                tempMats[m] = tempMat;
                _tempRevealMaterials.Add(tempMat);
            }

            _cachedRendererMaterials.Add(new CachedRendererMaterials
            {
                renderer = rend,
                originalSharedMaterials = originalCopy
            });

            rend.sharedMaterials = tempMats;
        }

        _useShaderReveal = _tempRevealMaterials.Count > 0;
    }

    private static bool IsEligibleBuildingRenderer(Renderer r)
    {
        return r is MeshRenderer || r is SkinnedMeshRenderer;
    }

    private void ApplyVisualProgress()
    {
        float t = NormalizedProgress;

        if (_useShaderReveal)
        {
            // Staged bottom-to-top height reveal starting flush from ground level (0% -> 100% roof):
            //   0% - 20%  (Foundation / Floor): skirt & stone base emerge from ground
            //  20% - 55%  (Pillars): timber frame posts rise
            //  55% - 85%  (Walls):   walls & windows sweep upward with perimeter dust puffs
            //  85% - 100% (Roof):    roof shingles & chimney finish cleanly
            float heightFraction;
            if (t < 0.20f)
            {
                heightFraction = Mathf.Lerp(0.0f, 0.18f, Mathf.InverseLerp(0f, 0.20f, t));
            }
            else if (t < 0.55f)
            {
                heightFraction = Mathf.Lerp(0.18f, 0.52f, Mathf.InverseLerp(0.20f, 0.55f, t));
            }
            else if (t < 0.85f)
            {
                heightFraction = Mathf.Lerp(0.52f, 0.82f, Mathf.InverseLerp(0.55f, 0.85f, t));
            }
            else
            {
                heightFraction = Mathf.Lerp(0.82f, 1.0f, Mathf.InverseLerp(0.85f, 1.0f, t));
            }

            float minY = transform.position.y + _buildMinYOffset;
            float maxY = transform.position.y + _buildMaxYOffset;
            float topClearance = Mathf.Lerp(0f, Mathf.Max(0.05f, edgeBandHeight) + 0.08f, Mathf.InverseLerp(0.92f, 1.0f, t));
            _currentBuildCutoffY = Mathf.Lerp(minY, maxY, heightFraction) + topClearance;

            for (int i = 0; i < _tempRevealMaterials.Count; i++)
            {
                Material mat = _tempRevealMaterials[i];
                if (mat != null)
                {
                    mat.SetFloat(BuildCutoffYId, _currentBuildCutoffY);
                }
            }
            return;
        }

        // Legacy fallback: Y-rise scaling when shader is unavailable or a material lacks _BaseMap.
        float yScale = t >= 0.35f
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
        RestoreAndCleanupRevealMaterials();

        for (int i = 0; i < _buildingVisualChildren.Count; i++)
        {
            Transform child = _buildingVisualChildren[i];
            if (child == null) continue;
            child.localScale = _origChildScales[i];
            child.localPosition = _origChildPositions[i];
        }
    }

    private void RestoreAndCleanupRevealMaterials()
    {
        for (int i = 0; i < _cachedRendererMaterials.Count; i++)
        {
            CachedRendererMaterials cached = _cachedRendererMaterials[i];
            if (cached.renderer != null && cached.originalSharedMaterials != null)
            {
                cached.renderer.sharedMaterials = cached.originalSharedMaterials;
            }
        }
        _cachedRendererMaterials.Clear();

        DestroyTemporaryRevealMaterialsOnly();
        _useShaderReveal = false;
    }

    private void DestroyTemporaryRevealMaterialsOnly()
    {
        for (int i = 0; i < _tempRevealMaterials.Count; i++)
        {
            if (_tempRevealMaterials[i] != null)
            {
                Destroy(_tempRevealMaterials[i]);
            }
        }
        _tempRevealMaterials.Clear();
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

    private static void SpawnPerimeterWallDustPuff(Vector3 center, Vector3 footprint, float cutoffY)
    {
        float hw = Mathf.Max(0.75f, footprint.x * 0.48f);
        float hd = Mathf.Max(0.75f, footprint.z * 0.48f);
        int side = UnityEngine.Random.Range(0, 4);
        Vector3 offset;
        switch (side)
        {
            case 0: offset = new Vector3(UnityEngine.Random.Range(-hw, hw), 0f,  hd); break;
            case 1: offset = new Vector3(UnityEngine.Random.Range(-hw, hw), 0f, -hd); break;
            case 2: offset = new Vector3( hw, 0f, UnityEngine.Random.Range(-hd, hd)); break;
            default: offset = new Vector3(-hw, 0f, UnityEngine.Random.Range(-hd, hd)); break;
        }

        float puffY = Mathf.Max(center.y + 0.25f, cutoffY - 0.1f);
        Vector3 spawnPos = new Vector3(center.x + offset.x, puffY, center.z + offset.z);
        SpawnDustBurst(spawnPos, new Vector3(1.1f, 0.4f, 1.1f), isCompletionBurst: false);
    }

    private static void SpawnDustBurst(Vector3 center, Vector3 footprint, bool isCompletionBurst)
    {
        EnsureDustMaterial();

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

    private static void EnsureDustMaterial()
    {
        if (_dustParticleMat == null)
        {
            Shader psShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (psShader == null) psShader = Shader.Find("Particles/Standard Unlit");
            if (psShader == null) psShader = Shader.Find("Universal Render Pipeline/Lit");
            if (psShader == null) psShader = Shader.Find("Standard");
            _dustParticleMat = new Material(psShader);
            _dustParticleMat.SetColor("_BaseColor", new Color(0.86f, 0.78f, 0.64f, 0.65f));
            if (_dustParticleMat.HasProperty("_Surface")) _dustParticleMat.SetFloat("_Surface", 1f); // Transparent
        }
    }
}
