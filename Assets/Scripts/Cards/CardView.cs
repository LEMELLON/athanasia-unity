using System;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Athanasia.Cards
{
    /// <summary>
    /// Double-sided 2.5D physical uGUI card with spring motion, Y-axis flip, hover tilt, and playable/reaction glow.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class CardView : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerDownHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IPointerClickHandler
    {
        public static readonly Vector2 DefaultCardSize = new Vector2(156f, 224f);

        [Header("Hierarchy References (Optional - Auto-Built if Null)")]
        [SerializeField] private RectTransform flipPivot;
        [SerializeField] private GameObject frontRoot;
        [SerializeField] private GameObject backRoot;
        [SerializeField] private Canvas overrideCanvas;
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("Front Visuals")]
        [SerializeField] private Image frontBackground;
        [SerializeField] private Image frontBorder;
        [SerializeField] private Image accentBanner;
        [SerializeField] private Image rimGlow;
        [SerializeField] private Image dimOverlay;
        [SerializeField] private TMP_Text badgeText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private TMP_Text bodyText;

        [Header("Back Visuals")]
        [SerializeField] private Image backBackground;
        [SerializeField] private Image backBorder;
        [SerializeField] private TMP_Text backDeckText;

        [Header("Motion Tuning")]
        [SerializeField] private float positionSmoothTime = 0.085f;
        [SerializeField] private float rotationSpeed = 14f;
        [SerializeField] private float scaleSpeed = 14f;
        [SerializeField] private float flipSpeed = 12f;
        [SerializeField] private float maxHoverTiltDeg = 9f;

        private RectTransform _rectTransform;
        private AthanasiaThemeSO _theme;
        private CardVisualData _data;
        private bool _built;

        private Vector2 _targetAnchoredPos;
        private Vector2 _posVelocity;
        private float _targetZRotDeg;
        private float _currentZRotDeg;
        private float _targetScale = 1f;
        private float _currentScale = 1f;
        private float _targetFlipDeg;
        private float _currentFlipDeg;

        private Vector2 _hoverTiltDeg;
        private bool _isHovered;
        private bool _isDragging;
        private bool _wasDraggedThisPress;
        private bool _isPlayable = true;
        private bool _isUrgentReaction;
        private bool _isInteractable = true;

        public CardVisualData Data => _data;
        public RectTransform RectTransform => _rectTransform != null ? _rectTransform : (_rectTransform = GetComponent<RectTransform>());
        public bool IsHovered => _isHovered;
        public bool IsDragging => _isDragging;
        public bool IsPlayable => _isPlayable;
        public bool IsUrgentReaction => _isUrgentReaction;
        public float CurrentFlipAngle => _currentFlipDeg;

        public event Action<CardView, bool> OnHoverChanged;
        public event Action<CardView> OnCardClicked;
        public event Action<CardView, PointerEventData> OnDragStarted;
        public event Action<CardView, PointerEventData> OnDragging;
        public event Action<CardView, PointerEventData> OnDragEnded;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            if (overrideCanvas == null)
            {
                overrideCanvas = GetComponent<Canvas>();
            }
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            // Smooth spring interpolation for position, scale, Z-rotation, and Y-flip.
            Vector2 nextPos = Vector2.SmoothDamp(
                RectTransform.anchoredPosition,
                _targetAnchoredPos,
                ref _posVelocity,
                positionSmoothTime,
                Mathf.Infinity,
                dt);
            RectTransform.anchoredPosition = nextPos;

            float rotT = 1f - Mathf.Exp(-rotationSpeed * dt);
            _currentZRotDeg = Mathf.LerpAngle(_currentZRotDeg, _targetZRotDeg, rotT);

            float scaleT = 1f - Mathf.Exp(-scaleSpeed * dt);
            _currentScale = Mathf.Lerp(_currentScale, _targetScale * (_isDragging ? 1.1f : 1f), scaleT);
            RectTransform.localScale = Vector3.one * _currentScale;

            float flipT = 1f - Mathf.Exp(-flipSpeed * dt);
            _currentFlipDeg = Mathf.LerpAngle(_currentFlipDeg, _targetFlipDeg, flipT);
            if (_currentFlipDeg < 0f)
            {
                _currentFlipDeg += 360f;
            }

            Vector2 desiredTilt = (_isHovered && !_isDragging && _isInteractable) ? _hoverTiltDeg : Vector2.zero;
            Vector3 pivotEuler = flipPivot != null ? flipPivot.localEulerAngles : Vector3.zero;
            float nextTiltX = Mathf.LerpAngle(pivotEuler.x, desiredTilt.x, rotT);
            float nextTiltY = _currentFlipDeg + Mathf.LerpAngle(0f, desiredTilt.y, rotT);

            RectTransform.localEulerAngles = new Vector3(0f, 0f, _currentZRotDeg);
            if (flipPivot != null)
            {
                flipPivot.localEulerAngles = new Vector3(nextTiltX, nextTiltY, 0f);
                UpdateFaceVisibility(flipPivot.localEulerAngles.y);
            }
            else
            {
                UpdateFaceVisibility(_currentFlipDeg);
            }

            UpdatePlayableVisuals();
        }

        /// <summary>
        /// Ensures all uGUI child objects exist so the card works even when instantiated without a prefab.
        /// </summary>
        public void EnsureBuilt(AthanasiaThemeSO theme = null)
        {
            if (theme != null)
            {
                _theme = theme;
            }
            else if (_theme == null)
            {
                _theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
            }

            if (_built && flipPivot != null && frontRoot != null && backRoot != null)
            {
                return;
            }

            _rectTransform = GetComponent<RectTransform>();
            if (_rectTransform.sizeDelta.sqrMagnitude < 1f)
            {
                _rectTransform.sizeDelta = DefaultCardSize;
            }

            if (overrideCanvas == null)
            {
                overrideCanvas = gameObject.GetComponent<Canvas>();
                if (overrideCanvas == null)
                {
                    overrideCanvas = gameObject.AddComponent<Canvas>();
                }
            }
            overrideCanvas.overrideSorting = true;

            if (gameObject.GetComponent<GraphicRaycaster>() == null)
            {
                gameObject.AddComponent<GraphicRaycaster>();
            }

            if (canvasGroup == null)
            {
                canvasGroup = gameObject.GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                {
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            if (flipPivot == null)
            {
                GameObject pivotGo = new GameObject("FlipPivot", typeof(RectTransform));
                flipPivot = pivotGo.GetComponent<RectTransform>();
                flipPivot.SetParent(_rectTransform, false);
                StretchFull(flipPivot);
            }

            if (rimGlow == null)
            {
                rimGlow = CreateImage("RimGlow", flipPivot, new Color(1f, 0.85f, 0.35f, 0f));
                RectTransform glowRt = rimGlow.rectTransform;
                StretchFull(glowRt);
                glowRt.offsetMin = new Vector2(-6f, -6f);
                glowRt.offsetMax = new Vector2(6f, 6f);
                rimGlow.raycastTarget = false;
            }

            if (frontRoot == null)
            {
                frontRoot = BuildFrontHierarchy(flipPivot);
            }

            if (backRoot == null)
            {
                backRoot = BuildBackHierarchy(flipPivot);
            }

            backRoot.transform.localEulerAngles = new Vector3(0f, 180f, 0f);
            _built = true;
            UpdateFaceVisibility(_currentFlipDeg);
        }

        public void SetData(CardVisualData data, AthanasiaThemeSO theme, bool faceUp = true)
        {
            EnsureBuilt(theme);
            _data = data;

            Color accent = data.AccentColor.a > 0.01f ? data.AccentColor : _theme.AntiqueGold;

            if (frontBackground != null)
            {
                frontBackground.color = _theme.ParchmentLight;
            }
            if (frontBorder != null)
            {
                frontBorder.color = accent;
            }
            if (accentBanner != null)
            {
                accentBanner.color = accent;
            }
            if (badgeText != null)
            {
                badgeText.text = string.IsNullOrEmpty(data.BadgeText) ? data.DeckKind.ToString().ToUpperInvariant() : data.BadgeText;
                badgeText.color = _theme.ParchmentLight;
            }
            if (titleText != null)
            {
                titleText.text = data.Title ?? string.Empty;
                titleText.color = _theme.InkSepia;
            }
            if (subtitleText != null)
            {
                subtitleText.text = data.Subtitle ?? string.Empty;
                subtitleText.color = _theme.ParchmentDark;
            }
            if (bodyText != null)
            {
                bodyText.text = data.BodyText ?? string.Empty;
                bodyText.color = _theme.InkSepia;
            }

            if (backBackground != null)
            {
                backBackground.color = _theme.BackdropDark;
            }
            if (backBorder != null)
            {
                backBorder.color = accent;
            }
            if (backDeckText != null)
            {
                backDeckText.text = $"ATHANASIA\n<size=70%>{data.DeckKind.ToString().ToUpperInvariant()}</size>";
                backDeckText.color = _theme.AntiqueGold;
            }

            float initialFlip = faceUp ? 0f : 180f;
            _targetFlipDeg = initialFlip;
            _currentFlipDeg = initialFlip;
            if (flipPivot != null)
            {
                flipPivot.localEulerAngles = new Vector3(0f, initialFlip, 0f);
            }
            UpdateFaceVisibility(initialFlip);
        }

        public void SetPlayableState(bool playable, bool urgentReaction)
        {
            _isPlayable = playable;
            _isUrgentReaction = urgentReaction;
            UpdatePlayableVisuals();
        }

        public void SetInteractable(bool interactable)
        {
            _isInteractable = interactable;
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = interactable;
            }
        }

        public void SetSortingOrder(int order)
        {
            if (overrideCanvas != null)
            {
                overrideCanvas.overrideSorting = true;
                overrideCanvas.sortingOrder = order;
            }
        }

        public void MoveToTarget(Vector2 anchoredPos, float zRotDeg, float scale, float flipDeg, bool instant = false)
        {
            _targetAnchoredPos = anchoredPos;
            _targetZRotDeg = zRotDeg;
            _targetScale = scale;
            _targetFlipDeg = flipDeg;

            if (instant)
            {
                _posVelocity = Vector2.zero;
                RectTransform.anchoredPosition = anchoredPos;
                _currentZRotDeg = zRotDeg;
                RectTransform.localEulerAngles = new Vector3(0f, 0f, zRotDeg);
                _currentScale = scale;
                RectTransform.localScale = Vector3.one * scale;
                _currentFlipDeg = flipDeg;
                if (flipPivot != null)
                {
                    flipPivot.localEulerAngles = new Vector3(0f, flipDeg, 0f);
                }
                UpdateFaceVisibility(flipDeg);
            }
        }

        public void SetDragPosition(Vector2 anchoredPos)
        {
            _targetAnchoredPos = anchoredPos;
            _posVelocity = Vector2.zero;
            RectTransform.anchoredPosition = anchoredPos;
        }

        private void UpdateFaceVisibility(float yAngle)
        {
            float normalized = Mathf.Repeat(yAngle, 360f);
            bool showBack = normalized > 90f && normalized < 270f;
            if (frontRoot != null && frontRoot.activeSelf == showBack)
            {
                frontRoot.SetActive(!showBack);
            }
            if (backRoot != null && backRoot.activeSelf != showBack)
            {
                backRoot.SetActive(showBack);
            }
        }

        private void UpdatePlayableVisuals()
        {
            if (!_built)
            {
                return;
            }

            if (dimOverlay != null)
            {
                dimOverlay.enabled = !_isPlayable;
                dimOverlay.color = new Color(0.08f, 0.06f, 0.04f, _isPlayable ? 0f : 0.45f);
            }

            if (rimGlow != null)
            {
                if (_isPlayable && _isUrgentReaction)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8.5f);
                    Color cyan = new Color(0.14f, 0.85f, 0.95f, 0.85f);
                    Color crimson = new Color(0.92f, 0.18f, 0.24f, 0.85f);
                    rimGlow.enabled = true;
                    rimGlow.color = Color.Lerp(cyan, crimson, pulse);
                }
                else if (_isPlayable)
                {
                    float shimmer = 0.45f + 0.2f * Mathf.Sin(Time.unscaledTime * 3.2f);
                    Color gold = _theme != null ? _theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
                    rimGlow.enabled = true;
                    rimGlow.color = new Color(gold.r, gold.g, gold.b, _isHovered ? 0.9f : shimmer);
                }
                else
                {
                    rimGlow.enabled = false;
                }
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!_isInteractable)
            {
                return;
            }
            _isHovered = true;
            UpdateHoverTilt(eventData);
            OnHoverChanged?.Invoke(this, true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _hoverTiltDeg = Vector2.zero;
            OnHoverChanged?.Invoke(this, false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _wasDraggedThisPress = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!_isInteractable)
            {
                return;
            }
            _isDragging = true;
            _wasDraggedThisPress = true;
            OnDragStarted?.Invoke(this, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_isInteractable || !_isDragging)
            {
                return;
            }
            OnDragging?.Invoke(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_isDragging)
            {
                return;
            }
            _isDragging = false;
            OnDragEnded?.Invoke(this, eventData);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!_isInteractable || _wasDraggedThisPress)
            {
                return;
            }
            OnCardClicked?.Invoke(this);
        }

        private void UpdateHoverTilt(PointerEventData eventData)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                RectTransform,
                eventData.position,
                eventData.enterEventCamera,
                out Vector2 localPoint))
            {
                Vector2 halfSize = RectTransform.rect.size * 0.5f;
                float nx = halfSize.x > 1f ? Mathf.Clamp(localPoint.x / halfSize.x, -1f, 1f) : 0f;
                float ny = halfSize.y > 1f ? Mathf.Clamp(localPoint.y / halfSize.y, -1f, 1f) : 0f;
                _hoverTiltDeg = new Vector2(-ny * maxHoverTiltDeg, nx * maxHoverTiltDeg);
            }
        }

        private GameObject BuildFrontHierarchy(RectTransform parent)
        {
            GameObject root = new GameObject("FrontRoot", typeof(RectTransform));
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            StretchFull(rt);

            frontBorder = CreateImage("Border", rt, _theme.AntiqueGold);
            StretchFull(frontBorder.rectTransform);

            frontBackground = CreateImage("Background", rt, _theme.ParchmentLight);
            StretchFull(frontBackground.rectTransform);
            frontBackground.rectTransform.offsetMin = new Vector2(4f, 4f);
            frontBackground.rectTransform.offsetMax = new Vector2(-4f, -4f);

            accentBanner = CreateImage("AccentBanner", rt, _theme.AntiqueGold);
            RectTransform bannerRt = accentBanner.rectTransform;
            bannerRt.anchorMin = new Vector2(0f, 1f);
            bannerRt.anchorMax = new Vector2(1f, 1f);
            bannerRt.pivot = new Vector2(0.5f, 1f);
            bannerRt.offsetMin = new Vector2(8f, -34f);
            bannerRt.offsetMax = new Vector2(-8f, -8f);
            accentBanner.raycastTarget = false;

            badgeText = CreateTmp("Badge", bannerRt, 11f, FontStyles.Bold, TextAlignmentOptions.Center, _theme.ParchmentLight);
            StretchFull(badgeText.rectTransform);

            titleText = CreateTmp("Title", rt, 15f, FontStyles.Bold, TextAlignmentOptions.Top, _theme.InkSepia);
            RectTransform titleRt = titleText.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.offsetMin = new Vector2(10f, -72f);
            titleRt.offsetMax = new Vector2(-10f, -38f);

            subtitleText = CreateTmp("Subtitle", rt, 10f, FontStyles.Italic, TextAlignmentOptions.Top, _theme.ParchmentDark);
            RectTransform subRt = subtitleText.rectTransform;
            subRt.anchorMin = new Vector2(0f, 1f);
            subRt.anchorMax = new Vector2(1f, 1f);
            subRt.pivot = new Vector2(0.5f, 1f);
            subRt.offsetMin = new Vector2(10f, -92f);
            subRt.offsetMax = new Vector2(-10f, -72f);

            bodyText = CreateTmp("Body", rt, 11.5f, FontStyles.Normal, TextAlignmentOptions.TopLeft, _theme.InkSepia);
            RectTransform bodyRt = bodyText.rectTransform;
            bodyRt.anchorMin = new Vector2(0f, 0f);
            bodyRt.anchorMax = new Vector2(1f, 1f);
            bodyRt.offsetMin = new Vector2(12f, 12f);
            bodyRt.offsetMax = new Vector2(-12f, -96f);

            dimOverlay = CreateImage("DimOverlay", rt, new Color(0f, 0f, 0f, 0f));
            StretchFull(dimOverlay.rectTransform);
            dimOverlay.raycastTarget = false;
            dimOverlay.enabled = false;

            return root;
        }

        private GameObject BuildBackHierarchy(RectTransform parent)
        {
            GameObject root = new GameObject("BackRoot", typeof(RectTransform));
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            StretchFull(rt);

            backBorder = CreateImage("BackBorder", rt, _theme.AntiqueGold);
            StretchFull(backBorder.rectTransform);

            backBackground = CreateImage("BackBackground", rt, _theme.BackdropDark);
            StretchFull(backBackground.rectTransform);
            backBackground.rectTransform.offsetMin = new Vector2(5f, 5f);
            backBackground.rectTransform.offsetMax = new Vector2(-5f, -5f);

            backDeckText = CreateTmp("BackEmblem", rt, 16f, FontStyles.Bold, TextAlignmentOptions.Center, _theme.AntiqueGold);
            StretchFull(backDeckText.rectTransform);
            return root;
        }

        private static Image CreateImage(string name, RectTransform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        private static TMP_Text CreateTmp(
            string name,
            RectTransform parent,
            float fontSize,
            FontStyles style,
            TextAlignmentOptions alignment,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
