using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Engine
{
    /// <summary>
    /// Summary report produced by <see cref="HeadlessMatchSimulator.RunSoak"/>.
    /// </summary>
    public sealed class SoakSimulationReport
    {
        public int MatchesRun { get; set; }
        public int CompletedMatches { get; set; }
        public int StuckCount { get; set; }
        public int AninagWins { get; set; }
        public int AninoWins { get; set; }
        public double AverageRounds { get; set; }
        public int TotalSteps { get; set; }
        public double AverageSteps { get; set; }
        public Dictionary<BiyayaCardId, int> CardPlaysByType { get; set; } = new Dictionary<BiyayaCardId, int>();
        public Dictionary<WinnerReason, int> WinsByReason { get; set; } = new Dictionary<WinnerReason, int>();
        public List<string> InvariantViolations { get; set; } = new List<string>();

        public bool AllPassed =>
            StuckCount == 0
            && InvariantViolations.Count == 0
            && CompletedMatches == MatchesRun;
    }

    /// <summary>
    /// Headless soak simulator that runs N seeded 4–7 player matches from <see cref="GamePhase.LOBBY"/>
    /// to <see cref="GamePhase.GAME_OVER"/> using <see cref="GameEngine.Reduce"/> and <see cref="BotPolicy"/>,
    /// validating state invariants on every step.
    /// </summary>
    public static class HeadlessMatchSimulator
    {
        private const int DefaultMinPlayers = 4;
        private const int DefaultMaxPlayers = 7;
        private const int MaxConsecutiveIdenticalStates = 25;

        /// <summary>
        /// Runs <paramref name="matchCount"/> deterministic headless matches across 4–7 players
        /// and returns a <see cref="SoakSimulationReport"/>.
        /// </summary>
        public static SoakSimulationReport RunSoak(
            Board board,
            int matchCount = 50,
            int baseSeed = 1000,
            int maxStepsPerMatch = 4000,
            int minPlayers = DefaultMinPlayers,
            int maxPlayers = DefaultMaxPlayers)
        {
            if (board == null)
            {
                throw new ArgumentNullException(nameof(board));
            }

            if (matchCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(matchCount));
            }

            int clampedMin = Math.Max(DefaultMinPlayers, Math.Min(DefaultMaxPlayers, minPlayers));
            int clampedMax = Math.Max(clampedMin, Math.Min(DefaultMaxPlayers, maxPlayers));
            int playerSpan = clampedMax - clampedMin + 1;

            var report = new SoakSimulationReport
            {
                MatchesRun = matchCount
            };

            foreach (BiyayaCardId cardId in Enum.GetValues(typeof(BiyayaCardId)))
            {
                report.CardPlaysByType[cardId] = 0;
            }

            foreach (WinnerReason reason in Enum.GetValues(typeof(WinnerReason)))
            {
                report.WinsByReason[reason] = 0;
            }

            long totalRounds = 0;

            for (int i = 0; i < matchCount; i++)
            {
                int seed = baseSeed + i * 7919;
                int playerCount = clampedMin + (i % playerSpan);

                SingleMatchOutcome outcome = RunSingleMatch(board, playerCount, seed, maxStepsPerMatch, report);
                report.TotalSteps += outcome.Steps;

                if (outcome.Completed)
                {
                    report.CompletedMatches++;
                    totalRounds += outcome.FinalRound;

                    if (outcome.WinnerRole == PlayerRole.aninag)
                    {
                        report.AninagWins++;
                    }
                    else if (outcome.WinnerRole == PlayerRole.anino)
                    {
                        report.AninoWins++;
                    }

                    if (outcome.WinnerReason.HasValue)
                    {
                        report.WinsByReason[outcome.WinnerReason.Value]++;
                    }
                }
                else
                {
                    report.StuckCount++;
                }
            }

            report.AverageSteps = matchCount > 0 ? (double)report.TotalSteps / matchCount : 0.0;
            report.AverageRounds = report.CompletedMatches > 0 ? (double)totalRounds / report.CompletedMatches : 0.0;
            return report;
        }

        private static SingleMatchOutcome RunSingleMatch(
            Board board,
            int playerCount,
            int seed,
            int maxStepsPerMatch,
            SoakSimulationReport report)
        {
            var initialPlayers = new List<PlayerState>(playerCount);
            for (int p = 0; p < playerCount; p++)
            {
                initialPlayers.Add(new PlayerState
                {
                    Id = $"bot_{p + 1}",
                    Name = $"Bot {p + 1}",
                    SeatIndex = p,
                    IsBot = true
                });
            }

            GameState state = GameEngine.CreateInitialGameState($"soak_{seed}", board, initialPlayers, seed);
            var botRng = new DeterministicRng(unchecked(seed ^ 0x4A3C2B1D));

            string lastFingerprint = null;
            int identicalCount = 0;
            int step = 0;

            for (; step < maxStepsPerMatch; step++)
            {
                if (!ValidateInvariants(state, seed, step, report.InvariantViolations))
                {
                    return new SingleMatchOutcome { Completed = false, Steps = step };
                }

                if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER)
                {
                    return new SingleMatchOutcome
                    {
                        Completed = true,
                        Steps = step,
                        FinalRound = state.RoundNumber,
                        WinnerRole = state.Winner?.Role,
                        WinnerReason = state.Winner?.Reason
                    };
                }

                GameCommand command = BotPolicy.DecideNextCommand(state, botRng);
                if (command == null)
                {
                    report.InvariantViolations.Add($"Match {seed} step {step}: BotPolicy returned null in phase {state.Phase}.");
                    return new SingleMatchOutcome { Completed = false, Steps = step };
                }

                string fingerprint = BuildStateFingerprint(state, command);
                if (fingerprint == lastFingerprint)
                {
                    identicalCount++;
                    if (identicalCount >= MaxConsecutiveIdenticalStates)
                    {
                        report.InvariantViolations.Add(
                            $"Match {seed} step {step}: Infinite loop detected on {command.Type} in phase {state.Phase}.");
                        return new SingleMatchOutcome { Completed = false, Steps = step };
                    }
                }
                else
                {
                    lastFingerprint = fingerprint;
                    identicalCount = 0;
                }

                GameReduceResult result = GameEngine.Reduce(state, command);
                if (!string.IsNullOrEmpty(result.Error))
                {
                    report.InvariantViolations.Add($"Match {seed} step {step}: Reduce error '{result.Error}' on {command.Type}.");
                    return new SingleMatchOutcome { Completed = false, Steps = step };
                }

                RecordCardPlays(command, result, report.CardPlaysByType);
                state = result.State;
            }

            if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER)
            {
                return new SingleMatchOutcome
                {
                    Completed = true,
                    Steps = step,
                    FinalRound = state.RoundNumber,
                    WinnerRole = state.Winner?.Role,
                    WinnerReason = state.Winner?.Reason
                };
            }

            report.InvariantViolations.Add($"Match {seed}: Exceeded maxStepsPerMatch ({maxStepsPerMatch}) in phase {state.Phase}.");
            return new SingleMatchOutcome { Completed = false, Steps = step };
        }

        private static bool ValidateInvariants(
            GameState state,
            int seed,
            int step,
            List<string> violations)
        {
            if (state == null)
            {
                violations.Add($"Match {seed} step {step}: GameState is null.");
                return false;
            }

            if (state.Board == null || state.Board.Spaces == null || state.Board.Spaces.Count == 0)
            {
                violations.Add($"Match {seed} step {step}: Board spaces missing or empty.");
                return false;
            }

            if (state.Players == null || state.Players.Count < DefaultMinPlayers)
            {
                violations.Add($"Match {seed} step {step}: Player count below minimum.");
                return false;
            }

            if (string.IsNullOrEmpty(state.ActivePlayerId) || !state.Players.ContainsKey(state.ActivePlayerId))
            {
                violations.Add($"Match {seed} step {step}: ActivePlayerId '{state.ActivePlayerId}' is invalid.");
                return false;
            }

            if (state.TurnOrder == null || !state.TurnOrder.Contains(state.ActivePlayerId))
            {
                violations.Add($"Match {seed} step {step}: ActivePlayerId '{state.ActivePlayerId}' missing from TurnOrder.");
                return false;
            }

            if (state.TurnDirection != 1 && state.TurnDirection != -1)
            {
                violations.Add($"Match {seed} step {step}: Invalid TurnDirection {state.TurnDirection}.");
                return false;
            }

            if (state.RoundNumber < 1)
            {
                violations.Add($"Match {seed} step {step}: Invalid RoundNumber {state.RoundNumber}.");
                return false;
            }

            int spaceCount = state.Board.Spaces.Count;
            foreach (PlayerState player in state.Players.Values)
            {
                if (player.Position < 0 || player.Position >= spaceCount)
                {
                    violations.Add(
                        $"Match {seed} step {step}: Player '{player.Id}' position {player.Position} out of bounds [0, {spaceCount - 1}].");
                    return false;
                }
            }

            return true;
        }

        private static string BuildStateFingerprint(GameState state, GameCommand command)
        {
            int activePos = state.Players.TryGetValue(state.ActivePlayerId, out PlayerState active)
                ? active.Position
                : -1;
            int activeSkips = active != null ? active.SkipCounter : -1;
            int cardsPlayed = active != null ? active.CardsPlayedThisTurn : -1;
            string sanggaId = state.SanggaWindow?.Id ?? string.Empty;
            string gateId = state.ActiveGateAttempt?.GateId ?? string.Empty;

            return $"{state.Phase}|{state.ActivePlayerId}|{state.RoundNumber}|{activePos}|{activeSkips}|{cardsPlayed}|{sanggaId}|{gateId}|{command.Type}|{command.CardId}";
        }

        private static void RecordCardPlays(
            GameCommand command,
            GameReduceResult result,
            Dictionary<BiyayaCardId, int> cardPlaysByType)
        {
            if (command.Type == GameCommandType.PLAY_BIYAYA && command.CardId.HasValue)
            {
                cardPlaysByType[command.CardId.Value]++;
            }
            else if (command.Type == GameCommandType.PLAY_SANGGA)
            {
                cardPlaysByType[BiyayaCardId.SANGGA]++;
            }
        }

        private struct SingleMatchOutcome
        {
            public bool Completed;
            public int Steps;
            public int FinalRound;
            public PlayerRole? WinnerRole;
            public WinnerReason? WinnerReason;
        }
    }
}
