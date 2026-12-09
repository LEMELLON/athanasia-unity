using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Athanasia.Cards;
using Athanasia.Core.Data;
using Athanasia.Core.Engine;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.Networking;
using Athanasia.Theme;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Athanasia.Tests.PlayMode
{
    [TestFixture]
    public class CardTabletopPlayModeTests
    {
        private GameObject _canvasGo;
        private GameObject _eventSystemGo;
        private AthanasiaThemeSO _theme;
        private CardCatalogSO _catalog;
        private LocalRoomTransport _transport;
        private HandArcLayout _handArcLayout;
        private CardTargetArrow _targetArrow;
        private CardSpotlightOverlay _spotlightOverlay;
        private CardAnimationDirector _director;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
            _theme.ApplyCanonicalPalette();

            _catalog = ScriptableObject.CreateInstance<CardCatalogSO>();
            _catalog.BuildFromDatabase(_theme);

            _eventSystemGo = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

            _canvasGo = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var handGo = new GameObject("HandArcLayout", typeof(RectTransform), typeof(HandArcLayout));
            handGo.transform.SetParent(_canvasGo.transform, false);
            _handArcLayout = handGo.GetComponent<HandArcLayout>();

            var arrowGo = new GameObject("CardTargetArrow", typeof(RectTransform), typeof(CardTargetArrow));
            arrowGo.transform.SetParent(_canvasGo.transform, false);
            _targetArrow = arrowGo.GetComponent<CardTargetArrow>();

            var spotlightGo = new GameObject("CardSpotlightOverlay", typeof(RectTransform), typeof(CardSpotlightOverlay));
            spotlightGo.transform.SetParent(_canvasGo.transform, false);
            _spotlightOverlay = spotlightGo.GetComponent<CardSpotlightOverlay>();
            _spotlightOverlay.EnsureBuilt(_theme);

            _handArcLayout.Configure(_theme, _catalog, _targetArrow);

            var directorGo = new GameObject("CardAnimationDirector", typeof(RectTransform), typeof(CardAnimationDirector));
            directorGo.transform.SetParent(_canvasGo.transform, false);
            _director = directorGo.GetComponent<CardAnimationDirector>();
            _director.InstantMode = true;

            _transport = new LocalRoomTransport
            {
                BotActionDelaySeconds = 0.01f,
                AutoRunBots = true
            };

            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _transport?.Dispose();
            if (_canvasGo != null) Object.Destroy(_canvasGo);
            if (_eventSystemGo != null) Object.Destroy(_eventSystemGo);
            if (_catalog != null) Object.Destroy(_catalog);
            if (_theme != null) Object.Destroy(_theme);
            yield return null;
        }

        private void SyncTabletopFromState(GameState state, string localPlayerId, IReadOnlyList<GamePresentationEvent> events = null)
        {
            _director.SetLocalContext(localPlayerId, isHostOrGm: true);
            if (events != null && events.Count > 0)
            {
                _director.EnqueueEvents(events, state);
            }
            else
            {
                _director.SyncBoardCounts(state);
            }

            if (state != null && state.Players != null && state.Players.TryGetValue(localPlayerId, out PlayerState localPlayer))
            {
                bool canPlay = state.ActivePlayerId == localPlayerId
                    && state.Phase != GamePhase.GAME_OVER
                    && state.Phase != GamePhase.PAUSED;
                bool sanggaActive = state.SanggaWindow != null;
                bool isSanggaTarget = sanggaActive && state.SanggaWindow.TargetPlayerId == localPlayerId;
                _handArcLayout.SyncHand(localPlayer.BiyayaHand, canPlay, sanggaActive, isSanggaTarget, instant: true);
            }

            if (state != null)
            {
                _spotlightOverlay.SyncFromGameState(state, localPlayerId, isHostOrGm: true);
            }
        }

        [UnityTest]
        public IEnumerator CardTabletop_FivePlayerMatch_SimulatesBiyayaPlaysAndCompletesBotMatchToGameOver()
        {
            var errors = new List<string>();
            _transport.OnError += err => errors.Add(err);

            IReadOnlyList<GamePresentationEvent> lastEvents = null;
            _transport.OnPresentationEvents += evts => lastEvents = evts;

            var hostUser = new UserProfile
            {
                Id = "local_host",
                Name = "Datu Ligaya",
                Avatar = "datu",
                Color = "#10b981"
            };

            var createTask = _transport.CreateRoom(
                hostUser,
                "PlayMode Tabletop Test",
                CanonicalMapFactory.CreateCanonicalJourneyMap(),
                "canonical",
                "player",
                CardsDatabase.CreateDefaultHostOptions());

            while (!createTask.IsCompleted)
            {
                yield return null;
            }
            Assert.IsFalse(createTask.IsFaulted, createTask.Exception?.ToString());

            // Add 4 bots -> 5 players total
            for (int i = 0; i < 4; i++)
            {
                _transport.AddBot();
            }
            Assert.AreEqual(5, _transport.CurrentRoom.Players.Count);

            _transport.StartMatch();
            yield return null;

            GameState state = _transport.CurrentRoom.GameState;
            Assert.IsNotNull(state);
            Assert.AreEqual("playing", state.Status);
            Assert.AreEqual(5, state.Players.Count);

            PlayerState localPlayer = state.Players[hostUser.Id];
            SyncTabletopFromState(state, hostUser.Id, lastEvents);
            Assert.AreEqual(localPlayer.BiyayaHand.Count, _handArcLayout.ActiveCards.Count);

            // Simulate Biyaya card plays on a deterministic board state for localPlayer
            // 1. DAGDAG_HAKBANG
            state.ActivePlayerId = hostUser.Id;
            state.Phase = GamePhase.CARD_WINDOW;
            state.HostOptions.CardsPerTurnLimit = 5;
            state.Players[hostUser.Id].CardsPlayedThisTurn = 0;
            state.Players[hostUser.Id].Position = 0;
            state.Players[hostUser.Id].BiyayaHand = new List<BiyayaCardId>
            {
                BiyayaCardId.DAGDAG_HAKBANG,
                BiyayaCardId.BALIKTAD,
                BiyayaCardId.PALIT_ANYO
            };
            SyncTabletopFromState(state, hostUser.Id);
            Assert.AreEqual(3, _handArcLayout.ActiveCards.Count);

            GameReduceResult dagdagRes = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.DAGDAG_HAKBANG
            });
            Assert.IsTrue(string.IsNullOrEmpty(dagdagRes.Error));
            state = dagdagRes.State;
            Assert.AreEqual(2, state.Players[hostUser.Id].Position);
            SyncTabletopFromState(state, hostUser.Id, dagdagRes.Events);
            Assert.AreEqual(state.Players[hostUser.Id].BiyayaHand.Count, _handArcLayout.ActiveCards.Count);

            // 2. BALIKTAD
            state.Phase = GamePhase.CARD_WINDOW;
            GameReduceResult baliktadRes = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.BALIKTAD
            });
            Assert.IsTrue(string.IsNullOrEmpty(baliktadRes.Error));
            state = baliktadRes.State;
            Assert.AreEqual(-1, state.TurnDirection);
            SyncTabletopFromState(state, hostUser.Id, baliktadRes.Events);
            Assert.AreEqual(state.Players[hostUser.Id].BiyayaHand.Count, _handArcLayout.ActiveCards.Count);

            // 3. PALIT_ANYO (swap with same-realm opponent)
            string opponentId = state.TurnOrder.First(id => id != hostUser.Id);
            state.Players[hostUser.Id].Position = 1;
            state.Players[opponentId].Position = 3;
            GameReduceResult palitRes = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.PALIT_ANYO,
                TargetPlayerId = opponentId
            });
            Assert.IsTrue(string.IsNullOrEmpty(palitRes.Error));
            state = palitRes.State;
            Assert.AreEqual(3, state.Players[hostUser.Id].Position);
            Assert.AreEqual(1, state.Players[opponentId].Position);
            SyncTabletopFromState(state, hostUser.Id, palitRes.Events);
            Assert.AreEqual(state.Players[hostUser.Id].BiyayaHand.Count, _handArcLayout.ActiveCards.Count);

            // 4. SANGGA inside SanggaWindow
            state.Players[hostUser.Id].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.SANGGA };
            state.Players[hostUser.Id].SkipCounter = 0;
            state.SanggaWindow = new SanggaWindowState
            {
                Id = "pm_sangga_test",
                TargetPlayerId = hostUser.Id,
                AttackerPlayerId = opponentId,
                ThreatType = ThreatType.haunt,
                SourceDescription = "Anino Haunt",
                TimeoutMs = 15000
            };
            SyncTabletopFromState(state, hostUser.Id);
            Assert.AreEqual(1, _handArcLayout.ActiveCards.Count);
            Assert.IsTrue(_spotlightOverlay.IsVisible);
            Assert.AreEqual(SpotlightMode.SanggaWindow, _spotlightOverlay.CurrentMode);

            GameReduceResult sanggaRes = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.PLAY_SANGGA,
                PlayerId = hostUser.Id
            });
            Assert.IsTrue(string.IsNullOrEmpty(sanggaRes.Error));
            state = sanggaRes.State;
            Assert.IsNull(state.SanggaWindow);
            Assert.AreEqual(0, state.Players[hostUser.Id].SkipCounter);
            SyncTabletopFromState(state, hostUser.Id, sanggaRes.Events);
            Assert.AreEqual(0, _handArcLayout.ActiveCards.Count);

            // 5. Run a full PlayMode bot match to GAME_OVER via LocalRoomTransport
            _transport.DispatchCommand(new GameCommand
            {
                Type = GameCommandType.SET_PLAYER_AS_BOT,
                PlayerId = hostUser.Id
            });

            int safetyTicks = 0;
            while (_transport.CurrentRoom.GameState.Phase != GamePhase.GAME_OVER && safetyTicks < 6000)
            {
                _transport.Tick(0.05f);
                safetyTicks++;
                if (safetyTicks % 250 == 0)
                {
                    SyncTabletopFromState(_transport.CurrentRoom.GameState, hostUser.Id, lastEvents);
                    yield return null;
                }
            }

            GameState finalState = _transport.CurrentRoom.GameState;
            Assert.AreEqual(GamePhase.GAME_OVER, finalState.Phase, $"Match did not finish within {safetyTicks} ticks.");
            Assert.AreEqual("ended", finalState.Status);
            Assert.IsNotNull(finalState.Winner);
            Assert.AreEqual(0, errors.Count, "Transport reported errors: " + string.Join("; ", errors));
        }
    }
}
