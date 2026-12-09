using System;
using System.Collections.Generic;
using Athanasia.Networking;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// Floating tabletop chat pill + expandable runtime chat panel with virtualized ListView
    /// and Submit Challenge Answer mode.
    /// </summary>
    public sealed class FloatingChatController
    {
        private readonly VisualElement _host;
        private readonly List<RuntimeChatMessage> _messages = new List<RuntimeChatMessage>();

        private Button _pillButton;
        private Label _unreadBadge;
        private VisualElement _panel;
        private Button _closeButton;
        private ListView _messageListView;
        private Toggle _answerModeToggle;
        private Label _answerModeLabel;
        private TextField _draftField;
        private Button _sendButton;

        private bool _isOpen;
        private int _unreadCount;
        private string _activeChallengeLabel;

        public bool IsOpen => _isOpen;

        /// <summary>
        /// Fired when the user submits a message: (text, kind ["chat"|"answer"], challengeLabel).
        /// </summary>
        public event Action<string, string, string> OnSendMessage;

        public FloatingChatController(VisualElement host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            Build();
        }

        private void Build()
        {
            _host.Clear();
            _host.pickingMode = PickingMode.Ignore;

            // Collapsed Pill
            _pillButton = new Button(OpenPanel);
            _pillButton.AddToClassList("gt-chat-pill");
            _pillButton.tooltip = "Open Table Chat";

            var pillIcon = new VisualElement();
            pillIcon.AddToClassList("icon-16");
            pillIcon.pickingMode = PickingMode.Ignore;
            UiIconHelper.SetIcon(pillIcon, "message-circle", new Color(0.784f, 0.573f, 0.227f));
            _pillButton.Add(pillIcon);

            var pillText = new Label("Chat");
            pillText.AddToClassList("gt-chat-pill-text");
            pillText.pickingMode = PickingMode.Ignore;
            _pillButton.Add(pillText);

            _unreadBadge = new Label("0");
            _unreadBadge.AddToClassList("gt-chat-unread");
            _unreadBadge.AddToClassList("font-mono");
            _unreadBadge.pickingMode = PickingMode.Ignore;
            _pillButton.Add(_unreadBadge);

            _host.Add(_pillButton);

            // Expanded Panel
            _panel = new VisualElement();
            _panel.AddToClassList("gt-chat-panel");
            _panel.style.display = DisplayStyle.None;

            // Header
            var header = new VisualElement();
            header.AddToClassList("gt-chat-header");

            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.alignItems = Align.Center;

            var hdrIcon = new VisualElement();
            hdrIcon.AddToClassList("icon-16");
            UiIconHelper.SetIcon(hdrIcon, "message-circle", new Color(0.784f, 0.573f, 0.227f));
            titleRow.Add(hdrIcon);

            var titleLbl = new Label("Table Chat");
            titleLbl.AddToClassList("gt-chat-title");
            titleLbl.AddToClassList("font-serif");
            titleRow.Add(titleLbl);

            var runtimePill = new Label("Runtime only");
            runtimePill.AddToClassList("gt-phase-pill");
            runtimePill.AddToClassList("font-mono");
            runtimePill.style.marginLeft = 8;
            titleRow.Add(runtimePill);

            header.Add(titleRow);

            _closeButton = new Button(ClosePanel);
            _closeButton.AddToClassList("btn-icon");
            var closeIcon = new VisualElement();
            closeIcon.AddToClassList("icon-16");
            closeIcon.pickingMode = PickingMode.Ignore;
            UiIconHelper.SetIcon(closeIcon, "x", new Color(0.659f, 0.624f, 0.569f));
            _closeButton.Add(closeIcon);
            header.Add(_closeButton);

            _panel.Add(header);

            // Virtualized ListView
            _messageListView = new ListView
            {
                itemsSource = _messages,
                selectionType = SelectionType.None,
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight,
                makeItem = MakeMessageRow,
                bindItem = BindMessageRow
            };
            _messageListView.AddToClassList("gt-chat-listview");
            _panel.Add(_messageListView);

            // Submit Challenge Answer mode row
            var modeRow = new VisualElement();
            modeRow.AddToClassList("gt-chat-mode-row");

            _answerModeToggle = new Toggle("Submit as Challenge Answer");
            _answerModeToggle.value = false;
            _answerModeToggle.style.color = new Color(0.957f, 0.929f, 0.882f);
            _answerModeToggle.style.fontSize = 11;
            _answerModeToggle.RegisterValueChangedCallback(_ => RefreshModeLabel());
            modeRow.Add(_answerModeToggle);

            _answerModeLabel = new Label("Chat");
            _answerModeLabel.AddToClassList("gt-phase-pill");
            _answerModeLabel.AddToClassList("font-mono");
            modeRow.Add(_answerModeLabel);

            _panel.Add(modeRow);

            // Input Row
            var inputRow = new VisualElement();
            inputRow.AddToClassList("gt-chat-input-row");

            _draftField = new TextField { maxLength = 240 };
            _draftField.AddToClassList("athanasia-input");
            _draftField.AddToClassList("gt-chat-input");
            _draftField.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    SubmitDraft();
                    evt.StopPropagation();
                }
            });
            inputRow.Add(_draftField);

            _sendButton = new Button(SubmitDraft) { text = "Send" };
            _sendButton.AddToClassList("btn-brass");
            _sendButton.style.minHeight = 40;
            _sendButton.style.paddingLeft = 14;
            _sendButton.style.paddingRight = 14;
            inputRow.Add(_sendButton);

            _panel.Add(inputRow);
            _host.Add(_panel);

            RefreshModeLabel();
        }

        public void SetActiveChallengeContext(string challengeLabel)
        {
            _activeChallengeLabel = challengeLabel;
            if (!string.IsNullOrEmpty(challengeLabel))
            {
                _answerModeToggle.value = true;
            }
            RefreshModeLabel();
        }

        public void ClearMessages()
        {
            _messages.Clear();
            _unreadCount = 0;
            UpdateUnreadBadge();
            _messageListView?.RefreshItems();
        }

        public void SetMessages(IEnumerable<RuntimeChatMessage> messages)
        {
            _messages.Clear();
            if (messages != null)
            {
                _messages.AddRange(messages);
            }
            _messageListView?.RefreshItems();
            ScrollToBottom();
        }

        public void AddMessage(RuntimeChatMessage msg)
        {
            if (msg == null) return;
            for (int i = 0; i < _messages.Count; i++)
            {
                if (_messages[i].Id == msg.Id && !string.IsNullOrEmpty(msg.Id))
                {
                    return;
                }
            }

            _messages.Add(msg);
            if (_messages.Count > 150)
            {
                _messages.RemoveAt(0);
            }

            if (!_isOpen)
            {
                _unreadCount++;
                UpdateUnreadBadge();
            }

            _messageListView?.RefreshItems();
            if (_isOpen)
            {
                ScrollToBottom();
            }
        }

        public void OpenPanel()
        {
            _isOpen = true;
            _unreadCount = 0;
            UpdateUnreadBadge();
            _pillButton.style.display = DisplayStyle.None;
            _panel.style.display = DisplayStyle.Flex;
            ScrollToBottom();
        }

        public void ClosePanel()
        {
            _isOpen = false;
            _panel.style.display = DisplayStyle.None;
            _pillButton.style.display = DisplayStyle.Flex;
        }

        private void RefreshModeLabel()
        {
            bool isAnswer = _answerModeToggle != null && _answerModeToggle.value;
            if (_answerModeLabel != null)
            {
                _answerModeLabel.text = isAnswer
                    ? (string.IsNullOrEmpty(_activeChallengeLabel) ? "ANSWER" : _activeChallengeLabel.ToUpperInvariant())
                    : "CHAT";
                _answerModeLabel.style.color = isAnswer
                    ? new Color(0.784f, 0.573f, 0.227f)
                    : new Color(0.659f, 0.624f, 0.569f);
            }
        }

        private void SubmitDraft()
        {
            string trimmed = _draftField?.value?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return;

            bool isAnswer = _answerModeToggle != null && _answerModeToggle.value;
            string kind = isAnswer ? "answer" : "chat";
            string label = isAnswer
                ? (string.IsNullOrEmpty(_activeChallengeLabel) ? "Challenge" : _activeChallengeLabel)
                : null;

            _draftField.value = string.Empty;
            OnSendMessage?.Invoke(trimmed, kind, label);
        }

        private void UpdateUnreadBadge()
        {
            if (_unreadBadge == null) return;
            if (_unreadCount <= 0)
            {
                _unreadBadge.style.display = DisplayStyle.None;
            }
            else
            {
                _unreadBadge.text = _unreadCount > 99 ? "99+" : _unreadCount.ToString();
                _unreadBadge.style.display = DisplayStyle.Flex;
            }
        }

        private void ScrollToBottom()
        {
            if (_messageListView != null && _messages.Count > 0)
            {
                _messageListView.ScrollToItem(_messages.Count - 1);
            }
        }

        private static VisualElement MakeMessageRow()
        {
            var card = new VisualElement();
            card.AddToClassList("gt-chat-msg");

            var hdr = new VisualElement();
            hdr.AddToClassList("gt-chat-msg-header");

            var senderRow = new VisualElement();
            senderRow.style.flexDirection = FlexDirection.Row;
            senderRow.style.alignItems = Align.Center;

            var dot = new VisualElement { name = "dot" };
            dot.style.width = 8;
            dot.style.height = 8;
            dot.style.borderTopLeftRadius = 4;
            dot.style.borderTopRightRadius = 4;
            dot.style.borderBottomLeftRadius = 4;
            dot.style.borderBottomRightRadius = 4;
            dot.style.marginRight = 6;
            senderRow.Add(dot);

            var sender = new Label { name = "sender" };
            sender.AddToClassList("gt-chat-msg-sender");
            senderRow.Add(sender);

            var gmBadge = new Label("GM") { name = "gm" };
            gmBadge.AddToClassList("pill");
            gmBadge.AddToClassList("pill--jade");
            gmBadge.style.marginLeft = 6;
            gmBadge.style.fontSize = 9;
            senderRow.Add(gmBadge);

            hdr.Add(senderRow);

            var time = new Label { name = "time" };
            time.AddToClassList("gt-chat-msg-time");
            time.AddToClassList("font-mono");
            hdr.Add(time);

            card.Add(hdr);

            var answerTag = new Label { name = "answerTag" };
            answerTag.AddToClassList("gt-chat-msg-answer-tag");
            answerTag.AddToClassList("font-mono");
            card.Add(answerTag);

            var body = new Label { name = "body" };
            body.AddToClassList("gt-chat-msg-body");
            card.Add(body);

            return card;
        }

        private void BindMessageRow(VisualElement element, int index)
        {
            if (index < 0 || index >= _messages.Count) return;
            RuntimeChatMessage msg = _messages[index];
            bool isAnswer = string.Equals(msg.Kind, "answer", StringComparison.OrdinalIgnoreCase);

            element.EnableInClassList("gt-chat-msg--answer", isAnswer);

            var dot = element.Q<VisualElement>("dot");
            if (dot != null)
            {
                Color c = ColorUtility.TryParseHtmlString(msg.SenderColor, out Color parsed)
                    ? parsed
                    : new Color(0.784f, 0.573f, 0.227f);
                dot.style.backgroundColor = c;
            }

            var sender = element.Q<Label>("sender");
            if (sender != null) sender.text = msg.SenderName ?? "Adventurer";

            var gm = element.Q<Label>("gm");
            if (gm != null) gm.style.display = (msg.IsGM == true) ? DisplayStyle.Flex : DisplayStyle.None;

            var time = element.Q<Label>("time");
            if (time != null) time.text = msg.Timestamp ?? string.Empty;

            var answerTag = element.Q<Label>("answerTag");
            if (answerTag != null)
            {
                answerTag.style.display = isAnswer ? DisplayStyle.Flex : DisplayStyle.None;
                answerTag.text = $"ANSWER • {msg.ChallengeLabel ?? "Challenge"}";
            }

            var body = element.Q<Label>("body");
            if (body != null) body.text = msg.Text ?? string.Empty;
        }
    }
}
