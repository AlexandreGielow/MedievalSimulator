using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Lightweight procedural humanoid rig animator for SopaDopa Rigify characters (DEF-* bones).
/// Smoothly lowers arms out of T/A-pose into a relaxed idle stance, animates walk cycles
/// proportional to NavMeshAgent velocity, and swings upper body/arms during work or combat.
/// Uses root-relative world-axis projection so it works cleanly regardless of FBX bone orientation.
/// </summary>
public class VillagerProceduralRig : MonoBehaviour
{
    private struct BoneData
    {
        public Transform bone;
        public Quaternion bindLocalRot;
        public Vector3 swingAxisInParent;   // Root Right axis (forward/back swing)
        public Vector3 lateralAxisInParent; // Root Forward axis (arm raise/lower)
        public Vector3 twistAxisInParent;   // Root Up axis (torso yaw twist)
        public bool isValid;
    }

    [Header("References")]
    public Transform characterVisualRoot;

    [Header("Pose & Motion Tuning")]
    [SerializeField] private float armRelaxDropDegrees = 26f;
    [SerializeField] private float elbowIdleBendDegrees = 12f;
    [SerializeField] private float walkCycleFrequency = 2.6f;
    [SerializeField] private float maxLegSwingDegrees = 32f;
    [SerializeField] private float maxKneeBendDegrees = 38f;
    [SerializeField] private float maxArmSwingDegrees = 24f;
    [SerializeField] private float workSwingSpeed = 9.5f;
    [SerializeField] private float walkBobAmplitude = 0.045f;

    private NavMeshAgent _agent;
    private RTSVillager _villager;
    private VillagerToolController _tools;

    private BoneData _spineMid;
    private BoneData _spineUpper;
    private BoneData _thighL;
    private BoneData _thighR;
    private BoneData _shinL;
    private BoneData _shinR;
    private BoneData _upperArmL;
    private BoneData _upperArmR;
    private BoneData _forearmL;
    private BoneData _forearmR;
    private Transform _handR;
    private Transform _toolAnchor;

    private Vector3 _visualBaseLocalPos;
    private float _walkPhase;
    private float _workPhase;
    private float _idlePhase;
    private float _smoothedSpeedRatio;
    private bool _initialized;

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _villager = GetComponent<RTSVillager>();
        _tools = GetComponent<VillagerToolController>();
        _idlePhase = Mathf.Abs(name.GetHashCode() * 0.137f) % (Mathf.PI * 2f);
        InitializeRig();
    }

    private void LateUpdate()
    {
        if (!_initialized)
        {
            InitializeRig();
            if (!_initialized) return;
        }

        float dt = Time.deltaTime;
        _idlePhase += dt * 1.8f;

        float speed = (_agent != null && _agent.enabled) ? _agent.velocity.magnitude : 0f;
        float refSpeed = (_agent != null && _agent.speed > 0.1f) ? _agent.speed : 3.2f;
        float targetRatio = Mathf.Clamp01(speed / refSpeed);
        _smoothedSpeedRatio = Mathf.Lerp(_smoothedSpeedRatio, targetRatio, Mathf.Clamp01(dt * 12f));

        if (_smoothedSpeedRatio > 0.04f)
        {
            _walkPhase += dt * walkCycleFrequency * (0.45f + _smoothedSpeedRatio * 1.25f) * Mathf.PI * 2f;
        }

        bool isWorkingSwing = _tools != null && _tools.IsSwinging;
        bool isBowAim = isWorkingSwing && (_tools.CurrentTool == ToolType.Bow || _tools.CurrentTool == ToolType.Crossbow);
        bool isMounted = _villager != null && _villager.IsMounted;
        bool isMustered = _villager != null && _villager.IsMustered;
        bool isCarrying = !isMustered && _villager != null && _villager.villagerInventory != null && _villager.villagerInventory.TotalItems > 0;

        if (isWorkingSwing)
        {
            _workPhase += dt * workSwingSpeed;
        }
        else
        {
            _workPhase = 0f;
        }

        // Walk stride waveforms.
        float stride = Mathf.Sin(_walkPhase) * _smoothedSpeedRatio;
        float liftL = Mathf.Max(0f, Mathf.Cos(_walkPhase)) * _smoothedSpeedRatio;
        float liftR = Mathf.Max(0f, -Mathf.Cos(_walkPhase)) * _smoothedSpeedRatio;

        // Legs: seated riding stance when mounted, or counter-swinging walk stride on foot.
        if (isMounted)
        {
            ApplyRotation(_thighL, -58f,  12f, 0f);
            ApplyRotation(_thighR, -58f, -12f, 0f);
            ApplyRotation(_shinL,   64f,   0f, 0f);
            ApplyRotation(_shinR,   64f,   0f, 0f);
        }
        else
        {
            ApplyRotation(_thighL, -stride * maxLegSwingDegrees, 0f, 0f);
            ApplyRotation(_thighR,  stride * maxLegSwingDegrees, 0f, 0f);
            ApplyRotation(_shinL,  liftL * maxKneeBendDegrees, 0f, 0f);
            ApplyRotation(_shinR,  liftR * maxKneeBendDegrees, 0f, 0f);
        }

        // Torso subtle breathing, walk counter-twist, and work swing lean.
        float breathPitch = Mathf.Sin(_idlePhase) * 1.6f;
        float torsoTwist = stride * 6.5f;
        float torsoPitch = breathPitch + _smoothedSpeedRatio * 5.0f;

        // Default relaxed arms lowered from T-pose + natural walk counter-swing.
        float armSwingL = stride * maxArmSwingDegrees;
        float armSwingR = -stride * maxArmSwingDegrees;
        float armDropL = armRelaxDropDegrees;
        float armDropR = -armRelaxDropDegrees;
        float elbowL = -elbowIdleBendDegrees - Mathf.Max(0f, -stride) * 14f;
        float elbowR = -elbowIdleBendDegrees - Mathf.Max(0f, stride) * 14f;

        if (isCarrying && !isWorkingSwing)
        {
            // Raise both arms forward to hold carried log / ore crate in front of chest.
            armSwingL = -44f + stride * 6f;
            armSwingR = -44f - stride * 6f;
            armDropL = armRelaxDropDegrees * 0.72f;
            armDropR = -armRelaxDropDegrees * 0.72f;
            elbowL = -42f;
            elbowR = -42f;
        }
        else if (isBowAim)
        {
            // Raise left arm to hold bow out and draw right arm back gently.
            float draw = Mathf.Sin(_workPhase * 0.45f) * 0.5f + 0.5f;
            torsoTwist = -22f;
            armSwingL = -78f;
            armDropL = 8f;
            elbowL = -10f;
            armSwingR = -68f;
            armDropR = -16f;
            elbowR = -55f - draw * 28f;
        }
        else if (isWorkingSwing)
        {
            // Chopping / mining / sword strike swing with right arm & torso follow-through.
            float swing = Mathf.Sin(_workPhase);
            torsoPitch += 8f + swing * 9f;
            torsoTwist += swing * 12f;
            armSwingR = -52f + swing * 54f;
            armDropR = -armRelaxDropDegrees * 0.65f;
            elbowR = -34f + swing * 18f;
            armSwingL = -22f - swing * 12f;
            elbowL = -26f;
        }

        ApplyRotation(_spineMid, torsoPitch * 0.5f, 0f, torsoTwist * 0.5f);
        ApplyRotation(_spineUpper, torsoPitch * 0.5f, 0f, torsoTwist * 0.5f);

        ApplyRotation(_upperArmL, armSwingL, armDropL, 0f);
        ApplyRotation(_upperArmR, armSwingR, armDropR, 0f);
        ApplyRotation(_forearmL, elbowL, 0f, 0f);
        ApplyRotation(_forearmR, elbowR, 0f, 0f);

        // Gentle vertical walking/gallop bob on CharacterVisual root (+ saddle height when mounted).
        if (characterVisualRoot != null)
        {
            float saddleOffset = isMounted ? 0.72f : 0f;
            float bob = Mathf.Abs(Mathf.Sin(_walkPhase)) * (isMounted ? walkBobAmplitude * 1.45f : walkBobAmplitude) * _smoothedSpeedRatio;
            characterVisualRoot.localPosition = new Vector3(
                _visualBaseLocalPos.x,
                _visualBaseLocalPos.y + saddleOffset + bob,
                _visualBaseLocalPos.z
            );
        }

        // Keep root-parented ToolAnchor (1x scale) tracking the animated right hand bone smoothly.
        if (_toolAnchor != null && _handR != null && _toolAnchor.parent == transform)
        {
            _toolAnchor.position = _handR.position + transform.forward * 0.08f + Vector3.up * 0.04f;
        }
    }

    public void InitializeRig()
    {
        if (characterVisualRoot == null)
        {
            characterVisualRoot = transform.Find("CharacterVisual");
        }

        if (characterVisualRoot == null)
        {
            return;
        }

        _visualBaseLocalPos = characterVisualRoot.localPosition;

        _spineMid = BindBone("DEF-spine.001");
        _spineUpper = BindBone("DEF-spine.002");
        if (!_spineUpper.isValid) _spineUpper = BindBone("DEF-spine.003");

        _thighL = BindBone("DEF-thigh.L");
        _thighR = BindBone("DEF-thigh.R");
        _shinL = BindBone("DEF-shin.L");
        _shinR = BindBone("DEF-shin.R");

        _upperArmL = BindBone("DEF-upper_arm.L");
        _upperArmR = BindBone("DEF-upper_arm.R");
        _forearmL = BindBone("DEF-forearm.L");
        _forearmR = BindBone("DEF-forearm.R");
        _handR = FindDeepChild(characterVisualRoot, "DEF-hand.R");
        _toolAnchor = _tools != null && _tools.toolAnchor != null ? _tools.toolAnchor : transform.Find("ToolAnchor");

        _initialized = _thighL.isValid || _upperArmR.isValid;
    }

    private BoneData BindBone(string boneName)
    {
        Transform found = FindDeepChild(characterVisualRoot, boneName);
        if (found == null || found.parent == null)
        {
            return default;
        }

        Transform p = found.parent;
        return new BoneData
        {
            bone = found,
            bindLocalRot = found.localRotation,
            swingAxisInParent = p.InverseTransformDirection(transform.right).normalized,
            lateralAxisInParent = p.InverseTransformDirection(transform.forward).normalized,
            twistAxisInParent = p.InverseTransformDirection(transform.up).normalized,
            isValid = true
        };
    }

    private static void ApplyRotation(BoneData bd, float swingDeg, float lateralDeg, float twistDeg)
    {
        if (!bd.isValid || bd.bone == null)
        {
            return;
        }

        Quaternion delta = Quaternion.identity;
        if (!Mathf.Approximately(twistDeg, 0f))
            delta = Quaternion.AngleAxis(twistDeg, bd.twistAxisInParent) * delta;
        if (!Mathf.Approximately(swingDeg, 0f))
            delta = Quaternion.AngleAxis(swingDeg, bd.swingAxisInParent) * delta;
        if (!Mathf.Approximately(lateralDeg, 0f))
            delta = Quaternion.AngleAxis(lateralDeg, bd.lateralAxisInParent) * delta;

        bd.bone.localRotation = delta * bd.bindLocalRot;
    }

    public static Transform FindDeepChild(Transform parent, string targetName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == targetName) return child;
            Transform nested = FindDeepChild(child, targetName);
            if (nested != null) return nested;
        }
        return null;
    }
}
