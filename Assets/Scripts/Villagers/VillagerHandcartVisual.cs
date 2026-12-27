using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Modular medieval wooden handcart visual pushed by a villager during StorageNode
/// logistics hauling jobs, featuring spinning wheels and resource-tinted cargo.
/// </summary>
public class VillagerHandcartVisual : MonoBehaviour
{
    [Header("Materials (Optional - Auto Fallback)")]
    public Material cartWoodMaterial;
    public Material cartIronMaterial;

    private GameObject _cartRoot;
    private Transform _wheelLeft;
    private Transform _wheelRight;
    private GameObject _cargoGroup;
    private Renderer[] _cargoRenderers;
    private NavMeshAgent _agent;
    private bool _isActive;

    private static Material _fallbackWoodMat;
    private static Material _fallbackIronMat;
    private static Material _cargoWoodMat;
    private static Material _cargoStoneMat;
    private static Material _cargoIronMat;
    private static Material _cargoFoodMat;
    private static Material _cargoWeaponMat;

    public bool IsCartActive => _isActive;

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
    }

    private void Update()
    {
        if (!_isActive || _cartRoot == null)
        {
            return;
        }

        // Spin both cart wheels proportionally to horizontal movement speed.
        if (_agent != null && _wheelLeft != null && _wheelRight != null)
        {
            float speed = _agent.velocity.magnitude;
            if (speed > 0.05f)
            {
                float degrees = (speed / 0.28f) * Mathf.Rad2Deg * Time.deltaTime;
                _wheelLeft.Rotate(Vector3.right, degrees, Space.Self);
                _wheelRight.Rotate(Vector3.right, degrees, Space.Self);
            }
        }
    }

    public void SetHandcartState(bool active, bool hasCargo, ResourceType cargoType)
    {
        _isActive = active;

        if (!active)
        {
            if (_cartRoot != null)
            {
                _cartRoot.SetActive(false);
            }
            return;
        }

        EnsureCartBuilt();
        _cartRoot.SetActive(true);

        if (_cargoGroup != null)
        {
            _cargoGroup.SetActive(hasCargo);
            if (hasCargo && _cargoRenderers != null)
            {
                Material cargoMat = GetCargoMaterial(cargoType);
                for (int i = 0; i < _cargoRenderers.Length; i++)
                {
                    if (_cargoRenderers[i] != null && cargoMat != null)
                    {
                        _cargoRenderers[i].sharedMaterial = cargoMat;
                    }
                }
            }
        }
    }

    private void EnsureCartBuilt()
    {
        if (_cartRoot != null) return;

        Transform existing = transform.Find("HandcartVisual");
        if (existing != null)
        {
            _cartRoot = existing.gameObject;
            _wheelLeft = _cartRoot.transform.Find("WheelLeft");
            _wheelRight = _cartRoot.transform.Find("WheelRight");
            Transform cargoT = _cartRoot.transform.Find("CargoPile");
            if (cargoT != null)
            {
                _cargoGroup = cargoT.gameObject;
                _cargoRenderers = _cargoGroup.GetComponentsInChildren<Renderer>(true);
            }
            return;
        }

        EnsureFallbackMaterials();
        Material woodMat = cartWoodMaterial != null ? cartWoodMaterial : _fallbackWoodMat;
        Material ironMat = cartIronMaterial != null ? cartIronMaterial : _fallbackIronMat;

        _cartRoot = new GameObject("HandcartVisual");
        _cartRoot.transform.SetParent(transform, false);
        _cartRoot.transform.localPosition = new Vector3(0f, 0f, 1.02f);
        _cartRoot.transform.localRotation = Quaternion.identity;

        // Cart wooden bed & side planks.
        AddPart(_cartRoot.transform, "CartBed", PrimitiveType.Cube, new Vector3(0f, 0.36f, 0.12f), Vector3.zero, new Vector3(0.76f, 0.08f, 0.96f), woodMat);
        AddPart(_cartRoot.transform, "SideLeft", PrimitiveType.Cube, new Vector3(-0.36f, 0.56f, 0.12f), Vector3.zero, new Vector3(0.06f, 0.34f, 0.96f), woodMat);
        AddPart(_cartRoot.transform, "SideRight", PrimitiveType.Cube, new Vector3( 0.36f, 0.56f, 0.12f), Vector3.zero, new Vector3(0.06f, 0.34f, 0.96f), woodMat);
        AddPart(_cartRoot.transform, "SideFront", PrimitiveType.Cube, new Vector3(0f, 0.56f, 0.58f), Vector3.zero, new Vector3(0.76f, 0.34f, 0.06f), woodMat);
        AddPart(_cartRoot.transform, "SideBack", PrimitiveType.Cube, new Vector3(0f, 0.52f, -0.34f), Vector3.zero, new Vector3(0.76f, 0.26f, 0.06f), woodMat);

        // Twin wooden push handles reaching back toward the villager's hands.
        AddPart(_cartRoot.transform, "HandleL", PrimitiveType.Cube, new Vector3(-0.30f, 0.52f, -0.58f), new Vector3(-16f, 0f, 0f), new Vector3(0.065f, 0.065f, 0.68f), woodMat);
        AddPart(_cartRoot.transform, "HandleR", PrimitiveType.Cube, new Vector3( 0.30f, 0.52f, -0.58f), new Vector3(-16f, 0f, 0f), new Vector3(0.065f, 0.065f, 0.68f), woodMat);

        // Iron axle + two spoked wooden wheels.
        AddPart(_cartRoot.transform, "Axle", PrimitiveType.Cylinder, new Vector3(0f, 0.28f, 0.16f), new Vector3(0f, 0f, 90f), new Vector3(0.06f, 0.48f, 0.06f), ironMat);
        _wheelLeft = BuildWheel(_cartRoot.transform, "WheelLeft", new Vector3(-0.44f, 0.28f, 0.16f), woodMat, ironMat);
        _wheelRight = BuildWheel(_cartRoot.transform, "WheelRight", new Vector3( 0.44f, 0.28f, 0.16f), woodMat, ironMat);

        // Cargo pile inside the cart bed (visible when carrying items).
        _cargoGroup = new GameObject("CargoPile");
        _cargoGroup.transform.SetParent(_cartRoot.transform, false);
        AddPart(_cargoGroup.transform, "Cargo_1", PrimitiveType.Cube, new Vector3(-0.14f, 0.54f,  0.18f), new Vector3(0f, 12f, 0f), new Vector3(0.32f, 0.24f, 0.44f), _cargoWoodMat);
        AddPart(_cargoGroup.transform, "Cargo_2", PrimitiveType.Cube, new Vector3( 0.16f, 0.54f,  0.10f), new Vector3(0f, -8f, 0f), new Vector3(0.30f, 0.24f, 0.46f), _cargoWoodMat);
        AddPart(_cargoGroup.transform, "Cargo_3", PrimitiveType.Cube, new Vector3( 0.00f, 0.72f,  0.14f), new Vector3(4f, 22f, 0f), new Vector3(0.42f, 0.22f, 0.42f), _cargoWoodMat);
        _cargoRenderers = _cargoGroup.GetComponentsInChildren<Renderer>(true);
        _cargoGroup.SetActive(false);
    }

    private static Transform BuildWheel(Transform parent, string name, Vector3 localPos, Material woodMat, Material ironMat)
    {
        GameObject wheel = new GameObject(name);
        wheel.transform.SetParent(parent, false);
        wheel.transform.localPosition = localPos;

        AddPart(wheel.transform, "Rim", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.54f, 0.045f, 0.54f), ironMat);
        AddPart(wheel.transform, "Hub", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.44f, 0.052f, 0.44f), woodMat);
        AddPart(wheel.transform, "SpokeA", PrimitiveType.Cube, Vector3.zero, Vector3.zero, new Vector3(0.06f, 0.46f, 0.06f), ironMat);
        AddPart(wheel.transform, "SpokeB", PrimitiveType.Cube, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.06f, 0.46f, 0.06f), ironMat);
        return wheel.transform;
    }

    private static void AddPart(Transform parent, string partName, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = partName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = pos;
        part.transform.localEulerAngles = euler;
        part.transform.localScale = scale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Material GetCargoMaterial(ResourceType type)
    {
        EnsureFallbackMaterials();
        switch (type)
        {
            case ResourceType.Stone: return _cargoStoneMat;
            case ResourceType.Iron: return _cargoIronMat;
            case ResourceType.Food: return _cargoFoodMat;
            case ResourceType.Sword:
            case ResourceType.Bow:
            case ResourceType.Spear: return _cargoWeaponMat;
            default: return _cargoWoodMat;
        }
    }

    private static void EnsureFallbackMaterials()
    {
        if (_fallbackWoodMat == null) _fallbackWoodMat = MakeMat(new Color(0.46f, 0.30f, 0.16f), 0.10f, 0.0f);
        if (_fallbackIronMat == null) _fallbackIronMat = MakeMat(new Color(0.24f, 0.25f, 0.28f), 0.50f, 0.78f);
        if (_cargoWoodMat == null) _cargoWoodMat = MakeMat(new Color(0.56f, 0.38f, 0.20f), 0.10f, 0.0f);
        if (_cargoStoneMat == null) _cargoStoneMat = MakeMat(new Color(0.58f, 0.58f, 0.56f), 0.12f, 0.0f);
        if (_cargoIronMat == null) _cargoIronMat = MakeMat(new Color(0.36f, 0.42f, 0.48f), 0.45f, 0.65f);
        if (_cargoFoodMat == null) _cargoFoodMat = MakeMat(new Color(0.84f, 0.69f, 0.26f), 0.12f, 0.0f);
        if (_cargoWeaponMat == null) _cargoWeaponMat = MakeMat(new Color(0.75f, 0.78f, 0.84f), 0.70f, 0.85f);
    }

    private static Material MakeMat(Color color, float smoothness, float metallic)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");
        Material mat = new Material(s);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        mat.enableInstancing = true;
        return mat;
    }
}
