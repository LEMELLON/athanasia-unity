using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.Cards
{
    /// <summary>
    /// Pure UI Toolkit double-sided physical card VisualElement.
    /// Supports SetData, SetPlayableState (gold playable border / crimson Sangga pulse),
    /// animated flip toggle, drag PointerManipulator, and click events.
    /// </summary>
    public class CardElement : VisualElement
    {
        private readonly VisualElement _accentBar;
        private readonly VisualElement _frontContainer;
        private readonly Label _badgeLabel;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Label _bodyLabel;
        private readonly Label _footerTagLabel;
        private readonly VisualElement _backContainer;
        private readonly Label _backCrestLabel;
        private readonly Label _backSubLabel;

        private readonly CardDragManipulator _dragManipulator;

        private CardVisualData _data;
        private bool _isFaceUp = true;
        private bool _isPlayable;
        private bool _isUrgentSangga;
        private bool _isSelected;
        private bool _isDraggable;
        private bool _pulseOn;
        private IVisualElementScheduledItem _pulseSchedule;
        private IVisualElementScheduledItem _flipSchedule;

        public CardVisualData Data => _data;
        public bool IsFaceUp => _isFaceUp;
        public bool IsPlayable => _isPlayable;
        public bool IsSelected => _isSelected;

        public event Action<CardElement> OnCardClicked;
        public event Action<CardElement, Vector2> OnCardDragStarted;
        public event Action<CardElement, Vector2> OnCardDragMoved;
        public event Action<CardElement, Vector2> OnCardDropped;

        public CardElement()
        {
            AddToClassList("physical-card");
            pickingMode = PickingMode.Position;

            _accentBar = new VisualElement();
            _accentBar.AddToClassList("physical-card__accent");
            _accentBar.pickingMode = PickingMode.Ignore;
            Add(_accentBar);

            // Front face
            _frontContainer = new VisualElement();
            _frontContainer.AddToClassList("physical-card__front");
            _frontContainer.pickingMode = PickingMode.Ignore;

            var header = new VisualElement();
            header.AddToClassList("physical-card__header");
            header.pickingMode = PickingMode.Ignore;

            _badgeLabel = new Label("BIYAYA");
            _badgeLabel.AddToClassList("physical-card__badge");
            _badgeLabel.pickingMode = PickingMode.Ignore;
            header.Add(_badgeLabel);
            _frontContainer.Add(header);

            var textWrap = new VisualElement();
            textWrap.style.flexGrow = 1;
            textWrap.pickingMode = PickingMode.Ignore;

            _titleLabel = new Label();
            _titleLabel.AddToClassList("physical-card__title");
            _titleLabel.pickingMode = PickingMode.Ignore;
            textWrap.Add(_titleLabel);

            _subtitleLabel = new Label();
            _subtitleLabel.AddToClassList("physical-card__subtitle");
            _subtitleLabel.pickingMode = PickingMode.Ignore;
            textWrap.Add(_subtitleLabel);

            _bodyLabel = new Label();
            _bodyLabel.AddToClassList("physical-card__body");
            _bodyLabel.pickingMode = PickingMode.Ignore;
            textWrap.Add(_bodyLabel);

            _frontContainer.Add(textWrap);

            var footer = new VisualElement();
            footer.AddToClassList("physical-card__footer");
            footer.pickingMode = PickingMode.Ignore;

            _footerTagLabel = new Label();
            _footerTagLabel.AddToClassList("physical-card__footer-tag");
            _footerTagLabel.pickingMode = PickingMode.Ignore;
            footer.Add(_footerTagLabel);
            _frontContainer.Add(footer);

            Add(_frontContainer);

            // Back face
            _backContainer = new VisualElement();
            _backContainer.AddToClassList("physical-card__back");
            _backContainer.pickingMode = PickingMode.Ignore;
            _backContainer.style.display = DisplayStyle.None;

            var backFrame = new VisualElement();
            backFrame.AddToClassList("physical-card__back-frame");
            backFrame.pickingMode = PickingMode.Ignore;

            _backCrestLabel = new Label("ATHANASIA");
            _backCrestLabel.AddToClassList("physical-card__back-crest");
            _backCrestLabel.pickingMode = PickingMode.Ignore;
            backFrame.Add(_backCrestLabel);

            _backSubLabel = new Label("LIHIM NA BARAHA");
            _backSubLabel.AddToClassList("physical-card__back-sub");
            _backSubLabel.pickingMode = PickingMode.Ignore;
            backFrame.Add(_backSubLabel);

            _backContainer.Add(backFrame);
            Add(_backContainer);

            _dragManipulator = new CardDragManipulator(this);
            this.AddManipulator(_dragManipulator);

            RegisterCallback<DetachFromPanelEvent>(_ => StopPulse());
        }

        public void SetData(CardVisualData data)
        {
            _data = data;

            _badgeLabel.text = string.IsNullOrEmpty(data.BadgeText) ? data.DeckKind.ToString().ToUpperInvariant() : data.BadgeText;
            _titleLabel.text = string.IsNullOrEmpty(data.Title) ? data.CardId : data.Title;
            _subtitleLabel.text = data.Subtitle ?? string.Empty;
            _subtitleLabel.style.display = string.IsNullOrEmpty(data.Subtitle) ? DisplayStyle.None : DisplayStyle.Flex;
            _bodyLabel.text = data.BodyText ?? string.Empty;

            _footerTagLabel.text = data.RequiresTarget
                ? "TARGET PLAYER"
                : (data.IsReaction ? "REAKSYON" : data.DeckKind.ToString().ToUpperInvariant());

            _backCrestLabel.text = data.DeckKind == DeckKind.Sumpa ? "SUMPA" : "ATHANASIA";
            _backSubLabel.text = data.DeckKind.ToString().ToUpperInvariant();

            Color accent = data.AccentColor.a > 0.01f ? data.AccentColor : new Color32(0xC8, 0x92, 0x3A, 0xFF);
            _accentBar.style.backgroundColor = accent;
            _badgeLabel.style.color = accent;

            EnableInClassList("physical-card--disabled", data.IsDisabled);
        }

        public void SetPlayableState(bool playable, bool urgentSangga = false)
        {
            _isPlayable = playable;
            _isUrgentSangga = urgentSangga;

            EnableInClassList("physical-card--playable", playable && !urgentSangga);
            EnableInClassList("physical-card--sangga-urgent", urgentSangga);
            EnableInClassList("physical-card--disabled", !playable && _data.DeckKind == DeckKind.Biyaya);

            if (urgentSangga)
            {
                StartPulse();
            }
            else
            {
                StopPulse();
            }
        }

        public void SetSelected(bool selected)
        {
            _isSelected = selected;
            EnableInClassList("physical-card--selected", selected);
        }

        public void SetCompact(bool compact)
        {
            EnableInClassList("physical-card--compact", compact);
        }

        public void SetSpotlight(bool spotlight)
        {
            EnableInClassList("physical-card--spotlight", spotlight);
        }

        public void SetDraggable(bool draggable)
        {
            _isDraggable = draggable;
        }

        public void SetFaceUp(bool faceUp, bool animate = true)
        {
            if (_isFaceUp == faceUp) return;
            _isFaceUp = faceUp;

            if (!animate || panel == null)
            {
                ApplyFaceVisibility();
                RemoveFromClassList("physical-card--flipping");
                return;
            }

            _flipSchedule?.Pause();
            AddToClassList("physical-card--flipping");
            _flipSchedule = schedule.Execute(() =>
            {
                ApplyFaceVisibility();
                RemoveFromClassList("physical-card--flipping");
            }).StartingIn(140);
        }

        public void Flip(bool animate = true)
        {
            SetFaceUp(!_isFaceUp, animate);
        }

        private void ApplyFaceVisibility()
        {
            _frontContainer.style.display = _isFaceUp ? DisplayStyle.Flex : DisplayStyle.None;
            _backContainer.style.display = _isFaceUp ? DisplayStyle.None : DisplayStyle.Flex;
            _accentBar.style.display = _isFaceUp ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void StartPulse()
        {
            if (_pulseSchedule != null) return;
            _pulseOn = true;
            AddToClassList("physical-card--sangga-pulse");
            _pulseSchedule = schedule.Execute(() =>
            {
                if (!_isUrgentSangga)
                {
                    StopPulse();
                    return;
                }
                _pulseOn = !_pulseOn;
                EnableInClassList("physical-card--sangga-pulse", _pulseOn);
            }).Every(420);
        }

        private void StopPulse()
        {
            _pulseSchedule?.Pause();
            _pulseSchedule = null;
            _pulseOn = false;
            RemoveFromClassList("physical-card--sangga-pulse");
        }

        private void NotifyClicked()
        {
            OnCardClicked?.Invoke(this);
        }

        private void NotifyDragStarted(Vector2 screenPos)
        {
            AddToClassList("physical-card--dragging");
            OnCardDragStarted?.Invoke(this, screenPos);
        }

        private void NotifyDragMoved(Vector2 screenPos)
        {
            OnCardDragMoved?.Invoke(this, screenPos);
        }

        private void NotifyDropped(Vector2 screenPos)
        {
            RemoveFromClassList("physical-card--dragging");
            style.translate = StyleKeyword.Null;
            OnCardDropped?.Invoke(this, screenPos);
        }

        private sealed class CardDragManipulator : PointerManipulator
        {
            private const float DragThresholdPx = 8f;
            private readonly CardElement _card;
            private bool _pointerDown;
            private bool _isDragging;
            private int _pointerId = -1;
            private Vector2 _startPanelPos;

            public CardDragManipulator(CardElement card)
            {
                _card = card;
                activators.Add(new ManipulatorActivationFilter { button = MouseButton.LeftMouse });
            }

            protected override void RegisterCallbacksOnTarget()
            {
                target.RegisterCallback<PointerDownEvent>(OnPointerDown);
                target.RegisterCallback<PointerMoveEvent>(OnPointerMove);
                target.RegisterCallback<PointerUpEvent>(OnPointerUp);
                target.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            }

            protected override void UnregisterCallbacksFromTarget()
            {
                target.UnregisterCallback<PointerDownEvent>(OnPointerDown);
                target.UnregisterCallback<PointerMoveEvent>(OnPointerMove);
                target.UnregisterCallback<PointerUpEvent>(OnPointerUp);
                target.UnregisterCallback<PointerCancelEvent>(OnPointerCancel);
            }

            private void OnPointerDown(PointerDownEvent evt)
            {
                if (!CanStartManipulation(evt)) return;
                _pointerDown = true;
                _isDragging = false;
                _pointerId = evt.pointerId;
                _startPanelPos = evt.position;
                target.CapturePointer(_pointerId);
                evt.StopPropagation();
            }

            private void OnPointerMove(PointerMoveEvent evt)
            {
                if (!_pointerDown || evt.pointerId != _pointerId) return;
                Vector2 delta = (Vector2)evt.position - _startPanelPos;

                if (!_isDragging && _card._isDraggable && delta.magnitude >= DragThresholdPx)
                {
                    _isDragging = true;
                    _card.NotifyDragStarted(PanelToScreen(evt.position));
                }

                if (_isDragging)
                {
                    _card.style.translate = new Translate(delta.x, delta.y, 0f);
                    _card.NotifyDragMoved(PanelToScreen(evt.position));
                }
            }

            private void OnPointerUp(PointerUpEvent evt)
            {
                if (!_pointerDown || evt.pointerId != _pointerId) return;
                _pointerDown = false;
                if (target.HasPointerCapture(_pointerId))
                {
                    target.ReleasePointer(_pointerId);
                }

                if (_isDragging)
                {
                    _isDragging = false;
                    _card.NotifyDropped(PanelToScreen(evt.position));
                }
                else
                {
                    _card.NotifyClicked();
                }

                evt.StopPropagation();
            }

            private void OnPointerCancel(PointerCancelEvent evt)
            {
                if (!_pointerDown || evt.pointerId != _pointerId) return;
                _pointerDown = false;
                if (target.HasPointerCapture(_pointerId))
                {
                    target.ReleasePointer(_pointerId);
                }

                if (_isDragging)
                {
                    _isDragging = false;
                    _card.NotifyDropped(PanelToScreen(evt.position));
                }
            }

            private Vector2 PanelToScreen(Vector2 panelPos)
            {
                if (_card.panel == null) return panelPos;
                float pw = _card.panel.visualTree.layout.width;
                float ph = _card.panel.visualTree.layout.height;
                float sx = pw > 1f ? (panelPos.x / pw) * Screen.width : panelPos.x;
                float sy = ph > 1f ? (1f - (panelPos.y / ph)) * Screen.height : panelPos.y;
                return new Vector2(sx, sy);
            }
        }
    }
}
