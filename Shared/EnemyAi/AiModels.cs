using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteambirdsAi;

// The AI files. Two kinds, both plain JSON, one per file, so they can be edited by hand, copied, shared and loaded as needed:
//
//   ai\behaviors\<id>.json   a BEHAVIOR: one way of acting (how to move + how to shoot + what happens on contact).
//   ai\brains\<id>.json      an AI ("brain"): a state machine. Each state acts like a behavior (it names a behavior file or
//                            carries its own move/fire/contact) and has transitions to other states with conditions.
//
// A unit type picks its AI with "ai": "<brain id>" (enemies.json or the "types" of a map). The server reads the files
// again by itself when they change.

public sealed partial class AiMove
{
    public string Mode { get; set; } = "orbit";
    // orbit: radius of the circle. wander: radius around home.
    public float Distance { get; set; } = 14f;
    // orbit: how many degrees ahead along the circle the destination is (bigger = wider spiral toward the circle).
    public float Deviation { get; set; } = 30f;
    // Fraction of the unit's top speed (1 = top speed).
    public float Speed { get; set; } = 0.7f;
    // orbit: speed used while farther than distance x farFactor from the player.
    public float? FarSpeed { get; set; }
    public float FarFactor { get; set; } = 1.6f;
    // approach: seconds of the player's velocity the unit aims ahead.
    public float Lead { get; set; }
    // wander: seconds between two destinations.
    public float Interval { get; set; } = 5f;
    // toss: seconds the flight to the spot takes.
    public float Duration { get; set; } = 1f;
    // orbit direction: 1 clockwise, -1 counter-clockwise, 0 random per unit.
    public int Spin { get; set; }
    // hold: turns to look at the player.
    public bool Face { get; set; } = true;
    // builtin: which built-in flight of the server runs (chase, circle, charge, turret, route, kamikaze, patrol, escort).
    // Empty = the "behavior" of the unit type.
    public string Builtin { get; set; } = "";
    // builtin: multiplier of the unit's own speed (1 = as the type says; 1.2 = a fifth faster).
    public float SpeedMult { get; set; } = 1f;
    // orbit: who the circle is around. Empty = the player. "leader", "summoner", "summonerSummoner" (the unit that summoned its summoner)
    // or "home".
    public string Around { get; set; } = "";
    // wander: false (the default) keeps the points relative to the place the unit wanders around, so they move with it. True picks each
    // point around the place as it is at that moment and leaves it where it is on the map: the point does not follow the place.
    // orbit with lock: true keeps the circle around where its center was when the state started, wherever the center goes (or even when it
    // dies). Such states in a row around the same place keep the center of the first one. With Arc and no Revolve the units take their
    // places in the order they were summoned, on fixed headings of the map (Jinn's pentagon, raijinringminion_ai).
    public bool Absolute { get; set; }
    // orbit: stay on a fixed angle of the circle (spinRate degrees per second, angle where it starts) instead of chasing a point ahead.
    public bool Lock { get; set; }
    // orbit with lock: the place goes around the center by itself, this many degrees per second (Spin gives the side; 0 = clockwise here),
    // whatever way the center turns. Every unit with the same number keeps its gap to the others. 0 = it turns with the summoner's body.
    public float Revolve { get; set; }
    // orbit with lock: the circle goes evenly from where the unit is when the state starts to Distance in this many seconds. 0 = at once.
    public float CloseSeconds { get; set; }
    // orbit with lock and CloseSeconds: the unit goes along that spiral at one even speed (its length / CloseSeconds) instead of
    // closing the circle and turning evenly, which is faster on the wide part. Revolve only turns the place while it lasts: it ends
    // Revolve x CloseSeconds degrees round and stops there (Kai's Breathing Vortex, kaijububblemedium_*).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Steady { get; set; }
    // orbit with lock: the units its summoner summoned of the same unit share this many degrees of the circle, evenly from end to end
    // (5 on 180 = a "C", 45 degrees apart), instead of keeping the gaps they had; the gap is centered behind the center. They move to
    // their places in closeSeconds (at once without). 0 (or 360 and more) = the whole circle, as before.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Arc { get; set; }
    // orbit with lock: how many units a second the circle closes (or opens) toward Distance, instead of in CloseSeconds: the same pace however
    // far the unit is, so states in a row with the same number go on as one. 0 = CloseSeconds.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float CloseRate { get; set; }
    // orbit with lock and Revolve, while the circle closes: the turn goes evenly from Revolve to this many degrees per second, reached
    // at Distance (a spiral that turns faster as it closes in). 0 = Revolve all along.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float RevolveTo { get; set; }
    public float Angle { get; set; }
    // steps: which closed shape the straight steps trace. square, hexagon, triangle, octagon, grid (90 degrees, left or
    // right at random) or custom (Angle is the turn, in degrees). Empty means square.
    public string Shape { get; set; } = "";
    // path: the whole way, from where the unit is when the state starts to the last point, takes exactly this many seconds at one even pace,
    // however far it is, and it stays on the last point; Speed, TopSpeed, Accel and Loop are not read. 0 = it flies at Speed.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float ArriveSeconds { get; set; }
    public float SpinRate { get; set; }
    // With SpinRate: the body spins only while the unit's health is at or under this fraction (0.5 = half). Above it the move runs as if
    // SpinRate were 0 (a hold keeps facing as it says). 0 = it always spins. (Kai turns clockwise from 50% health on.)
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float SpinBelow { get; set; }
    public float FaceOffset { get; set; }
    // orbit with lock: face along the circle, the way the center turns, instead of faceOffset.
    public bool FaceForward { get; set; }
    // path: false stops at the last point. True (the default) starts again at the first.
    public bool Loop { get; set; } = true;
    // Sway: the heading swings up to WaveAngle degrees to each side of the straight line to where the unit is going, once every
    // WavePeriod seconds, so it flies a snake (the Catipede) instead of a straight line. 0 = no sway. Read by the moves that fly toward
    // a point (orbit, orbitLeader, approach, straight, wander, flee, home).
    public float WaveAngle { get; set; }
    public float WavePeriod { get; set; } = 4f;
    // arc: degrees per second the heading turns while the unit flies (Spin gives the side: 1 clockwise, -1 counter-clockwise, 0 picks
    // one at random each time the state starts). The unit starts on the heading it has when the state starts.
    public float Curve { get; set; } = 40f;
    // hold: where the unit turns to. Empty = Face decides (the player, or nowhere). player, away (its back to the player) or random
    // (a new heading each time the state starts: the Bomb Kitten points somewhere before its arc).
    public string Facing { get; set; } = "";
    // When set, this replaces the unit's own top speed (a unit whose game data says 0 can still move). 0 = the unit's speed.
    public float TopSpeed { get; set; }
    // How fast the unit gains or loses speed, in units per second each second. 0 = the usual rule: 1.5 x the top speed (3 x on a
    // move that slides, such as a dash), at least 3 (Kai's Tidal Destroyers, kaijugiantlefty_ai).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Accel { get; set; }
    // Multiplies how fast the unit may turn in this state (1 = as the unit says).
    public float TurnMult { get; set; } = 1f;
    // The slowest the unit flies while it moves in this state, in units per second (the original script's "minSpeed"). A move that
    // would go slower (or a sharp turn) goes at this speed instead; a unit that holds still stays still. 0 = no floor. TopSpeed is the
    // original "maxSpeed": both together keep the unit at one speed (the original "goinghome": min 10, max 10).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float MinSpeed { get; set; }
    // How fast the unit may turn in this state, in degrees per second (the original script's "maxTurnRate"). 0 = the rate of the
    // unit itself. TurnMult still multiplies it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float TurnRate { get; set; }
    // How hard the unit is pushed away from other units that come closer than 4 units (the original SetAvoidance): 1 = like every
    // unit, 0 = it flies through them, 2 = twice as hard. A formation piece and a unit that holds, slides or is on a course are not
    // pushed at all. Unset = 1.
    public float? Avoidance { get; set; }
    // A piece of a formation in a "follow" place flies this move by itself while the state lasts, instead of flying to its
    // place, and goes back to the place when a state without this begins (the Irish Setters stop to aim their lasers). The other
    // places (chain, slot, ring, points) are bolted on and ignore it, as does a unit that is in no formation.
    public bool LeavePlace { get; set; }
    // course: the side it turns to when the state starts (AiCatalog.CourseSides); Angle is how much (0 = 90 degrees). Empty = straight on.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Side { get; set; }
    // course: fly at the speed the drill of the dungeon has right now (The Dig). Without a drill, Speed.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeepPace { get; set; }
    // Random shove of the destination, in units. 0 = none.
    public float Jitter { get; set; }
    // Seconds of coasting between dashes (zigzag and any other mode). 0 = never.
    public float Pause { get; set; }
    // path: what the points are measured from (AiCatalog.PathFrames). Empty = where the unit was born, x to the right of the map and y up.
    // "entry" = where the unit is when the state starts, x to its right and y ahead of it, so the path turns with the way it points (Kai's dash).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Frame { get; set; }
    // path: points relative to where the unit was born (or to Frame). Each point is [x, y] or {"x","y"}.
    [JsonConverter(typeof(AiPointListConverter))]
    public List<AiPoint>? Points { get; set; }
}

public sealed class AiPoint
{
    public float X { get; set; }
    public float Y { get; set; }
}

// Reads a path as [[x, y], ...] or [{"x": x, "y": y}, ...].
public sealed class AiPointListConverter : JsonConverter<List<AiPoint>>
{
    public override List<AiPoint>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("points");
        var list = new List<AiPoint>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                reader.Read();
                float x = reader.TokenType == JsonTokenType.Number ? reader.GetSingle() : 0f;
                reader.Read();
                float y = reader.TokenType == JsonTokenType.Number ? reader.GetSingle() : 0f;
                while (reader.TokenType != JsonTokenType.EndArray && reader.Read()) { }
                list.Add(new AiPoint { X = x, Y = y });
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                float x = 0f, y = 0f;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    string name = reader.GetString() ?? "";
                    reader.Read();
                    float n = reader.TokenType == JsonTokenType.Number ? reader.GetSingle() : 0f;
                    if (name.Equals("x", StringComparison.OrdinalIgnoreCase)) x = n;
                    else if (name.Equals("y", StringComparison.OrdinalIgnoreCase)) y = n;
                }
                list.Add(new AiPoint { X = x, Y = y });
            }
            else reader.Skip();
        }
        return list;
    }

    public override void Write(Utf8JsonWriter writer, List<AiPoint> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (AiPoint point in value)
        {
            writer.WriteStartObject();
            writer.WriteNumber("x", point.X);
            writer.WriteNumber("y", point.Y);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}

public sealed class AiFire
{
    public bool Enabled { get; set; } = true;
    // Gun mounts that shoot (0 = the first). Empty = the guns of the unit type.
    public List<int>? Guns { get; set; }
    public float RateMult { get; set; } = 1f;
    // Shooting range in units. 0 = the range of the gun. Ignored while Always is on.
    public float Range { get; set; }
    // Shoots all the time, with or without a player in range (or anywhere). With a player it aims at them; with none, or with the
    // player outside the gun's arc, the shot leaves along the mount. Range is not read.
    public bool Always { get; set; }
    // How far ahead of a moving player it aims. Empty = the value of the unit type.
    public float? AimLead { get; set; }
    // When the state starts, the guns it fires start over: a gun still waiting out its cooldown (many boss mounts have 100000 seconds,
    // so without this they fire one burst per fight) is ready again. Mounts that follow another mount (syncTo) wait their syncOffset,
    // as they do when the unit wakes. Off = each gun keeps its own clock across states.
    public bool Reload { get; set; }
    // Greater than 0: how many shots each of BurstGuns fires before its cooldown, instead of the gun's own burst (a gun that fires three
    // waves and waits 2 seconds fires one wave every 2 seconds with 1). The bullets of one shot stay as the game has them. 0 = the gun's own.
    public int Burst { get; set; }
    // The gun mounts Burst is about. Empty = every gun the state fires.
    public List<int>? BurstGuns { get; set; }
    // Harmless mounts (damage 0 in the game data) this state shoots too, on top of Guns: a dotted line of bullets from the unit to its
    // player. Without this a mount that deals no damage never shoots. It only shoots with a player in its range and arc, and each bullet
    // homes in on that player and ends there (AiTracers; a mount with several bullets per shot flies straight). Empty = none.
    public List<int>? TracerGuns { get; set; }
    // Harmless mounts this state fires as ordinary shots, on top of Guns: warnings and markers the game draws (Kai's seven red circles,
    // kaijuricochet). They follow Always shoots and the range like any gun, and hurt no one. Empty = none.
    public List<int>? HarmlessGuns { get; set; }
    // The guns take turns instead of shooting together (AiGunTurns): one fires its burst, and the next one starts only while
    // that one is cooling down.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OneAtATime { get; set; }
    // With OneAtATime: the longest a gun keeps the turn, in seconds. 0 = its whole burst (a gun that never cools down: 3 s).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float TurnSeconds { get; set; }
    // Each gun waits its mount's start offset (the game's syncOffset) after the state begins, so mounts made to fire one after
    // another (the Time Ghost's ring of wedges) sweep round again instead of going off together: they were all loaded while the
    // state before did not shoot. A gun with no offset is not held back.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Sweep { get; set; }
    // Multiplies the speed of every bullet the unit fires in this state (the game's FieldUpdate field BULLETSPEED: the client flies the shots
    // of the unit with it). 1 = the gun's own. The bullets also go that much farther, as their flight time stays: lower ShotReach to keep the
    // distance. Unset = 1.
    public float? ShotSpeed { get; set; }
    // Multiplies how long every bullet of the unit flies in this state, which is how far it goes (FieldUpdate GUNRANGE). 1 = the gun's own.
    // Unset = 1.
    public float? ShotReach { get; set; }
}

public sealed class AiContact
{
    // The unit blows up (dies without XP or loot) when the player gets this close. 0 = never.
    public float ExplodeRadius { get; set; }
    // For a unit that attacks another unit (the "player" above is then that unit): a pilot this close sets it off as well,
    // without hurting anybody. 0 = pilots do not.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float PilotRadius { get; set; }
}

public sealed partial class AiBehaviorFile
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
    public AiMove? Move { get; set; }
    public AiFire? Fire { get; set; }
    public AiContact? Contact { get; set; }
}
