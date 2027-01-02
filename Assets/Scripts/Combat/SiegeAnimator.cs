using UnityEngine;

/// <summary>
/// Lightweight procedural recoil/fire animator for single-mesh Meshy siege engines
/// (no separate skeletal rigging required).
/// - Ballista: quick backward recoil kick + damped pitch settle.
/// - Mangonel & Trebuchet: forward frame lunge/tilt on boulder release + smooth reload ease-back.
/// - BatteringRam: wind-up pull-back followed by heavy forward ram slam + settle.
/// </summary>
public class SiegeAnimator : MonoBehaviour
{
    [Header("References")]
    public Transform visualRoot;
    public Transform firePoint;

    private SiegeEngineType _engineType;
    private Vector3 _baseLocalPos;
    private Quaternion _baseLocalRot = Quaternion.identity;
    private bool _capturedBase;

    private float _animElapsed;
    private float _animDuration;
    private bool _isPlaying;

    public Vector3 FirePointWorldPosition =>
        firePoint != null ? firePoint.position : (transform.position + Vector3.up * 1.8f + transform.forward * 1.1f);

    private void Awake()
    {
        CaptureBaseIfNeeded();
    }

    public void CaptureBaseIfNeeded()
    {
        if (_capturedBase) return;
        if (visualRoot == null)
        {
            Transform found = transform.Find("VisualModel");
            visualRoot = found != null ? found : transform;
        }
        if (visualRoot != null)
        {
            _baseLocalPos = visualRoot.localPosition;
            _baseLocalRot = visualRoot.localRotation;
            _capturedBase = true;
        }
    }

    public void TriggerFire(SiegeEngineType type, float durationOverride = -1f)
    {
        CaptureBaseIfNeeded();
        _engineType = type;
        _animElapsed = 0f;
        _animDuration = durationOverride > 0.05f
            ? durationOverride
            : (type == SiegeEngineType.Ballista ? 0.45f
               : (type == SiegeEngineType.BatteringRam ? 0.72f
                  : (type == SiegeEngineType.Trebuchet ? 1.15f : 0.85f)));
        _isPlaying = true;
    }

    private void Update()
    {
        if (!_isPlaying || visualRoot == null) return;

        _animElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_animElapsed / Mathf.Max(0.05f, _animDuration));

        Vector3 offsetPos = Vector3.zero;
        Vector3 offsetEuler = Vector3.zero;

        switch (_engineType)
        {
            case SiegeEngineType.Ballista:
            {
                // Sharp snap back on release (0 -> 0.22), then smooth spring settle (0.22 -> 1.0).
                float kick = t < 0.22f
                    ? Mathf.SmoothStep(0f, 1f, t / 0.22f)
                    : Mathf.Pow(1f - ((t - 0.22f) / 0.78f), 2f);
                offsetPos = new Vector3(0f, 0f, -0.28f * kick);
                offsetEuler = new Vector3(-4.5f * kick, 0f, 0f);
                break;
            }

            case SiegeEngineType.Mangonel:
            case SiegeEngineType.Trebuchet:
            {
                // Forward frame lunge & pitch tilt on release (0 -> 0.20), then steady ease-back over reload.
                bool isTreb = _engineType == SiegeEngineType.Trebuchet;
                float lunge = t < 0.20f
                    ? Mathf.SmoothStep(0f, 1f, t / 0.20f)
                    : Mathf.Pow(1f - ((t - 0.20f) / 0.80f), 1.6f);
                float hop = Mathf.Sin(Mathf.Clamp01(t / 0.35f) * Mathf.PI) * (isTreb ? 0.14f : 0.10f);
                offsetPos = new Vector3(0f, hop, (isTreb ? 0.30f : 0.22f) * lunge);
                offsetEuler = new Vector3((isTreb ? 8.5f : 6.5f) * lunge, 0f, 0f);
                break;
            }

            case SiegeEngineType.BatteringRam:
            default:
            {
                // Wind-up pull-back (0 -> 0.35), heavy forward ram slam (0.35 -> 0.58), impact recoil & settle (0.58 -> 1.0).
                float zOff;
                float pitch;
                if (t < 0.35f)
                {
                    float u = Mathf.SmoothStep(0f, 1f, t / 0.35f);
                    zOff = -0.45f * u;
                    pitch = -2.0f * u;
                }
                else if (t < 0.58f)
                {
                    float u = Mathf.SmoothStep(0f, 1f, (t - 0.35f) / 0.23f);
                    zOff = Mathf.Lerp(-0.45f, 0.58f, u);
                    pitch = Mathf.Lerp(-2.0f, 3.2f, u);
                }
                else
                {
                    float u = (t - 0.58f) / 0.42f;
                    float ease = 1f - Mathf.SmoothStep(0f, 1f, u);
                    zOff = 0.58f * ease;
                    pitch = 3.2f * ease;
                }
                offsetPos = new Vector3(0f, 0f, zOff);
                offsetEuler = new Vector3(pitch, 0f, 0f);
                break;
            }
        }

        visualRoot.localPosition = _baseLocalPos + offsetPos;
        visualRoot.localRotation = _baseLocalRot * Quaternion.Euler(offsetEuler);

        if (t >= 1f)
        {
            visualRoot.localPosition = _baseLocalPos;
            visualRoot.localRotation = _baseLocalRot;
            _isPlaying = false;
        }
    }
}
