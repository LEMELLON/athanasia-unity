using System.Collections.Generic;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.Cards
{
    /// <summary>
    /// Compact fanned set of face-down Biyaya card backs attached to an opponent's seat badge,
    /// with count badge and flight anchor helpers for draw/play animations.
    /// </summary>
    public class OpponentCardFan : MonoBehaviour
    {
        [Header("Identity & Theme")]
        [SerializeField] private string playerId;
        [SerializeField] private AthanasiaThemeSO theme;

        [Header("UI References")]
        [SerializeField] private RectTransform fanContainer;
        [SerializeField] private TMP_Text countBadgeText;
        [SerializeField] private Image countBadgeBackground;

        [Header("Fan Layout")]
        [SerializeField, Range(1, 10)] private int maxVisibleCards = 7;
        [SerializeField] private float fanSpreadAngle = 28f;
        [SerializeField] private float cardWidth = 26f;
        [SerializeField] private float cardHeight = 38f;
        [SerializeField] private float horizontalSpread = 12f;

        private readonly List<RectTransform> _cardSlots = new List<RectTransform>();
        private bool _built;

        public string PlayerId
        {
            get => playerId;
            set => playerId = value;
        }

        public int CardCount { get; private set; }

        private void Awake()
        {
            if (fanContainer != null && countBadgeText != null)
            {
                _built = true;
            }
        }

        public void SetPlayerId(string id)
        {
            playerId = id;
        }

        /// <summary>
        /// Programmatically builds the fan container and count badge if not pre-wired.
        /// </summary>
        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_built)
            {
                ApplyStyle();
                return;
            }

            RectTransform rootRect = GetComponent<RectTransform>();
            if (rootRect == null)
            {
                rootRect = gameObject.AddComponent<RectTransform>();
            }
            rootRect.sizeDelta = new Vector2(120f, 52f);

            if (fanContainer == null)
            {
                var containerGo = new GameObject("FanContainer", typeof(RectTransform));
                containerGo.transform.SetParent(transform, false);
                fanContainer = containerGo.GetComponent<RectTransform>();
                fanContainer.anchorMin = new Vector2(0.5f, 0.5f);
                fanContainer.anchorMax = new Vector2(0.5f, 0.5f);
                fanContainer.pivot = new Vector2(0.5f, 0.5f);
                fanContainer.anchoredPosition = Vector2.zero;
                fanContainer.sizeDelta = new Vector2(100f, cardHeight + 8f);
            }

            EnsureCardSlots();

            if (countBadgeText == null)
            {
                var badgeGo = new GameObject("CountBadge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(transform, false);
                RectTransform badgeRect = badgeGo.GetComponent<RectTransform>();
                badgeRect.anchorMin = new Vector2(1f, 0.5f);
                badgeRect.anchorMax = new Vector2(1f, 0.5f);
                badgeRect.pivot = new Vector2(0.5f, 0.5f);
                badgeRect.anchoredPosition = new Vector2(-10f, 0f);
                badgeRect.sizeDelta = new Vector2(24f, 24f);

                countBadgeBackground = badgeGo.GetComponent<Image>();
                countBadgeBackground.raycastTarget = false;

                var textGo = new GameObject("CountText", typeof(RectTransform), typeof(TextMeshProUGUI));
                textGo.transform.SetParent(badgeGo.transform, false);
                RectTransform textRect = textGo.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;

                TextMeshProUGUI tmp = textGo.GetComponent<TextMeshProUGUI>();
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.fontSize = 12f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.raycastTarget = false;
                countBadgeText = tmp;
            }

            _built = true;
            ApplyStyle();
            SetCardCount(CardCount);
        }

        public void SetCardCount(int count)
        {
            CardCount = Mathf.Max(0, count);
            if (!_built)
            {
                EnsureBuilt(theme);
            }

            EnsureCardSlots();

            if (countBadgeText != null)
            {
                countBadgeText.text = CardCount.ToString();
            }

            if (countBadgeBackground != null)
            {
                countBadgeBackground.gameObject.SetActive(CardCount > 0);
            }

            int visible = Mathf.Min(CardCount, maxVisibleCards);
            for (int i = 0; i < _cardSlots.Count; i++)
            {
                RectTransform slot = _cardSlots[i];
                if (slot == null)
                {
                    continue;
                }

                bool active = i < visible;
                slot.gameObject.SetActive(active);
                if (!active)
                {
                    continue;
                }

                float norm = visible <= 1 ? 0f : (i / (float)(visible - 1)) * 2f - 1f;
                float angle = -norm * (fanSpreadAngle * 0.5f);
                float x = norm * horizontalSpread * Mathf.Min(visible, 4) * 0.5f;
                float y = -Mathf.Abs(norm) * 4f;

                slot.anchoredPosition = new Vector2(x, y);
                slot.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        public void AdjustCardCount(int delta)
        {
            SetCardCount(CardCount + delta);
        }

        /// <summary>
        /// Returns the world-space center of the opponent's card fan (or screen-space equivalent on ScreenSpaceOverlay).
        /// </summary>
        public Vector3 GetFanWorldOrScreenPos()
        {
            if (fanContainer != null)
            {
                return fanContainer.position;
            }
            return transform.position;
        }

        /// <summary>
        /// Converts the fan center into anchored coordinates inside <paramref name="relativeTo"/>.
        /// </summary>
        public Vector2 GetFanAnchoredPosition(RectTransform relativeTo)
        {
            if (relativeTo == null)
            {
                return fanContainer != null ? fanContainer.anchoredPosition : Vector2.zero;
            }

            Vector3 worldPos = GetFanWorldOrScreenPos();
            Vector3 localPos = relativeTo.InverseTransformPoint(worldPos);
            return new Vector2(localPos.x, localPos.y);
        }

        private void EnsureCardSlots()
        {
            if (fanContainer == null)
            {
                return;
            }

            while (_cardSlots.Count < maxVisibleCards)
            {
                int idx = _cardSlots.Count;
                var cardGo = new GameObject($"MiniCardBack_{idx}", typeof(RectTransform), typeof(Image));
                cardGo.transform.SetParent(fanContainer, false);

                RectTransform rect = cardGo.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(cardWidth, cardHeight);

                Image img = cardGo.GetComponent<Image>();
                img.raycastTarget = false;
                img.color = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);

                var rimGo = new GameObject("Rim", typeof(RectTransform), typeof(Image));
                rimGo.transform.SetParent(cardGo.transform, false);
                RectTransform rimRect = rimGo.GetComponent<RectTransform>();
                rimRect.anchorMin = Vector2.zero;
                rimRect.anchorMax = Vector2.one;
                rimRect.offsetMin = new Vector2(2f, 2f);
                rimRect.offsetMax = new Vector2(-2f, -2f);
                Image rimImg = rimGo.GetComponent<Image>();
                rimImg.raycastTarget = false;
                Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
                rimImg.color = AthanasiaThemeSO.WithAlpha(gold, 0.65f);

                _cardSlots.Add(rect);
            }
        }

        private void ApplyStyle()
        {
            Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color ink = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);

            if (countBadgeBackground != null)
            {
                countBadgeBackground.color = gold;
            }
            if (countBadgeText != null)
            {
                countBadgeText.color = ink;
            }
        }
    }
}
