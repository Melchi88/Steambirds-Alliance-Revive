using Lidgren.Network;
using SteambirdsAi;

// Open world: the regions the player flies over and the enemies of the spawn sites.
//
// Reconstruction: the original server decided by its own rules (named_spawn_rules, empty in the client) where and when each
// enemy appeared. Here the land has "spawn sites" on a jittered grid; a site gets its enemies when a player comes within
// spawnRadius, they sleep until a player is within wakeRadius, and they are taken away when every player is farther than
// despawnRadius. After the enemies of a site die it waits the region's secondsPerStandardEnemyIn10x10 (from the game's config)
// times the enemies it had, times respawnScale of world.json. enemies.density packs the sites (twice as many at 2) and gives
// each player their own alive count (maxAlive times the density) instead of one cap for the whole world.
public static partial class WorldServer
{
    private sealed class Site
    {
        public int Index;
        public float X, Y;
        public WorldData.Region Region = null!;
        public bool Active;
        public double ReadyAt;
        public int LastCount;
        public readonly List<int> Units = new List<int>();
        // A unit this site was created to keep in the biome (WorldBiomeMinimum). Empty = an ordinary group.
        // When that leader dies, the pieces that came with it are removed and the site rests.
        public string Kept = "";
        // The formation id that kept leader was born with (empty = the AI or the unit binding decided).
        public string KeptFormation = "";
        public int LeaderId;
        // The boss unit whose arena this site is (the center of a WorldArenas arena). Empty = an ordinary site. An arena site is
        // only used by that boss, and the boss of an arena only spawns there.
        public string Arena = "";
    }

    private static void BuildSites(Session s, WorldSettings settings)
    {
        s.Sites.Clear();
        foreach (PictureSite site in PictureSites(s.Map!, s.Seed, settings))
            s.Sites.Add(new Site { Index = s.Sites.Count, X = site.X, Y = site.Y, Region = site.Region, Arena = site.Arena });
    }

    // One spawn site of the picture: an ordinary site, or the center of a boss arena (Arena is the boss unit).
    internal readonly record struct PictureSite(float X, float Y, WorldData.Region Region, string Arena);

    // The same sites BuildSites keeps, so a preview (WorldPreview) draws what the server will build from this seed.
    internal static List<PictureSite> PictureSites(WorldMap map, int seed, WorldSettings settings)
    {
        var list = new List<PictureSite>();
        var rng = new Random(seed ^ 0x5174);
        float spacing = SteambirdsShared.WorldEnemyDensity.SpacingTiles(settings.Enemies.SiteSpacingTiles, settings.Enemies.Density);
        float clearRadius = settings.Spawn.SafeZoneRadius;
        int steps = (int)(map.Half / spacing) + 1;
        for (int n = -steps; n <= steps; n++)
        {
            for (int m = -steps; m <= steps; m++)
            {
                float a = (n + 0.15f + 0.7f * (float)rng.NextDouble()) * spacing;
                float b = (m + 0.15f + 0.7f * (float)rng.NextDouble()) * spacing;
                Ground.ToWorld(a, b, out float x, out float y);
                WorldData.Region? region = map.RegionOfPoint(x, y);
                if (region == null) continue;
                (int ta, int tb) = WorldMap.TileOf(x, y);
                if (!map.InWorld[ta + map.Half, tb + map.Half]) continue;
                float dx = x - map.SpawnX, dy = y - map.SpawnY;
                if (dx * dx + dy * dy < clearRadius * clearRadius) continue;
                if (!map.IsOpenLand(x, y, 6f)) continue;
                // No ordinary enemies inside a boss arena (the game's boss regions spawn none) or in the safe zone around it.
                if (WorldArenas.At(map, x, y, settings.BossArenaSafeZone) != null) continue;
                // A region with no enemies still gets its sites: the host may add enemies to its list (world-enemies.json) later.
                list.Add(new PictureSite(x, y, region, ""));
            }
        }
        foreach (WorldArenas.Arena arena in map.Arenas)
            list.Add(new PictureSite(arena.X, arena.Y, arena.Region, arena.Unit));
        return list;
    }

    // ================================================================== tick

    private static void Tick(Session s, double now, Action<string, string> log)
    {
        // Players that must go back.
        foreach (KeyValuePair<long, double> pair in s.Returns.ToList())
        {
            if (now < pair.Value) continue;
            s.Returns.Remove(pair.Key);
            NetConnection? who = s.Members.FirstOrDefault(c => c.RemoteUniqueIdentifier == pair.Key);
            if (who != null && ReturnToNexus != null) ReturnToNexus(s.Server, who, "[world] the world could not keep the player");
        }
        if (s.Map == null) return;

        // How far a client sees enemies (a change in world.json applies at once).
        Enemies.SetViewRadius(Role, WorldSettingsFile.Current.Enemies.ViewRadius);

        List<(NetConnection Connection, float X, float Y)> players = Players(s);
        UpdateRegions(s, players);
        if (WorldSettingsFile.Current.Enemies.Enabled)
        {
            UpdateSites(s, players, now, log);
            UpdateGuidance(s, players, now, log);
        }
        UpdateCarriers(s, players, now, log);
        UpdateEventBosses(s, players, now, log);
        UpdateKeepOut(s);
        UpdateCampaign(s, players, now, log);
        UpdateMeowza(s, now);
        UpdateIslandTimer(s, now, log);
        WriteLive(s, now);
    }

    // Tells each player the name of the region under their plane when it changes.
    private static void UpdateRegions(Session s, List<(NetConnection Connection, float X, float Y)> players)
    {
        foreach ((NetConnection connection, float x, float y) in players)
        {
            WorldData.Region? region = s.Map!.RegionOfPoint(x, y);
            if (region == null) continue;   // over water or a canyon: the last region stays
            long peer = connection.RemoteUniqueIdentifier;
            if (s.RegionShown.TryGetValue(peer, out string? shown) && shown == region.Base) continue;
            s.RegionShown[peer] = region.Base;
            WorldObjects.SendSubterritoryName(s.Server, connection, region.Base);
        }
    }

    private static void UpdateSites(Session s, List<(NetConnection Connection, float X, float Y)> players, double now,
        Action<string, string> log)
    {
        NetConnection? handle = Connected(s).FirstOrDefault();
        if (handle == null) return;
        WorldSettings.EnemySettings settings = WorldSettingsFile.Current.Enemies;
        float spawn2 = settings.SpawnRadius * settings.SpawnRadius;
        float despawn2 = settings.DespawnRadius * settings.DespawnRadius;

        foreach (Site site in s.Sites)
        {
            if (!site.Active) continue;
            float nearest2 = NearestSquared(site, players);
            site.Units.RemoveAll(id => !Enemies.IsAlive(handle, id));
            // A kept group ends with its leader (the Five Star's stars, the train's cars). The site then rests.
            if (site.Kept.Length > 0 && site.LeaderId != 0 && !Enemies.IsAlive(handle, site.LeaderId))
            {
                GuardKilled(s, site.Region.Name, site.Kept, now, log);
                foreach (int id in site.Units) Enemies.RemoveUnit(handle, id, false, now);
                site.Units.Clear();
            }
            if (site.Units.Count == 0)
            {
                // Everybody of the group died: the site rests before it spawns again.
                site.Active = false;
                site.Kept = "";
                site.KeptFormation = "";
                site.LeaderId = 0;
                s.Kills++;
                site.ReadyAt = now + Math.Max(5.0, site.Region.SecondsPerStandardEnemyIn10x10 * Math.Max(1, site.LastCount) * settings.RespawnScale);
            }
            // A group with the unit a quest pointer shows stays where it is (WorldServer.Guidance.cs).
            else if (nearest2 > despawn2 && !site.Units.Any(id => Enemies.IsGuidanceTarget(handle, id)))
            {
                ClearSite(s, handle, site, now);
            }
        }

        // Summons left without their summoner, far from everybody (the sites do not track them).
        Enemies.RemoveStrandedSummons(handle, players.Select(p => (p.X, p.Y)).ToList(), settings.DespawnRadius, now);

        // Players close together are one owner: they share one count instead of each getting a full one.
        Dictionary<long, long> groupOf = GroupPlayers(players, settings.SpawnRadius);
        int groups = Math.Max(1, groupOf.Values.Distinct().Count());
        int perPlayer = SteambirdsShared.WorldEnemyDensity.PerPlayer(settings.MaxAlive, settings.Density);
        int worldCap = SteambirdsShared.WorldEnemyDensity.WorldCap(settings.MaxAlive, settings.Density, groups);
        // The instance starts at 140. The limit is what the spawn sites may keep plus room for what the units make themselves
        // (summons, formation pieces, event bosses), so a full world does not refuse a Zookeeper's fence or a boss's minions.
        Enemies.SetMaxEnemies(s.Server, handle, Role, worldCap + SteambirdsShared.WorldEnemyDensity.SummonHeadroom, now);

        int alive = AliveAtSites(s);
        // Minimums first, so a full world of ordinary groups cannot crowd out the units the biome keeps.
        alive += KeepMinimums(s, handle, players, settings, now, log, spawn2, alive, worldCap);

        Dictionary<long, int> owned = CountOwned(s, players, groupOf);
        int regionCap = settings.MaxAlivePerRegion;
        Dictionary<string, int> inRegion = CountRegions(s);
        // Spawn pacing (WorldSpawnRules): no group closer than the minimum to a pilot, and at most so many groups in one check.
        float minSpawn = SteambirdsShared.WorldSpawnRules.Effective(settings.MinSpawnDistance, settings.SpawnRadius);
        float min2 = minSpawn * minSpawn;
        int groupsMade = 0;
        foreach (Site site in s.Sites)
        {
            if (site.Active || site.Arena.Length > 0 || NearEventBoss(s, site.X, site.Y)) continue;
            if (now < site.ReadyAt || alive >= worldCap) continue;
            if (settings.MaxGroupsPerCheck > 0 && groupsMade >= settings.MaxGroupsPerCheck) break;
            long nearest = NearestPlayer(site, players, out float nearest2);
            if (nearest2 > spawn2 || nearest2 < min2) continue;
            long owner = groupOf.TryGetValue(nearest, out long group) ? group : nearest;
            owned.TryGetValue(owner, out int have);
            if (have >= perPlayer) continue;
            string region = site.Region.Name;
            inRegion.TryGetValue(region, out int regionHave);
            if (regionCap > 0 && regionHave >= regionCap) continue;
            int created = SpawnSite(s, handle, site, settings, now, log);
            if (created <= 0) continue;
            groupsMade++;
            alive += created;
            owned[owner] = have + created;
            inRegion[region] = regionHave + created;
        }
    }

    // Takes the group of a site away without it counting as a death: a player near it makes it again (a kept boss at once).
    private static void ClearSite(Session s, NetConnection handle, Site site, double now)
    {
        foreach (int id in site.Units) Enemies.RemoveUnit(handle, id, false, now);
        site.Units.Clear();
        site.Active = false;
        if (site.Kept.Length > 0)
            s.KeepLastHave[KeepKey(site.Region.Name, site.Kept)] = 0;
        site.Kept = "";
        site.KeptFormation = "";
        site.LeaderId = 0;
        site.ReadyAt = now + 3.0;
    }

    private static int AliveAtSites(Session s)
    {
        int alive = 0;
        foreach (Site site in s.Sites)
        {
            if (site.Active) alive += site.Units.Count;
        }
        return alive;
    }

    private static float NearestSquared(Site site, List<(NetConnection Connection, float X, float Y)> players)
    {
        NearestPlayer(site, players, out float nearest2);
        return nearest2;
    }

    // The player closest to the site, and how far (squared). 0 when nobody is in the world.
    private static long NearestPlayer(Site site, List<(NetConnection Connection, float X, float Y)> players, out float nearest2)
    {
        nearest2 = float.MaxValue;
        long owner = 0;
        foreach ((NetConnection connection, float px, float py) in players)
        {
            float dx = site.X - px, dy = site.Y - py;
            float d2 = dx * dx + dy * dy;
            if (d2 >= nearest2) continue;
            nearest2 = d2;
            owner = connection.RemoteUniqueIdentifier;
        }
        return owner;
    }

    // Which group each player belongs to: players within "radius" of each other, directly or through another player, are one group
    // (the id is the smallest connection id of the group). They share the count of enemies kept around them.
    private static Dictionary<long, long> GroupPlayers(List<(NetConnection Connection, float X, float Y)> players, float radius)
    {
        var group = new Dictionary<long, long>();
        float radius2 = radius * radius;
        var parent = new int[players.Count];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        for (int i = 0; i < players.Count; i++)
        {
            for (int j = i + 1; j < players.Count; j++)
            {
                float dx = players[i].X - players[j].X, dy = players[i].Y - players[j].Y;
                if (dx * dx + dy * dy <= radius2) parent[Find(i)] = Find(j);
            }
        }
        var smallest = new Dictionary<int, long>();
        for (int i = 0; i < players.Count; i++)
        {
            int root = Find(i);
            long id = players[i].Connection.RemoteUniqueIdentifier;
            smallest[root] = smallest.TryGetValue(root, out long known) ? Math.Min(known, id) : id;
        }
        for (int i = 0; i < players.Count; i++) group[players[i].Connection.RemoteUniqueIdentifier] = smallest[Find(i)];
        return group;
    }

    // Enemies from spawn sites alive in each map region.
    private static Dictionary<string, int> CountRegions(Session s)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (Site site in s.Sites)
        {
            if (!site.Active || site.Units.Count == 0) continue;
            counts.TryGetValue(site.Region.Name, out int count);
            counts[site.Region.Name] = count + site.Units.Count;
        }
        return counts;
    }

    // Enemies already alive, counted for the group of players they are closest to, so each group fills its own budget.
    private static Dictionary<long, int> CountOwned(Session s, List<(NetConnection Connection, float X, float Y)> players, Dictionary<long, long> groupOf)
    {
        var owned = new Dictionary<long, int>();
        if (players.Count == 0) return owned;
        foreach (Site site in s.Sites)
        {
            if (!site.Active || site.Units.Count == 0) continue;
            long owner = NearestPlayer(site, players, out _);
            if (owner == 0) continue;
            if (groupOf.TryGetValue(owner, out long group)) owner = group;
            owned.TryGetValue(owner, out int count);
            owned[owner] = count + site.Units.Count;
        }
        return owned;
    }
}
