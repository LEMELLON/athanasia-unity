using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Athanasia.Core.Models
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum PresentationEventType
    {
        TurnChanged,
        DieRolled,
        PawnStepped,
        CardDrawn,
        CardPlayed,
        CardSpotlightOpened,
        CardSpotlightClosed,
        SanggaWindowOpened,
        SanggaCancelledThreat,
        GateUnlocked,
        TurnOrderReversed,
        PlayersSwapped,
        PlayerPulled,
        SkipConsumed,
        HuliUsed,
        HauntUsed,
        GameEnded
    }

    public class GamePresentationEvent
    {
        [JsonProperty("type")]
        public PresentationEventType Type { get; set; }

        [JsonProperty("playerId", NullValueHandling = NullValueHandling.Ignore)]
        public string PlayerId { get; set; }

        [JsonProperty("targetPlayerId", NullValueHandling = NullValueHandling.Ignore)]
        public string TargetPlayerId { get; set; }

        [JsonProperty("gateId", NullValueHandling = NullValueHandling.Ignore)]
        public string GateId { get; set; }

        [JsonProperty("gateOrder", NullValueHandling = NullValueHandling.Ignore)]
        public int? GateOrder { get; set; }

        [JsonProperty("dieValue", NullValueHandling = NullValueHandling.Ignore)]
        public int? DieValue { get; set; }

        [JsonProperty("fromPosition", NullValueHandling = NullValueHandling.Ignore)]
        public int? FromPosition { get; set; }

        [JsonProperty("toPosition", NullValueHandling = NullValueHandling.Ignore)]
        public int? ToPosition { get; set; }

        [JsonProperty("cardId", NullValueHandling = NullValueHandling.Ignore)]
        public string CardId { get; set; }

        [JsonProperty("cardCategory", NullValueHandling = NullValueHandling.Ignore)]
        public string CardCategory { get; set; }

        [JsonProperty("threatType", NullValueHandling = NullValueHandling.Ignore)]
        public ThreatType? ThreatType { get; set; }

        [JsonProperty("turnDirection", NullValueHandling = NullValueHandling.Ignore)]
        public int? TurnDirection { get; set; }

        [JsonProperty("winnerReason", NullValueHandling = NullValueHandling.Ignore)]
        public WinnerReason? WinnerReason { get; set; }

        [JsonProperty("success", NullValueHandling = NullValueHandling.Ignore)]
        public bool? Success { get; set; }

        [JsonProperty("message", NullValueHandling = NullValueHandling.Ignore)]
        public string Message { get; set; }

        [JsonProperty("metadata", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, object> Metadata { get; set; }
    }
}
