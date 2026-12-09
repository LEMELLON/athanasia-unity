using System;
using System.Collections;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.Cards
{
    /// <summary>
    /// Queues GamePresentationEvents and plays pure UI Toolkit card spotlights
    /// and die roll triggers using scheduled transitions (zero idle Update() loops).
    /// </summary>
    public class CardAnimationDirector : MonoBehaviour
    {
        [SerializeField] private CardCatalogSO cardCatalog;
        [SerializeField] private TabletopAudioController audioController;

        private readonly Queue<GamePresentationEvent> _eventQueue = new Queue<GamePresentationEvent>();
        private VisualElement _overlayRoot;
        private VisualElement _spotlightBackdrop;
        private CardElement _spotlightCard;
        private Label _spotlightCaption;
        private TabletopDieElement _dieElement;

        private Coroutine _playbackCoroutine;
        private string _localPlayerId;
        private bool _isHostOrGm;

        public bool IsPlaying => _playbackCoroutine != null;
        public event Action<GamePresentationEvent> OnEventPresented;

        public void SetLocalContext(string localPlayerId, bool isHostOrGm)
        {
            _localPlayerId = localPlayerId;
            _isHostOrGm = isHostOrGm;
        }

        public void SyncBoardCounts(GameState state)
        {
            // Retained for AppShellController compatibility; deck counts are rendered in HUD.
        }

        public void AttachUiRoot(VisualElement overlayRoot, CardCatalogSO catalog = null, TabletopDieElement dieElement = null)
        {
            _overlayRoot = overlayRoot;
            if (catalog != null) cardCatalog = catalog;
            if (dieElement != null) _dieElement = dieElement;
            EnsureSpotlightElements();
        }

        public void EnqueueEvents(IReadOnlyList<GamePresentationEvent> events, GameState latestState)
        {
            if (events == null || events.Count == 0) return;

            for (int i = 0; i < events.Count; i++)
            {
                if (events[i] != null)
                {
                    _eventQueue.Enqueue(events[i]);
                }
            }

            if (_playbackCoroutine == null && gameObject.activeInHierarchy)
            {
                _playbackCoroutine = StartCoroutine(ProcessQueueRoutine());
            }
        }

        private IEnumerator ProcessQueueRoutine()
        {
            while (_eventQueue.Count > 0)
            {
                GamePresentationEvent evt = _eventQueue.Dequeue();
                if (evt == null) continue;

                OnEventPresented?.Invoke(evt);

                switch (evt.Type)
                {
                    case PresentationEventType.DieRolled:
                        if (_dieElement != null && evt.DieValue.HasValue)
                        {
                            _dieElement.RollTo(evt.DieValue.Value);
                            yield return new WaitForSeconds(0.58f);
                        }
                        break;

                    case PresentationEventType.CardDrawn:
                    case PresentationEventType.CardPlayed:
                    case PresentationEventType.CardSpotlightOpened:
                        if (ShouldShowSpotlight(evt))
                        {
                            ShowSpotlight(evt);
                            yield return new WaitForSeconds(1.35f);
                            HideSpotlight();
                        }
                        break;

                    case PresentationEventType.CardSpotlightClosed:
                        HideSpotlight();
                        break;
                }
            }

            _playbackCoroutine = null;
        }

        private bool ShouldShowSpotlight(GamePresentationEvent evt)
        {
            if (_overlayRoot == null) return false;
            if (string.IsNullOrEmpty(evt.CardId)) return false;

            // Secret Sumpa or Pahiwatig draws are only spotlighted for the owner or GM
            if (string.Equals(evt.CardCategory, "Sumpa", StringComparison.OrdinalIgnoreCase))
            {
                return _isHostOrGm || string.Equals(evt.PlayerId, _localPlayerId, StringComparison.Ordinal);
            }

            return true;
        }

        private void ShowSpotlight(GamePresentationEvent evt)
        {
            EnsureSpotlightElements();
            if (_spotlightBackdrop == null || _spotlightCard == null) return;

            CardVisualData data = ResolveCardVisual(evt);
            _spotlightCard.SetData(data);
            _spotlightCard.SetFaceUp(true, animate: false);
            _spotlightCard.SetPlayableState(false, evt.Type == PresentationEventType.SanggaWindowOpened);

            _spotlightCaption.text = !string.IsNullOrEmpty(evt.Message)
                ? evt.Message
                : data.Title;

            _spotlightBackdrop.style.display = DisplayStyle.Flex;
            audioController?.PlayCardFlip();
        }

        private void HideSpotlight()
        {
            if (_spotlightBackdrop != null)
            {
                _spotlightBackdrop.style.display = DisplayStyle.None;
            }
        }

        private void EnsureSpotlightElements()
        {
            if (_overlayRoot == null || _spotlightBackdrop != null) return;

            _spotlightBackdrop = new VisualElement();
            _spotlightBackdrop.AddToClassList("card-spotlight-backdrop");
            _spotlightBackdrop.pickingMode = PickingMode.Position;
            _spotlightBackdrop.style.display = DisplayStyle.None;
            _spotlightBackdrop.RegisterCallback<ClickEvent>(_ => HideSpotlight());

            _spotlightCard = new CardElement();
            _spotlightCard.SetSpotlight(true);
            _spotlightBackdrop.Add(_spotlightCard);

            _spotlightCaption = new Label();
            _spotlightCaption.AddToClassList("card-spotlight-caption");
            _spotlightBackdrop.Add(_spotlightCaption);

            _overlayRoot.Add(_spotlightBackdrop);
        }

        private CardVisualData ResolveCardVisual(GamePresentationEvent evt)
        {
            if (cardCatalog != null && !string.IsNullOrEmpty(evt.CardId))
            {
                if (Enum.TryParse(evt.CardId, true, out BiyayaCardId biyayaId))
                {
                    return cardCatalog.GetBiyayaVisual(biyayaId);
                }
                if (int.TryParse(evt.CardId, out int numId))
                {
                    if (string.Equals(evt.CardCategory, "Pahiwatig", StringComparison.OrdinalIgnoreCase))
                    {
                        return cardCatalog.GetPahiwatigVisual(numId);
                    }
                    return cardCatalog.GetKapalaranVisual(numId);
                }
            }

            return new CardVisualData
            {
                DeckKind = DeckKind.Kapalaran,
                CardId = evt.CardId ?? "CARD",
                Title = evt.CardId ?? "Card Event",
                BodyText = evt.Message ?? string.Empty,
                BadgeText = string.IsNullOrEmpty(evt.CardCategory) ? "CARD" : evt.CardCategory.ToUpperInvariant(),
                AccentColor = new Color32(0xC8, 0x92, 0x3A, 0xFF)
            };
        }
    }
}
