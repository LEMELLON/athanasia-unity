using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.Cards
{
    /// <summary>
    /// Pure UI Toolkit Biyaya hand controller.
    /// - On .bp-desktop: renders a fanned physical card arc with drag-to-play & hover lift.
    /// - On .bp-mobile: renders a collapsible bottom tray with tap-to-inspect & tap-to-play/target bar.
    /// </summary>
    public class HandArcController : VisualElement
    {
        private readonly Button _trayToggleBtn;
        private readonly VisualElement _inspectBar;
        private readonly Label _inspectTitle;
        private readonly Label _inspectDesc;
        private readonly Button _inspectPlayBtn;
        private readonly VisualElement _cardsRow;

        private readonly List<CardElement> _cardElements = new List<CardElement>();
        private readonly List<BiyayaCardId> _currentHand = new List<BiyayaCardId>();

        private CardCatalogSO _catalog;
        private bool _canPlayCards;
        private bool _sanggaWindowActive;
        private bool _isCollapsed;
        private int _selectedIndex = -1;
        private HashSet<BiyayaCardId> _playableFilter;

        public bool IsCollapsed => _isCollapsed;
        public int CardCount => _currentHand.Count;

        public event Action<BiyayaCardId> OnCardPlayRequested;
        public event Action<BiyayaCardId, Vector2> OnCardDroppedOnScreen;
        public event Action<CardVisualData> OnCardInspected;

        public HandArcController()
        {
            AddToClassList("hand-arc-root");
            pickingMode = PickingMode.Ignore;

            // Tap-to-inspect bar (shown when a card is inspected/selected)
            _inspectBar = new VisualElement();
            _inspectBar.AddToClassList("hand-arc-inspect-bar");
            _inspectBar.style.display = DisplayStyle.None;

            var textCol = new VisualElement();
            textCol.AddToClassList("hand-arc-inspect-text");
            _inspectTitle = new Label();
            _inspectTitle.AddToClassList("hand-arc-inspect-title");
            _inspectDesc = new Label();
            _inspectDesc.AddToClassList("hand-arc-inspect-desc");
            textCol.Add(_inspectTitle);
            textCol.Add(_inspectDesc);
            _inspectBar.Add(textCol);

            _inspectPlayBtn = new Button(HandleInspectPlayClicked) { text = "Play" };
            _inspectPlayBtn.AddToClassList("btn-brass");
            _inspectPlayBtn.style.minHeight = 38;
            _inspectPlayBtn.style.paddingLeft = 14;
            _inspectPlayBtn.style.paddingRight = 14;
            _inspectBar.Add(_inspectPlayBtn);

            Add(_inspectBar);

            // Mobile collapsible tray toggle
            _trayToggleBtn = new Button(() => SetCollapsed(!_isCollapsed)) { text = "Hand (0)" };
            _trayToggleBtn.AddToClassList("hand-arc-toggle");
            Add(_trayToggleBtn);

            // Cards container
            _cardsRow = new VisualElement();
            _cardsRow.AddToClassList("hand-arc-cards");
            _cardsRow.pickingMode = PickingMode.Ignore;
            Add(_cardsRow);

            RegisterCallback<GeometryChangedEvent>(_ => ApplyFanLayout());
        }

        public void SetCatalog(CardCatalogSO catalog)
        {
            _catalog = catalog;
            if (_currentHand.Count > 0)
            {
                RebuildCards();
            }
        }

        public void SetHand(
            IReadOnlyList<BiyayaCardId> hand,
            bool canPlayCards,
            IReadOnlyCollection<BiyayaCardId> playableFilter = null,
            bool sanggaWindowActive = false)
        {
            _currentHand.Clear();
            if (hand != null)
            {
                for (int i = 0; i < hand.Count; i++)
                {
                    _currentHand.Add(hand[i]);
                }
            }

            _canPlayCards = canPlayCards;
            _sanggaWindowActive = sanggaWindowActive;
            _playableFilter = playableFilter != null ? new HashSet<BiyayaCardId>(playableFilter) : null;
            _selectedIndex = -1;
            _inspectBar.style.display = DisplayStyle.None;

            _trayToggleBtn.text = _isCollapsed
                ? $"Show Hand ({_currentHand.Count})"
                : $"Hide Hand ({_currentHand.Count})";

            RebuildCards();
        }

        public void SetCollapsed(bool collapsed)
        {
            _isCollapsed = collapsed;
            _cardsRow.EnableInClassList("hand-arc-cards--collapsed", collapsed);
            if (collapsed)
            {
                _inspectBar.style.display = DisplayStyle.None;
            }
            _trayToggleBtn.text = collapsed
                ? $"Show Hand ({_currentHand.Count})"
                : $"Hide Hand ({_currentHand.Count})";
        }

        public void ClearSelection()
        {
            _selectedIndex = -1;
            _inspectBar.style.display = DisplayStyle.None;
            for (int i = 0; i < _cardElements.Count; i++)
            {
                _cardElements[i].SetSelected(false);
            }
        }

        private void RebuildCards()
        {
            _cardsRow.Clear();
            _cardElements.Clear();

            bool isMobile = IsMobileContext();

            for (int i = 0; i < _currentHand.Count; i++)
            {
                int idx = i;
                BiyayaCardId cardId = _currentHand[i];
                CardVisualData visual = ResolveBiyayaVisual(cardId);

                bool isPlayable = _canPlayCards && (_playableFilter == null || _playableFilter.Contains(cardId));
                bool urgentSangga = _sanggaWindowActive && cardId == BiyayaCardId.SANGGA && isPlayable;

                var cardEl = new CardElement();
                cardEl.SetData(visual);
                cardEl.SetCompact(isMobile);
                cardEl.SetPlayableState(isPlayable, urgentSangga);
                cardEl.SetDraggable(isPlayable);

                cardEl.OnCardClicked += _ => HandleCardClicked(idx);
                cardEl.OnCardDropped += (_, screenPos) => HandleCardDropped(idx, screenPos);

                _cardsRow.Add(cardEl);
                _cardElements.Add(cardEl);
            }

            ApplyFanLayout();
        }

        private void ApplyFanLayout()
        {
            int count = _cardElements.Count;
            if (count == 0) return;

            bool isMobile = IsMobileContext();
            float mid = (count - 1) * 0.5f;

            for (int i = 0; i < count; i++)
            {
                CardElement card = _cardElements[i];
                card.SetCompact(isMobile);

                if (isMobile)
                {
                    card.style.rotate = new Rotate(Angle.Degrees(0f));
                    card.style.translate = StyleKeyword.Null;
                    card.style.marginLeft = i == 0 ? 0f : -18f;
                    card.style.marginRight = 0f;
                }
                else
                {
                    float offsetFromMid = i - mid;
                    float norm = count > 1 ? offsetFromMid / Mathf.Max(1f, mid) : 0f;
                    float angle = norm * Mathf.Min(10f, count * 2.2f);
                    float yArc = norm * norm * 14f;

                    card.style.rotate = new Rotate(Angle.Degrees(angle));
                    card.style.translate = new Translate(0f, yArc, 0f);
                    card.style.marginLeft = i == 0 ? 0f : -28f;
                    card.style.marginRight = 0f;
                }
            }
        }

        private void HandleCardClicked(int index)
        {
            if (index < 0 || index >= _cardElements.Count) return;

            CardElement clicked = _cardElements[index];
            bool isMobile = IsMobileContext();

            if (_selectedIndex == index && clicked.IsPlayable && !isMobile)
            {
                OnCardPlayRequested?.Invoke(clicked.Data.BiyayaId);
                ClearSelection();
                return;
            }

            _selectedIndex = index;
            for (int i = 0; i < _cardElements.Count; i++)
            {
                _cardElements[i].SetSelected(i == index);
            }

            CardVisualData data = clicked.Data;
            _inspectTitle.text = data.Title;
            _inspectDesc.text = data.BodyText;
            _inspectPlayBtn.SetEnabled(clicked.IsPlayable);
            _inspectPlayBtn.text = data.RequiresTarget ? "Target & Play" : "Play Card";
            _inspectPlayBtn.style.display = clicked.IsPlayable ? DisplayStyle.Flex : DisplayStyle.None;
            _inspectBar.style.display = DisplayStyle.Flex;

            OnCardInspected?.Invoke(data);
        }

        private void HandleInspectPlayClicked()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _currentHand.Count) return;
            BiyayaCardId id = _currentHand[_selectedIndex];
            ClearSelection();
            OnCardPlayRequested?.Invoke(id);
        }

        private void HandleCardDropped(int index, Vector2 screenPos)
        {
            if (index < 0 || index >= _currentHand.Count) return;
            CardElement card = _cardElements[index];
            if (!card.IsPlayable) return;

            // Only trigger play/drop if dragged upward/out of the hand tray
            if (screenPos.y > Screen.height * 0.22f)
            {
                BiyayaCardId id = _currentHand[index];
                ClearSelection();
                OnCardDroppedOnScreen?.Invoke(id, screenPos);
                if (!card.Data.RequiresTarget)
                {
                    OnCardPlayRequested?.Invoke(id);
                }
            }
        }

        private bool IsMobileContext()
        {
            VisualElement cur = parent;
            while (cur != null)
            {
                if (cur.ClassListContains("bp-mobile")) return true;
                if (cur.ClassListContains("bp-desktop")) return false;
                cur = cur.parent;
            }
            return Screen.width < 1024 || Screen.height > Screen.width;
        }

        private CardVisualData ResolveBiyayaVisual(BiyayaCardId id)
        {
            if (_catalog != null)
            {
                return _catalog.GetBiyayaVisual(id);
            }

            return new CardVisualData
            {
                DeckKind = DeckKind.Biyaya,
                CardId = id.ToString(),
                BiyayaId = id,
                Title = id.ToString().Replace('_', ' '),
                BodyText = "Biyaya Card",
                BadgeText = "BIYAYA",
                AccentColor = new Color32(0xC8, 0x92, 0x3A, 0xFF)
            };
        }
    }
}
