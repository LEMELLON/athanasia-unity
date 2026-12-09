using System;
using System.Collections.Generic;
using System.IO;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.MapEditor
{
    /// <summary>
    /// Parchment-styled right inspector for ATHANASIA Map Editor:
    /// Displays selected tile/gate properties, live validation error/warning list,
    /// custom map JSON save/load controls & file list, and "Play This Map" button.
    /// </summary>
    [DisallowMultipleComponent]
    public class MapEditorInspectorView : MonoBehaviour
    {
        [SerializeField] private AthanasiaThemeSO theme;

        private MapEditorController _controller;
        private bool _built;

        private TMP_Text _selectionHeaderText;
        private TMP_Text _selectionBodyText;
        private Button _deleteGateButton;

        private TMP_Text _validationHeaderText;
        private RectTransform _validationListContainer;

        private TMP_InputField _fileNameInput;
        private Button _saveJsonButton;
        private Button _loadCanonicalButton;
        private RectTransform _customFilesContainer;

        private Button _playMapButton;
        private TMP_Text _playMapButtonLabel;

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
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.offsetMin = new Vector2(-370f, 0f);
            rect.offsetMax = new Vector2(0f, -64f);

            Image panelBg = gameObject.GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            panelBg.color = AthanasiaThemeSO.WithAlpha(theme.ParchmentBase, 0.96f);

            VerticalLayoutGroup rootLayout = gameObject.GetComponent<VerticalLayoutGroup>() ?? gameObject.AddComponent<VerticalLayoutGroup>();
            rootLayout.padding = new RectOffset(14, 14, 12, 12);
            rootLayout.spacing = 8f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = false;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            // 1. Selection Properties
            _selectionHeaderText = CreateLabel(transform, "SELECTION", 13f, FontStyles.Bold, theme.InkSepia, 22f);
            _selectionBodyText = CreateLabel(transform, "Click a tile or gate to inspect.", 13f, FontStyles.Normal, theme.InkSepia, 86f);
            _deleteGateButton = CreateButton(transform, "Delete Selected Gate", () =>
            {
                if (_controller != null && !string.IsNullOrEmpty(_controller.SelectedGateId))
                {
                    _controller.DeleteGate(_controller.SelectedGateId);
                }
            }, theme.TilePagsubok, theme.ParchmentLight);
            _deleteGateButton.gameObject.SetActive(false);

            // 2. Live Validation
            _validationHeaderText = CreateLabel(transform, "VALIDATION", 13f, FontStyles.Bold, theme.InkSepia, 22f);
            _validationListContainer = CreateVerticalBox("ValidationList", transform, 160f);

            // 3. Save / Load Custom JSON
            CreateLabel(transform, "CUSTOM MAPS (JSON)", 13f, FontStyles.Bold, theme.InkSepia, 22f);
            _fileNameInput = CreateInputField(transform, "custom_athanasia_map");

            var saveRow = new GameObject("SaveLoadRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            saveRow.transform.SetParent(transform, false);
            var saveRowLe = saveRow.AddComponent<LayoutElement>();
            saveRowLe.minHeight = 44f;
            saveRowLe.preferredHeight = 44f;
            var saveHlg = saveRow.GetComponent<HorizontalLayoutGroup>();
            saveHlg.spacing = 6f;
            saveHlg.childControlWidth = true;
            saveHlg.childControlHeight = true;
            saveHlg.childForceExpandWidth = true;

            _saveJsonButton = CreateButton(saveRow.transform, "Save JSON", () =>
            {
                if (_controller != null)
                {
                    string name = _fileNameInput != null ? _fileNameInput.text : "custom_athanasia_map";
                    _controller.SaveMapToJson(name);
                }
            });
            _loadCanonicalButton = CreateButton(saveRow.transform, "Load Canonical", () => _controller?.LoadCanonicalMap());

            _customFilesContainer = CreateVerticalBox("CustomMapFiles", transform, 140f);

            // 4. Play This Map
            _playMapButton = CreateButton(transform, "Play This Map", () => _controller?.RequestPlayMap(), theme.AntiqueGold, theme.InkSepia);
            _playMapButtonLabel = _playMapButton.GetComponentInChildren<TMP_Text>();

            _built = true;
        }

        public void Bind(MapEditorController controller)
        {
            _controller = controller;
            Refresh(controller, controller != null ? controller.GetValidationIssues() : null);
        }

        public void Refresh(MapEditorController controller, List<ValidationIssue> issues)
        {
            if (!_built || controller == null)
            {
                return;
            }

            _controller = controller;
            RefreshSelection(controller);
            RefreshValidation(issues ?? controller.GetValidationIssues());
            RefreshCustomFiles(controller);
        }

        private void RefreshSelection(MapEditorController controller)
        {
            MapDefinition map = controller.CurrentMap;
            if (map == null)
            {
                _selectionBodyText.text = "No map loaded.";
                _deleteGateButton.gameObject.SetActive(false);
                return;
            }

            Gate selectedGate = !string.IsNullOrEmpty(controller.SelectedGateId)
                ? map.Gates.Find(g => g.Id == controller.SelectedGateId)
                : null;

            TriangleTile selectedTile = !string.IsNullOrEmpty(controller.SelectedTileId)
                ? map.TriangleTiles.Find(t => t.Id == controller.SelectedTileId)
                : null;

            if (selectedGate != null)
            {
                _selectionHeaderText.text = $"GATE: {selectedGate.Name}";
                _selectionBodyText.text =
                    $"Kind: {selectedGate.Kind}\n" +
                    $"Center: {selectedGate.CenterVertexId}\n" +
                    $"Realms: {selectedGate.RealmFromId ?? "-"} -> {selectedGate.RealmToId ?? "-"}\n" +
                    $"Triangles: {selectedGate.TriangleTileIds.Count}";
                _deleteGateButton.gameObject.SetActive(selectedGate.Kind == GateKind.guardian_gate);
                return;
            }

            _deleteGateButton.gameObject.SetActive(false);
            if (selectedTile != null)
            {
                _selectionHeaderText.text = $"TILE: {selectedTile.Id}";
                int neighborCount = map.Adjacency != null && map.Adjacency.TryGetValue(selectedTile.Id, out List<string> n) ? n.Count : 0;
                _selectionBodyText.text =
                    $"Type: {selectedTile.TileType} | Realm: {selectedTile.RealmId ?? "none"}\n" +
                    $"Lattice: ({selectedTile.Lattice?.Q}, {selectedTile.Lattice?.R}) {selectedTile.Orientation}\n" +
                    $"Neighbors: {neighborCount} | Routes: {selectedTile.RouteIds.Count}";
                return;
            }

            int routeCount = map.Routes.Count > 0 ? map.Routes[0].TileIds.Count : 0;
            _selectionHeaderText.text = "MAP OVERVIEW";
            _selectionBodyText.text =
                $"Tiles: {map.TriangleTiles.Count} | Gates: {map.Gates.Count}\n" +
                $"Active Route Waypoints: {routeCount}\n" +
                $"Version: v{map.Version}";
        }

        private void RefreshValidation(List<ValidationIssue> issues)
        {
            ClearChildren(_validationListContainer);

            int errors = 0;
            int warnings = 0;
            foreach (ValidationIssue issue in issues)
            {
                if (issue.Severity == ValidationSeverity.error) errors++;
                else if (issue.Severity == ValidationSeverity.warning) warnings++;
            }

            _validationHeaderText.text = $"VALIDATION ({errors} Errors, {warnings} Warnings)";

            if (issues.Count == 0)
            {
                CreateLabel(_validationListContainer, "All invariants passed. Ready to publish!", 13f, FontStyles.Bold, theme.Talvaris, 34f);
            }
            else
            {
                int limit = Mathf.Min(issues.Count, 5);
                for (int i = 0; i < limit; i++)
                {
                    ValidationIssue issue = issues[i];
                    Color c = issue.Severity == ValidationSeverity.error ? theme.TilePagsubok : theme.InkSepia;
                    string prefix = issue.Severity == ValidationSeverity.error ? "[ERR] " : "[WARN] ";
                    CreateLabel(_validationListContainer, prefix + issue.Message, 12f, FontStyles.Normal, c, 28f);
                }
            }

            if (_playMapButton != null)
            {
                _playMapButton.interactable = errors == 0;
                Image img = _playMapButton.GetComponent<Image>();
                if (img != null)
                {
                    img.color = errors == 0 ? theme.AntiqueGold : AthanasiaThemeSO.WithAlpha(theme.ParchmentDark, 0.5f);
                }
                if (_playMapButtonLabel != null)
                {
                    _playMapButtonLabel.text = errors == 0 ? "Play This Map" : $"Fix {errors} Error(s) to Play";
                }
            }
        }

        private void RefreshCustomFiles(MapEditorController controller)
        {
            ClearChildren(_customFilesContainer);
            List<string> files = controller.GetSavedCustomMapPaths();
            if (files.Count == 0)
            {
                CreateLabel(_customFilesContainer, "No saved custom maps yet.", 12f, FontStyles.Italic, theme.ParchmentDark, 28f);
                return;
            }

            int limit = Mathf.Min(files.Count, 3);
            for (int i = 0; i < limit; i++)
            {
                string path = files[i];
                string fileName = Path.GetFileName(path);
                CreateButton(_customFilesContainer, $"Load: {fileName}", () => _controller?.LoadMapFromJson(path));
            }
        }

        private static void ClearChildren(RectTransform container)
        {
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                Destroy(container.GetChild(i).gameObject);
            }
        }

        private RectTransform CreateVerticalBox(string name, Transform parent, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;

            go.GetComponent<Image>().color = AthanasiaThemeSO.WithAlpha(theme.ParchmentLight, 0.7f);
            var vlg = go.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 6, 6);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return go.GetComponent<RectTransform>();
        }

        private TMP_Text CreateLabel(Transform parent, string text, float fontSize, FontStyles style, Color color, float height)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return tmp;
        }

        private TMP_InputField CreateInputField(Transform parent, string defaultText)
        {
            var go = new GameObject("FileNameInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 44f;
            go.GetComponent<Image>().color = Color.white;

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            var taRect = textArea.GetComponent<RectTransform>();
            taRect.anchorMin = Vector2.zero;
            taRect.anchorMax = Vector2.one;
            taRect.offsetMin = new Vector2(8f, 4f);
            taRect.offsetMax = new Vector2(-8f, -4f);

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(taRect, false);
            var tRect = textGo.GetComponent<RectTransform>();
            tRect.anchorMin = Vector2.zero;
            tRect.anchorMax = Vector2.one;
            tRect.offsetMin = Vector2.zero;
            tRect.offsetMax = Vector2.zero;

            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.fontSize = 14f;
            tmp.color = theme.InkSepia;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;

            var input = go.GetComponent<TMP_InputField>();
            input.textViewport = taRect;
            input.textComponent = tmp;
            input.text = defaultText;
            return input;
        }

        private Button CreateButton(
            Transform parent,
            string label,
            Action onClick,
            Color? bgColor = null,
            Color? textColor = null)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 44f;

            go.GetComponent<Image>().color = bgColor ?? theme.ParchmentLight;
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
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = textColor ?? theme.InkSepia;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;

            return btn;
        }
    }
}
