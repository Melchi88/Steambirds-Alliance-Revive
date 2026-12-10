using Lidgren.Network;

// The quest pointer of the open world: the brown circle at the edge of the screen that points at the next unit of the active
// quest, with that unit's picture and its distance.
//
// What is from the game: the pointer itself (the client's Radar and MiniRadar, driven by ClientChooseGuidanceTarget:
// Enemies.Guidance.cs), ServerSetPlayerActiveQuest when the player picks the active quest ([-], the quest log), and its timing,
// global config questGuidanceEnabled (true), questGuidanceInterval (8 seconds) and questGuidanceHysteresis (15). The original
// server picked the target again every questGuidanceInterval seconds and kept the unit "distantly viewed" so the player knows it at
// any distance.
// What is rebuilt (the server code that chose the target is not in the client):
//   - What the pointer shows follows the active quest. The island mission (WorldServer.Meowza.cs, the active quest when a player
//     arrives): the nearest boss still guarding Meowza. A Pub quest taken (Quests\QuestHandler.GuidanceUnits): the nearest unit of
//     its kill and collect goals that are not done yet (goals bound to a dungeon are left out). Anything else: no pointer.
//   - A new target replaces the current one only when it is closer by more than questGuidanceHysteresis units, so the pointer does
//     not flicker between two units. A target that dies is replaced at once.
//   - A boss the zones keep (a guard of Meowza, a world boss of a Pub quest) that is not in the world yet is spawned asleep where it
//     lives (its arena, or the site of its zone nearest to the player), so the pointer has a unit to show. An ordinary unit of a hunt
//     is only shown when one is alive somewhere in the world. While a unit is someone's target it is not taken away when every
//     player is far from it.
//   - The island pointer goes away for everyone when no guard is left.
//   - While an event boss is alive (WorldServer.EventBosses.cs, world.json "eventBossGuidance") the pointer shows the nearest event
//     boss, whatever the active quest; when it dies or leaves, the pointer goes back to the quest on the next tick.
public static partial class WorldServer
{
    private static float GuidanceInterval =>
        ConfigBinary.Loaded ? Math.Max(1f, ConfigBinary.Get("global")["questGuidanceInterval"].AsFloat(8f)) : 8f;

    private static float GuidanceHysteresis =>
        ConfigBinary.Loaded ? Math.Max(0f, ConfigBinary.Get("global")["questGuidanceHysteresis"].AsFloat(15f)) : 15f;

    private static bool GuidanceEnabled =>
        !ConfigBinary.Loaded || ConfigBinary.Get("global")["questGuidanceEnabled"].AsBool(true);

    private static bool IsIslandQuest(string questId) => questId.StartsWith("Q-island-", StringComparison.Ordinal);

    // The player chose the active quest ([-] in the quest box, a click in the quest log). The pointer is chosen again on the next tick.
    public static void ActiveQuestChanged(NetConnection connection, string questId, double now)
    {
        lock (Game.Lock)
        {
            Session? s = session;
            if (s == null || !s.Members.Contains(connection)) return;
            long peer = connection.RemoteUniqueIdentifier;
            s.ActiveQuest[peer] = questId ?? "";
            s.GuidanceNext.Remove(peer);
        }
    }

    // The quest the player has active here: the island mission until they pick another one (the world welcome makes it active).
    private static string ActiveQuestOf(Session s, long peer) =>
        s.ActiveQuest.TryGetValue(peer, out string? id) ? id : IslandQuestId("");

    private static void ClearGuidance(Session s, NetConnection connection, double now)
    {
        long peer = connection.RemoteUniqueIdentifier;
        if (!s.Guidance.Remove(peer)) return;
        NetConnection? handle = Connected(s).FirstOrDefault();
        if (handle != null) Enemies.SetGuidanceTarget(handle, connection, 0, now);
    }

    // One unit the pointer can show: a live one (Id != 0) or the site where a missing kept boss would come in.
    private readonly struct GuidanceSpot
    {
        public readonly int Id;
        public readonly Site? Place;
        public readonly string Unit;
        public readonly float X, Y;

        public GuidanceSpot(int id, Site? place, string unit, float x, float y)
        {
            Id = id;
            Place = place;
            Unit = unit;
            X = x;
            Y = y;
        }
    }

    private static void UpdateGuidance(Session s, List<(NetConnection Connection, float X, float Y)> players, double now,
        Action<string, string> log)
    {
        NetConnection? handle = Connected(s).FirstOrDefault();
        if (handle == null) return;

        // Players that left.
        var inside = new HashSet<long>(Connected(s).Select(c => c.RemoteUniqueIdentifier));
        foreach (long peer in s.Guidance.Keys.Where(p => !inside.Contains(p)).ToList()) s.Guidance.Remove(peer);
        foreach (long peer in s.GuidanceNext.Keys.Where(p => !inside.Contains(p)).ToList()) s.GuidanceNext.Remove(peer);
        foreach (long peer in s.ActiveQuest.Keys.Where(p => !inside.Contains(p)).ToList()) s.ActiveQuest.Remove(peer);

        if (!GuidanceEnabled)
        {
            foreach (NetConnection member in Connected(s)) ClearGuidance(s, member, now);
            return;
        }

        WorldSettings settings = WorldSettingsFile.Current;
        bool islandOn = settings.MeowzaGuidance && s.GuardsLeft.Values.Sum() > 0 && s.MeowzaAt == 0;
        List<GuidanceSpot>? guards = null;
        float hysteresis = GuidanceHysteresis;
        foreach ((NetConnection connection, float px, float py) in players)
        {
            long peer = connection.RemoteUniqueIdentifier;
            s.Guidance.TryGetValue(peer, out int current);
            // The current target died or was taken away: look again at once. Otherwise every questGuidanceInterval seconds.
            bool lost = current != 0 && !Enemies.IsAlive(handle, current);
            if (!lost && s.GuidanceNext.TryGetValue(peer, out double next) && now < next) continue;
            s.GuidanceNext[peer] = now + GuidanceInterval;

            // An event boss alive: the pointer shows the nearest one, whatever the active quest (eventBossGuidance).
            if (settings.EventBossGuidance && s.EventBosses.Count > 0)
            {
                (int bossId, float bossDistance) = NearestEventBoss(s, handle, px, py);
                if (bossId != 0)
                {
                    bool keep = current != 0 && current != bossId && s.EventBosses.Any(r => r.LeaderId == current) &&
                                Enemies.GetPosition(handle, current, out float hx, out float hy) &&
                                bossDistance + hysteresis >= Distance(hx, hy, px, py);
                    if (!keep && bossId != current)
                    {
                        s.Guidance[peer] = bossId;
                        Enemies.SetGuidanceTarget(handle, connection, bossId, now);
                    }
                    continue;
                }
            }

            string quest = ActiveQuestOf(s, peer);
            List<GuidanceSpot> live;
            IEnumerable<GuidanceSpot> missing;
            if (IsIslandQuest(quest))
            {
                if (!islandOn)
                {
                    ClearGuidance(s, connection, now);
                    continue;
                }
                live = guards ??= LiveGuards(s, handle);
                missing = MissingGuards(s, handle, px, py, now);
            }
            else
            {
                HashSet<string>? units = settings.QuestGuidance && quest.Length > 0 ? QuestHandler.GuidanceUnits(connection, quest) : null;
                if (units == null || units.Count == 0)
                {
                    ClearGuidance(s, connection, now);
                    continue;
                }
                live = Enemies.FindUnits(handle, units).Select(u => new GuidanceSpot(u.Id, null, u.Unit, u.X, u.Y)).ToList();
                missing = MissingKeptUnits(s, units, live, px, py, now);
            }

            GuidanceSpot? held = null;
            foreach (GuidanceSpot spot in live)
            {
                if (spot.Id == current) held = spot;
            }
            GuidanceSpot? best = null;
            float bestDistance = float.MaxValue;
            foreach (GuidanceSpot spot in live.Concat(missing))
            {
                float d = Distance(spot.X, spot.Y, px, py);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = spot;
                }
            }
            if (best == null)
            {
                ClearGuidance(s, connection, now);
                continue;
            }
            GuidanceSpot chosen = best.Value;
            if (held != null && chosen.Id != held.Value.Id && bestDistance + hysteresis >= Distance(held.Value.X, held.Value.Y, px, py))
                continue;   // not closer by enough: the pointer stays

            int id = chosen.Id;
            if (id == 0 && chosen.Place != null)
            {
                Site place = chosen.Place;
                if (SpawnKept(s, handle, place, chosen.Unit, settings.Enemies, now, log) == 0 || place.LeaderId == 0) continue;
                id = place.LeaderId;
                if (ReferenceEquals(live, guards)) live.Add(new GuidanceSpot(id, place, chosen.Unit, place.X, place.Y));
                log("WORLD", "[world] " + chosen.Unit + " (" + place.Region.Name + ") spawned at site " + place.Index +
                    " for the quest pointer of " + PlayerSessions.NameOf(connection) + " (" + bestDistance.ToString("0") + " units away)");
            }
            if (id == current) continue;
            s.Guidance[peer] = id;
            Enemies.SetGuidanceTarget(handle, connection, id, now);
        }
    }

    private static float Distance(float x, float y, float px, float py)
    {
        float dx = x - px, dy = y - py;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    // The guards of Meowza alive in the world now (kept leaders of a guard unit whose count is not done yet).
    private static List<GuidanceSpot> LiveGuards(Session s, NetConnection handle)
    {
        var list = new List<GuidanceSpot>();
        foreach (Site site in s.Sites)
        {
            if (!site.Active || site.Kept.Length == 0 || site.LeaderId == 0) continue;
            if (!s.GuardsLeft.TryGetValue(KeepKey(site.Region.Name, site.Kept), out int left) || left <= 0) continue;
            if (!Enemies.GetPosition(handle, site.LeaderId, out float x, out float y)) continue;
            list.Add(new GuidanceSpot(site.LeaderId, site, site.Kept, x, y));
        }
        return list;
    }

    // Guards that are not in the world (no player came near their zone, or they flew away): where each would come in.
    // A guard waiting its "wait time for spawn" after a death is not listed.
    private static IEnumerable<GuidanceSpot> MissingGuards(Session s, NetConnection handle, float px, float py, double now)
    {
        foreach (KeyValuePair<string, int> pair in s.GuardsLeft)
        {
            if (pair.Value <= 0) continue;
            if (s.KeepReadyAt.TryGetValue(pair.Key, out double ready) && now < ready) continue;
            string[] parts = pair.Key.Split('\n');
            if (parts.Length != 2) continue;
            string regionName = parts[0], unit = parts[1];
            if (KeptAlive(s, handle, regionName, unit) > 0) continue;
            Site? place = GuardPlace(s, regionName, unit, px, py, now);
            if (place != null) yield return new GuidanceSpot(0, place, unit, place.X, place.Y);
        }
    }

    // Units of a Pub quest that no zone has alive now but that a zone of this map keeps (a world boss): where each would come in.
    private static IEnumerable<GuidanceSpot> MissingKeptUnits(Session s, HashSet<string> units, List<GuidanceSpot> live, float px, float py,
        double now)
    {
        var alive = new HashSet<string>(live.Select(l => l.Unit), StringComparer.OrdinalIgnoreCase);
        foreach (WorldData.Region region in WorldData.Regions.Where(r => r.SortOrder >= 0))
        {
            if (!s.Sites.Any(site => site.Region == region)) continue;
            foreach ((string unit, int count) in WorldEnemyLists.Minimums(region.Name))
            {
                if (count <= 0 || !units.Contains(unit) || alive.Contains(unit)) continue;
                if (s.KeepReadyAt.TryGetValue(KeepKey(region.Name, unit), out double ready) && now < ready) continue;
                Site? place = GuardPlace(s, region.Name, unit, px, py, now);
                if (place != null) yield return new GuidanceSpot(0, place, unit, place.X, place.Y);
            }
        }
    }

    // The site a missing kept unit comes in at: its arena in this zone, else the free site of its zone nearest to the player.
    private static Site? GuardPlace(Session s, string regionName, string unit, float px, float py, double now)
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
            float d = Distance(site.X, site.Y, px, py);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = site;
        }
        return best;
    }
}
