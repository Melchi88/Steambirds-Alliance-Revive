using System.Text.Json;
using SteambirdsShared;

namespace SteambirdsAi;

// One thing the AI check found. Where and Text are English and stay English: the launcher finds the place of a problem in the editor
// by reading them (Launcher\EnemyAi\AiProblemLocator.cs) and the server writes them in its log. Display is what the launcher shows,
// in its language (Shared\Text\Msg.cs).
public sealed class AiProblem
{
    private readonly string? template;
    private readonly object?[]? values;

    // A text that is written as it is (an error read from a file or an exception): Display is the same text.
    public AiProblem(bool error, string where, string text)
    {
        Error = error;
        Where = where;
        Text = text;
    }

    private AiProblem(bool error, string where, string template, object?[] values)
    {
        Error = error;
        Where = where;
        Text = Msg.English(template, values);
        this.template = template;
        this.values = values;
    }

    // A message of the catalog: the English template is the key of the translation, the values go in after it ("unknown move mode \"{0}\"").
    public static AiProblem Of(bool error, string where, string template, params object?[] values) => new AiProblem(error, where, template, values);

    public bool Error { get; }
    public string Where { get; }
    public string Text { get; }

    // The text in the language of the launcher.
    public string Display => template == null ? Text : Msg.F(template, values!);

    public override string ToString() => (Error ? "error " : "warning ") + Where + ": " + Text;
}

// A state ready to run: its behavior is already resolved (a behavior file or its own values).
public sealed partial class AiCompiledState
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
    // AiStateFile.AdjustHealth (a signed fraction of the maximum health, 0 = none) and SetHealth (a fraction, -1 = not set), applied when
    // the state starts, SetHealth first.
    public float AdjustHealth;
    public float SetHealth = -1f;
    // AiStateFile.DamageTaken: the share of the damage taken while the state lasts (1 = all of it, 0 = none).
    public float DamageTaken = 1f;
    // AiStateFile.FireNow (gun mounts fired once when the state starts), Sound (a game sound played then), MarkDamage (the damage count of
    // the fromMark conditions starts here) and ThinkTime (seconds between two checks of the ways out, 0 = every moment).
    public int[] FireNow = Array.Empty<int>();
    public string Sound = "";
    public bool MarkDamage;
    public float ThinkTime;
    // AiStateFile.GiveBuffs: buffs of the game given to the players near the unit when the state starts.
    public AiBuffGift[] GiveBuffs = Array.Empty<AiBuffGift>();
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
    // AiStateFile.Look, checked. Null = the plain unit.
    public AiCompiledLook? Look;
    public bool? Homing;
    public AiCompiledTransition[] Transitions = Array.Empty<AiCompiledTransition>();
}

public sealed class AiCompiledTransition
{
    public int To;
    public AiCondition[] When = Array.Empty<AiCondition>();
    // A random way out (AiTransition.Options) with two or more states: where it may go, and the running total of their weights (the last
    // is the sum). Empty = it goes to To. To is the first of them then.
    public int[] Options = Array.Empty<int>();
    public float[] Cumulative = Array.Empty<float>();

    // The state this way out goes to now: To, or one of the options by weight (rng is only asked for a random way out).
    public int Pick(Random rng)
    {
        if (Options.Length == 0) return To;
        float roll = (float)(rng.NextDouble() * Cumulative[Cumulative.Length - 1]);
        for (int i = 0; i < Options.Length; i++)
            if (roll < Cumulative[i]) return Options[i];
        return Options[Options.Length - 1];
    }
}

// An AI ready to run (see AiRuntime).
public sealed partial class AiBrain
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
    // Some condition counts the damage the unit took (damageTaken, damageTakenPoints): the caller must report every hit
    // (AiRuntime.RecordDamage). MaxDamageWindow is the longest "seconds" one of them counts back (0 = none counts a window).
    public bool NeedsDamage;
    public float MaxDamageWindow;
    // Some condition counts the players around the unit (playersNear): the caller must fill AiSense.Players when it has more than one.
    public bool NeedsPlayers;
    // AiBrainFile.CrowdResistance, steps sorted by players (empty = no ladder): the radius, and from how many players on what share of the damage.
    public float CrowdRadius = 30f;
    public int[] CrowdPlayers = Array.Empty<int>();
    public float[] CrowdShare = Array.Empty<float>();
    // AiBrainFile.TargetPriority and TargetRadius: which player the unit looks at when several fly in its room, and within how far.
    public AiTargetPriority TargetPriority;
    public float TargetRadius;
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
public sealed partial class AiLibrary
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
                    library.Problems.Add(AiProblem.Of(OriginOf(BrainsPath(folder), path).Length > 0, "brains\\" + Path.GetRelativePath(BrainsPath(folder), path),
                        "another AI file already has the id \"{0}\" (in {1}): this one is ignored", id, library.BrainOrigins[id]));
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
        foreach (AiBrain brain in library.Brains.Values)
            CheckWorldNames(brain, library.Brains.Values, library.Problems);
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
            library.Problems.Add(AiProblem.Of(true, Path.GetFileName(path), "the file name has no letters or digits"));
        else if (!string.IsNullOrWhiteSpace(inFile) && !string.Equals(inFile, id, StringComparison.OrdinalIgnoreCase))
            library.Problems.Add(AiProblem.Of(false, Path.GetFileName(path), "the \"id\" inside ({0}) is not the file name: the file name is used", inFile));
    }
}
