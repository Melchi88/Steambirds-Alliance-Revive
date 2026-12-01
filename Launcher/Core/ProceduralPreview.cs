using System.Text;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// Procedural dungeons for the "Maps and dungeons" page: the folders of server\procedural_dungeons and a layout made from one of
// them with the same generator the server runs (Shared\Procedural), so the preview of the page is the dungeon a seed gives in the game.
// No window code here.
internal static class ProceduralPreview
{
    // A layout made by Generate: the map as the text of a map file, and what to tell the host about it.
    internal sealed class Result
    {
        public string Text { get; init; } = "";
        public ulong Seed { get; init; }
        public string Summary { get; init; } = "";
        public List<string> Warnings { get; init; } = new List<string>();
        public string Error { get; init; } = "";
        public bool Ok => Error.Length == 0;
        // What the full preview window draws and lists (null when the generation failed).
        public GeneratedLayout? Layout { get; init; }
        public GeneratorReport? Report { get; init; }
        public ProceduralFolder? Folder { get; init; }
    }

    // The server tries a few random seeds before it gives up on a folder (DungeonServer.Procedural.cs); so does the preview.
    private const int SeedTries = 6;

    // Random seeds have up to nine digits (the same as the server's), so they are easy to read, type and share.
    private const long RandomSeedLimit = 1_000_000_000;

    private static string cachedPath = "";
    private static string cachedFingerprint = "";
    private static ProceduralFolder? cachedFolder;

    // Names of the folders of server\procedural_dungeons (one per procedural dungeon).
    public static List<string> Folders()
    {
        try
        {
            if (!Directory.Exists(LauncherPaths.ProceduralFolder)) return new List<string>();
            return Directory.GetDirectories(LauncherPaths.ProceduralFolder)
                .Select(d => Path.GetFileName(d))
                .Where(n => n.Length > 0)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    // Why the folder cannot make a layout (the check the server makes, DungeonServer.FolderProblem): no folder, a wrong settings file, no usable
    // boss room... Null = it can.
    public static string? ProblemOf(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return L.T("no rooms folder is chosen");
        string? path = PathOf(name);
        if (path == null) return L.F("there is no folder procedural_dungeons\\{0}", name);
        try
        {
            ProceduralFolder folder = ProceduralFolder.Load(path);
            if (folder.Errors.Count > 0) return string.Join("; ", folder.Errors.Take(2));
            List<string> problems = folder.Check();
            return problems.Count > 0 ? string.Join("; ", problems.Take(2)) : null;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    // The folder named in dungeons.json, or null when the name is not a plain folder name or there is no such folder.
    public static string? PathOf(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains("..", StringComparison.Ordinal)) return null;
        string path = Path.Combine(LauncherPaths.ProceduralFolder, name);
        return Directory.Exists(path) ? path : null;
    }

    // The folder a dungeon should suggest when the host ticks "Procedural": the one named like its map file, else the first one.
    public static string SuggestFolder(string map)
    {
        List<string> folders = Folders();
        string? same = folders.FirstOrDefault(f => string.Equals(f, map, StringComparison.OrdinalIgnoreCase));
        return same ?? (folders.Count > 0 ? folders[0] : "");
    }

    // Makes a layout with `seed` (0 = a random one; a few are tried when the generator cannot fit the rooms).
    public static Result Generate(string folderName, ulong seed)
    {
        try
        {
            string? path = PathOf(folderName);
            if (path == null) return Failed(L.F("There is no folder procedural_dungeons\\{0}.", folderName));
            ProceduralFolder folder = Load(path);
            if (folder.Errors.Count > 0) return Failed(string.Join("; ", folder.Errors));
            List<string> problems = folder.Check();
            if (problems.Count > 0) return Failed(L.T("The folder cannot generate:") + " " + string.Join("; ", problems));

            var generator = new DungeonGenerator(folder);
            string lastFailure = "";
            for (int attempt = 0; attempt < (seed != 0 ? 1 : SeedTries); attempt++)
            {
                ulong use = seed != 0 ? seed : (ulong)Random.Shared.NextInt64(1, RandomSeedLimit);
                GeneratorResult result = generator.Generate(use);
                if (!result.Ok)
                {
                    lastFailure = L.F("seed {0}: {1}", use, result.Failure);
                    continue;
                }
                AssembledMap assembled = DungeonAssembler.Assemble(result.Layout!, folder, MapIdOf(folderName));
                var warnings = new List<string>(folder.Warnings);
                warnings.AddRange(assembled.Warnings);
                warnings.AddRange(result.Report.Warnings);
                return new Result { Text = assembled.ToText(), Seed = use, Summary = result.Report.Summary(), Warnings = warnings, Layout = result.Layout, Report = result.Report, Folder = folder };
            }
            return Failed(L.F("No layout could be generated ({0}).", lastFailure));
        }
        catch (Exception e)
        {
            return Failed(e.Message);
        }
    }

    private static Result Failed(string reason) => new Result { Error = reason };

    // The same id the server gives the map of a procedural dungeon.
    private static string MapIdOf(string folderName)
    {
        var id = new StringBuilder("procedural_");
        foreach (char c in folderName.ToLowerInvariant()) id.Append(char.IsLetterOrDigit(c) ? c : '_');
        return id.ToString();
    }

    // The folder is read again when a file in it changed (a room edited or added), like the server does.
    private static ProceduralFolder Load(string path)
    {
        string fingerprint = FingerprintOf(path);
        if (cachedFolder != null && cachedPath == path && cachedFingerprint == fingerprint) return cachedFolder;
        ProceduralFolder folder = ProceduralFolder.Load(path);
        cachedPath = path;
        cachedFingerprint = fingerprint;
        cachedFolder = folder;
        return folder;
    }

    private static string FingerprintOf(string path)
    {
        long newest = 0;
        int count = 0;
        foreach (string file in Directory.EnumerateFiles(path, "*.json", SearchOption.AllDirectories))
        {
            count++;
            newest = Math.Max(newest, File.GetLastWriteTimeUtc(file).Ticks);
        }
        return count + "|" + newest;
    }
}
