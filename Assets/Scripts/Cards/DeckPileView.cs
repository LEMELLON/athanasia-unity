using System.Collections.Generic;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.Cards
{
    public enum TabletopDeckKind
    {
        Kapalaran,
        Biyaya,
        Pahiwatig,
        Pagsubok,
        HulingHamon
    }

    /// <summary>
    /// Physical stacked deck on the parchment tabletop with layered card backs,
    /// deck title label, remaining count badge, and flight anchor helpers.
    /// </summary>
    public class DeckPileView : MonoBehaviour
    {
        [Header("Identity & Theme")]
        [SerializeField] private TabletopDeckKind deckKind = TabletopDeckKind.Kapalaran;
        [SerializeField] private AthanasiaThemeSO theme;

        [Header("UI References")]
        [SerializeField] private RectTransform stackContainer;
        [SerializeField] private Image topCardBackImage;
        [SerializeField] private Image cardRimImage;
        [SerializeField] private TMP_Text labelText;
        [SerializeField] private TMP_Text countBadgeText;
        [SerializeField] private Image countBadgeBackground;

        [Header("Stack Visuals")]
        [SerializeField, Range(1, 8)] private int maxVisualLayers = 5;
        [SerializeField] private Vector2 layerOffset = new Vector2(2.5f, -2.5f);
        [SerializeField] private Vector2 cardSize = new Vector2(84f, 118f);

        private readonly List<Image> _layerImages = new List<Image>();
        private bool _built;
        private float _pulseTimer;

        public TabletopDeckKind DeckKind => deckKind;
        public int Count { get; private set; }

        private void Awake()
        {
            if (stackContainer != null && topCardBackImage != null && labelText != null && countBadgeText != null)
            {
                _built = true;
            }
        }

        private void Update()
        {
            if (_pulseTimer <= 0f)
            {
                return;
            }

            _pulseTimer = Mathf.Max(0f, _pulseTimer - Time.deltaTime);
            float t = _pulseTimer / 0.22f;
            float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.08f;
            if (stackContainer != null)
            {
                stackContainer.localScale = new Vector3(scale, scale, 1f);
            }
        }

        /// <summary>
        /// Programmatically builds the parchment-styled deck pile uGUI hierarchy if not pre-wired.
        /// </summary>
        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_built)
            {
                ApplyDeckStyle();
                return;
            }

            RectTransform rootRect = GetComponent<RectTransform>();
            if (rootRect == null)
            {
                rootRect = gameObject.AddComponent<RectTransform>();
            }
            rootRect.sizeDelta = new Vector2(cardSize.x + 20f, cardSize.y + 38f);

            if (stackContainer == null)
            {
                var stackGo = new GameObject("StackContainer", typeof(RectTransform));
                stackGo.transform.SetParent(transform, false);
                stackContainer = stackGo.GetComponent<RectTransform>();
                stackContainer.anchorMin = new Vector2(0.5f, 0.5f);
                stackContainer.anchorMax = new Vector2(0.5f, 0.5f);
                stackContainer.pivot = new Vector2(0.5f, 0.5f);
                stackContainer.anchoredPosition = new Vector2(0f, 8f);
                stackContainer.sizeDelta = cardSize;
            }

            _layerImages.Clear();
            for (int i = 0; i < maxVisualLayers; i++)
            {
                var layerGo = new GameObject($"CardLayer_{i}", typeof(RectTransform), typeof(Image));
                layerGo.transform.SetParent(stackContainer, false);
                RectTransform layerRect = layerGo.GetComponent<RectTransform>();
                layerRect.anchorMin = new Vector2(0.5f, 0.5f);
                layerRect.anchorMax = new Vector2(0.5f, 0.5f);
                layerRect.pivot = new Vector2(0.5f, 0.5f);
                layerRect.sizeDelta = cardSize;
                int depthFromTop = maxVisualLayers - 1 - i;
                layerRect.anchoredPosition = layerOffset * depthFromTop;

                Image layerImg = layerGo.GetComponent<Image>();
                layerImg.raycastTarget = false;
                _layerImages.Add(layerImg);
            }

            if (topCardBackImage == null)
            {
                var topGo = new GameObject("TopCardBack", typeof(RectTransform), typeof(Image));
                topGo.transform.SetParent(stackContainer, false);
                RectTransform topRect = topGo.GetComponent<RectTransform>();
                topRect.anchorMin = Vector2.zero;
                topRect.anchorMax = Vector2.one;
                topRect.offsetMin = Vector2.zero;
                topRect.offsetMax = Vector2.zero;
                topCardBackImage = topGo.GetComponent<Image>();
                topCardBackImage.raycastTarget = true;
            }

            if (cardRimImage == null)
            {
                var rimGo = new GameObject("CardRim", typeof(RectTransform), typeof(Image));
                rimGo.transform.SetParent(topCardBackImage.transform, false);
                RectTransform rimRect = rimGo.GetComponent<RectTransform>();
                rimRect.anchorMin = Vector2.zero;
                rimRect.anchorMax = Vector2.one;
                rimRect.offsetMin = new Vector2(4f, 4f);
                rimRect.offsetMax = new Vector2(-4f, -4f);
                cardRimImage = rimGo.GetComponent<Image>();
                cardRimImage.raycastTarget = false;
            }

            if (labelText == null)
            {
                var labelGo = new GameObject("DeckLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelGo.transform.SetParent(transform, false);
                RectTransform labelRect = labelGo.GetComponent<RectTransform>();
                labelRect.anchorMin = new Vector2(0.5f, 0f);
                labelRect.anchorMax = new Vector2(0.5f, 0f);
                labelRect.pivot = new Vector2(0.5f, 0f);
                labelRect.anchoredPosition = new Vector2(0f, 2f);
                labelRect.sizeDelta = new Vector2(cardSize.x + 28f, 22f);

                TextMeshProUGUI tmp = labelGo.GetComponent<TextMeshProUGUI>();
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.fontSize = 12f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.raycastTarget = false;
                labelText = tmp;
            }

            if (countBadgeText == null)
            {
                var badgeGo = new GameObject("CountBadge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(stackContainer, false);
                RectTransform badgeRect = badgeGo.GetComponent<RectTransform>();
                badgeRect.anchorMin = new Vector2(1f, 1f);
                badgeRect.anchorMax = new Vector2(1f, 1f);
                badgeRect.pivot = new Vector2(0.5f, 0.5f);
                badgeRect.anchoredPosition = new Vector2(-6f, -6f);
                badgeRect.sizeDelta = new Vector2(28f, 28f);

                countBadgeBackground = badgeGo.GetComponent<Image>();
                countBadgeBackground.raycastTarget = false;

                var countTextGo = new GameObject("CountText", typeof(RectTransform), typeof(TextMeshProUGUI));
                countTextGo.transform.SetParent(badgeGo.transform, false);
                RectTransform countRect = countTextGo.GetComponent<RectTransform>();
                countRect.anchorMin = Vector2.zero;
                countRect.anchorMax = Vector2.one;
                countRect.offsetMin = Vector2.zero;
                countRect.offsetMax = Vector2.zero;

                TextMeshProUGUI countTmp = countTextGo.GetComponent<TextMeshProUGUI>();
                countTmp.alignment = TextAlignmentOptions.Center;
                countTmp.fontSize = 13f;
                countTmp.fontStyle = FontStyles.Bold;
                countTmp.raycastTarget = false;
                countBadgeText = countTmp;
            }

            _built = true;
            ApplyDeckStyle();
            SetCount(Count);
        }

        public void Configure(TabletopDeckKind kind, AthanasiaThemeSO themeAsset = null, string customLabel = null)
        {
            deckKind = kind;
            EnsureBuilt(themeAsset);
            if (!string.IsNullOrEmpty(customLabel) && labelText != null)
            {
                labelText.text = customLabel;
            }
        }

        public void SetCount(int count)
        {
            Count = Mathf.Max(0, count);
            if (!_built)
            {
                EnsureBuilt(theme);
            }

            if (countBadgeText != null)
            {
                countBadgeText.text = Count.ToString();
            }

            int visibleLayers = Count <= 0
                ? 0
                : Mathf.Clamp(Mathf.CeilToInt(Count / 4f), 1, maxVisualLayers);

            for (int i = 0; i < _layerImages.Count; i++)
            {
                if (_layerImages[i] != null)
                {
                    _layerImages[i].gameObject.SetActive(i < visibleLayers);
                }
            }

            if (topCardBackImage != null)
            {
                Color accent = GetDeckAccentColor();
                topCardBackImage.color = Count > 0
                    ? accent
                    : AthanasiaThemeSO.WithAlpha(accent, 0.22f);
            }

            if (cardRimImage != null)
            {
                Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
                cardRimImage.color = Count > 0
                    ? AthanasiaThemeSO.WithAlpha(gold, 0.45f)
                    : AthanasiaThemeSO.WithAlpha(gold, 0.15f);
            }
        }

        public void AdjustCount(int delta)
        {
            SetCount(Count + delta);
        }

        public void PlayDrawPulse()
        {
            _pulseTimer = 0.22f;
        }

        /// <summary>
        /// Returns the anchored position of the top of the deck pile in its parent RectTransform space.
        /// </summary>
        public Vector2 GetPileAnchoredPosition()
        {
            RectTransform rt = stackContainer != null ? stackContainer : GetComponent<RectTransform>();
            return rt != null ? rt.anchoredPosition : Vector2.zero;
        }

        /// <summary>
        /// Returns the world position of the top card back for cross-parent Bezier flight animations.
        /// </summary>
        public Vector3 GetPileWorldPosition()
        {
            if (topCardBackImage != null)
            {
                return topCardBackImage.rectTransform.position;
            }
            if (stackContainer != null)
            {
                return stackContainer.position;
            }
            return transform.position;
        }

        private void ApplyDeckStyle()
        {
            Color accent = GetDeckAccentColor();
            Color parchmentDark = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            Color parchmentLight = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            Color ink = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);

            for (int i = 0; i < _layerImages.Count; i++)
            {
                if (_layerImages[i] != null)
                {
                    _layerImages[i].color = Color.Lerp(parchmentDark, accent, 0.45f);
                }
            }

            if (topCardBackImage != null)
            {
                topCardBackImage.color = accent;
            }

            if (cardRimImage != null)
            {
                cardRimImage.color = AthanasiaThemeSO.WithAlpha(gold, 0.45f);
            }

            if (labelText != null)
            {
                labelText.text = GetDefaultDeckLabel(deckKind);
                labelText.color = parchmentLight;
            }

            if (countBadgeBackground != null)
            {
                countBadgeBackground.color = gold;
            }

            if (countBadgeText != null)
            {
                countBadgeText.color = ink;
            }
        }

        private Color GetDeckAccentColor()
        {
            if (theme == null)
            {
                switch (deckKind)
                {
                    case TabletopDeckKind.Kapalaran: return new Color32(0x1F, 0x5E, 0x20, 0xFF);
                    case TabletopDeckKind.Biyaya: return new Color32(0xD4, 0xA8, 0x43, 0xFF);
                    case TabletopDeckKind.Pahiwatig: return new Color32(0x2C, 0x3E, 0x82, 0xFF);
                    case TabletopDeckKind.Pagsubok: return new Color32(0x99, 0x1B, 0x1B, 0xFF);
                    case TabletopDeckKind.HulingHamon: return new Color32(0x5D, 0x3B, 0x82, 0xFF);
                    default: return new Color32(0x8B, 0x6C, 0x3E, 0xFF);
                }
            }

            switch (deckKind)
            {
                case TabletopDeckKind.Kapalaran: return theme.TileKapalaran;
                case TabletopDeckKind.Biyaya: return theme.ParchmentDark;
                case TabletopDeckKind.Pahiwatig: return theme.Alonawon;
                case TabletopDeckKind.Pagsubok: return theme.TilePagsubok;
                case TabletopDeckKind.HulingHamon: return theme.Aetherya;
                default: return theme.ParchmentDark;
            }
        }

        private static string GetDefaultDeckLabel(TabletopDeckKind kind)
        {
            switch (kind)
            {
                case TabletopDeckKind.Kapalaran: return "KAPALARAN";
                case TabletopDeckKind.Biyaya: return "BIYAYA";
                case TabletopDeckKind.Pahiwatig: return "PAHIWATIG";
                case TabletopDeckKind.Pagsubok: return "PAGSUBOK";
                case TabletopDeckKind.HulingHamon: return "HULING HAMON";
                default: return kind.ToString().ToUpperInvariant();
            }
        }
    }
}
