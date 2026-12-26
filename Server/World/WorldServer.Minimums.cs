using Lidgren.Network;
using SteambirdsAi;

// Open world: the units kept alive per region (minimums) and the bosses placed for them.
public static partial class WorldServer
{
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
            // maxBossEnemies of the zone (the game's data: 100): the units it keeps, all lists together, never go over it.
            int zoneCap = WorldData.MaxKeptUnits(regionName);
            int keptHere = 0;
            foreach ((string unit, int count) in WorldEnemyLists.Minimums(regionName))
            {
                // A boss already counted as guarding Meowza still comes, so the island mission can be finished.
                if (!Finished(regionName, unit) && !IsGuard(s, regionName, unit)) continue;
                int have = KeptAlive(s, handle, regionName, unit);
                keptHere += have;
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
                int need = Math.Min(count - have, zoneCap - keptHere);
                int spawnedLeaders = 0;
                while (need > 0 && alive + made < cap)
                {
                    // secondsBetweenBosses of the game: one kept unit at a time, this many seconds apart (WorldSpawnRules).
                    if (settings.BossGapSeconds > 0f && now < s.NextKeptAt) break;
                    Site? free = NearestReadySite(s, regionName, unit, players, spawn2, now);
                    if (free == null) break;
                    // Each call looks at what is already alive, so a minimum that covers every form spawns the missing one.
                    int created = SpawnKept(s, handle, free, unit, settings, now, log);
                    if (created == 0)
                    {
                        free.ReadyAt = now + 30.0;
                        break;
                    }
                    if (settings.BossGapSeconds > 0f) s.NextKeptAt = now + settings.BossGapSeconds;
                    made += created;
                    need--;
                    keptHere++;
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
        // questSpawningDefaultMinPlayerSpawnDist of the game: a kept unit does not come in on top of a pilot (WorldSpawnRules).
        WorldSettings.EnemySettings keepSettings = WorldSettingsFile.Current.Enemies;
        float keepMin = SteambirdsShared.WorldSpawnRules.Effective(keepSettings.QuestSpawnMinDistance, keepSettings.SpawnRadius);
        float keepMin2 = keepMin * keepMin;
        foreach (Site site in s.Sites)
        {
            if (site.Active || now < site.ReadyAt) continue;
            if (!site.Region.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase)) continue;
            if (hasArena ? !site.Arena.Equals(unit, StringComparison.OrdinalIgnoreCase) : site.Arena.Length > 0) continue;
            if (site.Arena.Length == 0 && NearEventBoss(s, site.X, site.Y)) continue;
            float distance = NearestSquared(site, players);
            if (distance > spawn2 || distance >= bestDistance || distance < keepMin2) continue;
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
}
