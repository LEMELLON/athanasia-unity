using System;
using System.Collections.Generic;
using System.IO;
using Athanasia.Core.Data;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.Theme;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.UI
{
    /// <summary>
    /// Main Game Hub view: Quick Play Offline vs Bots, Pass-and-Play Local,
    /// Create/Join Online Room (WebSocket), Rejoin by Seat Code, Custom Map selector,
    /// Open Map Editor, and Edit Hero Profile.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoomHubView : MonoBehaviour
    {
        public const string WsUrlPrefsKey = "athanasia_ws_url_v1";

        private sealed class MapChoice
        {
            public string Label;
            public string Source;
            public string FilePath;
        }

        [SerializeField] private AthanasiaThemeSO theme;

        private bool _built;
        private UserProfile _currentUser;
        private readonly List<MapChoice> _mapChoices = new List<MapChoice>();
        private int _selectedMapIndex;

        private Image _heroBadgeBg;
        private TMP_Text _heroInitialText;
        private TMP_Text _heroNameText;
        private TMP_Text _heroClassText;
        private TMP_Text _selectedMapText;
        private TMP_InputField _wsUrlInput;
        private TMP_InputField _roomNameInput;
        private TMP_InputField _roomCodeInput;
        private TMP_InputField _rejoinCodeInput;
        private TMP_Text _statusBannerText;
        private Image _statusBannerBg;

        public event Action OnEditCharacterRequested;
        public event Action OnOpenMapEditorRequested;
        public event Action<MapDefinition, string> OnQuickPlayOfflineRequested;
        public event Action<MapDefinition, string> OnPassAndPlayRequested;
        public event Action<string, string, MapDefinition, string> OnCreateOnlineRoomRequested;
        public event Action<string, string> OnJoinOnlineRoomRequested;
        public event Action<string> OnJoinLocalRoomRequested;
        public event Action<string, string, string> OnRejoinRequested;

        private void Awake()
        {
            EnsureBuilt(theme);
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

            GameObject shellGo = CreateUIObject("HubShell", transform);
            RectTransform shellRect = shellGo.GetComponent<RectTransform>();
            shellRect.anchorMin = new Vector2(0.04f, 0.04f);
            shellRect.anchorMax = new Vector2(0.96f, 0.96f);
            shellRect.offsetMin = Vector2.zero;
            shellRect.offsetMax = Vector2.zero;
            Image shellBg = shellGo.AddComponent<Image>();
            shellBg.color = theme.ParchmentLight;
            Outline shellOutline = shellGo.AddComponent<Outline>();
            shellOutline.effectColor = theme.AntiqueGold;
            shellOutline.effectDistance = new Vector2(2f, -2f);

            VerticalLayoutGroup shellLayout = shellGo.AddComponent<VerticalLayoutGroup>();
            shellLayout.padding = new RectOffset(24, 24, 20, 20);
            shellLayout.spacing = 14f;
            shellLayout.childControlWidth = true;
            shellLayout.childControlHeight = true;
            shellLayout.childForceExpandWidth = true;
            shellLayout.childForceExpandHeight = false;

            // Top Header
            BuildHeader(shellGo.transform);

            // Body 2 Columns
            GameObject bodyGo = CreateUIObject("HubBody", shellGo.transform);
            LayoutElement bodyLe = bodyGo.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;
            HorizontalLayoutGroup bodyLayout = bodyGo.AddComponent<HorizontalLayoutGroup>();
            bodyLayout.spacing = 18f;
            bodyLayout.childControlWidth = true;
            bodyLayout.childControlHeight = true;
            bodyLayout.childForceExpandWidth = true;
            bodyLayout.childForceExpandHeight = true;

            BuildLeftColumn(bodyGo.transform);
            BuildRightColumn(bodyGo.transform);

            // Status Banner
            GameObject statusGo = CreateUIObject("StatusBanner", shellGo.transform);
            LayoutElement statusLe = statusGo.AddComponent<LayoutElement>();
            statusLe.preferredHeight = 40f;
            statusLe.minHeight = 36f;
            _statusBannerBg = statusGo.AddComponent<Image>();
            _statusBannerBg.color = theme.ParchmentBase;
            _statusBannerText = CreateText("StatusText", statusGo.transform, "Ready to enter the realms of ATHANASIA.", 14, FontStyles.Normal, theme.InkSepia);
            _statusBannerText.alignment = TextAlignmentOptions.MidlineLeft;
            RectTransform stRect = _statusBannerText.rectTransform;
            stRect.anchorMin = Vector2.zero;
            stRect.anchorMax = Vector2.one;
            stRect.offsetMin = new Vector2(14f, 4f);
            stRect.offsetMax = new Vector2(-14f, -4f);

            _built = true;
            RefreshCustomMaps();
        }

        public void BindUser(UserProfile user)
        {
            EnsureBuilt(theme);
            _currentUser = user;
            if (user == null)
            {
                return;
            }

            AvatarPreset preset = AvatarCatalog.GetAvatarById(user.Avatar);
            if (_heroBadgeBg != null)
            {
                _heroBadgeBg.color = AthanasiaThemeSO.ParseHex(user.Color, AthanasiaThemeSO.ParseHex(preset.Color, theme.AntiqueGold));
            }
            if (_heroInitialText != null)
            {
                _heroInitialText.text = preset.Initial;
            }
            if (_heroNameText != null)
            {
                _heroNameText.text = string.IsNullOrWhiteSpace(user.Name) ? "Manlalakbay" : user.Name;
            }
            if (_heroClassText != null)
            {
                _heroClassText.text = $"{preset.Name} • {preset.Title}";
            }
        }

        public void RefreshCustomMaps()
        {
            _mapChoices.Clear();
            _mapChoices.Add(new MapChoice
            {
                Label = "Canonical Serpentine Journey",
                Source = "canonical",
                FilePath = null
            });

            string customDir = Path.Combine(Application.persistentDataPath, "CustomMaps");
            if (Directory.Exists(customDir))
            {
                string[] files = Directory.GetFiles(customDir, "*.json");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    string fileName = Path.GetFileNameWithoutExtension(files[i]);
                    _mapChoices.Add(new MapChoice
                    {
                        Label = $"Custom: {fileName}",
                        Source = "custom",
                        FilePath = files[i]
                    });
                }
            }

            if (_selectedMapIndex >= _mapChoices.Count)
            {
                _selectedMapIndex = 0;
            }
            UpdateSelectedMapLabel();
        }

        public void ShowStatus(string message, bool isError = false)
        {
            EnsureBuilt(theme);
            if (_statusBannerText != null)
            {
                _statusBannerText.text = message ?? string.Empty;
                _statusBannerText.color = isError ? Color.white : theme.InkSepia;
            }
            if (_statusBannerBg != null)
            {
                _statusBannerBg.color = isError ? theme.Liyabarya : theme.ParchmentBase;
            }
        }

        public string GetWebSocketUrl()
        {
            string url = _wsUrlInput != null ? _wsUrlInput.text : string.Empty;
            if (string.IsNullOrWhiteSpace(url))
            {
                url = "http://localhost:3000";
            }
            PlayerPrefs.SetString(WsUrlPrefsKey, url.Trim());
            PlayerPrefs.Save();
            return url.Trim();
        }

        public MapDefinition ResolveSelectedMap(out string mapSource)
        {
            if (_mapChoices.Count == 0)
            {
                mapSource = "canonical";
                return CanonicalMapFactory.CreateCanonicalJourneyMap();
            }

            MapChoice choice = _mapChoices[Mathf.Clamp(_selectedMapIndex, 0, _mapChoices.Count - 1)];
            if (string.IsNullOrEmpty(choice.FilePath) || !File.Exists(choice.FilePath))
            {
                mapSource = "canonical";
                return CanonicalMapFactory.CreateCanonicalJourneyMap();
            }

            try
            {
                string json = File.ReadAllText(choice.FilePath);
                MapDefinition custom = JsonConvert.DeserializeObject<MapDefinition>(json);
                if (custom != null)
                {
                    mapSource = "custom";
                    return custom;
                }
            }
            catch (Exception ex)
            {
                ShowStatus($"Failed to load custom map: {ex.Message}", true);
            }

            mapSource = "canonical";
            return CanonicalMapFactory.CreateCanonicalJourneyMap();
        }

        private void BuildHeader(Transform parent)
        {
            GameObject headerGo = CreateUIObject("Header", parent);
            LayoutElement headerLe = headerGo.AddComponent<LayoutElement>();
            headerLe.preferredHeight = 64f;
            headerLe.minHeight = 58f;
            HorizontalLayoutGroup hLayout = headerGo.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = 12f;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;
            hLayout.childForceExpandHeight = true;
            hLayout.childAlignment = TextAnchor.MiddleLeft;

            // Hero identity pill
            GameObject heroPill = CreateUIObject("HeroIdentityPill", headerGo.transform);
            LayoutElement pillLe = heroPill.AddComponent<LayoutElement>();
            pillLe.flexibleWidth = 1f;
            Image pillBg = heroPill.AddComponent<Image>();
            pillBg.color = theme.ParchmentBase;
            HorizontalLayoutGroup pillLayout = heroPill.AddComponent<HorizontalLayoutGroup>();
            pillLayout.padding = new RectOffset(10, 14, 6, 6);
            pillLayout.spacing = 10f;
            pillLayout.childControlWidth = false;
            pillLayout.childControlHeight = true;
            pillLayout.childAlignment = TextAnchor.MiddleLeft;

            GameObject badgeGo = CreateUIObject("HeroBadge", heroPill.transform);
            LayoutElement badgeLe = badgeGo.AddComponent<LayoutElement>();
            badgeLe.preferredWidth = 44f;
            badgeLe.preferredHeight = 44f;
            _heroBadgeBg = badgeGo.AddComponent<Image>();
            _heroBadgeBg.color = theme.AntiqueGold;
            _heroInitialText = CreateText("Initial", badgeGo.transform, "D", 20, FontStyles.Bold, Color.white);
            _heroInitialText.alignment = TextAlignmentOptions.Center;
            StretchFull(_heroInitialText.rectTransform);

            GameObject heroTextCol = CreateUIObject("HeroText", heroPill.transform);
            LayoutElement htLe = heroTextCol.AddComponent<LayoutElement>();
            htLe.flexibleWidth = 1f;
            VerticalLayoutGroup htLayout = heroTextCol.AddComponent<VerticalLayoutGroup>();
            htLayout.childControlWidth = true;
            htLayout.childControlHeight = true;
            htLayout.childForceExpandHeight = false;
            _heroNameText = CreateText("HeroName", heroTextCol.transform, "Datu Ligaya", 18, FontStyles.Bold, theme.InkSepia);
            _heroClassText = CreateText("HeroClass", heroTextCol.transform, "Datu • Pinuno ng Pamayanan", 13, FontStyles.Normal, theme.ParchmentDark);

            Button editHeroBtn = CreateButton("EditHeroButton", headerGo.transform, "Edit Hero Profile", theme.ParchmentDark, theme.ParchmentLight, 15, () => OnEditCharacterRequested?.Invoke());
            LayoutElement editLe = editHeroBtn.gameObject.AddComponent<LayoutElement>();
            editLe.preferredWidth = 180f;
            editLe.minHeight = 48f;

            Button mapEditorBtn = CreateButton("OpenMapEditorButton", headerGo.transform, "Open Map Editor", theme.Aetherya, Color.white, 15, () => OnOpenMapEditorRequested?.Invoke());
            LayoutElement mapEdLe = mapEditorBtn.gameObject.AddComponent<LayoutElement>();
            mapEdLe.preferredWidth = 190f;
            mapEdLe.minHeight = 48f;
        }

        private void BuildLeftColumn(Transform parent)
        {
            GameObject col = CreatePanel("PlayColumn", parent, Color.Lerp(theme.ParchmentLight, Color.white, 0.2f), theme.ParchmentDark);
            VerticalLayoutGroup layout = col.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 16, 16);
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            CreateText("SectionTitle", col.transform, "PLAY & HOST MATCH", 18, FontStyles.Bold, theme.InkSepia);

            // Map Selector Row
            CreateText("MapLabel", col.transform, "Selected Realm Map", 13, FontStyles.Bold, theme.ParchmentDark);
            GameObject mapRow = CreateUIObject("MapSelectorRow", col.transform);
            LayoutElement mapRowLe = mapRow.AddComponent<LayoutElement>();
            mapRowLe.preferredHeight = 46f;
            mapRowLe.minHeight = 44f;
            HorizontalLayoutGroup mapLayout = mapRow.AddComponent<HorizontalLayoutGroup>();
            mapLayout.spacing = 8f;
            mapLayout.childControlWidth = true;
            mapLayout.childControlHeight = true;
            mapLayout.childForceExpandWidth = false;

            Button prevMapBtn = CreateButton("PrevMapButton", mapRow.transform, "<", theme.ParchmentDark, theme.ParchmentLight, 16, () => CycleMap(-1));
            prevMapBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 46f;

            GameObject mapLabelBox = CreateUIObject("MapLabelBox", mapRow.transform);
            mapLabelBox.AddComponent<LayoutElement>().flexibleWidth = 1f;
            mapLabelBox.AddComponent<Image>().color = theme.ParchmentBase;
            _selectedMapText = CreateText("SelectedMapText", mapLabelBox.transform, "Canonical Serpentine Journey", 14, FontStyles.Bold, theme.InkSepia);
            _selectedMapText.alignment = TextAlignmentOptions.Center;
            StretchFull(_selectedMapText.rectTransform);

            Button nextMapBtn = CreateButton("NextMapButton", mapRow.transform, ">", theme.ParchmentDark, theme.ParchmentLight, 16, () => CycleMap(1));
            nextMapBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 46f;

            Button refreshMapBtn = CreateButton("RefreshMapsButton", mapRow.transform, "Refresh", theme.ParchmentDark, theme.ParchmentLight, 13, RefreshCustomMaps);
            refreshMapBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 84f;

            // Quick Play Offline vs Bots
            Button quickPlayBtn = CreateButton("QuickPlayOfflineButton", col.transform, "Quick Play Offline vs Bots", theme.Talvaris, Color.white, 17, () =>
            {
                MapDefinition map = ResolveSelectedMap(out string src);
                OnQuickPlayOfflineRequested?.Invoke(map, src);
            });
            quickPlayBtn.gameObject.AddComponent<LayoutElement>().minHeight = 52f;

            // Pass-and-Play Local
            Button passPlayBtn = CreateButton("PassAndPlayButton", col.transform, "Pass-and-Play Local (Lobby)", theme.Alonawon, Color.white, 16, () =>
            {
                MapDefinition map = ResolveSelectedMap(out string src);
                OnPassAndPlayRequested?.Invoke(map, src);
            });
            passPlayBtn.gameObject.AddComponent<LayoutElement>().minHeight = 48f;

            // Create Online Room
            CreateText("OnlineHostLabel", col.transform, "Online Multiplayer (WebSocket Server)", 13, FontStyles.Bold, theme.ParchmentDark);
            string savedWs = PlayerPrefs.GetString(WsUrlPrefsKey, "http://localhost:3000");
            _wsUrlInput = CreateInputField("WebSocketUrlInput", col.transform, "ws:// or http:// server URL (e.g. http://localhost:3000)", 128);
            _wsUrlInput.text = savedWs;
            _wsUrlInput.gameObject.AddComponent<LayoutElement>().minHeight = 46f;

            _roomNameInput = CreateInputField("RoomNameInput", col.transform, "Room Name (optional, e.g. Diwa Table)", 32);
            _roomNameInput.gameObject.AddComponent<LayoutElement>().minHeight = 46f;

            Button createOnlineBtn = CreateButton("CreateOnlineRoomButton", col.transform, "Create Online Room", theme.AntiqueGold, theme.InkSepia, 17, () =>
            {
                MapDefinition map = ResolveSelectedMap(out string src);
                string roomName = _roomNameInput != null ? _roomNameInput.text : string.Empty;
                OnCreateOnlineRoomRequested?.Invoke(GetWebSocketUrl(), roomName, map, src);
            });
            createOnlineBtn.gameObject.AddComponent<LayoutElement>().minHeight = 52f;
        }

        private void BuildRightColumn(Transform parent)
        {
            GameObject col = CreatePanel("JoinColumn", parent, Color.Lerp(theme.ParchmentLight, Color.white, 0.2f), theme.ParchmentDark);
            VerticalLayoutGroup layout = col.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 16, 16);
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            CreateText("JoinTitle", col.transform, "JOIN OR REJOIN MATCH", 18, FontStyles.Bold, theme.InkSepia);

            CreateText("RoomCodeLabel", col.transform, "6-Character Room Code (e.g. DIWA77)", 13, FontStyles.Bold, theme.ParchmentDark);
            _roomCodeInput = CreateInputField("RoomCodeInput", col.transform, "DIWA77", 6);
            _roomCodeInput.gameObject.AddComponent<LayoutElement>().minHeight = 48f;
            _roomCodeInput.onValueChanged.AddListener(val =>
            {
                if (!string.IsNullOrEmpty(val))
                {
                    string upper = val.ToUpperInvariant();
                    if (upper != val)
                    {
                        _roomCodeInput.text = upper;
                    }
                }
            });

            GameObject joinBtnsRow = CreateUIObject("JoinButtonsRow", col.transform);
            joinBtnsRow.AddComponent<LayoutElement>().minHeight = 48f;
            HorizontalLayoutGroup joinRowLayout = joinBtnsRow.AddComponent<HorizontalLayoutGroup>();
            joinRowLayout.spacing = 10f;
            joinRowLayout.childControlWidth = true;
            joinRowLayout.childControlHeight = true;
            joinRowLayout.childForceExpandWidth = true;

            Button joinOnlineBtn = CreateButton("JoinOnlineRoomButton", joinBtnsRow.transform, "Join Online Room", theme.AntiqueGold, theme.InkSepia, 16, () =>
            {
                string code = _roomCodeInput != null ? _roomCodeInput.text.Trim().ToUpperInvariant() : string.Empty;
                OnJoinOnlineRoomRequested?.Invoke(GetWebSocketUrl(), code);
            });
            joinOnlineBtn.gameObject.AddComponent<LayoutElement>().minHeight = 48f;

            Button joinLocalBtn = CreateButton("JoinLocalRoomButton", joinBtnsRow.transform, "Join Local Room", theme.ParchmentDark, theme.ParchmentLight, 15, () =>
            {
                string code = _roomCodeInput != null ? _roomCodeInput.text.Trim().ToUpperInvariant() : string.Empty;
                OnJoinLocalRoomRequested?.Invoke(code);
            });
            joinLocalBtn.gameObject.AddComponent<LayoutElement>().minHeight = 48f;

            CreateText("RejoinLabel", col.transform, "Disconnected? Rejoin by Seat Code", 13, FontStyles.Bold, theme.ParchmentDark);
            _rejoinCodeInput = CreateInputField("RejoinCodeInput", col.transform, "Enter Seat Rejoin Code", 16);
            _rejoinCodeInput.gameObject.AddComponent<LayoutElement>().minHeight = 48f;

            Button rejoinBtn = CreateButton("RequestRejoinButton", col.transform, "Request Rejoin to Seat", theme.Liyabarya, Color.white, 16, () =>
            {
                string code = _roomCodeInput != null ? _roomCodeInput.text.Trim().ToUpperInvariant() : string.Empty;
                string seatCode = _rejoinCodeInput != null ? _rejoinCodeInput.text.Trim() : string.Empty;
                OnRejoinRequested?.Invoke(GetWebSocketUrl(), code, seatCode);
            });
            rejoinBtn.gameObject.AddComponent<LayoutElement>().minHeight = 48f;
        }

        private void CycleMap(int delta)
        {
            if (_mapChoices.Count == 0)
            {
                return;
            }
            _selectedMapIndex = (_selectedMapIndex + delta + _mapChoices.Count) % _mapChoices.Count;
            UpdateSelectedMapLabel();
        }

        private void UpdateSelectedMapLabel()
        {
            if (_selectedMapText != null && _mapChoices.Count > 0)
            {
                _selectedMapText.text = _mapChoices[_selectedMapIndex].Label;
            }
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject CreatePanel(string name, Transform parent, Color bg, Color border)
        {
            GameObject go = CreateUIObject(name, parent);
            Image img = go.AddComponent<Image>();
            img.color = bg;
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = border;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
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
            areaRect.offsetMin = new Vector2(12f, 6f);
            areaRect.offsetMax = new Vector2(-12f, -6f);
            textArea.AddComponent<RectMask2D>();

            TMP_Text ph = CreateText("Placeholder", textArea.transform, placeholder, 14, FontStyles.Italic, AthanasiaThemeSO.WithAlpha(theme.ParchmentDark, 0.7f));
            ph.alignment = TextAlignmentOptions.MidlineLeft;
            StretchFull(ph.rectTransform);

            TMP_Text txt = CreateText("Text", textArea.transform, string.Empty, 15, FontStyles.Normal, theme.InkSepia);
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
