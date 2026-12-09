using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Athanasia.Core.Data;
using Athanasia.Core.Engine;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Athanasia.Core.Tests
{
    public class SmartAgentPlaytestTests
    {
        private enum AninoStrategy
        {
            PureSaboteur,
            Opportunist
        }

        private sealed class PlayerTelemetry
        {
            public double Suspicion;
            public int GateFails;
            public int TimesHaunted;
        }

        private sealed class BucketStats
        {
            public int Matches;
            public int Completed;
            public int Stuck;
            public int AninagWins;
            public int AninoWins;
            public int WinsByHulingHamon;
            public int WinsByHuli;
            public int WinsByClockTimeout;
            public int HuliAttempts;
            public int HuliHits;
            public int HuliMisses;
            public int GateAttempts;
            public int GateSuccesses;
            public int GateFails;
            public int HauntsUsed;
            public int SanggasPlayed;
            public int CrossRealmDeadCardsSkipped;
            public double TotalRounds;
            public double TotalSimulatedMinutes;
        }

        [Test]
        public void SmartAgentPlaytest_200Matches_ProducesTelemetryAndZeroStuck()
        {
            Board board = BoardAdapter.BuildBoard(CanonicalMapFactory.CreateCanonicalJourneyMap());
            var byPlayerCount = new Dictionary<int, BucketStats>();
            for (int p = 4; p <= 7; p++) byPlayerCount[p] = new BucketStats();

            var byStrategy = new Dictionary<string, BucketStats>
            {
                ["PureSaboteur"] = new BucketStats(),
                ["Opportunist"] = new BucketStats()
            };

            var overall = new BucketStats();
            var invariantErrors = new List<string>();

            // 200 matches: 50 per player count (25 PureSaboteur, 25 Opportunist)
            int matchIdx = 0;
            for (int playerCount = 4; playerCount <= 7; playerCount++)
            {
                for (int i = 0; i < 50; i++)
                {
                    AninoStrategy strat = (i % 2 == 0) ? AninoStrategy.PureSaboteur : AninoStrategy.Opportunist;
                    int seed = 10000 + matchIdx * 3571;
                    matchIdx++;

                    RunSmartMatch(
                        board,
                        playerCount,
                        seed,
                        strat,
                        byPlayerCount[playerCount],
                        byStrategy[strat.ToString()],
                        overall,
                        invariantErrors);
                }
            }

            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", ".."));
            string reportsDir = Path.Combine(repoRoot, "Reports");
            Directory.CreateDirectory(reportsDir);
            string outPath = Path.Combine(reportsDir, "smart_agent_playtest_summary.json");

            var report = new
            {
                Overall = FormatBucket(overall),
                ByPlayerCount = byPlayerCount.ToDictionary(k => $"{k.Key}p", v => FormatBucket(v.Value)),
                ByAninoStrategy = byStrategy.ToDictionary(k => k.Key, v => FormatBucket(v.Value)),
                InvariantErrors = invariantErrors
            };

            File.WriteAllText(outPath, JsonConvert.SerializeObject(report, Formatting.Indented));
            TestContext.Out.WriteLine(JsonConvert.SerializeObject(report, Formatting.Indented));

            Assert.That(invariantErrors, Is.Empty, "Smart agent playtest encountered invariant errors.");
            Assert.That(overall.Stuck, Is.EqualTo(0), "Zero matches may get stuck.");
            Assert.That(overall.Completed, Is.EqualTo(200));
        }

        private static object FormatBucket(BucketStats b)
        {
            int m = Math.Max(1, b.Matches);
            return new
            {
                b.Matches,
                b.Completed,
                b.Stuck,
                b.AninagWins,
                b.AninoWins,
                AninagWinRatePct = Math.Round(100.0 * b.AninagWins / m, 1),
                AninoWinRatePct = Math.Round(100.0 * b.AninoWins / m, 1),
                b.WinsByHulingHamon,
                b.WinsByHuli,
                b.WinsByClockTimeout,
                b.HuliAttempts,
                b.HuliHits,
                b.HuliMisses,
                HuliAccuracyPct = b.HuliAttempts > 0 ? Math.Round(100.0 * b.HuliHits / b.HuliAttempts, 1) : 0.0,
                b.GateAttempts,
                b.GateSuccesses,
                b.GateFails,
                b.HauntsUsed,
                b.SanggasPlayed,
                b.CrossRealmDeadCardsSkipped,
                AvgRounds = Math.Round(b.TotalRounds / m, 2),
                AvgSimulatedMinutes = Math.Round(b.TotalSimulatedMinutes / m, 2)
            };
        }

        private static void RunSmartMatch(
            Board board,
            int playerCount,
            int seed,
            AninoStrategy aninoStrategy,
            BucketStats countBucket,
            BucketStats stratBucket,
            BucketStats overall,
            List<string> invariantErrors)
        {
            var players = new List<PlayerState>(playerCount);
            for (int p = 0; p < playerCount; p++)
            {
                players.Add(new PlayerState
                {
                    Id = $"agent_{p + 1}",
                    Name = $"Agent {p + 1}",
                    SeatIndex = p,
                    IsBot = true
                });
            }

            GameState state = GameEngine.CreateInitialGameState($"smart_{seed}", board, players, seed);
            var rng = new DeterministicRng(unchecked(seed ^ 0x31415927));
            var telemetry = state.Players.Keys.ToDictionary(k => k, _ => new PlayerTelemetry());

            int lastHauntCount = 0;
            string prevActive = null;
            int simSecondsUsed = 0;

            countBucket.Matches++;
            stratBucket.Matches++;
            overall.Matches++;

            const int maxSteps = 5000;
            for (int step = 0; step < maxSteps; step++)
            {
                if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER)
                {
                    RecordWin(state, simSecondsUsed, countBucket, stratBucket, overall);
                    return;
                }

                // Simulated realistic human tabletop pacing:
                // - ~12s per turn roll/move/card play
                // - ~22s per Pagsubok
                // - ~35s per Gate Pahiwatig discussion
                // - ~40s per Huling Hamon
                int stepWallSec = 0;
                if (state.Phase == GamePhase.TURN_START && state.ActivePlayerId != prevActive)
                {
                    stepWallSec = 12;
                    prevActive = state.ActivePlayerId;
                }
                else if (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null)
                {
                    stepWallSec = 22;
                }
                else if (state.Phase == GamePhase.GATE_DEDUCTION && state.ActiveGateAttempt != null)
                {
                    stepWallSec = state.ActiveGateAttempt.AwaitingHostConfirmation == true ? 3 : 35;
                }
                else if (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null)
                {
                    stepWallSec = 40;
                }

                if (state.Clock != null && state.Clock.IsRunning && stepWallSec > 0)
                {
                    int ticks = Math.Min(stepWallSec, state.Clock.RemainingSeconds);
                    for (int t = 0; t < ticks; t++)
                    {
                        simSecondsUsed++;
                        state = GameEngine.Reduce(state, new GameCommand { Type = GameCommandType.CLOCK_TICK }).State;
                        if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER)
                        {
                            RecordWin(state, simSecondsUsed, countBucket, stratBucket, overall);
                            return;
                        }
                    }
                }

                GameCommand cmd = DecideSmartCommand(
                    state,
                    rng,
                    aninoStrategy,
                    telemetry,
                    countBucket,
                    stratBucket,
                    overall);

                if (cmd == null)
                {
                    invariantErrors.Add($"Seed {seed}: smart agent returned null command in phase {state.Phase}");
                    countBucket.Stuck++;
                    stratBucket.Stuck++;
                    overall.Stuck++;
                    return;
                }

                GameReduceResult res = GameEngine.Reduce(state, cmd);
                if (!string.IsNullOrEmpty(res.Error))
                {
                    invariantErrors.Add($"Seed {seed} step {step}: {cmd.Type} returned Error: {res.Error}");
                    countBucket.Stuck++;
                    stratBucket.Stuck++;
                    overall.Stuck++;
                    return;
                }

                UpdateTelemetryAfterCommand(state, cmd, res, telemetry, ref lastHauntCount, countBucket, stratBucket, overall);
                state = res.State;
            }

            invariantErrors.Add($"Seed {seed}: exceeded {maxSteps} steps in phase {state.Phase}");
            countBucket.Stuck++;
            stratBucket.Stuck++;
            overall.Stuck++;
        }

        private static GameCommand DecideSmartCommand(
            GameState state,
            DeterministicRng rng,
            AninoStrategy aninoStrategy,
            Dictionary<string, PlayerTelemetry> telemetry,
            BucketStats countBucket,
            BucketStats stratBucket,
            BucketStats overall)
        {
            if (state.SanggaWindow != null)
            {
                string tid = state.SanggaWindow.TargetPlayerId;
                if (!string.IsNullOrEmpty(tid) &&
                    state.Players.TryGetValue(tid, out PlayerState target) &&
                    target.BiyayaHand.Contains(BiyayaCardId.SANGGA))
                {
                    return new GameCommand { Type = GameCommandType.PLAY_SANGGA, PlayerId = tid };
                }
                return new GameCommand { Type = GameCommandType.DECLINE_SANGGA, PlayerId = tid };
            }

            if (state.Phase == GamePhase.LOBBY || state.Phase == GamePhase.SETUP)
            {
                return new GameCommand { Type = GameCommandType.START_GAME };
            }

            if (state.Phase == GamePhase.PAUSED || state.Status == "paused")
            {
                return new GameCommand { Type = GameCommandType.RESUME_GAME };
            }

            PlayerState active = state.Players[state.ActivePlayerId];
            bool isAnino = active.Role == PlayerRole.anino;

            switch (state.Phase)
            {
                case GamePhase.TURN_START:
                case GamePhase.ROLLING:
                    if (active.SkipCounter > 0)
                        return new GameCommand { Type = GameCommandType.SKIP_TURN_CONSUME };

                    if (IsStandingBeforeLockedGate(state, active))
                    {
                        // Opportunist Anino sometimes stalls by rolling/retrying; PureSaboteur still triggers gate then fails it
                        return new GameCommand { Type = GameCommandType.RETRY_GATE_AT_START };
                    }
                    return new GameCommand { Type = GameCommandType.ROLL_DIE };

                case GamePhase.SPACE_RESOLUTION:
                    // Aninag tries to answer (~72% accuracy); PureSaboteur Anino passes only ~40% or tries to look normal (~60%)
                    double pagAcc = isAnino && aninoStrategy == AninoStrategy.PureSaboteur ? 0.55 : 0.72;
                    return new GameCommand
                    {
                        Type = GameCommandType.CONFIRM_PAGSUBOK_ANSWER,
                        IsCorrect = rng.NextDouble() < pagAcc
                    };

                case GamePhase.GATE_DEDUCTION:
                {
                    ActiveGateAttempt att = state.ActiveGateAttempt;
                    if (att.HasTimedOut == true) return new GameCommand { Type = GameCommandType.ACKNOWLEDGE_GATE_TIMEOUT };
                    if (att.AwaitingHostConfirmation == true)
                    {
                        bool ok = att.PahiwatigCard?.AnswerKey != null &&
                                  !string.IsNullOrEmpty(att.NominatedPlayerId) &&
                                  state.Players[att.NominatedPlayerId].Sumpa == att.PahiwatigCard.AnswerKey.Value;
                        return new GameCommand { Type = GameCommandType.CONFIRM_HOST_GATE_ANSWER, IsCorrect = ok };
                    }

                    // PureSaboteur Anino deliberately fails the gate 70% of the time when they are the one at the gate!
                    double accuracy = (isAnino && aninoStrategy == AninoStrategy.PureSaboteur) ? 0.30 : 0.80;
                    List<PlayerState> candidates = state.Players.Values.ToList();
                    PlayerState chosen = null;
                    if (att.PahiwatigCard?.AnswerKey != null && rng.NextDouble() < accuracy)
                    {
                        var matches = candidates.Where(c => c.Sumpa == att.PahiwatigCard.AnswerKey.Value).ToList();
                        if (matches.Count > 0) chosen = matches[rng.NextInt(matches.Count)];
                    }
                    if (chosen == null && rng.NextDouble() > accuracy && att.PahiwatigCard?.AnswerKey != null)
                    {
                        var nonMatches = candidates.Where(c => c.Sumpa != att.PahiwatigCard.AnswerKey.Value).ToList();
                        if (nonMatches.Count > 0) chosen = nonMatches[rng.NextInt(nonMatches.Count)];
                    }
                    chosen ??= candidates[rng.NextInt(candidates.Count)];
                    return new GameCommand
                    {
                        Type = GameCommandType.SUBMIT_GATE_ANSWER,
                        NominatedPlayerId = chosen.Id,
                        AnswerText = att.PahiwatigCard?.AnswerKey?.ToString() ?? chosen.Sumpa.ToString()
                    };
                }

                case GamePhase.FINAL_CHALLENGE:
                {
                    // PureSaboteur Anino deliberately fails Huling Hamon if they somehow arrive there (unless clock > 20 min)
                    double hhAcc = (isAnino && aninoStrategy == AninoStrategy.PureSaboteur) ? 0.0 : 0.60;
                    return new GameCommand
                    {
                        Type = GameCommandType.SUBMIT_HULING_HAMON_ANSWER,
                        IsCorrect = rng.NextDouble() < hhAcc
                    };
                }

                case GamePhase.CARD_WINDOW:
                    return DecideSmartCardWindow(state, active, isAnino, aninoStrategy, rng, telemetry, countBucket, stratBucket, overall);

                default:
                    return new GameCommand { Type = GameCommandType.END_TURN };
            }
        }

        private static GameCommand DecideSmartCardWindow(
            GameState state,
            PlayerState active,
            bool isAnino,
            AninoStrategy aninoStrategy,
            DeterministicRng rng,
            Dictionary<string, PlayerTelemetry> telemetry,
            BucketStats countBucket,
            BucketStats stratBucket,
            BucketStats overall)
        {
            List<PlayerState> others = state.Players.Values
                .Where(p => p.Id != active.Id && p.IsEliminated != true)
                .ToList();

            // 1. Anino Haunt logic: save Haunt for the leading Aninag once they pass Gate 1 (>= space 15)
            if (isAnino && active.HauntUses > 0 && others.Count > 0)
            {
                PlayerState leader = others.OrderByDescending(p => p.Position).First();
                if (leader.Position >= 15 || state.Clock.RemainingSeconds < 300)
                {
                    return new GameCommand { Type = GameCommandType.USE_HAUNT, TargetPlayerId = leader.Id };
                }
            }

            // 2. Deductive Aninag HULI logic:
            if (!isAnino &&
                active.HasHuli &&
                !active.HuliUsed &&
                others.Count > 0 &&
                (!state.HostOptions.LockHuliUntilFirstGate || state.GateUnlockedState.Values.Any(v => v)))
            {
                PlayerState topSuspect = others.OrderByDescending(p => telemetry[p.Id].Suspicion).First();
                double topSusp = telemetry[topSuspect.Id].Suspicion;
                bool desperation = state.Clock != null && state.Clock.RemainingSeconds < 120;

                if (topSusp >= 3.2 || (desperation && topSusp >= 1.5))
                {
                    return new GameCommand { Type = GameCommandType.USE_HULI, AccusedPlayerId = topSuspect.Id };
                }
            }

            // 3. Biyaya card play (with cross-realm dead-card tracking)
            int limit = state.HostOptions?.CardsPerTurnLimit ?? 1;
            if (active.CardsPlayedThisTurn < limit && active.BiyayaHand.Count > 0)
            {
                int myRealm = state.Board.Spaces[active.Position].RealmIndex;
                var sameRealmOthers = others
                    .Where(o => state.Board.Spaces[o.Position].RealmIndex == myRealm)
                    .ToList();

                foreach (BiyayaCardId cid in active.BiyayaHand)
                {
                    if (cid == BiyayaCardId.SANGGA) continue;
                    if (cid == BiyayaCardId.ISA_PA && active.IsExtraTurn != true && active.ExtraTurnPending != true)
                    {
                        if (!isAnino || aninoStrategy == AninoStrategy.Opportunist)
                            return new GameCommand { Type = GameCommandType.PLAY_BIYAYA, CardId = cid };
                    }
                    if (cid == BiyayaCardId.DAGDAG_HAKBANG && (!isAnino || aninoStrategy == AninoStrategy.Opportunist))
                    {
                        return new GameCommand { Type = GameCommandType.PLAY_BIYAYA, CardId = cid };
                    }
                    if (cid == BiyayaCardId.PALIT_ANYO || cid == BiyayaCardId.HATAK)
                    {
                        if (sameRealmOthers.Count == 0)
                        {
                            countBucket.CrossRealmDeadCardsSkipped++;
                            stratBucket.CrossRealmDeadCardsSkipped++;
                            overall.CrossRealmDeadCardsSkipped++;
                            continue;
                        }

                        PlayerState target = isAnino
                            ? sameRealmOthers.OrderByDescending(o => o.Position).First()
                            : (cid == BiyayaCardId.PALIT_ANYO
                                ? sameRealmOthers.OrderByDescending(o => o.Position).FirstOrDefault(o => o.Position > active.Position)
                                : sameRealmOthers.OrderByDescending(o => o.Position).FirstOrDefault(o => o.Position > active.Position || telemetry[o.Id].Suspicion > 1.5));

                        if (target != null)
                        {
                            return new GameCommand { Type = GameCommandType.PLAY_BIYAYA, CardId = cid, TargetPlayerId = target.Id };
                        }
                    }
                    if (cid == BiyayaCardId.LAKTAW || cid == BiyayaCardId.BALIKTAD)
                    {
                        if (rng.NextDouble() < 0.65)
                        {
                            return new GameCommand { Type = GameCommandType.PLAY_BIYAYA, CardId = cid };
                        }
                    }
                }
            }

            return new GameCommand { Type = GameCommandType.END_TURN };
        }

        private static void UpdateTelemetryAfterCommand(
            GameState prev,
            GameCommand cmd,
            GameReduceResult res,
            Dictionary<string, PlayerTelemetry> telemetry,
            ref int lastHauntCount,
            BucketStats countBucket,
            BucketStats stratBucket,
            BucketStats overall)
        {
            if (cmd.Type == GameCommandType.SUBMIT_GATE_ANSWER && prev.ActiveGateAttempt != null)
            {
                countBucket.GateAttempts++;
                stratBucket.GateAttempts++;
                overall.GateAttempts++;

                bool opened = res.Events.Any(e => e.Type == PresentationEventType.GateUnlocked);
                if (opened)
                {
                    countBucket.GateSuccesses++;
                    stratBucket.GateSuccesses++;
                    overall.GateSuccesses++;
                    if (telemetry.TryGetValue(prev.ActivePlayerId, out var t))
                    {
                        t.Suspicion = Math.Max(0, t.Suspicion - 1.0);
                    }
                }
                else
                {
                    countBucket.GateFails++;
                    stratBucket.GateFails++;
                    overall.GateFails++;
                    if (telemetry.TryGetValue(prev.ActivePlayerId, out var t))
                    {
                        t.GateFails++;
                        t.Suspicion += 1.4;
                    }
                }
            }

            if (cmd.Type == GameCommandType.USE_HAUNT)
            {
                countBucket.HauntsUsed++;
                stratBucket.HauntsUsed++;
                overall.HauntsUsed++;
                if (!string.IsNullOrEmpty(cmd.TargetPlayerId) && telemetry.TryGetValue(cmd.TargetPlayerId, out var targetTel))
                {
                    // Being haunted by the Anino is strong evidence the victim is NOT the Anino
                    targetTel.TimesHaunted++;
                    targetTel.Suspicion = Math.Max(0, targetTel.Suspicion - 2.0);
                }
                // Players who already crossed a gate recently gain slight suspicion
                foreach (var p in prev.Players.Values)
                {
                    if (p.Id != cmd.TargetPlayerId && p.Position >= 10 && telemetry.TryGetValue(p.Id, out var pt))
                    {
                        pt.Suspicion += 0.35;
                    }
                }
            }

            if (cmd.Type == GameCommandType.PLAY_SANGGA)
            {
                countBucket.SanggasPlayed++;
                stratBucket.SanggasPlayed++;
                overall.SanggasPlayed++;
            }

            if (cmd.Type == GameCommandType.USE_HULI)
            {
                countBucket.HuliAttempts++;
                stratBucket.HuliAttempts++;
                overall.HuliAttempts++;
                bool hit = res.State.Winner?.Reason == WinnerReason.huli_accusation;
                if (hit)
                {
                    countBucket.HuliHits++;
                    stratBucket.HuliHits++;
                    overall.HuliHits++;
                }
                else
                {
                    countBucket.HuliMisses++;
                    stratBucket.HuliMisses++;
                    overall.HuliMisses++;
                    if (!string.IsNullOrEmpty(cmd.AccusedPlayerId) && telemetry.TryGetValue(cmd.AccusedPlayerId, out var accTel))
                    {
                        accTel.Suspicion = 0; // Cleared by wrong HULI!
                    }
                }
            }

            if (cmd.Type == GameCommandType.PLAY_BIYAYA && cmd.CardId == BiyayaCardId.HATAK && !string.IsNullOrEmpty(cmd.TargetPlayerId))
            {
                if (prev.Players.TryGetValue(cmd.TargetPlayerId, out var victim) &&
                    prev.Players.TryGetValue(prev.ActivePlayerId, out var actor) &&
                    victim.Position > actor.Position + 3 &&
                    telemetry.TryGetValue(actor.Id, out var actorTel))
                {
                    actorTel.Suspicion += 0.6;
                }
            }
        }

        private static void RecordWin(
            GameState state,
            int simSecondsUsed,
            BucketStats countBucket,
            BucketStats stratBucket,
            BucketStats overall)
        {
            void AddTo(BucketStats b)
            {
                b.Completed++;
                b.TotalRounds += state.RoundNumber;
                b.TotalSimulatedMinutes += simSecondsUsed / 60.0;
                if (state.Winner?.Role == PlayerRole.aninag) b.AninagWins++;
                else if (state.Winner?.Role == PlayerRole.anino) b.AninoWins++;

                if (state.Winner?.Reason == WinnerReason.huling_hamon) b.WinsByHulingHamon++;
                else if (state.Winner?.Reason == WinnerReason.huli_accusation) b.WinsByHuli++;
                else if (state.Winner?.Reason == WinnerReason.anino_clock_timeout) b.WinsByClockTimeout++;
            }

            AddTo(countBucket);
            AddTo(stratBucket);
            AddTo(overall);
        }

        private static bool IsStandingBeforeLockedGate(GameState state, PlayerState active)
        {
            if (state.Board?.Spaces == null || active.Position + 1 >= state.Board.Spaces.Count) return false;
            BoardSpace next = state.Board.Spaces[active.Position + 1];
            if (next.Kind == SpaceKind.aetherya) return true;
            return next.Kind == SpaceKind.guardian_gate &&
                   !string.IsNullOrEmpty(next.GateId) &&
                   state.GateUnlockedState.TryGetValue(next.GateId, out bool unlocked) &&
                   !unlocked;
        }
    }
}
