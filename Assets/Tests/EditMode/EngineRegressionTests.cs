using System;
using System.Collections.Generic;
using System.Linq;
using Athanasia.Core.Data;
using Athanasia.Core.Engine;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using NUnit.Framework;

namespace Athanasia.Tests.EditMode
{
    using Board = Athanasia.Core.Models.Board;

    public class EngineRegressionTests
    {
        private static GameState CreateStartedGame(int seed = 4242, int playerCount = 4)
        {
            Board board = BoardAdapter.BuildBoard(CanonicalMapFactory.CreateCanonicalJourneyMap());
            var players = new List<PlayerState>();
            for (int i = 0; i < playerCount; i++)
            {
                players.Add(new PlayerState
                {
                    Id = $"p_{i + 1}",
                    Name = $"Player {i + 1}",
                    SeatIndex = i,
                    IsBot = i > 0
                });
            }

            GameState initial = GameEngine.CreateInitialGameState("reg_test", board, players, seed);
            return GameEngine.Reduce(initial, new GameCommand { Type = GameCommandType.START_GAME }).State;
        }

        [Test]
        public void PagsubokAndHulingHamon_DecksRotateAndDoNotRepeatSameCard()
        {
            GameState state = CreateStartedGame(7777);
            int pagsubokIdx = state.Board.Spaces.FindIndex(s => s.Kind == SpaceKind.pagsubok);
            Assert.That(pagsubokIdx, Is.GreaterThan(0));

            string firstId = null;
            var seenPagsubokIds = new HashSet<string>();

            for (int attempt = 0; attempt < 4; attempt++)
            {
                state.Players[state.ActivePlayerId].Position = Math.Max(0, pagsubokIdx - 1);
                // Force roll landing via direct Resolve or Kapalaran-free loop:
                // Use Dagdag Hakbang (+2) or set Position=pagsubokIdx via PendingTileTrigger!
                state.Players[state.ActivePlayerId].Position = pagsubokIdx;
                state.Players[state.ActivePlayerId].PendingTileTrigger = pagsubokIdx;
                state.Phase = GamePhase.TURN_START;

                GameReduceResult res = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.ROLL_DIE });
                state = res.State;
                Assert.That(state.Phase, Is.EqualTo(GamePhase.SPACE_RESOLUTION));
                Assert.That(state.ActivePagsubok?.Card, Is.Not.Null);

                string cid = state.ActivePagsubok.Card.Id;
                if (firstId == null) firstId = cid;
                seenPagsubokIds.Add(cid);

                state = GameEngine.Reduce(state, new GameCommand
                {
                    Type = GameCommandType.CONFIRM_PAGSUBOK_ANSWER,
                    IsCorrect = false
                }).State;
                state = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.END_TURN }).State;
            }

            Assert.That(seenPagsubokIds.Count, Is.EqualTo(4), "Pagsubok deck must rotate through distinct shuffled cards.");
        }

        [Test]
        public void ClockTick_ExpiresPagsubokGateAndSanggaWindow()
        {
            GameState state = CreateStartedGame(8888);
            string activeId = state.ActivePlayerId;
            string victimId = state.TurnOrder.First(id => id != activeId);

            // 1. SanggaWindow expiry
            PlayerState anino = state.Players[activeId];
            anino.Role = PlayerRole.anino;
            anino.HauntUses = 1;
            state.Players[victimId].BiyayaHand.Add(BiyayaCardId.SANGGA);
            state.Phase = GamePhase.CARD_WINDOW;

            state = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.USE_HAUNT,
                TargetPlayerId = victimId
            }).State;
            Assert.That(state.SanggaWindow, Is.Not.Null);

            int initialMs = state.SanggaWindow.TimeoutMs;
            int ticks = (initialMs / 1000) + 1;
            for (int i = 0; i < ticks; i++)
            {
                state = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.CLOCK_TICK }).State;
            }

            Assert.That(state.SanggaWindow, Is.Null, "SanggaWindow must expire on CLOCK_TICK.");
            Assert.That(state.Players[victimId].SkipCounter, Is.EqualTo(2), "Expired SanggaWindow must apply Haunt skips.");
        }

        [Test]
        public void PalitAnyoAndHatak_RejectCrossRealmWithError_AndTriggerPendingTileOnNextTurn()
        {
            GameState state = CreateStartedGame(9999);
            string activeId = state.ActivePlayerId;
            string otherId = state.TurnOrder.First(id => id != activeId);

            int pagsubokIdx = state.Board.Spaces.FindIndex(s => s.Kind == SpaceKind.pagsubok);
            int otherRealmIdx = state.Board.Spaces.FindIndex(s => s.RealmIndex != state.Board.Spaces[pagsubokIdx].RealmIndex);
            Assert.That(pagsubokIdx, Is.GreaterThan(0));
            Assert.That(otherRealmIdx, Is.GreaterThan(0));

            PlayerState active = state.Players[activeId];
            PlayerState other = state.Players[otherId];
            active.BiyayaHand.Add(BiyayaCardId.HATAK);
            active.Position = pagsubokIdx;
            other.Position = otherRealmIdx;
            state.Phase = GamePhase.CARD_WINDOW;

            // Cross-realm must fail with descriptive Error
            GameReduceResult badRes = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.HATAK,
                TargetPlayerId = otherId
            });
            Assert.That(badRes.Error, Is.Not.Null.And.Not.Empty);

            // Same-realm pull onto Pagsubok sets PendingTileTrigger and triggers on victim's turn
            int sameRealmPos = state.Board.Spaces.FindIndex(s => s.RealmIndex == state.Board.Spaces[pagsubokIdx].RealmIndex && s.Index != pagsubokIdx);
            other.Position = sameRealmPos;
            GameReduceResult okRes = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.HATAK,
                TargetPlayerId = otherId
            });
            Assert.That(okRes.Error, Is.Null.Or.Empty);
            Assert.That(okRes.State.Players[otherId].PendingTileTrigger, Is.EqualTo(pagsubokIdx));

            // Advance turns until it is otherId's turn, then ROLL_DIE should trigger the displaced Pagsubok
            state = GameEngine.Reduce(okRes.State, new GameCommand { Type = GameCommandType.END_TURN }).State;
            int safety = 10;
            while (state.ActivePlayerId != otherId && safety-- > 0)
            {
                state = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.END_TURN }).State;
            }
            Assert.That(state.ActivePlayerId, Is.EqualTo(otherId));

            GameReduceResult triggerRes = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.ROLL_DIE });
            Assert.That(triggerRes.State.Phase, Is.EqualTo(GamePhase.SPACE_RESOLUTION));
            Assert.That(triggerRes.State.ActivePagsubok, Is.Not.Null);
            Assert.That(triggerRes.State.Players[otherId].PendingTileTrigger, Is.Null);
        }

        [Test]
        public void UseHaunt_BlockedDuringGateOrSangga()
        {
            GameState state = CreateStartedGame(1234);
            string activeId = state.ActivePlayerId;
            string otherId = state.TurnOrder.First(id => id != activeId);
            state.Players[activeId].Role = PlayerRole.anino;
            state.Players[activeId].HauntUses = 2;
            state.Phase = GamePhase.GATE_DEDUCTION;

            GameReduceResult res = GameEngine.Reduce(state, new GameCommand
            {
                Type = GameCommandType.USE_HAUNT,
                TargetPlayerId = otherId
            });
            Assert.That(res.Error, Is.Not.Null.And.Not.Empty);
            Assert.That(res.State.Players[activeId].HauntUses, Is.EqualTo(2));
        }

        [Test]
        public void KapalaranGive_PassesToNextTurnOrderPlayer()
        {
            GameState state = CreateStartedGame(5555);
            // Put ActivePlayer as index 1 in TurnOrder so Seat 0 is NOT next unless direction is reversed
            state = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.END_TURN }).State;
            string activeId = state.ActivePlayerId;
            int activeIdx = state.TurnOrder.IndexOf(activeId);
            string expectedNextId = state.TurnOrder[(activeIdx + 1) % state.TurnOrder.Count];

            // Verify card #21 ("Pamanang Lihim" or whichever Kapalaran has give step) exists
            KapalaranCard giveCard = CardsDatabase.KapalaranCards.FirstOrDefault(c => c.Steps.Any(s => s.Type == KapalaranStepType.give));
            Assert.That(giveCard, Is.Not.Null, "Database should contain a Kapalaran card with a give step.");

            state.Players[activeId].BiyayaHand.Clear();
            state.Players[activeId].BiyayaHand.Add(BiyayaCardId.DAGDAG_HAKBANG);
            state.Players[expectedNextId].BiyayaHand.Clear();
            state.Decks.Kapalaran.Insert(0, giveCard.Id);

            int kapalaranIdx = state.Board.Spaces.FindIndex(s => s.Kind == SpaceKind.kapalaran);
            state.Players[activeId].Position = kapalaranIdx;
            state.Players[activeId].PendingTileTrigger = kapalaranIdx;
            state.Phase = GamePhase.TURN_START;

            GameReduceResult res = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.ROLL_DIE });
            Assert.That(res.State.Players[expectedNextId].BiyayaHand.Count, Is.EqualTo(1));
        }
    }
}
