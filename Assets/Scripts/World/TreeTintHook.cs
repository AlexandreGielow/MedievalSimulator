using UnityEngine;

/// <summary>
/// Lightweight GPU-instancing-friendly foliage tint variation hook.
/// Applies a subtle per-tree _BaseColor multiplier via MaterialPropertyBlock
/// without cloning materials, giving forests natural canopy color variation.
/// </summary>
[ExecuteAlways]
public class TreeTintHook : MonoBehaviour
{
    public Color tintMultiplier = Color.white;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private MaterialPropertyBlock _mpb;

    private void OnEnable()
    {
        ApplyTint();
    }

    private void OnValidate()
    {
        ApplyTint();
    }

    public void ApplyTint()
    {
        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;

            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) continue;

            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;

                // Tint foliage/leaf materials subtly while keeping bark natural.
                string matName = mat.name.ToLowerInvariant();
                bool isBark = matName.Contains("bark") || matName.Contains("trunk") || matName.Contains("wood");
                Color baseCol = mat.HasProperty(BaseColorId)
                    ? mat.GetColor(BaseColorId)
                    : (mat.HasProperty(ColorId) ? mat.GetColor(ColorId) : Color.white);

                Color applied = isBark ? baseCol : baseCol * tintMultiplier;

                r.GetPropertyBlock(_mpb, m);
                if (mat.HasProperty(BaseColorId)) _mpb.SetColor(BaseColorId, applied);
                if (mat.HasProperty(ColorId)) _mpb.SetColor(ColorId, applied);
                r.SetPropertyBlock(_mpb, m);
            }
        }
    }
}
