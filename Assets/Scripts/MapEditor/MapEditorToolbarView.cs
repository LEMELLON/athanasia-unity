using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.MapEditor
{
    /// <summary>
    /// Parchment-styled left toolbar for the 4-stage ATHANASIA Map Editor:
    /// Stage tabs (Build Map, Place Locations, Create Path, Test & Publish),
    /// contextual tool buttons, tile/realm brushes, Auto-Trace, and Undo/Redo/Reset.
    /// </summary>
    [DisallowMultipleComponent]
    public class MapEditorToolbarView : MonoBehaviour
    {
        [SerializeField] private AthanasiaThemeSO theme;

        private MapEditorController _controller;
        private bool _built;

        private readonly Dictionary<EditorStage, Button> _stageButtons = new Dictionary<EditorStage, Button>();
        private readonly Dictionary<MapEditorTool, Button> _toolButtons = new Dictionary<MapEditorTool, Button>();
        private readonly Dictionary<GameplayTileType, Button> _tileBrushButtons = new Dictionary<GameplayTileType, Button>();
        private readonly Dictionary<string, Button> _realmBrushButtons = new Dictionary<string, Button>();

        private RectTransform _buildSection;
        private RectTransform _locationsSection;
        private RectTransform _pathSection;
        private RectTransform _publishSection;

        private Button _undoButton;
        private Button _redoButton;
        private Button _resetCanonicalButton;
        private Button _autoTraceButton;
        private Button _removeLastEdgeButton;
        private Button _newStarterButton;

        public void EnsureBuilt(AthanasiaThemeSO overrideTheme = null)
        {
            if (overrideTheme != null)
            {
                theme = overrideTheme;
            }
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
                theme.ApplyCanonicalPalette();
            }

            if (_built)
            {
                return;
            }

            RectTransform rect = transform as RectTransform;
            if (rect == null)
            {
                rect = gameObject.AddComponent<RectTransform>();
            }
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.offsetMin = new Vector2(0f, 0f);
            rect.offsetMax = new Vector2(290f, -64f);

            Image panelBg = gameObject.GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            panelBg.color = AthanasiaThemeSO.WithAlpha(theme.ParchmentBase, 0.96f);

            VerticalLayoutGroup rootLayout = gameObject.GetComponent<VerticalLayoutGroup>() ?? gameObject.AddComponent<VerticalLayoutGroup>();
            rootLayout.padding = new RectOffset(12, 12, 12, 12);
            rootLayout.spacing = 8f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = false;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            CreateSectionLabel(transform, "STAGE");

            var stageGrid = CreateContainer("StageTabs", transform, 100f);
            GridLayoutGroup grid = stageGrid.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(128f, 44f);
            grid.spacing = new Vector2(6f, 6f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;

            AddStageButton(stageGrid, EditorStage.build_map, "1. Build Map");
            AddStageButton(stageGrid, EditorStage.place_locations, "2. Locations");
            AddStageButton(stageGrid, EditorStage.create_path, "3. Path");
            AddStageButton(stageGrid, EditorStage.test_publish, "4. Publish");

            // Stage 1: Build Map
            _buildSection = CreateVerticalSection("BuildToolsSection", transform);
            CreateSectionLabel(_buildSection, "BUILD TOOLS");
            AddToolButton(_buildSection, MapEditorTool.PaintTile, "Paint Tile & Realm");
            AddToolButton(_buildSection, MapEditorTool.AddTriangle, "Add Triangle (+)");
            AddToolButton(_buildSection, MapEditorTool.RemoveTriangle, "Remove Triangle (-)");
            AddToolButton(_buildSection, MapEditorTool.Inspect, "Select / Inspect");

            CreateSectionLabel(_buildSection, "TILE TYPE BRUSH");
            var tileRow = CreateContainer("TileBrushGrid", _buildSection, 96f);
            GridLayoutGroup tileGrid = tileRow.gameObject.AddComponent<GridLayoutGroup>();
            tileGrid.cellSize = new Vector2(128f, 44f);
            tileGrid.spacing = new Vector2(6f, 6f);
            tileGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            tileGrid.constraintCount = 2;
            AddTileBrushButton(tileRow, GameplayTileType.daan, "Daan");
            AddTileBrushButton(tileRow, GameplayTileType.pagsubok, "Pagsubok");
            AddTileBrushButton(tileRow, GameplayTileType.kapalaran, "Kapalaran");
            AddTileBrushButton(tileRow, GameplayTileType.ordinary, "Ordinary");

            CreateSectionLabel(_buildSection, "REALM BRUSH");
            var realmRow = CreateContainer("RealmBrushGrid", _buildSection, 96f);
            GridLayoutGroup realmGrid = realmRow.gameObject.AddComponent<GridLayoutGroup>();
            realmGrid.cellSize = new Vector2(128f, 44f);
            realmGrid.spacing = new Vector2(6f, 6f);
            realmGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            realmGrid.constraintCount = 2;
            AddRealmBrushButton(realmRow, "realm_talvaris", "Talvaris");
            AddRealmBrushButton(realmRow, "realm_alabarya", "Liyabarya");
            AddRealmBrushButton(realmRow, "realm_alonawon", "Alonawon");
            AddRealmBrushButton(realmRow, "realm_himaraya", "Himaraya");

            // Stage 2: Place Locations
            _locationsSection = CreateVerticalSection("LocationsSection", transform);
            CreateSectionLabel(_locationsSection, "GATE PLACEMENT");
            AddToolButton(_locationsSection, MapEditorTool.PlaceGuardianGate, "Place Guardian Gate");
            AddToolButton(_locationsSection, MapEditorTool.RelocateGate, "Relocate Selected Gate");
            AddToolButton(_locationsSection, MapEditorTool.Inspect, "Select Gate / Tile");

            // Stage 3: Create Path
            _pathSection = CreateVerticalSection("PathSection", transform);
            CreateSectionLabel(_pathSection, "ROUTE TOOLS");
            AddToolButton(_pathSection, MapEditorTool.DrawPath, "Draw Route Edge");
            AddToolButton(_pathSection, MapEditorTool.ErasePathEdge, "Erase Edge on Tile");
            _removeLastEdgeButton = CreateActionButton(_pathSection, "Remove Last Edge", () => _controller?.RemoveLastRouteEdge());
            _autoTraceButton = CreateActionButton(_pathSection, "Auto-Trace Simple Path", () => _controller?.RunAutoTrace(), theme.AntiqueGold, theme.InkSepia);

            // Stage 4: Test & Publish
            _publishSection = CreateVerticalSection("PublishSection", transform);
            CreateSectionLabel(_publishSection, "MAP PRESETS");
            _resetCanonicalButton = CreateActionButton(_publishSection, "Load Canonical Map", () => _controller?.LoadCanonicalMap());
            _newStarterButton = CreateActionButton(_publishSection, "New Starter Map", () => _controller?.LoadStarterMap());

            // Bottom Undo / Redo
            CreateSectionLabel(transform, "HISTORY");
            var historyRow = CreateContainer("HistoryRow", transform, 46f);
            HorizontalLayoutGroup hLayout = historyRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = 6f;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = true;
            _undoButton = CreateActionButton(historyRow, "Undo", () => _controller?.Undo());
            _redoButton = CreateActionButton(historyRow, "Redo", () => _controller?.Redo());

            _built = true;
        }

        public void Bind(MapEditorController controller)
        {
            _controller = controller;
            Refresh(controller);
        }

        public void Refresh(MapEditorController controller)
        {
            if (!_built || controller == null)
            {
                return;
            }

            _controller = controller;

            _buildSection.gameObject.SetActive(controller.CurrentStage == EditorStage.build_map);
            _locationsSection.gameObject.SetActive(controller.CurrentStage == EditorStage.place_locations);
            _pathSection.gameObject.SetActive(controller.CurrentStage == EditorStage.create_path);
            _publishSection.gameObject.SetActive(controller.CurrentStage == EditorStage.test_publish);

            foreach (KeyValuePair<EditorStage, Button> kvp in _stageButtons)
            {
                SetButtonSelected(kvp.Value, kvp.Key == controller.CurrentStage);
            }

            foreach (KeyValuePair<MapEditorTool, Button> kvp in _toolButtons)
            {
                SetButtonSelected(kvp.Value, kvp.Key == controller.ActiveTool);
            }

            foreach (KeyValuePair<GameplayTileType, Button> kvp in _tileBrushButtons)
            {
                SetButtonSelected(kvp.Value, kvp.Key == controller.BrushTileType);
            }

            foreach (KeyValuePair<string, Button> kvp in _realmBrushButtons)
            {
                SetButtonSelected(kvp.Value, kvp.Key == controller.BrushRealmId);
            }

            if (_undoButton != null) _undoButton.interactable = controller.CanUndo;
            if (_redoButton != null) _redoButton.interactable = controller.CanRedo;
        }

        private void AddStageButton(RectTransform parent, EditorStage stage, string label)
        {
            Button btn = CreateActionButton(parent, label, () => _controller?.SetStage(stage));
            _stageButtons[stage] = btn;
        }

        private void AddToolButton(RectTransform parent, MapEditorTool tool, string label)
        {
            Button btn = CreateActionButton(parent, label, () => _controller?.SetTool(tool));
            _toolButtons[tool] = btn;
        }

        private void AddTileBrushButton(RectTransform parent, GameplayTileType tileType, string label)
        {
            Button btn = CreateActionButton(parent, label, () => _controller?.SetBrushTileType(tileType));
            _tileBrushButtons[tileType] = btn;
        }

        private void AddRealmBrushButton(RectTransform parent, string realmId, string label)
        {
            Button btn = CreateActionButton(parent, label, () => _controller?.SetBrushRealm(realmId));
            _realmBrushButtons[realmId] = btn;
        }

        private void SetButtonSelected(Button btn, bool selected)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            TMP_Text txt = btn.GetComponentInChildren<TMP_Text>();
            if (img != null)
            {
                img.color = selected ? theme.AntiqueGold : theme.ParchmentLight;
            }
            if (txt != null)
            {
                txt.color = theme.InkSepia;
                txt.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
            }
        }

        private RectTransform CreateVerticalSection(string name, Transform parent)
        {
            RectTransform rt = CreateContainer(name, parent, 0f);
            VerticalLayoutGroup vlg = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            ContentSizeFitter fitter = rt.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return rt;
        }

        private RectTransform CreateContainer(string name, Transform parent, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            if (height > 0f)
            {
                LayoutElement le = go.AddComponent<LayoutElement>();
                le.preferredHeight = height;
                le.minHeight = height;
            }
            return rt;
        }

        private void CreateSectionLabel(Transform parent, string text)
        {
            var go = new GameObject("Section_" + text, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 22f;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = 12f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = theme.InkSepia;
            tmp.alignment = TextAlignmentOptions.BottomLeft;
        }

        private Button CreateActionButton(
            Transform parent,
            string label,
            Action onClick,
            Color? bgColor = null,
            Color? textColor = null)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            LayoutElement le = go.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 44f;

            var img = go.GetComponent<Image>();
            img.color = bgColor ?? theme.ParchmentLight;

            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = new Vector2(6f, 2f);
            txtRect.offsetMax = new Vector2(-6f, -2f);

            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 14f;
            tmp.color = textColor ?? theme.InkSepia;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;

            return btn;
        }
    }
}
