using System;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.Cards
{
    /// <summary>
    /// Hold/tap-to-peek secret Sumpa identity card in Dark Basalt (#141210).
    /// Prevents accidental exposure during pass-and-play or tabletop play.
    /// </summary>
    public class SumpaPeekController : VisualElement
    {
        private readonly VisualElement _cardPanel;
        private readonly Label _roleLabel;
        private readonly Label _identityLabel;
        private readonly Label _clueLabel;
        private readonly Button _peekButton;

        private bool _isRevealed;
        private PlayerRole _role = PlayerRole.aninag;
        private SumpaIdentity? _sumpa;
        private CardCatalogSO _catalog;

        public bool IsRevealed => _isRevealed;
        public event Action<bool> OnPeekChanged;

        public SumpaPeekController()
        {
            AddToClassList("sumpa-peek-root");
            pickingMode = PickingMode.Ignore;

            _cardPanel = new VisualElement();
            _cardPanel.AddToClassList("sumpa-peek-card");
            _cardPanel.style.display = DisplayStyle.None;

            _roleLabel = new Label("SECRET IDENTITY");
            _roleLabel.AddToClassList("sumpa-peek-card__role");
            _cardPanel.Add(_roleLabel);

            _identityLabel = new Label("ANINAG");
            _identityLabel.AddToClassList("sumpa-peek-card__identity");
            _cardPanel.Add(_identityLabel);

            _clueLabel = new Label();
            _clueLabel.AddToClassList("sumpa-peek-card__clue");
            _cardPanel.Add(_clueLabel);

            Add(_cardPanel);

            _peekButton = new Button(TogglePeek) { text = "Peek Identity" };
            _peekButton.AddToClassList("sumpa-peek-pill");

            // Support hold-to-peek as well as tap toggle
            _peekButton.RegisterCallback<PointerDownEvent>(_ => SetRevealed(true));
            _peekButton.RegisterCallback<PointerUpEvent>(_ =>
            {
                // Keep toggle behavior on quick tap or release on hold; here tap toggles cleanly
            });

            Add(_peekButton);
        }

        public void SetIdentity(PlayerRole role, SumpaIdentity? sumpa, CardCatalogSO catalog = null)
        {
            _role = role;
            _sumpa = sumpa;
            if (catalog != null) _catalog = catalog;

            bool isAninag = role == PlayerRole.aninag;
            _cardPanel.EnableInClassList("sumpa-peek-card--aninag", isAninag);

            _roleLabel.text = isAninag ? "ANINAG • GUARDIAN" : "ANINO • SHADOW";

            if (sumpa.HasValue)
            {
                _identityLabel.text = sumpa.Value.ToString();
                string clue = ResolveClue(sumpa.Value);
                _clueLabel.text = isAninag
                    ? $"Alibi / Clue: {clue}"
                    : $"Your Sumpa: {clue}";
            }
            else
            {
                _identityLabel.text = isAninag ? "ANINAG" : "ANINO";
                _clueLabel.text = isAninag
                    ? "Unlock the Guardian Gates and reach Aetherya."
                    : "Deceive the Aninag or run down the 30:00 clock.";
            }
        }

        public void SetRevealed(bool revealed)
        {
            if (_isRevealed == revealed) return;
            _isRevealed = revealed;
            _cardPanel.style.display = revealed ? DisplayStyle.Flex : DisplayStyle.None;
            _peekButton.text = revealed ? "Hide Identity" : "Peek Identity";
            OnPeekChanged?.Invoke(revealed);
        }

        private void TogglePeek()
        {
            SetRevealed(!_isRevealed);
        }

        private string ResolveClue(SumpaIdentity identity)
        {
            if (_catalog != null)
            {
                CardVisualData data = _catalog.GetSumpaVisual(identity);
                if (data.IsValid && !string.IsNullOrEmpty(data.BodyText))
                {
                    return data.BodyText;
                }
            }

            for (int i = 0; i < CardsDatabase.SumpaCards.Count; i++)
            {
                if (CardsDatabase.SumpaCards[i].Identity == identity)
                {
                    return CardsDatabase.SumpaCards[i].ClueText;
                }
            }

            return "Hidden Mythological Curse";
        }
    }
}
