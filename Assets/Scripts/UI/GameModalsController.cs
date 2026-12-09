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
    /// Renders all interactive Tabletop modals: Pahiwatig Gate Deduction, Pagsubok, Huling Hamon,
    /// Sangga Reaction urgent banner, Huli Accusation, Anino Haunt, Host Options, Rules Reference,
    /// Exit Match Confirm, Secret Identity Peek, and Game Over.
    /// </summary>
    public sealed class GameModalsController
    {
        private readonly VisualElement _host;

        private string _activeKey = string.Empty;
        private Label _timerLabel;
        private VisualElement _timerBarFill;
        private VisualElement _submittedFeedBox;
        private Label _submittedFeedText;
        private Label _sanggaLabel;
        private Button _sanggaPlayBtn;

        public bool IsOpenHostModal { get; private set; }
        public bool IsOpenHuliModal { get; private set; }
        public bool IsOpenHauntModal { get; private set; }
        public bool IsOpenRulesModal { get; private set; }
        public bool IsOpenExitModal { get; private set; }
        public bool IsOpenSecretPeekModal { get; private set; }

        public bool HasBlockingModalOpen => !string.IsNullOrEmpty(_activeKey);

        public event Action<string, string> OnSubmitChallengeAnswer;
        public event Action<string, string, bool> OnSubmitGateAnswer;
        public event Action<bool> OnConfirmHostGateAnswer;
        public event Action<bool> OnConfirmPagsubokAnswer;
        public event Action<bool> OnSubmitHulingHamonAnswer;
        public event Action OnAcknowledgeGateTimeout;
        public event Action<string> OnConfirmHuli;
        public event Action<string> OnConfirmHaunt;
        public event Action<string> OnPlaySangga;
        public event Action<string> OnDeclineSangga;
        public event Action<HostOptions> OnUpdateHostOptions;
        public event Action<string> OnSetPlayerAsBot;
        public event Action<string> OnRemovePlayerFromBoard;
        public event Action OnRestartGame;
        public event Action OnConfirmExitMatch;

        public GameModalsController(VisualElement host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _host.pickingMode = PickingMode.Ignore;
        }

        public void OpenHostModal() { IsOpenHostModal = true; ForceRebuildNext(); }
        public void CloseHostModal() { IsOpenHostModal = false; ForceRebuildNext(); }
        public void OpenHuliModal() { IsOpenHuliModal = true; ForceRebuildNext(); }
        public void CloseHuliModal() { IsOpenHuliModal = false; ForceRebuildNext(); }
        public void OpenHauntModal() { IsOpenHauntModal = true; ForceRebuildNext(); }
        public void CloseHauntModal() { IsOpenHauntModal = false; ForceRebuildNext(); }
        public void OpenRulesModal() { IsOpenRulesModal = true; ForceRebuildNext(); }
        public void CloseRulesModal() { IsOpenRulesModal = false; ForceRebuildNext(); }
        public void OpenExitModal() { IsOpenExitModal = true; ForceRebuildNext(); }
        public void CloseExitModal() { IsOpenExitModal = false; ForceRebuildNext(); }
        public void OpenSecretPeekModal() { IsOpenSecretPeekModal = true; ForceRebuildNext(); }
        public void CloseSecretPeekModal() { IsOpenSecretPeekModal = false; ForceRebuildNext(); }

        private void ForceRebuildNext()
        {
            _activeKey = "__dirty__";
        }

        public void Render(
            GameState state,
            bool isHost,
            bool isDedicatedGM,
            string gmMode,
            bool isRoomMatch,
            string roomCode,
            string hostPlayerId,
            string effectivePlayerId,
            bool isMyTurn,
            RuntimeChatMessage latestChallengeAnswer)
        {
            if (state == null)
            {
                ClearModal();
                return;
            }

            bool canManageMatch = isHost || isDedicatedGM;
            bool canAdjudicate = string.Equals(gmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase)
                ? isDedicatedGM
                : (isMyTurn || isHost);

            // Priority order matching GameModals.tsx
            string nextKey = DetermineModalKey(state, canManageMatch);

            if (nextKey == _activeKey)
            {
                UpdateLiveDynamicFields(state, latestChallengeAnswer);
                return;
            }

            _activeKey = nextKey;
            _host.Clear();
            _timerLabel = null;
            _timerBarFill = null;
            _submittedFeedBox = null;
            _submittedFeedText = null;
            _sanggaLabel = null;
            _sanggaPlayBtn = null;

            if (string.IsNullOrEmpty(nextKey))
            {
                _host.pickingMode = PickingMode.Ignore;
                return;
            }

            // Sangga is an urgent non-fullscreen banner at bottom-center, others use backdrop
            if (nextKey.StartsWith("sangga:", StringComparison.Ordinal))
            {
                _host.pickingMode = PickingMode.Ignore;
                BuildSanggaBanner(state, isHost, effectivePlayerId, isMyTurn);
                return;
            }

            _host.pickingMode = PickingMode.Position;

            if (nextKey.StartsWith("gameover:", StringComparison.Ordinal))
            {
                BuildGameOverModal(state, canManageMatch, isRoomMatch);
            }
            else if (nextKey.StartsWith("gate:", StringComparison.Ordinal))
            {
                BuildGateModal(state, isDedicatedGM, canManageMatch, gmMode, isMyTurn, latestChallengeAnswer);
            }
            else if (nextKey.StartsWith("pagsubok:", StringComparison.Ordinal))
            {
                BuildPagsubokModal(state, isDedicatedGM, canAdjudicate, gmMode, isMyTurn, latestChallengeAnswer);
            }
            else if (nextKey.StartsWith("hulinghamon:", StringComparison.Ordinal))
            {
                BuildHulingHamonModal(state, isDedicatedGM, canAdjudicate, gmMode, isMyTurn, latestChallengeAnswer);
            }
            else if (nextKey == "huli")
            {
                BuildHuliModal(state);
            }
            else if (nextKey == "haunt")
            {
                BuildHauntModal(state);
            }
            else if (nextKey == "host")
            {
                BuildHostModal(state, isDedicatedGM, isHost, hostPlayerId, effectivePlayerId);
            }
            else if (nextKey == "exit")
            {
                string rejoin = !string.IsNullOrEmpty(effectivePlayerId) &&
                                state.Players != null &&
                                state.Players.TryGetValue(effectivePlayerId, out PlayerState lp)
                    ? lp.RejoinCode
                    : null;
                BuildExitModal(roomCode, rejoin);
            }
            else if (nextKey == "rules")
            {
                BuildRulesModal();
            }
            else if (nextKey == "peek")
            {
                PlayerState localP = !string.IsNullOrEmpty(effectivePlayerId) &&
                                     state.Players != null &&
                                     state.Players.TryGetValue(effectivePlayerId, out PlayerState found)
                    ? found
                    : null;
                BuildSecretPeekModal(localP);
            }
        }

        private string DetermineModalKey(GameState state, bool canManageMatch)
        {
            if (string.Equals(state.Status, "ended", StringComparison.OrdinalIgnoreCase) && state.Winner != null)
                return $"gameover:{state.Winner.PlayerId}";
            if (state.SanggaWindow != null)
                return $"sangga:{state.SanggaWindow.Id}";
            if (state.Phase == GamePhase.GATE_DEDUCTION && state.ActiveGateAttempt != null)
                return $"gate:{state.ActiveGateAttempt.GateId}:{state.ActiveGateAttempt.PahiwatigCard?.Id}:{(state.ActiveGateAttempt.HasTimedOut == true ? 1 : 0)}";
            if (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null)
                return $"pagsubok:{state.ActivePagsubok.Card?.Id}:{(state.ActivePagsubok.HasTimedOut == true ? 1 : 0)}";
            if (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null)
                return $"hulinghamon:{state.ActiveHulingHamon.Card?.Id}:{(state.ActiveHulingHamon.HasTimedOut == true ? 1 : 0)}";
            if (IsOpenHuliModal) return "huli";
            if (IsOpenHauntModal) return "haunt";
            if (IsOpenHostModal && canManageMatch) return "host";
            if (IsOpenExitModal) return "exit";
            if (IsOpenRulesModal) return "rules";
            if (IsOpenSecretPeekModal) return "peek";
            return string.Empty;
        }

        private void ClearModal()
        {
            _activeKey = string.Empty;
            _host.Clear();
            _host.pickingMode = PickingMode.Ignore;
        }

        private void UpdateLiveDynamicFields(GameState state, RuntimeChatMessage latestAnswer)
        {
            if (state.Phase == GamePhase.GATE_DEDUCTION && state.ActiveGateAttempt != null)
            {
                ActiveGateAttempt att = state.ActiveGateAttempt;
                int total = Mathf.Max(1, state.HostOptions?.PahiwatigTimerSeconds ?? 45);
                UpdateTimerUI(att.RemainingSec, total, 10);
                UpdateSubmittedFeed(att.SubmittedAnswerText ?? latestAnswer?.Text);
            }
            else if (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null)
            {
                ActivePagsubok pag = state.ActivePagsubok;
                int total = Mathf.Max(1, state.HostOptions?.PagsubokTimerSeconds ?? 30);
                UpdateTimerUI(pag.RemainingSec, total, 5);
                UpdateSubmittedFeed(pag.SubmittedAnswerText ?? latestAnswer?.Text);
            }
            else if (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null)
            {
                ActiveHulingHamon hh = state.ActiveHulingHamon;
                int total = Mathf.Max(1, state.HostOptions?.HulingHamonTimerSeconds ?? 60);
                UpdateTimerUI(hh.RemainingSec, total, 10);
                UpdateSubmittedFeed(hh.SubmittedAnswerText ?? latestAnswer?.Text);
            }
            else if (state.SanggaWindow != null && _sanggaLabel != null)
            {
                int sec = Mathf.Max(1, Mathf.CeilToInt((state.SanggaWindow.TimeoutMs > 0 ? state.SanggaWindow.TimeoutMs : 15000) / 1000f));
                _sanggaLabel.text = $"{sec}s";
                if (_sanggaPlayBtn != null) _sanggaPlayBtn.text = $"Play Sangga ({sec}s)";
            }
        }

        private void UpdateTimerUI(int remainingSec, int totalSec, int urgentThreshold)
        {
            if (_timerLabel != null)
            {
                _timerLabel.text = $"{remainingSec}s";
                _timerLabel.style.color = remainingSec <= urgentThreshold
                    ? new Color(0.722f, 0.290f, 0.196f)
                    : new Color(0.784f, 0.573f, 0.227f);
            }
            if (_timerBarFill != null)
            {
                float pct = Mathf.Clamp01((float)remainingSec / Mathf.Max(1, totalSec)) * 100f;
                _timerBarFill.style.width = new Length(pct, LengthUnit.Percent);
                _timerBarFill.EnableInClassList("gt-timer-bar-fill--urgent", remainingSec <= urgentThreshold);
            }
        }

        private void UpdateSubmittedFeed(string text)
        {
            if (_submittedFeedBox == null || _submittedFeedText == null) return;
            if (string.IsNullOrEmpty(text))
            {
                _submittedFeedBox.style.display = DisplayStyle.None;
            }
            else
            {
                _submittedFeedBox.style.display = DisplayStyle.Flex;
                _submittedFeedText.text = $"\"{text}\"";
            }
        }

        private (VisualElement card, VisualElement body, VisualElement footer) CreateModalShell(
            string title,
            string subtitle,
            string accentClass,
            int initialSec = -1,
            Action onClose = null)
        {
            var backdrop = new VisualElement();
            backdrop.AddToClassList("modal-backdrop");

            var card = new VisualElement();
            card.AddToClassList("modal-card");

            var accent = new VisualElement();
            accent.AddToClassList("gt-modal-accent");
            if (!string.IsNullOrEmpty(accentClass)) accent.AddToClassList(accentClass);
            card.Add(accent);

            var hdr = new VisualElement();
            hdr.AddToClassList("gt-modal-header");

            var titleCol = new VisualElement();
            titleCol.style.flexGrow = 1;
            titleCol.style.minWidth = 0;

            var titleLbl = new Label(title);
            titleLbl.AddToClassList("gt-modal-title");
            titleLbl.AddToClassList("font-serif");
            titleCol.Add(titleLbl);

            if (!string.IsNullOrEmpty(subtitle))
            {
                var subLbl = new Label(subtitle);
                subLbl.AddToClassList("gt-modal-subtitle");
                titleCol.Add(subLbl);
            }

            hdr.Add(titleCol);

            if (initialSec >= 0)
            {
                _timerLabel = new Label($"{initialSec}s");
                _timerLabel.AddToClassList("gt-phase-pill");
                _timerLabel.AddToClassList("font-mono");
                _timerLabel.style.fontSize = 12;
                _timerLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                hdr.Add(_timerLabel);
            }

            if (onClose != null)
            {
                var closeBtn = new Button(onClose);
                closeBtn.AddToClassList("btn-icon");
                closeBtn.style.marginLeft = 8;
                var xIcon = new VisualElement();
                xIcon.AddToClassList("icon-16");
                xIcon.pickingMode = PickingMode.Ignore;
                UiIconHelper.SetIcon(xIcon, "x", new Color(0.659f, 0.624f, 0.569f));
                closeBtn.Add(xIcon);
                hdr.Add(closeBtn);
            }

            card.Add(hdr);

            var body = new ScrollView(ScrollViewMode.Vertical);
            body.AddToClassList("gt-modal-body");

            if (initialSec >= 0)
            {
                var track = new VisualElement();
                track.AddToClassList("gt-timer-bar-track");
                _timerBarFill = new VisualElement();
                _timerBarFill.AddToClassList("gt-timer-bar-fill");
                track.Add(_timerBarFill);
                body.Add(track);
            }

            card.Add(body);

            var footer = new VisualElement();
            footer.AddToClassList("gt-modal-footer");
            card.Add(footer);

            backdrop.Add(card);
            _host.Add(backdrop);
            return (card, body, footer);
        }

        private void BuildGateModal(
            GameState state,
            bool isDedicatedGM,
            bool canManageMatch,
            string gmMode,
            bool isMyTurn,
            RuntimeChatMessage latestAnswer)
        {
            ActiveGateAttempt attempt = state.ActiveGateAttempt;
            bool isTimedOut = attempt.HasTimedOut == true || attempt.RemainingSec == 0;
            var (_, body, footer) = CreateModalShell(
                $"Guardian Gate {attempt.GateOrder}: Pahiwatig",
                "Group deduction to unlock this gate. Auto-fails at 0s.",
                null,
                attempt.RemainingSec);

            // Clue Card
            var clueBox = new VisualElement();
            clueBox.AddToClassList("inner-card");
            clueBox.style.paddingTop = 12;
            clueBox.style.paddingBottom = 12;
            clueBox.style.paddingLeft = 14;
            clueBox.style.paddingRight = 14;
            clueBox.style.marginBottom = 12;

            var clueHdr = new Label($"Pahiwatig Clue #{attempt.PahiwatigCard?.Id}");
            clueHdr.AddToClassList("font-mono");
            clueHdr.style.fontSize = 11;
            clueHdr.style.color = new Color(0.784f, 0.573f, 0.227f);
            clueHdr.style.marginBottom = 6;
            clueBox.Add(clueHdr);

            var clueQ = new Label($"\"{attempt.PahiwatigCard?.PrintedQuestion}\"");
            clueQ.AddToClassList("font-serif");
            clueQ.style.fontSize = 15;
            clueQ.style.color = new Color(0.957f, 0.929f, 0.882f);
            clueQ.style.whiteSpace = WhiteSpace.Normal;
            clueBox.Add(clueQ);

            if (isDedicatedGM && attempt.PahiwatigCard != null && attempt.PahiwatigCard.AnswerKey.HasValue)
            {
                var keyLbl = new Label($"GM Answer Key: {attempt.PahiwatigCard.AnswerKey}");
                keyLbl.AddToClassList("font-mono");
                keyLbl.style.fontSize = 11;
                keyLbl.style.color = new Color(0.298f, 0.651f, 0.494f);
                keyLbl.style.whiteSpace = WhiteSpace.Normal;
                keyLbl.style.marginTop = 8;
                clueBox.Add(keyLbl);
            }
            body.Add(clueBox);

            // Live Answer Feed
            body.Add(BuildLiveSubmittedFeedBox(attempt.SubmittedAnswerText ?? latestAnswer?.Text));

            if (isTimedOut)
            {
                var exp = new Label("Time Expired — Gate stays locked unless confirmed by GM/Host.");
                exp.AddToClassList("text-terracotta");
                exp.style.marginBottom = 10;
                body.Add(exp);

                if (!isDedicatedGM)
                {
                    var ack = new Button(() => OnAcknowledgeGateTimeout?.Invoke()) { text = "Accept & Continue" };
                    ack.AddToClassList("btn-terracotta");
                    ack.style.flexGrow = 1;
                    footer.Add(ack);
                }
            }
            else if (!isDedicatedGM && isMyTurn)
            {
                var nomLbl = new Label("Name the adventurer carrying this Sumpa:");
                nomLbl.AddToClassList("gt-field-label");
                body.Add(nomLbl);

                var choices = new List<string> { "-- Choose Adventurer --" };
                var ids = new List<string> { string.Empty };
                if (state.Players != null)
                {
                    foreach (PlayerState p in state.Players.Values)
                    {
                        choices.Add($"{StripBot(p.Name)} (ID: {p.RejoinCode})");
                        ids.Add(p.Id);
                    }
                }

                var dropdown = new DropdownField(choices, 0);
                dropdown.AddToClassList("gt-dropdown");
                dropdown.style.marginBottom = 10;
                body.Add(dropdown);

                var ansLbl = new Label("Or type your answer / explanation:");
                ansLbl.AddToClassList("gt-field-label");
                body.Add(ansLbl);

                var ansField = new TextField { maxLength = 240 };
                ansField.AddToClassList("athanasia-input");
                ansField.style.marginBottom = 10;
                body.Add(ansField);

                var submitBtn = new Button(() =>
                {
                    string nomId = dropdown.index > 0 && dropdown.index < ids.Count ? ids[dropdown.index] : null;
                    string txt = ansField.value?.Trim();
                    if (string.IsNullOrEmpty(nomId) && string.IsNullOrEmpty(txt)) return;

                    bool requireGm = string.Equals(gmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase) ||
                                     !string.Equals(attempt.PahiwatigCard?.KeyStatus, "tagged", StringComparison.OrdinalIgnoreCase) ||
                                     string.IsNullOrEmpty(nomId);

                    OnSubmitGateAnswer?.Invoke(nomId, txt, requireGm);
                    if (!string.IsNullOrEmpty(txt))
                    {
                        OnSubmitChallengeAnswer?.Invoke(txt, $"Gate {attempt.GateOrder} Pahiwatig");
                    }
                    ansField.value = string.Empty;
                })
                {
                    text = "Submit Pahiwatig"
                };
                submitBtn.AddToClassList("btn-brass");
                submitBtn.style.flexGrow = 1;
                footer.Add(submitBtn);
            }

            if (canManageMatch)
            {
                var ok = new Button(() => OnConfirmHostGateAnswer?.Invoke(true)) { text = "Confirm Correct" };
                ok.AddToClassList("btn-jade");
                ok.style.marginLeft = 6;
                footer.Add(ok);

                var no = new Button(() => OnConfirmHostGateAnswer?.Invoke(false)) { text = "Mark Incorrect" };
                no.AddToClassList("btn-ghost");
                no.style.marginLeft = 6;
                footer.Add(no);
            }

            if (footer.childCount == 0)
            {
                var wait = new Label("Waiting for active player or GM ruling...");
                wait.AddToClassList("text-ash");
                wait.style.fontSize = 12;
                footer.Add(wait);
            }
        }

        private void BuildPagsubokModal(
            GameState state,
            bool isDedicatedGM,
            bool canAdjudicate,
            string gmMode,
            bool isMyTurn,
            RuntimeChatMessage latestAnswer)
        {
            ActivePagsubok pag = state.ActivePagsubok;
            bool isTimedOut = pag.HasTimedOut == true || pag.RemainingSec == 0;
            var (_, body, footer) = CreateModalShell(
                "Pagsubok",
                "Answer correctly to draw 1 Biyaya card.",
                "gt-modal-accent--water",
                pag.RemainingSec);

            var promptBox = new VisualElement();
            promptBox.AddToClassList("inner-card");
            promptBox.style.paddingTop = 12;
            promptBox.style.paddingBottom = 12;
            promptBox.style.paddingLeft = 14;
            promptBox.style.paddingRight = 14;
            promptBox.style.marginBottom = 12;

            var promptLbl = new Label(pag.Card?.Prompt ?? string.Empty);
            promptLbl.AddToClassList("font-serif");
            promptLbl.style.fontSize = 15;
            promptLbl.style.color = new Color(0.957f, 0.929f, 0.882f);
            promptLbl.style.whiteSpace = WhiteSpace.Normal;
            promptBox.Add(promptLbl);

            if (isDedicatedGM && !string.IsNullOrEmpty(pag.Card?.SampleAnswer))
            {
                var key = new Label($"GM Answer Key: {pag.Card.SampleAnswer}");
                key.AddToClassList("font-mono");
                key.style.fontSize = 11;
                key.style.color = new Color(0.784f, 0.573f, 0.227f);
                key.style.whiteSpace = WhiteSpace.Normal;
                key.style.marginTop = 8;
                promptBox.Add(key);
            }
            else if (!isDedicatedGM && !string.IsNullOrEmpty(pag.Card?.SampleAnswer))
            {
                AddVerifierAnswerToggle(promptBox, pag.Card.SampleAnswer);
            }
            body.Add(promptBox);

            body.Add(BuildLiveSubmittedFeedBox(pag.SubmittedAnswerText ?? latestAnswer?.Text));

            if (!isDedicatedGM && isMyTurn && !isTimedOut)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginBottom = 10;

                var field = new TextField { maxLength = 240 };
                field.AddToClassList("athanasia-input");
                field.style.flexGrow = 1;
                field.style.marginRight = 8;
                row.Add(field);

                var send = new Button(() =>
                {
                    string txt = field.value?.Trim();
                    if (string.IsNullOrEmpty(txt)) return;
                    OnSubmitChallengeAnswer?.Invoke(txt, "Pagsubok");
                    field.value = string.Empty;
                })
                {
                    text = "Submit"
                };
                send.AddToClassList("btn-brass");
                row.Add(send);
                body.Add(row);
            }

            if (canAdjudicate)
            {
                var ok = new Button(() => OnConfirmPagsubokAnswer?.Invoke(true)) { text = "Correct (Draw 1 Biyaya)" };
                ok.AddToClassList("btn-jade");
                ok.style.flexGrow = 1;
                ok.style.marginRight = 6;
                footer.Add(ok);

                var no = new Button(() => OnConfirmPagsubokAnswer?.Invoke(false)) { text = isTimedOut ? "Accept Failure" : "Incorrect" };
                no.AddToClassList(isTimedOut ? "btn-terracotta" : "btn-ghost");
                no.style.flexGrow = 1;
                footer.Add(no);
            }
            else if (isTimedOut && isMyTurn)
            {
                var fail = new Button(() => OnConfirmPagsubokAnswer?.Invoke(false)) { text = "Accept Failure & Continue" };
                fail.AddToClassList("btn-terracotta");
                fail.style.flexGrow = 1;
                footer.Add(fail);
            }
            else
            {
                var wait = new Label(string.Equals(gmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase)
                    ? "Waiting for Dedicated GM ruling..."
                    : "Waiting for answer confirmation...");
                wait.AddToClassList("text-ash");
                wait.style.fontSize = 12;
                footer.Add(wait);
            }
        }

        private void BuildHulingHamonModal(
            GameState state,
            bool isDedicatedGM,
            bool canAdjudicate,
            string gmMode,
            bool isMyTurn,
            RuntimeChatMessage latestAnswer)
        {
            ActiveHulingHamon hh = state.ActiveHulingHamon;
            bool isTimedOut = hh.HasTimedOut == true || hh.RemainingSec == 0;
            var (_, body, footer) = CreateModalShell(
                "Huling Hamon at Aetherya",
                "First adventurer to answer correctly wins the match.",
                null,
                hh.RemainingSec);

            var promptBox = new VisualElement();
            promptBox.AddToClassList("inner-card");
            promptBox.style.paddingTop = 12;
            promptBox.style.paddingBottom = 12;
            promptBox.style.paddingLeft = 14;
            promptBox.style.paddingRight = 14;
            promptBox.style.marginBottom = 12;

            var promptLbl = new Label(hh.Card?.Prompt ?? string.Empty);
            promptLbl.AddToClassList("font-serif");
            promptLbl.style.fontSize = 15;
            promptLbl.style.color = new Color(0.957f, 0.929f, 0.882f);
            promptLbl.style.whiteSpace = WhiteSpace.Normal;
            promptBox.Add(promptLbl);

            if (isDedicatedGM && !string.IsNullOrEmpty(hh.Card?.SampleAnswer))
            {
                var key = new Label($"GM Answer Key: {hh.Card.SampleAnswer}");
                key.AddToClassList("font-mono");
                key.style.fontSize = 11;
                key.style.color = new Color(0.784f, 0.573f, 0.227f);
                key.style.whiteSpace = WhiteSpace.Normal;
                key.style.marginTop = 8;
                promptBox.Add(key);
            }
            else if (!isDedicatedGM && !string.IsNullOrEmpty(hh.Card?.SampleAnswer))
            {
                AddVerifierAnswerToggle(promptBox, hh.Card.SampleAnswer);
            }
            body.Add(promptBox);

            body.Add(BuildLiveSubmittedFeedBox(hh.SubmittedAnswerText ?? latestAnswer?.Text));

            if (!isDedicatedGM && isMyTurn && !isTimedOut)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginBottom = 10;

                var field = new TextField { maxLength = 240 };
                field.AddToClassList("athanasia-input");
                field.style.flexGrow = 1;
                field.style.marginRight = 8;
                row.Add(field);

                var send = new Button(() =>
                {
                    string txt = field.value?.Trim();
                    if (string.IsNullOrEmpty(txt)) return;
                    OnSubmitChallengeAnswer?.Invoke(txt, "Huling Hamon");
                    field.value = string.Empty;
                })
                {
                    text = "Submit"
                };
                send.AddToClassList("btn-brass");
                row.Add(send);
                body.Add(row);
            }

            if (canAdjudicate)
            {
                var ok = new Button(() => OnSubmitHulingHamonAnswer?.Invoke(true)) { text = "Correct (Win Match)" };
                ok.AddToClassList("btn-brass");
                ok.style.flexGrow = 1;
                ok.style.marginRight = 6;
                footer.Add(ok);

                var no = new Button(() => OnSubmitHulingHamonAnswer?.Invoke(false)) { text = isTimedOut ? "Accept Failure" : "Incorrect" };
                no.AddToClassList(isTimedOut ? "btn-terracotta" : "btn-ghost");
                no.style.flexGrow = 1;
                footer.Add(no);
            }
            else if (isTimedOut && isMyTurn)
            {
                var fail = new Button(() => OnSubmitHulingHamonAnswer?.Invoke(false)) { text = "Accept Failure & Continue" };
                fail.AddToClassList("btn-terracotta");
                fail.style.flexGrow = 1;
                footer.Add(fail);
            }
            else
            {
                var wait = new Label(string.Equals(gmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase)
                    ? "Waiting for Dedicated GM ruling..."
                    : "Waiting for Huling Hamon confirmation...");
                wait.AddToClassList("text-ash");
                wait.style.fontSize = 12;
                footer.Add(wait);
            }
        }

        private static void AddVerifierAnswerToggle(VisualElement promptBox, string sampleAnswer)
        {
            var keyLbl = new Label($"Verifier Answer Key: {sampleAnswer}");
            keyLbl.AddToClassList("font-mono");
            keyLbl.style.fontSize = 11;
            keyLbl.style.color = new Color(0.784f, 0.573f, 0.227f);
            keyLbl.style.whiteSpace = WhiteSpace.Normal;
            keyLbl.style.marginTop = 6;
            keyLbl.style.display = DisplayStyle.None;

            bool shown = false;
            var toggleBtn = new Button { text = "Reveal Answer Key (For Verifier)" };
            toggleBtn.AddToClassList("btn-ghost");
            toggleBtn.style.marginTop = 8;
            toggleBtn.style.fontSize = 11;
            toggleBtn.clicked += () =>
            {
                shown = !shown;
                keyLbl.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                toggleBtn.text = shown ? "Hide Answer Key" : "Reveal Answer Key (For Verifier)";
            };

            promptBox.Add(toggleBtn);
            promptBox.Add(keyLbl);
        }

        private void BuildSanggaBanner(GameState state, bool isHost, string effectivePlayerId, bool isMyTurn)
        {
            SanggaWindowState sw = state.SanggaWindow;
            PlayerState target = state.Players != null && state.Players.TryGetValue(sw.TargetPlayerId, out PlayerState tp) ? tp : null;
            bool isTargetUser = !string.IsNullOrEmpty(effectivePlayerId)
                ? string.Equals(effectivePlayerId, sw.TargetPlayerId, StringComparison.Ordinal)
                : (target != null && target.IsBot != true && isMyTurn);
            bool canControl = isTargetUser || (isHost && target?.IsBot == true);
            int sec = Mathf.Max(1, Mathf.CeilToInt((sw.TimeoutMs > 0 ? sw.TimeoutMs : 15000) / 1000f));

            var banner = new VisualElement();
            banner.AddToClassList("gt-sangga-banner");

            var hdr = new VisualElement();
            hdr.style.flexDirection = FlexDirection.Row;
            hdr.style.justifyContent = Justify.SpaceBetween;
            hdr.style.alignItems = Align.Center;
            hdr.style.marginBottom = 6;

            var title = new Label($"Threat: {sw.SourceDescription}");
            title.AddToClassList("font-serif");
            title.style.fontSize = 14;
            title.style.color = new Color(0.957f, 0.929f, 0.882f);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            hdr.Add(title);

            _sanggaLabel = new Label($"{sec}s");
            _sanggaLabel.AddToClassList("gt-phase-pill");
            _sanggaLabel.AddToClassList("font-mono");
            hdr.Add(_sanggaLabel);
            banner.Add(hdr);

            var desc = new Label(canControl
                ? "You hold a Sangga card. Block this effect?"
                : $"Waiting for {StripBot(target?.Name ?? "Target")} to react with Sangga...");
            desc.AddToClassList("text-ash");
            desc.style.fontSize = 12;
            desc.style.marginBottom = 10;
            banner.Add(desc);

            if (canControl)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;

                string targetPid = sw.TargetPlayerId;
                _sanggaPlayBtn = new Button(() => OnPlaySangga?.Invoke(targetPid)) { text = $"Play Sangga ({sec}s)" };
                _sanggaPlayBtn.AddToClassList("btn-brass");
                _sanggaPlayBtn.style.flexGrow = 1;
                _sanggaPlayBtn.style.marginRight = 8;
                row.Add(_sanggaPlayBtn);

                var declineBtn = new Button(() => OnDeclineSangga?.Invoke(targetPid)) { text = "Decline" };
                declineBtn.AddToClassList("btn-ghost");
                declineBtn.style.flexGrow = 1;
                row.Add(declineBtn);

                banner.Add(row);
            }

            _host.Add(banner);
        }

        private void BuildHuliModal(GameState state)
        {
            var (_, body, footer) = CreateModalShell(
                "HULI — Accuse the Anino",
                "Usable once per match.",
                "gt-modal-accent--crimson",
                -1,
                CloseHuliModal);

            var stakes = new Label("Stakes: If correct, the Anino is eliminated and you win immediately. If wrong, you return to the Starting Gate and forfeit HULI.");
            stakes.AddToClassList("text-parchment");
            stakes.style.fontSize = 12;
            stakes.style.marginBottom = 12;
            body.Add(stakes);

            var choices = new List<string> { "-- Select Suspect --" };
            var ids = new List<string> { string.Empty };
            if (state.Players != null)
            {
                foreach (PlayerState p in state.Players.Values)
                {
                    if (p.Id == state.ActivePlayerId) continue;
                    choices.Add($"{StripBot(p.Name)} (Space #{p.Position})");
                    ids.Add(p.Id);
                }
            }

            var dd = new DropdownField("Who do you accuse?", choices, 0);
            dd.AddToClassList("gt-dropdown");
            body.Add(dd);

            var cancel = new Button(CloseHuliModal) { text = "Cancel" };
            cancel.AddToClassList("btn-ghost");
            cancel.style.marginRight = 8;
            footer.Add(cancel);

            var confirm = new Button(() =>
            {
                if (dd.index <= 0 || dd.index >= ids.Count) return;
                string suspect = ids[dd.index];
                CloseHuliModal();
                OnConfirmHuli?.Invoke(suspect);
            })
            {
                text = "Confirm HULI"
            };
            confirm.AddToClassList("btn-terracotta");
            footer.Add(confirm);
        }

        private void BuildHauntModal(GameState state)
        {
            var (_, body, footer) = CreateModalShell(
                "Anino Haunt",
                "Force a chosen adventurer to skip 2 turns.",
                "gt-modal-accent--crimson",
                -1,
                CloseHauntModal);

            var hint = new Label("Target any adventurer (or yourself). The public chronicle keeps your identity hidden.");
            hint.AddToClassList("text-ash");
            hint.style.fontSize = 12;
            hint.style.marginBottom = 12;
            body.Add(hint);

            var choices = new List<string> { "-- Select Adventurer --" };
            var ids = new List<string> { string.Empty };
            if (state.Players != null)
            {
                foreach (PlayerState p in state.Players.Values)
                {
                    string suffix = p.Id == state.ActivePlayerId ? " (Yourself)" : string.Empty;
                    choices.Add($"{StripBot(p.Name)}{suffix}");
                    ids.Add(p.Id);
                }
            }

            var dd = new DropdownField("Select Haunt Target", choices, 0);
            dd.AddToClassList("gt-dropdown");
            body.Add(dd);

            var cancel = new Button(CloseHauntModal) { text = "Cancel" };
            cancel.AddToClassList("btn-ghost");
            cancel.style.marginRight = 8;
            footer.Add(cancel);

            var confirm = new Button(() =>
            {
                if (dd.index <= 0 || dd.index >= ids.Count) return;
                string target = ids[dd.index];
                CloseHauntModal();
                OnConfirmHaunt?.Invoke(target);
            })
            {
                text = "Cast Haunt"
            };
            confirm.AddToClassList("btn-terracotta");
            footer.Add(confirm);
        }

        private void BuildHostModal(
            GameState state,
            bool isDedicatedGM,
            bool isHost,
            string hostPlayerId,
            string effectivePlayerId)
        {
            var (_, body, footer) = CreateModalShell(
                isDedicatedGM ? "GM & Host Control Panel" : "Host Admin Settings",
                isDedicatedGM ? "Match timers & seat controls" : "Spoiler-free match settings & seat controls",
                null,
                -1,
                CloseHostModal);

            // Player Seats
            var seatsHdr = new Label("PLAYER SEATS & REJOIN IDS");
            seatsHdr.AddToClassList("gt-field-label");
            seatsHdr.AddToClassList("font-mono");
            body.Add(seatsHdr);

            int totalPlayers = state.Players?.Count ?? 0;
            if (state.SeatOrder != null && state.Players != null)
            {
                for (int i = 0; i < state.SeatOrder.Count; i++)
                {
                    if (!state.Players.TryGetValue(state.SeatOrder[i], out PlayerState p) || p == null) continue;
                    bool isHostSeat = (!string.IsNullOrEmpty(hostPlayerId) && (p.Id == hostPlayerId || p.ControlledByUserId == hostPlayerId)) ||
                                      (!isDedicatedGM && isHost && p.Id == effectivePlayerId);

                    var row = new VisualElement();
                    row.AddToClassList("gt-player-row");
                    row.style.marginBottom = 6;

                    var info = new Label($"{StripBot(p.Name)} • ID: {p.RejoinCode} • Sp #{p.Position}");
                    info.AddToClassList("text-parchment");
                    info.style.fontSize = 12;
                    info.style.flexGrow = 1;
                    row.Add(info);

                    if (!isHostSeat)
                    {
                        string pid = p.Id;
                        if (p.IsBot != true)
                        {
                            var botBtn = new Button(() => OnSetPlayerAsBot?.Invoke(pid)) { text = "Set Bot" };
                            botBtn.AddToClassList("btn-ghost");
                            botBtn.AddToClassList("gt-banner-btn");
                            row.Add(botBtn);
                        }
                        if (totalPlayers > 2)
                        {
                            var kickBtn = new Button(() => OnRemovePlayerFromBoard?.Invoke(pid)) { text = "Kick" };
                            kickBtn.AddToClassList("btn-terracotta");
                            kickBtn.AddToClassList("gt-banner-btn");
                            row.Add(kickBtn);
                        }
                    }
                    body.Add(row);
                }
            }

            // Timer & Rule Settings
            HostOptions opts = state.HostOptions ?? new HostOptions();
            var clockField = new IntegerField("Game Clock (min)") { value = opts.ClockLengthMinutes };
            var pahField = new IntegerField("Pahiwatig Timer (sec)") { value = opts.PahiwatigTimerSeconds };
            var pagField = new IntegerField("Pagsubok Timer (sec)") { value = opts.PagsubokTimerSeconds };
            var hhField = new IntegerField("Huling Hamon Timer (sec)") { value = opts.HulingHamonTimerSeconds };
            var sanField = new IntegerField("Sangga Reaction Timer (sec)") { value = opts.SanggaReactionTimerSeconds };
            var lockHuli = new Toggle("Lock HULI Until First Gate") { value = opts.LockHuliUntilFirstGate };
            var wrongHuli = new Toggle("Wrong HULI Reveals Role") { value = opts.WrongHuliRevealsRole };
            var autoBot = new Toggle("Auto Bot Turns") { value = opts.AutoBotTurns };

            body.Add(clockField);
            body.Add(pahField);
            body.Add(pagField);
            body.Add(hhField);
            body.Add(sanField);
            body.Add(lockHuli);
            body.Add(wrongHuli);
            body.Add(autoBot);

            var closeBtn = new Button(CloseHostModal) { text = "Close" };
            closeBtn.AddToClassList("btn-ghost");
            closeBtn.style.marginRight = 8;
            footer.Add(closeBtn);

            var applyBtn = new Button(() =>
            {
                OnUpdateHostOptions?.Invoke(new HostOptions
                {
                    ClockLengthMinutes = Mathf.Clamp(clockField.value, 5, 90),
                    PahiwatigTimerSeconds = Mathf.Clamp(pahField.value, 10, 180),
                    PagsubokTimerSeconds = Mathf.Clamp(pagField.value, 10, 180),
                    HulingHamonTimerSeconds = Mathf.Clamp(hhField.value, 15, 240),
                    SanggaReactionTimerSeconds = Mathf.Clamp(sanField.value, 5, 60),
                    LockHuliUntilFirstGate = lockHuli.value,
                    WrongHuliRevealsRole = wrongHuli.value,
                    AutoBotTurns = autoBot.value,
                    CardsPerTurnLimit = opts.CardsPerTurnLimit,
                    ChainedTriggerLimit = opts.ChainedTriggerLimit
                });
                CloseHostModal();
            })
            {
                text = "Apply Settings"
            };
            applyBtn.AddToClassList("btn-brass");
            footer.Add(applyBtn);
        }

        private void BuildRulesModal()
        {
            var (_, body, footer) = CreateModalShell(
                "ATHANASIA: Field Guide",
                "Core rules, win conditions, and turn sequence",
                null,
                -1,
                CloseRulesModal);

            AddRuleSection(body, "Win Conditions",
                "• Any adventurer (including the Anino): First to answer the Huling Hamon correctly at Aetherya.\n" +
                "• The Accuser: Play HULI and correctly name the Anino.\n" +
                "• The Anino: Outlast the match clock before anyone clears Aetherya.");

            AddRuleSection(body, "Turn Sequence",
                "1. Start of Turn: Consume an active skip counter, or retry an adjacent locked gate before rolling.\n" +
                "2. Roll: Roll 1d6.\n" +
                "3. Move: Advance along the path; movement stops before any locked gate or Aetherya.\n" +
                "4. Resolve Space: Clear a Pagsubok challenge for a Biyaya card, or resolve an automatic Kapalaran event.\n" +
                "5. Card Window: Play Biyaya cards or spend HULI.\n" +
                "6. End Turn: Pass play to the next adventurer.");

            AddRuleSection(body, "Key Rules & Rejoin",
                "• Pahiwatig Timer: Reaching 0s automatically fails the gate attempt with no penalty.\n" +
                "• Refresh & Rejoin: Rejoin from the Hub with your Rejoin ID via 40% human vote.\n" +
                "• HULI: Once per match — right wins immediately; wrong returns you to the Starting Gate.\n" +
                "• Anino Haunt: Gains 1 charge per unlocked gate and forces a victim to skip 2 turns unless blocked by Sangga.");

            var close = new Button(CloseRulesModal) { text = "Close" };
            close.AddToClassList("btn-brass");
            footer.Add(close);
        }

        private void BuildExitModal(string roomCode, string rejoinCode)
        {
            var (_, body, footer) = CreateModalShell(
                "Exit Match?",
                "Return to the Game Hub.",
                "gt-modal-accent--crimson",
                -1,
                CloseExitModal);

            if (!string.IsNullOrEmpty(roomCode) || !string.IsNullOrEmpty(rejoinCode))
            {
                var infoBox = new VisualElement();
                infoBox.AddToClassList("inner-card");
                infoBox.style.paddingTop = 10;
                infoBox.style.paddingBottom = 10;
                infoBox.style.paddingLeft = 12;
                infoBox.style.paddingRight = 12;
                infoBox.style.marginBottom = 10;
                infoBox.style.flexDirection = FlexDirection.Row;
                infoBox.style.justifyContent = Justify.SpaceBetween;
                infoBox.style.alignItems = Align.Center;

                var lbl = new Label($"Room: {roomCode ?? "—"}   •   Rejoin ID: {rejoinCode ?? "—"}");
                lbl.AddToClassList("font-mono");
                lbl.style.fontSize = 12;
                lbl.style.color = new Color(0.784f, 0.573f, 0.227f);
                infoBox.Add(lbl);

                var copyBtn = new Button(() =>
                {
                    GUIUtility.systemCopyBuffer = $"Room Code: {roomCode} | Rejoin ID: {rejoinCode}";
                })
                {
                    text = "Copy"
                };
                copyBtn.AddToClassList("btn-ghost");
                infoBox.Add(copyBtn);
                body.Add(infoBox);
            }

            var hint = new Label("Keep your Room Code and Rejoin ID if you plan to reclaim your seat via group vote. While away, the Host may assign your seat to a Bot.");
            hint.AddToClassList("text-ash");
            hint.style.fontSize = 12;
            body.Add(hint);

            var stay = new Button(CloseExitModal) { text = "Stay in Match" };
            stay.AddToClassList("btn-ghost");
            stay.style.marginRight = 8;
            footer.Add(stay);

            var exit = new Button(() =>
            {
                CloseExitModal();
                OnConfirmExitMatch?.Invoke();
            })
            {
                text = "Exit Match"
            };
            exit.AddToClassList("btn-terracotta");
            footer.Add(exit);
        }

        private void BuildGameOverModal(GameState state, bool canManageMatch, bool isRoomMatch)
        {
            GameWinner w = state.Winner;
            var (_, body, footer) = CreateModalShell(
                "Victory in Athanasia",
                $"{StripBot(w.PlayerName)} ({w.Role.ToString().ToUpperInvariant()})",
                null);

            var desc = new Label(w.Description ?? string.Empty);
            desc.AddToClassList("text-parchment");
            desc.style.fontSize = 13;
            body.Add(desc);

            if (canManageMatch || !isRoomMatch)
            {
                var again = new Button(() => OnRestartGame?.Invoke()) { text = "Play Again" };
                again.AddToClassList("btn-brass");
                again.style.marginRight = 8;
                footer.Add(again);
            }

            var hub = new Button(() => OnConfirmExitMatch?.Invoke()) { text = "Exit Hub" };
            hub.AddToClassList("btn-ghost");
            footer.Add(hub);
        }

        private void BuildSecretPeekModal(PlayerState localP)
        {
            if (localP == null)
            {
                CloseSecretPeekModal();
                return;
            }

            var (_, body, footer) = CreateModalShell(
                "Secret Identity",
                $"{StripBot(localP.Name)} • ID: {localP.RejoinCode}",
                null,
                -1,
                CloseSecretPeekModal);

            bool isAnino = localP.Role == PlayerRole.anino;
            AddRuleSection(body,
                isAnino ? "ANINO (The Saboteur)" : "ANINAG (The Seeker)",
                isAnino
                    ? "Run out the clock undiscovered, or win Huling Hamon first. Gain Haunt charges when crossing Guardian Gates."
                    : "Cooperate to unlock Guardian Gates while uncovering the Anino. Win by completing Huling Hamon or accusing the Anino with HULI.");

            SumpaCard sumpa = CardsDatabase.GetSumpa(localP.Sumpa);
            AddRuleSection(body,
                $"Your Sumpa: {localP.Sumpa}",
                $"\"{sumpa?.ClueText ?? "Secret clue unknown"}\"\n\nKeep this hidden — Pahiwatig clues at Guardian Gates point to players holding matching Sumpa identities.");

            var hide = new Button(CloseSecretPeekModal) { text = "Hide Secret Role" };
            hide.AddToClassList("btn-brass");
            footer.Add(hide);
        }

        private VisualElement BuildLiveSubmittedFeedBox(string initialText)
        {
            _submittedFeedBox = new VisualElement();
            _submittedFeedBox.style.paddingTop = 8;
            _submittedFeedBox.style.paddingBottom = 8;
            _submittedFeedBox.style.paddingLeft = 10;
            _submittedFeedBox.style.paddingRight = 10;
            _submittedFeedBox.style.borderTopLeftRadius = 10;
            _submittedFeedBox.style.borderTopRightRadius = 10;
            _submittedFeedBox.style.borderBottomLeftRadius = 10;
            _submittedFeedBox.style.borderBottomRightRadius = 10;
            _submittedFeedBox.style.backgroundColor = new Color(0.145f, 0.122f, 0.090f);
            _submittedFeedBox.style.borderTopWidth = 1;
            _submittedFeedBox.style.borderBottomWidth = 1;
            _submittedFeedBox.style.borderLeftWidth = 1;
            _submittedFeedBox.style.borderRightWidth = 1;
            Color c = new Color(0.784f, 0.573f, 0.227f, 0.65f);
            _submittedFeedBox.style.borderTopColor = c;
            _submittedFeedBox.style.borderBottomColor = c;
            _submittedFeedBox.style.borderLeftColor = c;
            _submittedFeedBox.style.borderRightColor = c;
            _submittedFeedBox.style.marginBottom = 10;

            var hdr = new Label("LIVE SUBMITTED ANSWER");
            hdr.AddToClassList("font-mono");
            hdr.style.fontSize = 10;
            hdr.style.color = new Color(0.784f, 0.573f, 0.227f);
            _submittedFeedBox.Add(hdr);

            _submittedFeedText = new Label();
            _submittedFeedText.style.fontSize = 13;
            _submittedFeedText.style.color = new Color(0.957f, 0.929f, 0.882f);
            _submittedFeedText.style.whiteSpace = WhiteSpace.Normal;
            _submittedFeedBox.Add(_submittedFeedText);

            UpdateSubmittedFeed(initialText);
            return _submittedFeedBox;
        }

        private static void AddRuleSection(VisualElement parent, string heading, string content)
        {
            var box = new VisualElement();
            box.AddToClassList("inner-card");
            box.style.paddingTop = 10;
            box.style.paddingBottom = 10;
            box.style.paddingLeft = 12;
            box.style.paddingRight = 12;
            box.style.marginBottom = 10;

            var h = new Label(heading);
            h.AddToClassList("font-serif");
            h.style.fontSize = 14;
            h.style.color = new Color(0.784f, 0.573f, 0.227f);
            h.style.unityFontStyleAndWeight = FontStyle.Bold;
            h.style.marginBottom = 4;
            box.Add(h);

            var c = new Label(content);
            c.AddToClassList("text-ash");
            c.style.fontSize = 12;
            c.style.whiteSpace = WhiteSpace.Normal;
            box.Add(c);

            parent.Add(box);
        }

        private static string StripBot(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Adventurer";
            return name.Replace("(Bot)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        }
    }
}
