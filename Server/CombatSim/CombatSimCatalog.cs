// combatSimulations from the game's configBinary: locations, modes, the day's variant, requirements,
// the temporary planes' rules and the leaderboard order. Wave lists are not in this file (see combatsim.json).

static class CombatSimCatalog
{
    public const float DefaultGraceSeconds = 5f;
    public const float DefaultJoinSeconds = 60f;
    public const int DefaultPageSize = 10;

    public static float StartGraceSeconds { get; private set; } = DefaultGraceSeconds;
    public static float GroupJoinSeconds { get; private set; } = DefaultJoinSeconds;
    public static int PageSize { get; private set; } = DefaultPageSize;

    private static readonly object gate = new object();
    private static bool loaded;
    private static Dictionary<string, Mode> modes = new Dictionary<string, Mode>(StringComparer.Ordinal);
    private static Dictionary<string, Variant> variants = new Dictionary<string, Variant>(StringComparer.Ordinal);

    public sealed class Mode
    {
        public string Id = "";
        public int Hash;
        public int Version = 1;
        public CombatSimSchedule Schedule = new CombatSimSchedule();
        public string PeriodFormat = "yyyy-MM-dd HH:mm";
        public TimeSpan PlayGrace = TimeSpan.FromHours(1);
        public TimeSpan ClaimWindow = TimeSpan.FromDays(2);
        public List<string> VariantIds = new List<string>();
    }

    public sealed class SortKey
    {
        public int Index;
        public bool Descending;
    }

    public sealed class Variant
    {
        public string Id = "";
        public bool Guild;
        public List<Requirement> Requirements = new List<Requirement>();
        public int AttemptsFree = 1;
        public string PriceCurrency = "";
        public int PriceAmount;
        public bool AttemptsByFlock = true;
        public int GroupSize = 1;
        public string Terrain = "DungeonCombatsim";
        public string BuffId = "";
        public float XpMultiplier = 1f;
        public List<BuildStep> Builds = new List<BuildStep>();
        public List<BuildFilter> Filters = new List<BuildFilter>();
        public List<int> SelectedCounts = new List<int>();
        public List<SortKey> Sorting = new List<SortKey>();
    }

    public sealed class Requirement
    {
        public int? PilotLevel;
        public bool? IsAdmin;
        public bool? IsTestEnv;
        public string Server = "";
        public bool? InGuild;
        public List<Requirement>? Or;
        public List<Requirement>? And;
        public List<Requirement>? Not;
    }

    public sealed class BuildStep
    {
        public string Mode = "one";
        public List<string> PlaneClass = new List<string>();
        public List<string> Variant = new List<string>();
        public List<int> Level = new List<int>();
        public List<int> EquipTier = new List<int>();
    }

    public sealed class FilterOption
    {
        public List<string> PlaneClass = new List<string>();
    }

    public sealed class BuildFilter
    {
        public string Mode = "one";
        public List<FilterOption> Options = new List<FilterOption>();
    }

    public readonly struct PlayerCheck
    {
        public int PilotLevel { get; init; }
        public bool IsAdmin { get; init; }
        public bool InGuild { get; init; }
    }

    public static void EnsureLoaded()
    {
        lock (gate)
        {
            if (loaded || !ConfigBinary.Loaded) return;
            loaded = true;
            ConfigNode root = ConfigBinary.Get("combatSimulations");
            if (root.IsMissing) return;

            StartGraceSeconds = root["startGracePeriod"].AsFloat(DefaultGraceSeconds);
            GroupJoinSeconds = root["groupJoinTimeout"].AsFloat(DefaultJoinSeconds);
            PageSize = Math.Max(1, root["leaderboardLimit"].AsInt(DefaultPageSize));

            var builtVariants = new Dictionary<string, Variant>(StringComparer.Ordinal);
            foreach (ConfigNode node in root["modeVariants"].Items)
            {
                Variant variant = ReadVariant(node);
                if (variant.Id.Length > 0) builtVariants[variant.Id] = variant;
            }

            var builtModes = new Dictionary<string, Mode>(StringComparer.Ordinal);
            foreach (ConfigNode node in root["modes"].Items)
            {
                string id = node["id"].AsString("");
                if (id.Length == 0) continue;
                var mode = new Mode
                {
                    Id = id,
                    Hash = node["hash"].AsInt(0),
                    Version = node["version"].AsInt(1),
                    Schedule = CombatSimSchedule.Parse(node["schedule"]),
                    PeriodFormat = node["periodFormat"].AsString("yyyy-MM-dd HH:mm"),
                    PlayGrace = node["playGracePeriod"].AsTimeSpan(TimeSpan.FromHours(1)),
                    ClaimWindow = node["postPeriodRewardClaimTimeout"].AsTimeSpan(TimeSpan.FromDays(2)),
                    VariantIds = node["variants"].AsStringList()
                };
                builtModes[id] = mode;
            }

            modes = builtModes;
            variants = builtVariants;
        }
    }

    public static Mode? GetMode(string? id)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(id)) return null;
        return modes.TryGetValue(id, out Mode? mode) ? mode : null;
    }

    public static Variant? GetVariant(string? id)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(id)) return null;
        return variants.TryGetValue(id, out Variant? variant) ? variant : null;
    }

    public static IEnumerable<Mode> Modes
    {
        get
        {
            EnsureLoaded();
            return modes.Values;
        }
    }

    // CombatSimModeConfig.GetVariant: Rng.Create(mode id, period) then one of the variant objects.
    public static Variant? VariantFor(Mode mode, int periodUnix)
    {
        var list = new List<Variant>();
        foreach (string id in mode.VariantIds)
        {
            Variant? variant = GetVariant(id);
            if (variant != null) list.Add(variant);
        }
        if (list.Count == 0) return null;
        CombatSimRng rng = CombatSimRng.FromModePeriod(mode.Id, periodUnix);
        return rng.Choose(list);
    }

    public static int CurrentPeriodUnix(Mode mode, DateTime utc)
    {
        DateTime period = mode.Schedule.PeriodContaining(utc);
        return Unix(period);
    }

    public static DateTime PeriodEnd(Mode mode, int periodUnix) =>
        mode.Schedule.NextAfter(FromUnix(periodUnix));

    public static int Unix(DateTime utc)
    {
        DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return (int)(utc.ToUniversalTime() - epoch).TotalSeconds;
    }

    public static DateTime FromUnix(int unix)
    {
        return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix);
    }

    // modeId_version_period, plus _flockId when the variant is a flock mode and attempts are split by flock.
    public static string AttemptKey(Mode mode, Variant variant, int periodUnix, string? flockId)
    {
        string key = mode.Id + "_" + mode.Version + "_" + periodUnix;
        if (variant.Guild && variant.AttemptsByFlock && !string.IsNullOrEmpty(flockId))
            key = key + "_" + flockId;
        return key;
    }

    public static bool RequirementsPass(Variant variant, PlayerCheck player, bool onNexus, out string reason)
    {
        reason = "";
        if (variant.Requirements.Count == 0) return true;
        if (Satisfied(variant.Requirements, player, onNexus, orMode: false)) return true;
        reason = RequirementText(variant, player, onNexus);
        return false;
    }

    private static string RequirementText(Variant variant, PlayerCheck player, bool onNexus)
    {
        foreach (Requirement req in variant.Requirements)
        {
            if (req.PilotLevel.HasValue && player.PilotLevel < req.PilotLevel.Value)
                return "Pilot rank " + req.PilotLevel.Value + " is required.";
            if (req.InGuild == true && !player.InGuild)
                return "A flock is required.";
            if (req.IsAdmin == true && !player.IsAdmin)
                return "This mode is for an admin.";
            if (req.IsTestEnv == true)
                return "This mode is not available on this server.";
            if (req.Server.Length > 0 && !onNexus)
                return "Combat Sim is joined from the Nexus.";
        }
        return "The requirements for this mode are not met.";
    }

    // CombatSimRequirementConfig.IsSatisfied. isTestEnv is false on this server.
    private static bool Satisfied(List<Requirement> reqs, PlayerCheck player, bool onNexus, bool orMode)
    {
        foreach (Requirement req in reqs)
        {
            if (req.Or != null)
            {
                if (Satisfied(req.Or, player, onNexus, true))
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
            if (req.Not != null)
            {
                if (!Satisfied(req.Not, player, onNexus, false))
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
            if (req.And != null)
            {
                if (Satisfied(req.And, player, onNexus, false))
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
            if (req.PilotLevel.HasValue)
            {
                if (player.PilotLevel >= req.PilotLevel.Value)
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
            if (req.IsAdmin.HasValue)
            {
                if (player.IsAdmin == req.IsAdmin.Value)
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
            if (req.IsTestEnv.HasValue)
            {
                if (false == req.IsTestEnv.Value)
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
            if (req.Server.Length > 0)
            {
                bool here = onNexus && req.Server.Equals("nexus", StringComparison.OrdinalIgnoreCase);
                if (!req.Server.Equals("nexus", StringComparison.OrdinalIgnoreCase))
                    here = false;
                if (here)
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
            if (req.InGuild.HasValue)
            {
                if (player.InGuild == req.InGuild.Value)
                {
                    if (orMode) return true;
                }
                else if (!orMode) return false;
            }
        }
        return !orMode;
    }

    private static Variant ReadVariant(ConfigNode node)
    {
        var variant = new Variant
        {
            Id = node["id"].AsString(""),
            Guild = node["type"].AsString("solo").Equals("guild", StringComparison.OrdinalIgnoreCase),
            AttemptsFree = node.Has("attemptsFree") ? node["attemptsFree"].AsInt(1) : 1,
            AttemptsByFlock = !node.Has("attemptsSegmentedByGuild") || node["attemptsSegmentedByGuild"].AsBool(true),
            GroupSize = Math.Max(1, node["groupSize"].AsInt(1)),
            BuffId = node["playerBuffOnSpawn"].AsString("")
        };
        List<string> dungeons = node["dungeons"].AsStringList();
        if (dungeons.Count > 0) variant.Terrain = dungeons[0];

        ConfigNode price = node["attemptPrice"]["price"];
        if (!price.IsMissing)
        {
            variant.PriceCurrency = price["currency"].AsString("");
            variant.PriceAmount = price["amount"].AsInt(0);
        }

        foreach (ConfigNode req in node["requirements"].Items)
            variant.Requirements.Add(ReadRequirement(req));
        foreach (ConfigNode step in node["characterBuilds"].Items)
            variant.Builds.Add(ReadStep(step));
        foreach (ConfigNode filter in node["characterBuildFilters"].Items)
            variant.Filters.Add(ReadFilter(filter));
        foreach (ConfigNode count in node["characterBuildsSelected"].Items)
        {
            int n = count.AsInt(0);
            if (n > 0) variant.SelectedCounts.Add(n);
        }
        foreach (ConfigNode sort in node["leaderboardSorting"].Items)
        {
            variant.Sorting.Add(new SortKey
            {
                Index = SortIndex(sort["val"].AsString("progressA")),
                Descending = sort["order"].AsString("ASC").Equals("DESC", StringComparison.OrdinalIgnoreCase)
            });
        }
        variant.XpMultiplier = XpOf(variant.BuffId);
        return variant;
    }

    private static Requirement ReadRequirement(ConfigNode node)
    {
        var req = new Requirement
        {
            PilotLevel = node.Has("pilotLevelAboveOrEq") ? node["pilotLevelAboveOrEq"].AsNullableInt() : null,
            IsAdmin = node.Has("isAdmin") ? node["isAdmin"].AsBool(false) : null,
            IsTestEnv = node.Has("isTestEnv") ? node["isTestEnv"].AsBool(false) : null,
            Server = node["server"].AsString(""),
            InGuild = node.Has("inGuild") ? node["inGuild"].AsBool(false) : null
        };
        if (node.Has("or")) req.Or = node["or"].Items.Select(ReadRequirement).ToList();
        if (node.Has("and")) req.And = node["and"].Items.Select(ReadRequirement).ToList();
        if (node.Has("not")) req.Not = node["not"].Items.Select(ReadRequirement).ToList();
        return req;
    }

    private static BuildStep ReadStep(ConfigNode node) => new BuildStep
    {
        Mode = node["mode"].AsString("one").Trim().ToLowerInvariant(),
        PlaneClass = node["planeClass"].AsStringList(),
        Variant = node["variant"].AsStringList(),
        Level = Ints(node["level"]),
        EquipTier = Ints(node["equipTier"])
    };

    private static BuildFilter ReadFilter(ConfigNode node)
    {
        var filter = new BuildFilter { Mode = node["mode"].AsString("one").Trim().ToLowerInvariant() };
        foreach (ConfigNode option in node["options"].Items)
            filter.Options.Add(new FilterOption { PlaneClass = option["planeClass"].AsStringList() });
        return filter;
    }

    private static List<int> Ints(ConfigNode node)
    {
        var list = new List<int>();
        foreach (ConfigNode item in node.Items)
            list.Add(item.AsInt(0));
        return list;
    }

    // CombatSimLeaderboardValue order: progressA, progressB, progressC, planeXp, timePlayed, pilotRank, planeClass.
    private static int SortIndex(string name)
    {
        return name.Trim().ToLowerInvariant() switch
        {
            "progressb" => 1,
            "progressc" => 2,
            "planexp" => 3,
            "timeplayed" => 4,
            "pilotrank" => 5,
            "planeclass" => 6,
            _ => 0
        };
    }

    private static float XpOf(string buffId)
    {
        if (buffId.Length == 0 || !ConfigBinary.Loaded) return 1f;
        foreach (ConfigNode buff in ConfigBinary.Get("buffs").Items)
        {
            if (!buff["id"].AsString("").Equals(buffId, StringComparison.Ordinal)) continue;
            float factor = 1f;
            foreach (ConfigNode effect in buff["effects"].Items)
            {
                ConfigNode stat = effect["statMod"];
                if (!stat["name"].AsString("").Equals("xpMod", StringComparison.OrdinalIgnoreCase)) continue;
                if (!stat["math"].AsString("").Equals("multiply", StringComparison.OrdinalIgnoreCase)) continue;
                float amount = stat["amount"].AsFloat(1f);
                if (amount > 0f) factor *= amount;
            }
            return factor;
        }
        return 1f;
    }
}
