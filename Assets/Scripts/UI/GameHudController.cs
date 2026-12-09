using System;
using System.Collections.Generic;
using Athanasia.Cards;
using Athanasia.Core.Models;
using Athanasia.Networking;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.UI
{
    /// <summary>
    /// Landscape parchment HUD controller for ATHANASIA:
    /// - Top bar (30-min clock, realm & turn, GamePhase pill, CW/CCW direction, Pause/GM/Chat/Chronicle toggles)
    /// - Left/Right collapsible rails (Player Status cards with OpponentCardFan + Anino Haunt target, Chronicle log)
    /// - Bottom contextual action bar beside HandArcLayout and SumpaPeekCard
    /// - Huli/Haunt target selector modal, Pass-and-Play privacy curtain, and Game Over overlay.
    /// </summary>
    public class GameHudController : MonoBehaviour
    {
        [Header("Theme & Sibling Views")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private HandArcLayout handArcLayout;
        [SerializeField] private SumpaPeekCard sumpaPeekCard;
        [SerializeField] private GMDashboardView gmDashboardView;
        [SerializeField] private FloatingChatView floatingChatView;
        [SerializeField] private RejoinVoteDialogView rejoinVoteDialogView;

        private IRoomTransport _transport;
        private RoomMetadata _room;
        private GameState _state;
        private string _localPlayerId;
        private bool _passAndPlayMode;
        private string _revealedPassPlayPlayerId;
        private bool _isBuilt;

        private bool _leftRailOpen = true;
        private bool _chronicleOpen;

        // Top Bar
        private RectTransform _rootRect;
        private TMP_Text _clockText;
        private TMP_Text _turnRealmText;
        private TMP_Text _phasePillText;
        private TMP_Text _directionText;
        private Button _playersToggleBtn;
        private Button _pauseBtn;
        private TMP_Text _pauseBtnLabel;
        private Button _gmToggleBtn;
        private Button _chatToggleBtn;
        private Button _chronicleToggleBtn;

        // Left Rail (Players)
        private GameObject _leftRailRoot;
        private RectTransform _playerListContent;
        private readonly Dictionary<string, PlayerRowRefs> _playerRows = new Dictionary<string, PlayerRowRefs>();

        // Right Rail (Chronicle)
        private GameObject _rightRailRoot;
        private RectTransform _chronicleContent;
        private readonly List<GameObject> _chronicleItems = new List<GameObject>();
        private int _lastChronicleCount = -1;

        // Bottom Action Bar
        private GameObject _bottomBarRoot;
        private Button _rollDieBtn;
        private Button _retryGateBtn;
        private Button _consumeSkipBtn;
        private Button _useHuliBtn;
        private Button _useHauntBtn;
        private Button _endTurnBtn;

        // Target Selector Modal (Huli / Haunt)
        private GameObject _targetModalRoot;
        private TMP_Text _targetModalTitle;
        private TMP_Text _targetModalSubtitle;
        private RectTransform _targetListContent;
        private readonly List<GameObject> _targetButtons = new List<GameObject>();
        private bool _targetModalIsHuli;

        // Pass-and-Play Privacy Curtain
        private GameObject _privacyCurtainRoot;
        private TMP_Text _privacyCurtainTitle;
        private Button _privacyRevealBtn;

        // Game Over Overlay
        private GameObject _gameOverRoot;
        private TMP_Text _gameOverHeadline;
        private TMP_Text _gameOverWinnerText;
        private TMP_Text _gameOverReasonText;
        private Button _playAgainBtn;
        private Button _returnToHubBtn;

        public event Action<GameCommand> OnCommandRequested;
        public event Action OnPlayAgainRequested;
        public event Action OnReturnToHubRequested;

        private sealed class PlayerRowRefs
        {
            public GameObject Root;
            public Image Background;
            public Image SeatSwatch;
            public TMP_Text NameText;
            public TMP_Text DetailText;
            public OpponentCardFan CardFan;
            public Button HauntBtn;
        }

        private void Awake()
        {
            EnsureBuilt(theme);
        }

        private void OnDestroy()
        {
            if (_transport != null)
            {
                _transport.OnRoomUpdated -= HandleRoomUpdated;
            }
            if (handArcLayout != null)
            {
                handArcLayout.OnPlayCardRequested -= HandleHandPlayCardRequested;
            }
        }

        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_isBuilt)
            {
                return;
            }

            _rootRect = GetComponent<RectTransform>();
            if (_rootRect == null)
            {
                _rootRect = gameObject.AddComponent<RectTransform>();
            }
            StretchFull(_rootRect);

            if (handArcLayout == null) handArcLayout = GetComponentInChildren<HandArcLayout>(true);
            if (sumpaPeekCard == null) sumpaPeekCard = GetComponentInChildren<SumpaPeekCard>(true);
            if (gmDashboardView == null) gmDashboardView = GetComponentInChildren<GMDashboardView>(true);
            if (floatingChatView == null) floatingChatView = GetComponentInChildren<FloatingChatView>(true);
            if (rejoinVoteDialogView == null) rejoinVoteDialogView = GetComponentInChildren<RejoinVoteDialogView>(true);

            if (gmDashboardView != null) gmDashboardView.EnsureBuilt(theme);
            if (floatingChatView != null) floatingChatView.EnsureBuilt(theme);
            if (rejoinVoteDialogView != null) rejoinVoteDialogView.EnsureBuilt(theme);
            if (sumpaPeekCard != null) sumpaPeekCard.EnsureBuilt(theme);
            if (handArcLayout != null)
            {
                handArcLayout.OnPlayCardRequested -= HandleHandPlayCardRequested;
                handArcLayout.OnPlayCardRequested += HandleHandPlayCardRequested;
            }

            BuildTopBar();
            BuildLeftPlayerRail();
            BuildRightChronicleRail();
            BuildBottomActionBar();
            BuildTargetSelectorModal();
            BuildPrivacyCurtain();
            BuildGameOverOverlay();

            _isBuilt = true;
        }

        public void BindTransport(IRoomTransport transport, bool passAndPlayMode = false)
        {
            if (_transport != null)
            {
                _transport.OnRoomUpdated -= HandleRoomUpdated;
            }

            _transport = transport;
            _passAndPlayMode = passAndPlayMode;
            _revealedPassPlayPlayerId = null;

            if (gmDashboardView != null) gmDashboardView.BindTransport(transport);
            if (floatingChatView != null) floatingChatView.BindTransport(transport);
            if (rejoinVoteDialogView != null) rejoinVoteDialogView.BindTransport(transport);

            if (_transport != null)
            {
                _transport.OnRoomUpdated += HandleRoomUpdated;
                if (_transport.CurrentRoom != null)
                {
                    HandleRoomUpdated(_transport.CurrentRoom);
                }
            }
        }

        public void SetPassAndPlayMode(bool enabled)
        {
            _passAndPlayMode = enabled;
            if (!enabled)
            {
                _revealedPassPlayPlayerId = null;
            }
            RefreshPrivacyCurtain();
        }

        public void RenderState(RoomMetadata room, GameState state, string localPlayerId)
        {
            EnsureBuilt(theme);
            _room = room;
            _state = state;
            _localPlayerId = localPlayerId;

            if (gmDashboardView != null) gmDashboardView.RenderState(room, state, localPlayerId);
            if (rejoinVoteDialogView != null) rejoinVoteDialogView.SetRoom(room, localPlayerId);

            if (_state == null)
            {
                return;
            }

            RefreshTopBar();
            RefreshPlayerRail();
            RefreshChronicleRail();
            RefreshBottomActionBar();
            RefreshCardsAndSumpa();
            RefreshPrivacyCurtain();
            RefreshGameOverOverlay();
        }

        private void HandleRoomUpdated(RoomMetadata room)
        {
            string localId = _transport != null ? _transport.LocalPlayerId : _localPlayerId;
            if (_passAndPlayMode && room?.GameState != null)
            {
                string activeId = room.GameState.ActivePlayerId;
                if (!string.IsNullOrEmpty(activeId) &&
                    room.GameState.Players.TryGetValue(activeId, out PlayerState ap) &&
                    !(ap.IsBot ?? false))
                {
                    localId = activeId;
                }
            }

            RenderState(room, room?.GameState, localId);
        }

        private void HandleHandPlayCardRequested(BiyayaCardId cardId, string targetPlayerId)
        {
            string pid = ResolveLocalHumanPlayer()?.Id ?? _localPlayerId;
            if (string.IsNullOrEmpty(pid))
            {
                return;
            }

            if (_state != null && _state.SanggaWindow != null && cardId == BiyayaCardId.SANGGA)
            {
                Dispatch(new GameCommand
                {
                    Type = GameCommandType.PLAY_SANGGA,
                    PlayerId = pid
                });
                return;
            }

            Dispatch(new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                PlayerId = pid,
                CardId = cardId,
                TargetPlayerId = targetPlayerId
            });
        }

        private PlayerState ResolveLocalHumanPlayer()
        {
            if (_state == null || _state.Players == null)
            {
                return null;
            }

            if (_passAndPlayMode && !string.IsNullOrEmpty(_state.ActivePlayerId) &&
                _state.Players.TryGetValue(_state.ActivePlayerId, out PlayerState active) &&
                !(active.IsBot ?? false))
            {
                return active;
            }

            if (!string.IsNullOrEmpty(_localPlayerId) && _state.Players.TryGetValue(_localPlayerId, out PlayerState direct))
            {
                return direct;
            }

            if (!string.IsNullOrEmpty(_localPlayerId))
            {
                foreach (PlayerState p in _state.Players.Values)
                {
                    if (p != null && p.ControlledByUserId == _localPlayerId)
                    {
                        return p;
                    }
                }
            }

            return null;
        }

        private bool IsDedicatedGm()
        {
            return _room != null &&
                   string.Equals(_room.GmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase) &&
                   !string.IsNullOrEmpty(_localPlayerId) &&
                   _room.GmPlayerId == _localPlayerId;
        }

        private void RefreshTopBar()
        {
            int rem = _state.Clock != null ? Mathf.Max(0, _state.Clock.RemainingSeconds) : 0;
            int mins = rem / 60;
            int secs = rem % 60;
            _clockText.text = $"{mins:00}:{secs:00}";
            Color normalClock = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color lowClock = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);
            _clockText.color = rem < 300 ? lowClock : normalClock;

            _state.Players.TryGetValue(_state.ActivePlayerId ?? string.Empty, out PlayerState active);
            string activeName = active != null ? active.Name : "Waiting";
            string realmName = "Talvaris";
            if (active != null && _state.Board?.Spaces != null &&
                active.Position >= 0 && active.Position < _state.Board.Spaces.Count)
            {
                string spaceRealm = _state.Board.Spaces[active.Position].RealmName;
                if (!string.IsNullOrWhiteSpace(spaceRealm))
                {
                    realmName = spaceRealm;
                }
            }

            _turnRealmText.text = $"R{_state.RoundNumber}  â€¢  {activeName}  â€¢  {realmName}";
            _phasePillText.text = _state.Phase.ToString().Replace("_", " ");

            bool reversed = _state.TurnDirection < 0;
            _directionText.text = reversed ? "CCW" : "CW";
            Color cwColor = theme != null ? theme.Talvaris : new Color32(0x3E, 0x6B, 0x24, 0xFF);
            Color ccwColor = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);
            _directionText.color = reversed ? ccwColor : cwColor;

            bool isPaused = _state.Phase == GamePhase.PAUSED ||
                            string.Equals(_state.Status, "paused", StringComparison.OrdinalIgnoreCase);
            _pauseBtnLabel.text = isPaused ? "Resume" : "Pause";
        }

        private void RefreshPlayerRail()
        {
            if (_playerListContent == null || _state.SeatOrder == null)
            {
                return;
            }

            PlayerState localHuman = ResolveLocalHumanPlayer();
            bool localCanHaunt = localHuman != null &&
                                 localHuman.Role == PlayerRole.anino &&
                                 localHuman.HauntUses > 0 &&
                                 !(localHuman.IsEliminated ?? false) &&
                                 localHuman.Id == _state.ActivePlayerId &&
                                 _state.Phase != GamePhase.GAME_OVER &&
                                 _state.Phase != GamePhase.PAUSED;

            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            foreach (string pid in _state.SeatOrder)
            {
                if (!_state.Players.TryGetValue(pid, out PlayerState p) || p == null)
                {
                    continue;
                }

                if (!_playerRows.TryGetValue(pid, out PlayerRowRefs row))
                {
                    row = CreatePlayerRow(pid);
                    _playerRows[pid] = row;
                }

                bool isActive = pid == _state.ActivePlayerId;
                bool isLocal = localHuman != null && localHuman.Id == pid;
                row.Background.color = isActive
                    ? new Color(antiqueGold.r, antiqueGold.g, antiqueGold.b, 0.35f)
                    : new Color(parchmentBase.r, parchmentBase.g, parchmentBase.b, 0.55f);

                row.SeatSwatch.color = AthanasiaThemeSO.ParseHex(p.Color, antiqueGold);

                string badges = string.Empty;
                if (isLocal) badges += " (You)";
                if (p.IsBot ?? false) badges += " [BOT]";
                if (isActive) badges += " â€¢ TURN";
                if (p.IsEliminated ?? false) badges += " â€¢ ELIM";
                row.NameText.text = $"{p.Name}{badges}";
                row.NameText.color = inkSepia;

                string realm = "Talvaris";
                if (_state.Board?.Spaces != null && p.Position >= 0 && p.Position < _state.Board.Spaces.Count)
                {
                    realm = _state.Board.Spaces[p.Position].RealmName ?? realm;
                }

                string skipTxt = p.SkipCounter > 0 ? $"  â€¢  Skip: {p.SkipCounter}" : string.Empty;
                string huliTxt = p.HasHuli && !p.HuliUsed ? "HULI" : "Spent";
                row.DetailText.text = $"Sp {p.Position} ({realm})  â€¢  {huliTxt}{skipTxt}";
                row.DetailText.color = inkSepia;

                if (row.CardFan != null)
                {
                    row.CardFan.SetPlayerId(pid);
                    row.CardFan.SetCardCount(p.BiyayaHand != null ? p.BiyayaHand.Count : 0);
                }

                bool showHauntTarget = localCanHaunt && !isLocal && !(p.IsEliminated ?? false);
                row.HauntBtn.gameObject.SetActive(showHauntTarget);
                if (showHauntTarget)
                {
                    string targetPid = pid;
                    row.HauntBtn.onClick.RemoveAllListeners();
                    row.HauntBtn.onClick.AddListener(() =>
                        Dispatch(new GameCommand
                        {
                            Type = GameCommandType.USE_HAUNT,
                            PlayerId = localHuman.Id,
                            TargetPlayerId = targetPid
                        }));
                }
            }

            // Ensure light backdrop contrast
            _ = parchmentLight;
        }

        private void RefreshChronicleRail()
        {
            if (_chronicleContent == null || _state.ActionLog == null)
            {
                return;
            }

            if (_state.ActionLog.Count == _lastChronicleCount)
            {
                return;
            }
            _lastChronicleCount = _state.ActionLog.Count;

            for (int i = 0; i < _chronicleItems.Count; i++)
            {
                if (_chronicleItems[i] != null)
                {
                    Destroy(_chronicleItems[i]);
                }
            }
            _chronicleItems.Clear();

            bool showSecret = IsDedicatedGm();
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);

            int start = Mathf.Max(0, _state.ActionLog.Count - 45);
            for (int i = _state.ActionLog.Count - 1; i >= start; i--)
            {
                GameLogEntry entry = _state.ActionLog[i];
                if (entry == null || ((entry.IsSecret ?? false) && !showSecret))
                {
                    continue;
                }

                string line = $"<color=#6B5232>[{entry.Timestamp}]</color> <b>{entry.Category.ToString().ToUpperInvariant()}</b>: {entry.Text}";
                TMP_Text txt = CreateText($"Log_{i}", _chronicleContent, line, 12.5f, inkSepia, TextAlignmentOptions.Left);
                txt.textWrappingMode = TextWrappingModes.Normal;
                _chronicleItems.Add(txt.gameObject);
            }

            _ = parchmentDark;
        }

        private void RefreshBottomActionBar()
        {
            PlayerState localHuman = ResolveLocalHumanPlayer();
            bool isMyTurn = localHuman != null &&
                            localHuman.Id == _state.ActivePlayerId &&
                            !(localHuman.IsBot ?? false) &&
                            _state.Phase != GamePhase.PAUSED &&
                            _state.Phase != GamePhase.GAME_OVER;

            bool hasSkip = isMyTurn && localHuman.SkipCounter > 0 &&
                           (_state.Phase == GamePhase.TURN_START || _state.Phase == GamePhase.ROLLING);

            bool canRoll = isMyTurn && !hasSkip &&
                           (_state.Phase == GamePhase.SETUP ||
                            _state.Phase == GamePhase.TURN_START ||
                            _state.Phase == GamePhase.ROLLING);

            bool standingBeforeLockedGate = false;
            if (isMyTurn && _state.Board?.Spaces != null &&
                localHuman.Position + 1 >= 0 && localHuman.Position + 1 < _state.Board.Spaces.Count)
            {
                BoardSpace next = _state.Board.Spaces[localHuman.Position + 1];
                if (next.Kind == SpaceKind.guardian_gate &&
                    !string.IsNullOrEmpty(next.GateId) &&
                    _state.GateUnlockedState != null &&
                    _state.GateUnlockedState.TryGetValue(next.GateId, out bool unlocked) &&
                    !unlocked)
                {
                    standingBeforeLockedGate = true;
                }
            }

            bool canRetryGate = isMyTurn && !hasSkip && standingBeforeLockedGate &&
                                (_state.Phase == GamePhase.TURN_START ||
                                 _state.Phase == GamePhase.ROLLING ||
                                 _state.Phase == GamePhase.GATE_ATTEMPT);

            bool canEndTurn = isMyTurn && _state.Phase == GamePhase.CARD_WINDOW;

            bool firstGateUnlocked = true;
            if (_state.HostOptions != null && _state.HostOptions.LockHuliUntilFirstGate && _state.GateUnlockedState != null)
            {
                firstGateUnlocked = false;
                foreach (bool unlocked in _state.GateUnlockedState.Values)
                {
                    if (unlocked)
                    {
                        firstGateUnlocked = true;
                        break;
                    }
                }
            }

            bool canUseHuli = isMyTurn &&
                              localHuman.HasHuli &&
                              !localHuman.HuliUsed &&
                              !(localHuman.IsEliminated ?? false) &&
                              firstGateUnlocked;

            bool canUseHaunt = isMyTurn &&
                               localHuman.Role == PlayerRole.anino &&
                               localHuman.HauntUses > 0 &&
                               !(localHuman.IsEliminated ?? false);

            _rollDieBtn.gameObject.SetActive(canRoll);
            _retryGateBtn.gameObject.SetActive(canRetryGate);
            _consumeSkipBtn.gameObject.SetActive(hasSkip);
            _useHuliBtn.gameObject.SetActive(canUseHuli);
            _useHauntBtn.gameObject.SetActive(canUseHaunt);
            _endTurnBtn.gameObject.SetActive(canEndTurn);
        }

        private void RefreshCardsAndSumpa()
        {
            PlayerState localHuman = ResolveLocalHumanPlayer();
            if (localHuman == null)
            {
                return;
            }

            if (sumpaPeekCard != null)
            {
                sumpaPeekCard.SetIdentity(localHuman.Role, localHuman.Sumpa, theme);
            }

            if (handArcLayout != null)
            {
                int limit = _state.HostOptions != null ? _state.HostOptions.CardsPerTurnLimit : 1;
                bool isMyTurn = localHuman.Id == _state.ActivePlayerId && !(localHuman.IsBot ?? false);
                bool canPlay = isMyTurn &&
                               _state.Phase == GamePhase.CARD_WINDOW &&
                               localHuman.CardsPlayedThisTurn < limit;
                bool sanggaActive = _state.SanggaWindow != null;
                bool isSanggaTarget = sanggaActive && _state.SanggaWindow.TargetPlayerId == localHuman.Id;

                handArcLayout.SyncHand(localHuman.BiyayaHand, canPlay, sanggaActive, isSanggaTarget);
            }
        }

        private void RefreshPrivacyCurtain()
        {
            if (_privacyCurtainRoot == null)
            {
                return;
            }

            if (!_passAndPlayMode || _state == null || _state.Phase == GamePhase.GAME_OVER)
            {
                _privacyCurtainRoot.SetActive(false);
                return;
            }

            PlayerState active = null;
            if (!string.IsNullOrEmpty(_state.ActivePlayerId))
            {
                _state.Players.TryGetValue(_state.ActivePlayerId, out active);
            }

            bool needsCurtain = active != null &&
                                !(active.IsBot ?? false) &&
                                _revealedPassPlayPlayerId != active.Id;

            if (needsCurtain)
            {
                _privacyCurtainTitle.text = $"Pass device to {active.Name}";
                _privacyCurtainRoot.SetActive(true);
            }
            else
            {
                _privacyCurtainRoot.SetActive(false);
            }
        }

        private void RefreshGameOverOverlay()
        {
            if (_gameOverRoot == null)
            {
                return;
            }

            if (_state == null || _state.Phase != GamePhase.GAME_OVER || _state.Winner == null)
            {
                _gameOverRoot.SetActive(false);
                return;
            }

            PlayerState localHuman = ResolveLocalHumanPlayer();
            bool localVictory = localHuman != null && localHuman.Role == _state.Winner.Role;

            _gameOverHeadline.text = localHuman != null
                ? (localVictory ? "VICTORY" : "DEFEAT")
                : "MATCH COMPLETE";
            _gameOverWinnerText.text = $"{_state.Winner.PlayerName} ({_state.Winner.Role.ToString().ToUpperInvariant()})";
            _gameOverReasonText.text = !string.IsNullOrWhiteSpace(_state.Winner.Description)
                ? _state.Winner.Description
                : $"Reason: {_state.Winner.Reason}";

            _gameOverRoot.SetActive(true);
        }

        private void OpenTargetModal(bool isHuli)
        {
            PlayerState localHuman = ResolveLocalHumanPlayer();
            if (_state == null || localHuman == null)
            {
                return;
            }

            _targetModalIsHuli = isHuli;
            _targetModalTitle.text = isHuli ? "Use HULI â€” Accuse Anino" : "Use HAUNT â€” Curse an Explorer";
            _targetModalSubtitle.text = isHuli
                ? "Select the player you accuse of being the Anino. A wrong accusation eliminates your Huli token."
                : "Select a target player to afflict with Anino Haunt.";

            for (int i = 0; i < _targetButtons.Count; i++)
            {
                if (_targetButtons[i] != null) Destroy(_targetButtons[i]);
            }
            _targetButtons.Clear();

            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            foreach (string pid in _state.SeatOrder)
            {
                if (pid == localHuman.Id || !_state.Players.TryGetValue(pid, out PlayerState target) || target == null)
                {
                    continue;
                }
                if (target.IsEliminated ?? false)
                {
                    continue;
                }

                string capturedPid = pid;
                Button btn = CreateButton($"Target_{pid}", _targetListContent, $"{target.Name}  (Space {target.Position})", parchmentBase, inkSepia, 14f);
                btn.gameObject.AddComponent<LayoutElement>().minHeight = 46f;
                btn.onClick.AddListener(() =>
                {
                    _targetModalRoot.SetActive(false);
                    Dispatch(new GameCommand
                    {
                        Type = _targetModalIsHuli ? GameCommandType.USE_HULI : GameCommandType.USE_HAUNT,
                        PlayerId = localHuman.Id,
                        AccusedPlayerId = _targetModalIsHuli ? capturedPid : null,
                        TargetPlayerId = _targetModalIsHuli ? null : capturedPid
                    });
                });
                _targetButtons.Add(btn.gameObject);
            }

            _targetModalRoot.SetActive(true);
        }

        private void Dispatch(GameCommand command)
        {
            if (command == null)
            {
                return;
            }

            OnCommandRequested?.Invoke(command);
            _transport?.DispatchCommand(command);
        }

        #region UI Builders

        private void BuildTopBar()
        {
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            GameObject topBar = CreatePanel("TopBar", _rootRect, backdropDark);
            RectTransform rt = topBar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 60f);
            AddOutline(topBar, parchmentDark, 1.5f);

            HorizontalLayoutGroup layout = topBar.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 8, 8);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;

            _playersToggleBtn = CreateButton("PlayersBtn", topBar.transform, "Players", parchmentDark, parchmentLight, 13f);
            _playersToggleBtn.gameObject.AddComponent<LayoutElement>().minWidth = 86f;
            _playersToggleBtn.onClick.AddListener(() =>
            {
                _leftRailOpen = !_leftRailOpen;
                _leftRailRoot.SetActive(_leftRailOpen);
            });

            _turnRealmText = CreateText("TurnRealmText", topBar.transform, "R1  â€¢  Waiting  â€¢  Talvaris", 15f, parchmentLight, TextAlignmentOptions.Left);
            _turnRealmText.fontStyle = FontStyles.Bold;
            _turnRealmText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            GameObject phasePill = CreatePanel("PhasePill", topBar.transform, new Color(antiqueGold.r, antiqueGold.g, antiqueGold.b, 0.2f));
            AddOutline(phasePill, antiqueGold, 1f);
            phasePill.AddComponent<LayoutElement>().minWidth = 148f;
            _phasePillText = CreateText("PhaseText", phasePill.transform, "TURN START", 12.5f, antiqueGold, TextAlignmentOptions.Center);
            _phasePillText.fontStyle = FontStyles.Bold;
            StretchFull(_phasePillText.GetComponent<RectTransform>());

            GameObject dirPill = CreatePanel("DirectionPill", topBar.transform, new Color(parchmentDark.r, parchmentDark.g, parchmentDark.b, 0.25f));
            dirPill.AddComponent<LayoutElement>().minWidth = 60f;
            _directionText = CreateText("DirectionText", dirPill.transform, "CW", 13f, parchmentLight, TextAlignmentOptions.Center);
            _directionText.fontStyle = FontStyles.Bold;
            StretchFull(_directionText.GetComponent<RectTransform>());

            GameObject clockPill = CreatePanel("ClockPill", topBar.transform, new Color(0f, 0f, 0f, 0.35f));
            AddOutline(clockPill, parchmentDark, 1f);
            clockPill.AddComponent<LayoutElement>().minWidth = 84f;
            _clockText = CreateText("ClockText", clockPill.transform, "30:00", 16f, parchmentLight, TextAlignmentOptions.Center);
            _clockText.fontStyle = FontStyles.Bold;
            StretchFull(_clockText.GetComponent<RectTransform>());

            _pauseBtn = CreateButton("PauseBtn", topBar.transform, "Pause", antiqueGold, inkSepia, 13f);
            _pauseBtnLabel = _pauseBtn.GetComponentInChildren<TMP_Text>();
            _pauseBtn.gameObject.AddComponent<LayoutElement>().minWidth = 82f;
            _pauseBtn.onClick.AddListener(() =>
            {
                bool isPaused = _state != null && (_state.Phase == GamePhase.PAUSED || string.Equals(_state.Status, "paused", StringComparison.OrdinalIgnoreCase));
                Dispatch(new GameCommand { Type = isPaused ? GameCommandType.RESUME_GAME : GameCommandType.PAUSE_GAME });
            });

            _gmToggleBtn = CreateButton("GmBtn", topBar.transform, "GM", parchmentDark, parchmentLight, 13f);
            _gmToggleBtn.gameObject.AddComponent<LayoutElement>().minWidth = 64f;
            _gmToggleBtn.onClick.AddListener(() =>
            {
                if (gmDashboardView != null) gmDashboardView.ToggleOpen();
            });

            _chatToggleBtn = CreateButton("ChatBtn", topBar.transform, "Chat", parchmentDark, parchmentLight, 13f);
            _chatToggleBtn.gameObject.AddComponent<LayoutElement>().minWidth = 72f;
            _chatToggleBtn.onClick.AddListener(() =>
            {
                if (floatingChatView != null) floatingChatView.ToggleOpen();
            });

            _chronicleToggleBtn = CreateButton("ChronicleBtn", topBar.transform, "Chronicle", parchmentDark, parchmentLight, 13f);
            _chronicleToggleBtn.gameObject.AddComponent<LayoutElement>().minWidth = 96f;
            _chronicleToggleBtn.onClick.AddListener(() =>
            {
                _chronicleOpen = !_chronicleOpen;
                _rightRailRoot.SetActive(_chronicleOpen);
            });
        }

        private void BuildLeftPlayerRail()
        {
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);

            _leftRailRoot = CreatePanel("LeftPlayerRail", _rootRect, new Color(parchmentLight.r, parchmentLight.g, parchmentLight.b, 0.94f));
            RectTransform rt = _leftRailRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(10f, -2f);
            rt.sizeDelta = new Vector2(288f, -152f);
            AddOutline(_leftRailRoot, parchmentDark, 1.5f);

            VerticalLayoutGroup vLayout = _leftRailRoot.AddComponent<VerticalLayoutGroup>();
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;

            GameObject header = CreatePanel("Header", _leftRailRoot.transform, backdropDark);
            header.AddComponent<LayoutElement>().minHeight = 36f;
            TMP_Text hdrText = CreateText("Title", header.transform, "Explorers", 14f, parchmentLight, TextAlignmentOptions.Center);
            hdrText.fontStyle = FontStyles.Bold;
            StretchFull(hdrText.GetComponent<RectTransform>());

            GameObject scrollGo = new GameObject("Scroll", typeof(RectTransform));
            scrollGo.transform.SetParent(_leftRailRoot.transform, false);
            scrollGo.AddComponent<LayoutElement>().flexibleHeight = 1f;
            ScrollRect scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;

            GameObject vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            vp.transform.SetParent(scrollGo.transform, false);
            RectTransform vpRect = vp.GetComponent<RectTransform>();
            StretchFull(vpRect);

            GameObject content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(vp.transform, false);
            _playerListContent = content.GetComponent<RectTransform>();
            _playerListContent.anchorMin = new Vector2(0f, 1f);
            _playerListContent.anchorMax = new Vector2(1f, 1f);
            _playerListContent.pivot = new Vector2(0.5f, 1f);

            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(8, 8, 8, 8);
            contentLayout.spacing = 8f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = vpRect;
            scroll.content = _playerListContent;
        }

        private PlayerRowRefs CreatePlayerRow(string pid)
        {
            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color dangerRed = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);

            GameObject row = CreatePanel($"Player_{pid}", _playerListContent, parchmentBase);
            AddOutline(row, new Color(parchmentDark.r, parchmentDark.g, parchmentDark.b, 0.5f), 1f);

            VerticalLayoutGroup rowLayout = row.AddComponent<VerticalLayoutGroup>();
            rowLayout.padding = new RectOffset(8, 8, 8, 8);
            rowLayout.spacing = 4f;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;

            GameObject top = new GameObject("Top", typeof(RectTransform));
            top.transform.SetParent(row.transform, false);
            HorizontalLayoutGroup topLayout = top.AddComponent<HorizontalLayoutGroup>();
            topLayout.spacing = 8f;
            topLayout.childAlignment = TextAnchor.MiddleLeft;
            topLayout.childControlWidth = true;
            topLayout.childControlHeight = true;
            topLayout.childForceExpandWidth = false;

            GameObject swatch = CreatePanel("Swatch", top.transform, Color.white);
            LayoutElement swatchLe = swatch.AddComponent<LayoutElement>();
            swatchLe.minWidth = 14f;
            swatchLe.minHeight = 14f;
            swatchLe.preferredWidth = 14f;
            swatchLe.preferredHeight = 14f;

            TMP_Text nameTxt = CreateText("Name", top.transform, pid, 13.5f, inkSepia, TextAlignmentOptions.Left);
            nameTxt.fontStyle = FontStyles.Bold;
            nameTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            TMP_Text detailTxt = CreateText("Detail", row.transform, "Sp 0", 12f, inkSepia, TextAlignmentOptions.Left);

            GameObject fanGo = new GameObject("OpponentFan", typeof(RectTransform));
            fanGo.transform.SetParent(row.transform, false);
            fanGo.AddComponent<LayoutElement>().minHeight = 42f;
            OpponentCardFan fan = fanGo.AddComponent<OpponentCardFan>();
            fan.EnsureBuilt(theme);

            Button hauntBtn = CreateButton("HauntBtn", row.transform, "Haunt Target", dangerRed, parchmentLight, 12f);
            hauntBtn.gameObject.AddComponent<LayoutElement>().minHeight = 44f;
            hauntBtn.gameObject.SetActive(false);

            return new PlayerRowRefs
            {
                Root = row,
                Background = row.GetComponent<Image>(),
                SeatSwatch = swatch.GetComponent<Image>(),
                NameText = nameTxt,
                DetailText = detailTxt,
                CardFan = fan,
                HauntBtn = hauntBtn
            };
        }

        private void BuildRightChronicleRail()
        {
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);

            _rightRailRoot = CreatePanel("RightChronicleRail", _rootRect, new Color(parchmentLight.r, parchmentLight.g, parchmentLight.b, 0.94f));
            RectTransform rt = _rightRailRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-10f, -2f);
            rt.sizeDelta = new Vector2(310f, -152f);
            AddOutline(_rightRailRoot, parchmentDark, 1.5f);

            VerticalLayoutGroup vLayout = _rightRailRoot.AddComponent<VerticalLayoutGroup>();
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;

            GameObject header = CreatePanel("Header", _rightRailRoot.transform, backdropDark);
            header.AddComponent<LayoutElement>().minHeight = 36f;
            TMP_Text hdrText = CreateText("Title", header.transform, "Chronicle Log", 14f, parchmentLight, TextAlignmentOptions.Center);
            hdrText.fontStyle = FontStyles.Bold;
            StretchFull(hdrText.GetComponent<RectTransform>());

            GameObject scrollGo = new GameObject("Scroll", typeof(RectTransform));
            scrollGo.transform.SetParent(_rightRailRoot.transform, false);
            scrollGo.AddComponent<LayoutElement>().flexibleHeight = 1f;
            ScrollRect scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;

            GameObject vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            vp.transform.SetParent(scrollGo.transform, false);
            RectTransform vpRect = vp.GetComponent<RectTransform>();
            StretchFull(vpRect);

            GameObject content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(vp.transform, false);
            _chronicleContent = content.GetComponent<RectTransform>();
            _chronicleContent.anchorMin = new Vector2(0f, 1f);
            _chronicleContent.anchorMax = new Vector2(1f, 1f);
            _chronicleContent.pivot = new Vector2(0.5f, 1f);

            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(10, 10, 8, 8);
            contentLayout.spacing = 6f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = vpRect;
            scroll.content = _chronicleContent;

            _rightRailRoot.SetActive(false);
        }

        private void BuildBottomActionBar()
        {
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color dangerRed = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);
            Color green = theme != null ? theme.Talvaris : new Color32(0x3E, 0x6B, 0x24, 0xFF);

            _bottomBarRoot = CreatePanel("BottomActionBar", _rootRect, new Color(backdropDark.r, backdropDark.g, backdropDark.b, 0.92f));
            RectTransform rt = _bottomBarRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-16f, 16f);
            rt.sizeDelta = new Vector2(560f, 64f);
            AddOutline(_bottomBarRoot, antiqueGold, 1.5f);

            HorizontalLayoutGroup layout = _bottomBarRoot.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 8, 8);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;

            _rollDieBtn = CreateActionBtn("RollDieBtn", "Roll Die", antiqueGold, inkSepia, () =>
            {
                string pid = ResolveLocalHumanPlayer()?.Id ?? _localPlayerId;
                GameCommandType cmdType = _state != null && _state.Phase == GamePhase.SETUP
                    ? GameCommandType.SETUP_ROLL
                    : GameCommandType.ROLL_DIE;
                Dispatch(new GameCommand { Type = cmdType, PlayerId = pid });
            });

            _retryGateBtn = CreateActionBtn("RetryGateBtn", "Retry Gate", green, parchmentLight, () =>
            {
                string pid = ResolveLocalHumanPlayer()?.Id ?? _localPlayerId;
                Dispatch(new GameCommand { Type = GameCommandType.RETRY_GATE_AT_START, PlayerId = pid });
            });

            _consumeSkipBtn = CreateActionBtn("ConsumeSkipBtn", "Consume Skip", parchmentDark, parchmentLight, () =>
            {
                string pid = ResolveLocalHumanPlayer()?.Id ?? _localPlayerId;
                Dispatch(new GameCommand { Type = GameCommandType.SKIP_TURN_CONSUME, PlayerId = pid });
            });

            _useHuliBtn = CreateActionBtn("UseHuliBtn", "Use Huli", dangerRed, parchmentLight, () => OpenTargetModal(true));
            _useHauntBtn = CreateActionBtn("UseHauntBtn", "Use Haunt", dangerRed, parchmentLight, () => OpenTargetModal(false));

            _endTurnBtn = CreateActionBtn("EndTurnBtn", "End Turn", antiqueGold, inkSepia, () =>
            {
                string pid = ResolveLocalHumanPlayer()?.Id ?? _localPlayerId;
                Dispatch(new GameCommand { Type = GameCommandType.END_TURN, PlayerId = pid });
            });
        }

        private Button CreateActionBtn(string name, string label, Color bg, Color fg, Action onClick)
        {
            Button btn = CreateButton(name, _bottomBarRoot.transform, label, bg, fg, 14f);
            btn.gameObject.AddComponent<LayoutElement>().minHeight = 46f;
            btn.onClick.AddListener(() => onClick?.Invoke());
            btn.gameObject.SetActive(false);
            return btn;
        }

        private void BuildTargetSelectorModal()
        {
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            _targetModalRoot = CreatePanel("TargetSelectorModal", _rootRect, new Color(0f, 0f, 0f, 0.65f));
            StretchFull(_targetModalRoot.GetComponent<RectTransform>());

            GameObject card = CreatePanel("TargetCard", _targetModalRoot.transform, parchmentLight);
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(440f, 420f);
            AddOutline(card, parchmentDark, 2f);

            VerticalLayoutGroup layout = card.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 18, 18);
            layout.spacing = 10f;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;

            _targetModalTitle = CreateText("Title", card.transform, "Select Target", 20f, inkSepia, TextAlignmentOptions.Left);
            _targetModalTitle.fontStyle = FontStyles.Bold;
            _targetModalTitle.gameObject.AddComponent<LayoutElement>().minHeight = 28f;

            _targetModalSubtitle = CreateText("Subtitle", card.transform, "", 13f, parchmentDark, TextAlignmentOptions.Left);
            _targetModalSubtitle.textWrappingMode = TextWrappingModes.Normal;
            _targetModalSubtitle.gameObject.AddComponent<LayoutElement>().minHeight = 36f;

            GameObject listGo = new GameObject("List", typeof(RectTransform));
            listGo.transform.SetParent(card.transform, false);
            _targetListContent = listGo.GetComponent<RectTransform>();
            listGo.AddComponent<LayoutElement>().flexibleHeight = 1f;
            VerticalLayoutGroup listLayout = listGo.AddComponent<VerticalLayoutGroup>();
            listLayout.spacing = 8f;
            listLayout.childControlWidth = true;
            listLayout.childControlHeight = false;
            listLayout.childForceExpandWidth = true;

            Button cancelBtn = CreateButton("CancelTargetBtn", card.transform, "Cancel", parchmentDark, parchmentLight, 14f);
            cancelBtn.gameObject.AddComponent<LayoutElement>().minHeight = 46f;
            cancelBtn.onClick.AddListener(() => _targetModalRoot.SetActive(false));

            _targetModalRoot.SetActive(false);
        }

        private void BuildPrivacyCurtain()
        {
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            _privacyCurtainRoot = CreatePanel("PassAndPlayCurtain", _rootRect, new Color(backdropDark.r, backdropDark.g, backdropDark.b, 0.98f));
            StretchFull(_privacyCurtainRoot.GetComponent<RectTransform>());

            GameObject center = new GameObject("Center", typeof(RectTransform));
            center.transform.SetParent(_privacyCurtainRoot.transform, false);
            RectTransform rt = center.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(500f, 220f);

            VerticalLayoutGroup layout = center.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;

            _privacyCurtainTitle = CreateText("CurtainTitle", center.transform, "Pass device to Player", 28f, parchmentLight, TextAlignmentOptions.Center);
            _privacyCurtainTitle.fontStyle = FontStyles.Bold;
            _privacyCurtainTitle.gameObject.AddComponent<LayoutElement>().minHeight = 44f;

            TMP_Text hint = CreateText("CurtainHint", center.transform, "Secret Sumpa identity & Biyaya hand are hidden until you reveal.", 15f, antiqueGold, TextAlignmentOptions.Center);
            hint.gameObject.AddComponent<LayoutElement>().minHeight = 28f;

            _privacyRevealBtn = CreateButton("RevealTurnBtn", center.transform, "Reveal My Turn", antiqueGold, inkSepia, 18f);
            _privacyRevealBtn.gameObject.AddComponent<LayoutElement>().minHeight = 56f;
            _privacyRevealBtn.onClick.AddListener(() =>
            {
                if (_state != null)
                {
                    _revealedPassPlayPlayerId = _state.ActivePlayerId;
                }
                _privacyCurtainRoot.SetActive(false);
            });

            _privacyCurtainRoot.SetActive(false);
        }

        private void BuildGameOverOverlay()
        {
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            _gameOverRoot = CreatePanel("GameOverOverlay", _rootRect, new Color(0f, 0f, 0f, 0.78f));
            StretchFull(_gameOverRoot.GetComponent<RectTransform>());

            GameObject card = CreatePanel("GameOverCard", _gameOverRoot.transform, parchmentLight);
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(520f, 340f);
            AddOutline(card, antiqueGold, 3f);

            VerticalLayoutGroup layout = card.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 24, 24);
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;

            _gameOverHeadline = CreateText("Headline", card.transform, "VICTORY", 34f, antiqueGold, TextAlignmentOptions.Center);
            _gameOverHeadline.fontStyle = FontStyles.Bold;
            _gameOverHeadline.gameObject.AddComponent<LayoutElement>().minHeight = 46f;

            _gameOverWinnerText = CreateText("Winner", card.transform, "", 22f, inkSepia, TextAlignmentOptions.Center);
            _gameOverWinnerText.fontStyle = FontStyles.Bold;
            _gameOverWinnerText.gameObject.AddComponent<LayoutElement>().minHeight = 32f;

            _gameOverReasonText = CreateText("Reason", card.transform, "", 15f, parchmentDark, TextAlignmentOptions.Center);
            _gameOverReasonText.textWrappingMode = TextWrappingModes.Normal;
            _gameOverReasonText.gameObject.AddComponent<LayoutElement>().minHeight = 72f;

            GameObject btnRow = new GameObject("Buttons", typeof(RectTransform));
            btnRow.transform.SetParent(card.transform, false);
            HorizontalLayoutGroup rowLayout = btnRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 14f;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            btnRow.AddComponent<LayoutElement>().minHeight = 50f;

            _returnToHubBtn = CreateButton("ReturnToHubBtn", btnRow.transform, "Return to Hub", parchmentDark, parchmentLight, 16f);
            _returnToHubBtn.onClick.AddListener(() => OnReturnToHubRequested?.Invoke());

            _playAgainBtn = CreateButton("PlayAgainBtn", btnRow.transform, "Play Again", antiqueGold, inkSepia, 16f);
            _playAgainBtn.onClick.AddListener(() =>
            {
                Dispatch(new GameCommand { Type = GameCommandType.RESTART_GAME });
                OnPlayAgainRequested?.Invoke();
            });

            _gameOverRoot.SetActive(false);
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static void AddOutline(GameObject go, Color color, float thickness)
        {
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, thickness);
        }

        private static TMP_Text CreateText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateButton(string name, Transform parent, string label, Color bg, Color fg, float fontSize)
        {
            GameObject go = CreatePanel(name, parent, bg);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            TMP_Text txt = CreateText("Label", go.transform, label, fontSize, fg, TextAlignmentOptions.Center);
            txt.fontStyle = FontStyles.Bold;
            StretchFull(txt.GetComponent<RectTransform>());
            return btn;
        }

        #endregion
    }
}
