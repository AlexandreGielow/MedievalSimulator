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
    /// Returns the X coordinate of the river centerline for a given world Z.
    /// </summary>
    public static float GetRiverCenterX(float worldZ)
    {
        return 27.5f + Mathf.Sin(worldZ * 0.045f) * 6.0f + Mathf.Cos(worldZ * 0.095f) * 1.15f;
    }

    /// <summary>
    /// Returns the world-space yaw (degrees) whose local +X axis spans perpendicular across the river at worldZ.
    /// </summary>
    public static float GetRiverCrossingYaw(float worldZ)
    {
        // Derivative dX/dZ of GetRiverCenterX gives the river tangent (dX, 0, 1).
        float dXdZ = Mathf.Cos(worldZ * 0.045f) * (6.0f * 0.045f) - Mathf.Sin(worldZ * 0.095f) * (1.15f * 0.095f);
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
