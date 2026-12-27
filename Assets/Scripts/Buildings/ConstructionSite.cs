using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages medieval building construction scaffolding, gradual rising progress,
/// builder registration, and SkillType.Building XP awards. Temporarily disables
/// functional building components until construction reaches 100%.
/// </summary>
public class ConstructionSite : MonoBehaviour
{
    [Header("Construction Settings")]
    public float requiredWorkSeconds = 8f;
    public Vector3 footprintSize = new Vector3(4f, 3f, 4f);
    public int xpPerWorkTick = 6;
    public int completionBonusXp = 15;
    public float xpTickInterval = 2.5f;

    [Header("Runtime State")]
    [SerializeField] private float progressSeconds;
    [SerializeField] private bool isComplete;

    private readonly List<RTSVillager> _activeBuilders = new List<RTSVillager>();
    private readonly List<Transform> _buildingVisualChildren = new List<Transform>();
    private readonly List<Vector3> _origChildScales = new List<Vector3>();
    private readonly List<Vector3> _origChildPositions = new List<Vector3>();
    private readonly List<MonoBehaviour> _disabledBehaviours = new List<MonoBehaviour>();

    private GameObject _scaffoldingRoot;
    private float _xpTickAccumulator;
    private bool _initialized;

    private static Material _scaffoldTimberMat;
    private static Material _scaffoldPlankMat;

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
        float deltaWork = Time.deltaTime * timeMult * avgSkillMult * teamMult;

        progressSeconds += deltaWork;
        _xpTickAccumulator += Time.deltaTime * timeMult;

        if (_xpTickAccumulator >= xpTickInterval)
        {
            _xpTickAccumulator -= xpTickInterval;
            AwardBuildingXp(xpPerWorkTick);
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
        }

        LandmarkInfo lm = GetComponent<LandmarkInfo>();
        string label = lm != null ? lm.DisplayName : gameObject.name;
        InventoryHUD.ShowStatusMessage($"{label} construction complete!", 2.5f);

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
        float yScale = Mathf.Lerp(0.14f, 1.0f, t);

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

        _scaffoldingRoot = new GameObject("ScaffoldingVisual");
        _scaffoldingRoot.transform.SetParent(transform, false);

        float hw = Mathf.Max(0.8f, footprintSize.x * 0.5f + 0.16f);
        float hd = Mathf.Max(0.8f, footprintSize.z * 0.5f + 0.16f);
        float h = Mathf.Clamp(footprintSize.y * 0.92f, 1.6f, 4.6f);

        // 4 vertical corner timber poles.
        Vector3[] corners =
        {
            new Vector3(-hw, h * 0.5f, -hd),
            new Vector3( hw, h * 0.5f, -hd),
            new Vector3(-hw, h * 0.5f,  hd),
            new Vector3( hw, h * 0.5f,  hd)
        };

        for (int i = 0; i < corners.Length; i++)
        {
            AddScaffoldPart($"Pole_{i + 1}", corners[i], Vector3.zero, new Vector3(0.14f, h, 0.14f), _scaffoldTimberMat);
        }

        // Horizontal ledger rails at mid-height and top.
        float[] railHeights = { h * 0.45f, h * 0.88f };
        for (int r = 0; r < railHeights.Length; r++)
        {
            float ry = railHeights[r];
            AddScaffoldPart($"RailFront_{r}", new Vector3(0f, ry,  hd), Vector3.zero, new Vector3(hw * 2f + 0.18f, 0.10f, 0.10f), _scaffoldTimberMat);
            AddScaffoldPart($"RailBack_{r}",  new Vector3(0f, ry, -hd), Vector3.zero, new Vector3(hw * 2f + 0.18f, 0.10f, 0.10f), _scaffoldTimberMat);
            AddScaffoldPart($"RailLeft_{r}",  new Vector3(-hw, ry, 0f), Vector3.zero, new Vector3(0.10f, 0.10f, hd * 2f + 0.18f), _scaffoldTimberMat);
            AddScaffoldPart($"RailRight_{r}", new Vector3( hw, ry, 0f), Vector3.zero, new Vector3(0.10f, 0.10f, hd * 2f + 0.18f), _scaffoldTimberMat);
        }

        // Raised wooden walkway planks on front and back scaffolding tiers.
        AddScaffoldPart("PlankFront", new Vector3(0f, h * 0.48f, hd + 0.18f), Vector3.zero, new Vector3(hw * 2.05f, 0.08f, 0.48f), _scaffoldPlankMat);
        AddScaffoldPart("PlankBack",  new Vector3(0f, h * 0.48f, -hd - 0.18f), Vector3.zero, new Vector3(hw * 2.05f, 0.08f, 0.48f), _scaffoldPlankMat);

        // Diagonal cross-braces on left & right sides.
        float diagLen = Mathf.Sqrt((hd * 2f) * (hd * 2f) + (h * 0.82f) * (h * 0.82f));
        float diagAngle = Mathf.Atan2(h * 0.82f, hd * 2f) * Mathf.Rad2Deg;
        AddScaffoldPart("BraceL", new Vector3(-hw - 0.04f, h * 0.46f, 0f), new Vector3(diagAngle, 0f, 0f), new Vector3(0.08f, 0.08f, diagLen), _scaffoldTimberMat);
        AddScaffoldPart("BraceR", new Vector3( hw + 0.04f, h * 0.46f, 0f), new Vector3(-diagAngle, 0f, 0f), new Vector3(0.08f, 0.08f, diagLen), _scaffoldTimberMat);
    }

    private void AddScaffoldPart(string partName, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = partName;
        part.transform.SetParent(_scaffoldingRoot.transform, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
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
        if (_scaffoldTimberMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            _scaffoldTimberMat = new Material(s);
            _scaffoldTimberMat.SetColor("_BaseColor", new Color(0.56f, 0.40f, 0.22f));
            _scaffoldTimberMat.SetFloat("_Smoothness", 0.08f);
            _scaffoldTimberMat.enableInstancing = true;
        }

        if (_scaffoldPlankMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            _scaffoldPlankMat = new Material(s);
            _scaffoldPlankMat.SetColor("_BaseColor", new Color(0.70f, 0.55f, 0.34f));
            _scaffoldPlankMat.SetFloat("_Smoothness", 0.10f);
            _scaffoldPlankMat.enableInstancing = true;
        }
    }
}
