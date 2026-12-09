using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Athanasia.Core.Models
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum PlayerRole
    {
        aninag,
        anino
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum SumpaIdentity
    {
        BAKUNAWA,
        KAPRE,
        MANANANGGAL,
        TIKBALANG,
        TIYANAK,
        DUWENDE
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum BiyayaCardId
    {
        ISA_PA,
        SANGGA,
        LAKTAW,
        BALIKTAD,
        PALIT_ANYO,
        DAGDAG_HAKBANG,
        HATAK
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum KapalaranStepType
    {
        draw,
        move,
        skipNextTurn,
        surrender,
        give,
        drawKapalaran,
        none,
        disabled
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum SpaceKind
    {
        start,
        daan,
        pagsubok,
        kapalaran,
        guardian_gate,
        aetherya
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum GamePhase
    {
        LOBBY,
        SETUP,
        TURN_START,
        GATE_ATTEMPT,
        ROLLING,
        MOVING,
        SPACE_RESOLUTION,
        CARD_RESOLUTION,
        CARD_WINDOW,
        GATE_DEDUCTION,
        FINAL_CHALLENGE,
        TURN_END,
        PAUSED,
        GAME_OVER
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum PlayerConnectionStatus
    {
        connected,
        grace_period,
        disconnected,
        left
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum WinnerReason
    {
        huling_hamon,
        huli_accusation,
        anino_clock_timeout
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum LogCategory
    {
        roll,
        move,
        gate,
        card,
        haunt,
        huli,
        challenge,
        system
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum ThreatType
    {
        haunt,
        negative_card
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum TriangleOrientation
    {
        up,
        down
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum GameplayTileType
    {
        ordinary,
        empty,
        start,
        daan,
        pagsubok,
        kapalaran
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum TerrainType
    {
        neutral,
        earth,
        fire,
        water,
        air
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum GateKind
    {
        starting_gate,
        guardian_gate
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum GateState
    {
        locked,
        unlocked,
        disabled
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum RouteStatus
    {
        draft,
        valid,
        invalid
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum RouteDirection
    {
        forward,
        bidirectional
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum EditorStage
    {
        build_map,
        place_locations,
        create_path,
        test_publish
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum ValidationSeverity
    {
        error,
        warning,
        info
    }
}
