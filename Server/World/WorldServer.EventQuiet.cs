// Open world: the ground of an event boss that was killed stays clear for a while (world.json > eventBossQuietSeconds, 0 = off), so
// the players can take the loot and leave.
//
// The two zones the boss had while it lived stay: nothing new spawns within bossArenaSafeZone of its ground (ordinary groups, the
// bosses a biome keeps, another event boss, a tutorial target), and ordinary enemies still turn around at bossArenaFleeDistance
// (WorldServer.KeepOut.cs). The ground is its painted arena, or, for a boss with none, a circle around the place it died, as wide as the
// event arena it would have had. World bosses stay at their own arenas, and what the host places by hand is not held back.
// A boss that leaves because nobody killed it holds nothing: no player is near it then.
//
// Not in the original game: an addition of this project.
public static partial class WorldServer
{
    private static void KeepGroundQuiet(Session s, EventBossRun run, WorldSettings settings, double now)
    {
        run.DiedAt = now;
        if (run.Arena == null)
        {
            run.X = run.LastX;
            run.Y = run.LastY;
            run.QuietHalf = EventArenaCells(run.Entry.ArenaSize, settings) * Ground.CellSize / 2f;
        }
        if (settings.EventBossQuietSeconds > 0f) s.QuietGrounds.Add(run);
    }

    // The setting is read each time, so a change in world.json applies to the grounds already held.
    private static void EndQuietGrounds(Session s, WorldSettings settings, double now, Action<string, string> log)
    {
        for (int i = s.QuietGrounds.Count - 1; i >= 0; i--)
        {
            EventBossRun run = s.QuietGrounds[i];
            if (now - run.DiedAt < settings.EventBossQuietSeconds) continue;
            s.QuietGrounds.RemoveAt(i);
            log("WORLD", "[world] enemies may spawn again where event boss " + run.Boss + " (" + run.Zone + ") died");
        }
    }

    // Within "extra" units of the ground of an event boss that died a short while ago.
    private static bool NearQuietGround(Session s, float x, float y, float extra) =>
        s.QuietGrounds.Any(run => run.Near(x, y, extra));
}
