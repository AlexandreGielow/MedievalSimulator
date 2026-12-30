using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Lightweight, GPU-instancing-safe Tier I / II / III battlefield visual differentiation.
/// Temporary modular stand-in until final tier armor meshes/helmets are swapped in:
/// - Tier I  [I]:   Standard appearance (no extra trim).
/// - Tier II [II]:  Faction-tinted shoulder pauldrons & subtle trim accent.
/// - Tier III [III]: Veteran golden-trimmed pauldrons, royal cape/sash accent, and a subtle
///                   floating golden Elite Crest pip above Champions / Halberdiers / Raider Captains.
/// Uses a single shared URP/Lit GPU-instanced material + MaterialPropertyBlock (zero material leaks).
/// </summary>
public class UnitTierVisualHook : MonoBehaviour
{
    private static Material _sharedTrimMat;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private GameObject _accentRoot;
    private Renderer _leftPauldronRend;
    private Renderer _rightPauldronRend;
    private Renderer _capeAccentRend;
    private Renderer _eliteCrestRend;
    private MaterialPropertyBlock _mpb;

    private int _appliedTier = -1;
    private int _appliedFaction = -1;
    private bool _appliedActive;

    public static UnitTierVisualHook Ensure(GameObject go)
    {
        if (go == null) return null;
        UnitTierVisualHook hook = go.GetComponent<UnitTierVisualHook>();
        if (hook == null) hook = go.AddComponent<UnitTierVisualHook>();
        return hook;
    }

    public void ApplyTierVisual(int tier, int factionId, bool showMilitaryTrim)
    {
        int clampedTier = Mathf.Clamp(tier, 1, 3);
        if (_appliedTier == clampedTier && _appliedFaction == factionId && _appliedActive == showMilitaryTrim)
        {
            return;
        }

        _appliedTier = clampedTier;
        _appliedFaction = factionId;
        _appliedActive = showMilitaryTrim;

        if (!showMilitaryTrim || clampedTier <= 1)
        {
            if (_accentRoot != null) _accentRoot.SetActive(false);
            return;
        }

        EnsureAccentHierarchy();
        _accentRoot.SetActive(true);

        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        Color factionCol = FactionUtility.GetFactionPrimaryColor(factionId);
        Color veteranGold = new Color(0.95f, 0.78f, 0.28f, 1f);
        Color tier2Pauldron = Color.Lerp(factionCol, new Color(0.76f, 0.78f, 0.82f, 1f), 0.35f);
        Color tier3Pauldron = Color.Lerp(veteranGold, factionCol, 0.28f);

        bool isTier3 = clampedTier >= 3;

        ApplyBlockColor(_leftPauldronRend, isTier3 ? tier3Pauldron : tier2Pauldron);
        ApplyBlockColor(_rightPauldronRend, isTier3 ? tier3Pauldron : tier2Pauldron);

        if (_capeAccentRend != null)
        {
            _capeAccentRend.gameObject.SetActive(isTier3);
            if (isTier3)
            {
                ApplyBlockColor(_capeAccentRend, Color.Lerp(factionCol, veteranGold, 0.22f));
            }
        }

        if (_eliteCrestRend != null)
        {
            _eliteCrestRend.gameObject.SetActive(isTier3);
            if (isTier3)
            {
                ApplyBlockColor(_eliteCrestRend, veteranGold);
            }
        }
    }

    private void ApplyBlockColor(Renderer r, Color c)
    {
        if (r == null) return;
        r.GetPropertyBlock(_mpb);
        _mpb.SetColor(BaseColorId, c);
        _mpb.SetColor(ColorId, c);
        r.SetPropertyBlock(_mpb);
    }

    private void EnsureAccentHierarchy()
    {
        if (_accentRoot != null) return;

        Transform existing = transform.Find("TierAccentVisuals");
        if (existing != null)
        {
            Destroy(existing.gameObject);
        }

        EnsureSharedMaterial();

        _accentRoot = new GameObject("TierAccentVisuals");
        _accentRoot.transform.SetParent(transform, false);
        _accentRoot.transform.localPosition = Vector3.zero;
        _accentRoot.transform.localRotation = Quaternion.identity;

        // Compute visual height cleanly so accents fit both 1.32m villagers and 1.38m raiders.
        float unitH = 1.34f;
        Renderer[] rends = GetComponentsInChildren<Renderer>(false);
        if (rends != null && rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++)
            {
                if (rends[i] != null && !rends[i].gameObject.name.Contains("SelectionRing"))
                {
                    b.Encapsulate(rends[i].bounds);
                }
            }
            if (b.size.y > 0.6f && b.size.y < 3.2f)
            {
                unitH = b.size.y;
            }
        }

        float shoulderY = unitH * 0.74f;
        float shoulderX = unitH * 0.16f;

        _leftPauldronRend = CreateTrimPart("LeftPauldron", PrimitiveType.Sphere,
            new Vector3(-shoulderX, shoulderY, 0f), new Vector3(0.16f, 0.12f, 0.18f), Quaternion.identity);
        _rightPauldronRend = CreateTrimPart("RightPauldron", PrimitiveType.Sphere,
            new Vector3(shoulderX, shoulderY, 0f), new Vector3(0.16f, 0.12f, 0.18f), Quaternion.identity);

        _capeAccentRend = CreateTrimPart("Tier3CapeAccent", PrimitiveType.Cube,
            new Vector3(0f, unitH * 0.48f, -0.14f), new Vector3(0.30f, unitH * 0.46f, 0.04f), Quaternion.Euler(10f, 0f, 0f));

        // Subtle golden diamond crest floating just above Tier III champions/elites.
        _eliteCrestRend = CreateTrimPart("Tier3EliteCrest", PrimitiveType.Cube,
            new Vector3(0f, unitH + 0.24f, 0f), new Vector3(0.11f, 0.11f, 0.11f), Quaternion.Euler(45f, 45f, 0f));
    }

    private Renderer CreateTrimPart(string partName, PrimitiveType type, Vector3 localPos, Vector3 localScale, Quaternion localRot)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = partName;
        go.transform.SetParent(_accentRoot.transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;

        Collider c = go.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = _sharedTrimMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
        }
        return r;
    }

    private static void EnsureSharedMaterial()
    {
        if (_sharedTrimMat != null) return;
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        _sharedTrimMat = new Material(s)
        {
            name = "M_UnitTierTrim_Shared",
            enableInstancing = true
        };
        if (_sharedTrimMat.HasProperty("_Smoothness")) _sharedTrimMat.SetFloat("_Smoothness", 0.32f);
        if (_sharedTrimMat.HasProperty("_Metallic")) _sharedTrimMat.SetFloat("_Metallic", 0.25f);
    }
}
