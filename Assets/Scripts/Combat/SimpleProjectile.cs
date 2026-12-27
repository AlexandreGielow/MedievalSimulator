using UnityEngine;

/// <summary>
/// Lightweight arcing projectile (arrow) fired by trained Archers and Watchtowers.
/// Flies smoothly toward the target and applies damage on impact.
/// </summary>
public class SimpleProjectile : MonoBehaviour
{
    private Health _targetHealth;
    private Vector3 _lastTargetPos;
    private GameObject _attacker;
    private int _damage;
    private int _armorPenetration;
    private float _speed = 24f;
    private float _arcHeight = 1.2f;
    private Vector3 _startPos;
    private float _travelDuration;
    private float _elapsed;
    private bool _launched;

    public static SimpleProjectile SpawnArrow(Vector3 origin, Health target, int damage, GameObject attacker, float speed = 24f, int armorPenetration = 0, bool isBolt = false)
    {
        if (target == null)
        {
            return null;
        }

        GameObject go = new GameObject(isBolt ? "CrossbowBoltProjectile" : "ArrowProjectile");
        go.transform.position = origin;

        // Lightweight wooden arrow shaft or steel crossbow bolt visual (no collider).
        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shaft.name = "Shaft";
        shaft.transform.SetParent(go.transform, false);
        shaft.transform.localScale = isBolt
            ? new Vector3(0.06f, 0.06f, 0.46f)
            : new Vector3(0.05f, 0.05f, 0.65f);
        Destroy(shaft.GetComponent<Collider>());

        Renderer r = shaft.GetComponent<Renderer>();
        if (r != null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(lit);
            if (isBolt)
            {
                mat.SetColor("_BaseColor", new Color(0.76f, 0.80f, 0.86f, 1f));
                mat.SetFloat("_Metallic", 0.85f);
                mat.SetFloat("_Smoothness", 0.65f);
            }
            else
            {
                mat.SetColor("_BaseColor", new Color(0.55f, 0.36f, 0.16f, 1f));
            }
            r.sharedMaterial = mat;
        }

        SimpleProjectile proj = go.AddComponent<SimpleProjectile>();
        proj.Launch(origin, target, damage, attacker, isBolt ? Mathf.Max(32f, speed) : speed, armorPenetration, isBolt);
        return proj;
    }

    private void Launch(Vector3 origin, Health target, int damage, GameObject attacker, float speed, int armorPenetration, bool isBolt)
    {
        _startPos = origin;
        _targetHealth = target;
        _lastTargetPos = target.transform.position + Vector3.up * 0.4f;
        _damage = damage;
        _armorPenetration = Mathf.Max(0, armorPenetration);
        _attacker = attacker;
        _speed = Mathf.Max(6f, speed);

        float dist = Vector3.Distance(_startPos, _lastTargetPos);
        _travelDuration = Mathf.Clamp(dist / _speed, 0.10f, 1.5f);
        _arcHeight = isBolt
            ? Mathf.Clamp(dist * 0.055f, 0.18f, 1.2f)
            : Mathf.Clamp(dist * 0.11f, 0.35f, 2.4f);
        _elapsed = 0f;
        _launched = true;
    }

    private void Update()
    {
        if (!_launched)
        {
            Destroy(gameObject);
            return;
        }

        if (_targetHealth != null && _targetHealth.IsAlive)
        {
            _lastTargetPos = _targetHealth.transform.position + Vector3.up * 0.4f;
        }

        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _travelDuration);

        Vector3 linear = Vector3.Lerp(_startPos, _lastTargetPos, t);
        float arc = 4f * _arcHeight * t * (1f - t);
        Vector3 nextPos = new Vector3(linear.x, linear.y + arc, linear.z);

        Vector3 dir = nextPos - transform.position;
        if (dir.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        transform.position = nextPos;

        if (t >= 1f)
        {
            if (_targetHealth != null && _targetHealth.IsAlive)
            {
                _targetHealth.TakeDamage(_damage, _attacker, _armorPenetration);
            }

            Destroy(gameObject);
        }
    }
}
