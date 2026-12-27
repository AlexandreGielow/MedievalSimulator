using UnityEngine;

public enum ToolType
{
    None,
    Axe,
    Pickaxe,
    Sword,
    Bow
}

/// <summary>
/// Manages modular swappable villager tools & training weapons (Axe, Pickaxe, Sword, Bow)
/// attached to a ToolAnchor, including procedural chopping/mining/combat animations.
/// </summary>
public class VillagerToolController : MonoBehaviour
{
    [Header("References")]
    public Transform toolAnchor;
    public GameObject axePrefab;
    public GameObject pickaxePrefab;
    public GameObject swordPrefab;
    public GameObject bowPrefab;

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
    private bool _isSwinging;
    private float _swingTime;
    private float _currentPitch;
    private bool _initialized;

    public ToolType CurrentTool { get; private set; } = ToolType.None;
    public bool IsSwinging => _isSwinging;

    private void Awake()
    {
        EnsureSetup();
        EquipTool(ToolType.None);
    }

    private void Update()
    {
        if (toolAnchor == null)
        {
            return;
        }

        if (_isSwinging && CurrentTool != ToolType.None)
        {
            float speed = CurrentTool == ToolType.Bow ? swingSpeed * 0.45f : swingSpeed;
            _swingTime += Time.deltaTime * speed;
            float wave = Mathf.Sin(_swingTime) * 0.5f + 0.5f;
            wave = Mathf.SmoothStep(0f, 1f, wave);

            if (CurrentTool == ToolType.Bow)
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
