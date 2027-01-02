using UnityEngine;

/// <summary>
/// Centralized faction / ownership helper for Multiplayer Readiness (Co-op & up to 4-Player PvP).
/// 0 = Player 1 (SW), 1 = Raiders (Hostile AI), 2 = Player 2 (NE), 3 = Player 3 (NW), 4 = Player 4 (SE).
/// </summary>
public static class FactionUtility
{
    public const int Player1FactionId = 0;
    public const int RaiderFactionId = 1;
    public const int Player2FactionId = 2;
    public const int Player3FactionId = 3;
    public const int Player4FactionId = 4;

    // 4-Corner base positions tucked cleanly behind the corner cliff rims on the 480x480m map.
    public static readonly Vector3 Player1CornerXZ = new Vector3(-178f, 0f, -192f); // SW
    public static readonly Vector3 Player2CornerXZ = new Vector3( 178f, 0f,  192f); // NE
    public static readonly Vector3 Player3CornerXZ = new Vector3(-178f, 0f,  192f); // NW (future 4P)
    public static readonly Vector3 Player4CornerXZ = new Vector3( 178f, 0f, -192f); // SE (future 4P)

    public static Vector3 GetCornerBasePosition(int factionId)
    {
        Vector3 p;
        switch (factionId)
        {
            case Player2FactionId: p = Player2CornerXZ; break;
            case Player3FactionId: p = Player3CornerXZ; break;
            case Player4FactionId: p = Player4CornerXZ; break;
            default: p = Player1CornerXZ; break;
        }
        p.y = TerrainUtility.SampleHeight(p);
        return p;
    }

    /// <summary>
    /// When true (Shared-Village Co-op), Player 1 (0) and Player 2 (2) are allied.
    /// Set false for PvP skirmishes where Player 1 and Player 2 are hostile.
    /// </summary>
    public static bool CoopAlliedPlayers = true;

    public static bool IsHostile(int factionA, int factionB)
    {
        if (factionA == factionB) return false;
        if (factionA == RaiderFactionId || factionB == RaiderFactionId) return true;
        return !CoopAlliedPlayers;
    }

    public static bool IsFriendly(int factionA, int factionB)
    {
        return !IsHostile(factionA, factionB);
    }

    public static int GetFactionId(GameObject go)
    {
        if (go == null) return Player1FactionId;

        RTSVillager v = go.GetComponentInParent<RTSVillager>();
        if (v != null) return v.factionId;

        EnemyUnit e = go.GetComponentInParent<EnemyUnit>();
        if (e != null) return e.factionId;

        DefensiveStructure def = go.GetComponentInParent<DefensiveStructure>();
        if (def != null) return def.factionId;

        HouseBuilding house = go.GetComponentInParent<HouseBuilding>();
        if (house != null) return house.factionId;

        StorageNode storage = go.GetComponentInParent<StorageNode>();
        if (storage != null) return storage.factionId;

        KeepBuilding keep = go.GetComponentInParent<KeepBuilding>();
        if (keep != null) return keep.factionId;

        return Player1FactionId;
    }

    public static bool AreHostile(GameObject a, GameObject b)
    {
        return IsHostile(GetFactionId(a), GetFactionId(b));
    }

    private static Material _p1BannerMat;
    private static Material _p2BannerMat;
    private static Material _poleWoodMat;

    public static Color GetFactionPrimaryColor(int factionId)
    {
        if (factionId == Player1FactionId) return new Color(0.17f, 0.39f, 0.78f, 1f); // Royal Blue (P1)
        if (factionId == Player2FactionId || factionId == RaiderFactionId) return new Color(0.78f, 0.16f, 0.16f, 1f); // Crimson (P2 / Enemy)
        return new Color(0.78f, 0.64f, 0.24f, 1f);
    }

    public static Material GetFactionBannerMaterial(int factionId)
    {
        bool isBlue = factionId == Player1FactionId;
        ref Material cached = ref (isBlue ? ref _p1BannerMat : ref _p2BannerMat);
        if (cached == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            cached = new Material(lit);
            cached.SetColor("_BaseColor", GetFactionPrimaryColor(factionId));
            cached.SetFloat("_Smoothness", 0.12f);
            cached.enableInstancing = true;
        }
        return cached;
    }

    /// <summary>
    /// Toggle for procedural rooftop faction pennant flags on buildings (disabled for cleaner Meshy silhouettes).
    /// </summary>
    public static bool EnableBuildingPennantFlags = false;

    /// <summary>
    /// Attaches or updates a compact faction pennant flag on a building (Keep, Watchtower, Barracks, ArcheryRange).
    /// When EnableBuildingPennantFlags is false, removes any existing rooftop FactionPennant cleanly.
    /// </summary>
    public static void AttachOrUpdateBannerPennant(Transform parent, int factionId, Vector3 localTopPos)
    {
        if (parent == null) return;
        Transform existing = parent.Find("FactionPennant");
        if (!EnableBuildingPennantFlags)
        {
            if (existing != null)
            {
                if (Application.isPlaying) Object.Destroy(existing.gameObject);
                else Object.DestroyImmediate(existing.gameObject);
            }
            return;
        }

        GameObject root;
        if (existing != null)
        {
            root = existing.gameObject;
        }
        else
        {
            if (_poleWoodMat == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _poleWoodMat = new Material(lit);
                _poleWoodMat.SetColor("_BaseColor", new Color(0.32f, 0.22f, 0.12f, 1f));
                _poleWoodMat.SetFloat("_Smoothness", 0.08f);
                _poleWoodMat.enableInstancing = true;
            }

            root = new GameObject("FactionPennant");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localTopPos;

            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            pole.transform.SetParent(root.transform, false);
            pole.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            pole.transform.localScale = new Vector3(0.06f, 0.75f, 0.06f);
            Object.Destroy(pole.GetComponent<Collider>());
            pole.GetComponent<Renderer>().sharedMaterial = _poleWoodMat;

            GameObject cloth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cloth.name = "FlagCloth";
            cloth.transform.SetParent(root.transform, false);
            cloth.transform.localPosition = new Vector3(0.42f, 1.25f, 0f);
            cloth.transform.localScale = new Vector3(0.82f, 0.44f, 0.04f);
            Object.Destroy(cloth.GetComponent<Collider>());
        }

        Transform flag = root.transform.Find("FlagCloth");
        if (flag != null)
        {
            Renderer r = flag.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = GetFactionBannerMaterial(factionId);
        }
    }
}
