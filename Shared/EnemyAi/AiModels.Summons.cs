using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteambirdsAi;

// The ladder of AiBrainFile.CrowdResistance: players within Radius count, and the highest step they reach gives the share of the damage the
// unit takes (3 players: 0.9, 5: 0.8 ... 36: 0.1 in the original bosses).
public sealed class AiCrowdResistance
{
    // How far a player counts, in game units. 0 = 30, the original's.
    public float Radius { get; set; } = 30f;
    public List<AiCrowdStep>? Steps { get; set; }
}

public sealed class AiCrowdStep
{
    // From this many players on (counting those within Radius)...
    public int Players { get; set; }
    // ...the unit takes this share of each hit (1 = all, 0.1 = a tenth).
    public float DamageTaken { get; set; } = 1f;
}

// One buff a state gives to players when it starts, as the running AI holds it (AiCompiledState.GiveBuffs): the buff and how near a player
// has to be. The file says them as AiStateFile.GiveBuffs and GiveBuffRadius.
public sealed class AiBuffGift
{
    public string Buff { get; set; } = "";
    // Players within this many units of the unit get it. 0 = every player of the room.
    public float Radius { get; set; }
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
