using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteambirdsShared;

// A condition code may be written as its name ("PlayerNearPos") or as the client's number (31).
public sealed class ClientCodeConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number) return reader.GetInt64().ToString(CultureInfo.InvariantCulture);
        if (reader.TokenType == JsonTokenType.Null) return "";
        return reader.GetString() ?? "";
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

// The "clientInfo" section of a map file (and of world.json): what the client's own event system (ClientMapInfo) is told about the
// place, so a creator or a host can add hints, dialogue, fireworks and teleport locks without a client change.
// Format: docs/map-format.md ("clientInfo"). The server turns it into the ClientMapInfo message (Server\ClientInfoMerge.cs); the
// map editor and Server > Open world edit the same JSON and check it with ClientInfoRules (the same rules).
//
// Everything is optional. Without the section the place keeps what the client's original data has for its terrain.
public sealed class ClientInfoFile
{
    // Inserted into an older world.json (WorldFileEnsure), so Server > Open world shows it and the file says what the server reads.
    public const string WorldSnippet =
@"{
  // The hints and events the game's client shows in the open world, on top of its own (territory names, first-time tips...).
  // Flags (true or false; left out = the game's own): respawnWithClass, startsAtKeyScreen, homeTeleportOff, localTeleportOff.
  // Each event has a trigger, an optional once-key, a condition and the reactions it runs. Server > Open world edits them with a
  // form; the format is in docs/map-format.md (""clientInfo""). mode ""replace"" leaves the game's own hints of the world out.
  ""clientInfo"": { ""mode"": ""add"", ""persistentKeys"": [], ""events"": [] }
}";

    public const string ModeAdd = "add";
    public const string ModeReplace = "replace";

    // "add" (default): the events are added after the terrain's original events, the keys join the original keys and a flag or class
    // written here replaces the original one. "replace": the terrain's original info is left out; only what is written here is sent.
    public string Mode { get; set; } = "";

    // The plane class the pilot gets by itself when joining or after a crash (a class id such as "walker"). Absent = the original;
    // "" = none (the pilot picks a plane).
    public string? RespawnWithClass { get; set; }
    // The pilot waits at an "any key" screen before the plane picker.
    public bool? StartsAtKeyScreen { get; set; }
    // The client's "return to the Nexus" teleport is off here.
    public bool? HomeTeleportOff { get; set; }
    // The client's teleport to another player of the same server is off here.
    public bool? LocalTeleportOff { get; set; }
    // Once-keys (ClientEventFile.OnceKey) the client remembers between sessions, per player name.
    public List<string>? PersistentKeys { get; set; }
    public List<ClientEventFile>? Events { get; set; }

    public bool Replaces => string.Equals(Mode, ModeReplace, StringComparison.OrdinalIgnoreCase);

    public bool IsEmpty =>
        RespawnWithClass == null && StartsAtKeyScreen == null && HomeTeleportOff == null && LocalTeleportOff == null &&
        (PersistentKeys?.Count ?? 0) == 0 && (Events?.Count ?? 0) == 0 && !Replaces;

    public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    // The section from JSON text (null when the text is empty, "null" or not an object). Throws JsonException on bad JSON.
    public static ClientInfoFile? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        return JsonSerializer.Deserialize<ClientInfoFile>(json, Options);
    }
}

// One event of the client: when `Trigger` fires, unless it already ran (OnceKey) or ran too recently (WaitKey + WaitSeconds), and the
// condition `When` is true, the reactions in `Do` run in order.
public sealed class ClientEventFile
{
    // A note for people; the client never sees it.
    public string Note { get; set; } = "";
    // The client's trigger name: see ClientInfoCatalog.Triggers (and the timed ones: "repeatEvery_30", "onceAfter_60").
    public string Trigger { get; set; } = "";
    // The event runs once per session for this key (kept between sessions only when the key is in PersistentKeys).
    public string OnceKey { get; set; } = "";
    // The event does not run again until WaitSeconds have passed since the last time a key of this name ran an event.
    public string WaitKey { get; set; } = "";
    public int WaitSeconds { get; set; }
    public ClientConditionFile? When { get; set; }
    public List<ClientReactionFile>? Do { get; set; }
}

// A condition of the client's ClientEventConditionEvaluator.ConditionCode. "code" is the name of the code (any letter case) or its number.
// And / Or / Not take their conditions from Sub. Value0..2 and Name mean what ClientInfoCatalog.Conditions says for the code.
public sealed class ClientConditionFile
{
    [JsonConverter(typeof(ClientCodeConverter))]
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public float Value0 { get; set; }
    public float Value1 { get; set; }
    public float Value2 { get; set; }
    // A spot of the map (u, v in map units). For PlayerNearPos it replaces Value0 and Value1 with the world position of that spot,
    // so a map author places it on the map instead of working out world coordinates.
    public float? U { get; set; }
    public float? V { get; set; }
    // The name of a point of the map instead of u and v (a map only: the open world has no named points). The point wins over u and v.
    public string? Point { get; set; }
    public List<ClientConditionFile>? Sub { get; set; }
}

// A reaction of the client (ClientEventManager): Type is its name; Parameter, Asset, F0..F2 and Rotation mean what
// ClientInfoCatalog.Reactions says for the type.
public sealed class ClientReactionFile
{
    public string Type { get; set; } = "";
    public string Parameter { get; set; } = "";
    public string Asset { get; set; } = "";
    public float F0 { get; set; }
    public float F1 { get; set; }
    public float F2 { get; set; }
    public float Rotation { get; set; }
    // A spot of the map (u, v in map units). For lore_text_relative_pos on a timer trigger it replaces F0 and F1 with the world
    // position of that spot (a timer's event happens at the world origin, so the offset is an absolute position).
    public float? U { get; set; }
    public float? V { get; set; }
    // The name of a point of the map instead of u and v (a map only). The point wins over u and v.
    public string? Point { get; set; }
}
