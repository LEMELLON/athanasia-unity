using System;
using System.Collections.Generic;
using Athanasia.Core.Data;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.Networking;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// UI Toolkit controller for RoomHub.uxml (+ embedded CreateRoomModal overlay).
    /// Plain C# controller exposing AppShellController-compatible events.
    /// </summary>
    public sealed class RoomHubController
    {
        private enum JoinTab
        {
            Online,
            Local,
            Rejoin
        }

        private static readonly Color BrassColor = new Color(0.784f, 0.573f, 0.227f, 1f);
        private static readonly Color JadeColor = new Color(0.184f, 0.478f, 0.357f, 1f);
        private static readonly Color TerracottaColor = new Color(0.722f, 0.290f, 0.196f, 1f);
        private static readonly Color AshColor = new Color(0.659f, 0.624f, 0.569f, 1f);

        private readonly VisualElement _root;
        private readonly VisualElement _userEmblemIcon;
        private readonly VisualElement _userEmblemBox;
        private readonly Label _userNameLabel;
        private readonly Label _userTitleLabel;
        private readonly Button _sfxBtn;
        private readonly VisualElement _sfxIcon;
        private readonly Button _editHeroBtn;
        private readonly Button _mapEditorBtn;
        private readonly VisualElement _statusBanner;
        private readonly Label _statusText;

        private readonly Button _openCreateModalBtn;
        private readonly Button _passPlayBtn;
        private readonly Button _quickPlayBtn;

        private readonly Button _tabOnlineBtn;
        private readonly Button _tabLocalBtn;
        private readonly Button _tabRejoinBtn;
        private readonly VisualElement _wsUrlGroup;
        private readonly TextField _wsUrlInput;
        private readonly TextField _roomCodeInput;
        private readonly TextField _rejoinCodeInput;
        private readonly Label _joinHintLabel;
        private readonly Label _joinErrorLabel;
        private readonly Button _joinSubmitBtn;
        private readonly Label _joinSubmitLabel;

        private readonly Label _recentTitleLabel;
        private readonly Label _recentEmptyLabel;
        private readonly VisualElement _recentList;
        private readonly Button _refreshRoomsBtn;

        // CreateRoomModal elements
        private readonly VisualElement _modalBackdrop;
        private readonly Button _modalCloseBtn;
        private readonly Button _modalCancelBtn;
        private readonly Button _modalSubmitBtn;
        private readonly TextField _crmRoomNameInput;
        private readonly Button _crmServerEmbeddedBtn;
        private readonly Button _crmServerExternalBtn;
        private readonly VisualElement _crmWsUrlSection;
        private readonly TextField _crmWsUrlInput;
        private readonly Button _crmTestServerBtn;
        private readonly Label _crmServerStatusLabel;
        private readonly Button _crmRolePlayerBtn;
        private readonly Button _crmRoleGmBtn;
        private readonly Button _crmMapCanonicalBtn;
        private readonly Button _crmMapSavedBtn;
        private readonly Label _crmMapSavedTitle;
        private readonly Label _crmMapSavedDesc;
        private readonly Button _crmAdvancedToggleBtn;
        private readonly VisualElement _crmAdvancedPanel;
        private readonly VisualElement _crmAdvancedChevron;

        private readonly Label _crmClockVal;
        private readonly Label _crmPahiwatigVal;
        private readonly Label _crmPagsubokVal;
        private readonly Label _crmBiyayaVal;
        private readonly Toggle _crmLockHuliToggle;
        private readonly Toggle _crmWrongHuliToggle;
        private readonly Toggle _crmAutoBotToggle;

        private UserProfile _currentUser;
        private JoinTab _activeTab = JoinTab.Online;
        private bool _isSfxMuted;
        private bool _crmUseEmbeddedServer = true;
        private string _crmGmMode = "player";
        private string _crmMapSource = "canonical";
        private bool _crmAdvancedExpanded;
        private HostOptions _hostOptions = CardsDatabase.CreateDefaultHostOptions();
        private MapDefinition _savedCustomMap;

        public VisualElement Root => _root;

        public event Action OnEditCharacterRequested;
        public event Action OnOpenMapEditorRequested;
        public event Action<MapDefinition, string> OnQuickPlayOfflineRequested;
        public event Action<MapDefinition, string> OnPassAndPlayRequested;
        public event Action<bool, string, string, MapDefinition, string, string, HostOptions> OnCreateOnlineRoomWithOptionsRequested;
        public event Action<string, string> OnJoinOnlineRoomRequested;
        public event Action<string> OnJoinLocalRoomRequested;
        public event Action<string, string, string> OnRejoinRequested;
        public event Action<string> OnRefreshRoomsRequested;
        public event Action<bool> OnSfxMuteToggled;
        public event Action<RoomMetadata> OnRecentRoomSelected;

        public RoomHubController(VisualElement root, VisualTreeAsset template = null)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            if (template != null)
            {
                _root.Clear();
                template.CloneTree(_root);
            }

            _userEmblemBox = _root.Q<VisualElement>("hub-user-emblem-box");
            _userEmblemIcon = _root.Q<VisualElement>("hub-user-emblem-icon");
            UiIconHelper.SetIcon(_userEmblemIcon, "hero_datu", BrassColor);
            _userNameLabel = _root.Q<Label>("hub-user-name");
            _userTitleLabel = _root.Q<Label>("hub-user-title");
            _sfxBtn = _root.Q<Button>("hub-sfx-btn");
            _sfxIcon = _root.Q<VisualElement>("hub-sfx-icon");
            _editHeroBtn = _root.Q<Button>("hub-edit-hero-btn");
            _mapEditorBtn = _root.Q<Button>("hub-map-editor-btn");
            _statusBanner = _root.Q<VisualElement>("hub-status-banner");
            _statusText = _root.Q<Label>("hub-status-text");

            _openCreateModalBtn = _root.Q<Button>("hub-open-create-btn");
            _passPlayBtn = _root.Q<Button>("hub-pass-play-btn");
            _quickPlayBtn = _root.Q<Button>("hub-quick-play-btn");

            _tabOnlineBtn = _root.Q<Button>("hub-tab-online");
            _tabLocalBtn = _root.Q<Button>("hub-tab-local");
            _tabRejoinBtn = _root.Q<Button>("hub-tab-rejoin");
            _wsUrlGroup = _root.Q<VisualElement>("hub-ws-url-group");
            _wsUrlInput = _root.Q<TextField>("hub-ws-url-input");
            _roomCodeInput = _root.Q<TextField>("hub-room-code-input");
            _rejoinCodeInput = _root.Q<TextField>("hub-rejoin-code-input");
            _joinHintLabel = _root.Q<Label>("hub-join-hint");
            _joinErrorLabel = _root.Q<Label>("hub-join-error");
            _joinSubmitBtn = _root.Q<Button>("hub-join-submit-btn");
            _joinSubmitLabel = _root.Q<Label>("hub-join-submit-label");

            _recentTitleLabel = _root.Q<Label>("hub-recent-title");
            _recentEmptyLabel = _root.Q<Label>("hub-recent-empty");
            _recentList = _root.Q<VisualElement>("hub-recent-list");
            _refreshRoomsBtn = _root.Q<Button>("hub-refresh-rooms-btn");

            _modalBackdrop = _root.Q<VisualElement>("create-room-modal-backdrop");
            _modalCloseBtn = _root.Q<Button>("crm-close-btn");
            _modalCancelBtn = _root.Q<Button>("crm-cancel-btn");
            _modalSubmitBtn = _root.Q<Button>("crm-submit-btn");
            _crmRoomNameInput = _root.Q<TextField>("crm-room-name-input");
            _crmServerEmbeddedBtn = _root.Q<Button>("crm-server-embedded-btn");
            _crmServerExternalBtn = _root.Q<Button>("crm-server-external-btn");
            _crmWsUrlSection = _root.Q<VisualElement>("crm-ws-url-section");
            _crmWsUrlInput = _root.Q<TextField>("crm-ws-url-input");
            _crmTestServerBtn = _root.Q<Button>("crm-test-server-btn");
            _crmServerStatusLabel = _root.Q<Label>("crm-server-status-label");
            _crmRolePlayerBtn = _root.Q<Button>("crm-role-player-btn");
            _crmRoleGmBtn = _root.Q<Button>("crm-role-gm-btn");
            _crmMapCanonicalBtn = _root.Q<Button>("crm-map-canonical-btn");
            _crmMapSavedBtn = _root.Q<Button>("crm-map-saved-btn");
            _crmMapSavedTitle = _root.Q<Label>("crm-map-saved-title");
            _crmMapSavedDesc = _root.Q<Label>("crm-map-saved-desc");
            _crmAdvancedToggleBtn = _root.Q<Button>("crm-advanced-toggle-btn");
            _crmAdvancedPanel = _root.Q<VisualElement>("crm-advanced-panel");
            _crmAdvancedChevron = _root.Q<VisualElement>("crm-advanced-chevron");

            _crmClockVal = _root.Q<Label>("crm-clock-val");
            _crmPahiwatigVal = _root.Q<Label>("crm-pahiwatig-val");
            _crmPagsubokVal = _root.Q<Label>("crm-pagsubok-val");
            _crmBiyayaVal = _root.Q<Label>("crm-biyaya-val");
            _crmLockHuliToggle = _root.Q<Toggle>("crm-lock-huli-toggle");
            _crmWrongHuliToggle = _root.Q<Toggle>("crm-wrong-huli-toggle");
            _crmAutoBotToggle = _root.Q<Toggle>("crm-autobot-toggle");

            BindStaticIcons();
            WireEvents();
            SwitchJoinTab(JoinTab.Online);
            RefreshCustomMaps();
            UpdateModalSelections();
            UpdateHostOptionsLabels();
        }

        public void BindUser(UserProfile user)
        {
            _currentUser = user;
            if (user == null)
            {
                return;
            }

            if (_userNameLabel != null)
            {
                _userNameLabel.text = string.IsNullOrWhiteSpace(user.Name) ? "Manlalakbay" : user.Name;
            }

            AvatarPreset preset = FindAvatarPreset(user.Avatar);
            if (_userTitleLabel != null)
            {
                _userTitleLabel.text = preset != null ? preset.Title : "Manlalakbay";
            }

            Color accent = ParseHexColor(user.Color ?? preset?.Color, BrassColor);
            if (_userEmblemBox != null)
            {
                var c = new Color(accent.r, accent.g, accent.b, 0.7f);
                _userEmblemBox.style.borderTopColor = c;
                _userEmblemBox.style.borderRightColor = c;
                _userEmblemBox.style.borderBottomColor = c;
                _userEmblemBox.style.borderLeftColor = c;
            }
            UiIconHelper.SetIcon(_userEmblemIcon, UiIconHelper.NormalizeHeroKey(user.Avatar), accent);

            if (_crmRoomNameInput != null)
            {
                _crmRoomNameInput.value = $"{user.Name}'s Match";
            }
        }

        public void RefreshCustomMaps(MapDefinition customMap = null)
        {
            if (customMap != null)
            {
                _savedCustomMap = customMap;
            }

            if (_crmMapSavedTitle != null)
            {
                _crmMapSavedTitle.text = _savedCustomMap != null && !string.IsNullOrWhiteSpace(_savedCustomMap.Name)
                    ? _savedCustomMap.Name
                    : "Saved Custom Map";
            }
            if (_crmMapSavedDesc != null)
            {
                _crmMapSavedDesc.text = _savedCustomMap != null
                    ? $"{_savedCustomMap.TriangleTiles?.Count ?? 0} tiles • Ready to host"
                    : "Use a custom map saved from the Map Editor (falls back to Canonical if none).";
            }
        }

        public void SetRecentRooms(IReadOnlyList<RoomMetadata> rooms)
        {
            int count = rooms?.Count ?? 0;
            if (_recentTitleLabel != null)
            {
                _recentTitleLabel.text = $"Recent Rooms ({count})";
            }
            if (_recentEmptyLabel != null)
            {
                _recentEmptyLabel.style.display = count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_recentList == null)
            {
                return;
            }

            _recentList.Clear();
            if (rooms == null)
            {
                return;
            }

            foreach (RoomMetadata room in rooms)
            {
                if (room == null) continue;
                var btn = new Button();
                btn.AddToClassList("hub-recent-item");

                var code = new Label(room.RoomCode) { pickingMode = PickingMode.Ignore };
                code.AddToClassList("font-mono");
                code.style.color = BrassColor;
                code.style.fontSize = 12;
                code.style.unityFontStyleAndWeight = FontStyle.Bold;

                var name = new Label(string.IsNullOrWhiteSpace(room.Name) ? "Tabletop Match" : room.Name) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("font-serif");
                name.style.color = new Color(0.957f, 0.929f, 0.882f, 1f);
                name.style.fontSize = 14;
                name.style.whiteSpace = WhiteSpace.Normal;
                name.style.marginTop = 4;
                name.style.marginBottom = 6;

                int seatCount = 0;
                if (room.Players != null)
                {
                    foreach (RoomPlayer p in room.Players)
                    {
                        if (!p.IsGM) seatCount++;
                    }
                }

                var meta = new Label($"{seatCount} / 7 • {(room.Status == "playing" ? "Playing" : "Lobby")}") { pickingMode = PickingMode.Ignore };
                meta.AddToClassList("font-mono");
                meta.style.color = AshColor;
                meta.style.fontSize = 11;

                btn.Add(code);
                btn.Add(name);
                btn.Add(meta);

                RoomMetadata captured = room;
                btn.clicked += () => OnRecentRoomSelected?.Invoke(captured);
                _recentList.Add(btn);
            }
        }

        public void ShowStatus(string message, bool isError = false)
        {
            if (_statusBanner == null || _statusText == null)
            {
                return;
            }

            bool hasMsg = !string.IsNullOrWhiteSpace(message);
            _statusBanner.style.display = hasMsg ? DisplayStyle.Flex : DisplayStyle.None;
            _statusBanner.EnableInClassList("hub-status-banner--error", isError);
            _statusText.text = message ?? string.Empty;
        }

        public void SetSfxMuted(bool muted)
        {
            _isSfxMuted = muted;
            UiIconHelper.SetIcon(_sfxIcon, muted ? "volume-x" : "volume-2", muted ? TerracottaColor : BrassColor);
        }

        public void SetVisible(bool visible)
        {
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void BindStaticIcons()
        {
            Color dark = new Color(0.078f, 0.071f, 0.063f, 1f);
            Color light = new Color(0.957f, 0.929f, 0.882f, 1f);

            UiIconHelper.SetIcon(_sfxIcon, "volume-2", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-edit-hero-icon"), "edit", AshColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-map-editor-icon"), "map", BrassColor);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-host-icon"), "plus", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-create-btn-icon"), "plus", dark);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-pass-play-icon"), "users", light);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-join-icon"), "qr-code", JadeColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-join-submit-icon"), "arrow-right", light);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-solo-icon"), "compass", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-quick-play-icon"), "play", BrassColor);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-recent-icon"), "scroll-text", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("hub-refresh-icon"), "rotate-ccw", AshColor);

            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-compass-icon"), "compass", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-close-icon"), "x", AshColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-server-embedded-icon"), "play", JadeColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-server-external-icon"), "compass", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-role-player-icon"), "shield", JadeColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-role-gm-icon"), "crown", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-map-canonical-icon"), "map", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-map-saved-icon"), "settings", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("crm-advanced-icon"), "settings", BrassColor);
            UiIconHelper.SetIcon(_crmAdvancedChevron, "chevron-down", AshColor);
        }

        private void WireEvents()
        {
            if (_sfxBtn != null)
            {
                _sfxBtn.clicked += () =>
                {
                    SetSfxMuted(!_isSfxMuted);
                    OnSfxMuteToggled?.Invoke(_isSfxMuted);
                };
            }

            if (_editHeroBtn != null)
            {
                _editHeroBtn.clicked += () => OnEditCharacterRequested?.Invoke();
            }

            if (_mapEditorBtn != null)
            {
                _mapEditorBtn.clicked += () => OnOpenMapEditorRequested?.Invoke();
            }

            if (_openCreateModalBtn != null)
            {
                _openCreateModalBtn.clicked += () => SetModalOpen(true);
            }

            if (_passPlayBtn != null)
            {
                _passPlayBtn.clicked += () =>
                {
                    MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();
                    OnPassAndPlayRequested?.Invoke(map, "canonical");
                };
            }

            if (_quickPlayBtn != null)
            {
                _quickPlayBtn.clicked += () =>
                {
                    MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();
                    OnQuickPlayOfflineRequested?.Invoke(map, "canonical");
                };
            }

            if (_tabOnlineBtn != null) _tabOnlineBtn.clicked += () => SwitchJoinTab(JoinTab.Online);
            if (_tabLocalBtn != null) _tabLocalBtn.clicked += () => SwitchJoinTab(JoinTab.Local);
            if (_tabRejoinBtn != null) _tabRejoinBtn.clicked += () => SwitchJoinTab(JoinTab.Rejoin);

            if (_joinSubmitBtn != null)
            {
                _joinSubmitBtn.clicked += HandleJoinSubmit;
            }

            if (_refreshRoomsBtn != null)
            {
                _refreshRoomsBtn.clicked += () =>
                {
                    RefreshCustomMaps();
                    string wsUrl = (_wsUrlInput?.value ?? "http://localhost:3000").Trim();
                    OnRefreshRoomsRequested?.Invoke(wsUrl);
                };
            }

            // CreateRoomModal wiring
            if (_modalCloseBtn != null) _modalCloseBtn.clicked += () => SetModalOpen(false);
            if (_modalCancelBtn != null) _modalCancelBtn.clicked += () => SetModalOpen(false);

            if (_crmServerEmbeddedBtn != null)
            {
                _crmServerEmbeddedBtn.clicked += () =>
                {
                    _crmUseEmbeddedServer = true;
                    UpdateModalSelections();
                };
            }
            if (_crmServerExternalBtn != null)
            {
                _crmServerExternalBtn.clicked += () =>
                {
                    _crmUseEmbeddedServer = false;
                    UpdateModalSelections();
                };
            }
            if (_crmTestServerBtn != null)
            {
                _crmTestServerBtn.clicked += HandleTestServerHealth;
            }

            if (_crmRolePlayerBtn != null)
            {
                _crmRolePlayerBtn.clicked += () =>
                {
                    _crmGmMode = "player";
                    UpdateModalSelections();
                };
            }
            if (_crmRoleGmBtn != null)
            {
                _crmRoleGmBtn.clicked += () =>
                {
                    _crmGmMode = "dedicated_gm";
                    UpdateModalSelections();
                };
            }
            if (_crmMapCanonicalBtn != null)
            {
                _crmMapCanonicalBtn.clicked += () =>
                {
                    _crmMapSource = "canonical";
                    UpdateModalSelections();
                };
            }
            if (_crmMapSavedBtn != null)
            {
                _crmMapSavedBtn.clicked += () =>
                {
                    _crmMapSource = _savedCustomMap != null ? "saved" : "canonical";
                    UpdateModalSelections();
                };
            }

            if (_crmAdvancedToggleBtn != null)
            {
                _crmAdvancedToggleBtn.clicked += () =>
                {
                    _crmAdvancedExpanded = !_crmAdvancedExpanded;
                    if (_crmAdvancedPanel != null)
                    {
                        _crmAdvancedPanel.style.display = _crmAdvancedExpanded ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                    UiIconHelper.SetIcon(_crmAdvancedChevron, _crmAdvancedExpanded ? "chevron-up" : "chevron-down", AshColor);
                };
            }

            WireStepper("crm-clock-minus", "crm-clock-plus", () => _hostOptions.ClockLengthMinutes, v => _hostOptions.ClockLengthMinutes = Mathf.Clamp(v, 10, 90), 5);
            WireStepper("crm-pahiwatig-minus", "crm-pahiwatig-plus", () => _hostOptions.PahiwatigTimerSeconds, v => _hostOptions.PahiwatigTimerSeconds = Mathf.Clamp(v, 15, 120), 5);
            WireStepper("crm-pagsubok-minus", "crm-pagsubok-plus", () => _hostOptions.PagsubokTimerSeconds, v => _hostOptions.PagsubokTimerSeconds = Mathf.Clamp(v, 15, 120), 5);
            WireStepper("crm-biyaya-minus", "crm-biyaya-plus", () => _hostOptions.CardsPerTurnLimit, v => _hostOptions.CardsPerTurnLimit = Mathf.Clamp(v, 1, 5), 1);

            if (_modalSubmitBtn != null)
            {
                _modalSubmitBtn.clicked += HandleCreateModalSubmit;
            }
        }

        private void WireStepper(string minusName, string plusName, Func<int> getter, Action<int> setter, int step)
        {
            Button minus = _root.Q<Button>(minusName);
            Button plus = _root.Q<Button>(plusName);
            if (minus != null)
            {
                minus.clicked += () =>
                {
                    setter(getter() - step);
                    UpdateHostOptionsLabels();
                };
            }
            if (plus != null)
            {
                plus.clicked += () =>
                {
                    setter(getter() + step);
                    UpdateHostOptionsLabels();
                };
            }
        }

        private void UpdateHostOptionsLabels()
        {
            if (_crmClockVal != null) _crmClockVal.text = _hostOptions.ClockLengthMinutes.ToString();
            if (_crmPahiwatigVal != null) _crmPahiwatigVal.text = _hostOptions.PahiwatigTimerSeconds.ToString();
            if (_crmPagsubokVal != null) _crmPagsubokVal.text = _hostOptions.PagsubokTimerSeconds.ToString();
            if (_crmBiyayaVal != null) _crmBiyayaVal.text = _hostOptions.CardsPerTurnLimit.ToString();
        }

        private void SwitchJoinTab(JoinTab tab)
        {
            _activeTab = tab;
            SetJoinError(null);

            _tabOnlineBtn?.EnableInClassList("hub-tab-btn--active", tab == JoinTab.Online);
            _tabLocalBtn?.EnableInClassList("hub-tab-btn--active", tab == JoinTab.Local);
            _tabRejoinBtn?.EnableInClassList("hub-tab-btn--active", tab == JoinTab.Rejoin);

            if (_wsUrlGroup != null)
            {
                _wsUrlGroup.style.display = tab == JoinTab.Local ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (_rejoinCodeInput != null)
            {
                _rejoinCodeInput.style.display = tab == JoinTab.Rejoin ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_joinHintLabel != null)
            {
                _joinHintLabel.text = tab switch
                {
                    JoinTab.Online => "Enter Server URL and 6-character Room Code (e.g. DIWA82).",
                    JoinTab.Local => "Enter local session Room Code on this device.",
                    JoinTab.Rejoin => "Enter Room Code and your Seat Rejoin ID (e.g. S1-8K4).",
                    _ => string.Empty
                };
            }

            if (_joinSubmitLabel != null)
            {
                _joinSubmitLabel.text = tab switch
                {
                    JoinTab.Online => "JOIN ONLINE ROOM",
                    JoinTab.Local => "JOIN LOCAL ROOM",
                    JoinTab.Rejoin => "REJOIN ACTIVE MATCH",
                    _ => "JOIN"
                };
            }
        }

        private void HandleJoinSubmit()
        {
            string roomCode = (_roomCodeInput?.value ?? string.Empty).Trim().ToUpperInvariant();
            string wsUrl = (_wsUrlInput?.value ?? "http://localhost:3000").Trim();
            string rejoinCode = (_rejoinCodeInput?.value ?? string.Empty).Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(roomCode))
            {
                SetJoinError("Please enter a Room Code.");
                return;
            }

            SetJoinError(null);

            switch (_activeTab)
            {
                case JoinTab.Online:
                    OnJoinOnlineRoomRequested?.Invoke(wsUrl, roomCode);
                    break;
                case JoinTab.Local:
                    OnJoinLocalRoomRequested?.Invoke(roomCode);
                    break;
                case JoinTab.Rejoin:
                    if (string.IsNullOrEmpty(rejoinCode))
                    {
                        SetJoinError("Please enter your Player Rejoin ID.");
                        return;
                    }
                    OnRejoinRequested?.Invoke(wsUrl, roomCode, rejoinCode);
                    break;
            }
        }

        private void SetJoinError(string message)
        {
            if (_joinErrorLabel == null) return;
            bool hasErr = !string.IsNullOrWhiteSpace(message);
            _joinErrorLabel.style.display = hasErr ? DisplayStyle.Flex : DisplayStyle.None;
            _joinErrorLabel.text = message ?? string.Empty;
        }

        private void SetModalOpen(bool open)
        {
            if (_modalBackdrop != null)
            {
                _modalBackdrop.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private async void HandleTestServerHealth()
        {
            if (_crmServerStatusLabel == null) return;
            _crmServerStatusLabel.style.display = DisplayStyle.Flex;
            _crmServerStatusLabel.style.color = AshColor;
            _crmServerStatusLabel.text = "Testing server connection...";

            string url = (_crmWsUrlInput?.value ?? "http://localhost:3000").Trim();
            (bool ok, string msg) = await WebSocketRoomTransport.CheckHealthAsync(url);
            _crmServerStatusLabel.style.color = ok ? JadeColor : TerracottaColor;
            _crmServerStatusLabel.text = msg;
        }

        private void UpdateModalSelections()
        {
            _crmServerEmbeddedBtn?.EnableInClassList("crm-choice-card--selected", _crmUseEmbeddedServer);
            _crmServerExternalBtn?.EnableInClassList("crm-choice-card--selected", !_crmUseEmbeddedServer);
            if (_crmWsUrlSection != null)
            {
                _crmWsUrlSection.style.display = _crmUseEmbeddedServer ? DisplayStyle.None : DisplayStyle.Flex;
            }
            _crmRolePlayerBtn?.EnableInClassList("crm-choice-card--selected", _crmGmMode == "player");
            _crmRoleGmBtn?.EnableInClassList("crm-choice-card--selected", _crmGmMode == "dedicated_gm");
            _crmMapCanonicalBtn?.EnableInClassList("crm-choice-card--selected", _crmMapSource == "canonical");
            _crmMapSavedBtn?.EnableInClassList("crm-choice-card--selected", _crmMapSource == "saved");
        }

        private void HandleCreateModalSubmit()
        {
            string roomName = (_crmRoomNameInput?.value ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(roomName))
            {
                roomName = $"{_currentUser?.Name ?? "Host"}'s Match";
            }

            string wsUrl = (_crmWsUrlInput?.value ?? "http://localhost:3000").Trim();
            MapDefinition selectedMap = _crmMapSource == "saved" && _savedCustomMap != null
                ? _savedCustomMap
                : CanonicalMapFactory.CreateCanonicalJourneyMap();

            if (_crmLockHuliToggle != null) _hostOptions.LockHuliUntilFirstGate = _crmLockHuliToggle.value;
            if (_crmWrongHuliToggle != null) _hostOptions.WrongHuliRevealsRole = _crmWrongHuliToggle.value;
            if (_crmAutoBotToggle != null) _hostOptions.AutoBotTurns = _crmAutoBotToggle.value;

            SetModalOpen(false);
            OnCreateOnlineRoomWithOptionsRequested?.Invoke(
                _crmUseEmbeddedServer,
                wsUrl,
                roomName,
                selectedMap,
                _crmMapSource,
                _crmGmMode,
                _hostOptions);
        }

        private static AvatarPreset FindAvatarPreset(string avatarId)
        {
            foreach (AvatarPreset preset in AvatarCatalog.DefaultAvatars)
            {
                if (string.Equals(preset.Id, avatarId, StringComparison.OrdinalIgnoreCase))
                {
                    return preset;
                }
            }
            return AvatarCatalog.DefaultAvatars[0];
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
