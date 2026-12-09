using System;
using System.Collections.Generic;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Networking;
using Athanasia.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.UI
{
    /// <summary>
    /// Pre-match Lobby view: 6-char room code, 4-7 player seat list with Add Bot / Kick / Reorder,
    /// Playing Host vs Dedicated GM toggle, full HostOptions editor, and Start Match / Leave Room.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoomLobbyView : MonoBehaviour
    {
        [SerializeField] private AthanasiaThemeSO theme;

        private bool _built;
        private IRoomTransport _transport;
        private RoomMetadata _room;

        private TMP_Text _roomTitleText;
        private TMP_Text _roomCodeText;
        private TMP_Text _mapBadgeText;
        private TMP_Text _seatCountText;
        private Transform _seatListContainer;
        private Button _addBotBtn;
        private Button _toggleReadyBtn;
        private Button _gmModeBtn;
        private TMP_Text _gmModeBtnText;
        private Button _startMatchBtn;

        // HostOptions stepper/toggle labels
        private TMP_Text _clockValText;
        private TMP_Text _pahiwatigValText;
        private TMP_Text _pagsubokValText;
        private TMP_Text _hulingHamonValText;
        private TMP_Text _sanggaValText;
        private TMP_Text _cardsLimitValText;
        private TMP_Text _lockHuliBtnText;
        private TMP_Text _wrongHuliBtnText;
        private TMP_Text _autoBotBtnText;

        public event Action OnLeaveRoomRequested;
        public event Action<RoomMetadata> OnMatchStarted;

        private void Awake()
        {
            EnsureBuilt(theme);
        }

        private void OnDestroy()
        {
            UnbindTransport();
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

            GameObject shellGo = CreateUIObject("LobbyShell", transform);
            RectTransform shellRect = shellGo.GetComponent<RectTransform>();
            shellRect.anchorMin = new Vector2(0.03f, 0.03f);
            shellRect.anchorMax = new Vector2(0.97f, 0.97f);
            shellRect.offsetMin = Vector2.zero;
            shellRect.offsetMax = Vector2.zero;
            Image shellBg = shellGo.AddComponent<Image>();
            shellBg.color = theme.ParchmentLight;
            Outline shellOutline = shellGo.AddComponent<Outline>();
            shellOutline.effectColor = theme.AntiqueGold;
            shellOutline.effectDistance = new Vector2(2f, -2f);

            VerticalLayoutGroup shellLayout = shellGo.AddComponent<VerticalLayoutGroup>();
            shellLayout.padding = new RectOffset(22, 22, 18, 18);
            shellLayout.spacing = 12f;
            shellLayout.childControlWidth = true;
            shellLayout.childControlHeight = true;
            shellLayout.childForceExpandWidth = true;
            shellLayout.childForceExpandHeight = false;

            BuildHeader(shellGo.transform);

            GameObject bodyGo = CreateUIObject("LobbyBody", shellGo.transform);
            bodyGo.AddComponent<LayoutElement>().flexibleHeight = 1f;
            HorizontalLayoutGroup bodyLayout = bodyGo.AddComponent<HorizontalLayoutGroup>();
            bodyLayout.spacing = 16f;
            bodyLayout.childControlWidth = true;
            bodyLayout.childControlHeight = true;
            bodyLayout.childForceExpandWidth = true;
            bodyLayout.childForceExpandHeight = true;

            BuildSeatsColumn(bodyGo.transform);
            BuildHostOptionsColumn(bodyGo.transform);

            BuildFooter(shellGo.transform);

            _built = true;
        }

        public void BindTransport(IRoomTransport transport)
        {
            EnsureBuilt(theme);
            UnbindTransport();
            _transport = transport;
            if (_transport != null)
            {
                _transport.OnRoomUpdated += HandleRoomUpdated;
                if (_transport.CurrentRoom != null)
                {
                    RefreshRoom(_transport.CurrentRoom);
                }
            }
        }

        public void UnbindTransport()
        {
            if (_transport != null)
            {
                _transport.OnRoomUpdated -= HandleRoomUpdated;
            }
        }

        public void RefreshRoom(RoomMetadata room)
        {
            EnsureBuilt(theme);
            _room = room;
            if (room == null)
            {
                return;
            }

            if (_roomTitleText != null)
            {
                _roomTitleText.text = string.IsNullOrWhiteSpace(room.Name) ? "ATHANASIA Match Lobby" : room.Name;
            }
            if (_roomCodeText != null)
            {
                _roomCodeText.text = string.IsNullOrWhiteSpace(room.RoomCode) ? "------" : room.RoomCode;
            }
            if (_mapBadgeText != null)
            {
                _mapBadgeText.text = $"Map: {(string.IsNullOrWhiteSpace(room.MapName) ? "Canonical Journey" : room.MapName)}";
            }
            if (_seatCountText != null)
            {
                _seatCountText.text = $"{room.Players.Count} / 7 Players";
            }

            bool isHost = _transport != null && _transport.IsHost;
            bool isDedicatedGm = string.Equals(room.GmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase);

            if (_gmModeBtn != null)
            {
                _gmModeBtn.interactable = isHost;
            }
            if (_gmModeBtnText != null)
            {
                _gmModeBtnText.text = isDedicatedGm ? "Host Mode: Dedicated GM" : "Host Mode: Playing Host";
            }
            if (_addBotBtn != null)
            {
                _addBotBtn.interactable = isHost && room.Players.Count < 7;
            }
            if (_startMatchBtn != null)
            {
                _startMatchBtn.interactable = isHost && room.Players.Count >= 1;
            }

            RebuildSeatRows(room, isHost);
            RefreshHostOptionsDisplay(room.HostOptions ?? CardsDatabase.CreateDefaultHostOptions());
        }

        private void HandleRoomUpdated(RoomMetadata updated)
        {
            RefreshRoom(updated);
            if (updated != null && updated.Status == "playing" && updated.GameState != null)
            {
                OnMatchStarted?.Invoke(updated);
            }
        }

        private void BuildHeader(Transform parent)
        {
            GameObject headerGo = CreateUIObject("Header", parent);
            headerGo.AddComponent<LayoutElement>().preferredHeight = 58f;
            HorizontalLayoutGroup hLayout = headerGo.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = 12f;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;
            hLayout.childAlignment = TextAnchor.MiddleLeft;

            GameObject titleCol = CreateUIObject("TitleCol", headerGo.transform);
            titleCol.AddComponent<LayoutElement>().flexibleWidth = 1f;
            VerticalLayoutGroup tcLayout = titleCol.AddComponent<VerticalLayoutGroup>();
            tcLayout.childControlWidth = true;
            tcLayout.childControlHeight = true;
            tcLayout.childForceExpandHeight = false;
            _roomTitleText = CreateText("RoomTitle", titleCol.transform, "ATHANASIA Match Lobby", 22, FontStyles.Bold, theme.InkSepia);
            _mapBadgeText = CreateText("MapBadge", titleCol.transform, "Map: Canonical Serpentine Journey", 13, FontStyles.Normal, theme.ParchmentDark);

            GameObject codeBadge = CreatePanel("RoomCodeBadge", headerGo.transform, theme.BackdropDark, theme.AntiqueGold);
            codeBadge.AddComponent<LayoutElement>().preferredWidth = 150f;
            _roomCodeText = CreateText("RoomCodeValue", codeBadge.transform, "DIWA77", 22, FontStyles.Bold, theme.AntiqueGold);
            _roomCodeText.alignment = TextAlignmentOptions.Center;
            StretchFull(_roomCodeText.rectTransform);

            Button copyBtn = CreateButton("CopyCodeButton", headerGo.transform, "Copy", theme.ParchmentDark, theme.ParchmentLight, 14, () =>
            {
                if (_room != null && !string.IsNullOrEmpty(_room.RoomCode))
                {
                    GUIUtility.systemCopyBuffer = _room.RoomCode;
                }
            });
            copyBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 84f;

            Button leaveBtn = CreateButton("LeaveRoomButton", headerGo.transform, "Leave Room", theme.Liyabarya, Color.white, 15, () =>
            {
                OnLeaveRoomRequested?.Invoke();
            });
            leaveBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 140f;
        }

        private void BuildSeatsColumn(Transform parent)
        {
            GameObject col = CreatePanel("SeatsColumn", parent, Color.Lerp(theme.ParchmentLight, Color.white, 0.2f), theme.ParchmentDark);
            VerticalLayoutGroup layout = col.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            GameObject topRow = CreateUIObject("SeatsHeader", col.transform);
            topRow.AddComponent<LayoutElement>().preferredHeight = 28f;
            HorizontalLayoutGroup topLayout = topRow.AddComponent<HorizontalLayoutGroup>();
            topLayout.childControlWidth = true;
            topLayout.childControlHeight = true;
            CreateText("Label", topRow.transform, "PLAYER SEATS (4–7)", 15, FontStyles.Bold, theme.InkSepia).gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _seatCountText = CreateText("SeatCount", topRow.transform, "1 / 7 Players", 14, FontStyles.Bold, theme.ParchmentDark);
            _seatCountText.alignment = TextAlignmentOptions.MidlineRight;

            GameObject listGo = CreateUIObject("SeatListContainer", col.transform);
            listGo.AddComponent<LayoutElement>().flexibleHeight = 1f;
            VerticalLayoutGroup listLayout = listGo.AddComponent<VerticalLayoutGroup>();
            listLayout.spacing = 6f;
            listLayout.childControlWidth = true;
            listLayout.childControlHeight = true;
            listLayout.childForceExpandHeight = false;
            _seatListContainer = listGo.transform;

            GameObject actionsRow = CreateUIObject("SeatActions", col.transform);
            actionsRow.AddComponent<LayoutElement>().preferredHeight = 48f;
            HorizontalLayoutGroup actLayout = actionsRow.AddComponent<HorizontalLayoutGroup>();
            actLayout.spacing = 8f;
            actLayout.childControlWidth = true;
            actLayout.childControlHeight = true;
            actLayout.childForceExpandWidth = true;

            _toggleReadyBtn = CreateButton("ToggleReadyButton", actionsRow.transform, "Toggle Ready", theme.Alonawon, Color.white, 14, () =>
            {
                if (_transport != null && !string.IsNullOrEmpty(_transport.LocalPlayerId))
                {
                    _transport.ToggleReady(_transport.LocalPlayerId);
                }
            });

            _addBotBtn = CreateButton("AddBotButton", actionsRow.transform, "+ Add Bot", theme.Talvaris, Color.white, 14, () =>
            {
                _transport?.AddBot();
            });

            _gmModeBtn = CreateButton("ToggleGmModeButton", actionsRow.transform, "Host Mode: Playing Host", theme.ParchmentDark, theme.ParchmentLight, 13, () =>
            {
                if (_transport == null || _room == null)
                {
                    return;
                }
                bool isDedicated = string.Equals(_room.GmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase);
                _transport.AssignGM(isDedicated ? null : _transport.LocalPlayerId);
            });
            _gmModeBtnText = _gmModeBtn.GetComponentInChildren<TMP_Text>();
        }

        private void BuildHostOptionsColumn(Transform parent)
        {
            GameObject col = CreatePanel("HostOptionsColumn", parent, Color.Lerp(theme.ParchmentLight, Color.white, 0.2f), theme.ParchmentDark);
            VerticalLayoutGroup layout = col.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            CreateText("RulesTitle", col.transform, "MATCH RULES & TIMERS (HostOptions)", 15, FontStyles.Bold, theme.InkSepia);

            _clockValText = BuildStepperRow(col.transform, "Match Clock (min)", () => AdjustOption(o => o.ClockLengthMinutes = Mathf.Clamp(o.ClockLengthMinutes - 5, 10, 60)), () => AdjustOption(o => o.ClockLengthMinutes = Mathf.Clamp(o.ClockLengthMinutes + 5, 10, 60)));
            _pahiwatigValText = BuildStepperRow(col.transform, "Pahiwatig Timer (s)", () => AdjustOption(o => o.PahiwatigTimerSeconds = Mathf.Clamp(o.PahiwatigTimerSeconds - 5, 15, 120)), () => AdjustOption(o => o.PahiwatigTimerSeconds = Mathf.Clamp(o.PahiwatigTimerSeconds + 5, 15, 120)));
            _pagsubokValText = BuildStepperRow(col.transform, "Pagsubok Timer (s)", () => AdjustOption(o => o.PagsubokTimerSeconds = Mathf.Clamp(o.PagsubokTimerSeconds - 5, 15, 120)), () => AdjustOption(o => o.PagsubokTimerSeconds = Mathf.Clamp(o.PagsubokTimerSeconds + 5, 15, 120)));
            _hulingHamonValText = BuildStepperRow(col.transform, "Huling Hamon Timer (s)", () => AdjustOption(o => o.HulingHamonTimerSeconds = Mathf.Clamp(o.HulingHamonTimerSeconds - 5, 15, 180)), () => AdjustOption(o => o.HulingHamonTimerSeconds = Mathf.Clamp(o.HulingHamonTimerSeconds + 5, 15, 180)));
            _sanggaValText = BuildStepperRow(col.transform, "Sangga Reaction (s)", () => AdjustOption(o => o.SanggaReactionTimerSeconds = Mathf.Clamp(o.SanggaReactionTimerSeconds - 5, 5, 45)), () => AdjustOption(o => o.SanggaReactionTimerSeconds = Mathf.Clamp(o.SanggaReactionTimerSeconds + 5, 5, 45)));
            _cardsLimitValText = BuildStepperRow(col.transform, "Cards Per Turn Limit", () => AdjustOption(o => o.CardsPerTurnLimit = Mathf.Clamp(o.CardsPerTurnLimit - 1, 1, 5)), () => AdjustOption(o => o.CardsPerTurnLimit = Mathf.Clamp(o.CardsPerTurnLimit + 1, 1, 5)));

            _lockHuliBtnText = BuildToggleRow(col.transform, "Lock Huli Until First Gate", () => AdjustOption(o => o.LockHuliUntilFirstGate = !o.LockHuliUntilFirstGate));
            _wrongHuliBtnText = BuildToggleRow(col.transform, "Wrong Huli Reveals Role", () => AdjustOption(o => o.WrongHuliRevealsRole = !o.WrongHuliRevealsRole));
            _autoBotBtnText = BuildToggleRow(col.transform, "Auto Bot Turns", () => AdjustOption(o => o.AutoBotTurns = !o.AutoBotTurns));
        }

        private void BuildFooter(Transform parent)
        {
            GameObject footer = CreateUIObject("Footer", parent);
            footer.AddComponent<LayoutElement>().preferredHeight = 54f;
            HorizontalLayoutGroup fLayout = footer.AddComponent<HorizontalLayoutGroup>();
            fLayout.spacing = 12f;
            fLayout.childControlWidth = true;
            fLayout.childControlHeight = true;
            fLayout.childForceExpandWidth = false;

            TMP_Text note = CreateText("AutoFillNote", footer.transform, "Note: Matches with fewer than 4 board players automatically fill remaining seats with AI Bots.", 13, FontStyles.Italic, theme.ParchmentDark);
            note.alignment = TextAlignmentOptions.MidlineLeft;
            note.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            _startMatchBtn = CreateButton("StartMatchButton", footer.transform, "Start Match", theme.AntiqueGold, theme.InkSepia, 18, () =>
            {
                _transport?.StartMatch();
            });
            LayoutElement startLe = _startMatchBtn.gameObject.AddComponent<LayoutElement>();
            startLe.preferredWidth = 220f;
            startLe.minHeight = 50f;
        }

        private void RebuildSeatRows(RoomMetadata room, bool isHost)
        {
            if (_seatListContainer == null)
            {
                return;
            }

            for (int i = _seatListContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(_seatListContainer.GetChild(i).gameObject);
            }

            for (int i = 0; i < room.Players.Count; i++)
            {
                RoomPlayer player = room.Players[i];
                int index = i;
                AvatarPreset preset = AvatarCatalog.GetAvatarById(player.Avatar);

                GameObject row = CreatePanel($"SeatRow_{i}", _seatListContainer, theme.ParchmentBase, AthanasiaThemeSO.WithAlpha(theme.ParchmentDark, 0.5f));
                row.AddComponent<LayoutElement>().preferredHeight = 46f;
                HorizontalLayoutGroup rowLayout = row.AddComponent<HorizontalLayoutGroup>();
                rowLayout.padding = new RectOffset(8, 8, 4, 4);
                rowLayout.spacing = 8f;
                rowLayout.childControlWidth = true;
                rowLayout.childControlHeight = true;
                rowLayout.childForceExpandWidth = false;
                rowLayout.childAlignment = TextAnchor.MiddleLeft;

                GameObject badge = CreateUIObject("Badge", row.transform);
                badge.AddComponent<LayoutElement>().preferredWidth = 36f;
                badge.AddComponent<Image>().color = AthanasiaThemeSO.ParseHex(player.Color, theme.AntiqueGold);
                TMP_Text init = CreateText("Init", badge.transform, preset.Initial, 16, FontStyles.Bold, Color.white);
                init.alignment = TextAlignmentOptions.Center;
                StretchFull(init.rectTransform);

                string tags = string.Empty;
                if (player.IsHost) tags += " [HOST]";
                if (player.IsGM) tags += " [GM]";
                if (player.IsBot == true) tags += " [BOT]";

                TMP_Text nameTxt = CreateText("Name", row.transform, $"{i + 1}. {player.Name}{tags}", 14, FontStyles.Bold, theme.InkSepia);
                nameTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                TMP_Text readyTxt = CreateText("Ready", row.transform, player.IsReady ? "READY" : "WAIT", 12, FontStyles.Bold, player.IsReady ? theme.Talvaris : theme.ParchmentDark);
                readyTxt.alignment = TextAlignmentOptions.Center;
                readyTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 54f;

                if (isHost)
                {
                    Button upBtn = CreateButton("UpBtn", row.transform, "^", theme.ParchmentDark, theme.ParchmentLight, 14, () => MoveSeat(index, -1));
                    upBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 44f;
                    upBtn.interactable = index > 0;

                    Button downBtn = CreateButton("DownBtn", row.transform, "v", theme.ParchmentDark, theme.ParchmentLight, 14, () => MoveSeat(index, 1));
                    downBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 44f;
                    downBtn.interactable = index < room.Players.Count - 1;

                    if (!player.IsHost)
                    {
                        string pid = player.Id;
                        Button kickBtn = CreateButton("KickBtn", row.transform, "X", theme.Liyabarya, Color.white, 14, () => _transport?.KickPlayer(pid));
                        kickBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 44f;
                    }
                }
            }
        }

        private void MoveSeat(int index, int delta)
        {
            if (_transport == null || _room == null)
            {
                return;
            }
            int target = index + delta;
            if (target < 0 || target >= _room.Players.Count)
            {
                return;
            }

            var order = new List<string>(_room.Players.Count);
            for (int i = 0; i < _room.Players.Count; i++)
            {
                order.Add(_room.Players[i].Id);
            }
            string temp = order[index];
            order[index] = order[target];
            order[target] = temp;
            _transport.ReorderSeats(order);
        }

        private void AdjustOption(Action<HostOptions> mutator)
        {
            if (_room == null || mutator == null)
            {
                return;
            }
            if (_transport != null && !_transport.IsHost)
            {
                return;
            }
            if (_room.HostOptions == null)
            {
                _room.HostOptions = CardsDatabase.CreateDefaultHostOptions();
            }
            mutator(_room.HostOptions);
            RefreshHostOptionsDisplay(_room.HostOptions);
        }

        private void RefreshHostOptionsDisplay(HostOptions opts)
        {
            if (opts == null) return;
            if (_clockValText != null) _clockValText.text = $"{opts.ClockLengthMinutes}m";
            if (_pahiwatigValText != null) _pahiwatigValText.text = $"{opts.PahiwatigTimerSeconds}s";
            if (_pagsubokValText != null) _pagsubokValText.text = $"{opts.PagsubokTimerSeconds}s";
            if (_hulingHamonValText != null) _hulingHamonValText.text = $"{opts.HulingHamonTimerSeconds}s";
            if (_sanggaValText != null) _sanggaValText.text = $"{opts.SanggaReactionTimerSeconds}s";
            if (_cardsLimitValText != null) _cardsLimitValText.text = $"{opts.CardsPerTurnLimit}";
            if (_lockHuliBtnText != null) _lockHuliBtnText.text = opts.LockHuliUntilFirstGate ? "ON" : "OFF";
            if (_wrongHuliBtnText != null) _wrongHuliBtnText.text = opts.WrongHuliRevealsRole ? "ON" : "OFF";
            if (_autoBotBtnText != null) _autoBotBtnText.text = opts.AutoBotTurns ? "ON" : "OFF";
        }

        private TMP_Text BuildStepperRow(Transform parent, string label, Action onDec, Action onInc)
        {
            GameObject row = CreateUIObject($"Opt_{label}", parent);
            row.AddComponent<LayoutElement>().preferredHeight = 44f;
            HorizontalLayoutGroup hLayout = row.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = 6f;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;

            TMP_Text lbl = CreateText("Label", row.transform, label, 13, FontStyles.Normal, theme.InkSepia);
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            Button dec = CreateButton("DecBtn", row.transform, "-", theme.ParchmentDark, theme.ParchmentLight, 18, onDec);
            dec.gameObject.AddComponent<LayoutElement>().preferredWidth = 44f;

            TMP_Text val = CreateText("Value", row.transform, "0", 14, FontStyles.Bold, theme.InkSepia);
            val.alignment = TextAlignmentOptions.Center;
            val.gameObject.AddComponent<LayoutElement>().preferredWidth = 54f;

            Button inc = CreateButton("IncBtn", row.transform, "+", theme.ParchmentDark, theme.ParchmentLight, 18, onInc);
            inc.gameObject.AddComponent<LayoutElement>().preferredWidth = 44f;

            return val;
        }

        private TMP_Text BuildToggleRow(Transform parent, string label, Action onToggle)
        {
            GameObject row = CreateUIObject($"Toggle_{label}", parent);
            row.AddComponent<LayoutElement>().preferredHeight = 44f;
            HorizontalLayoutGroup hLayout = row.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = 8f;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;

            TMP_Text lbl = CreateText("Label", row.transform, label, 13, FontStyles.Normal, theme.InkSepia);
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            Button toggleBtn = CreateButton("ToggleBtn", row.transform, "OFF", theme.ParchmentDark, theme.ParchmentLight, 13, onToggle);
            toggleBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 84f;
            return toggleBtn.GetComponentInChildren<TMP_Text>();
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
