using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Wires MusterManager onto [Systems]/GameManager and connects references to Camera and RTSUnitSelector.
/// </summary>
public static class MusterWiringTool
{
    [MenuItem("Tools/MedievalSimulator/Wire Muster Manager")]
    public static void WireMusterManager()
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            Debug.LogError("[MusterWiringTool] Could not find 'GameManager' in active scene.");
            return;
        }

        MusterManager muster = gm.GetComponent<MusterManager>();
        if (muster == null)
        {
            muster = gm.AddComponent<MusterManager>();
        }

        muster.targetCamera = Camera.main;
        muster.unitSelector = Object.FindAnyObjectByType<RTSUnitSelector>();

        EditorUtility.SetDirty(muster);
        EditorUtility.SetDirty(gm);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log("[MusterWiringTool] Wired MusterManager onto GameManager.");
    }
}
