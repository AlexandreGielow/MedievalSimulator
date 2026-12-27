using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Minimal bottom-center Build Bar HUD displaying all available BuildingDefinitions
/// and entering placement mode when clicked.
/// </summary>
public class BuildBarHUD : MonoBehaviour
{
    private static readonly List<Rect> ActiveBarRects = new List<Rect>(2);

    [Header("References")]
    public BuildingPlacer buildingPlacer;
    public Inventory stockpileInventory;

    [Header("Starter Buildings")]
    public List<BuildingDefinition> buildings = new List<BuildingDefinition>();

    private GUIStyle _barStyle;
    private GUIStyle _buttonStyle;
    private GUIStyle _activeButtonStyle;
    private GUIStyle _hintStyle;
    private Texture2D _barBgTex;
    private Texture2D _activeBtnTex;

    public static bool IsPointerOverHUD(Vector2 screenPosition)
    {
        Vector2 guiPos = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        for (int i = 0; i < ActiveBarRects.Count; i++)
        {
            if (ActiveBarRects[i].Contains(guiPos))
            {
                return true;
            }
        }

        return false;
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void Start()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        ActiveBarRects.Clear();
    }

    private void OnDestroy()
    {
        if (_barBgTex != null)
        {
            Destroy(_barBgTex);
        }

        if (_activeBtnTex != null)
        {
            Destroy(_activeBtnTex);
        }
    }

    private void ResolveReferences()
    {
        if (buildingPlacer == null)
        {
            buildingPlacer = FindFirstObjectByType<BuildingPlacer>();
        }

        if (stockpileInventory == null)
        {
            GameObject wp = GameObject.Find("Woodpile");
            if (wp != null)
            {
                stockpileInventory = wp.GetComponent<Inventory>();
            }
        }
    }

    private void OnGUI()
    {
        if (buildings == null || buildings.Count == 0)
        {
            return;
        }

        EnsureStyles();
        ActiveBarRects.Clear();

        const float buttonHeight = 42f;
        const float spacing = 6f;
        const float padding = 10f;

        int count = buildings.Count;
        float maxBarWidth = Mathf.Max(320f, Screen.width - 32f);
        float singleRowBtnW = Mathf.Min(136f, (maxBarWidth - padding * 2f - (count - 1) * spacing) / count);

        int rows = (singleRowBtnW < 108f && count > 5) ? 2 : 1;
        int cols = rows == 1 ? count : Mathf.CeilToInt(count * 0.5f);
        float buttonWidth = Mathf.Min(136f, (maxBarWidth - padding * 2f - (cols - 1) * spacing) / cols);

        float barWidth = cols * buttonWidth + (cols - 1) * spacing + padding * 2f;
        float barHeight = rows * buttonHeight + (rows - 1) * spacing + padding * 2f;
        float barX = (Screen.width - barWidth) * 0.5f;
        float barY = Screen.height - barHeight - 16f;

        Rect barRect = new Rect(barX, barY, barWidth, barHeight);
        ActiveBarRects.Add(barRect);
        GUI.Box(barRect, GUIContent.none, _barStyle);

        for (int i = 0; i < count; i++)
        {
            BuildingDefinition def = buildings[i];
            if (def == null)
            {
                continue;
            }

            int row = i / cols;
            int col = i % cols;
            int itemsInRow = (row == rows - 1) ? (count - row * cols) : cols;
            float rowContentWidth = itemsInRow * buttonWidth + (itemsInRow - 1) * spacing;
            float rowStartX = barX + (barWidth - rowContentWidth) * 0.5f;

            float bx = rowStartX + col * (buttonWidth + spacing);
            float by = barY + padding + row * (buttonHeight + spacing);
            Rect btnRect = new Rect(bx, by, buttonWidth, buttonHeight);

            bool isSelected = buildingPlacer != null && buildingPlacer.ActiveBuilding == def;
            bool canAfford = def.CanAfford(stockpileInventory);

            string label = $"{def.buildingName}\n({def.GetCostLabel()})";

            Color prevColor = GUI.contentColor;
            GUI.contentColor = canAfford
                ? new Color(0.98f, 0.94f, 0.84f, 1f)
                : new Color(0.85f, 0.62f, 0.58f, 0.85f);

            GUIStyle style = isSelected ? _activeButtonStyle : _buttonStyle;
            if (GUI.Button(btnRect, label, style))
            {
                if (buildingPlacer != null)
                {
                    if (isSelected)
                    {
                        buildingPlacer.CancelPlacement();
                    }
                    else
                    {
                        buildingPlacer.BeginPlacement(def);
                    }
                }
            }

            GUI.contentColor = prevColor;
        }

        if (buildingPlacer != null && buildingPlacer.IsPlacing)
        {
            const float hintWidth = 610f;
            const float hintHeight = 28f;
            Rect hintRect = new Rect((Screen.width - hintWidth) * 0.5f, barY - hintHeight - 8f, hintWidth, hintHeight);
            ActiveBarRects.Add(hintRect);

            GUI.Box(hintRect, GUIContent.none, _barStyle);
            string hintText = $"Placing {buildingPlacer.ActiveBuilding.buildingName}  |  Left-Click: Place  |  Scroll: Rotate (15°)  |  R: 90°  |  Right-Click / Esc: Cancel";
            GUI.Label(hintRect, hintText, _hintStyle);
        }
    }

    private void EnsureStyles()
    {
        if (_barBgTex == null)
        {
            _barBgTex = new Texture2D(1, 1);
            _barBgTex.SetPixel(0, 0, new Color(0.11f, 0.09f, 0.07f, 0.84f));
            _barBgTex.Apply();
        }

        if (_activeBtnTex == null)
        {
            _activeBtnTex = new Texture2D(1, 1);
            _activeBtnTex.SetPixel(0, 0, new Color(0.24f, 0.45f, 0.25f, 0.92f));
            _activeBtnTex.Apply();
        }

        if (_barStyle == null)
        {
            _barStyle = new GUIStyle(GUI.skin.box);
            _barStyle.normal.background = _barBgTex;
        }

        if (_buttonStyle == null)
        {
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
        }

        if (_activeButtonStyle == null)
        {
            _activeButtonStyle = new GUIStyle(_buttonStyle);
            _activeButtonStyle.normal.background = _activeBtnTex;
            _activeButtonStyle.hover.background = _activeBtnTex;
        }

        if (_hintStyle == null)
        {
            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _hintStyle.normal.textColor = new Color(0.95f, 0.91f, 0.78f, 1f);
        }
    }
}
