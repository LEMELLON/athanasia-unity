using System;
using System.Collections.Generic;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Theme;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.UI
{
    /// <summary>
    /// Hero identity creation and editing view (player name + 8 Filipino mythology classes).
    /// Persists UserProfile to PlayerPrefs and fires OnProfileSaved.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharacterCreationView : MonoBehaviour
    {
        public const string ProfilePrefsKey = "athanasia_user_profile_v1";

        private static readonly string[] HeroNames =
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

        [SerializeField] private AthanasiaThemeSO theme;

        private bool _built;
        private string _profileId;
        private string _selectedAvatarId = "datu";
        private TMP_InputField _nameInput;
        private Image _previewMedallionBg;
        private TMP_Text _previewInitialText;
        private TMP_Text _previewHeroTitle;
        private TMP_Text _previewHeroDesc;
        private readonly Dictionary<string, Image> _cardBorders = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Image> _cardBackgrounds = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        public UserProfile CurrentProfile { get; private set; }

        public event Action<UserProfile> OnProfileSaved;

        private void Awake()
        {
            EnsureBuilt(theme);
        }

        public static UserProfile LoadSavedProfile()
        {
            if (!PlayerPrefs.HasKey(ProfilePrefsKey))
            {
                return null;
            }

            string json = PlayerPrefs.GetString(ProfilePrefsKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                UserProfile profile = JsonConvert.DeserializeObject<UserProfile>(json);
                if (profile == null || string.IsNullOrWhiteSpace(profile.Id))
                {
                    return null;
                }
                return profile;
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

        public void EnsureBuilt(AthanasiaThemeSO themeAsset)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_built)
            {
                return;
            }

            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
                theme.ApplyCanonicalPalette();
            }

            RectTransform rootRect = GetComponent<RectTransform>();
            if (rootRect == null)
            {
                rootRect = gameObject.AddComponent<RectTransform>();
            }
            StretchFull(rootRect);

            Image backdrop = GetComponent<Image>();
            if (backdrop == null)
            {
                backdrop = gameObject.AddComponent<Image>();
            }
            backdrop.color = theme.BackdropDark;

            GameObject cardGo = CreateUIObject("CreationCard", transform);
            RectTransform cardRect = cardGo.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.05f, 0.05f);
            cardRect.anchorMax = new Vector2(0.95f, 0.95f);
            cardRect.offsetMin = Vector2.zero;
            cardRect.offsetMax = Vector2.zero;
            Image cardBg = cardGo.AddComponent<Image>();
            cardBg.color = theme.ParchmentLight;
            Outline cardOutline = cardGo.AddComponent<Outline>();
            cardOutline.effectColor = theme.AntiqueGold;
            cardOutline.effectDistance = new Vector2(2f, -2f);

            VerticalLayoutGroup rootLayout = cardGo.AddComponent<VerticalLayoutGroup>();
            rootLayout.padding = new RectOffset(28, 28, 22, 22);
            rootLayout.spacing = 14f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            // Header
            GameObject headerGo = CreateUIObject("Header", cardGo.transform);
            VerticalLayoutGroup headerLayout = headerGo.AddComponent<VerticalLayoutGroup>();
            headerLayout.spacing = 4f;
            headerLayout.childControlWidth = true;
            headerLayout.childControlHeight = true;
            headerLayout.childForceExpandHeight = false;

            CreateText("Tag", headerGo.transform, "ONBOARDING  •  HERO IDENTITY", 13, FontStyles.Bold, theme.ParchmentDark);
            CreateText("Title", headerGo.transform, "ATHANASIA: Ang Hiwaga ng Diwa", 30, FontStyles.Bold, theme.InkSepia);
            CreateText("Subtitle", headerGo.transform, "Forge your name and choose one of the 8 Filipino mythology hero classes.", 15, FontStyles.Normal, theme.ParchmentDark);

            // Name row
            GameObject nameRow = CreateUIObject("NameRow", cardGo.transform);
            LayoutElement nameRowLe = nameRow.AddComponent<LayoutElement>();
            nameRowLe.preferredHeight = 52f;
            nameRowLe.minHeight = 48f;
            HorizontalLayoutGroup nameRowLayout = nameRow.AddComponent<HorizontalLayoutGroup>();
            nameRowLayout.spacing = 12f;
            nameRowLayout.childControlWidth = true;
            nameRowLayout.childControlHeight = true;
            nameRowLayout.childForceExpandWidth = false;
            nameRowLayout.childForceExpandHeight = true;

            _nameInput = CreateInputField("PlayerNameInput", nameRow.transform, "e.g. Datu Ligaya, Babaylan Amihan", 24);
            LayoutElement inputLe = _nameInput.gameObject.AddComponent<LayoutElement>();
            inputLe.flexibleWidth = 1f;
            inputLe.minHeight = 48f;
            _nameInput.text = HeroNames[0];

            Button randomBtn = CreateButton("RandomizeNameButton", nameRow.transform, "Randomize Name", theme.ParchmentDark, theme.ParchmentLight, 15, OnRandomizeClicked);
            LayoutElement randLe = randomBtn.gameObject.AddComponent<LayoutElement>();
            randLe.preferredWidth = 190f;
            randLe.minWidth = 160f;
            randLe.minHeight = 48f;

            // 8 Hero Grid (4x2)
            GameObject gridGo = CreateUIObject("AvatarGrid", cardGo.transform);
            LayoutElement gridLe = gridGo.AddComponent<LayoutElement>();
            gridLe.flexibleHeight = 1f;
            gridLe.minHeight = 250f;
            GridLayoutGroup grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.spacing = new Vector2(12f, 12f);
            grid.cellSize = new Vector2(360f, 126f);
            grid.childAlignment = TextAnchor.UpperCenter;

            IReadOnlyList<AvatarPreset> avatars = AvatarCatalog.DefaultAvatars;
            for (int i = 0; i < avatars.Count; i++)
            {
                BuildAvatarCard(gridGo.transform, avatars[i]);
            }

            // Footer: Preview + Submit
            GameObject footerGo = CreateUIObject("Footer", cardGo.transform);
            LayoutElement footerLe = footerGo.AddComponent<LayoutElement>();
            footerLe.preferredHeight = 64f;
            footerLe.minHeight = 56f;
            HorizontalLayoutGroup footerLayout = footerGo.AddComponent<HorizontalLayoutGroup>();
            footerLayout.spacing = 16f;
            footerLayout.childControlWidth = true;
            footerLayout.childControlHeight = true;
            footerLayout.childForceExpandWidth = false;
            footerLayout.childForceExpandHeight = true;

            GameObject previewGo = CreateUIObject("SelectedPreview", footerGo.transform);
            LayoutElement previewLe = previewGo.AddComponent<LayoutElement>();
            previewLe.flexibleWidth = 1f;
            Image previewBg = previewGo.AddComponent<Image>();
            previewBg.color = theme.ParchmentBase;
            HorizontalLayoutGroup previewLayout = previewGo.AddComponent<HorizontalLayoutGroup>();
            previewLayout.padding = new RectOffset(12, 12, 8, 8);
            previewLayout.spacing = 12f;
            previewLayout.childControlWidth = false;
            previewLayout.childControlHeight = true;
            previewLayout.childAlignment = TextAnchor.MiddleLeft;

            GameObject badgeGo = CreateUIObject("PreviewBadge", previewGo.transform);
            RectTransform badgeRect = badgeGo.GetComponent<RectTransform>();
            badgeRect.sizeDelta = new Vector2(44f, 44f);
            LayoutElement badgeLe = badgeGo.AddComponent<LayoutElement>();
            badgeLe.preferredWidth = 44f;
            badgeLe.preferredHeight = 44f;
            _previewMedallionBg = badgeGo.AddComponent<Image>();
            _previewInitialText = CreateText("Initial", badgeGo.transform, "D", 20, FontStyles.Bold, Color.white);
            _previewInitialText.alignment = TextAlignmentOptions.Center;
            StretchFull(_previewInitialText.rectTransform);

            GameObject previewTextCol = CreateUIObject("PreviewText", previewGo.transform);
            LayoutElement ptLe = previewTextCol.AddComponent<LayoutElement>();
            ptLe.flexibleWidth = 1f;
            VerticalLayoutGroup ptLayout = previewTextCol.AddComponent<VerticalLayoutGroup>();
            ptLayout.childControlWidth = true;
            ptLayout.childControlHeight = true;
            ptLayout.childForceExpandHeight = false;
            _previewHeroTitle = CreateText("HeroTitle", previewTextCol.transform, "Datu — Pinuno ng Pamayanan", 16, FontStyles.Bold, theme.InkSepia);
            _previewHeroDesc = CreateText("HeroDesc", previewTextCol.transform, string.Empty, 13, FontStyles.Normal, theme.InkSepia);

            Button submitBtn = CreateButton("SaveProfileButton", footerGo.transform, "Save & Enter Hub", theme.AntiqueGold, theme.InkSepia, 18, SubmitProfile);
            LayoutElement submitLe = submitBtn.gameObject.AddComponent<LayoutElement>();
            submitLe.preferredWidth = 240f;
            submitLe.minWidth = 200f;
            submitLe.minHeight = 52f;

            _built = true;

            UserProfile saved = LoadSavedProfile();
            if (saved != null)
            {
                BindProfile(saved);
            }
            else
            {
                SelectAvatar(_selectedAvatarId);
            }
        }

        public void BindProfile(UserProfile profile)
        {
            EnsureBuilt(theme);
            CurrentProfile = profile;
            if (profile != null)
            {
                _profileId = profile.Id;
                if (_nameInput != null && !string.IsNullOrWhiteSpace(profile.Name))
                {
                    _nameInput.text = profile.Name;
                }
                SelectAvatar(string.IsNullOrWhiteSpace(profile.Avatar) ? "datu" : profile.Avatar);
            }
            else
            {
                SelectAvatar("datu");
            }
        }

        public void SetPlayerName(string playerName)
        {
            EnsureBuilt(theme);
            if (_nameInput != null)
            {
                _nameInput.text = playerName ?? string.Empty;
            }
        }

        public void SelectAvatar(string avatarId)
        {
            EnsureBuilt(theme);
            AvatarPreset preset = AvatarCatalog.GetAvatarById(avatarId);
            _selectedAvatarId = preset.Id;

            Color accent = AthanasiaThemeSO.ParseHex(preset.Color, theme.AntiqueGold);
            if (_previewMedallionBg != null)
            {
                _previewMedallionBg.color = accent;
            }
            if (_previewInitialText != null)
            {
                _previewInitialText.text = preset.Initial;
            }
            if (_previewHeroTitle != null)
            {
                _previewHeroTitle.text = $"{preset.Name} — {preset.Title}";
            }
            if (_previewHeroDesc != null)
            {
                _previewHeroDesc.text = preset.Description;
            }

            foreach (KeyValuePair<string, Image> pair in _cardBorders)
            {
                bool isSelected = string.Equals(pair.Key, preset.Id, StringComparison.OrdinalIgnoreCase);
                if (pair.Value != null)
                {
                    pair.Value.color = isSelected ? theme.AntiqueGold : AthanasiaThemeSO.WithAlpha(theme.ParchmentDark, 0.45f);
                }
                if (_cardBackgrounds.TryGetValue(pair.Key, out Image bg) && bg != null)
                {
                    bg.color = isSelected ? theme.ParchmentBase : Color.Lerp(theme.ParchmentLight, Color.white, 0.25f);
                }
            }
        }

        public void SubmitProfile()
        {
            EnsureBuilt(theme);
            string rawName = _nameInput != null ? _nameInput.text : string.Empty;
            string finalName = string.IsNullOrWhiteSpace(rawName) ? "Manlalakbay" : rawName.Trim();
            AvatarPreset preset = AvatarCatalog.GetAvatarById(_selectedAvatarId);

            string id = !string.IsNullOrWhiteSpace(_profileId)
                ? _profileId
                : $"usr_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{UnityEngine.Random.Range(100, 999)}";
            _profileId = id;

            var profile = new UserProfile
            {
                Id = id,
                Name = finalName,
                Avatar = preset.Id,
                Color = preset.Color
            };

            CurrentProfile = profile;
            SaveProfile(profile);
            OnProfileSaved?.Invoke(profile);
        }

        private void OnRandomizeClicked()
        {
            string current = _nameInput != null ? _nameInput.text : string.Empty;
            var candidates = new List<string>(HeroNames.Length);
            for (int i = 0; i < HeroNames.Length; i++)
            {
                if (!string.Equals(HeroNames[i], current, StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(HeroNames[i]);
                }
            }
            string pick = candidates.Count > 0
                ? candidates[UnityEngine.Random.Range(0, candidates.Count)]
                : HeroNames[0];
            SetPlayerName(pick);
        }

        private void BuildAvatarCard(Transform parent, AvatarPreset preset)
        {
            GameObject borderGo = CreateUIObject($"AvatarCard_{preset.Id}", parent);
            Image borderImg = borderGo.AddComponent<Image>();
            borderImg.color = AthanasiaThemeSO.WithAlpha(theme.ParchmentDark, 0.45f);
            _cardBorders[preset.Id] = borderImg;

            Button btn = borderGo.AddComponent<Button>();
            string capturedId = preset.Id;
            btn.onClick.AddListener(() => SelectAvatar(capturedId));

            GameObject innerGo = CreateUIObject("Inner", borderGo.transform);
            RectTransform innerRect = innerGo.GetComponent<RectTransform>();
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(3f, 3f);
            innerRect.offsetMax = new Vector2(-3f, -3f);
            Image innerBg = innerGo.AddComponent<Image>();
            innerBg.color = theme.ParchmentLight;
            _cardBackgrounds[preset.Id] = innerBg;

            HorizontalLayoutGroup hLayout = innerGo.AddComponent<HorizontalLayoutGroup>();
            hLayout.padding = new RectOffset(10, 10, 8, 8);
            hLayout.spacing = 10f;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;
            hLayout.childForceExpandHeight = false;
            hLayout.childAlignment = TextAnchor.MiddleLeft;

            GameObject badgeGo = CreateUIObject("Medallion", innerGo.transform);
            LayoutElement badgeLe = badgeGo.AddComponent<LayoutElement>();
            badgeLe.preferredWidth = 46f;
            badgeLe.preferredHeight = 46f;
            badgeLe.minWidth = 46f;
            badgeLe.minHeight = 46f;
            Image badgeImg = badgeGo.AddComponent<Image>();
            badgeImg.color = AthanasiaThemeSO.ParseHex(preset.Color, theme.AntiqueGold);
            TMP_Text initialTxt = CreateText("Initial", badgeGo.transform, preset.Initial, 22, FontStyles.Bold, Color.white);
            initialTxt.alignment = TextAlignmentOptions.Center;
            StretchFull(initialTxt.rectTransform);

            GameObject textCol = CreateUIObject("TextCol", innerGo.transform);
            LayoutElement colLe = textCol.AddComponent<LayoutElement>();
            colLe.flexibleWidth = 1f;
            VerticalLayoutGroup vLayout = textCol.AddComponent<VerticalLayoutGroup>();
            vLayout.spacing = 2f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandHeight = false;

            CreateText("Name", textCol.transform, preset.Name, 16, FontStyles.Bold, theme.InkSepia);
            CreateText("Title", textCol.transform, preset.Title, 12, FontStyles.Italic, theme.ParchmentDark);
            TMP_Text desc = CreateText("Desc", textCol.transform, preset.Description, 11, FontStyles.Normal, theme.InkSepia);
            desc.textWrappingMode = TextWrappingModes.Normal;
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static TMP_Text CreateText(string name, Transform parent, string content, float fontSize, FontStyles style, Color color)
        {
            GameObject go = CreateUIObject(name, parent);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private TMP_InputField CreateInputField(string name, Transform parent, string placeholder, int charLimit)
        {
            GameObject go = CreateUIObject(name, parent);
            Image bg = go.AddComponent<Image>();
            bg.color = Color.white;
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = theme.ParchmentDark;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject textArea = CreateUIObject("TextArea", go.transform);
            RectTransform areaRect = textArea.GetComponent<RectTransform>();
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(14f, 6f);
            areaRect.offsetMax = new Vector2(-14f, -6f);
            textArea.AddComponent<RectMask2D>();

            TMP_Text ph = CreateText("Placeholder", textArea.transform, placeholder, 16, FontStyles.Italic, AthanasiaThemeSO.WithAlpha(theme.ParchmentDark, 0.7f));
            ph.alignment = TextAlignmentOptions.MidlineLeft;
            StretchFull(ph.rectTransform);

            TMP_Text txt = CreateText("Text", textArea.transform, string.Empty, 16, FontStyles.Normal, theme.InkSepia);
            txt.alignment = TextAlignmentOptions.MidlineLeft;
            StretchFull(txt.rectTransform);

            TMP_InputField input = go.AddComponent<TMP_InputField>();
            input.textViewport = areaRect;
            input.textComponent = txt;
            input.placeholder = ph;
            input.characterLimit = charLimit;
            return input;
        }

        private static Button CreateButton(string name, Transform parent, string label, Color bgColor, Color textColor, float fontSize, Action onClick)
        {
            GameObject go = CreateUIObject(name, parent);
            Image bg = go.AddComponent<Image>();
            bg.color = bgColor;
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            if (onClick != null)
            {
                btn.onClick.AddListener(() => onClick());
            }

            TMP_Text txt = CreateText("Label", go.transform, label, fontSize, FontStyles.Bold, textColor);
            txt.alignment = TextAlignmentOptions.Center;
            StretchFull(txt.rectTransform);
            return btn;
        }
    }
}
