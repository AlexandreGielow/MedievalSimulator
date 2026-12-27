using System.Collections.Generic;
using UnityEngine;

public enum ToolType
{
    None,
    Axe,
    Pickaxe,
    Sword,
    Bow,
    Spear,
    Crossbow
}

/// <summary>
/// Manages modular swappable villager tools & training weapons (Axe, Pickaxe, Sword, Bow)
/// attached to a ToolAnchor, including procedural chopping/mining/combat animations
/// and tech-gated tool tier visual upgrades (e.g., Iron Axes, Forged Blades, Fletching).
/// </summary>
public class VillagerToolController : MonoBehaviour
{
    [Header("References")]
    public Transform toolAnchor;
    public GameObject axePrefab;
    public GameObject pickaxePrefab;
    public GameObject swordPrefab;
    public GameObject bowPrefab;
    public GameObject spearPrefab;
    public GameObject crossbowPrefab;

    [Header("Tech-Gated Tool Tier Upgrades")]
    public string ironAxeTechId = "iron_axes";
    public string steelSwordTechId = "forged_blades";
    public string warBowTechId = "fletching";
    public Material upgradedMetalMaterial;
    public Material upgradedBowMaterial;

    [Header("Swing Animation")]
    [SerializeField] private float swingSpeed = 10f;
    [SerializeField] private float swingBackAngle = -42f;
    [SerializeField] private float swingForwardAngle = 62f;
    [SerializeField] private float bowAimMinAngle = -10f;
    [SerializeField] private float bowAimMaxAngle = 12f;
    [SerializeField] private float restPitchAngle = 14f;
    [SerializeField] private float returnLerpSpeed = 12f;

    private GameObject _axeInstance;
    private GameObject _pickaxeInstance;
    private GameObject _swordInstance;
    private GameObject _bowInstance;
    private GameObject _spearInstance;
    private GameObject _crossbowInstance;
    private bool _isSwinging;
    private float _swingTime;
    private float _currentPitch;
    private bool _initialized;

    private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();
    private static Material _fallbackUpgradedMetalMat;
    private static Material _fallbackUpgradedBowMat;

    public ToolType CurrentTool { get; private set; } = ToolType.None;
    public bool IsSwinging => _isSwinging;

    private void Awake()
    {
        EnsureSetup();
        EquipTool(ToolType.None);
    }

    private void OnEnable()
    {
        if (TechManager.Instance != null)
        {
            TechManager.Instance.OnTechStateChanged -= HandleTechStateChanged;
            TechManager.Instance.OnTechStateChanged += HandleTechStateChanged;
        }

        RefreshAllToolTiers();
    }

    private void Start()
    {
        if (TechManager.Instance != null)
        {
            TechManager.Instance.OnTechStateChanged -= HandleTechStateChanged;
            TechManager.Instance.OnTechStateChanged += HandleTechStateChanged;
        }

        RefreshAllToolTiers();
    }

    private void OnDisable()
    {
        if (TechManager.Instance != null)
        {
            TechManager.Instance.OnTechStateChanged -= HandleTechStateChanged;
        }
    }

    private void Update()
    {
        if (toolAnchor == null)
        {
            return;
        }

        if (_isSwinging && CurrentTool != ToolType.None)
        {
            bool isRangedTool = CurrentTool == ToolType.Bow || CurrentTool == ToolType.Crossbow;
            float speed = isRangedTool ? swingSpeed * 0.45f : swingSpeed;
            _swingTime += Time.deltaTime * speed;
            float wave = Mathf.Sin(_swingTime) * 0.5f + 0.5f;
            wave = Mathf.SmoothStep(0f, 1f, wave);

            if (isRangedTool)
            {
                _currentPitch = Mathf.Lerp(bowAimMinAngle, bowAimMaxAngle, wave);
            }
            else
            {
                _currentPitch = Mathf.Lerp(swingBackAngle, swingForwardAngle, wave);
            }
        }
        else
        {
            _currentPitch = Mathf.Lerp(_currentPitch, restPitchAngle, Mathf.Clamp01(returnLerpSpeed * Time.deltaTime));
        }

        toolAnchor.localRotation = Quaternion.Euler(_currentPitch, 0f, 0f);
    }

    public void EquipTool(ToolType type)
    {
        EnsureSetup();
        CurrentTool = type;

        if (_axeInstance != null) _axeInstance.SetActive(type == ToolType.Axe);
        if (_pickaxeInstance != null) _pickaxeInstance.SetActive(type == ToolType.Pickaxe);
        if (_swordInstance != null) _swordInstance.SetActive(type == ToolType.Sword);
        if (_bowInstance != null) _bowInstance.SetActive(type == ToolType.Bow);
        if (_spearInstance != null) _spearInstance.SetActive(type == ToolType.Spear);
        if (_crossbowInstance != null) _crossbowInstance.SetActive(type == ToolType.Crossbow);

        ApplyTierVisualForTool(type);

        if (type == ToolType.None)
        {
            _isSwinging = false;
            _swingTime = 0f;
        }
    }

    public void SetSwinging(bool isSwinging)
    {
        if (_isSwinging == isSwinging)
        {
            return;
        }

        _isSwinging = isSwinging;
        if (_isSwinging)
        {
            _swingTime = 0f;
        }
    }

    public bool IsToolUpgraded(ToolType type)
    {
        switch (type)
        {
            case ToolType.Axe:
                return !string.IsNullOrEmpty(ironAxeTechId) && TechManager.CheckRequirement(ironAxeTechId);
            case ToolType.Sword:
            case ToolType.Spear:
                return !string.IsNullOrEmpty(steelSwordTechId) && TechManager.CheckRequirement(steelSwordTechId);
            case ToolType.Bow:
            case ToolType.Crossbow:
                return !string.IsNullOrEmpty(warBowTechId) && TechManager.CheckRequirement(warBowTechId);
            default:
                return false;
        }
    }

    public string GetToolTierDisplayName(ToolType type)
    {
        switch (type)
        {
            case ToolType.Axe: return IsToolUpgraded(ToolType.Axe) ? "Iron Axe" : "Woodcutter's Axe";
            case ToolType.Pickaxe: return "Mining Pickaxe";
            case ToolType.Sword: return IsToolUpgraded(ToolType.Sword) ? "Steel Sword" : "Iron Sword";
            case ToolType.Spear: return IsToolUpgraded(ToolType.Spear) ? "Steel Lance" : "Iron Spear";
            case ToolType.Bow: return IsToolUpgraded(ToolType.Bow) ? "War Bow" : "Shortbow";
            case ToolType.Crossbow: return IsToolUpgraded(ToolType.Crossbow) ? "Heavy Arbalest" : "Crossbow";
            default: return "None";
        }
    }

    public void RefreshAllToolTiers()
    {
        if (!_initialized) return;
        ApplyTierVisualForTool(ToolType.Axe);
        ApplyTierVisualForTool(ToolType.Sword);
        ApplyTierVisualForTool(ToolType.Spear);
        ApplyTierVisualForTool(ToolType.Bow);
        ApplyTierVisualForTool(ToolType.Crossbow);
    }

    private void HandleTechStateChanged()
    {
        RefreshAllToolTiers();
    }

    private void ApplyTierVisualForTool(ToolType type)
    {
        switch (type)
        {
            case ToolType.Axe:
                ApplyToolMaterialUpgrade(_axeInstance, IsToolUpgraded(ToolType.Axe), GetUpgradedMetalMaterial(), metalPartsOnly: true);
                break;
            case ToolType.Sword:
                ApplyToolMaterialUpgrade(_swordInstance, IsToolUpgraded(ToolType.Sword), GetUpgradedMetalMaterial(), metalPartsOnly: true);
                break;
            case ToolType.Spear:
                ApplyToolMaterialUpgrade(_spearInstance, IsToolUpgraded(ToolType.Spear), GetUpgradedMetalMaterial(), metalPartsOnly: true);
                break;
            case ToolType.Bow:
                ApplyToolMaterialUpgrade(_bowInstance, IsToolUpgraded(ToolType.Bow), GetUpgradedBowMaterial(), metalPartsOnly: false);
                break;
            case ToolType.Crossbow:
                ApplyToolMaterialUpgrade(_crossbowInstance, IsToolUpgraded(ToolType.Crossbow), GetUpgradedMetalMaterial(), metalPartsOnly: true);
                break;
        }
    }

    private void ApplyToolMaterialUpgrade(GameObject toolObj, bool upgraded, Material upgradeMat, bool metalPartsOnly)
    {
        if (toolObj == null) return;

        Renderer[] renderers = toolObj.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;

            if (!_originalMaterials.TryGetValue(r, out Material[] origMats))
            {
                origMats = r.sharedMaterials;
                _originalMaterials[r] = origMats;
            }

            if (!upgraded || upgradeMat == null)
            {
                r.sharedMaterials = origMats;
                continue;
            }

            string partName = r.gameObject.name.ToLowerInvariant();
            if (metalPartsOnly)
            {
                bool isHandle = partName.Contains("handle") || partName.Contains("grip") || partName.Contains("shaft");
                if (isHandle)
                {
                    r.sharedMaterials = origMats;
                    continue;
                }
            }
            else if (partName.Contains("string"))
            {
                r.sharedMaterials = origMats;
                continue;
            }

            Material[] next = new Material[origMats.Length];
            for (int m = 0; m < next.Length; m++)
            {
                next[m] = upgradeMat;
            }
            r.sharedMaterials = next;
        }
    }

    private Material GetUpgradedMetalMaterial()
    {
        if (upgradedMetalMaterial != null) return upgradedMetalMaterial;
        if (_fallbackUpgradedMetalMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            _fallbackUpgradedMetalMat = new Material(s);
            _fallbackUpgradedMetalMat.SetColor("_BaseColor", new Color(0.84f, 0.89f, 0.96f));
            _fallbackUpgradedMetalMat.SetFloat("_Metallic", 0.90f);
            _fallbackUpgradedMetalMat.SetFloat("_Smoothness", 0.78f);
            _fallbackUpgradedMetalMat.enableInstancing = true;
        }
        return _fallbackUpgradedMetalMat;
    }

    private Material GetUpgradedBowMaterial()
    {
        if (upgradedBowMaterial != null) return upgradedBowMaterial;
        if (_fallbackUpgradedBowMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            _fallbackUpgradedBowMat = new Material(s);
            _fallbackUpgradedBowMat.SetColor("_BaseColor", new Color(0.68f, 0.44f, 0.16f));
            _fallbackUpgradedBowMat.SetFloat("_Metallic", 0.18f);
            _fallbackUpgradedBowMat.SetFloat("_Smoothness", 0.48f);
            _fallbackUpgradedBowMat.enableInstancing = true;
        }
        return _fallbackUpgradedBowMat;
    }

    private void EnsureSetup()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;

        if (toolAnchor == null)
        {
            Transform existingAnchor = transform.Find("ToolAnchor");
            if (existingAnchor != null)
            {
                toolAnchor = existingAnchor;
            }
            else
            {
                GameObject anchorGo = new GameObject("ToolAnchor");
                anchorGo.transform.SetParent(transform, false);
                anchorGo.transform.localPosition = new Vector3(0.48f, 0.05f, 0.32f);
                anchorGo.transform.localRotation = Quaternion.Euler(restPitchAngle, 0f, 0f);
                toolAnchor = anchorGo.transform;
            }
        }

        _currentPitch = restPitchAngle;

        _axeInstance = GetOrSpawnTool("Tool_Axe", axePrefab);
        _pickaxeInstance = GetOrSpawnTool("Tool_Pickaxe", pickaxePrefab);
        _swordInstance = GetOrSpawnTool("Tool_Sword", swordPrefab);
        _bowInstance = GetOrSpawnTool("Tool_Bow", bowPrefab);
        _spearInstance = GetOrSpawnTool("Tool_Spear", spearPrefab);
        _crossbowInstance = GetOrSpawnTool("Tool_Crossbow", crossbowPrefab);
    }

    private GameObject GetOrSpawnTool(string childName, GameObject prefab)
    {
        Transform existing = toolAnchor.Find(childName);
        GameObject instance = null;

        if (existing != null)
        {
            instance = existing.gameObject;
        }
        else if (prefab != null)
        {
            instance = Instantiate(prefab, toolAnchor);
            instance.name = childName;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
        }

        if (instance != null)
        {
            instance.SetActive(false);
        }

        return instance;
    }
}
