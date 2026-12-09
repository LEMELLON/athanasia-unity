using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Athanasia.Core.Models;
using Newtonsoft.Json;

namespace Athanasia.Networking
{
    public enum TransportConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting,
        Error
    }

    /// <summary>
    /// Live tabletop chat or challenge-answer message DTO.
    /// Mirrors RuntimeChatMessage in athanasia-demo-app-v2/src/game/p2pTransport.ts.
    /// </summary>
    public class RuntimeChatMessage
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("roomCode")]
        public string RoomCode { get; set; }

        [JsonProperty("senderId")]
        public string SenderId { get; set; }

        [JsonProperty("senderName")]
        public string SenderName { get; set; }

        [JsonProperty("senderColor")]
        public string SenderColor { get; set; }

        [JsonProperty("isGM", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsGM { get; set; }

        [JsonProperty("text")]
        public string Text { get; set; }

        [JsonProperty("kind", NullValueHandling = NullValueHandling.Ignore)]
        public string Kind { get; set; } = "chat";

        [JsonProperty("challengeLabel", NullValueHandling = NullValueHandling.Ignore)]
        public string ChallengeLabel { get; set; }

        [JsonProperty("timestamp")]
        public string Timestamp { get; set; }
    }

    /// <summary>
    /// Unified room transport abstraction for offline local play (Solo vs Bots / Pass-and-Play)
    /// and online multiplayer over WebSockets + REST.
    /// </summary>
    public interface IRoomTransport : IDisposable
    {
        RoomMetadata CurrentRoom { get; }
        string LocalPlayerId { get; }
        TransportConnectionState ConnectionState { get; }
        bool IsHost { get; }

        event Action<RoomMetadata> OnRoomUpdated;
        event Action<RuntimeChatMessage> OnChatMessage;
        event Action<TransportConnectionState> OnConnectionStateChanged;
        event Action<string> OnError;
        event Action<IReadOnlyList<GamePresentationEvent>> OnPresentationEvents;

        Task<RoomMetadata> CreateRoom(
            UserProfile hostUser,
            string roomName,
            MapDefinition map = null,
            string mapSource = "canonical",
            string gmMode = "player",
            HostOptions options = null);

        Task<RoomMetadata> JoinRoom(string roomCode, UserProfile user);
        Task LeaveRoom();

        void DispatchCommand(GameCommand command);
        void SendChat(RuntimeChatMessage message);
        void SendHeartbeat();

        Task<RejoinRequest> RequestRejoin(string roomCode, string rejoinCode, UserProfile user);
        Task VoteRejoin(string requestId, string voterId, bool approve);

        void AddBot();
        void KickPlayer(string playerId);
        void ToggleReady(string playerId);
        void AssignGM(string targetPlayerId);
        void ReorderSeats(IList<string> newOrder);
        void StartMatch();

        void Tick(float deltaTime);
    }
}
