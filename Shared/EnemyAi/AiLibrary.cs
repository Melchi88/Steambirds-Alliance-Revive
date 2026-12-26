using System.Text.Json;

namespace SteambirdsAi;

public sealed class AiProblem
{
    public AiProblem(bool error, string where, string text)
    {
        Error = error;
        Where = where;
        Text = text;
    }

    public bool Error { get; }
    public string Where { get; }
    public string Text { get; }

    public override string ToString() => (Error ? "error " : "warning ") + Where + ": " + Text;
}

// A state ready to run: its behavior is already resolved (a behavior file or its own values).
public sealed class AiCompiledState
{
    public string Id = "";
    public string BehaviorId = "";
    public AiMove Move = new AiMove { Mode = "hold" };
    public AiFire Fire = new AiFire();
    public AiContact Contact = new AiContact();
    public bool SelfDestruct;
    // Units the blast of SelfDestruct destroys too, within BlastRadius (AiStateFile.BlastKills). Empty = none.
    public string BlastKills = "";
    public float BlastRadius;
    // With SelfDestruct: the blast fires none of the brain's DeathGuns (AiStateFile.NoDeathGuns).
    public bool NoDeathGuns;
    // The unit stays on the player that made the state start (AiStateFile.LockTarget).
    public bool LockTarget;
    // AiStateFile.Despawn: the unit vanishes when the state starts.
    public bool Despawn;
    // AiStateFile.DespawnSummons / Heal (the fraction, 0 to 1), applied when the state starts.
    public bool DespawnSummons;
    // AiStateFile.DespawnSummonsUnit: only the summons of that unit go. Empty = all of them.
    public string DespawnSummonsUnit = "";
    // True when entering this state sends a summon of that unit (its summon line's "unit") away. One rule for the server, the
    // simulator and the runtime's caps.
    public bool DespawnsSummon(string? unit) =>
        DespawnSummons && (DespawnSummonsUnit.Length == 0 || string.Equals(DespawnSummonsUnit, (unit ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
    public float Heal;
    public string Message = "";
    public string Bark = "";
    // The unit that says it (AiStateFile.BarkBy). Empty = the unit itself.
    public string BarkBy = "";
    // Quick chat id shown over the unit's head when the state starts (AiStateFile.Emote), in the game's spelling. Empty = none.
    public string Emote = "";
    // Summons of the state (empty = none). SummonType is the first line, kept so older readers still see something.
    public AiSummonEntry[] Summons = Array.Empty<AiSummonEntry>();
    public string SummonType = "";
    public int SummonCount = 1;
    public float SummonEvery;
    public int SummonMax;
    public bool Shield;
    public float ShieldSeconds;
    public string ShieldEffect = "";
    // The unit turns into this game unit when the state starts (AiStateFile.Becomes); empty = it does not.
    public string Becomes = "";
    public string BecomesAi = "";
    public string BecomesState = "";
    // Visual effect from this state on. Empty = keeps the one the unit has, or with ClearEffect none.
    public string Effect = "";
    // The second one, shown together with Effect or a shield's look (AiStateFile.Effect2).
    public string Effect2 = "";
    public bool ClearEffect;
    // Short effect played when the state starts and every WarningEvery seconds (AiStateFile.Warning). Empty = none.
    public string Warning = "";
    public float WarningEvery = 1f;
    // The warning plays again at each corner of the move (AiStateFile.WarningOn "corner"), not every WarningEvery seconds.
    public bool WarningOnCorner;
    // Engine plume while the state lasts (EngineTrails). Empty = none.
    public string Trail = "";
    public bool? Homing;
    public AiCompiledTransition[] Transitions = Array.Empty<AiCompiledTransition>();
}

public sealed class AiCompiledTransition
{
    public int To;
    public AiCondition[] When = Array.Empty<AiCondition>();
}

// An AI ready to run (see AiRuntime).
public sealed class AiBrain
{
    public string Id = "";
    public string Name = "";
    // ai\formations file this AI brings with it. Empty = none.
    public string Formation = "";
    public int Initial;
    // Some state summons units or a condition counts them: the caller must fill AiSense.SummonsAlive.
    public bool NeedsSummonCount;
    // Some state locks on a player (lockTarget): the caller must fill AiSense.Players.
    public bool LocksTarget;
    // Some state keeps pace with the drill: the caller must fill AiSense.PaceSpeed.
    public bool NeedsPace;
    // When the unit dies, what it summoned dies KillSummonsAfter seconds later (AiBrainFile.KillSummonsOnDeath).
    public bool KillSummonsOnDeath;
    public float KillSummonsAfter;
    public float KillSummonsAfterMax;
    // Seconds from the death of the summoner to the death of one summon. roll is 0 to 1, drawn once for each summon.
    public float KillSummonsWait(double roll) => KillSummonsAfterMax > KillSummonsAfter
        ? KillSummonsAfter + (KillSummonsAfterMax - KillSummonsAfter) * (float)roll
        : KillSummonsAfter;
    // AiBrainFile.ComesAlone: the open world places the unit without the rest of its group.
    public bool ComesAlone;
    // Units left where the unit dies (AiBrainFile.DeathSummons): each line already has a unit, a count above 0 and a place.
    public AiSummonEntry[] DeathSummons = Array.Empty<AiSummonEntry>();
    // Gun mounts fired once as the unit dies (AiBrainFile.DeathGuns).
    public int[] DeathGuns = Array.Empty<int>();
    // Line said in the dialogue box as the unit dies, and the portrait beside it (AiBrainFile.DeathBark). Empty = none.
    public string DeathBark = "";
    public string DeathBarkPortrait = "";
    // Sent away by its summoner's despawnSummons, the unit blows up instead of vanishing (AiBrainFile.ExplodeOnDespawn).
    public bool ExplodeOnDespawn;
    // AiBrainFile.HomeLimit: the half side of the square around home the unit stays in. 0 = none.
    public float HomeLimit;
    // The state the unit goes to instead of dying the first time its health runs out (AiBrainFile.DownedState). -1 = it dies.
    public int Downed = -1;
    // Seconds before the first shot after the unit wakes up. Null = the unit type's own.
    public float? FirstShotDelay;
    // The unit blows up by itself this many seconds after it wakes up. 0 = never.
    public float DurationSeconds;
    // Short effect played again and again in every state (AiBrainFile.LoopEffect). Empty = none.
    public string LoopEffect = "";
    public float LoopEffectEvery = 1f;
    public float LoopEffectX;
    public float LoopEffectY;
    // Never needed to clear a dungeon room or to call its next wave.
    public bool ExcludeFromRoomClear;
    public AiCompiledState[] States = Array.Empty<AiCompiledState>();

    public int IndexOf(string stateId)
    {
        for (int i = 0; i < States.Length; i++)
            if (string.Equals(States[i].Id, stateId, StringComparison.Ordinal)) return i;
        return -1;
    }

    // The body does not look at the player. A steps path faces along the step. The Laser Fence (grid) stands still and
    // shoots a fixed pattern, so it faces up the map; other fixed flights are born facing the player, because that is
    // how they shoot. A gun that aims still tracks the player on its own mount.
    public bool BodyIgnoresPlayer()
    {
        if (string.Equals(Id, "grid", StringComparison.OrdinalIgnoreCase)) return true;
        if (Initial < 0 || Initial >= States.Length) return false;
        string mode = (States[Initial].Move.Mode ?? "").Trim().ToLowerInvariant();
        return mode == "steps";
    }
}

// All the AI files of a folder (ai\behaviors and ai\brains). Loading never throws: a file that cannot be read becomes a
// problem in the list and the others still load.
public sealed class AiLibrary
{
    public readonly Dictionary<string, AiBehaviorFile> Behaviors = new Dictionary<string, AiBehaviorFile>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, AiBrainFile> BrainFiles = new Dictionary<string, AiBrainFile>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, AiBrain> Brains = new Dictionary<string, AiBrain>(StringComparer.OrdinalIgnoreCase);
    // Where each brain file is: id -> folder inside brains\ ("generic", "world", "dungeons/arena"; "" = loose in brains\).
    public readonly Dictionary<string, string> BrainOrigins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public readonly List<AiProblem> Problems = new List<AiProblem>();

    public string Folder { get; private set; } = "";

    public AiBrain? Get(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return Brains.TryGetValue(AiCatalog.IdOfReference(id), out AiBrain? brain) ? brain : null;
    }

    public static string BehaviorsPath(string folder) => Path.Combine(folder, AiCatalog.BehaviorsFolder);

    public static string BrainsPath(string folder) => Path.Combine(folder, AiCatalog.BrainsFolder);

    // The folder of a brain file inside brains\, with "/" as the separator ("generic", "dungeons/arena"; "" = loose in brains\).
    public static string OriginOf(string brainsFolder, string filePath)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        string root = Path.GetFullPath(brainsFolder);
        if (dir == null || string.Equals(dir.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return "";
        string relative = Path.GetRelativePath(root, dir);
        return relative.Replace('\\', '/');
    }

    // generic = the AI works for any unit (it lives in brains\generic).
    public static bool IsGenericOrigin(string origin) => string.Equals(origin, AiCatalog.GenericFolder, StringComparison.OrdinalIgnoreCase);

    // The AI may be given to this unit (the game's unit name): generic AIs fit any unit; the others fit the units they list.
    public bool Applies(string id, string unit)
    {
        if (!BrainFiles.TryGetValue(id, out AiBrainFile? file)) return false;
        bool generic = BrainOrigins.TryGetValue(id, out string? origin) && IsGenericOrigin(origin);
        return Applies(generic, file.Units, new[] { unit });
    }

    // The rule on its own (the launcher also uses it on files it has open): a generic AI fits any unit; the others fit the units they
    // list. unitNames are the options of one unit type ("a|b" = a or b).
    public static bool Applies(bool generic, IEnumerable<string>? madeFor, IEnumerable<string> unitNames)
    {
        if (generic) return true;
        if (madeFor == null) return false;
        return madeFor.Any(u => unitNames.Any(n => string.Equals((u ?? "").Trim(), (n ?? "").Trim(), StringComparison.OrdinalIgnoreCase)));
    }

    // The AIs a unit can use: first the ones made for it (not generic), then the generic ones; each group by id.
    public List<(string Id, bool Specific)> ApplicableTo(IEnumerable<string> unitNames)
    {
        string[] names = unitNames.ToArray();
        var specific = new List<string>();
        var generic = new List<string>();
        foreach (KeyValuePair<string, AiBrainFile> pair in BrainFiles)
        {
            bool isGeneric = BrainOrigins.TryGetValue(pair.Key, out string? origin) && IsGenericOrigin(origin);
            if (isGeneric) generic.Add(pair.Key);
            else if (Applies(false, pair.Value.Units, names)) specific.Add(pair.Key);
        }
        specific.Sort(StringComparer.OrdinalIgnoreCase);
        generic.Sort(StringComparer.OrdinalIgnoreCase);
        return specific.Select(id => (id, true)).Concat(generic.Select(id => (id, false))).ToList();
    }

    // The one AI in brains\world whose units list names this template (the Ambassador for ufo, the Inquisitor for highmountainhunter).
    // Null when none do, or when more than one does: the host picks among those in the launcher. The server and the launcher both
    // use it to say which AI an open-world unit runs when nobody picked one.
    // A unit with none there gets its converted original (brains\original), so a hand-made AI always wins over the original one.
    // finishedOnly (world.json enemies.readyOnly): AIs that are not finished are passed over, so the original one can take the place
    // of an unfinished one.
    public string? WorldAiMadeFor(string template, bool finishedOnly = false)
    {
        List<string> made = MadeFor(AiCatalog.WorldFolder, template);
        if (finishedOnly) made = made.Where(IsFinished).ToList();
        if (made.Count == 0)
        {
            made = MadeFor(AiCatalog.OriginalFolder, template);
            if (finishedOnly) made = made.Where(IsFinished).ToList();
        }
        return made.Count == 1 ? made[0] : null;
    }

    private bool IsFinished(string id) => BrainFiles.TryGetValue(id, out AiBrainFile? file) && AiCredits.IsReady(file.MadeBy, file.Ready);

    // Whether a unit counts as finished, by the AI it would run and the formations it could be born with. An AI made for units is
    // finished or not by itself. With a generic AI (or none) nobody made anything for the unit, so only a finished formation counts.
    public bool IsFinishedUnit(string? aiId, IEnumerable<FormationFile> formations)
    {
        string id = AiCatalog.IdOfReference(aiId ?? "");
        bool own = BrainFiles.ContainsKey(id) && !(BrainOrigins.TryGetValue(id, out string? origin) && IsGenericOrigin(origin));
        return own ? IsFinished(id) : formations.Any(f => AiCredits.IsReady(f.MadeBy, f.Ready));
    }

    // The AIs of one folder of brains\ that list this template.
    private List<string> MadeFor(string folder, string template) =>
        BrainFiles.Where(p => BrainOrigins.TryGetValue(p.Key, out string? origin) && string.Equals(origin, folder, StringComparison.OrdinalIgnoreCase) &&
                              Brains.ContainsKey(p.Key) && Applies(false, p.Value.Units, new[] { template }))
            .Select(p => p.Key).ToList();

    // Changes when a file is added, removed or saved: the server compares it every few seconds.
    public static string Signature(string folder)
    {
        long sum = 0;
        int count = 0;
        try
        {
            foreach (string sub in new[] { BehaviorsPath(folder), BrainsPath(folder), Path.Combine(folder, AiCatalog.FormationsFolder) })
            {
                if (!Directory.Exists(sub)) continue;
                // The size and the date come with the listing of the folder (one pass: no call per file), and the server and the launcher ask for this often.
                foreach (FileInfo file in new DirectoryInfo(sub).EnumerateFiles("*.json", SearchOption.AllDirectories))
                {
                    count++;
                    sum += file.LastWriteTimeUtc.Ticks / 10000 + file.Length;
                }
            }
        }
        catch (IOException)
        {
            // Being written right now: the signature changes again when it is done.
        }
        return count + ":" + sum;
    }

    public static AiLibrary Load(string folder)
    {
        var library = new AiLibrary { Folder = folder };

        foreach (string path in Files(BehaviorsPath(folder)))
        {
            string id = AiCatalog.CleanId(Path.GetFileNameWithoutExtension(path));
            try
            {
                AiBehaviorFile file = AiJson.ParseBehavior(ReadShared(path));
                CheckFileId(library, path, id, file.Id);
                library.Behaviors[id] = file;
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                library.Problems.Add(new AiProblem(true, "behaviors\\" + Path.GetRelativePath(BehaviorsPath(folder), path), e.Message));
            }
        }

        // Files in the folders (generic, world, dungeons) come first: a loose file left in brains\ by the old layout loses to them.
        string brainsRoot = Path.GetFullPath(BrainsPath(folder));
        foreach (string path in Files(BrainsPath(folder)).OrderBy(f =>
                     string.Equals(Path.GetDirectoryName(Path.GetFullPath(f)), brainsRoot, StringComparison.OrdinalIgnoreCase) ? 1 : 0))
        {
            string id = AiCatalog.CleanId(Path.GetFileNameWithoutExtension(path));
            try
            {
                AiBrainFile file = AiJson.ParseBrain(ReadShared(path));
                CheckFileId(library, path, id, file.Id);
                if (library.BrainFiles.ContainsKey(id))
                {
                    library.Problems.Add(new AiProblem(OriginOf(BrainsPath(folder), path).Length > 0, "brains\\" + Path.GetRelativePath(BrainsPath(folder), path),
                        "another AI file already has the id \"" + id + "\" (in " + library.BrainOrigins[id] + "): this one is ignored"));
                    continue;
                }
                library.BrainFiles[id] = file;
                library.BrainOrigins[id] = OriginOf(BrainsPath(folder), path);
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                library.Problems.Add(new AiProblem(true, "brains\\" + Path.GetRelativePath(BrainsPath(folder), path), e.Message));
            }
        }

        foreach (KeyValuePair<string, AiBehaviorFile> pair in library.Behaviors)
            library.Problems.AddRange(CheckBehavior(pair.Key, pair.Value));

        foreach (KeyValuePair<string, AiBrainFile> pair in library.BrainFiles)
        {
            AiBrain? brain = Compile(pair.Key, pair.Value, library.FindBehavior, library.Problems);
            if (brain != null) library.Brains[pair.Key] = brain;
        }
        return library;
    }

    public AiBehaviorFile? FindBehavior(string id)
    {
        return Behaviors.TryGetValue((id ?? "").Trim(), out AiBehaviorFile? file) ? file : null;
    }

    // Every .json of the folder and of the folders inside it (brains are sorted into generic\, world\ and dungeons\<name>\).
    private static IEnumerable<string> Files(string folder)
    {
        if (!Directory.Exists(folder)) return Array.Empty<string>();
        return Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void CheckFileId(AiLibrary library, string path, string id, string? inFile)
    {
        if (id.Length == 0)
            library.Problems.Add(new AiProblem(true, Path.GetFileName(path), "the file name has no letters or digits"));
        else if (!string.IsNullOrWhiteSpace(inFile) && !string.Equals(inFile, id, StringComparison.OrdinalIgnoreCase))
            library.Problems.Add(new AiProblem(false, Path.GetFileName(path), "the \"id\" inside (" + inFile + ") is not the file name: the file name is used"));
    }

    // ------------------------------------------------------------------ checks and compile

    public static List<AiProblem> CheckBehavior(string id, AiBehaviorFile file)
    {
        var problems = new List<AiProblem>();
        string where = "behavior " + id;
        CheckMove(problems, where, file.Move);
        CheckFire(problems, where, file.Fire);
        return problems;
    }

    private static AiSummonEntry[] CompileSummons(AiStateFile state, List<AiProblem> problems, string where)
    {
        var lines = new List<AiSummonEntry>();
        if (state.Summons != null && state.Summons.Count > 0)
        {
            foreach (AiSummonEntry line in state.Summons)
            {
                // A line with no unit summons nothing, unless it fills a piece of the formation ("member:<id>"): the piece names the unit.
                if (line == null || (string.IsNullOrWhiteSpace(line.Unit) && !AiSummonEntry.IsMemberPlace(line.Place))) continue;
                lines.Add(NormalizeSummon(line, problems, where));
            }
        }
        else if (!string.IsNullOrWhiteSpace(state.Summon))
        {
            lines.Add(NormalizeSummon(new AiSummonEntry
            {
                Unit = state.Summon!.Trim(),
                Ai = state.SummonAi ?? "",
                Role = state.SummonRole ?? "",
                Place = string.IsNullOrWhiteSpace(state.SummonPlace) ? "behind" : state.SummonPlace!.Trim(),
                Count = state.SummonCount,
                Every = state.SummonEvery,
                Max = state.SummonMax,
                Distance = state.SummonDistance ?? AiSummonEntry.DefaultDistance,
                Angle = state.SummonAngle,
                Facing = state.SummonFacing ?? "",
                Turn = state.SummonTurn,
                On = state.SummonOn ?? "",
                KeepTimer = state.SummonKeepTimer
            }, problems, where));
        }
        return lines.ToArray();
    }

    // The units left where the unit dies. A line with no unit or with amount 0 leaves nothing; an empty place is "here" (the spot of the
    // death), and a piece of the formation cannot be filled by a unit that is already dead.
    private static AiSummonEntry[] CompileDeathSummons(AiBrainFile file, List<AiProblem> problems, string where)
    {
        if (file.DeathSummons == null || file.DeathSummons.Count == 0) return Array.Empty<AiSummonEntry>();
        var lines = new List<AiSummonEntry>();
        string at = where + ", death summons";
        foreach (AiDeathSummon line in file.DeathSummons)
        {
            if (line == null || string.IsNullOrWhiteSpace(line.Unit)) continue;
            if (AiSummonEntry.IsMemberPlace(line.Place))
            {
                problems.Add(new AiProblem(false, at, "\"" + line.Unit.Trim() + "\" cannot fill a piece of the formation when the unit dies: the line is skipped"));
                continue;
            }
            AiSummonEntry clean = NormalizeSummon(new AiSummonEntry
            {
                Unit = line.Unit,
                Ai = line.Ai ?? "",
                Place = string.IsNullOrWhiteSpace(line.Place) ? "here" : line.Place,
                Count = line.Count,
                Distance = line.Distance,
                Angle = line.Angle,
                Facing = line.Facing ?? "",
                Turn = line.Turn
            }, problems, at);
            if (clean.Count > 0) lines.Add(clean);
        }
        return lines.ToArray();
    }

    private static AiSummonEntry NormalizeSummon(AiSummonEntry line, List<AiProblem> problems, string where)
    {
        // 0 summons nothing. A missing count stays 1 (the property default); only an explicit 0 is skipped.
        int count = line.Count < 0 ? 0 : line.Count;
        if (count > 30)
        {
            problems.Add(new AiProblem(false, where, "summons at most 30 units at a time: 30 are used"));
            count = 30;
        }
        float every = Math.Max(0f, line.Every);
        if (every > 0f && every < 0.1f) every = 0.1f;
        string to = (line.To ?? "").Trim().ToLowerInvariant();
        if (to.Length > 0 && !to.StartsWith("point:", StringComparison.Ordinal))
        {
            problems.Add(new AiProblem(false, where, "\"to\" is a formation point (point:formation/id), not \"" + to + "\": it is not read"));
            to = "";
        }
        return new AiSummonEntry
        {
            Id = line.Id ?? "",
            Unit = (line.Unit ?? "").Trim(),
            Ai = (line.Ai ?? "").Trim(),
            Role = (line.Role ?? "").Trim(),
            Place = string.IsNullOrWhiteSpace(line.Place) ? "behind" : line.Place.Trim().ToLowerInvariant(),
            To = to,
            Count = count,
            Every = every,
            Max = Math.Max(0, line.Max),
            Distance = AiSummonEntry.LineDistance(line.Place, line.Distance),
            Angle = line.Angle,
            Relative = line.Relative,
            ArcFrom = Math.Clamp(line.ArcFrom, -180f, 180f),
            ArcTo = Math.Clamp(line.ArcTo, -180f, 180f),
            Within = Math.Max(0f, line.Within),
            Facing = CleanFacing(line.Facing, problems, where),
            Turn = line.Turn,
            Gap = Math.Clamp(line.Gap, 0f, 180f),
            On = CleanSummonOn(line.On, problems, where),
            KeepTimer = line.KeepTimer,
            Timer = (line.Timer ?? "").Trim(),
            Delay = CleanDelay(line, problems, where),
            AfterGone = CleanAfterGone(line, every, problems, where)
        };
    }

    private static bool CleanAfterGone(AiSummonEntry line, float every, List<AiProblem> problems, string where)
    {
        if (!line.AfterGone) return false;
        if (AiSummonEntry.IsCorner(line.On))
        {
            problems.Add(new AiProblem(false, where, "a corner summon has no timer: \"afterGone\" is not read"));
            return false;
        }
        if (every <= 0f)
        {
            problems.Add(new AiProblem(false, where, "\"afterGone\" needs \"every\" above 0: it is not read"));
            return false;
        }
        return true;
    }

    private static float CleanDelay(AiSummonEntry line, List<AiProblem> problems, string where)
    {
        if (line.Delay < 0f)
        {
            problems.Add(new AiProblem(false, where, "a summon delay below 0 is read as 0 (at once)"));
            return 0f;
        }
        if (line.Delay > 0f && AiSummonEntry.IsCorner(line.On))
        {
            problems.Add(new AiProblem(false, where, "a corner summon has no delay: it is not read"));
            return 0f;
        }
        return line.Delay;
    }

    // Empty is the unit's own default; same, away, toward and map are the headings of AiSummonEntry.FacingRot.
    private static string CleanFacing(string? facing, List<AiProblem> problems, string where)
    {
        string text = (facing ?? "").Trim().ToLowerInvariant();
        if (text.Length == 0 || text == "default") return "";
        if (AiSummonEntry.IsFacing(text)) return text;
        problems.Add(new AiProblem(false, where, "unknown summon facing \"" + text + "\": the units keep their own heading"));
        return "";
    }

    // Empty and "timer" are the state's clock. "corner" waits for a steps move to finish a straight step.
    private static string CleanSummonOn(string? on, List<AiProblem> problems, string where)
    {
        string text = (on ?? "").Trim().ToLowerInvariant();
        if (text.Length == 0 || text == "timer" || text == "start") return "";
        if (text == "corner") return "corner";
        problems.Add(new AiProblem(false, where, "unknown summon timing \"" + text + "\": the line uses the timer"));
        return "";
    }

    private static void CheckMove(List<AiProblem> problems, string where, AiMove? move)
    {
        if (move == null) return;
        if (!AiCatalog.IsMoveMode(move.Mode))
            problems.Add(new AiProblem(true, where, "unknown move mode \"" + move.Mode + "\""));
        if (move.Speed < 0f) problems.Add(new AiProblem(false, where, "negative speed"));
        if ((string.Equals(move.Mode, "orbit", StringComparison.Ordinal) || string.Equals(move.Mode, "orbitLeader", StringComparison.Ordinal)) && move.Distance <= 0f)
            problems.Add(new AiProblem(false, where, "orbit with distance 0 or less"));
        if (string.Equals(move.Mode, "builtin", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(move.Builtin) &&
            !AiCatalog.BuiltinFlights.Contains((move.Builtin ?? "").Trim().ToLowerInvariant()))
            problems.Add(new AiProblem(true, where, "unknown built-in flight \"" + move.Builtin + "\""));
        if (string.Equals(move.Mode, "steps", StringComparison.Ordinal))
        {
            if (move.Distance <= 0f) problems.Add(new AiProblem(false, where, "steps with distance 0 or less"));
            string shape = (move.Shape ?? "").Trim();
            if (shape.Length > 0 && !AiCatalog.IsStepShape(shape))
                problems.Add(new AiProblem(true, where, "unknown step shape \"" + shape + "\""));
        }
        bool locked = move.Lock && move.Mode == "orbit" && (move.Around ?? "").Trim() is not ("" or "player");
        if ((move.Revolve != 0f || move.CloseSeconds != 0f || move.CloseRate != 0f || move.RevolveTo != 0f) && !locked)
            problems.Add(new AiProblem(false, where, "revolve, revolveTo, closeSeconds and closeRate are only read by an orbit with lock around the summoner, the leader or home"));
        if (move.CloseRate < 0f || move.RevolveTo < 0f) problems.Add(new AiProblem(false, where, "negative closeRate or revolveTo: 0 is used"));
        if (move.CloseRate > 0f && move.CloseSeconds > 0f) problems.Add(new AiProblem(false, where, "closeRate and closeSeconds together: closeRate is used"));
        if (move.RevolveTo > 0f && (move.Revolve <= 0f || (move.CloseRate <= 0f && move.CloseSeconds <= 0f)))
            problems.Add(new AiProblem(false, where, "revolveTo needs revolve, and closeRate or closeSeconds, above 0"));
        if (move.Revolve < 0f) problems.Add(new AiProblem(false, where, "negative revolve: 0 is used, spin gives the side"));
        if (move.CloseSeconds < 0f) problems.Add(new AiProblem(false, where, "negative closeSeconds: 0 is used"));
        if (move.Steady && (!move.Lock || move.Mode != "orbit" || (move.CloseSeconds <= 0f && move.CloseRate <= 0f)))
            problems.Add(new AiProblem(false, where, "steady is only read by an orbit with lock and closeSeconds or closeRate above 0"));
        if (move.Arc != 0f && (!move.Lock || move.Mode != "orbit" || (move.Around ?? "").Trim() is "" or "player"))
            problems.Add(new AiProblem(false, where, "arc is only read by an orbit with lock around the summoner, the leader or home"));
        if (move.Arc < 0f || move.Arc >= 360f) problems.Add(new AiProblem(false, where, "arc below 0 or of 360 and more: the whole circle is used"));
        if (move.ArriveSeconds < 0f) problems.Add(new AiProblem(false, where, "negative arriveSeconds: 0 is used"));
        if (move.ArriveSeconds > 0f && move.Mode != "path") problems.Add(new AiProblem(false, where, "arriveSeconds is only read by a path"));
        if (move.Absolute && move.Mode == "orbit" && !locked)
            problems.Add(new AiProblem(false, where, "absolute on an orbit is only read with lock around the summoner, its summoner, the leader or home"));
        if (move.Accel < 0f) problems.Add(new AiProblem(false, where, "negative accel: the usual rule is used"));
        if (!string.IsNullOrWhiteSpace(move.Frame))
        {
            if (!AiCatalog.IsPathFrame(move.Frame))
                problems.Add(new AiProblem(true, where, "unknown path \"frame\" \"" + move.Frame + "\": the points are relative to where the unit was born"));
            else if (move.Mode != "path")
                problems.Add(new AiProblem(false, where, "frame is only read by a path"));
        }
        if (string.Equals(move.Mode, "course", StringComparison.Ordinal) && !AiCatalog.IsCourseSide(move.Side))
            problems.Add(new AiProblem(true, where, "unknown \"side\" \"" + move.Side + "\""));
        string around = (move.Around ?? "").Trim();
        if (around.Length > 0 && !AiCatalog.IsAroundPlace(around) &&
            (string.Equals(move.Mode, "orbit", StringComparison.Ordinal) || string.Equals(move.Mode, "wander", StringComparison.Ordinal)))
            problems.Add(new AiProblem(false, where, "unknown \"around\" \"" + around + "\": " +
                (string.Equals(move.Mode, "wander", StringComparison.Ordinal) ? "the unit wanders around home" : "the circle is around the player")));
        if (move.SpeedMult <= 0f) problems.Add(new AiProblem(false, where, "speedMult 0 or less"));
        if (move.WaveAngle < 0f || move.WaveAngle > 80f)
            problems.Add(new AiProblem(false, where, "waveAngle goes from 0 to 80 degrees: " + (move.WaveAngle < 0f ? "0 (no sway)" : "80") + " is used"));
        if (move.WaveAngle > 0.5f && move.WavePeriod < 0.5f)
            problems.Add(new AiProblem(false, where, "wavePeriod is shorter than 0.5 seconds: 0.5 is used"));
        if (string.Equals(move.Mode, "arc", StringComparison.Ordinal) && move.Curve <= 0f)
            problems.Add(new AiProblem(false, where, "arc with curve 0 or less flies straight"));
        if (string.Equals(move.Mode, "toss", StringComparison.Ordinal) && move.Duration <= 0f)
            problems.Add(new AiProblem(false, where, "toss with duration 0 or less: it is at its spot at once"));
        string facing = (move.Facing ?? "").Trim();
        if (facing.Length > 0 && !AiCatalog.IsHoldFacing(facing))
            problems.Add(new AiProblem(true, where, "unknown hold facing \"" + facing + "\""));
    }

    private static void CheckFire(List<AiProblem> problems, string where, AiFire? fire)
    {
        if (fire == null) return;
        if (fire.RateMult < 0f) problems.Add(new AiProblem(false, where, "negative fire rate multiplier"));
        if (fire.TracerGuns is { Count: > 0 } && fire.TracerGuns.Any(g => g < 0))
            problems.Add(new AiProblem(false, where, "fire.tracerGuns has a negative gun number"));
        if (fire.HarmlessGuns is { Count: > 0 } && fire.HarmlessGuns.Any(g => g < 0))
            problems.Add(new AiProblem(false, where, "fire.harmlessGuns has a negative gun number"));
        if (fire.Burst < 0) problems.Add(new AiProblem(false, where, "negative fire.burst"));
        if (fire.Burst <= 0 && fire.BurstGuns is { Count: > 0 })
            problems.Add(new AiProblem(false, where, "fire.burstGuns is not read without a fire.burst"));
        if (fire.TurnSeconds < 0f) problems.Add(new AiProblem(false, where, "negative turnSeconds of the weapons: 0 (the whole burst) is used"));
    }

    // Checks a brain and turns it into something that runs. Returns null when it cannot work (no states, no valid first state).
    public static AiBrain? Compile(string id, AiBrainFile file, Func<string, AiBehaviorFile?> behaviors, List<AiProblem>? problems = null)
    {
        problems ??= new List<AiProblem>();
        string where = "brain " + id;
        List<AiStateFile> states = (file.States ?? new List<AiStateFile>()).Where(s => s != null).ToList();
        if (states.Count == 0)
        {
            problems.Add(new AiProblem(true, where, "has no states"));
            return null;
        }

        var ids = new HashSet<string>(AiCatalog.StateIdComparer);
        foreach (AiStateFile state in states)
        {
            if (string.IsNullOrWhiteSpace(state.Id)) problems.Add(new AiProblem(true, where, "a state has no id"));
            else if (!ids.Add(state.Id.Trim())) problems.Add(new AiProblem(true, where, "two states are called \"" + state.Id + "\" (case is ignored)"));
        }

        // Behaviors embedded in the file: only this AI's states see them, and they win over a behavior file with the same id.
        var embedded = new Dictionary<string, AiBehaviorFile>(StringComparer.OrdinalIgnoreCase);
        foreach (AiBehaviorFile own in (file.Behaviors ?? new List<AiBehaviorFile>()).Where(b => b != null))
        {
            string ownId = AiCatalog.CleanId(own.Id ?? "");
            if (ownId.Length == 0) problems.Add(new AiProblem(true, where, "an embedded behavior has no id"));
            else if (behaviors(ownId) != null)
                problems.Add(new AiProblem(true, where, "the embedded behavior \"" + ownId + "\" has the id of a file of the behaviors folder: name it \"" + id + "_<name>\""));
            else if (!embedded.TryAdd(ownId, own)) problems.Add(new AiProblem(true, where, "two embedded behaviors are called \"" + ownId + "\""));
            else problems.AddRange(CheckBehavior(id + "/" + ownId, own));
        }
        Func<string, AiBehaviorFile?> sharedBehaviors = behaviors;
        behaviors = name => embedded.TryGetValue(AiCatalog.CleanId(name), out AiBehaviorFile? hit) ? hit : sharedBehaviors(name);

        var brain = new AiBrain
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(file.Name) ? id : file.Name,
            Formation = (file.Formation ?? "").Trim(),
            KillSummonsOnDeath = file.KillSummonsOnDeath,
            KillSummonsAfter = Math.Max(0f, file.KillSummonsAfter),
            KillSummonsAfterMax = Math.Max(0f, file.KillSummonsAfterMax),
            ComesAlone = file.ComesAlone,
            DeathSummons = CompileDeathSummons(file, problems, where),
            DeathGuns = AiDeathGuns.Clean(file.DeathGuns),
            DeathBark = (file.DeathBark ?? "").Trim(),
            DeathBarkPortrait = (file.DeathBarkPortrait ?? "").Trim(),
            ExplodeOnDespawn = file.ExplodeOnDespawn,
            HomeLimit = float.IsFinite(file.HomeLimit) ? Math.Max(0f, file.HomeLimit) : 0f,
            FirstShotDelay = file.FirstShotDelay.HasValue ? Math.Max(0f, file.FirstShotDelay.Value) : null,
            DurationSeconds = Math.Max(0f, file.DurationSeconds),
            LoopEffect = (file.LoopEffect ?? "").Trim(),
            LoopEffectEvery = file.LoopEffectEvery is > 0f ? Math.Max(0.1f, file.LoopEffectEvery.Value) : 1f,
            LoopEffectX = file.LoopEffectX,
            LoopEffectY = file.LoopEffectY,
            ExcludeFromRoomClear = file.ExcludeFromRoomClear
        };
        if (file.KillSummonsAfter < 0f) problems.Add(new AiProblem(false, where, "killSummonsAfter is negative: 0 (at once) is used"));
        if (file.KillSummonsAfterMax != 0f && file.KillSummonsAfterMax < Math.Max(0f, file.KillSummonsAfter))
            problems.Add(new AiProblem(false, where, "killSummonsAfterMax is under killSummonsAfter: every summon dies after killSummonsAfter"));
        if (file.FirstShotDelay < 0f) problems.Add(new AiProblem(false, where, "firstShotDelay is negative: 0 (at once) is used"));
        if (file.DurationSeconds < 0f) problems.Add(new AiProblem(false, where, "durationSeconds is negative: 0 (the unit lives on) is used"));
        if (file.LoopEffectEvery is <= 0f) problems.Add(new AiProblem(false, where, "loopEffectEvery is not above 0: 1 second is used"));
        if (file.DeathGuns != null && file.DeathGuns.Any(g => g < 0)) problems.Add(new AiProblem(false, where, "deathGuns has a negative gun number: it is skipped"));
        if (brain.DeathBarkPortrait.Length > 0 && brain.DeathBark.Length == 0) problems.Add(new AiProblem(false, where, "deathBarkPortrait without a deathBark shows nothing"));
        brain.States = new AiCompiledState[states.Count];
        for (int i = 0; i < states.Count; i++)
        {
            AiStateFile s = states[i];
            string stateWhere = where + ", state " + s.Id;
            var run = new AiCompiledState
            {
                Id = s.Id ?? "",
                BehaviorId = s.Behavior ?? "",
                SelfDestruct = s.SelfDestruct,
                BlastKills = (s.BlastKills ?? "").Trim(),
                BlastRadius = Math.Max(0f, s.BlastRadius),
                NoDeathGuns = s.NoDeathGuns,
                LockTarget = s.LockTarget,
                Despawn = s.Despawn,
                DespawnSummons = s.DespawnSummons,
                DespawnSummonsUnit = s.DespawnSummons ? (s.DespawnSummonsUnit ?? "").Trim() : "",
                Heal = Math.Clamp(s.Heal, 0f, 1f),
                Message = s.Message ?? "",
                Bark = s.Bark ?? "",
                BarkBy = (s.BarkBy ?? "").Trim(),
                Emote = AiCatalog.EmoteId(s.Emote),
                Summons = CompileSummons(s, problems, stateWhere),
                SummonType = "",
                SummonCount = 1,
                SummonEvery = 0f,
                SummonMax = 0,
                Shield = s.Shield,
                ShieldSeconds = Math.Max(0f, s.ShieldSeconds),
                ShieldEffect = (s.ShieldEffect ?? "").Trim(),
                Becomes = (s.Becomes ?? "").Trim(),
                BecomesAi = (s.BecomesAi ?? "").Trim(),
                BecomesState = (s.BecomesState ?? "").Trim(),
                Effect = (s.Effect ?? "").Trim(),
                Effect2 = (s.Effect2 ?? "").Trim(),
                ClearEffect = s.ClearEffect,
                Warning = (s.Warning ?? "").Trim(),
                WarningEvery = s.WarningEvery <= 0f ? 0f : Math.Max(0.1f, s.WarningEvery),
                WarningOnCorner = AiSummonEntry.IsCorner(s.WarningOn),
                Trail = SteambirdsShared.EngineTrails.Canonical(s.Trail ?? ""),
                Homing = string.Equals(s.Homing?.Trim(), "on", StringComparison.OrdinalIgnoreCase) ? true
                    : string.Equals(s.Homing?.Trim(), "off", StringComparison.OrdinalIgnoreCase) ? false : null
            };
            if (s.Heal < 0f || s.Heal > 1f)
                problems.Add(new AiProblem(false, stateWhere, "heal is a fraction of the maximum health, from 0 to 1: " + run.Heal.ToString(System.Globalization.CultureInfo.InvariantCulture) + " is used"));
            if ((s.Trail ?? "").Trim().Length > 0 && run.Trail.Length == 0)
                problems.Add(new AiProblem(false, stateWhere, "trail \"" + (s.Trail ?? "").Trim() + "\" is not an engine plume (darkSmoke or darkSmokeSlow): nothing is played"));
            if (!AiCatalog.IsWarningTime(s.WarningOn))
                problems.Add(new AiProblem(false, stateWhere, "warningOn \"" + (s.WarningOn ?? "").Trim() + "\" is neither empty nor corner: the warning plays on its timer"));
            if (run.BarkBy.Length > 0 && run.Bark.Length == 0)
                problems.Add(new AiProblem(false, stateWhere, "barkBy without a bark says nothing"));
            if (run.NoDeathGuns && !run.SelfDestruct)
                problems.Add(new AiProblem(false, stateWhere, "noDeathGuns is only read in a state that blows the unit up (selfDestruct)"));
            if (run.BlastKills.Length > 0 && !run.SelfDestruct)
                problems.Add(new AiProblem(false, stateWhere, "blastKills is only read in a state that blows the unit up (selfDestruct)"));
            else if (run.BlastKills.Length > 0 && run.BlastRadius <= 0f)
                problems.Add(new AiProblem(false, stateWhere, "blastKills without a blastRadius destroys nothing"));
            if (run.Emote.Length > 0 && AiCatalog.Emote(run.Emote) == null)
                problems.Add(new AiProblem(false, stateWhere, "emote \"" + run.Emote + "\" is not an icon of the list: the game shows nothing unless it has a quick chat with that id"));
            if (run.Summons.Length > 0)
            {
                run.SummonType = run.Summons[0].Unit;
                run.SummonCount = run.Summons[0].Count;
                run.SummonEvery = run.Summons[0].Every;
                run.SummonMax = run.Summons[0].Max;
            }

            AiMove? move = s.Move;
            AiFire? fire = s.Fire;
            AiContact? contact = s.Contact;
            if (!string.IsNullOrWhiteSpace(s.Behavior))
            {
                AiBehaviorFile? behavior = behaviors(s.Behavior!);
                if (behavior == null)
                    problems.Add(new AiProblem(true, stateWhere, "uses the behavior \"" + s.Behavior + "\", which does not exist"));
                else
                {
                    move = behavior.Move;
                    fire = behavior.Fire;
                    contact = behavior.Contact;
                    CheckMove(problems, stateWhere + " (behavior " + s.Behavior + ")", move);
                }
            }
            else
            {
                CheckMove(problems, stateWhere, move);
            }
            CheckFire(problems, stateWhere, fire);

            run.Move = move ?? new AiMove { Mode = "hold" };
            if (!AiCatalog.IsMoveMode(run.Move.Mode)) run.Move = new AiMove { Mode = "hold" };
            run.Fire = fire ?? new AiFire();
            run.Contact = contact ?? new AiContact();
            brain.States[i] = run;
        }

        for (int i = 0; i < states.Count; i++)
        {
            AiStateFile s = states[i];
            var list = new List<AiCompiledTransition>();
            foreach (AiTransition t in s.Transitions ?? new List<AiTransition>())
            {
                if (t == null) continue;
                int to = brain.IndexOf(t.To ?? "");
                if (to < 0)
                {
                    problems.Add(new AiProblem(true, where + ", state " + s.Id, "a transition goes to \"" + t.To + "\", which is not a state"));
                    continue;
                }
                var conditions = new List<AiCondition>();
                foreach (AiCondition c in t.When ?? new List<AiCondition>())
                {
                    if (c == null) continue;
                    if (!AiCatalog.IsConditionType(c.Type))
                    {
                        problems.Add(new AiProblem(true, where + ", state " + s.Id, "unknown condition \"" + c.Type + "\""));
                        continue;
                    }
                    if (c.Max.HasValue && c.Max.Value < c.Value)
                        problems.Add(new AiProblem(false, where + ", state " + s.Id, "condition " + c.Type + ": max is smaller than value"));
                    if (c.Type == "signaled" && (c.Signal ?? "").Trim().Length == 0)
                        problems.Add(new AiProblem(false, where + ", state " + s.Id, "condition signaled: no signal is named, so it is never true"));
                    if (c.Type == "summonInState" && (c.State ?? "").Trim().Length == 0)
                        problems.Add(new AiProblem(false, where + ", state " + s.Id, "condition summonInState: no state is named, so it is never true"));
                    if (c.Type == "visited" && brain.IndexOf((c.State ?? "").Trim()) < 0)
                        problems.Add(new AiProblem(true, where + ", state " + s.Id,
                            "condition visited: \"" + c.State + "\" is not a state of this AI, so it is never true"));
                    if (c.Type == "siblingWithin" && c.Value <= 0f)
                        problems.Add(new AiProblem(false, where + ", state " + s.Id, "condition siblingWithin: the distance is 0, so it is never true"));
                    conditions.Add(c);
                }
                list.Add(new AiCompiledTransition { To = to, When = conditions.ToArray() });
            }
            brain.States[i].Transitions = list.ToArray();
        }

        brain.NeedsSummonCount = brain.States.Any(st => st.Summons.Length > 0 || st.Transitions.Any(tr => tr.When.Any(c => c.Type == "summonsAtMost")));
        brain.LocksTarget = brain.States.Any(st => st.LockTarget);
        brain.NeedsPace = brain.States.Any(st => st.Move.KeepPace);
        // despawnSummonsUnit names a unit no line of this AI summons: nothing would ever vanish (a typo, or a unit renamed). A piece of the
        // formation (member:) may be that unit, so a member line keeps it quiet.
        bool memberLines = brain.States.Any(st => st.Summons.Any(l => AiSummonEntry.IsMemberPlace(l.Place)));
        foreach (AiCompiledState st in brain.States)
        {
            if (!st.DespawnSummons || st.DespawnSummonsUnit.Length == 0 || memberLines) continue;
            if (!brain.States.Any(other => other.Summons.Any(l => st.DespawnsSummon(l.Unit))))
                problems.Add(new AiProblem(false, where + ", state " + st.Id,
                    "despawnSummonsUnit \"" + st.DespawnSummonsUnit + "\" is not a unit this AI summons: nothing vanishes"));
        }
        brain.Initial = brain.IndexOf(file.Initial ?? "");
        if (brain.Initial < 0)
        {
            problems.Add(new AiProblem(!string.IsNullOrWhiteSpace(file.Initial), where,
                string.IsNullOrWhiteSpace(file.Initial)
                    ? "has no initial state: the first one is used"
                    : "the initial state \"" + file.Initial + "\" does not exist: the first one is used"));
            brain.Initial = 0;
        }

        string downed = (file.DownedState ?? "").Trim();
        if (downed.Length > 0)
        {
            brain.Downed = brain.IndexOf(downed);
            if (brain.Downed < 0) problems.Add(new AiProblem(true, where, "downedState \"" + downed + "\" is not a state: the unit dies"));
            else if (!brain.States[brain.Downed].Shield)
                problems.Add(new AiProblem(false, where, "the downedState \"" + downed + "\" has no shield: the next hit kills the unit"));
        }

        // States nobody reaches.
        var reached = new HashSet<int> { brain.Initial };
        var queue = new Queue<int>();
        queue.Enqueue(brain.Initial);
        if (brain.Downed >= 0 && reached.Add(brain.Downed)) queue.Enqueue(brain.Downed);
        while (queue.Count > 0)
        {
            int at = queue.Dequeue();
            foreach (AiCompiledTransition t in brain.States[at].Transitions)
                if (reached.Add(t.To)) queue.Enqueue(t.To);
        }
        for (int i = 0; i < brain.States.Length; i++)
        {
            if (!reached.Contains(i))
                problems.Add(new AiProblem(false, where, "the state \"" + brain.States[i].Id + "\" can never be reached"));
        }

        return brain;
    }
}
