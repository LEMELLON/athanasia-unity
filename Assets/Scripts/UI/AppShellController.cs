using System;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Board;
using Athanasia.Cards;
using Athanasia.Core.Data;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.MapEditor;
using Athanasia.Networking;
using Athanasia.Theme;
using UnityEngine;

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
    /// Top-level application coordinator switching between CharacterCreation, RoomHub, RoomLobby,
    /// GameTabletop, and MapEditor. Owns the active IRoomTransport, ticks it in Update(), and
    /// routes GamePresentationEvents to CardAnimationDirector, AthanasiaBoardView, and GameHudController.
    /// </summary>
    [DisallowMultipleComponent]
    public class AppShellController : MonoBehaviour
    {
        [Header("Theme & Audio")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private TabletopAudioController audioController;

        [Header("Screen Views")]
        [SerializeField] private CharacterCreationView characterCreationView;
        [SerializeField] private RoomHubView roomHubView;
        [SerializeField] private RoomLobbyView roomLobbyView;
        [SerializeField] private GameHudController gameHudController;
        [SerializeField] private MapEditorController mapEditorController;

        [Header("Tabletop Scene References")]
        [SerializeField] private AthanasiaBoardView boardView;
        [SerializeField] private BoardCameraController boardCameraController;
        [SerializeField] private CardAnimationDirector cardAnimationDirector;
        [SerializeField] private CardSpotlightOverlay cardSpotlightOverlay;
        [SerializeField] private TabletopDieView tabletopDieView;

        private IRoomTransport _activeTransport;
        private LocalRoomTransport _sharedLocalTransport;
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

        private void Start()
        {
            UserProfile saved = CharacterCreationView.LoadSavedProfile();
            if (saved != null)
            {
                CurrentUser = saved;
                if (characterCreationView != null)
                {
                    characterCreationView.BindProfile(saved);
                }
                if (roomHubView != null)
                {
                    roomHubView.BindUser(saved);
                }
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
        }

        private void OnDestroy()
        {
            DisposeActiveTransport();
            UnwireViewEvents();
        }

        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_initialized)
            {
                return;
            }

            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
                theme.ApplyCanonicalPalette();
            }

            ResolveReferences();

            if (characterCreationView != null) characterCreationView.EnsureBuilt(theme);
            if (roomHubView != null) roomHubView.EnsureBuilt(theme);
            if (roomLobbyView != null) roomLobbyView.EnsureBuilt(theme);
            if (gameHudController != null) gameHudController.EnsureBuilt(theme);
            if (mapEditorController != null) mapEditorController.EnsureBuilt(theme);
            if (cardSpotlightOverlay != null) cardSpotlightOverlay.EnsureBuilt(theme);

            WireViewEvents();
            _initialized = true;
        }

        public void ShowScreen(AppScreen screen)
        {
            EnsureBuilt(theme);
            CurrentScreen = screen;

            SetActiveSafe(characterCreationView, screen == AppScreen.CharacterCreation);
            SetActiveSafe(roomHubView, screen == AppScreen.RoomHub);
            SetActiveSafe(roomLobbyView, screen == AppScreen.RoomLobby);
            SetActiveSafe(gameHudController, screen == AppScreen.GameTabletop);
            SetActiveSafe(mapEditorController, screen == AppScreen.MapEditor);

            bool showBoard = screen == AppScreen.GameTabletop || screen == AppScreen.MapEditor;
            if (boardView != null)
            {
                boardView.gameObject.SetActive(showBoard);
                boardView.SetEditorMode(screen == AppScreen.MapEditor);
            }
            if (boardCameraController != null)
            {
                boardCameraController.enabled = showBoard;
                if (showBoard)
                {
                    boardCameraController.ResetView();
                }
            }

            if (screen == AppScreen.RoomHub && roomHubView != null)
            {
                roomHubView.RefreshCustomMaps();
                if (CurrentUser != null)
                {
                    roomHubView.BindUser(CurrentUser);
                }
            }

            OnScreenChanged?.Invoke(screen);
        }

        public async void StartQuickPlayOffline(MapDefinition map, string mapSource)
        {
            if (!EnsureUserExists())
            {
                return;
            }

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

                for (int i = 0; i < 3; i++)
                {
                    local.AddBot();
                }

                local.StartMatch();
                ShowScreen(AppScreen.GameTabletop);
            }
            catch (Exception ex)
            {
                roomHubView?.ShowStatus($"Quick Play failed: {ex.Message}", true);
            }
        }

        public async void StartPassAndPlayLobby(MapDefinition map, string mapSource)
        {
            if (!EnsureUserExists())
            {
                return;
            }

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
                roomHubView?.ShowStatus($"Pass-and-Play setup failed: {ex.Message}", true);
            }
        }

        public async void CreateOnlineRoom(string wsUrl, string roomName, MapDefinition map, string mapSource)
        {
            if (!EnsureUserExists())
            {
                return;
            }

            try
            {
                roomHubView?.ShowStatus("Connecting to server and creating room...");
                var ws = new WebSocketRoomTransport(wsUrl);
                SetTransport(ws, isPassAndPlay: false);

                await ws.CreateRoom(
                    CurrentUser,
                    roomName,
                    map ?? CanonicalMapFactory.CreateCanonicalJourneyMap(),
                    mapSource ?? "canonical",
                    "player",
                    CardsDatabase.CreateDefaultHostOptions());

                ShowScreen(AppScreen.RoomLobby);
            }
            catch (Exception ex)
            {
                roomHubView?.ShowStatus($"Create Online Room failed: {ex.Message}", true);
            }
        }

        public async void JoinOnlineRoom(string wsUrl, string roomCode)
        {
            if (!EnsureUserExists())
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(roomCode))
            {
                roomHubView?.ShowStatus("Enter a 6-character room code.", true);
                return;
            }

            try
            {
                roomHubView?.ShowStatus($"Joining room {roomCode}...");
                var ws = new WebSocketRoomTransport(wsUrl);
                SetTransport(ws, isPassAndPlay: false);

                RoomMetadata joined = await ws.JoinRoom(roomCode, CurrentUser);
                if (joined != null && joined.Status == "playing" && joined.GameState != null)
                {
                    ShowScreen(AppScreen.GameTabletop);
                }
                else
                {
                    ShowScreen(AppScreen.RoomLobby);
                }
            }
            catch (Exception ex)
            {
                roomHubView?.ShowStatus($"Join Online Room failed: {ex.Message}", true);
            }
        }

        public async void JoinLocalRoom(string roomCode)
        {
            if (!EnsureUserExists())
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(roomCode))
            {
                roomHubView?.ShowStatus("Enter a 6-character local room code.", true);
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
                roomHubView?.ShowStatus($"Join Local Room failed: {ex.Message}", true);
            }
        }

        public async void RequestRejoin(string wsUrl, string roomCode, string rejoinCode)
        {
            if (!EnsureUserExists())
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(rejoinCode))
            {
                roomHubView?.ShowStatus("Enter both Room Code and Seat Rejoin Code.", true);
                return;
            }

            try
            {
                roomHubView?.ShowStatus($"Requesting rejoin to {roomCode}...");
                var ws = new WebSocketRoomTransport(wsUrl);
                SetTransport(ws, isPassAndPlay: false);
                RejoinRequest req = await ws.RequestRejoin(roomCode, rejoinCode, CurrentUser);
                if (req != null && req.Status == "approved")
                {
                    ShowScreen(AppScreen.GameTabletop);
                }
                else
                {
                    roomHubView?.ShowStatus("Rejoin request sent — awaiting table approval (40% human vote).");
                }
            }
            catch (Exception ex)
            {
                roomHubView?.ShowStatus($"Rejoin failed: {ex.Message}", true);
            }
        }

        public async void LeaveActiveRoomToHub()
        {
            if (_activeTransport != null)
            {
                try
                {
                    await _activeTransport.LeaveRoom();
                }
                catch
                {
                    // Ignore disconnect errors when leaving to Hub.
                }
            }

            _loadedBoardMap = null;
            ShowScreen(AppScreen.RoomHub);
        }

        public void SetTransport(IRoomTransport transport, bool isPassAndPlay)
        {
            if (_activeTransport != null && !ReferenceEquals(_activeTransport, transport))
            {
                DisposeActiveTransport();
            }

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

            roomLobbyView?.BindTransport(_activeTransport);
            gameHudController?.BindTransport(_activeTransport, _isPassAndPlay);
        }

        private void HandleRoomUpdated(RoomMetadata room)
        {
            if (room == null)
            {
                return;
            }

            if (room.Status == "playing" && room.GameState != null)
            {
                if (CurrentScreen == AppScreen.RoomLobby)
                {
                    ShowScreen(AppScreen.GameTabletop);
                }

                if (boardView != null)
                {
                    if (!ReferenceEquals(_loadedBoardMap, room.Map) && room.Map != null)
                    {
                        boardView.LoadMap(room.Map);
                        _loadedBoardMap = room.Map;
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
            if (events == null || events.Count == 0)
            {
                return;
            }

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
                        if (tabletopDieView != null && evt.DieValue.HasValue)
                        {
                            tabletopDieView.RollTo(evt.DieValue.Value);
                        }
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
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (CurrentScreen == AppScreen.RoomHub && roomHubView != null)
            {
                roomHubView.ShowStatus(message, true);
            }
        }

        private string ResolveEffectiveLocalPlayerId(RoomMetadata room)
        {
            string localId = _activeTransport != null ? _activeTransport.LocalPlayerId : CurrentUser?.Id;
            if (_isPassAndPlay && room?.GameState != null && !string.IsNullOrEmpty(room.GameState.ActivePlayerId))
            {
                if (room.GameState.Players != null &&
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
            {
                _sharedLocalTransport = new LocalRoomTransport();
            }
            return _sharedLocalTransport;
        }

        private bool EnsureUserExists()
        {
            if (CurrentUser != null && !string.IsNullOrWhiteSpace(CurrentUser.Id))
            {
                return true;
            }

            CurrentUser = CharacterCreationView.LoadSavedProfile();
            if (CurrentUser != null)
            {
                return true;
            }

            ShowScreen(AppScreen.CharacterCreation);
            return false;
        }

        private void DisposeActiveTransport()
        {
            if (_activeTransport == null)
            {
                return;
            }

            _activeTransport.OnRoomUpdated -= HandleRoomUpdated;
            _activeTransport.OnPresentationEvents -= HandlePresentationEvents;
            _activeTransport.OnError -= HandleTransportError;

            if (!ReferenceEquals(_activeTransport, _sharedLocalTransport))
            {
                _activeTransport.Dispose();
            }
            _activeTransport = null;
        }

        private void ResolveReferences()
        {
            if (audioController == null) audioController = FindFirstObjectByType<TabletopAudioController>(FindObjectsInactive.Include);
            if (characterCreationView == null) characterCreationView = FindFirstObjectByType<CharacterCreationView>(FindObjectsInactive.Include);
            if (roomHubView == null) roomHubView = FindFirstObjectByType<RoomHubView>(FindObjectsInactive.Include);
            if (roomLobbyView == null) roomLobbyView = FindFirstObjectByType<RoomLobbyView>(FindObjectsInactive.Include);
            if (gameHudController == null) gameHudController = FindFirstObjectByType<GameHudController>(FindObjectsInactive.Include);
            if (mapEditorController == null) mapEditorController = FindFirstObjectByType<MapEditorController>(FindObjectsInactive.Include);
            if (boardView == null) boardView = FindFirstObjectByType<AthanasiaBoardView>(FindObjectsInactive.Include);
            if (boardCameraController == null) boardCameraController = FindFirstObjectByType<BoardCameraController>(FindObjectsInactive.Include);
            if (cardAnimationDirector == null) cardAnimationDirector = FindFirstObjectByType<CardAnimationDirector>(FindObjectsInactive.Include);
            if (cardSpotlightOverlay == null) cardSpotlightOverlay = FindFirstObjectByType<CardSpotlightOverlay>(FindObjectsInactive.Include);
            if (tabletopDieView == null) tabletopDieView = FindFirstObjectByType<TabletopDieView>(FindObjectsInactive.Include);
        }

        private void WireViewEvents()
        {
            if (characterCreationView != null)
            {
                characterCreationView.OnProfileSaved += HandleProfileSaved;
            }

            if (roomHubView != null)
            {
                roomHubView.OnEditCharacterRequested += HandleEditCharacterRequested;
                roomHubView.OnOpenMapEditorRequested += HandleOpenMapEditorRequested;
                roomHubView.OnQuickPlayOfflineRequested += StartQuickPlayOffline;
                roomHubView.OnPassAndPlayRequested += StartPassAndPlayLobby;
                roomHubView.OnCreateOnlineRoomRequested += CreateOnlineRoom;
                roomHubView.OnJoinOnlineRoomRequested += JoinOnlineRoom;
                roomHubView.OnJoinLocalRoomRequested += JoinLocalRoom;
                roomHubView.OnRejoinRequested += RequestRejoin;
            }

            if (roomLobbyView != null)
            {
                roomLobbyView.OnLeaveRoomRequested += LeaveActiveRoomToHub;
                roomLobbyView.OnMatchStarted += HandleLobbyMatchStarted;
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
            if (characterCreationView != null)
            {
                characterCreationView.OnProfileSaved -= HandleProfileSaved;
            }

            if (roomHubView != null)
            {
                roomHubView.OnEditCharacterRequested -= HandleEditCharacterRequested;
                roomHubView.OnOpenMapEditorRequested -= HandleOpenMapEditorRequested;
                roomHubView.OnQuickPlayOfflineRequested -= StartQuickPlayOffline;
                roomHubView.OnPassAndPlayRequested -= StartPassAndPlayLobby;
                roomHubView.OnCreateOnlineRoomRequested -= CreateOnlineRoom;
                roomHubView.OnJoinOnlineRoomRequested -= JoinOnlineRoom;
                roomHubView.OnJoinLocalRoomRequested -= JoinLocalRoom;
                roomHubView.OnRejoinRequested -= RequestRejoin;
            }

            if (roomLobbyView != null)
            {
                roomLobbyView.OnLeaveRoomRequested -= LeaveActiveRoomToHub;
                roomLobbyView.OnMatchStarted -= HandleLobbyMatchStarted;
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

        private void HandleProfileSaved(UserProfile profile)
        {
            CurrentUser = profile;
            roomHubView?.BindUser(profile);
            ShowScreen(AppScreen.RoomHub);
        }

        private void HandleEditCharacterRequested()
        {
            if (characterCreationView != null && CurrentUser != null)
            {
                characterCreationView.BindProfile(CurrentUser);
            }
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
            {
                comp.gameObject.SetActive(active);
            }
        }
    }
}
