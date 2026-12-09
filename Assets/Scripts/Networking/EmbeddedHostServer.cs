using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Athanasia.Networking
{
    /// <summary>
    /// Zero-setup pure-C# TcpListener HTTP/1.1 + RFC 6455 WebSocket host server.
    /// Implements the exact REST + /ws JSON protocol of athanasia-demo-app-v2/server.ts
    /// so players on LAN, Wi-Fi, or Tailscale can host and join directly from Unity
    /// without installing Node.js or requiring Windows admin URLACL permissions.
    /// </summary>
    public sealed class EmbeddedHostServer : IDisposable
    {
        private const string WsMagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        private const long GracePeriodMs = 60_000;

        private sealed class WsClientConn
        {
            public TcpClient Tcp;
            public NetworkStream Stream;
            public readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1);
            public string RoomCode = string.Empty;
            public string PlayerId;
            public string SessionToken;
            public volatile bool Closed;
        }

        private readonly ConcurrentDictionary<string, JObject> _rooms = new ConcurrentDictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, HashSet<WsClientConn>> _roomSockets = new ConcurrentDictionary<string, HashSet<WsClientConn>>(StringComparer.OrdinalIgnoreCase);
        private readonly object _roomLock = new object();

        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private Task _acceptTask;
        private Task _graceSweepTask;
        private int _uidSeq;
        private bool _disposed;

        public bool IsRunning { get; private set; }
        public int BoundPort { get; private set; }
        public string LoopbackUrl => IsRunning ? $"http://127.0.0.1:{BoundPort}" : "http://127.0.0.1:3000";
        public string LanUrl => IsRunning ? $"http://{GetLocalLanIPv4()}:{BoundPort}" : "http://localhost:3000";

        public bool Start(int preferredPort = 3000)
        {
            if (IsRunning) return true;
            if (preferredPort < 0) preferredPort = 3000;

            if (preferredPort > 0)
            {
                for (int offset = 0; offset <= 10; offset++)
                {
                    int candidatePort = preferredPort + offset;
                    try
                    {
                        var listener = new TcpListener(IPAddress.Any, candidatePort);
                        listener.ExclusiveAddressUse = true;
                        listener.Start();
                        _listener = listener;
                        BoundPort = ((IPEndPoint)listener.LocalEndpoint).Port;
                        IsRunning = true;
                        _cts = new CancellationTokenSource();
                        _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
                        _graceSweepTask = Task.Run(() => GraceSweepLoopAsync(_cts.Token));
                        return true;
                    }
                    catch
                    {
                        // Try next port
                    }
                }
            }

            // Ephemeral port (when preferredPort == 0 or 3000..3010 are busy)
            try
            {
                var listener = new TcpListener(IPAddress.Any, 0);
                listener.ExclusiveAddressUse = true;
                listener.Start();
                _listener = listener;
                BoundPort = ((IPEndPoint)listener.LocalEndpoint).Port;
                IsRunning = true;
                _cts = new CancellationTokenSource();
                _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
                _graceSweepTask = Task.Run(() => GraceSweepLoopAsync(_cts.Token));
                return true;
            }
            catch
            {
                IsRunning = false;
                return false;
            }
        }

        public void Stop()
        {
            if (!IsRunning && _listener == null) return;
            IsRunning = false;

            try { _cts?.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }
            _listener = null;

            lock (_roomLock)
            {
                foreach (var set in _roomSockets.Values)
                {
                    foreach (var c in set)
                    {
                        c.Closed = true;
                        try { c.Tcp?.Close(); } catch { }
                    }
                    set.Clear();
                }
                _roomSockets.Clear();
            }

            _rooms.Clear();
            _cts?.Dispose();
            _cts = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }

        public static string GetLocalLanIPv4()
        {
            try
            {
                string fallback = null;
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }

                    IPInterfaceProperties props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                            ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                        {
                            return ip;
                        }
                        fallback ??= ip;
                    }
                }
                if (!string.IsNullOrEmpty(fallback)) return fallback;
            }
            catch { }

            return "127.0.0.1";
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                try
                {
                    TcpClient client = await _listener.AcceptTcpClientAsync();
                    client.NoDelay = true;
                    _ = Task.Run(() => HandleClientAsync(client, ct), ct);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    if (ct.IsCancellationRequested) break;
                }
            }
        }

        private async Task HandleClientAsync(TcpClient tcp, CancellationToken ct)
        {
            try
            {
                using (tcp)
                using (NetworkStream stream = tcp.GetStream())
                {
                    while (!ct.IsCancellationRequested && tcp.Connected)
                    {
                        HttpRequestData req = await ReadHttpRequestAsync(stream, ct);
                        if (req == null) return;

                        if (req.IsWebSocketUpgrade && string.Equals(req.Path, "/ws", StringComparison.OrdinalIgnoreCase))
                        {
                            await HandleWebSocketSessionAsync(tcp, stream, req, ct);
                            return;
                        }

                        HttpResponseData res;
                        try
                        {
                            res = RouteHttpRequest(req);
                        }
                        catch (Exception ex)
                        {
                            res = JsonError(500, $"Internal server error: {ex.Message}");
                        }
                        await WriteHttpResponseAsync(stream, res, ct);
                        if (!req.KeepAlive) return;
                    }
                }
            }
            catch
            {
                // Normal socket disconnect
            }
        }

        private sealed class HttpRequestData
        {
            public string Method;
            public string Path;
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Body;
            public bool IsWebSocketUpgrade;
            public bool KeepAlive;
        }

        private sealed class HttpResponseData
        {
            public int StatusCode = 200;
            public string StatusText = "OK";
            public string JsonBody = "{}";
        }

        private static async Task<HttpRequestData> ReadHttpRequestAsync(NetworkStream stream, CancellationToken ct)
        {
            var headerBytes = new MemoryStream();
            byte[] one = new byte[1];
            int matchState = 0;

            while (headerBytes.Length < 65536)
            {
                int n = await stream.ReadAsync(one, 0, 1, ct);
                if (n <= 0) return null;
                byte b = one[0];
                headerBytes.WriteByte(b);

                if ((matchState == 0 && b == '\r') || (matchState == 2 && b == '\r')) matchState++;
                else if (matchState == 1 && b == '\n') matchState = 2;
                else if (matchState == 3 && b == '\n') break;
                else matchState = b == '\r' ? 1 : 0;
            }

            string headerText = Encoding.ASCII.GetString(headerBytes.ToArray());
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return null;

            string[] requestLine = lines[0].Split(' ');
            if (requestLine.Length < 2) return null;

            var req = new HttpRequestData
            {
                Method = requestLine[0].Trim().ToUpperInvariant(),
                Path = requestLine[1].Split('?')[0].Trim()
            };

            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = lines[i].Substring(0, colon).Trim();
                string v = lines[i].Substring(colon + 1).Trim();
                req.Headers[k] = v;
            }

            req.Headers.TryGetValue("Connection", out string connHdr);
            req.Headers.TryGetValue("Upgrade", out string upgHdr);
            req.IsWebSocketUpgrade =
                !string.IsNullOrEmpty(upgHdr) &&
                upgHdr.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0;
            req.KeepAlive = string.IsNullOrEmpty(connHdr) ||
                            connHdr.IndexOf("close", StringComparison.OrdinalIgnoreCase) < 0;

            if (req.Headers.TryGetValue("Content-Length", out string lenStr) &&
                int.TryParse(lenStr, out int contentLen) &&
                contentLen > 0)
            {
                if (contentLen > 12 * 1024 * 1024) return null;
                byte[] bodyBytes = new byte[contentLen];
                int read = 0;
                while (read < contentLen)
                {
                    int n = await stream.ReadAsync(bodyBytes, read, contentLen - read, ct);
                    if (n <= 0) return null;
                    read += n;
                }
                req.Body = Encoding.UTF8.GetString(bodyBytes);
            }

            return req;
        }

        private static async Task WriteHttpResponseAsync(NetworkStream stream, HttpResponseData res, CancellationToken ct)
        {
            byte[] payload = Encoding.UTF8.GetBytes(res.JsonBody ?? "{}");
            var sb = new StringBuilder();
            sb.Append($"HTTP/1.1 {res.StatusCode} {res.StatusText}\r\n");
            sb.Append("Content-Type: application/json; charset=utf-8\r\n");
            sb.Append($"Content-Length: {payload.Length}\r\n");
            sb.Append("Access-Control-Allow-Origin: *\r\n");
            sb.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
            sb.Append("Access-Control-Allow-Headers: Content-Type\r\n");
            sb.Append("Connection: keep-alive\r\n\r\n");

            byte[] header = Encoding.ASCII.GetBytes(sb.ToString());
            await stream.WriteAsync(header, 0, header.Length, ct);
            if (payload.Length > 0)
            {
                await stream.WriteAsync(payload, 0, payload.Length, ct);
            }
            await stream.FlushAsync(ct);
        }

        private HttpResponseData RouteHttpRequest(HttpRequestData req)
        {
            if (req.Method == "OPTIONS")
            {
                return new HttpResponseData { StatusCode = 204, StatusText = "No Content", JsonBody = string.Empty };
            }

            string path = req.Path;
            if (req.Method == "GET" && string.Equals(path, "/api/health", StringComparison.OrdinalIgnoreCase))
            {
                return JsonOk(new
                {
                    status = "ok",
                    engine = "unity-embedded",
                    lanUrl = LanUrl,
                    timestamp = DateTime.UtcNow.ToString("o")
                });
            }

            if (req.Method == "GET" && string.Equals(path, "/api/rooms", StringComparison.OrdinalIgnoreCase))
            {
                var list = new List<object>();
                lock (_roomLock)
                {
                    foreach (JObject r in _rooms.Values)
                    {
                        JArray players = r["players"] as JArray;
                        list.Add(new
                        {
                            roomCode = r["roomCode"]?.Value<string>(),
                            name = r["name"]?.Value<string>(),
                            hostPlayerId = r["hostPlayerId"]?.Value<string>(),
                            playerCount = players?.Count ?? 0,
                            status = r["status"]?.Value<string>() ?? "lobby",
                            mapName = r["mapName"]?.Value<string>(),
                            createdAt = r["createdAt"]?.Value<string>()
                        });
                    }
                }
                return JsonOk(list);
            }

            if (req.Method == "POST" && string.Equals(path, "/api/rooms/create", StringComparison.OrdinalIgnoreCase))
            {
                JObject room = ParseBody(req.Body);
                string code = room?["roomCode"]?.Value<string>()?.ToUpperInvariant();
                if (room == null || string.IsNullOrEmpty(code))
                {
                    return JsonError(400, "Missing room data or roomCode");
                }

                lock (_roomLock)
                {
                    room["roomCode"] = code;
                    room["rejoinQueue"] ??= new JArray();
                    room["playerSessions"] ??= new JObject();
                    room["revision"] ??= 1;
                    room["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    _rooms[code] = room;
                }
                return JsonOk(room);
            }

            Match m = Regex.Match(path, @"^/api/rooms/([^/]+)(?:/([^/]+))?$", RegexOptions.IgnoreCase);
            if (!m.Success)
            {
                return JsonError(404, "Endpoint not found");
            }

            string roomCode = Uri.UnescapeDataString(m.Groups[1].Value).ToUpperInvariant();
            string action = m.Groups[2].Success ? m.Groups[2].Value.ToLowerInvariant() : string.Empty;

            if (req.Method == "GET" && (string.IsNullOrEmpty(action) || action == "state"))
            {
                lock (_roomLock)
                {
                    if (!_rooms.TryGetValue(roomCode, out JObject room))
                    {
                        return JsonError(404, "Room not found");
                    }
                    return JsonOk(room);
                }
            }

            if (req.Method == "POST")
            {
                JObject body = ParseBody(req.Body) ?? new JObject();
                switch (action)
                {
                    case "join": return HandleJoinHttp(roomCode, body);
                    case "heartbeat": return HandleHeartbeatHttp(roomCode, body);
                    case "rejoin-request": return HandleRejoinRequestHttp(roomCode, body);
                    case "rejoin-cancel": return HandleRejoinCancelHttp(roomCode, body);
                    case "rejoin-vote": return HandleRejoinVoteHttp(roomCode, body);
                    case "exit": return HandleExitHttp(roomCode, body);
                    case "command": return HandleCommandHttp(roomCode, body);
                }
            }

            return JsonError(404, "Route not found");
        }

        private HttpResponseData HandleJoinHttp(string code, JObject body)
        {
            JObject user = body["user"] as JObject;
            string userId = user?["id"]?.Value<string>();
            if (user == null || string.IsNullOrEmpty(userId))
            {
                return JsonError(400, "Missing user profile");
            }

            string reqPlayerId = body["playerId"]?.Value<string>();
            JObject snapshotToBroadcast = null;

            lock (_roomLock)
            {
                if (!_rooms.TryGetValue(code, out JObject room))
                {
                    return JsonError(404, "Room not found");
                }

                string status = room["status"]?.Value<string>() ?? "lobby";
                JObject playersMap = (room["gameState"] as JObject)?["players"] as JObject;
                if (status == "playing" && playersMap != null)
                {
                    JObject candidate = null;
                    if (!string.IsNullOrEmpty(reqPlayerId))
                    {
                        candidate = playersMap[reqPlayerId] as JObject;
                    }
                    if (candidate == null)
                    {
                        foreach (JProperty prop in playersMap.Properties())
                        {
                            if (prop.Value is JObject p &&
                                (string.Equals(p["id"]?.Value<string>(), userId, StringComparison.Ordinal) ||
                                 string.Equals(p["controlledByUserId"]?.Value<string>(), userId, StringComparison.Ordinal)))
                            {
                                candidate = p;
                                break;
                            }
                        }
                    }

                    if (candidate != null)
                    {
                        string connStatus = candidate["connectionStatus"]?.Value<string>();
                        long discAt = candidate["disconnectedAt"]?.Value<long>() ?? 0;
                        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        bool withinGrace = connStatus == "connected" ||
                                           string.IsNullOrEmpty(connStatus) ||
                                           (connStatus == "grace_period" && (discAt == 0 || now - discAt <= GracePeriodMs));
                        if (withinGrace && connStatus != "left")
                        {
                            candidate["connectionStatus"] = "connected";
                            candidate.Remove("disconnectedAt");
                            snapshotToBroadcast = (JObject)room.DeepClone();
                            goto DoneJoin;
                        }
                    }

                    return new HttpResponseData
                    {
                        StatusCode = 409,
                        StatusText = "Conflict",
                        JsonBody = JsonConvert.SerializeObject(new
                        {
                            error = "Match already in progress. Use your Player Rejoin Code to queue and vote.",
                            inProgress = true
                        })
                    };
                }

                if (!(room["players"] is JArray playersArr))
                {
                    playersArr = new JArray();
                    room["players"] = playersArr;
                }

                JObject existing = playersArr.OfType<JObject>()
                    .FirstOrDefault(p => string.Equals(p["id"]?.Value<string>(), userId, StringComparison.Ordinal));
                if (existing != null)
                {
                    existing["name"] = user["name"];
                    existing["avatar"] = user["avatar"];
                    existing["customAvatarUrl"] = user["customAvatarUrl"];
                    existing["connectionStatus"] = "connected";
                }
                else
                {
                    if (playersArr.Count >= 7)
                    {
                        return JsonError(400, "Room is full (maximum 7 players).");
                    }

                    string[] colors = { "#10b981", "#ef4444", "#3b82f6", "#a855f7", "#f59e0b", "#ec4899", "#06b6d4" };
                    playersArr.Add(new JObject
                    {
                        ["id"] = userId,
                        ["name"] = user["name"],
                        ["avatar"] = user["avatar"],
                        ["customAvatarUrl"] = user["customAvatarUrl"],
                        ["color"] = colors[playersArr.Count % colors.Length],
                        ["isHost"] = false,
                        ["isGM"] = false,
                        ["isReady"] = false,
                        ["connectionStatus"] = "connected"
                    });
                }

                room["revision"] = (room["revision"]?.Value<int>() ?? 0) + 1;
                room["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                snapshotToBroadcast = (JObject)room.DeepClone();
            }

            DoneJoin:
            if (snapshotToBroadcast != null)
            {
                _ = BroadcastRoomAsync(code, snapshotToBroadcast);
            }
            return JsonOk(snapshotToBroadcast);
        }

        private HttpResponseData HandleHeartbeatHttp(string code, JObject body)
        {
            string pid = body["playerId"]?.Value<string>();
            string tok = body["sessionToken"]?.Value<string>();
            JObject snapshot = null;
            bool changed = false;

            lock (_roomLock)
            {
                if (!_rooms.TryGetValue(code, out JObject room))
                {
                    return JsonError(404, "Room not found");
                }

                JObject gp = !string.IsNullOrEmpty(pid) ? ((room["gameState"] as JObject)?["players"] as JObject)?[pid] as JObject : null;
                if (gp != null)
                {
                    string status = gp["connectionStatus"]?.Value<string>();
                    long discAt = gp["disconnectedAt"]?.Value<long>() ?? 0;
                    long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    bool withinGrace = status != "disconnected" && status != "left" &&
                                       (discAt == 0 || now - discAt <= GracePeriodMs);
                    if (withinGrace)
                    {
                        changed = status != "connected";
                        gp["connectionStatus"] = "connected";
                        gp.Remove("disconnectedAt");
                        if (!(room["playerSessions"] is JObject sessions))
                        {
                            sessions = new JObject();
                            room["playerSessions"] = sessions;
                        }
                        sessions[pid] = new JObject
                        {
                            ["playerId"] = pid,
                            ["sessionToken"] = string.IsNullOrEmpty(tok) ? $"tok_{pid}" : tok,
                            ["lastHeartbeat"] = now,
                            ["connectionStatus"] = "connected"
                        };
                        snapshot = (JObject)room.DeepClone();
                    }
                    else
                    {
                        return new HttpResponseData
                        {
                            StatusCode = 403,
                            StatusText = "Forbidden",
                            JsonBody = JsonConvert.SerializeObject(new
                            {
                                restored = false,
                                reason = "Grace window expired — please rejoin using your Rejoin Code."
                            })
                        };
                    }
                }
                else
                {
                    snapshot = (JObject)room.DeepClone();
                }
            }

            if (changed && snapshot != null)
            {
                _ = BroadcastRoomAsync(code, snapshot);
            }
            return JsonOk(new { restored = true, room = snapshot });
        }

        private HttpResponseData HandleRejoinRequestHttp(string code, JObject body)
        {
            string rejoinCode = body["rejoinCode"]?.Value<string>()?.Trim().ToUpperInvariant();
            JObject user = body["user"] as JObject;
            string userId = user?["id"]?.Value<string>();
            if (string.IsNullOrEmpty(rejoinCode) || string.IsNullOrEmpty(userId))
            {
                return JsonError(400, "Room code and Player Rejoin Code are required.");
            }

            JObject reqObj;
            JObject snapshot;
            lock (_roomLock)
            {
                if (!_rooms.TryGetValue(code, out JObject room)) return JsonError(404, "Room not found");
                JObject playersMap = (room["gameState"] as JObject)?["players"] as JObject;
                if (room["status"]?.Value<string>() != "playing" || playersMap == null)
                {
                    return JsonError(400, "No active match in this room.");
                }

                JObject target = null;
                foreach (JProperty prop in playersMap.Properties())
                {
                    if (prop.Value is JObject p &&
                        string.Equals(p["rejoinCode"]?.Value<string>(), rejoinCode, StringComparison.OrdinalIgnoreCase))
                    {
                        target = p;
                        break;
                    }
                }

                if (target == null) return JsonError(404, $"No player found with Rejoin ID '{rejoinCode}'.");

                if (!(room["rejoinQueue"] is JArray queue))
                {
                    queue = new JArray();
                    room["rejoinQueue"] = queue;
                }

                string targetId = target["id"]?.Value<string>();
                List<string> eligible = GetEligibleHumanVoters(room, targetId);
                int required = eligible.Count == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(eligible.Count * 0.4));

                reqObj = queue.OfType<JObject>().FirstOrDefault(r =>
                    r["status"]?.Value<string>() == "pending" &&
                    (r["requesterUser"]?["id"]?.Value<string>() == userId ||
                     string.Equals(r["rejoinCode"]?.Value<string>(), rejoinCode, StringComparison.OrdinalIgnoreCase)));

                if (reqObj == null)
                {
                    reqObj = new JObject
                    {
                        ["requestId"] = NextUid("rejoin"),
                        ["requesterUser"] = user,
                        ["rejoinCode"] = target["rejoinCode"],
                        ["targetPlayerId"] = targetId,
                        ["targetPlayerName"] = target["name"],
                        ["approvals"] = new JArray(),
                        ["rejections"] = new JArray(),
                        ["requiredApprovals"] = required,
                        ["status"] = "pending",
                        ["createdAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    };
                    queue.Add(reqObj);
                }
                else
                {
                    reqObj["requesterUser"] = user;
                    reqObj["requiredApprovals"] = required;
                }

                if (required == 0)
                {
                    reqObj["status"] = "approved";
                    ApplyApprovedRejoin(room, reqObj);
                }

                room["revision"] = (room["revision"]?.Value<int>() ?? 0) + 1;
                room["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                snapshot = (JObject)room.DeepClone();
            }

            _ = BroadcastRoomAsync(code, snapshot);
            return JsonOk(new { success = true, request = reqObj, room = snapshot });
        }

        private HttpResponseData HandleRejoinCancelHttp(string code, JObject body)
        {
            string reqId = body["requestId"]?.Value<string>();
            JObject snapshot;
            lock (_roomLock)
            {
                if (!_rooms.TryGetValue(code, out JObject room)) return JsonError(404, "Room not found");
                JArray queue = room["rejoinQueue"] as JArray ?? new JArray();
                room["rejoinQueue"] = new JArray(queue.OfType<JObject>().Where(r => r["requestId"]?.Value<string>() != reqId));
                snapshot = (JObject)room.DeepClone();
            }
            _ = BroadcastRoomAsync(code, snapshot);
            return JsonOk(new { success = true, room = snapshot });
        }

        private HttpResponseData HandleRejoinVoteHttp(string code, JObject body)
        {
            string reqId = body["requestId"]?.Value<string>();
            string voterId = body["voterId"]?.Value<string>();
            bool approve = body["approve"]?.Value<bool>() ?? false;
            if (string.IsNullOrEmpty(reqId) || string.IsNullOrEmpty(voterId))
            {
                return JsonError(400, "Missing requestId or voterId");
            }

            JObject reqObj;
            JObject snapshot;
            lock (_roomLock)
            {
                if (!_rooms.TryGetValue(code, out JObject room)) return JsonError(404, "Room not found");
                JArray queue = room["rejoinQueue"] as JArray ?? new JArray();
                reqObj = queue.OfType<JObject>().FirstOrDefault(r => r["requestId"]?.Value<string>() == reqId);
                if (reqObj == null || reqObj["status"]?.Value<string>() != "pending")
                {
                    return JsonOk(new { success = true, room });
                }

                var approvals = new JArray((reqObj["approvals"] as JArray ?? new JArray()).Where(v => v.Value<string>() != voterId));
                var rejections = new JArray((reqObj["rejections"] as JArray ?? new JArray()).Where(v => v.Value<string>() != voterId));
                if (approve) approvals.Add(voterId);
                else rejections.Add(voterId);
                reqObj["approvals"] = approvals;
                reqObj["rejections"] = rejections;

                List<string> eligible = GetEligibleHumanVoters(room, reqObj["targetPlayerId"]?.Value<string>());
                int required = eligible.Count == 0 ? 1 : Math.Max(1, (int)Math.Ceiling(eligible.Count * 0.4));
                reqObj["requiredApprovals"] = required;

                if (approvals.Count >= required)
                {
                    reqObj["status"] = "approved";
                    ApplyApprovedRejoin(room, reqObj);
                }
                else if (eligible.Count > 0 && eligible.Count - rejections.Count < required)
                {
                    reqObj["status"] = "rejected";
                }

                room["revision"] = (room["revision"]?.Value<int>() ?? 0) + 1;
                room["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                snapshot = (JObject)room.DeepClone();
            }

            _ = BroadcastRoomAsync(code, snapshot);
            return JsonOk(new { success = true, request = reqObj, room = snapshot });
        }

        private HttpResponseData HandleExitHttp(string code, JObject body)
        {
            string pid = body["playerId"]?.Value<string>();
            JObject snapshot;
            lock (_roomLock)
            {
                if (!_rooms.TryGetValue(code, out JObject room)) return JsonError(404, "Room not found");
                if (!string.IsNullOrEmpty(pid))
                {
                    if (room["status"]?.Value<string>() == "lobby")
                    {
                        JArray players = room["players"] as JArray ?? new JArray();
                        room["players"] = new JArray(players.OfType<JObject>().Where(p => p["id"]?.Value<string>() != pid));
                    }
                    else if (((room["gameState"] as JObject)?["players"] as JObject)?[pid] is JObject gp)
                    {
                        gp["connectionStatus"] = "left";
                        gp["disconnectedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    }

                    (room["playerSessions"] as JObject)?.Remove(pid);
                }

                room["revision"] = (room["revision"]?.Value<int>() ?? 0) + 1;
                room["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                snapshot = (JObject)room.DeepClone();
            }
            _ = BroadcastRoomAsync(code, snapshot);
            return JsonOk(new { success = true, room = snapshot });
        }

        private HttpResponseData HandleCommandHttp(string code, JObject body)
        {
            JObject updatedRoom = body["room"] as JObject;
            JObject gameState = body["gameState"] as JObject;
            JObject snapshot;

            lock (_roomLock)
            {
                if (!_rooms.TryGetValue(code, out JObject existing))
                {
                    if (updatedRoom != null)
                    {
                        updatedRoom["roomCode"] = code;
                        _rooms[code] = updatedRoom;
                        snapshot = (JObject)updatedRoom.DeepClone();
                        goto Broadcast;
                    }
                    return JsonError(404, "Room not found");
                }

                int currentRev = existing["revision"]?.Value<int>() ?? 0;
                if (updatedRoom != null)
                {
                    updatedRoom["rejoinQueue"] ??= existing["rejoinQueue"] ?? new JArray();
                    updatedRoom["playerSessions"] ??= existing["playerSessions"] ?? new JObject();
                    updatedRoom["revision"] = Math.Max(currentRev + 1, updatedRoom["revision"]?.Value<int>() ?? 0);
                    updatedRoom["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    _rooms[code] = updatedRoom;
                    snapshot = (JObject)updatedRoom.DeepClone();
                }
                else if (gameState != null)
                {
                    existing["gameState"] = gameState;
                    string gStatus = gameState["status"]?.Value<string>();
                    if (gStatus == "ended") existing["status"] = "ended";
                    else if (gStatus == "playing") existing["status"] = "playing";
                    existing["revision"] = currentRev + 1;
                    existing["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    snapshot = (JObject)existing.DeepClone();
                }
                else
                {
                    snapshot = (JObject)existing.DeepClone();
                }
            }

            Broadcast:
            _ = BroadcastRoomAsync(code, snapshot);
            return JsonOk(snapshot);
        }

        private async Task HandleWebSocketSessionAsync(TcpClient tcp, NetworkStream stream, HttpRequestData req, CancellationToken ct)
        {
            if (!req.Headers.TryGetValue("Sec-WebSocket-Key", out string wsKey) || string.IsNullOrWhiteSpace(wsKey))
            {
                return;
            }

            string acceptKey;
            using (var sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(wsKey.Trim() + WsMagicGuid));
                acceptKey = Convert.ToBase64String(hash);
            }

            string handshake =
                "HTTP/1.1 101 Switching Protocols\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                $"Sec-WebSocket-Accept: {acceptKey}\r\n\r\n";
            byte[] hsBytes = Encoding.ASCII.GetBytes(handshake);
            await stream.WriteAsync(hsBytes, 0, hsBytes.Length, ct);
            await stream.FlushAsync(ct);

            var conn = new WsClientConn { Tcp = tcp, Stream = stream };
            try
            {
                while (!ct.IsCancellationRequested && !conn.Closed && tcp.Connected)
                {
                    (int opcode, string text) = await ReadWebSocketFrameAsync(stream, ct);
                    if (opcode == -1 || opcode == 0x8)
                    {
                        break;
                    }
                    if (opcode == 0x9)
                    {
                        await SendWebSocketFrameAsync(conn, 0xA, Array.Empty<byte>(), ct);
                        continue;
                    }
                    if (opcode == 0x1 && !string.IsNullOrWhiteSpace(text))
                    {
                        await HandleWsMessageAsync(conn, text);
                    }
                }
            }
            catch
            {
                // Normal close
            }
            finally
            {
                HandleWsClose(conn);
            }
        }

        private async Task HandleWsMessageAsync(WsClientConn conn, string rawJson)
        {
            JObject msg;
            try
            {
                msg = JObject.Parse(rawJson);
            }
            catch
            {
                return;
            }

            string type = msg["type"]?.Value<string>();
            if (string.IsNullOrEmpty(type)) return;

            if (type == "SUBSCRIBE_ROOM" && !string.IsNullOrEmpty(msg["roomCode"]?.Value<string>()))
            {
                string code = msg["roomCode"].Value<string>().ToUpperInvariant();
                JObject snapshotToBroadcast = null;
                JObject snapshotToSender = null;

                lock (_roomLock)
                {
                    if (!string.IsNullOrEmpty(conn.RoomCode) && _roomSockets.TryGetValue(conn.RoomCode, out var oldSet))
                    {
                        oldSet.Remove(conn);
                    }

                    conn.RoomCode = code;
                    conn.PlayerId = msg["playerId"]?.Value<string>();
                    conn.SessionToken = msg["sessionToken"]?.Value<string>();

                    HashSet<WsClientConn> set = _roomSockets.GetOrAdd(code, _ => new HashSet<WsClientConn>());
                    set.Add(conn);

                    if (_rooms.TryGetValue(code, out JObject room))
                    {
                        if (!string.IsNullOrEmpty(conn.PlayerId) &&
                            ((room["gameState"] as JObject)?["players"] as JObject)?[conn.PlayerId] is JObject gp)
                        {
                            string cs = gp["connectionStatus"]?.Value<string>();
                            long discAt = gp["disconnectedAt"]?.Value<long>() ?? 0;
                            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            bool withinGrace = cs == "grace_period" && (discAt == 0 || now - discAt <= GracePeriodMs);
                            if (withinGrace || cs == "connected" || string.IsNullOrEmpty(cs))
                            {
                                gp["connectionStatus"] = "connected";
                                gp.Remove("disconnectedAt");
                                if (!(room["playerSessions"] is JObject sessions))
                                {
                                    sessions = new JObject();
                                    room["playerSessions"] = sessions;
                                }
                                sessions[conn.PlayerId] = new JObject
                                {
                                    ["playerId"] = conn.PlayerId,
                                    ["sessionToken"] = string.IsNullOrEmpty(conn.SessionToken) ? $"tok_{conn.PlayerId}" : conn.SessionToken,
                                    ["lastHeartbeat"] = now,
                                    ["connectionStatus"] = "connected"
                                };
                                snapshotToBroadcast = (JObject)room.DeepClone();
                            }
                        }
                        snapshotToSender = (JObject)room.DeepClone();
                    }
                }

                if (snapshotToBroadcast != null)
                {
                    await BroadcastRoomAsync(code, snapshotToBroadcast);
                }
                else if (snapshotToSender != null)
                {
                    string payload = JsonConvert.SerializeObject(new { type = "ROOM_UPDATED", roomCode = code, room = snapshotToSender });
                    await SendWebSocketTextAsync(conn, payload);
                }
            }
            else if (type == "HEARTBEAT" && !string.IsNullOrEmpty(msg["roomCode"]?.Value<string>()) && !string.IsNullOrEmpty(msg["playerId"]?.Value<string>()))
            {
                string code = msg["roomCode"].Value<string>().ToUpperInvariant();
                string pid = msg["playerId"].Value<string>();
                JObject snapshot = null;

                lock (_roomLock)
                {
                    if (!_rooms.TryGetValue(code, out JObject room)) return;
                    if (!(room["playerSessions"] is JObject sessions))
                    {
                        sessions = new JObject();
                        room["playerSessions"] = sessions;
                    }
                    sessions[pid] = new JObject
                    {
                        ["playerId"] = pid,
                        ["sessionToken"] = msg["sessionToken"]?.Value<string>() ?? $"tok_{pid}",
                        ["lastHeartbeat"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        ["connectionStatus"] = "connected"
                    };
                    if (((room["gameState"] as JObject)?["players"] as JObject)?[pid] is JObject gp && gp["connectionStatus"]?.Value<string>() == "grace_period")
                    {
                        gp["connectionStatus"] = "connected";
                        gp.Remove("disconnectedAt");
                        snapshot = (JObject)room.DeepClone();
                    }
                }

                if (snapshot != null)
                {
                    await BroadcastRoomAsync(code, snapshot);
                }
            }
            else if (type == "CHAT_MESSAGE" && msg["message"] != null)
            {
                string code = (msg["roomCode"]?.Value<string>() ?? conn.RoomCode ?? string.Empty).ToUpperInvariant();
                if (string.IsNullOrEmpty(code)) return;
                string chatPayload = JsonConvert.SerializeObject(new
                {
                    type = "CHAT_MESSAGE",
                    roomCode = code,
                    message = msg["message"]
                });
                await BroadcastRawToRoomAsync(code, chatPayload, exclude: null);
            }
            else if (type == "COMMAND_REQUEST" || type == "STATE_SYNC")
            {
                string code = (msg["roomCode"]?.Value<string>() ?? conn.RoomCode ?? string.Empty).ToUpperInvariant();
                if (string.IsNullOrEmpty(code)) return;

                JObject msgRoom = msg["room"] as JObject;
                JObject msgState = msg["gameState"] as JObject;
                JArray msgEvents = msg["events"] as JArray;

                // Lightweight non-host command relay (no room/gameState payload attached)
                if (type == "COMMAND_REQUEST" && msg["command"] != null && msgRoom == null && msgState == null)
                {
                    string relayPayload = JsonConvert.SerializeObject(new
                    {
                        type = "COMMAND_REQUEST",
                        roomCode = code,
                        command = msg["command"],
                        playerId = msg["playerId"]?.Value<string>() ?? conn.PlayerId
                    });
                    await BroadcastRawToRoomAsync(code, relayPayload, exclude: conn);
                    return;
                }

                JObject snapshotToBroadcast = null;
                string rejectPayload = null;

                lock (_roomLock)
                {
                    if (!_rooms.TryGetValue(code, out JObject existing))
                    {
                        if (msgRoom != null)
                        {
                            msgRoom["roomCode"] = code;
                            msgRoom["revision"] ??= 1;
                            msgRoom["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            msgRoom["rejoinQueue"] ??= new JArray();
                            msgRoom["playerSessions"] ??= new JObject();
                            _rooms[code] = msgRoom;
                            snapshotToBroadcast = (JObject)msgRoom.DeepClone();
                        }
                        else
                        {
                            rejectPayload = JsonConvert.SerializeObject(new { type = "SYNC_REJECTED", roomCode = code, reason = "Room not found" });
                        }
                    }
                    else
                    {
                        int currentRev = existing["revision"]?.Value<int>() ?? 0;
                        int? incomingRev = msg["revision"]?.Type == JTokenType.Integer
                            ? msg["revision"].Value<int>()
                            : msgRoom?["revision"]?.Type == JTokenType.Integer
                                ? msgRoom["revision"].Value<int>()
                                : (int?)null;
                        int? baseRev = msg["baseRevision"]?.Type == JTokenType.Integer
                            ? msg["baseRevision"].Value<int>()
                            : (int?)null;

                        if ((baseRev.HasValue && baseRev.Value < currentRev) ||
                            (incomingRev.HasValue && incomingRev.Value <= currentRev))
                        {
                            rejectPayload = JsonConvert.SerializeObject(new
                            {
                                type = "SYNC_REJECTED",
                                roomCode = code,
                                reason = "Stale revision",
                                revision = currentRev,
                                room = existing
                            });
                        }
                        else
                        {
                            int nextRev = incomingRev.HasValue ? Math.Max(currentRev + 1, incomingRev.Value) : currentRev + 1;
                            if (msgRoom != null)
                            {
                                msgRoom["roomCode"] = code;
                                msgRoom["revision"] = nextRev;
                                msgRoom["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                                msgRoom["rejoinQueue"] ??= existing["rejoinQueue"] ?? new JArray();
                                msgRoom["playerSessions"] ??= existing["playerSessions"] ?? new JObject();
                                _rooms[code] = msgRoom;
                                snapshotToBroadcast = (JObject)msgRoom.DeepClone();
                            }
                            else if (msgState != null)
                            {
                                existing["gameState"] = msgState;
                                string gStatus = msgState["status"]?.Value<string>();
                                if (gStatus == "ended") existing["status"] = "ended";
                                else if (gStatus == "playing") existing["status"] = "playing";
                                existing["revision"] = nextRev;
                                existing["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                                snapshotToBroadcast = (JObject)existing.DeepClone();
                            }
                        }
                    }
                }

                if (rejectPayload != null)
                {
                    await SendWebSocketTextAsync(conn, rejectPayload);
                }
                else if (snapshotToBroadcast != null)
                {
                    await BroadcastRoomAsync(code, snapshotToBroadcast, msgEvents);
                }
            }
        }

        private void HandleWsClose(WsClientConn conn)
        {
            conn.Closed = true;
            string code = conn.RoomCode;
            string pid = conn.PlayerId;
            if (string.IsNullOrEmpty(code)) return;

            JObject snapshot = null;
            lock (_roomLock)
            {
                if (_roomSockets.TryGetValue(code, out HashSet<WsClientConn> set))
                {
                    set.Remove(conn);
                    if (!string.IsNullOrEmpty(pid) &&
                        !set.Any(c => c.PlayerId == pid) &&
                        _rooms.TryGetValue(code, out JObject room) &&
                        room["status"]?.Value<string>() == "playing" &&
                        ((room["gameState"] as JObject)?["players"] as JObject)?[pid] is JObject gp &&
                        gp["isBot"]?.Value<bool>() != true)
                    {
                        string cs = gp["connectionStatus"]?.Value<string>();
                        if (cs != "left" && cs != "disconnected")
                        {
                            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            gp["connectionStatus"] = "grace_period";
                            gp["disconnectedAt"] = now;
                            snapshot = (JObject)room.DeepClone();
                        }
                    }
                }
            }

            if (snapshot != null)
            {
                _ = BroadcastRoomAsync(code, snapshot);
            }
        }

        private async Task GraceSweepLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(5000, ct);
                }
                catch
                {
                    break;
                }

                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var toBroadcast = new List<(string code, JObject snapshot)>();

                lock (_roomLock)
                {
                    foreach (var kvp in _rooms)
                    {
                        JObject room = kvp.Value;
                        if (room["status"]?.Value<string>() != "playing") continue;
                        if (!((room["gameState"] as JObject)?["players"] is JObject players)) continue;

                        bool mutated = false;
                        foreach (JProperty prop in players.Properties())
                        {
                            if (!(prop.Value is JObject p)) continue;
                            if (p["isBot"]?.Value<bool>() == true) continue;
                            if (p["connectionStatus"]?.Value<string>() == "grace_period")
                            {
                                long discAt = p["disconnectedAt"]?.Value<long>() ?? 0;
                                if (discAt > 0 && now - discAt >= GracePeriodMs)
                                {
                                    p["connectionStatus"] = "disconnected";
                                    mutated = true;
                                }
                            }
                        }

                        if (mutated)
                        {
                            toBroadcast.Add((kvp.Key, (JObject)room.DeepClone()));
                        }
                    }
                }

                foreach (var item in toBroadcast)
                {
                    await BroadcastRoomAsync(item.code, item.snapshot);
                }
            }
        }

        private Task BroadcastRoomAsync(string roomCode, JObject roomSnapshot, JArray events = null)
        {
            var obj = new JObject
            {
                ["type"] = "ROOM_UPDATED",
                ["roomCode"] = roomCode.ToUpperInvariant(),
                ["room"] = roomSnapshot
            };
            if (events != null && events.Count > 0)
            {
                obj["events"] = events;
            }
            return BroadcastRawToRoomAsync(roomCode, obj.ToString(Formatting.None), exclude: null);
        }

        private async Task BroadcastRawToRoomAsync(string roomCode, string jsonPayload, WsClientConn exclude)
        {
            List<WsClientConn> targets;
            lock (_roomLock)
            {
                if (!_roomSockets.TryGetValue(roomCode.ToUpperInvariant(), out var set) || set.Count == 0)
                {
                    return;
                }
                targets = set.Where(c => !c.Closed && c != exclude).ToList();
            }

            foreach (WsClientConn c in targets)
            {
                await SendWebSocketTextAsync(c, jsonPayload);
            }
        }

        private static async Task SendWebSocketTextAsync(WsClientConn conn, string text)
        {
            if (conn.Closed || conn.Stream == null) return;
            byte[] payload = Encoding.UTF8.GetBytes(text);
            await SendWebSocketFrameAsync(conn, 0x1, payload, CancellationToken.None);
        }

        private static async Task SendWebSocketFrameAsync(WsClientConn conn, byte opcode, byte[] payload, CancellationToken ct)
        {
            if (conn.Closed) return;
            await conn.SendLock.WaitAsync(ct);
            try
            {
                if (conn.Closed || conn.Stream == null) return;
                using var ms = new MemoryStream();
                ms.WriteByte((byte)(0x80 | (opcode & 0x0F)));

                if (payload.Length <= 125)
                {
                    ms.WriteByte((byte)payload.Length);
                }
                else if (payload.Length <= 65535)
                {
                    ms.WriteByte(126);
                    ms.WriteByte((byte)((payload.Length >> 8) & 0xFF));
                    ms.WriteByte((byte)(payload.Length & 0xFF));
                }
                else
                {
                    ms.WriteByte(127);
                    ulong len = (ulong)payload.Length;
                    for (int i = 7; i >= 0; i--)
                    {
                        ms.WriteByte((byte)((len >> (i * 8)) & 0xFF));
                    }
                }

                if (payload.Length > 0)
                {
                    ms.Write(payload, 0, payload.Length);
                }

                byte[] frame = ms.ToArray();
                await conn.Stream.WriteAsync(frame, 0, frame.Length, ct);
                await conn.Stream.FlushAsync(ct);
            }
            catch
            {
                conn.Closed = true;
            }
            finally
            {
                conn.SendLock.Release();
            }
        }

        private static async Task<(int opcode, string text)> ReadWebSocketFrameAsync(NetworkStream stream, CancellationToken ct)
        {
            var assembled = new MemoryStream();
            int firstOpcode = -1;

            while (true)
            {
                byte[] header = await ReadExactAsync(stream, 2, ct);
                if (header == null) return (-1, null);

                bool fin = (header[0] & 0x80) != 0;
                int opcode = header[0] & 0x0F;
                bool masked = (header[1] & 0x80) != 0;
                ulong payloadLen = (ulong)(header[1] & 0x7F);

                if (payloadLen == 126)
                {
                    byte[] ext = await ReadExactAsync(stream, 2, ct);
                    if (ext == null) return (-1, null);
                    payloadLen = (ulong)((ext[0] << 8) | ext[1]);
                }
                else if (payloadLen == 127)
                {
                    byte[] ext = await ReadExactAsync(stream, 8, ct);
                    if (ext == null) return (-1, null);
                    payloadLen = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        payloadLen = (payloadLen << 8) | ext[i];
                    }
                }

                if (payloadLen > 16 * 1024 * 1024) return (-1, null);

                byte[] maskKey = masked ? await ReadExactAsync(stream, 4, ct) : null;
                if (masked && maskKey == null) return (-1, null);

                byte[] payload = payloadLen > 0 ? await ReadExactAsync(stream, (int)payloadLen, ct) : Array.Empty<byte>();
                if (payload == null) return (-1, null);

                if (masked)
                {
                    for (int i = 0; i < payload.Length; i++)
                    {
                        payload[i] ^= maskKey[i % 4];
                    }
                }

                if (opcode != 0x0) firstOpcode = opcode;
                if (payload.Length > 0) assembled.Write(payload, 0, payload.Length);
                if (fin) break;
            }

            string text = firstOpcode == 0x1 ? Encoding.UTF8.GetString(assembled.ToArray()) : null;
            return (firstOpcode, text);
        }

        private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken ct)
        {
            byte[] buf = new byte[count];
            int read = 0;
            while (read < count)
            {
                int n = await stream.ReadAsync(buf, read, count - read, ct);
                if (n <= 0) return null;
                read += n;
            }
            return buf;
        }

        private static List<string> GetEligibleHumanVoters(JObject room, string excludePlayerId)
        {
            var ids = new List<string>();
            if ((room["gameState"] as JObject)?["players"] is JObject players)
            {
                foreach (JProperty prop in players.Properties())
                {
                    if (!(prop.Value is JObject p)) continue;
                    string pid = p["id"]?.Value<string>();
                    string cs = p["connectionStatus"]?.Value<string>();
                    if (!string.IsNullOrEmpty(pid) &&
                        pid != excludePlayerId &&
                        p["isBot"]?.Value<bool>() != true &&
                        cs != "disconnected" &&
                        cs != "left")
                    {
                        ids.Add(pid);
                    }
                }
            }
            return ids;
        }

        private void ApplyApprovedRejoin(JObject room, JObject reqObj)
        {
            string targetId = reqObj["targetPlayerId"]?.Value<string>();
            if (string.IsNullOrEmpty(targetId)) return;
            if (!(((room["gameState"] as JObject)?["players"] as JObject)?[targetId] is JObject target)) return;

            JObject reqUser = reqObj["requesterUser"] as JObject;
            string reqName = reqUser?["name"]?.Value<string>()?.Trim();
            string displayName = !string.IsNullOrEmpty(reqName) ? reqName : target["name"]?.Value<string>();

            target["name"] = displayName;
            if (!string.IsNullOrEmpty(reqUser?["avatar"]?.Value<string>()))
            {
                target["avatar"] = reqUser["avatar"];
            }
            target["isBot"] = false;
            target["connectionStatus"] = "connected";
            target.Remove("disconnectedAt");
            target["controlledByUserId"] = reqUser?["id"] ?? target["id"];

            if (room["players"] is JArray lobbyPlayers)
            {
                JObject lp = lobbyPlayers.OfType<JObject>().FirstOrDefault(p => p["id"]?.Value<string>() == targetId);
                if (lp != null)
                {
                    lp["name"] = displayName;
                    lp["isBot"] = false;
                    lp["connectionStatus"] = "connected";
                    lp.Remove("disconnectedAt");
                }
            }
        }

        private string NextUid(string prefix)
        {
            int seq = Interlocked.Increment(ref _uidSeq) % 1000000;
            return $"{prefix}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{seq}";
        }

        private static JObject ParseBody(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            try { return JObject.Parse(body); }
            catch { return null; }
        }

        private static HttpResponseData JsonOk(object obj) => new HttpResponseData
        {
            StatusCode = 200,
            StatusText = "OK",
            JsonBody = JsonConvert.SerializeObject(obj)
        };

        private static HttpResponseData JsonError(int code, string error) => new HttpResponseData
        {
            StatusCode = code,
            StatusText = code == 404 ? "Not Found" : "Bad Request",
            JsonBody = JsonConvert.SerializeObject(new { error })
        };
    }
}
