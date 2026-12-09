using System;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Athanasia.Board
{
    using Board = Athanasia.Core.Models.Board;
    /// <summary>
    /// Orchestrates the ATHANASIA tabletop board:
    /// - 10.8 x 10.8 painted parchment map background centered at (0,0)
    /// - Procedural TriangleTileView cells
    /// - 5 sliced realm GateMedallionViews
    /// - PlayerPawnViews synced to GameState with hop-by-hop movement
    /// - Screen-space projection helpers for CardTargetArrow and CardAnimationDirector
    /// </summary>
    public class AthanasiaBoardView : MonoBehaviour
    {
        private const string UrpSpriteUnlitShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        private const float BoardWorldSize = 10.8f;

        [Header("Assets & Theme")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private Sprite mapBackgroundSprite;
        [SerializeField] private Sprite[] realmEmblemSprites;
        [SerializeField] private TabletopAudioController audioController;

        private SpriteRenderer _backgroundRenderer;
        private Transform _tilesRoot;
        private Transform _gatesRoot;
        private Transform _pawnsRoot;
        private Material _sharedTileMaterial;

        private readonly Dictionary<string, Sprite> _emblemByName = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TriangleTileView> _tileViews = new Dictionary<string, TriangleTileView>(StringComparer.Ordinal);
        private readonly Dictionary<string, GateMedallionView> _gateViews = new Dictionary<string, GateMedallionView>(StringComparer.Ordinal);
        private readonly Dictionary<string, PlayerPawnView> _pawnViews = new Dictionary<string, PlayerPawnView>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _lastPlayerPositions = new Dictionary<string, int>(StringComparer.Ordinal);

        private MapDefinition _currentMap;
        private Board _currentBoard;
        private string _selectedTileId;
        private bool _isEditorMode;

        public IReadOnlyDictionary<string, TriangleTileView> TileViews => _tileViews;
        public IReadOnlyDictionary<string, GateMedallionView> GateViews => _gateViews;
        public IReadOnlyDictionary<string, PlayerPawnView> PawnViews => _pawnViews;
        public MapDefinition CurrentMap => _currentMap;
        public Board CurrentBoard => _currentBoard;

        public event Action<TriangleTileView> OnTileClicked;
        public event Action<PlayerPawnView> OnPawnClicked;

        private void Awake()
        {
            EnsureHierarchy();
            IndexEmblems();
            ApplyBackgroundSprite();
            EnsurePhysics2DRaycaster();
        }

        private void OnDestroy()
        {
            if (_sharedTileMaterial != null)
            {
                Destroy(_sharedTileMaterial);
                _sharedTileMaterial = null;
            }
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
        }

        public void LoadMap(MapDefinition map)
        {
            _currentMap = map;
            EnsureHierarchy();
            ClearTiles();
            ClearGates();

            if (map == null)
            {
                return;
            }

            var vertexMap = new Dictionary<string, GridVertex>(map.Vertices.Count, StringComparer.Ordinal);
            foreach (GridVertex v in map.Vertices)
            {
                if (v != null && !string.IsNullOrEmpty(v.Id))
                {
                    vertexMap[v.Id] = v;
                }
            }

            var tileMap = new Dictionary<string, TriangleTile>(map.TriangleTiles.Count, StringComparer.Ordinal);
            foreach (TriangleTile tile in map.TriangleTiles)
            {
                if (tile == null || string.IsNullOrEmpty(tile.Id))
                {
                    continue;
                }

                tileMap[tile.Id] = tile;

                var tileGo = new GameObject($"Tile_{tile.Id}");
                tileGo.transform.SetParent(_tilesRoot, false);
                var tileView = tileGo.AddComponent<TriangleTileView>();
                tileView.Initialize(tile, vertexMap, theme, _sharedTileMaterial);
                tileView.SetEditorMode(_isEditorMode);
                if (!string.IsNullOrEmpty(_selectedTileId) && tile.Id == _selectedTileId)
                {
                    tileView.SetSelected(true);
                }
                tileView.OnTileClicked += HandleTileClicked;
                _tileViews[tile.Id] = tileView;
            }

            if (map.Gates != null)
            {
                foreach (Gate gate in map.Gates)
                {
                    if (gate == null || string.IsNullOrEmpty(gate.Id))
                    {
                        continue;
                    }

                    Vector3 gateCenter = ComputeGateWorldCenter(gate, vertexMap, tileMap);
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
        }

        public void SyncState(GameState state, bool animateMovement = true)
        {
            if (state == null)
            {
                return;
            }

            EnsureHierarchy();
            _currentBoard = state.Board;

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
                    if (player == null || string.IsNullOrEmpty(player.Id))
                    {
                        continue;
                    }

                    activePlayerIds.Add(player.Id);
                    if (!playersBySpace.TryGetValue(player.Position, out List<PlayerState> bucket))
                    {
                        bucket = new List<PlayerState>(4);
                        playersBySpace[player.Position] = bucket;
                    }
                    bucket.Add(player);
                }
            }

            // Remove stale pawns if a new match started with fewer/different players.
            var toRemove = new List<string>();
            foreach (string existingId in _pawnViews.Keys)
            {
                if (!activePlayerIds.Contains(existingId))
                {
                    toRemove.Add(existingId);
                }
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
            _isEditorMode = editorMode;
            foreach (TriangleTileView tileView in _tileViews.Values)
            {
                tileView.SetEditorMode(editorMode);
            }
        }

        public void SetSelectedTile(string tileId)
        {
            if (!string.IsNullOrEmpty(_selectedTileId) && _tileViews.TryGetValue(_selectedTileId, out TriangleTileView prev))
            {
                prev.SetSelected(false);
            }

            _selectedTileId = tileId;
            if (!string.IsNullOrEmpty(_selectedTileId) && _tileViews.TryGetValue(_selectedTileId, out TriangleTileView next))
            {
                next.SetSelected(true);
            }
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

        public Vector3 GetSpaceWorldPosition(int spaceIndex)
        {
            if (_currentBoard?.Spaces != null && spaceIndex >= 0 && spaceIndex < _currentBoard.Spaces.Count)
            {
                BoardSpace space = _currentBoard.Spaces[spaceIndex];
                if (space?.Coordinates != null)
                {
                    return new Vector3((float)space.Coordinates.X, (float)space.Coordinates.Y, 0f);
                }
            }

            return Vector3.zero;
        }

        /// <summary>
        /// Converts a player's current world pawn position to screen coordinates for CardTargetArrow / CardAnimationDirector.
        /// </summary>
        public Vector2 GetPlayerScreenPosition(string playerId, Camera cam = null)
        {
            Camera resolvedCam = cam != null ? cam : Camera.main;
            if (resolvedCam == null || string.IsNullOrEmpty(playerId))
            {
                return Vector2.zero;
            }

            if (_pawnViews.TryGetValue(playerId, out PlayerPawnView pawn) && pawn != null)
            {
                return resolvedCam.WorldToScreenPoint(pawn.transform.position);
            }

            return Vector2.zero;
        }

        /// <summary>
        /// Finds the player ID whose pawn is under the given screen position (for drag-to-target card drops).
        /// </summary>
        public string FindPlayerAtScreenPosition(Vector2 screenPos, Camera cam = null)
        {
            Camera resolvedCam = cam != null ? cam : Camera.main;
            if (resolvedCam == null)
            {
                return null;
            }

            Vector3 worldPoint = resolvedCam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(resolvedCam.transform.position.z)));
            Vector2 point2D = new Vector2(worldPoint.x, worldPoint.y);

            Collider2D[] hits = Physics2D.OverlapPointAll(point2D);
            foreach (Collider2D hit in hits)
            {
                if (hit == null) continue;
                PlayerPawnView pawn = hit.GetComponent<PlayerPawnView>();
                if (pawn != null && !string.IsNullOrEmpty(pawn.PlayerId))
                {
                    return pawn.PlayerId;
                }
            }

            // Soft radius fallback for touch friendliness.
            const float maxWorldRadius = 0.32f;
            float bestDist = maxWorldRadius;
            string bestId = null;
            foreach (KeyValuePair<string, PlayerPawnView> kv in _pawnViews)
            {
                if (kv.Value == null) continue;
                float d = Vector2.Distance(point2D, kv.Value.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestId = kv.Key;
                }
            }

            return bestId;
        }

        private void HandleTileClicked(TriangleTileView tileView)
        {
            OnTileClicked?.Invoke(tileView);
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
                _sharedTileMaterial = new Material(shader) { color = Color.white };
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
            if (_backgroundRenderer == null || mapBackgroundSprite == null)
            {
                return;
            }

            _backgroundRenderer.sprite = mapBackgroundSprite;
            Vector2 spriteSize = mapBackgroundSprite.bounds.size;
            if (spriteSize.x > 0.01f && spriteSize.y > 0.01f)
            {
                _backgroundRenderer.transform.localScale = new Vector3(
                    BoardWorldSize / spriteSize.x,
                    BoardWorldSize / spriteSize.y,
                    1f);
            }
        }

        private void IndexEmblems()
        {
            _emblemByName.Clear();
            if (realmEmblemSprites == null)
            {
                return;
            }

            foreach (Sprite sprite in realmEmblemSprites)
            {
                if (sprite != null && !string.IsNullOrEmpty(sprite.name))
                {
                    _emblemByName[sprite.name] = sprite;
                }
            }
        }

        private void ClearTiles()
        {
            foreach (TriangleTileView tileView in _tileViews.Values)
            {
                if (tileView != null)
                {
                    tileView.OnTileClicked -= HandleTileClicked;
                    Destroy(tileView.gameObject);
                }
            }
            _tileViews.Clear();
            _selectedTileId = null;
        }

        private void ClearGates()
        {
            foreach (GateMedallionView gateView in _gateViews.Values)
            {
                if (gateView != null)
                {
                    Destroy(gateView.gameObject);
                }
            }
            _gateViews.Clear();
        }

        private static Vector3 ComputeGateWorldCenter(
            Gate gate,
            IReadOnlyDictionary<string, GridVertex> vertexMap,
            IReadOnlyDictionary<string, TriangleTile> tileMap)
        {
            if (!string.IsNullOrEmpty(gate.CenterVertexId) &&
                vertexMap.TryGetValue(gate.CenterVertexId, out GridVertex centerVertex) &&
                centerVertex?.Position != null)
            {
                return new Vector3((float)centerVertex.Position.X, (float)centerVertex.Position.Y, 0f);
            }

            if (gate.TriangleTileIds != null && gate.TriangleTileIds.Count > 0)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                foreach (string tid in gate.TriangleTileIds)
                {
                    if (tileMap.TryGetValue(tid, out TriangleTile tile) && tile?.Center != null)
                    {
                        sum += new Vector3((float)tile.Center.X, (float)tile.Center.Y, 0f);
                        count++;
                    }
                }
                if (count > 0)
                {
                    return sum / count;
                }
            }

            return Vector3.zero;
        }

        private static void EnsurePhysics2DRaycaster()
        {
            if (EventSystem.current == null)
            {
                return;
            }

            Camera cam = Camera.main;
            if (cam != null && cam.GetComponent<Physics2DRaycaster>() == null)
            {
                cam.gameObject.AddComponent<Physics2DRaycaster>();
            }
        }
    }
}
