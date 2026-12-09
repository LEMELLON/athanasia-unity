using System;
using System.Collections;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace Athanasia.Cards
{
    /// <summary>
    /// Consumes GamePresentationEvent batches sequentially via coroutines, animating
    /// cubic Bezier card flights and 3D Y-axis flips between DeckPileView, HandArcLayout,
    /// OpponentCardFan, and CardSpotlightOverlay. Supports InstantMode for headless tests.
    /// </summary>
    public class CardAnimationDirector : MonoBehaviour
    {
        private struct QueuedBatch
        {
            public List<GamePresentationEvent> Events;
            public GameState State;
        }

        [Header("Core References")]
        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private TabletopAudioController audioController;
        [SerializeField] private RectTransform animationLayer;
        [SerializeField] private HandArcLayout handArcLayout;
        [SerializeField] private CardSpotlightOverlay spotlightOverlay;
        [SerializeField] private List<DeckPileView> deckPiles = new List<DeckPileView>();
        [SerializeField] private List<OpponentCardFan> opponentFans = new List<OpponentCardFan>();

        [Header("Timing")]
        [SerializeField] private float drawFlightDuration = 0.36f;
        [SerializeField] private float playFlightDuration = 0.34f;
        [SerializeField] private float spotlightPauseDuration = 0.22f;
        [SerializeField] private float bezierArcHeight = 90f;

        private readonly Queue<QueuedBatch> _queue = new Queue<QueuedBatch>();
        private Coroutine _activeRoutine;
        private string _localPlayerId;
        private bool _isHostOrGm;

        public bool InstantMode { get; set; }
        public bool IsPlaying => _activeRoutine != null;

        public event Action OnQueueCompleted;

        public void SetLocalContext(string localPlayerId, bool isHostOrGm = false)
        {
            _localPlayerId = localPlayerId;
            _isHostOrGm = isHostOrGm;
        }

        public void RegisterDeckPile(DeckPileView pile)
        {
            if (pile != null && !deckPiles.Contains(pile))
            {
                deckPiles.Add(pile);
            }
        }

        public void RegisterOpponentFan(OpponentCardFan fan)
        {
            if (fan != null && !opponentFans.Contains(fan))
            {
                opponentFans.Add(fan);
            }
        }

        public void EnqueueEvents(IReadOnlyList<GamePresentationEvent> events, GameState latestState = null)
        {
            if (events == null || events.Count == 0)
            {
                if (latestState != null)
                {
                    SyncBoardCounts(latestState);
                }
                return;
            }

            if (InstantMode)
            {
                ProcessEventsImmediate(events, latestState);
                return;
            }

            _queue.Enqueue(new QueuedBatch
            {
                Events = new List<GamePresentationEvent>(events),
                State = latestState
            });

            if (_activeRoutine == null)
            {
                _activeRoutine = StartCoroutine(ProcessQueueCoroutine());
            }
        }

        /// <summary>
        /// Executes presentation events synchronously with zero frame stalls while keeping
        /// DeckPileView, OpponentCardFan, HandArcLayout, and CardSpotlightOverlay 100% synced.
        /// </summary>
        public void ProcessEventsImmediate(IReadOnlyList<GamePresentationEvent> events, GameState latestState = null)
        {
            if (events != null)
            {
                for (int i = 0; i < events.Count; i++)
                {
                    ApplyEventCountersAndOverlay(events[i], latestState, instant: true);
                }
            }

            if (latestState != null)
            {
                SyncBoardCounts(latestState);
            }

            OnQueueCompleted?.Invoke();
        }

        public void SyncBoardCounts(GameState state)
        {
            if (state == null)
            {
                return;
            }

            if (state.Decks != null)
            {
                SetDeckCount(TabletopDeckKind.Kapalaran, state.Decks.Kapalaran != null ? state.Decks.Kapalaran.Count : 0);
                SetDeckCount(TabletopDeckKind.Biyaya, state.Decks.Biyaya != null ? state.Decks.Biyaya.Count : 0);
                SetDeckCount(TabletopDeckKind.Pahiwatig, state.Decks.Pahiwatig != null ? state.Decks.Pahiwatig.Count : 0);
                SetDeckCount(TabletopDeckKind.Pagsubok, state.Decks.Pagsubok != null ? state.Decks.Pagsubok.Count : 0);
                SetDeckCount(TabletopDeckKind.HulingHamon, state.Decks.HulingHamon != null ? state.Decks.HulingHamon.Count : 0);
            }

            if (state.Players != null)
            {
                foreach (var kvp in state.Players)
                {
                    PlayerState player = kvp.Value;
                    if (player == null)
                    {
                        continue;
                    }

                    int handCount = player.BiyayaHand != null ? player.BiyayaHand.Count : 0;
                    if (string.Equals(player.Id, _localPlayerId, StringComparison.Ordinal))
                    {
                        if (handArcLayout != null)
                        {
                            bool canPlay = string.Equals(state.ActivePlayerId, _localPlayerId, StringComparison.Ordinal)
                                && state.Phase != GamePhase.GAME_OVER
                                && state.Phase != GamePhase.PAUSED;
                            bool sanggaActive = state.SanggaWindow != null;
                            bool isSanggaTarget = sanggaActive && string.Equals(state.SanggaWindow.TargetPlayerId, _localPlayerId, StringComparison.Ordinal);
                            handArcLayout.SyncHand(player.BiyayaHand, canPlay, sanggaActive, isSanggaTarget, InstantMode);
                        }
                    }
                    else
                    {
                        OpponentCardFan fan = FindOpponentFan(player.Id);
                        if (fan != null)
                        {
                            fan.SetCardCount(handCount);
                        }
                    }
                }
            }

            if (spotlightOverlay != null)
            {
                spotlightOverlay.SyncFromGameState(state, _localPlayerId, _isHostOrGm);
            }
        }

        private IEnumerator ProcessQueueCoroutine()
        {
            while (_queue.Count > 0)
            {
                QueuedBatch batch = _queue.Dequeue();
                if (batch.Events != null)
                {
                    for (int i = 0; i < batch.Events.Count; i++)
                    {
                        yield return PlaySingleEventCoroutine(batch.Events[i], batch.State);
                    }
                }

                if (batch.State != null)
                {
                    SyncBoardCounts(batch.State);
                }
            }

            _activeRoutine = null;
            OnQueueCompleted?.Invoke();
        }

        private IEnumerator PlaySingleEventCoroutine(GamePresentationEvent evt, GameState state)
        {
            if (evt == null)
            {
                yield break;
            }

            switch (evt.Type)
            {
                case PresentationEventType.CardDrawn:
                {
                    TabletopDeckKind deckKind = ParseDeckKind(evt.CardCategory);
                    DeckPileView sourcePile = FindDeckPile(deckKind);
                    if (sourcePile != null)
                    {
                        sourcePile.AdjustCount(-1);
                        sourcePile.PlayDrawPulse();
                    }

                    if (audioController != null)
                    {
                        audioController.PlayCardDraw();
                    }

                    Vector3 startPos = sourcePile != null ? sourcePile.GetPileWorldPosition() : GetCenterWorldPos();
                    bool isLocal = string.Equals(evt.PlayerId, _localPlayerId, StringComparison.Ordinal);
                    Vector3 endPos = isLocal ? GetLocalHandWorldPos() : GetOpponentWorldPos(evt.PlayerId);

                    if (deckKind != TabletopDeckKind.Biyaya)
                    {
                        endPos = GetCenterWorldPos();
                    }

                    yield return AnimateBezierCardFlight(startPos, endPos, drawFlightDuration, flipHalfway: isLocal || deckKind != TabletopDeckKind.Biyaya, GetDeckColor(deckKind));

                    if (deckKind == TabletopDeckKind.Biyaya && !isLocal)
                    {
                        OpponentCardFan fan = FindOpponentFan(evt.PlayerId);
                        if (fan != null)
                        {
                            fan.AdjustCardCount(1);
                        }
                    }
                    break;
                }

                case PresentationEventType.CardPlayed:
                {
                    bool isLocal = string.Equals(evt.PlayerId, _localPlayerId, StringComparison.Ordinal);
                    if (!isLocal)
                    {
                        OpponentCardFan fan = FindOpponentFan(evt.PlayerId);
                        if (fan != null)
                        {
                            fan.AdjustCardCount(-1);
                        }
                    }

                    Vector3 startPos = isLocal ? GetLocalHandWorldPos() : GetOpponentWorldPos(evt.PlayerId);
                    Vector3 endPos = GetCenterWorldPos();

                    if (audioController != null)
                    {
                        audioController.PlayCardFlip();
                    }

                    yield return AnimateBezierCardFlight(startPos, endPos, playFlightDuration, flipHalfway: true, GetDeckColor(TabletopDeckKind.Biyaya));

                    if (audioController != null)
                    {
                        audioController.PlayCardSlam();
                    }
                    break;
                }

                case PresentationEventType.CardSpotlightOpened:
                {
                    if (audioController != null)
                    {
                        audioController.PlayCardFlip();
                    }
                    ApplyEventCountersAndOverlay(evt, state, instant: false);
                    yield return new WaitForSeconds(spotlightPauseDuration);
                    break;
                }

                case PresentationEventType.CardSpotlightClosed:
                {
                    if (spotlightOverlay != null)
                    {
                        spotlightOverlay.Hide();
                    }
                    break;
                }

                case PresentationEventType.SanggaWindowOpened:
                {
                    if (audioController != null)
                    {
                        audioController.PlayCardSlam();
                    }
                    ApplyEventCountersAndOverlay(evt, state, instant: false);
                    yield return new WaitForSeconds(spotlightPauseDuration);
                    break;
                }

                case PresentationEventType.SanggaCancelledThreat:
                {
                    Vector3 startPos = string.Equals(evt.PlayerId, _localPlayerId, StringComparison.Ordinal)
                        ? GetLocalHandWorldPos()
                        : GetOpponentWorldPos(evt.PlayerId);
                    Vector3 endPos = GetCenterWorldPos();

                    yield return AnimateBezierCardFlight(startPos, endPos, playFlightDuration * 0.8f, flipHalfway: true, theme != null ? theme.AntiqueGold : Color.yellow);

                    if (audioController != null)
                    {
                        audioController.PlaySanggaDeflect();
                    }
                    if (spotlightOverlay != null)
                    {
                        spotlightOverlay.Hide();
                    }
                    break;
                }
            }
        }

        private void ApplyEventCountersAndOverlay(GamePresentationEvent evt, GameState state, bool instant)
        {
            if (evt == null)
            {
                return;
            }

            switch (evt.Type)
            {
                case PresentationEventType.CardDrawn:
                {
                    TabletopDeckKind deckKind = ParseDeckKind(evt.CardCategory);
                    DeckPileView pile = FindDeckPile(deckKind);
                    if (pile != null && state == null)
                    {
                        pile.AdjustCount(-1);
                    }
                    if (deckKind == TabletopDeckKind.Biyaya && state == null && !string.Equals(evt.PlayerId, _localPlayerId, StringComparison.Ordinal))
                    {
                        OpponentCardFan fan = FindOpponentFan(evt.PlayerId);
                        if (fan != null)
                        {
                            fan.AdjustCardCount(1);
                        }
                    }
                    break;
                }

                case PresentationEventType.CardPlayed:
                {
                    if (state == null && !string.Equals(evt.PlayerId, _localPlayerId, StringComparison.Ordinal))
                    {
                        OpponentCardFan fan = FindOpponentFan(evt.PlayerId);
                        if (fan != null)
                        {
                            fan.AdjustCardCount(-1);
                        }
                    }
                    break;
                }

                case PresentationEventType.CardSpotlightOpened:
                case PresentationEventType.SanggaWindowOpened:
                {
                    if (spotlightOverlay == null)
                    {
                        break;
                    }

                    if (state != null)
                    {
                        spotlightOverlay.SyncFromGameState(state, _localPlayerId, _isHostOrGm);
                    }
                    else if (evt.Type == PresentationEventType.CardSpotlightOpened && int.TryParse(evt.CardId, out int kapId))
                    {
                        KapalaranCard kap = CardsDatabase.GetKapalaranById(kapId);
                        if (kap != null)
                        {
                            spotlightOverlay.ShowKapalaran(kap, 0, evt.Message, true);
                        }
                    }
                    break;
                }

                case PresentationEventType.CardSpotlightClosed:
                case PresentationEventType.SanggaCancelledThreat:
                {
                    if (spotlightOverlay != null)
                    {
                        spotlightOverlay.Hide(instant);
                    }
                    break;
                }
            }
        }

        private IEnumerator AnimateBezierCardFlight(Vector3 startWorldPos, Vector3 endWorldPos, float duration, bool flipHalfway, Color cardColor)
        {
            if (animationLayer == null || duration <= 0f)
            {
                yield break;
            }

            RectTransform proxy = CreateProxyCard(cardColor);
            proxy.position = startWorldPos;

            Vector3 mid = (startWorldPos + endWorldPos) * 0.5f + Vector3.up * bezierArcHeight;
            Vector3 c1 = Vector3.Lerp(startWorldPos, mid, 0.65f);
            Vector3 c2 = Vector3.Lerp(mid, endWorldPos, 0.35f);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = t * t * (3f - 2f * t);

                proxy.position = EvaluateCubicBezier(startWorldPos, c1, c2, endWorldPos, eased);

                float scale = 1f + Mathf.Sin(eased * Mathf.PI) * 0.22f;
                proxy.localScale = new Vector3(scale, scale, 1f);

                if (flipHalfway)
                {
                    float yAngle = Mathf.Lerp(0f, 180f, eased);
                    proxy.localEulerAngles = new Vector3(0f, yAngle, 0f);
                }

                yield return null;
            }

            Destroy(proxy.gameObject);
        }

        private RectTransform CreateProxyCard(Color backColor)
        {
            var go = new GameObject("FlyingProxyCard", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(animationLayer, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(80f, 112f);

            Image img = go.GetComponent<Image>();
            img.color = backColor;
            img.raycastTarget = false;

            var rimGo = new GameObject("Rim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(go.transform, false);
            RectTransform rimRt = rimGo.GetComponent<RectTransform>();
            rimRt.anchorMin = Vector2.zero;
            rimRt.anchorMax = Vector2.one;
            rimRt.offsetMin = new Vector2(4f, 4f);
            rimRt.offsetMax = new Vector2(-4f, -4f);
            Image rimImg = rimGo.GetComponent<Image>();
            rimImg.raycastTarget = false;
            rimImg.color = theme != null ? AthanasiaThemeSO.WithAlpha(theme.AntiqueGold, 0.65f) : new Color(0.83f, 0.66f, 0.26f, 0.65f);

            return rt;
        }

        private void SetDeckCount(TabletopDeckKind kind, int count)
        {
            DeckPileView pile = FindDeckPile(kind);
            if (pile != null)
            {
                pile.SetCount(count);
            }
        }

        private DeckPileView FindDeckPile(TabletopDeckKind kind)
        {
            for (int i = 0; i < deckPiles.Count; i++)
            {
                if (deckPiles[i] != null && deckPiles[i].DeckKind == kind)
                {
                    return deckPiles[i];
                }
            }
            return null;
        }

        private OpponentCardFan FindOpponentFan(string playerId)
        {
            if (string.IsNullOrEmpty(playerId))
            {
                return null;
            }
            for (int i = 0; i < opponentFans.Count; i++)
            {
                if (opponentFans[i] != null && string.Equals(opponentFans[i].PlayerId, playerId, StringComparison.Ordinal))
                {
                    return opponentFans[i];
                }
            }
            return null;
        }

        private Vector3 GetLocalHandWorldPos()
        {
            return handArcLayout != null ? handArcLayout.transform.position : GetCenterWorldPos() + Vector3.down * 200f;
        }

        private Vector3 GetOpponentWorldPos(string playerId)
        {
            OpponentCardFan fan = FindOpponentFan(playerId);
            return fan != null ? fan.GetFanWorldOrScreenPos() : GetCenterWorldPos() + Vector3.up * 200f;
        }

        private Vector3 GetCenterWorldPos()
        {
            if (spotlightOverlay != null)
            {
                return spotlightOverlay.GetStageWorldPosition();
            }
            return animationLayer != null ? animationLayer.position : transform.position;
        }

        private Color GetDeckColor(TabletopDeckKind kind)
        {
            if (theme == null)
            {
                return new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            }
            switch (kind)
            {
                case TabletopDeckKind.Kapalaran: return theme.TileKapalaran;
                case TabletopDeckKind.Pahiwatig: return theme.Alonawon;
                case TabletopDeckKind.Pagsubok: return theme.TilePagsubok;
                case TabletopDeckKind.HulingHamon: return theme.Aetherya;
                default: return theme.ParchmentDark;
            }
        }

        private static TabletopDeckKind ParseDeckKind(string category)
        {
            if (string.IsNullOrWhiteSpace(category))
            {
                return TabletopDeckKind.Biyaya;
            }

            switch (category.Trim().ToLowerInvariant())
            {
                case "kapalaran": return TabletopDeckKind.Kapalaran;
                case "pahiwatig": return TabletopDeckKind.Pahiwatig;
                case "pagsubok": return TabletopDeckKind.Pagsubok;
                case "huling_hamon":
                case "hulinghamon": return TabletopDeckKind.HulingHamon;
                case "biyaya":
                default: return TabletopDeckKind.Biyaya;
            }
        }

        private static Vector3 EvaluateCubicBezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            return (uu * u) * p0 + (3f * uu * t) * p1 + (3f * u * tt) * p2 + (tt * t) * p3;
        }
    }
}
