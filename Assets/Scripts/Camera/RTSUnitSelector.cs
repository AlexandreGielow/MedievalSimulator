using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Handles RTS left-click selection for villagers (with Shift toggle) and landmarks,
/// plus right-click Move / Gather / Deposit commands using Unity's new Input System.
/// </summary>
public class RTSUnitSelector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera targetCamera;

    [Header("Raycast & Formation")]
    [SerializeField] private float maxRayDistance = 250f;
    [SerializeField] private LayerMask raycastLayers = ~0;
    [SerializeField] private float multiUnitSpreadRadius = 1.4f;

    private readonly List<RTSVillager> _selectedUnits = new List<RTSVillager>();
    private LandmarkInfo _selectedLandmark;

    public IReadOnlyList<RTSVillager> SelectedUnits => _selectedUnits;
    public LandmarkInfo SelectedLandmark => _selectedLandmark;

    public void ClearAllSelections()
    {
        ClearUnitSelection();
        ClearLandmarkSelection();
    }

    public event Action<IReadOnlyList<RTSVillager>> OnSelectionChanged;
    public event Action<LandmarkInfo> OnLandmarkSelected;

    private void Awake()
    {
        ResolveCamera();
    }

    private void Update()
    {
        if (BuildingPlacer.IsAnyPlacing)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            return;
        }

        if (targetCamera == null)
        {
            ResolveCamera();
            if (targetCamera == null)
            {
                return;
            }
        }

        if (mouse.leftButton.wasPressedThisFrame)
        {
            HandleLeftClick(mouse.position.ReadValue());
        }

        if (mouse.rightButton.wasPressedThisFrame)
        {
            HandleRightClick(mouse.position.ReadValue());
        }
    }

    private void HandleLeftClick(Vector2 screenPosition)
    {
        // Ignore clicks on the OnGUI HUD panels (e.g., Landmark Upgrade button or Build Bar).
        if (InventoryHUD.IsPointerOverHUD(screenPosition) || BuildBarHUD.IsPointerOverHUD(screenPosition))
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        bool shiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

        Ray ray = targetCamera.ScreenPointToRay(screenPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, raycastLayers))
        {
            RTSVillager clickedVillager = hit.collider.GetComponentInParent<RTSVillager>();
            if (clickedVillager != null)
            {
                ClearLandmarkSelection();
                if (shiftHeld)
                {
                    ToggleSelection(clickedVillager);
                }
                else
                {
                    SelectSingle(clickedVillager);
                }

                return;
            }

            if (!shiftHeld)
            {
                LandmarkInfo clickedLandmark = hit.collider.GetComponentInParent<LandmarkInfo>();
                if (clickedLandmark != null)
                {
                    ClearUnitSelection();
                    SelectLandmark(clickedLandmark);
                    return;
                }
            }
        }

        if (!shiftHeld)
        {
            ClearUnitSelection();
            ClearLandmarkSelection();
        }
    }

    private void HandleRightClick(Vector2 screenPosition)
    {
        if (InventoryHUD.IsPointerOverHUD(screenPosition) || BuildBarHUD.IsPointerOverHUD(screenPosition))
        {
            return;
        }

        PruneDestroyedUnits();
        if (_selectedUnits.Count == 0)
        {
            return;
        }

        Ray ray = targetCamera.ScreenPointToRay(screenPosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, raycastLayers))
        {
            return;
        }

        HarvestableNode node = hit.collider.GetComponentInParent<HarvestableNode>();
        if (node != null && !node.IsDepleted)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                _selectedUnits[i].CommandGather(node);
            }

            return;
        }

        // Right-clicking a military training building orders selected villagers to train there.
        MilitaryTrainingBuilding trainingBuilding = hit.collider.GetComponentInParent<MilitaryTrainingBuilding>();
        if (trainingBuilding != null && hit.collider.GetComponentInParent<RTSVillager>() == null)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                _selectedUnits[i].CommandTrain(trainingBuilding);
            }

            return;
        }

        // Right-clicking a StorageNode orders hauling from ProducerBuffers or depositing into Deposits.
        StorageNode clickedStorage = hit.collider.GetComponentInParent<StorageNode>();
        if (clickedStorage != null && hit.collider.GetComponentInParent<RTSVillager>() == null)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                if (clickedStorage.role == StorageRole.ProducerBuffer)
                {
                    _selectedUnits[i].CommandHaul(clickedStorage);
                }
                else
                {
                    _selectedUnits[i].CommandDepositTo(clickedStorage);
                }
            }

            return;
        }

        // Fallback: right-clicking an Inventory without StorageNode orders deposit.
        Inventory clickedInventory = hit.collider.GetComponentInParent<Inventory>();
        if (clickedInventory != null && hit.collider.GetComponentInParent<RTSVillager>() == null)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                _selectedUnits[i].CommandDeposit();
            }

            return;
        }

        int count = _selectedUnits.Count;
        for (int i = 0; i < count; i++)
        {
            Vector3 destination = hit.point;
            if (count > 1)
            {
                float angle = (Mathf.PI * 2f / count) * i;
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * multiUnitSpreadRadius;
                destination += offset;
            }

            _selectedUnits[i].CommandMoveTo(destination);
        }
    }

    private void SelectSingle(RTSVillager villager)
    {
        ClearSelectionInternal();
        _selectedUnits.Add(villager);
        villager.SetSelected(true);
        NotifySelectionChanged();
    }

    private void ToggleSelection(RTSVillager villager)
    {
        if (_selectedUnits.Contains(villager))
        {
            _selectedUnits.Remove(villager);
            villager.SetSelected(false);
        }
        else
        {
            _selectedUnits.Add(villager);
            villager.SetSelected(true);
        }

        NotifySelectionChanged();
    }

    private void ClearUnitSelection()
    {
        if (_selectedUnits.Count == 0)
        {
            return;
        }

        ClearSelectionInternal();
        NotifySelectionChanged();
    }

    private void ClearSelectionInternal()
    {
        for (int i = 0; i < _selectedUnits.Count; i++)
        {
            if (_selectedUnits[i] != null)
            {
                _selectedUnits[i].SetSelected(false);
            }
        }

        _selectedUnits.Clear();
    }

    private void SelectLandmark(LandmarkInfo landmark)
    {
        if (_selectedLandmark == landmark)
        {
            return;
        }

        _selectedLandmark = landmark;
        OnLandmarkSelected?.Invoke(_selectedLandmark);
    }

    private void ClearLandmarkSelection()
    {
        if (_selectedLandmark == null)
        {
            return;
        }

        _selectedLandmark = null;
        OnLandmarkSelected?.Invoke(null);
    }

    private void PruneDestroyedUnits()
    {
        bool removedAny = false;
        for (int i = _selectedUnits.Count - 1; i >= 0; i--)
        {
            if (_selectedUnits[i] == null)
            {
                _selectedUnits.RemoveAt(i);
                removedAny = true;
            }
        }

        if (removedAny)
        {
            NotifySelectionChanged();
        }
    }

    private void NotifySelectionChanged()
    {
        OnSelectionChanged?.Invoke(_selectedUnits);
    }

    private void ResolveCamera()
    {
        if (targetCamera == null)
        {
            targetCamera = GetComponentInChildren<Camera>();
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }
    }
}
