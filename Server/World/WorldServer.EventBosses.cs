using Lidgren.Network;

// Event bosses of the open world: the "54 - ... Event" bosses of the game (Kraken, Race Boss, White Spider, Kaiju, Raijin, Lightning
// Boss and the Treasure Ship) that show up on their own, are announced, and have to be hunted down.
//
// What is from the game: the units and their parts (the "Units/54 - ... Event" folders of the configBinary), the level each one is meant
// for (islandQuestEnemies: islandMin and islandMax of the unit catalog), and the shape of the spawn tables the original server read:
// IslandConfig.eventBosses (spawnChance 0.1, a list of EventBossSpawnConfig with a spawnWeight, possibleTerritories), the popup set
// pieces (PopupSetpieceConfig: limitAlive, limitRate, requiredEvents, and the texts announceOnSpawn and announceOnDeath of
// Texts/en-US/popupSetpieces) and the minor set-piece bosses (setpieceBosses with minorSetpieceBossRespawnTime, which the
// "wait time for spawn" of the biome lists already do). The island config itself is empty in every build, so which boss appears where,
// how often and for how long is rebuilt here and set in world.json (eventBosses, eventBossList...).
// Not rebuilt: the quest set pieces (QuestSetpieceConfig, the SP_5XHMT_* units) and the original's boss-specific brains: an event boss
// runs the AI the host gave it (Enemy AI tab), else the brain made for it in ai\brains\world (BossAi), else the generic one.
//
// How it works: every eventBossCheckSeconds, while a player is in the world, the server rolls eventBossChance. On a hit it picks a boss of
// eventBossList by weight (one whose requiredEvents are running, and that is not alive already), a zone near the players that fits it
// (its zones, or its minRegionTier), and a free spot 140 to 420 units from a player, out of the safe zone and the boss arenas. The chat
// announces it with the direction. The server watches the boss: when it dies the chat says so; one that nobody kills leaves after
// eventBossLifetimeSeconds when no player is near it.
//
// Finding it (rebuilt): the boss spawns 140 to 420 units away, past the view radius of the open world (enemies.viewRadius, 90), so
// with eventBossAlwaysVisible every player knows it at any distance (its arrow on the radar), and with eventBossGuidance the quest
// pointer shows the nearest event boss before the active quest (WorldServer.Guidance.cs).
public static partial class WorldServer
{
    private const float EventBossMinDistance = 140f;
    private const float EventBossMaxDistance = 420f;
    private const float EventBossStayRadius = 160f;

    private sealed class EventBossRun
    {
        public string Boss = "";
        public WorldSettings.EventBossEntry Entry = null!;
        public int LeaderId;
        public string Group = "";
        public string Zone = "";
        public double SpawnedAt;
        // The ground painted under it (WorldServer.EventArenas.cs); it stays after the boss goes. Null = no arena.
        public EventArena? Arena;
    }

    private static void UpdateEventBosses(Session s, List<(NetConnection Connection, float X, float Y)> players, double now, Action<string, string> log)
    {
        WorldSettings settings = WorldSettingsFile.Current;
        NetConnection? handle = Connected(s).FirstOrDefault();
        if (handle == null || s.Map == null) return;

        foreach (EventBossRun run in s.EventBosses.ToList())
        {
            if (!Enemies.IsAlive(handle, run.LeaderId))
            {
                s.EventBosses.Remove(run);
                Enemies.RemoveGroup(handle, run.Group, true, now);
                log("WORLD", "[world] event boss " + run.Boss + " (" + run.Zone + ") was defeated");
                Chat(s, EventBossText(run.Entry.AnnounceOnDeath, "{boss} has been defeated!", run.Boss, run.Zone));
                continue;
            }
            // Seen at any distance while eventBossAlwaysVisible is on (a change in world.json applies at once).
            Enemies.SetAlwaysKnown(handle, run.LeaderId, settings.EventBossAlwaysVisible);
            // A boss nobody kills leaves, but never in the middle of a fight.
            if (settings.EventBossLifetimeSeconds > 0f && now - run.SpawnedAt > settings.EventBossLifetimeSeconds && Enemies.GetPosition(handle, run.LeaderId, out float bx, out float by))
            {
                bool watched = players.Any(p => (p.X - bx) * (p.X - bx) + (p.Y - by) * (p.Y - by) < EventBossStayRadius * EventBossStayRadius);
                if (watched) continue;
                s.EventBosses.Remove(run);
                Enemies.RemoveGroup(handle, run.Group, false, now);
                log("WORLD", "[world] event boss " + run.Boss + " (" + run.Zone + ") left after " + (int)(now - run.SpawnedAt) + " s");
                Chat(s, run.Boss + " has left " + run.Zone + ".");
            }
        }

        if (!settings.EventBosses || settings.EventBossMaxAlive <= 0 || players.Count == 0) return;
        if (s.NextEventBossRollAt <= 0.0)
        {
            s.NextEventBossRollAt = now + settings.EventBossCheckSeconds;
            return;
        }
        if (now < s.NextEventBossRollAt) return;
        s.NextEventBossRollAt = now + settings.EventBossCheckSeconds;
        if (s.EventBosses.Count >= settings.EventBossMaxAlive || random.NextDouble() >= settings.EventBossChance) return;
        TrySpawnEventBoss(s, handle, players, settings, null, now, log, out _);
    }

    // Picks a boss of the list and a place and creates it. "only" forces one boss (the /eventboss command). Returns false and says why.
    private static bool TrySpawnEventBoss(Session s, NetConnection handle, List<(NetConnection Connection, float X, float Y)> players,
        WorldSettings settings, string? only, double now, Action<string, string> log, out string message)
    {
        message = "";
        if (players.Count == 0 || s.Map == null)
        {
            message = "no plane is flying in the world";
            return false;
        }
        Dictionary<string, (DateTime Start, DateTime End)> running = ScheduledEvents.Running();
        var candidates = new List<WorldSettings.EventBossEntry>();
        foreach (WorldSettings.EventBossEntry entry in settings.EventBossList)
        {
            if (only != null && !entry.Boss.Equals(only, StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.Weight <= 0f && only == null) continue;
            if (Enemies.FindUnit(entry.Boss) == null) continue;
            if (s.EventBosses.Any(r => r.Boss.Equals(entry.Boss, StringComparison.OrdinalIgnoreCase))) continue;
            if (only == null && entry.RequiredEvents.Any(id => !running.ContainsKey(id))) continue;
            candidates.Add(entry);
        }
        if (candidates.Count == 0)
        {
            message = only != null ? "'" + only + "' is not in eventBossList, is already alive, or is not in the game's catalog" : "no boss of eventBossList can appear now";
            return false;
        }

        // The boss by weight; when its zones have no free spot near the players, the next try takes another.
        WorldData.Region? region = null;
        WorldSettings.EventBossEntry? chosen = null;
        float x = 0f, y = 0f;
        var pool = new List<WorldSettings.EventBossEntry>(candidates);
        while (pool.Count > 0 && region == null)
        {
            float total = pool.Sum(e => only != null ? 1f : e.Weight);
            double roll = random.NextDouble() * total;
            WorldSettings.EventBossEntry pick = pool[pool.Count - 1];
            foreach (WorldSettings.EventBossEntry entry in pool)
            {
                roll -= only != null ? 1f : entry.Weight;
                if (roll <= 0.0)
                {
                    pick = entry;
                    break;
                }
            }
            pool.Remove(pick);
            if (FindEventBossSpot(s, players, pick, settings, out x, out y, out region)) chosen = pick;
        }
        if (region == null || chosen == null)
        {
            message = "no free spot in a fitting zone near the players";
            return false;
        }

        Enemies.UnitSummary unit = Enemies.FindUnit(chosen.Boss)!;
        string group = "event:" + chosen.Boss + ":" + (int)now;
        int id = CreateBoss(s, handle, region, unit, x, y, group, now, log, out string bossName, out int created);
        if (id == 0)
        {
            message = "the server could not create " + bossName + " (enemy limit)";
            return false;
        }
        var run = new EventBossRun { Boss = chosen.Boss, Entry = chosen, LeaderId = id, Group = group, Zone = region.ZoneName, SpawnedAt = now };
        s.EventBosses.Add(run);
        run.Arena = PaintEventArena(s, chosen, x, y, settings, log);
        Enemies.SetAlwaysKnown(handle, id, settings.EventBossAlwaysVisible);
        // Every quest pointer looks again on the next tick, so it turns to the new boss at once.
        s.GuidanceNext.Clear();
        message = bossName + " appeared in " + region.ZoneName + " at " + x.ToString("0") + ", " + y.ToString("0");
        log("WORLD", "[world] event boss " + message + (created > 0 ? " with " + created + " part(s)/minion(s)" : ""));
        Chat(s, EventBossText(chosen.AnnounceOnSpawn, "An event boss appeared in {zone}: {boss}.", bossName, region.ZoneName) + " " + Direction(x, y, players));
        return true;
    }

    // A free spot on land, in a zone that fits the entry, 140 to 420 units from a random player, out of the safe zone and the arenas.
    private static bool FindEventBossSpot(Session s, List<(NetConnection Connection, float X, float Y)> players, WorldSettings.EventBossEntry entry,
        WorldSettings settings, out float x, out float y, out WorldData.Region? region)
    {
        WorldMap map = s.Map!;
        float safe = settings.Spawn.SafeZoneRadius + 40f;
        for (int attempt = 0; attempt < 120; attempt++)
        {
            (NetConnection _, float px, float py) = players[random.Next(players.Count)];
            double angle = random.NextDouble() * Math.PI * 2.0;
            float distance = EventBossMinDistance + (float)random.NextDouble() * (EventBossMaxDistance - EventBossMinDistance);
            float tx = px + (float)Math.Sin(angle) * distance;
            float ty = py + (float)Math.Cos(angle) * distance;
            if (MathF.Sqrt(tx * tx + ty * ty) > s.Radius - settings.EdgeMargin - 20f) continue;
            if ((tx - settings.Spawn.X) * (tx - settings.Spawn.X) + (ty - settings.Spawn.Y) * (ty - settings.Spawn.Y) < safe * safe) continue;
            if (!map.IsOpenLand(tx, ty, 10f)) continue;
            WorldData.Region? found = map.RegionOfPoint(tx, ty);
            if (found == null || !EventBossZoneFits(entry, found)) continue;
            if (s.Sites.Any(site => site.Arena.Length > 0 && (site.X - tx) * (site.X - tx) + (site.Y - ty) * (site.Y - ty) < 45f * 45f)) continue;
            x = tx;
            y = ty;
            region = found;
            return true;
        }
        x = 0f;
        y = 0f;
        region = null;
        return false;
    }

    private static bool EventBossZoneFits(WorldSettings.EventBossEntry entry, WorldData.Region region)
    {
        if (region.Tier <= 0) return false;
        if (entry.Zones.Count > 0)
        {
            return entry.Zones.Any(z => z.Equals(region.ZoneName, StringComparison.OrdinalIgnoreCase) ||
                                        z.Equals(region.Name, StringComparison.OrdinalIgnoreCase) ||
                                        z.Equals(region.Base, StringComparison.OrdinalIgnoreCase));
        }
        return region.Tier >= entry.MinRegionTier;
    }

    // The event boss nearest to a point, for the quest pointer (Id 0 = none alive).
    private static (int Id, float Distance) NearestEventBoss(Session s, NetConnection handle, float px, float py)
    {
        int best = 0;
        float bestDistance = float.MaxValue;
        foreach (EventBossRun run in s.EventBosses)
        {
            if (!Enemies.GetPosition(handle, run.LeaderId, out float x, out float y)) continue;
            float d = Distance(x, y, px, py);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = run.LeaderId;
        }
        return (best, bestDistance);
    }

    private static string EventBossText(string template, string fallback, string boss, string zone)
    {
        string text = string.IsNullOrWhiteSpace(template) ? fallback : template;
        return text.Replace("{boss}", boss, StringComparison.OrdinalIgnoreCase).Replace("{zone}", zone, StringComparison.OrdinalIgnoreCase);
    }

    // /eventboss [unit]: an event boss now, for the host to test (it ignores the chance and the requiredEvents).
    private static bool EventBossCommand(NetServer server, NetConnection connection, string? argument, double now, Action<string, string> log)
    {
        lock (Game.Lock)
        {
            Session? s = session;
            if (s?.Map == null || !s.Members.Contains(connection))
            {
                WorldObjects.SendChat(server, connection, "/eventboss only works inside the open world.");
                return true;
            }
            NetConnection? handle = Connected(s).FirstOrDefault();
            if (handle == null) return true;
            List<(NetConnection Connection, float X, float Y)> players = Players(s);
            string? only = string.IsNullOrWhiteSpace(argument) ? null : argument.Trim();
            // A forced boss may appear even when the list is full: the host asked for it.
            bool ok = TrySpawnEventBoss(s, handle, players, WorldSettingsFile.Current, only ?? PickAny(WorldSettingsFile.Current), now, log, out string message);
            if (!ok) WorldObjects.SendChat(server, connection, "No event boss: " + message + ".");
            log("COMMAND", "[world] /eventboss " + (only ?? "") + ": " + (ok ? message : "refused, " + message));
            return true;
        }
    }

    private static string? PickAny(WorldSettings settings) =>
        settings.EventBossList.Count == 0 ? null : settings.EventBossList[random.Next(settings.EventBossList.Count)].Boss;
}
