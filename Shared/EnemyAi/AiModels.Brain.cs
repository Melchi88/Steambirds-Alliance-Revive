using System.Text.Json;
using System.Text.Json.Serialization;
using SteambirdsShared;

namespace SteambirdsAi;

public sealed partial class AiBrainFile
{
    public int Format { get; set; } = AiCatalog.FormatVersion;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    // How it was made, whether it is finished and what it was made from (AiCredits).
    public string? MadeBy { get; set; }
    public bool? Ready { get; set; }
    public string? BasedOn { get; set; }
    public string Initial { get; set; } = "";
    // Id of a file in ai\formations. Spawning a unit that runs this AI also spawns that formation.
    public string? Formation { get; set; }
    // When a unit that runs this AI dies, every unit it summoned (any state, any line, formation pieces it summoned too) dies
    // KillSummonsAfter seconds later (0 = at once). They blow up: no XP and no loot.
    public bool KillSummonsOnDeath { get; set; }
    public float KillSummonsAfter { get; set; }
    // Larger than KillSummonsAfter = every summon draws its own time between the two, so they do not all die at once.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float KillSummonsAfterMax { get; set; }
    // Open world: the unit's group is placed as this unit alone, because the AI summons its own escorts (the Slave Driver and
    // its workers). A group whose amounts the host set exactly (world-enemies.json "counts") keeps them.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ComesAlone { get; set; }
    // Units created where the unit dies (shot down, blown up, killed with its summoner, or at the end of DurationSeconds), never
    // when it only vanishes (a room reset, a restart, a unit taken away). The Bomb Factory's ring of bullets is a death summon: an
    // invisible shooter (bombbarrelboom) left on the spot.
    public List<AiDeathSummon>? DeathSummons { get; set; }
    // Gun mounts the unit fires as it dies, one shot each (AiDeathGuns): the same deaths as DeathSummons. Empty = none. No state has to
    // fire them: a state's "guns" should leave them out when they are only for the death (the Timed Bomb's explodegun).
    public List<int>? DeathGuns { get; set; }
    // Line (a bark key of the client) said as the unit dies, for the same deaths as DeathSummons. It shows in the client's dialogue box, at
    // the bottom right of the screen, and in the chat: a bubble would go with the unit. Empty = none.
    public string? DeathBark { get; set; }
    // The face and the name of that box: a portrait key of the client ("kaiju" = Commander Kai). Empty = no face, the unit's own name.
    public string? DeathBarkPortrait { get; set; }
    // When a state of its summoner sends it away (despawnSummons), the unit blows up instead of vanishing: the explosion only, with no
    // XP, no loot, no death guns and no death summons (Kai's spear missiles when its triangle phase starts). False = it vanishes.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExplodeOnDespawn { get; set; }
    // The unit never goes farther than this many units from where it was born, along x or along y: a square of twice this side around
    // home, whatever its state does and whatever chases or pushes it (an event boss on the arena painted under it: Jinn, 24 = the
    // 48-unit arena). The open world's arena square and a dungeon room still hold it too. 0 = no limit of its own.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float HomeLimit { get; set; }
    // The resistance ladder of the original bosses (the DynamicBossDifficulty machine that 26 units had in the 2018 scripts): the more players are near the unit,
    // the less damage it takes. It multiplies the damageTaken of the state the unit is in. Missing = no ladder.
    public AiCrowdResistance? CrowdResistance { get; set; }
    // Which player the unit looks at, aims at and chases when several fly in its room: "nearest" (a missing value), "strongestGear",
    // "lowestHealth" or "random" (AiTargeting). A state with lockTarget keeps its player whatever this says. The host can turn it off for a
    // dungeon or for the open world (every unit then goes for the nearest).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetPriority { get; set; }
    // Only the pilots within this many units are looked at by TargetPriority; with none inside, the nearest pilot is. 0 = every pilot of the room.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float TargetRadius { get; set; }
    // The state the unit goes to instead of dying, the first time its health runs out (shot down, not blown up or killed with its summoner).
    // It keeps no health, its DurationSeconds stops counting and it fires no DeathGuns any more, however it ends. The state should have a
    // shield, or the next hit kills it. Empty = it dies. (Kai's Timed Bomb: shot down, it follows the player for 6 seconds.)
    public string? DownedState { get; set; }
    // The unit's first shot waits this many seconds after it wakes up. Null = the unit type's own ("firstShotDelay", 1.5 by default).
    public float? FirstShotDelay { get; set; }
    // The unit blows up by itself this many seconds after it wakes up (no XP, no loot; it still leaves its death summons). 0 = never.
    public float DurationSeconds { get; set; }
    // Short effect (an instantEffects name of the client, such as explosionSmallMuted) played on the unit from the moment it wakes up and
    // again every LoopEffectEvery seconds, whatever state it is in: a clock of its own, beside the states and their Warning. The original
    // units had such loops as a second state machine ("RocketJet" of Kai's spear missile, state fire_fx_loop). Empty = none.
    public string? LoopEffect { get; set; }
    // Seconds between two plays of LoopEffect. Missing = 1.
    public float? LoopEffectEvery { get; set; }
    // Where on the unit LoopEffect plays, in units from its center: x to its right, y in front (negative = behind). It turns with the unit.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float LoopEffectX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float LoopEffectY { get; set; }
    // The unit is never needed to clear a dungeon room or to call the room's next wave (a shooter left by a bomb, a decoy).
    public bool ExcludeFromRoomClear { get; set; }
    // The units this AI was made for: names of game units (the "template" of a unit type, e.g. "swarmboss"). Used to offer the AI
    // only to those units. Ignored in airains\generic: an AI there works for any unit.
    public List<string>? Units { get; set; }
    // Behaviors that live inside this AI file: only its own states can pick them (a state's "behavior" is looked up here first,
    // then in aiehaviors). An embedded behavior has an "id" like a behavior file does.
    public List<AiBehaviorFile>? Behaviors { get; set; }
    public List<AiStateFile>? States { get; set; }
}

public static class AiJson
{
    public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public static AiBehaviorFile ParseBehavior(string text)
    {
        return JsonSerializer.Deserialize<AiBehaviorFile>(text, Options) ?? throw new JsonException(Msg.T("empty file"));
    }

    public static AiBrainFile ParseBrain(string text)
    {
        return JsonSerializer.Deserialize<AiBrainFile>(text, Options) ?? throw new JsonException(Msg.T("empty file"));
    }
}
