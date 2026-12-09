using System;
using System.Collections.Generic;
using System.Text;
using Athanasia.Core.Models;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.Cards
{
    public enum SpotlightMode
    {
        None,
        Kapalaran,
        Pahiwatig,
        Pagsubok,
        HulingHamon,
        SanggaWindow
    }

    /// <summary>
    /// Center-table physical card reveal stage for Kapalaran, Pahiwatig, Pagsubok,
    /// Huling Hamon, and Sangga reaction windows.
    /// </summary>
    public class CardSpotlightOverlay : MonoBehaviour
    {
        [Header("Theme")]
        [SerializeField] private AthanasiaThemeSO theme;

        [Header("Stage Containers")]
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private Image backdropImage;
        [SerializeField] private RectTransform cardStage;
        [SerializeField] private Image cardBackground;
        [SerializeField] private Image cardBorder;
        [SerializeField] private Image headerBanner;

        [Header("Header & Timer")]
        [SerializeField] private TMP_Text categoryText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text timerText;
        [SerializeField] private Image timerFillBar;
        [SerializeField] private GameObject timerContainer;

        [Header("Body & Steps")]
        [SerializeField] private TMP_Text flavorText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private TMP_Text statusNoteText;

        [Header("Nomination & Input")]
        [SerializeField] private GameObject nominationContainer;
        [SerializeField] private RectTransform nominationButtonsRoot;
        [SerializeField] private GameObject inputContainer;
        [SerializeField] private TMP_InputField answerInputField;

        [Header("Action Buttons")]
        [SerializeField] private Button submitButton;
        [SerializeField] private TMP_Text submitButtonLabel;
        [SerializeField] private Button gmCorrectButton;
        [SerializeField] private Button gmWrongButton;
        [SerializeField] private Button acknowledgeButton;
        [SerializeField] private TMP_Text acknowledgeButtonLabel;
        [SerializeField] private Button slamSanggaButton;
        [SerializeField] private Button declineSanggaButton;

        private readonly List<Button> _nominationButtons = new List<Button>();
        private readonly List<string> _nominationPlayerIds = new List<string>();
        private string _selectedNominationId;
        private float _countdownRemaining;
        private float _countdownTotal;
        private bool _countdownActive;
        private bool _built;

        public SpotlightMode CurrentMode { get; private set; } = SpotlightMode.None;
        public bool IsVisible => rootPanel != null && rootPanel.activeSelf;

        public event Action<string, string> OnSubmitGateAnswer;
        public event Action<bool> OnConfirmGateAnswer;
        public event Action OnAcknowledgeGateTimeout;
        public event Action<bool> OnConfirmPagsubok;
        public event Action<string> OnSubmitHulingHamon;
        public event Action<string> OnSubmitChallengeText;
        public event Action OnPlaySangga;
        public event Action OnDeclineSangga;
        public event Action OnAcknowledgeKapalaran;

        private void Awake()
        {
            if (rootPanel != null && cardStage != null && titleText != null && bodyText != null)
            {
                _built = true;
                WireButtonListeners();
            }
        }

        private void Update()
        {
            if (!_countdownActive || !IsVisible)
            {
                return;
            }

            _countdownRemaining = Mathf.Max(0f, _countdownRemaining - Time.deltaTime);
            UpdateTimerVisuals();
            if (_countdownRemaining <= 0f)
            {
                _countdownActive = false;
            }
        }

        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_built)
            {
                ApplyBaseTheme();
                return;
            }

            RectTransform selfRect = GetComponent<RectTransform>();
            if (selfRect == null)
            {
                selfRect = gameObject.AddComponent<RectTransform>();
            }
            Stretch(selfRect);

            if (rootPanel == null)
            {
                var panelGo = new GameObject("SpotlightRoot", typeof(RectTransform), typeof(Image));
                panelGo.transform.SetParent(transform, false);
                Stretch(panelGo.GetComponent<RectTransform>());
                backdropImage = panelGo.GetComponent<Image>();
                backdropImage.raycastTarget = true;
                rootPanel = panelGo;
            }

            if (cardStage == null)
            {
                var borderGo = new GameObject("CardStage", typeof(RectTransform), typeof(Image));
                borderGo.transform.SetParent(rootPanel.transform, false);
                cardStage = borderGo.GetComponent<RectTransform>();
                cardStage.anchorMin = new Vector2(0.5f, 0.5f);
                cardStage.anchorMax = new Vector2(0.5f, 0.5f);
                cardStage.pivot = new Vector2(0.5f, 0.5f);
                cardStage.sizeDelta = new Vector2(460f, 520f);
                cardBorder = borderGo.GetComponent<Image>();

                var bgGo = new GameObject("CardSurface", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(cardStage, false);
                RectTransform bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = new Vector2(5f, 5f);
                bgRt.offsetMax = new Vector2(-5f, -5f);
                cardBackground = bgGo.GetComponent<Image>();
            }

            Transform surface = cardBackground != null ? cardBackground.transform : cardStage;

            // Header Banner
            var bannerGo = new GameObject("HeaderBanner", typeof(RectTransform), typeof(Image));
            bannerGo.transform.SetParent(surface, false);
            RectTransform bannerRt = bannerGo.GetComponent<RectTransform>();
            bannerRt.anchorMin = new Vector2(0f, 1f);
            bannerRt.anchorMax = new Vector2(1f, 1f);
            bannerRt.pivot = new Vector2(0.5f, 1f);
            bannerRt.anchoredPosition = Vector2.zero;
            bannerRt.sizeDelta = new Vector2(0f, 64f);
            headerBanner = bannerGo.GetComponent<Image>();

            categoryText = CreateText(bannerGo.transform, "CategoryText", "CARD", 11f, FontStyles.Bold, TextAlignmentOptions.Left);
            SetAnchoredBox(categoryText.rectTransform, new Vector2(0f, 0.55f), new Vector2(0.75f, 0.95f), 14f, 0f, -8f, 0f);

            titleText = CreateText(bannerGo.transform, "TitleText", "Title", 18f, FontStyles.Bold, TextAlignmentOptions.Left);
            SetAnchoredBox(titleText.rectTransform, new Vector2(0f, 0.05f), new Vector2(0.78f, 0.58f), 14f, 0f, -8f, 0f);

            // Timer
            timerContainer = new GameObject("TimerContainer", typeof(RectTransform));
            timerContainer.transform.SetParent(bannerGo.transform, false);
            SetAnchoredBox(timerContainer.GetComponent<RectTransform>(), new Vector2(0.76f, 0.1f), new Vector2(1f, 0.9f), 0f, 0f, -12f, 0f);

            timerText = CreateText(timerContainer.transform, "TimerText", "30s", 16f, FontStyles.Bold, TextAlignmentOptions.Right);
            SetAnchoredBox(timerText.rectTransform, new Vector2(0f, 0.35f), new Vector2(1f, 1f), 0f, 0f, 0f, 0f);

            var barBgGo = new GameObject("TimerBarBg", typeof(RectTransform), typeof(Image));
            barBgGo.transform.SetParent(timerContainer.transform, false);
            SetAnchoredBox(barBgGo.GetComponent<RectTransform>(), new Vector2(0.1f, 0.08f), new Vector2(1f, 0.25f), 0f, 0f, 0f, 0f);
            barBgGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.3f);

            var barFillGo = new GameObject("TimerBarFill", typeof(RectTransform), typeof(Image));
            barFillGo.transform.SetParent(barBgGo.transform, false);
            Stretch(barFillGo.GetComponent<RectTransform>());
            timerFillBar = barFillGo.GetComponent<Image>();
            timerFillBar.type = Image.Type.Filled;
            timerFillBar.fillMethod = Image.FillMethod.Horizontal;

            // Body
            flavorText = CreateText(surface, "FlavorText", string.Empty, 12.5f, FontStyles.Italic, TextAlignmentOptions.TopLeft);
            flavorText.textWrappingMode = TextWrappingModes.Normal;
            SetAnchoredBox(flavorText.rectTransform, new Vector2(0f, 0.72f), new Vector2(1f, 0.86f), 18f, 0f, -18f, 0f);

            bodyText = CreateText(surface, "BodyText", string.Empty, 15f, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            bodyText.textWrappingMode = TextWrappingModes.Normal;
            SetAnchoredBox(bodyText.rectTransform, new Vector2(0f, 0.44f), new Vector2(1f, 0.71f), 18f, 0f, -18f, 0f);

            statusNoteText = CreateText(surface, "StatusNoteText", string.Empty, 13f, FontStyles.Bold, TextAlignmentOptions.Center);
            statusNoteText.textWrappingMode = TextWrappingModes.Normal;
            SetAnchoredBox(statusNoteText.rectTransform, new Vector2(0f, 0.35f), new Vector2(1f, 0.43f), 18f, 0f, -18f, 0f);

            // Nomination Row
            nominationContainer = new GameObject("NominationContainer", typeof(RectTransform));
            nominationContainer.transform.SetParent(surface, false);
            SetAnchoredBox(nominationContainer.GetComponent<RectTransform>(), new Vector2(0f, 0.26f), new Vector2(1f, 0.35f), 16f, 0f, -16f, 0f);
            nominationButtonsRoot = nominationContainer.GetComponent<RectTransform>();
            HorizontalLayoutGroup nomLayout = nominationContainer.AddComponent<HorizontalLayoutGroup>();
            nomLayout.spacing = 6f;
            nomLayout.childControlWidth = true;
            nomLayout.childControlHeight = true;
            nomLayout.childForceExpandWidth = true;

            // Answer Input
            inputContainer = BuildInputField(surface, out answerInputField);
            SetAnchoredBox(inputContainer.GetComponent<RectTransform>(), new Vector2(0f, 0.16f), new Vector2(1f, 0.25f), 16f, 0f, -16f, 0f);

            // Action Buttons Row
            var actionsGo = new GameObject("ActionButtons", typeof(RectTransform));
            actionsGo.transform.SetParent(surface, false);
            SetAnchoredBox(actionsGo.GetComponent<RectTransform>(), new Vector2(0f, 0.03f), new Vector2(1f, 0.14f), 16f, 0f, -16f, 0f);
            HorizontalLayoutGroup btnLayout = actionsGo.AddComponent<HorizontalLayoutGroup>();
            btnLayout.spacing = 8f;
            btnLayout.childControlWidth = true;
            btnLayout.childControlHeight = true;
            btnLayout.childForceExpandWidth = true;

            submitButton = BuildButton(actionsGo.transform, "SubmitButton", "Submit", out submitButtonLabel);
            gmCorrectButton = BuildButton(actionsGo.transform, "GmCorrectButton", "Confirm Correct", out _);
            gmWrongButton = BuildButton(actionsGo.transform, "GmWrongButton", "Confirm Wrong", out _);
            acknowledgeButton = BuildButton(actionsGo.transform, "AcknowledgeButton", "Continue", out acknowledgeButtonLabel);
            slamSanggaButton = BuildButton(actionsGo.transform, "SlamSanggaButton", "Slam SANGGA", out _);
            declineSanggaButton = BuildButton(actionsGo.transform, "DeclineSanggaButton", "Decline", out _);

            _built = true;
            WireButtonListeners();
            ApplyBaseTheme();
            Hide(true);
        }

        public void ShowKapalaran(KapalaranCard card, int currentStepIndex, string description, bool canAcknowledge = true)
        {
            EnsureBuilt(theme);
            CurrentMode = SpotlightMode.Kapalaran;
            _countdownActive = false;

            SetHeader("KAPALARAN", card != null ? card.Title : "Kapalaran", theme != null ? theme.TileKapalaran : new Color32(0x1F, 0x5E, 0x20, 0xFF));
            SetTimer(0, 0, false);

            if (flavorText != null) flavorText.text = card != null ? card.FlavorText : string.Empty;

            var sb = new StringBuilder();
            if (card != null && !string.IsNullOrEmpty(card.PrintedEffect))
            {
                sb.AppendLine(card.PrintedEffect);
            }
            if (!string.IsNullOrEmpty(description))
            {
                sb.AppendLine();
                sb.Append(description);
            }
            if (card != null && card.Steps != null && card.Steps.Count > 0)
            {
                sb.AppendLine();
                sb.Append($"Step {Mathf.Clamp(currentStepIndex + 1, 1, card.Steps.Count)} / {card.Steps.Count}");
            }
            if (bodyText != null) bodyText.text = sb.ToString().Trim();
            if (statusNoteText != null) statusNoteText.text = string.Empty;

            SetInteractiveControls(showNomination: false, showInput: false, showSubmit: false, showGmConfirm: false, showAck: canAcknowledge, ackLabel: "Continue", showSangga: false, canSlamSangga: false);
            ShowRoot();
        }

        public void ShowPahiwatig(ActiveGateAttempt attempt, IReadOnlyList<PlayerState> players, string localPlayerId, bool isHostOrGm)
        {
            EnsureBuilt(theme);
            CurrentMode = SpotlightMode.Pahiwatig;

            PahiwatigCard card = attempt != null ? attempt.PahiwatigCard : null;
            SetHeader($"PAHIWATIG • GATE {attempt?.GateOrder ?? 0}", card != null ? $"Clue #{card.Id} ({card.Dots} Dots)" : "Guardian Gate", theme != null ? theme.Alonawon : new Color32(0x2C, 0x3E, 0x82, 0xFF));

            bool timedOut = attempt != null && (attempt.HasTimedOut ?? false);
            SetTimer(attempt != null ? attempt.RemainingSec : 0, attempt != null ? Mathf.Max(attempt.RemainingSec, 45) : 45, !timedOut);

            if (flavorText != null) flavorText.text = "Deduksyon ng Anino — Nominate a player and submit your answer.";
            if (bodyText != null) bodyText.text = card != null ? card.PrintedQuestion : string.Empty;

            BuildNominationButtons(players, attempt?.NominatedPlayerId, localPlayerId);

            bool awaitingGm = attempt != null && (attempt.AwaitingHostConfirmation ?? false);
            if (statusNoteText != null)
            {
                if (timedOut)
                    statusNoteText.text = "Time expired! Acknowledge timeout to continue.";
                else if (awaitingGm)
                    statusNoteText.text = $"Submitted: \"{attempt.SubmittedAnswerText}\" — Awaiting GM confirmation.";
                else
                    statusNoteText.text = string.Empty;
            }

            if (answerInputField != null && !awaitingGm)
            {
                answerInputField.text = attempt?.SubmittedAnswerText ?? string.Empty;
            }

            SetInteractiveControls(
                showNomination: !timedOut && !awaitingGm,
                showInput: !timedOut && !awaitingGm,
                showSubmit: !timedOut && !awaitingGm,
                showGmConfirm: isHostOrGm && awaitingGm && !timedOut,
                showAck: timedOut,
                ackLabel: "Acknowledge Timeout",
                showSangga: false,
                canSlamSangga: false);

            ShowRoot();
        }

        public void ShowPagsubok(ActivePagsubok pagsubok, string localPlayerId, bool isActivePlayer, bool isHostOrGm)
        {
            EnsureBuilt(theme);
            CurrentMode = SpotlightMode.Pagsubok;

            PagsubokCard card = pagsubok != null ? pagsubok.Card : null;
            SetHeader("PAGSUBOK", "Trial of Wit", theme != null ? theme.TilePagsubok : new Color32(0x99, 0x1B, 0x1B, 0xFF));

            bool timedOut = pagsubok != null && (pagsubok.HasTimedOut ?? false);
            int total = card != null && card.TimeLimitSec > 0 ? card.TimeLimitSec : 30;
            SetTimer(pagsubok != null ? pagsubok.RemainingSec : 0, total, !timedOut);

            if (flavorText != null) flavorText.text = isActivePlayer ? "Answer the Pagsubok challenge before time runs out." : "Active player is facing a Pagsubok trial.";
            if (bodyText != null) bodyText.text = card != null ? card.Prompt : string.Empty;

            bool hasSubmitted = pagsubok != null && !string.IsNullOrEmpty(pagsubok.SubmittedAnswerText);
            if (statusNoteText != null)
            {
                statusNoteText.text = hasSubmitted
                    ? $"{pagsubok.SubmittedByPlayerName}: \"{pagsubok.SubmittedAnswerText}\""
                    : (timedOut ? "Time expired!" : string.Empty);
            }

            SetInteractiveControls(
                showNomination: false,
                showInput: isActivePlayer && !hasSubmitted && !timedOut,
                showSubmit: isActivePlayer && !hasSubmitted && !timedOut,
                showGmConfirm: isHostOrGm,
                showAck: false,
                ackLabel: "Continue",
                showSangga: false,
                canSlamSangga: false);

            ShowRoot();
        }

        public void ShowHulingHamon(ActiveHulingHamon hamon, string localPlayerId, bool isAttemptingPlayer, bool isHostOrGm)
        {
            EnsureBuilt(theme);
            CurrentMode = SpotlightMode.HulingHamon;

            HulingHamonCard card = hamon != null ? hamon.Card : null;
            SetHeader("HULING HAMON", "Final Trial at Aetherya", theme != null ? theme.Aetherya : new Color32(0x5D, 0x3B, 0x82, 0xFF));

            bool timedOut = hamon != null && (hamon.HasTimedOut ?? false);
            int total = card != null && card.TimeLimitSec > 0 ? card.TimeLimitSec : 60;
            SetTimer(hamon != null ? hamon.RemainingSec : 0, total, !timedOut);

            if (flavorText != null) flavorText.text = isAttemptingPlayer ? "Answer correctly to claim victory in Aetherya!" : "A player is attempting the Huling Hamon!";
            if (bodyText != null) bodyText.text = card != null ? card.Prompt : string.Empty;

            bool hasSubmitted = hamon != null && !string.IsNullOrEmpty(hamon.SubmittedAnswerText);
            if (statusNoteText != null)
            {
                statusNoteText.text = hasSubmitted
                    ? $"{hamon.SubmittedByPlayerName}: \"{hamon.SubmittedAnswerText}\""
                    : (timedOut ? "Time expired!" : string.Empty);
            }

            SetInteractiveControls(
                showNomination: false,
                showInput: isAttemptingPlayer && !hasSubmitted && !timedOut,
                showSubmit: isAttemptingPlayer && !hasSubmitted && !timedOut,
                showGmConfirm: isHostOrGm,
                showAck: false,
                ackLabel: "Continue",
                showSangga: false,
                canSlamSangga: false);

            ShowRoot();
        }

        public void ShowSanggaWindow(SanggaWindowState window, IReadOnlyList<PlayerState> players, string localPlayerId, bool localHasSangga)
        {
            EnsureBuilt(theme);
            CurrentMode = SpotlightMode.SanggaWindow;

            SetHeader("SANGGA REACTION", window != null && window.ThreatType == ThreatType.haunt ? "Incoming Haunt!" : "Incoming Negative Effect!", theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF));

            int timeoutSec = window != null && window.TimeoutMs > 0 ? Mathf.CeilToInt(window.TimeoutMs / 1000f) : 15;
            SetTimer(timeoutSec, Mathf.Max(timeoutSec, 15), true);

            string targetName = FindPlayerName(players, window?.TargetPlayerId);
            string attackerName = FindPlayerName(players, window?.AttackerPlayerId);

            if (flavorText != null)
            {
                flavorText.text = string.IsNullOrEmpty(attackerName)
                    ? $"Target: {targetName}"
                    : $"{attackerName} -> {targetName}";
            }
            if (bodyText != null) bodyText.text = window != null ? window.SourceDescription : "Threat incoming!";

            bool isTarget = window != null && string.Equals(window.TargetPlayerId, localPlayerId, StringComparison.Ordinal);
            if (statusNoteText != null)
            {
                statusNoteText.text = isTarget
                    ? (localHasSangga ? "You hold SANGGA! Slam it to deflect." : "You have no SANGGA card to deflect.")
                    : $"Waiting for {targetName} to react...";
            }

            SetInteractiveControls(
                showNomination: false,
                showInput: false,
                showSubmit: false,
                showGmConfirm: false,
                showAck: false,
                ackLabel: "Continue",
                showSangga: isTarget,
                canSlamSangga: isTarget && localHasSangga);

            ShowRoot();
        }

        public void SyncFromGameState(GameState state, string localPlayerId, bool isHostOrGm)
        {
            if (state == null)
            {
                Hide();
                return;
            }

            var playerList = new List<PlayerState>(state.Players.Values);
            bool localHasSangga = state.Players.TryGetValue(localPlayerId ?? string.Empty, out PlayerState localPlayer)
                && localPlayer.BiyayaHand != null
                && localPlayer.BiyayaHand.Contains(BiyayaCardId.SANGGA);

            if (state.SanggaWindow != null)
            {
                ShowSanggaWindow(state.SanggaWindow, playerList, localPlayerId, localHasSangga);
                return;
            }

            if (state.ActiveHulingHamon != null)
            {
                bool isAttempting = string.Equals(state.ActiveHulingHamon.AttemptingPlayerId, localPlayerId, StringComparison.Ordinal);
                ShowHulingHamon(state.ActiveHulingHamon, localPlayerId, isAttempting, isHostOrGm);
                return;
            }

            if (state.ActivePagsubok != null)
            {
                bool isActive = string.Equals(state.ActivePlayerId, localPlayerId, StringComparison.Ordinal);
                ShowPagsubok(state.ActivePagsubok, localPlayerId, isActive, isHostOrGm);
                return;
            }

            if (state.ActiveGateAttempt != null)
            {
                ShowPahiwatig(state.ActiveGateAttempt, playerList, localPlayerId, isHostOrGm);
                return;
            }

            if (state.ActiveCardResolution != null)
            {
                bool isActive = string.Equals(state.ActivePlayerId, localPlayerId, StringComparison.Ordinal);
                ShowKapalaran(state.ActiveCardResolution.Card, state.ActiveCardResolution.CurrentStepIndex, state.ActiveCardResolution.Description, isActive || isHostOrGm);
                return;
            }

            Hide();
        }

        public void Hide(bool instant = false)
        {
            CurrentMode = SpotlightMode.None;
            _countdownActive = false;
            if (rootPanel != null)
            {
                rootPanel.SetActive(false);
            }
        }

        public Vector3 GetStageWorldPosition()
        {
            return cardStage != null ? cardStage.position : transform.position;
        }

        private void ShowRoot()
        {
            if (rootPanel != null)
            {
                rootPanel.SetActive(true);
            }
            if (answerInputField != null && !inputContainer.activeSelf)
            {
                answerInputField.text = string.Empty;
            }
        }

        private void SetHeader(string category, string title, Color accentColor)
        {
            if (categoryText != null) categoryText.text = category;
            if (titleText != null) titleText.text = title;
            if (headerBanner != null) headerBanner.color = accentColor;
        }

        private void SetTimer(int remainingSec, int totalSec, bool active)
        {
            _countdownRemaining = Mathf.Max(0, remainingSec);
            _countdownTotal = Mathf.Max(1, totalSec);
            _countdownActive = active && remainingSec > 0;
            if (timerContainer != null)
            {
                timerContainer.SetActive(active || remainingSec > 0);
            }
            UpdateTimerVisuals();
        }

        private void UpdateTimerVisuals()
        {
            int sec = Mathf.CeilToInt(_countdownRemaining);
            if (timerText != null)
            {
                timerText.text = $"{sec}s";
            }
            if (timerFillBar != null)
            {
                timerFillBar.fillAmount = Mathf.Clamp01(_countdownRemaining / _countdownTotal);
            }
        }

        private void SetInteractiveControls(
            bool showNomination,
            bool showInput,
            bool showSubmit,
            bool showGmConfirm,
            bool showAck,
            string ackLabel,
            bool showSangga,
            bool canSlamSangga)
        {
            if (nominationContainer != null) nominationContainer.SetActive(showNomination);
            if (inputContainer != null) inputContainer.SetActive(showInput);
            if (submitButton != null) submitButton.gameObject.SetActive(showSubmit);
            if (gmCorrectButton != null) gmCorrectButton.gameObject.SetActive(showGmConfirm);
            if (gmWrongButton != null) gmWrongButton.gameObject.SetActive(showGmConfirm);
            if (acknowledgeButton != null) acknowledgeButton.gameObject.SetActive(showAck);
            if (acknowledgeButtonLabel != null) acknowledgeButtonLabel.text = ackLabel;
            if (slamSanggaButton != null)
            {
                slamSanggaButton.gameObject.SetActive(showSangga);
                slamSanggaButton.interactable = canSlamSangga;
            }
            if (declineSanggaButton != null) declineSanggaButton.gameObject.SetActive(showSangga);
        }

        private void BuildNominationButtons(IReadOnlyList<PlayerState> players, string initialNominatedId, string localPlayerId)
        {
            if (nominationButtonsRoot == null)
            {
                return;
            }

            for (int i = 0; i < _nominationButtons.Count; i++)
            {
                if (_nominationButtons[i] != null)
                {
                    Destroy(_nominationButtons[i].gameObject);
                }
            }
            _nominationButtons.Clear();
            _nominationPlayerIds.Clear();
            _selectedNominationId = initialNominatedId;

            if (players == null)
            {
                return;
            }

            for (int i = 0; i < players.Count; i++)
            {
                PlayerState p = players[i];
                if (p == null || (p.IsEliminated ?? false))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(_selectedNominationId) && !string.Equals(p.Id, localPlayerId, StringComparison.Ordinal))
                {
                    _selectedNominationId = p.Id;
                }

                string capturedId = p.Id;
                Button btn = BuildButton(nominationButtonsRoot, $"Nom_{p.Name}", p.Name, out _);
                btn.onClick.AddListener(() =>
                {
                    _selectedNominationId = capturedId;
                    RefreshNominationHighlights();
                });
                _nominationButtons.Add(btn);
                _nominationPlayerIds.Add(capturedId);
            }

            RefreshNominationHighlights();
        }

        private void RefreshNominationHighlights()
        {
            Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color dark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);

            for (int i = 0; i < _nominationButtons.Count; i++)
            {
                Image img = _nominationButtons[i] != null ? _nominationButtons[i].GetComponent<Image>() : null;
                if (img != null)
                {
                    bool selected = string.Equals(_nominationPlayerIds[i], _selectedNominationId, StringComparison.Ordinal);
                    img.color = selected ? gold : dark;
                }
            }
        }

        private void WireButtonListeners()
        {
            if (submitButton != null)
            {
                submitButton.onClick.RemoveAllListeners();
                submitButton.onClick.AddListener(HandleSubmitClicked);
            }
            if (gmCorrectButton != null)
            {
                gmCorrectButton.onClick.RemoveAllListeners();
                gmCorrectButton.onClick.AddListener(() => HandleGmConfirm(true));
            }
            if (gmWrongButton != null)
            {
                gmWrongButton.onClick.RemoveAllListeners();
                gmWrongButton.onClick.AddListener(() => HandleGmConfirm(false));
            }
            if (acknowledgeButton != null)
            {
                acknowledgeButton.onClick.RemoveAllListeners();
                acknowledgeButton.onClick.AddListener(HandleAcknowledgeClicked);
            }
            if (slamSanggaButton != null)
            {
                slamSanggaButton.onClick.RemoveAllListeners();
                slamSanggaButton.onClick.AddListener(() => OnPlaySangga?.Invoke());
            }
            if (declineSanggaButton != null)
            {
                declineSanggaButton.onClick.RemoveAllListeners();
                declineSanggaButton.onClick.AddListener(() => OnDeclineSangga?.Invoke());
            }
        }

        private void HandleSubmitClicked()
        {
            string text = answerInputField != null ? answerInputField.text.Trim() : string.Empty;
            switch (CurrentMode)
            {
                case SpotlightMode.Pahiwatig:
                    OnSubmitGateAnswer?.Invoke(_selectedNominationId, text);
                    break;
                case SpotlightMode.Pagsubok:
                    OnSubmitChallengeText?.Invoke(text);
                    break;
                case SpotlightMode.HulingHamon:
                    OnSubmitHulingHamon?.Invoke(text);
                    OnSubmitChallengeText?.Invoke(text);
                    break;
            }
        }

        private void HandleGmConfirm(bool isCorrect)
        {
            if (CurrentMode == SpotlightMode.Pahiwatig)
            {
                OnConfirmGateAnswer?.Invoke(isCorrect);
            }
            else if (CurrentMode == SpotlightMode.Pagsubok)
            {
                OnConfirmPagsubok?.Invoke(isCorrect);
            }
        }

        private void HandleAcknowledgeClicked()
        {
            if (CurrentMode == SpotlightMode.Pahiwatig)
            {
                OnAcknowledgeGateTimeout?.Invoke();
            }
            else if (CurrentMode == SpotlightMode.Kapalaran)
            {
                OnAcknowledgeKapalaran?.Invoke();
            }
        }

        private void ApplyBaseTheme()
        {
            Color backdrop = theme != null ? AthanasiaThemeSO.WithAlpha(theme.BackdropDark, 0.72f) : new Color(0.12f, 0.09f, 0.07f, 0.72f);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color ink = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            if (backdropImage != null) backdropImage.color = backdrop;
            if (cardBorder != null) cardBorder.color = gold;
            if (cardBackground != null) cardBackground.color = parchmentLight;
            if (categoryText != null) categoryText.color = AthanasiaThemeSO.WithAlpha(Color.white, 0.85f);
            if (titleText != null) titleText.color = Color.white;
            if (timerText != null) timerText.color = Color.white;
            if (timerFillBar != null) timerFillBar.color = gold;
            if (flavorText != null) flavorText.color = AthanasiaThemeSO.WithAlpha(ink, 0.8f);
            if (bodyText != null) bodyText.color = ink;
            if (statusNoteText != null) statusNoteText.color = theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF);
        }

        private GameObject BuildInputField(Transform parent, out TMP_InputField input)
        {
            var go = new GameObject("AnswerInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            Image bg = go.GetComponent<Image>();
            bg.color = Color.white;

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            RectTransform areaRt = textArea.GetComponent<RectTransform>();
            SetAnchoredBox(areaRt, Vector2.zero, Vector2.one, 10f, 4f, -10f, -4f);

            TMP_Text placeholder = CreateText(textArea.transform, "Placeholder", "Type your answer...", 14f, FontStyles.Italic, TextAlignmentOptions.MidlineLeft);
            placeholder.color = new Color(0.45f, 0.4f, 0.35f, 0.7f);
            Stretch(placeholder.rectTransform);

            TMP_Text textComponent = CreateText(textArea.transform, "Text", string.Empty, 14f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            textComponent.color = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Stretch(textComponent.rectTransform);

            input = go.GetComponent<TMP_InputField>();
            input.textViewport = areaRt;
            input.textComponent = textComponent;
            input.placeholder = placeholder;
            return go;
        }

        private Button BuildButton(Transform parent, string name, string label, out TMP_Text labelTmp)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            Image bg = go.GetComponent<Image>();
            bg.color = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;

            labelTmp = CreateText(go.transform, "Label", label, 13f, FontStyles.Bold, TextAlignmentOptions.Center);
            labelTmp.color = Color.white;
            Stretch(labelTmp.rectTransform);
            return btn;
        }

        private static string FindPlayerName(IReadOnlyList<PlayerState> players, string playerId)
        {
            if (players == null || string.IsNullOrEmpty(playerId))
            {
                return string.Empty;
            }
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && string.Equals(players[i].Id, playerId, StringComparison.Ordinal))
                {
                    return players[i].Name;
                }
            }
            return playerId;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, float size, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void SetAnchoredBox(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, float left, float bottom, float right, float top)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
        }
    }
}
