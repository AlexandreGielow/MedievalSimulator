using System;
using UnityEngine;

/// <summary>
/// Animates a small school of lightweight low-poly fish meshes moving along smooth
/// looping ellipses / gentle figure-eights beneath the pond water surface.
/// </summary>
public class SwimmingFishSchool : MonoBehaviour
{
    [Serializable]
    public struct FishOrbit
    {
        public Transform fishTransform;
        public float radiusX;
        public float radiusZ;
        public float speed;
        public float phase;
        public float depthBelowSurface;
        public float figureEightAmp;
        public float wiggleSpeed;
        public float wiggleAngle;
    }

    [Header("School Orbits")]
    public FishOrbit[] fishOrbits = new FishOrbit[0];

    private void Update()
    {
        if (fishOrbits == null || fishOrbits.Length == 0)
        {
            return;
        }

        TimeManager tm = TimeManager.Instance;
        if (tm != null && tm.IsPaused)
        {
            return;
        }

        float t = Time.time;
        float surfaceY = TerrainUtility.WaterSurfaceY;

        for (int i = 0; i < fishOrbits.Length; i++)
        {
            FishOrbit f = fishOrbits[i];
            if (f.fishTransform == null) continue;

            float angle = t * f.speed + f.phase;
            float nextAngle = angle + 0.08f * Mathf.Sign(f.speed == 0f ? 1f : f.speed);

            Vector3 localPos = EvaluateOrbit(angle, f);
            Vector3 nextLocal = EvaluateOrbit(nextAngle, f);

            Vector3 worldPos = transform.TransformPoint(localPos);
            worldPos.y = surfaceY - Mathf.Max(0.18f, f.depthBelowSurface) + Mathf.Sin(t * 1.4f + f.phase) * 0.04f;
            f.fishTransform.position = worldPos;

            Vector3 dir = transform.TransformPoint(nextLocal) - transform.TransformPoint(localPos);
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.00001f)
            {
                Quaternion lookRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                float wiggle = Mathf.Sin(t * f.wiggleSpeed + f.phase * 2.1f) * f.wiggleAngle;
                f.fishTransform.rotation = lookRot * Quaternion.Euler(0f, wiggle, 0f);
            }
        }
    }

    private static Vector3 EvaluateOrbit(float angle, FishOrbit f)
    {
        float x = Mathf.Cos(angle) * f.radiusX;
        float z = Mathf.Sin(angle) * f.radiusZ + Mathf.Sin(angle * 2f) * f.figureEightAmp;
        return new Vector3(x, 0f, z);
    }
}
