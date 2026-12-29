using UnityEngine;

/// <summary>
/// Lightweight GPU-instancing-safe faction tinting component for cloth banners,
/// pennants, shields, and roof trims. Applies P1 Royal Blue vs. P2/Enemy Crimson
/// via MaterialPropertyBlock without duplicating shared materials.
/// </summary>
public class FactionTintHook : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [Header("Faction Source")]
    public bool autoResolveFromParent = true;
    public int factionId = FactionUtility.Player1FactionId;

    [Header("Target Renderers (Optional - defaults to self/children named Flag/Banner/Pennant/Trim)")]
    public Renderer[] targetRenderers;

    [Header("Tint Blending")]
    [Range(0f, 1f)] public float tintStrength = 0.88f;

    private MaterialPropertyBlock _mpb;

    private void OnEnable()
    {
        ApplyFactionTint();
    }

    private void OnValidate()
    {
        ApplyFactionTint();
    }

    public void SetFactionAndApply(int newFactionId)
    {
        factionId = newFactionId;
        autoResolveFromParent = false;
        ApplyFactionTint();
    }

    public void ApplyFactionTint()
    {
        if (autoResolveFromParent)
        {
            factionId = FactionUtility.GetFactionId(gameObject);
        }

        Color factionColor = FactionUtility.GetFactionPrimaryColor(factionId);
        Color finalColor = Color.Lerp(Color.white, factionColor, tintStrength);

        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        if (targetRenderers != null && targetRenderers.Length > 0)
        {
            for (int i = 0; i < targetRenderers.Length; i++)
            {
                ApplyToRenderer(targetRenderers[i], finalColor);
            }
            return;
        }

        // Auto-detect banner/pennant/flag/trim child renderers without touching main stone/wood walls.
        Renderer[] all = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Renderer r = all[i];
            if (r == null) continue;
            string n = r.gameObject.name.ToLowerInvariant();
            if (n.Contains("flag") || n.Contains("banner") || n.Contains("pennant") || n.Contains("cloth") || n.Contains("trim"))
            {
                ApplyToRenderer(r, finalColor);
            }
        }
    }

    private void ApplyToRenderer(Renderer r, Color c)
    {
        if (r == null) return;
        r.GetPropertyBlock(_mpb);
        _mpb.SetColor(BaseColorId, c);
        _mpb.SetColor(ColorId, c);
        r.SetPropertyBlock(_mpb);
    }
}
