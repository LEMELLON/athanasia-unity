using System;
using System.Collections.Generic;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Networking;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// UI Toolkit controller for RoomLobby.uxml.
    /// Supports both direct IRoomTransport binding and plain C# event delegation.
    /// </summary>
    public sealed class RoomLobbyController
    {
        private static readonly Color BrassColor = new Color(0.784f, 0.573f, 0.227f, 1f);
        private static readonly Color JadeColor = new Color(0.184f, 0.478f, 0.357f, 1f);
        private static readonly Color TerracottaColor = new Color(0.722f, 0.290f, 0.196f, 1f);
        private static readonly Color AshColor = new Color(0.659f, 0.624f, 0.569f, 1f);
        private static readonly Color BasaltColor = new Color(0.078f, 0.071f, 0.063f, 1f);
        private static readonly Color ParchmentColor = new Color(0.957f, 0.929f, 0.882f, 1f);

        private readonly VisualElement _root;
        private readonly Label _roomNameLabel;
        private readonly Label _modeSubLabel;
        private readonly Button _leaveBtn;
        private readonly Label _playerCountLabel;
        private readonly Button _addBotBtn;
        private readonly VisualElement _addHumanBar;
        private readonly Button _humanAvatarBtn;
        private readonly VisualElement _humanAvatarIcon;
        private readonly TextField _humanNameInput;
        private readonly Button _addHumanBtn;
        private readonly VisualElement _playerList;
        private readonly Label _minNoticeLabel;

        private readonly Label _roomCodeLabel;
        private readonly Button _copyCodeBtn;
        private readonly Label _copyFeedbackLabel;
        private readonly Label _connectionLabel;
        private readonly VisualElement _serverUrlBox;
        private readonly Label _serverUrlValue;
        private readonly Button _copyUrlBtn;
        private readonly Label _copyUrlFeedback;

        private readonly Button _mapToggleBtn;
        private readonly VisualElement _mapDetails;
        private readonly VisualElement _mapChevron;
        private readonly Label _mapNameLabel;
        private readonly Label _mapDescLabel;
        private readonly Label _mapTilesLabel;
        private readonly Label _mapGatesLabel;

        private readonly Button _rulesToggleBtn;
        private readonly VisualElement _rulesDetails;
        private readonly VisualElement _rulesChevron;
        private readonly Label _ruleClockLabel;
        private readonly Label _rulePahiwatigLabel;
        private readonly Label _rulePagsubokLabel;
        private readonly Label _ruleHulingLabel;
        private readonly Label _ruleBiyayaLabel;
        private readonly Label _ruleHuliLabel;

        private readonly Label _footerStatusLabel;
        private readonly Button _readyBtn;
        private readonly Label _readyLabel;
        private readonly Button _startBtn;

        private IRoomTransport _transport;
        private RoomMetadata _room;
        private UserProfile _currentUser;
        private bool _isMapExpanded = true;
        private bool _isRulesExpanded = true;
        private int _selectedHumanAvatarIdx = 1;
        private string _hostedServerUrl;

        public VisualElement Root => _root;

        public event Action OnLeaveRoomRequested;
        public event Action<RoomMetadata> OnMatchStarted;
        public event Action OnToggleReadyRequested;
        public event Action OnAddBotRequested;
        public event Action<string> OnKickPlayerRequested;
        public event Action<string> OnAssignGmRequested;
        public event Action<IList<string>> OnReorderSeatsRequested;
        public event Action OnStartMatchRequested;

        public RoomLobbyController(VisualElement root, VisualTreeAsset template = null)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            if (template != null)
            {
                _root.Clear();
                template.CloneTree(_root);
            }

            _roomNameLabel = _root.Q<Label>("lobby-room-name");
            _modeSubLabel = _root.Q<Label>("lobby-mode-sub");
            _leaveBtn = _root.Q<Button>("lobby-leave-btn");
            _playerCountLabel = _root.Q<Label>("lobby-player-count");
            _addBotBtn = _root.Q<Button>("lobby-add-bot-btn");
            _addHumanBar = _root.Q<VisualElement>("lobby-add-human-bar");
            _humanAvatarBtn = _root.Q<Button>("lobby-human-avatar-btn");
            _humanAvatarIcon = _root.Q<VisualElement>("lobby-human-avatar-icon");
            _humanNameInput = _root.Q<TextField>("lobby-human-name-input");
            _addHumanBtn = _root.Q<Button>("lobby-add-human-btn");
            _playerList = _root.Q<VisualElement>("lobby-player-list");
            _minNoticeLabel = _root.Q<Label>("lobby-min-notice");

            _roomCodeLabel = _root.Q<Label>("lobby-room-code");
            _copyCodeBtn = _root.Q<Button>("lobby-copy-code-btn");
            _copyFeedbackLabel = _root.Q<Label>("lobby-copy-feedback");
            _connectionLabel = _root.Q<Label>("lobby-connection-label");
            _serverUrlBox = _root.Q<VisualElement>("lobby-server-url-box");
            _serverUrlValue = _root.Q<Label>("lobby-server-url-value");
            _copyUrlBtn = _root.Q<Button>("lobby-copy-url-btn");
            _copyUrlFeedback = _root.Q<Label>("lobby-copy-url-feedback");

            _mapToggleBtn = _root.Q<Button>("lobby-map-toggle-btn");
            _mapDetails = _root.Q<VisualElement>("lobby-map-details");
            _mapChevron = _root.Q<VisualElement>("lobby-map-chevron");
            _mapNameLabel = _root.Q<Label>("lobby-map-name");
            _mapDescLabel = _root.Q<Label>("lobby-map-desc");
            _mapTilesLabel = _root.Q<Label>("lobby-map-tiles");
            _mapGatesLabel = _root.Q<Label>("lobby-map-gates");

            _rulesToggleBtn = _root.Q<Button>("lobby-rules-toggle-btn");
            _rulesDetails = _root.Q<VisualElement>("lobby-rules-details");
            _rulesChevron = _root.Q<VisualElement>("lobby-rules-chevron");
            _ruleClockLabel = _root.Q<Label>("lobby-rule-clock");
            _rulePahiwatigLabel = _root.Q<Label>("lobby-rule-pahiwatig");
            _rulePagsubokLabel = _root.Q<Label>("lobby-rule-pagsubok");
            _ruleHulingLabel = _root.Q<Label>("lobby-rule-huling");
            _ruleBiyayaLabel = _root.Q<Label>("lobby-rule-biyaya");
            _ruleHuliLabel = _root.Q<Label>("lobby-rule-huli");

            _footerStatusLabel = _root.Q<Label>("lobby-footer-status");
            _readyBtn = _root.Q<Button>("lobby-ready-btn");
            _readyLabel = _root.Q<Label>("lobby-ready-label");
            _startBtn = _root.Q<Button>("lobby-start-btn");

            BindStaticIcons();
            WireEvents();
        }

        public void BindTransport(IRoomTransport transport, UserProfile currentUser)
        {
            if (_transport != null)
            {
                _transport.OnRoomUpdated -= HandleTransportRoomUpdated;
            }

            _transport = transport;
            _currentUser = currentUser;

            if (_transport != null)
            {
                _transport.OnRoomUpdated += HandleTransportRoomUpdated;
                if (_transport.CurrentRoom != null)
                {
                    BindRoom(_transport.CurrentRoom, currentUser);
                }
            }
        }

        public void BindRoom(RoomMetadata room, UserProfile currentUser)
        {
            _room = room;
            _currentUser = currentUser;
            if (_room == null)
            {
                return;
            }

            RenderRoom();
        }

        public void SetHostedServerUrl(string url)
        {
            _hostedServerUrl = url;
            UpdateHostedServerUrlBox();
        }

        public void SetVisible(bool visible)
        {
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void UpdateHostedServerUrlBox()
        {
            if (_serverUrlBox == null) return;
            bool show = !string.IsNullOrWhiteSpace(_hostedServerUrl);
            _serverUrlBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (_serverUrlValue != null && show)
            {
                _serverUrlValue.text = _hostedServerUrl;
            }
            if (_copyUrlFeedback != null)
            {
                _copyUrlFeedback.style.display = DisplayStyle.None;
            }
        }

        private void UpdateSelectedHumanAvatarIcon()
        {
            if (_humanAvatarIcon == null || AvatarCatalog.DefaultAvatars.Count == 0) return;
            AvatarPreset preset = AvatarCatalog.DefaultAvatars[_selectedHumanAvatarIdx % AvatarCatalog.DefaultAvatars.Count];
            Color accent = ParseHexColor(preset.Color, BrassColor);
            UiIconHelper.SetIcon(_humanAvatarIcon, UiIconHelper.NormalizeHeroKey(preset.Id), accent);
        }

        private void HandleTransportRoomUpdated(RoomMetadata updated)
        {
            if (updated == null) return;
            _room = updated;
            RenderRoom();
            if (updated.Status == "playing" && updated.GameState != null)
            {
                OnMatchStarted?.Invoke(updated);
            }
        }

        private void BindStaticIcons()
        {
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-leave-icon"), "log-out", AshColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-users-icon"), "users", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-add-bot-icon"), "plus", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-add-human-icon"), "plus", BasaltColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-copy-icon"), "scroll-text", ParchmentColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-copy-url-icon"), "scroll-text", ParchmentColor);
            UpdateSelectedHumanAvatarIcon();
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-map-icon"), "map", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-rules-icon"), "scroll-text", BrassColor);
            UiIconHelper.SetIcon(_mapChevron, "chevron-up", AshColor);
            UiIconHelper.SetIcon(_rulesChevron, "chevron-up", AshColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-ready-icon"), "check", ParchmentColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("lobby-start-icon"), "play", BasaltColor);
        }

        private void WireEvents()
        {
            if (_leaveBtn != null)
            {
                _leaveBtn.clicked += async () =>
                {
                    if (_transport != null)
                    {
                        await _transport.LeaveRoom();
                    }
                    OnLeaveRoomRequested?.Invoke();
                };
            }

            if (_addBotBtn != null)
            {
                _addBotBtn.clicked += () =>
                {
                    _transport?.AddBot();
                    OnAddBotRequested?.Invoke();
                };
            }

            if (_humanAvatarBtn != null)
            {
                _humanAvatarBtn.clicked += () =>
                {
                    _selectedHumanAvatarIdx = (_selectedHumanAvatarIdx + 1) % Math.Max(1, AvatarCatalog.DefaultAvatars.Count);
                    UpdateSelectedHumanAvatarIcon();
                };
            }

            if (_addHumanBtn != null)
            {
                _addHumanBtn.clicked += () =>
                {
                    if (_transport is LocalRoomTransport local)
                    {
                        AvatarPreset preset = AvatarCatalog.DefaultAvatars[_selectedHumanAvatarIdx % AvatarCatalog.DefaultAvatars.Count];
                        string rawName = (_humanNameInput?.value ?? string.Empty).Trim();
                        local.AddLocalPlayer(rawName, preset.Id);
                        _selectedHumanAvatarIdx = (_selectedHumanAvatarIdx + 1) % Math.Max(1, AvatarCatalog.DefaultAvatars.Count);
                        UpdateSelectedHumanAvatarIcon();
                        if (_humanNameInput != null && _room?.Players != null)
                        {
                            int humanCount = 0;
                            foreach (RoomPlayer p in _room.Players)
                            {
                                if (p.IsBot != true) humanCount++;
                            }
                            _humanNameInput.value = $"Player {humanCount + 1}";
                        }
                    }
                };
            }

            if (_copyUrlBtn != null)
            {
                _copyUrlBtn.clicked += () =>
                {
                    if (string.IsNullOrWhiteSpace(_hostedServerUrl)) return;
                    GUIUtility.systemCopyBuffer = _hostedServerUrl;
                    if (_copyUrlFeedback != null)
                    {
                        _copyUrlFeedback.style.display = DisplayStyle.Flex;
                    }
                };
            }

            if (_copyCodeBtn != null)
            {
                _copyCodeBtn.clicked += () =>
                {
                    if (_room == null || string.IsNullOrEmpty(_room.RoomCode)) return;
                    GUIUtility.systemCopyBuffer = _room.RoomCode;
                    if (_copyFeedbackLabel != null)
                    {
                        _copyFeedbackLabel.style.display = DisplayStyle.Flex;
                    }
                };
            }

            if (_mapToggleBtn != null)
            {
                _mapToggleBtn.clicked += () =>
                {
                    _isMapExpanded = !_isMapExpanded;
                    if (_mapDetails != null)
                    {
                        _mapDetails.style.display = _isMapExpanded ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                    UiIconHelper.SetIcon(_mapChevron, _isMapExpanded ? "chevron-up" : "chevron-down", AshColor);
                };
            }

            if (_rulesToggleBtn != null)
            {
                _rulesToggleBtn.clicked += () =>
                {
                    _isRulesExpanded = !_isRulesExpanded;
                    if (_rulesDetails != null)
                    {
                        _rulesDetails.style.display = _isRulesExpanded ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                    UiIconHelper.SetIcon(_rulesChevron, _isRulesExpanded ? "chevron-up" : "chevron-down", AshColor);
                };
            }

            if (_readyBtn != null)
            {
                _readyBtn.clicked += () =>
                {
                    string localId = _transport?.LocalPlayerId ?? _currentUser?.Id;
                    if (!string.IsNullOrEmpty(localId))
                    {
                        _transport?.ToggleReady(localId);
                    }
                    OnToggleReadyRequested?.Invoke();
                };
            }

            if (_startBtn != null)
            {
                _startBtn.clicked += () =>
                {
                    _transport?.StartMatch();
                    OnStartMatchRequested?.Invoke();
                    if (_room != null && _room.Status == "playing")
                    {
                        OnMatchStarted?.Invoke(_room);
                    }
                };
            }
        }

        private void RenderRoom()
        {
            if (_room == null) return;

            string localId = _transport?.LocalPlayerId ?? _currentUser?.Id;
            bool isHost = _room.HostPlayerId == localId;

            if (_roomNameLabel != null)
            {
                _roomNameLabel.text = string.IsNullOrWhiteSpace(_room.Name) ? "Tabletop Match" : _room.Name;
            }
            if (_modeSubLabel != null)
            {
                _modeSubLabel.text = string.Equals(_room.GmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase)
                    ? "Dedicated Game Master Match"
                    : "Standard Player-Hosted Match";
            }
            if (_roomCodeLabel != null)
            {
                _roomCodeLabel.text = string.IsNullOrWhiteSpace(_room.RoomCode) ? "------" : _room.RoomCode;
            }
            if (_copyFeedbackLabel != null)
            {
                _copyFeedbackLabel.style.display = DisplayStyle.None;
            }
            if (_connectionLabel != null)
            {
                if (!string.IsNullOrWhiteSpace(_hostedServerUrl))
                    _connectionLabel.text = "Built-in Unity Server Active (LAN/Crossplay)";
                else
                    _connectionLabel.text = _transport is WebSocketRoomTransport
                        ? "Online WebSocket Sync Active"
                        : "Local Pass-and-Play Tabletop Active";
            }
            UpdateHostedServerUrlBox();

            List<RoomPlayer> players = _room.Players ?? new List<RoomPlayer>();
            int boardCount = 0;
            RoomPlayer currentPlayer = null;
            foreach (RoomPlayer p in players)
            {
                if (!p.IsGM) boardCount++;
                if (p.Id == localId) currentPlayer = p;
            }

            if (_playerCountLabel != null)
            {
                _playerCountLabel.text = $"{boardCount} / 7";
            }
            if (_addBotBtn != null)
            {
                _addBotBtn.style.display = isHost && boardCount < 7 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_addHumanBar != null)
            {
                _addHumanBar.style.display = isHost && _transport is LocalRoomTransport && boardCount < 7
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;
            }
            if (_minNoticeLabel != null)
            {
                _minNoticeLabel.style.display = boardCount < 2 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            RenderPlayerList(players, localId, isHost);
            RenderMapAndRules();

            bool canStartMatch = isHost && (boardCount >= 2 || players.Count >= 2);
            if (_startBtn != null)
            {
                _startBtn.style.display = isHost ? DisplayStyle.Flex : DisplayStyle.None;
                _startBtn.SetEnabled(canStartMatch);
            }

            bool showReady = !isHost && currentPlayer != null && !currentPlayer.IsGM;
            if (_readyBtn != null)
            {
                _readyBtn.style.display = showReady ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_readyLabel != null && currentPlayer != null)
            {
                _readyLabel.text = currentPlayer.IsReady ? "CANCEL READY" : "MARK READY";
            }

            if (_footerStatusLabel != null)
            {
                if (canStartMatch)
                {
                    _footerStatusLabel.text = boardCount < 4
                        ? "Ready to begin match (auto-fills empty seats up to 4 with Bots)"
                        : $"Ready to begin match ({boardCount} seated players)";
                }
                else if (isHost)
                {
                    _footerStatusLabel.text = "Add a Companion Bot or invite a player to begin";
                }
                else
                {
                    _footerStatusLabel.text = "Waiting for Host to start the match";
                }
            }
        }

        private void RenderPlayerList(List<RoomPlayer> players, string localId, bool isHost)
        {
            if (_playerList == null) return;
            _playerList.Clear();

            for (int i = 0; i < players.Count; i++)
            {
                RoomPlayer player = players[i];
                bool isMe = player.Id == localId;
                bool isBot = player.IsBot ?? false;
                string cleanName = isBot && !string.IsNullOrEmpty(player.Name)
                    ? player.Name.Replace(" (Bot)", string.Empty).Trim()
                    : player.Name;

                Color playerColor = ParseHexColor(player.Color, BrassColor);

                var card = new VisualElement();
                card.AddToClassList("lobby-player-card");
                if (isMe) card.AddToClassList("lobby-player-card--me");

                var topRow = new VisualElement();
                topRow.AddToClassList("lobby-player-top");

                var left = new VisualElement();
                left.AddToClassList("lobby-player-left");

                var seatNum = new Label(player.IsGM ? "GM" : $"#{i + 1}");
                seatNum.AddToClassList("lobby-seat-num");
                seatNum.AddToClassList("font-mono");
                left.Add(seatNum);

                var emblemBox = new VisualElement();
                emblemBox.AddToClassList("lobby-emblem-box");
                var c = new Color(playerColor.r, playerColor.g, playerColor.b, 0.7f);
                emblemBox.style.borderTopColor = c;
                emblemBox.style.borderRightColor = c;
                emblemBox.style.borderBottomColor = c;
                emblemBox.style.borderLeftColor = c;
                var emblemIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                emblemIcon.AddToClassList("lobby-emblem-icon");
                UiIconHelper.SetIcon(emblemIcon, UiIconHelper.NormalizeHeroKey(player.Avatar), playerColor);
                emblemBox.Add(emblemIcon);
                left.Add(emblemBox);

                var info = new VisualElement();
                info.AddToClassList("lobby-player-info");

                var nameLabel = new Label(string.IsNullOrWhiteSpace(cleanName) ? "Adventurer" : cleanName);
                nameLabel.AddToClassList("lobby-player-name");
                nameLabel.AddToClassList("font-serif");
                info.Add(nameLabel);

                var badges = new VisualElement();
                badges.AddToClassList("lobby-player-badges");
                if (isMe)
                {
                    var youBadge = new Label("You");
                    youBadge.AddToClassList("lobby-badge");
                    youBadge.AddToClassList("lobby-badge--you");
                    badges.Add(youBadge);
                }
                if (player.IsHost)
                {
                    var hostBadge = new Label("Host");
                    hostBadge.AddToClassList("lobby-badge");
                    hostBadge.AddToClassList("lobby-badge--host");
                    badges.Add(hostBadge);
                }
                if (player.IsGM)
                {
                    var gmBadge = new Label("GM Referee");
                    gmBadge.AddToClassList("lobby-badge");
                    gmBadge.AddToClassList("lobby-badge--gm");
                    badges.Add(gmBadge);
                }
                else
                {
                    var sub = new Label(isBot ? "Companion Bot" : (player.Avatar ?? "Hero"));
                    sub.AddToClassList("lobby-player-sub");
                    badges.Add(sub);
                }
                info.Add(badges);
                left.Add(info);
                topRow.Add(left);

                if (!player.IsGM)
                {
                    var readyPill = new VisualElement();
                    readyPill.AddToClassList("lobby-ready-pill");
                    if (player.IsReady) readyPill.AddToClassList("lobby-ready-pill--ready");

                    var readyTxt = new Label(player.IsReady ? "Ready" : "Waiting");
                    readyTxt.AddToClassList("lobby-ready-text");
                    readyPill.Add(readyTxt);
                    topRow.Add(readyPill);
                }

                card.Add(topRow);

                if (isHost && (!player.IsGM || !isBot))
                {
                    var actions = new VisualElement();
                    actions.AddToClassList("lobby-host-actions");

                    if (!player.IsGM)
                    {
                        int capturedIndex = i;
                        var upBtn = new Button(() => MoveSeat(players, capturedIndex, -1));
                        upBtn.AddToClassList("btn-icon");
                        upBtn.AddToClassList("lobby-host-btn");
                        upBtn.SetEnabled(i > 0);
                        var upIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                        upIcon.AddToClassList("icon-16");
                        UiIconHelper.SetIcon(upIcon, "chevron-up", ParchmentColor);
                        upBtn.Add(upIcon);
                        actions.Add(upBtn);

                        var downBtn = new Button(() => MoveSeat(players, capturedIndex, 1));
                        downBtn.AddToClassList("btn-icon");
                        downBtn.AddToClassList("lobby-host-btn");
                        downBtn.SetEnabled(i < players.Count - 1);
                        var downIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                        downIcon.AddToClassList("icon-16");
                        UiIconHelper.SetIcon(downIcon, "chevron-down", ParchmentColor);
                        downBtn.Add(downIcon);
                        actions.Add(downBtn);
                    }

                    if (!isBot)
                    {
                        string targetGmId = player.IsGM ? null : player.Id;
                        var gmBtn = new Button(() =>
                        {
                            _transport?.AssignGM(targetGmId);
                            OnAssignGmRequested?.Invoke(targetGmId);
                        })
                        {
                            text = player.IsGM ? "Unassign GM" : "Make GM"
                        };
                        gmBtn.AddToClassList("btn-stone");
                        gmBtn.AddToClassList("lobby-host-btn");
                        if (player.IsGM)
                        {
                            gmBtn.style.backgroundColor = JadeColor;
                            gmBtn.style.borderTopColor = JadeColor;
                            gmBtn.style.borderRightColor = JadeColor;
                            gmBtn.style.borderBottomColor = JadeColor;
                            gmBtn.style.borderLeftColor = JadeColor;
                        }
                        actions.Add(gmBtn);
                    }

                    if (!isMe)
                    {
                        string kickId = player.Id;
                        var kickBtn = new Button(() =>
                        {
                            _transport?.KickPlayer(kickId);
                            OnKickPlayerRequested?.Invoke(kickId);
                        });
                        kickBtn.AddToClassList("btn-icon");
                        kickBtn.AddToClassList("lobby-host-btn");
                        var kickIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                        kickIcon.AddToClassList("icon-16");
                        UiIconHelper.SetIcon(kickIcon, "trash", TerracottaColor);
                        kickBtn.Add(kickIcon);
                        actions.Add(kickBtn);
                    }

                    card.Add(actions);
                }

                _playerList.Add(card);
            }
        }

        private void MoveSeat(List<RoomPlayer> players, int index, int delta)
        {
            int target = index + delta;
            if (target < 0 || target >= players.Count) return;

            var newOrder = new List<string>(players.Count);
            foreach (RoomPlayer p in players)
            {
                newOrder.Add(p.Id);
            }

            string tmp = newOrder[index];
            newOrder[index] = newOrder[target];
            newOrder[target] = tmp;

            _transport?.ReorderSeats(newOrder);
            OnReorderSeatsRequested?.Invoke(newOrder);
        }

        private void RenderMapAndRules()
        {
            if (_room == null) return;

            if (_mapNameLabel != null)
            {
                _mapNameLabel.text = string.IsNullOrWhiteSpace(_room.MapName) ? "Canonical Journey" : _room.MapName;
            }
            if (_mapDescLabel != null)
            {
                _mapDescLabel.text = string.IsNullOrWhiteSpace(_room.Map?.Description)
                    ? "The 4-realm pilgrimage to Aetherya."
                    : _room.Map.Description;
            }
            if (_mapTilesLabel != null)
            {
                _mapTilesLabel.text = $"{_room.Map?.TriangleTiles?.Count ?? 0} Tiles";
            }
            if (_mapGatesLabel != null)
            {
                _mapGatesLabel.text = $"{_room.Map?.Gates?.Count ?? 0} Gates";
            }

            HostOptions opts = _room.HostOptions ?? new HostOptions();
            if (_ruleClockLabel != null) _ruleClockLabel.text = $"Clock: {opts.ClockLengthMinutes} min";
            if (_rulePahiwatigLabel != null) _rulePahiwatigLabel.text = $"Pahiwatig: {opts.PahiwatigTimerSeconds}s";
            if (_rulePagsubokLabel != null) _rulePagsubokLabel.text = $"Pagsubok: {opts.PagsubokTimerSeconds}s";
            if (_ruleHulingLabel != null) _ruleHulingLabel.text = $"Huling Hamon: {opts.HulingHamonTimerSeconds}s";
            if (_ruleBiyayaLabel != null) _ruleBiyayaLabel.text = $"Biyaya limit: {opts.CardsPerTurnLimit}/turn";
            if (_ruleHuliLabel != null) _ruleHuliLabel.text = opts.LockHuliUntilFirstGate ? "HULI: Locked until Gate 1" : "HULI: Available";
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed))
            {
                return parsed;
            }
            return fallback;
        }
    }
}
