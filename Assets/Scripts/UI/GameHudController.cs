using System;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Board;
using Athanasia.Cards;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Networking;
using Athanasia.Theme;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// 1:1 UI Toolkit Tabletop HUD controller managing TopNav, Board floating controls (Legend & Zoom),
    /// Collapsible Desktop Right Rail, Mobile Bottom Bar + Slide-up Drawer, Virtualized ListViews,
    /// HandArcController / SumpaPeekController / TabletopDieElement integration, Turn Transition Banner,
    /// Pass-and-Play Privacy Curtain, and local timestamp-interpolated 30:00 Match Clock.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameHudController : MonoBehaviour
    {
        private enum DesktopTab { Play, Players, GM, Chronicle }
        private enum MobileTab { None, Turn, Players, Chronicle, GM }

        [Header("UI Toolkit Assets")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private VisualTreeAsset gameTabletopUxml;
        [SerializeField] private CardCatalogSO cardCatalog;

        [Header("Scene References")]
        [SerializeField] private AthanasiaBoardView boardView;
        [SerializeField] private BoardCameraController boardCameraController;
        [SerializeField] private CardAnimationDirector cardAnimationDirector;
        [SerializeField] private TabletopAudioController audioController;

        private readonly ResponsiveBreakpointController _breakpoints = new ResponsiveBreakpointController();
        private readonly List<GameLogEntry> _chronicleItems = new List<GameLogEntry>();
        private readonly List<PlayerState> _playerItems = new List<PlayerState>();

        private IRoomTransport _transport;
        private RoomMetadata _currentRoom;
        private GameState _currentState;
        private bool _isPassAndPlay;
        private bool _initialized;

        private VisualElement _root;
        private VisualElement _boardStage;

        // TopNav
        private Label _roomCodeLabel;
        private Label _roleBadge;
        private Label _pausedPill;
        private Label _roundLabel;
        private Label _phasePill;
        private VisualElement _dirIcon;
        private Label _dirLabel;
        private ScrollView _turnStrip;
        private VisualElement _rejoinBadge;
        private Label _rejoinCountLabel;
        private VisualElement _clockPill;
        private Label _clockLabel;
        private Button _skinBtn;
        private Label _skinLabel;
        private Button _sfxBtn;
        private VisualElement _sfxIcon;
        private Button _rulesBtn;
        private Button _hostSettingsBtn;
        private Button _exitBtn;

        // Banners
        private VisualElement _disconnectBanner;

        // Board Floating Controls
        private Button _legendToggleBtn;
        private VisualElement _legendPanel;
        private VisualElement _legendChevron;
        private bool _isLegendOpen;

        private VisualElement _turnBanner;
        private VisualElement _turnBannerCrest;
        private Label _turnBannerName;
        private Label _turnBannerRound;
        private IVisualElementScheduledItem _turnBannerHideSchedule;
        private string _lastBannerTurnKey = string.Empty;

        private Button _openRailBtn;
        private Label _openRailLabel;
        private Button _zoomOutBtn;
        private Slider _zoomSlider;
        private Label _zoomPctLabel;
        private Button _zoomInBtn;
        private Button _zoomFitBtn;
        private bool _suppressZoomSliderCallback;

        // Tabletop Physical Cards & Die
        private HandArcController _handArc;
        private SumpaPeekController _sumpaPeek;
        private TabletopDieElement _tabletopDie;

        // Desktop Right Rail
        private VisualElement _rightRail;
        private VisualElement _railBody;
        private Button _tabPlayBtn;
        private Button _tabPlayersBtn;
        private Button _tabGmBtn;
        private Label _tabGmLabel;
        private Label _gmBadge;
        private Button _tabChronicleBtn;
        private Button _collapseRailBtn;

        private VisualElement _playView;
        private VisualElement _playersView;
        private VisualElement _gmView;
        private VisualElement _chronicleView;

        private VisualElement _activeCrest;
        private Label _activeTurnTitle;
        private Label _activePhaseBadge;
        private Label _turnStatusDesc;
        private Button _consumeSkipBtn;
        private Button _retryGateBtn;
        private Button _rollDieBtn;
        private VisualElement _cardWindowBox;
        private VisualElement _targetPickerBox;
        private DropdownField _targetDropdown;
        private readonly List<string> _targetPlayerIds = new List<string>();
        private Label _handCountLabel;
        private Label _cardsPlayedLabel;
        private VisualElement _handListContainer;
        private Button _useHuliBtn;
        private Label _huliUsedLabel;
        private Button _endTurnBtn;

        private ListView _chronicleListPlay;
        private ListView _chronicleListFull;
        private ListView _playersList;
        private Label _playersHeader;

        private VisualElement _railFooter;
        private Button _castHauntBtn;
        private Label _hauntLabel;
        private Button _peekSumpaBtn;

        // Mobile Drawer & Bottom Nav
        private VisualElement _mobileDrawerBackdrop;
        private VisualElement _mobileDrawer;
        private Label _mobileDrawerTitle;
        private VisualElement _mobileDrawerBody;
        private Button _closeMobileDrawerBtn;
        private Button _mobTabTurn;
        private Button _mobTabPlayers;
        private Button _mobTabChronicle;
        private Button _mobTabGm;
        private Label _mobTabGmLabel;
        private Button _mobileQuickBtn;
        private Label _mobileQuickLabel;

        // Pass-and-Play Privacy Curtain
        private VisualElement _privacyCurtain;
        private Label _privacyKicker;
        private VisualElement _privacyCrest;
        private Label _privacyPlayerName;
        private Label _privacyHint;
        private Button _revealTurnBtn;
        private string _revealedTurnKey = string.Empty;
        private string _pendingCurtainKey = string.Empty;

        // Sub-controllers
        private FloatingChatController _chatController;
        private RejoinVoteDialogController _rejoinController;
        private GMDashboardController _gmDashboard;
        private GameModalsController _modalsController;
        private RuntimeChatMessage _latestChallengeAnswer;

        // State tracking
        private DesktopTab _desktopTab = DesktopTab.Play;
        private MobileTab _mobileTab = MobileTab.None;
        private bool _isDesktopRailOpen = true;
        private int? _lastRollTracked;

        // Local Clock Interpolation
        private int _clockAnchorRemaining = 1800;
        private float _clockAnchorTime;
        private bool _clockIsRunning;
        private int _lastDisplayedClockSec = -1;

        public event Action OnReturnToHubRequested;
        public event Action OnPlayAgainRequested;

        private void Awake()
        {
            ResolveSceneReferences();
        }

        private void Update()
        {
            if (!_initialized) return;
            _breakpoints.Tick();
            TickInterpolatedClock();
        }

        private void OnDestroy()
        {
            UnbindTransportEvents();
            if (boardView != null) boardView.OnVisualModeChanged -= HandleBoardVisualModeChanged;
            if (boardCameraController != null) boardCameraController.OnZoomChanged -= HandleCameraZoomChanged;
            if (audioController != null) audioController.OnMuteChanged -= HandleAudioMuteChanged;
            _breakpoints.Detach();
        }

        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (_initialized) return;

            ResolveSceneReferences();
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (uiDocument == null) uiDocument = gameObject.AddComponent<UIDocument>();

#if UNITY_EDITOR
            if (gameTabletopUxml == null)
            {
                gameTabletopUxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Screens/GameTabletop.uxml");
            }
#endif
            if (gameTabletopUxml != null && uiDocument.visualTreeAsset != gameTabletopUxml)
            {
                uiDocument.visualTreeAsset = gameTabletopUxml;
            }

            _root = uiDocument.rootVisualElement;
            if (_root == null) return;

            _breakpoints.Attach(_root);
            _breakpoints.OnBreakpointChanged += HandleBreakpointChanged;

            if (boardCameraController != null)
            {
                BoardCameraController.RegisterUiDocument(uiDocument);
                boardCameraController.OnZoomChanged += HandleCameraZoomChanged;
            }

            if (boardView != null)
            {
                boardView.OnVisualModeChanged += HandleBoardVisualModeChanged;
            }

            if (audioController != null)
            {
                audioController.OnMuteChanged += HandleAudioMuteChanged;
            }

            QueryElements();
            SetupVirtualListViews();
            MountSubControllers();
            WireCallbacks();
            ApplyInitialIcons();
            RefreshClockDisplay(_clockAnchorRemaining);

            _initialized = true;
        }

        public void BindTransport(IRoomTransport transport, bool isPassAndPlay)
        {
            EnsureBuilt();
            UnbindTransportEvents();

            _transport = transport;
            _isPassAndPlay = isPassAndPlay;
            _latestChallengeAnswer = null;
            _revealedTurnKey = string.Empty;
            _lastBannerTurnKey = string.Empty;
            _chatController?.ClearMessages();

            if (_transport != null)
            {
                _transport.OnRoomUpdated += HandleRoomUpdated;
                _transport.OnChatMessage += HandleChatMessage;
                _transport.OnPresentationEvents += HandlePresentationEvents;
                _transport.OnError += HandleTransportError;

                if (_transport.CurrentRoom != null)
                {
                    HandleRoomUpdated(_transport.CurrentRoom);
                }
            }
        }

        private void UnbindTransportEvents()
        {
            if (_transport == null) return;
            _transport.OnRoomUpdated -= HandleRoomUpdated;
            _transport.OnChatMessage -= HandleChatMessage;
            _transport.OnPresentationEvents -= HandlePresentationEvents;
            _transport.OnError -= HandleTransportError;
        }

        private void HandleTransportError(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            Debug.LogWarning($"[GameHudController] {message}");
            if (_turnStatusDesc != null)
            {
                _turnStatusDesc.text = message;
            }
        }

        private void ResolveSceneReferences()
        {
            if (boardView == null) boardView = FindFirstObjectByType<AthanasiaBoardView>(FindObjectsInactive.Include);
            if (boardCameraController == null) boardCameraController = FindFirstObjectByType<BoardCameraController>(FindObjectsInactive.Include);
            if (cardAnimationDirector == null) cardAnimationDirector = FindFirstObjectByType<CardAnimationDirector>(FindObjectsInactive.Include);
            if (audioController == null) audioController = FindFirstObjectByType<TabletopAudioController>(FindObjectsInactive.Include);
        }

        private void QueryElements()
        {
            _boardStage = _root.Q<VisualElement>("gt-board-stage");
            _roomCodeLabel = _root.Q<Label>("gt-room-code");
            _roleBadge = _root.Q<Label>("gt-role-badge");
            _pausedPill = _root.Q<Label>("gt-paused-pill");
            _roundLabel = _root.Q<Label>("gt-round-label");
            _phasePill = _root.Q<Label>("gt-phase-pill");
            _dirIcon = _root.Q<VisualElement>("gt-dir-icon");
            _dirLabel = _root.Q<Label>("gt-dir-label");
            _turnStrip = _root.Q<ScrollView>("gt-turn-strip");
            _rejoinBadge = _root.Q<VisualElement>("gt-rejoin-badge");
            _rejoinCountLabel = _root.Q<Label>("gt-rejoin-count");
            _clockPill = _root.Q<VisualElement>("gt-clock-pill");
            _clockLabel = _root.Q<Label>("gt-clock-label");
            _skinBtn = _root.Q<Button>("gt-btn-skin");
            _skinLabel = _root.Q<Label>("gt-skin-label");
            _sfxBtn = _root.Q<Button>("gt-btn-sfx");
            _sfxIcon = _root.Q<VisualElement>("gt-sfx-icon");
            _rulesBtn = _root.Q<Button>("gt-btn-rules");
            _hostSettingsBtn = _root.Q<Button>("gt-btn-host-settings");
            _exitBtn = _root.Q<Button>("gt-btn-exit");

            _disconnectBanner = _root.Q<VisualElement>("gt-disconnect-banner");

            _legendToggleBtn = _root.Q<Button>("gt-btn-legend");
            _legendPanel = _root.Q<VisualElement>("gt-legend-panel");
            _legendChevron = _root.Q<VisualElement>("gt-legend-chevron-icon");

            _turnBanner = _root.Q<VisualElement>("gt-turn-banner");
            _turnBannerCrest = _root.Q<VisualElement>("gt-turn-banner-crest");
            _turnBannerName = _root.Q<Label>("gt-turn-banner-name");
            _turnBannerRound = _root.Q<Label>("gt-turn-banner-round");

            _openRailBtn = _root.Q<Button>("gt-btn-open-rail");
            _openRailLabel = _root.Q<Label>("gt-open-rail-label");
            _zoomOutBtn = _root.Q<Button>("gt-btn-zoom-out");
            _zoomSlider = _root.Q<Slider>("gt-zoom-slider");
            _zoomPctLabel = _root.Q<Label>("gt-zoom-pct");
            _zoomInBtn = _root.Q<Button>("gt-btn-zoom-in");
            _zoomFitBtn = _root.Q<Button>("gt-btn-zoom-fit");

            _rightRail = _root.Q<VisualElement>("gt-right-rail");
            _railBody = _root.Q<VisualElement>("gt-rail-body");
            _tabPlayBtn = _root.Q<Button>("gt-tab-play");
            _tabPlayersBtn = _root.Q<Button>("gt-tab-players");
            _tabGmBtn = _root.Q<Button>("gt-tab-gm");
            _tabGmLabel = _root.Q<Label>("gt-tab-gm-label");
            _gmBadge = _root.Q<Label>("gt-gm-badge");
            _tabChronicleBtn = _root.Q<Button>("gt-tab-chronicle");
            _collapseRailBtn = _root.Q<Button>("gt-btn-collapse-rail");

            _playView = _root.Q<VisualElement>("gt-play-view");
            _playersView = _root.Q<VisualElement>("gt-players-view");
            _gmView = _root.Q<VisualElement>("gt-gm-view");
            _chronicleView = _root.Q<VisualElement>("gt-chronicle-view");

            _activeCrest = _root.Q<VisualElement>("gt-active-crest");
            _activeTurnTitle = _root.Q<Label>("gt-active-turn-title");
            _activePhaseBadge = _root.Q<Label>("gt-active-phase-badge");
            _turnStatusDesc = _root.Q<Label>("gt-turn-status-desc");
            _consumeSkipBtn = _root.Q<Button>("gt-btn-consume-skip");
            _retryGateBtn = _root.Q<Button>("gt-btn-retry-gate");
            _rollDieBtn = _root.Q<Button>("gt-btn-roll-die");
            _cardWindowBox = _root.Q<VisualElement>("gt-card-window-box");
            _targetPickerBox = _root.Q<VisualElement>("gt-target-picker-box");
            _targetDropdown = _root.Q<DropdownField>("gt-target-dropdown");
            _handCountLabel = _root.Q<Label>("gt-hand-count-label");
            _cardsPlayedLabel = _root.Q<Label>("gt-cards-played-label");
            _handListContainer = _root.Q<VisualElement>("gt-hand-list-container");
            _useHuliBtn = _root.Q<Button>("gt-btn-use-huli");
            _huliUsedLabel = _root.Q<Label>("gt-huli-used-label");
            _endTurnBtn = _root.Q<Button>("gt-btn-end-turn");

            _chronicleListPlay = _root.Q<ListView>("gt-chronicle-list-play");
            _chronicleListFull = _root.Q<ListView>("gt-chronicle-list-full");
            _playersList = _root.Q<ListView>("gt-players-list");
            _playersHeader = _root.Q<Label>("gt-players-header");

            _railFooter = _root.Q<VisualElement>("gt-rail-footer");
            _castHauntBtn = _root.Q<Button>("gt-btn-cast-haunt");
            _hauntLabel = _root.Q<Label>("gt-haunt-label");
            _peekSumpaBtn = _root.Q<Button>("gt-btn-peek-sumpa");

            _mobileDrawerBackdrop = _root.Q<VisualElement>("gt-mobile-drawer-backdrop");
            _mobileDrawer = _root.Q<VisualElement>("gt-mobile-drawer");
            _mobileDrawerTitle = _root.Q<Label>("gt-mobile-drawer-title");
            _mobileDrawerBody = _root.Q<VisualElement>("gt-mobile-drawer-body");
            _closeMobileDrawerBtn = _root.Q<Button>("gt-btn-close-mobile-drawer");
            _mobTabTurn = _root.Q<Button>("gt-mob-tab-turn");
            _mobTabPlayers = _root.Q<Button>("gt-mob-tab-players");
            _mobTabChronicle = _root.Q<Button>("gt-mob-tab-chronicle");
            _mobTabGm = _root.Q<Button>("gt-mob-tab-gm");
            _mobTabGmLabel = _root.Q<Label>("gt-mob-gm-label");
            _mobileQuickBtn = _root.Q<Button>("gt-mobile-quick-action");
            _mobileQuickLabel = _root.Q<Label>("gt-mobile-quick-label");

            _privacyCurtain = _root.Q<VisualElement>("gt-privacy-curtain");
            _privacyKicker = _root.Q<Label>("gt-privacy-kicker");
            _privacyCrest = _root.Q<VisualElement>("gt-privacy-crest");
            _privacyPlayerName = _root.Q<Label>("gt-privacy-player-name");
            _privacyHint = _root.Q<Label>("gt-privacy-hint");
            _revealTurnBtn = _root.Q<Button>("gt-btn-reveal-turn");
        }

        private void SetupVirtualListViews()
        {
            ConfigureChronicleList(_chronicleListPlay);
            ConfigureChronicleList(_chronicleListFull);

            if (_playersList != null)
            {
                _playersList.itemsSource = _playerItems;
                _playersList.selectionType = SelectionType.None;
                _playersList.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
                _playersList.makeItem = MakePlayerRow;
                _playersList.bindItem = BindPlayerRow;
            }
        }

        private void ConfigureChronicleList(ListView lv)
        {
            if (lv == null) return;
            lv.itemsSource = _chronicleItems;
            lv.selectionType = SelectionType.None;
            lv.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            lv.makeItem = MakeChronicleRow;
            lv.bindItem = BindChronicleRow;
        }

        private void MountSubControllers()
        {
            // HandArcController
            var handHost = _root.Q<VisualElement>("gt-hand-arc-host");
            _handArc = new HandArcController();
            if (cardCatalog != null) _handArc.SetCatalog(cardCatalog);
            _handArc.OnCardPlayRequested += cardId =>
            {
                string target = ResolveSelectedTargetId();
                DispatchCommand(new GameCommand { Type = GameCommandType.PLAY_BIYAYA, CardId = cardId, TargetPlayerId = target });
            };
            handHost?.Add(_handArc);

            // SumpaPeekController
            var sumpaHost = _root.Q<VisualElement>("gt-sumpa-peek-host");
            _sumpaPeek = new SumpaPeekController();
            sumpaHost?.Add(_sumpaPeek);

            // TabletopDieElement
            var dieHost = _root.Q<VisualElement>("gt-die-host");
            _tabletopDie = new TabletopDieElement();
            _tabletopDie.OnRollRequested += () =>
            {
                audioController?.PlayDiceClatter();
                DispatchCommand(new GameCommand { Type = GameCommandType.ROLL_DIE });
            };
            dieHost?.Add(_tabletopDie);

            if (cardAnimationDirector != null && _boardStage != null)
            {
                cardAnimationDirector.AttachUiRoot(_boardStage, cardCatalog, _tabletopDie);
            }

            // FloatingChatController
            var chatHost = _root.Q<VisualElement>("gt-chat-host");
            if (chatHost != null)
            {
                _chatController = new FloatingChatController(chatHost);
                _chatController.OnSendMessage += HandleChatSend;
            }

            // RejoinVoteDialogController
            var rejoinHost = _root.Q<VisualElement>("gt-rejoin-banner");
            if (rejoinHost != null)
            {
                _rejoinController = new RejoinVoteDialogController(rejoinHost);
                _rejoinController.OnVoteRejoin += HandleVoteRejoin;
            }

            // GMDashboardController
            var gmHost = _root.Q<VisualElement>("gt-gm-host");
            if (gmHost != null)
            {
                _gmDashboard = new GMDashboardController(gmHost);
                _gmDashboard.OnDispatchCommand += DispatchCommand;
                _gmDashboard.OnOpenHostSettings += () =>
                {
                    _modalsController?.OpenHostModal();
                    RefreshModals();
                };
            }

            // GameModalsController
            var modalsHost = _root.Q<VisualElement>("gt-modals-host");
            if (modalsHost != null)
            {
                _modalsController = new GameModalsController(modalsHost);
                _modalsController.OnSubmitChallengeAnswer += (txt, lbl) => HandleChatSend(txt, "answer", lbl);
                _modalsController.OnSubmitGateAnswer += (nomId, ans, reqGm) =>
                    DispatchCommand(new GameCommand
                    {
                        Type = GameCommandType.SUBMIT_GATE_ANSWER,
                        NominatedPlayerId = nomId,
                        AnswerText = ans,
                        RequireGMConfirmation = reqGm
                    });
                _modalsController.OnConfirmHostGateAnswer += ok =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.CONFIRM_HOST_GATE_ANSWER, IsCorrect = ok });
                _modalsController.OnConfirmPagsubokAnswer += ok =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.CONFIRM_PAGSUBOK_ANSWER, IsCorrect = ok });
                _modalsController.OnSubmitHulingHamonAnswer += ok =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.SUBMIT_HULING_HAMON_ANSWER, IsCorrect = ok });
                _modalsController.OnAcknowledgeGateTimeout += () =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.ACKNOWLEDGE_GATE_TIMEOUT });
                _modalsController.OnConfirmHuli += accusedId =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.USE_HULI, AccusedPlayerId = accusedId });
                _modalsController.OnConfirmHaunt += targetId =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.USE_HAUNT, TargetPlayerId = targetId });
                _modalsController.OnPlaySangga += pid =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.PLAY_SANGGA, PlayerId = pid });
                _modalsController.OnDeclineSangga += pid =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.DECLINE_SANGGA, PlayerId = pid });
                _modalsController.OnUpdateHostOptions += opts =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.SET_HOST_OPTION, Options = opts });
                _modalsController.OnSetPlayerAsBot += pid =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.SET_PLAYER_AS_BOT, PlayerId = pid });
                _modalsController.OnRemovePlayerFromBoard += pid =>
                    DispatchCommand(new GameCommand { Type = GameCommandType.REMOVE_PLAYER_FROM_BOARD, PlayerId = pid });
                _modalsController.OnRestartGame += () =>
                {
                    if (_transport != null)
                        DispatchCommand(new GameCommand { Type = GameCommandType.RESTART_GAME });
                    else
                        OnPlayAgainRequested?.Invoke();
                };
                _modalsController.OnConfirmExitMatch += () => OnReturnToHubRequested?.Invoke();
            }
        }

        private void WireCallbacks()
        {
            _skinBtn?.RegisterCallback<ClickEvent>(_ => boardView?.ToggleVisualMode());
            _sfxBtn?.RegisterCallback<ClickEvent>(_ => audioController?.ToggleMute());
            _rulesBtn?.RegisterCallback<ClickEvent>(_ => { _modalsController?.OpenRulesModal(); RefreshModals(); });
            _hostSettingsBtn?.RegisterCallback<ClickEvent>(_ => { _modalsController?.OpenHostModal(); RefreshModals(); });
            _exitBtn?.RegisterCallback<ClickEvent>(_ => { _modalsController?.OpenExitModal(); RefreshModals(); });

            _legendToggleBtn?.RegisterCallback<ClickEvent>(_ =>
            {
                _isLegendOpen = !_isLegendOpen;
                if (_legendPanel != null) _legendPanel.style.display = _isLegendOpen ? DisplayStyle.Flex : DisplayStyle.None;
                UiIconHelper.SetIcon(_legendChevron, _isLegendOpen ? "chevron-up" : "chevron-down", new Color(0.659f, 0.624f, 0.569f));
            });

            _zoomOutBtn?.RegisterCallback<ClickEvent>(_ => boardCameraController?.StepZoom(-15f));
            _zoomInBtn?.RegisterCallback<ClickEvent>(_ => boardCameraController?.StepZoom(15f));
            _zoomFitBtn?.RegisterCallback<ClickEvent>(_ => boardCameraController?.FitToBounds());
            _zoomSlider?.RegisterValueChangedCallback(evt =>
            {
                if (_suppressZoomSliderCallback || boardCameraController == null) return;
                boardCameraController.SetZoomPercent(evt.newValue * 100f);
            });

            _tabPlayBtn?.RegisterCallback<ClickEvent>(_ => SetDesktopTab(DesktopTab.Play));
            _tabPlayersBtn?.RegisterCallback<ClickEvent>(_ => SetDesktopTab(DesktopTab.Players));
            _tabGmBtn?.RegisterCallback<ClickEvent>(_ => SetDesktopTab(DesktopTab.GM));
            _tabChronicleBtn?.RegisterCallback<ClickEvent>(_ => SetDesktopTab(DesktopTab.Chronicle));

            _collapseRailBtn?.RegisterCallback<ClickEvent>(_ => SetDesktopRailOpen(false));
            _openRailBtn?.RegisterCallback<ClickEvent>(_ => SetDesktopRailOpen(true));

            _consumeSkipBtn?.RegisterCallback<ClickEvent>(_ => DispatchCommand(new GameCommand { Type = GameCommandType.SKIP_TURN_CONSUME }));
            _retryGateBtn?.RegisterCallback<ClickEvent>(_ => DispatchCommand(new GameCommand { Type = GameCommandType.RETRY_GATE_AT_START }));
            _rollDieBtn?.RegisterCallback<ClickEvent>(_ =>
            {
                audioController?.PlayDiceClatter();
                DispatchCommand(new GameCommand { Type = GameCommandType.ROLL_DIE });
            });
            _useHuliBtn?.RegisterCallback<ClickEvent>(_ => { _modalsController?.OpenHuliModal(); RefreshModals(); });
            _endTurnBtn?.RegisterCallback<ClickEvent>(_ =>
            {
                DispatchCommand(new GameCommand { Type = GameCommandType.END_TURN });
                if (_breakpoints.IsMobile) SetMobileTab(MobileTab.None);
            });
            _castHauntBtn?.RegisterCallback<ClickEvent>(_ => { _modalsController?.OpenHauntModal(); RefreshModals(); });
            _peekSumpaBtn?.RegisterCallback<ClickEvent>(_ => { _modalsController?.OpenSecretPeekModal(); RefreshModals(); });

            _mobileDrawerBackdrop?.RegisterCallback<ClickEvent>(_ => SetMobileTab(MobileTab.None));
            _closeMobileDrawerBtn?.RegisterCallback<ClickEvent>(_ => SetMobileTab(MobileTab.None));
            _mobTabTurn?.RegisterCallback<ClickEvent>(_ => ToggleMobileTab(MobileTab.Turn));
            _mobTabPlayers?.RegisterCallback<ClickEvent>(_ => ToggleMobileTab(MobileTab.Players));
            _mobTabChronicle?.RegisterCallback<ClickEvent>(_ => ToggleMobileTab(MobileTab.Chronicle));
            _mobTabGm?.RegisterCallback<ClickEvent>(_ => ToggleMobileTab(MobileTab.GM));

            _mobileQuickBtn?.RegisterCallback<ClickEvent>(_ =>
            {
                if (_currentState == null) return;
                if (_currentState.Phase == GamePhase.CARD_WINDOW)
                    SetMobileTab(MobileTab.Turn);
                else
                {
                    audioController?.PlayDiceClatter();
                    DispatchCommand(new GameCommand { Type = GameCommandType.ROLL_DIE });
                }
            });

            _revealTurnBtn?.RegisterCallback<ClickEvent>(_ =>
            {
                if (!string.IsNullOrEmpty(_pendingCurtainKey))
                {
                    _revealedTurnKey = _pendingCurtainKey;
                }
                else if (_currentState != null)
                {
                    _revealedTurnKey = $"turn:{_currentState.RoundNumber}:{_currentState.ActivePlayerId}";
                }
                if (_privacyCurtain != null) _privacyCurtain.style.display = DisplayStyle.None;
            });
        }

        private void ApplyInitialIcons()
        {
            Color brass = new Color(0.784f, 0.573f, 0.227f);
            Color ash = new Color(0.659f, 0.624f, 0.569f);
            Color crimson = new Color(0.722f, 0.290f, 0.196f);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-rejoin-icon"), "users", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-clock-icon"), "clock", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-skin-icon"), "map", brass);
            UiIconHelper.SetIcon(_sfxIcon, audioController != null && audioController.IsMuted ? "volume-x" : "volume-2", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-rules-icon"), "help-circle", ash);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-host-settings-icon"), "settings", ash);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-exit-icon"), "log-out", crimson);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-legend-compass-icon"), "compass", brass);
            UiIconHelper.SetIcon(_legendChevron, "chevron-down", ash);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-legend-crown-icon"), "crown", brass);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-open-rail-icon"), "chevron-left", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-zoom-out-icon"), "minus", ash);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-zoom-in-icon"), "plus", ash);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-zoom-fit-icon"), "maximize", brass);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-tab-play-icon"), "dices", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-tab-players-icon"), "users", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-tab-gm-icon"), "crown", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-tab-chronicle-icon"), "scroll-text", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-collapse-rail-icon"), "chevron-right", ash);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-chronicle-icon"), "scroll-text", brass);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-haunt-icon"), "ghost", new Color(0.957f, 0.929f, 0.882f));
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-peek-icon"), "eye", brass);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-close-mobile-drawer-icon"), "x", ash);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-mob-turn-icon"), "dices", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-mob-players-icon"), "users", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-mob-chronicle-icon"), "scroll-text", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-mob-gm-icon"), "shield", brass);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("gt-mobile-quick-icon"), "dices", new Color(0.078f, 0.071f, 0.063f));
        }

        private void HandleRoomUpdated(RoomMetadata room)
        {
            _currentRoom = room;
            _currentState = room?.GameState;
            if (_currentState == null) return;

            SyncClockAnchor(_currentState);

            bool isDedicatedGM = IsDedicatedGM(room);
            bool isHost = IsHost(room);
            bool canManageMatch = isHost || isDedicatedGM;
            string effectivePid = ResolveEffectivePlayerId(room, _currentState, isDedicatedGM);
            bool isMyTurn = !isDedicatedGM && !string.IsNullOrEmpty(effectivePid) && effectivePid == _currentState.ActivePlayerId;

            if (isDedicatedGM && _desktopTab == DesktopTab.Play)
            {
                _desktopTab = DesktopTab.GM;
            }

            UpdateTopNav(room, _currentState, isDedicatedGM, isHost);
            UpdateRejoinAndDisconnectBanners(room, _currentState, canManageMatch, effectivePid);
            UpdateTurnBanner(_currentState);
            UpdatePrivacyCurtain(_currentState, isDedicatedGM);
            UpdateRailAndControls(_currentState, isDedicatedGM, isHost, canManageMatch, effectivePid, isMyTurn);
            UpdatePhysicalCardsAndDie(_currentState, isDedicatedGM, effectivePid, isMyTurn);
            UpdateChronicleAndPlayers(_currentState, isDedicatedGM);

            _gmDashboard?.Render(_currentState, isDedicatedGM, _latestChallengeAnswer);
            RefreshModals();
        }

        private void HandleChatMessage(RuntimeChatMessage msg)
        {
            if (msg == null) return;
            _chatController?.AddMessage(msg);
            if (string.Equals(msg.Kind, "answer", StringComparison.OrdinalIgnoreCase))
            {
                _latestChallengeAnswer = msg;
                if (_currentRoom != null && _currentState != null)
                {
                    _gmDashboard?.Render(_currentState, IsDedicatedGM(_currentRoom), _latestChallengeAnswer);
                    RefreshModals();
                }
            }
        }

        private void HandlePresentationEvents(IReadOnlyList<GamePresentationEvent> events)
        {
            if (events == null || _tabletopDie == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i]?.Type == PresentationEventType.DieRolled && events[i].DieValue.HasValue)
                {
                    _tabletopDie.RollTo(events[i].DieValue.Value);
                }
            }
        }

        private void UpdateTopNav(RoomMetadata room, GameState state, bool isDedicatedGM, bool isHost)
        {
            if (_roomCodeLabel != null)
            {
                _roomCodeLabel.text = !string.IsNullOrEmpty(room?.RoomCode) ? room.RoomCode : "SOLO";
            }

            if (_roleBadge != null)
            {
                _roleBadge.style.display = (isDedicatedGM || isHost) ? DisplayStyle.Flex : DisplayStyle.None;
                _roleBadge.text = isDedicatedGM ? "GM" : "HOST";
                _roleBadge.EnableInClassList("gt-pill-role--gm", isDedicatedGM);
            }

            if (_pausedPill != null)
            {
                bool isPaused = string.Equals(state.Status, "paused", StringComparison.OrdinalIgnoreCase);
                _pausedPill.style.display = isPaused ? DisplayStyle.Flex : DisplayStyle.None;
            }

            PlayerState active = state.ActivePlayerId != null && state.Players != null && state.Players.TryGetValue(state.ActivePlayerId, out PlayerState ap)
                ? ap
                : null;
            string realm = active != null && state.Board?.Spaces != null && active.Position >= 0 && active.Position < state.Board.Spaces.Count
                ? state.Board.Spaces[active.Position]?.RealmName ?? "Talvaris"
                : "Talvaris";

            if (_roundLabel != null)
            {
                _roundLabel.text = $"R{state.RoundNumber} • {StripBot(active?.Name)} • {realm}";
            }

            if (_phasePill != null)
            {
                _phasePill.text = FormatPhase(state.Phase);
            }

            if (_dirLabel != null)
            {
                bool cw = state.TurnDirection >= 0;
                _dirLabel.text = cw ? "CW" : "CCW";
                _dirLabel.EnableInClassList("gt-dir-label--ccw", !cw);
                UiIconHelper.SetIcon(_dirIcon, cw ? "rotate-ccw" : "redo", cw ? new Color(0.184f, 0.478f, 0.357f) : new Color(0.722f, 0.290f, 0.196f));
            }

            if (_hostSettingsBtn != null)
            {
                _hostSettingsBtn.style.display = (isHost || isDedicatedGM) ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // Turn Order Strip
            if (_turnStrip != null && state.TurnOrder != null && state.Players != null)
            {
                _turnStrip.Clear();
                for (int i = 0; i < state.TurnOrder.Count; i++)
                {
                    string pid = state.TurnOrder[i];
                    if (!state.Players.TryGetValue(pid, out PlayerState p) || p == null) continue;
                    bool isActive = pid == state.ActivePlayerId;
                    bool isOffline = p.ConnectionStatus == PlayerConnectionStatus.disconnected || p.ConnectionStatus == PlayerConnectionStatus.left;

                    var chip = new VisualElement();
                    chip.AddToClassList("gt-turn-chip");
                    if (isActive) chip.AddToClassList("gt-turn-chip--active");
                    if (isOffline) chip.AddToClassList("gt-turn-chip--offline");

                    var dot = new VisualElement();
                    dot.AddToClassList("gt-turn-chip-dot");
                    if (ColorUtility.TryParseHtmlString(p.Color, out Color c)) dot.style.backgroundColor = c;
                    chip.Add(dot);

                    var name = new Label(StripBot(p.Name));
                    name.AddToClassList("gt-turn-chip-name");
                    chip.Add(name);

                    if (p.SkipCounter > 0)
                    {
                        var skip = new Label($"x{p.SkipCounter}");
                        skip.AddToClassList("gt-turn-chip-skip");
                        skip.AddToClassList("font-mono");
                        chip.Add(skip);
                    }

                    _turnStrip.Add(chip);
                }
            }
        }

        private void UpdateRejoinAndDisconnectBanners(RoomMetadata room, GameState state, bool canManageMatch, string effectivePid)
        {
            List<RejoinRequest> pending = new List<RejoinRequest>();
            if (room?.RejoinQueue != null)
            {
                for (int i = 0; i < room.RejoinQueue.Count; i++)
                {
                    if (string.Equals(room.RejoinQueue[i]?.Status, "pending", StringComparison.OrdinalIgnoreCase))
                        pending.Add(room.RejoinQueue[i]);
                }
            }

            if (_rejoinBadge != null)
            {
                _rejoinBadge.style.display = pending.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (_rejoinCountLabel != null) _rejoinCountLabel.text = pending.Count.ToString();
            }

            _rejoinController?.Render(pending, _transport?.LocalPlayerId ?? effectivePid);

            if (_disconnectBanner == null) return;
            _disconnectBanner.Clear();
            if (!canManageMatch || state.SeatOrder == null || state.Players == null)
            {
                _disconnectBanner.style.display = DisplayStyle.None;
                return;
            }

            int total = state.Players.Count;
            int shown = 0;
            for (int i = 0; i < state.SeatOrder.Count; i++)
            {
                if (!state.Players.TryGetValue(state.SeatOrder[i], out PlayerState p) || p == null) continue;
                if (p.IsBot == true) continue;
                if (p.ConnectionStatus != PlayerConnectionStatus.disconnected && p.ConnectionStatus != PlayerConnectionStatus.left) continue;

                shown++;
                var row = new VisualElement();
                row.AddToClassList("gt-banner-row");
                string statusStr = p.ConnectionStatus == PlayerConnectionStatus.left ? "exited the match." : "disconnected.";
                var lbl = new Label($"{StripBot(p.Name)} [{p.RejoinCode}] {statusStr}");
                lbl.AddToClassList("gt-banner-text");
                row.Add(lbl);

                var actions = new VisualElement();
                actions.AddToClassList("gt-banner-actions");
                string pid = p.Id;
                var botBtn = new Button(() => DispatchCommand(new GameCommand { Type = GameCommandType.SET_PLAYER_AS_BOT, PlayerId = pid })) { text = "Set Bot" };
                botBtn.AddToClassList("btn-brass");
                botBtn.AddToClassList("gt-banner-btn");
                actions.Add(botBtn);

                if (total > 2)
                {
                    var kickBtn = new Button(() => DispatchCommand(new GameCommand { Type = GameCommandType.REMOVE_PLAYER_FROM_BOARD, PlayerId = pid })) { text = "Kick" };
                    kickBtn.AddToClassList("btn-terracotta");
                    kickBtn.AddToClassList("gt-banner-btn");
                    actions.Add(kickBtn);
                }

                row.Add(actions);
                _disconnectBanner.Add(row);
            }

            _disconnectBanner.style.display = shown > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void UpdateTurnBanner(GameState state)
        {
            if (_turnBanner == null || state.ActivePlayerId == null || state.Players == null) return;
            if (!state.Players.TryGetValue(state.ActivePlayerId, out PlayerState active) || active == null) return;

            string key = $"{state.RoundNumber}:{state.ActivePlayerId}";
            if (key == _lastBannerTurnKey) return;
            _lastBannerTurnKey = key;

            if (_turnBannerName != null) _turnBannerName.text = $"{StripBot(active.Name)}'s Turn";
            if (_turnBannerRound != null) _turnBannerRound.text = $"ROUND {state.RoundNumber}";
            if (_turnBannerCrest != null)
            {
                UiIconHelper.SetIcon(_turnBannerCrest, UiIconHelper.NormalizeHeroKey(active.Avatar));
            }

            _turnBanner.style.display = DisplayStyle.Flex;
            _turnBannerHideSchedule?.Pause();
            _turnBannerHideSchedule = _turnBanner.schedule.Execute(() =>
            {
                if (_turnBanner != null) _turnBanner.style.display = DisplayStyle.None;
            }).StartingIn(2200);
        }

        private void UpdatePrivacyCurtain(GameState state, bool isDedicatedGM)
        {
            if (_privacyCurtain == null) return;
            if (!_isPassAndPlay || isDedicatedGM || state.Players == null || string.IsNullOrEmpty(state.ActivePlayerId))
            {
                _privacyCurtain.style.display = DisplayStyle.None;
                return;
            }

            int humanCount = 0;
            foreach (PlayerState p in state.Players.Values)
            {
                if (p != null && p.IsBot != true) humanCount++;
            }
            if (humanCount <= 1)
            {
                _privacyCurtain.style.display = DisplayStyle.None;
                return;
            }

            PlayerState targetHuman = null;
            string key = string.Empty;
            bool isSanggaHandoff = false;

            if (state.SanggaWindow != null && !string.IsNullOrEmpty(state.SanggaWindow.TargetPlayerId))
            {
                if (state.Players.TryGetValue(state.SanggaWindow.TargetPlayerId, out PlayerState sanggaTarget) &&
                    sanggaTarget != null && sanggaTarget.IsBot != true)
                {
                    targetHuman = sanggaTarget;
                    key = $"sangga:{state.SanggaWindow.Id}:{sanggaTarget.Id}";
                    isSanggaHandoff = true;
                }
            }

            if (targetHuman == null)
            {
                if (!state.Players.TryGetValue(state.ActivePlayerId, out PlayerState active) || active == null || active.IsBot == true)
                {
                    _privacyCurtain.style.display = DisplayStyle.None;
                    return;
                }
                targetHuman = active;
                key = $"turn:{state.RoundNumber}:{active.Id}";
            }

            _pendingCurtainKey = key;
            if (_revealedTurnKey == key)
            {
                _privacyCurtain.style.display = DisplayStyle.None;
                return;
            }

            if (_privacyKicker != null)
            {
                _privacyKicker.text = isSanggaHandoff ? "URGENT REACTION — PASS DEVICE TO" : "PASS DEVICE TO";
            }
            if (_privacyPlayerName != null) _privacyPlayerName.text = StripBot(targetHuman.Name);
            if (_privacyCrest != null) UiIconHelper.SetIcon(_privacyCrest, UiIconHelper.NormalizeHeroKey(targetHuman.Avatar));
            if (_privacyHint != null)
            {
                _privacyHint.text = isSanggaHandoff
                    ? "You may hold a Sangga reaction card. Keep your Biyaya hand hidden from other players."
                    : "Keep your secret Role, Sumpa, and Biyaya hand hidden from other players.";
            }
            if (_revealTurnBtn != null)
            {
                _revealTurnBtn.text = isSanggaHandoff ? "Ready — View Reaction" : "Ready — Reveal My Turn";
            }
            _privacyCurtain.style.display = DisplayStyle.Flex;
        }

        private void UpdateRailAndControls(
            GameState state,
            bool isDedicatedGM,
            bool isHost,
            bool canManageMatch,
            string effectivePid,
            bool isMyTurn)
        {
            // Tab visibility
            if (_tabPlayBtn != null) _tabPlayBtn.style.display = isDedicatedGM ? DisplayStyle.None : DisplayStyle.Flex;
            if (_tabPlayersBtn != null) _tabPlayersBtn.style.display = isDedicatedGM ? DisplayStyle.None : DisplayStyle.Flex;
            if (_tabGmBtn != null) _tabGmBtn.style.display = canManageMatch ? DisplayStyle.Flex : DisplayStyle.None;
            if (_tabGmLabel != null) _tabGmLabel.text = isDedicatedGM ? "GM" : "Admin";
            if (_tabChronicleBtn != null) _tabChronicleBtn.style.display = isDedicatedGM ? DisplayStyle.Flex : DisplayStyle.None;
            if (_railFooter != null) _railFooter.style.display = isDedicatedGM ? DisplayStyle.None : DisplayStyle.Flex;
            if (_openRailLabel != null) _openRailLabel.text = isDedicatedGM ? "GM Console" : "Turn & Chronicle";

            if (_mobTabTurn != null) _mobTabTurn.style.display = isDedicatedGM ? DisplayStyle.None : DisplayStyle.Flex;
            if (_mobTabPlayers != null) _mobTabPlayers.style.display = isDedicatedGM ? DisplayStyle.None : DisplayStyle.Flex;
            if (_mobTabGm != null) _mobTabGm.style.display = canManageMatch ? DisplayStyle.Flex : DisplayStyle.None;
            if (_mobTabGmLabel != null) _mobTabGmLabel.text = isDedicatedGM ? "GM" : "Admin";

            SetDesktopTab(_desktopTab);

            PlayerState active = state.ActivePlayerId != null && state.Players != null && state.Players.TryGetValue(state.ActivePlayerId, out PlayerState ap)
                ? ap
                : null;
            PlayerState local = !string.IsNullOrEmpty(effectivePid) && state.Players != null && state.Players.TryGetValue(effectivePid, out PlayerState lp)
                ? lp
                : null;

            if (_activeTurnTitle != null) _activeTurnTitle.text = $"{StripBot(active?.Name)}'s Turn";
            if (_activePhaseBadge != null) _activePhaseBadge.text = FormatPhase(state.Phase);
            if (_activeCrest != null && active != null)
            {
                UiIconHelper.SetIcon(_activeCrest, UiIconHelper.NormalizeHeroKey(active.Avatar));
            }

            // Challenge context for FloatingChat
            if (state.Phase == GamePhase.GATE_DEDUCTION && state.ActiveGateAttempt != null)
                _chatController?.SetActiveChallengeContext($"Gate {state.ActiveGateAttempt.GateOrder} Pahiwatig");
            else if (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null)
                _chatController?.SetActiveChallengeContext("Pagsubok");
            else if (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null)
                _chatController?.SetActiveChallengeContext("Huling Hamon");
            else
                _chatController?.SetActiveChallengeContext(null);

            bool isRollPhase = state.Phase == GamePhase.TURN_START || state.Phase == GamePhase.ROLLING;
            bool isCardWindow = state.Phase == GamePhase.CARD_WINDOW;

            if (_turnStatusDesc != null)
            {
                if (!isMyTurn)
                {
                    _turnStatusDesc.text = state.Phase switch
                    {
                        GamePhase.CARD_WINDOW => "Choosing Biyaya cards or ending turn.",
                        GamePhase.GATE_DEDUCTION => "Resolving Guardian Gate Pahiwatig deduction.",
                        GamePhase.SPACE_RESOLUTION => "Answering a Pagsubok challenge.",
                        GamePhase.FINAL_CHALLENGE => "Facing Huling Hamon at Aetherya.",
                        _ => "Preparing to roll 1d6."
                    };
                }
                else
                {
                    _turnStatusDesc.text = isCardWindow
                        ? "Play a Biyaya card, use HULI, or end your turn."
                        : "Roll 1d6 to advance along the path.";
                }
            }

            if (_consumeSkipBtn != null)
                _consumeSkipBtn.style.display = (isMyTurn && isRollPhase && active != null && active.SkipCounter > 0)
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;

            bool standingAtLockedGate = false;
            if (active != null && state.Board?.Spaces != null && active.Position + 1 < state.Board.Spaces.Count)
            {
                BoardSpace next = state.Board.Spaces[active.Position + 1];
                standingAtLockedGate = next.Kind == SpaceKind.aetherya ||
                    (next.Kind == SpaceKind.guardian_gate && !string.IsNullOrEmpty(next.GateId) &&
                     state.GateUnlockedState != null && state.GateUnlockedState.TryGetValue(next.GateId, out bool unlocked) && !unlocked);
            }

            if (_retryGateBtn != null)
                _retryGateBtn.style.display = (isMyTurn && isRollPhase && active?.SkipCounter == 0 && standingAtLockedGate)
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;

            if (_rollDieBtn != null)
                _rollDieBtn.style.display = (isMyTurn && isRollPhase && active?.SkipCounter == 0)
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;

            // Card Window
            if (_cardWindowBox != null)
                _cardWindowBox.style.display = (isMyTurn && isCardWindow) ? DisplayStyle.Flex : DisplayStyle.None;

            if (isMyTurn && isCardWindow && active != null)
            {
                PopulateCardWindow(state, active);
            }

            // Sticky Footer (Haunt + Peek)
            if (_castHauntBtn != null)
            {
                bool showHaunt = local != null &&
                                 local.Id == state.ActivePlayerId &&
                                 local.Role == PlayerRole.anino &&
                                 local.HauntUses > 0 &&
                                 state.SanggaWindow == null &&
                                 (state.Phase == GamePhase.TURN_START || state.Phase == GamePhase.CARD_WINDOW);
                _castHauntBtn.style.display = showHaunt ? DisplayStyle.Flex : DisplayStyle.None;
                if (_hauntLabel != null && local != null) _hauntLabel.text = $"Cast Haunt ({local.HauntUses})";
            }

            if (_peekSumpaBtn != null)
            {
                _peekSumpaBtn.style.display = local != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // Mobile quick pill
            if (_mobileQuickBtn != null)
            {
                bool showQuick = !isDedicatedGM && _mobileTab == MobileTab.None && isMyTurn && active != null && active.IsBot != true &&
                                 ((isRollPhase && active.SkipCounter == 0) || isCardWindow);
                _mobileQuickBtn.style.display = showQuick ? DisplayStyle.Flex : DisplayStyle.None;
                if (_mobileQuickLabel != null)
                    _mobileQuickLabel.text = isCardWindow ? "End Turn" : "Roll 1d6";
            }
        }

        private void PopulateCardWindow(GameState state, PlayerState active)
        {
            int limit = state.HostOptions?.CardsPerTurnLimit ?? 1;
            bool canPlay = active.CardsPlayedThisTurn < limit;
            int handCount = active.BiyayaHand?.Count ?? 0;

            if (_handCountLabel != null) _handCountLabel.text = $"BIYAYA HAND ({handCount})";
            if (_cardsPlayedLabel != null) _cardsPlayedLabel.text = $"{active.CardsPlayedThisTurn} / {limit} Played";

            int activeRealm = state.Board?.Spaces != null &&
                              active.Position >= 0 &&
                              active.Position < state.Board.Spaces.Count
                ? state.Board.Spaces[active.Position].RealmIndex
                : -1;

            bool hasTargeted = active.BiyayaHand != null &&
                               (active.BiyayaHand.Contains(BiyayaCardId.HATAK) || active.BiyayaHand.Contains(BiyayaCardId.PALIT_ANYO));
            if (_targetPickerBox != null) _targetPickerBox.style.display = hasTargeted ? DisplayStyle.Flex : DisplayStyle.None;

            int sameRealmOpponentCount = 0;
            if (hasTargeted && _targetDropdown != null && state.Players != null)
            {
                var choices = new List<string> { "-- Choose Target (Same Realm) --" };
                _targetPlayerIds.Clear();
                _targetPlayerIds.Add(string.Empty);
                foreach (PlayerState p in state.Players.Values)
                {
                    if (p.Id == active.Id) continue;
                    int targetRealm = state.Board?.Spaces != null &&
                                      p.Position >= 0 &&
                                      p.Position < state.Board.Spaces.Count
                        ? state.Board.Spaces[p.Position].RealmIndex
                        : -2;
                    if (activeRealm >= 0 && targetRealm != activeRealm) continue;

                    sameRealmOpponentCount++;
                    choices.Add($"{StripBot(p.Name)} (Sp {p.Position})");
                    _targetPlayerIds.Add(p.Id);
                }
                if (sameRealmOpponentCount == 0)
                {
                    choices[0] = "-- No opponents in your realm --";
                }
                _targetDropdown.choices = choices;
                if (_targetDropdown.index < 0 || _targetDropdown.index >= choices.Count) _targetDropdown.index = 0;
            }

            if (_handListContainer != null)
            {
                _handListContainer.Clear();
                if (active.BiyayaHand != null)
                {
                    for (int i = 0; i < active.BiyayaHand.Count; i++)
                    {
                        BiyayaCardId cid = active.BiyayaHand[i];
                        BiyayaCard card = CardsDatabase.GetBiyaya(cid);
                        if (card == null) continue;

                        var row = new VisualElement();
                        row.AddToClassList("gt-hand-card-row");

                        var top = new VisualElement();
                        top.AddToClassList("gt-hand-card-top");
                        var title = new Label(card.Name);
                        title.AddToClassList("gt-hand-card-title");
                        title.AddToClassList("font-serif");
                        top.Add(title);

                        var tag = new Label(card.IsReaction ? "REACTION" : "BIYAYA");
                        tag.AddToClassList("pill");
                        if (card.IsReaction) tag.AddToClassList("pill--jade");
                        top.Add(tag);
                        row.Add(top);

                        var desc = new Label(card.PrintedText);
                        desc.AddToClassList("gt-hand-card-desc");
                        row.Add(desc);

                        if (!card.IsReaction)
                        {
                            var playBtn = new Button(() =>
                            {
                                string target = card.TargetRequired ? ResolveSelectedTargetId() : null;
                                if (card.TargetRequired && string.IsNullOrEmpty(target)) return;
                                DispatchCommand(new GameCommand { Type = GameCommandType.PLAY_BIYAYA, CardId = cid, TargetPlayerId = target });
                            })
                            {
                                text = card.TargetRequired && sameRealmOpponentCount == 0 ? "No Same-Realm Target" : "Play Biyaya"
                            };
                            playBtn.SetEnabled(canPlay && (!card.TargetRequired || sameRealmOpponentCount > 0));
                            playBtn.AddToClassList("btn-brass");
                            row.Add(playBtn);
                        }

                        _handListContainer.Add(row);
                    }
                }
            }

            if (_useHuliBtn != null && _huliUsedLabel != null)
            {
                bool canHuli = active.HasHuli && !active.HuliUsed;
                _useHuliBtn.style.display = canHuli ? DisplayStyle.Flex : DisplayStyle.None;
                _huliUsedLabel.style.display = canHuli ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        private void UpdatePhysicalCardsAndDie(GameState state, bool isDedicatedGM, string effectivePid, bool isMyTurn)
        {
            PlayerState local = !string.IsNullOrEmpty(effectivePid) && state.Players != null && state.Players.TryGetValue(effectivePid, out PlayerState lp)
                ? lp
                : null;

            if (_handArc != null)
            {
                if (isDedicatedGM || local == null)
                {
                    _handArc.style.display = DisplayStyle.None;
                }
                else
                {
                    _handArc.style.display = DisplayStyle.Flex;
                    bool canPlay = isMyTurn && state.Phase == GamePhase.CARD_WINDOW &&
                                   local.CardsPlayedThisTurn < (state.HostOptions?.CardsPerTurnLimit ?? 1);
                    bool sanggaActive = state.SanggaWindow != null && state.SanggaWindow.TargetPlayerId == local.Id;
                    _handArc.SetHand(local.BiyayaHand, canPlay || sanggaActive, null, sanggaActive);
                }
            }

            if (_sumpaPeek != null)
            {
                if (isDedicatedGM || local == null)
                {
                    _sumpaPeek.style.display = DisplayStyle.None;
                }
                else
                {
                    _sumpaPeek.style.display = DisplayStyle.Flex;
                    _sumpaPeek.SetIdentity(local.Role, local.Sumpa, cardCatalog);
                }
            }

            if (_tabletopDie != null)
            {
                bool canRoll = isMyTurn && (state.Phase == GamePhase.TURN_START || state.Phase == GamePhase.ROLLING) &&
                               local != null && local.SkipCounter == 0;
                _tabletopDie.SetInteractive(canRoll);
                if (state.LastRoll.HasValue && state.LastRoll != _lastRollTracked)
                {
                    _lastRollTracked = state.LastRoll;
                    _tabletopDie.RollTo(state.LastRoll.Value);
                }
            }
        }

        private void UpdateChronicleAndPlayers(GameState state, bool isDedicatedGM)
        {
            _chronicleItems.Clear();
            if (state.ActionLog != null)
            {
                for (int i = state.ActionLog.Count - 1; i >= 0; i--)
                {
                    GameLogEntry entry = state.ActionLog[i];
                    if (entry.IsSecret == true && !isDedicatedGM) continue;
                    _chronicleItems.Add(entry);
                }
            }
            _chronicleListPlay?.RefreshItems();
            _chronicleListFull?.RefreshItems();

            _playerItems.Clear();
            if (state.SeatOrder != null && state.Players != null)
            {
                for (int i = 0; i < state.SeatOrder.Count; i++)
                {
                    if (state.Players.TryGetValue(state.SeatOrder[i], out PlayerState p) && p != null)
                    {
                        _playerItems.Add(p);
                    }
                }
            }
            if (_playersHeader != null) _playersHeader.text = $"TABLE ROSTER & REJOIN IDS ({_playerItems.Count})";
            _playersList?.RefreshItems();
        }

        private VisualElement MakeChronicleRow()
        {
            var row = new VisualElement();
            row.AddToClassList("gt-chronicle-row");
            var meta = new Label { name = "meta" };
            meta.AddToClassList("gt-chronicle-row-meta");
            meta.AddToClassList("font-mono");
            row.Add(meta);
            var text = new Label { name = "text" };
            text.AddToClassList("gt-chronicle-row-text");
            row.Add(text);
            return row;
        }

        private void BindChronicleRow(VisualElement el, int index)
        {
            if (index < 0 || index >= _chronicleItems.Count) return;
            GameLogEntry entry = _chronicleItems[index];
            el.EnableInClassList("gt-chronicle-row--secret", entry.IsSecret == true);
            var meta = el.Q<Label>("meta");
            if (meta != null) meta.text = $"{entry.Category.ToString().ToUpperInvariant()} • {entry.Timestamp}";
            var text = el.Q<Label>("text");
            if (text != null) text.text = entry.Text ?? string.Empty;
        }

        private VisualElement MakePlayerRow()
        {
            var row = new VisualElement();
            row.AddToClassList("gt-player-row");

            var left = new VisualElement();
            left.AddToClassList("gt-player-row-left");
            var crest = new VisualElement { name = "crest" };
            crest.AddToClassList("gt-player-crest");
            left.Add(crest);

            var info = new VisualElement();
            info.AddToClassList("gt-player-info");
            var name = new Label { name = "name" };
            name.AddToClassList("gt-player-name");
            info.Add(name);
            var sub = new Label { name = "sub" };
            sub.AddToClassList("gt-player-sub");
            sub.AddToClassList("font-mono");
            info.Add(sub);
            left.Add(info);
            row.Add(left);

            var actions = new VisualElement();
            actions.AddToClassList("gt-player-row-actions");
            var copyBtn = new Button { name = "copy", text = "Copy ID" };
            copyBtn.AddToClassList("btn-ghost");
            copyBtn.AddToClassList("gt-banner-btn");
            actions.Add(copyBtn);
            row.Add(actions);

            return row;
        }

        private void BindPlayerRow(VisualElement el, int index)
        {
            if (index < 0 || index >= _playerItems.Count || _currentState == null) return;
            PlayerState p = _playerItems[index];
            bool isActive = p.Id == _currentState.ActivePlayerId;
            bool isOffline = p.ConnectionStatus == PlayerConnectionStatus.disconnected || p.ConnectionStatus == PlayerConnectionStatus.left;

            el.EnableInClassList("gt-player-row--active", isActive);
            el.EnableInClassList("gt-player-row--offline", isOffline);

            var crest = el.Q<VisualElement>("crest");
            if (crest != null) UiIconHelper.SetIcon(crest, UiIconHelper.NormalizeHeroKey(p.Avatar));

            var name = el.Q<Label>("name");
            if (name != null)
            {
                string tag = p.IsBot == true ? " (Bot)" : (isActive ? " • Turn" : string.Empty);
                name.text = $"{StripBot(p.Name)}{tag}";
            }

            var sub = el.Q<Label>("sub");
            if (sub != null)
            {
                string huliStr = p.HasHuli ? "HULI" : "Spent";
                sub.text = $"{p.RejoinCode} • Sp {p.Position} • {p.BiyayaHand?.Count ?? 0}B • {huliStr}";
            }

            var copyBtn = el.Q<Button>("copy");
            if (copyBtn != null)
            {
                string code = p.RejoinCode;
                copyBtn.clickable = new Clickable(() => GUIUtility.systemCopyBuffer = code ?? string.Empty);
            }
        }

        private void SetDesktopTab(DesktopTab tab)
        {
            _desktopTab = tab;
            _tabPlayBtn?.EnableInClassList("gt-rail-tab--active", tab == DesktopTab.Play);
            _tabPlayersBtn?.EnableInClassList("gt-rail-tab--active", tab == DesktopTab.Players);
            _tabGmBtn?.EnableInClassList("gt-rail-tab--active", tab == DesktopTab.GM);
            _tabChronicleBtn?.EnableInClassList("gt-rail-tab--active", tab == DesktopTab.Chronicle);

            if (!_breakpoints.IsMobile)
            {
                RestoreViewsToDesktopRail();
                if (_playView != null) _playView.style.display = tab == DesktopTab.Play ? DisplayStyle.Flex : DisplayStyle.None;
                if (_playersView != null) _playersView.style.display = tab == DesktopTab.Players ? DisplayStyle.Flex : DisplayStyle.None;
                if (_gmView != null) _gmView.style.display = tab == DesktopTab.GM ? DisplayStyle.Flex : DisplayStyle.None;
                if (_chronicleView != null) _chronicleView.style.display = tab == DesktopTab.Chronicle ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void SetDesktopRailOpen(bool open)
        {
            _isDesktopRailOpen = open;
            if (_rightRail != null) _rightRail.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (_openRailBtn != null) _openRailBtn.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void ToggleMobileTab(MobileTab tab)
        {
            SetMobileTab(_mobileTab == tab ? MobileTab.None : tab);
        }

        private void SetMobileTab(MobileTab tab)
        {
            _mobileTab = tab;
            _mobTabTurn?.EnableInClassList("gt-mob-tab--active", tab == MobileTab.Turn);
            _mobTabPlayers?.EnableInClassList("gt-mob-tab--active", tab == MobileTab.Players);
            _mobTabChronicle?.EnableInClassList("gt-mob-tab--active", tab == MobileTab.Chronicle);
            _mobTabGm?.EnableInClassList("gt-mob-tab--active", tab == MobileTab.GM);

            bool open = tab != MobileTab.None;
            if (_mobileDrawerBackdrop != null) _mobileDrawerBackdrop.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (_mobileDrawer != null) _mobileDrawer.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;

            if (!open)
            {
                RestoreViewsToDesktopRail();
                return;
            }

            if (_mobileDrawerTitle != null)
            {
                _mobileDrawerTitle.text = tab switch
                {
                    MobileTab.Turn => "Turn & Biyaya Hand",
                    MobileTab.Players => "Players & Rejoin IDs",
                    MobileTab.Chronicle => "Chronicle",
                    MobileTab.GM => (_currentRoom != null && IsDedicatedGM(_currentRoom)) ? "GM Console" : "Host Admin",
                    _ => string.Empty
                };
            }

            if (_mobileDrawerBody != null)
            {
                RestoreViewsToDesktopRail();
                VisualElement target = tab switch
                {
                    MobileTab.Turn => _playView,
                    MobileTab.Players => _playersView,
                    MobileTab.Chronicle => _chronicleView,
                    MobileTab.GM => _gmView,
                    _ => null
                };
                if (target != null)
                {
                    target.style.display = DisplayStyle.Flex;
                    _mobileDrawerBody.Add(target);
                }
            }
        }

        private void RestoreViewsToDesktopRail()
        {
            if (_railBody == null) return;
            EnsureParent(_playView, _railBody);
            EnsureParent(_playersView, _railBody);
            EnsureParent(_gmView, _railBody);
            EnsureParent(_chronicleView, _railBody);
        }

        private static void EnsureParent(VisualElement child, VisualElement parent)
        {
            if (child != null && parent != null && child.parent != parent)
            {
                parent.Add(child);
            }
        }

        private void HandleBreakpointChanged(bool isMobile)
        {
            if (!isMobile)
            {
                SetMobileTab(MobileTab.None);
                SetDesktopTab(_desktopTab);
            }
        }

        private void HandleBoardVisualModeChanged(BoardVisualMode mode)
        {
            if (_skinLabel != null)
            {
                _skinLabel.text = mode == BoardVisualMode.PaintedParchment ? "Parchment" : "Vector";
            }
        }

        private void HandleCameraZoomChanged(float zoomPct)
        {
            if (_zoomPctLabel != null) _zoomPctLabel.text = $"{Mathf.RoundToInt(zoomPct)}%";
            if (_zoomSlider != null)
            {
                _suppressZoomSliderCallback = true;
                _zoomSlider.value = zoomPct / 100f;
                _suppressZoomSliderCallback = false;
            }
        }

        private void HandleAudioMuteChanged(bool muted)
        {
            UiIconHelper.SetIcon(_sfxIcon, muted ? "volume-x" : "volume-2",
                muted ? new Color(0.722f, 0.290f, 0.196f) : new Color(0.784f, 0.573f, 0.227f));
        }

        private void SyncClockAnchor(GameState state)
        {
            if (state?.Clock == null) return;
            _clockAnchorRemaining = Mathf.Max(0, state.Clock.RemainingSeconds);
            _clockAnchorTime = Time.realtimeSinceStartup;
            _clockIsRunning = state.Clock.IsRunning && string.Equals(state.Status, "playing", StringComparison.OrdinalIgnoreCase);
            RefreshClockDisplay(_clockAnchorRemaining);
        }

        private void TickInterpolatedClock()
        {
            int sec = _clockAnchorRemaining;
            if (_clockIsRunning)
            {
                int elapsed = Mathf.FloorToInt(Time.realtimeSinceStartup - _clockAnchorTime);
                sec = Mathf.Max(0, _clockAnchorRemaining - elapsed);
            }
            if (sec != _lastDisplayedClockSec)
            {
                RefreshClockDisplay(sec);
            }
        }

        private void RefreshClockDisplay(int totalSeconds)
        {
            _lastDisplayedClockSec = totalSeconds;
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            if (_clockLabel != null) _clockLabel.text = $"{mins:00}:{secs:00}";
            _clockPill?.EnableInClassList("gt-clock-pill--low", totalSeconds < 300);
        }

        private void RefreshModals()
        {
            if (_modalsController == null || _currentState == null) return;
            bool isDedicatedGM = IsDedicatedGM(_currentRoom);
            bool isHost = IsHost(_currentRoom);
            string gmMode = _currentRoom?.GmMode ?? "player";
            string effectivePid = ResolveEffectivePlayerId(_currentRoom, _currentState, isDedicatedGM);
            bool isMyTurn = !isDedicatedGM && !string.IsNullOrEmpty(effectivePid) && effectivePid == _currentState.ActivePlayerId;

            _modalsController.Render(
                _currentState,
                isHost,
                isDedicatedGM,
                gmMode,
                _currentRoom != null,
                _currentRoom?.RoomCode,
                _currentRoom?.HostPlayerId,
                effectivePid,
                isMyTurn,
                _latestChallengeAnswer);
        }

        private void DispatchCommand(GameCommand cmd)
        {
            if (cmd == null || _transport == null) return;
            _transport.DispatchCommand(cmd);
        }

        private void HandleChatSend(string text, string kind, string challengeLabel)
        {
            if (_transport == null || string.IsNullOrWhiteSpace(text)) return;
            bool isDedicatedGM = IsDedicatedGM(_currentRoom);
            string pid = ResolveEffectivePlayerId(_currentRoom, _currentState, isDedicatedGM) ?? _transport.LocalPlayerId ?? "local";
            PlayerState senderP = _currentState?.Players != null && _currentState.Players.TryGetValue(pid, out PlayerState found) ? found : null;

            var msg = new RuntimeChatMessage
            {
                Id = Guid.NewGuid().ToString("N"),
                RoomCode = _currentRoom?.RoomCode ?? "SOLO",
                SenderId = pid,
                SenderName = senderP != null ? StripBot(senderP.Name) : (isDedicatedGM ? "GM" : "Adventurer"),
                SenderColor = senderP?.Color ?? "#C8923A",
                IsGM = isDedicatedGM,
                Text = text,
                Kind = kind ?? "chat",
                ChallengeLabel = challengeLabel,
                Timestamp = DateTime.Now.ToString("HH:mm")
            };
            _transport.SendChat(msg);
        }

        private async void HandleVoteRejoin(string requestId, bool approve)
        {
            if (_transport == null) return;
            try
            {
                string voterId = _transport.LocalPlayerId ?? ResolveEffectivePlayerId(_currentRoom, _currentState, IsDedicatedGM(_currentRoom)) ?? string.Empty;
                await _transport.VoteRejoin(requestId, voterId, approve);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameHudController] VoteRejoin failed: {ex.Message}");
            }
        }

        private string ResolveSelectedTargetId()
        {
            if (_targetDropdown == null || _targetDropdown.index <= 0 || _targetDropdown.index >= _targetPlayerIds.Count)
                return null;
            return _targetPlayerIds[_targetDropdown.index];
        }

        private bool IsDedicatedGM(RoomMetadata room)
        {
            if (room == null || _transport == null) return false;
            return string.Equals(room.GmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(room.GmPlayerId, _transport.LocalPlayerId, StringComparison.Ordinal);
        }

        private bool IsHost(RoomMetadata room)
        {
            if (room == null) return true;
            if (_transport != null && _transport.IsHost) return true;
            return _transport != null && string.Equals(room.HostPlayerId, _transport.LocalPlayerId, StringComparison.Ordinal);
        }

        private string ResolveEffectivePlayerId(RoomMetadata room, GameState state, bool isDedicatedGM)
        {
            if (isDedicatedGM || state?.Players == null) return null;
            if (_isPassAndPlay)
            {
                if (state.SanggaWindow != null &&
                    !string.IsNullOrEmpty(state.SanggaWindow.TargetPlayerId) &&
                    state.Players.TryGetValue(state.SanggaWindow.TargetPlayerId, out PlayerState sTarget) &&
                    sTarget.IsBot != true)
                {
                    return sTarget.Id;
                }
                if (state.Players.TryGetValue(state.ActivePlayerId, out PlayerState active) && active.IsBot != true)
                {
                    return state.ActivePlayerId;
                }
                return null;
            }

            string localId = _transport?.LocalPlayerId;
            if (!string.IsNullOrEmpty(localId))
            {
                if (state.Players.ContainsKey(localId)) return localId;
                foreach (PlayerState p in state.Players.Values)
                {
                    if (string.Equals(p.ControlledByUserId, localId, StringComparison.Ordinal)) return p.Id;
                }
            }

            if (room == null)
            {
                foreach (PlayerState p in state.Players.Values)
                {
                    if (p.IsBot != true) return p.Id;
                }
            }
            return null;
        }

        private static string FormatPhase(GamePhase phase)
        {
            return phase switch
            {
                GamePhase.CARD_WINDOW => "CARD WINDOW",
                GamePhase.ROLLING => "MOVEMENT",
                GamePhase.TURN_START => "MOVEMENT",
                _ => phase.ToString().Replace("_", " ")
            };
        }

        private static string StripBot(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Waiting";
            return name.Replace("(Bot)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        }
    }
}
