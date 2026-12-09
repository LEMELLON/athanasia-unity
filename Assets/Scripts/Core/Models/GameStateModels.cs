using System.Collections.Generic;
using Newtonsoft.Json;

namespace Athanasia.Core.Models
{
    public class BoardSpace
    {
        [JsonProperty("index")]
        public int Index { get; set; }

        [JsonProperty("tileId", NullValueHandling = NullValueHandling.Ignore)]
        public string TileId { get; set; }

        [JsonProperty("gateId", NullValueHandling = NullValueHandling.Ignore)]
        public string GateId { get; set; }

        [JsonProperty("kind")]
        public SpaceKind Kind { get; set; }

        [JsonProperty("gateOrder", NullValueHandling = NullValueHandling.Ignore)]
        public int? GateOrder { get; set; }

        [JsonProperty("realmIndex")]
        public int RealmIndex { get; set; }

        [JsonProperty("realmName")]
        public string RealmName { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; }

        [JsonProperty("coordinates")]
        public Point2D Coordinates { get; set; } = new Point2D();

        [JsonProperty("triangleTileIds", NullValueHandling = NullValueHandling.Ignore)]
        public List<string> TriangleTileIds { get; set; }
    }

    public class Board
    {
        [JsonProperty("spaces")]
        public List<BoardSpace> Spaces { get; set; } = new List<BoardSpace>();

        [JsonProperty("contentHash")]
        public string ContentHash { get; set; }

        [JsonProperty("mapName")]
        public string MapName { get; set; }

        [JsonProperty("schemaVersion")]
        public int SchemaVersion { get; set; }

        [JsonProperty("startingGateSpace")]
        public BoardSpace StartingGateSpace { get; set; }

        [JsonProperty("aetheryaSpace")]
        public BoardSpace AetheryaSpace { get; set; }

        [JsonProperty("guardianGateSpaces")]
        public List<BoardSpace> GuardianGateSpaces { get; set; } = new List<BoardSpace>();
    }

    public class PlayerState
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("seatIndex")]
        public int SeatIndex { get; set; }

        [JsonProperty("color")]
        public string Color { get; set; }

        [JsonProperty("avatar")]
        public string Avatar { get; set; }

        [JsonProperty("isBot", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsBot { get; set; }

        [JsonProperty("rejoinCode")]
        public string RejoinCode { get; set; }

        [JsonProperty("connectionStatus", NullValueHandling = NullValueHandling.Ignore)]
        public PlayerConnectionStatus? ConnectionStatus { get; set; }

        [JsonProperty("disconnectedAt", NullValueHandling = NullValueHandling.Ignore)]
        public long? DisconnectedAt { get; set; }

        [JsonProperty("controlledByUserId", NullValueHandling = NullValueHandling.Ignore)]
        public string ControlledByUserId { get; set; }

        [JsonProperty("position")]
        public int Position { get; set; }

        [JsonProperty("role")]
        public PlayerRole Role { get; set; }

        [JsonProperty("sumpa")]
        public SumpaIdentity Sumpa { get; set; }

        [JsonProperty("biyayaHand")]
        public List<BiyayaCardId> BiyayaHand { get; set; } = new List<BiyayaCardId>();

        [JsonProperty("hasHuli")]
        public bool HasHuli { get; set; }

        [JsonProperty("huliUsed")]
        public bool HuliUsed { get; set; }

        [JsonProperty("skipCounter")]
        public int SkipCounter { get; set; }

        [JsonProperty("pendingTileTrigger")]
        public int? PendingTileTrigger { get; set; }

        [JsonProperty("hauntUses")]
        public int HauntUses { get; set; }

        [JsonProperty("isEliminated", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsEliminated { get; set; }

        [JsonProperty("hasMadeHulingHamonAttemptThisTurn", NullValueHandling = NullValueHandling.Ignore)]
        public bool? HasMadeHulingHamonAttemptThisTurn { get; set; }

        [JsonProperty("cardsPlayedThisTurn")]
        public int CardsPlayedThisTurn { get; set; }

        [JsonProperty("extraTurnPending", NullValueHandling = NullValueHandling.Ignore)]
        public bool? ExtraTurnPending { get; set; }

        [JsonProperty("isExtraTurn", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsExtraTurn { get; set; }
    }

    public class HostOptions
    {
        [JsonProperty("clockLengthMinutes")]
        public int ClockLengthMinutes { get; set; } = 30;

        [JsonProperty("pahiwatigTimerSeconds")]
        public int PahiwatigTimerSeconds { get; set; } = 45;

        [JsonProperty("pagsubokTimerSeconds")]
        public int PagsubokTimerSeconds { get; set; } = 30;

        [JsonProperty("hulingHamonTimerSeconds")]
        public int HulingHamonTimerSeconds { get; set; } = 60;

        [JsonProperty("sanggaReactionTimerSeconds")]
        public int SanggaReactionTimerSeconds { get; set; } = 15;

        [JsonProperty("cardsPerTurnLimit")]
        public int CardsPerTurnLimit { get; set; } = 1;

        [JsonProperty("lockHuliUntilFirstGate")]
        public bool LockHuliUntilFirstGate { get; set; }

        [JsonProperty("wrongHuliRevealsRole")]
        public bool WrongHuliRevealsRole { get; set; }

        [JsonProperty("chainedTriggerLimit")]
        public int ChainedTriggerLimit { get; set; } = 2;

        [JsonProperty("kapalaransEnabled")]
        public Dictionary<int, bool> KapalaransEnabled { get; set; } = new Dictionary<int, bool>();

        [JsonProperty("biyayasEnabled")]
        public Dictionary<BiyayaCardId, bool> BiyayasEnabled { get; set; } = new Dictionary<BiyayaCardId, bool>();

        [JsonProperty("pahiwatigsEnabled")]
        public Dictionary<int, bool> PahiwatigsEnabled { get; set; } = new Dictionary<int, bool>();

        [JsonProperty("autoBotTurns")]
        public bool AutoBotTurns { get; set; } = true;
    }

    public class GameWinner
    {
        [JsonProperty("playerId")]
        public string PlayerId { get; set; }

        [JsonProperty("playerName")]
        public string PlayerName { get; set; }

        [JsonProperty("role")]
        public PlayerRole Role { get; set; }

        [JsonProperty("reason")]
        public WinnerReason Reason { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }
    }

    public class GameLogEntry
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("timestamp")]
        public string Timestamp { get; set; }

        [JsonProperty("category")]
        public LogCategory Category { get; set; }

        [JsonProperty("text")]
        public string Text { get; set; }

        [JsonProperty("actorId", NullValueHandling = NullValueHandling.Ignore)]
        public string ActorId { get; set; }

        [JsonProperty("isSecret", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsSecret { get; set; }
    }

    public class AuditEntry
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("timestamp")]
        public string Timestamp { get; set; }

        [JsonProperty("action")]
        public string Action { get; set; }

        [JsonProperty("details")]
        public string Details { get; set; }
    }

    public class SanggaWindowState
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("targetPlayerId")]
        public string TargetPlayerId { get; set; }

        [JsonProperty("attackerPlayerId", NullValueHandling = NullValueHandling.Ignore)]
        public string AttackerPlayerId { get; set; }

        [JsonProperty("sourceDescription")]
        public string SourceDescription { get; set; }

        [JsonProperty("threatType")]
        public ThreatType ThreatType { get; set; }

        [JsonProperty("pendingKapalaranCardId", NullValueHandling = NullValueHandling.Ignore)]
        public int? PendingKapalaranCardId { get; set; }

        [JsonProperty("pendingStepIndex", NullValueHandling = NullValueHandling.Ignore)]
        public int? PendingStepIndex { get; set; }

        [JsonProperty("timeoutMs")]
        public int TimeoutMs { get; set; }
    }

    public class GameClockState
    {
        [JsonProperty("totalSeconds")]
        public int TotalSeconds { get; set; }

        [JsonProperty("remainingSeconds")]
        public int RemainingSeconds { get; set; }

        [JsonProperty("isRunning")]
        public bool IsRunning { get; set; }

        [JsonProperty("startedAtRoll")]
        public bool StartedAtRoll { get; set; }
    }

    public class DecksState
    {
        [JsonProperty("kapalaran")]
        public List<int> Kapalaran { get; set; } = new List<int>();

        [JsonProperty("biyaya")]
        public List<BiyayaCardId> Biyaya { get; set; } = new List<BiyayaCardId>();

        [JsonProperty("pahiwatig")]
        public List<int> Pahiwatig { get; set; } = new List<int>();

        [JsonProperty("pagsubok")]
        public List<string> Pagsubok { get; set; } = new List<string>();

        [JsonProperty("hulingHamon")]
        public List<string> HulingHamon { get; set; } = new List<string>();
    }

    public class ActiveCardResolution
    {
        [JsonProperty("card")]
        public KapalaranCard Card { get; set; }

        [JsonProperty("currentStepIndex")]
        public int CurrentStepIndex { get; set; }

        [JsonProperty("remainingExtraDraws")]
        public int RemainingExtraDraws { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }
    }

    public class ActiveGateAttempt
    {
        [JsonProperty("gateId")]
        public string GateId { get; set; }

        [JsonProperty("gateOrder")]
        public int GateOrder { get; set; }

        [JsonProperty("pahiwatigCard")]
        public PahiwatigCard PahiwatigCard { get; set; }

        [JsonProperty("nominatedPlayerId")]
        public string NominatedPlayerId { get; set; }

        [JsonProperty("submittedAnswerText", NullValueHandling = NullValueHandling.Ignore)]
        public string SubmittedAnswerText { get; set; }

        [JsonProperty("submittedByPlayerId", NullValueHandling = NullValueHandling.Ignore)]
        public string SubmittedByPlayerId { get; set; }

        [JsonProperty("awaitingHostConfirmation", NullValueHandling = NullValueHandling.Ignore)]
        public bool? AwaitingHostConfirmation { get; set; }

        [JsonProperty("remainingSec")]
        public int RemainingSec { get; set; }

        [JsonProperty("isCorrect", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsCorrect { get; set; }

        [JsonProperty("hasTimedOut", NullValueHandling = NullValueHandling.Ignore)]
        public bool? HasTimedOut { get; set; }
    }

    public class ActivePagsubok
    {
        [JsonProperty("card")]
        public PagsubokCard Card { get; set; }

        [JsonProperty("remainingSec")]
        public int RemainingSec { get; set; }

        [JsonProperty("hasTimedOut", NullValueHandling = NullValueHandling.Ignore)]
        public bool? HasTimedOut { get; set; }

        [JsonProperty("submittedAnswerText", NullValueHandling = NullValueHandling.Ignore)]
        public string SubmittedAnswerText { get; set; }

        [JsonProperty("submittedByPlayerName", NullValueHandling = NullValueHandling.Ignore)]
        public string SubmittedByPlayerName { get; set; }
    }

    public class ActiveHulingHamon
    {
        [JsonProperty("card")]
        public HulingHamonCard Card { get; set; }

        [JsonProperty("remainingSec")]
        public int RemainingSec { get; set; }

        [JsonProperty("attemptingPlayerId")]
        public string AttemptingPlayerId { get; set; }

        [JsonProperty("hasTimedOut", NullValueHandling = NullValueHandling.Ignore)]
        public bool? HasTimedOut { get; set; }

        [JsonProperty("submittedAnswerText", NullValueHandling = NullValueHandling.Ignore)]
        public string SubmittedAnswerText { get; set; }

        [JsonProperty("submittedByPlayerName", NullValueHandling = NullValueHandling.Ignore)]
        public string SubmittedByPlayerName { get; set; }
    }

    public class UserProfile
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("avatar")]
        public string Avatar { get; set; }

        [JsonProperty("customAvatarUrl", NullValueHandling = NullValueHandling.Ignore)]
        public string CustomAvatarUrl { get; set; }

        [JsonProperty("color")]
        public string Color { get; set; }
    }

    public class RejoinRequest
    {
        [JsonProperty("requestId")]
        public string RequestId { get; set; }

        [JsonProperty("requesterUser")]
        public UserProfile RequesterUser { get; set; }

        [JsonProperty("rejoinCode")]
        public string RejoinCode { get; set; }

        [JsonProperty("targetPlayerId")]
        public string TargetPlayerId { get; set; }

        [JsonProperty("targetPlayerName")]
        public string TargetPlayerName { get; set; }

        [JsonProperty("approvals")]
        public List<string> Approvals { get; set; } = new List<string>();

        [JsonProperty("rejections")]
        public List<string> Rejections { get; set; } = new List<string>();

        [JsonProperty("requiredApprovals")]
        public int RequiredApprovals { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("createdAt")]
        public long CreatedAt { get; set; }
    }

    public class RoomPlayer
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("avatar")]
        public string Avatar { get; set; }

        [JsonProperty("customAvatarUrl", NullValueHandling = NullValueHandling.Ignore)]
        public string CustomAvatarUrl { get; set; }

        [JsonProperty("color")]
        public string Color { get; set; }

        [JsonProperty("isHost")]
        public bool IsHost { get; set; }

        [JsonProperty("isGM")]
        public bool IsGM { get; set; }

        [JsonProperty("isReady")]
        public bool IsReady { get; set; }

        [JsonProperty("isBot", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsBot { get; set; }

        [JsonProperty("rejoinCode", NullValueHandling = NullValueHandling.Ignore)]
        public string RejoinCode { get; set; }

        [JsonProperty("connectionStatus", NullValueHandling = NullValueHandling.Ignore)]
        public PlayerConnectionStatus? ConnectionStatus { get; set; }

        [JsonProperty("disconnectedAt", NullValueHandling = NullValueHandling.Ignore)]
        public long? DisconnectedAt { get; set; }
    }

    public class PlayerSessionRecord
    {
        [JsonProperty("playerId")]
        public string PlayerId { get; set; }

        [JsonProperty("sessionToken")]
        public string SessionToken { get; set; }

        [JsonProperty("lastHeartbeat")]
        public long LastHeartbeat { get; set; }

        [JsonProperty("connectionStatus")]
        public PlayerConnectionStatus ConnectionStatus { get; set; }

        [JsonProperty("disconnectedAt", NullValueHandling = NullValueHandling.Ignore)]
        public long? DisconnectedAt { get; set; }
    }

    public class RoomMetadata
    {
        [JsonProperty("roomCode")]
        public string RoomCode { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("hostPlayerId")]
        public string HostPlayerId { get; set; }

        [JsonProperty("gmPlayerId")]
        public string GmPlayerId { get; set; }

        [JsonProperty("gmMode")]
        public string GmMode { get; set; }

        [JsonProperty("map")]
        public MapDefinition Map { get; set; }

        [JsonProperty("mapSource")]
        public string MapSource { get; set; }

        [JsonProperty("mapName")]
        public string MapName { get; set; }

        [JsonProperty("hostOptions")]
        public HostOptions HostOptions { get; set; } = new HostOptions();

        [JsonProperty("players")]
        public List<RoomPlayer> Players { get; set; } = new List<RoomPlayer>();

        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("gameState")]
        public GameState GameState { get; set; }

        [JsonProperty("rejoinQueue", NullValueHandling = NullValueHandling.Ignore)]
        public List<RejoinRequest> RejoinQueue { get; set; }

        [JsonProperty("playerSessions", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, PlayerSessionRecord> PlayerSessions { get; set; }

        [JsonProperty("revision", NullValueHandling = NullValueHandling.Ignore)]
        public int? Revision { get; set; }

        [JsonProperty("updatedAt", NullValueHandling = NullValueHandling.Ignore)]
        public long? UpdatedAt { get; set; }

        [JsonProperty("createdAt")]
        public string CreatedAt { get; set; }
    }

    public class GameState
    {
        [JsonProperty("gameId")]
        public string GameId { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("phase")]
        public GamePhase Phase { get; set; }

        [JsonProperty("activePlayerId")]
        public string ActivePlayerId { get; set; }

        [JsonProperty("turnOrder")]
        public List<string> TurnOrder { get; set; } = new List<string>();

        [JsonProperty("turnDirection")]
        public int TurnDirection { get; set; } = 1;

        [JsonProperty("currentTurnOrderIndex")]
        public int CurrentTurnOrderIndex { get; set; }

        [JsonProperty("roundNumber")]
        public int RoundNumber { get; set; }

        [JsonProperty("board")]
        public Board Board { get; set; }

        [JsonProperty("players")]
        public Dictionary<string, PlayerState> Players { get; set; } = new Dictionary<string, PlayerState>();

        [JsonProperty("seatOrder")]
        public List<string> SeatOrder { get; set; } = new List<string>();

        [JsonProperty("gateUnlockedState")]
        public Dictionary<string, bool> GateUnlockedState { get; set; } = new Dictionary<string, bool>();

        [JsonProperty("clock")]
        public GameClockState Clock { get; set; } = new GameClockState();

        [JsonProperty("decks")]
        public DecksState Decks { get; set; } = new DecksState();

        [JsonProperty("hostOptions")]
        public HostOptions HostOptions { get; set; } = new HostOptions();

        [JsonProperty("winner")]
        public GameWinner Winner { get; set; }

        [JsonProperty("lastRoll")]
        public int? LastRoll { get; set; }

        [JsonProperty("pendingMovementPath")]
        public List<int> PendingMovementPath { get; set; } = new List<int>();

        [JsonProperty("activeCardResolution")]
        public ActiveCardResolution ActiveCardResolution { get; set; }

        [JsonProperty("activeGateAttempt")]
        public ActiveGateAttempt ActiveGateAttempt { get; set; }

        [JsonProperty("activePagsubok")]
        public ActivePagsubok ActivePagsubok { get; set; }

        [JsonProperty("activeHulingHamon")]
        public ActiveHulingHamon ActiveHulingHamon { get; set; }

        [JsonProperty("sanggaWindow")]
        public SanggaWindowState SanggaWindow { get; set; }

        [JsonProperty("actionLog")]
        public List<GameLogEntry> ActionLog { get; set; } = new List<GameLogEntry>();

        [JsonProperty("auditLog")]
        public List<AuditEntry> AuditLog { get; set; } = new List<AuditEntry>();

        [JsonProperty("rngSeed")]
        public long RngSeed { get; set; }
    }

    public class MoveResolution
    {
        [JsonProperty("fromPosition")]
        public int FromPosition { get; set; }

        [JsonProperty("toPosition")]
        public int ToPosition { get; set; }

        [JsonProperty("path")]
        public List<int> Path { get; set; } = new List<int>();

        [JsonProperty("stoppedAtGateId", NullValueHandling = NullValueHandling.Ignore)]
        public string StoppedAtGateId { get; set; }

        [JsonProperty("stoppedAtGateOrder", NullValueHandling = NullValueHandling.Ignore)]
        public int? StoppedAtGateOrder { get; set; }

        [JsonProperty("reachedAetherya")]
        public bool ReachedAetherya { get; set; }

        [JsonProperty("crossedGateIds")]
        public List<string> CrossedGateIds { get; set; } = new List<string>();

        [JsonProperty("triggeredSpaceKind")]
        public SpaceKind TriggeredSpaceKind { get; set; }
    }

    public class GameReduceResult
    {
        [JsonProperty("state")]
        public GameState State { get; set; }

        [JsonProperty("events")]
        public List<GamePresentationEvent> Events { get; set; } = new List<GamePresentationEvent>();

        [JsonProperty("error", NullValueHandling = NullValueHandling.Ignore)]
        public string Error { get; set; }
    }
}
