using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Athanasia.Cards
{
    [Serializable]
    public struct CardTargetCandidate
    {
        public string PlayerId;
        public string DisplayName;
        public Vector2 ScreenPosition;
        public float HitRadius;
        public bool IsValid;
        public string InvalidReason;
    }

    /// <summary>
    /// Renders a curved Bezier dotted arrow + arrowhead from a targeted Biyaya card (PALIT_ANYO / HATAK)
    /// to the pointer, highlighting valid same-realm opponents and showing an invalid-target badge otherwise.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class CardTargetArrow : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField, Range(6, 32)] private int dotCount = 16;
        [SerializeField] private float dotSize = 12f;
        [SerializeField] private float arrowHeadSize = 28f;
        [SerializeField] private float curveArcHeight = 110f;
        [SerializeField] private float defaultHitRadius = 56f;

        [Header("Optional Pre-Wired Visuals")]
        [SerializeField] private RectTransform dotsContainer;
        [SerializeField] private Image arrowHead;
        [SerializeField] private RectTransform invalidBadgeRoot;
        [SerializeField] private Image invalidBadgeBackground;
        [SerializeField] private TMP_Text invalidBadgeText;

        private readonly List<Image> _dots = new List<Image>();
        private readonly List<CardTargetCandidate> _cachedCandidates = new List<CardTargetCandidate>();

        private RectTransform _rectTransform;
        private Canvas _rootCanvas;
        private bool _built;
        private bool _isTargeting;
        private CardView _sourceCard;
        private BiyayaCardId _activeCardId;
        private string _hoveredPlayerId;
        private bool _hoveredIsValid;

        public bool IsTargeting => _isTargeting;

        /// <summary>
        /// Callback supplied by board/HUD to return opponent target candidates in screen space.
        /// </summary>
        public Func<BiyayaCardId, IReadOnlyList<CardTargetCandidate>> TargetProvider { get; set; }

        /// <summary>
        /// Raised when the hovered target candidate changes: (playerId or null, isValid).
        /// </summary>
        public event Action<string, bool> OnTargetHoverChanged;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            _rootCanvas = GetComponentInParent<Canvas>();
        }

        public void EnsureBuilt(AthanasiaThemeSO overrideTheme = null)
        {
            if (overrideTheme != null)
            {
                theme = overrideTheme;
            }
            else if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
            }

            if (_built)
            {
                return;
            }

            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }
            if (_rootCanvas == null)
            {
                _rootCanvas = GetComponentInParent<Canvas>();
            }

            if (dotsContainer == null)
            {
                GameObject containerGo = new GameObject("DotsContainer", typeof(RectTransform));
                dotsContainer = containerGo.GetComponent<RectTransform>();
                dotsContainer.SetParent(_rectTransform, false);
                dotsContainer.anchorMin = Vector2.zero;
                dotsContainer.anchorMax = Vector2.one;
                dotsContainer.offsetMin = Vector2.zero;
                dotsContainer.offsetMax = Vector2.zero;
            }

            for (int i = _dots.Count; i < dotCount; i++)
            {
                GameObject dotGo = new GameObject($"Dot_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                RectTransform rt = dotGo.GetComponent<RectTransform>();
                rt.SetParent(dotsContainer, false);
                rt.sizeDelta = new Vector2(dotSize, dotSize);
                Image img = dotGo.GetComponent<Image>();
                img.raycastTarget = false;
                img.color = theme.AntiqueGold;
                _dots.Add(img);
            }

            if (arrowHead == null)
            {
                GameObject headGo = new GameObject("ArrowHead", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                RectTransform headRt = headGo.GetComponent<RectTransform>();
                headRt.SetParent(_rectTransform, false);
                headRt.sizeDelta = new Vector2(arrowHeadSize, arrowHeadSize);
                arrowHead = headGo.GetComponent<Image>();
                arrowHead.raycastTarget = false;
                arrowHead.color = theme.AntiqueGold;
            }

            if (invalidBadgeRoot == null)
            {
                GameObject badgeGo = new GameObject("InvalidTargetBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                invalidBadgeRoot = badgeGo.GetComponent<RectTransform>();
                invalidBadgeRoot.SetParent(_rectTransform, false);
                invalidBadgeRoot.sizeDelta = new Vector2(220f, 34f);

                invalidBadgeBackground = badgeGo.GetComponent<Image>();
                invalidBadgeBackground.color = new Color(0.55f, 0.10f, 0.10f, 0.94f);
                invalidBadgeBackground.raycastTarget = false;

                GameObject txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                RectTransform txtRt = txtGo.GetComponent<RectTransform>();
                txtRt.SetParent(invalidBadgeRoot, false);
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(8f, 2f);
                txtRt.offsetMax = new Vector2(-8f, -2f);

                TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
                tmp.fontSize = 12f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = theme.ParchmentLight;
                tmp.raycastTarget = false;
                invalidBadgeText = tmp;
            }

            _built = true;
            SetArrowVisible(false);
        }

        public void BeginTargeting(CardView sourceCard, BiyayaCardId cardId, PointerEventData eventData)
        {
            EnsureBuilt();
            _sourceCard = sourceCard;
            _activeCardId = cardId;
            _isTargeting = true;
            _hoveredPlayerId = null;
            _hoveredIsValid = false;

            RefreshCandidates();
            SetArrowVisible(true);
            UpdateTargeting(eventData);
        }

        public void UpdateTargeting(PointerEventData eventData)
        {
            if (!_isTargeting || eventData == null)
            {
                return;
            }

            RefreshCandidates();

            Camera uiCam = GetEventCamera(eventData);
            Vector2 startLocal = GetSourceLocalPosition(uiCam);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rectTransform, eventData.position, uiCam, out Vector2 endLocal))
            {
                return;
            }

            CardTargetCandidate? hit = FindCandidateAtScreenPoint(eventData.position);
            string nextHoveredId = hit.HasValue ? hit.Value.PlayerId : null;
            bool nextIsValid = hit.HasValue && hit.Value.IsValid;

            if (!string.Equals(_hoveredPlayerId, nextHoveredId, StringComparison.Ordinal) || _hoveredIsValid != nextIsValid)
            {
                _hoveredPlayerId = nextHoveredId;
                _hoveredIsValid = nextIsValid;
                OnTargetHoverChanged?.Invoke(_hoveredPlayerId, _hoveredIsValid);
            }

            Color arrowColor;
            if (hit.HasValue)
            {
                arrowColor = hit.Value.IsValid
                    ? new Color32(0x3E, 0xA8, 0x4A, 0xFF)
                    : new Color32(0xC8, 0x28, 0x28, 0xFF);
            }
            else
            {
                arrowColor = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            }

            // Quadratic Bezier curve from card to pointer with upward tabletop arc.
            Vector2 mid = (startLocal + endLocal) * 0.5f;
            Vector2 control = mid + new Vector2(0f, curveArcHeight);

            for (int i = 0; i < _dots.Count; i++)
            {
                float t = (i + 0.5f) / (_dots.Count + 0.5f);
                Vector2 pos = EvaluateQuadraticBezier(startLocal, control, endLocal, t);
                Image dot = _dots[i];
                dot.rectTransform.anchoredPosition = pos;
                float scale = Mathf.Lerp(0.65f, 1.05f, t);
                dot.rectTransform.localScale = Vector3.one * scale;
                dot.color = arrowColor;
            }

            if (arrowHead != null)
            {
                arrowHead.rectTransform.anchoredPosition = endLocal;
                Vector2 tangent = EvaluateQuadraticBezierTangent(startLocal, control, endLocal, 0.98f);
                if (tangent.sqrMagnitude > 0.001f)
                {
                    float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg - 90f;
                    arrowHead.rectTransform.localEulerAngles = new Vector3(0f, 0f, angle);
                }
                arrowHead.color = arrowColor;
            }

            UpdateInvalidBadge(hit, endLocal);
        }

        public bool EndTargeting(PointerEventData eventData, out string targetPlayerId)
        {
            targetPlayerId = null;
            if (!_isTargeting)
            {
                return false;
            }

            RefreshCandidates();
            CardTargetCandidate? hit = eventData != null ? FindCandidateAtScreenPoint(eventData.position) : null;
            bool success = hit.HasValue && hit.Value.IsValid && !string.IsNullOrEmpty(hit.Value.PlayerId);
            if (success)
            {
                targetPlayerId = hit.Value.PlayerId;
            }

            CancelTargeting();
            return success;
        }

        public void CancelTargeting()
        {
            if (!_isTargeting)
            {
                return;
            }

            _isTargeting = false;
            _sourceCard = null;

            if (!string.IsNullOrEmpty(_hoveredPlayerId))
            {
                _hoveredPlayerId = null;
                _hoveredIsValid = false;
                OnTargetHoverChanged?.Invoke(null, false);
            }

            SetArrowVisible(false);
        }

        private void RefreshCandidates()
        {
            _cachedCandidates.Clear();
            if (TargetProvider == null)
            {
                return;
            }

            IReadOnlyList<CardTargetCandidate> supplied = TargetProvider(_activeCardId);
            if (supplied == null)
            {
                return;
            }

            for (int i = 0; i < supplied.Count; i++)
            {
                _cachedCandidates.Add(supplied[i]);
            }
        }

        private CardTargetCandidate? FindCandidateAtScreenPoint(Vector2 screenPoint)
        {
            float bestDistSq = float.MaxValue;
            CardTargetCandidate? best = null;

            for (int i = 0; i < _cachedCandidates.Count; i++)
            {
                CardTargetCandidate c = _cachedCandidates[i];
                float radius = c.HitRadius > 1f ? c.HitRadius : defaultHitRadius;
                float distSq = (c.ScreenPosition - screenPoint).sqrMagnitude;
                if (distSq <= radius * radius && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = c;
                }
            }

            return best;
        }

        private void UpdateInvalidBadge(CardTargetCandidate? hit, Vector2 pointerLocal)
        {
            if (invalidBadgeRoot == null)
            {
                return;
            }

            bool showInvalid = hit.HasValue && !hit.Value.IsValid;
            invalidBadgeRoot.gameObject.SetActive(showInvalid);
            if (!showInvalid)
            {
                return;
            }

            invalidBadgeRoot.anchoredPosition = pointerLocal + new Vector2(0f, 38f);
            if (invalidBadgeText != null)
            {
                string reason = string.IsNullOrEmpty(hit.Value.InvalidReason)
                    ? "Ibang Lupain / Nakasarang Tarangkahan"
                    : hit.Value.InvalidReason;
                invalidBadgeText.text = reason;
            }
        }

        private Vector2 GetSourceLocalPosition(Camera uiCam)
        {
            if (_sourceCard == null)
            {
                return Vector2.zero;
            }

            Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(uiCam, _sourceCard.RectTransform.position);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_rectTransform, screenPos, uiCam, out Vector2 local);
            return local;
        }

        private Camera GetEventCamera(PointerEventData eventData)
        {
            if (_rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                return _rootCanvas.worldCamera != null ? _rootCanvas.worldCamera : eventData.pressEventCamera;
            }
            return null;
        }

        private void SetArrowVisible(bool visible)
        {
            if (dotsContainer != null)
            {
                dotsContainer.gameObject.SetActive(visible);
            }
            if (arrowHead != null)
            {
                arrowHead.gameObject.SetActive(visible);
            }
            if (invalidBadgeRoot != null && !visible)
            {
                invalidBadgeRoot.gameObject.SetActive(false);
            }
        }

        private static Vector2 EvaluateQuadraticBezier(Vector2 p0, Vector2 p1, Vector2 p2, float t)
        {
            float u = 1f - t;
            return (u * u * p0) + (2f * u * t * p1) + (t * t * p2);
        }

        private static Vector2 EvaluateQuadraticBezierTangent(Vector2 p0, Vector2 p1, Vector2 p2, float t)
        {
            return 2f * (1f - t) * (p1 - p0) + 2f * t * (p2 - p1);
        }
    }
}
