using Lidgren.Network;
using SteambirdsAi;

// Open world: spawning the units of a site (families, pieces, formations).
public static partial class WorldServer
{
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
            size = DifficultyGroupSize(s, site, size);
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
