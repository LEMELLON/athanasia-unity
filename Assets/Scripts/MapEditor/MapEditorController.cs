using System;
using System.Collections.Generic;
using System.IO;
using Athanasia.Core.Data;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.Theme;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Athanasia.MapEditor
{
    public enum MapEditorTool
    {
        Inspect,
        AddTriangle,
        RemoveTriangle,
        PaintTile,
        PlaceGuardianGate,
        RelocateGate,
        DrawPath,
        ErasePathEdge
    }

    /// <summary>
    /// Full 4-stage interactive Map Editor controller for ATHANASIA:
    /// 1. build_map (Add/Remove lattice triangle, Paint tile type & realm)
    /// 2. place_locations (1-click 6-triangle Starting/Guardian Gates + Relocate Gate)
    /// 3. create_path (Add/Remove route edges & AutoTraceSimplePath)
    /// 4. test_publish (Live ValidationEngine, JSON Save/Load, Load Canonical, Play Match)
    /// </summary>
    [DisallowMultipleComponent]
    public class MapEditorController : MonoBehaviour, IPointerClickHandler
    {
        private const int MaxUndoHistory = 30;
        private const string CustomMapsFolderName = "CustomMaps";

        [Header("Theme & Views")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private MapEditorToolbarView toolbarView;
        [SerializeField] private MapEditorInspectorView inspectorView;
        [SerializeField] private Camera worldCamera;

        [Header("UI Chrome")]
        [SerializeField] private RectTransform rootContainer;
        [SerializeField] private RectTransform headerBar;
        [SerializeField] private RectTransform viewportClickArea;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Button backButton;

        private readonly List<string> _undoStack = new List<string>();
        private readonly List<string> _redoStack = new List<string>();
        private readonly Dictionary<string, GridVertex> _vertexMap = new Dictionary<string, GridVertex>();
        private readonly Dictionary<string, TriangleTile> _tileMap = new Dictionary<string, TriangleTile>();

        private List<ValidationIssue> _cachedIssues = new List<ValidationIssue>();
        private string _pendingPathFromTileId;
        private bool _uiBuilt;

        public MapDefinition CurrentMap { get; private set; }
        public EditorStage CurrentStage { get; private set; } = EditorStage.build_map;
        public MapEditorTool ActiveTool { get; private set; } = MapEditorTool.PaintTile;
        public GameplayTileType BrushTileType { get; private set; } = GameplayTileType.daan;
        public string BrushRealmId { get; private set; } = "realm_talvaris";
        public string SelectedTileId { get; private set; }
        public string SelectedGateId { get; private set; }
        public string LastStatusMessage { get; private set; } = "Ready";

        public bool CanUndo => _undoStack.Count > 0;
        public bool CanRedo => _redoStack.Count > 0;
        public bool IsOpen => gameObject.activeSelf && (rootContainer == null || rootContainer.gameObject.activeSelf);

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

            if (_uiBuilt && rootContainer != null && toolbarView != null && inspectorView != null)
            {
                toolbarView.EnsureBuilt(theme);
                inspectorView.EnsureBuilt(theme);
                toolbarView.Bind(this);
                inspectorView.Bind(this);
                RefreshAllViews();
                return;
            }

            RectTransform selfRect = transform as RectTransform;
            if (selfRect == null)
            {
                selfRect = gameObject.AddComponent<RectTransform>();
            }
            selfRect.anchorMin = Vector2.zero;
            selfRect.anchorMax = Vector2.one;
            selfRect.offsetMin = Vector2.zero;
            selfRect.offsetMax = Vector2.zero;

            if (rootContainer == null)
            {
                var rootGo = new GameObject("MapEditorRoot", typeof(RectTransform));
                rootGo.transform.SetParent(transform, false);
                rootContainer = rootGo.GetComponent<RectTransform>();
                rootContainer.anchorMin = Vector2.zero;
                rootContainer.anchorMax = Vector2.one;
                rootContainer.offsetMin = Vector2.zero;
                rootContainer.offsetMax = Vector2.zero;
            }

            BuildHeaderBar();
            BuildViewportClickArea();
            BuildToolbarView();
            BuildInspectorView();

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
            EnsureBuilt(theme);
            gameObject.SetActive(true);
            if (rootContainer != null)
            {
                rootContainer.gameObject.SetActive(true);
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
                RefreshAllViews();
            }
        }

        public void CloseEditor()
        {
            if (rootContainer != null)
            {
                rootContainer.gameObject.SetActive(false);
            }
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
            if (!string.IsNullOrEmpty(tileId))
            {
                Gate gate = GateEngine.GetTileGate(tileId, CurrentMap?.Gates);
                if (gate != null)
                {
                    SelectedGateId = gate.Id;
                }
            }
            RefreshAllViews();
        }

        public void SelectGate(string gateId)
        {
            SelectedGateId = gateId;
            if (!string.IsNullOrEmpty(gateId) && CurrentMap != null)
            {
                foreach (Gate g in CurrentMap.Gates)
                {
                    if (g.Id == gateId && g.TriangleTileIds.Count > 0)
                    {
                        SelectedTileId = g.TriangleTileIds[0];
                        break;
                    }
                }
            }
            RefreshAllViews();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData == null || CurrentMap == null)
            {
                return;
            }

            Camera cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null)
            {
                return;
            }

            Vector3 world = cam.ScreenToWorldPoint(new Vector3(eventData.position.x, eventData.position.y, Mathf.Abs(cam.transform.position.z)));
            HandleWorldPointClicked(new Vector2(world.x, world.y));
        }

        public void HandleWorldPointClicked(Vector2 worldPos)
        {
            if (CurrentMap == null)
            {
                return;
            }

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
            if (CurrentMap == null || string.IsNullOrEmpty(tileId))
            {
                return;
            }

            SelectTile(tileId);

            switch (ActiveTool)
            {
                case MapEditorTool.Inspect:
                    SetStatus($"Selected {tileId}");
                    break;

                case MapEditorTool.RemoveTriangle:
                    RemoveTriangle(tileId);
                    break;

                case MapEditorTool.PaintTile:
                    PaintTile(tileId, BrushTileType, BrushRealmId);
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
            if (CurrentMap == null || CurrentMap.Grid == null)
            {
                return false;
            }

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
            if (CurrentMap == null || CurrentMap.Grid == null)
            {
                return false;
            }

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
                SelectedTileId = existing.Id;
                TouchMap();
                SetStatus($"Re-enabled triangle {id}.");
                CommitMapMutation();
                return true;
            }

            PushUndoSnapshot();
            TriangleTile tile = TriangularLattice.CreateTriangleTile(
                orientation,
                q,
                r,
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                _vertexMap,
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            tile.TileType = BrushTileType;
            tile.RealmId = BrushRealmId;
            tile.Terrain = ResolveTerrainForRealm(BrushRealmId);
            tile.Label = $"{BrushTileType} ({q},{r})";

            CurrentMap.TriangleTiles.Add(tile);
            CurrentMap.Vertices = new List<GridVertex>(_vertexMap.Values);
            SelectedTileId = tile.Id;
            TouchMap();
            SetStatus($"Added triangle {tile.Id}.");
            CommitMapMutation();
            return true;
        }

        public bool RemoveTriangle(string tileId)
        {
            if (CurrentMap == null || !_tileMap.TryGetValue(tileId, out TriangleTile tile))
            {
                return false;
            }

            if (tile.IsAetherya == true || (tile.HulingHamonRegionIds != null && tile.HulingHamonRegionIds.Contains("region_aetherya")))
            {
                SetStatus("Cannot remove Aetherya sanctuary cells.");
                return false;
            }

            if (tile.GateIds != null && tile.GateIds.Count > 0)
            {
                SetStatus("Cannot remove a cell belonging to a Gate. Delete or relocate the Gate first.");
                return false;
            }

            PushUndoSnapshot();
            CurrentMap.TriangleTiles.Remove(tile);
            foreach (RouteDefinition route in CurrentMap.Routes)
            {
                route.Edges.RemoveAll(e => e.FromTileId == tileId || e.ToTileId == tileId);
            }
            if (SelectedTileId == tileId)
            {
                SelectedTileId = null;
            }
            TouchMap();
            SetStatus($"Removed triangle {tileId}.");
            CommitMapMutation();
            return true;
        }

        public bool PlaceGuardianGateAtWorldPos(Vector2 worldPos)
        {
            if (CurrentMap == null || CurrentMap.Grid == null)
            {
                return false;
            }

            NearestLatticeVertexResult nearest = TriangularLattice.FindNearestLatticeVertex(
                new Point2D { X = worldPos.x, Y = worldPos.y },
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            return PlaceGuardianGate(nearest.Q, nearest.R);
        }

        public bool PlaceGuardianGate(int centerQ, int centerR, string gateName = null)
        {
            if (CurrentMap == null || CurrentMap.Grid == null)
            {
                return false;
            }

            PlaceGateResult result = GateEngine.PlaceGuardianGateAtLatticeVertex(
                centerQ,
                centerR,
                gateName,
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.TriangleTiles,
                CurrentMap.Gates,
                _vertexMap,
                null,
                null,
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            if (!result.Success)
            {
                SetStatus($"Gate placement failed: {result.Error}");
                return false;
            }

            PushUndoSnapshot();
            if (result.NewTiles != null)
            {
                CurrentMap.TriangleTiles.AddRange(result.NewTiles);
            }
            CurrentMap.Vertices = new List<GridVertex>(_vertexMap.Values);

            RebuildTileLookup();
            foreach (string tid in result.Gate.TriangleTileIds)
            {
                if (_tileMap.TryGetValue(tid, out TriangleTile t))
                {
                    if (!t.GateIds.Contains(result.Gate.Id))
                    {
                        t.GateIds.Add(result.Gate.Id);
                    }
                    t.Label = result.Gate.Name;
                }
            }

            CurrentMap.Gates.Add(result.Gate);
            SelectedGateId = result.Gate.Id;
            TouchMap();
            SetStatus($"Placed {result.Gate.Name} at ({centerQ}, {centerR}).");
            CommitMapMutation();
            return true;
        }

        public bool RelocateSelectedGateAtWorldPos(Vector2 worldPos)
        {
            if (CurrentMap == null || CurrentMap.Grid == null)
            {
                return false;
            }

            string targetGateId = SelectedGateId;
            if (string.IsNullOrEmpty(targetGateId) && CurrentMap.Gates.Count > 0)
            {
                targetGateId = CurrentMap.Gates[0].Id;
            }

            if (string.IsNullOrEmpty(targetGateId))
            {
                SetStatus("No gate selected to relocate.");
                return false;
            }

            NearestLatticeVertexResult nearest = TriangularLattice.FindNearestLatticeVertex(
                new Point2D { X = worldPos.x, Y = worldPos.y },
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            return RelocateGate(targetGateId, nearest.Q, nearest.R);
        }

        public bool RelocateGate(string gateId, int newCenterQ, int newCenterR)
        {
            if (CurrentMap == null || CurrentMap.Grid == null)
            {
                return false;
            }

            RelocateGateResult result = GateEngine.RelocateGate(
                gateId,
                newCenterQ,
                newCenterR,
                CurrentMap.Grid.Spacing,
                CurrentMap.Grid.Origin ?? new Point2D(),
                CurrentMap.TriangleTiles,
                CurrentMap.Gates,
                _vertexMap,
                CurrentMap.Grid.Orientation ?? TriangularLattice.OrientationVerticalColumns);

            if (!result.Success)
            {
                SetStatus($"Relocate gate failed: {result.Error}");
                return false;
            }

            PushUndoSnapshot();
            CurrentMap.TriangleTiles = result.UpdatedTiles;
            CurrentMap.Vertices = new List<GridVertex>(_vertexMap.Values);

            for (int i = 0; i < CurrentMap.Gates.Count; i++)
            {
                if (CurrentMap.Gates[i].Id == gateId)
                {
                    CurrentMap.Gates[i] = result.UpdatedGate;
                    break;
                }
            }

            SelectedGateId = gateId;
            TouchMap();
            SetStatus($"Relocated {result.UpdatedGate.Name} to ({newCenterQ}, {newCenterR}).");
            CommitMapMutation();
            return true;
        }

        public bool DeleteGate(string gateId)
        {
            if (CurrentMap == null || string.IsNullOrEmpty(gateId))
            {
                return false;
            }

            Gate gate = CurrentMap.Gates.Find(g => g.Id == gateId);
            if (gate == null)
            {
                return false;
            }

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
            if (SelectedGateId == gateId)
            {
                SelectedGateId = null;
            }
            TouchMap();
            SetStatus($"Deleted {gate.Name}.");
            CommitMapMutation();
            return true;
        }

        public bool ConnectPathTiles(string fromTileId, string toTileId)
        {
            if (CurrentMap == null)
            {
                return false;
            }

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
            if (CurrentMap == null || CurrentMap.Routes.Count == 0)
            {
                return false;
            }

            RouteDefinition route = EnsureActiveRoute();
            if (route.Edges.Count == 0)
            {
                SetStatus("Route has no edges to remove.");
                return false;
            }

            string lastEdgeId = route.Edges[route.Edges.Count - 1].Id;
            return RemoveRouteEdge(lastEdgeId);
        }

        public bool RemoveRouteEdge(string edgeId)
        {
            if (CurrentMap == null || string.IsNullOrEmpty(edgeId))
            {
                return false;
            }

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
            if (CurrentMap == null)
            {
                return false;
            }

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
            if (_undoStack.Count == 0 || CurrentMap == null)
            {
                return;
            }

            _redoStack.Add(JsonConvert.SerializeObject(CurrentMap));
            string prevJson = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);

            MapDefinition prevMap = JsonConvert.DeserializeObject<MapDefinition>(prevJson);
            ApplyLoadedMap(prevMap, "Undid last edit.");
        }

        public void Redo()
        {
            if (_redoStack.Count == 0 || CurrentMap == null)
            {
                return;
            }

            _undoStack.Add(JsonConvert.SerializeObject(CurrentMap));
            string nextJson = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);

            MapDefinition nextMap = JsonConvert.DeserializeObject<MapDefinition>(nextJson);
            ApplyLoadedMap(nextMap, "Redid edit.");
        }

        public List<ValidationIssue> GetValidationIssues()
        {
            if (CurrentMap == null)
            {
                return new List<ValidationIssue>();
            }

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
            if (CurrentMap == null)
            {
                return null;
            }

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
            if (CurrentMap == null)
            {
                return false;
            }

            List<ValidationIssue> issues = GetValidationIssues();
            int errorCount = 0;
            foreach (ValidationIssue issue in issues)
            {
                if (issue.Severity == ValidationSeverity.error)
                {
                    errorCount++;
                }
            }

            if (errorCount > 0)
            {
                SetStatus($"Cannot play map: {errorCount} validation error(s) remaining.");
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
            _pendingPathFromTileId = null;

            RebuildLookupsAndAdjacency();
            _cachedIssues = ValidationEngine.ValidateMap(CurrentMap);
            SetStatus(statusMsg);
            OnMapChanged?.Invoke(CurrentMap);
            OnValidationUpdated?.Invoke(_cachedIssues);
            RefreshAllViews();
        }

        private void CommitMapMutation()
        {
            RebuildLookupsAndAdjacency();
            _cachedIssues = ValidationEngine.ValidateMap(CurrentMap);
            OnMapChanged?.Invoke(CurrentMap);
            OnValidationUpdated?.Invoke(_cachedIssues);
            RefreshAllViews();
        }

        private void RebuildLookupsAndAdjacency()
        {
            if (CurrentMap == null)
            {
                return;
            }

            _vertexMap.Clear();
            foreach (GridVertex v in CurrentMap.Vertices)
            {
                if (v != null && !string.IsNullOrEmpty(v.Id))
                {
                    _vertexMap[v.Id] = v;
                }
            }

            RebuildTileLookup();
            AdjacencyBuildResult adj = TriangularLattice.BuildAdjacency(CurrentMap.TriangleTiles);
            CurrentMap.Adjacency = adj.Adjacency;
        }

        private void RebuildTileLookup()
        {
            _tileMap.Clear();
            if (CurrentMap == null)
            {
                return;
            }
            foreach (TriangleTile t in CurrentMap.TriangleTiles)
            {
                if (t != null && !string.IsNullOrEmpty(t.Id))
                {
                    _tileMap[t.Id] = t;
                }
            }
        }

        private void PushUndoSnapshot()
        {
            if (CurrentMap == null)
            {
                return;
            }
            _undoStack.Add(JsonConvert.SerializeObject(CurrentMap));
            if (_undoStack.Count > MaxUndoHistory)
            {
                _undoStack.RemoveAt(0);
            }
            _redoStack.Clear();
        }

        private void TouchMap()
        {
            if (CurrentMap == null)
            {
                return;
            }
            CurrentMap.Version = Math.Max(1, CurrentMap.Version + 1);
            CurrentMap.UpdatedAt = DateTime.UtcNow.ToString("o");
        }

        private RouteDefinition EnsureActiveRoute()
        {
            if (CurrentMap.Routes == null)
            {
                CurrentMap.Routes = new List<RouteDefinition>();
            }

            if (CurrentMap.Routes.Count == 0)
            {
                Gate startGate = GateEngine.GetStartingGate(CurrentMap.Gates);
                string startId = startGate != null ? startGate.TriggerTileId : SelectedTileId;
                var route = new RouteDefinition
                {
                    Id = "route_custom_linear",
                    Name = "Custom Journey Route",
                    Mode = "simple",
                    StartTileId = startId,
                    EndTileId = CanonicalMapFactory.CanonicalAetheryaEntryTileId,
                    Edges = new List<RouteEdge>(),
                    TileIds = !string.IsNullOrEmpty(startId) ? new List<string> { startId } : new List<string>(),
                    AllowLoops = false,
                    Status = RouteStatus.draft
                };
                CurrentMap.Routes.Add(route);
                CurrentMap.ActiveRouteId = route.Id;
            }

            return CurrentMap.Routes[0];
        }

        private void ReplaceActiveRoute(RouteDefinition updated)
        {
            if (CurrentMap.Routes.Count == 0)
            {
                CurrentMap.Routes.Add(updated);
            }
            else
            {
                CurrentMap.Routes[0] = updated;
            }
            CurrentMap.ActiveRouteId = updated.Id;
        }

        private void RemoveEdgesTouchingTile(string tileId)
        {
            if (CurrentMap == null || CurrentMap.Routes.Count == 0)
            {
                return;
            }

            RouteDefinition route = EnsureActiveRoute();
            RouteEdge match = route.Edges.Find(e => e.FromTileId == tileId || e.ToTileId == tileId);
            if (match == null)
            {
                SetStatus($"No route edge connected to {tileId}.");
                return;
            }

            RemoveRouteEdge(match.Id);
        }

        private void SetStatus(string msg)
        {
            LastStatusMessage = msg;
            if (statusLabel != null)
            {
                statusLabel.text = msg;
            }
        }

        private void RefreshAllViews()
        {
            if (titleLabel != null && CurrentMap != null)
            {
                titleLabel.text = $"ATHANASIA MAP EDITOR — {CurrentMap.Name}";
            }
            if (statusLabel != null)
            {
                statusLabel.text = LastStatusMessage;
            }
            if (toolbarView != null)
            {
                toolbarView.Refresh(this);
            }
            if (inspectorView != null)
            {
                inspectorView.Refresh(this, _cachedIssues);
            }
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
                case EditorStage.build_map: return "1. Build Map";
                case EditorStage.place_locations: return "2. Place Locations";
                case EditorStage.create_path: return "3. Create Path";
                case EditorStage.test_publish: return "4. Test & Publish";
                default: return stage.ToString();
            }
        }

        private void BuildHeaderBar()
        {
            if (headerBar != null)
            {
                return;
            }

            var barGo = new GameObject("EditorHeaderBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(rootContainer, false);
            headerBar = barGo.GetComponent<RectTransform>();
            headerBar.anchorMin = new Vector2(0f, 1f);
            headerBar.anchorMax = new Vector2(1f, 1f);
            headerBar.pivot = new Vector2(0.5f, 1f);
            headerBar.sizeDelta = new Vector2(0f, 64f);
            headerBar.anchoredPosition = Vector2.zero;

            var bg = barGo.GetComponent<Image>();
            bg.color = theme.BackdropDark;

            var titleGo = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(headerBar, false);
            var titleRect = titleGo.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 0f);
            titleRect.anchorMax = new Vector2(0.5f, 1f);
            titleRect.offsetMin = new Vector2(20f, 4f);
            titleRect.offsetMax = new Vector2(0f, -4f);

            titleLabel = titleGo.GetComponent<TextMeshProUGUI>();
            titleLabel.fontSize = 22f;
            titleLabel.fontStyle = FontStyles.Bold;
            titleLabel.color = theme.AntiqueGold;
            titleLabel.alignment = TextAlignmentOptions.MidlineLeft;
            titleLabel.text = "ATHANASIA MAP EDITOR";

            var statusGo = new GameObject("StatusText", typeof(RectTransform), typeof(TextMeshProUGUI));
            statusGo.transform.SetParent(headerBar, false);
            var statusRect = statusGo.GetComponent<RectTransform>();
            statusRect.anchorMin = new Vector2(0.5f, 0f);
            statusRect.anchorMax = new Vector2(0.85f, 1f);
            statusRect.offsetMin = new Vector2(8f, 4f);
            statusRect.offsetMax = new Vector2(-8f, -4f);

            statusLabel = statusGo.GetComponent<TextMeshProUGUI>();
            statusLabel.fontSize = 15f;
            statusLabel.color = theme.ParchmentLight;
            statusLabel.alignment = TextAlignmentOptions.MidlineRight;
            statusLabel.text = LastStatusMessage;

            var backGo = new GameObject("BackToHubButton", typeof(RectTransform), typeof(Image), typeof(Button));
            backGo.transform.SetParent(headerBar, false);
            var backRect = backGo.GetComponent<RectTransform>();
            backRect.anchorMin = new Vector2(1f, 0.5f);
            backRect.anchorMax = new Vector2(1f, 0.5f);
            backRect.pivot = new Vector2(1f, 0.5f);
            backRect.sizeDelta = new Vector2(150f, 46f);
            backRect.anchoredPosition = new Vector2(-16f, 0f);

            backGo.GetComponent<Image>().color = theme.ParchmentDark;
            backButton = backGo.GetComponent<Button>();
            backButton.onClick.AddListener(CloseEditor);

            var backTxtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            backTxtGo.transform.SetParent(backRect, false);
            var backTxtRect = backTxtGo.GetComponent<RectTransform>();
            backTxtRect.anchorMin = Vector2.zero;
            backTxtRect.anchorMax = Vector2.one;
            backTxtRect.offsetMin = Vector2.zero;
            backTxtRect.offsetMax = Vector2.zero;
            var backTxt = backTxtGo.GetComponent<TextMeshProUGUI>();
            backTxt.text = "Exit Editor";
            backTxt.fontSize = 16f;
            backTxt.fontStyle = FontStyles.Bold;
            backTxt.color = theme.ParchmentLight;
            backTxt.alignment = TextAlignmentOptions.Center;
        }

        private void BuildViewportClickArea()
        {
            if (viewportClickArea != null)
            {
                return;
            }

            var areaGo = new GameObject("EditorViewportClickArea", typeof(RectTransform), typeof(Image));
            areaGo.transform.SetParent(rootContainer, false);
            viewportClickArea = areaGo.GetComponent<RectTransform>();
            viewportClickArea.anchorMin = Vector2.zero;
            viewportClickArea.anchorMax = Vector2.one;
            viewportClickArea.offsetMin = new Vector2(290f, 0f);
            viewportClickArea.offsetMax = new Vector2(-370f, -64f);

            var img = areaGo.GetComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0.01f);
            img.raycastTarget = true;
        }

        private void BuildToolbarView()
        {
            if (toolbarView == null)
            {
                var go = new GameObject("MapEditorToolbarView", typeof(RectTransform), typeof(MapEditorToolbarView));
                go.transform.SetParent(rootContainer, false);
                toolbarView = go.GetComponent<MapEditorToolbarView>();
            }
            toolbarView.EnsureBuilt(theme);
            toolbarView.Bind(this);
        }

        private void BuildInspectorView()
        {
            if (inspectorView == null)
            {
                var go = new GameObject("MapEditorInspectorView", typeof(RectTransform), typeof(MapEditorInspectorView));
                go.transform.SetParent(rootContainer, false);
                inspectorView = go.GetComponent<MapEditorInspectorView>();
            }
            inspectorView.EnsureBuilt(theme);
            inspectorView.Bind(this);
        }
    }
}
