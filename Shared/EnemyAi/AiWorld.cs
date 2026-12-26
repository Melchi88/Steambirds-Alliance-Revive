namespace SteambirdsAi;

// The AI's view of the world around one unit, beyond the player: named markers, messages between units, the units that are near, and
// the unit's family (the units it summoned and the one that summoned it). The server (Enemies.World.cs) and the simulator
// (AiSimUnit.World.cs) each implement it, so the same AiRuntime code runs in both. A brain that uses none of this (AiBrain.NeedsWorld
// false) is given no view at all and pays nothing. docs\enemy-ai.md ("World awareness") says what each part is for.

// Which units of the family tree a count or a kill is about.
public enum AiKin
{
    // The units this one summoned.
    Children,
    // The units it summoned, the ones they summoned, and so on.
    Descendants,
    // Everything that came from the same first unit as this one (its summoner, the other summons, the summons of those), not itself.
    Family
}

public interface IAiWorldView
{
    // The markers of the unit's room or of the open world; null until some unit has set one.
    AiMarkers? Markers { get; }
    // The markers, made when nobody has set one yet (a setMarker needs somewhere to write).
    AiMarkers CreateMarkers();
    // Tells one unit of this room or world from another: what a "$" in a marker name stands for.
    int OwnerKey { get; }
    // The words other units sent this one (they wait AiInbox.Lifetime seconds); null until the first arrives.
    AiInbox? Inbox { get; }
    // How many other live units are within "radius" of this one, stopping to count at "stopAt" (the caller only needs to know if there are
    // that many). Unit empty = any kind. allies true = only units on the unit's own side (every enemy unit is an ally of the others).
    // Units the game marks "not visible to AI" are never seen.
    // countable true = only units the game counts as kills (not chests, markers, hazards and props).
    int CountNear(string unit, float radius, bool allies, int stopAt, bool countable);
    // How many live units of the family tree there are (unit empty = any kind; countable true = only those the game counts as kills).
    int CountKin(AiKin kin, string unit, bool countable);
    // How many live players within "radius" of this unit carry a buff of the game (buff empty = any buff; the ids the admin command /buffs
    // lists), stopping to count at "stopAt".
    int CountBuffedPlayers(string buff, float radius, int stopAt);
    // Delivers a word. "to" is one of AiCatalog.MessageTargets; radius is read by near (and by room in the open world).
    void Send(string word, string to, float radius, string unit);
    // Removes the units of the family tree: they vanish, with no explosion, XP or loot.
    void Kill(AiKin kin);
}

// Named points of the world (the original SetMarker). A marker has a name, a place and, optionally, a time it lasts. Several units may
// set the same name: the nearest one counts. The name "_HOME_" is not stored: it is each unit's own birth place, always there.
// Names are compared without case. A "$" in a name stands for the unit's own key (AiMarkers.Name), which makes a marker only that unit
// sets and reads: "shielded_$". One store per room or open world, made on the first marker.
public sealed class AiMarkers
{
    public const string Home = "_HOME_";

    private struct Mark
    {
        public int Owner;
        public float X, Y;
        public double Until;
    }

    private readonly Dictionary<string, List<Mark>> byName = new Dictionary<string, List<Mark>>(StringComparer.OrdinalIgnoreCase);

    public int Count { get; private set; }

    public static bool IsHome(string name) => string.Equals(name, Home, StringComparison.OrdinalIgnoreCase);

    // The name a unit with this key uses: the "$" replaced by the key.
    public static string Name(string name, int owner) => name.IndexOf('$') < 0 ? name : name.Replace("$", owner.ToString(System.Globalization.CultureInfo.InvariantCulture));

    // until = AiMarkers.Forever lasts until it is removed; otherwise it is the time (the AiSense clock) it goes at.
    public const double Forever = double.MaxValue;

    public void Set(string name, int owner, float x, float y, double until)
    {
        if (name.Length == 0 || IsHome(name)) return;
        if (!byName.TryGetValue(name, out List<Mark>? list))
        {
            list = new List<Mark>(1);
            byName[name] = list;
        }
        var mark = new Mark { Owner = owner, X = x, Y = y, Until = until };
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Owner != owner) continue;
            list[i] = mark;
            return;
        }
        list.Add(mark);
        Count++;
    }

    // Takes away every marker of that name, whoever set it. True when there was one.
    public bool Remove(string name)
    {
        if (!byName.TryGetValue(name, out List<Mark>? list) || list.Count == 0) return false;
        Count -= list.Count;
        list.Clear();
        return true;
    }

    // A unit is gone: its markers go with it.
    public void RemoveOwnedBy(int owner)
    {
        if (Count == 0) return;
        foreach (List<Mark> list in byName.Values)
            Count -= list.RemoveAll(m => m.Owner == owner);
    }

    // The nearest marker of that name to (x, y) that has not run out; false when there is none. The name is already resolved ("$").
    public bool Nearest(string name, float x, float y, double now, out float markerX, out float markerY, out float distance)
    {
        markerX = markerY = 0f;
        distance = float.MaxValue;
        if (Count == 0 || !byName.TryGetValue(name, out List<Mark>? list)) return false;
        bool found = false;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            Mark m = list[i];
            if (m.Until < now)
            {
                list.RemoveAt(i);
                Count--;
                continue;
            }
            float dx = m.X - x, dy = m.Y - y;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d >= distance) continue;
            distance = d;
            markerX = m.X;
            markerY = m.Y;
            found = true;
        }
        return found;
    }

    // Every marker, for the simulator's drawing.
    public void Snapshot(List<AiMarkerPoint> into, double now)
    {
        into.Clear();
        foreach (KeyValuePair<string, List<Mark>> pair in byName)
            foreach (Mark m in pair.Value)
                if (m.Until >= now) into.Add(new AiMarkerPoint(pair.Key, m.X, m.Y));
    }
}

public readonly record struct AiMarkerPoint(string Name, float X, float Y);

// The words other units sent one unit (the original Send events). A word waits for the unit for AiInbox.Lifetime seconds, or until a
// transition that hears it uses it up, and at most 16 are kept, so a unit that never listens costs a few bytes.
public sealed class AiInbox
{
    private const int Capacity = 16;
    // Seconds a word waits. A unit busy in a state that does not listen still hears it when it gets to one that does, within this time.
    public const double Lifetime = 5.0;
    private readonly List<string> words = new List<string>(2);
    private readonly List<double> times = new List<double>(2);

    public int Count => words.Count;

    public void Add(string word, double now)
    {
        for (int i = 0; i < words.Count; i++)
        {
            if (!string.Equals(words[i], word, StringComparison.OrdinalIgnoreCase)) continue;
            times[i] = now;
            return;
        }
        if (words.Count >= Capacity)
        {
            words.RemoveAt(0);
            times.RemoveAt(0);
        }
        words.Add(word);
        times.Add(now);
    }

    // The word came in within the last Lifetime seconds.
    public bool Heard(string word, double now)
    {
        for (int i = 0; i < words.Count; i++)
            if (now - times[i] <= Lifetime && string.Equals(words[i], word, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // A transition used the word: it is gone.
    public void Consume(string word)
    {
        for (int i = words.Count - 1; i >= 0; i--)
        {
            if (!string.Equals(words[i], word, StringComparison.OrdinalIgnoreCase)) continue;
            words.RemoveAt(i);
            times.RemoveAt(i);
        }
    }
}
