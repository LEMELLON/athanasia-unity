using System;
using Athanasia.Core.Models;
using UnityEngine;

namespace Athanasia.Cards
{
    public enum DeckKind
    {
        Biyaya,
        Kapalaran,
        Sumpa,
        Pahiwatig,
        Pagsubok,
        HulingHamon
    }

    /// <summary>
    /// Plain serializable visual payload for any ATHANASIA card across all six decks.
    /// </summary>
    [Serializable]
    public struct CardVisualData
    {
        public DeckKind DeckKind;
        public string CardId;
        public string Title;
        public string Subtitle;
        public string BodyText;
        public string BadgeText;
        public Color AccentColor;
        public bool IsReaction;
        public bool RequiresTarget;
        public BiyayaCardId BiyayaId;
        public string FlavorText;
        public int TimeLimitSec;
        public int Dots;
        public bool IsDisabled;

        public bool IsValid => !string.IsNullOrEmpty(CardId);
    }
}
