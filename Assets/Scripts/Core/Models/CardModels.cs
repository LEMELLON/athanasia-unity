using System.Collections.Generic;
using Newtonsoft.Json;

namespace Athanasia.Core.Models
{
    public class KapalaranStep
    {
        [JsonProperty("type")]
        public KapalaranStepType Type { get; set; }

        [JsonProperty("deck", NullValueHandling = NullValueHandling.Ignore)]
        public string Deck { get; set; }

        [JsonProperty("count", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int Count { get; set; }

        [JsonProperty("delta", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int Delta { get; set; }

        [JsonProperty("maxExtra", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int MaxExtra { get; set; }

        [JsonProperty("reason", NullValueHandling = NullValueHandling.Ignore)]
        public string Reason { get; set; }
    }

    public class KapalaranCard
    {
        [JsonProperty("id")]
        public int Id { get; set; }

        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("variant")]
        public int Variant { get; set; }

        [JsonProperty("flavorText")]
        public string FlavorText { get; set; }

        [JsonProperty("printedEffect")]
        public string PrintedEffect { get; set; }

        [JsonProperty("steps")]
        public List<KapalaranStep> Steps { get; set; } = new List<KapalaranStep>();

        [JsonProperty("isFlaggedNeedsClarification", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsFlaggedNeedsClarification { get; set; }

        [JsonProperty("isDisabled", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsDisabled { get; set; }

        [JsonProperty("drawsBiyaya", NullValueHandling = NullValueHandling.Ignore)]
        public bool? DrawsBiyaya { get; set; }

        [JsonProperty("givesOrTakesBiyaya", NullValueHandling = NullValueHandling.Ignore)]
        public bool? GivesOrTakesBiyaya { get; set; }
    }

    public class BiyayaCard
    {
        [JsonProperty("id")]
        public BiyayaCardId Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("printedText")]
        public string PrintedText { get; set; }

        [JsonProperty("summary")]
        public string Summary { get; set; }

        [JsonProperty("targetRequired")]
        public bool TargetRequired { get; set; }

        [JsonProperty("isReaction")]
        public bool IsReaction { get; set; }

        [JsonProperty("ruleTag")]
        public string RuleTag { get; set; }
    }

    public class SumpaCard
    {
        [JsonProperty("identity")]
        public SumpaIdentity Identity { get; set; }

        [JsonProperty("clueText")]
        public string ClueText { get; set; }

        [JsonProperty("ruleTag")]
        public string RuleTag { get; set; }
    }

    public class PahiwatigCard
    {
        [JsonProperty("id")]
        public int Id { get; set; }

        [JsonProperty("printedQuestion")]
        public string PrintedQuestion { get; set; }

        [JsonProperty("dots")]
        public int Dots { get; set; }

        [JsonProperty("answerKey", NullValueHandling = NullValueHandling.Ignore)]
        public SumpaIdentity? AnswerKey { get; set; }

        [JsonProperty("keyStatus")]
        public string KeyStatus { get; set; }

        [JsonProperty("ruleTag")]
        public string RuleTag { get; set; }
    }

    public class PagsubokCard
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("prompt")]
        public string Prompt { get; set; }

        [JsonProperty("sampleAnswer")]
        public string SampleAnswer { get; set; }

        [JsonProperty("timeLimitSec")]
        public int TimeLimitSec { get; set; }

        [JsonProperty("isTestContentPlaceholder")]
        public bool IsTestContentPlaceholder { get; set; }
    }

    public class HulingHamonCard
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("prompt")]
        public string Prompt { get; set; }

        [JsonProperty("sampleAnswer")]
        public string SampleAnswer { get; set; }

        [JsonProperty("timeLimitSec")]
        public int TimeLimitSec { get; set; }

        [JsonProperty("isTestContentPlaceholder")]
        public bool IsTestContentPlaceholder { get; set; }
    }

    public class AvatarPreset
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("color")]
        public string Color { get; set; }

        [JsonProperty("initial")]
        public string Initial { get; set; }

        [JsonProperty("iconBg")]
        public string IconBg { get; set; }
    }
}
