using System;
using System.Collections.Generic;
using System.IO;
using Athanasia.Audio;
using Athanasia.Board;
using Athanasia.Cards;
using Athanasia.Core.Data;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.MapEditor;
using Athanasia.Networking;
using Athanasia.Theme;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    public enum AppScreen
    {
        CharacterCreation,
        RoomHub,
        RoomLobby,
        GameTabletop,
        MapEditor
    }

    /// <summary>
    /// Top-level UI Toolkit application coordinator switching between CharacterCreation,
    /// RoomHub, RoomLobby, GameTabletop, and MapEditor, managing IRoomTransport & ResponsiveBreakpointController.
    /// </summary>
    [DisallowMultipleComponent]
    public class AppShellController : MonoBehaviour
    {
        [Header("Theme, Icons & Audio")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private UiIconRegistrySO iconRegistry;
        [SerializeField] private TabletopAudioController audioController;

        [Header("UI Toolkit Assets")]
        [SerializeField] private UIDocument shellDocument;
        [SerializeField] private VisualTreeAsset characterCreationUxml;
        [SerializeField] private VisualTreeAsset roomHubUxml;
        [SerializeField] private VisualTreeAsset roomLobbyUxml;

        [Header("Scene Sub-Controllers")]
        [SerializeField] private GameHudController gameHudController;
        [SerializeField] private MapEditorController mapEditorController;
        [SerializeField] private AthanasiaBoardView boardView;
        [SerializeField] private BoardCameraController boardCameraController;
        [SerializeField] private CardAnimationDirector cardAnimationDirector;

        private readonly ResponsiveBreakpointController _shellBreakpoints = new ResponsiveBreakpointController();
        private readonly ResponsiveBreakpointController _hudBreakpoints = new ResponsiveBreakpointController();
        private readonly ResponsiveBreakpointController _editorBreakpoints = new ResponsiveBreakpointController();

        private VisualElement _charHost;
        private VisualElement _hubHost;
        private VisualElement _lobbyHost;

        private CharacterCreationController _charController;
        private RoomHubController _hubController;
        private RoomLobbyController _lobbyController;

        private IRoomTransport _activeTransport;
        private LocalRoomTransport _sharedLocalTransport;
        private EmbeddedHostServer _embeddedServer;
        private string _lastServerUrl = "http://localhost:3000";
        private MapDefinition _loadedBoardMap;
        private bool _isPassAndPlay;
        private bool _initialized;

        public AppScreen CurrentScreen { get; private set; }
        public UserProfile CurrentUser { get; private set; }
        public IRoomTransport ActiveTransport => _activeTransport;

        public event Action<AppScreen> OnScreenChanged;

        private void Awake()
        {
            EnsureBuilt(theme);
        }

        private void OnEnable()
        {
            EnsureBuilt(theme);
        }

        private void Start()
        {
            UserProfile saved = CharacterCreationController.LoadSavedProfile();
            if (saved != null)
            {
                CurrentUser = saved;
                _charController?.BindProfile(saved);
                _hubController?.BindUser(saved);
                ShowScreen(AppScreen.RoomHub);
            }
            else
            {
                ShowScreen(AppScreen.CharacterCreation);
            }
        }

        private void Update()
        {
            _activeTransport?.Tick(Time.deltaTime);
            _shellBreakpoints.Tick();
            _hudBreakpoints.Tick();
            _editorBreakpoints.Tick();
        }

        private void OnDestroy()
        {
            _shellBreakpoints.Detach();
            _hudBreakpoints.Detach();
            _editorBreakpoints.Detach();
            DisposeActiveTransport();
            StopEmbeddedServer();
            UnwireViewEvents();
        }

        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null) theme = themeAsset;
            if (_initialized) return;

            if (iconRegistry != null) iconRegistry.RegisterAll();

            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
                theme.ApplyCanonicalPalette();
            }

            ResolveReferences();
            if (!BuildShellVisualTree()) return;
            WireViewEvents();
            _initialized = true;
        }

        public void ShowScreen(AppScreen screen)
        {
            EnsureBuilt(theme);
            CurrentScreen = screen;

            bool isShellScreen = screen == AppScreen.CharacterCreation ||
                                 screen == AppScreen.RoomHub ||
                                 screen == AppScreen.RoomLobby;

            if (shellDocument != null && shellDocument.rootVisualElement != null)
            {
                shellDocument.rootVisualElement.style.display = isShellScreen ? DisplayStyle.Flex : DisplayStyle.None;
            }

            _charController?.SetVisible(screen == AppScreen.CharacterCreation);
            _hubController?.SetVisible(screen == AppScreen.RoomHub);
            _lobbyController?.SetVisible(screen == AppScreen.RoomLobby);

            SetActiveSafe(gameHudController, screen == AppScreen.GameTabletop);
            SetActiveSafe(mapEditorController, screen == AppScreen.MapEditor);

            if (screen == AppScreen.GameTabletop && gameHudController != null)
            {
                gameHudController.EnsureBuilt(theme);
                UIDocument hudDoc = gameHudController.GetComponent<UIDocument>();
                if (hudDoc != null && hudDoc.rootVisualElement != null)
                {
                    _hudBreakpoints.Attach(hudDoc.rootVisualElement);
                    BoardCameraController.RegisterUiDocument(hudDoc);
                }
            }
            else if (screen == AppScreen.MapEditor && mapEditorController != null)
            {
                mapEditorController.EnsureBuilt(theme);
                mapEditorController.OpenEditor(_loadedBoardMap);
                UIDocument edDoc = mapEditorController.GetComponent<UIDocument>();
                if (edDoc != null && edDoc.rootVisualElement != null)
                {
                    _editorBreakpoints.Attach(edDoc.rootVisualElement);
                    BoardCameraController.RegisterUiDocument(edDoc);
                }
            }
            else if (isShellScreen && shellDocument != null)
            {
                BoardCameraController.RegisterUiDocument(shellDocument);
            }

            bool showBoard = screen == AppScreen.GameTabletop || screen == AppScreen.MapEditor;
            if (boardView != null)
            {
                boardView.gameObject.SetActive(showBoard);
                boardView.SetEditorMode(screen == AppScreen.MapEditor);
            }
            if (boardCameraController != null)
            {
                boardCameraController.enabled = showBoard;
                if (showBoard) boardCameraController.FitToBounds();
            }

            if (screen == AppScreen.RoomHub && _hubController != null)
            {
                RefreshHubCustomMaps();
                if (CurrentUser != null) _hubController.BindUser(CurrentUser);
            }

            OnScreenChanged?.Invoke(screen);
        }

        public async void StartQuickPlayOffline(MapDefinition map, string mapSource)
        {
            if (!EnsureUserExists()) return;

            try
            {
                LocalRoomTransport local = GetOrCreateLocalTransport();
                SetTransport(local, isPassAndPlay: false);

                await local.CreateRoom(
                    CurrentUser,
                    "Solo vs Bots",
                    map ?? CanonicalMapFactory.CreateCanonicalJourneyMap(),
                    mapSource ?? "canonical",
                    "player",
                    CardsDatabase.CreateDefaultHostOptions());

                for (int i = 0; i < 3; i++) local.AddBot();

                local.StartMatch();
                ShowScreen(AppScreen.GameTabletop);
            }
            catch (Exception ex)
            {
                _hubController?.ShowStatus($"Quick Play failed: {ex.Message}", true);
            }
        }

        public async void StartPassAndPlayLobby(MapDefinition map, string mapSource)
        {
            if (!EnsureUserExists()) return;

            try
            {
                LocalRoomTransport local = GetOrCreateLocalTransport();
                SetTransport(local, isPassAndPlay: true);

                await local.CreateRoom(
                    CurrentUser,
                    "Pass-and-Play Table",
                    map ?? CanonicalMapFactory.CreateCanonicalJourneyMap(),
                    mapSource ?? "canonical",
                    "player",
                    CardsDatabase.CreateDefaultHostOptions());

                ShowScreen(AppScreen.RoomLobby);
            }
            catch (Exception ex)
            {
                _hubController?.ShowStatus($"Pass-and-Play setup failed: {ex.Message}", true);
            }
        }

        public async void CreateOnlineRoom(
            bool hostEmbeddedServer,
            string wsUrl,
            string roomName,
            MapDefinition map,
            string mapSource,
            string gmMode = "player",
            HostOptions hostOptions = null)
        {
            if (!EnsureUserExists()) return;

            try
            {
                string targetUrl = wsUrl;
                string lanShareUrl = null;
                StopEmbeddedServer();

                if (hostEmbeddedServer)
                {
                    _hubController?.ShowStatus("Starting built-in Unity server...");
                    _embeddedServer = new EmbeddedHostServer();
                    if (!_embeddedServer.Start(3000))
                    {
                        _hubController?.ShowStatus("Failed to bind a local server port.", true);
                        return;
                    }
                    targetUrl = _embeddedServer.LoopbackUrl;
                    lanShareUrl = _embeddedServer.LanUrl;
                }
                else
                {
                    _hubController?.ShowStatus("Connecting to server and creating room...");
                }

                _lastServerUrl = targetUrl;
                var ws = new WebSocketRoomTransport(targetUrl);
                SetTransport(ws, isPassAndPlay: false);

                await ws.CreateRoom(
                    CurrentUser,
                    roomName,
                    map ?? CanonicalMapFactory.CreateCanonicalJourneyMap(),
                    mapSource ?? "canonical",
                    string.IsNullOrWhiteSpace(gmMode) ? "player" : gmMode,
                    hostOptions ?? CardsDatabase.CreateDefaultHostOptions());

                _lobbyController?.SetHostedServerUrl(lanShareUrl);
                _hubController?.ShowStatus(null);
                ShowScreen(AppScreen.RoomLobby);
            }
            catch (Exception ex)
            {
                StopEmbeddedServer();
                _hubController?.ShowStatus($"Create Online Room failed: {ex.Message}", true);
            }
        }

        public async void JoinOnlineRoom(string wsUrl, string roomCode)
        {
            if (!EnsureUserExists()) return;
            if (string.IsNullOrWhiteSpace(roomCode))
            {
                _hubController?.ShowStatus("Enter a 6-character room code.", true);
                return;
            }

            try
            {
                _lastServerUrl = wsUrl;
                _hubController?.ShowStatus($"Joining room {roomCode}...");
                var ws = new WebSocketRoomTransport(wsUrl);
                SetTransport(ws, isPassAndPlay: false);
                _lobbyController?.SetHostedServerUrl(null);

                RoomMetadata joined = await ws.JoinRoom(roomCode, CurrentUser);
                if (joined != null && joined.Status == "playing" && joined.GameState != null)
                    ShowScreen(AppScreen.GameTabletop);
                else
                    ShowScreen(AppScreen.RoomLobby);
            }
            catch (Exception ex)
            {
                _hubController?.ShowStatus($"Join Online Room failed: {ex.Message}", true);
            }
        }

        public async void JoinLocalRoom(string roomCode)
        {
            if (!EnsureUserExists()) return;
            if (string.IsNullOrWhiteSpace(roomCode))
            {
                _hubController?.ShowStatus("Enter a 6-character local room code.", true);
                return;
            }

            try
            {
                LocalRoomTransport local = GetOrCreateLocalTransport();
                SetTransport(local, isPassAndPlay: true);
                await local.JoinRoom(roomCode, CurrentUser);
                ShowScreen(AppScreen.RoomLobby);
            }
            catch (Exception ex)
            {
                _hubController?.ShowStatus($"Join Local Room failed: {ex.Message}", true);
            }
        }

        public async void RequestRejoin(string wsUrl, string roomCode, string rejoinCode)
        {
            if (!EnsureUserExists()) return;
            if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(rejoinCode))
            {
                _hubController?.ShowStatus("Enter both Room Code and Seat Rejoin Code.", true);
                return;
            }

            try
            {
                _hubController?.ShowStatus($"Requesting rejoin to {roomCode}...");
                var ws = new WebSocketRoomTransport(wsUrl);
                SetTransport(ws, isPassAndPlay: false);
                RejoinRequest req = await ws.RequestRejoin(roomCode, rejoinCode, CurrentUser);
                if (req != null && req.Status == "approved")
                    ShowScreen(AppScreen.GameTabletop);
                else
                    _hubController?.ShowStatus("Rejoin request sent — awaiting table approval (40% human vote).");
            }
            catch (Exception ex)
            {
                _hubController?.ShowStatus($"Rejoin failed: {ex.Message}", true);
            }
        }

        public async void LeaveActiveRoomToHub()
        {
            if (_activeTransport != null)
            {
                try { await _activeTransport.LeaveRoom(); } catch { }
            }

            _lobbyController?.SetHostedServerUrl(null);
            StopEmbeddedServer();
            _loadedBoardMap = null;
            ShowScreen(AppScreen.RoomHub);
        }

        private void StopEmbeddedServer()
        {
            if (_embeddedServer == null) return;
            try { _embeddedServer.Dispose(); } catch { }
            _embeddedServer = null;
        }

        public void SetTransport(IRoomTransport transport, bool isPassAndPlay)
        {
            if (_activeTransport != null && !ReferenceEquals(_activeTransport, transport))
                DisposeActiveTransport();

            _isPassAndPlay = isPassAndPlay;
            _activeTransport = transport;

            if (_activeTransport != null)
            {
                _activeTransport.OnRoomUpdated -= HandleRoomUpdated;
                _activeTransport.OnRoomUpdated += HandleRoomUpdated;
                _activeTransport.OnPresentationEvents -= HandlePresentationEvents;
                _activeTransport.OnPresentationEvents += HandlePresentationEvents;
                _activeTransport.OnError -= HandleTransportError;
                _activeTransport.OnError += HandleTransportError;
            }

            _lobbyController?.BindTransport(_activeTransport, CurrentUser);
            if (gameHudController != null)
            {
                gameHudController.BindTransport(_activeTransport, _isPassAndPlay);
            }
        }

        private bool BuildShellVisualTree()
        {
            if (shellDocument == null) shellDocument = GetComponent<UIDocument>();
            if (shellDocument == null) return false;

            VisualElement root = shellDocument.rootVisualElement;
            if (root == null) return false;

            _shellBreakpoints.Attach(root);

            VisualElement host = root.Q<VisualElement>("screen-host") ?? root;
            host.Clear();

            _charHost = CreateHostContainer("char-creation-host");
            _hubHost = CreateHostContainer("room-hub-host");
            _lobbyHost = CreateHostContainer("room-lobby-host");

            host.Add(_charHost);
            host.Add(_hubHost);
            host.Add(_lobbyHost);

            _charController = new CharacterCreationController(_charHost, characterCreationUxml);
            _hubController = new RoomHubController(_hubHost, roomHubUxml);
            _lobbyController = new RoomLobbyController(_lobbyHost, roomLobbyUxml);
            return true;
        }

        private static VisualElement CreateHostContainer(string name)
        {
            var el = new VisualElement { name = name };
            el.style.flexGrow = 1;
            el.style.width = Length.Percent(100);
            el.style.height = Length.Percent(100);
            el.style.display = DisplayStyle.None;
            return el;
        }

        private void RefreshHubCustomMaps()
        {
            if (_hubController == null) return;
            string mapsDir = Path.Combine(Application.persistentDataPath, "Maps");
            if (!Directory.Exists(mapsDir)) return;

            MapDefinition latestMap = null;
            DateTime latestWrite = DateTime.MinValue;
            foreach (string file in Directory.GetFiles(mapsDir, "*.json"))
            {
                try
                {
                    DateTime wt = File.GetLastWriteTimeUtc(file);
                    var map = JsonConvert.DeserializeObject<MapDefinition>(File.ReadAllText(file));
                    if (map != null && wt >= latestWrite)
                    {
                        latestWrite = wt;
                        latestMap = map;
                    }
                }
                catch { }
            }

            if (latestMap != null)
            {
                _hubController.RefreshCustomMaps(latestMap);
            }
        }

        private void HandleRoomUpdated(RoomMetadata room)
        {
            if (room == null) return;
            if (room.Status == "playing" && room.GameState != null)
            {
                if (CurrentScreen == AppScreen.RoomLobby)
                    ShowScreen(AppScreen.GameTabletop);

                if (boardView != null)
                {
                    if (!ReferenceEquals(_loadedBoardMap, room.Map) && room.Map != null)
                    {
                        boardView.LoadMap(room.Map);
                        _loadedBoardMap = room.Map;
                        boardCameraController?.FitToBounds();
                    }
                    boardView.SyncState(room.GameState, animateMovement: true);
                }

                if (cardAnimationDirector != null)
                {
                    string localId = ResolveEffectiveLocalPlayerId(room);
                    bool isHostOrGm = _activeTransport != null && _activeTransport.IsHost;
                    cardAnimationDirector.SetLocalContext(localId, isHostOrGm);
                    cardAnimationDirector.SyncBoardCounts(room.GameState);
                }
            }
        }

        private void HandlePresentationEvents(IReadOnlyList<GamePresentationEvent> events)
        {
            if (events == null || events.Count == 0) return;
            GameState latestState = _activeTransport?.CurrentRoom?.GameState;

            if (cardAnimationDirector != null)
            {
                string localId = ResolveEffectiveLocalPlayerId(_activeTransport?.CurrentRoom);
                bool isHostOrGm = _activeTransport != null && _activeTransport.IsHost;
                cardAnimationDirector.SetLocalContext(localId, isHostOrGm);
                cardAnimationDirector.EnqueueEvents(events, latestState);
            }

            for (int i = 0; i < events.Count; i++)
            {
                GamePresentationEvent evt = events[i];
                if (evt == null) continue;
                switch (evt.Type)
                {
                    case PresentationEventType.DieRolled:
                        audioController?.PlayDiceClatter();
                        break;
                    case PresentationEventType.GateUnlocked:
                        audioController?.PlayGateUnlock();
                        break;
                    case PresentationEventType.SanggaCancelledThreat:
                        audioController?.PlaySanggaDeflect();
                        break;
                    case PresentationEventType.TurnChanged:
                        audioController?.PlayTurnChime();
                        break;
                    case PresentationEventType.GameEnded:
                        audioController?.PlayVictoryFanfare();
                        break;
                }
            }
        }

        private void HandleTransportError(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (CurrentScreen == AppScreen.RoomHub)
                _hubController?.ShowStatus(message, true);
        }

        private string ResolveEffectiveLocalPlayerId(RoomMetadata room)
        {
            string localId = _activeTransport != null ? _activeTransport.LocalPlayerId : CurrentUser?.Id;
            if (_isPassAndPlay && room?.GameState != null)
            {
                if (room.GameState.SanggaWindow != null &&
                    !string.IsNullOrEmpty(room.GameState.SanggaWindow.TargetPlayerId) &&
                    room.GameState.Players != null &&
                    room.GameState.Players.TryGetValue(room.GameState.SanggaWindow.TargetPlayerId, out PlayerState sTarget) &&
                    !(sTarget.IsBot ?? false))
                {
                    return sTarget.Id;
                }

                if (!string.IsNullOrEmpty(room.GameState.ActivePlayerId) &&
                    room.GameState.Players != null &&
                    room.GameState.Players.TryGetValue(room.GameState.ActivePlayerId, out PlayerState active) &&
                    !(active.IsBot ?? false))
                {
                    return active.Id;
                }
            }
            return localId;
        }

        private LocalRoomTransport GetOrCreateLocalTransport()
        {
            if (_sharedLocalTransport == null)
                _sharedLocalTransport = new LocalRoomTransport();
            return _sharedLocalTransport;
        }

        private bool EnsureUserExists()
        {
            if (CurrentUser != null && !string.IsNullOrWhiteSpace(CurrentUser.Id)) return true;
            CurrentUser = CharacterCreationController.LoadSavedProfile();
            if (CurrentUser != null) return true;
            ShowScreen(AppScreen.CharacterCreation);
            return false;
        }

        private void DisposeActiveTransport()
        {
            if (_activeTransport == null) return;
            _activeTransport.OnRoomUpdated -= HandleRoomUpdated;
            _activeTransport.OnPresentationEvents -= HandlePresentationEvents;
            _activeTransport.OnError -= HandleTransportError;
            if (!ReferenceEquals(_activeTransport, _sharedLocalTransport))
                _activeTransport.Dispose();
            _activeTransport = null;
        }

        private void ResolveReferences()
        {
            if (audioController == null) audioController = FindFirstObjectByType<TabletopAudioController>(FindObjectsInactive.Include);
            if (gameHudController == null) gameHudController = FindFirstObjectByType<GameHudController>(FindObjectsInactive.Include);
            if (mapEditorController == null) mapEditorController = FindFirstObjectByType<MapEditorController>(FindObjectsInactive.Include);
            if (boardView == null) boardView = FindFirstObjectByType<AthanasiaBoardView>(FindObjectsInactive.Include);
            if (boardCameraController == null) boardCameraController = FindFirstObjectByType<BoardCameraController>(FindObjectsInactive.Include);
            if (cardAnimationDirector == null) cardAnimationDirector = FindFirstObjectByType<CardAnimationDirector>(FindObjectsInactive.Include);
            if (shellDocument == null) shellDocument = GetComponent<UIDocument>();
        }

        private void WireViewEvents()
        {
            if (_charController != null)
                _charController.OnProfileSaved += HandleProfileSaved;

            if (_hubController != null)
            {
                _hubController.OnEditCharacterRequested += HandleEditCharacterRequested;
                _hubController.OnOpenMapEditorRequested += HandleOpenMapEditorRequested;
                _hubController.OnQuickPlayOfflineRequested += StartQuickPlayOffline;
                _hubController.OnPassAndPlayRequested += StartPassAndPlayLobby;
                _hubController.OnCreateOnlineRoomWithOptionsRequested += CreateOnlineRoom;
                _hubController.OnJoinOnlineRoomRequested += JoinOnlineRoom;
                _hubController.OnJoinLocalRoomRequested += JoinLocalRoom;
                _hubController.OnRejoinRequested += RequestRejoin;
                _hubController.OnRefreshRoomsRequested += HandleRefreshRoomsRequested;
                _hubController.OnRecentRoomSelected += HandleRecentRoomSelected;
            }

            if (_lobbyController != null)
            {
                _lobbyController.OnLeaveRoomRequested += LeaveActiveRoomToHub;
                _lobbyController.OnMatchStarted += HandleLobbyMatchStarted;
            }

            if (gameHudController != null)
            {
                gameHudController.OnReturnToHubRequested += LeaveActiveRoomToHub;
                gameHudController.OnPlayAgainRequested += HandlePlayAgainRequested;
            }

            if (mapEditorController != null)
            {
                mapEditorController.OnPlayMapRequested += HandlePlayEditedMapRequested;
                mapEditorController.OnExitEditorRequested += HandleExitMapEditorRequested;
            }
        }

        private void UnwireViewEvents()
        {
            if (_charController != null)
                _charController.OnProfileSaved -= HandleProfileSaved;

            if (_hubController != null)
            {
                _hubController.OnEditCharacterRequested -= HandleEditCharacterRequested;
                _hubController.OnOpenMapEditorRequested -= HandleOpenMapEditorRequested;
                _hubController.OnQuickPlayOfflineRequested -= StartQuickPlayOffline;
                _hubController.OnPassAndPlayRequested -= StartPassAndPlayLobby;
                _hubController.OnCreateOnlineRoomWithOptionsRequested -= CreateOnlineRoom;
                _hubController.OnJoinOnlineRoomRequested -= JoinOnlineRoom;
                _hubController.OnJoinLocalRoomRequested -= JoinLocalRoom;
                _hubController.OnRejoinRequested -= RequestRejoin;
                _hubController.OnRefreshRoomsRequested -= HandleRefreshRoomsRequested;
                _hubController.OnRecentRoomSelected -= HandleRecentRoomSelected;
            }

            if (_lobbyController != null)
            {
                _lobbyController.OnLeaveRoomRequested -= LeaveActiveRoomToHub;
                _lobbyController.OnMatchStarted -= HandleLobbyMatchStarted;
            }

            if (gameHudController != null)
            {
                gameHudController.OnReturnToHubRequested -= LeaveActiveRoomToHub;
                gameHudController.OnPlayAgainRequested -= HandlePlayAgainRequested;
            }

            if (mapEditorController != null)
            {
                mapEditorController.OnPlayMapRequested -= HandlePlayEditedMapRequested;
                mapEditorController.OnExitEditorRequested -= HandleExitMapEditorRequested;
            }
        }

        private async void HandleRefreshRoomsRequested(string wsUrl)
        {
            if (_hubController == null) return;
            try
            {
                _lastServerUrl = string.IsNullOrWhiteSpace(wsUrl) ? _lastServerUrl : wsUrl;
                List<RoomMetadata> rooms = await WebSocketRoomTransport.FetchActiveRoomsAsync(_lastServerUrl);
                _hubController.SetRecentRooms(rooms);
                _hubController.ShowStatus(rooms.Count == 0
                    ? $"Connected to {_lastServerUrl} — no active rooms yet."
                    : $"Found {rooms.Count} active room(s) on {_lastServerUrl}.");
            }
            catch (Exception ex)
            {
                _hubController.ShowStatus($"Could not list rooms: {ex.Message}", true);
            }
        }

        private void HandleRecentRoomSelected(RoomMetadata room)
        {
            if (room == null || string.IsNullOrWhiteSpace(room.RoomCode)) return;
            JoinOnlineRoom(_lastServerUrl, room.RoomCode);
        }

        private void HandleProfileSaved(UserProfile profile)
        {
            CurrentUser = profile;
            _hubController?.BindUser(profile);
            ShowScreen(AppScreen.RoomHub);
        }

        private void HandleEditCharacterRequested()
        {
            if (_charController != null && CurrentUser != null)
                _charController.BindProfile(CurrentUser);
            ShowScreen(AppScreen.CharacterCreation);
        }

        private void HandleOpenMapEditorRequested()
        {
            ShowScreen(AppScreen.MapEditor);
        }

        private void HandleLobbyMatchStarted(RoomMetadata room)
        {
            ShowScreen(AppScreen.GameTabletop);
        }

        private void HandlePlayAgainRequested()
        {
            if (_activeTransport != null && _activeTransport.IsHost)
            {
                _activeTransport.DispatchCommand(new GameCommand
                {
                    Type = GameCommandType.RESTART_GAME,
                    PlayerId = _activeTransport.LocalPlayerId
                });
            }
        }

        private void HandlePlayEditedMapRequested(MapDefinition customMap)
        {
            StartQuickPlayOffline(customMap, "custom");
        }

        private void HandleExitMapEditorRequested()
        {
            ShowScreen(AppScreen.RoomHub);
        }

        private static void SetActiveSafe(Component comp, bool active)
        {
            if (comp != null && comp.gameObject.activeSelf != active)
                comp.gameObject.SetActive(active);
        }
    }
}
