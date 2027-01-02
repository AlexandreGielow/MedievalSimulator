using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Dynamically swaps a villager's active 3D character mesh inside CharacterVisual based on role & MilitiaTier:
/// - Civilian (None): deterministically picks 1 of 3 Villager variants (Armorer / Royal Man / Warrior tunic).
/// - Bowman / Crossbowman (Archer / Crossbowman): swaps to the Medieval Wanderer Bowman model.
/// - Swordsman / Spearman (Warrior): swaps to Tier I Guard, Tier II Knight, or Tier III Knight in Armor!
/// Also drives skeletal Mixamo Humanoid Walk Animators synced to NavMeshAgent velocity when present.
/// </summary>
public class UnitRoleVisualSwitcher : MonoBehaviour
{
    [Header("Civilian Variants (3)")]
    public GameObject[] civilianVariants;

    [Header("Ranged Militia (Bowman / Crossbowman)")]
    public GameObject bowmanVisual;

    [Header("Melee Warrior Tiers (Lv.1 Guard, Lv.2 Knight, Lv.3 Knight)")]
    public GameObject[] warriorTierVisuals;

    private RTSVillager _villager;
    private NavMeshAgent _agent;
    private Animator _activeAnimator;
    private Transform _activeRoleTransform;
    private Vector3 _activeRoleBaseLocalPos;
    private Quaternion _activeRoleBaseLocalRot;
    private float _walkCyclePhase;
    private float _animSpeedVariance = 1f;
    private float _animStartOffset;
    private int _civilianVariantIndex = -1;
    private int _lastVisualKey = int.MinValue;
    private float _nextPollTime;
    private Vector3 _lastWorldPos;
    private static readonly int HashSpeed = Animator.StringToHash("Speed");
    private static readonly int HashIsDead = Animator.StringToHash("IsDead");
    private static readonly int HashSwordSlash = Animator.StringToHash("SwordSlash");
    private static readonly int HashArcheryShot = Animator.StringToHash("ArcheryShot");
    private static readonly int HashAttack = Animator.StringToHash("Attack");
    private static readonly int HashAttackArchery = Animator.StringToHash("Attack_Archery");
    private static readonly int HashHitReact = Animator.StringToHash("HitReact");
    private static readonly int HashDie = Animator.StringToHash("Die");

    public bool HasActiveSkeletalAnimator =>
        _activeAnimator != null &&
        _activeAnimator.isActiveAndEnabled &&
        _activeAnimator.runtimeAnimatorController != null;

    private void Awake()
    {
        _villager = GetComponent<RTSVillager>();
        _agent = GetComponent<NavMeshAgent>();
        _lastWorldPos = transform.position;
        _animSpeedVariance = Random.Range(0.95f, 1.05f);
        _animStartOffset = Random.value;
        ResolveCivilianVariantIndex();
        RefreshActiveVisual(force: true);
    }

    private void OnEnable()
    {
        if (_villager == null) _villager = GetComponent<RTSVillager>();
        if (_agent == null) _agent = GetComponent<NavMeshAgent>();
        _lastWorldPos = transform.position;
        ResolveCivilianVariantIndex();
        RefreshActiveVisual(force: true);
    }

    private void Update()
    {
        if (Time.time >= _nextPollTime)
        {
            _nextPollTime = Time.time + 0.35f;
            RefreshActiveVisual(force: false);
        }

        UpdateActiveAnimator();
    }

    private void UpdateActiveAnimator()
    {
        float speed = 0f;
        if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
        {
            speed = _agent.velocity.magnitude;
        }
        else if (Time.deltaTime > 0.0001f)
        {
            Vector3 delta = transform.position - _lastWorldPos;
            delta.y = 0f;
            speed = delta.magnitude / Time.deltaTime;
        }
        _lastWorldPos = transform.position;

        TimeManager tm = TimeManager.Instance;
        bool isPaused = tm != null && tm.IsPaused;
        bool isMounted = _villager != null && _villager.IsMounted;

        // Drive 3D WarHorseMount Animator (Idle -> Walk -> Sprint) and seat the rider cleanly on the saddle!
        if (_activeRoleTransform != null)
        {
            if (isMounted)
            {
                _activeRoleTransform.localPosition = _activeRoleBaseLocalPos + new Vector3(0f, 0.72f, -0.06f);
                _activeRoleTransform.localRotation = _activeRoleBaseLocalRot;
            }
            else if (_activeAnimator != null && _activeAnimator.isActiveAndEnabled)
            {
                _activeRoleTransform.localPosition = _activeRoleBaseLocalPos;
                _activeRoleTransform.localRotation = _activeRoleBaseLocalRot;
            }
        }

        if (isMounted && _villager.HorseAnimator != null && _villager.HorseAnimator.isActiveAndEnabled)
        {
            Animator hAnim = _villager.HorseAnimator;
            hAnim.applyRootMotion = false;
            if (isPaused)
            {
                hAnim.speed = 0f;
            }
            else
            {
                hAnim.SetFloat(HashSpeed, speed);
                hAnim.speed = speed > 0.12f
                    ? Mathf.Clamp(speed / 3.2f, 0.75f, 1.65f) * _animSpeedVariance
                    : _animSpeedVariance;
            }
        }

        // 1. Skeletal Mixamo Humanoid Animator (Idle, Walk, Run, Death, SwordSlash, ArcheryShot)
        if (_activeAnimator != null && _activeAnimator.isActiveAndEnabled)
        {
            _activeAnimator.applyRootMotion = false;
            if (isPaused)
            {
                _activeAnimator.speed = 0f;
                return;
            }

            bool isDead = _villager != null && !_villager.IsAlive;
            _activeAnimator.SetBool(HashIsDead, isDead);
            if (isDead)
            {
                _activeAnimator.speed = 1f;
                return;
            }

            // While mounted, keep the rider's own locomotion at Idle so they don't run in mid-air on the saddle.
            float riderSpeed = isMounted ? 0f : speed;
            _activeAnimator.SetFloat(HashSpeed, riderSpeed);
            if (riderSpeed > 0.12f)
            {
                float animSpeed = riderSpeed > 3.2f
                    ? Mathf.Clamp(riderSpeed / 3.8f, 0.85f, 1.85f)
                    : Mathf.Clamp(riderSpeed / 2.2f, 0.65f, 1.65f);
                _activeAnimator.speed = animSpeed * _animSpeedVariance;
            }
            else
            {
                // Play natural Stand/Idle breathing animation with slight per-unit speed variance.
                _activeAnimator.speed = _animSpeedVariance;
            }
            return;
        }

        // 2. Procedural walk stride / lean / bob fallback for unrigged static models
        if (_activeRoleTransform == null) return;
        if (isPaused || isMounted) return;

        if (speed > 0.12f)
        {
            float strideFreq = Mathf.Clamp(speed * 3.4f, 4.5f, 12f);
            _walkCyclePhase += Time.deltaTime * strideFreq;

            float stepBob = Mathf.Abs(Mathf.Sin(_walkCyclePhase)) * 0.055f;
            float sideRoll = Mathf.Sin(_walkCyclePhase) * 4.5f;
            float forwardLean = Mathf.Clamp(speed * 2.2f, 3f, 8.5f);

            _activeRoleTransform.localPosition = _activeRoleBaseLocalPos + new Vector3(0f, stepBob, 0f);
            _activeRoleTransform.localRotation = _activeRoleBaseLocalRot * Quaternion.Euler(forwardLean, 0f, sideRoll);
        }
        else
        {
            // Subtle idle breathing settle back to grounded stance
            _activeRoleTransform.localPosition = Vector3.Lerp(_activeRoleTransform.localPosition, _activeRoleBaseLocalPos, Time.deltaTime * 10f);
            _activeRoleTransform.localRotation = Quaternion.Slerp(_activeRoleTransform.localRotation, _activeRoleBaseLocalRot, Time.deltaTime * 10f);
        }
    }

    public void TriggerAttackAnimation(bool isRanged)
    {
        if (_activeAnimator == null || !_activeAnimator.isActiveAndEnabled) return;
        if (_villager != null && !_villager.IsAlive) return;
        _activeAnimator.speed = 1f;
        _activeAnimator.SetTrigger(isRanged ? HashArcheryShot : HashSwordSlash);
    }

    public void RefreshActiveVisual(bool force = false)
    {
        if (_villager == null) _villager = GetComponent<RTSVillager>();

        int visualKey = ComputeTargetVisualKey(out GameObject targetGo);
        if (!force && visualKey == _lastVisualKey) return;
        _lastVisualKey = visualKey;

        // Restore previous role transform before switching away
        if (_activeRoleTransform != null)
        {
            _activeRoleTransform.localPosition = _activeRoleBaseLocalPos;
            _activeRoleTransform.localRotation = _activeRoleBaseLocalRot;
        }

        SetGroupActive(civilianVariants, targetGo);
        if (bowmanVisual != null)
        {
            bool active = bowmanVisual == targetGo;
            if (bowmanVisual.activeSelf != active) bowmanVisual.SetActive(active);
        }
        SetGroupActive(warriorTierVisuals, targetGo);

        _activeRoleTransform = targetGo != null ? targetGo.transform : null;
        if (_activeRoleTransform != null)
        {
            _activeRoleBaseLocalPos = _activeRoleTransform.localPosition;
            _activeRoleBaseLocalRot = _activeRoleTransform.localRotation;
        }

        _activeAnimator = targetGo != null ? targetGo.GetComponentInChildren<Animator>(true) : null;
        if (_activeAnimator != null)
        {
            _activeAnimator.applyRootMotion = false;
            if (_activeAnimator.isActiveAndEnabled && _activeAnimator.runtimeAnimatorController != null)
            {
                // Apply small random start offset so spawned groups never march in lockstep.
                AnimatorStateInfo stateInfo = _activeAnimator.GetCurrentAnimatorStateInfo(0);
                _activeAnimator.Play(stateInfo.fullPathHash, 0, _animStartOffset);
            }
        }
    }

    private int ComputeTargetVisualKey(out GameObject targetGo)
    {
        targetGo = null;

        MilitaryBranch branch = _villager != null ? _villager.CommittedBranch : MilitaryBranch.None;
        CitizenWeaponType weapon = (_villager != null && _villager.equipment != null)
            ? _villager.equipment.weaponType
            : CitizenWeaponType.None;

        bool isRanged = branch == MilitaryBranch.Archer ||
                        branch == MilitaryBranch.Crossbowman ||
                        weapon == CitizenWeaponType.Bow ||
                        weapon == CitizenWeaponType.Crossbow;

        bool isMeleeWarrior = !isRanged && (
            branch == MilitaryBranch.Swordsman ||
            branch == MilitaryBranch.Spearman ||
            weapon == CitizenWeaponType.Sword ||
            weapon == CitizenWeaponType.Spear);

        if (isRanged && bowmanVisual != null)
        {
            targetGo = bowmanVisual;
            return 100;
        }

        if (isMeleeWarrior && warriorTierVisuals != null && warriorTierVisuals.Length > 0)
        {
            int tier = (_villager != null && _villager.combatStats != null)
                ? (int)_villager.combatStats.CurrentMilitiaTier
                : 1;
            int idx = Mathf.Clamp(tier - 1, 0, warriorTierVisuals.Length - 1);
            targetGo = warriorTierVisuals[idx] != null ? warriorTierVisuals[idx] : FirstNonNull(warriorTierVisuals);
            if (targetGo != null) return 200 + idx;
        }

        // Default civilian: pick one of the 3 villager variants deterministically.
        if (civilianVariants != null && civilianVariants.Length > 0)
        {
            ResolveCivilianVariantIndex();
            int idx = Mathf.Clamp(_civilianVariantIndex, 0, civilianVariants.Length - 1);
            targetGo = civilianVariants[idx] != null ? civilianVariants[idx] : FirstNonNull(civilianVariants);
            return idx;
        }

        return -1;
    }

    private void ResolveCivilianVariantIndex()
    {
        if (_civilianVariantIndex >= 0) return;
        int count = (civilianVariants != null && civilianVariants.Length > 0) ? civilianVariants.Length : 3;
        SaveableEntity se = GetComponent<SaveableEntity>();
        string seed = (se != null && !string.IsNullOrEmpty(se.Id)) ? se.Id : (gameObject.name + "_" + transform.GetSiblingIndex());
        int hash = 17;
        for (int i = 0; i < seed.Length; i++) hash = hash * 31 + seed[i];
        _civilianVariantIndex = Mathf.Abs(hash) % count;
    }

    private static void SetGroupActive(GameObject[] group, GameObject activeTarget)
    {
        if (group == null) return;
        for (int i = 0; i < group.Length; i++)
        {
            GameObject go = group[i];
            if (go == null) continue;
            bool shouldBeActive = go == activeTarget;
            if (go.activeSelf != shouldBeActive) go.SetActive(shouldBeActive);
        }
    }

    private static GameObject FirstNonNull(GameObject[] group)
    {
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] != null) return group[i];
        }
        return null;
    }
}
