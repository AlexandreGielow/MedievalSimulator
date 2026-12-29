using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click editor tool ([MenuItem("Tools/Gameplay/Setup Pacing Profiles")]) that creates
/// Assets/Data/Pacing/Pacing_SinglePlayer.asset and Pacing_PvP.asset and wires them onto GameStateManager.
/// </summary>
public static class PacingProfileSetupTool
{
    private const string PacingDir = "Assets/Data/Pacing";
    private const string SpPath = "Assets/Data/Pacing/Pacing_SinglePlayer.asset";
    private const string PvpPath = "Assets/Data/Pacing/Pacing_PvP.asset";

    [MenuItem("Tools/Gameplay/Setup Pacing Profiles")]
    public static void SetupPacingProfiles()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder(PacingDir)) AssetDatabase.CreateFolder("Assets/Data", "Pacing");

        GamePacingProfile sp = AssetDatabase.LoadAssetAtPath<GamePacingProfile>(SpPath);
        if (sp == null)
        {
            sp = ScriptableObject.CreateInstance<GamePacingProfile>();
            AssetDatabase.CreateAsset(sp, SpPath);
        }
        sp.profileName = "Single-Player";
        sp.gatherSpeedMultiplier = 1.0f;
        sp.refiningSpeedMultiplier = 1.0f;
        sp.constructionSpeedMultiplier = 1.0f;
        sp.researchTimeMultiplier = 1.0f;
        sp.researchCostMultiplier = 1.0f;
        sp.trainingTimeMultiplier = 1.0f;
        sp.immigrationIntervalDays = 15f;
        sp.enableScheduledRaids = true;
        sp.strictHousingNeeds = true;
        sp.startingWood = 20;
        sp.startingStone = 20;
        sp.startingIron = 20;
        sp.startingGold = 10;
        sp.startingFood = 20;
        EditorUtility.SetDirty(sp);

        GamePacingProfile pvp = AssetDatabase.LoadAssetAtPath<GamePacingProfile>(PvpPath);
        if (pvp == null)
        {
            pvp = ScriptableObject.CreateInstance<GamePacingProfile>();
            AssetDatabase.CreateAsset(pvp, PvpPath);
        }
        pvp.profileName = "PvP 1v1";
        pvp.gatherSpeedMultiplier = 3.25f;
        pvp.refiningSpeedMultiplier = 3.25f;
        pvp.constructionSpeedMultiplier = 3.25f;
        pvp.researchTimeMultiplier = 0.25f;
        pvp.researchCostMultiplier = 0.55f;
        pvp.trainingTimeMultiplier = 0.30f;
        pvp.immigrationIntervalDays = 3f;
        pvp.enableScheduledRaids = false;
        pvp.strictHousingNeeds = false;
        pvp.startingWood = 60;
        pvp.startingStone = 45;
        pvp.startingIron = 35;
        pvp.startingGold = 30;
        pvp.startingFood = 50;
        EditorUtility.SetDirty(pvp);

        GameStateManager gsm = Object.FindAnyObjectByType<GameStateManager>();
        if (gsm != null)
        {
            gsm.singlePlayerPacingProfile = sp;
            gsm.pvpPacingProfile = pvp;
            EditorUtility.SetDirty(gsm);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[PacingProfileSetupTool] Created/updated {SpPath} (1.0x SP, 15d imm, Raids ON) & {PvpPath} (3.25x gather/refine/build, 0.25x research time, 0.55x research cost, 3d imm, Raids OFF).");
    }
}
