using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Athanasia.Core.Data;
using Athanasia.Core.Engine;
using Athanasia.Core.Map;
using Athanasia.Core.Models;

namespace Athanasia.Networking
{
    using Board = Athanasia.Core.Models.Board;
    /// <summary>
    /// Offline room transport for Solo vs Bots and Pass-and-Play matches.
    /// Runs GameEngine.Reduce, BotPolicy, and 1-second CLOCK_TICK locally with zero network dependency.
    /// </summary>
    public sealed class LocalRoomTransport : IRoomTransport
    {
        private static readonly string[] SeatColors =
        {
            "#10b981", "#ef4444", "#3b82f6", "#a855f7", "#f59e0b", "#ec4899", "#06b6d4"
        };

        private static readonly string[] BotNames =
        {
            "Babaylan Amihan",
            "Mandirigma Tala",
            "Guro Bayani",
            "Datu Dumagit",
            "Katalonan Mayari",
            "Mandaragat Sinag"
        };

        private readonly Dictionary<string, RoomMetadata> _rooms = new Dictionary<string, RoomMetadata>(StringComparer.OrdinalIgnoreCase);
        private readonly Random _codeRng = new Random();
        private DeterministicRng _botRng;

        private float _botThinkTimer;
        private float _activeModalTickAccum;
        private int _clockAnchorRemainingSeconds;
        private long _clockAnchorUtcMs;
        private bool _clockAnchorIsRunning;

        public float BotActionDelaySeconds { get; set; } = 0.45f;
        public bool AutoRunBots { get; set; } = true;

        public RoomMetadata CurrentRoom { get; private set; }
        public string LocalPlayerId { get; private set; }
        public TransportConnectionState ConnectionState { get; private set; } = TransportConnectionState.Disconnected;
        public bool IsHost => CurrentRoom != null && CurrentRoom.HostPlayerId == LocalPlayerId;

        public event Action<RoomMetadata> OnRoomUpdated;
        public event Action<RuntimeChatMessage> OnChatMessage;
        public event Action<TransportConnectionState> OnConnectionStateChanged;
        public event Action<string> OnError;
        public event Action<IReadOnlyList<GamePresentationEvent>> OnPresentationEvents;

        public Task<RoomMetadata> CreateRoom(
            UserProfile hostUser,
            string roomName,
            MapDefinition map = null,
            string mapSource = "canonical",
            string gmMode = "player",
            HostOptions options = null)
        {
            if (hostUser == null || string.IsNullOrWhiteSpace(hostUser.Id))
            {
                const string err = "Missing host user profile.";
                OnError?.Invoke(err);
                return Task.FromException<RoomMetadata>(new ArgumentException(err, nameof(hostUser)));
            }

            SetConnectionState(TransportConnectionState.Connecting);

            string roomCode = GenerateRoomCode();
            MapDefinition resolvedMap = map ?? CanonicalMapFactory.CreateCanonicalJourneyMap();
            HostOptions resolvedOptions = options ?? CardsDatabase.CreateDefaultHostOptions();
            bool isDedicatedGm = string.Equals(gmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase);

            var hostPlayer = new RoomPlayer
            {
                Id = hostUser.Id,
                Name = string.IsNullOrWhiteSpace(hostUser.Name) ? "Host" : hostUser.Name,
                Avatar = string.IsNullOrWhiteSpace(hostUser.Avatar) ? "datu" : hostUser.Avatar,
                CustomAvatarUrl = hostUser.CustomAvatarUrl,
                Color = string.IsNullOrWhiteSpace(hostUser.Color) ? SeatColors[0] : hostUser.Color,
                IsHost = true,
                IsGM = isDedicatedGm,
                IsReady = true,
                IsBot = false,
                ConnectionStatus = PlayerConnectionStatus.connected
            };

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var room = new RoomMetadata
            {
                RoomCode = roomCode,
                Name = string.IsNullOrWhiteSpace(roomName) ? $"Diwa Match {roomCode}" : roomName.Trim(),
                HostPlayerId = hostUser.Id,
                GmPlayerId = isDedicatedGm ? hostUser.Id : null,
                GmMode = isDedicatedGm ? "dedicated_gm" : "player",
                Map = resolvedMap,
                MapSource = string.IsNullOrWhiteSpace(mapSource) ? "canonical" : mapSource,
                MapName = string.IsNullOrWhiteSpace(resolvedMap?.Name) ? "Canonical Serpentine Journey" : resolvedMap.Name,
                HostOptions = resolvedOptions,
                Players = new List<RoomPlayer> { hostPlayer },
                Status = "lobby",
                GameState = null,
                RejoinQueue = new List<RejoinRequest>(),
                PlayerSessions = new Dictionary<string, PlayerSessionRecord>
                {
                    [hostUser.Id] = new PlayerSessionRecord
                    {
                        PlayerId = hostUser.Id,
                        SessionToken = $"local_{hostUser.Id}_{nowMs}",
                        LastHeartbeat = nowMs,
                        ConnectionStatus = PlayerConnectionStatus.connected
                    }
                },
                Revision = 1,
                UpdatedAt = nowMs,
                CreatedAt = DateTime.UtcNow.ToString("o")
            };

            _rooms[roomCode] = room;
            CurrentRoom = room;
            LocalPlayerId = hostUser.Id;
            _botRng = new DeterministicRng(Environment.TickCount ^ roomCode.GetHashCode());
            _botThinkTimer = 0f;
            ResetClockAnchor(null);

            SetConnectionState(TransportConnectionState.Connected);
            OnRoomUpdated?.Invoke(room);
            return Task.FromResult(room);
        }

        public Task<RoomMetadata> JoinRoom(string roomCode, UserProfile user)
        {
            if (string.IsNullOrWhiteSpace(roomCode) || user == null || string.IsNullOrWhiteSpace(user.Id))
            {
                const string err = "Invalid room code or user profile.";
                OnError?.Invoke(err);
                return Task.FromException<RoomMetadata>(new ArgumentException(err));
            }

            string normalized = roomCode.Trim().ToUpperInvariant();
            if (!_rooms.TryGetValue(normalized, out RoomMetadata room))
            {
                string err = $"Local room '{normalized}' was not found.";
                OnError?.Invoke(err);
                return Task.FromException<RoomMetadata>(new InvalidOperationException(err));
            }

            if (room.Status == "playing")
            {
                string err = "Match is already in progress. Use RequestRejoin with your Rejoin Code.";
                OnError?.Invoke(err);
                return Task.FromException<RoomMetadata>(new InvalidOperationException(err));
            }

            RoomPlayer existing = room.Players.FirstOrDefault(p => p.Id == user.Id);
            if (existing != null)
            {
                existing.Name = user.Name;
                existing.Avatar = user.Avatar;
                existing.CustomAvatarUrl = user.CustomAvatarUrl;
                existing.ConnectionStatus = PlayerConnectionStatus.connected;
            }
            else
            {
                if (room.Players.Count >= 7)
                {
                    const string err = "Room is full (maximum 7 players).";
                    OnError?.Invoke(err);
                    return Task.FromException<RoomMetadata>(new InvalidOperationException(err));
                }

                room.Players.Add(new RoomPlayer
                {
                    Id = user.Id,
                    Name = user.Name,
                    Avatar = string.IsNullOrWhiteSpace(user.Avatar) ? "babaylan" : user.Avatar,
                    CustomAvatarUrl = user.CustomAvatarUrl,
                    Color = string.IsNullOrWhiteSpace(user.Color) ? SeatColors[room.Players.Count % SeatColors.Length] : user.Color,
                    IsHost = false,
                    IsGM = false,
                    IsReady = false,
                    IsBot = false,
                    ConnectionStatus = PlayerConnectionStatus.connected
                });
            }

            CurrentRoom = room;
            LocalPlayerId = user.Id;
            BumpRevision(room);
            SetConnectionState(TransportConnectionState.Connected);
            OnRoomUpdated?.Invoke(room);
            return Task.FromResult(room);
        }

        public Task LeaveRoom()
        {
            if (CurrentRoom != null && !string.IsNullOrEmpty(LocalPlayerId))
            {
                if (CurrentRoom.Status == "lobby")
                {
                    CurrentRoom.Players.RemoveAll(p => p.Id == LocalPlayerId);
                }
                else if (CurrentRoom.GameState?.Players != null &&
                         CurrentRoom.GameState.Players.TryGetValue(LocalPlayerId, out PlayerState gp))
                {
                    gp.ConnectionStatus = PlayerConnectionStatus.left;
                    gp.DisconnectedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                }
            }

            CurrentRoom = null;
            LocalPlayerId = null;
            _botThinkTimer = 0f;
            ResetClockAnchor(null);
            SetConnectionState(TransportConnectionState.Disconnected);
            return Task.CompletedTask;
        }

        public RoomPlayer AddLocalPlayer(string playerName, string avatarId = null)
        {
            if (CurrentRoom == null || CurrentRoom.Status != "lobby" || CurrentRoom.Players.Count >= 7)
            {
                return null;
            }

            int humanCount = CurrentRoom.Players.Count(p => p.IsBot != true);
            string resolvedName = string.IsNullOrWhiteSpace(playerName)
                ? $"Adventurer {humanCount + 1}"
                : playerName.Trim();

            string resolvedAvatar = avatarId;
            if (string.IsNullOrWhiteSpace(resolvedAvatar))
            {
                var usedAvatars = new HashSet<string>(
                    CurrentRoom.Players.Select(p => p.Avatar).Where(a => !string.IsNullOrEmpty(a)),
                    StringComparer.OrdinalIgnoreCase);
                AvatarPreset unused = AvatarCatalog.DefaultAvatars.FirstOrDefault(a => !usedAvatars.Contains(a.Id));
                resolvedAvatar = unused != null
                    ? unused.Id
                    : AvatarCatalog.DefaultAvatars[CurrentRoom.Players.Count % AvatarCatalog.DefaultAvatars.Count].Id;
            }

            var localPlayer = new RoomPlayer
            {
                Id = $"local_p_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{CurrentRoom.Players.Count}",
                Name = resolvedName,
                Avatar = resolvedAvatar,
                Color = SeatColors[CurrentRoom.Players.Count % SeatColors.Length],
                IsHost = false,
                IsGM = false,
                IsReady = true,
                IsBot = false,
                ConnectionStatus = PlayerConnectionStatus.connected
            };

            CurrentRoom.Players.Add(localPlayer);
            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);
            return localPlayer;
        }

        public void AddBot()
        {
            if (CurrentRoom == null || CurrentRoom.Status != "lobby" || CurrentRoom.Players.Count >= 7)
            {
                return;
            }

            int botIdx = CurrentRoom.Players.Count(p => p.IsBot == true);
            string name = BotNames[botIdx % BotNames.Length] + " (Bot)";
            string avatar = AvatarCatalog.DefaultAvatars[(botIdx + 1) % AvatarCatalog.DefaultAvatars.Count].Id;
            string botId = $"bot_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{botIdx}";

            CurrentRoom.Players.Add(new RoomPlayer
            {
                Id = botId,
                Name = name,
                Avatar = avatar,
                Color = SeatColors[CurrentRoom.Players.Count % SeatColors.Length],
                IsHost = false,
                IsGM = false,
                IsReady = true,
                IsBot = true,
                ConnectionStatus = PlayerConnectionStatus.connected
            });

            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);
        }

        public void KickPlayer(string playerId)
        {
            if (CurrentRoom == null || string.IsNullOrEmpty(playerId)) return;
            if (CurrentRoom.Status == "lobby")
            {
                CurrentRoom.Players.RemoveAll(p => p.Id == playerId && !p.IsHost);
                BumpRevision(CurrentRoom);
                OnRoomUpdated?.Invoke(CurrentRoom);
            }
            else if (CurrentRoom.GameState != null)
            {
                DispatchCommand(new GameCommand
                {
                    Type = GameCommandType.KICK_PLAYER,
                    PlayerId = playerId
                });
            }
        }

        public void ToggleReady(string playerId)
        {
            if (CurrentRoom == null || CurrentRoom.Status != "lobby") return;
            RoomPlayer target = CurrentRoom.Players.FirstOrDefault(p => p.Id == playerId);
            if (target == null) return;
            target.IsReady = !target.IsReady;
            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);
        }

        public void AssignGM(string targetPlayerId)
        {
            if (CurrentRoom == null) return;
            CurrentRoom.GmPlayerId = string.IsNullOrEmpty(targetPlayerId) ? null : targetPlayerId;
            CurrentRoom.GmMode = string.IsNullOrEmpty(targetPlayerId) ? "player" : "dedicated_gm";
            foreach (RoomPlayer p in CurrentRoom.Players)
            {
                p.IsGM = p.Id == CurrentRoom.GmPlayerId;
            }
            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);
        }

        public void ReorderSeats(IList<string> newOrder)
        {
            if (CurrentRoom == null || newOrder == null || newOrder.Count == 0) return;
            var map = CurrentRoom.Players.ToDictionary(p => p.Id, p => p);
            var reordered = new List<RoomPlayer>(CurrentRoom.Players.Count);
            foreach (string pid in newOrder)
            {
                if (map.TryGetValue(pid, out RoomPlayer p))
                {
                    reordered.Add(p);
                }
            }
            foreach (RoomPlayer p in CurrentRoom.Players)
            {
                if (!reordered.Contains(p))
                {
                    reordered.Add(p);
                }
            }
            CurrentRoom.Players = reordered;

            if (CurrentRoom.GameState != null)
            {
                DispatchCommand(new GameCommand
                {
                    Type = GameCommandType.REORDER_SEATS,
                    NewSeatOrder = new List<string>(newOrder)
                });
            }
            else
            {
                BumpRevision(CurrentRoom);
                OnRoomUpdated?.Invoke(CurrentRoom);
            }
        }

        public void StartMatch()
        {
            if (CurrentRoom == null)
            {
                OnError?.Invoke("No active room to start.");
                return;
            }

            Board board = BoardAdapter.BuildBoard(CurrentRoom.Map);
            List<RoomPlayer> boardPlayers = CurrentRoom.Players.Where(p => !p.IsGM).ToList();

            while (boardPlayers.Count < 4)
            {
                int botIdx = boardPlayers.Count;
                string botId = $"bot_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{botIdx}";
                var botPlayer = new RoomPlayer
                {
                    Id = botId,
                    Name = $"{BotNames[botIdx % BotNames.Length]} (Bot)",
                    Avatar = AvatarCatalog.DefaultAvatars[(botIdx + 1) % AvatarCatalog.DefaultAvatars.Count].Id,
                    Color = SeatColors[CurrentRoom.Players.Count % SeatColors.Length],
                    IsHost = false,
                    IsGM = false,
                    IsReady = true,
                    IsBot = true,
                    ConnectionStatus = PlayerConnectionStatus.connected
                };
                CurrentRoom.Players.Add(botPlayer);
                boardPlayers.Add(botPlayer);
            }

            if (boardPlayers.Count > 7)
            {
                boardPlayers = boardPlayers.Take(7).ToList();
            }

            var initialPlayers = new List<PlayerState>(boardPlayers.Count);
            for (int i = 0; i < boardPlayers.Count; i++)
            {
                RoomPlayer rp = boardPlayers[i];
                initialPlayers.Add(new PlayerState
                {
                    Id = rp.Id,
                    Name = rp.Name,
                    IsBot = rp.IsBot ?? false,
                    Color = rp.Color,
                    SeatIndex = i,
                    Avatar = rp.Avatar,
                    ControlledByUserId = rp.Id,
                    ConnectionStatus = PlayerConnectionStatus.connected
                });
            }

            GameState gameState = GameEngine.CreateInitialGameState(
                $"athanasia_{CurrentRoom.RoomCode}",
                board,
                initialPlayers);

            gameState.HostOptions = CurrentRoom.HostOptions ?? CardsDatabase.CreateDefaultHostOptions();
            GameReduceResult result = GameEngine.Reduce(gameState, new GameCommand { Type = GameCommandType.START_GAME });
            gameState = result.State;

            foreach (RoomPlayer rp in CurrentRoom.Players)
            {
                if (gameState.Players.TryGetValue(rp.Id, out PlayerState gp))
                {
                    rp.RejoinCode = gp.RejoinCode;
                }
            }

            CurrentRoom.Status = "playing";
            CurrentRoom.GameState = gameState;
            CurrentRoom.RejoinQueue = new List<RejoinRequest>();
            _botRng = new DeterministicRng(unchecked((int)gameState.RngSeed ^ 0x5F3759DF));
            _botThinkTimer = 0f;
            ResetClockAnchor(gameState.Clock);

            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);
            if (result.Events != null && result.Events.Count > 0)
            {
                OnPresentationEvents?.Invoke(result.Events);
            }
        }

        public void DispatchCommand(GameCommand command)
        {
            if (CurrentRoom == null || CurrentRoom.GameState == null || command == null)
            {
                return;
            }

            GameReduceResult result = GameEngine.Reduce(CurrentRoom.GameState, command);
            if (!string.IsNullOrEmpty(result.Error))
            {
                OnError?.Invoke(result.Error);
            }

            CurrentRoom.GameState = result.State;
            if (result.State.Status == "ended" || result.State.Phase == GamePhase.GAME_OVER)
            {
                CurrentRoom.Status = "ended";
            }
            else if (result.State.Status == "playing")
            {
                CurrentRoom.Status = "playing";
            }

            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);

            if (result.Events != null && result.Events.Count > 0)
            {
                OnPresentationEvents?.Invoke(result.Events);
            }
        }

        public void SendChat(RuntimeChatMessage message)
        {
            if (message == null || CurrentRoom == null) return;
            if (string.IsNullOrEmpty(message.Id))
            {
                message.Id = $"chat_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{_codeRng.Next(1000, 9999)}";
            }
            if (string.IsNullOrEmpty(message.RoomCode))
            {
                message.RoomCode = CurrentRoom.RoomCode;
            }
            if (string.IsNullOrEmpty(message.Timestamp))
            {
                message.Timestamp = DateTime.Now.ToShortTimeString();
            }
            OnChatMessage?.Invoke(message);
        }

        public void SendHeartbeat()
        {
            if (CurrentRoom == null || string.IsNullOrEmpty(LocalPlayerId)) return;
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            CurrentRoom.PlayerSessions ??= new Dictionary<string, PlayerSessionRecord>();
            CurrentRoom.PlayerSessions[LocalPlayerId] = new PlayerSessionRecord
            {
                PlayerId = LocalPlayerId,
                SessionToken = $"local_{LocalPlayerId}",
                LastHeartbeat = nowMs,
                ConnectionStatus = PlayerConnectionStatus.connected
            };
        }

        public Task<RejoinRequest> RequestRejoin(string roomCode, string rejoinCode, UserProfile user)
        {
            if (CurrentRoom == null || CurrentRoom.GameState?.Players == null || string.IsNullOrWhiteSpace(rejoinCode) || user == null)
            {
                const string err = "Active match and valid rejoin code are required.";
                OnError?.Invoke(err);
                return Task.FromException<RejoinRequest>(new InvalidOperationException(err));
            }

            string normalizedRejoin = rejoinCode.Trim().ToUpperInvariant();
            PlayerState target = CurrentRoom.GameState.Players.Values
                .FirstOrDefault(p => string.Equals(p.RejoinCode, normalizedRejoin, StringComparison.OrdinalIgnoreCase));

            if (target == null)
            {
                string err = $"No player found with Rejoin Code '{normalizedRejoin}'.";
                OnError?.Invoke(err);
                return Task.FromException<RejoinRequest>(new InvalidOperationException(err));
            }

            CurrentRoom.RejoinQueue ??= new List<RejoinRequest>();
            int eligibleVoters = CurrentRoom.GameState.Players.Values.Count(p =>
                p.Id != target.Id &&
                p.IsBot != true &&
                p.ConnectionStatus != PlayerConnectionStatus.disconnected &&
                p.ConnectionStatus != PlayerConnectionStatus.left);

            int requiredApprovals = eligibleVoters == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(eligibleVoters * 0.4));

            var req = new RejoinRequest
            {
                RequestId = $"rejoin_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                RequesterUser = user,
                RejoinCode = target.RejoinCode,
                TargetPlayerId = target.Id,
                TargetPlayerName = target.Name,
                RequiredApprovals = requiredApprovals,
                Status = requiredApprovals == 0 ? "approved" : "pending",
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            CurrentRoom.RejoinQueue.Add(req);
            if (req.Status == "approved")
            {
                ApplyApprovedRejoin(CurrentRoom, req);
            }

            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);
            return Task.FromResult(req);
        }

        public Task VoteRejoin(string requestId, string voterId, bool approve)
        {
            if (CurrentRoom?.RejoinQueue == null) return Task.CompletedTask;
            RejoinRequest req = CurrentRoom.RejoinQueue.FirstOrDefault(r => r.RequestId == requestId);
            if (req == null || req.Status != "pending") return Task.CompletedTask;

            req.Approvals.RemoveAll(id => id == voterId);
            req.Rejections.RemoveAll(id => id == voterId);
            if (approve) req.Approvals.Add(voterId);
            else req.Rejections.Add(voterId);

            int eligibleVoters = CurrentRoom.GameState?.Players?.Values.Count(p =>
                p.Id != req.TargetPlayerId &&
                p.IsBot != true &&
                p.ConnectionStatus != PlayerConnectionStatus.disconnected &&
                p.ConnectionStatus != PlayerConnectionStatus.left) ?? 0;

            int required = eligibleVoters == 0 ? 1 : Math.Max(1, (int)Math.Ceiling(eligibleVoters * 0.4));
            req.RequiredApprovals = required;

            if (req.Approvals.Count >= required)
            {
                req.Status = "approved";
                ApplyApprovedRejoin(CurrentRoom, req);
            }
            else if (eligibleVoters > 0 && eligibleVoters - req.Rejections.Count < required)
            {
                req.Status = "rejected";
            }

            BumpRevision(CurrentRoom);
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);
            return Task.CompletedTask;
        }

        public void Tick(float deltaTime)
        {
            if (CurrentRoom == null || CurrentRoom.GameState == null) return;
            GameState state = CurrentRoom.GameState;
            if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER || state.Phase == GamePhase.PAUSED)
            {
                _clockAnchorIsRunning = false;
                return;
            }

            // 1. Local clock interpolation from RemainingSeconds + anchor timestamp
            if (state.Clock != null && state.Clock.IsRunning)
            {
                if (!_clockAnchorIsRunning)
                {
                    ResetClockAnchor(state.Clock);
                }

                long elapsedSec = Math.Max(0L, (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _clockAnchorUtcMs) / 1000L);
                int interpolated = Math.Max(0, _clockAnchorRemainingSeconds - (int)elapsedSec);
                if (interpolated != state.Clock.RemainingSeconds)
                {
                    state.Clock.RemainingSeconds = interpolated;
                    if (interpolated <= 0)
                    {
                        DispatchCommand(new GameCommand { Type = GameCommandType.CLOCK_TICK });
                        state = CurrentRoom.GameState;
                        if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER) return;
                    }
                    else
                    {
                        OnRoomUpdated?.Invoke(CurrentRoom);
                    }
                }
            }
            else
            {
                _clockAnchorIsRunning = false;
            }

            // 1b. Active timed challenge / Sangga window 1-second tick
            if (HasActiveTimedWindow(state))
            {
                _activeModalTickAccum += deltaTime;
                if (_activeModalTickAccum >= 1f)
                {
                    _activeModalTickAccum -= 1f;
                    DispatchCommand(new GameCommand { Type = GameCommandType.CLOCK_TICK });
                    state = CurrentRoom.GameState;
                    if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER) return;
                }
            }
            else
            {
                _activeModalTickAccum = 0f;
            }

            // 2. Automatic bot decision execution
            if (AutoRunBots && ShouldBotActNow(state))
            {
                _botThinkTimer += deltaTime;
                if (_botThinkTimer >= BotActionDelaySeconds)
                {
                    _botThinkTimer = 0f;
                    _botRng ??= new DeterministicRng(unchecked((int)state.RngSeed ^ 0x5F3759DF));
                    GameCommand cmd = BotPolicy.DecideNextCommand(state, _botRng);
                    if (cmd != null)
                    {
                        DispatchCommand(cmd);
                    }
                }
            }
            else
            {
                _botThinkTimer = 0f;
            }
        }

        public void Dispose()
        {
            CurrentRoom = null;
            _rooms.Clear();
            SetConnectionState(TransportConnectionState.Disconnected);
        }

        private static bool HasActiveTimedWindow(GameState state)
        {
            if (state == null) return false;
            return state.SanggaWindow != null ||
                   (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null && state.ActivePagsubok.HasTimedOut != true) ||
                   (state.Phase == GamePhase.GATE_DEDUCTION && state.ActiveGateAttempt != null && state.ActiveGateAttempt.HasTimedOut != true && state.ActiveGateAttempt.AwaitingHostConfirmation != true) ||
                   (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null && state.ActiveHulingHamon.HasTimedOut != true);
        }

        private bool ShouldBotActNow(GameState state)
        {
            if (state.Players == null || state.Phase == GamePhase.LOBBY) return false;

            if (state.SanggaWindow != null)
            {
                return !string.IsNullOrEmpty(state.SanggaWindow.TargetPlayerId) &&
                       state.Players.TryGetValue(state.SanggaWindow.TargetPlayerId, out PlayerState target) &&
                       target.IsBot == true;
            }

            if (string.IsNullOrEmpty(state.ActivePlayerId)) return false;
            return state.Players.TryGetValue(state.ActivePlayerId, out PlayerState active) && active.IsBot == true;
        }

        private void ApplyApprovedRejoin(RoomMetadata room, RejoinRequest req)
        {
            if (room.GameState?.Players == null) return;
            if (!room.GameState.Players.TryGetValue(req.TargetPlayerId, out PlayerState target)) return;

            string displayName = !string.IsNullOrWhiteSpace(req.RequesterUser?.Name)
                ? req.RequesterUser.Name.Trim()
                : target.Name;

            target.Name = displayName;
            if (!string.IsNullOrWhiteSpace(req.RequesterUser?.Avatar))
            {
                target.Avatar = req.RequesterUser.Avatar;
            }
            target.IsBot = false;
            target.ConnectionStatus = PlayerConnectionStatus.connected;
            target.DisconnectedAt = null;
            target.ControlledByUserId = req.RequesterUser?.Id ?? target.Id;

            RoomPlayer rp = room.Players.FirstOrDefault(p => p.Id == target.Id);
            if (rp != null)
            {
                rp.Name = displayName;
                rp.Avatar = target.Avatar;
                rp.IsBot = false;
                rp.ConnectionStatus = PlayerConnectionStatus.connected;
                rp.DisconnectedAt = null;
            }
        }

        private string GenerateRoomCode()
        {
            const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string digits = "23456789";
            for (int attempt = 0; attempt < 32; attempt++)
            {
                string code = "DIWA" +
                              letters[_codeRng.Next(letters.Length)] +
                              digits[_codeRng.Next(digits.Length)];
                if (!_rooms.ContainsKey(code))
                {
                    return code;
                }
            }
            return "DIWA" + _codeRng.Next(10, 99);
        }

        private void ResetClockAnchor(GameClockState clock)
        {
            if (clock == null)
            {
                _clockAnchorIsRunning = false;
                _clockAnchorRemainingSeconds = 0;
                _clockAnchorUtcMs = 0;
                return;
            }

            _clockAnchorRemainingSeconds = clock.RemainingSeconds;
            _clockAnchorUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _clockAnchorIsRunning = clock.IsRunning;
        }

        private static void BumpRevision(RoomMetadata room)
        {
            room.Revision = (room.Revision ?? 0) + 1;
            room.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private void SetConnectionState(TransportConnectionState state)
        {
            if (ConnectionState == state) return;
            ConnectionState = state;
            OnConnectionStateChanged?.Invoke(state);
        }
    }
}
