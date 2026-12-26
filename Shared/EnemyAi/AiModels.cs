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

public sealed class AiMove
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

public sealed class AiBehaviorFile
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

public sealed class AiCondition
{
    public string Type { get; set; } = "always";
    public float Value { get; set; }
    // timeInState: the time is random between value and max.
    public float? Max { get; set; }
    // summonsAtMost and summonInState: only the summons of this unit name. Empty = every summon.
    public string Unit { get; set; } = "";
    // summonsAtMost: count only the summons with this role (a formation piece or a summon line). Empty = every role.
    public string Role { get; set; } = "";
    // summonerInState: the id of the state the summoner has to be in. summonInState: the one a summon has to be in. visited: the state of this AI that must have started before.
    // Empty never matches.
    public string State { get; set; } = "";
    // signaled: the word the unit's formation has to be telling it (a signal link). Empty never matches.
    public string Signal { get; set; } = "";
    // The condition is true when it is NOT met.
    public bool Not { get; set; }
}

// One line of a state's "summons" list. The old summon/summonCount fields are the same thing as a list of one.
public sealed class AiSummonEntry
{
    public string Id { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Ai { get; set; } = "";
    public string Role { get; set; } = "";
    // behind, front, left, right, ring (RingSlots), here, near (a random point within Distance, most of them close to the summoner),
    // random (a random point within Distance, spread evenly over the circle),
    // point:<formation>/<point>,
    // or member:<id> (the units take the places of a summoned piece of the leader's formation, see FormationMember.Summoned;
    // the unit may then be left empty: the piece names it). AiCatalog.SummonPlaces describes each one.
    public string Place { get; set; } = "behind";
    // point:<formation>/<point>: where a thrown unit (the toss move) lands, measured from the summoner as it is at the moment
    // of the summon. Empty = no spot.
    public string To { get; set; } = "";
    public int Count { get; set; } = 1;
    public float Every { get; set; }
    public int Max { get; set; }
    public float Distance { get; set; } = 5f;
    // ring: where slot 0 sits, in degrees on the map (0 = up the map, clockwise).
    public float Angle { get; set; }
    // ring: Angle counts from the summoner's nose instead of from the top of the map, so the slots turn with it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Relative { get; set; }
    // The line only summons while the nearest player is between these angles from the summoner's nose (degrees, clockwise, -180 to
    // 180; From above To wraps behind it). 0 and 0 = any side.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float ArcFrom { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float ArcTo { get; set; }
    // The line only summons while that player is this close (0 = any distance). A due line waits for both.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Within { get; set; }
    // Which way the summoned units point (see FacingRot): empty (the unit's own default), same, away, toward or map.
    public string Facing { get; set; } = "";
    // Degrees added to Facing (turned clockwise); with map it is the heading itself, 0 = up the map.
    public float Turn { get; set; }
    // front, behind, left and right: degrees between two units of one summon, fanned out evenly around that side (0 = 40).
    // Four at 60 make a half circle (Kai's hands, from 90 degrees left of where it faces to 90 degrees right).
    public float Gap { get; set; }
    // Empty or "timer": when the state starts, then every "every" seconds. "corner": once each time a steps move
    // finishes a straight step (the Zookeeper's mine, left at the turn).
    public string On { get; set; } = "";
    // When true, leaving the state and coming back does not summon at once and does not start "every" over.
    // The next summon stays at the time already chosen, and time spent outside the state still counts.
    // The first time the state starts, the line still summons at once. False: every entry summons at once.
    public bool KeepTimer { get; set; }
    // A name: lines of any state with the same name share one timer, so "every" goes on counting while the unit moves from state to state
    // (Kai's small bubbles, every 8 seconds whatever it fires). Only the first of those states to start summons at once. Empty = the
    // line's own timer. KeepTimer is not read then.
    public string Timer { get; set; } = "";
    // Seconds after the state starts before the line's first summon, instead of at once (0 = at once). Each time the state starts
    // the wait starts over. With a Timer name the wait is that timer's, so lines with the same name in the states that follow summon
    // when it runs out (Kai's spear missiles, 10 seconds into its upgraded Hydrosphere whatever it is doing then).
    public float Delay { get; set; }
    // True: "every" counts from the moment the last live unit of this line (its unit and role) is gone, not from the last summon,
    // so the line summons again that many seconds after its units die or blow up (Kai's spear missiles, 10 seconds after they
    // explode). Read only with Every above 0.
    public bool AfterGone { get; set; }

    // The line waits for the nearest player to be somewhere (ArcFrom, ArcTo, Within).
    [JsonIgnore]
    public bool NeedsPlayer => Within > 0f || ArcFrom != 0f || ArcTo != 0f;

    // Whether a player "distance" away, "bearing" degrees from the summoner's nose, lets the line summon.
    public bool PlayerFits(float distance, float bearing)
    {
        if (Within > 0f && distance > Within) return false;
        if (ArcFrom == 0f && ArcTo == 0f) return true;
        return ArcFrom <= ArcTo ? bearing >= ArcFrom && bearing <= ArcTo : bearing >= ArcFrom || bearing <= ArcTo;
    }

    public const string MemberPrefix = "member:";

    public static bool IsMemberPlace(string? place) =>
        place != null && place.TrimStart().StartsWith(MemberPrefix, StringComparison.OrdinalIgnoreCase);

    // A summon line that fires when a steps move reaches a corner, not on the state's timer.
    public static bool IsCorner(string? on) =>
        on != null && on.Trim().Equals("corner", StringComparison.OrdinalIgnoreCase);

    // Left where the summoner is standing, facing up the map, so a fixed gun keeps the pattern it was built with.
    public static bool IsHere(string? place) =>
        place != null && place.Trim().Equals("here", StringComparison.OrdinalIgnoreCase);

    // A random point within Distance of the summoner. Distance 0 stays on the summoner.
    public static bool IsNear(string? place) =>
        place != null && place.Trim().Equals("near", StringComparison.OrdinalIgnoreCase);

    // The distance a line really uses: 0 means DefaultDistance, except for "near", where 0 stays on the summoner.
    public static float LineDistance(string? place, float distance) =>
        distance > 0f ? distance : IsNear(place) ? 0f : DefaultDistance;

    // A random point within Distance of the summoner, spread evenly over the whole circle (near gathers them close to the center).
    // Distance 0 means 5, as for the places on a side.
    public static bool IsRandom(string? place) =>
        place != null && place.Trim().Equals("random", StringComparison.OrdinalIgnoreCase);

    // On a circle of radius Distance around the summoner, on fixed slots: the circle is cut into "At most alive" equal slots (or into
    // Amount slots when that is 0) and each new unit takes the first slot no live unit of the line holds. "around" is the old name.
    public static bool IsRing(string? place)
    {
        string? p = place?.Trim();
        return p != null && (p.Equals("ring", StringComparison.OrdinalIgnoreCase) || p.Equals("around", StringComparison.OrdinalIgnoreCase));
    }

    // How many slots the ring has: At most alive, but never fewer than the units one summon makes.
    public static int RingSlots(int max, int count) => Math.Max(1, Math.Max(max, count));

    // The first slot that is not taken (the slot of a live unit of the line, or one of this summon's own units). When every slot is
    // taken (the cap was met another way) the units stack on slot (index mod slots).
    public static int PickRingSlot(int slots, Func<int, bool> taken, int index)
    {
        for (int slot = 0; slot < slots; slot++)
            if (!taken(slot)) return slot;
        return ((index % slots) + slots) % slots;
    }

    // front, behind, left and right: the heading from the summoner to unit "index" of "count", on the map (0 = up, clockwise).
    // The units fan out "gap" degrees apart (0 = 40) around that side of the summoner, which faces "rot".
    public static float SideAngle(string place, float rot, int index, int count, float gap)
    {
        float step = gap > 0f ? gap : 40f;
        float fan = count <= 1 ? 0f : (index - (count - 1) * 0.5f) * step;
        return place switch
        {
            "front" => rot + fan,
            "left" => rot - 90f + fan,
            "right" => rot + 90f + fan,
            _ => rot + 180f + fan
        };
    }

    // The angle of a slot on the map (0 = up, clockwise): Angle is where slot 0 sits.
    public static float RingAngle(float start, int slot, int slots) => start + slot * 360f / Math.Max(1, slots);

    public const string FacingSame = "same", FacingAway = "away", FacingToward = "toward", FacingMap = "map";

    public static bool IsFacing(string? facing) =>
        facing != null && (facing.Trim().Equals(FacingSame, StringComparison.OrdinalIgnoreCase) ||
                           facing.Trim().Equals(FacingAway, StringComparison.OrdinalIgnoreCase) ||
                           facing.Trim().Equals(FacingToward, StringComparison.OrdinalIgnoreCase) ||
                           facing.Trim().Equals(FacingMap, StringComparison.OrdinalIgnoreCase));

    // The heading a summoned unit is born with, or null when the line leaves it to the unit's own default (it faces the player, or up
    // the map for a fixed pattern). same: the summoner's heading. away / toward: from / to the summoner (a unit on the summoner has no
    // direction, so it takes the summoner's heading). map: Turn itself, 0 = up. Turn is added to the first three.
    public static float? FacingRot(string? facing, float turn, float summonerRot, float summonerX, float summonerY, float x, float y)
    {
        string f = (facing ?? "").Trim().ToLowerInvariant();
        float basis;
        bool apart = Math.Abs(x - summonerX) + Math.Abs(y - summonerY) > 0.01f;
        switch (f)
        {
            case FacingSame: basis = summonerRot; break;
            case FacingAway: basis = apart ? AiMath.Heading(summonerX, summonerY, x, y) : summonerRot; break;
            case FacingToward: basis = apart ? AiMath.Heading(x, y, summonerX, summonerY) : summonerRot; break;
            case FacingMap: basis = 0f; break;
            default: return null;
        }
        return AiMath.NormalizeAngle(basis + turn);
    }

    // The radius of a random place: 0 is 5, like the places on a side.
    public const float DefaultDistance = 5f;

    // A random direction and a distance from 0 up to radius.
    public static void Scatter(float x, float y, float radius, Random rng, out float ox, out float oy)
    {
        if (radius <= 0f)
        {
            ox = x;
            oy = y;
            return;
        }
        double ang = rng.NextDouble() * Math.PI * 2.0;
        double dist = radius * rng.NextDouble();
        ox = x + (float)(Math.Sin(ang) * dist);
        oy = y + (float)(Math.Cos(ang) * dist);
    }

    // A random point inside the circle, every part of it as likely as any other (the square root keeps the outer ring from being
    // emptier than the middle, which Scatter is on purpose).
    public static void Spread(float x, float y, float radius, Random rng, out float ox, out float oy)
    {
        float r = radius > 0f ? radius : DefaultDistance;
        double ang = rng.NextDouble() * Math.PI * 2.0;
        double dist = r * Math.Sqrt(rng.NextDouble());
        ox = x + (float)(Math.Sin(ang) * dist);
        oy = y + (float)(Math.Cos(ang) * dist);
    }
}

// One line of an AI's "deathSummons": units left where the unit dies. The fields mean what they mean in a summon line; a missing
// place is "here" (the spot of the death, facing up the map), not "behind".
public sealed class AiDeathSummon
{
    public string Unit { get; set; } = "";
    public string Ai { get; set; } = "";
    public string Place { get; set; } = "here";
    public int Count { get; set; } = 1;
    public float Distance { get; set; } = 5f;
    public float Angle { get; set; }
    public string Facing { get; set; } = "";
    public float Turn { get; set; }
}

public sealed class AiTransition
{
    public string To { get; set; } = "";
    // Every condition must be true (AND). For OR, write two transitions. No conditions = always.
    public List<AiCondition>? When { get; set; }
}

public sealed class AiStateFile
{
    public string Id { get; set; } = "";
    // A behavior file. When empty the state uses its own move / fire / contact.
    public string? Behavior { get; set; }
    public AiMove? Move { get; set; }
    public AiFire? Fire { get; set; }
    public AiContact? Contact { get; set; }
    // The unit blows up when it enters the state (a fuse).
    public bool SelfDestruct { get; set; }
    // With SelfDestruct: the blast also destroys every unit of this name whose center is within BlastRadius of this one (Kai's Hydrosphere,
    // by a Timed Bomb the player led into it). No XP and no loot. Empty = the blast destroys nothing else.
    public string? BlastKills { get; set; }
    public float BlastRadius { get; set; }
    // With SelfDestruct: the unit blows up without firing its DeathGuns (a missile that hits one of the boss's orbs: the explosion, not the
    // spiral of bullets).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NoDeathGuns { get; set; }
    // The unit stays on one player while the state lasts, even when another one comes closer. The player is the one who made the state
    // start: a transition into this state tries every live player, the nearest first, and one player has to meet all its player
    // conditions. When that player falls or leaves, the unit sees no player for one tick (a "hasTarget" not transition fires) and, when
    // it is still in the state, locks on the nearest one. Off = the unit looks at the nearest player, whoever that is.
    public bool LockTarget { get; set; }
    // The unit itself vanishes when it enters the state, before it shoots: no explosion, no XP, no loot, no wreck, and no death guns or
    // death summons; a leader takes its formation along, and in a dungeon it is not a kill (a unit that flew off the map, Kai's small
    // bubbles at the end of their chase).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Despawn { get; set; }
    // The units this one summoned (any state, any line), and that are still alive, vanish when the state starts, shielded or not: no
    // explosion, no XP, no loot, and no death guns or death summons. Many explosions and bullet rings at once cost the players their
    // frame rate. Summons of the same state come after, and the ones that go do not count for its caps (the Slave Driver's workers
    // before it runs away, Kai when its Hydrosphere breaks).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DespawnSummons { get; set; }
    // With DespawnSummons: only the summons of this unit go (the summon line's "unit", case ignored); the others stay, the shots a boss
    // summons as units among them (Jinn's minions go at each change of phase, his Infernos fly on). Empty = every summon goes.
    public string? DespawnSummonsUnit { get; set; }
    // Health the unit gets back when the state starts, as a fraction of its maximum (1 = all of it). 0 = none.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Heal { get; set; }
    // Chat message shown when the state starts.
    public string? Message { get; set; }
    // Speech bubble (a bark key of the client) when the state starts.
    public string? Bark { get; set; }
    // Who says Bark: another live unit this unit's summoner summoned, by unit name (one of Kai's orbs that gets back to it is announced by
    // the Shielded Sphere). Empty = the unit itself. Nobody of that name alive = the line is not said.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BarkBy { get; set; }
    // Icon over the unit's head when the state starts, for the few seconds the game gives it: a quick chat of the client
    // (configBinary "quick_chat", AiCatalog.Emotes), sent as ClientProximityChat from the unit. "Enemy_Exclamation" is the red
    // "!" the original enemies showed when they noticed a player (the Loose Bomb of the Bomb Factory).
    public string? Emote { get; set; }

    // Summons units of this type when the state starts. A "summons" list replaces these four fields.
    public string? Summon { get; set; }
    public int SummonCount { get; set; } = 1;
    public float SummonEvery { get; set; }
    public int SummonMax { get; set; }
    public string? SummonAi { get; set; }
    public string? SummonRole { get; set; }
    public string? SummonPlace { get; set; }
    // Null (not written) is the default distance, so it is not taken for the 0 of "near".
    public float? SummonDistance { get; set; }
    public string? SummonFacing { get; set; }
    public float SummonTurn { get; set; }
    public float SummonAngle { get; set; }
    // Empty or "timer": the line above. "corner": when a steps move finishes a straight step.
    public string? SummonOn { get; set; }
    // Same as a summon line's keepTimer: leaving the state and coming back does not start summonEvery over.
    public bool SummonKeepTimer { get; set; }
    // Several lines: a phase can call different units, each with its own cap, AI and place.
    public List<AiSummonEntry>? Summons { get; set; }

    // The unit turns into another game unit when the state starts: a new body and a new look (the small Pufferfish swells into the
    // big one). It keeps its place, heading, health fraction, group and summoner; the new unit runs BecomesAi (empty = the AI its type
    // names) from state BecomesState (empty = that AI's first state). In the FIRST state of an AI it is a birth instead: the unit is
    // born as the other one and nobody ever sees this one (the open world's Pufferfish is born small this way).
    public string? Becomes { get; set; }
    public string? BecomesAi { get; set; }
    public string? BecomesState { get; set; }

    // The unit ignores damage in this state: for ShieldSeconds, or the whole state when it is 0.
    public bool Shield { get; set; }
    public float ShieldSeconds { get; set; }
    // Visual effect (a statefulEffects name) shown while the shield lasts. Empty = "tankShield".
    public string? ShieldEffect { get; set; }

    // Visual effect (a statefulEffects name) the unit shows from this state on. Empty = keeps the one it has.
    public string? Effect { get; set; }
    // A second visual effect, shown together with Effect and with the look of a shield (the client has two slots for them). Empty = keeps
    // the one it has.
    public string? Effect2 { get; set; }
    // The state takes off the visual effects the unit has (an Effect or an Effect2 of the same state wins).
    public bool ClearEffect { get; set; }
    // Short effect (an instantEffects name of the client, such as dangerCircle_2: the red striped circle of a blast about to happen)
    // played on the unit when the state starts and again every WarningEvery seconds while it lasts (0 = once).
    public string? Warning { get; set; }
    public float WarningEvery { get; set; } = 1f;
    // When the warning plays again (AiCatalog.WarningTimes): empty = every WarningEvery seconds; "corner" = each time a path reaches a point,
    // a zigzag dash ends or a steps move ends a straight step, instead of on a timer (the dash sound of Kai at each red circle).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WarningOn { get; set; }
    // Engine plume while this state lasts: "darkSmoke" or "darkSmokeSlow" (EngineTrails). Empty = none.
    // The game hangs these on some units for their whole life (particlePositions). A state plays one on any unit,
    // and only while the state lasts (the Rhino's dash).
    public string? Trail { get; set; }
    // Turns the homing bullets "on" or "off" from this state on (empty = keeps what the unit has).
    public string? Homing { get; set; }

    // Where the state is drawn in the launcher's graph view (editor only, the server ignores it).
    public float? GraphX { get; set; }
    public float? GraphY { get; set; }
    // Checked in order, every tick: the first one whose conditions are all true wins.
    public List<AiTransition>? Transitions { get; set; }
}

public sealed class AiBrainFile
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
        return JsonSerializer.Deserialize<AiBehaviorFile>(text, Options) ?? throw new JsonException("empty file");
    }

    public static AiBrainFile ParseBrain(string text)
    {
        return JsonSerializer.Deserialize<AiBrainFile>(text, Options) ?? throw new JsonException("empty file");
    }
}
