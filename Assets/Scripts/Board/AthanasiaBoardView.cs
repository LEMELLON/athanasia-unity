using System;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Athanasia.Board
{
    using BoardModel = Athanasia.Core.Models.Board;

    public enum BoardVisualMode
    {
        EditorialDarkVector,
        PaintedParchment
    }

    /// <summary>
    /// High-performance batched 2D tabletop board renderer for ATHANASIA:
    /// - 1 single dynamic Mesh for all enabled triangular tiles (vertex colors, 1 shared URP unlit Material)
    /// - 1 single dynamic line Mesh for compass watermark, tile borders, gate hex outlines, Aetherya border, and dashed gradient route
    /// - Analytic point-in-triangle & waypoint hit-testing (zero PolygonCollider2D per tile)
    /// - Coordinate-agnostic MapBounds normalization into a centered 10x10 world space
    /// - EditorialDarkVector (default) and PaintedParchment visual modes
    /// - Shared-material waypoint nodes & PlayerPawnView management
    /// </summary>
    public class AthanasiaBoardView : MonoBehaviour
    {
        private const string UrpSpriteUnlitShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        private const float TargetBoardWorldExtent = 9.4f;
        private const float BackgroundWorldSize = 10.8f;

        [Header("Assets & Theme")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private Sprite mapBackgroundSprite;
        [SerializeField] private Sprite[] realmEmblemSprites;
        [SerializeField] private TabletopAudioController audioController;
        [SerializeField] private BoardVisualMode visualMode = BoardVisualMode.EditorialDarkVector;

        private struct TileHitRecord
        {
            public TriangleTile Tile;
            public Vector2 V0;
            public Vector2 V1;
            public Vector2 V2;
            public float MinX;
            public float MaxX;
            public float MinY;
            public float MaxY;
            public int VertexStart;
        }

        private struct WaypointNodeRecord
        {
            public int SpaceIndex;
            public Vector2 WorldPos;
            public float Radius;
            public GameObject Root;
        }

        private SpriteRenderer _backgroundRenderer;
        private Transform _tilesRoot;
        private Transform _linesRoot;
        private Transform _spacesRoot;
        private Transform _gatesRoot;
        private Transform _pawnsRoot;

        private MeshFilter _tileMeshFilter;
        private MeshRenderer _tileMeshRenderer;
        private Mesh _tileMesh;

        private MeshFilter _lineMeshFilter;
        private MeshRenderer _lineMeshRenderer;
        private Mesh _lineMesh;

        private Material _sharedTileMaterial;

        private readonly Dictionary<string, Sprite> _emblemByName = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, GateMedallionView> _gateViews = new Dictionary<string, GateMedallionView>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlayerPawnView> _pawnViews = new Dictionary<string, PlayerPawnView>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _lastPlayerPositions = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, Vector3> _normalizedVertices = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        private readonly Dictionary<string, TileHitRecord> _tileRecordById = new Dictionary<string, TileHitRecord>(StringComparer.Ordinal);
        private readonly List<TileHitRecord> _tileRecords = new List<TileHitRecord>(256);
        private readonly List<WaypointNodeRecord> _waypointNodes = new List<WaypointNodeRecord>(64);

        // Reusable mesh buffers
        private readonly List<Vector3> _tileVerts = new List<Vector3>(768);
        private readonly List<Color> _tileColors = new List<Color>(768);
        private readonly List<int> _tileIndices = new List<int>(768);

        private readonly List<Vector3> _lineVerts = new List<Vector3>(4096);
        private readonly List<Color> _lineColors = new List<Color>(4096);
        private readonly List<int> _lineIndices = new List<int>(6144);

        private static Sprite _sharedDiscSprite;
        private static Sprite _sharedRingSprite;
        private static readonly Dictionary<string, Sprite> _labelSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        private MapDefinition _currentMap;
        private BoardModel _currentBoard;
        private GameState _lastGameState;
        private string _selectedTileId;
        private bool _isEditorMode;

        private Vector2 _rawCenter;
        private float _normScale = 1f;
        private Bounds _normalizedBounds = new Bounds(Vector3.zero, new Vector3(10f, 10f, 0.1f));

        // Pointer click tracking (distinguishes click from pan drag)
        private bool _pointerDownActive;
        private Vector2 _pointerDownScreenPos;

        public BoardVisualMode VisualMode => visualMode;
        public MapDefinition CurrentMap => _currentMap;
        public BoardModel CurrentBoard => _currentBoard;
        public Bounds NormalizedWorldBounds => _normalizedBounds;
        public IReadOnlyDictionary<string, GateMedallionView> GateViews => _gateViews;
        public IReadOnlyDictionary<string, PlayerPawnView> PawnViews => _pawnViews;

        public event Action<TriangleTile> OnTileClicked;
        public event Action<int> OnSpaceClicked;
        public event Action<PlayerPawnView> OnPawnClicked;
        public event Action<BoardVisualMode> OnVisualModeChanged;

        private void Awake()
        {
            EnsureHierarchy();
            IndexEmblems();
            ApplyVisualModeInternal();
        }

        private void OnDestroy()
        {
            if (_tileMesh != null) Destroy(_tileMesh);
            if (_lineMesh != null) Destroy(_lineMesh);
            if (_sharedTileMaterial != null) Destroy(_sharedTileMaterial);
        }

        private void Update()
        {
            ProcessPointerClicks();
        }

        public void SetThemeAndArt(
            AthanasiaThemeSO themeAsset,
            Sprite backgroundSprite,
            IReadOnlyList<Sprite> emblems,
            TabletopAudioController audio = null)
        {
            if (themeAsset != null) theme = themeAsset;
            if (backgroundSprite != null) mapBackgroundSprite = backgroundSprite;
            if (audio != null) audioController = audio;

            if (emblems != null)
            {
                var arr = new Sprite[emblems.Count];
                for (int i = 0; i < emblems.Count; i++) arr[i] = emblems[i];
                realmEmblemSprites = arr;
            }

            EnsureHierarchy();
            IndexEmblems();
            ApplyBackgroundSprite();
            ApplyVisualModeInternal();
            RebuildAllMeshes();
        }

        public void SetVisualMode(BoardVisualMode mode)
        {
            if (visualMode == mode) return;
            visualMode = mode;
            ApplyVisualModeInternal();
            RebuildAllMeshes();
            OnVisualModeChanged?.Invoke(visualMode);
        }

        public void ToggleVisualMode()
        {
            SetVisualMode(visualMode == BoardVisualMode.EditorialDarkVector
                ? BoardVisualMode.PaintedParchment
                : BoardVisualMode.EditorialDarkVector);
        }

        public void LoadMap(MapDefinition map)
        {
            _currentMap = map;
            _selectedTileId = null;
            EnsureHierarchy();
            ClearGates();
            ClearWaypointNodes();

            if (map == null)
            {
                _tileMesh.Clear();
                _lineMesh.Clear();
                _tileRecords.Clear();
                _tileRecordById.Clear();
                return;
            }

            ComputeNormalizationTransform(map, _currentBoard);
            BuildNormalizedVertices(map);
            RebuildTileMesh();
            RebuildLineMesh();
            BuildGateMedallions(map);
            if (_currentBoard != null)
            {
                RebuildWaypointNodes();
            }
            ApplyVisualModeInternal();
        }

        public void SyncState(GameState state, bool animateMovement = true)
        {
            if (state == null) return;

            EnsureHierarchy();
            _lastGameState = state;
            bool boardChanged = !ReferenceEquals(_currentBoard, state.Board);
            _currentBoard = state.Board;

            if (boardChanged && _currentMap != null)
            {
                ComputeNormalizationTransform(_currentMap, _currentBoard);
                BuildNormalizedVertices(_currentMap);
                RebuildTileMesh();
                RebuildWaypointNodes();
                RebuildLineMesh();
                RepositionGateMedallions();
            }
            else
            {
                // Gate unlock states may have changed, refresh colors & line mesh
                RefreshTileAndLineColors();
                RefreshWaypointNodeStates();
            }

            // 1. Sync gate unlock states.
            if (state.GateUnlockedState != null)
            {
                foreach (KeyValuePair<string, GateMedallionView> kv in _gateViews)
                {
                    bool unlocked = kv.Value.Gate != null && kv.Value.Gate.Kind == GateKind.starting_gate;
                    if (state.GateUnlockedState.TryGetValue(kv.Key, out bool stateUnlocked))
                    {
                        unlocked = unlocked || stateUnlocked;
                    }
                    kv.Value.SetUnlocked(unlocked);
                }
            }

            // 2. Group players by board space index for multi-pawn clustering.
            var playersBySpace = new Dictionary<int, List<PlayerState>>();
            var activePlayerIds = new HashSet<string>(StringComparer.Ordinal);
            if (state.Players != null)
            {
                foreach (PlayerState player in state.Players.Values)
                {
                    if (player == null || string.IsNullOrEmpty(player.Id)) continue;
                    activePlayerIds.Add(player.Id);
                    if (!playersBySpace.TryGetValue(player.Position, out List<PlayerState> bucket))
                    {
                        bucket = new List<PlayerState>(4);
                        playersBySpace[player.Position] = bucket;
                    }
                    bucket.Add(player);
                }
            }

            // Remove stale pawns
            var toRemove = new List<string>();
            foreach (string existingId in _pawnViews.Keys)
            {
                if (!activePlayerIds.Contains(existingId)) toRemove.Add(existingId);
            }
            foreach (string id in toRemove)
            {
                if (_pawnViews.TryGetValue(id, out PlayerPawnView pawn) && pawn != null)
                {
                    pawn.OnPawnClicked -= HandlePawnClicked;
                    Destroy(pawn.gameObject);
                }
                _pawnViews.Remove(id);
                _lastPlayerPositions.Remove(id);
            }

            // 3. Create/update each player pawn.
            foreach (KeyValuePair<int, List<PlayerState>> spaceGroup in playersBySpace)
            {
                int spaceIdx = spaceGroup.Key;
                List<PlayerState> occupants = spaceGroup.Value;
                occupants.Sort((a, b) => a.SeatIndex.CompareTo(b.SeatIndex));

                Vector3 baseWorldPos = GetSpaceWorldPosition(spaceIdx);
                for (int slot = 0; slot < occupants.Count; slot++)
                {
                    PlayerState player = occupants[slot];
                    if (!_pawnViews.TryGetValue(player.Id, out PlayerPawnView pawn) || pawn == null)
                    {
                        var pawnGo = new GameObject($"Pawn_{player.Id}");
                        pawnGo.transform.SetParent(_pawnsRoot, false);
                        pawn = pawnGo.AddComponent<PlayerPawnView>();
                        pawn.Initialize(player, theme, audioController);
                        pawn.OnPawnClicked += HandlePawnClicked;
                        _pawnViews[player.Id] = pawn;
                        _lastPlayerPositions[player.Id] = player.Position;
                        pawn.SetRestingPosition(baseWorldPos, slot, occupants.Count, immediate: true);
                    }
                    else
                    {
                        pawn.SyncPlayerVisual(player);
                        bool moved = _lastPlayerPositions.TryGetValue(player.Id, out int prevPos) && prevPos != player.Position;
                        _lastPlayerPositions[player.Id] = player.Position;

                        Vector3 offset = PlayerPawnView.ComputeMultiPawnOffset(slot, occupants.Count);
                        Vector3 restingPos = baseWorldPos + offset;

                        if (moved && animateMovement && state.PendingMovementPath != null && state.PendingMovementPath.Count > 0)
                        {
                            var waypoints = new List<Vector3>(state.PendingMovementPath.Count);
                            foreach (int pathIdx in state.PendingMovementPath)
                            {
                                waypoints.Add(GetSpaceWorldPosition(pathIdx));
                            }
                            pawn.MoveAlongPath(waypoints, restingPos);
                        }
                        else
                        {
                            pawn.SetRestingPosition(baseWorldPos, slot, occupants.Count, immediate: true);
                        }
                    }

                    pawn.SetActiveTurn(string.Equals(player.Id, state.ActivePlayerId, StringComparison.Ordinal));
                }
            }
        }

        public void SetEditorMode(bool editorMode)
        {
            if (_isEditorMode == editorMode) return;
            _isEditorMode = editorMode;
            RebuildTileMesh();
            RebuildLineMesh();
        }

        public void SetSelectedTile(string tileId)
        {
            if (string.Equals(_selectedTileId, tileId, StringComparison.Ordinal)) return;
            _selectedTileId = tileId;
            RefreshTileAndLineColors();
        }

        public void SetTargetablePlayers(IEnumerable<string> playerIds, Color? ringColor = null)
        {
            var targets = new HashSet<string>(playerIds ?? Array.Empty<string>(), StringComparer.Ordinal);
            foreach (KeyValuePair<string, PlayerPawnView> kv in _pawnViews)
            {
                kv.Value.SetTargetable(targets.Contains(kv.Key), ringColor);
            }
        }

        public void ClearTargetablePlayers()
        {
            foreach (PlayerPawnView pawn in _pawnViews.Values)
            {
                pawn.SetTargetable(false);
            }
        }

        public Vector3 NormalizePoint(double x, double y)
        {
            return new Vector3(
                ((float)x - _rawCenter.x) * _normScale,
                ((float)y - _rawCenter.y) * _normScale,
                0f);
        }

        public Vector3 NormalizePoint(Point2D pt)
        {
            return pt == null ? Vector3.zero : NormalizePoint(pt.X, pt.Y);
        }

        public Vector3 GetSpaceWorldPosition(int spaceIndex)
        {
            if (_currentBoard?.Spaces != null && spaceIndex >= 0 && spaceIndex < _currentBoard.Spaces.Count)
            {
                BoardSpace space = _currentBoard.Spaces[spaceIndex];
                if (space?.Coordinates != null)
                {
                    return NormalizePoint(space.Coordinates);
                }
            }
            return Vector3.zero;
        }

        public Vector2 GetPlayerScreenPosition(string playerId, Camera cam = null)
        {
            Camera resolvedCam = cam != null ? cam : Camera.main;
            if (resolvedCam == null || string.IsNullOrEmpty(playerId)) return Vector2.zero;

            if (_pawnViews.TryGetValue(playerId, out PlayerPawnView pawn) && pawn != null)
            {
                return resolvedCam.WorldToScreenPoint(pawn.transform.position);
            }
            return Vector2.zero;
        }

        public string FindPlayerAtScreenPosition(Vector2 screenPos, Camera cam = null)
        {
            Camera resolvedCam = cam != null ? cam : Camera.main;
            if (resolvedCam == null) return null;

            Vector3 worldPoint = resolvedCam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(resolvedCam.transform.position.z)));
            return FindPlayerAtWorldPosition(new Vector2(worldPoint.x, worldPoint.y));
        }

        public string FindPlayerAtWorldPosition(Vector2 worldPos)
        {
            const float maxWorldRadius = 0.30f;
            float bestDist = maxWorldRadius;
            string bestId = null;

            foreach (KeyValuePair<string, PlayerPawnView> kv in _pawnViews)
            {
                if (kv.Value == null) continue;
                float d = Vector2.Distance(worldPos, kv.Value.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestId = kv.Key;
                }
            }
            return bestId;
        }

        public int FindSpaceAtWorldPosition(Vector2 worldPos)
        {
            for (int i = _waypointNodes.Count - 1; i >= 0; i--)
            {
                WaypointNodeRecord node = _waypointNodes[i];
                if (Vector2.Distance(worldPos, node.WorldPos) <= node.Radius * 1.15f)
                {
                    return node.SpaceIndex;
                }
            }
            return -1;
        }

        public TriangleTile FindTileAtWorldPosition(Vector2 worldPos)
        {
            for (int i = _tileRecords.Count - 1; i >= 0; i--)
            {
                TileHitRecord rec = _tileRecords[i];
                if (worldPos.x < rec.MinX || worldPos.x > rec.MaxX ||
                    worldPos.y < rec.MinY || worldPos.y > rec.MaxY)
                {
                    continue;
                }

                if (PointInTriangle(worldPos, rec.V0, rec.V1, rec.V2))
                {
                    return rec.Tile;
                }
            }
            return null;
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Sign2D(p, a, b);
            float d2 = Sign2D(p, b, c);
            float d3 = Sign2D(p, c, a);

            bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
            bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
            return !(hasNeg && hasPos);
        }

        private static float Sign2D(Vector2 p1, Vector2 p2, Vector2 p3)
        {
            return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        }

        private void ProcessPointerClicks()
        {
            bool downThisFrame = false;
            bool upThisFrame = false;
            Vector2 screenPos = Vector2.zero;
            int pointerId = -1;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                screenPos = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame) downThisFrame = true;
                if (mouse.leftButton.wasReleasedThisFrame) upThisFrame = true;
            }

            Touchscreen touch = Touchscreen.current;
            if (!downThisFrame && !upThisFrame && touch != null && touch.touches.Count > 0)
            {
                var primary = touch.touches[0];
                var phase = primary.phase.ReadValue();
                screenPos = primary.position.ReadValue();
                pointerId = primary.touchId.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.Began) downThisFrame = true;
                else if (phase == UnityEngine.InputSystem.TouchPhase.Ended) upThisFrame = true;
            }

            if (downThisFrame)
            {
                if (!BoardCameraController.IsPointerOverAnyUi(screenPos, pointerId))
                {
                    _pointerDownActive = true;
                    _pointerDownScreenPos = screenPos;
                }
            }

            if (upThisFrame && _pointerDownActive)
            {
                _pointerDownActive = false;
                if (Vector2.Distance(screenPos, _pointerDownScreenPos) > 8f) return;
                if (BoardCameraController.IsPointerOverAnyUi(screenPos, pointerId)) return;

                Camera cam = Camera.main;
                if (cam == null) return;
                Vector3 wp = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(cam.transform.position.z)));
                Vector2 worldPos = new Vector2(wp.x, wp.y);

                // 1. Pawn click
                string pawnId = FindPlayerAtWorldPosition(worldPos);
                if (!string.IsNullOrEmpty(pawnId) && _pawnViews.TryGetValue(pawnId, out PlayerPawnView pawn) && pawn != null)
                {
                    pawn.NotifyClicked();
                    return;
                }

                // 2. Waypoint space node click
                int spaceIdx = FindSpaceAtWorldPosition(worldPos);
                if (spaceIdx >= 0)
                {
                    OnSpaceClicked?.Invoke(spaceIdx);
                    return;
                }

                // 3. Triangle tile click
                TriangleTile tile = FindTileAtWorldPosition(worldPos);
                if (tile != null)
                {
                    OnTileClicked?.Invoke(tile);
                }
            }
        }

        private void ComputeNormalizationTransform(MapDefinition map, BoardModel board)
        {
            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;

            void Include(Point2D pt)
            {
                if (pt == null) return;
                float x = (float)pt.X;
                float y = (float)pt.Y;
                if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y)) return;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }

            var rawVerts = new Dictionary<string, Point2D>(map.Vertices.Count, StringComparer.Ordinal);
            foreach (GridVertex v in map.Vertices)
            {
                if (v != null && !string.IsNullOrEmpty(v.Id) && v.Position != null)
                {
                    rawVerts[v.Id] = v.Position;
                }
            }

            foreach (TriangleTile tile in map.TriangleTiles)
            {
                if (tile == null || (!tile.Enabled && !_isEditorMode)) continue;
                if (tile.VertexIds == null) continue;
                foreach (string vid in tile.VertexIds)
                {
                    if (rawVerts.TryGetValue(vid, out Point2D pt)) Include(pt);
                }
            }

            if (map.Gates != null)
            {
                foreach (Gate gate in map.Gates)
                {
                    if (gate?.OutlineVertexIds == null) continue;
                    foreach (string vid in gate.OutlineVertexIds)
                    {
                        if (rawVerts.TryGetValue(vid, out Point2D pt)) Include(pt);
                    }
                }
            }

            if (map.HulingHamonRegions != null)
            {
                foreach (HulingHamonRegion reg in map.HulingHamonRegions)
                {
                    if (reg?.OutlineVertexIds == null) continue;
                    foreach (string vid in reg.OutlineVertexIds)
                    {
                        if (rawVerts.TryGetValue(vid, out Point2D pt)) Include(pt);
                    }
                }
            }

            if (board?.Spaces != null)
            {
                foreach (BoardSpace sp in board.Spaces) Include(sp?.Coordinates);
            }

            if (float.IsInfinity(minX) || float.IsInfinity(maxX))
            {
                _rawCenter = Vector2.zero;
                _normScale = 1f;
                _normalizedBounds = new Bounds(Vector3.zero, new Vector3(10f, 10f, 0.1f));
                return;
            }

            _rawCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            float rawW = Mathf.Max(0.001f, maxX - minX);
            float rawH = Mathf.Max(0.001f, maxY - minY);
            float maxExtent = Mathf.Max(rawW, rawH);
            _normScale = TargetBoardWorldExtent / maxExtent;

            _normalizedBounds = new Bounds(
                Vector3.zero,
                new Vector3(rawW * _normScale + 0.6f, rawH * _normScale + 0.6f, 0.1f));
        }

        private void BuildNormalizedVertices(MapDefinition map)
        {
            _normalizedVertices.Clear();
            foreach (GridVertex v in map.Vertices)
            {
                if (v != null && !string.IsNullOrEmpty(v.Id) && v.Position != null)
                {
                    _normalizedVertices[v.Id] = NormalizePoint(v.Position);
                }
            }
        }

        private void RebuildAllMeshes()
        {
            if (_currentMap == null) return;
            RebuildTileMesh();
            RebuildLineMesh();
        }

        private void RebuildTileMesh()
        {
            _tileVerts.Clear();
            _tileColors.Clear();
            _tileIndices.Clear();
            _tileRecords.Clear();
            _tileRecordById.Clear();

            if (_currentMap?.TriangleTiles == null)
            {
                _tileMesh.Clear();
                return;
            }

            for (int i = 0; i < _currentMap.TriangleTiles.Count; i++)
            {
                TriangleTile tile = _currentMap.TriangleTiles[i];
                if (tile == null || string.IsNullOrEmpty(tile.Id)) continue;
                if (!tile.Enabled && !_isEditorMode) continue;
                if (tile.VertexIds == null || tile.VertexIds.Count < 3) continue;

                if (!_normalizedVertices.TryGetValue(tile.VertexIds[0], out Vector3 v0) ||
                    !_normalizedVertices.TryGetValue(tile.VertexIds[1], out Vector3 v1) ||
                    !_normalizedVertices.TryGetValue(tile.VertexIds[2], out Vector3 v2))
                {
                    continue;
                }

                int vStart = _tileVerts.Count;
                _tileVerts.Add(v0);
                _tileVerts.Add(v1);
                _tileVerts.Add(v2);

                Color fill = ResolveTileFillColor(tile);
                _tileColors.Add(fill);
                _tileColors.Add(fill);
                _tileColors.Add(fill);

                _tileIndices.Add(vStart);
                _tileIndices.Add(vStart + 1);
                _tileIndices.Add(vStart + 2);

                var rec = new TileHitRecord
                {
                    Tile = tile,
                    V0 = new Vector2(v0.x, v0.y),
                    V1 = new Vector2(v1.x, v1.y),
                    V2 = new Vector2(v2.x, v2.y),
                    MinX = Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x)),
                    MaxX = Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x)),
                    MinY = Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y)),
                    MaxY = Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y)),
                    VertexStart = vStart
                };
                _tileRecords.Add(rec);
                _tileRecordById[tile.Id] = rec;
            }

            _tileMesh.Clear();
            _tileMesh.SetVertices(_tileVerts);
            _tileMesh.SetColors(_tileColors);
            _tileMesh.SetTriangles(_tileIndices, 0);
            _tileMesh.RecalculateBounds();
        }

        private void RefreshTileAndLineColors()
        {
            if (_tileRecords.Count > 0 && _tileColors.Count == _tileVerts.Count)
            {
                for (int i = 0; i < _tileRecords.Count; i++)
                {
                    TileHitRecord rec = _tileRecords[i];
                    Color fill = ResolveTileFillColor(rec.Tile);
                    _tileColors[rec.VertexStart] = fill;
                    _tileColors[rec.VertexStart + 1] = fill;
                    _tileColors[rec.VertexStart + 2] = fill;
                }
                _tileMesh.SetColors(_tileColors);
            }
            RebuildLineMesh();
        }

        private void RebuildLineMesh()
        {
            _lineVerts.Clear();
            _lineColors.Clear();
            _lineIndices.Clear();

            if (_currentMap == null)
            {
                _lineMesh.Clear();
                return;
            }

            // 0. Compass rose watermark (EditorialDarkVector mode)
            if (visualMode == BoardVisualMode.EditorialDarkVector)
            {
                AppendCompassWatermark();
            }

            // 1. Tile borders (deduplicated edges with priority)
            var edgeStrokes = new Dictionary<string, (Vector3 a, Vector3 b, Color color, float width, int prio)>(512, StringComparer.Ordinal);
            foreach (TileHitRecord rec in _tileRecords)
            {
                TriangleTile tile = rec.Tile;
                (Color stroke, float width, int prio) = ResolveTileBorderStyle(tile);

                for (int e = 0; e < 3; e++)
                {
                    string idA = tile.VertexIds[e];
                    string idB = tile.VertexIds[(e + 1) % 3];
                    string key = string.CompareOrdinal(idA, idB) < 0 ? $"{idA}--{idB}" : $"{idB}--{idA}";
                    if (!edgeStrokes.TryGetValue(key, out var existing) || prio > existing.prio)
                    {
                        Vector3 pa = _normalizedVertices[idA];
                        Vector3 pb = _normalizedVertices[idB];
                        edgeStrokes[key] = (pa, pb, stroke, width, prio);
                    }
                }
            }

            foreach (var edge in edgeStrokes.Values)
            {
                AppendLineSegment(edge.a, edge.b, edge.width, edge.color);
            }

            // 2. Aetherya sanctuary border
            if (_currentMap.HulingHamonRegions != null)
            {
                HulingHamonRegion aetherya = _currentMap.HulingHamonRegions.Find(r => r != null && (r.Id == "region_aetherya" || r.IsMandatory == true));
                if (aetherya == null && _currentMap.HulingHamonRegions.Count > 0) aetherya = _currentMap.HulingHamonRegions[0];

                if (aetherya?.OutlineVertexIds != null && aetherya.OutlineVertexIds.Count >= 3)
                {
                    Color aetheryaStroke = new Color(0.784f, 0.573f, 0.227f, 0.85f); // #C8923A
                    AppendPolygonOutline(aetherya.OutlineVertexIds, 0.032f, aetheryaStroke);
                }
            }

            // 3. Gate hexagonal outlines
            if (_currentMap.Gates != null)
            {
                foreach (Gate gate in _currentMap.Gates)
                {
                    if (gate?.OutlineVertexIds == null || gate.OutlineVertexIds.Count < 3) continue;
                    bool isStart = gate.Kind == GateKind.starting_gate;
                    bool isUnlocked = isStart || IsGateUnlocked(gate.Id);
                    Color gateColor = isStart
                        ? new Color(0.298f, 0.651f, 0.494f, 0.90f) // #4CA67E
                        : isUnlocked
                            ? new Color(0.184f, 0.478f, 0.357f, 0.90f) // #2F7A5B
                            : new Color(0.784f, 0.573f, 0.227f, 0.90f); // #C8923A
                    AppendPolygonOutline(gate.OutlineVertexIds, 0.030f, gateColor);
                }
            }

            // 4. Dashed gradient route connecting board spaces
            if (_currentBoard?.Spaces != null && _currentBoard.Spaces.Count > 1)
            {
                int totalSegments = _currentBoard.Spaces.Count - 1;
                for (int i = 0; i < totalSegments; i++)
                {
                    Vector3 a = GetSpaceWorldPosition(i);
                    Vector3 b = GetSpaceWorldPosition(i + 1);
                    float t = (float)i / Mathf.Max(1, totalSegments - 1);
                    Color routeColor = SampleRouteGradient(t);
                    routeColor.a = 0.82f;
                    AppendDashedSegment(a, b, 0.040f, 0.08f, 0.055f, routeColor);
                }
            }

            _lineMesh.Clear();
            if (_lineVerts.Count > 0)
            {
                _lineMesh.SetVertices(_lineVerts);
                _lineMesh.SetColors(_lineColors);
                _lineMesh.SetTriangles(_lineIndices, 0);
                _lineMesh.RecalculateBounds();
            }
        }

        private void AppendCompassWatermark()
        {
            Color goldSoft = new Color(0.784f, 0.573f, 0.227f, 0.085f);
            Color ashSoft = new Color(0.659f, 0.624f, 0.569f, 0.065f);

            // Outer dashed ring (r = 2.65)
            const int ringSegs = 64;
            for (int i = 0; i < ringSegs; i++)
            {
                if (i % 2 == 1) continue;
                float a0 = (i / (float)ringSegs) * Mathf.PI * 2f;
                float a1 = ((i + 0.7f) / ringSegs) * Mathf.PI * 2f;
                AppendLineSegment(
                    new Vector3(Mathf.Cos(a0) * 2.65f, Mathf.Sin(a0) * 2.65f, 0f),
                    new Vector3(Mathf.Cos(a1) * 2.65f, Mathf.Sin(a1) * 2.65f, 0f),
                    0.016f, goldSoft);
            }

            // Inner ring (r = 1.90)
            for (int i = 0; i < ringSegs; i++)
            {
                float a0 = (i / (float)ringSegs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)ringSegs) * Mathf.PI * 2f;
                AppendLineSegment(
                    new Vector3(Mathf.Cos(a0) * 1.90f, Mathf.Sin(a0) * 1.90f, 0f),
                    new Vector3(Mathf.Cos(a1) * 1.90f, Mathf.Sin(a1) * 1.90f, 0f),
                    0.012f, ashSoft);
            }

            // 8-point compass star
            Vector3[] star =
            {
                new Vector3(0f, 2.95f, 0f),
                new Vector3(0.18f, 0.18f, 0f),
                new Vector3(2.95f, 0f, 0f),
                new Vector3(0.18f, -0.18f, 0f),
                new Vector3(0f, -2.95f, 0f),
                new Vector3(-0.18f, -0.18f, 0f),
                new Vector3(-2.95f, 0f, 0f),
                new Vector3(-0.18f, 0.18f, 0f)
            };
            for (int i = 0; i < star.Length; i++)
            {
                AppendLineSegment(star[i], star[(i + 1) % star.Length], 0.016f, goldSoft);
            }
        }

        private void AppendPolygonOutline(IReadOnlyList<string> vertexIds, float width, Color color)
        {
            for (int i = 0; i < vertexIds.Count; i++)
            {
                string idA = vertexIds[i];
                string idB = vertexIds[(i + 1) % vertexIds.Count];
                if (_normalizedVertices.TryGetValue(idA, out Vector3 a) &&
                    _normalizedVertices.TryGetValue(idB, out Vector3 b))
                {
                    AppendLineSegment(a, b, width, color);
                }
            }
        }

        private void AppendDashedSegment(Vector3 a, Vector3 b, float width, float dashLen, float gapLen, Color color)
        {
            Vector3 delta = b - a;
            float len = delta.magnitude;
            if (len < 0.001f) return;

            Vector3 dir = delta / len;
            float pos = 0f;
            while (pos < len)
            {
                float end = Mathf.Min(pos + dashLen, len);
                AppendLineSegment(a + dir * pos, a + dir * end, width, color);
                pos += dashLen + gapLen;
            }
        }

        private void AppendLineSegment(Vector3 a, Vector3 b, float width, Color color)
        {
            Vector2 dir = new Vector2(b.x - a.x, b.y - a.y);
            float len = dir.magnitude;
            if (len < 0.0001f) return;

            Vector2 normal = new Vector2(-dir.y, dir.x) / len * (width * 0.5f);
            int baseIdx = _lineVerts.Count;

            _lineVerts.Add(new Vector3(a.x - normal.x, a.y - normal.y, 0f));
            _lineVerts.Add(new Vector3(a.x + normal.x, a.y + normal.y, 0f));
            _lineVerts.Add(new Vector3(b.x + normal.x, b.y + normal.y, 0f));
            _lineVerts.Add(new Vector3(b.x - normal.x, b.y - normal.y, 0f));

            _lineColors.Add(color);
            _lineColors.Add(color);
            _lineColors.Add(color);
            _lineColors.Add(color);

            _lineIndices.Add(baseIdx);
            _lineIndices.Add(baseIdx + 1);
            _lineIndices.Add(baseIdx + 2);
            _lineIndices.Add(baseIdx);
            _lineIndices.Add(baseIdx + 2);
            _lineIndices.Add(baseIdx + 3);
        }

        private static Color SampleRouteGradient(float t)
        {
            Color c0 = new Color32(0x2F, 0x7A, 0x5B, 0xFF);
            Color c1 = new Color32(0xB8, 0x4A, 0x32, 0xFF);
            Color c2 = new Color32(0x3A, 0x6F, 0x8F, 0xFF);
            Color c3 = new Color32(0x7D, 0x63, 0x96, 0xFF);
            Color c4 = new Color32(0xC8, 0x92, 0x3A, 0xFF);

            if (t < 0.28f) return Color.Lerp(c0, c1, t / 0.28f);
            if (t < 0.56f) return Color.Lerp(c1, c2, (t - 0.28f) / 0.28f);
            if (t < 0.82f) return Color.Lerp(c2, c3, (t - 0.56f) / 0.26f);
            return Color.Lerp(c3, c4, (t - 0.82f) / 0.18f);
        }

        private Color ResolveTileFillColor(TriangleTile tile)
        {
            if (tile == null) return new Color32(0x1C, 0x19, 0x17, 0xFF);

            if (!tile.Enabled)
            {
                return new Color(0.11f, 0.098f, 0.09f, 0.28f);
            }

            bool isEditorial = visualMode == BoardVisualMode.EditorialDarkVector;
            float alphaMul = isEditorial ? 1f : 0.34f;

            Color fill = new Color32(0x1C, 0x19, 0x17, 0xFF);
            if (tile.Terrain.HasValue)
            {
                switch (tile.Terrain.Value)
                {
                    case TerrainType.earth: fill = new Color(0.184f, 0.478f, 0.357f, 0.24f); break;
                    case TerrainType.fire: fill = new Color(0.722f, 0.290f, 0.196f, 0.24f); break;
                    case TerrainType.water: fill = new Color(0.227f, 0.435f, 0.561f, 0.24f); break;
                    case TerrainType.air: fill = new Color(0.490f, 0.388f, 0.588f, 0.24f); break;
                }
            }

            bool isAetheryaCell = tile.IsAetherya == true ||
                                  (tile.HulingHamonRegionIds != null && tile.HulingHamonRegionIds.Contains("region_aetherya"));

            if (isAetheryaCell)
            {
                fill = new Color(0.784f, 0.573f, 0.227f, 0.22f);
            }
            else if (tile.IsStartingGateCell == true)
            {
                fill = new Color(0.184f, 0.478f, 0.357f, 0.45f);
            }
            else if (tile.GateIds != null && tile.GateIds.Count > 0)
            {
                bool unlocked = IsGateUnlocked(tile.GateIds[0]);
                fill = unlocked
                    ? new Color(0.184f, 0.478f, 0.357f, 0.42f)
                    : new Color(0.722f, 0.290f, 0.196f, 0.34f);
            }
            else if (tile.TileType == GameplayTileType.pagsubok)
            {
                fill = new Color(0.227f, 0.435f, 0.561f, 0.38f);
            }
            else if (tile.TileType == GameplayTileType.kapalaran)
            {
                fill = new Color(0.784f, 0.573f, 0.227f, 0.28f);
            }

            if (isEditorial)
            {
                // Pre-composite over Basalt #141210 so tiles look crisp and opaque-editorial
                Color basalt = new Color32(0x14, 0x12, 0x10, 0xFF);
                fill = Color.Lerp(basalt, new Color(fill.r, fill.g, fill.b, 1f), fill.a);
                fill.a = 1f;
            }
            else
            {
                fill.a *= alphaMul;
            }

            if (!string.IsNullOrEmpty(_selectedTileId) && string.Equals(tile.Id, _selectedTileId, StringComparison.Ordinal))
            {
                fill = Color.Lerp(fill, new Color32(0xC8, 0x92, 0x3A, 0xFF), 0.45f);
            }

            return fill;
        }

        private (Color stroke, float width, int prio) ResolveTileBorderStyle(TriangleTile tile)
        {
            if (tile == null) return (new Color32(0x2E, 0x29, 0x24, 0xFF), 0.014f, 0);

            if (!string.IsNullOrEmpty(_selectedTileId) && string.Equals(tile.Id, _selectedTileId, StringComparison.Ordinal))
            {
                return (new Color32(0xF4, 0xED, 0xE1, 0xFF), 0.032f, 10);
            }

            bool isAetheryaCell = tile.IsAetherya == true ||
                                  (tile.HulingHamonRegionIds != null && tile.HulingHamonRegionIds.Contains("region_aetherya"));
            if (isAetheryaCell)
            {
                return (new Color32(0xC8, 0x92, 0x3A, 0xFF), 0.022f, 5);
            }

            if (tile.IsStartingGateCell == true)
            {
                return (new Color32(0x4C, 0xA6, 0x7E, 0xFF), 0.024f, 6);
            }

            if (tile.GateIds != null && tile.GateIds.Count > 0)
            {
                bool unlocked = IsGateUnlocked(tile.GateIds[0]);
                return (unlocked ? new Color32(0x4C, 0xA6, 0x7E, 0xFF) : new Color32(0xC8, 0x92, 0x3A, 0xFF), 0.024f, 6);
            }

            if (tile.TileType == GameplayTileType.pagsubok)
            {
                return (new Color32(0x6B, 0x9B, 0xB8, 0xFF), 0.016f, 3);
            }

            if (tile.TileType == GameplayTileType.kapalaran)
            {
                return (new Color32(0xC8, 0x92, 0x3A, 0xFF), 0.016f, 3);
            }

            if (tile.Terrain.HasValue)
            {
                switch (tile.Terrain.Value)
                {
                    case TerrainType.earth: return (new Color32(0x2F, 0x7A, 0x5B, 0xFF), 0.015f, 2);
                    case TerrainType.fire: return (new Color32(0xB8, 0x4A, 0x32, 0xFF), 0.015f, 2);
                    case TerrainType.water: return (new Color32(0x3A, 0x6F, 0x8F, 0xFF), 0.015f, 2);
                    case TerrainType.air: return (new Color32(0x7D, 0x63, 0x96, 0xFF), 0.015f, 2);
                }
            }

            return (new Color32(0x2E, 0x29, 0x24, 0xFF), 0.014f, 1);
        }

        private bool IsGateUnlocked(string gateId)
        {
            if (string.IsNullOrEmpty(gateId)) return false;
            if (_lastGameState?.GateUnlockedState != null &&
                _lastGameState.GateUnlockedState.TryGetValue(gateId, out bool unlocked))
            {
                return unlocked;
            }
            return false;
        }

        private void BuildGateMedallions(MapDefinition map)
        {
            if (map?.Gates == null) return;

            foreach (Gate gate in map.Gates)
            {
                if (gate == null || string.IsNullOrEmpty(gate.Id)) continue;

                Vector3 gateCenter = ComputeNormalizedGateCenter(gate, map);
                var gateGo = new GameObject($"Gate_{gate.Id}");
                gateGo.transform.SetParent(_gatesRoot, false);
                gateGo.transform.localPosition = new Vector3(gateCenter.x, gateCenter.y, -0.02f);

                var gateView = gateGo.AddComponent<GateMedallionView>();
                string emblemName = GateMedallionView.ResolveEmblemSpriteName(gate);
                _emblemByName.TryGetValue(emblemName, out Sprite emblemSprite);
                gateView.Initialize(gate, emblemSprite, theme);
                _gateViews[gate.Id] = gateView;
            }
        }

        private void RepositionGateMedallions()
        {
            if (_currentMap == null) return;
            foreach (KeyValuePair<string, GateMedallionView> kv in _gateViews)
            {
                if (kv.Value == null || kv.Value.Gate == null) continue;
                Vector3 center = ComputeNormalizedGateCenter(kv.Value.Gate, _currentMap);
                kv.Value.transform.localPosition = new Vector3(center.x, center.y, -0.02f);
            }
        }

        private Vector3 ComputeNormalizedGateCenter(Gate gate, MapDefinition map)
        {
            if (!string.IsNullOrEmpty(gate.CenterVertexId) &&
                _normalizedVertices.TryGetValue(gate.CenterVertexId, out Vector3 centerPos))
            {
                return centerPos;
            }

            if (gate.TriangleTileIds != null && gate.TriangleTileIds.Count > 0 && map.TriangleTiles != null)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                foreach (string tid in gate.TriangleTileIds)
                {
                    if (_tileRecordById.TryGetValue(tid, out TileHitRecord rec))
                    {
                        Vector2 c = (rec.V0 + rec.V1 + rec.V2) / 3f;
                        sum += new Vector3(c.x, c.y, 0f);
                        count++;
                    }
                }
                if (count > 0) return sum / count;
            }
            return Vector3.zero;
        }

        private void RebuildWaypointNodes()
        {
            ClearWaypointNodes();
            if (_currentBoard?.Spaces == null) return;

            for (int i = 0; i < _currentBoard.Spaces.Count; i++)
            {
                BoardSpace sp = _currentBoard.Spaces[i];
                if (sp == null) continue;

                Vector3 worldPos = GetSpaceWorldPosition(i);
                bool isStart = sp.Kind == SpaceKind.start;
                bool isGate = sp.Kind == SpaceKind.guardian_gate;
                bool isAetherya = sp.Kind == SpaceKind.aetherya;

                float radius = isAetherya ? 0.26f : (isGate || isStart) ? 0.23f : 0.16f;

                var nodeGo = new GameObject($"SpaceNode_{sp.Index}");
                nodeGo.transform.SetParent(_spacesRoot, false);
                nodeGo.transform.localPosition = new Vector3(worldPos.x, worldPos.y, -0.04f);

                // Outer halo for special nodes
                if (isStart || isGate || isAetherya)
                {
                    CreateNodeSprite(nodeGo.transform, "Halo", 3, GetOrCreateRingSprite(), radius * 2.35f, Color.white);
                }

                // Ring border + dark #141210 interior disc
                CreateNodeSprite(nodeGo.transform, "Border", 4, GetOrCreateDiscSprite(), radius * 2.0f, Color.white);
                CreateNodeSprite(nodeGo.transform, "Fill", 5, GetOrCreateDiscSprite(), radius * 1.72f, new Color32(0x14, 0x12, 0x10, 0xFF));

                // Procedural crisp label sprite (no TMPro)
                CreateNodeSprite(nodeGo.transform, "Label", 6, null, radius * 1.35f, Color.white);

                _waypointNodes.Add(new WaypointNodeRecord
                {
                    SpaceIndex = sp.Index,
                    WorldPos = new Vector2(worldPos.x, worldPos.y),
                    Radius = radius,
                    Root = nodeGo
                });
            }

            RefreshWaypointNodeStates();
        }

        private void RefreshWaypointNodeStates()
        {
            if (_currentBoard?.Spaces == null) return;

            for (int i = 0; i < _waypointNodes.Count && i < _currentBoard.Spaces.Count; i++)
            {
                WaypointNodeRecord rec = _waypointNodes[i];
                BoardSpace sp = _currentBoard.Spaces[i];
                if (rec.Root == null || sp == null) continue;

                bool isStart = sp.Kind == SpaceKind.start;
                bool isGate = sp.Kind == SpaceKind.guardian_gate;
                bool isAetherya = sp.Kind == SpaceKind.aetherya;
                bool isLocked = isGate && !string.IsNullOrEmpty(sp.GateId) && !IsGateUnlocked(sp.GateId);

                Color badgeColor = new Color32(0x78, 0x70, 0x66, 0xFF);
                string labelText = sp.Index.ToString();
                Color textColor = new Color32(0xF4, 0xED, 0xE1, 0xFF);

                if (isStart)
                {
                    badgeColor = new Color32(0x2F, 0x7A, 0x5B, 0xFF);
                    labelText = "START";
                    textColor = new Color32(0x4C, 0xA6, 0x7E, 0xFF);
                }
                else if (isAetherya)
                {
                    badgeColor = new Color32(0xC8, 0x92, 0x3A, 0xFF);
                    labelText = "DIWA";
                    textColor = new Color32(0xC8, 0x92, 0x3A, 0xFF);
                }
                else if (isGate)
                {
                    badgeColor = isLocked ? new Color32(0xB8, 0x4A, 0x32, 0xFF) : new Color32(0x2F, 0x7A, 0x5B, 0xFF);
                    labelText = isLocked ? $"G{sp.GateOrder ?? 1}" : "OPEN";
                    textColor = isLocked ? new Color32(0xF4, 0xED, 0xE1, 0xFF) : new Color32(0x4C, 0xA6, 0x7E, 0xFF);
                }
                else if (sp.Kind == SpaceKind.pagsubok)
                {
                    badgeColor = new Color32(0x6B, 0x9B, 0xB8, 0xFF);
                }
                else if (sp.Kind == SpaceKind.kapalaran)
                {
                    badgeColor = new Color32(0xC8, 0x92, 0x3A, 0xFF);
                }

                Transform halo = rec.Root.transform.Find("Halo");
                if (halo != null)
                {
                    var sr = halo.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.color = new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.45f);
                }

                Transform border = rec.Root.transform.Find("Border");
                if (border != null)
                {
                    var sr = border.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.color = badgeColor;
                }

                Transform label = rec.Root.transform.Find("Label");
                if (label != null)
                {
                    var sr = label.GetComponent<SpriteRenderer>();
                    if (sr != null)
                    {
                        sr.sprite = GetOrCreateLabelSprite(labelText);
                        sr.color = textColor;
                    }
                }
            }
        }

        private SpriteRenderer CreateNodeSprite(Transform parent, string name, int sortingOrder, Sprite sprite, float scale, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = _sharedTileMaterial;
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

        private void HandlePawnClicked(PlayerPawnView pawnView)
        {
            OnPawnClicked?.Invoke(pawnView);
        }

        private void EnsureHierarchy()
        {
            if (_sharedTileMaterial == null)
            {
                Shader shader = Shader.Find(UrpSpriteUnlitShader);
                if (shader == null) shader = Shader.Find("Sprites/Default");
                _sharedTileMaterial = new Material(shader) { name = "SharedBoardUnlitMat", color = Color.white };
            }

            if (_backgroundRenderer == null)
            {
                Transform bgChild = transform.Find("MapBackground");
                GameObject bgGo = bgChild != null ? bgChild.gameObject : new GameObject("MapBackground");
                if (bgChild == null) bgGo.transform.SetParent(transform, false);
                bgGo.transform.localPosition = Vector3.zero;

                _backgroundRenderer = bgGo.GetComponent<SpriteRenderer>();
                if (_backgroundRenderer == null) _backgroundRenderer = bgGo.AddComponent<SpriteRenderer>();
                _backgroundRenderer.sharedMaterial = _sharedTileMaterial;
                _backgroundRenderer.sortingOrder = -10;
            }

            _tilesRoot = GetOrCreateChildTransform("TilesRoot");
            if (_tileMeshFilter == null)
            {
                _tileMeshFilter = _tilesRoot.GetComponent<MeshFilter>();
                if (_tileMeshFilter == null) _tileMeshFilter = _tilesRoot.gameObject.AddComponent<MeshFilter>();
                _tileMeshRenderer = _tilesRoot.GetComponent<MeshRenderer>();
                if (_tileMeshRenderer == null) _tileMeshRenderer = _tilesRoot.gameObject.AddComponent<MeshRenderer>();
                _tileMeshRenderer.sharedMaterial = _sharedTileMaterial;
                _tileMeshRenderer.sortingOrder = -5;
                _tileMesh = new Mesh { name = "BatchedBoardTilesMesh" };
                _tileMesh.MarkDynamic();
                _tileMeshFilter.sharedMesh = _tileMesh;
            }

            _linesRoot = GetOrCreateChildTransform("LinesRoot");
            if (_lineMeshFilter == null)
            {
                _lineMeshFilter = _linesRoot.GetComponent<MeshFilter>();
                if (_lineMeshFilter == null) _lineMeshFilter = _linesRoot.gameObject.AddComponent<MeshFilter>();
                _lineMeshRenderer = _linesRoot.GetComponent<MeshRenderer>();
                if (_lineMeshRenderer == null) _lineMeshRenderer = _linesRoot.gameObject.AddComponent<MeshRenderer>();
                _lineMeshRenderer.sharedMaterial = _sharedTileMaterial;
                _lineMeshRenderer.sortingOrder = -3;
                _lineMesh = new Mesh { name = "BatchedBoardLinesMesh" };
                _lineMesh.MarkDynamic();
                _lineMeshFilter.sharedMesh = _lineMesh;
            }

            _spacesRoot = GetOrCreateChildTransform("SpacesRoot");
            _gatesRoot = GetOrCreateChildTransform("GatesRoot");
            _pawnsRoot = GetOrCreateChildTransform("PawnsRoot");
        }

        private Transform GetOrCreateChildTransform(string childName)
        {
            Transform existing = transform.Find(childName);
            if (existing != null) return existing;
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private void ApplyBackgroundSprite()
        {
            if (_backgroundRenderer == null || mapBackgroundSprite == null) return;
            _backgroundRenderer.sprite = mapBackgroundSprite;
            Vector2 spriteSize = mapBackgroundSprite.bounds.size;
            if (spriteSize.x > 0.01f && spriteSize.y > 0.01f)
            {
                _backgroundRenderer.transform.localScale = new Vector3(
                    BackgroundWorldSize / spriteSize.x,
                    BackgroundWorldSize / spriteSize.y,
                    1f);
            }
        }

        private void ApplyVisualModeInternal()
        {
            bool parchment = visualMode == BoardVisualMode.PaintedParchment;
            if (_backgroundRenderer != null)
            {
                _backgroundRenderer.enabled = parchment && mapBackgroundSprite != null;
            }
            if (_gatesRoot != null)
            {
                _gatesRoot.gameObject.SetActive(parchment);
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.backgroundColor = new Color32(0x14, 0x12, 0x10, 0xFF);
            }
        }

        private void IndexEmblems()
        {
            _emblemByName.Clear();
            if (realmEmblemSprites == null) return;
            foreach (Sprite sprite in realmEmblemSprites)
            {
                if (sprite != null && !string.IsNullOrEmpty(sprite.name))
                {
                    _emblemByName[sprite.name] = sprite;
                }
            }
        }

        private void ClearGates()
        {
            foreach (GateMedallionView gateView in _gateViews.Values)
            {
                if (gateView != null) Destroy(gateView.gameObject);
            }
            _gateViews.Clear();
        }

        private void ClearWaypointNodes()
        {
            foreach (WaypointNodeRecord rec in _waypointNodes)
            {
                if (rec.Root != null) Destroy(rec.Root);
            }
            _waypointNodes.Clear();
        }

        private static Sprite GetOrCreateDiscSprite()
        {
            if (_sharedDiscSprite != null) return _sharedDiscSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BoardNodeDiscTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float aa = Mathf.Clamp01((0.96f - dist) * 16f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, aa);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _sharedDiscSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
            return _sharedDiscSprite;
        }

        private static Sprite GetOrCreateRingSprite()
        {
            if (_sharedRingSprite != null) return _sharedRingSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BoardNodeRingTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float outer = Mathf.Clamp01((0.96f - dist) * 14f);
                    float inner = Mathf.Clamp01((dist - 0.78f) * 14f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, outer * inner);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _sharedRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
            return _sharedRingSprite;
        }

        private static Sprite GetOrCreateLabelSprite(string text)
        {
            if (string.IsNullOrEmpty(text)) text = "0";
            if (_labelSprites.TryGetValue(text, out Sprite cached) && cached != null) return cached;

            const int texW = 64;
            const int texH = 32;
            var tex = new Texture2D(texW, texH, TextureFormat.RGBA32, false)
            {
                name = $"NodeLabel_{text}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };

            var pixels = new Color32[texW * texH];
            int len = text.Length;
            int scale = len <= 2 ? 3 : 2;
            int charAdvance = 6 * scale;
            int totalW = len * charAdvance - scale;
            int startX = Mathf.Max(0, (texW - totalW) / 2);
            int startY = (texH - 7 * scale) / 2;

            for (int cIdx = 0; cIdx < len; cIdx++)
            {
                byte[] rows = Get5x7Bitmap(text[cIdx]);
                int cx = startX + cIdx * charAdvance;
                for (int row = 0; row < 7; row++)
                {
                    byte bits = rows[6 - row];
                    for (int col = 0; col < 5; col++)
                    {
                        if (((bits >> (4 - col)) & 1) == 0) continue;
                        for (int sy = 0; sy < scale; sy++)
                        {
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = cx + col * scale + sx;
                                int py = startY + row * scale + sy;
                                if (px >= 0 && px < texW && py >= 0 && py < texH)
                                {
                                    pixels[py * texW + px] = new Color32(255, 255, 255, 255);
                                }
                            }
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, texW, texH), new Vector2(0.5f, 0.5f), 64f);
            _labelSprites[text] = sprite;
            return sprite;
        }

        private static byte[] Get5x7Bitmap(char ch)
        {
            switch (char.ToUpperInvariant(ch))
            {
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F };
                case '3': return new byte[] { 0x1F, 0x02, 0x04, 0x06, 0x01, 0x11, 0x0E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C };
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'D': return new byte[] { 0x1E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x1E };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'G': return new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0E };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'N': return new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 };
                case 'O': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'P': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'S': return new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'W': return new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 };
                default: return new byte[] { 0x0E, 0x11, 0x02, 0x04, 0x04, 0x00, 0x04 };
            }
        }
    }
}
