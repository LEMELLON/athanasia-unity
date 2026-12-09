using System;
using System.Collections.Generic;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;

namespace Athanasia.Cards
{
    /// <summary>
    /// ScriptableObject catalog mapping CardsDatabase entries to themed CardVisualData payloads.
    /// </summary>
    [CreateAssetMenu(fileName = "CardCatalog", menuName = "Athanasia/Card Catalog")]
    public class CardCatalogSO : ScriptableObject
    {
        [SerializeField] private List<CardVisualData> biyayaVisuals = new List<CardVisualData>();
        [SerializeField] private List<CardVisualData> kapalaranVisuals = new List<CardVisualData>();
        [SerializeField] private List<CardVisualData> sumpaVisuals = new List<CardVisualData>();
        [SerializeField] private List<CardVisualData> pahiwatigVisuals = new List<CardVisualData>();
        [SerializeField] private List<CardVisualData> pagsubokVisuals = new List<CardVisualData>();
        [SerializeField] private List<CardVisualData> hulingHamonVisuals = new List<CardVisualData>();

        private readonly Dictionary<BiyayaCardId, CardVisualData> _biyayaMap = new Dictionary<BiyayaCardId, CardVisualData>();
        private readonly Dictionary<int, CardVisualData> _kapalaranMap = new Dictionary<int, CardVisualData>();
        private readonly Dictionary<SumpaIdentity, CardVisualData> _sumpaMap = new Dictionary<SumpaIdentity, CardVisualData>();
        private readonly Dictionary<int, CardVisualData> _pahiwatigMap = new Dictionary<int, CardVisualData>();
        private readonly Dictionary<string, CardVisualData> _pagsubokMap = new Dictionary<string, CardVisualData>(StringComparer.Ordinal);
        private readonly Dictionary<string, CardVisualData> _hulingHamonMap = new Dictionary<string, CardVisualData>(StringComparer.Ordinal);
        private bool _lookupBuilt;

        public IReadOnlyList<CardVisualData> BiyayaVisuals => biyayaVisuals;
        public IReadOnlyList<CardVisualData> KapalaranVisuals => kapalaranVisuals;
        public IReadOnlyList<CardVisualData> SumpaVisuals => sumpaVisuals;
        public IReadOnlyList<CardVisualData> PahiwatigVisuals => pahiwatigVisuals;
        public IReadOnlyList<CardVisualData> PagsubokVisuals => pagsubokVisuals;
        public IReadOnlyList<CardVisualData> HulingHamonVisuals => hulingHamonVisuals;

        private void OnEnable()
        {
            _lookupBuilt = false;
        }

        /// <summary>
        /// Populates visual metadata for all 7 Biyaya, 30 Kapalaran, 6 Sumpa, 16 Pahiwatig,
        /// 6 Pagsubok, and 3 Huling Hamon cards from CardsDatabase.
        /// </summary>
        public void BuildFromDatabase(AthanasiaThemeSO theme)
        {
            AthanasiaThemeSO resolvedTheme = theme != null ? theme : CreateInstance<AthanasiaThemeSO>();

            biyayaVisuals.Clear();
            foreach (KeyValuePair<BiyayaCardId, BiyayaCard> kvp in CardsDatabase.BiyayaCards)
            {
                BiyayaCard card = kvp.Value;
                string badge = card.IsReaction
                    ? "REAKSYON"
                    : (card.TargetRequired ? "TARGET" : "BIYAYA");

                Color accent = card.IsReaction
                    ? new Color32(0x1E, 0x90, 0xA8, 0xFF)
                    : resolvedTheme.AntiqueGold;

                biyayaVisuals.Add(new CardVisualData
                {
                    DeckKind = DeckKind.Biyaya,
                    CardId = card.Id.ToString(),
                    Title = card.Name,
                    Subtitle = card.IsReaction ? "Biyaya • Reaksyon" : (card.TargetRequired ? "Biyaya • May Target" : "Biyaya"),
                    BodyText = string.IsNullOrEmpty(card.PrintedText) ? card.Summary : card.PrintedText,
                    BadgeText = badge,
                    AccentColor = accent,
                    IsReaction = card.IsReaction,
                    RequiresTarget = card.TargetRequired,
                    BiyayaId = card.Id,
                    FlavorText = card.Summary
                });
            }

            kapalaranVisuals.Clear();
            for (int i = 0; i < CardsDatabase.KapalaranCards.Count; i++)
            {
                KapalaranCard card = CardsDatabase.KapalaranCards[i];
                bool disabled = card.IsDisabled ?? false;
                kapalaranVisuals.Add(new CardVisualData
                {
                    DeckKind = DeckKind.Kapalaran,
                    CardId = card.Id.ToString(),
                    Title = card.Title,
                    Subtitle = $"Kapalaran #{card.Id} • Baryante {card.Variant}",
                    BodyText = card.PrintedEffect,
                    BadgeText = disabled ? "DISABLED" : "KAPALARAN",
                    AccentColor = disabled ? resolvedTheme.ParchmentDark : resolvedTheme.TileKapalaran,
                    IsReaction = false,
                    RequiresTarget = false,
                    FlavorText = card.FlavorText,
                    IsDisabled = disabled
                });
            }

            sumpaVisuals.Clear();
            for (int i = 0; i < CardsDatabase.SumpaCards.Count; i++)
            {
                SumpaCard card = CardsDatabase.SumpaCards[i];
                sumpaVisuals.Add(new CardVisualData
                {
                    DeckKind = DeckKind.Sumpa,
                    CardId = card.Identity.ToString(),
                    Title = card.Identity.ToString(),
                    Subtitle = "Sumpa • Lihim na Pagkakakilanlan",
                    BodyText = card.ClueText,
                    BadgeText = "ANINO",
                    AccentColor = resolvedTheme.Liyabarya,
                    IsReaction = false,
                    RequiresTarget = false
                });
            }

            pahiwatigVisuals.Clear();
            for (int i = 0; i < CardsDatabase.PahiwatigCards.Count; i++)
            {
                PahiwatigCard card = CardsDatabase.PahiwatigCards[i];
                string dotsText = new string('●', Mathf.Clamp(card.Dots, 1, 6));
                pahiwatigVisuals.Add(new CardVisualData
                {
                    DeckKind = DeckKind.Pahiwatig,
                    CardId = card.Id.ToString(),
                    Title = $"Pahiwatig #{card.Id}",
                    Subtitle = $"Tuldok: {dotsText}",
                    BodyText = card.PrintedQuestion,
                    BadgeText = $"{card.Dots} TULDOK",
                    AccentColor = resolvedTheme.Alonawon,
                    IsReaction = false,
                    RequiresTarget = false,
                    Dots = card.Dots
                });
            }

            pagsubokVisuals.Clear();
            for (int i = 0; i < CardsDatabase.PagsubokCards.Count; i++)
            {
                PagsubokCard card = CardsDatabase.PagsubokCards[i];
                pagsubokVisuals.Add(new CardVisualData
                {
                    DeckKind = DeckKind.Pagsubok,
                    CardId = card.Id,
                    Title = "Pagsubok",
                    Subtitle = $"Oras: {card.TimeLimitSec}s",
                    BodyText = card.Prompt,
                    BadgeText = card.IsTestContentPlaceholder ? "TEST CONTENT" : "PAGSUBOK",
                    AccentColor = resolvedTheme.TilePagsubok,
                    IsReaction = false,
                    RequiresTarget = false,
                    TimeLimitSec = card.TimeLimitSec
                });
            }

            hulingHamonVisuals.Clear();
            for (int i = 0; i < CardsDatabase.HulingHamonCards.Count; i++)
            {
                HulingHamonCard card = CardsDatabase.HulingHamonCards[i];
                hulingHamonVisuals.Add(new CardVisualData
                {
                    DeckKind = DeckKind.HulingHamon,
                    CardId = card.Id,
                    Title = "Huling Hamon",
                    Subtitle = $"Aetherya • {card.TimeLimitSec}s",
                    BodyText = card.Prompt,
                    BadgeText = card.IsTestContentPlaceholder ? "TEST CONTENT" : "AETHERYA",
                    AccentColor = resolvedTheme.Aetherya,
                    IsReaction = false,
                    RequiresTarget = false,
                    TimeLimitSec = card.TimeLimitSec
                });
            }

            RebuildLookup();
        }

        public CardVisualData GetBiyayaVisual(BiyayaCardId id)
        {
            EnsureLookup();
            if (_biyayaMap.TryGetValue(id, out CardVisualData visual))
            {
                return visual;
            }

            BiyayaCard fallback = CardsDatabase.GetBiyaya(id);
            return new CardVisualData
            {
                DeckKind = DeckKind.Biyaya,
                CardId = id.ToString(),
                Title = fallback != null ? fallback.Name : id.ToString(),
                Subtitle = "Biyaya",
                BodyText = fallback != null ? fallback.PrintedText : string.Empty,
                BadgeText = "BIYAYA",
                AccentColor = new Color32(0xD4, 0xA8, 0x43, 0xFF),
                IsReaction = fallback != null && fallback.IsReaction,
                RequiresTarget = fallback != null && fallback.TargetRequired,
                BiyayaId = id
            };
        }

        public CardVisualData GetKapalaranVisual(int id)
        {
            EnsureLookup();
            return _kapalaranMap.TryGetValue(id, out CardVisualData visual) ? visual : default;
        }

        public CardVisualData GetSumpaVisual(SumpaIdentity identity)
        {
            EnsureLookup();
            return _sumpaMap.TryGetValue(identity, out CardVisualData visual) ? visual : default;
        }

        public CardVisualData GetPahiwatigVisual(int id)
        {
            EnsureLookup();
            return _pahiwatigMap.TryGetValue(id, out CardVisualData visual) ? visual : default;
        }

        public CardVisualData GetPagsubokVisual(string id)
        {
            EnsureLookup();
            return !string.IsNullOrEmpty(id) && _pagsubokMap.TryGetValue(id, out CardVisualData visual) ? visual : default;
        }

        public CardVisualData GetHulingHamonVisual(string id)
        {
            EnsureLookup();
            return !string.IsNullOrEmpty(id) && _hulingHamonMap.TryGetValue(id, out CardVisualData visual) ? visual : default;
        }

        public bool TryGetVisual(DeckKind deckKind, string cardId, out CardVisualData visual)
        {
            EnsureLookup();
            switch (deckKind)
            {
                case DeckKind.Biyaya:
                    if (Enum.TryParse(cardId, true, out BiyayaCardId biyayaId) && _biyayaMap.TryGetValue(biyayaId, out visual))
                        return true;
                    break;
                case DeckKind.Kapalaran:
                    if (int.TryParse(cardId, out int kapId) && _kapalaranMap.TryGetValue(kapId, out visual))
                        return true;
                    break;
                case DeckKind.Sumpa:
                    if (Enum.TryParse(cardId, true, out SumpaIdentity sumpaId) && _sumpaMap.TryGetValue(sumpaId, out visual))
                        return true;
                    break;
                case DeckKind.Pahiwatig:
                    if (int.TryParse(cardId, out int pahId) && _pahiwatigMap.TryGetValue(pahId, out visual))
                        return true;
                    break;
                case DeckKind.Pagsubok:
                    if (!string.IsNullOrEmpty(cardId) && _pagsubokMap.TryGetValue(cardId, out visual))
                        return true;
                    break;
                case DeckKind.HulingHamon:
                    if (!string.IsNullOrEmpty(cardId) && _hulingHamonMap.TryGetValue(cardId, out visual))
                        return true;
                    break;
            }

            visual = default;
            return false;
        }

        private void EnsureLookup()
        {
            if (!_lookupBuilt)
            {
                if (biyayaVisuals.Count == 0 && kapalaranVisuals.Count == 0)
                {
                    BuildFromDatabase(null);
                }
                else
                {
                    RebuildLookup();
                }
            }
        }

        private void RebuildLookup()
        {
            _biyayaMap.Clear();
            for (int i = 0; i < biyayaVisuals.Count; i++)
            {
                _biyayaMap[biyayaVisuals[i].BiyayaId] = biyayaVisuals[i];
            }

            _kapalaranMap.Clear();
            for (int i = 0; i < kapalaranVisuals.Count; i++)
            {
                if (int.TryParse(kapalaranVisuals[i].CardId, out int id))
                {
                    _kapalaranMap[id] = kapalaranVisuals[i];
                }
            }

            _sumpaMap.Clear();
            for (int i = 0; i < sumpaVisuals.Count; i++)
            {
                if (Enum.TryParse(sumpaVisuals[i].CardId, true, out SumpaIdentity identity))
                {
                    _sumpaMap[identity] = sumpaVisuals[i];
                }
            }

            _pahiwatigMap.Clear();
            for (int i = 0; i < pahiwatigVisuals.Count; i++)
            {
                if (int.TryParse(pahiwatigVisuals[i].CardId, out int id))
                {
                    _pahiwatigMap[id] = pahiwatigVisuals[i];
                }
            }

            _pagsubokMap.Clear();
            for (int i = 0; i < pagsubokVisuals.Count; i++)
            {
                if (!string.IsNullOrEmpty(pagsubokVisuals[i].CardId))
                {
                    _pagsubokMap[pagsubokVisuals[i].CardId] = pagsubokVisuals[i];
                }
            }

            _hulingHamonMap.Clear();
            for (int i = 0; i < hulingHamonVisuals.Count; i++)
            {
                if (!string.IsNullOrEmpty(hulingHamonVisuals[i].CardId))
                {
                    _hulingHamonMap[hulingHamonVisuals[i].CardId] = hulingHamonVisuals[i];
                }
            }

            _lookupBuilt = true;
        }
    }
}
