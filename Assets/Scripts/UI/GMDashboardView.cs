using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using Athanasia.Networking;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.UI
{
    /// <summary>
    /// Collapsible GM/Host control panel for match pause/resume/restart,
    /// Gate/Pagsubok/Huling Hamon GM verdict overrides, seat management (Kick, Convert to Bot, Remove),
    /// and the seat Rejoin Code list.
    /// </summary>
    public class GMDashboardView : MonoBehaviour
    {
        [SerializeField] private AthanasiaThemeSO theme;

        private IRoomTransport _transport;
        private RoomMetadata _room;
        private GameState _state;
        private bool _isDedicatedGm;
        private bool _isHost;
        private bool _isBuilt;
        private bool _isOpen;

        // UI Elements
        private RectTransform _rootRect;
        private GameObject _drawerRoot;
        private TMP_Text _modeBannerTitle;
        private TMP_Text _modeBannerSubtitle;
        private Button _closeBtn;

        private Button _pauseResumeBtn;
        private TMP_Text _pauseResumeLabel;
        private Button _restartBtn;

        // Verdict Override Section
        private GameObject _verdictSection;
        private TMP_Text _verdictHeaderText;
        private TMP_Text _verdictPromptText;
        private TMP_Text _verdictSubmissionText;
        private Button _verdictCorrectBtn;
        private Button _verdictWrongBtn;
        private Button _ackTimeoutBtn;

        // Seat & Rejoin Code List
        private RectTransform _seatListContent;
        private readonly List<GameObject> _seatRows = new List<GameObject>();

        public bool IsOpen => _isOpen;

        public event Action<GameCommand> OnCommandRequested;
        public event Action<bool> OnOpenChanged;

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
            _rootRect.anchorMin = new Vector2(1f, 0f);
            _rootRect.anchorMax = new Vector2(1f, 1f);
            _rootRect.pivot = new Vector2(1f, 0.5f);
            _rootRect.anchoredPosition = new Vector2(-12f, 0f);
            _rootRect.sizeDelta = new Vector2(400f, -148f);

            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color approveGreen = theme != null ? theme.Talvaris : new Color32(0x3E, 0x6B, 0x24, 0xFF);
            Color dangerRed = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);

            _drawerRoot = CreatePanel("GMDashboardDrawer", _rootRect, parchmentLight);
            StretchFull(_drawerRoot.GetComponent<RectTransform>());
            AddOutline(_drawerRoot, antiqueGold, 2f);

            VerticalLayoutGroup rootLayout = _drawerRoot.AddComponent<VerticalLayoutGroup>();
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = false;
            rootLayout.childForceExpandWidth = true;

            // Header
            GameObject header = CreatePanel("Header", _drawerRoot.transform, backdropDark);
            LayoutElement headerLe = header.AddComponent<LayoutElement>();
            headerLe.minHeight = 52f;
            headerLe.preferredHeight = 52f;

            HorizontalLayoutGroup headerLayout = header.AddComponent<HorizontalLayoutGroup>();
            headerLayout.padding = new RectOffset(14, 8, 4, 4);
            headerLayout.spacing = 8f;
            headerLayout.childAlignment = TextAnchor.MiddleLeft;
            headerLayout.childControlWidth = true;
            headerLayout.childControlHeight = true;
            headerLayout.childForceExpandWidth = false;

            TMP_Text title = CreateText("Title", header.transform, "GM & Host Console", 16f, antiqueGold, TextAlignmentOptions.Left);
            title.fontStyle = FontStyles.Bold;
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            _closeBtn = CreateButton("CloseBtn", header.transform, "X", new Color(parchmentDark.r, parchmentDark.g, parchmentDark.b, 0.5f), parchmentLight, 15f);
            LayoutElement closeLe = _closeBtn.gameObject.AddComponent<LayoutElement>();
            closeLe.minWidth = 44f;
            closeLe.minHeight = 44f;
            _closeBtn.onClick.AddListener(() => SetOpen(false));

            // Scroll Body
            GameObject scrollGo = CreatePanel("Scroll", _drawerRoot.transform, new Color(parchmentBase.r, parchmentBase.g, parchmentBase.b, 0.25f));
            LayoutElement scrollLe = scrollGo.AddComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 200f;

            ScrollRect scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(scrollGo.transform, false);
            RectTransform vpRect = viewport.GetComponent<RectTransform>();
            StretchFull(vpRect);

            GameObject content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);

            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(12, 12, 12, 12);
            contentLayout.spacing = 12f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = vpRect;
            scroll.content = contentRect;

            // Mode Banner
            GameObject modeBanner = CreatePanel("ModeBanner", contentRect, backdropDark);
            AddOutline(modeBanner, parchmentDark, 1f);
            VerticalLayoutGroup bannerLayout = modeBanner.AddComponent<VerticalLayoutGroup>();
            bannerLayout.padding = new RectOffset(12, 12, 10, 10);
            bannerLayout.spacing = 4f;
            bannerLayout.childControlWidth = true;
            bannerLayout.childControlHeight = true;
            bannerLayout.childForceExpandWidth = true;

            _modeBannerTitle = CreateText("BannerTitle", modeBanner.transform, "Spoiler-Free Host Admin", 14f, antiqueGold, TextAlignmentOptions.Left);
            _modeBannerTitle.fontStyle = FontStyles.Bold;
            _modeBannerSubtitle = CreateText("BannerSub", modeBanner.transform, "Secret roles, Sumpa cards, and answer keys stay hidden while you play.", 12f, parchmentLight, TextAlignmentOptions.Left);
            _modeBannerSubtitle.textWrappingMode = TextWrappingModes.Normal;

            // Match Controls Row
            GameObject matchRow = new GameObject("MatchControls", typeof(RectTransform));
            matchRow.transform.SetParent(contentRect, false);
            HorizontalLayoutGroup matchLayout = matchRow.AddComponent<HorizontalLayoutGroup>();
            matchLayout.spacing = 8f;
            matchLayout.childControlWidth = true;
            matchLayout.childControlHeight = true;
            matchLayout.childForceExpandWidth = true;
            matchRow.AddComponent<LayoutElement>().minHeight = 46f;

            _pauseResumeBtn = CreateButton("PauseResumeBtn", matchRow.transform, "Pause Match", antiqueGold, inkSepia, 14f);
            _pauseResumeLabel = _pauseResumeBtn.GetComponentInChildren<TMP_Text>();
            _pauseResumeBtn.onClick.AddListener(HandlePauseResumeClicked);

            _restartBtn = CreateButton("RestartBtn", matchRow.transform, "Restart Match", dangerRed, parchmentLight, 14f);
            _restartBtn.onClick.AddListener(() => Dispatch(new GameCommand { Type = GameCommandType.RESTART_GAME }));

            // Verdict Override Panel
            _verdictSection = CreatePanel("VerdictSection", contentRect, new Color(parchmentBase.r, parchmentBase.g, parchmentBase.b, 0.65f));
            AddOutline(_verdictSection, antiqueGold, 1.5f);
            VerticalLayoutGroup verdictLayout = _verdictSection.AddComponent<VerticalLayoutGroup>();
            verdictLayout.padding = new RectOffset(12, 12, 10, 10);
            verdictLayout.spacing = 8f;
            verdictLayout.childControlWidth = true;
            verdictLayout.childControlHeight = true;
            verdictLayout.childForceExpandWidth = true;

            _verdictHeaderText = CreateText("VerdictHeader", _verdictSection.transform, "Challenge Adjudication", 14f, inkSepia, TextAlignmentOptions.Left);
            _verdictHeaderText.fontStyle = FontStyles.Bold;

            _verdictPromptText = CreateText("VerdictPrompt", _verdictSection.transform, "", 12.5f, inkSepia, TextAlignmentOptions.Left);
            _verdictPromptText.textWrappingMode = TextWrappingModes.Normal;

            _verdictSubmissionText = CreateText("VerdictSubmission", _verdictSection.transform, "", 12.5f, parchmentDark, TextAlignmentOptions.Left);
            _verdictSubmissionText.textWrappingMode = TextWrappingModes.Normal;

            GameObject verdictBtnRow = new GameObject("VerdictButtons", typeof(RectTransform));
            verdictBtnRow.transform.SetParent(_verdictSection.transform, false);
            HorizontalLayoutGroup vbLayout = verdictBtnRow.AddComponent<HorizontalLayoutGroup>();
            vbLayout.spacing = 8f;
            vbLayout.childControlWidth = true;
            vbLayout.childControlHeight = true;
            vbLayout.childForceExpandWidth = true;
            verdictBtnRow.AddComponent<LayoutElement>().minHeight = 44f;

            _verdictCorrectBtn = CreateButton("ConfirmCorrectBtn", verdictBtnRow.transform, "Confirm Correct", approveGreen, parchmentLight, 13f);
            _verdictCorrectBtn.onClick.AddListener(() => DispatchVerdict(true));

            _verdictWrongBtn = CreateButton("ConfirmWrongBtn", verdictBtnRow.transform, "Mark Wrong", dangerRed, parchmentLight, 13f);
            _verdictWrongBtn.onClick.AddListener(() => DispatchVerdict(false));

            _ackTimeoutBtn = CreateButton("AckTimeoutBtn", _verdictSection.transform, "Acknowledge Gate Timeout", antiqueGold, inkSepia, 13f);
            _ackTimeoutBtn.gameObject.AddComponent<LayoutElement>().minHeight = 44f;
            _ackTimeoutBtn.onClick.AddListener(() => Dispatch(new GameCommand { Type = GameCommandType.ACKNOWLEDGE_GATE_TIMEOUT }));
            _verdictSection.SetActive(false);

            // Seats & Rejoin Codes Header
            TMP_Text seatsHeader = CreateText("SeatsHeader", contentRect, "Seats, Moderation & Rejoin Codes", 14f, inkSepia, TextAlignmentOptions.Left);
            seatsHeader.fontStyle = FontStyles.Bold;

            GameObject seatListGo = new GameObject("SeatList", typeof(RectTransform));
            seatListGo.transform.SetParent(contentRect, false);
            _seatListContent = seatListGo.GetComponent<RectTransform>();
            VerticalLayoutGroup seatLayout = seatListGo.AddComponent<VerticalLayoutGroup>();
            seatLayout.spacing = 8f;
            seatLayout.childControlWidth = true;
            seatLayout.childControlHeight = true;
            seatLayout.childForceExpandWidth = true;

            _drawerRoot.SetActive(false);
            _isBuilt = true;
        }

        public void BindTransport(IRoomTransport transport)
        {
            if (_transport != null)
            {
                _transport.OnRoomUpdated -= HandleRoomUpdated;
            }

            _transport = transport;
            if (_transport != null)
            {
                _transport.OnRoomUpdated += HandleRoomUpdated;
                if (_transport.CurrentRoom != null)
                {
                    HandleRoomUpdated(_transport.CurrentRoom);
                }
            }
        }

        public void SetMode(bool isDedicatedGm, bool isHost)
        {
            _isDedicatedGm = isDedicatedGm;
            _isHost = isHost;
            EnsureBuilt(theme);

            if (_isDedicatedGm)
            {
                _modeBannerTitle.text = "Dedicated GM Console";
                _modeBannerSubtitle.text = "Full table adjudication, answer keys, and seat moderation enabled.";
            }
            else
            {
                _modeBannerTitle.text = "Spoiler-Free Host Admin";
                _modeBannerSubtitle.text = "Secret roles, Sumpa cards, and answer keys stay hidden while you play.";
            }
        }

        public void RenderState(RoomMetadata room, GameState state, string localPlayerId)
        {
            EnsureBuilt(theme);
            _room = room;
            _state = state;

            if (room != null && !string.IsNullOrEmpty(localPlayerId))
            {
                bool isDedicated = string.Equals(room.GmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase) &&
                                   room.GmPlayerId == localPlayerId;
                bool isHost = room.HostPlayerId == localPlayerId;
                SetMode(isDedicated, isHost);
            }

            RefreshMatchControls();
            RefreshVerdictSection();
            RebuildSeatRows();
        }

        public void SetOpen(bool open)
        {
            EnsureBuilt(theme);
            _isOpen = open;
            _drawerRoot.SetActive(open);
            OnOpenChanged?.Invoke(_isOpen);
        }

        public void ToggleOpen()
        {
            SetOpen(!_isOpen);
        }

        private void HandleRoomUpdated(RoomMetadata room)
        {
            string localId = _transport != null ? _transport.LocalPlayerId : null;
            RenderState(room, room?.GameState, localId);
        }

        private void RefreshMatchControls()
        {
            if (_pauseResumeLabel == null)
            {
                return;
            }

            bool isPaused = _state != null &&
                            (_state.Phase == GamePhase.PAUSED ||
                             string.Equals(_state.Status, "paused", StringComparison.OrdinalIgnoreCase));
            _pauseResumeLabel.text = isPaused ? "Resume Match" : "Pause Match";

            bool canManage = _isDedicatedGm || _isHost || _transport == null;
            _pauseResumeBtn.interactable = canManage && _state != null;
            _restartBtn.interactable = canManage && _state != null;
        }

        private void RefreshVerdictSection()
        {
            if (_verdictSection == null)
            {
                return;
            }

            if (_state == null)
            {
                _verdictSection.SetActive(false);
                return;
            }

            if (_state.Phase == GamePhase.GATE_DEDUCTION && _state.ActiveGateAttempt != null)
            {
                ActiveGateAttempt g = _state.ActiveGateAttempt;
                _verdictSection.SetActive(true);
                _verdictHeaderText.text = $"Gate {g.GateOrder} Override ({g.RemainingSec}s)";
                _verdictPromptText.text = g.PahiwatigCard != null ? g.PahiwatigCard.PrintedQuestion : "Pahiwatig deduction";

                string nominated = !string.IsNullOrEmpty(g.NominatedPlayerId) && _state.Players.TryGetValue(g.NominatedPlayerId, out PlayerState np)
                    ? np.Name
                    : g.NominatedPlayerId;
                string keyHint = _isDedicatedGm && g.PahiwatigCard?.AnswerKey != null
                    ? $"\nGM Answer Key: {g.PahiwatigCard.AnswerKey}"
                    : string.Empty;
                _verdictSubmissionText.text = $"Nominated: {nominated ?? "None"}  |  Answer: {g.SubmittedAnswerText ?? "â€”"}{keyHint}";

                _verdictCorrectBtn.gameObject.SetActive(true);
                _verdictWrongBtn.gameObject.SetActive(true);
                _ackTimeoutBtn.gameObject.SetActive(g.HasTimedOut ?? false);
            }
            else if (_state.Phase == GamePhase.SPACE_RESOLUTION && _state.ActivePagsubok != null)
            {
                ActivePagsubok p = _state.ActivePagsubok;
                _verdictSection.SetActive(true);
                _verdictHeaderText.text = $"Pagsubok Override ({p.RemainingSec}s)";
                _verdictPromptText.text = p.Card != null ? p.Card.Prompt : "Pagsubok challenge";
                string sampleHint = _isDedicatedGm && p.Card != null && !string.IsNullOrEmpty(p.Card.SampleAnswer)
                    ? $"\nSample Answer: {p.Card.SampleAnswer}"
                    : string.Empty;
                _verdictSubmissionText.text = $"Submitted ({p.SubmittedByPlayerName ?? "Active"}): {p.SubmittedAnswerText ?? "â€”"}{sampleHint}";

                _verdictCorrectBtn.gameObject.SetActive(true);
                _verdictWrongBtn.gameObject.SetActive(true);
                _ackTimeoutBtn.gameObject.SetActive(false);
            }
            else if (_state.Phase == GamePhase.FINAL_CHALLENGE && _state.ActiveHulingHamon != null)
            {
                ActiveHulingHamon h = _state.ActiveHulingHamon;
                _verdictSection.SetActive(true);
                _verdictHeaderText.text = $"Huling Hamon Override ({h.RemainingSec}s)";
                _verdictPromptText.text = h.Card != null ? h.Card.Prompt : "Final Aetherya challenge";
                string sampleHint = _isDedicatedGm && h.Card != null && !string.IsNullOrEmpty(h.Card.SampleAnswer)
                    ? $"\nSample Answer: {h.Card.SampleAnswer}"
                    : string.Empty;
                _verdictSubmissionText.text = $"Submitted ({h.SubmittedByPlayerName ?? "Challenger"}): {h.SubmittedAnswerText ?? "â€”"}{sampleHint}";

                _verdictCorrectBtn.gameObject.SetActive(true);
                _verdictWrongBtn.gameObject.SetActive(true);
                _ackTimeoutBtn.gameObject.SetActive(false);
            }
            else
            {
                _verdictSection.SetActive(false);
            }
        }

        private void RebuildSeatRows()
        {
            for (int i = 0; i < _seatRows.Count; i++)
            {
                if (_seatRows[i] != null)
                {
                    Destroy(_seatRows[i]);
                }
            }
            _seatRows.Clear();

            if (_state == null || _state.Players == null || _seatListContent == null)
            {
                return;
            }

            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color dangerRed = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);

            foreach (string pid in _state.SeatOrder)
            {
                if (!_state.Players.TryGetValue(pid, out PlayerState p) || p == null)
                {
                    continue;
                }

                GameObject row = CreatePanel($"Seat_{pid}", _seatListContent, new Color(parchmentBase.r, parchmentBase.g, parchmentBase.b, 0.45f));
                AddOutline(row, new Color(parchmentDark.r, parchmentDark.g, parchmentDark.b, 0.5f), 1f);

                VerticalLayoutGroup vLayout = row.AddComponent<VerticalLayoutGroup>();
                vLayout.padding = new RectOffset(10, 10, 8, 8);
                vLayout.spacing = 6f;
                vLayout.childControlWidth = true;
                vLayout.childControlHeight = true;
                vLayout.childForceExpandWidth = true;

                string status = p.ConnectionStatus?.ToString() ?? "connected";
                string botTag = (p.IsBot ?? false) ? " [BOT]" : string.Empty;
                string gmSecret = _isDedicatedGm ? $" â€¢ {p.Role}/{p.Sumpa}" : string.Empty;
                string infoLine = $"Seat {p.SeatIndex + 1}: <b>{p.Name}</b>{botTag}  |  Code: <b>{p.RejoinCode}</b>\nStatus: {status}  â€¢  Space {p.Position}{gmSecret}";

                TMP_Text infoText = CreateText("Info", row.transform, infoLine, 12.5f, inkSepia, TextAlignmentOptions.Left);
                infoText.textWrappingMode = TextWrappingModes.Normal;

                GameObject btnRow = new GameObject("Actions", typeof(RectTransform));
                btnRow.transform.SetParent(row.transform, false);
                HorizontalLayoutGroup hLayout = btnRow.AddComponent<HorizontalLayoutGroup>();
                hLayout.spacing = 6f;
                hLayout.childControlWidth = true;
                hLayout.childControlHeight = true;
                hLayout.childForceExpandWidth = true;
                btnRow.AddComponent<LayoutElement>().minHeight = 44f;

                string capturedPid = pid;
                Button botBtn = CreateButton("ConvertBotBtn", btnRow.transform, "To Bot", antiqueGold, inkSepia, 12f);
                botBtn.interactable = !(p.IsBot ?? false);
                botBtn.onClick.AddListener(() => Dispatch(new GameCommand { Type = GameCommandType.SET_PLAYER_AS_BOT, TargetPlayerId = capturedPid }));

                Button kickBtn = CreateButton("KickBtn", btnRow.transform, "Kick", parchmentDark, parchmentLight, 12f);
                kickBtn.onClick.AddListener(() =>
                {
                    if (_transport != null) _transport.KickPlayer(capturedPid);
                    Dispatch(new GameCommand { Type = GameCommandType.KICK_PLAYER, TargetPlayerId = capturedPid });
                });

                Button removeBtn = CreateButton("RemoveBtn", btnRow.transform, "Remove", dangerRed, parchmentLight, 12f);
                removeBtn.interactable = _state.Players.Count > 4;
                removeBtn.onClick.AddListener(() => Dispatch(new GameCommand { Type = GameCommandType.REMOVE_PLAYER_FROM_BOARD, TargetPlayerId = capturedPid }));

                _seatRows.Add(row);
            }
        }

        private void HandlePauseResumeClicked()
        {
            if (_state == null)
            {
                return;
            }

            bool isPaused = _state.Phase == GamePhase.PAUSED ||
                            string.Equals(_state.Status, "paused", StringComparison.OrdinalIgnoreCase);
            Dispatch(new GameCommand { Type = isPaused ? GameCommandType.RESUME_GAME : GameCommandType.PAUSE_GAME });
        }

        private void DispatchVerdict(bool isCorrect)
        {
            if (_state == null)
            {
                return;
            }

            if (_state.Phase == GamePhase.GATE_DEDUCTION)
            {
                Dispatch(new GameCommand { Type = GameCommandType.CONFIRM_HOST_GATE_ANSWER, IsCorrect = isCorrect });
            }
            else if (_state.Phase == GamePhase.SPACE_RESOLUTION)
            {
                Dispatch(new GameCommand { Type = GameCommandType.CONFIRM_PAGSUBOK_ANSWER, IsCorrect = isCorrect });
            }
            else if (_state.Phase == GamePhase.FINAL_CHALLENGE)
            {
                Dispatch(new GameCommand { Type = GameCommandType.SUBMIT_HULING_HAMON_ANSWER, IsCorrect = isCorrect });
            }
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
    }
}
