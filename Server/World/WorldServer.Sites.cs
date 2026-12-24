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
        foreach (Site site in s.Sites)
        {
            if (site.Active || site.Arena.Length > 0 || NearEventBoss(s, site.X, site.Y)) continue;
            if (now < site.ReadyAt || alive >= worldCap) continue;
            long nearest = NearestPlayer(site, players, out float nearest2);
            if (nearest2 > spawn2) continue;
            long owner = groupOf.TryGetValue(nearest, out long group) ? group : nearest;
            owned.TryGetValue(owner, out int have);
            if (have >= perPlayer) continue;
            string region = site.Region.Name;
            inRegion.TryGetValue(region, out int regionHave);
            if (regionCap > 0 && regionHave >= regionCap) continue;
            int created = SpawnSite(s, handle, site, settings, now, log);
            if (created <= 0) continue;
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

    // Brings each biome a player is near up to the minimum of each unit it keeps (a Five Star or a train, with its formation).
    // Returns how many units were created.
    private static int KeepMinimums(Session s, NetConnection handle, List<(NetConnection Connection, float X, float Y)> players,
        WorldSettings.EnemySettings settings, double now, Action<string, string> log, float spawn2, int alive, int cap)
    {
        var near = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Site site in s.Sites)
        {
            if (NearestSquared(site, players) <= spawn2) near.Add(site.Region.Name);
        }

        int made = 0;
        foreach (string regionName in near)
        {
            foreach ((string unit, int count) in WorldEnemyLists.Minimums(regionName))
            {
                // A boss already counted as guarding Meowza still comes, so the island mission can be finished.
                if (!Finished(regionName, unit) && !IsGuard(s, regionName, unit)) continue;
                int have = KeptAlive(s, handle, regionName, unit);
                string key = KeepKey(regionName, unit);
                int last = s.KeepLastHave.TryGetValue(key, out int previous) ? previous : 0;
                // Wait time for spawn (the launcher column). 0 replaces the dead one at once. A drop from flying away
                // is not a death: that path sets the last count to 0 first.
                int wait = WorldEnemyLists.WaitSeconds(regionName, unit);
                if (wait > 0 && have < last)
                {
                    s.KeepReadyAt[key] = now + wait;
                    log("WORLD", "[world] " + unit + " died in " + regionName + "; the next one waits " + wait + " seconds");
                }
                if (wait > 0 && have < count && s.KeepReadyAt.TryGetValue(key, out double ready) && now < ready)
                {
                    s.KeepLastHave[key] = have;
                    continue;
                }
                int need = count - have;
                int spawnedLeaders = 0;
                while (need > 0 && alive + made < cap)
                {
                    Site? free = NearestReadySite(s, regionName, unit, players, spawn2, now);
                    if (free == null) break;
                    // Each call looks at what is already alive, so a minimum that covers every form spawns the missing one.
                    int created = SpawnKept(s, handle, free, unit, settings, now, log);
                    if (created == 0)
                    {
                        free.ReadyAt = now + 30.0;
                        break;
                    }
                    made += created;
                    need--;
                    spawnedLeaders++;
                }
                s.KeepLastHave[key] = have + spawnedLeaders;
            }
        }
        return made;
    }

    private static string KeepKey(string regionName, string unit) => regionName + "\n" + unit;

    // Leaders of this unit already alive in the biome: a site keeping one, or any other (a boss the host asked for).
    private static int KeptAlive(Session s, NetConnection handle, string regionName, string unit)
    {
        int have = 0;
        var tracked = new HashSet<int>();
        foreach (Site site in s.Sites)
        {
            if (!site.Active || !site.Region.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase)) continue;
            if (!site.Kept.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            if (site.LeaderId != 0 && Enemies.IsAlive(handle, site.LeaderId))
            {
                have++;
                tracked.Add(site.LeaderId);
            }
        }
        have += Enemies.CountSoloTemplate(handle, unit, (id, x, y) =>
        {
            if (tracked.Contains(id)) return false;
            WorldData.Region? at = s.Map!.RegionOfPoint(x, y);
            return at != null && at.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase);
        });
        return have;
    }

    // A boss with an arena in this zone only spawns at its arena; any other unit at the nearest ordinary site.
    private static Site? NearestReadySite(Session s, string regionName, string unit, List<(NetConnection Connection, float X, float Y)> players,
        float spawn2, double now)
    {
        bool hasArena = s.Sites.Any(site => site.Arena.Equals(unit, StringComparison.OrdinalIgnoreCase) &&
                                            site.Region.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase));
        Site? best = null;
        float bestDistance = float.MaxValue;
        foreach (Site site in s.Sites)
        {
            if (site.Active || now < site.ReadyAt) continue;
            if (!site.Region.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase)) continue;
            if (hasArena ? !site.Arena.Equals(unit, StringComparison.OrdinalIgnoreCase) : site.Arena.Length > 0) continue;
            if (site.Arena.Length == 0 && NearEventBoss(s, site.X, site.Y)) continue;
            float distance = NearestSquared(site, players);
            if (distance > spawn2 || distance >= bestDistance) continue;
            bestDistance = distance;
            best = site;
        }
        return best;
    }

    // One unit the biome keeps. The Five Star and the train use their formation. A unit with several forms keeps one of
    // each when the minimum covers them. Any other boss comes with its parts. Returns how many units were created.
    private static int SpawnKept(Session s, NetConnection handle, Site site, string unit, WorldSettings.EnemySettings settings, double now,
        Action<string, string> log)
    {
        string leadFormation = ChooseKeptFormation(s, handle, site.Region.Name, unit);
        if (SteambirdsShared.WorldBiomeMinimum.BuiltInCount(site.Region.Name, unit) == 0 &&
            WorldEnemyPools.BossChoicesFor(site.Region).Any(b => b.Name.Equals(unit, StringComparison.OrdinalIgnoreCase)))
            return PlaceKeptBoss(s, handle, site, unit, settings, now, log, leadFormation);
        var templates = new List<(string Template, bool Leader)> { (unit, true) };
        return PlaceSiteUnits(s, handle, site, templates, settings, now, log, unit, leadFormation);
    }

    // The form this kept spawn uses. One form is that form. Several, when the minimum covers them, is the one not alive yet.
    private static string ChooseKeptFormation(Session s, NetConnection handle, string regionName, string unit)
    {
        IReadOnlyList<string> forms = WorldEnemyLists.FormsOf(regionName, unit);
        int minimum = WorldEnemyLists.MinimumCount(regionName, unit);
        Dictionary<string, int>? alive = SteambirdsShared.WorldFormationVariants.KeepsOneOfEach(minimum, forms.Count)
            ? AliveByForm(s, handle, regionName, unit, forms)
            : null;
        return SteambirdsShared.WorldFormationVariants.Choose(forms, minimum, true, alive, random.Next()) ?? "";
    }

    // How many leaders of each form are already alive in the biome. A leader with no form id counts as the first form.
    private static Dictionary<string, int> AliveByForm(Session s, NetConnection handle, string regionName, string unit, IReadOnlyList<string> forms)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var tracked = new HashSet<int>();
        string fallback = forms.Count > 0 ? forms[0] : "";
        foreach (Site site in s.Sites)
        {
            if (!site.Active || !site.Region.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase)) continue;
            if (!site.Kept.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            if (site.LeaderId == 0 || !Enemies.IsAlive(handle, site.LeaderId)) continue;
            string form = site.KeptFormation.Length > 0 ? site.KeptFormation : fallback;
            map.TryGetValue(form, out int count);
            map[form] = count + 1;
            tracked.Add(site.LeaderId);
        }
        Enemies.VisitSoloTemplate(handle, unit, (id, x, y, formation) =>
        {
            if (tracked.Contains(id)) return;
            WorldData.Region? at = s.Map!.RegionOfPoint(x, y);
            if (at == null || !at.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase)) return;
            string form = formation.Length > 0 ? formation : fallback;
            map.TryGetValue(form, out int count);
            map[form] = count + 1;
        });
        return map;
    }

    // A boss the biome keeps at 1: the unit, its formation or its parts, asleep until a player is close.
    private static int PlaceKeptBoss(Session s, NetConnection handle, Site site, string unit, WorldSettings.EnemySettings settings, double now,
        Action<string, string> log, string leadFormation)
    {
        WorldEnemyPools.BossGroup bossGroup = WorldEnemyPools.BossGroupOf(site.Region, unit);
        string group = "site:" + site.Index;
        float rotation = (float)(random.NextDouble() * 360.0 - 180.0);
        int id = Enemies.CreateFromScript(s.Server, handle, Role, EnsureBossType(bossGroup.Name, settings, true, site.Region.Name, leadFormation),
            site.X, site.Y, rotation, group, null, null, now, log);
        if (id == 0)
        {
            site.ReadyAt = now + 30.0;
            return 0;
        }
        Enemies.SetAsleep(handle, id, true, settings.WakeRadius);
        site.Units.Add(id);
        int created = 1 + AddPieces(handle, site, id, settings);
        // A boss with a formation file gets its parts from it (or none, when the biome turns it off): never loose ones.
        if (created == 1 && !Enemies.HasFormation(handle, id) && Formations.For(bossGroup.Name) == null)
        {
            double offset = random.NextDouble() * Math.PI * 2.0;
            HashSet<string> summonedByAi = Enemies.TemplatesSummonedBy(BossAi(site.Region.Name, bossGroup.Name, true));
            for (int i = 0; i < bossGroup.Parts.Count; i++)
            {
                if (summonedByAi.Contains(bossGroup.Parts[i])) continue;
                double angle = offset + i * Math.PI * 2.0 / Math.Max(1, Math.Min(bossGroup.Parts.Count, 12));
                float distance = 9f + 6f * (i / 12);
                float px = site.X + (float)Math.Sin(angle) * distance;
                float py = site.Y + (float)Math.Cos(angle) * distance;
                if (s.Map == null || !s.Map.IsFreeLand(px, py))
                {
                    px = site.X;
                    py = site.Y;
                }
                float partRotation = (float)(random.NextDouble() * 360.0 - 180.0);
                int partId = Enemies.CreateFromScript(s.Server, handle, Role, EnsureBossType(bossGroup.Parts[i], settings, false, site.Region.Name),
                    px, py, partRotation, group, null, null, now, log, companion: true);
                if (partId == 0) continue;
                Enemies.SetAsleep(handle, partId, true, settings.WakeRadius);
                site.Units.Add(partId);
                created++;
            }
        }

        site.LastCount = created;
        site.Active = true;
        site.Kept = unit;
        site.KeptFormation = leadFormation;
        site.LeaderId = id;
        s.Spawned++;
        if (s.Spawned <= 24)
        {
            log("WORLD", "[world] site " + site.Index + " (" + site.Region.Name + ", tier " + site.Region.Tier + ", at " + site.X.ToString("0") + ", " +
                site.Y.ToString("0") + ") spawned kept boss " + unit + (leadFormation.Length > 0 ? " as " + leadFormation : "") +
                " (asleep until a player is within " + settings.WakeRadius.ToString("0") + " units)");
        }
        return created;
    }

    // Creates the group of a site (asleep). Returns how many units were created.
    // The group a spawn site creates: by the mean frequency of the units that start it (WorldEnemyFrequency). Null when every group has 0.
    private static WorldEnemyPools.Family? PickFamily(List<WorldEnemyPools.Family> pool, Func<string, float> frequency, string regionName,
        WorldSettings.EnemySettings settings)
    {
        var weights = new float[pool.Count];
        double total = 0;
        // With no frequency set in the biome every group weighs the same, as it always did: the pieces need not be looked up.
        bool weighed = WorldEnemyLists.Of(regionName)?.Frequency is { Count: > 0 };
        var none = new HashSet<string>();
        for (int i = 0; i < pool.Count; i++)
        {
            weights[i] = SteambirdsShared.WorldEnemyFrequency.GroupWeight(pool[i].Solo, pool[i].Leaders, pool[i].Members,
                weighed ? PiecesOf(pool[i], settings, regionName) : none, frequency);
            total += weights[i];
        }
        if (total <= 0) return null;
        double at = random.NextDouble() * total;
        for (int i = 0; i < pool.Count; i++)
        {
            if (weights[i] <= 0f) continue;
            if (at < weights[i]) return pool[i];
            at -= weights[i];
        }
        for (int i = pool.Count - 1; i >= 0; i--)
            if (weights[i] > 0f) return pool[i];
        return null;
    }

    // The units of the group that are pieces of another unit's formation (SteambirdsShared.WorldFormationPieces).
    private static HashSet<string> PiecesOf(WorldEnemyPools.Family family, WorldSettings.EnemySettings settings, string regionName) =>
        SteambirdsShared.WorldFormationPieces.Of(family.Leaders, family.Members, unit =>
            Enemies.FormationBornWith(EnsureType(unit, settings, regionName, "")) is FormationFile own ? new[] { own } : Array.Empty<FormationFile>());

    private static int SpawnSite(Session s, NetConnection handle, Site site, WorldSettings.EnemySettings settings, double now,
        Action<string, string> log)
    {
        List<WorldEnemyPools.Family> pool = WorldEnemyPools.For(site.Region);
        if (settings.ReadyOnly) pool = FinishedGroups(pool, settings, site.Region.Name);
        if (pool.Count == 0)
        {
            // The list of the region is empty (the host may fill it, world-enemies.json): look again in a while.
            site.ReadyAt = now + 20.0;
            return 0;
        }
        string regionName = site.Region.Name;
        Func<string, float> frequency = unit => WorldEnemyLists.FrequencyOf(regionName, unit);
        WorldEnemyPools.Family? pickedFamily = PickFamily(pool, frequency, regionName, settings);
        if (pickedFamily == null)
        {
            // Every group of the region has a frequency of 0: nothing to spawn here until the host changes it.
            site.ReadyAt = now + 20.0;
            return 0;
        }
        WorldEnemyPools.Family family = pickedFamily;
        string PickUnit(IReadOnlyList<string> units) =>
            SteambirdsShared.WorldEnemyFrequency.Pick(units, frequency, random.NextDouble()) ?? units[random.Next(units.Count)];

        // What a formation of a unit of this group is born with does not spawn loose beside it (the train's cars, the snake's
        // segments, the small Disinfectors): a unit with a formation always comes whole, from whatever place in the group.
        HashSet<string> pieces = PiecesOf(family, settings, regionName);

        // The units of the group, the leader first. "Leader" ones are the group's leader (the others escort it).
        var templates = new List<(string Template, bool Leader)>();
        if (family.Counts != null)
        {
            // An exact group (the host set how many of each): one leader picked at random, every member, each as many times as said.
            int Count(string unit) => family.Counts.TryGetValue(unit, out int n) ? Math.Clamp(n, 0, WorldEnemyLists.MaxCount) : 1;
            if (!family.Solo && family.Leaders.Count > 0)
            {
                string leader = PickUnit(family.Leaders);
                for (int i = Count(leader); i > 0; i--) templates.Add((leader, true));
            }
            if (family.Solo && family.Members.Count > 0)
            {
                string alone = PickUnit(family.Members);
                for (int i = Count(alone); i > 0; i--) templates.Add((alone, false));
            }
            else
            {
                // A piece nobody gave an amount is left to the formation; an amount the host set is kept.
                foreach (string member in family.Members.Where(m => !pieces.Contains(m) || family.Counts.ContainsKey(m)))
                    for (int i = Count(member); i > 0; i--) templates.Add((member, false));
            }
        }
        else
        {
            int size = family.Solo ? 1 : random.Next(Math.Min(2, settings.GroupSizeMax), settings.GroupSizeMax + 1);
            if (!family.Solo && family.Leaders.Count > 0) templates.Add((PickUnit(family.Leaders), true));
            List<string> picks = family.Members.Where(m => !pieces.Contains(m)).ToList();
            while (templates.Count < size && picks.Count > 0) templates.Add((PickUnit(picks), false));
            if (templates.Count == 0 && family.Leaders.Count > 0) templates.Add((family.Leaders[0], true));
        }

        // A formation (the Five Star ring, and any other unit that has one) replaces the random escorts:
        // only the leader is created here, and it brings its pieces with it.
        string? lead = null;
        foreach ((string template, bool isLeader) in templates)
        {
            if (!isLeader || lead != null) continue;
            lead = template;
        }
        // A solo enemy is the only unit of the site, so it can carry a formation the same way a leader does.
        if (lead == null && family.Solo && templates.Count > 0) lead = templates[0].Template;
        string leadFormation = "";
        if (lead != null)
        {
            // A group picks one form at random. The minimum path (SpawnKept) is what keeps one of each.
            IReadOnlyList<string> forms = WorldEnemyLists.FormsOf(site.Region.Name, lead);
            string? picked = SteambirdsShared.WorldFormationVariants.Choose(forms, 0, false, null, random.Next());
            if (!string.IsNullOrWhiteSpace(picked)) leadFormation = picked;
            if (Enemies.FormationBornWith(EnsureType(lead, settings, site.Region.Name, leadFormation)) != null)
                templates = new List<(string Template, bool Leader)> { (lead, true) };
            // An AI that summons its own escorts ("comesAlone", the Slave Driver and its workers) is placed without the rest of
            // the group, unless the host set how many of each the group has.
            else if (family.Counts == null && Enemies.AiComesAlone(WorldAiOf(site.Region.Name, lead)))
                templates = new List<(string Template, bool Leader)> { (lead, true) };
        }

        return PlaceSiteUnits(s, handle, site, templates, settings, now, log, "", leadFormation);
    }

    // Adds the pieces of a unit's formation to its site, asleep like the rest of the group, so they leave with it when the
    // players fly away. Returns how many.
    private static int AddPieces(NetConnection handle, Site site, int leaderId, WorldSettings.EnemySettings settings)
    {
        int before = site.Units.Count;
        Enemies.CopyFormationMemberIds(handle, leaderId, site.Units);
        for (int i = before; i < site.Units.Count; i++) Enemies.SetAsleep(handle, site.Units[i], true, settings.WakeRadius);
        return site.Units.Count - before;
    }

    // Puts the units on the site, asleep. "kept" is the unit the biome is keeping (empty = an ordinary group): its formation
    // is tracked with the site, and the group is removed when that leader dies. "leadFormation" is forced on the leader
    // (empty = the AI or the unit binding decides).
    private static int PlaceSiteUnits(Session s, NetConnection handle, Site site, List<(string Template, bool Leader)> templates,
        WorldSettings.EnemySettings settings, double now, Action<string, string> log, string kept, string leadFormation)
    {
        string group = "site:" + site.Index;
        int created = 0;
        int leaderId = 0;
        foreach ((string template, bool isLeader) in templates)
        {
            bool carry = leadFormation.Length > 0 && isLeader && leaderId == 0;
            string key = EnsureType(template, settings, site.Region.Name, carry ? leadFormation : "");
            float x = site.X, y = site.Y;
            if (created > 0)
            {
                double angle = random.NextDouble() * Math.PI * 2.0;
                float distance = 5f + (float)random.NextDouble() * 5f;
                float nx = site.X + (float)Math.Sin(angle) * distance;
                float ny = site.Y + (float)Math.Cos(angle) * distance;
                if (s.Map!.IsFreeLand(nx, ny))
                {
                    x = nx;
                    y = ny;
                }
            }
            float rotation = (float)(random.NextDouble() * 360.0 - 180.0);
            int id = Enemies.CreateFromScript(s.Server, handle, Role, key, x, y, rotation, group, null, null, now, log);
            if (id == 0) continue;
            Enemies.SetAsleep(handle, id, true, settings.WakeRadius);
            // The first leader of the group is the one the others circle (an AI with the "orbitLeader" move).
            if (isLeader && leaderId == 0) leaderId = id;
            else if (leaderId != 0) Enemies.SetLeader(handle, id, leaderId);
            site.Units.Add(id);
            created += 1 + AddPieces(handle, site, id, settings);
        }

        site.LastCount = created;
        if (created == 0)
        {
            site.ReadyAt = now + 30.0;
            return 0;
        }
        site.Active = true;
        site.Kept = kept;
        site.KeptFormation = kept.Length > 0 ? leadFormation : "";
        site.LeaderId = kept.Length > 0 ? leaderId : 0;
        s.Spawned++;
        if (s.Spawned <= 6 || kept.Length > 0 && s.Spawned <= 12)
        {
            log("WORLD", "[world] site " + site.Index + " (" + site.Region.Name + ", tier " + site.Region.Tier + ", at " + site.X.ToString("0") + ", " +
                site.Y.ToString("0") + ") spawned " + (kept.Length > 0 ? "kept " : "") +
                string.Join(", ", templates.Select(u => u.Template).Take(created)) +
                (leadFormation.Length > 0 ? " as " + leadFormation : "") +
                " (asleep until a player is within " + settings.WakeRadius.ToString("0") + " units)");
        }
        return created;
    }

    // The AI a unit runs in a biome: the one the host picked (world-enemies.json), else the one of the formation bound to
    // it, else the AI made for it, else the default.
    private static string WorldAiOf(string regionName, string template)
    {
        string ai = WorldEnemyLists.AiFor(regionName, template);
        if (ai.Equals(WorldEnemyLists.DefaultAi, StringComparison.OrdinalIgnoreCase))
            ai = Formations.DefaultAi(template) ?? Enemies.WorldAiMadeFor(template, ReadyOnly) ?? SteambirdsShared.DefaultUnitAi.For(template);
        return ai;
    }

    // The "formation" of a unit type of the world: the form asked for, else one of the biome's forms of the unit (the host's,
    // "none" included, else the built-in ones), else "none" when the host picked an AI instead, else the unit's own.
    private static string BiomeFormation(string regionName, string template, string formation)
    {
        if (string.IsNullOrWhiteSpace(formation))
            formation = SteambirdsShared.WorldFormationVariants.Choose(WorldEnemyLists.FormsOf(regionName, template), 0, false, null, random.Next()) ?? "";
        return Formations.Library.BiomeChoice(formation, WorldEnemyLists.HostAi(regionName, template));
    }

    // The enemy type of a template in the world: the game's unit with the default AI (generic_chase), free to roam. A type with the same
    // key in enemies.json ("world/<template>") replaces it, so the host or the Enemy AI tab can give it its own AI.
    private static string EnsureType(string template, WorldSettings.EnemySettings settings, string regionName, string formation)
    {
        // A unit with its own AI is a type of its own.
        string ai = WorldAiOf(regionName, template);
        formation = BiomeFormation(regionName, template, formation);
        string key = "world/" + template
            + (ai.Equals(SteambirdsShared.DefaultUnitAi.For(template), StringComparison.OrdinalIgnoreCase) ? "" : "~" + ai)
            + (formation.Length == 0 ? "" : "~f-" + formation);
        Enemies.RegisterDefaultType(key, new Enemies.EnemyType
        {
            Name = template,
            Template = template,
            Ai = ai,
            Formation = formation,
            FreeRoam = true,
            HealthMultiplier = settings.HealthMultiplier
        });
        return key;
    }
}
