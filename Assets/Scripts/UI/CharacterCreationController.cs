using System;
using System.Collections.Generic;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// UI Toolkit controller for CharacterCreation.uxml (Onboarding / Hero Identity).
    /// Plain C# controller taking a root VisualElement (or cloning a VisualTreeAsset into it).
    /// </summary>
    public sealed class CharacterCreationController
    {
        private const string ProfilePrefsKey = "athanasia_user_profile_v1";

        private static readonly string[] PhilippineHeroNames =
        {
            "Datu Ligaya",
            "Babaylan Amihan",
            "Mandirigma Tala",
            "Katalonan Mayari",
            "Diwata Sinag",
            "Lakan Magiting",
            "Maginoo Bayani",
            "Lagalag Dumagit"
        };

        private static readonly Color BrassColor = new Color(0.784f, 0.573f, 0.227f, 1f);
        private static readonly Color BasaltColor = new Color(0.078f, 0.071f, 0.063f, 1f);
        private static readonly Color AshColor = new Color(0.659f, 0.624f, 0.569f, 1f);

        private readonly VisualElement _root;
        private readonly VisualElement _inviteBanner;
        private readonly Label _inviteText;
        private readonly Label _subtitleLabel;
        private readonly TextField _nameInput;
        private readonly Button _randomizeBtn;
        private readonly Button _toggleCustomBtn;
        private readonly Label _toggleCustomLabel;
        private readonly VisualElement _avatarGrid;
        private readonly VisualElement _customPanel;
        private readonly TextField _customUrlInput;
        private readonly Button _submitBtn;
        private readonly Label _submitLabel;

        private readonly Dictionary<string, CardWidgets> _avatarCards = new Dictionary<string, CardWidgets>(StringComparer.OrdinalIgnoreCase);

        private UserProfile _initialProfile;
        private string _selectedAvatarId = "datu";
        private bool _useCustomImage;

        public VisualElement Root => _root;
        public event Action<UserProfile> OnProfileSaved;

        private sealed class CardWidgets
        {
            public Button CardButton;
            public VisualElement TopBar;
            public VisualElement CheckBadge;
            public Color AccentColor;
        }

        public CharacterCreationController(VisualElement root, VisualTreeAsset template = null)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            if (template != null)
            {
                _root.Clear();
                template.CloneTree(_root);
            }

            _inviteBanner = _root.Q<VisualElement>("cc-invite-banner");
            _inviteText = _root.Q<Label>("cc-invite-text");
            _subtitleLabel = _root.Q<Label>("cc-subtitle");
            _nameInput = _root.Q<TextField>("cc-name-input");
            _randomizeBtn = _root.Q<Button>("cc-randomize-btn");
            _toggleCustomBtn = _root.Q<Button>("cc-toggle-custom-btn");
            _toggleCustomLabel = _root.Q<Label>("cc-toggle-custom-label");
            _avatarGrid = _root.Q<VisualElement>("cc-avatar-grid");
            _customPanel = _root.Q<VisualElement>("cc-custom-panel");
            _customUrlInput = _root.Q<TextField>("cc-custom-url-input");
            _submitBtn = _root.Q<Button>("cc-submit-btn");
            _submitLabel = _root.Q<Label>("cc-submit-label");

            BindStaticIcons();
            BuildAvatarCards();
            WireEvents();
            RefreshSelectionVisuals();
        }

        public static UserProfile LoadSavedProfile()
        {
            string json = PlayerPrefs.GetString(ProfilePrefsKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                UserProfile profile = JsonConvert.DeserializeObject<UserProfile>(json);
                return profile != null && !string.IsNullOrWhiteSpace(profile.Id) ? profile : null;
            }
            catch
            {
                return null;
            }
        }

        public static void SaveProfile(UserProfile profile)
        {
            if (profile == null)
            {
                return;
            }

            string json = JsonConvert.SerializeObject(profile);
            PlayerPrefs.SetString(ProfilePrefsKey, json);
            PlayerPrefs.Save();
        }

        public void BindProfile(UserProfile profile)
        {
            _initialProfile = profile;
            if (profile == null)
            {
                return;
            }

            if (_nameInput != null && !string.IsNullOrWhiteSpace(profile.Name))
            {
                _nameInput.value = profile.Name;
            }

            _selectedAvatarId = string.IsNullOrWhiteSpace(profile.Avatar) ? "datu" : profile.Avatar;
            _useCustomImage = !string.IsNullOrWhiteSpace(profile.CustomAvatarUrl);

            if (_customUrlInput != null)
            {
                _customUrlInput.value = profile.CustomAvatarUrl ?? string.Empty;
            }

            UpdateCustomModeVisuals();
            RefreshSelectionVisuals();
        }

        public void SetInviteBanner(string roomCode)
        {
            bool hasInvite = !string.IsNullOrWhiteSpace(roomCode);
            if (_inviteBanner != null)
            {
                _inviteBanner.style.display = hasInvite ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_inviteText != null)
            {
                _inviteText.text = hasInvite ? $"Invited to Match {roomCode.Trim().ToUpperInvariant()}" : "Match Invite Detected";
            }
            if (_subtitleLabel != null)
            {
                _subtitleLabel.text = hasInvite
                    ? "Choose your name and hero class to enter the invited tabletop room."
                    : "Forge your hero identity before entering the Game Hub.";
            }
            if (_submitLabel != null)
            {
                _submitLabel.text = hasInvite ? "CONTINUE & JOIN MATCH" : "ENTER GAME HUB";
            }
        }

        public void SetVisible(bool visible)
        {
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void BindStaticIcons()
        {
            UiIconHelper.SetIcon(_root.Q<VisualElement>("cc-compass-icon"), "compass", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("cc-randomize-icon"), "shuffle", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("cc-toggle-custom-icon"), "upload", BrassColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("cc-custom-preview-icon"), "users", AshColor);
            UiIconHelper.SetIcon(_root.Q<VisualElement>("cc-submit-icon"), "arrow-right", BasaltColor);
        }

        private void BuildAvatarCards()
        {
            if (_avatarGrid == null)
            {
                return;
            }

            _avatarGrid.Clear();
            _avatarCards.Clear();

            foreach (AvatarPreset preset in AvatarCatalog.DefaultAvatars)
            {
                Color accentColor = ParseHexColor(preset.Color, BrassColor);

                var card = new Button
                {
                    name = $"cc-avatar-{preset.Id}",
                    text = string.Empty
                };
                card.AddToClassList("cc-avatar-card");

                var topBar = new VisualElement { pickingMode = PickingMode.Ignore };
                topBar.AddToClassList("cc-avatar-topbar");
                card.Add(topBar);

                var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
                topRow.AddToClassList("cc-avatar-top-row");

                var emblemBox = new VisualElement { pickingMode = PickingMode.Ignore };
                emblemBox.AddToClassList("cc-emblem-box");
                var c = new Color(accentColor.r, accentColor.g, accentColor.b, 0.55f);
                emblemBox.style.borderTopColor = c;
                emblemBox.style.borderRightColor = c;
                emblemBox.style.borderBottomColor = c;
                emblemBox.style.borderLeftColor = c;

                var emblemIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                emblemIcon.AddToClassList("cc-emblem-icon");
                UiIconHelper.SetIcon(emblemIcon, UiIconHelper.NormalizeHeroKey(preset.Id), accentColor);
                emblemBox.Add(emblemIcon);

                var checkBadge = new VisualElement { pickingMode = PickingMode.Ignore };
                checkBadge.AddToClassList("cc-check-badge");
                var checkIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                checkIcon.AddToClassList("cc-check-icon");
                UiIconHelper.SetIcon(checkIcon, "check", BasaltColor);
                checkBadge.Add(checkIcon);

                topRow.Add(emblemBox);
                topRow.Add(checkBadge);
                card.Add(topRow);

                var nameLabel = new Label(preset.Name) { pickingMode = PickingMode.Ignore };
                nameLabel.AddToClassList("cc-avatar-name");
                nameLabel.AddToClassList("font-serif");
                card.Add(nameLabel);

                var titleLabel = new Label(preset.Title) { pickingMode = PickingMode.Ignore };
                titleLabel.AddToClassList("cc-avatar-title");
                card.Add(titleLabel);

                var descLabel = new Label(preset.Description) { pickingMode = PickingMode.Ignore };
                descLabel.AddToClassList("cc-avatar-desc");
                card.Add(descLabel);

                string capturedId = preset.Id;
                card.clicked += () =>
                {
                    _selectedAvatarId = capturedId;
                    RefreshSelectionVisuals();
                };

                _avatarGrid.Add(card);
                _avatarCards[preset.Id] = new CardWidgets
                {
                    CardButton = card,
                    TopBar = topBar,
                    CheckBadge = checkBadge,
                    AccentColor = accentColor
                };
            }
        }

        private void WireEvents()
        {
            if (_randomizeBtn != null)
            {
                _randomizeBtn.clicked += HandleRandomizeName;
            }

            if (_toggleCustomBtn != null)
            {
                _toggleCustomBtn.clicked += () =>
                {
                    _useCustomImage = !_useCustomImage;
                    UpdateCustomModeVisuals();
                };
            }

            if (_submitBtn != null)
            {
                _submitBtn.clicked += HandleSubmit;
            }
        }

        private void HandleRandomizeName()
        {
            if (_nameInput == null)
            {
                return;
            }

            string current = _nameInput.value?.Trim() ?? string.Empty;
            var candidates = new List<string>(PhilippineHeroNames.Length);
            foreach (string candidate in PhilippineHeroNames)
            {
                if (!string.Equals(candidate, current, StringComparison.Ordinal))
                {
                    candidates.Add(candidate);
                }
            }

            IList<string> pool = candidates.Count > 0 ? candidates : PhilippineHeroNames;
            _nameInput.value = pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        private void UpdateCustomModeVisuals()
        {
            if (_avatarGrid != null)
            {
                _avatarGrid.style.display = _useCustomImage ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (_customPanel != null)
            {
                _customPanel.style.display = _useCustomImage ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_toggleCustomLabel != null)
            {
                _toggleCustomLabel.text = _useCustomImage ? "Use Hero Classes" : "Upload Portrait";
            }
        }

        private void RefreshSelectionVisuals()
        {
            foreach (KeyValuePair<string, CardWidgets> kvp in _avatarCards)
            {
                bool isSelected = string.Equals(kvp.Key, _selectedAvatarId, StringComparison.OrdinalIgnoreCase);
                CardWidgets w = kvp.Value;
                w.CardButton.EnableInClassList("cc-avatar-card--selected", isSelected);
                w.CheckBadge.style.display = isSelected ? DisplayStyle.Flex : DisplayStyle.None;
                w.TopBar.style.backgroundColor = isSelected
                    ? BrassColor
                    : new Color(w.AccentColor.r, w.AccentColor.g, w.AccentColor.b, 0.35f);
            }
        }

        private void HandleSubmit()
        {
            string rawName = _nameInput != null ? _nameInput.value?.Trim() : string.Empty;
            string finalName = string.IsNullOrWhiteSpace(rawName) ? "Manlalakbay" : rawName;

            AvatarPreset preset = FindAvatarPreset(_selectedAvatarId);
            string customUrl = _useCustomImage && _customUrlInput != null
                ? _customUrlInput.value?.Trim()
                : null;

            string userId = _initialProfile != null && !string.IsNullOrWhiteSpace(_initialProfile.Id)
                ? _initialProfile.Id
                : $"usr_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{UnityEngine.Random.Range(100, 999)}";

            var profile = new UserProfile
            {
                Id = userId,
                Name = finalName,
                Avatar = preset.Id,
                CustomAvatarUrl = string.IsNullOrWhiteSpace(customUrl) ? null : customUrl,
                Color = preset.Color
            };

            SaveProfile(profile);
            _initialProfile = profile;
            OnProfileSaved?.Invoke(profile);
        }

        private static AvatarPreset FindAvatarPreset(string avatarId)
        {
            foreach (AvatarPreset preset in AvatarCatalog.DefaultAvatars)
            {
                if (string.Equals(preset.Id, avatarId, StringComparison.OrdinalIgnoreCase))
                {
                    return preset;
                }
            }
            return AvatarCatalog.DefaultAvatars[0];
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorUtility.TryParseHtmlString(hex, out Color parsed))
            {
                return parsed;
            }
            return fallback;
        }
    }
}
