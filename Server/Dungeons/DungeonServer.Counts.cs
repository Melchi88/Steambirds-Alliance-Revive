using Lidgren.Network;

// The players in the running instance of each dungeon type, for the live counts of the portals (Network\PortalCounts.cs).
public static partial class DungeonServer
{
    private static double nextCountPublish;

    // Called from the dungeon loop; once a second.
    public static void PublishCounts(double now)
    {
        if (now < nextCountPublish) return;
        nextCountPublish = now + 1.0;
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        lock (Game.Lock)
        {
            // The number on a portal is the pilots of the run a newcomer would join (none when the run is full or past its join window).
            foreach (Session s in sessions.Values.Distinct())
            {
                if (counts.ContainsKey(s.Entry.Type)) continue;
                counts[s.Entry.Type] = JoinableRun(null, s.Entry, now, out int players, out _) != null ? players : 0;
            }
        }
        PortalCounts.PublishDungeons(counts);
    }
}
