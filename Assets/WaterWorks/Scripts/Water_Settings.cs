using UnityEngine;

[ExecuteAlways]
public class Water_Settings : MonoBehaviour
{
    private Material _waterVolume;
    private Material _waterMaterial;

    private void Update()
    {
        if (_waterVolume == null)
        {
            _waterVolume = Resources.Load<Material>("Water_Volume");
        }

        if (_waterMaterial == null)
        {
            MeshRenderer mr = GetComponent<MeshRenderer>();
            if (mr != null) _waterMaterial = mr.sharedMaterial;
        }

        if (_waterVolume == null || _waterMaterial == null) return;

        float disp = _waterMaterial.HasProperty("_Displacement_Amount")
            ? _waterMaterial.GetFloat("_Displacement_Amount")
            : 0f;
        Vector4 bounds = _waterVolume.HasProperty("bounds")
            ? _waterVolume.GetVector("bounds")
            : new Vector4(5f, 5f, 5f, 0f);

        _waterVolume.SetVector("pos", new Vector4(0f, (bounds.y / -2f) + transform.position.y + (disp / 3f), 0f, 0f));
    }
}
