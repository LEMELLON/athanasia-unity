using System;
using System.Collections.Generic;
using System.IO;
using Athanasia.Board;
using Athanasia.Core.Data;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.Theme;
using Athanasia.UI;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Athanasia.MapEditor
{
    public enum MapEditorTool
    {
        Inspect,
        Pan,
        AddTriangle,
        RemoveTriangle,
        PaintTile,
        PlaceGuardianGate,
        RelocateGate,
        DrawPath,
        ErasePathEdge
    }

    /// <summary>
    /// Full 1:1 UI Toolkit Map Editor controller for ATHANASIA:
    /// - Port of TopBar, LeftToolbar, RightInspector, BottomDrawer, and MobileBottomBar
    /// - Drives AthanasiaBoardView in editor mode (SetEditorMode(true) + OnTileClicked)
    /// - Supports Undo/Redo, Live ValidationEngine, JSON Save/Load in persistentDataPath/Maps,
    ///   Auto-Trace, Test Walk, and responsive .bp-desktop / .bp-mobile breakpoints.
    /// </summary>
    [DisallowMultipleComponent]
    public class MapEditorController : MonoBehaviour
    {
        private const int MaxUndoHistory = 30;
        private const string CustomMapsFolderName = "Maps";
        private const string MapEditorUxmlPath = "Assets/UI/Screens/MapEditor.uxml";

        [Header("UI Toolkit & Scene References")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private VisualTreeAsset mapEditorUxml;
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private AthanasiaBoardView boardView;
        [SerializeField] private BoardCameraController boardCameraController;
        [SerializeField] private Camera worldCamera;

        private readonly List<string> _undoStack = new List<string>();
        private readonly List<string> _redoStack = new List<string>();
        private readonly Dictionary<string, GridVertex> _vertexMap = new Dictionary<string, GridVertex>();
        private readonly Dictionary<string, TriangleTile> _tileMap = new Dictionary<string, TriangleTile>();
        private readonly ResponsiveBreakpointController _breakpoint = new ResponsiveBreakpointController();

        private List<ValidationIssue> _cachedIssues = new List<ValidationIssue>();
        private string _pendingPathFromTileId;
        private bool _uiBuilt;
        private bool _isOpen;

        // UI Toolkit element references
        private VisualElement _root;
        private Label _statusToastLabel;
        private Label _validationPillLabel;
        private VisualElement _validationPill;
        private TextField _mapNameField;
        private ScrollView _inspectorContent;
        private ScrollView _drawerContent;
        private VisualElement _rightInspector;
        private VisualElement _bottomDrawer;
        private VisualElement _mobileSheet;
        private VisualElement _mobileSheetBackdrop;
        private Label _mobileSheetTitle;
        private ScrollView _mobileSheetContent;
        private VisualElement _fileModalBackdrop;
        private TextField _saveNameField;
        private ScrollView _savedMapsList;

        private Button _btnUndo;
        private Button _btnRedo;
        private Button _mobileStageBtn;
        private Button _tabDrawerValidation;
        private Button _tabDrawerSequence;
        private Button _tabDrawerTestWalk;

        private readonly Dictionary<EditorStage, Button> _stageButtons = new Dictionary<EditorStage, Button>();
        private readonly Dictionary<MapEditorTool, Button> _toolButtons = new Dictionary<MapEditorTool, Button>();
        private readonly Dictionary<string, Button> _realmButtons = new Dictionary<string, Button>();
        private readonly Dictionary<GameplayTileType, Button> _typeButtons = new Dictionary<GameplayTileType, Button>();

        private string _activeInspectorTab = "tile";
        private string _activeDrawerTab = "validation";
        private string _activeMobileSheet;
        private int _testWalkIndex;
        private string _testWalkTileId;

        public MapDefinition CurrentMap { get; private set; }
        public EditorStage CurrentStage { get; private set; } = EditorStage.build_map;
        public MapEditorTool ActiveTool { get; private set; } = MapEditorTool.PaintTile;
        public GameplayTileType BrushTileType { get; private set; } = GameplayTileType.daan;
        public string BrushRealmId { get; private set; } = "realm_talvaris";
        public string SelectedTileId { get; private set; }
        public string SelectedGateId { get; private set; }
        public bool IsAetheryaSelected { get; private set; }
        public string LastStatusMessage { get; private set; } = "Ready";

        public bool CanUndo => _undoStack.Count > 0;
        public bool CanRedo => _redoStack.Count > 0;
        public bool IsOpen => _isOpen && gameObject.activeSelf;

        public event Action<MapDefinition> OnPlayMapRequested;
        public event Action OnExitEditorRequested;
        public event Action<MapDefinition> OnMapChanged;
        public event Action<EditorStage> OnStageChanged;
        public event Action<List<ValidationIssue>> OnValidationUpdated;

        private void Awake()
        {
            if (CurrentMap == null)
            {
                LoadCanonicalMap();
            }
        }

        private void Update()
        {
            if (!IsOpen) return;

            _breakpoint.Tick();
            HandleWorldClickInput();
        }

        private void OnDestroy()
        {
            UnwireBoardView();
            _breakpoint.Detach();
        }

        public void EnsureBuilt(AthanasiaThemeSO overrideTheme = null)
        {
            if (overrideTheme != null) theme = overrideTheme;
            ResolveSceneReferences();

            if (_uiBuilt && _root != null)
            {
                RefreshAllViews();
                return;
            }

            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>();
                if (uiDocument == null)
                {
                    uiDocument = gameObject.AddComponent<UIDocument>();
                }
            }

            if (mapEditorUxml == null)
            {
#if UNITY_EDITOR
                mapEditorUxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MapEditorUxmlPath);
#endif
            }

            if (mapEditorUxml != null && uiDocument.visualTreeAsset == null)
            {
                uiDocument.visualTreeAsset = mapEditorUxml;
            }

            VisualElement docRoot = uiDocument.rootVisualElement;
            if (docRoot != null && docRoot.childCount == 0 && mapEditorUxml != null)
            {
                mapEditorUxml.CloneTree(docRoot);
            }

            _root = docRoot != null ? docRoot.Q<VisualElement>("map-editor-root") : null;
            if (_root == null)
            {
                return;
            }
            BindUiToolkitElements(_root);
            _breakpoint.Attach(_root);
            _root.style.display = _isOpen ? DisplayStyle.Flex : DisplayStyle.None;

            _uiBuilt = true;
            if (CurrentMap == null)
            {
                LoadCanonicalMap();
            }
            else
            {
                RefreshAllViews();
            }
        }

        public void OpenEditor(MapDefinition initialMap = null)
        {
            _isOpen = true;
            gameObject.SetActive(true);
            EnsureBuilt(theme);

            if (_root != null)
            {
                _root.style.display = DisplayStyle.Flex;
            }

            WireBoardView();
            if (boardView != null)
            {
                boardView.gameObject.SetActive(true);
                boardView.SetEditorMode(true);
            }

            if (initialMap != null)
            {
                ApplyLoadedMap(initialMap, "Loaded map into editor.");
            }
            else if (CurrentMap == null)
            {
                LoadCanonicalMap();
            }
            else
            {
                SyncBoardView();
                RefreshAllViews();
            }
        }

        public void CloseEditor()
        {
            _isOpen = false;
            if (_root != null)
            {
                _root.style.display = DisplayStyle.None;
            }
            if (boardView != null)
            {
                boardView.SetEditorMode(false);
            }
            UnwireBoardView();
            OnExitEditorRequested?.Invoke();
        }

        public void LoadCanonicalMap()
        {
            MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();
            _undoStack.Clear();
            _redoStack.Clear();
            ApplyLoadedMap(map, "Loaded Canonical Journey Map (106 spaces, 4 Guardian Gates).");
        }

        public void LoadStarterMap()
        {
            MapDefinition map = CanonicalMapFactory.CreateStarterMap();
            _undoStack.Clear();
            _redoStack.Clear();
            ApplyLoadedMap(map, "Loaded Starter Map (Starting Gate + Aetherya).");
        }

        public void SetStage(EditorStage stage)
        {
            CurrentStage = stage;
            _pendingPathFromTileId = null;

            switch (stage)
            {
                case EditorStage.build_map:
                    ActiveTool = MapEditorTool.PaintTile;
                    break;
                case EditorStage.place_locations:
                    ActiveTool = MapEditorTool.PlaceGuardianGate;
                    break;
                case EditorStage.create_path:
                    ActiveTool = MapEditorTool.DrawPath;
                    break;
                case EditorStage.test_publish:
                    ActiveTool = MapEditorTool.Inspect;
                    _activeDrawerTab = "validation";
                    break;
            }

            SetStatus($"Stage: {FormatStageName(stage)}");
            OnStageChanged?.Invoke(stage);
            RefreshAllViews();
        }

        public void SetTool(MapEditorTool tool)
        {
            ActiveTool = tool;
            _pendingPathFromTileId = null;
            SetStatus($"Tool: {tool}");
            RefreshAllViews();
        }

        public void SetBrushTileType(GameplayTileType tileType)
        {
            BrushTileType = tileType;
            SetStatus($"Brush Tile: {tileType}");
            RefreshAllViews();
        }

        public void SetBrushRealm(string realmId)
        {
            if (!string.IsNullOrEmpty(realmId))
            {
                BrushRealmId = realmId;
                SetStatus($"Brush Realm: {realmId}");
                RefreshAllViews();
            }
        }

        public void SelectTile(string tileId)
        {
            SelectedTileId = tileId;
            IsAetheryaSelected = false;
            if (!string.IsNullOrEmpty(tileId))
            {
                Gate gate = GateEngine.GetTileGate(tileId, CurrentMap?.Gates);
                if (gate != null)
                {
                    SelectedGateId = gate.Id;
                }
                if (_tileMap.TryGetValue(tileId, out TriangleTile tile) && tile.IsAetherya == true)
                {
                    IsAetheryaSelected = true;
                }
            }

            if (boardView != null)
            {
                boardView.SetSelectedTile(tileId);
            }
            RefreshAllViews();
        }

        public void SelectGate(string gateId)
        {
            SelectedGateId = gateId;
            IsAetheryaSelected = false;
            if (!string.IsNullOrEmpty(gateId) && CurrentMap != null)
            {
                foreach (Gate g in CurrentMap.Gates)
                {
                    if (g.Id == gateId && g.TriangleTileIds.Count > 0)
                    {
                        SelectedTileId = g.TriangleTileIds[0];
                        boardView?.SetSelectedTile(SelectedTileId);
                        break;
                    }
                }
            }
            RefreshAllViews();
        }

        public void HandleWorldPointClicked(Vector2 worldPos)
        {
            if (CurrentMap == null) return;

            var pt = new Point2D { X = worldPos.x, Y = worldPos.y };
            TriangleTile hitTile = TriangularLattice.HitTestTile(pt, CurrentMap.TriangleTiles, _vertexMap);

            switch (ActiveTool)
            {
                case MapEditorTool.AddTriangle:
                    AddTriangleAtWorldPos(worldPos);
                    break;
                case MapEditorTool.PlaceGuardianGate:
                    PlaceGuardianGateAtWorldPos(worldPos);
                    break;
                case MapEditorTool.RelocateGate:
                    RelocateSelectedGateAtWorldPos(worldPos);
                    break;
                default:
                    if (hitTile != null)
                    {
                        HandleTileClicked(hitTile.Id);
                    }
                    break;
            }
        }

        public void HandleTileClicked(string tileId)
        {
            if (CurrentMap == null || string.IsNullOrEmpty(tileId)) return;

            SelectTile(tileId);

            switch (ActiveTool)
            {
                case MapEditorTool.Inspect:
                case MapEditorTool.Pan:
                    SetStatus($"Selected {tileId}");
                    break;

                case MapEditorTool.RemoveTriangle:
                    RemoveTriangle(tileId);
                    break;

                case MapEditorTool.PaintTile:
                    PaintTile(tileId, BrushTileType, BrushRealmId);
                    break;

                case MapEditorTool.PlaceGuardianGate:
                    if (_tileMap.TryGetValue(tileId, out TriangleTile gt) && gt.Center != null)
                    {
                        PlaceGuardianGateAtWorldPos(new Vector2((float)gt.Center.X, (float)gt.Center.Y));
                    }
                    break;

                case MapEditorTool.RelocateGate:
                    if (_tileMap.TryGetValue(tileId, out TriangleTile rt) && rt.Center != null)
                    {
                        RelocateSelectedGateAtWorldPos(new Vector2((float)rt.Center.X, (float)rt.Center.Y));
                    }
                    break;

                case MapEditorTool.DrawPath:
                    if (string.IsNullOrEmpty(_pendingPathFromTileId))
                    {
                        _pendingPathFromTileId = tileId;
                        SetStatus($"Path start: {tileId}. Click next adjacent tile.");
                    }
                    else if (_pendingPathFromTileId == tileId)
                    {
                        _pendingPathFromTileId = null;
                        SetStatus("Path selection cleared.");
                    }
                    else
                    {
                        bool connected = ConnectPathTiles(_pendingPathFromTileId, tileId);
                        if (connected)
                        {
                            _pendingPathFromTileId = tileId;
                        }
                    }
                    break;

                case MapEditorTool.ErasePathEdge:
                    RemoveEdgesTouchingTile(tileId);
                    break;
            }
        }

        public bool PaintTile(string tileId, GameplayTileType tileType, string realmId = null)
        {
            if (CurrentMap == null || !_tileMap.TryGetValue(tileId, out TriangleTile tile))
            {
                return false;
            }

            if (tile.IsAetherya == true || tile.IsStartingGateCell == true)
            {
                SetStatus("Cannot repaint Aetherya or Starting Gate cells.");
                return false;
            }

            PushUndoSnapshot();
            tile.TileType = tileType;
            if (!string.IsNullOrEmpty(realmId))
            {
                tile.RealmId = realmId;
                tile.Terrain = ResolveTerrainForRealm(realmId);
            }
            TouchMap();
            SetStatus($"Painted {tileId} as {tileType} ({tile.RealmId}).");
            CommitMapMutation();
            return true;
        }

        public bool AddTriangleAtWorldPos(Vector2 worldPos)
        {
            if (CurrentMap == null || CurrentMap.Grid == null) return false;

            CandidateLatticeTriangleResult candidate = TriangularLattice.FindCandidateLatticeTriangle(
                new Point2D { X = worldPos.x, Y = worldPos.y },
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            if (candidate == null)
            {
                SetStatus("No valid lattice triangle at clicked position.");
                return false;
            }

            return AddTriangle(candidate.Orientation, candidate.Q, candidate.R);
        }

        public bool AddTriangle(TriangleOrientation orientation, int q, int r)
        {
            if (CurrentMap == null || CurrentMap.Grid == null) return false;

            string id = orientation == TriangleOrientation.up
                ? TriangularLattice.UpTriangleId(q, r)
                : TriangularLattice.DownTriangleId(q, r);

            if (_tileMap.TryGetValue(id, out TriangleTile existing))
            {
                if (existing.Enabled)
                {
                    SetStatus($"Triangle {id} already exists.");
                    return false;
                }
                PushUndoSnapshot();
                existing.Enabled = true;
                existing.TileType = BrushTileType;
                existing.RealmId = BrushRealmId;
                existing.Terrain = ResolveTerrainForRealm(BrushRealmId);
                TouchMap();
                SetStatus($"Enabled triangle {id}.");
                CommitMapMutation();
                return true;
            }

            PushUndoSnapshot();
            TriangleTile created = TriangularLattice.CreateTriangleTile(
                orientation,
                q,
                r,
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                _vertexMap,
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            created.TileType = BrushTileType;
            created.RealmId = BrushRealmId;
            created.Terrain = ResolveTerrainForRealm(BrushRealmId);

            CurrentMap.Vertices = new List<GridVertex>(_vertexMap.Values);
            CurrentMap.TriangleTiles.Add(created);
            TouchMap();
            SetStatus($"Added triangle {created.Id}.");
            CommitMapMutation();
            return true;
        }

        public bool RemoveTriangle(string tileId)
        {
            if (CurrentMap == null || !_tileMap.TryGetValue(tileId, out TriangleTile tile))
            {
                return false;
            }

            if (tile.IsAetherya == true || tile.IsStartingGateCell == true)
            {
                SetStatus("Cannot remove Aetherya or Starting Gate cells.");
                return false;
            }

            if (tile.GateIds != null && tile.GateIds.Count > 0)
            {
                SetStatus("Remove or relocate the Gate before deleting this triangle.");
                return false;
            }

            PushUndoSnapshot();
            CurrentMap.TriangleTiles.Remove(tile);
            foreach (RouteDefinition route in CurrentMap.Routes)
            {
                route.Edges.RemoveAll(e => e.FromTileId == tileId || e.ToTileId == tileId);
                route.TileIds.RemoveAll(id => id == tileId);
            }
            if (SelectedTileId == tileId) SelectedTileId = null;
            TouchMap();
            SetStatus($"Removed triangle {tileId}.");
            CommitMapMutation();
            return true;
        }

        public bool PlaceGuardianGateAtWorldPos(Vector2 worldPos)
        {
            if (CurrentMap == null || CurrentMap.Grid == null) return false;

            NearestLatticeVertexResult nearest = TriangularLattice.FindNearestLatticeVertex(
                new Point2D { X = worldPos.x, Y = worldPos.y },
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            return PlaceGuardianGate(nearest.Q, nearest.R);
        }

        public bool PlaceGuardianGate(int centerQ, int centerR, string gateName = null)
        {
            if (CurrentMap == null) return false;

            int existingGuardians = GateEngine.CountGuardianGates(CurrentMap.Gates);
            if (existingGuardians >= 4)
            {
                SetStatus("Maximum of 4 Guardian Gates already placed.");
                return false;
            }

            string resolvedName = string.IsNullOrWhiteSpace(gateName)
                ? $"Guardian Gate {existingGuardians + 1}"
                : gateName.Trim();

            PlaceGateResult result = GateEngine.PlaceGuardianGateAtLatticeVertex(
                centerQ,
                centerR,
                resolvedName,
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.TriangleTiles,
                CurrentMap.Gates,
                _vertexMap,
                null,
                null,
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            if (!result.Success || result.Gate == null)
            {
                SetStatus($"Cannot place gate: {result.Error}");
                return false;
            }

            PushUndoSnapshot();
            if (result.NewTiles != null && result.NewTiles.Count > 0)
            {
                CurrentMap.TriangleTiles.AddRange(result.NewTiles);
            }
            CurrentMap.Vertices = new List<GridVertex>(_vertexMap.Values);
            CurrentMap.Gates.Add(result.Gate);
            SelectedGateId = result.Gate.Id;
            TouchMap();
            SetStatus($"Placed {result.Gate.Name} at ({centerQ}, {centerR}).");
            CommitMapMutation();
            return true;
        }

        public bool RelocateSelectedGateAtWorldPos(Vector2 worldPos)
        {
            if (CurrentMap == null || CurrentMap.Grid == null) return false;

            string gateId = SelectedGateId;
            if (string.IsNullOrEmpty(gateId))
            {
                Gate startGate = GateEngine.GetStartingGate(CurrentMap.Gates);
                gateId = startGate?.Id;
            }
            if (string.IsNullOrEmpty(gateId))
            {
                SetStatus("Select a Gate first to relocate it.");
                return false;
            }

            NearestLatticeVertexResult nearest = TriangularLattice.FindNearestLatticeVertex(
                new Point2D { X = worldPos.x, Y = worldPos.y },
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            return RelocateGate(gateId, nearest.Q, nearest.R);
        }

        public bool RelocateGate(string gateId, int newCenterQ, int newCenterR)
        {
            if (CurrentMap == null || string.IsNullOrEmpty(gateId)) return false;

            Gate gate = CurrentMap.Gates.Find(g => g.Id == gateId);
            if (gate == null)
            {
                SetStatus($"Gate '{gateId}' not found.");
                return false;
            }

            RelocateGateResult result = GateEngine.RelocateGate(
                gate.Id,
                newCenterQ,
                newCenterR,
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.TriangleTiles,
                CurrentMap.Gates,
                _vertexMap,
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            if (!result.Success || result.UpdatedGate == null)
            {
                SetStatus($"Cannot relocate gate: {result.Error}");
                return false;
            }

            PushUndoSnapshot();
            int idx = CurrentMap.Gates.FindIndex(g => g.Id == gateId);
            if (idx >= 0) CurrentMap.Gates[idx] = result.UpdatedGate;

            if (result.NewTiles != null && result.NewTiles.Count > 0)
            {
                CurrentMap.TriangleTiles.AddRange(result.NewTiles);
            }
            if (result.DeletedTileIds != null && result.DeletedTileIds.Count > 0)
            {
                var delSet = new HashSet<string>(result.DeletedTileIds);
                CurrentMap.TriangleTiles.RemoveAll(t => delSet.Contains(t.Id));
            }
            CurrentMap.Vertices = new List<GridVertex>(_vertexMap.Values);

            SelectedGateId = gateId;
            TouchMap();
            SetStatus($"Relocated {result.UpdatedGate.Name} to ({newCenterQ}, {newCenterR}).");
            CommitMapMutation();
            return true;
        }

        public bool DeleteGate(string gateId)
        {
            if (CurrentMap == null || string.IsNullOrEmpty(gateId)) return false;

            Gate gate = CurrentMap.Gates.Find(g => g.Id == gateId);
            if (gate == null) return false;

            if (gate.Kind == GateKind.starting_gate)
            {
                SetStatus("Cannot delete the Starting Gate. Use Relocate Gate instead.");
                return false;
            }

            PushUndoSnapshot();
            CurrentMap.Gates.Remove(gate);
            foreach (TriangleTile t in CurrentMap.TriangleTiles)
            {
                t.GateIds.Remove(gateId);
            }
            if (SelectedGateId == gateId) SelectedGateId = null;
            TouchMap();
            SetStatus($"Deleted {gate.Name}.");
            CommitMapMutation();
            return true;
        }

        public bool ConnectPathTiles(string fromTileId, string toTileId)
        {
            if (CurrentMap == null) return false;

            RouteDefinition route = EnsureActiveRoute();
            RouteEdgeMutationResult res = RouteEngine.AddRouteEdge(
                route,
                fromTileId,
                toTileId,
                CurrentMap.Adjacency,
                _tileMap,
                CurrentMap.Gates);

            if (!string.IsNullOrEmpty(res.Error))
            {
                SetStatus($"Route error: {res.Error}");
                return false;
            }

            PushUndoSnapshot();
            ReplaceActiveRoute(res.Route);
            TouchMap();
            SetStatus($"Connected {fromTileId} -> {toTileId} (route length: {res.Route.TileIds.Count}).");
            CommitMapMutation();
            return true;
        }

        public bool RemoveLastRouteEdge()
        {
            if (CurrentMap == null || CurrentMap.Routes.Count == 0) return false;
            RouteDefinition route = EnsureActiveRoute();
            if (route.Edges.Count == 0)
            {
                SetStatus("Route has no edges to remove.");
                return false;
            }
            return RemoveRouteEdge(route.Edges[route.Edges.Count - 1].Id);
        }

        public bool RemoveRouteEdge(string edgeId)
        {
            if (CurrentMap == null || string.IsNullOrEmpty(edgeId)) return false;
            RouteDefinition route = EnsureActiveRoute();
            PushUndoSnapshot();
            RouteDefinition updated = RouteEngine.RemoveRouteEdge(route, edgeId, _tileMap, CurrentMap.Gates);
            ReplaceActiveRoute(updated);
            TouchMap();
            SetStatus($"Removed edge {edgeId}.");
            CommitMapMutation();
            return true;
        }

        public bool RunAutoTrace(IReadOnlyList<string> candidateTileIds = null)
        {
            if (CurrentMap == null) return false;

            Gate startGate = GateEngine.GetStartingGate(CurrentMap.Gates);
            string startTileId = startGate != null ? startGate.TriggerTileId : SelectedTileId;
            string endTileId = CanonicalMapFactory.CanonicalAetheryaEntryTileId;

            if (CurrentMap.HulingHamonRegions != null && CurrentMap.HulingHamonRegions.Count > 0)
            {
                HulingHamonRegion region = CurrentMap.HulingHamonRegions[0];
                if (!string.IsNullOrEmpty(region.EntryTriggerTileId))
                {
                    endTileId = region.EntryTriggerTileId;
                }
                else if (region.TriangleTileIds.Count > 0 && !_tileMap.ContainsKey(endTileId))
                {
                    endTileId = region.TriangleTileIds[0];
                }
            }

            var candidates = new List<string>();
            if (candidateTileIds != null && candidateTileIds.Count > 0)
            {
                candidates.AddRange(candidateTileIds);
            }
            else
            {
                foreach (TriangleTile t in CurrentMap.TriangleTiles)
                {
                    if (!t.Enabled) continue;
                    bool isAetherya = t.IsAetherya == true ||
                                      (t.HulingHamonRegionIds != null && t.HulingHamonRegionIds.Contains("region_aetherya"));
                    if (!isAetherya || t.Id == endTileId)
                    {
                        candidates.Add(t.Id);
                    }
                }
            }

            AutoTraceResult trace = RouteEngine.AutoTraceSimplePath(
                startTileId,
                endTileId,
                candidates,
                CurrentMap.Adjacency,
                _tileMap,
                CurrentMap.Gates);

            if (!trace.Success)
            {
                SetStatus($"Auto-Trace failed: {trace.Error}");
                return false;
            }

            PushUndoSnapshot();
            RouteDefinition route = EnsureActiveRoute();
            route.StartTileId = startTileId;
            route.EndTileId = endTileId;
            route.Edges = trace.Edges;
            route.TileIds = trace.TileIds;
            route.Status = RouteStatus.valid;
            TouchMap();
            SetStatus($"Auto-Trace succeeded: {trace.TileIds.Count} spaces.");
            CommitMapMutation();
            return true;
        }

        public void Undo()
        {
            if (_undoStack.Count == 0 || CurrentMap == null) return;
            _redoStack.Add(JsonConvert.SerializeObject(CurrentMap));
            string prevJson = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);

            MapDefinition prevMap = JsonConvert.DeserializeObject<MapDefinition>(prevJson);
            ApplyLoadedMap(prevMap, "Undid last edit.");
        }

        public void Redo()
        {
            if (_redoStack.Count == 0 || CurrentMap == null) return;
            _undoStack.Add(JsonConvert.SerializeObject(CurrentMap));
            string nextJson = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);

            MapDefinition nextMap = JsonConvert.DeserializeObject<MapDefinition>(nextJson);
            ApplyLoadedMap(nextMap, "Redid edit.");
        }

        public List<ValidationIssue> GetValidationIssues()
        {
            if (CurrentMap == null) return new List<ValidationIssue>();
            _cachedIssues = ValidationEngine.ValidateMap(CurrentMap);
            return _cachedIssues;
        }

        public string GetCustomMapsDirectory()
        {
            string dir = Path.Combine(Application.persistentDataPath, CustomMapsFolderName);
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public List<string> GetSavedCustomMapPaths()
        {
            string dir = GetCustomMapsDirectory();
            var files = new List<string>(Directory.GetFiles(dir, "*.json"));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }

        public string SaveMapToJson(string fileName)
        {
            if (CurrentMap == null) return null;

            string cleanName = string.IsNullOrWhiteSpace(fileName)
                ? (string.IsNullOrWhiteSpace(CurrentMap.MapId) ? "custom_map" : CurrentMap.MapId)
                : fileName.Trim();

            foreach (char c in Path.GetInvalidFileNameChars())
            {
                cleanName = cleanName.Replace(c, '_');
            }
            if (!cleanName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                cleanName += ".json";
            }

            TouchMap();
            string fullPath = Path.Combine(GetCustomMapsDirectory(), cleanName);
            string json = JsonConvert.SerializeObject(CurrentMap, Formatting.Indented);
            File.WriteAllText(fullPath, json);

            SetStatus($"Saved map to {cleanName}");
            RefreshAllViews();
            return fullPath;
        }

        public bool LoadMapFromJson(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                SetStatus("Invalid map file path.");
                return false;
            }

            string resolvedPath = filePath;
            if (!File.Exists(resolvedPath))
            {
                string inCustomDir = Path.Combine(GetCustomMapsDirectory(), Path.GetFileName(filePath));
                if (File.Exists(inCustomDir))
                {
                    resolvedPath = inCustomDir;
                }
                else
                {
                    SetStatus($"Map file not found: {filePath}");
                    return false;
                }
            }

            try
            {
                string json = File.ReadAllText(resolvedPath);
                MapDefinition loaded = JsonConvert.DeserializeObject<MapDefinition>(json);
                if (loaded == null)
                {
                    SetStatus("Failed to deserialize MapDefinition JSON.");
                    return false;
                }

                _undoStack.Clear();
                _redoStack.Clear();
                ApplyLoadedMap(loaded, $"Loaded {Path.GetFileName(resolvedPath)}");
                return true;
            }
            catch (Exception ex)
            {
                SetStatus($"Load failed: {ex.Message}");
                return false;
            }
        }

        public bool RequestPlayMap()
        {
            if (CurrentMap == null) return false;

            List<ValidationIssue> issues = GetValidationIssues();
            int errorCount = 0;
            foreach (ValidationIssue issue in issues)
            {
                if (issue.Severity == ValidationSeverity.error) errorCount++;
            }

            if (errorCount > 0)
            {
                SetStatus($"Cannot play map: {errorCount} validation error(s) remaining.");
                _activeDrawerTab = "validation";
                RefreshAllViews();
                return false;
            }

            CurrentMap.IsPublished = true;
            SetStatus("Launching match with custom map...");
            OnPlayMapRequested?.Invoke(CurrentMap);
            return true;
        }

        private void ApplyLoadedMap(MapDefinition map, string statusMsg)
        {
            CurrentMap = map;
            SelectedTileId = null;
            SelectedGateId = null;
            IsAetheryaSelected = false;
            _pendingPathFromTileId = null;
            _testWalkIndex = 0;
            _testWalkTileId = null;

            RebuildLookupsAndAdjacency();
            _cachedIssues = ValidationEngine.ValidateMap(CurrentMap);
            SetStatus(statusMsg);
            SyncBoardView();
            OnMapChanged?.Invoke(CurrentMap);
            OnValidationUpdated?.Invoke(_cachedIssues);
            RefreshAllViews();
        }

        private void CommitMapMutation()
        {
            RebuildLookupsAndAdjacency();
            _cachedIssues = ValidationEngine.ValidateMap(CurrentMap);
            SyncBoardView();
            OnMapChanged?.Invoke(CurrentMap);
            OnValidationUpdated?.Invoke(_cachedIssues);
            RefreshAllViews();
        }

        private void SyncBoardView()
        {
            if (boardView != null && CurrentMap != null && IsOpen)
            {
                boardView.LoadMap(CurrentMap);
                boardView.SetEditorMode(true);
                if (!string.IsNullOrEmpty(SelectedTileId))
                {
                    boardView.SetSelectedTile(SelectedTileId);
                }
            }
        }

        private void RebuildLookupsAndAdjacency()
        {
            if (CurrentMap == null) return;

            _vertexMap.Clear();
            foreach (GridVertex v in CurrentMap.Vertices)
            {
                if (v != null && !string.IsNullOrEmpty(v.Id))
                {
                    _vertexMap[v.Id] = v;
                }
            }

            _tileMap.Clear();
            foreach (TriangleTile t in CurrentMap.TriangleTiles)
            {
                if (t != null && !string.IsNullOrEmpty(t.Id))
                {
                    _tileMap[t.Id] = t;
                }
            }

            AdjacencyBuildResult adj = TriangularLattice.BuildAdjacency(CurrentMap.TriangleTiles);
            CurrentMap.Adjacency = adj.Adjacency;
        }

        private void RemoveEdgesTouchingTile(string tileId)
        {
            RouteDefinition route = EnsureActiveRoute();
            int removed = 0;
            for (int i = route.Edges.Count - 1; i >= 0; i--)
            {
                RouteEdge edge = route.Edges[i];
                if (edge.FromTileId == tileId || edge.ToTileId == tileId)
                {
                    RemoveRouteEdge(edge.Id);
                    removed++;
                }
            }
            if (removed == 0)
            {
                SetStatus($"No route edges touch {tileId}.");
            }
        }

        private RouteDefinition EnsureActiveRoute()
        {
            if (CurrentMap.Routes == null) CurrentMap.Routes = new List<RouteDefinition>();
            RouteDefinition active = CurrentMap.Routes.Find(r => r.Id == CurrentMap.ActiveRouteId);
            if (active == null && CurrentMap.Routes.Count > 0) active = CurrentMap.Routes[0];
            if (active == null)
            {
                Gate startGate = GateEngine.GetStartingGate(CurrentMap.Gates);
                active = new RouteDefinition
                {
                    Id = "route_main",
                    Name = "Main Journey",
                    Mode = "simple",
                    StartTileId = startGate?.TriggerTileId ?? string.Empty,
                    AllowLoops = false,
                    Status = RouteStatus.draft
                };
                CurrentMap.Routes.Add(active);
                CurrentMap.ActiveRouteId = active.Id;
            }
            return active;
        }

        private void ReplaceActiveRoute(RouteDefinition updated)
        {
            int idx = CurrentMap.Routes.FindIndex(r => r.Id == updated.Id);
            if (idx >= 0) CurrentMap.Routes[idx] = updated;
            else CurrentMap.Routes.Add(updated);
        }

        private void PushUndoSnapshot()
        {
            if (CurrentMap == null) return;
            _undoStack.Add(JsonConvert.SerializeObject(CurrentMap));
            if (_undoStack.Count > MaxUndoHistory)
            {
                _undoStack.RemoveAt(0);
            }
            _redoStack.Clear();
        }

        private void TouchMap()
        {
            if (CurrentMap == null) return;
            CurrentMap.Version++;
            CurrentMap.UpdatedAt = DateTime.UtcNow.ToString("o");
        }

        private void SetStatus(string message)
        {
            LastStatusMessage = message;
            if (_statusToastLabel != null)
            {
                _statusToastLabel.text = message;
            }
        }

        private void ResolveSceneReferences()
        {
            if (boardView == null) boardView = FindFirstObjectByType<AthanasiaBoardView>(FindObjectsInactive.Include);
            if (boardCameraController == null) boardCameraController = FindFirstObjectByType<BoardCameraController>(FindObjectsInactive.Include);
            if (worldCamera == null) worldCamera = Camera.main;
        }

        private void WireBoardView()
        {
            if (boardView != null)
            {
                boardView.OnTileClicked -= HandleBoardTileViewClicked;
                boardView.OnTileClicked += HandleBoardTileViewClicked;
            }
        }

        private void UnwireBoardView()
        {
            if (boardView != null)
            {
                boardView.OnTileClicked -= HandleBoardTileViewClicked;
            }
        }

        private void HandleBoardTileViewClicked(TriangleTile tile)
        {
            if (!IsOpen || tile == null) return;
            HandleTileClicked(tile.Id);
        }

        private void HandleWorldClickInput()
        {
            if (ActiveTool != MapEditorTool.AddTriangle &&
                ActiveTool != MapEditorTool.PlaceGuardianGate &&
                ActiveTool != MapEditorTool.RelocateGate)
            {
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

            Vector2 screenPos = mouse.position.ReadValue();
            if (IsScreenPointOverBlockingUi(screenPos)) return;

            Camera cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null) return;

            Vector3 world = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(cam.transform.position.z)));
            HandleWorldPointClicked(new Vector2(world.x, world.y));
        }

        private bool IsScreenPointOverBlockingUi(Vector2 screenPos)
        {
            if (_root?.panel == null) return false;
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
            VisualElement picked = _root.panel.Pick(panelPos);
            return picked != null && picked.pickingMode == PickingMode.Position;
        }

        private void BindUiToolkitElements(VisualElement root)
        {
            _statusToastLabel = root.Q<Label>("status-toast-label");
            _validationPill = root.Q<VisualElement>("validation-pill");
            _validationPillLabel = root.Q<Label>("validation-pill-label");
            _mapNameField = root.Q<TextField>("field-map-name");
            _inspectorContent = root.Q<ScrollView>("inspector-content");
            _drawerContent = root.Q<ScrollView>("drawer-content");
            _rightInspector = root.Q<VisualElement>("right-inspector");
            _bottomDrawer = root.Q<VisualElement>("bottom-drawer");
            _mobileSheet = root.Q<VisualElement>("mobile-sheet");
            _mobileSheetBackdrop = root.Q<VisualElement>("mobile-sheet-backdrop");
            _mobileSheetTitle = root.Q<Label>("mobile-sheet-title");
            _mobileSheetContent = root.Q<ScrollView>("mobile-sheet-content");
            _fileModalBackdrop = root.Q<VisualElement>("file-modal-backdrop");
            _saveNameField = root.Q<TextField>("field-save-name");
            _savedMapsList = root.Q<ScrollView>("saved-maps-list");

            _btnUndo = root.Q<Button>("btn-undo");
            _btnRedo = root.Q<Button>("btn-redo");
            _mobileStageBtn = root.Q<Button>("mobile-stage-btn");
            _tabDrawerValidation = root.Q<Button>("tab-drawer-validation");
            _tabDrawerSequence = root.Q<Button>("tab-drawer-sequence");
            _tabDrawerTestWalk = root.Q<Button>("tab-drawer-testwalk");

            // Stages
            BindStageButton(root, "stage-build", EditorStage.build_map);
            BindStageButton(root, "stage-locations", EditorStage.place_locations);
            BindStageButton(root, "stage-path", EditorStage.create_path);
            BindStageButton(root, "stage-publish", EditorStage.test_publish);

            if (_mobileStageBtn != null)
            {
                _mobileStageBtn.clicked += () =>
                {
                    int next = ((int)CurrentStage + 1) % 4;
                    SetStage((EditorStage)next);
                };
            }

            // Topbar actions
            if (_btnUndo != null) _btnUndo.clicked += Undo;
            if (_btnRedo != null) _btnRedo.clicked += Redo;
            root.Q<Button>("btn-zoom-in")?.RegisterCallback<ClickEvent>(_ => AdjustZoom(-0.75f));
            root.Q<Button>("btn-zoom-out")?.RegisterCallback<ClickEvent>(_ => AdjustZoom(0.75f));
            root.Q<Button>("btn-reset-view")?.RegisterCallback<ClickEvent>(_ => boardCameraController?.ResetView());
            root.Q<Button>("btn-save-json")?.RegisterCallback<ClickEvent>(_ => OpenFileModal());
            root.Q<Button>("btn-load-json")?.RegisterCallback<ClickEvent>(_ => OpenFileModal());
            root.Q<Button>("btn-reset-canonical")?.RegisterCallback<ClickEvent>(_ => LoadCanonicalMap());
            root.Q<Button>("btn-play-map")?.RegisterCallback<ClickEvent>(_ => RequestPlayMap());
            root.Q<Button>("btn-exit-hub")?.RegisterCallback<ClickEvent>(_ => CloseEditor());

            // Tools
            BindToolButton(root, "tool-select", MapEditorTool.Inspect);
            BindToolButton(root, "tool-pan", MapEditorTool.Pan);
            BindToolButton(root, "tool-add-tri", MapEditorTool.AddTriangle);
            BindToolButton(root, "tool-remove-tri", MapEditorTool.RemoveTriangle);
            BindToolButton(root, "tool-paint", MapEditorTool.PaintTile);
            BindToolButton(root, "tool-place-gate", MapEditorTool.PlaceGuardianGate);
            BindToolButton(root, "tool-relocate-gate", MapEditorTool.RelocateGate);
            BindToolButton(root, "tool-draw-path", MapEditorTool.DrawPath);
            BindToolButton(root, "tool-erase-path", MapEditorTool.ErasePathEdge);

            // Realms
            BindRealmButton(root, "realm-earth", "realm_talvaris");
            BindRealmButton(root, "realm-fire", "realm_alabarya");
            BindRealmButton(root, "realm-water", "realm_alonawon");
            BindRealmButton(root, "realm-air", "realm_himaraya");
            BindRealmButton(root, "realm-aether", "realm_aetherya");

            // Tile Types
            BindTypeButton(root, "type-daan", GameplayTileType.daan);
            BindTypeButton(root, "type-pagsubok", GameplayTileType.pagsubok);
            BindTypeButton(root, "type-kapalaran", GameplayTileType.kapalaran);
            BindTypeButton(root, "type-start", GameplayTileType.start);
            BindTypeButton(root, "type-ordinary", GameplayTileType.ordinary);
            BindTypeButton(root, "type-empty", GameplayTileType.empty);

            root.Q<Button>("btn-auto-trace")?.RegisterCallback<ClickEvent>(_ => RunAutoTrace());

            // Inspector tabs & collapse
            root.Q<Button>("btn-collapse-inspector")?.RegisterCallback<ClickEvent>(_ =>
                _rightInspector?.ToggleInClassList("me-right-inspector--collapsed"));

            BindInspectorTab(root, "tab-insp-tile", "tile");
            BindInspectorTab(root, "tab-insp-gates", "gates");
            BindInspectorTab(root, "tab-insp-aetherya", "aetherya");
            BindInspectorTab(root, "tab-insp-route", "route");

            if (_mapNameField != null)
            {
                _mapNameField.RegisterValueChangedCallback(evt =>
                {
                    if (CurrentMap != null && !string.IsNullOrWhiteSpace(evt.newValue))
                    {
                        CurrentMap.Name = evt.newValue.Trim();
                    }
                });
            }

            // Bottom drawer tabs & collapse
            root.Q<Button>("btn-collapse-drawer")?.RegisterCallback<ClickEvent>(_ =>
                _bottomDrawer?.ToggleInClassList("me-bottom-drawer--collapsed"));

            BindDrawerTab(root, "tab-drawer-validation", "validation");
            BindDrawerTab(root, "tab-drawer-sequence", "sequence");
            BindDrawerTab(root, "tab-drawer-testwalk", "testwalk");

            // Mobile bottom bar
            root.Q<Button>("mob-tab-tools")?.RegisterCallback<ClickEvent>(_ => ToggleMobileSheet("tools", "Select Tool"));
            root.Q<Button>("mob-tab-paint")?.RegisterCallback<ClickEvent>(_ => ToggleMobileSheet("paint", "Terrain & Tile Type"));
            root.Q<Button>("mob-tab-inspect")?.RegisterCallback<ClickEvent>(_ => ToggleMobileSheet("inspect", "Inspector"));
            root.Q<Button>("mob-tab-validation")?.RegisterCallback<ClickEvent>(_ => ToggleMobileSheet("validation", "Validation & Walk"));
            root.Q<Button>("mob-tab-files")?.RegisterCallback<ClickEvent>(_ => OpenFileModal());
            root.Q<Button>("btn-close-mobile-sheet")?.RegisterCallback<ClickEvent>(_ => CloseMobileSheet());
            _mobileSheetBackdrop?.RegisterCallback<ClickEvent>(_ => CloseMobileSheet());

            // File modal
            root.Q<Button>("btn-close-file-modal")?.RegisterCallback<ClickEvent>(_ => CloseFileModal());
            root.Q<Button>("btn-confirm-save")?.RegisterCallback<ClickEvent>(_ =>
            {
                string fileName = _saveNameField != null ? _saveNameField.value : "custom_map";
                SaveMapToJson(fileName);
                PopulateSavedMapsList();
            });
        }

        private void BindStageButton(VisualElement root, string name, EditorStage stage)
        {
            Button btn = root.Q<Button>(name);
            if (btn == null) return;
            _stageButtons[stage] = btn;
            btn.clicked += () => SetStage(stage);
        }

        private void BindToolButton(VisualElement root, string name, MapEditorTool tool)
        {
            Button btn = root.Q<Button>(name);
            if (btn == null) return;
            _toolButtons[tool] = btn;
            btn.clicked += () => SetTool(tool);
        }

        private void BindRealmButton(VisualElement root, string name, string realmId)
        {
            Button btn = root.Q<Button>(name);
            if (btn == null) return;
            _realmButtons[realmId] = btn;
            btn.clicked += () => SetBrushRealm(realmId);
        }

        private void BindTypeButton(VisualElement root, string name, GameplayTileType tileType)
        {
            Button btn = root.Q<Button>(name);
            if (btn == null) return;
            _typeButtons[tileType] = btn;
            btn.clicked += () => SetBrushTileType(tileType);
        }

        private void BindInspectorTab(VisualElement root, string name, string tabId)
        {
            Button btn = root.Q<Button>(name);
            if (btn == null) return;
            btn.clicked += () =>
            {
                _activeInspectorTab = tabId;
                UpdateInspectorTabHighlight(root);
                RefreshInspectorContent();
            };
        }

        private void BindDrawerTab(VisualElement root, string name, string tabId)
        {
            Button btn = root.Q<Button>(name);
            if (btn == null) return;
            btn.clicked += () =>
            {
                _activeDrawerTab = tabId;
                _bottomDrawer?.RemoveFromClassList("me-bottom-drawer--collapsed");
                UpdateDrawerTabHighlight();
                RefreshDrawerContent();
            };
        }

        private void RefreshAllViews()
        {
            if (_root == null) return;

            if (_btnUndo != null) _btnUndo.SetEnabled(CanUndo);
            if (_btnRedo != null) _btnRedo.SetEnabled(CanRedo);
            if (_statusToastLabel != null) _statusToastLabel.text = LastStatusMessage ?? "Ready";

            if (_mapNameField != null && CurrentMap != null && _mapNameField.value != CurrentMap.Name)
            {
                _mapNameField.SetValueWithoutNotify(CurrentMap.Name ?? "Untitled Map");
            }

            if (_mobileStageBtn != null)
            {
                _mobileStageBtn.text = $"{(int)CurrentStage + 1}. {FormatStageName(CurrentStage)} ▾";
            }

            foreach (KeyValuePair<EditorStage, Button> kv in _stageButtons)
            {
                kv.Value.EnableInClassList("me-stage-btn--active", kv.Key == CurrentStage);
            }

            foreach (KeyValuePair<MapEditorTool, Button> kv in _toolButtons)
            {
                kv.Value.EnableInClassList("me-tool-btn--active", kv.Key == ActiveTool);
            }

            foreach (KeyValuePair<string, Button> kv in _realmButtons)
            {
                kv.Value.EnableInClassList("me-swatch-btn--active", string.Equals(kv.Key, BrushRealmId, StringComparison.Ordinal));
            }

            foreach (KeyValuePair<GameplayTileType, Button> kv in _typeButtons)
            {
                kv.Value.EnableInClassList("me-type-btn--active", kv.Key == BrushTileType);
            }

            UpdateValidationBadge();
            UpdateInspectorTabHighlight(_root);
            UpdateDrawerTabHighlight();
            RefreshInspectorContent();
            RefreshDrawerContent();
            if (!string.IsNullOrEmpty(_activeMobileSheet))
            {
                PopulateMobileSheet(_activeMobileSheet);
            }
        }

        private void UpdateValidationBadge()
        {
            int errors = 0;
            foreach (ValidationIssue issue in _cachedIssues)
            {
                if (issue.Severity == ValidationSeverity.error) errors++;
            }

            if (_validationPillLabel != null)
            {
                _validationPillLabel.text = errors > 0 ? $"{errors} Errors" : "Ready";
            }
            if (_validationPill != null)
            {
                _validationPill.EnableInClassList("pill--terracotta", errors > 0);
                _validationPill.EnableInClassList("pill--jade", errors == 0);
            }
            if (_tabDrawerValidation != null)
            {
                _tabDrawerValidation.text = $"Validation ({_cachedIssues.Count})";
            }
            if (_tabDrawerSequence != null && CurrentMap != null)
            {
                RouteDefinition route = CurrentMap.Routes?.Find(r => r.Id == CurrentMap.ActiveRouteId) ??
                                        (CurrentMap.Routes != null && CurrentMap.Routes.Count > 0 ? CurrentMap.Routes[0] : null);
                _tabDrawerSequence.text = $"Route Sequence ({route?.TileIds?.Count ?? 0})";
            }
        }

        private void UpdateInspectorTabHighlight(VisualElement root)
        {
            root.Q<Button>("tab-insp-tile")?.EnableInClassList("me-insp-tab--active", _activeInspectorTab == "tile");
            root.Q<Button>("tab-insp-gates")?.EnableInClassList("me-insp-tab--active", _activeInspectorTab == "gates");
            root.Q<Button>("tab-insp-aetherya")?.EnableInClassList("me-insp-tab--active", _activeInspectorTab == "aetherya");
            root.Q<Button>("tab-insp-route")?.EnableInClassList("me-insp-tab--active", _activeInspectorTab == "route");
        }

        private void UpdateDrawerTabHighlight()
        {
            _tabDrawerValidation?.EnableInClassList("me-drawer-tab--active", _activeDrawerTab == "validation");
            _tabDrawerSequence?.EnableInClassList("me-drawer-tab--active", _activeDrawerTab == "sequence");
            _tabDrawerTestWalk?.EnableInClassList("me-drawer-tab--active", _activeDrawerTab == "testwalk");
        }

        private void RefreshInspectorContent()
        {
            if (_inspectorContent == null || CurrentMap == null) return;
            _inspectorContent.Clear();

            if (_activeInspectorTab == "tile")
            {
                if (!string.IsNullOrEmpty(SelectedTileId) && _tileMap.TryGetValue(SelectedTileId, out TriangleTile tile))
                {
                    var card = new VisualElement();
                    card.AddToClassList("me-insp-card");
                    AddKeyValueRow(card, "Tile ID", tile.Id);
                    AddKeyValueRow(card, "Type", tile.TileType.ToString());
                    AddKeyValueRow(card, "Realm", tile.RealmId ?? "neutral");
                    AddKeyValueRow(card, "Terrain", (tile.Terrain ?? TerrainType.neutral).ToString());
                    if (tile.Lattice != null)
                    {
                        AddKeyValueRow(card, "Lattice", $"({tile.Lattice.Q}, {tile.Lattice.R})");
                    }
                    _inspectorContent.Add(card);

                    var applyBrushBtn = new Button(() => PaintTile(tile.Id, BrushTileType, BrushRealmId))
                    {
                        text = $"Apply Brush ({BrushTileType})"
                    };
                    applyBrushBtn.AddToClassList("me-action-btn");
                    applyBrushBtn.AddToClassList("me-full-width");
                    _inspectorContent.Add(applyBrushBtn);
                }
                else
                {
                    var hint = new Label("Click any triangle on the board to inspect or paint it.");
                    hint.AddToClassList("text-ash");
                    _inspectorContent.Add(hint);
                }
            }
            else if (_activeInspectorTab == "gates")
            {
                foreach (Gate g in CurrentMap.Gates)
                {
                    var card = new VisualElement();
                    card.AddToClassList("me-insp-card");
                    AddKeyValueRow(card, g.Name, g.Kind == GateKind.starting_gate ? "Start" : "Guardian");
                    AddKeyValueRow(card, "Center", g.CenterVertexId ?? "-");
                    AddKeyValueRow(card, "Pahiwatig", g.PahiwatigEnabled ? "Enabled" : "Off");

                    var row = new VisualElement();
                    row.style.flexDirection = FlexDirection.Row;
                    row.style.marginTop = 4;

                    var selectBtn = new Button(() =>
                    {
                        SelectGate(g.Id);
                        SetTool(MapEditorTool.RelocateGate);
                    }) { text = "Relocate" };
                    selectBtn.AddToClassList("me-action-btn");
                    row.Add(selectBtn);

                    if (g.Kind != GateKind.starting_gate)
                    {
                        var delBtn = new Button(() => DeleteGate(g.Id)) { text = "Delete" };
                        delBtn.AddToClassList("me-exit-btn");
                        row.Add(delBtn);
                    }

                    card.Add(row);
                    _inspectorContent.Add(card);
                }
            }
            else if (_activeInspectorTab == "aetherya")
            {
                HulingHamonRegion region = CurrentMap.HulingHamonRegions != null && CurrentMap.HulingHamonRegions.Count > 0
                    ? CurrentMap.HulingHamonRegions[0]
                    : null;
                var card = new VisualElement();
                card.AddToClassList("me-insp-card");
                AddKeyValueRow(card, "Sanctuary", region?.Name ?? "Aetherya");
                AddKeyValueRow(card, "Cells", $"{region?.TriangleTileIds?.Count ?? 0} / 24");
                AddKeyValueRow(card, "Entry Tile", region?.EntryTriggerTileId ?? "-");
                _inspectorContent.Add(card);
            }
            else if (_activeInspectorTab == "route")
            {
                RouteDefinition route = EnsureActiveRoute();
                var card = new VisualElement();
                card.AddToClassList("me-insp-card");
                AddKeyValueRow(card, "Route", route.Name);
                AddKeyValueRow(card, "Status", route.Status.ToString());
                AddKeyValueRow(card, "Spaces", route.TileIds.Count.ToString());
                AddKeyValueRow(card, "Edges", route.Edges.Count.ToString());
                _inspectorContent.Add(card);

                var traceBtn = new Button(() => RunAutoTrace()) { text = "Auto-Trace Route" };
                traceBtn.AddToClassList("me-action-btn");
                traceBtn.AddToClassList("me-full-width");
                _inspectorContent.Add(traceBtn);

                var undoEdgeBtn = new Button(() => RemoveLastRouteEdge()) { text = "Remove Last Edge" };
                undoEdgeBtn.AddToClassList("me-action-btn");
                undoEdgeBtn.AddToClassList("me-full-width");
                _inspectorContent.Add(undoEdgeBtn);
            }
        }

        private void RefreshDrawerContent()
        {
            if (_drawerContent == null || CurrentMap == null) return;
            _drawerContent.Clear();

            if (_activeDrawerTab == "validation")
            {
                if (_cachedIssues.Count == 0)
                {
                    var ok = new Label("All validation checks passed. Map is ready to play!");
                    ok.AddToClassList("text-jade");
                    _drawerContent.Add(ok);
                    return;
                }

                foreach (ValidationIssue issue in _cachedIssues)
                {
                    var row = new VisualElement();
                    row.AddToClassList("me-issue-row");
                    row.AddToClassList(issue.Severity == ValidationSeverity.error ? "me-issue-row--error" : "me-issue-row--warning");

                    var msg = new Label($"[{issue.Severity.ToString().ToUpperInvariant()}] {issue.Message}");
                    msg.AddToClassList("me-issue-text");
                    row.Add(msg);

                    if (!string.IsNullOrEmpty(issue.FocusTargetId))
                    {
                        string focusId = issue.FocusTargetId;
                        var focusBtn = new Button(() => FocusTile(focusId)) { text = "Focus" };
                        focusBtn.AddToClassList("me-action-btn");
                        row.Add(focusBtn);
                    }
                    _drawerContent.Add(row);
                }
            }
            else if (_activeDrawerTab == "sequence")
            {
                RouteDefinition route = EnsureActiveRoute();
                var wrap = new VisualElement();
                wrap.AddToClassList("me-seq-row");

                for (int i = 0; i < route.TileIds.Count; i++)
                {
                    string tid = route.TileIds[i];
                    int step = i;
                    var chip = new Button(() => FocusTile(tid))
                    {
                        text = step == 0 ? "START" : (step == route.TileIds.Count - 1 ? "END" : $"#{step}")
                    };
                    chip.AddToClassList("me-seq-chip");
                    if (tid == SelectedTileId) chip.AddToClassList("me-seq-chip--active");
                    wrap.Add(chip);
                }
                _drawerContent.Add(wrap);
            }
            else if (_activeDrawerTab == "testwalk")
            {
                RouteDefinition route = EnsureActiveRoute();
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;

                var startBtn = new Button(() => StepTestWalk(0, route)) { text = "Start" };
                startBtn.AddToClassList("me-action-btn");
                var prevBtn = new Button(() => StepTestWalk(_testWalkIndex - 1, route)) { text = "◀ Prev" };
                prevBtn.AddToClassList("me-action-btn");
                var nextBtn = new Button(() => StepTestWalk(_testWalkIndex + 1, route)) { text = "Next ▶" };
                nextBtn.AddToClassList("me-action-btn");
                var resetBtn = new Button(() =>
                {
                    _testWalkIndex = 0;
                    _testWalkTileId = null;
                    RefreshDrawerContent();
                }) { text = "Reset" };
                resetBtn.AddToClassList("me-exit-btn");

                var lbl = new Label(string.IsNullOrEmpty(_testWalkTileId)
                    ? $"Route length: {route.TileIds.Count} spaces"
                    : $"Step {_testWalkIndex + 1}/{route.TileIds.Count}: {_testWalkTileId}");
                lbl.AddToClassList("text-parchment");
                lbl.style.marginLeft = 12;

                row.Add(startBtn);
                row.Add(prevBtn);
                row.Add(nextBtn);
                row.Add(resetBtn);
                row.Add(lbl);
                _drawerContent.Add(row);
            }
        }

        private void StepTestWalk(int index, RouteDefinition route)
        {
            if (route?.TileIds == null || route.TileIds.Count == 0) return;
            _testWalkIndex = Mathf.Clamp(index, 0, route.TileIds.Count - 1);
            _testWalkTileId = route.TileIds[_testWalkIndex];
            FocusTile(_testWalkTileId);
            RefreshDrawerContent();
        }

        private void FocusTile(string tileId)
        {
            if (string.IsNullOrEmpty(tileId)) return;
            SelectTile(tileId);
            if (_tileMap.TryGetValue(tileId, out TriangleTile tile) && tile.Center != null)
            {
                boardCameraController?.FocusWorldPosition(new Vector2((float)tile.Center.X, (float)tile.Center.Y));
            }
        }

        private void AdjustZoom(float deltaOrtho)
        {
            Camera cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null) return;
            float nextSize = Mathf.Clamp(cam.orthographicSize + deltaOrtho, 2.2f, 6.2f);
            boardCameraController?.FocusWorldPosition(cam.transform.position, nextSize);
        }

        private void ToggleMobileSheet(string sheetId, string title)
        {
            if (_activeMobileSheet == sheetId)
            {
                CloseMobileSheet();
                return;
            }
            _activeMobileSheet = sheetId;
            if (_mobileSheetTitle != null) _mobileSheetTitle.text = title;
            PopulateMobileSheet(sheetId);
            _mobileSheet?.AddToClassList("me-sheet-open");
            _mobileSheetBackdrop?.AddToClassList("me-sheet-open");
        }

        private void CloseMobileSheet()
        {
            _activeMobileSheet = null;
            _mobileSheet?.RemoveFromClassList("me-sheet-open");
            _mobileSheetBackdrop?.RemoveFromClassList("me-sheet-open");
        }

        private void PopulateMobileSheet(string sheetId)
        {
            if (_mobileSheetContent == null) return;
            _mobileSheetContent.Clear();

            if (sheetId == "tools")
            {
                var grid = new VisualElement();
                grid.AddToClassList("me-tool-grid");
                AddMobileToolBtn(grid, "Select", MapEditorTool.Inspect);
                AddMobileToolBtn(grid, "Pan", MapEditorTool.Pan);
                AddMobileToolBtn(grid, "Add ▲", MapEditorTool.AddTriangle);
                AddMobileToolBtn(grid, "Del ▲", MapEditorTool.RemoveTriangle);
                AddMobileToolBtn(grid, "Paint", MapEditorTool.PaintTile);
                AddMobileToolBtn(grid, "Place Gate", MapEditorTool.PlaceGuardianGate);
                AddMobileToolBtn(grid, "Move Gate", MapEditorTool.RelocateGate);
                AddMobileToolBtn(grid, "Route", MapEditorTool.DrawPath);
                AddMobileToolBtn(grid, "Erase Rt", MapEditorTool.ErasePathEdge);
                _mobileSheetContent.Add(grid);
            }
            else if (sheetId == "paint")
            {
                AddMobileRealmBtn("Earth (Talvaris)", "realm_talvaris");
                AddMobileRealmBtn("Fire (Alabarya)", "realm_alabarya");
                AddMobileRealmBtn("Water (Alonawon)", "realm_alonawon");
                AddMobileRealmBtn("Air (Himaraya)", "realm_himaraya");
                AddMobileRealmBtn("Aether (Aetherya)", "realm_aetherya");

                var grid = new VisualElement();
                grid.AddToClassList("me-tool-grid");
                foreach (GameplayTileType t in Enum.GetValues(typeof(GameplayTileType)))
                {
                    GameplayTileType captured = t;
                    var btn = new Button(() =>
                    {
                        SetBrushTileType(captured);
                        SetTool(MapEditorTool.PaintTile);
                    }) { text = captured.ToString() };
                    btn.AddToClassList("me-type-btn");
                    if (BrushTileType == captured) btn.AddToClassList("me-type-btn--active");
                    grid.Add(btn);
                }
                _mobileSheetContent.Add(grid);
            }
            else if (sheetId == "inspect")
            {
                var lbl = new Label(string.IsNullOrEmpty(SelectedTileId)
                    ? "Tap any tile on the board to inspect it."
                    : $"Selected Tile: {SelectedTileId}");
                lbl.AddToClassList("text-parchment");
                _mobileSheetContent.Add(lbl);
            }
            else if (sheetId == "validation")
            {
                foreach (ValidationIssue issue in _cachedIssues)
                {
                    var row = new VisualElement();
                    row.AddToClassList("me-issue-row");
                    row.AddToClassList(issue.Severity == ValidationSeverity.error ? "me-issue-row--error" : "me-issue-row--warning");
                    var msg = new Label(issue.Message);
                    msg.AddToClassList("me-issue-text");
                    row.Add(msg);
                    _mobileSheetContent.Add(row);
                }
            }
        }

        private void AddMobileToolBtn(VisualElement parent, string label, MapEditorTool tool)
        {
            var btn = new Button(() =>
            {
                SetTool(tool);
                CloseMobileSheet();
            }) { text = label };
            btn.AddToClassList("me-tool-btn");
            if (ActiveTool == tool) btn.AddToClassList("me-tool-btn--active");
            parent.Add(btn);
        }

        private void AddMobileRealmBtn(string label, string realmId)
        {
            var btn = new Button(() =>
            {
                SetBrushRealm(realmId);
                SetTool(MapEditorTool.PaintTile);
            }) { text = label };
            btn.AddToClassList("me-swatch-btn");
            if (BrushRealmId == realmId) btn.AddToClassList("me-swatch-btn--active");
            _mobileSheetContent.Add(btn);
        }

        private void OpenFileModal()
        {
            CloseMobileSheet();
            if (_saveNameField != null && CurrentMap != null)
            {
                _saveNameField.SetValueWithoutNotify(string.IsNullOrWhiteSpace(CurrentMap.MapId) ? "custom_map" : CurrentMap.MapId);
            }
            PopulateSavedMapsList();
            _fileModalBackdrop?.AddToClassList("me-modal-backdrop--open");
        }

        private void CloseFileModal()
        {
            _fileModalBackdrop?.RemoveFromClassList("me-modal-backdrop--open");
        }

        private void PopulateSavedMapsList()
        {
            if (_savedMapsList == null) return;
            _savedMapsList.Clear();

            List<string> paths = GetSavedCustomMapPaths();
            if (paths.Count == 0)
            {
                var empty = new Label("No saved maps yet in persistentDataPath/Maps.");
                empty.AddToClassList("text-ash");
                _savedMapsList.Add(empty);
                return;
            }

            foreach (string path in paths)
            {
                string captured = path;
                var row = new VisualElement();
                row.AddToClassList("me-saved-map-row");
                var nameLabel = new Label(Path.GetFileName(captured));
                nameLabel.AddToClassList("text-parchment");
                var loadBtn = new Button(() =>
                {
                    if (LoadMapFromJson(captured))
                    {
                        CloseFileModal();
                    }
                }) { text = "Load" };
                loadBtn.AddToClassList("me-action-btn");
                row.Add(nameLabel);
                row.Add(loadBtn);
                _savedMapsList.Add(row);
            }
        }

        private static void AddKeyValueRow(VisualElement parent, string key, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("me-insp-row");
            var k = new Label(key);
            k.AddToClassList("me-insp-key");
            var v = new Label(value);
            v.AddToClassList("me-insp-val");
            row.Add(k);
            row.Add(v);
            parent.Add(row);
        }

        private static TerrainType ResolveTerrainForRealm(string realmId)
        {
            switch (realmId)
            {
                case "realm_talvaris": return TerrainType.earth;
                case "realm_alabarya": return TerrainType.fire;
                case "realm_alonawon": return TerrainType.water;
                case "realm_himaraya": return TerrainType.air;
                default: return TerrainType.neutral;
            }
        }

        private static string FormatStageName(EditorStage stage)
        {
            switch (stage)
            {
                case EditorStage.build_map: return "Build Map";
                case EditorStage.place_locations: return "Place Locations";
                case EditorStage.create_path: return "Create Path";
                case EditorStage.test_publish: return "Test & Publish";
                default: return stage.ToString();
            }
        }
    }
}
