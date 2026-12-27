using System;
using UnityEngine;

/// <summary>
/// Assigns a stable, persistent unique ID to any saveable scene entity
/// (trees, landmarks, buildings, villagers) so saved state maps back cleanly on load.
/// </summary>
[DisallowMultipleComponent]
public class SaveableEntity : MonoBehaviour
{
    [SerializeField] private string id = string.Empty;

    public string Id
    {
        get
        {
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N");
            }

            return id;
        }
    }

    public void SetId(string newId)
    {
        if (!string.IsNullOrEmpty(newId))
        {
            id = newId;
        }
    }

    public void EnsureId()
    {
        if (string.IsNullOrEmpty(id))
        {
            id = Guid.NewGuid().ToString("N");
        }
    }

    private void OnValidate()
    {
        if (string.IsNullOrEmpty(id))
        {
            id = Guid.NewGuid().ToString("N");
        }
    }
}
