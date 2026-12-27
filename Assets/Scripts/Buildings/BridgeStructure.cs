using Unity.AI.Navigation;
using UnityEngine;

/// <summary>
/// Runtime component for buildable wooden bridges spanning across rivers.
/// Automatically activates and refreshes its NavMeshLink(s) on placement or save load
/// so villagers and militia can immediately cross the river choke point.
/// </summary>
public class BridgeStructure : MonoBehaviour
{
    [Header("Bridge Dimensions")]
    public float spanHalfLength = 5.6f;
    public float deckWidth = 3.2f;
    public float deckSurfaceOffsetY = 0.12f;

    [Header("Navigation")]
    public NavMeshLink crossingLink;

    private void OnEnable()
    {
        RefreshBridgeLink();
    }

    private void Start()
    {
        RefreshBridgeLink();
    }

    public void RefreshBridgeLink()
    {
        if (crossingLink == null)
        {
            crossingLink = GetComponent<NavMeshLink>();
        }

        if (crossingLink == null)
        {
            crossingLink = gameObject.AddComponent<NavMeshLink>();
        }

        crossingLink.startPoint = new Vector3(-spanHalfLength, deckSurfaceOffsetY, 0f);
        crossingLink.endPoint = new Vector3(spanHalfLength, deckSurfaceOffsetY, 0f);
        crossingLink.width = deckWidth;
        crossingLink.bidirectional = true;
        crossingLink.area = 0; // Walkable
        crossingLink.costModifier = 1;
        crossingLink.activated = true;
        crossingLink.UpdateLink();
    }
}
