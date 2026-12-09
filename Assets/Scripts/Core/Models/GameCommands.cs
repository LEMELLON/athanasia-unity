using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Athanasia.Core.Models
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum GameCommandType
    {
        START_GAME,
        REORDER_SEATS,
        SET_HOST_OPTION,
        SETUP_ROLL,
        ROLL_DIE,
        STEP_MOVEMENT,
        SKIP_TURN_CONSUME,
        RETRY_GATE_AT_START,
        SUBMIT_GATE_ANSWER,
        CONFIRM_HOST_GATE_ANSWER,
        ACKNOWLEDGE_GATE_TIMEOUT,
        CONFIRM_PAGSUBOK_ANSWER,
        SUBMIT_HULING_HAMON_ANSWER,
        SUBMIT_CHALLENGE_ANSWER,
        PLAY_BIYAYA,
        PLAY_SANGGA,
        DECLINE_SANGGA,
        USE_HULI,
        USE_HAUNT,
        END_TURN,
        CLOCK_TICK,
        PAUSE_GAME,
        RESUME_GAME,
        RESTART_GAME,
        LOAD_MAP,
        ASSIGN_GM,
        ADD_BOT_PLAYER,
        KICK_PLAYER,
        SET_PLAYER_AS_BOT,
        REMOVE_PLAYER_FROM_BOARD,
        MARK_PLAYER_CONNECTION,
        REPLACE_PLAYER_IDENTITY
    }

    public class GameCommand
    {
        [JsonProperty("type")]
        public GameCommandType Type { get; set; }

        [JsonProperty("newSeatOrder", NullValueHandling = NullValueHandling.Ignore)]
        public List<string> NewSeatOrder { get; set; }

        [JsonProperty("options", NullValueHandling = NullValueHandling.Ignore)]
        public HostOptions Options { get; set; }

        [JsonProperty("playerId", NullValueHandling = NullValueHandling.Ignore)]
        public string PlayerId { get; set; }

        [JsonProperty("nominatedPlayerId", NullValueHandling = NullValueHandling.Ignore)]
        public string NominatedPlayerId { get; set; }

        [JsonProperty("answerText", NullValueHandling = NullValueHandling.Ignore)]
        public string AnswerText { get; set; }

        [JsonProperty("requireGMConfirmation", NullValueHandling = NullValueHandling.Ignore)]
        public bool? RequireGMConfirmation { get; set; }

        [JsonProperty("isCorrect", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsCorrect { get; set; }

        [JsonProperty("senderName", NullValueHandling = NullValueHandling.Ignore)]
        public string SenderName { get; set; }

        [JsonProperty("cardId", NullValueHandling = NullValueHandling.Ignore)]
        public BiyayaCardId? CardId { get; set; }

        [JsonProperty("targetPlayerId", NullValueHandling = NullValueHandling.Ignore)]
        public string TargetPlayerId { get; set; }

        [JsonProperty("accusedPlayerId", NullValueHandling = NullValueHandling.Ignore)]
        public string AccusedPlayerId { get; set; }

        [JsonProperty("mapDefinition", NullValueHandling = NullValueHandling.Ignore)]
        public MapDefinition MapDefinition { get; set; }

        [JsonProperty("gmPlayerId", NullValueHandling = NullValueHandling.Ignore)]
        public string GmPlayerId { get; set; }

        [JsonProperty("status", NullValueHandling = NullValueHandling.Ignore)]
        public PlayerConnectionStatus? Status { get; set; }

        [JsonProperty("disconnectedAt", NullValueHandling = NullValueHandling.Ignore)]
        public long? DisconnectedAt { get; set; }

        [JsonProperty("newUser", NullValueHandling = NullValueHandling.Ignore)]
        public UserProfile NewUser { get; set; }
    }
}
