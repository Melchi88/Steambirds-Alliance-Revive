using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Editor;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// "Check dungeon": what the server would find out about a procedural dungeon, found out here in a few seconds. The folder is read as the server reads it
// (every room checked, the settings, the rooms a layout needs), then many seeds are generated, each layout is assembled into its map and the map goes
// through the checks of the map editor. The report says how many seeds make a layout and why the others do not, how big the layouts are and which rooms
// the generator never drew, which is usually a room whose doors fit nothing.
internal sealed class DungeonCheckReport
{
    public string Folder = "";
    public int Seeds;
    public int Layouts;
    public bool CanGenerate;
    public int MapErrors;
    public readonly List<string> Problems = new List<string>();     // what stops or breaks the dungeon
    public readonly List<string> Notes = new List<string>();        // everything else, as lines of text

    // No problem at all, and every seed made a layout.
    public bool Clean => Problems.Count == 0 && CanGenerate && Layouts == Seeds && MapErrors == 0;

    public string Text()
    {
        var text = new StringBuilder();
        text.AppendLine(Clean ? L.F("{0}: no problem found.", Folder) : L.F("{0}: problems found.", Folder));
        text.AppendLine();
        if (Problems.Count > 0)
        {
            text.AppendLine(L.T("Problems:"));
            foreach (string p in Problems) text.AppendLine("  - " + p);
            text.AppendLine();
        }
        foreach (string n in Notes) text.AppendLine(n);
        return text.ToString();
    }
}

internal static class DungeonCheck
{
    // What one seed gave: the layout (or why there is none) and, for a layout, what the assembled map and its checks said.
    private sealed class SeedOutcome
    {
        public GeneratorResult Result = null!;
        public double Ms;
        public readonly List<string> AssemblyWarnings = new List<string>();
        public readonly List<string> MapProblems = new List<string>();     // one text per error of the map editor's checks, or why the map could not be assembled
    }

    private static SeedOutcome RunSeed(DungeonGenerator generator, ProceduralFolder folder, string folderName, ulong seed)
    {
        var outcome = new SeedOutcome();
        var clock = Stopwatch.StartNew();
        outcome.Result = generator.Generate(seed);
        outcome.Ms = clock.Elapsed.TotalMilliseconds;
        if (!outcome.Result.Ok) return outcome;

        // the map the server would play, through the checks of the map editor (errors only: a warning is not a break)
        try
        {
            AssembledMap assembled = DungeonAssembler.Assemble(outcome.Result.Layout!, folder, "check_" + folderName);
            outcome.AssemblyWarnings.AddRange(assembled.Warnings);
            var document = new MapDocument((JsonObject)assembled.Root.DeepClone());
            foreach (MapIssue issue in MapValidator.Validate(document).Where(i => i.Level == IssueLevel.Error))
                outcome.MapProblems.Add(issue.Where + ": " + issue.Message);
        }
        catch (Exception e)
        {
            outcome.MapProblems.Add(L.T("the map could not be assembled:") + " " + e.Message);
        }
        return outcome;
    }

    public static DungeonCheckReport Run(string folderName, int seeds, Action<int>? progress = null)
    {
        var report = new DungeonCheckReport { Folder = folderName, Seeds = seeds };
        string? path = ProceduralPreview.PathOf(folderName);
        if (path == null)
        {
            report.Problems.Add(L.F("there is no folder procedural_dungeons\\{0}", folderName));
            return report;
        }

        ProceduralFolder folder = ProceduralFolder.Load(path);
        foreach (string e in folder.Errors) report.Problems.Add(e);
        foreach (string w in folder.Warnings) report.Notes.Add(L.T("Warning:") + " " + w);
        if (folder.Errors.Count > 0) return report;

        // the rooms
        var counts = new StringBuilder();
        foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
            counts.Append(ProceduralRules.FolderName(type)).Append(' ').Append(folder.Usable(type)).Append(" / ").Append(folder.Rooms(type).Count).Append("   ");
        report.Notes.Insert(0, L.F("Rooms (usable / read): {0}", counts.ToString().TrimEnd()));

        List<string> needs = folder.Check();
        foreach (string need in needs) report.Problems.Add(need);
        if (needs.Count > 0) return report;
        report.CanGenerate = true;

        // many seeds: every seed is its own work (a layout, its map, the checks of the map), so they run on the cores of the PC; what they found is put together
        // in the order of the seeds, so the report is the same as if they had run one after the other
        var generator = new DungeonGenerator(folder);
        var outcomes = new SeedOutcome[seeds];
        int finished = 0;
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        Parallel.For(0, seeds, options, i =>
        {
            outcomes[i] = RunSeed(generator, folder, folderName, (ulong)(i + 1));
            progress?.Invoke(Interlocked.Increment(ref finished));
        });

        var failures = new Dictionary<string, int>();
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        var warnings = new Dictionary<string, int>();
        var mapProblems = new Dictionary<string, int>();
        int rooms = 0, minRooms = int.MaxValue, maxRooms = 0, loops = 0, branches = 0;
        int maxA = 0, maxB = 0;
        double totalMs = 0, worstMs = 0;
        foreach (SeedOutcome outcome in outcomes)
        {
            GeneratorResult result = outcome.Result;
            totalMs += outcome.Ms;
            worstMs = Math.Max(worstMs, outcome.Ms);
            if (!result.Ok)
            {
                string key = result.Failure.Length > 110 ? result.Failure.Substring(0, 110) : result.Failure;
                failures[key] = failures.GetValueOrDefault(key) + 1;
                continue;
            }
            report.Layouts++;
            GeneratedLayout layout = result.Layout!;
            int count = layout.Builder.Rooms.Count;
            rooms += count;
            minRooms = Math.Min(minRooms, count);
            maxRooms = Math.Max(maxRooms, count);
            loops += result.Report.LoopsTouching + result.Report.LoopsCorridor;
            branches += result.Report.Branches;
            maxA = Math.Max(maxA, layout.Builder.ExtentA);
            maxB = Math.Max(maxB, layout.Builder.ExtentB);
            foreach (PlacedRoom room in layout.Builder.Rooms) used[room.Room.Id] = used.GetValueOrDefault(room.Room.Id) + 1;
            foreach (string w in result.Report.Warnings) warnings[w] = warnings.GetValueOrDefault(w) + 1;
            foreach (string w in outcome.AssemblyWarnings) warnings[w] = warnings.GetValueOrDefault(w) + 1;
            foreach (string problem in outcome.MapProblems)
            {
                mapProblems[problem] = mapProblems.GetValueOrDefault(problem) + 1;
                report.MapErrors++;
            }
        }

        report.Notes.Add("");
        report.Notes.Add(L.F("{0} of {1} seeds make a layout.", report.Layouts, seeds));
        foreach (KeyValuePair<string, int> f in failures.OrderByDescending(x => x.Value).Take(5))
        {
            report.Notes.Add("  " + L.F("{0} x {1}", f.Value, f.Key));
        }
        // The server tries a few random seeds before it gives up, so a few seeds that fail are not a break; many are.
        if (seeds - report.Layouts > seeds / 5)
            report.Problems.Add(L.F("{0} of {1} seeds make no layout: the rooms fit together too rarely (the reasons are above).", seeds - report.Layouts, seeds));
        else if (failures.Count > 0)
            report.Notes.Add(L.F("{0} of {1} seeds make no layout; the server tries another seed then, so players never see it.", seeds - report.Layouts, seeds));
        if (report.Layouts > 0)
        {
            report.Notes.Add(L.F("Rooms per layout: {0} on average (from {1} to {2}); {3:0.0} loops and {4:0.0} branches on average; the biggest layout is {5} x {6} tiles.",
                (rooms / (double)report.Layouts).ToString("0.0"), minRooms, maxRooms, loops / (double)report.Layouts, branches / (double)report.Layouts, maxA, maxB));
            report.Notes.Add(L.F("Time per layout: {0} ms on average, {1} ms the longest.", (totalMs / seeds).ToString("0.0"), worstMs.ToString("0.0")));
        }
        foreach (KeyValuePair<string, int> m in mapProblems.OrderByDescending(x => x.Value).Take(8))
            report.Problems.Add(L.F("the map of {0} layout(s) has an error: {1}", m.Value, m.Key));
        foreach (KeyValuePair<string, int> w in warnings.OrderByDescending(x => x.Value).Take(6))
            report.Notes.Add(L.T("Warning:") + " " + L.F("{0} x {1}", w.Value, w.Key));

        // the rooms that were never drawn
        var never = new List<string>();
        foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
        {
            foreach (RoomFile room in folder.Rooms(type))
            {
                if (room.Weight > 0 && !used.ContainsKey(room.Id)) never.Add(room.Id + " (" + ProceduralRules.FolderName(type) + ")");
            }
        }
        if (report.Layouts > 0 && never.Count > 0)
            report.Notes.Add(L.F("Never drawn in {0} layouts: {1}. A room with a door that fits nothing, or a low weight next to many rooms of its type, can stay out of the draw; start, boss and trophy rooms are only drawn when a layout needs one of them.", report.Layouts, string.Join(", ", never)));
        else if (report.Layouts > 0)
            report.Notes.Add(L.F("Every room that can be drawn was drawn at least once in {0} layouts.", report.Layouts));
        return report;
    }
}
