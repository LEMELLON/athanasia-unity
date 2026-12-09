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
    /// Collapsible parchment chat drawer wired to IRoomTransport.SendChat and OnChatMessage
    /// with an unread message badge and challenge-answer formatting.
    /// </summary>
    public class FloatingChatView : MonoBehaviour
    {
        private const int MaxStoredMessages = 120;

        [SerializeField] private AthanasiaThemeSO theme;

        private IRoomTransport _transport;
        private readonly List<RuntimeChatMessage> _messages = new List<RuntimeChatMessage>();
        private readonly List<GameObject> _messageItems = new List<GameObject>();

        private string _localPlayerId = "local";
        private string _localPlayerName = "Hero";
        private string _localPlayerColor = "#10b981";
        private bool _localIsGm;
        private bool _isBuilt;
        private bool _isOpen;
        private int _unreadCount;

        // UI Elements
        private RectTransform _rootRect;
        private Button _collapsedToggleBtn;
        private GameObject _unreadBadgeGo;
        private TMP_Text _unreadBadgeText;

        private GameObject _drawerRoot;
        private Button _closeBtn;
        private ScrollRect _scrollRect;
        private RectTransform _contentRect;
        private GameObject _emptyStateGo;
        private TMP_InputField _draftInput;
        private Button _sendBtn;

        public bool IsOpen => _isOpen;
        public int UnreadCount => _unreadCount;
        public IReadOnlyList<RuntimeChatMessage> Messages => _messages;

        public event Action<string> OnSendText;
        public event Action<bool> OnOpenChanged;

        private void Awake()
        {
            EnsureBuilt(theme);
        }

        private void OnDestroy()
        {
            if (_transport != null)
            {
                _transport.OnChatMessage -= HandleIncomingChatMessage;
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
            _rootRect.anchorMin = new Vector2(0f, 0f);
            _rootRect.anchorMax = new Vector2(0f, 0f);
            _rootRect.pivot = new Vector2(0f, 0f);
            _rootRect.anchoredPosition = new Vector2(18f, 92f);
            _rootRect.sizeDelta = new Vector2(360f, 430f);

            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color backdropDark = theme != null ? theme.BackdropDark : new Color32(0x22, 0x19, 0x12, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);

            // 1. Collapsed Toggle Pill (>=44px)
            GameObject toggleGo = CreatePanel("ChatToggleBtn", _rootRect, backdropDark);
            RectTransform toggleRect = toggleGo.GetComponent<RectTransform>();
            toggleRect.anchorMin = new Vector2(0f, 0f);
            toggleRect.anchorMax = new Vector2(0f, 0f);
            toggleRect.pivot = new Vector2(0f, 0f);
            toggleRect.anchoredPosition = Vector2.zero;
            toggleRect.sizeDelta = new Vector2(128f, 46f);
            AddOutline(toggleGo, antiqueGold, 1.5f);

            _collapsedToggleBtn = toggleGo.AddComponent<Button>();
            _collapsedToggleBtn.targetGraphic = toggleGo.GetComponent<Image>();
            _collapsedToggleBtn.onClick.AddListener(() => SetOpen(true));

            TMP_Text toggleLabel = CreateText("Label", toggleGo.transform, "Chat", 15f, parchmentLight, TextAlignmentOptions.Center);
            toggleLabel.fontStyle = FontStyles.Bold;
            StretchFull(toggleLabel.GetComponent<RectTransform>());

            _unreadBadgeGo = CreatePanel("UnreadBadge", toggleGo.transform, antiqueGold);
            RectTransform badgeRect = _unreadBadgeGo.GetComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(1f, 1f);
            badgeRect.anchorMax = new Vector2(1f, 1f);
            badgeRect.pivot = new Vector2(0.5f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(-8f, -6f);
            badgeRect.sizeDelta = new Vector2(28f, 22f);
            _unreadBadgeText = CreateText("Count", _unreadBadgeGo.transform, "0", 12f, inkSepia, TextAlignmentOptions.Center);
            _unreadBadgeText.fontStyle = FontStyles.Bold;
            StretchFull(_unreadBadgeText.GetComponent<RectTransform>());
            _unreadBadgeGo.SetActive(false);

            // 2. Expanded Parchment Chat Drawer
            _drawerRoot = CreatePanel("ChatDrawer", _rootRect, parchmentLight);
            RectTransform drawerRect = _drawerRoot.GetComponent<RectTransform>();
            StretchFull(drawerRect);
            AddOutline(_drawerRoot, parchmentDark, 2f);

            VerticalLayoutGroup drawerLayout = _drawerRoot.AddComponent<VerticalLayoutGroup>();
            drawerLayout.childControlWidth = true;
            drawerLayout.childControlHeight = false;
            drawerLayout.childForceExpandWidth = true;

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

            TMP_Text titleText = CreateText("Title", header.transform, "Table Chat", 16f, parchmentLight, TextAlignmentOptions.Left);
            titleText.fontStyle = FontStyles.Bold;
            titleText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            TMP_Text runtimeTag = CreateText("RuntimeTag", header.transform, "Live", 11f, antiqueGold, TextAlignmentOptions.Center);
            runtimeTag.gameObject.AddComponent<LayoutElement>().minWidth = 36f;

            _closeBtn = CreateButton("CloseBtn", header.transform, "X", new Color(parchmentDark.r, parchmentDark.g, parchmentDark.b, 0.5f), parchmentLight, 15f);
            LayoutElement closeLe = _closeBtn.gameObject.AddComponent<LayoutElement>();
            closeLe.minWidth = 44f;
            closeLe.minHeight = 44f;
            _closeBtn.onClick.AddListener(() => SetOpen(false));

            // Scrollable Message List
            GameObject scrollGo = CreatePanel("MessagesScroll", _drawerRoot.transform, new Color(parchmentBase.r, parchmentBase.g, parchmentBase.b, 0.35f));
            LayoutElement scrollLe = scrollGo.AddComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 200f;

            _scrollRect = scrollGo.AddComponent<ScrollRect>();
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.movementType = ScrollRect.MovementType.Clamped;

            GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(scrollGo.transform, false);
            RectTransform vpRect = viewport.GetComponent<RectTransform>();
            StretchFull(vpRect);

            GameObject content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            _contentRect = content.GetComponent<RectTransform>();
            _contentRect.anchorMin = new Vector2(0f, 1f);
            _contentRect.anchorMax = new Vector2(1f, 1f);
            _contentRect.pivot = new Vector2(0.5f, 1f);
            _contentRect.offsetMin = Vector2.zero;
            _contentRect.offsetMax = Vector2.zero;

            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(10, 10, 10, 10);
            contentLayout.spacing = 8f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollRect.viewport = vpRect;
            _scrollRect.content = _contentRect;

            _emptyStateGo = CreateText("EmptyText", _contentRect, "No table messages yet. Challenge answers and chat appear here.", 13f, parchmentDark, TextAlignmentOptions.Center).gameObject;
            _emptyStateGo.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;

            // Input Footer
            GameObject footer = CreatePanel("Footer", _drawerRoot.transform, backdropDark);
            LayoutElement footerLe = footer.AddComponent<LayoutElement>();
            footerLe.minHeight = 58f;
            footerLe.preferredHeight = 58f;

            HorizontalLayoutGroup footerLayout = footer.AddComponent<HorizontalLayoutGroup>();
            footerLayout.padding = new RectOffset(8, 8, 7, 7);
            footerLayout.spacing = 8f;
            footerLayout.childAlignment = TextAnchor.MiddleCenter;
            footerLayout.childControlWidth = true;
            footerLayout.childControlHeight = true;
            footerLayout.childForceExpandWidth = false;

            _draftInput = CreateInputField("DraftInput", footer.transform, "Message or answer...", parchmentLight, inkSepia);
            _draftInput.characterLimit = 240;
            _draftInput.onSubmit.AddListener(_ => SubmitDraft());
            LayoutElement inputLe = _draftInput.gameObject.AddComponent<LayoutElement>();
            inputLe.flexibleWidth = 1f;
            inputLe.minHeight = 44f;

            _sendBtn = CreateButton("SendBtn", footer.transform, "Send", antiqueGold, inkSepia, 14f);
            LayoutElement sendLe = _sendBtn.gameObject.AddComponent<LayoutElement>();
            sendLe.minWidth = 68f;
            sendLe.minHeight = 44f;
            _sendBtn.onClick.AddListener(SubmitDraft);

            _drawerRoot.SetActive(false);
            _isBuilt = true;
        }

        public void BindTransport(IRoomTransport transport)
        {
            if (_transport != null)
            {
                _transport.OnChatMessage -= HandleIncomingChatMessage;
            }

            _transport = transport;
            if (_transport != null)
            {
                _transport.OnChatMessage += HandleIncomingChatMessage;
                if (!string.IsNullOrEmpty(_transport.LocalPlayerId))
                {
                    _localPlayerId = _transport.LocalPlayerId;
                }
            }
        }

        public void SetLocalIdentity(string playerId, string playerName, string playerColor, bool isGm)
        {
            if (!string.IsNullOrWhiteSpace(playerId)) _localPlayerId = playerId;
            if (!string.IsNullOrWhiteSpace(playerName)) _localPlayerName = playerName;
            if (!string.IsNullOrWhiteSpace(playerColor)) _localPlayerColor = playerColor;
            _localIsGm = isGm;
        }

        public void SetOpen(bool open)
        {
            EnsureBuilt(theme);
            _isOpen = open;
            _drawerRoot.SetActive(open);
            _collapsedToggleBtn.gameObject.SetActive(!open);

            if (open)
            {
                _unreadCount = 0;
                RefreshUnreadBadge();
                ScrollToBottom();
            }

            OnOpenChanged?.Invoke(_isOpen);
        }

        public void ToggleOpen()
        {
            SetOpen(!_isOpen);
        }

        public void AddMessage(RuntimeChatMessage msg)
        {
            if (msg == null)
            {
                return;
            }

            EnsureBuilt(theme);

            if (_messages.Count >= MaxStoredMessages)
            {
                _messages.RemoveAt(0);
                if (_messageItems.Count > 0)
                {
                    Destroy(_messageItems[0]);
                    _messageItems.RemoveAt(0);
                }
            }

            _messages.Add(msg);
            if (_emptyStateGo != null)
            {
                _emptyStateGo.SetActive(false);
            }

            CreateMessageBubble(msg);

            if (_isOpen)
            {
                _unreadCount = 0;
                ScrollToBottom();
            }
            else
            {
                _unreadCount++;
            }

            RefreshUnreadBadge();
        }

        public void ClearMessages()
        {
            _messages.Clear();
            for (int i = 0; i < _messageItems.Count; i++)
            {
                if (_messageItems[i] != null)
                {
                    Destroy(_messageItems[i]);
                }
            }
            _messageItems.Clear();
            _unreadCount = 0;
            RefreshUnreadBadge();
            if (_emptyStateGo != null)
            {
                _emptyStateGo.SetActive(true);
            }
        }

        private void HandleIncomingChatMessage(RuntimeChatMessage msg)
        {
            AddMessage(msg);
        }

        private void SubmitDraft()
        {
            if (_draftInput == null)
            {
                return;
            }

            string trimmed = _draftInput.text != null ? _draftInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(trimmed))
            {
                return;
            }

            _draftInput.text = string.Empty;
            OnSendText?.Invoke(trimmed);

            if (_transport != null)
            {
                var msg = new RuntimeChatMessage
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    RoomCode = _transport.CurrentRoom?.RoomCode ?? string.Empty,
                    SenderId = !string.IsNullOrEmpty(_transport.LocalPlayerId) ? _transport.LocalPlayerId : _localPlayerId,
                    SenderName = _localPlayerName,
                    SenderColor = _localPlayerColor,
                    IsGM = _localIsGm ? true : (bool?)null,
                    Text = trimmed,
                    Kind = "chat",
                    Timestamp = DateTime.Now.ToString("HH:mm")
                };
                _transport.SendChat(msg);
            }
        }

        private void RefreshUnreadBadge()
        {
            if (_unreadBadgeGo == null || _unreadBadgeText == null)
            {
                return;
            }

            bool show = !_isOpen && _unreadCount > 0;
            _unreadBadgeGo.SetActive(show);
            if (show)
            {
                _unreadBadgeText.text = _unreadCount > 99 ? "99+" : _unreadCount.ToString();
            }
        }

        private void CreateMessageBubble(RuntimeChatMessage msg)
        {
            Color parchmentBase = theme != null ? theme.ParchmentBase : new Color32(0xC9, 0xAA, 0x70, 0xFF);
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color inkSepia = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color antiqueGold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);

            bool isAnswer = string.Equals(msg.Kind, "answer", StringComparison.OrdinalIgnoreCase);
            Color bg = isAnswer
                ? new Color(antiqueGold.r, antiqueGold.g, antiqueGold.b, 0.28f)
                : new Color(parchmentBase.r, parchmentBase.g, parchmentBase.b, 0.5f);

            GameObject bubble = CreatePanel($"Msg_{_messages.Count}", _contentRect, bg);
            AddOutline(bubble, isAnswer ? antiqueGold : new Color(parchmentDark.r, parchmentDark.g, parchmentDark.b, 0.45f), 1f);

            VerticalLayoutGroup vLayout = bubble.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(10, 10, 6, 6);
            vLayout.spacing = 3f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            string senderHex = !string.IsNullOrWhiteSpace(msg.SenderColor) ? msg.SenderColor : "#2A1E14";
            string gmTag = (msg.IsGM ?? false) ? " [GM]" : string.Empty;
            string headerLine = $"<color={senderHex}><b>{msg.SenderName}</b></color>{gmTag}  <size=11><color=#6B5232>{msg.Timestamp}</color></size>";
            TMP_Text headerTxt = CreateText("Header", bubble.transform, headerLine, 13f, inkSepia, TextAlignmentOptions.Left);
            headerTxt.textWrappingMode = TextWrappingModes.Normal;

            if (isAnswer)
            {
                string label = string.IsNullOrWhiteSpace(msg.ChallengeLabel) ? "Challenge" : msg.ChallengeLabel;
                TMP_Text ansTag = CreateText("AnswerTag", bubble.transform, $"ANSWER â€¢ {label.ToUpperInvariant()}", 11f, parchmentDark, TextAlignmentOptions.Left);
                ansTag.fontStyle = FontStyles.Bold;
            }

            TMP_Text bodyTxt = CreateText("Body", bubble.transform, msg.Text ?? string.Empty, 13.5f, inkSepia, TextAlignmentOptions.Left);
            bodyTxt.textWrappingMode = TextWrappingModes.Normal;

            _messageItems.Add(bubble);
        }

        private void ScrollToBottom()
        {
            if (_scrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                _scrollRect.verticalNormalizedPosition = 0f;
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

        private static TMP_InputField CreateInputField(string name, Transform parent, string placeholder, Color bg, Color fg)
        {
            GameObject go = CreatePanel(name, parent, bg);
            GameObject textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            RectTransform taRect = textArea.GetComponent<RectTransform>();
            taRect.anchorMin = Vector2.zero;
            taRect.anchorMax = Vector2.one;
            taRect.offsetMin = new Vector2(10f, 4f);
            taRect.offsetMax = new Vector2(-10f, -4f);

            TMP_Text ph = CreateText("Placeholder", textArea.transform, placeholder, 13f, new Color(fg.r, fg.g, fg.b, 0.5f), TextAlignmentOptions.Left);
            StretchFull(ph.GetComponent<RectTransform>());

            TMP_Text txt = CreateText("Text", textArea.transform, "", 14f, fg, TextAlignmentOptions.Left);
            StretchFull(txt.GetComponent<RectTransform>());

            TMP_InputField input = go.AddComponent<TMP_InputField>();
            input.textViewport = taRect;
            input.textComponent = txt;
            input.placeholder = ph;
            return input;
        }
    }
}
