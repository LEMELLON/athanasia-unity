using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using Athanasia.Networking;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// GM Console (Dedicated GM with secret roles/Sumpa/answer keys) and
    /// Spoiler-Free Host Admin drawer (Playing-Host without spoilers).
    /// </summary>
    public sealed class GMDashboardController
    {
        private readonly VisualElement _host;

        public event Action<GameCommand> OnDispatchCommand;
        public event Action OnOpenHostSettings;

        public GMDashboardController(VisualElement host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
        }

        public void Render(
            GameState state,
            bool isDedicatedGM,
            RuntimeChatMessage latestChallengeAnswer)
        {
            _host.Clear();
            if (state == null) return;

            if (!isDedicatedGM)
            {
                RenderPlayingHost(state, latestChallengeAnswer);
            }
            else
            {
                RenderDedicatedGM(state, latestChallengeAnswer);
            }
        }

        private void RenderPlayingHost(GameState state, RuntimeChatMessage latestAnswer)
        {
            // Spoiler-Free Banner
            var banner = new VisualElement();
            banner.AddToClassList("gt-gm-card");
            var title = new Label("Spoiler-Free Host Admin");
            title.AddToClassList("font-serif");
            title.style.fontSize = 14;
            title.style.color = new Color(0.957f, 0.929f, 0.882f);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            banner.Add(title);

            var desc = new Label("Secret roles, Sumpa cards, and answer keys stay hidden while you play.");
            desc.AddToClassList("text-ash");
            desc.style.fontSize = 11;
            desc.style.marginTop = 4;
            banner.Add(desc);
            _host.Add(banner);

            // Quick Match Controls
            _host.Add(BuildMatchControlsGrid(state, includeForceNextTurn: false));

            // Live Challenge Confirmations (No Answer Keys)
            RenderLiveAdjudication(state, latestAnswer, showSecrets: false);

            // Disconnected Seats
            var discHeader = new Label("DISCONNECTED SEATS");
            discHeader.AddToClassList("gt-field-label");
            discHeader.AddToClassList("font-mono");
            _host.Add(discHeader);

            int totalPlayers = state.Players?.Count ?? 0;
            int discCount = 0;
            if (state.SeatOrder != null && state.Players != null)
            {
                for (int i = 0; i < state.SeatOrder.Count; i++)
                {
                    if (!state.Players.TryGetValue(state.SeatOrder[i], out PlayerState p) || p == null) continue;
                    if (p.IsBot == true) continue;
                    if (p.ConnectionStatus != PlayerConnectionStatus.disconnected &&
                        p.ConnectionStatus != PlayerConnectionStatus.left &&
                        p.ConnectionStatus != PlayerConnectionStatus.grace_period)
                    {
                        continue;
                    }

                    discCount++;
                    _host.Add(BuildSeatControlCard(p, showSecrets: false, totalPlayers: totalPlayers));
                }
            }

            if (discCount == 0)
            {
                var empty = new VisualElement();
                empty.AddToClassList("gt-gm-card");
                var lbl = new Label("All human players are connected.");
                lbl.AddToClassList("text-ash");
                lbl.style.fontSize = 11;
                empty.Add(lbl);
                _host.Add(empty);
            }
        }

        private void RenderDedicatedGM(GameState state, RuntimeChatMessage latestAnswer)
        {
            // Quick Referee Controls
            _host.Add(BuildMatchControlsGrid(state, includeForceNextTurn: true));

            // Live Challenge Adjudication (With Answer Keys)
            RenderLiveAdjudication(state, latestAnswer, showSecrets: true);

            // Secret Roles, Sumpa & Seat Controls
            var rolesHdr = new Label("SECRET ROLES, SUMPA & SEAT CONTROLS");
            rolesHdr.AddToClassList("gt-field-label");
            rolesHdr.AddToClassList("font-mono");
            _host.Add(rolesHdr);

            int totalPlayers = state.Players?.Count ?? 0;
            if (state.SeatOrder != null && state.Players != null)
            {
                for (int i = 0; i < state.SeatOrder.Count; i++)
                {
                    if (!state.Players.TryGetValue(state.SeatOrder[i], out PlayerState p) || p == null) continue;
                    _host.Add(BuildSeatControlCard(p, showSecrets: true, totalPlayers: totalPlayers, isActive: p.Id == state.ActivePlayerId));
                }
            }

            // Private Audit Log (GM Only)
            if (state.AuditLog != null && state.AuditLog.Count > 0)
            {
                var auditHdr = new Label("PRIVATE CARD AUDIT (GM ONLY)");
                auditHdr.AddToClassList("gt-field-label");
                auditHdr.AddToClassList("font-mono");
                auditHdr.style.marginTop = 8;
                _host.Add(auditHdr);

                int start = Mathf.Max(0, state.AuditLog.Count - 6);
                for (int i = state.AuditLog.Count - 1; i >= start; i--)
                {
                    AuditEntry a = state.AuditLog[i];
                    var row = new VisualElement();
                    row.AddToClassList("gt-gm-card");
                    row.style.marginBottom = 6;
                    row.style.paddingTop = 8;
                    row.style.paddingBottom = 8;

                    var lbl = new Label($"{a.Action}: {a.Details}");
                    lbl.AddToClassList("font-mono");
                    lbl.style.fontSize = 10;
                    lbl.style.color = new Color(0.659f, 0.624f, 0.569f);
                    lbl.style.whiteSpace = WhiteSpace.Normal;
                    row.Add(lbl);
                    _host.Add(row);
                }
            }
        }

        private VisualElement BuildMatchControlsGrid(GameState state, bool includeForceNextTurn)
        {
            var grid = new VisualElement();
            grid.AddToClassList("gt-gm-grid");

            bool isPlaying = string.Equals(state.Status, "playing", StringComparison.OrdinalIgnoreCase);
            var pauseBtn = new Button(() =>
                OnDispatchCommand?.Invoke(new GameCommand
                {
                    Type = isPlaying ? GameCommandType.PAUSE_GAME : GameCommandType.RESUME_GAME
                }))
            {
                text = isPlaying ? "Pause Match" : "Resume Match"
            };
            pauseBtn.AddToClassList(isPlaying ? "btn-ghost" : "btn-jade");
            pauseBtn.AddToClassList("gt-gm-grid-btn");
            grid.Add(pauseBtn);

            if (includeForceNextTurn)
            {
                var skipBtn = new Button(() =>
                    OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.END_TURN }))
                {
                    text = "Force Next Turn"
                };
                skipBtn.AddToClassList("btn-ghost");
                skipBtn.AddToClassList("gt-gm-grid-btn");
                grid.Add(skipBtn);
            }

            var settingsBtn = new Button(() => OnOpenHostSettings?.Invoke())
            {
                text = "Match Settings"
            };
            settingsBtn.AddToClassList("btn-ghost");
            settingsBtn.AddToClassList("gt-gm-grid-btn");
            grid.Add(settingsBtn);

            var restartBtn = new Button(() =>
                OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.RESTART_GAME }))
            {
                text = "Restart Match"
            };
            restartBtn.AddToClassList("btn-terracotta");
            restartBtn.AddToClassList("gt-gm-grid-btn");
            grid.Add(restartBtn);

            return grid;
        }

        private void RenderLiveAdjudication(GameState state, RuntimeChatMessage latestAnswer, bool showSecrets)
        {
            if (state.Phase == GamePhase.GATE_DEDUCTION && state.ActiveGateAttempt != null)
            {
                ActiveGateAttempt attempt = state.ActiveGateAttempt;
                var card = new VisualElement();
                card.AddToClassList("gt-gm-card");
                card.AddToClassList("gt-gm-card--active");

                card.Add(BuildAdjudicationHeader($"Gate {attempt.GateOrder} Adjudication", attempt.RemainingSec));

                var q = new Label($"\"{attempt.PahiwatigCard?.PrintedQuestion}\"");
                q.style.fontSize = 12;
                q.style.color = new Color(0.957f, 0.929f, 0.882f);
                q.style.whiteSpace = WhiteSpace.Normal;
                q.style.marginBottom = 8;
                card.Add(q);

                if (showSecrets && attempt.PahiwatigCard != null && attempt.PahiwatigCard.AnswerKey.HasValue)
                {
                    var key = new Label($"GM Key: {attempt.PahiwatigCard.AnswerKey}");
                    key.AddToClassList("font-mono");
                    key.style.fontSize = 11;
                    key.style.color = new Color(0.298f, 0.651f, 0.494f);
                    key.style.whiteSpace = WhiteSpace.Normal;
                    key.style.marginBottom = 8;
                    card.Add(key);
                }

                string submittedText = attempt.SubmittedAnswerText ?? latestAnswer?.Text;
                if (!string.IsNullOrEmpty(attempt.NominatedPlayerId) || !string.IsNullOrEmpty(submittedText))
                {
                    string nomName = string.Empty;
                    if (!string.IsNullOrEmpty(attempt.NominatedPlayerId) &&
                        state.Players != null &&
                        state.Players.TryGetValue(attempt.NominatedPlayerId, out PlayerState nomP))
                    {
                        nomName = showSecrets ? $"{StripBot(nomP.Name)} ({nomP.Sumpa})" : StripBot(nomP.Name);
                    }
                    card.Add(BuildSubmittedBox(nomName, submittedText));
                }

                card.Add(BuildApproveRejectRow(
                    "Confirm Correct",
                    "Mark Incorrect",
                    () => OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.CONFIRM_HOST_GATE_ANSWER, IsCorrect = true }),
                    () => OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.CONFIRM_HOST_GATE_ANSWER, IsCorrect = false })));

                _host.Add(card);
            }
            else if (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null)
            {
                ActivePagsubok pag = state.ActivePagsubok;
                var card = new VisualElement();
                card.AddToClassList("gt-gm-card");
                card.AddToClassList("gt-gm-card--active");

                card.Add(BuildAdjudicationHeader("Pagsubok Adjudication", pag.RemainingSec));

                var prompt = new Label(pag.Card?.Prompt ?? string.Empty);
                prompt.style.fontSize = 12;
                prompt.style.color = new Color(0.957f, 0.929f, 0.882f);
                prompt.style.whiteSpace = WhiteSpace.Normal;
                prompt.style.marginBottom = 8;
                card.Add(prompt);

                if (showSecrets && !string.IsNullOrEmpty(pag.Card?.SampleAnswer))
                {
                    var key = new Label($"Answer Key: {pag.Card.SampleAnswer}");
                    key.AddToClassList("font-mono");
                    key.style.fontSize = 11;
                    key.style.color = new Color(0.784f, 0.573f, 0.227f);
                    key.style.whiteSpace = WhiteSpace.Normal;
                    key.style.marginBottom = 8;
                    card.Add(key);
                }

                string submittedText = pag.SubmittedAnswerText ?? latestAnswer?.Text;
                if (!string.IsNullOrEmpty(submittedText))
                {
                    card.Add(BuildSubmittedBox(null, submittedText));
                }

                card.Add(BuildApproveRejectRow(
                    "Correct (Biyaya)",
                    "Incorrect",
                    () => OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.CONFIRM_PAGSUBOK_ANSWER, IsCorrect = true }),
                    () => OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.CONFIRM_PAGSUBOK_ANSWER, IsCorrect = false })));

                _host.Add(card);
            }
            else if (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null)
            {
                ActiveHulingHamon hh = state.ActiveHulingHamon;
                var card = new VisualElement();
                card.AddToClassList("gt-gm-card");
                card.AddToClassList("gt-gm-card--active");

                card.Add(BuildAdjudicationHeader("Huling Hamon Adjudication", hh.RemainingSec));

                var prompt = new Label(hh.Card?.Prompt ?? string.Empty);
                prompt.style.fontSize = 12;
                prompt.style.color = new Color(0.957f, 0.929f, 0.882f);
                prompt.style.whiteSpace = WhiteSpace.Normal;
                prompt.style.marginBottom = 8;
                card.Add(prompt);

                if (showSecrets && !string.IsNullOrEmpty(hh.Card?.SampleAnswer))
                {
                    var key = new Label($"Answer Key: {hh.Card.SampleAnswer}");
                    key.AddToClassList("font-mono");
                    key.style.fontSize = 11;
                    key.style.color = new Color(0.784f, 0.573f, 0.227f);
                    key.style.whiteSpace = WhiteSpace.Normal;
                    key.style.marginBottom = 8;
                    card.Add(key);
                }

                string submittedText = hh.SubmittedAnswerText ?? latestAnswer?.Text;
                if (!string.IsNullOrEmpty(submittedText))
                {
                    card.Add(BuildSubmittedBox(null, submittedText));
                }

                card.Add(BuildApproveRejectRow(
                    "Correct (Win)",
                    "Incorrect",
                    () => OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.SUBMIT_HULING_HAMON_ANSWER, IsCorrect = true }),
                    () => OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.SUBMIT_HULING_HAMON_ANSWER, IsCorrect = false })));

                _host.Add(card);
            }
        }

        private VisualElement BuildSeatControlCard(PlayerState p, bool showSecrets, int totalPlayers, bool isActive = false)
        {
            var card = new VisualElement();
            card.AddToClassList("gt-gm-card");
            if (isActive) card.AddToClassList("gt-gm-card--active");
            card.style.flexDirection = FlexDirection.Row;
            card.style.alignItems = Align.Center;
            card.style.justifyContent = Justify.SpaceBetween;
            card.style.marginBottom = 8;

            var info = new VisualElement();
            info.style.flexGrow = 1;
            info.style.minWidth = 0;

            var nameLbl = new Label(StripBot(p.Name));
            nameLbl.style.fontSize = 13;
            nameLbl.style.color = new Color(0.957f, 0.929f, 0.882f);
            nameLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            info.Add(nameLbl);

            string sub = showSecrets
                ? $"{p.Role.ToString().ToUpperInvariant()} • {p.Sumpa} • {p.RejoinCode} • Sp {p.Position}"
                : $"ID: {p.RejoinCode} • {p.ConnectionStatus?.ToString() ?? "offline"}";
            var subLbl = new Label(sub);
            subLbl.AddToClassList("font-mono");
            subLbl.style.fontSize = 10;
            subLbl.style.color = showSecrets && p.Role == PlayerRole.anino
                ? new Color(0.722f, 0.290f, 0.196f)
                : new Color(0.659f, 0.624f, 0.569f);
            subLbl.style.whiteSpace = WhiteSpace.Normal;
            info.Add(subLbl);

            card.Add(info);

            var actions = new VisualElement();
            actions.style.flexDirection = FlexDirection.Row;
            actions.style.flexShrink = 0;

            string pid = p.Id;
            if (p.IsBot != true)
            {
                var botBtn = new Button(() =>
                    OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.SET_PLAYER_AS_BOT, PlayerId = pid }))
                {
                    text = "Bot"
                };
                botBtn.AddToClassList("btn-ghost");
                botBtn.AddToClassList("gt-banner-btn");
                actions.Add(botBtn);
            }

            if (totalPlayers > 2)
            {
                var kickBtn = new Button(() =>
                    OnDispatchCommand?.Invoke(new GameCommand { Type = GameCommandType.REMOVE_PLAYER_FROM_BOARD, PlayerId = pid }))
                {
                    text = "Kick"
                };
                kickBtn.AddToClassList("btn-terracotta");
                kickBtn.AddToClassList("gt-banner-btn");
                actions.Add(kickBtn);
            }

            card.Add(actions);
            return card;
        }

        private static VisualElement BuildAdjudicationHeader(string titleText, int remainingSec)
        {
            var hdr = new VisualElement();
            hdr.style.flexDirection = FlexDirection.Row;
            hdr.style.justifyContent = Justify.SpaceBetween;
            hdr.style.alignItems = Align.Center;
            hdr.style.marginBottom = 8;

            var title = new Label(titleText);
            title.AddToClassList("font-serif");
            title.style.fontSize = 14;
            title.style.color = new Color(0.784f, 0.573f, 0.227f);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            hdr.Add(title);

            var timer = new Label($"{remainingSec}s");
            timer.AddToClassList("gt-phase-pill");
            timer.AddToClassList("font-mono");
            hdr.Add(timer);
            return hdr;
        }

        private static VisualElement BuildSubmittedBox(string nominated, string text)
        {
            var box = new VisualElement();
            box.style.paddingTop = 8;
            box.style.paddingBottom = 8;
            box.style.paddingLeft = 10;
            box.style.paddingRight = 10;
            box.style.borderTopLeftRadius = 8;
            box.style.borderTopRightRadius = 8;
            box.style.borderBottomLeftRadius = 8;
            box.style.borderBottomRightRadius = 8;
            box.style.backgroundColor = new Color(0.145f, 0.122f, 0.090f);
            box.style.borderTopWidth = 1;
            box.style.borderBottomWidth = 1;
            box.style.borderLeftWidth = 1;
            box.style.borderRightWidth = 1;
            Color c = new Color(0.784f, 0.573f, 0.227f, 0.6f);
            box.style.borderTopColor = c;
            box.style.borderBottomColor = c;
            box.style.borderLeftColor = c;
            box.style.borderRightColor = c;
            box.style.marginBottom = 8;

            var lbl = new Label("SUBMITTED ANSWER");
            lbl.AddToClassList("font-mono");
            lbl.style.fontSize = 10;
            lbl.style.color = new Color(0.784f, 0.573f, 0.227f);
            box.Add(lbl);

            if (!string.IsNullOrEmpty(nominated))
            {
                var nom = new Label($"Nominated: {nominated}");
                nom.style.fontSize = 11;
                nom.style.color = new Color(0.957f, 0.929f, 0.882f);
                box.Add(nom);
            }

            if (!string.IsNullOrEmpty(text))
            {
                var ans = new Label($"\"{text}\"");
                ans.style.fontSize = 12;
                ans.style.color = new Color(0.957f, 0.929f, 0.882f);
                ans.style.whiteSpace = WhiteSpace.Normal;
                box.Add(ans);
            }

            return box;
        }

        private static VisualElement BuildApproveRejectRow(
            string approveLabel,
            string rejectLabel,
            Action onApprove,
            Action onReject)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;

            var ok = new Button(onApprove) { text = approveLabel };
            ok.AddToClassList("btn-jade");
            ok.style.flexGrow = 1;
            ok.style.marginRight = 6;
            row.Add(ok);

            var no = new Button(onReject) { text = rejectLabel };
            no.AddToClassList("btn-ghost");
            no.style.flexGrow = 1;
            row.Add(no);

            return row;
        }

        private static string StripBot(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Adventurer";
            return name.Replace("(Bot)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        }
    }
}
