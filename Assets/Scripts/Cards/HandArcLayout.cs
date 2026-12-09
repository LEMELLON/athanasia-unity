using System;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Athanasia.Cards
{
    /// <summary>
    /// Manages the local player's UNO-style curved Biyaya hand fan at bottom center.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class HandArcLayout : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private CardCatalogSO catalog;
        [SerializeField] private CardTargetArrow targetArrow;
        [SerializeField] private TabletopAudioController audioController;
        [SerializeField] private CardView cardPrefab;

        [Header("Fan Layout Tuning")]
        [SerializeField] private float maxFanWidth = 760f;
        [SerializeField] private float idealCardSpacing = 112f;
        [SerializeField] private float maxArcAngleDeg = 12f;
        [SerializeField] private float arcDropY = 34f;
        [SerializeField] private float hoverLiftY = 46f;
        [SerializeField] private float hoverScale = 1.16f;
        [SerializeField] private float neighborPushX = 28f;
        [SerializeField] private float dragPlayThresholdY = 120f;
        [SerializeField] private int baseSortingOrder = 20;

        private readonly List<CardView> _activeCards = new List<CardView>();
        private readonly List<BiyayaCardId> _handIds = new List<BiyayaCardId>();

        private RectTransform _rectTransform;
        private Canvas _rootCanvas;
        private int _hoveredIndex = -1;
        private int _draggingIndex = -1;
        private bool _canPlayCards;
        private bool _sanggaWindowActive;
        private bool _isTargetPlayerInSangga;

        public IReadOnlyList<CardView> ActiveCards => _activeCards;

        /// <summary>
        /// Fired when the local player plays a card from their hand: (cardId, targetPlayerId or null).
        /// </summary>
        public event Action<BiyayaCardId, string> OnPlayCardRequested;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            _rootCanvas = GetComponentInParent<Canvas>();
        }

        public void Configure(
            AthanasiaThemeSO themeAsset,
            CardCatalogSO catalogAsset,
            CardTargetArrow arrow,
            TabletopAudioController audio = null)
        {
            if (themeAsset != null) theme = themeAsset;
            if (catalogAsset != null) catalog = catalogAsset;
            if (arrow != null) targetArrow = arrow;
            if (audio != null) audioController = audio;
        }

        public void SyncHand(
            IReadOnlyList<BiyayaCardId> hand,
            bool canPlayCards,
            bool sanggaWindowActive,
            bool isTargetPlayerInSangga,
            bool instant = false)
        {
            EnsureDependencies();

            _canPlayCards = canPlayCards;
            _sanggaWindowActive = sanggaWindowActive;
            _isTargetPlayerInSangga = isTargetPlayerInSangga;

            _handIds.Clear();
            if (hand != null)
            {
                for (int i = 0; i < hand.Count; i++)
                {
                    _handIds.Add(hand[i]);
                }
            }

            if (_draggingIndex >= _handIds.Count)
            {
                _draggingIndex = -1;
                if (targetArrow != null) targetArrow.CancelTargeting();
            }
            if (_hoveredIndex >= _handIds.Count)
            {
                _hoveredIndex = -1;
            }

            while (_activeCards.Count < _handIds.Count)
            {
                CardView spawned = SpawnCardView();
                _activeCards.Add(spawned);
            }

            while (_activeCards.Count > _handIds.Count)
            {
                int last = _activeCards.Count - 1;
                CardView removed = _activeCards[last];
                _activeCards.RemoveAt(last);
                if (removed != null)
                {
                    UnsubscribeCard(removed);
                    Destroy(removed.gameObject);
                }
            }

            for (int i = 0; i < _handIds.Count; i++)
            {
                BiyayaCardId id = _handIds[i];
                CardView view = _activeCards[i];
                CardVisualData visual = catalog.GetBiyayaVisual(id);
                view.SetData(visual, theme, faceUp: true);

                bool isSangga = id == BiyayaCardId.SANGGA;
                bool playable;
                bool urgentReaction = false;

                if (_sanggaWindowActive)
                {
                    playable = isSangga && _isTargetPlayerInSangga;
                    urgentReaction = playable;
                }
                else
                {
                    playable = _canPlayCards && !isSangga;
                }

                view.SetPlayableState(playable, urgentReaction);
                view.SetInteractable(true);
            }

            ReflowFan(instant);
        }

        public Vector2 GetHandAnchorPosition()
        {
            return _rectTransform != null ? _rectTransform.anchoredPosition : Vector2.zero;
        }

        public void ReflowFan(bool instant = false)
        {
            int count = _activeCards.Count;
            if (count == 0)
            {
                return;
            }

            float stepX = count <= 1
                ? 0f
                : Mathf.Min(idealCardSpacing, maxFanWidth / (count - 1));

            for (int i = 0; i < count; i++)
            {
                CardView card = _activeCards[i];
                if (card == null)
                {
                    continue;
                }

                if (i == _draggingIndex)
                {
                    card.SetSortingOrder(baseSortingOrder + count + 10);
                    continue;
                }

                float centeredIndex = i - (count - 1) * 0.5f;
                float norm = count <= 1 ? 0f : centeredIndex / ((count - 1) * 0.5f);

                float x = centeredIndex * stepX;
                float y = -(norm * norm) * arcDropY;
                float zRot = -norm * maxArcAngleDeg;
                float scale = 1f;
                int sortOrder = baseSortingOrder + i;

                if (_hoveredIndex >= 0 && _hoveredIndex < count)
                {
                    if (i == _hoveredIndex)
                    {
                        y += hoverLiftY;
                        zRot = 0f;
                        scale = hoverScale;
                        sortOrder = baseSortingOrder + count + 5;
                    }
                    else
                    {
                        float dir = i < _hoveredIndex ? -1f : 1f;
                        float distFactor = 1f / Mathf.Max(1f, Mathf.Abs(i - _hoveredIndex));
                        x += dir * neighborPushX * distFactor;
                    }
                }

                card.SetSortingOrder(sortOrder);
                card.MoveToTarget(new Vector2(x, y), zRot, scale, 0f, instant);
            }
        }

        private CardView SpawnCardView()
        {
            CardView view;
            if (cardPrefab != null)
            {
                view = Instantiate(cardPrefab, _rectTransform);
            }
            else
            {
                GameObject go = new GameObject("HandCard", typeof(RectTransform), typeof(CardView));
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.SetParent(_rectTransform, false);
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                view = go.GetComponent<CardView>();
            }

            view.EnsureBuilt(theme);
            view.OnHoverChanged += HandleCardHoverChanged;
            view.OnCardClicked += HandleCardClicked;
            view.OnDragStarted += HandleCardDragStarted;
            view.OnDragging += HandleCardDragging;
            view.OnDragEnded += HandleCardDragEnded;
            return view;
        }

        private void UnsubscribeCard(CardView view)
        {
            view.OnHoverChanged -= HandleCardHoverChanged;
            view.OnCardClicked -= HandleCardClicked;
            view.OnDragStarted -= HandleCardDragStarted;
            view.OnDragging -= HandleCardDragging;
            view.OnDragEnded -= HandleCardDragEnded;
        }

        private void HandleCardHoverChanged(CardView card, bool hovered)
        {
            int idx = _activeCards.IndexOf(card);
            if (idx < 0)
            {
                return;
            }

            if (hovered)
            {
                if (_hoveredIndex != idx)
                {
                    _hoveredIndex = idx;
                    ResolveAudio()?.PlayCardHover();
                }
            }
            else if (_hoveredIndex == idx)
            {
                _hoveredIndex = -1;
            }

            ReflowFan();
        }

        private void HandleCardClicked(CardView card)
        {
            if (!card.IsPlayable)
            {
                return;
            }

            if (!card.Data.RequiresTarget)
            {
                ResolveAudio()?.PlayCardSlam();
                OnPlayCardRequested?.Invoke(card.Data.BiyayaId, null);
            }
        }

        private void HandleCardDragStarted(CardView card, PointerEventData eventData)
        {
            int idx = _activeCards.IndexOf(card);
            if (idx < 0 || !card.IsPlayable)
            {
                return;
            }

            _draggingIndex = idx;
            card.SetSortingOrder(baseSortingOrder + _activeCards.Count + 10);

            if (card.Data.RequiresTarget && targetArrow != null)
            {
                targetArrow.EnsureBuilt(theme);
                targetArrow.BeginTargeting(card, card.Data.BiyayaId, eventData);
            }
        }

        private void HandleCardDragging(CardView card, PointerEventData eventData)
        {
            int idx = _activeCards.IndexOf(card);
            if (idx < 0 || idx != _draggingIndex)
            {
                return;
            }

            if (card.Data.RequiresTarget && targetArrow != null)
            {
                targetArrow.UpdateTargeting(eventData);
                return;
            }

            Camera uiCam = GetEventCamera(eventData);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _rectTransform,
                eventData.position,
                uiCam,
                out Vector2 localPos))
            {
                card.SetDragPosition(localPos);
            }
        }

        private void HandleCardDragEnded(CardView card, PointerEventData eventData)
        {
            int idx = _activeCards.IndexOf(card);
            if (idx < 0 || idx != _draggingIndex)
            {
                return;
            }

            _draggingIndex = -1;

            if (card.Data.RequiresTarget && targetArrow != null)
            {
                if (targetArrow.EndTargeting(eventData, out string targetPlayerId))
                {
                    ResolveAudio()?.PlayCardSlam();
                    OnPlayCardRequested?.Invoke(card.Data.BiyayaId, targetPlayerId);
                    return;
                }

                ReflowFan();
                return;
            }

            if (card.RectTransform.anchoredPosition.y >= dragPlayThresholdY && card.IsPlayable)
            {
                ResolveAudio()?.PlayCardSlam();
                OnPlayCardRequested?.Invoke(card.Data.BiyayaId, null);
                return;
            }

            ReflowFan();
        }

        private void EnsureDependencies()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }
            if (_rootCanvas == null)
            {
                _rootCanvas = GetComponentInParent<Canvas>();
            }
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
            }
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CardCatalogSO>();
                catalog.BuildFromDatabase(theme);
            }
        }

        private TabletopAudioController ResolveAudio()
        {
            if (audioController == null)
            {
                audioController = FindFirstObjectByType<TabletopAudioController>();
            }
            return audioController;
        }

        private Camera GetEventCamera(PointerEventData eventData)
        {
            if (_rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                return _rootCanvas.worldCamera != null ? _rootCanvas.worldCamera : eventData.pressEventCamera;
            }
            return null;
        }
    }
}
