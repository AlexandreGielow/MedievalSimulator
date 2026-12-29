using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Wires VillageApprovalManager onto GameManager and links it to the Woodpile
/// stockpile inventory so monthly taxes, military upkeep, and village approval
/// are visible in the Inspector and active in the scene.
/// </summary>
public static class TaxesApprovalSetupTool
{
    [MenuItem("Tools/MedievalSimulator/Setup Taxes & Village Approval")]
    public static void SetupTaxesAndApproval()
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            Debug.LogWarning("[TaxesApprovalSetupTool] Could not find GameManager in the active scene.");
            return;
        }

        VillageApprovalManager mgr = gm.GetComponent<VillageApprovalManager>();
        if (mgr == null)
        {
            mgr = gm.AddComponent<VillageApprovalManager>();
        }

        GameObject woodpile = GameObject.Find("Woodpile");
        if (woodpile != null)
        {
            mgr.stockpileInventory = woodpile.GetComponent<Inventory>();
        }

        EditorUtility.SetDirty(mgr);
        EditorUtility.SetDirty(gm);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log("[TaxesApprovalSetupTool] Wired VillageApprovalManager onto GameManager and linked Woodpile inventory.");
    }
}
