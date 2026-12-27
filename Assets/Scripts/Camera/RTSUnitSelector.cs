using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Handles RTS selection for villagers and landmarks using Unity's new Input System:
/// click / Shift+Click toggle, click-and-drag marquee box select (Shift adds), and
/// double-click (or Ctrl+Click) to select all on-screen units of the same branch/type.
/// Right-click issues Move / Gather / Deposit / Attack commands, spreading groups into
/// grid formations (move) or surround arcs (attack) instead of stacking on one point.
/// </summary>
public class RTSUnitSelector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera targetCamera;

    [Header("Raycast & Formation")]
    [SerializeField] private float maxRayDistance = 250f;
    [SerializeField] private LayerMask raycastLayers = ~0;
    [SerializeField] private float multiUnitSpreadRadius = 1.4f;
    [SerializeField] private float formationSpacing = 1.6f;

    [Header("Box Select & Double-Click")]
    [SerializeField] private float dragThresholdPixels = 8f;
    [SerializeField] private float doubleClickSeconds = 0.35f;
    [SerializeField] private Color marqueeFillColor = new Color(0.95f, 0.80f, 0.35f, 0.15f);
    [SerializeField] private Color marqueeBorderColor = new Color(0.98f, 0.84f, 0.40f, 0.90f);

    private readonly List<RTSVillager> _selectedUnits = new List<RTSVillager>();
    private LandmarkInfo _selectedLandmark;

    private bool _leftPressActive;
    private bool _isBoxDragging;
    private Vector2 _dragStartScreen;
    private Vector2 _dragCurrentScreen;
    private float _lastClickTime = -10f;
    private RTSVillager _lastClickedVillager;
    private static Texture2D _whiteTex;

    public bool IsBoxSelecting => _isBoxDragging;

    public IReadOnlyList<RTSVillager> SelectedUnits => _selectedUnits;
    public LandmarkInfo SelectedLandmark => _selectedLandmark;

    public void ClearAllSelections()
    {
        ClearUnitSelection();
        ClearLandmarkSelection();
    }

    public void SelectUnits(IList<RTSVillager> units)
    {
        ClearLandmarkSelection();
        ClearSelectionInternal();

        if (units != null)
        {
            for (int i = 0; i < units.Count; i++)
            {
                RTSVillager v = units[i];
                if (v != null && v.IsAlive && !_selectedUnits.Contains(v))
                {
                    _selectedUnits.Add(v);
                    v.SetSelected(true);
                }
            }
        }

        NotifySelectionChanged();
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
            _leftPressActive = false;
            _isBoxDragging = false;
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

        Vector2 mousePos = mouse.position.ReadValue();

        if (mouse.leftButton.wasPressedThisFrame)
        {
            // Ignore presses that start on OnGUI HUD panels (Build Bar, Landmark panel, Tech Tree).
            _leftPressActive = !IsOverAnyHud(mousePos);
            _isBoxDragging = false;
            _dragStartScreen = mousePos;
            _dragCurrentScreen = mousePos;
        }

        if (_leftPressActive && mouse.leftButton.isPressed)
        {
            _dragCurrentScreen = mousePos;
            if (!_isBoxDragging && (mousePos - _dragStartScreen).sqrMagnitude >= dragThresholdPixels * dragThresholdPixels)
            {
                _isBoxDragging = true;
            }
        }

        if (_leftPressActive && mouse.leftButton.wasReleasedThisFrame)
        {
            _leftPressActive = false;
            if (_isBoxDragging)
            {
                _isBoxDragging = false;
                HandleBoxSelect(_dragStartScreen, mousePos);
            }
            else
            {
                HandleLeftClick(_dragStartScreen);
            }
        }

        if (mouse.rightButton.wasPressedThisFrame && !_isBoxDragging)
        {
            HandleRightClick(mousePos);
        }
    }

    private static bool IsOverAnyHud(Vector2 screenPosition)
    {
        return InventoryHUD.IsPointerOverHUD(screenPosition) ||
               BuildBarHUD.IsPointerOverHUD(screenPosition) ||
               TechTreeHUD.IsPointerOverHUD(screenPosition);
    }

    private static bool IsShiftHeld()
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
    }

    private static bool IsCtrlHeld()
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
    }

    private void HandleLeftClick(Vector2 screenPosition)
    {
        if (IsOverAnyHud(screenPosition))
        {
            return;
        }

        bool shiftHeld = IsShiftHeld();

        Ray ray = targetCamera.ScreenPointToRay(screenPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, raycastLayers))
        {
            RTSVillager clickedVillager = hit.collider.GetComponentInParent<RTSVillager>();
            if (clickedVillager != null)
            {
                ClearLandmarkSelection();

                // Double-click (or Ctrl+Click) selects all visible units of the same branch/type.
                bool isDoubleClick = clickedVillager == _lastClickedVillager &&
                                     Time.unscaledTime - _lastClickTime <= doubleClickSeconds;
                _lastClickedVillager = clickedVillager;
                _lastClickTime = Time.unscaledTime;

                if (isDoubleClick || IsCtrlHeld())
                {
                    SelectAllVisibleOfSameType(clickedVillager, shiftHeld);
                    _lastClickedVillager = null;
                    return;
                }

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

            _lastClickedVillager = null;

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
        if (MusterManager.IsAwaitingMusterTarget)
        {
            return;
        }

        if (InventoryHUD.IsPointerOverHUD(screenPosition) ||
            BuildBarHUD.IsPointerOverHUD(screenPosition) ||
            TechTreeHUD.IsPointerOverHUD(screenPosition))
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

        // Right-clicking an EnemyUnit orders selected villagers to attack it.
        EnemyUnit clickedEnemy = hit.collider.GetComponentInParent<EnemyUnit>();
        if (clickedEnemy != null && clickedEnemy.IsAlive)
        {
            IssueGroupAttack(clickedEnemy);
            return;
        }

        HarvestableNode node = hit.collider.GetComponentInParent<HarvestableNode>();
        if (node != null)
        {
            if (!node.CanHarvest)
            {
                PlantableTreeGrowth growth = node.GetComponent<PlantableTreeGrowth>();
                if (growth != null)
                {
                    InventoryHUD.ShowStatusMessage($"Tree not mature yet ({growth.GetGrowthStatusLabel()})", 2.0f);
                    return;
                }

                FarmFieldPlot farm = node.GetComponent<FarmFieldPlot>();
                if (farm != null)
                {
                    InventoryHUD.ShowStatusMessage($"Farm Field: {farm.GetStatusLabel()}", 2.0f);
                    return;
                }

                BerryBushRegrowth bush = node.GetComponent<BerryBushRegrowth>();
                if (bush != null)
                {
                    InventoryHUD.ShowStatusMessage("Berry Bush is regrowing berries...", 2.0f);
                    return;
                }

                return;
            }

            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                _selectedUnits[i].CommandGather(node);
            }

            return;
        }

        // Right-clicking an unfinished ConstructionSite orders selected villagers to build it.
        ConstructionSite constructionSite = hit.collider.GetComponentInParent<ConstructionSite>();
        if (constructionSite != null && !constructionSite.IsComplete && hit.collider.GetComponentInParent<RTSVillager>() == null)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                _selectedUnits[i].CommandBuild(constructionSite);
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

        // Right-clicking a Research Hall assigns selected villagers as Scholars to accelerate research.
        ResearchHallBuilding researchHall = hit.collider.GetComponentInParent<ResearchHallBuilding>();
        if (researchHall != null && hit.collider.GetComponentInParent<RTSVillager>() == null)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                _selectedUnits[i].CommandResearch(researchHall);
            }

            return;
        }

        // Right-clicking a Blacksmith assigns selected villagers as Smiths to forge weapons.
        BlacksmithProduction blacksmith = hit.collider.GetComponentInParent<BlacksmithProduction>();
        if (blacksmith != null && hit.collider.GetComponentInParent<RTSVillager>() == null)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                _selectedUnits[i].CommandWorkAtBlacksmith(blacksmith);
            }

            return;
        }

        // Right-clicking a StorageNode: deposit if villager carries an accepted resource and node has space,
        // otherwise haul from ProducerBuffers or walk/deposit to Deposits.
        StorageNode clickedStorage = hit.collider.GetComponentInParent<StorageNode>();
        if (clickedStorage != null && hit.collider.GetComponentInParent<RTSVillager>() == null)
        {
            for (int i = 0; i < _selectedUnits.Count; i++)
            {
                RTSVillager v = _selectedUnits[i];
                if (clickedStorage.role == StorageRole.ProducerBuffer)
                {
                    if (v.CanDepositCarriedInto(clickedStorage))
                    {
                        v.CommandDepositTo(clickedStorage);
                    }
                    else
                    {
                        v.CommandHaul(clickedStorage);
                    }
                }
                else
                {
                    v.CommandDepositTo(clickedStorage);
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

        // If selected villagers are mustered, keep them in neat military formation when marching to ground.
        bool anyMustered = false;
        for (int i = 0; i < count; i++)
        {
            if (_selectedUnits[i].IsMustered)
            {
                anyMustered = true;
                break;
            }
        }

        if (anyMustered && MusterManager.Instance != null)
        {
            MusterManager.Instance.FormUpUnitsAt(_selectedUnits, hit.point);
            return;
        }

        IssueGroupMove(hit.point);
    }

    private void HandleBoxSelect(Vector2 screenA, Vector2 screenB)
    {
        Rect box = Rect.MinMaxRect(
            Mathf.Min(screenA.x, screenB.x), Mathf.Min(screenA.y, screenB.y),
            Mathf.Max(screenA.x, screenB.x), Mathf.Max(screenA.y, screenB.y));

        bool additive = IsShiftHeld();
        List<RTSVillager> boxed = new List<RTSVillager>();

        RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsInactive.Exclude);
        for (int i = 0; i < all.Length; i++)
        {
            RTSVillager v = all[i];
            if (v == null || !v.IsAlive) continue;

            Vector3 sp = targetCamera.WorldToScreenPoint(v.transform.position);
            if (sp.z > 0f && box.Contains(new Vector2(sp.x, sp.y)))
            {
                boxed.Add(v);
            }
        }

        if (!additive)
        {
            ClearLandmarkSelection();
            SelectUnits(boxed);
            return;
        }

        if (boxed.Count == 0)
        {
            return;
        }

        ClearLandmarkSelection();
        for (int i = 0; i < boxed.Count; i++)
        {
            if (!_selectedUnits.Contains(boxed[i]))
            {
                _selectedUnits.Add(boxed[i]);
                boxed[i].SetSelected(true);
            }
        }

        NotifySelectionChanged();
    }

    private void SelectAllVisibleOfSameType(RTSVillager reference, bool additive)
    {
        List<RTSVillager> matches = new List<RTSVillager>();
        if (additive)
        {
            matches.AddRange(_selectedUnits);
        }

        Rect screenRect = new Rect(0f, 0f, Screen.width, Screen.height);
        RTSVillager[] all = FindObjectsByType<RTSVillager>(FindObjectsInactive.Exclude);
        for (int i = 0; i < all.Length; i++)
        {
            RTSVillager v = all[i];
            if (v == null || !v.IsAlive || matches.Contains(v)) continue;
            if (!IsSameUnitType(reference, v)) continue;

            Vector3 sp = targetCamera.WorldToScreenPoint(v.transform.position);
            if (sp.z > 0f && screenRect.Contains(new Vector2(sp.x, sp.y)))
            {
                matches.Add(v);
            }
        }

        if (!matches.Contains(reference))
        {
            matches.Add(reference);
        }

        SelectUnits(matches);
        InventoryHUD.ShowStatusMessage($"Selected {_selectedUnits.Count} {GetUnitTypeLabel(reference)} on screen", 1.8f);
    }

    /// <summary>
    /// Units match when they share the same weapon branch + mounted state; unspecialized villagers
    /// match other unspecialized villagers (idle villagers only match other idle villagers).
    /// </summary>
    public static bool IsSameUnitType(RTSVillager a, RTSVillager b)
    {
        if (a == null || b == null) return false;
        if (a.CommittedBranch != b.CommittedBranch) return false;
        if (a.CommittedBranch != MilitaryBranch.None)
        {
            return a.IsMounted == b.IsMounted;
        }

        bool aIdle = a.CurrentState == RTSVillager.VillagerState.Idle;
        return !aIdle || b.CurrentState == RTSVillager.VillagerState.Idle;
    }

    public static string GetUnitTypeLabel(RTSVillager v)
    {
        if (v == null) return "units";
        if (v.CommittedBranch != MilitaryBranch.None)
        {
            return v.IsMounted ? $"Mounted {v.CommittedBranch}(s)" : $"{v.CommittedBranch}(s)";
        }

        return v.CurrentState == RTSVillager.VillagerState.Idle ? "idle villager(s)" : "villager(s)";
    }

    private void IssueGroupAttack(EnemyUnit enemy)
    {
        int count = _selectedUnits.Count;
        if (count == 1)
        {
            _selectedUnits[0].CommandAttack(enemy);
            return;
        }

        Vector3 enemyPos = enemy.transform.position;

        // Average approach direction (from enemy toward the selected group).
        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < count; i++) centroid += _selectedUnits[i].transform.position;
        centroid /= count;
        Vector3 approach = centroid - enemyPos;
        approach.y = 0f;
        if (approach.sqrMagnitude < 0.01f) approach = Vector3.back;
        approach.Normalize();
        float baseAngle = Mathf.Atan2(approach.z, approach.x);

        // Spread melee units around the target in a wide arc and ranged units in a tighter firing arc.
        List<RTSVillager> melee = new List<RTSVillager>();
        List<RTSVillager> ranged = new List<RTSVillager>();
        for (int i = 0; i < count; i++)
        {
            RTSVillager v = _selectedUnits[i];
            if (v.combatStats != null && v.combatStats.IsRangedSpecialist) ranged.Add(v);
            else melee.Add(v);
        }

        AssignAttackArc(melee, enemy, enemyPos, baseAngle, Mathf.PI * 1.6f, isRanged: false);
        AssignAttackArc(ranged, enemy, enemyPos, baseAngle, Mathf.PI * 0.7f, isRanged: true);
    }

    private static void AssignAttackArc(List<RTSVillager> group, EnemyUnit enemy, Vector3 enemyPos, float baseAngle, float arcSpan, bool isRanged)
    {
        int n = group.Count;
        if (n == 0) return;

        List<Vector3> offsets = new List<Vector3>(n);
        for (int i = 0; i < n; i++)
        {
            float t = n == 1 ? 0.5f : (float)i / (n - 1);
            float angle = baseAngle + (t - 0.5f) * arcSpan;
            offsets.Add(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
        }

        // Greedy nearest-slot assignment keeps paths from crossing.
        List<RTSVillager> remaining = new List<RTSVillager>(group);
        for (int s = 0; s < offsets.Count && remaining.Count > 0; s++)
        {
            int bestIdx = 0;
            float bestSq = float.MaxValue;
            Vector3 dirSlot = offsets[s];
            for (int u = 0; u < remaining.Count; u++)
            {
                float range = remaining[u].combatStats != null ? remaining[u].combatStats.AttackRange : 1.85f;
                Vector3 slotPos = enemyPos + dirSlot * range;
                float dSq = (remaining[u].transform.position - slotPos).sqrMagnitude;
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    bestIdx = u;
                }
            }

            RTSVillager unit = remaining[bestIdx];
            remaining.RemoveAt(bestIdx);

            float unitRange = unit.combatStats != null ? unit.combatStats.AttackRange : 1.85f;
            float radius = isRanged
                ? Mathf.Max(2f, unitRange * 0.75f)
                : Mathf.Clamp(unitRange * 0.7f, 0.9f, 1.4f);
            unit.CommandAttack(enemy, dirSlot * radius);
        }
    }

    private void IssueGroupMove(Vector3 target)
    {
        int count = _selectedUnits.Count;
        if (count == 1)
        {
            _selectedUnits[0].CommandMoveTo(target);
            return;
        }

        // Face formation along the march direction (group centroid -> target).
        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < count; i++) centroid += _selectedUnits[i].transform.position;
        centroid /= count;
        Vector3 forward = target - centroid;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.04f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

        // Compact grid: wider than deep (e.g. 9 units -> 4 wide x 3 deep).
        int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count * 1.6f)));
        columns = Mathf.Min(columns, count);
        int rows = Mathf.CeilToInt(count / (float)columns);
        float spacing = Mathf.Max(multiUnitSpreadRadius, formationSpacing);

        List<Vector3> slots = new List<Vector3>(count);
        for (int r = 0; r < rows; r++)
        {
            int inRow = Mathf.Min(columns, count - r * columns);
            float rowStart = -(inRow - 1) * spacing * 0.5f;
            for (int c = 0; c < inRow; c++)
            {
                Vector3 slot = target + right * (rowStart + c * spacing) - forward * (r * spacing);
                slot.y = TerrainUtility.SampleHeight(slot);
                slots.Add(slot);
            }
        }

        // Greedy nearest assignment: each slot (front rank first) takes the closest remaining unit.
        List<RTSVillager> remaining = new List<RTSVillager>(_selectedUnits);
        for (int s = 0; s < slots.Count && remaining.Count > 0; s++)
        {
            int bestIdx = 0;
            float bestSq = float.MaxValue;
            for (int u = 0; u < remaining.Count; u++)
            {
                float dSq = (remaining[u].transform.position - slots[s]).sqrMagnitude;
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    bestIdx = u;
                }
            }

            remaining[bestIdx].CommandMoveTo(slots[s]);
            remaining.RemoveAt(bestIdx);
        }
    }

    private void OnGUI()
    {
        if (!_isBoxDragging)
        {
            return;
        }

        if (_whiteTex == null)
        {
            _whiteTex = new Texture2D(1, 1);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
        }

        float xMin = Mathf.Min(_dragStartScreen.x, _dragCurrentScreen.x);
        float xMax = Mathf.Max(_dragStartScreen.x, _dragCurrentScreen.x);
        float yMin = Mathf.Min(_dragStartScreen.y, _dragCurrentScreen.y);
        float yMax = Mathf.Max(_dragStartScreen.y, _dragCurrentScreen.y);

        // Convert from Input System (bottom-left origin) to GUI (top-left origin).
        Rect r = new Rect(xMin, Screen.height - yMax, xMax - xMin, yMax - yMin);

        Color prev = GUI.color;
        GUI.color = marqueeFillColor;
        GUI.DrawTexture(r, _whiteTex);
        GUI.color = marqueeBorderColor;
        const float b = 1.5f;
        GUI.DrawTexture(new Rect(r.xMin, r.yMin, r.width, b), _whiteTex);
        GUI.DrawTexture(new Rect(r.xMin, r.yMax - b, r.width, b), _whiteTex);
        GUI.DrawTexture(new Rect(r.xMin, r.yMin, b, r.height), _whiteTex);
        GUI.DrawTexture(new Rect(r.xMax - b, r.yMin, b, r.height), _whiteTex);
        GUI.color = prev;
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
            if (_selectedUnits[i] == null || !_selectedUnits[i].IsAlive || !_selectedUnits[i].gameObject.activeInHierarchy)
            {
                if (_selectedUnits[i] != null) _selectedUnits[i].SetSelected(false);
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
