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
    /// Handles the 60-second disconnect grace period banner, Rejoin Code submission modal,
    /// and 40% human-voter approval/rejection modal for reconnecting players.
    /// </summary>
    public class RejoinVoteDialogView : MonoBehaviour
    {
        private const float GracePeriodSeconds = 60f;

        [SerializeField] private AthanasiaThemeSO theme;

        private IRoomTransport _transport;
        private RoomMetadata _room;
        private UserProfile _localUser;
        private string _localPlayerId;
        private bool _isBuilt;
        private bool _rejoinModalOpen;

        // UI Elements
        private RectTransform _rootRect;
        private GameObject _graceBannerRoot;
        private TMP_Text _graceBannerText;
        private Button _openRejoinFromBannerBtn;

        private GameObject _rejoinModalRoot;
        private TMP_InputField _roomCodeInput;
        private TMP_InputField _rejoinCodeInput;
        private TMP_Text _rejoinStatusText;
        private Button _submitRejoinBtn;
        private Button _closeRejoinBtn;

        private GameObject _voteModalRoot;
        private TMP_Text _voteTitleText;
        private TMP_Text _voteDetailText;
        private TMP_Text _voteProgressText;
        private Button _approveBtn;
        private Button _rejectBtn;

        private string _activeVoteRequestId;
        private float _graceRefreshTimer;

        public event Action<string, string> OnRejoinCodeSubmitted;
        public event Action<string, bool> OnVoteSubmitted;

        private void Awake()
        {
            EnsureBuilt(theme);
        }

        private void Update()
        {
            if (!_isBuilt || _room?.GameState == null)
            {
                return;
            }

            _graceRefreshTimer += Time.unscaledDeltaTime;
            if (_graceRefreshTimer >= 0.5f)
            {
                _graceRefreshTimer = 0f;
                RefreshGraceBanner();
            }
        }

        private void OnDestroy()
        {
            if (_transport != null)
            {
                _transport.OnRoomUpdated -= HandleRoomUpdated;
                _transport.OnError -= HandleTransportError;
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

            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color approveGreen = theme != null ? theme.Talvaris : new Color32(0x3E, 0x6B, 0x24, 0xFF);
            Color rejectRed = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);

            // 1. Grace Period Top Banner (below top nav)
            _graceBannerRoot = CreatePanel("GracePeriodBanner", _rootRect, new Color(backdropDark.r, backdropDark.g, backdropDark.b, 0.94f));
            RectTransform bannerRect = _graceBannerRoot.GetComponent<RectTransform>();
            bannerRect.anchorMin = new Vector2(0.5f, 1f);
            bannerRect.anchorMax = new Vector2(0.5f, 1f);
            bannerRect.pivot = new Vector2(0.5f, 1f);
            bannerRect.anchoredPosition = new Vector2(0f, -68f);
            bannerRect.sizeDelta = new Vector2(680f, 52f);
            AddOutline(_graceBannerRoot, antiqueGold, 1.5f);

            HorizontalLayoutGroup bannerLayout = _graceBannerRoot.AddComponent<HorizontalLayoutGroup>();
            bannerLayout.padding = new RectOffset(16, 12, 6, 6);
            bannerLayout.spacing = 12f;
            bannerLayout.childAlignment = TextAnchor.MiddleLeft;
            bannerLayout.childControlWidth = true;
            bannerLayout.childControlHeight = true;
            bannerLayout.childForceExpandWidth = false;
            bannerLayout.childForceExpandHeight = false;

            _graceBannerText = CreateText("GraceText", _graceBannerRoot.transform, "", 15f, parchmentLight, TextAlignmentOptions.Left);
            LayoutElement textLe = _graceBannerText.gameObject.AddComponent<LayoutElement>();
            textLe.flexibleWidth = 1f;
            textLe.minHeight = 40f;

            _openRejoinFromBannerBtn = CreateButton("EnterRejoinBtn", _graceBannerRoot.transform, "Rejoin Seat", antiqueGold, inkSepia, 14f);
            LayoutElement btnLe = _openRejoinFromBannerBtn.gameObject.AddComponent<LayoutElement>();
            btnLe.minWidth = 128f;
            btnLe.minHeight = 44f;
            _openRejoinFromBannerBtn.onClick.AddListener(OpenRejoinCodeModal);
            _graceBannerRoot.SetActive(false);

            // 2. Rejoin Code Submission Modal
            _rejoinModalRoot = CreatePanel("RejoinCodeModal", _rootRect, new Color(0f, 0f, 0f, 0.65f));
            StretchFull(_rejoinModalRoot.GetComponent<RectTransform>());

            GameObject rejoinCard = CreatePanel("RejoinCard", _rejoinModalRoot.transform, parchmentLight);
            RectTransform rejoinCardRect = rejoinCard.GetComponent<RectTransform>();
            rejoinCardRect.anchorMin = new Vector2(0.5f, 0.5f);
            rejoinCardRect.anchorMax = new Vector2(0.5f, 0.5f);
            rejoinCardRect.pivot = new Vector2(0.5f, 0.5f);
            rejoinCardRect.sizeDelta = new Vector2(460f, 340f);
            AddOutline(rejoinCard, parchmentDark, 2f);

            VerticalLayoutGroup rejoinLayout = rejoinCard.AddComponent<VerticalLayoutGroup>();
            rejoinLayout.padding = new RectOffset(22, 22, 20, 20);
            rejoinLayout.spacing = 12f;
            rejoinLayout.childControlWidth = true;
            rejoinLayout.childControlHeight = false;
            rejoinLayout.childForceExpandWidth = true;

            TMP_Text rejoinTitle = CreateText("RejoinTitle", rejoinCard.transform, "Rejoin Seat by Code", 22f, inkSepia, TextAlignmentOptions.Left);
            rejoinTitle.fontStyle = FontStyles.Bold;
            rejoinTitle.gameObject.AddComponent<LayoutElement>().minHeight = 30f;

            TMP_Text rejoinHint = CreateText("RejoinHint", rejoinCard.transform, "Enter the 6-char room code and your seat rejoin code (e.g. S1-ABC). Requires 40% human-voter approval.", 13f, parchmentDark, TextAlignmentOptions.Left);
            rejoinHint.textWrappingMode = TextWrappingModes.Normal;
            rejoinHint.gameObject.AddComponent<LayoutElement>().minHeight = 36f;

            _roomCodeInput = CreateInputField("RoomCodeInput", rejoinCard.transform, "Room Code (e.g. DIWA77)", parchmentBase, inkSepia);
            _roomCodeInput.gameObject.AddComponent<LayoutElement>().minHeight = 44f;

            _rejoinCodeInput = CreateInputField("RejoinCodeInput", rejoinCard.transform, "Seat Rejoin Code (e.g. S1-ABC)", parchmentBase, inkSepia);
            _rejoinCodeInput.gameObject.AddComponent<LayoutElement>().minHeight = 44f;

            _rejoinStatusText = CreateText("RejoinStatus", rejoinCard.transform, "", 13f, rejectRed, TextAlignmentOptions.Left);
            _rejoinStatusText.textWrappingMode = TextWrappingModes.Normal;
            _rejoinStatusText.gameObject.AddComponent<LayoutElement>().minHeight = 24f;

            GameObject rejoinBtnRow = new GameObject("RejoinBtnRow", typeof(RectTransform));
            rejoinBtnRow.transform.SetParent(rejoinCard.transform, false);
            HorizontalLayoutGroup rejoinRowLayout = rejoinBtnRow.AddComponent<HorizontalLayoutGroup>();
            rejoinRowLayout.spacing = 10f;
            rejoinRowLayout.childControlWidth = true;
            rejoinRowLayout.childControlHeight = true;
            rejoinRowLayout.childForceExpandWidth = true;
            rejoinBtnRow.AddComponent<LayoutElement>().minHeight = 46f;

            _closeRejoinBtn = CreateButton("CancelRejoinBtn", rejoinBtnRow.transform, "Cancel", parchmentDark, parchmentLight, 15f);
            _closeRejoinBtn.onClick.AddListener(CloseRejoinCodeModal);

            _submitRejoinBtn = CreateButton("SubmitRejoinBtn", rejoinBtnRow.transform, "Request Rejoin", antiqueGold, inkSepia, 15f);
            _submitRejoinBtn.onClick.AddListener(SubmitRejoinRequest);
            _rejoinModalRoot.SetActive(false);

            // 3. 40% Human-Voter Rejoin Approval Modal
            _voteModalRoot = CreatePanel("RejoinVoteModal", _rootRect, new Color(0f, 0f, 0f, 0.55f));
            StretchFull(_voteModalRoot.GetComponent<RectTransform>());

            GameObject voteCard = CreatePanel("VoteCard", _voteModalRoot.transform, parchmentLight);
            RectTransform voteCardRect = voteCard.GetComponent<RectTransform>();
            voteCardRect.anchorMin = new Vector2(0.5f, 0.5f);
            voteCardRect.anchorMax = new Vector2(0.5f, 0.5f);
            voteCardRect.pivot = new Vector2(0.5f, 0.5f);
            voteCardRect.sizeDelta = new Vector2(460f, 260f);
            AddOutline(voteCard, antiqueGold, 2.5f);

            VerticalLayoutGroup voteLayout = voteCard.AddComponent<VerticalLayoutGroup>();
            voteLayout.padding = new RectOffset(22, 22, 20, 20);
            voteLayout.spacing = 12f;
            voteLayout.childControlWidth = true;
            voteLayout.childControlHeight = false;
            voteLayout.childForceExpandWidth = true;

            _voteTitleText = CreateText("VoteTitle", voteCard.transform, "Player Rejoin Vote", 21f, inkSepia, TextAlignmentOptions.Left);
            _voteTitleText.fontStyle = FontStyles.Bold;
            _voteTitleText.gameObject.AddComponent<LayoutElement>().minHeight = 28f;

            _voteDetailText = CreateText("VoteDetail", voteCard.transform, "", 14f, inkSepia, TextAlignmentOptions.Left);
            _voteDetailText.textWrappingMode = TextWrappingModes.Normal;
            _voteDetailText.gameObject.AddComponent<LayoutElement>().minHeight = 56f;

            _voteProgressText = CreateText("VoteProgress", voteCard.transform, "", 14f, parchmentDark, TextAlignmentOptions.Left);
            _voteProgressText.fontStyle = FontStyles.Bold;
            _voteProgressText.gameObject.AddComponent<LayoutElement>().minHeight = 24f;

            GameObject voteBtnRow = new GameObject("VoteBtnRow", typeof(RectTransform));
            voteBtnRow.transform.SetParent(voteCard.transform, false);
            HorizontalLayoutGroup voteRowLayout = voteBtnRow.AddComponent<HorizontalLayoutGroup>();
            voteRowLayout.spacing = 12f;
            voteRowLayout.childControlWidth = true;
            voteRowLayout.childControlHeight = true;
            voteRowLayout.childForceExpandWidth = true;
            voteBtnRow.AddComponent<LayoutElement>().minHeight = 48f;

            _rejectBtn = CreateButton("RejectVoteBtn", voteBtnRow.transform, "Reject", rejectRed, parchmentLight, 15f);
            _rejectBtn.onClick.AddListener(() => CastVote(false));

            _approveBtn = CreateButton("ApproveVoteBtn", voteBtnRow.transform, "Approve Rejoin", approveGreen, parchmentLight, 15f);
            _approveBtn.onClick.AddListener(() => CastVote(true));

            _voteModalRoot.SetActive(false);
            _isBuilt = true;
        }

        public void BindTransport(IRoomTransport transport, UserProfile localUser = null)
        {
            if (_transport != null)
            {
                _transport.OnRoomUpdated -= HandleRoomUpdated;
                _transport.OnError -= HandleTransportError;
            }

            _transport = transport;
            _localUser = localUser;
            if (_transport != null)
            {
                _localPlayerId = _transport.LocalPlayerId;
                _transport.OnRoomUpdated += HandleRoomUpdated;
                _transport.OnError += HandleTransportError;
                if (_transport.CurrentRoom != null)
                {
                    SetRoom(_transport.CurrentRoom, _transport.LocalPlayerId);
                }
            }
        }

        public void SetRoom(RoomMetadata room, string localPlayerId)
        {
            EnsureBuilt(theme);
            _room = room;
            _localPlayerId = localPlayerId;

            if (_room != null && _roomCodeInput != null && string.IsNullOrWhiteSpace(_roomCodeInput.text))
            {
                _roomCodeInput.text = _room.RoomCode ?? string.Empty;
            }

            RefreshGraceBanner();
            RefreshVoteModal();
        }

        public void OpenRejoinCodeModal()
        {
            EnsureBuilt(theme);
            _rejoinModalOpen = true;
            if (_rejoinStatusText != null)
            {
                _rejoinStatusText.text = string.Empty;
            }
            if (_room != null && _roomCodeInput != null && string.IsNullOrWhiteSpace(_roomCodeInput.text))
            {
                _roomCodeInput.text = _room.RoomCode ?? string.Empty;
            }
            _rejoinModalRoot.SetActive(true);
        }

        public void CloseRejoinCodeModal()
        {
            _rejoinModalOpen = false;
            if (_rejoinModalRoot != null)
            {
                _rejoinModalRoot.SetActive(false);
            }
        }

        private void HandleRoomUpdated(RoomMetadata room)
        {
            SetRoom(room, _transport != null ? _transport.LocalPlayerId : _localPlayerId);
        }

        private void HandleTransportError(string error)
        {
            if (_rejoinModalOpen && _rejoinStatusText != null && !string.IsNullOrWhiteSpace(error))
            {
                _rejoinStatusText.text = error;
            }
        }

        private void RefreshGraceBanner()
        {
            if (_graceBannerRoot == null)
            {
                return;
            }

            GameState gs = _room?.GameState;
            if (gs == null || gs.Players == null)
            {
                _graceBannerRoot.SetActive(false);
                return;
            }

            List<string> alerts = new List<string>();
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            foreach (string pid in gs.SeatOrder)
            {
                if (!gs.Players.TryGetValue(pid, out PlayerState p) || p == null || (p.IsBot ?? false))
                {
                    continue;
                }

                if (p.ConnectionStatus == PlayerConnectionStatus.grace_period)
                {
                    int remaining = 60;
                    if (p.DisconnectedAt.HasValue && p.DisconnectedAt.Value > 0)
                    {
                        float elapsed = (nowMs - p.DisconnectedAt.Value) / 1000f;
                        remaining = Mathf.Clamp(Mathf.CeilToInt(GracePeriodSeconds - elapsed), 0, 60);
                    }
                    alerts.Add($"{p.Name} reconnecting ({remaining}s grace)");
                }
                else if (p.ConnectionStatus == PlayerConnectionStatus.disconnected)
                {
                    alerts.Add($"{p.Name} offline (Code: {p.RejoinCode})");
                }
            }

            if (alerts.Count == 0)
            {
                _graceBannerRoot.SetActive(false);
            }
            else
            {
                _graceBannerText.text = string.Join("  â€¢  ", alerts);
                _graceBannerRoot.SetActive(true);
            }
        }

        private void RefreshVoteModal()
        {
            if (_voteModalRoot == null)
            {
                return;
            }

            RejoinRequest pending = null;
            if (_room?.RejoinQueue != null)
            {
                for (int i = 0; i < _room.RejoinQueue.Count; i++)
                {
                    RejoinRequest req = _room.RejoinQueue[i];
                    if (req != null && (string.IsNullOrEmpty(req.Status) || string.Equals(req.Status, "pending", StringComparison.OrdinalIgnoreCase)))
                    {
                        pending = req;
                        break;
                    }
                }
            }

            if (pending == null)
            {
                _activeVoteRequestId = null;
                _voteModalRoot.SetActive(false);
                return;
            }

            _activeVoteRequestId = pending.RequestId;
            string requesterName = pending.RequesterUser != null && !string.IsNullOrWhiteSpace(pending.RequesterUser.Name)
                ? pending.RequesterUser.Name
                : "A player";
            string targetName = !string.IsNullOrWhiteSpace(pending.TargetPlayerName)
                ? pending.TargetPlayerName
                : pending.TargetPlayerId;

            int humanCount = CountEligibleHumanVoters();
            int required = pending.RequiredApprovals > 0
                ? pending.RequiredApprovals
                : Mathf.Max(1, Mathf.CeilToInt(humanCount * 0.4f));
            int approvals = pending.Approvals != null ? pending.Approvals.Count : 0;
            int rejections = pending.Rejections != null ? pending.Rejections.Count : 0;

            _voteDetailText.text = $"{requesterName} requests to reclaim seat \"{targetName}\" using code {pending.RejoinCode}.";
            _voteProgressText.text = $"Approvals: {approvals} / {required} (40% human threshold)   â€¢   Rejections: {rejections}";

            bool alreadyVoted = !string.IsNullOrEmpty(_localPlayerId) &&
                                ((pending.Approvals != null && pending.Approvals.Contains(_localPlayerId)) ||
                                 (pending.Rejections != null && pending.Rejections.Contains(_localPlayerId)));

            _approveBtn.interactable = !alreadyVoted;
            _rejectBtn.interactable = !alreadyVoted;
            _voteModalRoot.SetActive(true);
        }

        private int CountEligibleHumanVoters()
        {
            if (_room?.GameState?.Players == null)
            {
                return 1;
            }

            int count = 0;
            foreach (PlayerState p in _room.GameState.Players.Values)
            {
                if (p == null || (p.IsBot ?? false))
                {
                    continue;
                }
                if (p.ConnectionStatus != PlayerConnectionStatus.disconnected &&
                    p.ConnectionStatus != PlayerConnectionStatus.left)
                {
                    count++;
                }
            }
            return Mathf.Max(1, count);
        }

        private async void SubmitRejoinRequest()
        {
            string roomCode = _roomCodeInput != null ? _roomCodeInput.text.Trim().ToUpperInvariant() : string.Empty;
            string rejoinCode = _rejoinCodeInput != null ? _rejoinCodeInput.text.Trim().ToUpperInvariant() : string.Empty;

            if (string.IsNullOrEmpty(roomCode) || string.IsNullOrEmpty(rejoinCode))
            {
                if (_rejoinStatusText != null)
                {
                    _rejoinStatusText.text = "Both Room Code and Seat Rejoin Code are required.";
                }
                return;
            }

            OnRejoinCodeSubmitted?.Invoke(roomCode, rejoinCode);

            if (_transport != null)
            {
                _submitRejoinBtn.interactable = false;
                if (_rejoinStatusText != null)
                {
                    _rejoinStatusText.text = "Submitting rejoin request...";
                }

                try
                {
                    UserProfile user = _localUser ?? new UserProfile
                    {
                        Id = !string.IsNullOrEmpty(_localPlayerId) ? _localPlayerId : Guid.NewGuid().ToString("N").Substring(0, 8),
                        Name = "Returning Hero"
                    };
                    RejoinRequest req = await _transport.RequestRejoin(roomCode, rejoinCode, user);
                    if (_rejoinStatusText != null)
                    {
                        _rejoinStatusText.text = req != null
                            ? $"Request sent for {req.TargetPlayerName}. Waiting for 40% table approval..."
                            : "Rejoin request submitted.";
                    }
                }
                catch (Exception ex)
                {
                    if (_rejoinStatusText != null)
                    {
                        _rejoinStatusText.text = ex.Message;
                    }
                }
                finally
                {
                    _submitRejoinBtn.interactable = true;
                }
            }
        }

        private async void CastVote(bool approve)
        {
            if (string.IsNullOrEmpty(_activeVoteRequestId))
            {
                return;
            }

            string voterId = !string.IsNullOrEmpty(_localPlayerId)
                ? _localPlayerId
                : (_transport != null ? _transport.LocalPlayerId : "local");

            _approveBtn.interactable = false;
            _rejectBtn.interactable = false;
            OnVoteSubmitted?.Invoke(_activeVoteRequestId, approve);

            if (_transport != null)
            {
                try
                {
                    await _transport.VoteRejoin(_activeVoteRequestId, voterId, approve);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RejoinVoteDialogView] Vote failed: {ex.Message}");
                }
            }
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
            Image img = go.GetComponent<Image>();
            img.color = color;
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

        private static TMP_InputField CreateInputField(string name, Transform parent, string placeholder, Color bg, Color fg)
        {
            GameObject go = CreatePanel(name, parent, bg);
            AddOutline(go, new Color(fg.r, fg.g, fg.b, 0.35f), 1f);

            GameObject textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            RectTransform taRect = textArea.GetComponent<RectTransform>();
            taRect.anchorMin = Vector2.zero;
            taRect.anchorMax = Vector2.one;
            taRect.offsetMin = new Vector2(12f, 6f);
            taRect.offsetMax = new Vector2(-12f, -6f);

            TMP_Text ph = CreateText("Placeholder", textArea.transform, placeholder, 14f, new Color(fg.r, fg.g, fg.b, 0.5f), TextAlignmentOptions.Left);
            StretchFull(ph.GetComponent<RectTransform>());

            TMP_Text txt = CreateText("Text", textArea.transform, "", 15f, fg, TextAlignmentOptions.Left);
            StretchFull(txt.GetComponent<RectTransform>());

            TMP_InputField input = go.AddComponent<TMP_InputField>();
            input.textViewport = taRect;
            input.textComponent = txt;
            input.placeholder = ph;
            return input;
        }
    }
}
