using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Engine
{
    /// <summary>
    /// Deterministic bot decision engine that selects the next legal <see cref="GameCommand"/>
    /// for whichever player or host action is currently blocking progression.
    /// </summary>
    public static class BotPolicy
    {
        private const double PagsubokPassProbability = 0.65;
        private const double HulingHamonPassProbability = 0.55;
        private const double GateCorrectSumpaProbability = 0.75;
        private const double GateManualFallbackPassProbability = 0.60;
        private const double BiyayaPlayProbability = 0.70;
        private const double HuliAccusationProbability = 0.08;
        private const double HauntUseProbability = 0.80;

        /// <summary>
        /// Returns the next legal <see cref="GameCommand"/> for the given <see cref="GameState"/>,
        /// or <c>null</c> if the match has already ended.
        /// </summary>
        public static GameCommand DecideNextCommand(GameState state, DeterministicRng rng)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            rng ??= new DeterministicRng(unchecked((int)state.RngSeed ^ 0x5F3759DF));

            if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER)
            {
                return null;
            }

            if (state.SanggaWindow != null)
            {
                return DecideSanggaCommand(state);
            }

            if (state.Status == "paused" || state.Phase == GamePhase.PAUSED)
            {
                return new GameCommand { Type = GameCommandType.RESUME_GAME };
            }

            switch (state.Phase)
            {
                case GamePhase.LOBBY:
                    return new GameCommand { Type = GameCommandType.START_GAME };

                case GamePhase.SETUP:
                    return new GameCommand
                    {
                        Type = GameCommandType.SETUP_ROLL,
                        PlayerId = state.ActivePlayerId
                    };

                case GamePhase.TURN_START:
                    return DecideTurnStartCommand(state);

                case GamePhase.ROLLING:
                    return new GameCommand { Type = GameCommandType.ROLL_DIE };

                case GamePhase.MOVING:
                    return new GameCommand { Type = GameCommandType.STEP_MOVEMENT };

                case GamePhase.SPACE_RESOLUTION:
                    return DecideSpaceResolutionCommand(state, rng);

                case GamePhase.CARD_RESOLUTION:
                    return new GameCommand { Type = GameCommandType.END_TURN };

                case GamePhase.GATE_ATTEMPT:
                case GamePhase.GATE_DEDUCTION:
                    return DecideGateDeductionCommand(state, rng);

                case GamePhase.FINAL_CHALLENGE:
                    return new GameCommand
                    {
                        Type = GameCommandType.SUBMIT_HULING_HAMON_ANSWER,
                        IsCorrect = rng.NextDouble() < HulingHamonPassProbability
                    };

                case GamePhase.CARD_WINDOW:
                    return DecideCardWindowCommand(state, rng);

                case GamePhase.TURN_END:
                    return new GameCommand { Type = GameCommandType.END_TURN };

                default:
                    return new GameCommand { Type = GameCommandType.END_TURN };
            }
        }

        private static GameCommand DecideSanggaCommand(GameState state)
        {
            string targetId = state.SanggaWindow.TargetPlayerId;
            if (!string.IsNullOrEmpty(targetId)
                && state.Players.TryGetValue(targetId, out PlayerState target)
                && target.BiyayaHand != null
                && target.BiyayaHand.Contains(BiyayaCardId.SANGGA))
            {
                return new GameCommand
                {
                    Type = GameCommandType.PLAY_SANGGA,
                    PlayerId = targetId
                };
            }

            return new GameCommand
            {
                Type = GameCommandType.DECLINE_SANGGA,
                PlayerId = targetId
            };
        }

        private static GameCommand DecideTurnStartCommand(GameState state)
        {
            PlayerState activePlayer = GetActivePlayer(state);
            if (activePlayer == null)
            {
                return new GameCommand { Type = GameCommandType.ROLL_DIE };
            }

            if (activePlayer.SkipCounter > 0)
            {
                return new GameCommand { Type = GameCommandType.SKIP_TURN_CONSUME };
            }

            if (IsStandingBeforeLockedGate(state, activePlayer))
            {
                return new GameCommand { Type = GameCommandType.RETRY_GATE_AT_START };
            }

            return new GameCommand { Type = GameCommandType.ROLL_DIE };
        }

        private static GameCommand DecideSpaceResolutionCommand(GameState state, DeterministicRng rng)
        {
            if (state.ActivePagsubok != null)
            {
                return new GameCommand
                {
                    Type = GameCommandType.CONFIRM_PAGSUBOK_ANSWER,
                    IsCorrect = rng.NextDouble() < PagsubokPassProbability
                };
            }

            return new GameCommand { Type = GameCommandType.END_TURN };
        }

        private static GameCommand DecideGateDeductionCommand(GameState state, DeterministicRng rng)
        {
            ActiveGateAttempt attempt = state.ActiveGateAttempt;
            if (attempt == null)
            {
                return new GameCommand { Type = GameCommandType.END_TURN };
            }

            if (attempt.HasTimedOut == true)
            {
                return new GameCommand { Type = GameCommandType.ACKNOWLEDGE_GATE_TIMEOUT };
            }

            if (attempt.AwaitingHostConfirmation == true)
            {
                bool isCorrect = EvaluateGateHostConfirmation(state, attempt, rng);
                return new GameCommand
                {
                    Type = GameCommandType.CONFIRM_HOST_GATE_ANSWER,
                    IsCorrect = isCorrect
                };
            }

            PahiwatigCard card = attempt.PahiwatigCard;
            List<PlayerState> candidates = GetCandidatePlayers(state);
            if (candidates.Count == 0)
            {
                return new GameCommand
                {
                    Type = GameCommandType.SUBMIT_GATE_ANSWER,
                    AnswerText = card?.AnswerKey?.ToString() ?? SumpaIdentity.BAKUNAWA.ToString()
                };
            }

            PlayerState chosen = null;
            if (card != null && card.AnswerKey.HasValue && rng.NextDouble() < GateCorrectSumpaProbability)
            {
                List<PlayerState> matching = new List<PlayerState>();
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (candidates[i].Sumpa == card.AnswerKey.Value)
                    {
                        matching.Add(candidates[i]);
                    }
                }

                if (matching.Count > 0)
                {
                    chosen = matching[rng.NextInt(matching.Count)];
                }
            }

            if (chosen == null)
            {
                chosen = candidates[rng.NextInt(candidates.Count)];
            }

            string answerText = card != null && card.AnswerKey.HasValue
                ? card.AnswerKey.Value.ToString()
                : chosen.Sumpa.ToString();

            return new GameCommand
            {
                Type = GameCommandType.SUBMIT_GATE_ANSWER,
                NominatedPlayerId = chosen.Id,
                AnswerText = answerText
            };
        }

        private static bool EvaluateGateHostConfirmation(GameState state, ActiveGateAttempt attempt, DeterministicRng rng)
        {
            if (attempt.PahiwatigCard != null
                && attempt.PahiwatigCard.AnswerKey.HasValue
                && !string.IsNullOrEmpty(attempt.NominatedPlayerId)
                && state.Players.TryGetValue(attempt.NominatedPlayerId, out PlayerState nominated))
            {
                return nominated.Sumpa == attempt.PahiwatigCard.AnswerKey.Value;
            }

            return rng.NextDouble() < GateManualFallbackPassProbability;
        }

        private static GameCommand DecideCardWindowCommand(GameState state, DeterministicRng rng)
        {
            PlayerState activePlayer = GetActivePlayer(state);
            if (activePlayer == null)
            {
                return new GameCommand { Type = GameCommandType.END_TURN };
            }

            List<PlayerState> otherPlayers = GetOtherActivePlayers(state, activePlayer.Id);

            // 1. Anino optionally uses Haunt on the leading non-eliminated opponent.
            if (activePlayer.Role == PlayerRole.anino
                && activePlayer.HauntUses > 0
                && otherPlayers.Count > 0
                && rng.NextDouble() < HauntUseProbability)
            {
                PlayerState hauntTarget = SelectLeadingPlayer(otherPlayers);
                return new GameCommand
                {
                    Type = GameCommandType.USE_HAUNT,
                    TargetPlayerId = hauntTarget.Id
                };
            }

            // 2. Aninag optionally uses Huli when legal.
            if (CanUseHuli(state, activePlayer, otherPlayers) && rng.NextDouble() < HuliAccusationProbability)
            {
                PlayerState accused = otherPlayers[rng.NextInt(otherPlayers.Count)];
                return new GameCommand
                {
                    Type = GameCommandType.USE_HULI,
                    AccusedPlayerId = accused.Id
                };
            }

            // 3. Optionally play a legal Biyaya card from hand.
            int cardLimit = state.HostOptions != null ? state.HostOptions.CardsPerTurnLimit : 1;
            if (activePlayer.CardsPlayedThisTurn < cardLimit
                && activePlayer.BiyayaHand != null
                && activePlayer.BiyayaHand.Count > 0
                && rng.NextDouble() < BiyayaPlayProbability)
            {
                List<GameCommand> legalBiyayaCommands = CollectLegalBiyayaCommands(state, activePlayer, otherPlayers);
                if (legalBiyayaCommands.Count > 0)
                {
                    return legalBiyayaCommands[rng.NextInt(legalBiyayaCommands.Count)];
                }
            }

            return new GameCommand { Type = GameCommandType.END_TURN };
        }

        private static bool CanUseHuli(GameState state, PlayerState activePlayer, List<PlayerState> otherPlayers)
        {
            if (activePlayer.Role != PlayerRole.aninag
                || !activePlayer.HasHuli
                || activePlayer.HuliUsed
                || otherPlayers.Count == 0)
            {
                return false;
            }

            if (state.HostOptions != null && state.HostOptions.LockHuliUntilFirstGate)
            {
                bool anyGateOpen = false;
                if (state.GateUnlockedState != null)
                {
                    foreach (bool unlocked in state.GateUnlockedState.Values)
                    {
                        if (unlocked)
                        {
                            anyGateOpen = true;
                            break;
                        }
                    }
                }

                if (!anyGateOpen)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<GameCommand> CollectLegalBiyayaCommands(
            GameState state,
            PlayerState activePlayer,
            List<PlayerState> otherPlayers)
        {
            var commands = new List<GameCommand>();
            int? activeRealm = GetPlayerRealmIndex(state.Board, activePlayer.Position);

            for (int i = 0; i < activePlayer.BiyayaHand.Count; i++)
            {
                BiyayaCardId cardId = activePlayer.BiyayaHand[i];
                switch (cardId)
                {
                    case BiyayaCardId.SANGGA:
                        // Reaction-only card; cannot be played proactively.
                        break;

                    case BiyayaCardId.ISA_PA:
                        if (activePlayer.IsExtraTurn != true && activePlayer.ExtraTurnPending != true)
                        {
                            commands.Add(new GameCommand
                            {
                                Type = GameCommandType.PLAY_BIYAYA,
                                CardId = BiyayaCardId.ISA_PA
                            });
                        }
                        break;

                    case BiyayaCardId.PALIT_ANYO:
                    case BiyayaCardId.HATAK:
                        if (activeRealm.HasValue)
                        {
                            PlayerState sameRealmTarget = FindBestSameRealmTarget(state.Board, activePlayer, otherPlayers, activeRealm.Value);
                            if (sameRealmTarget != null)
                            {
                                commands.Add(new GameCommand
                                {
                                    Type = GameCommandType.PLAY_BIYAYA,
                                    CardId = cardId,
                                    TargetPlayerId = sameRealmTarget.Id
                                });
                            }
                        }
                        break;

                    case BiyayaCardId.LAKTAW:
                    case BiyayaCardId.BALIKTAD:
                    case BiyayaCardId.DAGDAG_HAKBANG:
                        commands.Add(new GameCommand
                        {
                            Type = GameCommandType.PLAY_BIYAYA,
                            CardId = cardId
                        });
                        break;
                }
            }

            return commands;
        }

        private static PlayerState FindBestSameRealmTarget(
            Board board,
            PlayerState activePlayer,
            List<PlayerState> otherPlayers,
            int activeRealm)
        {
            PlayerState bestAhead = null;
            PlayerState anySameRealm = null;

            for (int i = 0; i < otherPlayers.Count; i++)
            {
                PlayerState candidate = otherPlayers[i];
                int? candidateRealm = GetPlayerRealmIndex(board, candidate.Position);
                if (!candidateRealm.HasValue || candidateRealm.Value != activeRealm)
                {
                    continue;
                }

                if (anySameRealm == null)
                {
                    anySameRealm = candidate;
                }

                if (candidate.Position > activePlayer.Position
                    && (bestAhead == null || candidate.Position > bestAhead.Position))
                {
                    bestAhead = candidate;
                }
            }

            return bestAhead ?? anySameRealm;
        }

        private static int? GetPlayerRealmIndex(Board board, int position)
        {
            if (board == null || board.Spaces == null || position < 0 || position >= board.Spaces.Count)
            {
                return null;
            }

            return board.Spaces[position].RealmIndex;
        }

        private static bool IsStandingBeforeLockedGate(GameState state, PlayerState activePlayer)
        {
            if (state.Board == null || state.Board.Spaces == null)
            {
                return false;
            }

            int nextIndex = activePlayer.Position + 1;
            if (nextIndex < 0 || nextIndex >= state.Board.Spaces.Count)
            {
                return false;
            }

            BoardSpace nextSpace = state.Board.Spaces[nextIndex];
            if (nextSpace == null || nextSpace.Kind != SpaceKind.guardian_gate || string.IsNullOrEmpty(nextSpace.GateId))
            {
                return false;
            }

            return state.GateUnlockedState == null
                || !state.GateUnlockedState.TryGetValue(nextSpace.GateId, out bool unlocked)
                || !unlocked;
        }

        private static PlayerState GetActivePlayer(GameState state)
        {
            if (string.IsNullOrEmpty(state.ActivePlayerId) || state.Players == null)
            {
                return null;
            }

            state.Players.TryGetValue(state.ActivePlayerId, out PlayerState player);
            return player;
        }

        private static List<PlayerState> GetCandidatePlayers(GameState state)
        {
            var list = new List<PlayerState>();
            if (state.SeatOrder != null && state.Players != null)
            {
                for (int i = 0; i < state.SeatOrder.Count; i++)
                {
                    if (state.Players.TryGetValue(state.SeatOrder[i], out PlayerState p) && p.IsEliminated != true)
                    {
                        list.Add(p);
                    }
                }
            }

            if (list.Count == 0 && state.Players != null)
            {
                foreach (PlayerState p in state.Players.Values)
                {
                    if (p.IsEliminated != true)
                    {
                        list.Add(p);
                    }
                }
            }

            return list;
        }

        private static List<PlayerState> GetOtherActivePlayers(GameState state, string activePlayerId)
        {
            var others = new List<PlayerState>();
            List<PlayerState> candidates = GetCandidatePlayers(state);
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Id != activePlayerId)
                {
                    others.Add(candidates[i]);
                }
            }

            return others;
        }

        private static PlayerState SelectLeadingPlayer(List<PlayerState> players)
        {
            PlayerState leader = players[0];
            for (int i = 1; i < players.Count; i++)
            {
                if (players[i].Position > leader.Position)
                {
                    leader = players[i];
                }
            }

            return leader;
        }
    }
}
