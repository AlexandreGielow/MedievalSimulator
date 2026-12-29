using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Modular medieval wooden handcart visual pushed by a villager during StorageNode
/// logistics hauling jobs, featuring spinning wheels and resource-tinted cargo.
/// </summary>
public class VillagerHandcartVisual : MonoBehaviour
{
    [Header("Custom Cart Prefab (Optional)")]
    [Tooltip("Medieval Village Pack Wooden_Cart_URP prefab. Falls back to procedural cart if null.")]
    public GameObject cartModelPrefab;
    [Tooltip("Target wheel-to-top height of the cart model in meters (matched to 1.74m villager).")]
    public float cartTargetHeight = 0.78f;
    [Tooltip("Extra local Y rotation (degrees) to orient handles back toward the villager.")]
    public float cartModelYawOffset = 180f;
    [Tooltip("Forward offset in front of the villager.")]
    public float cartForwardOffset = 1.08f;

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
    private float _rollBobPhase;
    private Vector3 _cartBaseLocalPos;

    private static Material _fallbackWoodMat;
    private static Material _fallbackIronMat;
    private static Material _cargoWoodMat;
    private static Material _cargoPlanksMat;
    private static Material _cargoStoneMat;
    private static Material _cargoCutStoneMat;
    private static Material _cargoIronMat;
    private static Material _cargoIngotMat;
    private static Material _cargoFoodMat;
    private static Material _cargoGoldMat;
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

        // Spin wheels (procedural cart) or apply subtle rolling wheel-bounce (single-mesh Wooden_Cart_URP).
        if (_agent != null)
        {
            float speed = _agent.velocity.magnitude;
            if (speed > 0.05f)
            {
                if (_wheelLeft != null && _wheelRight != null)
                {
                    float degrees = (speed / 0.28f) * Mathf.Rad2Deg * Time.deltaTime;
                    _wheelLeft.Rotate(Vector3.right, degrees, Space.Self);
                    _wheelRight.Rotate(Vector3.right, degrees, Space.Self);
                }
                else
                {
                    _rollBobPhase += speed * 6.5f * Time.deltaTime;
                    float bobY = Mathf.Abs(Mathf.Sin(_rollBobPhase)) * 0.018f;
                    _cartRoot.transform.localPosition = _cartBaseLocalPos + new Vector3(0f, bobY, 0f);
                }
            }
            else if (_wheelLeft == null)
            {
                _cartRoot.transform.localPosition = _cartBaseLocalPos;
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

        float bootLocalY = ComputeVillagerBootLocalY();
        _cartBaseLocalPos = new Vector3(0f, bootLocalY, cartModelPrefab != null ? cartForwardOffset : 1.02f);

        Transform existing = transform.Find("HandcartVisual");
        if (existing != null)
        {
            _cartRoot = existing.gameObject;
            _cartRoot.transform.localPosition = _cartBaseLocalPos;
            _wheelLeft = _cartRoot.transform.Find("WheelLeft");
            _wheelRight = _cartRoot.transform.Find("WheelRight");
            Transform cargoT = _cartRoot.transform.Find("CargoPile");
            if (cargoT != null)
            {
                _cargoGroup = cargoT.gameObject;
                _cargoRenderers = _cargoGroup.GetComponentsInChildren<Renderer>(true);
            }
            // Ensure existing WoodenCartModel is also grounded to local Y = 0 inside _cartRoot and rotated 180 deg.
            Transform existingModel = _cartRoot.transform.Find("WoodenCartModel");
            if (existingModel != null)
            {
                Bounds cur = ComputeLocalBounds(_cartRoot.transform, existingModel.gameObject);
                existingModel.localPosition += new Vector3(-cur.center.x, -cur.min.y, -cur.center.z);
            }
            return;
        }

        EnsureFallbackMaterials();
        Material woodMat = cartWoodMaterial != null ? cartWoodMaterial : _fallbackWoodMat;
        Material ironMat = cartIronMaterial != null ? cartIronMaterial : _fallbackIronMat;

        _cartRoot = new GameObject("HandcartVisual");
        _cartRoot.transform.SetParent(transform, false);
        _cartRoot.transform.localPosition = _cartBaseLocalPos;
        _cartRoot.transform.localRotation = Quaternion.identity;

        float cargoDeckY = 0.54f;
        float cargoCenterZ = 0.14f;

        if (cartModelPrefab != null)
        {
            GameObject modelInst = Instantiate(cartModelPrefab, _cartRoot.transform);
            modelInst.name = "WoodenCartModel";
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.identity;
            modelInst.transform.localScale = Vector3.one;

            // Strip any colliders/rigidbodies so the cart never blocks selection or NavMesh.
            foreach (Collider c in modelInst.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (Rigidbody r in modelInst.GetComponentsInChildren<Rigidbody>(true)) Destroy(r);

            // Auto-align the cart's long axis along local Z with handles facing back toward the villager (180 deg flip).
            Bounds raw = ComputeLocalBounds(_cartRoot.transform, modelInst);
            float autoAxisYaw = raw.size.x > raw.size.z ? 270f : 180f;
            modelInst.transform.localRotation = Quaternion.Euler(0f, autoAxisYaw + cartModelYawOffset, 0f);

            // Scale cleanly to waist-high target height and ground wheels flush at Y = 0.
            Bounds rotated = ComputeLocalBounds(_cartRoot.transform, modelInst);
            float scale = Mathf.Max(0.15f, cartTargetHeight) / Mathf.Max(0.05f, rotated.size.y);
            modelInst.transform.localScale = Vector3.one * scale;

            Bounds scaled = ComputeLocalBounds(_cartRoot.transform, modelInst);
            modelInst.transform.localPosition = new Vector3(-scaled.center.x, -scaled.min.y, -scaled.center.z);

            // Sit cargo neatly on top of the cart's wooden plank bed.
            cargoDeckY = Mathf.Clamp(scaled.size.y * 0.56f, 0.36f, 0.62f);
            cargoCenterZ = 0.08f;
        }
        else
        {
            // Procedural fallback cart when no custom prefab is assigned.
            AddPart(_cartRoot.transform, "CartBed", PrimitiveType.Cube, new Vector3(0f, 0.36f, 0.12f), Vector3.zero, new Vector3(0.76f, 0.08f, 0.96f), woodMat);
            AddPart(_cartRoot.transform, "SideLeft", PrimitiveType.Cube, new Vector3(-0.36f, 0.56f, 0.12f), Vector3.zero, new Vector3(0.06f, 0.34f, 0.96f), woodMat);
            AddPart(_cartRoot.transform, "SideRight", PrimitiveType.Cube, new Vector3( 0.36f, 0.56f, 0.12f), Vector3.zero, new Vector3(0.06f, 0.34f, 0.96f), woodMat);
            AddPart(_cartRoot.transform, "SideFront", PrimitiveType.Cube, new Vector3(0f, 0.56f, 0.58f), Vector3.zero, new Vector3(0.76f, 0.34f, 0.06f), woodMat);
            AddPart(_cartRoot.transform, "SideBack", PrimitiveType.Cube, new Vector3(0f, 0.52f, -0.34f), Vector3.zero, new Vector3(0.76f, 0.26f, 0.06f), woodMat);

            AddPart(_cartRoot.transform, "HandleL", PrimitiveType.Cube, new Vector3(-0.30f, 0.52f, -0.58f), new Vector3(-16f, 0f, 0f), new Vector3(0.065f, 0.065f, 0.68f), woodMat);
            AddPart(_cartRoot.transform, "HandleR", PrimitiveType.Cube, new Vector3( 0.30f, 0.52f, -0.58f), new Vector3(-16f, 0f, 0f), new Vector3(0.065f, 0.065f, 0.68f), woodMat);

            AddPart(_cartRoot.transform, "Axle", PrimitiveType.Cylinder, new Vector3(0f, 0.28f, 0.16f), new Vector3(0f, 0f, 90f), new Vector3(0.06f, 0.48f, 0.06f), ironMat);
            _wheelLeft = BuildWheel(_cartRoot.transform, "WheelLeft", new Vector3(-0.44f, 0.28f, 0.16f), woodMat, ironMat);
            _wheelRight = BuildWheel(_cartRoot.transform, "WheelRight", new Vector3( 0.44f, 0.28f, 0.16f), woodMat, ironMat);
        }

        // Cargo pile resting on the cart bed (visible when carrying items).
        _cargoGroup = new GameObject("CargoPile");
        _cargoGroup.transform.SetParent(_cartRoot.transform, false);
        AddPart(_cargoGroup.transform, "Cargo_1", PrimitiveType.Cube, new Vector3(-0.14f, cargoDeckY,          cargoCenterZ + 0.04f), new Vector3(0f, 12f, 0f), new Vector3(0.32f, 0.22f, 0.42f), _cargoWoodMat);
        AddPart(_cargoGroup.transform, "Cargo_2", PrimitiveType.Cube, new Vector3( 0.16f, cargoDeckY,          cargoCenterZ - 0.04f), new Vector3(0f, -8f, 0f), new Vector3(0.30f, 0.22f, 0.44f), _cargoWoodMat);
        AddPart(_cargoGroup.transform, "Cargo_3", PrimitiveType.Cube, new Vector3( 0.00f, cargoDeckY + 0.18f,  cargoCenterZ),         new Vector3(4f, 22f, 0f), new Vector3(0.40f, 0.20f, 0.40f), _cargoWoodMat);
        _cargoRenderers = _cargoGroup.GetComponentsInChildren<Renderer>(true);
        _cargoGroup.SetActive(false);
    }

    private float ComputeVillagerBootLocalY()
    {
        // Prefer the SelectionRing's local Y (which sits flush on the ground at the villager's boots),
        // falling back to CapsuleCollider bottom (-1.0f).
        Transform ring = transform.Find("SelectionRing");
        if (ring != null)
        {
            return ring.localPosition.y;
        }

        CapsuleCollider cap = GetComponent<CapsuleCollider>();
        if (cap != null)
        {
            return cap.center.y - cap.height * 0.5f;
        }

        return -1.0f;
    }

    private static Bounds ComputeLocalBounds(Transform space, GameObject target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        bool hasAny = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.one);
        for (int i = 0; i < renderers.Length; i++)
        {
            Bounds wb = renderers[i].bounds;
            for (int cx = 0; cx < 2; cx++)
                for (int cy = 0; cy < 2; cy++)
                    for (int cz = 0; cz < 2; cz++)
                    {
                        Vector3 pt = space.InverseTransformPoint(new Vector3(
                            cx == 0 ? wb.min.x : wb.max.x,
                            cy == 0 ? wb.min.y : wb.max.y,
                            cz == 0 ? wb.min.z : wb.max.z));
                        if (!hasAny) { result = new Bounds(pt, Vector3.zero); hasAny = true; }
                        else result.Encapsulate(pt);
                    }
        }
        return result;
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
            case ResourceType.Planks: return _cargoPlanksMat;
            case ResourceType.Stone: return _cargoStoneMat;
            case ResourceType.CutStone: return _cargoCutStoneMat;
            case ResourceType.Iron: return _cargoIronMat;
            case ResourceType.IronIngot: return _cargoIngotMat;
            case ResourceType.Food: return _cargoFoodMat;
            case ResourceType.Gold: return _cargoGoldMat;
            case ResourceType.Sword:
            case ResourceType.Bow:
            case ResourceType.Spear:
            case ResourceType.Crossbow: return _cargoWeaponMat;
            default: return _cargoWoodMat;
        }
    }

    private static void EnsureFallbackMaterials()
    {
        if (_fallbackWoodMat == null) _fallbackWoodMat = MakeMat(new Color(0.46f, 0.30f, 0.16f), 0.10f, 0.0f);
        if (_fallbackIronMat == null) _fallbackIronMat = MakeMat(new Color(0.24f, 0.25f, 0.28f), 0.50f, 0.78f);
        if (_cargoWoodMat == null) _cargoWoodMat = MakeMat(new Color(0.56f, 0.38f, 0.20f), 0.10f, 0.0f);
        if (_cargoPlanksMat == null) _cargoPlanksMat = MakeMat(new Color(0.80f, 0.62f, 0.36f), 0.16f, 0.0f);
        if (_cargoStoneMat == null) _cargoStoneMat = MakeMat(new Color(0.58f, 0.58f, 0.56f), 0.12f, 0.0f);
        if (_cargoCutStoneMat == null) _cargoCutStoneMat = MakeMat(new Color(0.76f, 0.76f, 0.74f), 0.18f, 0.0f);
        if (_cargoIronMat == null) _cargoIronMat = MakeMat(new Color(0.36f, 0.42f, 0.48f), 0.45f, 0.65f);
        if (_cargoIngotMat == null) _cargoIngotMat = MakeMat(new Color(0.68f, 0.74f, 0.82f), 0.72f, 0.88f);
        if (_cargoFoodMat == null) _cargoFoodMat = MakeMat(new Color(0.84f, 0.69f, 0.26f), 0.12f, 0.0f);
        if (_cargoGoldMat == null) _cargoGoldMat = MakeMat(new Color(0.95f, 0.78f, 0.20f), 0.78f, 0.90f);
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
