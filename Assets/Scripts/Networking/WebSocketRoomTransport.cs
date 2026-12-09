using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Athanasia.Core.Data;
using Athanasia.Core.Engine;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Athanasia.Networking
{
    using Board = Athanasia.Core.Models.Board;
    /// <summary>
    /// Pure .NET System.Net.WebSockets.ClientWebSocket + HttpClient transport speaking
    /// the exact REST + /ws JSON protocol of athanasia-demo-app-v2/server.ts.
    /// Marshals all socket callbacks onto Unity's main thread inside Tick(float deltaTime).
    /// </summary>
    public sealed class WebSocketRoomTransport : IRoomTransport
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

        private readonly string _httpBaseUrl;
        private readonly string _wsUrl;
        private readonly HttpClient _httpClient;
        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();
        private readonly Random _rng = new Random();

        private ClientWebSocket _socket;
        private CancellationTokenSource _socketCts;
        private Task _receiveTask;
        private string _sessionToken;
        private float _heartbeatAccumulator;
        private float _botThinkTimer;
        private float _activeModalTickAccum;
        private DeterministicRng _botRng;
        private bool _disposed;

        // Local clock interpolation anchor (eliminates 1Hz CLOCK_TICK HTTP POST spam)
        private int _clockAnchorRemainingSeconds;
        private long _clockAnchorUtcMs;
        private bool _clockAnchorIsRunning;

        // Deduplication for relayed CHAT_MESSAGE frames
        private readonly HashSet<string> _seenChatIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _seenChatOrder = new Queue<string>();

        public float HeartbeatIntervalSeconds { get; set; } = 15f;
        public float BotActionDelaySeconds { get; set; } = 0.55f;
        public bool HostDrivesBotsAndClock { get; set; } = true;

        public RoomMetadata CurrentRoom { get; private set; }
        public string LocalPlayerId { get; private set; }
        public TransportConnectionState ConnectionState { get; private set; } = TransportConnectionState.Disconnected;
        public bool IsHost => CurrentRoom != null && CurrentRoom.HostPlayerId == LocalPlayerId;

        public event Action<RoomMetadata> OnRoomUpdated;
        public event Action<RuntimeChatMessage> OnChatMessage;
        public event Action<TransportConnectionState> OnConnectionStateChanged;
        public event Action<string> OnError;
        public event Action<IReadOnlyList<GamePresentationEvent>> OnPresentationEvents;

        public static string NormalizeHttpBaseUrl(string serverBaseUrl)
        {
            if (string.IsNullOrWhiteSpace(serverBaseUrl)) return "http://localhost:3000";
            string trimmed = serverBaseUrl.Trim().TrimEnd('/');
            if (trimmed.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
                return "http://" + trimmed.Substring(5).Replace("/ws", "");
            if (trimmed.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
                return "https://" + trimmed.Substring(6).Replace("/ws", "");
            if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                return trimmed;
            return "http://" + trimmed;
        }

        public static async Task<(bool ok, string message)> CheckHealthAsync(string serverBaseUrl)
        {
            string baseUrl = NormalizeHttpBaseUrl(serverBaseUrl);
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
                HttpResponseMessage resp = await client.GetAsync(baseUrl + "/api/health");
                string text = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                {
                    return (false, $"HTTP {(int)resp.StatusCode} from {baseUrl}");
                }
                JObject obj = JObject.Parse(text);
                string engine = obj["engine"]?.Value<string>() ?? "node";
                return (true, $"Online ({engine}) at {baseUrl}");
            }
            catch (Exception ex)
            {
                return (false, $"Unreachable ({baseUrl}): {ex.Message}");
            }
        }

        public static async Task<List<RoomMetadata>> FetchActiveRoomsAsync(string serverBaseUrl)
        {
            string baseUrl = NormalizeHttpBaseUrl(serverBaseUrl);
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            HttpResponseMessage resp = await client.GetAsync(baseUrl + "/api/rooms");
            string text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"HTTP {(int)resp.StatusCode} fetching rooms");
            }

            JArray arr = JArray.Parse(text);
            var list = new List<RoomMetadata>(arr.Count);
            foreach (JObject item in arr.OfType<JObject>())
            {
                int count = item["playerCount"]?.Value<int>() ?? 0;
                var placeholders = new List<RoomPlayer>(count);
                for (int i = 0; i < count; i++)
                {
                    placeholders.Add(new RoomPlayer { Id = $"p_{i}" });
                }

                list.Add(new RoomMetadata
                {
                    RoomCode = item["roomCode"]?.Value<string>(),
                    Name = item["name"]?.Value<string>(),
                    HostPlayerId = item["hostPlayerId"]?.Value<string>(),
                    Status = item["status"]?.Value<string>() ?? "lobby",
                    MapName = item["mapName"]?.Value<string>(),
                    CreatedAt = item["createdAt"]?.Value<string>(),
                    Players = placeholders
                });
            }
            return list;
        }

        public WebSocketRoomTransport(string serverBaseUrl = "http://localhost:3000")
        {
            if (string.IsNullOrWhiteSpace(serverBaseUrl))
            {
                serverBaseUrl = "http://localhost:3000";
            }

            string trimmed = serverBaseUrl.Trim().TrimEnd('/');
            if (trimmed.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
            {
                _wsUrl = trimmed.EndsWith("/ws", StringComparison.OrdinalIgnoreCase) ? trimmed : trimmed + "/ws";
                _httpBaseUrl = "http://" + trimmed.Substring(5).Replace("/ws", "");
            }
            else if (trimmed.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            {
                _wsUrl = trimmed.EndsWith("/ws", StringComparison.OrdinalIgnoreCase) ? trimmed : trimmed + "/ws";
                _httpBaseUrl = "https://" + trimmed.Substring(6).Replace("/ws", "");
            }
            else if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                _httpBaseUrl = trimmed;
                _wsUrl = "wss://" + trimmed.Substring(8) + "/ws";
            }
            else if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                _httpBaseUrl = trimmed;
                _wsUrl = "ws://" + trimmed.Substring(7) + "/ws";
            }
            else
            {
                _httpBaseUrl = "http://" + trimmed;
                _wsUrl = "ws://" + trimmed + "/ws";
            }

            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
        }

        public async Task<RoomMetadata> CreateRoom(
            UserProfile hostUser,
            string roomName,
            MapDefinition map = null,
            string mapSource = "canonical",
            string gmMode = "player",
            HostOptions options = null)
        {
            if (hostUser == null || string.IsNullOrWhiteSpace(hostUser.Id))
            {
                throw new ArgumentException("Missing host user profile.", nameof(hostUser));
            }

            EnqueueStateChange(TransportConnectionState.Connecting);

            string roomCode = GenerateRoomCode();
            MapDefinition resolvedMap = map ?? CanonicalMapFactory.CreateCanonicalJourneyMap();
            HostOptions resolvedOptions = options ?? CardsDatabase.CreateDefaultHostOptions();
            bool isDedicatedGm = string.Equals(gmMode, "dedicated_gm", StringComparison.OrdinalIgnoreCase);
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            _sessionToken = $"tok_{hostUser.Id}_{nowMs}";

            var roomPayload = new RoomMetadata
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
                Players = new List<RoomPlayer>
                {
                    new RoomPlayer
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
                    }
                },
                Status = "lobby",
                GameState = null,
                RejoinQueue = new List<RejoinRequest>(),
                PlayerSessions = new Dictionary<string, PlayerSessionRecord>
                {
                    [hostUser.Id] = new PlayerSessionRecord
                    {
                        PlayerId = hostUser.Id,
                        SessionToken = _sessionToken,
                        LastHeartbeat = nowMs,
                        ConnectionStatus = PlayerConnectionStatus.connected
                    }
                },
                Revision = 1,
                UpdatedAt = nowMs,
                CreatedAt = DateTime.UtcNow.ToString("o")
            };

            RoomMetadata created = await PostJsonAsync<RoomMetadata>("/api/rooms/create", roomPayload);
            LocalPlayerId = hostUser.Id;
            CurrentRoom = created;
            await ConnectAndSubscribeSocketAsync(created.RoomCode, LocalPlayerId, _sessionToken);
            EnqueueRoomUpdate(created);
            return created;
        }

        public async Task<RoomMetadata> JoinRoom(string roomCode, UserProfile user)
        {
            if (string.IsNullOrWhiteSpace(roomCode) || user == null || string.IsNullOrWhiteSpace(user.Id))
            {
                throw new ArgumentException("Room code and user profile are required.");
            }

            EnqueueStateChange(TransportConnectionState.Connecting);
            string code = roomCode.Trim().ToUpperInvariant();
            _sessionToken = $"tok_{user.Id}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";

            var body = new
            {
                user,
                playerId = user.Id
            };

            RoomMetadata joined = await PostJsonAsync<RoomMetadata>($"/api/rooms/{code}/join", body);
            LocalPlayerId = user.Id;
            CurrentRoom = joined;
            await ConnectAndSubscribeSocketAsync(joined.RoomCode, LocalPlayerId, _sessionToken);
            EnqueueRoomUpdate(joined);
            return joined;
        }

        public async Task LeaveRoom()
        {
            string code = CurrentRoom?.RoomCode;
            string pid = LocalPlayerId;

            await CloseSocketAsync();

            if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(pid))
            {
                try
                {
                    await PostJsonAsync<JObject>($"/api/rooms/{code}/exit", new { playerId = pid });
                }
                catch (Exception ex)
                {
                    EnqueueError($"LeaveRoom HTTP notice: {ex.Message}");
                }
            }

            CurrentRoom = null;
            LocalPlayerId = null;
            EnqueueStateChange(TransportConnectionState.Disconnected);
        }

        public void DispatchCommand(GameCommand command)
        {
            if (CurrentRoom == null || CurrentRoom.GameState == null || command == null)
            {
                return;
            }

            // Non-host connected clients forward lightweight COMMAND_REQUEST to the Host so the Host
            // runs GameEngine.Reduce authoritatively and broadcasts ROOM_UPDATED + presentation events.
            if (!IsHost && _socket != null && _socket.State == WebSocketState.Open)
            {
                var frame = new
                {
                    type = "COMMAND_REQUEST",
                    roomCode = CurrentRoom.RoomCode,
                    playerId = LocalPlayerId,
                    command
                };
                _ = SendSocketJsonAsync(frame);
                return;
            }

            GameReduceResult result = GameEngine.Reduce(CurrentRoom.GameState, command);
            if (!string.IsNullOrEmpty(result.Error))
            {
                EnqueueError(result.Error);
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

            int baseRevision = CurrentRoom.Revision ?? 0;
            int nextRevision = baseRevision + 1;
            CurrentRoom.Revision = nextRevision;
            CurrentRoom.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            ResetClockAnchor(CurrentRoom.GameState?.Clock);

            OnRoomUpdated?.Invoke(CurrentRoom);
            if (result.Events != null && result.Events.Count > 0)
            {
                OnPresentationEvents?.Invoke(result.Events);
            }

            string code = CurrentRoom.RoomCode;
            GameState stateSnapshot = CurrentRoom.GameState;
            _ = SyncCommandToServerAsync(code, command, stateSnapshot, result.Events, baseRevision, nextRevision);
        }

        public void SendChat(RuntimeChatMessage message)
        {
            if (message == null || CurrentRoom == null) return;
            if (string.IsNullOrEmpty(message.Id))
            {
                message.Id = $"chat_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{_rng.Next(1000, 9999)}";
            }
            if (string.IsNullOrEmpty(message.RoomCode))
            {
                message.RoomCode = CurrentRoom.RoomCode;
            }
            if (string.IsNullOrEmpty(message.Timestamp))
            {
                message.Timestamp = DateTime.Now.ToShortTimeString();
            }

            RememberChatId(message.Id);
            OnChatMessage?.Invoke(message);

            if (_socket != null && _socket.State == WebSocketState.Open)
            {
                var frame = new
                {
                    type = "CHAT_MESSAGE",
                    roomCode = CurrentRoom.RoomCode,
                    message
                };
                _ = SendSocketJsonAsync(frame);
            }
        }

        public void SendHeartbeat()
        {
            if (CurrentRoom == null || string.IsNullOrEmpty(LocalPlayerId)) return;

            string code = CurrentRoom.RoomCode;
            string pid = LocalPlayerId;
            string token = _sessionToken ?? $"tok_{pid}";

            if (_socket != null && _socket.State == WebSocketState.Open)
            {
                var frame = new
                {
                    type = "HEARTBEAT",
                    roomCode = code,
                    playerId = pid,
                    sessionToken = token
                };
                _ = SendSocketJsonAsync(frame);
            }
            else
            {
                _ = PostJsonAsync<JObject>($"/api/rooms/{code}/heartbeat", new
                {
                    playerId = pid,
                    sessionToken = token
                });
            }
        }

        public async Task<RejoinRequest> RequestRejoin(string roomCode, string rejoinCode, UserProfile user)
        {
            if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(rejoinCode) || user == null)
            {
                throw new ArgumentException("Room code, rejoin code, and user profile are required.");
            }

            string code = roomCode.Trim().ToUpperInvariant();
            JObject response = await PostJsonAsync<JObject>($"/api/rooms/{code}/rejoin-request", new
            {
                rejoinCode = rejoinCode.Trim().ToUpperInvariant(),
                user
            });

            RoomMetadata updatedRoom = response["room"]?.ToObject<RoomMetadata>();
            RejoinRequest req = response["request"]?.ToObject<RejoinRequest>();

            if (updatedRoom != null)
            {
                CurrentRoom = updatedRoom;
                if (req != null && req.Status == "approved")
                {
                    LocalPlayerId = req.TargetPlayerId;
                    _sessionToken = $"tok_{LocalPlayerId}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
                    await ConnectAndSubscribeSocketAsync(code, LocalPlayerId, _sessionToken);
                }
                EnqueueRoomUpdate(updatedRoom);
            }

            return req;
        }

        public async Task VoteRejoin(string requestId, string voterId, bool approve)
        {
            if (CurrentRoom == null || string.IsNullOrEmpty(requestId) || string.IsNullOrEmpty(voterId))
            {
                return;
            }

            string code = CurrentRoom.RoomCode;
            JObject response = await PostJsonAsync<JObject>($"/api/rooms/{code}/rejoin-vote", new
            {
                requestId,
                voterId,
                approve
            });

            RoomMetadata updatedRoom = response["room"]?.ToObject<RoomMetadata>();
            if (updatedRoom != null)
            {
                CurrentRoom = updatedRoom;
                EnqueueRoomUpdate(updatedRoom);
            }
        }

        public void AddBot()
        {
            if (CurrentRoom == null || CurrentRoom.Status != "lobby" || CurrentRoom.Players.Count >= 7) return;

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

            SyncFullRoomToServer();
        }

        public void KickPlayer(string playerId)
        {
            if (CurrentRoom == null || string.IsNullOrEmpty(playerId)) return;
            if (CurrentRoom.Status == "lobby")
            {
                CurrentRoom.Players.RemoveAll(p => p.Id == playerId && !p.IsHost);
                SyncFullRoomToServer();
            }
            else if (CurrentRoom.GameState != null)
            {
                DispatchCommand(new GameCommand { Type = GameCommandType.KICK_PLAYER, PlayerId = playerId });
            }
        }

        public void ToggleReady(string playerId)
        {
            if (CurrentRoom == null || CurrentRoom.Status != "lobby") return;
            RoomPlayer target = CurrentRoom.Players.FirstOrDefault(p => p.Id == playerId);
            if (target == null) return;
            target.IsReady = !target.IsReady;
            SyncFullRoomToServer();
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
            SyncFullRoomToServer();
        }

        public void ReorderSeats(IList<string> newOrder)
        {
            if (CurrentRoom == null || newOrder == null || newOrder.Count == 0) return;
            var map = CurrentRoom.Players.ToDictionary(p => p.Id, p => p);
            var reordered = new List<RoomPlayer>(CurrentRoom.Players.Count);
            foreach (string pid in newOrder)
            {
                if (map.TryGetValue(pid, out RoomPlayer p)) reordered.Add(p);
            }
            foreach (RoomPlayer p in CurrentRoom.Players)
            {
                if (!reordered.Contains(p)) reordered.Add(p);
            }
            CurrentRoom.Players = reordered;

            if (CurrentRoom.GameState != null)
            {
                DispatchCommand(new GameCommand { Type = GameCommandType.REORDER_SEATS, NewSeatOrder = new List<string>(newOrder) });
            }
            else
            {
                SyncFullRoomToServer();
            }
        }

        public void StartMatch()
        {
            if (CurrentRoom == null) return;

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

            GameState gameState = GameEngine.CreateInitialGameState($"athanasia_{CurrentRoom.RoomCode}", board, initialPlayers);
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

            SyncFullRoomToServer();
            if (result.Events != null && result.Events.Count > 0)
            {
                OnPresentationEvents?.Invoke(result.Events);
            }
        }

        public void Tick(float deltaTime)
        {
            while (_mainThreadQueue.TryDequeue(out Action work))
            {
                try
                {
                    work?.Invoke();
                }
                catch (Exception ex)
                {
                    OnError?.Invoke($"Main-thread transport callback failed: {ex.Message}");
                }
            }

            if (CurrentRoom == null) return;

            if (ConnectionState == TransportConnectionState.Connected)
            {
                _heartbeatAccumulator += deltaTime;
                if (_heartbeatAccumulator >= HeartbeatIntervalSeconds)
                {
                    _heartbeatAccumulator = 0f;
                    SendHeartbeat();
                }
            }

            if (CurrentRoom.Status == "playing" && CurrentRoom.GameState != null)
            {
                GameState state = CurrentRoom.GameState;
                if (state.Status == "ended" || state.Phase == GamePhase.GAME_OVER || state.Phase == GamePhase.PAUSED)
                {
                    _clockAnchorIsRunning = false;
                    return;
                }

                // Interpolate countdown locally from Clock.RemainingSeconds + anchor timestamp (zero network spam)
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
                        if (interpolated <= 0 && IsHost)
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

                if (IsHost && HasActiveTimedWindow(state))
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

                if (HostDrivesBotsAndClock && IsHost && ShouldBotActNow(state))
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
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _ = CloseSocketAsync();
            _httpClient.Dispose();
        }

        private async Task ConnectAndSubscribeSocketAsync(string roomCode, string playerId, string sessionToken)
        {
            await CloseSocketAsync();

            _socketCts = new CancellationTokenSource();
            _socket = new ClientWebSocket();

            try
            {
                await _socket.ConnectAsync(new Uri(_wsUrl), _socketCts.Token);
                EnqueueStateChange(TransportConnectionState.Connected);

                await SendSocketJsonAsync(new
                {
                    type = "SUBSCRIBE_ROOM",
                    roomCode = roomCode.ToUpperInvariant(),
                    playerId,
                    sessionToken
                });

                _receiveTask = Task.Run(() => ReceiveLoopAsync(_socket, _socketCts.Token));
            }
            catch (Exception ex)
            {
                EnqueueStateChange(TransportConnectionState.Error);
                EnqueueError($"WebSocket connection failed: {ex.Message}");
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken ct)
        {
            byte[] buffer = new byte[16 * 1024];
            try
            {
                while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    using (var ms = new MemoryStream())
                    {
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                            if (result.MessageType == WebSocketMessageType.Close)
                            {
                                EnqueueStateChange(TransportConnectionState.Disconnected);
                                return;
                            }
                            if (result.Count > 0)
                            {
                                ms.Write(buffer, 0, result.Count);
                            }
                        }
                        while (!result.EndOfMessage);

                        if (result.MessageType == WebSocketMessageType.Text)
                        {
                            string json = Encoding.UTF8.GetString(ms.ToArray());
                            HandleIncomingSocketJson(json);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown
            }
            catch (Exception ex)
            {
                EnqueueStateChange(TransportConnectionState.Disconnected);
                EnqueueError($"WebSocket receive error: {ex.Message}");
            }
        }

        private void HandleIncomingSocketJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return;

            try
            {
                JObject msg = JObject.Parse(json);
                string type = msg["type"]?.Value<string>();
                if (string.IsNullOrEmpty(type)) return;

                if (type == "ROOM_UPDATED" || type == "SYNC_REJECTED")
                {
                    RoomMetadata room = msg["room"]?.ToObject<RoomMetadata>();
                    List<GamePresentationEvent> events = msg["events"]?.ToObject<List<GamePresentationEvent>>();
                    if (room != null)
                    {
                        EnqueueRoomUpdate(room, forceApply: type == "SYNC_REJECTED", events: events);
                    }
                }
                else if (type == "CHAT_MESSAGE")
                {
                    RuntimeChatMessage chat = msg["message"]?.ToObject<RuntimeChatMessage>();
                    if (chat != null)
                    {
                        _mainThreadQueue.Enqueue(() =>
                        {
                            if (!string.IsNullOrEmpty(chat.Id) && _seenChatIds.Contains(chat.Id))
                            {
                                return;
                            }
                            RememberChatId(chat.Id);
                            OnChatMessage?.Invoke(chat);
                        });
                    }
                }
                else if (type == "COMMAND_REQUEST")
                {
                    GameCommand cmd = msg["command"]?.ToObject<GameCommand>();
                    if (cmd != null)
                    {
                        _mainThreadQueue.Enqueue(() =>
                        {
                            if (IsHost)
                            {
                                DispatchCommand(cmd);
                            }
                        });
                    }
                }
            }
            catch
            {
                // Ignore malformed socket frames (matches server.ts)
            }
        }

        private async Task SendSocketJsonAsync(object payload)
        {
            ClientWebSocket socket = _socket;
            if (socket == null || socket.State != WebSocketState.Open) return;

            try
            {
                string json = JsonConvert.SerializeObject(payload);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                CancellationToken ct = _socketCts?.Token ?? CancellationToken.None;
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct);
            }
            catch (Exception ex)
            {
                EnqueueError($"WebSocket send failed: {ex.Message}");
            }
        }

        private async Task CloseSocketAsync()
        {
            CancellationTokenSource cts = _socketCts;
            ClientWebSocket socket = _socket;
            _socketCts = null;
            _socket = null;

            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }

            if (socket != null)
            {
                try
                {
                    if (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseReceived)
                    {
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client closing", CancellationToken.None);
                    }
                }
                catch { }
                finally
                {
                    socket.Dispose();
                }
            }

            cts?.Dispose();
        }

        private async Task<T> PostJsonAsync<T>(string relativePath, object body)
        {
            string url = _httpBaseUrl + relativePath;
            string json = JsonConvert.SerializeObject(body);
            using (var content = new StringContent(json, Encoding.UTF8, "application/json"))
            {
                HttpResponseMessage response = await _httpClient.PostAsync(url, content);
                string responseText = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    string errMsg = $"HTTP {(int)response.StatusCode}";
                    try
                    {
                        JObject errObj = JObject.Parse(responseText);
                        string serverErr = errObj["error"]?.Value<string>() ?? errObj["reason"]?.Value<string>();
                        if (!string.IsNullOrEmpty(serverErr)) errMsg = serverErr;
                    }
                    catch { }

                    EnqueueError(errMsg);
                    throw new HttpRequestException(errMsg);
                }

                return JsonConvert.DeserializeObject<T>(responseText);
            }
        }

        private void SyncFullRoomToServer()
        {
            if (CurrentRoom == null) return;
            int baseRevision = CurrentRoom.Revision ?? 0;
            int nextRevision = baseRevision + 1;
            CurrentRoom.Revision = nextRevision;
            CurrentRoom.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            ResetClockAnchor(CurrentRoom.GameState?.Clock);
            OnRoomUpdated?.Invoke(CurrentRoom);

            string code = CurrentRoom.RoomCode;
            RoomMetadata snapshot = CurrentRoom;
            _ = Task.Run(async () =>
            {
                try
                {
                    if (_socket != null && _socket.State == WebSocketState.Open)
                    {
                        await SendSocketJsonAsync(new
                        {
                            type = "STATE_SYNC",
                            roomCode = code,
                            baseRevision,
                            revision = nextRevision,
                            room = snapshot
                        });
                    }
                    else
                    {
                        await PostJsonAsync<RoomMetadata>($"/api/rooms/{code}/command", new { room = snapshot });
                    }
                }
                catch (Exception ex)
                {
                    EnqueueError($"Failed to sync room to server: {ex.Message}");
                }
            });
        }

        private async Task SyncCommandToServerAsync(
            string roomCode,
            GameCommand command,
            GameState gameState,
            List<GamePresentationEvent> events,
            int baseRevision,
            int nextRevision)
        {
            try
            {
                if (_socket != null && _socket.State == WebSocketState.Open)
                {
                    await SendSocketJsonAsync(new
                    {
                        type = "STATE_SYNC",
                        roomCode,
                        playerId = LocalPlayerId,
                        baseRevision,
                        revision = nextRevision,
                        command,
                        gameState,
                        events
                    });
                }
                else
                {
                    await PostJsonAsync<RoomMetadata>($"/api/rooms/{roomCode}/command", new { gameState });
                }
            }
            catch (Exception ex)
            {
                EnqueueError($"Failed to sync command state to server: {ex.Message}");
            }
        }

        private void EnqueueRoomUpdate(RoomMetadata room, bool forceApply = false, List<GamePresentationEvent> events = null)
        {
            _mainThreadQueue.Enqueue(() =>
            {
                if (!forceApply && CurrentRoom != null &&
                    string.Equals(CurrentRoom.RoomCode, room.RoomCode, StringComparison.OrdinalIgnoreCase) &&
                    (room.Revision ?? 0) < (CurrentRoom.Revision ?? 0))
                {
                    return;
                }

                bool isHostSelfEcho = !forceApply &&
                                      CurrentRoom != null &&
                                      IsHost &&
                                      (room.Revision ?? 0) == (CurrentRoom.Revision ?? 0);

                CurrentRoom = room;
                ResetClockAnchor(room?.GameState?.Clock);
                OnRoomUpdated?.Invoke(room);

                if (!isHostSelfEcho && events != null && events.Count > 0)
                {
                    OnPresentationEvents?.Invoke(events);
                }
            });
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

        private void RememberChatId(string chatId)
        {
            if (string.IsNullOrEmpty(chatId) || !_seenChatIds.Add(chatId)) return;
            _seenChatOrder.Enqueue(chatId);
            while (_seenChatOrder.Count > 200)
            {
                string oldest = _seenChatOrder.Dequeue();
                _seenChatIds.Remove(oldest);
            }
        }

        private void EnqueueStateChange(TransportConnectionState state)
        {
            _mainThreadQueue.Enqueue(() =>
            {
                if (ConnectionState == state) return;
                ConnectionState = state;
                OnConnectionStateChanged?.Invoke(state);
            });
        }

        private void EnqueueError(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _mainThreadQueue.Enqueue(() => OnError?.Invoke(message));
        }

        private static bool HasActiveTimedWindow(GameState state)
        {
            if (state == null) return false;
            return state.SanggaWindow != null ||
                   (state.Phase == GamePhase.SPACE_RESOLUTION && state.ActivePagsubok != null && state.ActivePagsubok.HasTimedOut != true) ||
                   (state.Phase == GamePhase.GATE_DEDUCTION && state.ActiveGateAttempt != null && state.ActiveGateAttempt.HasTimedOut != true && state.ActiveGateAttempt.AwaitingHostConfirmation != true) ||
                   (state.Phase == GamePhase.FINAL_CHALLENGE && state.ActiveHulingHamon != null && state.ActiveHulingHamon.HasTimedOut != true);
        }

        private static bool ShouldBotActNow(GameState state)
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

        private string GenerateRoomCode()
        {
            const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string digits = "23456789";
            return "DIWA" +
                   letters[_rng.Next(letters.Length)] +
                   digits[_rng.Next(digits.Length)];
        }
    }
}
