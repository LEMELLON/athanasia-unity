using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Athanasia.Core.Data;
using Athanasia.Core.Models;

namespace Athanasia.Core.Engine
{
    /// <summary>
    /// Pure deterministic game engine for ATHANASIA.
    /// 1:1 C# port of src/game/gameEngine.ts with SanggaWindow continuation,
    /// chainedTriggerLimit enforcement, and GamePresentationEvent emission.
    /// </summary>
    public static class GameEngine
    {
        private static int _uniqueLogSeq;

        private static readonly string[] DefaultColors =
        {
            "#10b981", // Emerald
            "#ef4444", // Crimson
            "#3b82f6", // Royal Blue
            "#a855f7", // Purple
            "#f59e0b", // Amber
            "#ec4899", // Rose
            "#06b6d4", // Diwa Cyan
        };

        private static readonly string[] DefaultPlayerNames =
        {
            "Datu Ligaya (Ikaw)",
            "Babaylan Amihan",
            "Mandirigma Tala",
            "Guro Bayani",
            "Mangangaso Sidapa",
            "Pantas Mayari",
            "Mandaragat Sinag",
        };

        private static readonly BiyayaCardId[] AllBiyayaIds =
        {
            BiyayaCardId.ISA_PA,
            BiyayaCardId.SANGGA,
            BiyayaCardId.LAKTAW,
            BiyayaCardId.BALIKTAD,
            BiyayaCardId.PALIT_ANYO,
            BiyayaCardId.DAGDAG_HAKBANG,
            BiyayaCardId.HATAK,
        };

        public static string NextUid(string prefix)
        {
            int seq = Interlocked.Increment(ref _uniqueLogSeq) % 1000000;
            long ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return $"{prefix}_{ms}_{seq}";
        }

        private static string NowTimestamp()
        {
            return DateTime.Now.ToString("HH:mm:ss");
        }

        public static string GenerateSeatRejoinCode(int seatIndex, DeterministicRng rng)
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            char[] suffix = new char[3];
            for (int i = 0; i < 3; i++)
            {
                suffix[i] = chars[rng.NextInt(chars.Length)];
            }
            return $"S{seatIndex + 1}-{new string(suffix)}";
        }

        /// <summary>
        /// Creates the initial game state for a new game room.
        /// </summary>
        public static GameState CreateInitialGameState(
            string gameId,
            Board board,
            List<PlayerState> initialPlayers = null,
            int? seed = null)
        {
            int effectiveSeed = seed ?? (1337 ^ (Environment.TickCount & 0xffff));
            var rng = new DeterministicRng(effectiveSeed);

            var playerSpecs = new List<PlayerState>();
            if (initialPlayers != null && initialPlayers.Count >= 4)
            {
                playerSpecs.AddRange(initialPlayers);
            }
            else
            {
                for (int i = 0; i < DefaultPlayerNames.Length; i++)
                {
                    playerSpecs.Add(new PlayerState
                    {
                        Id = $"p_{i + 1}",
                        Name = DefaultPlayerNames[i],
                        IsBot = i != 0,
                    });
                }
            }

            var players = new Dictionary<string, PlayerState>();
            var seatOrder = new List<string>();

            for (int idx = 0; idx < playerSpecs.Count; idx++)
            {
                var spec = playerSpecs[idx];
                string pid = !string.IsNullOrEmpty(spec.Id) ? spec.Id : $"p_{idx + 1}";
                seatOrder.Add(pid);
                players[pid] = new PlayerState
                {
                    Id = pid,
                    Name = !string.IsNullOrEmpty(spec.Name) ? spec.Name : $"Player {idx + 1}",
                    SeatIndex = idx,
                    Color = !string.IsNullOrEmpty(spec.Color) ? spec.Color : DefaultColors[idx % DefaultColors.Length],
                    Avatar = !string.IsNullOrEmpty(spec.Avatar) ? spec.Avatar : $"avatar_{idx + 1}",
                    IsBot = spec.IsBot ?? (idx > 0),
                    RejoinCode = !string.IsNullOrEmpty(spec.RejoinCode) ? spec.RejoinCode : GenerateSeatRejoinCode(idx, rng),
                    ConnectionStatus = spec.ConnectionStatus ?? PlayerConnectionStatus.connected,
                    ControlledByUserId = !string.IsNullOrEmpty(spec.ControlledByUserId) ? spec.ControlledByUserId : pid,
                    Position = 0,
                    Role = PlayerRole.aninag,
                    Sumpa = SumpaIdentity.BAKUNAWA,
                    BiyayaHand = new List<BiyayaCardId>(),
                    HasHuli = true,
                    HuliUsed = false,
                    SkipCounter = 0,
                    PendingTileTrigger = null,
                    HauntUses = 0,
                    CardsPlayedThisTurn = 0,
                };
            }

            var gateUnlockedState = new Dictionary<string, bool>();
            if (board?.GuardianGateSpaces != null)
            {
                foreach (var gs in board.GuardianGateSpaces)
                {
                    if (!string.IsNullOrEmpty(gs.GateId))
                    {
                        gateUnlockedState[gs.GateId] = false;
                    }
                }
            }

            var defaultOptions = CardsDatabase.CreateDefaultHostOptions();
            int clockSeconds = defaultOptions.ClockLengthMinutes * 60;

            return new GameState
            {
                GameId = gameId,
                Status = "lobby",
                Phase = GamePhase.LOBBY,
                ActivePlayerId = seatOrder.Count > 0 ? seatOrder[0] : null,
                TurnOrder = new List<string>(seatOrder),
                TurnDirection = 1,
                CurrentTurnOrderIndex = 0,
                RoundNumber = 1,
                Board = board,
                Players = players,
                SeatOrder = seatOrder,
                GateUnlockedState = gateUnlockedState,
                Clock = new GameClockState
                {
                    TotalSeconds = clockSeconds,
                    RemainingSeconds = clockSeconds,
                    IsRunning = false,
                    StartedAtRoll = false,
                },
                Decks = new DecksState
                {
                    Kapalaran = CardsDatabase.KapalaranCards
                        .Where(c => !(c.IsDisabled ?? false))
                        .Select(c => c.Id)
                        .ToList(),
                    Biyaya = new List<BiyayaCardId>(AllBiyayaIds),
                    Pahiwatig = CardsDatabase.PahiwatigCards.Select(c => c.Id).ToList(),
                    Pagsubok = CardsDatabase.PagsubokCards.Select(c => c.Id).ToList(),
                    HulingHamon = CardsDatabase.HulingHamonCards.Select(c => c.Id).ToList(),
                },
                HostOptions = defaultOptions,
                Winner = null,
                LastRoll = null,
                PendingMovementPath = new List<int>(),
                ActiveCardResolution = null,
                ActiveGateAttempt = null,
                ActivePagsubok = null,
                ActiveHulingHamon = null,
                SanggaWindow = null,
                ActionLog = new List<GameLogEntry>
                {
                    new GameLogEntry
                    {
                        Id = NextUid("log_init"),
                        Timestamp = NowTimestamp(),
                        Category = LogCategory.system,
                        Text = "Room created. Awaiting player setup and turn order roll.",
                    },
                },
                AuditLog = new List<AuditEntry>(),
                RngSeed = effectiveSeed,
            };
        }

        /// <summary>
        /// Pure movement resolver:
        /// 1. Walk one space at a time. Backward steps clamp at index 0.
        /// 2. Before entering a locked guardian gate, stop on previous space and record gate stop.
        /// 3. At end of route, stop on space before Aetherya (Huling Hamon threshold).
        /// 4. Return full path so client can animate node by node.
        /// </summary>
        public static MoveResolution ResolveMove(
            Board board,
            Dictionary<string, bool> gateUnlockedState,
            int fromPosition,
            int steps,
            int direction = 1)
        {
            var path = new List<int> { fromPosition };
            var crossedGateIds = new List<string>();

            if (board == null || board.Spaces == null || board.Spaces.Count == 0)
            {
                return new MoveResolution
                {
                    FromPosition = fromPosition,
                    ToPosition = fromPosition,
                    Path = path,
                    CrossedGateIds = crossedGateIds,
                    TriggeredSpaceKind = SpaceKind.start,
                };
            }

            int maxBoardIndex = board.Spaces.Count - 1;
            int hulingHamonThreshold = Math.Max(0, maxBoardIndex - 1);

            int current = fromPosition;
            string stoppedAtGateId = null;
            int? stoppedAtGateOrder = null;
            bool reachedAetherya = false;

            int stepDelta = steps == 0 ? 0 : (steps < 0 || direction < 0 ? -1 : 1);
            int totalSteps = Math.Abs(steps);

            if (stepDelta != 0)
            {
                for (int s = 0; s < totalSteps; s++)
                {
                    int next = current + stepDelta;

                    if (next < 0)
                    {
                        current = 0;
                        path.Add(current);
                        break;
                    }

                    if (stepDelta > 0)
                    {
                        if (next >= maxBoardIndex)
                        {
                            current = hulingHamonThreshold;
                            path.Add(current);
                            reachedAetherya = true;
                            break;
                        }

                        var targetSpace = board.Spaces[next];
                        if (targetSpace != null &&
                            targetSpace.Kind == SpaceKind.guardian_gate &&
                            !string.IsNullOrEmpty(targetSpace.GateId))
                        {
                            bool isUnlocked = gateUnlockedState != null &&
                                              gateUnlockedState.TryGetValue(targetSpace.GateId, out bool unlocked) &&
                                              unlocked;
                            if (!isUnlocked)
                            {
                                stoppedAtGateId = targetSpace.GateId;
                                stoppedAtGateOrder = targetSpace.GateOrder;
                                break;
                            }
                            else
                            {
                                crossedGateIds.Add(targetSpace.GateId);
                            }
                        }
                    }

                    current = next;
                    path.Add(current);
                }
            }

            SpaceKind triggeredKind = current >= 0 && current < board.Spaces.Count
                ? board.Spaces[current].Kind
                : SpaceKind.daan;

            return new MoveResolution
            {
                FromPosition = fromPosition,
                ToPosition = current,
                Path = path,
                StoppedAtGateId = stoppedAtGateId,
                StoppedAtGateOrder = stoppedAtGateOrder,
                ReachedAetherya = reachedAetherya,
                CrossedGateIds = crossedGateIds,
                TriggeredSpaceKind = triggeredKind,
            };
        }

        /// <summary>
        /// Pure Game Engine Reducer: Reduce(state, command) -> GameReduceResult (new state + presentation events).
        /// </summary>
        public static GameReduceResult Reduce(GameState inputState, GameCommand command)
        {
            var events = new List<GamePresentationEvent>();
            if (inputState == null || command == null)
            {
                return new GameReduceResult
                {
                    State = inputState,
                    Events = events,
                    Error = "Invalid state or command.",
                };
            }

            if (string.Equals(inputState.Status, "ended", StringComparison.Ordinal) &&
                command.Type != GameCommandType.RESTART_GAME &&
                command.Type != GameCommandType.LOAD_MAP)
            {
                return new GameReduceResult { State = inputState, Events = events };
            }

            GameState state = CloneState(inputState);
            int seedInt = unchecked((int)state.RngSeed);
            var rng = new DeterministicRng(seedInt + 1);
            int nextRngSeed = DeterministicRng.AdvanceSeed(seedInt);

            switch (command.Type)
            {
                case GameCommandType.LOAD_MAP:
                {
                    // If MapDefinition is provided without a prebuilt Board, preserve existing board unless caller supplies one.
                    var fresh = CreateInitialGameState(state.GameId, state.Board, null, seedInt);
                    fresh.HostOptions = CloneHostOptions(state.HostOptions);
                    return new GameReduceResult { State = fresh, Events = events };
                }

                case GameCommandType.REORDER_SEATS:
                {
                    if (command.NewSeatOrder == null || command.NewSeatOrder.Count == 0)
                    {
                        return new GameReduceResult { State = state, Events = events };
                    }

                    state.SeatOrder = new List<string>(command.NewSeatOrder);
                    state.TurnOrder = new List<string>(command.NewSeatOrder);
                    for (int idx = 0; idx < command.NewSeatOrder.Count; idx++)
                    {
                        string pid = command.NewSeatOrder[idx];
                        if (state.Players.TryGetValue(pid, out var p))
                        {
                            p.SeatIndex = idx;
                        }
                    }
                    state.ActionLog.Add(MakeLog(LogCategory.system, "Host rearranged seat order."));
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.SET_HOST_OPTION:
                {
                    if (command.Options != null)
                    {
                        MergeHostOptions(state.HostOptions, command.Options);
                        if (!state.Clock.StartedAtRoll)
                        {
                            int secs = state.HostOptions.ClockLengthMinutes * 60;
                            state.Clock.TotalSeconds = secs;
                            state.Clock.RemainingSeconds = secs;
                        }
                        state.ActionLog.Add(MakeLog(LogCategory.system, "Host options updated."));
                    }
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.START_GAME:
                {
                    return HandleStartGame(state, rng, nextRngSeed, events);
                }

                case GameCommandType.SETUP_ROLL:
                {
                    if (state.Phase == GamePhase.SETUP || state.Phase == GamePhase.LOBBY)
                    {
                        return HandleStartGame(state, rng, nextRngSeed, events);
                    }
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.CLOCK_TICK:
                {
                    return HandleClockTick(state, rng, events);
                }

                case GameCommandType.PAUSE_GAME:
                {
                    state.Status = "paused";
                    state.Clock.IsRunning = false;
                    state.ActionLog.Add(MakeLog(LogCategory.system, "Game paused by Host."));
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.RESUME_GAME:
                {
                    state.Status = "playing";
                    state.Clock.IsRunning = state.Clock.StartedAtRoll;
                    state.ActionLog.Add(MakeLog(LogCategory.system, "Game resumed."));
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.SKIP_TURN_CONSUME:
                {
                    if (!state.Players.TryGetValue(state.ActivePlayerId, out var p) || p.SkipCounter <= 0)
                    {
                        return new GameReduceResult { State = state, Events = events };
                    }

                    p.SkipCounter -= 1;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.system,
                        $"{p.Name}'s turn is skipped! ({p.SkipCounter} remaining skip counter).",
                        p.Id));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.SkipConsumed,
                        PlayerId = p.Id,
                        Message = $"{p.Name} skipped turn ({p.SkipCounter} remaining).",
                    });

                    return AdvanceTurn(state, events);
                }

                case GameCommandType.ROLL_DIE:
                {
                    if (!state.Players.TryGetValue(state.ActivePlayerId, out var activePlayer))
                    {
                        return new GameReduceResult { State = state, Events = events };
                    }

                    if (activePlayer.SkipCounter > 0)
                    {
                        return Reduce(inputState, new GameCommand { Type = GameCommandType.SKIP_TURN_CONSUME });
                    }

                    if (activePlayer.PendingTileTrigger.HasValue)
                    {
                        int pendingPos = activePlayer.PendingTileTrigger.Value;
                        activePlayer.PendingTileTrigger = null;
                        if (pendingPos == activePlayer.Position &&
                            state.Board?.Spaces != null &&
                            pendingPos >= 0 &&
                            pendingPos < state.Board.Spaces.Count)
                        {
                            SpaceKind pendingKind = state.Board.Spaces[pendingPos].Kind;
                            if (pendingKind == SpaceKind.pagsubok || pendingKind == SpaceKind.kapalaran)
                            {
                                activePlayer.CardsPlayedThisTurn = 0;
                                state.Clock.IsRunning = true;
                                state.Clock.StartedAtRoll = true;
                                state.RngSeed = nextRngSeed;
                                state.ActionLog.Add(MakeLog(
                                    LogCategory.system,
                                    $"✨ Displaced tile effect triggered on {activePlayer.Name}'s turn at space {pendingPos}.",
                                    activePlayer.Id));
                                var displacedMove = new MoveResolution
                                {
                                    FromPosition = pendingPos,
                                    ToPosition = pendingPos,
                                    Path = new List<int> { pendingPos },
                                    CrossedGateIds = new List<string>(),
                                    TriggeredSpaceKind = pendingKind,
                                };
                                return ResolveLandingSpace(state, displacedMove, rng, events);
                            }
                        }
                    }

                    int roll = rng.NextDieRoll();
                    var moveRes = ResolveMove(state.Board, state.GateUnlockedState, activePlayer.Position, roll, 1);

                    state.ActionLog.Add(MakeLog(
                        LogCategory.roll,
                        $"{activePlayer.Name} rolled a {roll}! Moving from space {activePlayer.Position} to space {moveRes.ToPosition}.",
                        activePlayer.Id));

                    int fromPos = activePlayer.Position;
                    activePlayer.Position = moveRes.ToPosition;
                    activePlayer.CardsPlayedThisTurn = 0;
                    activePlayer.PendingTileTrigger = null;

                    if (activePlayer.Role == PlayerRole.anino && state.Board?.GuardianGateSpaces != null)
                    {
                        bool passedGate = state.Board.GuardianGateSpaces.Any(
                            gs => gs.Index > fromPos && gs.Index <= moveRes.ToPosition);
                        if (passedGate)
                        {
                            activePlayer.HauntUses += 1;
                            state.ActionLog.Add(MakeLog(
                                LogCategory.haunt,
                                $"[Private to Anino] You crossed a guardian gate and gained 1 Haunt power use! (Total: {activePlayer.HauntUses})",
                                activePlayer.Id,
                                true));
                        }
                    }

                    state.LastRoll = roll;
                    state.PendingMovementPath = moveRes.Path;
                    state.Clock.IsRunning = true;
                    state.Clock.StartedAtRoll = true;
                    state.RngSeed = nextRngSeed;

                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.DieRolled,
                        PlayerId = activePlayer.Id,
                        DieValue = roll,
                        FromPosition = fromPos,
                        ToPosition = moveRes.ToPosition,
                    });

                    if (moveRes.ToPosition != fromPos)
                    {
                        events.Add(new GamePresentationEvent
                        {
                            Type = PresentationEventType.PawnStepped,
                            PlayerId = activePlayer.Id,
                            FromPosition = fromPos,
                            ToPosition = moveRes.ToPosition,
                        });
                    }

                    return ResolveLandingSpace(state, moveRes, rng, events);
                }

                case GameCommandType.STEP_MOVEMENT:
                {
                    // If already resolved during ROLL_DIE, clear path and return current state.
                    state.PendingMovementPath.Clear();
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.SUBMIT_GATE_ANSWER:
                {
                    return HandleSubmitGateAnswer(state, command, rng, nextRngSeed, events);
                }

                case GameCommandType.CONFIRM_HOST_GATE_ANSWER:
                {
                    return HandleConfirmHostGateAnswer(state, command, rng, nextRngSeed, events);
                }

                case GameCommandType.ACKNOWLEDGE_GATE_TIMEOUT:
                {
                    var attempt = state.ActiveGateAttempt;
                    if (attempt == null) return new GameReduceResult { State = state, Events = events };

                    var card = attempt.PahiwatigCard;
                    if (card != null)
                    {
                        var pool = new List<int>(state.Decks.Pahiwatig) { card.Id };
                        state.Decks.Pahiwatig = DeterministicRng.Shuffle(pool, rng);
                    }

                    state.Phase = GamePhase.CARD_WINDOW;
                    state.ActiveGateAttempt = null;
                    state.RngSeed = nextRngSeed;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.gate,
                        $"⌛ Naubos ang oras sa Guardian Gate {attempt.GateOrder}! Clue: \"{card?.PrintedQuestion}\". Nananatiling nakakandado ang pintuan. Subukan muli sa susunod na turno.",
                        state.ActivePlayerId));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.CardSpotlightClosed,
                        PlayerId = state.ActivePlayerId,
                        GateId = attempt.GateId,
                        GateOrder = attempt.GateOrder,
                        Success = false,
                    });

                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.CONFIRM_PAGSUBOK_ANSWER:
                {
                    return HandleConfirmPagsubokAnswer(state, command, events);
                }

                case GameCommandType.SUBMIT_HULING_HAMON_ANSWER:
                {
                    return HandleSubmitHulingHamonAnswer(state, command, events);
                }

                case GameCommandType.SUBMIT_CHALLENGE_ANSWER:
                {
                    string cleanText = command.AnswerText?.Trim() ?? string.Empty;
                    if (string.IsNullOrEmpty(cleanText))
                    {
                        return new GameReduceResult { State = state, Events = events };
                    }

                    state.Players.TryGetValue(state.ActivePlayerId ?? string.Empty, out var activePlayer);
                    string rawSender = !string.IsNullOrEmpty(command.SenderName)
                        ? command.SenderName
                        : (activePlayer?.Name ?? "Adventurer");
                    string senderName = rawSender.EndsWith(" (Bot)", StringComparison.OrdinalIgnoreCase)
                        ? rawSender.Substring(0, rawSender.Length - 6).TrimEnd()
                        : rawSender;

                    if (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null)
                    {
                        state.ActivePagsubok.SubmittedAnswerText = cleanText;
                        state.ActivePagsubok.SubmittedByPlayerName = senderName;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.challenge,
                            $"📝 {senderName} answered Pagsubok: \"{cleanText}\"",
                            activePlayer?.Id));
                    }
                    else if (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null)
                    {
                        state.ActiveHulingHamon.SubmittedAnswerText = cleanText;
                        state.ActiveHulingHamon.SubmittedByPlayerName = senderName;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.challenge,
                            $"📝 {senderName} answered Huling Hamon: \"{cleanText}\"",
                            activePlayer?.Id));
                    }

                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.PLAY_BIYAYA:
                {
                    return HandlePlayBiyaya(state, command, rng, nextRngSeed, events);
                }

                case GameCommandType.USE_HAUNT:
                {
                    return HandleUseHaunt(state, command, events);
                }

                case GameCommandType.PLAY_SANGGA:
                {
                    return HandlePlaySangga(state, command, rng, nextRngSeed, events);
                }

                case GameCommandType.DECLINE_SANGGA:
                {
                    return HandleDeclineSangga(state, rng, events);
                }

                case GameCommandType.USE_HULI:
                {
                    return HandleUseHuli(state, command, events);
                }

                case GameCommandType.END_TURN:
                {
                    return AdvanceTurn(state, events);
                }

                case GameCommandType.RETRY_GATE_AT_START:
                {
                    return HandleRetryGateAtStart(state, events);
                }

                case GameCommandType.SET_PLAYER_AS_BOT:
                {
                    if (string.IsNullOrEmpty(command.PlayerId) || !state.Players.TryGetValue(command.PlayerId, out var target))
                    {
                        return new GameReduceResult { State = state, Events = events };
                    }
                    target.IsBot = true;
                    target.ConnectionStatus = target.ConnectionStatus == PlayerConnectionStatus.left
                        ? PlayerConnectionStatus.left
                        : PlayerConnectionStatus.disconnected;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.system,
                        $"🤖 Host replaced {target.Name} [{target.RejoinCode}] with a Companion Bot.",
                        target.Id));
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.KICK_PLAYER:
                case GameCommandType.REMOVE_PLAYER_FROM_BOARD:
                {
                    return HandleRemovePlayer(state, command.PlayerId, events);
                }

                case GameCommandType.MARK_PLAYER_CONNECTION:
                {
                    if (string.IsNullOrEmpty(command.PlayerId) ||
                        !state.Players.TryGetValue(command.PlayerId, out var target) ||
                        !command.Status.HasValue ||
                        target.ConnectionStatus == command.Status.Value)
                    {
                        return new GameReduceResult { State = state, Events = events };
                    }

                    var prevStatus = target.ConnectionStatus;
                    target.ConnectionStatus = command.Status.Value;
                    target.DisconnectedAt = command.DisconnectedAt;

                    string statusMsg = null;
                    if (command.Status.Value == PlayerConnectionStatus.left)
                    {
                        statusMsg = $"🚪 {target.Name} [{target.RejoinCode}] exited the match.";
                    }
                    else if (command.Status.Value == PlayerConnectionStatus.disconnected)
                    {
                        statusMsg = $"⚠️ {target.Name} [{target.RejoinCode}] disconnected past the 60s grace window.";
                    }
                    else if (command.Status.Value == PlayerConnectionStatus.connected && prevStatus != PlayerConnectionStatus.grace_period)
                    {
                        statusMsg = $"✅ {target.Name} [{target.RejoinCode}] reconnected to the match.";
                    }

                    if (!string.IsNullOrEmpty(statusMsg))
                    {
                        state.ActionLog.Add(MakeLog(LogCategory.system, statusMsg, target.Id));
                    }

                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.REPLACE_PLAYER_IDENTITY:
                {
                    if (string.IsNullOrEmpty(command.PlayerId) ||
                        !state.Players.TryGetValue(command.PlayerId, out var target) ||
                        command.NewUser == null)
                    {
                        return new GameReduceResult { State = state, Events = events };
                    }

                    string cleanPrevName = target.Name.EndsWith(" (Bot)", StringComparison.OrdinalIgnoreCase)
                        ? target.Name.Substring(0, target.Name.Length - 6).TrimEnd()
                        : target.Name;
                    string displayName = !string.IsNullOrWhiteSpace(command.NewUser.Name)
                        ? command.NewUser.Name.Trim()
                        : cleanPrevName;

                    target.Name = displayName;
                    if (!string.IsNullOrEmpty(command.NewUser.Avatar)) target.Avatar = command.NewUser.Avatar;
                    target.IsBot = false;
                    target.ConnectionStatus = PlayerConnectionStatus.connected;
                    target.DisconnectedAt = null;
                    target.ControlledByUserId = command.NewUser.Id;

                    state.ActionLog.Add(MakeLog(
                        LogCategory.system,
                        $"🔑 {displayName} rejoined and reclaimed seat [{target.RejoinCode}] after player vote approval!",
                        target.Id));
                    return new GameReduceResult { State = state, Events = events };
                }

                case GameCommandType.RESTART_GAME:
                {
                    var preserved = new List<PlayerState>();
                    for (int idx = 0; idx < state.SeatOrder.Count; idx++)
                    {
                        string pid = state.SeatOrder[idx];
                        if (state.Players.TryGetValue(pid, out var p))
                        {
                            preserved.Add(new PlayerState
                            {
                                Id = p.Id,
                                Name = p.Name,
                                Avatar = p.Avatar,
                                Color = p.Color,
                                IsBot = p.IsBot,
                                SeatIndex = idx,
                                ControlledByUserId = p.ControlledByUserId,
                                ConnectionStatus = p.ConnectionStatus,
                            });
                        }
                    }

                    var fresh = CreateInitialGameState(state.GameId, state.Board, preserved, nextRngSeed);
                    fresh.HostOptions = CloneHostOptions(state.HostOptions);
                    return Reduce(fresh, new GameCommand { Type = GameCommandType.START_GAME });
                }

                default:
                    return new GameReduceResult { State = state, Events = events };
            }
        }

        private static GameReduceResult HandleStartGame(
            GameState state,
            DeterministicRng rng,
            int nextRngSeed,
            List<GamePresentationEvent> events)
        {
            var playerIds = new List<string>(state.SeatOrder);
            if (playerIds.Count == 0)
            {
                return new GameReduceResult { State = state, Events = events, Error = "No players in seat order." };
            }

            int aninoIndex = rng.NextInt(playerIds.Count);
            string aninoId = playerIds[aninoIndex];

            var sumpas = DeterministicRng.Shuffle(
                CardsDatabase.SumpaCards.Select(s => s.Identity).ToList(),
                rng);

            var shuffledKapalaran = DeterministicRng.Shuffle(
                CardsDatabase.KapalaranCards
                    .Where(c => !(c.IsDisabled ?? false) &&
                                (!state.HostOptions.KapalaransEnabled.TryGetValue(c.Id, out bool en) || en))
                    .Select(c => c.Id)
                    .ToList(),
                rng);

            var shuffledPahiwatig = DeterministicRng.Shuffle(
                CardsDatabase.PahiwatigCards
                    .Where(c => !state.HostOptions.PahiwatigsEnabled.TryGetValue(c.Id, out bool en) || en)
                    .Select(c => c.Id)
                    .ToList(),
                rng);

            var shuffledPagsubok = DeterministicRng.Shuffle(
                CardsDatabase.PagsubokCards.Select(c => c.Id).ToList(),
                rng);

            var shuffledHulingHamon = DeterministicRng.Shuffle(
                CardsDatabase.HulingHamonCards.Select(c => c.Id).ToList(),
                rng);

            var biyayaPool = new List<BiyayaCardId>();
            foreach (var id in AllBiyayaIds)
            {
                if (!state.HostOptions.BiyayasEnabled.TryGetValue(id, out bool en) || en)
                {
                    biyayaPool.Add(id);
                    biyayaPool.Add(id);
                    biyayaPool.Add(id);
                }
            }
            var shuffledBiyaya = DeterministicRng.Shuffle(biyayaPool, rng);

            var usedCodes = new HashSet<string>();
            for (int idx = 0; idx < playerIds.Count; idx++)
            {
                string pid = playerIds[idx];
                var p = state.Players[pid];
                bool isAnino = pid == aninoId;
                string code = !string.IsNullOrEmpty(p.RejoinCode) ? p.RejoinCode : GenerateSeatRejoinCode(idx, rng);
                while (usedCodes.Contains(code))
                {
                    code = GenerateSeatRejoinCode(idx, rng);
                }
                usedCodes.Add(code);

                p.RejoinCode = code;
                p.ConnectionStatus = p.ConnectionStatus ?? PlayerConnectionStatus.connected;
                p.Role = isAnino ? PlayerRole.anino : PlayerRole.aninag;
                p.Sumpa = sumpas[idx % sumpas.Count];
                p.HasHuli = true;
                p.HuliUsed = false;
                p.BiyayaHand = new List<BiyayaCardId>();
                p.Position = 0;
                p.SkipCounter = 0;
                p.HauntUses = 0;
                p.PendingTileTrigger = null;
                p.CardsPlayedThisTurn = 0;
                p.ExtraTurnPending = false;
                p.IsExtraTurn = false;
            }

            int highestRoll = -1;
            var tiedHighestPlayers = new List<string>();
            var rollResults = new Dictionary<string, int>();

            foreach (string pid in playerIds)
            {
                int r = rng.NextDieRoll();
                rollResults[pid] = r;
                if (r > highestRoll)
                {
                    highestRoll = r;
                    tiedHighestPlayers.Clear();
                    tiedHighestPlayers.Add(pid);
                }
                else if (r == highestRoll)
                {
                    tiedHighestPlayers.Add(pid);
                }
            }

            string highestPlayerId = tiedHighestPlayers.Count > 0
                ? tiedHighestPlayers[rng.NextInt(tiedHighestPlayers.Count)]
                : playerIds[0];

            int startIdx = playerIds.IndexOf(highestPlayerId);
            var rotatedTurnOrder = new List<string>(playerIds.Count);
            for (int i = 0; i < playerIds.Count; i++)
            {
                rotatedTurnOrder.Add(playerIds[(startIdx + i) % playerIds.Count]);
            }

            state.Status = "playing";
            state.Phase = GamePhase.TURN_START;
            state.TurnOrder = rotatedTurnOrder;
            state.ActivePlayerId = rotatedTurnOrder[0];
            state.CurrentTurnOrderIndex = 0;
            state.RoundNumber = 1;
            state.TurnDirection = 1;
            state.Decks.Kapalaran = shuffledKapalaran;
            state.Decks.Pahiwatig = shuffledPahiwatig;
            state.Decks.Pagsubok = shuffledPagsubok;
            state.Decks.HulingHamon = shuffledHulingHamon;
            state.Decks.Biyaya = shuffledBiyaya;
            int totalSecs = state.HostOptions.ClockLengthMinutes * 60;
            state.Clock.TotalSeconds = totalSecs;
            state.Clock.RemainingSeconds = totalSecs;
            state.Clock.IsRunning = false;
            state.Clock.StartedAtRoll = false;
            state.RngSeed = nextRngSeed;

            string rejoinSummary = string.Join(", ", playerIds.Select(pid => $"{state.Players[pid].Name} [{state.Players[pid].RejoinCode}]"));
            string rollSummary = string.Join(", ", playerIds.Select(pid => $"{state.Players[pid].Name} rolled {rollResults[pid]}"));

            state.ActionLog.Add(MakeLog(LogCategory.system, $"The journey begins! Rejoin IDs assigned: {rejoinSummary}."));
            state.ActionLog.Add(MakeLog(LogCategory.roll, $"Setup rolls: {rollSummary}. {state.Players[highestPlayerId].Name} takes the first turn!"));

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.TurnChanged,
                PlayerId = state.ActivePlayerId,
                Message = $"{state.Players[state.ActivePlayerId].Name} takes the first turn.",
            });

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleClockTick(
            GameState state,
            DeterministicRng rng,
            List<GamePresentationEvent> events)
        {
            if (!string.Equals(state.Status, "playing", StringComparison.Ordinal))
            {
                return new GameReduceResult { State = state, Events = events };
            }

            if (state.Clock.IsRunning)
            {
                int newSec = Math.Max(0, state.Clock.RemainingSeconds - 1);
                if (newSec == 0)
                {
                    var anino = state.Players.Values.FirstOrDefault(p => p.Role == PlayerRole.anino);
                    state.Status = "ended";
                    state.Phase = GamePhase.GAME_OVER;
                    state.Clock.RemainingSeconds = 0;
                    state.Clock.IsRunning = false;
                    state.Winner = new GameWinner
                    {
                        PlayerId = anino?.Id ?? "unknown",
                        PlayerName = anino?.Name ?? "Anino",
                        Role = PlayerRole.anino,
                        Reason = WinnerReason.anino_clock_timeout,
                        Description = $"The {state.HostOptions.ClockLengthMinutes}-minute clock expired! The Anino successfully ran out the time and consumed the Diwa in darkness.",
                    };
                    state.ActionLog.Add(MakeLog(LogCategory.system, "⏳ TIME EXPIRED! The Anino has prevailed and consumed the Diwa!"));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.GameEnded,
                        PlayerId = state.Winner.PlayerId,
                        WinnerReason = WinnerReason.anino_clock_timeout,
                        Message = state.Winner.Description,
                    });
                    return new GameReduceResult { State = state, Events = events };
                }

                state.Clock.RemainingSeconds = newSec;
            }

            if (state.SanggaWindow != null)
            {
                state.SanggaWindow.TimeoutMs = Math.Max(0, state.SanggaWindow.TimeoutMs - 1000);
                if (state.SanggaWindow.TimeoutMs <= 0)
                {
                    state.ActionLog.Add(MakeLog(
                        LogCategory.card,
                        "⌛ Sangga reaction window expired — threat takes effect."));
                    return HandleDeclineSangga(state, rng, events);
                }
            }

            if (state.Phase == GamePhase.SPACE_RESOLUTION &&
                state.ActivePagsubok != null &&
                string.IsNullOrEmpty(state.ActivePagsubok.SubmittedAnswerText))
            {
                if (state.ActivePagsubok.RemainingSec > 0)
                {
                    state.ActivePagsubok.RemainingSec -= 1;
                    if (state.ActivePagsubok.RemainingSec == 0)
                    {
                        state.ActivePagsubok.HasTimedOut = true;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.challenge,
                            $"⌛ Naubos ang oras sa Pagsubok! Tanong: \"{state.ActivePagsubok.Card?.Prompt}\" — Pindutin ang patuloy o kumpirmahin ng GM upang magpatuloy."));
                    }
                }
            }

            if (state.Phase == GamePhase.GATE_DEDUCTION &&
                state.ActiveGateAttempt != null &&
                !(state.ActiveGateAttempt.AwaitingHostConfirmation ?? false))
            {
                if (state.ActiveGateAttempt.RemainingSec > 0)
                {
                    state.ActiveGateAttempt.RemainingSec -= 1;
                    if (state.ActiveGateAttempt.RemainingSec == 0)
                    {
                        state.ActiveGateAttempt.HasTimedOut = true;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.gate,
                            $"⌛ Naubos ang oras para sa Pahiwatig deduction! Clue: \"{state.ActiveGateAttempt.PahiwatigCard?.PrintedQuestion}\". Pindutin ang patuloy upang magpatuloy."));
                    }
                }
            }

            if (state.Phase == GamePhase.FINAL_CHALLENGE &&
                state.ActiveHulingHamon != null &&
                string.IsNullOrEmpty(state.ActiveHulingHamon.SubmittedAnswerText))
            {
                if (state.ActiveHulingHamon.RemainingSec > 0)
                {
                    state.ActiveHulingHamon.RemainingSec -= 1;
                    if (state.ActiveHulingHamon.RemainingSec == 0)
                    {
                        state.ActiveHulingHamon.HasTimedOut = true;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.challenge,
                            "⌛ Naubos ang oras sa Huling Hamon! Pindutin ang patuloy upang manatili sa bungad ng Aetherya."));
                    }
                }
            }

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleSubmitGateAnswer(
            GameState state,
            GameCommand command,
            DeterministicRng rng,
            int nextRngSeed,
            List<GamePresentationEvent> events)
        {
            var attempt = state.ActiveGateAttempt;
            if (attempt == null) return new GameReduceResult { State = state, Events = events };

            var card = attempt.PahiwatigCard;
            var activePlayer = state.Players[state.ActivePlayerId];
            PlayerState nominatedPlayer = null;
            if (!string.IsNullOrEmpty(command.NominatedPlayerId))
            {
                state.Players.TryGetValue(command.NominatedPlayerId, out nominatedPlayer);
            }

            string cleanAnswerText = command.AnswerText?.Trim() ?? string.Empty;
            bool needsManualReview =
                (command.RequireGMConfirmation ?? false) ||
                card == null ||
                !string.Equals(card.KeyStatus, "tagged", StringComparison.Ordinal) ||
                !card.AnswerKey.HasValue ||
                nominatedPlayer == null;

            if (needsManualReview)
            {
                if (nominatedPlayer == null && string.IsNullOrEmpty(cleanAnswerText))
                {
                    return new GameReduceResult { State = state, Events = events };
                }

                var summaryParts = new List<string>();
                if (nominatedPlayer != null) summaryParts.Add($"Nominated: {nominatedPlayer.Name}");
                if (!string.IsNullOrEmpty(cleanAnswerText)) summaryParts.Add($"Answer: \"{cleanAnswerText}\"");

                state.Phase = GamePhase.GATE_DEDUCTION;
                attempt.NominatedPlayerId = nominatedPlayer?.Id ?? attempt.NominatedPlayerId;
                attempt.SubmittedAnswerText = !string.IsNullOrEmpty(cleanAnswerText) ? cleanAnswerText : attempt.SubmittedAnswerText;
                attempt.SubmittedByPlayerId = activePlayer.Id;
                attempt.AwaitingHostConfirmation = true;

                state.ActionLog.Add(MakeLog(
                    LogCategory.gate,
                    $"📝 {activePlayer.Name} submitted Pahiwatig answer ({string.Join(" · ", summaryParts)}) — awaiting GM/Host confirmation.",
                    activePlayer.Id));

                return new GameReduceResult { State = state, Events = events };
            }

            bool isCorrect = nominatedPlayer.Sumpa == card.AnswerKey.Value;
            var pool = new List<int>(state.Decks.Pahiwatig) { card.Id };
            state.Decks.Pahiwatig = DeterministicRng.Shuffle(pool, rng);
            state.Phase = GamePhase.CARD_WINDOW;
            state.ActiveGateAttempt = null;
            state.RngSeed = nextRngSeed;

            if (isCorrect)
            {
                state.GateUnlockedState[attempt.GateId] = true;
                state.ActionLog.Add(MakeLog(
                    LogCategory.gate,
                    $"✨ TAMA! Clue: \"{card.PrintedQuestion}\" — Sagot: {card.AnswerKey.Value} (Nominated: {nominatedPlayer.Name}) — Guardian Gate {attempt.GateOrder} opens permanently for ALL players!",
                    activePlayer.Id));

                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.GateUnlocked,
                    PlayerId = activePlayer.Id,
                    TargetPlayerId = nominatedPlayer.Id,
                    GateId = attempt.GateId,
                    GateOrder = attempt.GateOrder,
                    Success = true,
                });
            }
            else
            {
                state.ActionLog.Add(MakeLog(
                    LogCategory.gate,
                    $"❌ MALI! Clue: \"{card.PrintedQuestion}\" — Nominated: {nominatedPlayer.Name} was NOT the correct answer. Guardian Gate {attempt.GateOrder} remains locked. No penalty: retry on next turn.",
                    activePlayer.Id));
            }

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.CardSpotlightClosed,
                PlayerId = activePlayer.Id,
                GateId = attempt.GateId,
                GateOrder = attempt.GateOrder,
                Success = isCorrect,
            });

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleConfirmHostGateAnswer(
            GameState state,
            GameCommand command,
            DeterministicRng rng,
            int nextRngSeed,
            List<GamePresentationEvent> events)
        {
            var attempt = state.ActiveGateAttempt;
            if (attempt == null) return new GameReduceResult { State = state, Events = events };

            var card = attempt.PahiwatigCard;
            if (card != null)
            {
                var pool = new List<int>(state.Decks.Pahiwatig) { card.Id };
                state.Decks.Pahiwatig = DeterministicRng.Shuffle(pool, rng);
            }

            PlayerState nominated = null;
            if (!string.IsNullOrEmpty(attempt.NominatedPlayerId))
            {
                state.Players.TryGetValue(attempt.NominatedPlayerId, out nominated);
            }

            var parts = new List<string>();
            if (nominated != null) parts.Add($"Nominated: {nominated.Name}");
            if (!string.IsNullOrEmpty(attempt.SubmittedAnswerText)) parts.Add($"\"{attempt.SubmittedAnswerText}\"");
            string detailSuffix = parts.Count > 0 ? $" ({string.Join(" · ", parts)})" : string.Empty;

            bool isCorrect = command.IsCorrect ?? false;
            state.Phase = GamePhase.CARD_WINDOW;
            state.ActiveGateAttempt = null;
            state.RngSeed = nextRngSeed;

            if (isCorrect)
            {
                state.GateUnlockedState[attempt.GateId] = true;
                state.ActionLog.Add(MakeLog(
                    LogCategory.gate,
                    $"✨ Host confirmed: TAMA! Clue: \"{card?.PrintedQuestion ?? "Pahiwatig"}\"{detailSuffix} — Guardian Gate {attempt.GateOrder} opens permanently for ALL players!"));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.GateUnlocked,
                    PlayerId = state.ActivePlayerId,
                    GateId = attempt.GateId,
                    GateOrder = attempt.GateOrder,
                    Success = true,
                });
            }
            else
            {
                state.ActionLog.Add(MakeLog(
                    LogCategory.gate,
                    $"❌ Host confirmed: MALI! Clue: \"{card?.PrintedQuestion ?? "Pahiwatig"}\"{detailSuffix} — Guardian Gate {attempt.GateOrder} remains locked. Retry next turn."));
            }

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.CardSpotlightClosed,
                PlayerId = state.ActivePlayerId,
                GateId = attempt.GateId,
                GateOrder = attempt.GateOrder,
                Success = isCorrect,
            });

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleConfirmPagsubokAnswer(
            GameState state,
            GameCommand command,
            List<GamePresentationEvent> events)
        {
            if (!state.Players.TryGetValue(state.ActivePlayerId, out var activePlayer) ||
                state.ActivePagsubok == null)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            var pagsubokCard = state.ActivePagsubok.Card;
            bool isCorrect = command.IsCorrect ?? false;
            state.Phase = GamePhase.CARD_WINDOW;
            state.ActivePagsubok = null;

            if (isCorrect)
            {
                if (state.Decks.Biyaya.Count == 0)
                {
                    state.ActionLog.Add(MakeLog(
                        LogCategory.challenge,
                        $"🎯 Pagsubok naipasa! Tanong: \"{pagsubokCard?.Prompt}\" — Wastong Sagot: \"{pagsubokCard?.SampleAnswer}\" — {activePlayer.Name} answered correctly, ngunit walang natitirang Biyaya card sa deck.",
                        activePlayer.Id));
                }
                else
                {
                    var drawnBiyaya = state.Decks.Biyaya[0];
                    state.Decks.Biyaya.RemoveAt(0);
                    activePlayer.BiyayaHand.Add(drawnBiyaya);

                    state.ActionLog.Add(MakeLog(
                        LogCategory.challenge,
                        $"🎯 Pagsubok naipasa! Tanong: \"{pagsubokCard?.Prompt}\" — Wastong Sagot: \"{pagsubokCard?.SampleAnswer}\" — {activePlayer.Name} answered correctly and drew a secret Biyaya card!",
                        activePlayer.Id));
                    state.AuditLog.Add(MakeAudit("DRAW_BIYAYA", $"{activePlayer.Name} drew {drawnBiyaya} from Pagsubok"));

                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.CardDrawn,
                        PlayerId = activePlayer.Id,
                        CardId = drawnBiyaya.ToString(),
                        CardCategory = "biyaya",
                    });
                }
            }
            else
            {
                state.ActionLog.Add(MakeLog(
                    LogCategory.challenge,
                    $"⌛ Pagsubok nabigo o naubos ang oras! Tanong: \"{pagsubokCard?.Prompt}\" — Wastong Sagot: \"{pagsubokCard?.SampleAnswer}\". Walang parusa.",
                    activePlayer.Id));
            }

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.CardSpotlightClosed,
                PlayerId = activePlayer.Id,
                CardId = pagsubokCard?.Id,
                CardCategory = "pagsubok",
                Success = isCorrect,
            });

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleSubmitHulingHamonAnswer(
            GameState state,
            GameCommand command,
            List<GamePresentationEvent> events)
        {
            if (!state.Players.TryGetValue(state.ActivePlayerId, out var activePlayer))
            {
                return new GameReduceResult { State = state, Events = events };
            }

            var hamonCard = state.ActiveHulingHamon?.Card;
            bool isCorrect = command.IsCorrect ?? false;

            if (isCorrect)
            {
                state.Status = "ended";
                state.Phase = GamePhase.GAME_OVER;
                state.Clock.IsRunning = false;
                state.ActiveHulingHamon = null;
                state.Winner = new GameWinner
                {
                    PlayerId = activePlayer.Id,
                    PlayerName = activePlayer.Name,
                    Role = activePlayer.Role,
                    Reason = WinnerReason.huling_hamon,
                    Description = $"{activePlayer.nameOrFallback()} correctly answered the Huling Hamon at Aetherya, restoring the sacred Diwa! Victory is achieved!",
                };
                state.Winner.Description = $"{activePlayer.Name} correctly answered the Huling Hamon at Aetherya, restoring the sacred Diwa! Victory is achieved!";

                state.ActionLog.Add(MakeLog(
                    LogCategory.system,
                    $"🏆 TAGUMPAY! Huling Hamon: \"{hamonCard?.Prompt ?? "Huling Hamon"}\" — Sagot: \"{hamonCard?.SampleAnswer ?? string.Empty}\" — {activePlayer.Name} correctly completed the HULING HAMON at Aetherya and restored the Diwa!",
                    activePlayer.Id));

                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.GameEnded,
                    PlayerId = activePlayer.Id,
                    WinnerReason = WinnerReason.huling_hamon,
                    Success = true,
                    Message = state.Winner.Description,
                });
            }
            else
            {
                state.Phase = GamePhase.CARD_WINDOW;
                state.ActiveHulingHamon = null;
                state.ActionLog.Add(MakeLog(
                    LogCategory.challenge,
                    $"❌ Huling Hamon hindi naipasa! Tanong: \"{hamonCard?.Prompt ?? "Huling Hamon"}\" — Wastong Sagot: \"{hamonCard?.SampleAnswer ?? string.Empty}\". Manatili sa bungad ng Aetherya at sumubok muli sa susunod na turno.",
                    activePlayer.Id));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.CardSpotlightClosed,
                    PlayerId = activePlayer.Id,
                    CardId = hamonCard?.Id,
                    CardCategory = "huling_hamon",
                    Success = false,
                });
            }

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandlePlayBiyaya(
            GameState state,
            GameCommand command,
            DeterministicRng rng,
            int nextRngSeed,
            List<GamePresentationEvent> events)
        {
            if (!state.Players.TryGetValue(state.ActivePlayerId, out var activePlayer) ||
                !command.CardId.HasValue)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            if (activePlayer.CardsPlayedThisTurn >= state.HostOptions.CardsPerTurnLimit)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            var cardId = command.CardId.Value;
            int handIndex = activePlayer.BiyayaHand.IndexOf(cardId);
            if (handIndex == -1) return new GameReduceResult { State = state, Events = events };

            if (cardId == BiyayaCardId.SANGGA)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            if (cardId == BiyayaCardId.ISA_PA &&
                ((activePlayer.IsExtraTurn ?? false) || (activePlayer.ExtraTurnPending ?? false)))
            {
                return new GameReduceResult { State = state, Events = events };
            }

            PlayerState targetPlayer = null;
            if (cardId == BiyayaCardId.PALIT_ANYO || cardId == BiyayaCardId.HATAK)
            {
                if (string.IsNullOrEmpty(command.TargetPlayerId) ||
                    !state.Players.TryGetValue(command.TargetPlayerId, out targetPlayer) ||
                    targetPlayer.Id == activePlayer.Id)
                {
                    return new GameReduceResult
                    {
                        State = state,
                        Events = events,
                        Error = "Select a valid target adventurer."
                    };
                }

                var currentSpace = state.Board?.Spaces != null && activePlayer.Position < state.Board.Spaces.Count
                    ? state.Board.Spaces[activePlayer.Position]
                    : null;
                var targetSpace = state.Board?.Spaces != null && targetPlayer.Position < state.Board.Spaces.Count
                    ? state.Board.Spaces[targetPlayer.Position]
                    : null;

                if (currentSpace == null || targetSpace == null || currentSpace.RealmIndex != targetSpace.RealmIndex)
                {
                    return new GameReduceResult
                    {
                        State = state,
                        Events = events,
                        Error = "Target must be another adventurer in the same realm."
                    };
                }
            }

            activePlayer.BiyayaHand.RemoveAt(handIndex);
            activePlayer.CardsPlayedThisTurn += 1;

            var biyayaPool = new List<BiyayaCardId>(state.Decks.Biyaya) { cardId };
            state.Decks.Biyaya = DeterministicRng.Shuffle(biyayaPool, rng);
            state.AuditLog.Add(MakeAudit("PLAY_BIYAYA", $"{activePlayer.Name} played {cardId}"));
            state.RngSeed = nextRngSeed;

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.CardPlayed,
                PlayerId = activePlayer.Id,
                TargetPlayerId = targetPlayer?.Id,
                CardId = cardId.ToString(),
                CardCategory = "biyaya",
            });

            switch (cardId)
            {
                case BiyayaCardId.ISA_PA:
                    activePlayer.ExtraTurnPending = true;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.card,
                        $"🃏 {activePlayer.Name} played a secret Biyaya card and will take an extra turn after this one!",
                        activePlayer.Id));
                    break;

                case BiyayaCardId.LAKTAW:
                {
                    string nextPid = GetNextPlayerId(state);
                    if (!string.IsNullOrEmpty(nextPid) && state.Players.TryGetValue(nextPid, out var nextTarget))
                    {
                        nextTarget.SkipCounter += 1;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.card,
                            $"🃏 {activePlayer.Name} played a secret Biyaya card on {nextTarget.Name}! Next turn skipped (+1 skip counter).",
                            activePlayer.Id));
                    }
                    break;
                }

                case BiyayaCardId.BALIKTAD:
                    state.TurnDirection *= -1;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.card,
                        $"🔄 {activePlayer.Name} played a secret Biyaya card! Turn order direction reversed!",
                        activePlayer.Id));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.TurnOrderReversed,
                        PlayerId = activePlayer.Id,
                        TurnDirection = state.TurnDirection,
                    });
                    break;

                case BiyayaCardId.DAGDAG_HAKBANG:
                {
                    int fromPos = activePlayer.Position;
                    var moveRes = ResolveMove(state.Board, state.GateUnlockedState, fromPos, 2, 1);
                    activePlayer.Position = moveRes.ToPosition;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.card,
                        $"⚡ {activePlayer.Name} played a secret Biyaya card and advanced +2 spaces to space {moveRes.ToPosition}.",
                        activePlayer.Id));
                    if (moveRes.ToPosition != fromPos)
                    {
                        events.Add(new GamePresentationEvent
                        {
                            Type = PresentationEventType.PawnStepped,
                            PlayerId = activePlayer.Id,
                            FromPosition = fromPos,
                            ToPosition = moveRes.ToPosition,
                        });
                    }
                    return ResolveLandingSpace(state, moveRes, rng, events);
                }

                case BiyayaCardId.PALIT_ANYO:
                {
                    int myOldPos = activePlayer.Position;
                    int targetOldPos = targetPlayer.Position;
                    activePlayer.Position = targetOldPos;
                    activePlayer.PendingTileTrigger = targetOldPos;
                    targetPlayer.Position = myOldPos;
                    targetPlayer.PendingTileTrigger = myOldPos;

                    string realmName = state.Board.Spaces[myOldPos].RealmName;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.card,
                        $"🎭 {activePlayer.Name} played a secret Biyaya card with {targetPlayer.Name}! Swapped positions within {realmName}. Tiles trigger on each player's own next turn.",
                        activePlayer.Id));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.PlayersSwapped,
                        PlayerId = activePlayer.Id,
                        TargetPlayerId = targetPlayer.Id,
                        FromPosition = myOldPos,
                        ToPosition = targetOldPos,
                    });
                    break;
                }

                case BiyayaCardId.HATAK:
                {
                    int targetOldPos = targetPlayer.Position;
                    targetPlayer.Position = activePlayer.Position;
                    targetPlayer.PendingTileTrigger = activePlayer.Position;

                    state.ActionLog.Add(MakeLog(
                        LogCategory.card,
                        $"🪢 {activePlayer.Name} played a secret Biyaya card on {targetPlayer.Name}! Pulled them to space {activePlayer.Position}. Tile triggers on their next turn.",
                        activePlayer.Id));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.PlayerPulled,
                        PlayerId = activePlayer.Id,
                        TargetPlayerId = targetPlayer.Id,
                        FromPosition = targetOldPos,
                        ToPosition = activePlayer.Position,
                    });
                    break;
                }
            }

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleUseHaunt(
            GameState state,
            GameCommand command,
            List<GamePresentationEvent> events)
        {
            if (state.SanggaWindow != null ||
                (state.Phase != GamePhase.CARD_WINDOW && state.Phase != GamePhase.TURN_START))
            {
                return new GameReduceResult
                {
                    State = state,
                    Events = events,
                    Error = "Haunt can only be cast during your turn before/after rolling (not during an active challenge)."
                };
            }

            if (!state.Players.TryGetValue(state.ActivePlayerId, out var anino) ||
                anino.Role != PlayerRole.anino ||
                anino.HauntUses <= 0 ||
                string.IsNullOrEmpty(command.TargetPlayerId) ||
                !state.Players.TryGetValue(command.TargetPlayerId, out var target))
            {
                return new GameReduceResult { State = state, Events = events };
            }

            anino.HauntUses -= 1;
            state.ActionLog.Add(MakeLog(
                LogCategory.haunt,
                $"🌑 The Anino haunts {target.Name}! Their moves will be skipped for 2 turns."));

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.HauntUsed,
                PlayerId = anino.Id,
                TargetPlayerId = target.Id,
            });

            if (target.BiyayaHand.Contains(BiyayaCardId.SANGGA))
            {
                int timeoutSec = state.HostOptions.SanggaReactionTimerSeconds > 0
                    ? state.HostOptions.SanggaReactionTimerSeconds
                    : 15;
                state.SanggaWindow = new SanggaWindowState
                {
                    Id = NextUid("sangga"),
                    TargetPlayerId = target.Id,
                    AttackerPlayerId = anino.Id,
                    SourceDescription = "Anino's 2-turn Haunt",
                    ThreatType = ThreatType.haunt,
                    TimeoutMs = timeoutSec * 1000,
                };
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.SanggaWindowOpened,
                    TargetPlayerId = target.Id,
                    ThreatType = ThreatType.haunt,
                    Message = state.SanggaWindow.SourceDescription,
                });
                return new GameReduceResult { State = state, Events = events };
            }

            target.SkipCounter += 2;
            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandlePlaySangga(
            GameState state,
            GameCommand command,
            DeterministicRng rng,
            int nextRngSeed,
            List<GamePresentationEvent> events)
        {
            string playerId = !string.IsNullOrEmpty(command.PlayerId)
                ? command.PlayerId
                : state.SanggaWindow?.TargetPlayerId;
            if (string.IsNullOrEmpty(playerId) || !state.Players.TryGetValue(playerId, out var player))
            {
                return new GameReduceResult { State = state, Events = events };
            }

            int idx = player.BiyayaHand.IndexOf(BiyayaCardId.SANGGA);
            if (idx == -1) return new GameReduceResult { State = state, Events = events };

            player.BiyayaHand.RemoveAt(idx);
            var biyayaPool = new List<BiyayaCardId>(state.Decks.Biyaya) { BiyayaCardId.SANGGA };
            state.Decks.Biyaya = DeterministicRng.Shuffle(biyayaPool, rng);

            var window = state.SanggaWindow;
            state.SanggaWindow = null;
            state.RngSeed = nextRngSeed;

            state.ActionLog.Add(MakeLog(
                LogCategory.card,
                $"🛡️ {player.Name} played a secret Biyaya reaction card! The negative effect / Haunt was completely deflected!",
                player.Id));
            state.AuditLog.Add(MakeAudit("PLAY_SANGGA", $"{player.Name} played SANGGA to deflect threat"));

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.CardPlayed,
                PlayerId = player.Id,
                CardId = BiyayaCardId.SANGGA.ToString(),
                CardCategory = "biyaya",
            });
            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.SanggaCancelledThreat,
                PlayerId = player.Id,
                ThreatType = window?.ThreatType ?? ThreatType.haunt,
            });

            // If Sangga cancelled a negative Kapalaran step, continue executing remaining steps after PendingStepIndex.
            if (window != null &&
                window.ThreatType == ThreatType.negative_card &&
                window.PendingKapalaranCardId.HasValue)
            {
                var card = CardsDatabase.GetKapalaranById(window.PendingKapalaranCardId.Value);
                if (card != null)
                {
                    int resumeIndex = (window.PendingStepIndex ?? 0) + 1;
                    return ExecuteKapalaranSteps(state, card, resumeIndex, false, state.HostOptions.ChainedTriggerLimit, rng, events);
                }
            }

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleDeclineSangga(
            GameState state,
            DeterministicRng rng,
            List<GamePresentationEvent> events)
        {
            var window = state.SanggaWindow;
            if (window == null) return new GameReduceResult { State = state, Events = events };

            state.SanggaWindow = null;
            state.Players.TryGetValue(window.TargetPlayerId, out var target);

            if (window.ThreatType == ThreatType.haunt && target != null)
            {
                target.SkipCounter += 2;
                return new GameReduceResult { State = state, Events = events };
            }

            if (window.ThreatType == ThreatType.negative_card && window.PendingKapalaranCardId.HasValue)
            {
                var card = CardsDatabase.GetKapalaranById(window.PendingKapalaranCardId.Value);
                if (card != null)
                {
                    int stepIndex = window.PendingStepIndex ?? 0;
                    return ExecuteKapalaranSteps(state, card, stepIndex, true, state.HostOptions.ChainedTriggerLimit, rng, events);
                }
            }

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleUseHuli(
            GameState state,
            GameCommand command,
            List<GamePresentationEvent> events)
        {
            if (state.Phase != GamePhase.CARD_WINDOW)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            if (state.HostOptions.LockHuliUntilFirstGate && !state.GateUnlockedState.Values.Any(v => v))
            {
                return new GameReduceResult { State = state, Events = events };
            }

            if (!state.Players.TryGetValue(state.ActivePlayerId, out var accuser) ||
                !accuser.HasHuli ||
                accuser.HuliUsed ||
                string.IsNullOrEmpty(command.AccusedPlayerId) ||
                !state.Players.TryGetValue(command.AccusedPlayerId, out var accused) ||
                accused.Id == accuser.Id)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            accuser.HasHuli = false;
            accuser.HuliUsed = true;

            bool isAnino = accused.Role == PlayerRole.anino;
            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.HuliUsed,
                PlayerId = accuser.Id,
                TargetPlayerId = accused.Id,
                Success = isAnino,
            });

            if (isAnino)
            {
                state.Status = "ended";
                state.Phase = GamePhase.GAME_OVER;
                state.Clock.IsRunning = false;
                state.Winner = new GameWinner
                {
                    PlayerId = accuser.Id,
                    PlayerName = accuser.Name,
                    Role = accuser.Role,
                    Reason = WinnerReason.huli_accusation,
                    Description = $"HULI KA! {accuser.Name} accurately unmasked {accused.Name} as the secret Anino! The darkness is vanquished!",
                };
                state.ActionLog.Add(MakeLog(
                    LogCategory.huli,
                    $"🚨 HULI KA! {accuser.Name} pointed to {accused.Name} and exposed them as the ANINO! {accuser.Name} WINS THE GAME!",
                    accuser.Id));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.GameEnded,
                    PlayerId = accuser.Id,
                    TargetPlayerId = accused.Id,
                    WinnerReason = WinnerReason.huli_accusation,
                    Success = true,
                    Message = state.Winner.Description,
                });
            }
            else
            {
                accuser.Position = 0;
                string revealText = state.HostOptions.WrongHuliRevealsRole
                    ? $"{accused.Name} was an ordinary Aninag"
                    : $"{accused.Name} is NOT the Anino";

                state.ActionLog.Add(MakeLog(
                    LogCategory.huli,
                    $"⚠️ MALI ANG HULI! {revealText}. {accuser.Name} is sent all the way back to the Starting Gate (Bungad)! HULI card is spent.",
                    accuser.Id));
            }

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleRetryGateAtStart(
            GameState state,
            List<GamePresentationEvent> events)
        {
            if (!state.Players.TryGetValue(state.ActivePlayerId, out var p) ||
                state.Board?.Spaces == null)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            int nextIdx = p.Position + 1;
            if (nextIdx < 0 || nextIdx >= state.Board.Spaces.Count)
            {
                return new GameReduceResult { State = state, Events = events };
            }

            var nextSpace = state.Board.Spaces[nextIdx];
            if (nextSpace.Kind == SpaceKind.guardian_gate && !string.IsNullOrEmpty(nextSpace.GateId))
            {
                var picked = PickNextPahiwatigCard(state);
                if (picked == null)
                {
                    state.Phase = GamePhase.CARD_WINDOW;
                    state.ActionLog.Add(MakeLog(
                        LogCategory.gate,
                        $"⚠️ Pahiwatig deck has no enabled cards remaining — {p.Name} proceeds to Card Window.",
                        p.Id));
                    return new GameReduceResult { State = state, Events = events };
                }

                state.Phase = GamePhase.GATE_DEDUCTION;
                state.ActiveGateAttempt = new ActiveGateAttempt
                {
                    GateId = nextSpace.GateId,
                    GateOrder = nextSpace.GateOrder ?? 1,
                    PahiwatigCard = picked,
                    NominatedPlayerId = null,
                    RemainingSec = state.HostOptions.PahiwatigTimerSeconds > 0
                        ? state.HostOptions.PahiwatigTimerSeconds
                        : 45,
                };
                state.ActionLog.Add(MakeLog(
                    LogCategory.gate,
                    $"{p.Name} makes a morning retry attempt at Guardian Gate {nextSpace.GateOrder}: \"{picked.PrintedQuestion}\"",
                    p.Id));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.CardSpotlightOpened,
                    PlayerId = p.Id,
                    GateId = nextSpace.GateId,
                    GateOrder = nextSpace.GateOrder ?? 1,
                    CardId = picked.Id.ToString(),
                    CardCategory = "pahiwatig",
                });
            }
            else if (nextSpace.Kind == SpaceKind.aetherya)
            {
                var card = DrawNextHulingHamonCard(state);
                state.Phase = GamePhase.FINAL_CHALLENGE;
                state.ActiveHulingHamon = new ActiveHulingHamon
                {
                    Card = card,
                    RemainingSec = state.HostOptions.HulingHamonTimerSeconds > 0
                        ? state.HostOptions.HulingHamonTimerSeconds
                        : card.TimeLimitSec,
                    AttemptingPlayerId = p.Id,
                };
                state.ActionLog.Add(MakeLog(
                    LogCategory.challenge,
                    $"{p.Name} retries the Huling Hamon at Aetherya: \"{card.Prompt}\"",
                    p.Id));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.CardSpotlightOpened,
                    PlayerId = p.Id,
                    CardId = card.Id,
                    CardCategory = "huling_hamon",
                });
            }

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameReduceResult HandleRemovePlayer(
            GameState state,
            string targetId,
            List<GamePresentationEvent> events)
        {
            if (string.IsNullOrEmpty(targetId) || !state.Players.TryGetValue(targetId, out var removed))
            {
                return new GameReduceResult { State = state, Events = events };
            }

            state.Players.Remove(targetId);
            state.TurnOrder.RemoveAll(id => id == targetId);
            state.SeatOrder.RemoveAll(id => id == targetId);

            if (state.TurnOrder.Count == 0)
            {
                state.Status = "ended";
                state.Phase = GamePhase.GAME_OVER;
                state.ActionLog.Add(MakeLog(
                    LogCategory.system,
                    $"🚪 {removed.Name} was removed. No active players remain on the board."));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.GameEnded,
                    Message = "No active players remain on the board.",
                });
                return new GameReduceResult { State = state, Events = events };
            }

            bool wasActive = state.ActivePlayerId == targetId;
            if (wasActive)
            {
                int nextTurnIdx = state.CurrentTurnOrderIndex % state.TurnOrder.Count;
                if (nextTurnIdx < 0) nextTurnIdx = 0;
                state.CurrentTurnOrderIndex = nextTurnIdx;
                state.ActivePlayerId = state.TurnOrder[nextTurnIdx];

                if (state.ActiveGateAttempt?.PahiwatigCard != null)
                {
                    state.Decks.Pahiwatig.Add(state.ActiveGateAttempt.PahiwatigCard.Id);
                }

                state.Phase = GamePhase.TURN_START;
                state.ActiveGateAttempt = null;
                state.ActivePagsubok = null;
                state.ActiveHulingHamon = null;

                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.TurnChanged,
                    PlayerId = state.ActivePlayerId,
                });
            }
            else
            {
                int idx = state.TurnOrder.IndexOf(state.ActivePlayerId);
                state.CurrentTurnOrderIndex = idx >= 0 ? idx : 0;
            }

            if (state.SanggaWindow?.TargetPlayerId == targetId)
            {
                state.SanggaWindow = null;
            }

            string suffix = wasActive && state.Players.TryGetValue(state.ActivePlayerId, out var nextP)
                ? $" Turn advances to {nextP.Name}."
                : string.Empty;
            state.ActionLog.Add(MakeLog(
                LogCategory.system,
                $"🚪 Host removed {removed.Name} [{removed.RejoinCode}] from the board.{suffix}"));

            return new GameReduceResult { State = state, Events = events };
        }

        private static PahiwatigCard PickNextPahiwatigCard(GameState state)
        {
            if (state.Decks.Pahiwatig.Count == 0) return null;

            var heldSumpas = new HashSet<SumpaIdentity>(state.Players.Values.Select(p => p.Sumpa));

            for (int i = 0; i < state.Decks.Pahiwatig.Count; i++)
            {
                var candidate = CardsDatabase.GetPahiwatigById(state.Decks.Pahiwatig[i]);
                if (candidate == null) continue;
                if (string.Equals(candidate.KeyStatus, "tagged", StringComparison.Ordinal) &&
                    candidate.AnswerKey.HasValue &&
                    !heldSumpas.Contains(candidate.AnswerKey.Value))
                {
                    continue;
                }
                state.Decks.Pahiwatig.RemoveAt(i);
                return candidate;
            }

            var fallback = CardsDatabase.GetPahiwatigById(state.Decks.Pahiwatig[0]);
            if (fallback == null) return null;
            state.Decks.Pahiwatig.RemoveAt(0);
            return fallback;
        }

        private static GameReduceResult ResolveLandingSpace(
            GameState state,
            MoveResolution moveRes,
            DeterministicRng rng,
            List<GamePresentationEvent> events)
        {
            var activePlayer = state.Players[state.ActivePlayerId];
            int finalPosition = moveRes.ToPosition;
            var space = state.Board?.Spaces != null && finalPosition >= 0 && finalPosition < state.Board.Spaces.Count
                ? state.Board.Spaces[finalPosition]
                : null;

            if (!string.IsNullOrEmpty(moveRes.StoppedAtGateId) &&
                state.Board?.Spaces != null &&
                finalPosition + 1 < state.Board.Spaces.Count)
            {
                var nextSpace = state.Board.Spaces[finalPosition + 1];
                if (nextSpace.Kind == SpaceKind.guardian_gate && !string.IsNullOrEmpty(nextSpace.GateId))
                {
                    var picked = PickNextPahiwatigCard(state);
                    if (picked == null)
                    {
                        state.Phase = GamePhase.CARD_WINDOW;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.gate,
                            $"🔒 Stopped at Guardian Gate {nextSpace.GateOrder}, ngunit walang Pahiwatig clue sa deck.",
                            activePlayer.Id));
                        return new GameReduceResult { State = state, Events = events };
                    }

                    state.Phase = GamePhase.GATE_DEDUCTION;
                    state.ActiveGateAttempt = new ActiveGateAttempt
                    {
                        GateId = nextSpace.GateId,
                        GateOrder = nextSpace.GateOrder ?? 1,
                        PahiwatigCard = picked,
                        NominatedPlayerId = null,
                        RemainingSec = state.HostOptions.PahiwatigTimerSeconds > 0
                            ? state.HostOptions.PahiwatigTimerSeconds
                            : 45,
                    };
                    state.ActionLog.Add(MakeLog(
                        LogCategory.gate,
                        $"🔒 Stopped at Guardian Gate {nextSpace.GateOrder}! Pahiwatig Clue drawn: \"{picked.PrintedQuestion}\"",
                        activePlayer.Id));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.CardSpotlightOpened,
                        PlayerId = activePlayer.Id,
                        GateId = nextSpace.GateId,
                        GateOrder = nextSpace.GateOrder ?? 1,
                        CardId = picked.Id.ToString(),
                        CardCategory = "pahiwatig",
                    });
                    return new GameReduceResult { State = state, Events = events };
                }
            }

            if (moveRes.ReachedAetherya ||
                (state.Board?.Spaces != null && finalPosition == state.Board.Spaces.Count - 2))
            {
                var card = DrawNextHulingHamonCard(state);

                state.Phase = GamePhase.FINAL_CHALLENGE;
                state.ActiveHulingHamon = new ActiveHulingHamon
                {
                    Card = card,
                    RemainingSec = state.HostOptions.HulingHamonTimerSeconds > 0
                        ? state.HostOptions.HulingHamonTimerSeconds
                        : card.TimeLimitSec,
                    AttemptingPlayerId = activePlayer.Id,
                };
                state.ActionLog.Add(MakeLog(
                    LogCategory.challenge,
                    $"👑 Reached the Sanctuary Threshold! Attempting Huling Hamon: \"{card.Prompt}\"",
                    activePlayer.Id));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.CardSpotlightOpened,
                    PlayerId = activePlayer.Id,
                    CardId = card.Id,
                    CardCategory = "huling_hamon",
                });
                return new GameReduceResult { State = state, Events = events };
            }

            if (space == null)
            {
                state.Phase = GamePhase.CARD_WINDOW;
                return new GameReduceResult { State = state, Events = events };
            }

            switch (space.Kind)
            {
                case SpaceKind.pagsubok:
                {
                    var card = DrawNextPagsubokCard(state);

                    state.Phase = GamePhase.SPACE_RESOLUTION;
                    state.ActivePagsubok = new ActivePagsubok
                    {
                        Card = card,
                        RemainingSec = state.HostOptions.PagsubokTimerSeconds > 0
                            ? state.HostOptions.PagsubokTimerSeconds
                            : card.TimeLimitSec,
                    };
                    state.ActionLog.Add(MakeLog(
                        LogCategory.challenge,
                        $"📜 Landed on Pagsubok! Challenge: \"{card.Prompt}\"",
                        activePlayer.Id));
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.CardSpotlightOpened,
                        PlayerId = activePlayer.Id,
                        CardId = card.Id,
                        CardCategory = "pagsubok",
                    });
                    return new GameReduceResult { State = state, Events = events };
                }

                case SpaceKind.kapalaran:
                {
                    if (state.Decks.Kapalaran.Count == 0)
                    {
                        state.Phase = GamePhase.CARD_WINDOW;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.card,
                            "🎴 Landed on Kapalaran, ngunit walang aktibong Kapalaran card sa deck.",
                            activePlayer.Id));
                        return new GameReduceResult { State = state, Events = events };
                    }

                    int cardId = state.Decks.Kapalaran[0];
                    var card = CardsDatabase.GetKapalaranById(cardId);
                    if (card == null)
                    {
                        state.Phase = GamePhase.CARD_WINDOW;
                        return new GameReduceResult { State = state, Events = events };
                    }

                    return ExecuteKapalaranCard(state, card, state.HostOptions.ChainedTriggerLimit, rng, events);
                }

                case SpaceKind.daan:
                default:
                    state.Phase = GamePhase.CARD_WINDOW;
                    return new GameReduceResult { State = state, Events = events };
            }
        }

        private static GameReduceResult ExecuteKapalaranCard(
            GameState state,
            KapalaranCard card,
            int remainingExtraDraws,
            DeterministicRng rng,
            List<GamePresentationEvent> events)
        {
            var activePlayer = state.Players[state.ActivePlayerId];
            var kapalaranRng = new DeterministicRng(unchecked((int)state.RngSeed) + 2);

            if (state.Decks.Kapalaran.Count > 0)
            {
                state.Decks.Kapalaran.RemoveAt(0);
            }
            var pool = new List<int>(state.Decks.Kapalaran) { card.Id };
            state.Decks.Kapalaran = DeterministicRng.Shuffle(pool, kapalaranRng);

            state.ActionLog.Add(MakeLog(
                LogCategory.card,
                $"🎴 Kapalaran drawn: \"{card.Title}\" — {card.PrintedEffect}",
                activePlayer.Id));

            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.CardDrawn,
                PlayerId = activePlayer.Id,
                CardId = card.Id.ToString(),
                CardCategory = "kapalaran",
                Message = card.Title,
            });

            return ExecuteKapalaranSteps(state, card, 0, false, remainingExtraDraws, rng, events);
        }

        private static GameReduceResult ExecuteKapalaranSteps(
            GameState state,
            KapalaranCard card,
            int startStepIndex,
            bool skipSanggaCheckOnStartStep,
            int remainingExtraDraws,
            DeterministicRng rng,
            List<GamePresentationEvent> events)
        {
            var player = state.Players[state.ActivePlayerId];

            for (int i = startStepIndex; i < card.Steps.Count; i++)
            {
                var step = card.Steps[i];

                bool isNegativeStep =
                    (step.Type == KapalaranStepType.move && step.Delta < 0) ||
                    step.Type == KapalaranStepType.skipNextTurn ||
                    step.Type == KapalaranStepType.surrender ||
                    step.Type == KapalaranStepType.give;

                if (isNegativeStep &&
                    !(i == startStepIndex && skipSanggaCheckOnStartStep) &&
                    player.BiyayaHand.Contains(BiyayaCardId.SANGGA))
                {
                    int timeoutSec = state.HostOptions.SanggaReactionTimerSeconds > 0
                        ? state.HostOptions.SanggaReactionTimerSeconds
                        : 15;
                    state.Phase = GamePhase.CARD_RESOLUTION;
                    state.SanggaWindow = new SanggaWindowState
                    {
                        Id = NextUid("sangga"),
                        TargetPlayerId = player.Id,
                        SourceDescription = $"Kapalaran \"{card.Title}\": {card.PrintedEffect}",
                        ThreatType = ThreatType.negative_card,
                        PendingKapalaranCardId = card.Id,
                        PendingStepIndex = i,
                        TimeoutMs = timeoutSec * 1000,
                    };
                    events.Add(new GamePresentationEvent
                    {
                        Type = PresentationEventType.SanggaWindowOpened,
                        TargetPlayerId = player.Id,
                        ThreatType = ThreatType.negative_card,
                        CardId = card.Id.ToString(),
                        Message = state.SanggaWindow.SourceDescription,
                    });
                    return new GameReduceResult { State = state, Events = events };
                }

                switch (step.Type)
                {
                    case KapalaranStepType.move:
                    {
                        int fromPos = player.Position;
                        var moveRes = ResolveMove(
                            state.Board,
                            state.GateUnlockedState,
                            fromPos,
                            step.Delta,
                            step.Delta > 0 ? 1 : -1);
                        player.Position = moveRes.ToPosition;
                        string sign = step.Delta > 0 ? "+" : string.Empty;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.move,
                            $"{player.Name} moved {sign}{step.Delta} spaces to space {moveRes.ToPosition}.",
                            player.Id));
                        if (moveRes.ToPosition != fromPos)
                        {
                            events.Add(new GamePresentationEvent
                            {
                                Type = PresentationEventType.PawnStepped,
                                PlayerId = player.Id,
                                FromPosition = fromPos,
                                ToPosition = moveRes.ToPosition,
                            });
                        }
                        break;
                    }

                    case KapalaranStepType.draw:
                    {
                        int count = step.Count;
                        var drawn = new List<BiyayaCardId>();
                        for (int d = 0; d < count && state.Decks.Biyaya.Count > 0; d++)
                        {
                            var b = state.Decks.Biyaya[0];
                            state.Decks.Biyaya.RemoveAt(0);
                            drawn.Add(b);
                        }
                        player.BiyayaHand.AddRange(drawn);
                        string drawText = drawn.Count > 0
                            ? $"{player.Name} drew {drawn.Count} secret Biyaya card(s)."
                            : $"{player.Name} attempted to draw Biyaya, ngunit walang natitirang Biyaya card sa deck.";
                        state.ActionLog.Add(MakeLog(LogCategory.card, drawText, player.Id));
                        foreach (var b in drawn)
                        {
                            events.Add(new GamePresentationEvent
                            {
                                Type = PresentationEventType.CardDrawn,
                                PlayerId = player.Id,
                                CardId = b.ToString(),
                                CardCategory = "biyaya",
                            });
                        }
                        break;
                    }

                    case KapalaranStepType.skipNextTurn:
                        player.SkipCounter += step.Count;
                        state.ActionLog.Add(MakeLog(
                            LogCategory.card,
                            $"{player.Name} added +{step.Count} to skip counter (Total: {player.SkipCounter}).",
                            player.Id));
                        break;

                    case KapalaranStepType.surrender:
                        if (player.BiyayaHand.Count > 0)
                        {
                            var surrendered = player.BiyayaHand[0];
                            player.BiyayaHand.RemoveAt(0);
                            var bPool = new List<BiyayaCardId>(state.Decks.Biyaya) { surrendered };
                            state.Decks.Biyaya = DeterministicRng.Shuffle(bPool, rng);
                            state.ActionLog.Add(MakeLog(
                                LogCategory.card,
                                $"{player.Name} surrendered 1 Biyaya card back to the deck.",
                                player.Id));
                        }
                        break;

                    case KapalaranStepType.give:
                        if (player.BiyayaHand.Count > 0)
                        {
                            var given = player.BiyayaHand[0];
                            string nextPid = GetNextPlayerId(state);
                            PlayerState recipient = !string.IsNullOrEmpty(nextPid) &&
                                                    nextPid != player.Id &&
                                                    state.Players.TryGetValue(nextPid, out var nextCandidate)
                                ? nextCandidate
                                : state.Players.Values.FirstOrDefault(p => p.Id != player.Id);
                            if (recipient != null)
                            {
                                player.BiyayaHand.RemoveAt(0);
                                recipient.BiyayaHand.Add(given);
                                state.ActionLog.Add(MakeLog(
                                    LogCategory.card,
                                    $"{player.Name} passed 1 secret Biyaya card to {recipient.Name}.",
                                    player.Id));
                            }
                        }
                        break;

                    case KapalaranStepType.drawKapalaran:
                        if (remainingExtraDraws > 0 && state.Decks.Kapalaran.Count > 0)
                        {
                            int nextCardId = state.Decks.Kapalaran[0];
                            var extraCard = CardsDatabase.GetKapalaranById(nextCardId);
                            if (extraCard != null)
                            {
                                var subResult = ExecuteKapalaranCard(state, extraCard, remainingExtraDraws - 1, rng, events);
                                if (subResult.State.SanggaWindow != null)
                                {
                                    return subResult;
                                }
                            }
                        }
                        break;

                    case KapalaranStepType.none:
                    default:
                        break;
                }
            }

            state.Phase = GamePhase.CARD_WINDOW;
            return new GameReduceResult { State = state, Events = events };
        }

        private static PagsubokCard DrawNextPagsubokCard(GameState state)
        {
            if (state.Decks?.Pagsubok != null && state.Decks.Pagsubok.Count > 0)
            {
                string id = state.Decks.Pagsubok[0];
                state.Decks.Pagsubok.RemoveAt(0);
                state.Decks.Pagsubok.Add(id);
                var card = CardsDatabase.GetPagsubokById(id);
                if (card != null) return card;
            }
            return CardsDatabase.PagsubokCards[0];
        }

        private static HulingHamonCard DrawNextHulingHamonCard(GameState state)
        {
            if (state.Decks?.HulingHamon != null && state.Decks.HulingHamon.Count > 0)
            {
                string id = state.Decks.HulingHamon[0];
                state.Decks.HulingHamon.RemoveAt(0);
                state.Decks.HulingHamon.Add(id);
                var card = CardsDatabase.GetHulingHamonById(id);
                if (card != null) return card;
            }
            return CardsDatabase.HulingHamonCards[0];
        }

        private static string GetNextPlayerId(GameState state)
        {
            int total = state.TurnOrder.Count;
            if (total == 0) return null;
            int nextIdx = (state.CurrentTurnOrderIndex + state.TurnDirection) % total;
            if (nextIdx < 0) nextIdx += total;
            return state.TurnOrder[nextIdx];
        }

        private static GameReduceResult AdvanceTurn(GameState state, List<GamePresentationEvent> events)
        {
            state.Players.TryGetValue(state.ActivePlayerId ?? string.Empty, out var currentPlayer);
            if (currentPlayer != null &&
                (currentPlayer.ExtraTurnPending ?? false) &&
                !(currentPlayer.IsExtraTurn ?? false))
            {
                currentPlayer.ExtraTurnPending = false;
                currentPlayer.IsExtraTurn = true;
                currentPlayer.CardsPlayedThisTurn = 0;

                state.Phase = GamePhase.TURN_START;
                state.LastRoll = null;
                state.PendingMovementPath.Clear();
                state.ActiveCardResolution = null;
                state.ActiveGateAttempt = null;
                state.ActivePagsubok = null;
                state.ActiveHulingHamon = null;

                state.ActionLog.Add(MakeLog(
                    LogCategory.system,
                    $"Round {state.RoundNumber}: {currentPlayer.Name} takes their extra turn!",
                    currentPlayer.Id));
                events.Add(new GamePresentationEvent
                {
                    Type = PresentationEventType.TurnChanged,
                    PlayerId = currentPlayer.Id,
                    Message = $"{currentPlayer.Name} takes their extra turn!",
                });

                return new GameReduceResult { State = state, Events = events };
            }

            if (currentPlayer != null)
            {
                currentPlayer.IsExtraTurn = false;
                currentPlayer.ExtraTurnPending = false;
            }

            int total = state.TurnOrder.Count;
            if (total == 0) return new GameReduceResult { State = state, Events = events };

            int nextIdx = (state.CurrentTurnOrderIndex + state.TurnDirection) % total;
            if (nextIdx < 0) nextIdx += total;

            string nextPlayerId = state.TurnOrder[nextIdx];
            var nextPlayer = state.Players[nextPlayerId];
            int roundIncrement = nextIdx == 0 ? 1 : 0;

            nextPlayer.CardsPlayedThisTurn = 0;
            nextPlayer.IsExtraTurn = false;
            nextPlayer.ExtraTurnPending = false;

            state.Phase = GamePhase.TURN_START;
            state.ActivePlayerId = nextPlayerId;
            state.CurrentTurnOrderIndex = nextIdx;
            state.RoundNumber += roundIncrement;
            state.LastRoll = null;
            state.PendingMovementPath.Clear();
            state.ActiveCardResolution = null;
            state.ActiveGateAttempt = null;
            state.ActivePagsubok = null;
            state.ActiveHulingHamon = null;

            state.ActionLog.Add(MakeLog(
                LogCategory.system,
                $"Round {state.RoundNumber}: {nextPlayer.Name}'s turn starts.",
                nextPlayerId));
            events.Add(new GamePresentationEvent
            {
                Type = PresentationEventType.TurnChanged,
                PlayerId = nextPlayerId,
                Message = $"Round {state.RoundNumber}: {nextPlayer.Name}'s turn starts.",
            });

            return new GameReduceResult { State = state, Events = events };
        }

        private static GameLogEntry MakeLog(LogCategory category, string text, string actorId = null, bool? isSecret = null)
        {
            return new GameLogEntry
            {
                Id = NextUid("log"),
                Timestamp = NowTimestamp(),
                Category = category,
                Text = text,
                ActorId = actorId,
                IsSecret = isSecret,
            };
        }

        private static AuditEntry MakeAudit(string action, string details)
        {
            return new AuditEntry
            {
                Id = NextUid("audit"),
                Timestamp = NowTimestamp(),
                Action = action,
                Details = details,
            };
        }

        private static string nameOrFallback(this PlayerState p) => string.IsNullOrEmpty(p?.Name) ? "Player" : p.Name;

        private static HostOptions CloneHostOptions(HostOptions src)
        {
            if (src == null) return CardsDatabase.CreateDefaultHostOptions();
            return new HostOptions
            {
                ClockLengthMinutes = src.ClockLengthMinutes,
                PahiwatigTimerSeconds = src.PahiwatigTimerSeconds,
                PagsubokTimerSeconds = src.PagsubokTimerSeconds,
                HulingHamonTimerSeconds = src.HulingHamonTimerSeconds,
                SanggaReactionTimerSeconds = src.SanggaReactionTimerSeconds,
                CardsPerTurnLimit = src.CardsPerTurnLimit,
                LockHuliUntilFirstGate = src.LockHuliUntilFirstGate,
                WrongHuliRevealsRole = src.WrongHuliRevealsRole,
                ChainedTriggerLimit = src.ChainedTriggerLimit,
                KapalaransEnabled = new Dictionary<int, bool>(src.KapalaransEnabled ?? new Dictionary<int, bool>()),
                BiyayasEnabled = new Dictionary<BiyayaCardId, bool>(src.BiyayasEnabled ?? new Dictionary<BiyayaCardId, bool>()),
                PahiwatigsEnabled = new Dictionary<int, bool>(src.PahiwatigsEnabled ?? new Dictionary<int, bool>()),
                AutoBotTurns = src.AutoBotTurns,
            };
        }

        private static void MergeHostOptions(HostOptions target, HostOptions patch)
        {
            if (patch.ClockLengthMinutes > 0) target.ClockLengthMinutes = patch.ClockLengthMinutes;
            if (patch.PahiwatigTimerSeconds > 0) target.PahiwatigTimerSeconds = patch.PahiwatigTimerSeconds;
            if (patch.PagsubokTimerSeconds > 0) target.PagsubokTimerSeconds = patch.PagsubokTimerSeconds;
            if (patch.HulingHamonTimerSeconds > 0) target.HulingHamonTimerSeconds = patch.HulingHamonTimerSeconds;
            if (patch.SanggaReactionTimerSeconds > 0) target.SanggaReactionTimerSeconds = patch.SanggaReactionTimerSeconds;
            if (patch.CardsPerTurnLimit > 0) target.CardsPerTurnLimit = patch.CardsPerTurnLimit;
            if (patch.ChainedTriggerLimit > 0) target.ChainedTriggerLimit = patch.ChainedTriggerLimit;
            target.LockHuliUntilFirstGate = patch.LockHuliUntilFirstGate;
            target.WrongHuliRevealsRole = patch.WrongHuliRevealsRole;
            target.AutoBotTurns = patch.AutoBotTurns;
            if (patch.KapalaransEnabled != null && patch.KapalaransEnabled.Count > 0)
                target.KapalaransEnabled = new Dictionary<int, bool>(patch.KapalaransEnabled);
            if (patch.BiyayasEnabled != null && patch.BiyayasEnabled.Count > 0)
                target.BiyayasEnabled = new Dictionary<BiyayaCardId, bool>(patch.BiyayasEnabled);
            if (patch.PahiwatigsEnabled != null && patch.PahiwatigsEnabled.Count > 0)
                target.PahiwatigsEnabled = new Dictionary<int, bool>(patch.PahiwatigsEnabled);
        }

        private static GameState CloneState(GameState s)
        {
            var playersCopy = new Dictionary<string, PlayerState>(s.Players?.Count ?? 0);
            if (s.Players != null)
            {
                foreach (var kvp in s.Players)
                {
                    var p = kvp.Value;
                    playersCopy[kvp.Key] = new PlayerState
                    {
                        Id = p.Id,
                        Name = p.Name,
                        SeatIndex = p.SeatIndex,
                        Color = p.Color,
                        Avatar = p.Avatar,
                        IsBot = p.IsBot,
                        RejoinCode = p.RejoinCode,
                        ConnectionStatus = p.ConnectionStatus,
                        DisconnectedAt = p.DisconnectedAt,
                        ControlledByUserId = p.ControlledByUserId,
                        Position = p.Position,
                        Role = p.Role,
                        Sumpa = p.Sumpa,
                        BiyayaHand = new List<BiyayaCardId>(p.BiyayaHand ?? new List<BiyayaCardId>()),
                        HasHuli = p.HasHuli,
                        HuliUsed = p.HuliUsed,
                        SkipCounter = p.SkipCounter,
                        PendingTileTrigger = p.PendingTileTrigger,
                        HauntUses = p.HauntUses,
                        IsEliminated = p.IsEliminated,
                        HasMadeHulingHamonAttemptThisTurn = p.HasMadeHulingHamonAttemptThisTurn,
                        CardsPlayedThisTurn = p.CardsPlayedThisTurn,
                        ExtraTurnPending = p.ExtraTurnPending,
                        IsExtraTurn = p.IsExtraTurn,
                    };
                }
            }

            return new GameState
            {
                GameId = s.GameId,
                Status = s.Status,
                Phase = s.Phase,
                ActivePlayerId = s.ActivePlayerId,
                TurnOrder = new List<string>(s.TurnOrder ?? new List<string>()),
                TurnDirection = s.TurnDirection,
                CurrentTurnOrderIndex = s.CurrentTurnOrderIndex,
                RoundNumber = s.RoundNumber,
                Board = s.Board,
                Players = playersCopy,
                SeatOrder = new List<string>(s.SeatOrder ?? new List<string>()),
                GateUnlockedState = new Dictionary<string, bool>(s.GateUnlockedState ?? new Dictionary<string, bool>()),
                Clock = s.Clock == null ? new GameClockState() : new GameClockState
                {
                    TotalSeconds = s.Clock.TotalSeconds,
                    RemainingSeconds = s.Clock.RemainingSeconds,
                    IsRunning = s.Clock.IsRunning,
                    StartedAtRoll = s.Clock.StartedAtRoll,
                },
                Decks = s.Decks == null ? new DecksState() : new DecksState
                {
                    Kapalaran = new List<int>(s.Decks.Kapalaran ?? new List<int>()),
                    Biyaya = new List<BiyayaCardId>(s.Decks.Biyaya ?? new List<BiyayaCardId>()),
                    Pahiwatig = new List<int>(s.Decks.Pahiwatig ?? new List<int>()),
                    Pagsubok = new List<string>(s.Decks.Pagsubok ?? new List<string>()),
                    HulingHamon = new List<string>(s.Decks.HulingHamon ?? new List<string>()),
                },
                HostOptions = CloneHostOptions(s.HostOptions),
                Winner = s.Winner == null ? null : new GameWinner
                {
                    PlayerId = s.Winner.PlayerId,
                    PlayerName = s.Winner.PlayerName,
                    Role = s.Winner.Role,
                    Reason = s.Winner.Reason,
                    Description = s.Winner.Description,
                },
                LastRoll = s.LastRoll,
                PendingMovementPath = new List<int>(s.PendingMovementPath ?? new List<int>()),
                ActiveCardResolution = s.ActiveCardResolution == null ? null : new ActiveCardResolution
                {
                    Card = s.ActiveCardResolution.Card,
                    CurrentStepIndex = s.ActiveCardResolution.CurrentStepIndex,
                    RemainingExtraDraws = s.ActiveCardResolution.RemainingExtraDraws,
                    Description = s.ActiveCardResolution.Description,
                },
                ActiveGateAttempt = s.ActiveGateAttempt == null ? null : new ActiveGateAttempt
                {
                    GateId = s.ActiveGateAttempt.GateId,
                    GateOrder = s.ActiveGateAttempt.GateOrder,
                    PahiwatigCard = s.ActiveGateAttempt.PahiwatigCard,
                    NominatedPlayerId = s.ActiveGateAttempt.NominatedPlayerId,
                    SubmittedAnswerText = s.ActiveGateAttempt.SubmittedAnswerText,
                    SubmittedByPlayerId = s.ActiveGateAttempt.SubmittedByPlayerId,
                    AwaitingHostConfirmation = s.ActiveGateAttempt.AwaitingHostConfirmation,
                    RemainingSec = s.ActiveGateAttempt.RemainingSec,
                    IsCorrect = s.ActiveGateAttempt.IsCorrect,
                    HasTimedOut = s.ActiveGateAttempt.HasTimedOut,
                },
                ActivePagsubok = s.ActivePagsubok == null ? null : new ActivePagsubok
                {
                    Card = s.ActivePagsubok.Card,
                    RemainingSec = s.ActivePagsubok.RemainingSec,
                    HasTimedOut = s.ActivePagsubok.HasTimedOut,
                    SubmittedAnswerText = s.ActivePagsubok.SubmittedAnswerText,
                    SubmittedByPlayerName = s.ActivePagsubok.SubmittedByPlayerName,
                },
                ActiveHulingHamon = s.ActiveHulingHamon == null ? null : new ActiveHulingHamon
                {
                    Card = s.ActiveHulingHamon.Card,
                    RemainingSec = s.ActiveHulingHamon.RemainingSec,
                    AttemptingPlayerId = s.ActiveHulingHamon.AttemptingPlayerId,
                    HasTimedOut = s.ActiveHulingHamon.HasTimedOut,
                    SubmittedAnswerText = s.ActiveHulingHamon.SubmittedAnswerText,
                    SubmittedByPlayerName = s.ActiveHulingHamon.SubmittedByPlayerName,
                },
                SanggaWindow = s.SanggaWindow == null ? null : new SanggaWindowState
                {
                    Id = s.SanggaWindow.Id,
                    TargetPlayerId = s.SanggaWindow.TargetPlayerId,
                    AttackerPlayerId = s.SanggaWindow.AttackerPlayerId,
                    SourceDescription = s.SanggaWindow.SourceDescription,
                    ThreatType = s.SanggaWindow.ThreatType,
                    PendingKapalaranCardId = s.SanggaWindow.PendingKapalaranCardId,
                    PendingStepIndex = s.SanggaWindow.PendingStepIndex,
                    TimeoutMs = s.SanggaWindow.TimeoutMs,
                },
                ActionLog = new List<GameLogEntry>(s.ActionLog ?? new List<GameLogEntry>()),
                AuditLog = new List<AuditEntry>(s.AuditLog ?? new List<AuditEntry>()),
                RngSeed = s.RngSeed,
            };
        }
    }
}
