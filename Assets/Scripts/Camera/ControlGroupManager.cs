using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Classic RTS Control Groups (Ctrl+1..9 assign, 1..9 select, Shift+1..9 add, double-tap 1..9 focus camera).
/// Tracks both RTSVillager and PlayerSiegeUnit instances, automatically pruning dead/destroyed units,
/// and stays out of the way when Build Menu, Road Painting, Tech Tree, or Settings Menu are active.
/// </summary>
public class ControlGroupManager : MonoBehaviour
{
    public static ControlGroupManager Instance { get; private set; }

    private sealed class GroupSlot
    {
        public readonly List<RTSVillager> Villagers = new List<RTSVillager>(16);
        public readonly List<PlayerSiegeUnit> SiegeUnits = new List<PlayerSiegeUnit>(4);

        public void Prune()
        {
            for (int i = Villagers.Count - 1; i >= 0; i--)
            {
                if (Villagers[i] == null || !Villagers[i].IsAlive)
                {
                    Villagers.RemoveAt(i);
                }
            }
            for (int i = SiegeUnits.Count - 1; i >= 0; i--)
            {
                if (SiegeUnits[i] == null || !SiegeUnits[i].IsAlive)
                {
                    SiegeUnits.RemoveAt(i);
                }
            }
        }

        public int Count
        {
            get
            {
                Prune();
                return Villagers.Count + SiegeUnits.Count;
            }
        }
    }

    private readonly GroupSlot[] _groups = new GroupSlot[10]; // 1..9 used
    private int _lastTappedGroup = -1;
    private float _lastTapTime = -10f;
    private const float DoubleTapSeconds = 0.38f;

    private RTSUnitSelector _cachedSelector;
    private RTSCameraController _cachedCamera;

    private static readonly Key[] DigitKeys =
    {
        Key.None,
        Key.Digit1, Key.Digit2, Key.Digit3,
        Key.Digit4, Key.Digit5, Key.Digit6,
        Key.Digit7, Key.Digit8, Key.Digit9
    };

    public static ControlGroupManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        ControlGroupManager existing = FindAnyObjectByType<ControlGroupManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<ControlGroupManager>();
        return new GameObject("ControlGroupManager").AddComponent<ControlGroupManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        for (int i = 0; i < _groups.Length; i++)
        {
            _groups[i] = new GroupSlot();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (TitleScreenHUD.IsTitleActive ||
            SettingsMenuHUD.IsMenuOpen ||
            BuildingPlacer.IsAnyPlacing ||
            DirtRoadSystem.IsPaintingRoads ||
            (TechTreeHUD.Instance != null && TechTreeHUD.Instance.IsOpen))
        {
            return;
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        bool ctrlHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
        bool shiftHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

        for (int slot = 1; slot <= 9; slot++)
        {
            if (!kb[DigitKeys[slot]].wasPressedThisFrame) continue;

            if (ctrlHeld)
            {
                AssignCurrentSelectionToGroup(slot);
            }
            else
            {
                bool isDoubleTap = (_lastTappedGroup == slot) && (Time.unscaledTime - _lastTapTime <= DoubleTapSeconds);
                _lastTappedGroup = slot;
                _lastTapTime = Time.unscaledTime;
                SelectGroup(slot, additive: shiftHeld, focusCamera: isDoubleTap);
            }
            break;
        }
    }

    public int GetGroupCount(int slot)
    {
        if (slot < 1 || slot > 9 || _groups[slot] == null) return 0;
        return _groups[slot].Count;
    }

    public bool HasAnyNonEmptyGroup()
    {
        for (int i = 1; i <= 9; i++)
        {
            if (_groups[i] != null && _groups[i].Count > 0) return true;
        }
        return false;
    }

    public void AssignCurrentSelectionToGroup(int slot)
    {
        if (slot < 1 || slot > 9) return;
        ResolveRefs();
        if (_cachedSelector == null) return;

        GroupSlot g = _groups[slot];
        g.Villagers.Clear();
        g.SiegeUnits.Clear();

        IReadOnlyList<RTSVillager> selV = _cachedSelector.SelectedUnits;
        for (int i = 0; i < selV.Count; i++)
        {
            if (selV[i] != null && selV[i].IsAlive) g.Villagers.Add(selV[i]);
        }

        IReadOnlyList<PlayerSiegeUnit> selS = _cachedSelector.SelectedSiegeUnits;
        for (int i = 0; i < selS.Count; i++)
        {
            if (selS[i] != null && selS[i].IsAlive) g.SiegeUnits.Add(selS[i]);
        }

        int total = g.Count;
        if (total > 0)
        {
            InventoryHUD.ShowStatusMessage($"Control Group [{slot}] set ({total} unit{(total == 1 ? "" : "s")}).", 1.8f);
        }
        else
        {
            InventoryHUD.ShowStatusMessage($"Control Group [{slot}] cleared.", 1.5f);
        }
    }

    public void SelectGroup(int slot, bool additive, bool focusCamera)
    {
        if (slot < 1 || slot > 9) return;
        ResolveRefs();
        if (_cachedSelector == null) return;

        GroupSlot g = _groups[slot];
        g.Prune();
        if (g.Villagers.Count == 0 && g.SiegeUnits.Count == 0) return;

        _cachedSelector.SelectUnitsAndSiege(g.Villagers, g.SiegeUnits, additive);

        if (focusCamera && _cachedCamera != null)
        {
            Vector3 sum = Vector3.zero;
            int cnt = 0;
            for (int i = 0; i < g.Villagers.Count; i++)
            {
                sum += g.Villagers[i].transform.position;
                cnt++;
            }
            for (int i = 0; i < g.SiegeUnits.Count; i++)
            {
                sum += g.SiegeUnits[i].transform.position;
                cnt++;
            }
            if (cnt > 0)
            {
                _cachedCamera.FocusOnPosition(sum / cnt);
            }
        }
    }

    private void ResolveRefs()
    {
        if (_cachedSelector == null) _cachedSelector = FindAnyObjectByType<RTSUnitSelector>();
        if (_cachedCamera == null) _cachedCamera = FindAnyObjectByType<RTSCameraController>();
    }
}
