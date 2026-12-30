using UnityEngine;

/// <summary>
/// Shared helper for querying ground elevation, surface normals, slopes,
/// ground colliders, and river water level across the valley terrain.
/// </summary>
public static class TerrainUtility
{
    /// <summary>
    /// World Y height of the valley river water surface.
    /// </summary>
    public const float WaterSurfaceY = -0.35f;

    /// <summary>
    /// Extra vertical margin above water considered wet shoreline / unbuildable for land buildings.
    /// </summary>
    public const float ShorelineMargin = 0.18f;

    /// <summary>
    /// World-space centers and base radii of the two organic fishing ponds (one on each side of the river).
    /// </summary>
    public static readonly Vector3 PondCenter = new Vector3(-82f, 0f, -88f);
    public static readonly Vector3 EastPondCenter = new Vector3(82f, 0f, 88f);
    public const float PondRadius = 14.5f;

    /// <summary>
    /// Returns the organic, non-circular radius at polar angle (radians) for either the West (P1) or East (Enemy/P2) pond.
    /// </summary>
    public static float GetOrganicPondRadius(float angleRad, bool isEastPond)
    {
        if (!isEastPond)
        {
            // West Pond: curved woodland kidney / cove silhouette.
            return PondRadius
                 + Mathf.Cos(angleRad * 2f + 0.55f) * 3.8f
                 + Mathf.Sin(angleRad * 3f - 0.80f) * 2.4f
                 + Mathf.Cos(angleRad * 4f + 1.20f) * 1.1f;
        }
        else
        {
            // East Pond: asymmetric highland tarn with distinct coves.
            return PondRadius
                 + Mathf.Sin(angleRad * 2f - 0.45f) * 4.0f
                 + Mathf.Cos(angleRad * 3f + 1.15f) * 2.6f
                 + Mathf.Sin(angleRad * 5f + 0.30f) * 1.1f;
        }
    }

    /// <summary>
    /// Returns signed distance from the nearest organic pond shoreline (negative = inside pond water, positive = outside).
    /// </summary>
    public static float GetSignedDistanceToNearestPond(float worldX, float worldZ, out bool isEastPond)
    {
        float dxW = worldX - PondCenter.x;
        float dzW = worldZ - PondCenter.z;
        float dW = Mathf.Sqrt(dxW * dxW + dzW * dzW) - GetOrganicPondRadius(Mathf.Atan2(dzW, dxW), false);

        float dxE = worldX - EastPondCenter.x;
        float dzE = worldZ - EastPondCenter.z;
        float dE = Mathf.Sqrt(dxE * dxE + dzE * dzE) - GetOrganicPondRadius(Mathf.Atan2(dzE, dxE), true);

        if (dE < dW)
        {
            isEastPond = true;
            return dE;
        }
        isEastPond = false;
        return dW;
    }

    /// <summary>
    /// Searches around worldPos for nearby water (river or pond) and returns the horizontal
    /// unit vector pointing toward the closest underwater sample.
    /// </summary>
    public static bool TryFindNearbyWaterDirection(Vector3 worldPos, float minDist, float maxDist, out Vector3 waterDirection)
    {
        waterDirection = Vector3.forward;
        const int angleSamples = 16;
        const int distSteps = 4;

        for (int s = 0; s < distSteps; s++)
        {
            float dist = Mathf.Lerp(minDist, maxDist, distSteps > 1 ? (float)s / (distSteps - 1) : 0f);
            for (int a = 0; a < angleSamples; a++)
            {
                float rad = (Mathf.PI * 2f * a) / angleSamples;
                Vector3 dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                Vector3 probe = worldPos + dir * dist;
                if (IsUnderwater(probe, -0.04f))
                {
                    waterDirection = dir;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the X coordinate of the centered, meandering river centerline for a given world Z.
    /// </summary>
    public static float GetRiverCenterX(float worldZ)
    {
        return Mathf.Sin(worldZ * 0.028f) * 26.0f
             + Mathf.Cos(worldZ * 0.062f) * 9.5f
             + Mathf.Sin(worldZ * 0.013f) * 8.0f;
    }

    /// <summary>
    /// Definition of a shallow, crossable tributary stream feeding into the main river.
    /// </summary>
    public struct TributaryDef
    {
        public string Name;
        public Vector2 SourceXZ;
        public float ConfluenceZ;
        public float MeanderAmp;
        public float MeanderFreq;
        public float Phase;
        public float SourceHalfWidth;
        public float MouthHalfWidth;
    }

    public static readonly TributaryDef[] Tributaries = new TributaryDef[]
    {
        // West Creek: flows from NW valley highlands into the main river north of center.
        new TributaryDef
        {
            Name = "TributaryWater_WestCreek",
            SourceXZ = new Vector2(-215f, 96f),
            ConfluenceZ = 34f,
            MeanderAmp = 10.5f,
            MeanderFreq = 2.2f,
            Phase = 0.4f,
            SourceHalfWidth = 1.45f,
            MouthHalfWidth = 2.75f
        },
        // East Creek: flows from SE valley highlands into the main river south of center.
        new TributaryDef
        {
            Name = "TributaryWater_EastCreek",
            SourceXZ = new Vector2(215f, -92f),
            ConfluenceZ = -28f,
            MeanderAmp = 11.0f,
            MeanderFreq = 2.1f,
            Phase = 1.3f,
            SourceHalfWidth = 1.45f,
            MouthHalfWidth = 2.75f
        },
        // Southwest Brook: gentle shallow creek crossing the western mid-valley into the main river.
        new TributaryDef
        {
            Name = "TributaryWater_SouthwestBrook",
            SourceXZ = new Vector2(-210f, -18f),
            ConfluenceZ = -58f,
            MeanderAmp = 7.5f,
            MeanderFreq = 2.5f,
            Phase = 2.1f,
            SourceHalfWidth = 1.30f,
            MouthHalfWidth = 2.35f
        }
    };

    /// <summary>
    /// Evaluates a point along tributary index at normalized t in [0..1] (0 = highland spring, 1 = main river confluence).
    /// </summary>
    public static Vector2 EvaluateTributaryXZ(in TributaryDef trib, float t)
    {
        t = Mathf.Clamp01(t);
        Vector2 mouth = new Vector2(GetRiverCenterX(trib.ConfluenceZ), trib.ConfluenceZ);
        Vector2 p = Vector2.Lerp(trib.SourceXZ, mouth, t);
        Vector2 dir = (mouth - trib.SourceXZ).normalized;
        Vector2 perp = new Vector2(-dir.y, dir.x);
        // Taper meander smoothly to 0 at both endpoints so it joins the main river cleanly.
        float envelope = Mathf.Sin(t * Mathf.PI);
        float offset = Mathf.Sin(t * Mathf.PI * trib.MeanderFreq + trib.Phase) * trib.MeanderAmp * envelope;
        return p + perp * offset;
    }

    /// <summary>
    /// Returns the shortest distance from (worldX, worldZ) to any crossable tributary centerline,
    /// along with the local stream half-width and normalized progress t (0 = spring, 1 = river mouth).
    /// </summary>
    public static float GetNearestTributaryDistance(float worldX, float worldZ, out float halfWidth, out float progressT)
    {
        float bestDist = float.MaxValue;
        halfWidth = 2.0f;
        progressT = 0f;

        Vector2 query = new Vector2(worldX, worldZ);
        const int steps = 28;

        for (int i = 0; i < Tributaries.Length; i++)
        {
            TributaryDef trib = Tributaries[i];
            Vector2 prev = EvaluateTributaryXZ(trib, 0f);
            for (int s = 1; s <= steps; s++)
            {
                float t1 = (float)s / steps;
                Vector2 curr = EvaluateTributaryXZ(trib, t1);
                Vector2 ab = curr - prev;
                float abLenSq = ab.sqrMagnitude;
                float segT = abLenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(query - prev, ab) / abLenSq) : 0f;
                Vector2 closest = prev + ab * segT;
                float d = Vector2.Distance(query, closest);
                if (d < bestDist)
                {
                    bestDist = d;
                    float t0 = (float)(s - 1) / steps;
                    progressT = Mathf.Lerp(t0, t1, segT);
                    halfWidth = Mathf.Lerp(trib.SourceHalfWidth, trib.MouthHalfWidth, progressT);
                }
                prev = curr;
            }
        }

        return bestDist;
    }

    /// <summary>
    /// Returns the world-space yaw (degrees) whose local +X axis spans perpendicular across the river at worldZ.
    /// </summary>
    public static float GetRiverCrossingYaw(float worldZ)
    {
        // Derivative dX/dZ of GetRiverCenterX gives the river tangent (dX, 0, 1).
        float dXdZ = Mathf.Cos(worldZ * 0.028f) * (26.0f * 0.028f)
                   - Mathf.Sin(worldZ * 0.062f) * (9.5f * 0.062f)
                   + Mathf.Cos(worldZ * 0.013f) * (8.0f * 0.013f);
        // Perpendicular across-river direction is (1, 0, -dXdZ).
        // For Quaternion.Euler(0, yaw, 0) * Vector3.right == (cos(yaw), 0, -sin(yaw)),
        // atan2(dXdZ, 1) matches local +X pointing across the river.
        return Mathf.Repeat(Mathf.Atan2(dXdZ, 1f) * Mathf.Rad2Deg, 360f);
    }

    /// <summary>
    /// True if the terrain surface at worldPos is below the river water level (plus optional margin).
    /// </summary>
    public static bool IsUnderwater(Vector3 worldPos, float margin = 0f)
    {
        return SampleHeight(worldPos) < (WaterSurfaceY + margin);
    }

    /// <summary>
    /// Returns the world-space ground height (Y) at the given XZ position.
    /// Falls back to 0 when no Terrain covers the point.
    /// </summary>
    public static float SampleHeight(Vector3 worldPos)
    {
        Terrain terrain = GetTerrainAt(worldPos);
        if (terrain != null)
        {
            return terrain.SampleHeight(worldPos) + terrain.transform.position.y;
        }

        return 0f;
    }

    /// <summary>
    /// Returns the interpolated world-space surface normal at the given XZ position.
    /// </summary>
    public static Vector3 SampleNormal(Vector3 worldPos)
    {
        Terrain terrain = GetTerrainAt(worldPos);
        if (terrain == null || terrain.terrainData == null)
        {
            return Vector3.up;
        }

        Vector3 local = worldPos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        if (size.x <= 0.001f || size.z <= 0.001f)
        {
            return Vector3.up;
        }

        float nx = Mathf.Clamp01(local.x / size.x);
        float nz = Mathf.Clamp01(local.z / size.z);
        return terrain.terrainData.GetInterpolatedNormal(nx, nz);
    }

    /// <summary>
    /// Returns the terrain steepness in degrees (0 = flat, 90 = vertical) at the given XZ position.
    /// </summary>
    public static float SampleSlopeDegrees(Vector3 worldPos)
    {
        Terrain terrain = GetTerrainAt(worldPos);
        if (terrain == null || terrain.terrainData == null)
        {
            return 0f;
        }

        Vector3 local = worldPos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        if (size.x <= 0.001f || size.z <= 0.001f)
        {
            return 0f;
        }

        float nx = Mathf.Clamp01(local.x / size.x);
        float nz = Mathf.Clamp01(local.z / size.z);
        return terrain.terrainData.GetSteepness(nx, nz);
    }

    /// <summary>
    /// Returns the terrain splatmap weight [0..1] for the given TerrainLayer index at worldPos.
    /// </summary>
    public static float SampleLayerWeight(Vector3 worldPos, int layerIndex)
    {
        if (layerIndex < 0)
        {
            return 0f;
        }

        Terrain terrain = GetTerrainAt(worldPos);
        if (terrain == null || terrain.terrainData == null)
        {
            return 0f;
        }

        TerrainData td = terrain.terrainData;
        if (layerIndex >= td.alphamapLayers)
        {
            return 0f;
        }

        Vector3 local = worldPos - terrain.transform.position;
        Vector3 size = td.size;
        if (size.x <= 0.001f || size.z <= 0.001f)
        {
            return 0f;
        }

        int ax = Mathf.Clamp(Mathf.RoundToInt((local.x / size.x) * (td.alphamapWidth - 1)), 0, td.alphamapWidth - 1);
        int az = Mathf.Clamp(Mathf.RoundToInt((local.z / size.z) * (td.alphamapHeight - 1)), 0, td.alphamapHeight - 1);
        float[,,] map = td.GetAlphamaps(ax, az, 1, 1);
        return map[0, 0, layerIndex];
    }

    /// <summary>
    /// True if the collider belongs to the ground surface (TerrainCollider or object named "Ground").
    /// </summary>
    public static bool IsGroundCollider(Collider col)
    {
        if (col == null)
        {
            return false;
        }

        return col is TerrainCollider || col.gameObject.name == "Ground";
    }

    /// <summary>
    /// Finds the active Terrain covering the given world XZ coordinate (works in Edit Mode & Play Mode).
    /// </summary>
    public static Terrain GetTerrainAt(Vector3 worldPos)
    {
        Terrain active = Terrain.activeTerrain;
        if (active != null && active.terrainData != null && ContainsXZ(active, worldPos))
        {
            return active;
        }

        Terrain[] all = Terrain.activeTerrains;
        if (all != null)
        {
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].terrainData != null && ContainsXZ(all[i], worldPos))
                {
                    return all[i];
                }
            }
        }

        return active;
    }

    private static bool ContainsXZ(Terrain terrain, Vector3 worldPos)
    {
        Vector3 origin = terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        return worldPos.x >= origin.x && worldPos.x <= origin.x + size.x &&
               worldPos.z >= origin.z && worldPos.z <= origin.z + size.z;
    }
}
