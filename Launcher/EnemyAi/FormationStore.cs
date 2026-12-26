using System.Text.Json;
using SteambirdsAi;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.EnemyAi;

// The formation files of server\ai\formations. One file is one formation. Delete moves the file into the launcher backup folder.
internal sealed class FormationStore
{
    private static readonly JsonSerializerOptions Write = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public FormationStore(string aiFolder)
    {
        Folder = Path.Combine(aiFolder, AiCatalog.FormationsFolder);
    }

    public string Folder { get; }
    public List<FormationFile> Files { get; } = new List<FormationFile>();
    public List<string> Problems { get; } = new List<string>();

    // The ids of the formations changed and not saved (the tab marks them).
    public HashSet<string> Dirty { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // Reads the folder again. The formations of Dirty are kept as they are in memory.
    public void Reload()
    {
        List<FormationFile> keep = Files.Where(f => Dirty.Contains(f.Id)).ToList();
        Files.Clear();
        Problems.Clear();
        FormationLibrary library = FormationLibrary.Load(Path.GetDirectoryName(Folder) ?? Folder);
        Problems.AddRange(library.Problems);
        Files.AddRange(library.ById.Values.OrderBy(f => f.Id, StringComparer.OrdinalIgnoreCase));
        foreach (FormationFile file in keep)
        {
            Files.RemoveAll(f => f.Id.Equals(file.Id, StringComparison.OrdinalIgnoreCase));
            Files.Add(file);
        }
        // Still by id: the tab opens the first one of the list.
        Files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id));
    }

    // stamp: who made it, asked before the file is written (UI\ContentInfoForm.cs).
    public FormationFile Add(string wantedId, Action<FormationFile>? stamp = null)
    {
        string id = Unique(wantedId.Length == 0 ? "formation" : wantedId);
        var file = new FormationFile
        {
            Id = id,
            Name = id,
            Origin = AiCatalog.GenericFolder,
            BindToUnit = true,
            Leader = new FormationWho { Unit = "", Ai = "" }
        };
        stamp?.Invoke(file);
        Files.Add(file);
        Save(file);
        return file;
    }

    public FormationFile Duplicate(FormationFile source, Action<FormationFile>? stamp = null)
    {
        string json = JsonSerializer.Serialize(source, Write);
        FormationFile copy = JsonSerializer.Deserialize<FormationFile>(json, Write) ?? new FormationFile();
        copy.Id = Unique(source.Id + "_copy");
        copy.Name = copy.Id;
        copy.Origin = source.Origin;
        // A copy is a file of its own: how the original was made, and whether it is finished, say nothing about it.
        copy.MadeBy = null;
        copy.Ready = null;
        stamp?.Invoke(copy);
        Files.Add(copy);
        Save(copy);
        return copy;
    }

    public void Rename(FormationFile file, string wantedId)
    {
        string next = AiCatalog.CleanId(wantedId);
        if (next.Length == 0 || next.Equals(file.Id, StringComparison.OrdinalIgnoreCase)) return;
        if (Files.Any(f => !ReferenceEquals(f, file) && f.Id.Equals(next, StringComparison.OrdinalIgnoreCase)))
            throw new IOException(L.F("There is already a formation called \"{0}\".", next));
        file.Id = next;
        file.Name = next;
        // Save writes <id>.json and takes the old file away.
        Save(file);
    }

    // The file this formation is in now: where it was read from (a file renamed by hand can be called anything), else where its id puts it.
    public string FileOf(FormationFile file)
    {
        if (file.SourcePath.Length > 0 && File.Exists(file.SourcePath)) return file.SourcePath;
        return File.Exists(PathOf(file)) ? PathOf(file) : "";
    }

    public void Delete(FormationFile file)
    {
        string path = FileOf(file);
        if (path.Length > 0)
        {
            string backup = LauncherPaths.NewBackupFolder("formations");
            File.Move(path, Path.Combine(backup, Path.GetFileName(path)));
        }
        Files.Remove(file);
        UnitLists.Forget();
    }

    public void Save(FormationFile file)
    {
        if (file.Id.Length == 0) file.Id = Unique("formation");
        // The name of a formation is its file name: there is no second name to keep in step with it.
        file.Name = file.Id;
        string previous = FileOf(file);
        string home = FormationOrigins.ForUnit(file.Leader?.Unit ?? "");
        if (!string.Equals(home, file.Origin, StringComparison.OrdinalIgnoreCase)) file.Origin = home;
        string target = PathOf(file);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string json = JsonSerializer.Serialize(file, Write);
        File.WriteAllText(target, json);
        // The file moves when the id (rename), the folder (another leader unit) or a file name written by hand changed.
        if (previous.Length > 0 && !string.Equals(Path.GetFullPath(previous), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase) && File.Exists(previous))
            File.Delete(previous);
        file.SourcePath = target;
        UnitLists.Forget();
    }

    public string Unique(string wanted)
    {
        string id = AiCatalog.CleanId(wanted);
        if (id.Length == 0) id = "formation";
        string candidate = id;
        int n = 2;
        while (Files.Any(f => f.Id.Equals(candidate, StringComparison.OrdinalIgnoreCase)))
            candidate = id + "_" + n++;
        return candidate;
    }

    private string PathOf(FormationFile file)
    {
        string origin = string.IsNullOrWhiteSpace(file.Origin) ? "" : file.Origin.Replace('/', Path.DirectorySeparatorChar);
        string folder = origin.Length == 0 ? Folder : Path.Combine(Folder, origin);
        return Path.Combine(folder, file.Id + ".json");
    }
}
