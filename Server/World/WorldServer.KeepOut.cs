using Lidgren.Network;

// Open world: ordinary enemies stay out of the boss fights (world.json > bossArenaFleeDistance; the flight is in Enemies.KeepOut.cs).
//
// A zone exists while its boss is alive: the arena of a world boss, the ground painted under an event boss, or, for an event boss with
// no ground of its own, a circle around the boss wherever it flies (as wide as the event arena it would have had). The zone
// goes with the boss, but that of an event boss that was killed stays for eventBossQuietSeconds (WorldServer.EventQuiet.cs).
public static partial class WorldServer
{
    // Bosses a biome keeps that have no arena of their own and roam the zone of another boss: they and their minions keep out of the
    // boss fights like ordinary enemies. bosstrain01 is Doctor Octo; it and the Jester live in Noble Estates, where the Lobbyist has an arena.
    private static readonly HashSet<string> RoamingBosses = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bosstrain01", "jester" };

    // Called by Tick, after the sites and the event bosses were updated.
    private static void UpdateKeepOut(Session s)
    {
        NetConnection? handle = Connected(s).FirstOrDefault();
        if (handle == null || s.Map == null) return;
        WorldSettings settings = WorldSettingsFile.Current;
        var zones = new List<Enemies.KeepOutZone>();
        var exempt = new HashSet<string>(StringComparer.Ordinal);
        var roaming = new HashSet<string>(StringComparer.Ordinal);
        if (settings.BossArenaFleeDistance > 0f)
        {
            foreach (Site site in s.Sites)
            {
                if (!site.Active || site.Kept.Length == 0) continue;
                // One the host gave an arena (bossArenaBosses) stays in it.
                if (site.Arena.Length == 0 && RoamingBosses.Contains(site.Kept))
                {
                    roaming.Add("site:" + site.Index);
                    continue;
                }
                // The other units a biome keeps (the world bosses, the Five Star, the train) are not ordinary enemies.
                exempt.Add("site:" + site.Index);
                if (site.Arena.Length == 0 || !Enemies.IsAlive(handle, site.LeaderId)) continue;
                WorldArenas.Arena? arena = WorldArenas.At(s.Map, site.X, site.Y);
                if (arena != null) zones.Add(new Enemies.KeepOutZone(arena.X, arena.Y, arena.Contains));
            }
            foreach (EventBossRun run in s.EventBosses)
            {
                if (!Enemies.GetPosition(handle, run.LeaderId, out float x, out float y)) continue;
                if (run.Arena is EventArena own)
                {
                    Ground.ToWorld(own.A0 + own.Cells / 2f, own.B0 + own.Cells / 2f, out float cx, out float cy);
                    zones.Add(new Enemies.KeepOutZone(cx, cy, run.Near));
                    continue;
                }
                float half = EventArenaCells(run.Entry.ArenaSize, settings) * Ground.CellSize / 2f;
                zones.Add(new Enemies.KeepOutZone(x, y, (px, py, extra) =>
                    (px - x) * (px - x) + (py - y) * (py - y) < (half + extra) * (half + extra)));
            }
            foreach (EventBossRun run in s.QuietGrounds)
            {
                float cx = run.X, cy = run.Y;
                if (run.Arena is EventArena own) Ground.ToWorld(own.A0 + own.Cells / 2f, own.B0 + own.Cells / 2f, out cx, out cy);
                zones.Add(new Enemies.KeepOutZone(cx, cy, run.Near));
            }
        }
        Enemies.SetKeepOut(handle, zones, settings.BossArenaFleeDistance, exempt, roaming, settings.Enemies.WakeRadius);
    }
}
