// The checkpoints of a procedural dungeon count by room: a plane that flies into the area of a checkpoint has reached it. Each
// player keeps the last checkpoint he reached; the checkpoint the whole session uses (where everybody is born again, what /room
// shows) is the most advanced of those of the players that are in the instance now, so it goes back when the ones that were
// ahead leave or fall back. Kept apart, free of any session, so it can be tested on its own.
public static class ZoneCheckpoints
{
    // The checkpoint whose area the point is in (the most advanced if it is in several), or -1.
    public static int ZoneAt(IReadOnlyList<Maps.Checkpoint> points, float pa, float pb)
    {
        int best = -1;
        for (int i = 0; i < points.Count; i++)
        {
            if (!points[i].HasZones || !points[i].Inside(pa, pb)) continue;
            if (best < 0 || points[i].Rank > points[best].Rank) best = i;
        }
        return best;
    }

    // The most advanced of the checkpoints the players reached last (a later one wins a tie of rank); 0 when there is none.
    public static int MostAdvanced(IReadOnlyList<Maps.Checkpoint> points, IEnumerable<int> reachedLast)
    {
        int best = -1;
        foreach (int i in reachedLast)
        {
            if (i < 0 || i >= points.Count) continue;
            if (best < 0 || points[i].Rank > points[best].Rank) best = i;
        }
        return best < 0 ? 0 : best;
    }

    // The checkpoint of a room by what a player typed: its label ("5", "5b2"), a whole number (that route room), or part of the name.
    public static int Find(IReadOnlyList<Maps.Checkpoint> points, string text)
    {
        text = text.Trim();
        for (int i = 0; i < points.Count; i++)
        {
            if (points[i].Label.Length > 0 && string.Equals(points[i].Label, text, StringComparison.OrdinalIgnoreCase)) return i;
        }
        for (int i = 0; i < points.Count; i++)
        {
            if (points[i].Name.Contains(text, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }
}
