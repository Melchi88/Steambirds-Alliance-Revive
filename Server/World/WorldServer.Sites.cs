using Lidgren.Network;

// Open world: the regions the player flies over and the enemies of the spawn sites.
//
// Reconstruction: the original server decided by its own rules (named_spawn_rules, empty in the client) where and when each
// enemy appeared. Here the land has "spawn sites" on a jittered grid; a site gets its enemies when a player comes within
// spawnRadius, they sleep until a player is within wakeRadius, and they are taken away when every player is farther than
// despawnRadius. After the enemies of a site die it waits the region's secondsPerStandardEnemyIn10x10 (from the game's config)
// times the enemies it had, times respawnScale of world.json.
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
        public int LeaderId;
        // The boss unit whose arena this site is (the center of a WorldArenas arena). Empty = an ordinary site. An arena site is
        // only used by that boss, and the boss of an arena only spawns there.
        public string Arena = "";
    }

    private static void BuildSites(Session s, WorldSettings settings)
    {
        s.Sites.Clear();
        WorldMap map = s.Map!;
        var rng = new Random(s.Seed ^ 0x5174);
        float spacing = settings.Enemies.SiteSpacingTiles;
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
                // No ordinary enemies inside a boss arena or just around it (the game's boss regions spawn none).
                if (WorldArenas.At(map, x, y, Ground.CellSize) != null) continue;
                // A region with no enemies still gets its sites: the host may add enemies to its list (world-enemies.json) later.
                s.Sites.Add(new Site { Index = s.Sites.Count, X = x, Y = y, Region = region });
            }
        }
        foreach (WorldArenas.Arena arena in map.Arenas)
            s.Sites.Add(new Site { Index = s.Sites.Count, X = arena.X, Y = arena.Y, Region = arena.Region, Arena = arena.Unit });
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
                site.LeaderId = 0;
                s.Kills++;
                site.ReadyAt = now + Math.Max(5.0, site.Region.SecondsPerStandardEnemyIn10x10 * Math.Max(1, site.LastCount) * settings.RespawnScale);
            }
            // A group with the unit a quest pointer shows stays where it is (WorldServer.Guidance.cs).
            else if (nearest2 > despawn2 && !site.Units.Any(id => Enemies.IsGuidanceTarget(handle, id)))
            {
                foreach (int id in site.Units) Enemies.RemoveUnit(handle, id, false, now);
                site.Units.Clear();
                site.Active = false;
                // Flying away is not a death: the boss can come back as soon as a player is near again.
                if (site.Kept.Length > 0)
                    s.KeepLastHave[KeepKey(site.Region.Name, site.Kept)] = 0;
                site.Kept = "";
                site.LeaderId = 0;
                site.ReadyAt = now + 3.0;
            }
        }

        int alive = AliveAtSites(s);
        // Minimums first, so a full world of ordinary groups cannot crowd out the units the biome keeps.
        alive += KeepMinimums(s, handle, players, settings, now, log, spawn2, alive);

        foreach (Site site in s.Sites)
        {
            if (site.Active || site.Arena.Length > 0) continue;
            float nearest2 = NearestSquared(site, players);
            if (now < site.ReadyAt || nearest2 > spawn2 || alive >= settings.MaxAlive) continue;
            alive += SpawnSite(s, handle, site, settings, now, log);
        }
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
        float nearest2 = float.MaxValue;
        foreach ((NetConnection _, float px, float py) in players)
        {
            float dx = site.X - px, dy = site.Y - py;
            float d2 = dx * dx + dy * dy;
            if (d2 < nearest2) nearest2 = d2;
        }
        return nearest2;
    }

    // Brings each biome a player is near up to the minimum of each unit it keeps (a Five Star or a train, with its formation).
    // Returns how many units were created.
    private static int KeepMinimums(Session s, NetConnection handle, List<(NetConnection Connection, float X, float Y)> players,
        WorldSettings.EnemySettings settings, double now, Action<string, string> log, float spawn2, int alive)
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
                while (need > 0 && alive + made < settings.MaxAlive)
                {
                    Site? free = NearestReadySite(s, regionName, unit, players, spawn2, now);
                    if (free == null) break;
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
            float distance = NearestSquared(site, players);
            if (distance > spawn2 || distance >= bestDistance) continue;
            bestDistance = distance;
            best = site;
        }
        return best;
    }

    // One unit the biome keeps. The Five Star and the train use their formation. Any other boss comes with its parts.
    // Returns how many units were created.
    private static int SpawnKept(Session s, NetConnection handle, Site site, string unit, WorldSettings.EnemySettings settings, double now,
        Action<string, string> log)
    {
        if (SteambirdsShared.WorldBiomeMinimum.BuiltInCount(site.Region.Name, unit) == 0 &&
            WorldEnemyPools.BossChoicesFor(site.Region).Any(b => b.Name.Equals(unit, StringComparison.OrdinalIgnoreCase)))
            return PlaceKeptBoss(s, handle, site, unit, settings, now, log);
        var templates = new List<(string Template, bool Leader)> { (unit, true) };
        return PlaceSiteUnits(s, handle, site, templates, true, settings, now, log, unit);
    }

    // A boss the biome keeps at 1: the unit, its formation or its parts, asleep until a player is close.
    private static int PlaceKeptBoss(Session s, NetConnection handle, Site site, string unit, WorldSettings.EnemySettings settings, double now,
        Action<string, string> log)
    {
        WorldEnemyPools.BossGroup bossGroup = WorldEnemyPools.BossGroupOf(site.Region, unit);
        string group = "site:" + site.Index;
        float rotation = (float)(random.NextDouble() * 360.0 - 180.0);
        int id = Enemies.CreateFromScript(s.Server, handle, Role, EnsureBossType(bossGroup.Name, settings, true, site.Region.Name),
            site.X, site.Y, rotation, group, null, null, now, log);
        if (id == 0)
        {
            site.ReadyAt = now + 30.0;
            return 0;
        }
        Enemies.SetAsleep(handle, id, true, settings.WakeRadius);
        site.Units.Add(id);
        int created = 1 + Enemies.SpawnFormationMembers(handle, id, now, log);
        if (created == 1 && !Enemies.HasFormation(handle, id))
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
                    px, py, partRotation, group, null, null, now, log);
                if (partId == 0) continue;
                Enemies.SetAsleep(handle, partId, true, settings.WakeRadius);
                site.Units.Add(partId);
                created++;
            }
        }
        else
        {
            int before = site.Units.Count;
            Enemies.CopyFormationMemberIds(handle, id, site.Units);
            for (int i = before; i < site.Units.Count; i++)
                Enemies.SetAsleep(handle, site.Units[i], true, settings.WakeRadius);
        }

        site.LastCount = created;
        site.Active = true;
        site.Kept = unit;
        site.LeaderId = id;
        s.Spawned++;
        if (s.Spawned <= 24)
        {
            log("WORLD", "[world] site " + site.Index + " (" + site.Region.Name + ", tier " + site.Region.Tier + ", at " + site.X.ToString("0") + ", " +
                site.Y.ToString("0") + ") spawned kept boss " + unit + " (asleep until a player is within " + settings.WakeRadius.ToString("0") + " units)");
        }
        return created;
    }

    // Creates the group of a site (asleep). Returns how many units were created.
    private static int SpawnSite(Session s, NetConnection handle, Site site, WorldSettings.EnemySettings settings, double now,
        Action<string, string> log)
    {
        List<WorldEnemyPools.Family> pool = WorldEnemyPools.For(site.Region);
        if (pool.Count == 0)
        {
            // The list of the region is empty (the host may fill it, world-enemies.json): look again in a while.
            site.ReadyAt = now + 20.0;
            return 0;
        }
        WorldEnemyPools.Family family = pool[random.Next(pool.Count)];

        // The units of the group, the leader first. "Leader" ones are the group's leader (the others escort it).
        var templates = new List<(string Template, bool Leader)>();
        if (family.Counts != null)
        {
            // An exact group (the host set how many of each): one leader picked at random, every member, each as many times as said.
            int Count(string unit) => family.Counts.TryGetValue(unit, out int n) ? Math.Clamp(n, 0, WorldEnemyLists.MaxCount) : 1;
            if (!family.Solo && family.Leaders.Count > 0)
            {
                string leader = family.Leaders[random.Next(family.Leaders.Count)];
                for (int i = Count(leader); i > 0; i--) templates.Add((leader, true));
            }
            if (family.Solo && family.Members.Count > 0)
            {
                string alone = family.Members[random.Next(family.Members.Count)];
                for (int i = Count(alone); i > 0; i--) templates.Add((alone, false));
            }
            else
            {
                foreach (string member in family.Members)
                    for (int i = Count(member); i > 0; i--) templates.Add((member, false));
            }
        }
        else
        {
            int size = family.Solo ? 1 : random.Next(Math.Min(2, settings.GroupSizeMax), settings.GroupSizeMax + 1);
            if (!family.Solo && family.Leaders.Count > 0) templates.Add((family.Leaders[random.Next(family.Leaders.Count)], true));
            while (templates.Count < size && family.Members.Count > 0) templates.Add((family.Members[random.Next(family.Members.Count)], false));
            if (templates.Count == 0 && family.Leaders.Count > 0) templates.Add((family.Leaders[0], true));
        }

        // A formation (the Five Star ring, and any other leader that has one) replaces the random escorts:
        // only the leader is created here, and it brings its pieces with it.
        string? lead = null;
        foreach ((string template, bool isLeader) in templates)
        {
            if (!isLeader || lead != null) continue;
            lead = template;
        }
        // A solo enemy is the only unit of the site, so it can carry a formation the same way a leader does.
        if (lead == null && family.Solo && templates.Count > 0) lead = templates[0].Template;
        bool formationOwns = false;
        if (lead != null)
        {
            string? hostFormation = WorldEnemyLists.HostFormation(site.Region.Name, lead);
            string? host = WorldEnemyLists.HostAi(site.Region.Name, lead);
            formationOwns = !string.IsNullOrWhiteSpace(hostFormation)
                || (host != null ? Formations.ForAi(host) != null : Formations.For(lead) != null);
            if (formationOwns) templates = new List<(string Template, bool Leader)> { (lead, true) };
        }

        return PlaceSiteUnits(s, handle, site, templates, formationOwns, settings, now, log, "");
    }

    // Puts the units on the site, asleep. "kept" is the unit the biome is keeping (empty = an ordinary group): its formation
    // is tracked with the site, and the group is removed when that leader dies.
    private static int PlaceSiteUnits(Session s, NetConnection handle, Site site, List<(string Template, bool Leader)> templates,
        bool formationOwns, WorldSettings.EnemySettings settings, double now, Action<string, string> log, string kept)
    {
        string group = "site:" + site.Index;
        int created = 0;
        int leaderId = 0;
        foreach ((string template, bool isLeader) in templates)
        {
            string key = EnsureType(template, settings, site.Region.Name);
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
            created++;
        }
        if (formationOwns && leaderId != 0)
        {
            int extra = Enemies.SpawnFormationMembers(handle, leaderId, now, log);
            created += extra;
            if (kept.Length > 0)
            {
                int before = site.Units.Count;
                Enemies.CopyFormationMemberIds(handle, leaderId, site.Units);
                for (int i = before; i < site.Units.Count; i++)
                    Enemies.SetAsleep(handle, site.Units[i], true, settings.WakeRadius);
            }
        }

        site.LastCount = created;
        if (created == 0)
        {
            site.ReadyAt = now + 30.0;
            return 0;
        }
        site.Active = true;
        site.Kept = kept;
        site.LeaderId = kept.Length > 0 ? leaderId : 0;
        s.Spawned++;
        if (s.Spawned <= 6 || kept.Length > 0 && s.Spawned <= 12)
        {
            log("WORLD", "[world] site " + site.Index + " (" + site.Region.Name + ", tier " + site.Region.Tier + ", at " + site.X.ToString("0") + ", " +
                site.Y.ToString("0") + ") spawned " + (kept.Length > 0 ? "kept " : "") +
                string.Join(", ", templates.Select(u => u.Template).Take(created)) + " (asleep until a player is within " +
                settings.WakeRadius.ToString("0") + " units)");
        }
        return created;
    }

    // The enemy type of a template in the world: the game's unit with the default AI (generic_chase), free to roam. A type with the same
    // key in enemies.json ("world/<template>") replaces it, so the host or the Enemy AI tab can give it its own AI.
    private static string EnsureType(string template, WorldSettings.EnemySettings settings, string regionName)
    {
        // The AI the host picked for this unit in this biome (world-enemies.json). A unit with its own AI is a type of its own.
        string ai = WorldEnemyLists.AiFor(regionName, template);
        if (ai.Equals(WorldEnemyLists.DefaultAi, StringComparison.OrdinalIgnoreCase))
            ai = Formations.DefaultAi(template) ?? Enemies.WorldAiMadeFor(template) ?? ai;
        string formation = WorldEnemyLists.HostFormation(regionName, template) ?? "";
        string key = "world/" + template
            + (ai.Equals(WorldEnemyLists.DefaultAi, StringComparison.OrdinalIgnoreCase) ? "" : "~" + ai)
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
