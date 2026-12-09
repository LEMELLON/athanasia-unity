using Athanasia.Audio;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Athanasia.Cards
{
    /// <summary>
    /// Tucked corner face-down Sumpa identity card.
    /// Press-and-hold (or tap-toggle) smoothly 3D-flips 0° -> 180° to reveal
    /// secret role (Aninag / Anino), Sumpa creature name, and Filipino clue text.
    /// </summary>
    public class SumpaPeekCard : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        [Header("Theme & Audio")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private TabletopAudioController audioController;

        [Header("Card Roots")]
        [SerializeField] private RectTransform flipRoot;
        [SerializeField] private GameObject backRoot;
        [SerializeField] private GameObject faceRoot;

        [Header("Face-Down Back Elements")]
        [SerializeField] private Image backBackground;
        [SerializeField] private TMP_Text backTitleText;
        [SerializeField] private TMP_Text backHintText;

        [Header("Face-Up Revealed Elements")]
        [SerializeField] private Image faceBackground;
        [SerializeField] private Image roleBadgeBackground;
        [SerializeField] private TMP_Text roleText;
        [SerializeField] private TMP_Text sumpaNameText;
        [SerializeField] private TMP_Text clueText;

        [Header("Flip Settings")]
        [SerializeField] private float flipSpeedDegPerSec = 720f;
        [SerializeField] private float tapThresholdSeconds = 0.22f;

        private PlayerRole _role;
        private SumpaIdentity _sumpa;
        private float _currentAngle;
        private float _targetAngle;
        private float _pointerDownTime;
        private bool _isPointerHeld;
        private bool _wasOpenOnDown;
        private bool _built;

        public bool IsRevealed { get; private set; }
        public float CurrentFlipAngle => _currentAngle;

        private void Awake()
        {
            if (flipRoot != null && backRoot != null && faceRoot != null)
            {
                _built = true;
                ApplyFlipVisuals();
            }
        }

        private void Update()
        {
            if (Mathf.Approximately(_currentAngle, _targetAngle))
            {
                return;
            }

            _currentAngle = Mathf.MoveTowards(_currentAngle, _targetAngle, flipSpeedDegPerSec * Time.deltaTime);
            ApplyFlipVisuals();
        }

        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_built)
            {
                return;
            }

            RectTransform rootRect = GetComponent<RectTransform>();
            if (rootRect == null)
            {
                rootRect = gameObject.AddComponent<RectTransform>();
            }
            rootRect.sizeDelta = new Vector2(150f, 200f);

            // Ensure root has a transparent raycast target so pointer events always fire.
            Image hitTarget = GetComponent<Image>();
            if (hitTarget == null)
            {
                hitTarget = gameObject.AddComponent<Image>();
                hitTarget.color = new Color(0f, 0f, 0f, 0f);
            }
            hitTarget.raycastTarget = true;

            if (flipRoot == null)
            {
                var flipGo = new GameObject("FlipRoot", typeof(RectTransform));
                flipGo.transform.SetParent(transform, false);
                flipRoot = flipGo.GetComponent<RectTransform>();
                flipRoot.anchorMin = Vector2.zero;
                flipRoot.anchorMax = Vector2.one;
                flipRoot.offsetMin = Vector2.zero;
                flipRoot.offsetMax = Vector2.zero;
            }

            if (backRoot == null)
            {
                backRoot = BuildBackSide(flipRoot);
            }

            if (faceRoot == null)
            {
                faceRoot = BuildFaceSide(flipRoot);
            }

            _built = true;
            ApplyThemeColors();
            ApplyFlipVisuals();
        }

        public void SetIdentity(PlayerRole role, SumpaIdentity sumpa, AthanasiaThemeSO themeAsset = null)
        {
            _role = role;
            _sumpa = sumpa;
            EnsureBuilt(themeAsset);

            SumpaCard card = CardsDatabase.GetSumpa(sumpa);
            if (roleText != null)
            {
                roleText.text = role == PlayerRole.anino ? "ANINO" : "ANINAG";
            }

            if (sumpaNameText != null)
            {
                sumpaNameText.text = sumpa.ToString();
            }

            if (clueText != null)
            {
                clueText.text = card != null ? card.ClueText : string.Empty;
            }

            ApplyThemeColors();
        }

        public void SetRevealed(bool revealed, bool instant = false)
        {
            if (!_built)
            {
                EnsureBuilt(theme);
            }

            if (IsRevealed != revealed && audioController != null && !instant)
            {
                audioController.PlayCardFlip();
            }

            IsRevealed = revealed;
            _targetAngle = revealed ? 180f : 0f;
            if (instant)
            {
                _currentAngle = _targetAngle;
                ApplyFlipVisuals();
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _isPointerHeld = true;
            _pointerDownTime = Time.unscaledTime;
            _wasOpenOnDown = IsRevealed;

            if (!IsRevealed)
            {
                SetRevealed(true);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_isPointerHeld)
            {
                return;
            }

            _isPointerHeld = false;
            float heldDuration = Time.unscaledTime - _pointerDownTime;
            if (heldDuration >= tapThresholdSeconds)
            {
                SetRevealed(false);
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            float heldDuration = Time.unscaledTime - _pointerDownTime;
            if (heldDuration < tapThresholdSeconds)
            {
                SetRevealed(!_wasOpenOnDown);
            }
        }

        private void ApplyFlipVisuals()
        {
            if (flipRoot != null)
            {
                flipRoot.localEulerAngles = new Vector3(0f, _currentAngle, 0f);
            }

            bool showFace = _currentAngle >= 90f;
            if (backRoot != null)
            {
                backRoot.SetActive(!showFace);
            }
            if (faceRoot != null)
            {
                faceRoot.SetActive(showFace);
            }
        }

        private void ApplyThemeColors()
        {
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color ink = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color roleColor = _role == PlayerRole.anino
                ? (theme != null ? theme.Liyabarya : new Color32(0xA8, 0x24, 0x24, 0xFF))
                : (theme != null ? theme.Talvaris : new Color32(0x3E, 0x6B, 0x24, 0xFF));

            if (backBackground != null) backBackground.color = parchmentDark;
            if (backTitleText != null) backTitleText.color = gold;
            if (backHintText != null) backHintText.color = parchmentLight;

            if (faceBackground != null) faceBackground.color = parchmentLight;
            if (roleBadgeBackground != null) roleBadgeBackground.color = roleColor;
            if (roleText != null) roleText.color = Color.white;
            if (sumpaNameText != null) sumpaNameText.color = ink;
            if (clueText != null) clueText.color = ink;
        }

        private GameObject BuildBackSide(RectTransform parent)
        {
            var go = new GameObject("BackRoot", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            backBackground = go.GetComponent<Image>();
            backBackground.raycastTarget = false;

            backTitleText = CreateText(go.transform, "BackTitle", "SUMPA", 16f, FontStyles.Bold, TextAlignmentOptions.Center);
            RectTransform titleRt = backTitleText.rectTransform;
            titleRt.anchorMin = new Vector2(0.1f, 0.52f);
            titleRt.anchorMax = new Vector2(0.9f, 0.78f);
            titleRt.offsetMin = Vector2.zero;
            titleRt.offsetMax = Vector2.zero;

            backHintText = CreateText(go.transform, "BackHint", "Hold or tap to peek", 11f, FontStyles.Italic, TextAlignmentOptions.Center);
            RectTransform hintRt = backHintText.rectTransform;
            hintRt.anchorMin = new Vector2(0.08f, 0.22f);
            hintRt.anchorMax = new Vector2(0.92f, 0.45f);
            hintRt.offsetMin = Vector2.zero;
            hintRt.offsetMax = Vector2.zero;

            return go;
        }

        private GameObject BuildFaceSide(RectTransform parent)
        {
            var go = new GameObject("FaceRoot", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            // Counter-rotate 180 deg on Y so text reads forward when flipRoot is at 180 deg.
            rt.localEulerAngles = new Vector3(0f, 180f, 0f);

            faceBackground = go.GetComponent<Image>();
            faceBackground.raycastTarget = false;

            var badgeGo = new GameObject("RoleBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(go.transform, false);
            RectTransform badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(0.08f, 0.78f);
            badgeRt.anchorMax = new Vector2(0.92f, 0.93f);
            badgeRt.offsetMin = Vector2.zero;
            badgeRt.offsetMax = Vector2.zero;
            roleBadgeBackground = badgeGo.GetComponent<Image>();
            roleBadgeBackground.raycastTarget = false;

            roleText = CreateText(badgeGo.transform, "RoleText", "ANINAG", 12f, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(roleText.rectTransform);

            sumpaNameText = CreateText(go.transform, "SumpaName", "BAKUNAWA", 14f, FontStyles.Bold, TextAlignmentOptions.Center);
            RectTransform nameRt = sumpaNameText.rectTransform;
            nameRt.anchorMin = new Vector2(0.06f, 0.61f);
            nameRt.anchorMax = new Vector2(0.94f, 0.76f);
            nameRt.offsetMin = Vector2.zero;
            nameRt.offsetMax = Vector2.zero;

            clueText = CreateText(go.transform, "ClueText", string.Empty, 10.5f, FontStyles.Normal, TextAlignmentOptions.Top);
            clueText.textWrappingMode = TextWrappingModes.Normal;
            RectTransform clueRt = clueText.rectTransform;
            clueRt.anchorMin = new Vector2(0.08f, 0.08f);
            clueRt.anchorMax = new Vector2(0.92f, 0.59f);
            clueRt.offsetMin = Vector2.zero;
            clueRt.offsetMax = Vector2.zero;

            return go;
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
    }
}
