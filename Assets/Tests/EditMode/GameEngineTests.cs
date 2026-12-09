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

    [TestFixture]
    public class GameEngineTests
    {
        private Board _board;

        [SetUp]
        public void SetUp()
        {
            MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();
            _board = BoardAdapter.BuildBoard(map);
        }

        private static GameState StartDeterministicGame(Board board, int seed = 42)
        {
            GameState initial = GameEngine.CreateInitialGameState("test_match", board, null, seed);
            return GameEngine.Reduce(initial, new GameCommand { Type = GameCommandType.START_GAME }).State;
        }

        [Test]
        public void InitialState_Has7DistinctPlayerColorsIncludingDiwaCyan()
        {
            GameState state = GameEngine.CreateInitialGameState("test_colors", _board, null, 100);

            Assert.AreEqual("lobby", state.Status);
            Assert.AreEqual(7, state.Players.Count);
            Assert.AreEqual(7, state.SeatOrder.Count);

            var colorSet = new HashSet<string>(state.Players.Values.Select(p => p.Color));
            Assert.AreEqual(7, colorSet.Count, "All 7 players must have distinct colors");
            Assert.IsTrue(colorSet.Contains("#06b6d4"), "Must contain the 7th Diwa Cyan color");
        }

        [Test]
        public void StartingMatchAndRolling_StartsClockAndDecrementsOnTick()
        {
            GameState started = StartDeterministicGame(_board);
            Assert.AreEqual("playing", started.Status);
            Assert.AreEqual(GamePhase.TURN_START, started.Phase);
            Assert.IsFalse(started.Clock.IsRunning);

            GameState rolled = GameEngine.Reduce(started, new GameCommand { Type = GameCommandType.ROLL_DIE }).State;
            Assert.IsTrue(rolled.Clock.IsRunning);

            int prevRemaining = rolled.Clock.RemainingSeconds;
            GameState ticked = GameEngine.Reduce(rolled, new GameCommand { Type = GameCommandType.CLOCK_TICK }).State;
            Assert.AreEqual(prevRemaining - 1, ticked.Clock.RemainingSeconds);
        }

        [Test]
        public void MovementClamping_StopsBeforeLockedGateAndClampsBackwardAtStart()
        {
            BoardSpace firstGate = _board.GuardianGateSpaces[0];
            int gatePos = firstGate.Index;

            var gatesLocked = new Dictionary<string, bool> { { firstGate.GateId, false } };
            MoveResolution blockedMove = GameEngine.ResolveMove(_board, gatesLocked, gatePos - 2, 4, 1);
            Assert.AreEqual(firstGate.GateId, blockedMove.StoppedAtGateId);
            Assert.AreEqual(gatePos - 1, blockedMove.ToPosition);

            var gatesUnlocked = new Dictionary<string, bool> { { firstGate.GateId, true } };
            MoveResolution openMove = GameEngine.ResolveMove(_board, gatesUnlocked, gatePos - 2, 4, 1);
            Assert.IsNull(openMove.StoppedAtGateId);
            Assert.GreaterOrEqual(openMove.ToPosition, gatePos);

            MoveResolution backwardClamped = GameEngine.ResolveMove(_board, gatesLocked, 1, -5, -1);
            Assert.AreEqual(0, backwardClamped.ToPosition);
        }

        [Test]
        public void PagsubokTimeout_MarksTimedOutWithoutAutoSkippingTurn()
        {
            GameState started = StartDeterministicGame(_board);
            started.Phase = GamePhase.SPACE_RESOLUTION;
            started.ActivePagsubok = new ActivePagsubok
            {
                Card = new PagsubokCard
                {
                    Id = "p_test",
                    Prompt = "Sayaw ng Bathala",
                    SampleAnswer = "Ipakita ang kilos",
                    TimeLimitSec = 30,
                    IsTestContentPlaceholder = true
                },
                RemainingSec = 1,
                HasTimedOut = false
            };

            GameState timedOut = GameEngine.Reduce(started, new GameCommand { Type = GameCommandType.CLOCK_TICK }).State;
            Assert.AreEqual(GamePhase.SPACE_RESOLUTION, timedOut.Phase);
            Assert.AreEqual(0, timedOut.ActivePagsubok.RemainingSec);
            Assert.IsTrue(timedOut.ActivePagsubok.HasTimedOut == true);
            Assert.AreEqual(started.ActivePlayerId, timedOut.ActivePlayerId);
        }

        [Test]
        public void AcknowledgeGateTimeout_CleansUpAttemptAndTransitionsToCardWindow()
        {
            GameState started = StartDeterministicGame(_board);
            started.Phase = GamePhase.GATE_DEDUCTION;
            started.ActiveGateAttempt = new ActiveGateAttempt
            {
                GateId = _board.GuardianGateSpaces[0].GateId,
                GateOrder = 1,
                NominatedPlayerId = null,
                RemainingSec = 0,
                HasTimedOut = true,
                PahiwatigCard = new PahiwatigCard
                {
                    Id = 1,
                    PrintedQuestion = "Saan ang lagusan?",
                    Dots = 1,
                    KeyStatus = "in_progress",
                    RuleTag = "[DECIDED]"
                }
            };

            GameState acknowledged = GameEngine.Reduce(started, new GameCommand
            {
                Type = GameCommandType.ACKNOWLEDGE_GATE_TIMEOUT
            }).State;

            Assert.AreEqual(GamePhase.CARD_WINDOW, acknowledged.Phase);
            Assert.IsNull(acknowledged.ActiveGateAttempt);
        }

        [Test]
        public void SanggaReaction_CancelsAninoHauntAndNegativeKapalaran()
        {
            // 1. Sangga deflects Anino Haunt
            GameState s = StartDeterministicGame(_board, 77);
            string aninoId = s.Players.Values.First(p => p.Role == PlayerRole.anino).Id;
            string targetId = s.Players.Keys.First(id => id != aninoId);

            s.ActivePlayerId = aninoId;
            s.Players[aninoId].HauntUses = 1;
            s.Players[targetId].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.SANGGA };
            s.Players[targetId].SkipCounter = 0;

            GameState afterHaunt = GameEngine.Reduce(s, new GameCommand
            {
                Type = GameCommandType.USE_HAUNT,
                TargetPlayerId = targetId
            }).State;
            Assert.IsNotNull(afterHaunt.SanggaWindow);
            Assert.AreEqual(ThreatType.haunt, afterHaunt.SanggaWindow.ThreatType);

            GameState afterSangga = GameEngine.Reduce(afterHaunt, new GameCommand
            {
                Type = GameCommandType.PLAY_SANGGA,
                PlayerId = targetId
            }).State;
            Assert.IsNull(afterSangga.SanggaWindow);
            Assert.AreEqual(0, afterSangga.Players[targetId].SkipCounter);
            Assert.IsFalse(afterSangga.Players[targetId].BiyayaHand.Contains(BiyayaCardId.SANGGA));

            // 2. Sangga cancels negative Kapalaran step
            GameState negState = StartDeterministicGame(_board, 88);
            string activeId = negState.ActivePlayerId;
            negState.Players[activeId].Position = 5;
            negState.Players[activeId].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.SANGGA };
            negState.Phase = GamePhase.CARD_RESOLUTION;
            var negCard = CardsDatabase.KapalaranCards.First(c =>
                c.Steps.Any(st => st.Type == KapalaranStepType.move && st.Delta < 0));
            int negStepIndex = negCard.Steps.FindIndex(st => st.Type == KapalaranStepType.move && st.Delta < 0);
            negState.SanggaWindow = new SanggaWindowState
            {
                Id = "sangga_neg_test",
                TargetPlayerId = activeId,
                ThreatType = ThreatType.negative_card,
                SourceDescription = "Negative Kapalaran (-2 steps)",
                PendingKapalaranCardId = negCard.Id,
                PendingStepIndex = negStepIndex,
                TimeoutMs = 15000
            };

            GameState blockedKapalaran = GameEngine.Reduce(negState, new GameCommand
            {
                Type = GameCommandType.PLAY_SANGGA,
                PlayerId = activeId
            }).State;
            Assert.IsNull(blockedKapalaran.SanggaWindow);
            Assert.AreEqual(5, blockedKapalaran.Players[activeId].Position);
            Assert.IsFalse(blockedKapalaran.Players[activeId].BiyayaHand.Contains(BiyayaCardId.SANGGA));
        }

        [Test]
        public void Baliktad_ReversesTurnDirectionAndDoubleBaliktadRestoresIt()
        {
            GameState s = StartDeterministicGame(_board);
            string pid = s.ActivePlayerId;
            s.Phase = GamePhase.CARD_WINDOW;
            s.TurnDirection = 1;
            s.HostOptions.CardsPerTurnLimit = 2;
            s.Players[pid].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.BALIKTAD, BiyayaCardId.BALIKTAD };

            GameState reversed = GameEngine.Reduce(s, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.BALIKTAD
            }).State;
            Assert.AreEqual(-1, reversed.TurnDirection);

            GameState restored = GameEngine.Reduce(reversed, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.BALIKTAD
            }).State;
            Assert.AreEqual(1, restored.TurnDirection);
        }

        [Test]
        public void Laktaw_StacksSkipCounterOnNextPlayer()
        {
            GameState s = StartDeterministicGame(_board);
            string p1 = s.TurnOrder[0];
            string p2 = s.TurnOrder[1];

            s.ActivePlayerId = p1;
            s.CurrentTurnOrderIndex = 0;
            s.TurnDirection = 1;
            s.Phase = GamePhase.CARD_WINDOW;
            s.Players[p1].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.LAKTAW };
            s.Players[p2].SkipCounter = 1;

            GameState next = GameEngine.Reduce(s, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.LAKTAW
            }).State;
            Assert.AreEqual(2, next.Players[p2].SkipCounter);
        }

        [Test]
        public void PalitAnyoAndHatak_EnforceSameRealmAndSetPendingTileTrigger()
        {
            // Different realms rejected
            GameState diffRealm = StartDeterministicGame(_board);
            string p1 = diffRealm.TurnOrder[0];
            string p2 = diffRealm.TurnOrder[1];
            diffRealm.ActivePlayerId = p1;
            diffRealm.CurrentTurnOrderIndex = 0;
            diffRealm.Phase = GamePhase.CARD_WINDOW;
            diffRealm.Players[p1].Position = 1;
            diffRealm.Players[p1].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.HATAK };
            diffRealm.Players[p2].Position = _board.GuardianGateSpaces[1].Index + 1;

            int p2OrigPos = diffRealm.Players[p2].Position;
            GameState rejected = GameEngine.Reduce(diffRealm, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.HATAK,
                TargetPlayerId = p2
            }).State;
            Assert.AreEqual(p2OrigPos, rejected.Players[p2].Position);
            Assert.IsTrue(rejected.Players[p1].BiyayaHand.Contains(BiyayaCardId.HATAK));

            // Same realm HATAK sets PendingTileTrigger on target
            GameState hatakState = StartDeterministicGame(_board);
            p1 = hatakState.TurnOrder[0];
            p2 = hatakState.TurnOrder[1];
            hatakState.ActivePlayerId = p1;
            hatakState.CurrentTurnOrderIndex = 0;
            hatakState.Phase = GamePhase.CARD_WINDOW;
            hatakState.Players[p1].Position = 2;
            hatakState.Players[p1].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.HATAK };
            hatakState.Players[p2].Position = 1;

            GameState afterHatak = GameEngine.Reduce(hatakState, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.HATAK,
                TargetPlayerId = p2
            }).State;
            Assert.AreEqual(2, afterHatak.Players[p2].Position);
            Assert.AreEqual(2, afterHatak.Players[p2].PendingTileTrigger);

            // Same realm PALIT_ANYO swaps positions and sets PendingTileTrigger on target
            GameState palitState = StartDeterministicGame(_board);
            p1 = palitState.TurnOrder[0];
            p2 = palitState.TurnOrder[1];
            palitState.ActivePlayerId = p1;
            palitState.CurrentTurnOrderIndex = 0;
            palitState.Phase = GamePhase.CARD_WINDOW;
            palitState.Players[p1].Position = 1;
            palitState.Players[p1].BiyayaHand = new List<BiyayaCardId> { BiyayaCardId.PALIT_ANYO };
            palitState.Players[p2].Position = 3;

            GameState afterPalit = GameEngine.Reduce(palitState, new GameCommand
            {
                Type = GameCommandType.PLAY_BIYAYA,
                CardId = BiyayaCardId.PALIT_ANYO,
                TargetPlayerId = p2
            }).State;
            Assert.AreEqual(3, afterPalit.Players[p1].Position);
            Assert.AreEqual(1, afterPalit.Players[p2].Position);
            Assert.AreEqual(1, afterPalit.Players[p2].PendingTileTrigger);
        }

        [Test]
        public void Huli_CorrectWinsImmediately_WrongReturnsToStartAndSpendsHuli()
        {
            // Correct HULI
            GameState s = StartDeterministicGame(_board);
            string aninoId = s.Players.Values.First(p => p.Role == PlayerRole.anino).Id;
            List<string> nonAninos = s.Players.Keys.Where(id => id != aninoId).ToList();
            string accuserId = nonAninos[0];
            string innocentId = nonAninos[1];

            s.Phase = GamePhase.CARD_WINDOW;
            s.ActivePlayerId = accuserId;
            s.Players[accuserId].HasHuli = true;
            s.Players[accuserId].HuliUsed = false;

            GameState winState = GameEngine.Reduce(s, new GameCommand
            {
                Type = GameCommandType.USE_HULI,
                AccusedPlayerId = aninoId
            }).State;
            Assert.AreEqual("ended", winState.Status);
            Assert.AreEqual(accuserId, winState.Winner.PlayerId);
            Assert.AreEqual(WinnerReason.huli_accusation, winState.Winner.Reason);

            // Wrong HULI
            GameState s2 = StartDeterministicGame(_board);
            aninoId = s2.Players.Values.First(p => p.Role == PlayerRole.anino).Id;
            nonAninos = s2.Players.Keys.Where(id => id != aninoId).ToList();
            accuserId = nonAninos[0];
            innocentId = nonAninos[1];

            s2.Phase = GamePhase.CARD_WINDOW;
            s2.ActivePlayerId = accuserId;
            s2.Players[accuserId].Position = 8;
            s2.Players[accuserId].HasHuli = true;
            s2.Players[accuserId].HuliUsed = false;

            GameState penaltyState = GameEngine.Reduce(s2, new GameCommand
            {
                Type = GameCommandType.USE_HULI,
                AccusedPlayerId = innocentId
            }).State;
            Assert.AreNotEqual("ended", penaltyState.Status);
            Assert.AreEqual(0, penaltyState.Players[accuserId].Position);
            Assert.IsFalse(penaltyState.Players[accuserId].HasHuli);
            Assert.IsTrue(penaltyState.Players[accuserId].HuliUsed);
        }

        [Test]
        public void ClockTimeout_AwardsAninoVictory()
        {
            GameState s = StartDeterministicGame(_board);
            s.Clock.RemainingSeconds = 1;
            s.Clock.IsRunning = true;

            GameState ended = GameEngine.Reduce(s, new GameCommand { Type = GameCommandType.CLOCK_TICK }).State;
            Assert.AreEqual("ended", ended.Status);
            Assert.IsNotNull(ended.Winner);
            Assert.AreEqual(PlayerRole.anino, ended.Winner.Role);
            Assert.AreEqual(WinnerReason.anino_clock_timeout, ended.Winner.Reason);
        }
    }
}
