using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// What a unit picker writes. GameUnit is the template name (trainA01). Summon is a type id when the row is a type,
// otherwise the game unit, which is what a summon line and enemies.json accept.
internal enum UnitPickKind
{
    GameUnit,
    Summon
}

// The unit lists the editors share: the same folders as the Enemy AI unit picker, plus roles and summon places.
internal static class UnitLists
{
    // The dungeon open in the map editor (its id, "bomb" for dungeon_bomb.json), or null: its folder comes first in the lists.
    // Set by the map editor.
    public static Func<string?>? OpenDungeon { get; set; }

    // The folders of every picker (units by dungeon, biome and generic, as Settings > Units says). "dungeonId" / "biomeKey": a picker made
    // for one dungeon or one biome lists only that origin.
    public static List<AiUnitGroup> Groups(string? dungeonId = null, string? biomeKey = null) =>
        AiUnitOrigins.Build(LauncherPaths.ServerFolder, false, null, dungeonId, biomeKey, OpenDungeon?.Invoke());

    public static IEnumerable<string> BrainIds()
    {
        string root = Path.Combine(LauncherPaths.AiFolder, "brains");
        if (!Directory.Exists(root)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
                .Select(path => Path.GetFileNameWithoutExtension(path))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
    }

    public static IEnumerable<string> Roles()
    {
        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (FormationFile file in Files())
        {
            foreach (FormationMember member in file.Members)
                if (!string.IsNullOrWhiteSpace(member.Role)) roles.Add(member.Role.Trim());
        }
        return roles.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // behind/front/... (AiCatalog.SummonPlaces, which also says what each one does) and one entry per point of every formation
    // (point:<formation>/<id>).
    public static IEnumerable<string> Places(FormationFile? extra = null)
    {
        var list = AiCatalog.SummonPlaces.Select(o => o.Id).ToList();
        var seen = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
        void AddFile(FormationFile? file)
        {
            if (file == null) return;
            foreach (FormationPoint point in file.Points)
            {
                if (string.IsNullOrWhiteSpace(point.Id)) continue;
                string id = "point:" + (file.Id.Length > 0 ? file.Id + "/" : "") + point.Id.Trim();
                if (seen.Add(id)) list.Add(id);
            }
        }
        foreach (FormationFile file in Files()) AddFile(file);
        AddFile(extra);
        // The summoned pieces of the formation the leader brings: a summon line puts its units in their places ("member:<id>").
        if (extra != null)
        {
            foreach (FormationMember member in extra.Members)
            {
                if (!member.Summoned || string.IsNullOrWhiteSpace(member.Id)) continue;
                string id = AiSummonEntry.MemberPrefix + member.Id.Trim();
                if (seen.Add(id)) list.Add(id);
            }
        }
        return list;
    }

    // The AI files and the formation files, read once and read again when one of them changed. The pickers ask for them for every field
    // they fill (about a hundred times when an AI opens), and listing the folders for each ask was the slowest part of opening it. A file
    // saved through the launcher is seen at once (Forget); one changed from outside is seen within a second and a half.
    private const long RecheckMilliseconds = 1500;
    private static AiLibrary? brains;
    private static List<FormationFile>? formationFiles;
    private static string filesSignature = "";
    private static long filesCheckedAt;
    private static bool filesStale = true;

    // The next question lists the folders again (the AI store and the formation store call it after they write, move or delete a file).
    public static void Forget() => filesStale = true;

    private static void CheckFiles()
    {
        long now = Environment.TickCount64;
        if (!filesStale && now - filesCheckedAt < RecheckMilliseconds) return;
        string signature = AiLibrary.Signature(LauncherPaths.AiFolder);
        filesStale = false;
        filesCheckedAt = now;
        if (signature == filesSignature && brains != null) return;
        filesSignature = signature;
        brains = null;
        formationFiles = null;
    }

    // The AIs that fit this unit or type id: made for it first, then the generic ones.
    private static AiLibrary Brains()
    {
        CheckFiles();
        return brains ??= AiLibrary.Load(LauncherPaths.AiFolder);
    }

    public static List<(string Id, bool Specific)> Applicable(string unitOrType)
    {
        try
        {
            AiLibrary library = Brains();
            List<string> names = NamesOf(unitOrType);
            return names.Count == 0 ? library.ApplicableTo(Array.Empty<string>()) : library.ApplicableTo(names);
        }
        catch (IOException)
        {
            return new List<(string Id, bool Specific)>();
        }
    }

    // The state names of an AI file (for the "starts in state" of a unit that becomes another one). Empty when the AI is unknown.
    public static List<string> StatesOf(string aiId)
    {
        try
        {
            AiBrain? brain = aiId.Length == 0 ? null : Brains().Get(aiId);
            return brain == null ? new List<string>() : brain.States.Select(state => state.Id).ToList();
        }
        catch (IOException)
        {
            return new List<string>();
        }
    }

    public static string AiText(string unitOrType, string id)
    {
        if (id.Length == 0) return "";
        (string Id, bool Specific) found = Applicable(unitOrType).FirstOrDefault(row => row.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (found.Id == null || found.Id.Length == 0) return L.F("{0}  (not made for this unit)", id);
        return found.Specific ? L.F("{0}  (made for this unit)", id) : id;
    }

    public static void FillAi(ComboBox box, string unitOrType, string selected)
    {
        box.BeginUpdate();
        box.DropDownStyle = ComboBoxStyle.DropDownList;
        box.Items.Clear();
        if (selected.Length > 0 && !Applicable(unitOrType).Any(row => row.Id.Equals(selected, StringComparison.OrdinalIgnoreCase)))
            box.Items.Add(new AiRow(selected, L.F("{0}  (not made for this unit)", selected)));
        foreach ((string id, bool specific) in Applicable(unitOrType))
            box.Items.Add(new AiRow(id, specific ? L.F("{0}  (made for this unit)", id) : id));
        box.EndUpdate();
        for (int i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is AiRow row && row.Id.Equals(selected, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return;
            }
        }
        box.SelectedIndex = -1;
    }

    public static string AiId(ComboBox box) => box.SelectedItem is AiRow row ? row.Id : "";

    // The "template" of every enemy type of enemies.json (the game units it may be, split by |), read again when the file changes.
    private static string enemiesStamp = "";
    private static Dictionary<string, string> enemyTemplates = new Dictionary<string, string>(StringComparer.Ordinal);

    private static string TemplateOf(string token)
    {
        string path = Path.Combine(LauncherPaths.ServerFolder, "enemies.json");
        if (!File.Exists(path)) return "";
        var info = new FileInfo(path);
        string stamp = path + "|" + info.LastWriteTimeUtc.Ticks + "|" + info.Length;
        if (stamp != enemiesStamp)
        {
            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            if (System.Text.Json.Nodes.JsonNode.Parse(TextFiles.ReadShared(path)) is System.Text.Json.Nodes.JsonObject root &&
                root["types"] is System.Text.Json.Nodes.JsonObject types)
            {
                foreach (KeyValuePair<string, System.Text.Json.Nodes.JsonNode?> pair in types)
                    if (pair.Value is System.Text.Json.Nodes.JsonObject type) found[pair.Key] = Json.Str(type, "template");
            }
            enemyTemplates = found;
            enemiesStamp = stamp;
        }
        return enemyTemplates.TryGetValue(token, out string? template) ? template : "";
    }

    private static List<string> NamesOf(string unitOrType)
    {
        var names = new List<string>();
        string token = (unitOrType ?? "").Trim();
        if (token.Length == 0) return names;
        void Add(string name)
        {
            name = name.Trim();
            if (name.Length == 0 || name.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) return;
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
        }
        Add(token);
        try
        {
            foreach (string option in TemplateOf(token).Split('|')) Add(option);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException)
        {
            // The token itself stays the only name.
        }
        return names;
    }

    public static string Picked(AiUnitChoice choice, UnitPickKind kind)
    {
        if (kind == UnitPickKind.Summon && choice.IsType && choice.TypeId.Length > 0) return choice.TypeId;
        if (choice.UnitName.Length > 0) return choice.UnitName;
        return choice.TypeId;
    }

    private static IEnumerable<FormationFile> Files()
    {
        try
        {
            CheckFiles();
            return formationFiles ??= FormationLibrary.Load(LauncherPaths.AiFolder).ById.Values.OrderBy(file => file.Id, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (IOException)
        {
            return Array.Empty<FormationFile>();
        }
    }
}

// A text box plus the categorized unit list (dungeons, biomes, generic types, units with no origin).
internal sealed class UnitTreeBox : UserControl
{
    private readonly ThemedTextBox text = new ThemedTextBox { Dock = DockStyle.Fill };
    private readonly Button button;
    private readonly UnitPickKind kind;
    private bool filling;

    public UnitTreeBox(UnitPickKind kind)
    {
        this.kind = kind;
        Height = 28;
        MinimumSize = new Size(80, 28);
        button = Ui.Button("...", (_, _) => Pick());
        button.Dock = DockStyle.Right;
        button.Width = 32;
        text.TextChanged += (_, _) => { if (!filling) ValueChanged?.Invoke(); };
        Controls.Add(text);
        Controls.Add(button);
    }

    public event Action? ValueChanged;

    public override Size GetPreferredSize(Size proposedSize) => new Size(Math.Max(120, proposedSize.Width), 28);

    public string Value
    {
        get => text.Text.Trim();
        set
        {
            filling = true;
            text.Text = value ?? "";
            filling = false;
        }
    }

    private void Pick()
    {
        string current = Value;
        var units = new UnitCatalog(UnitLists.Groups(), _ => true, null, "units", 96);
        string currentId = units.IdWhere(u => UnitCatalog.LabelOf(u).Equals(current, StringComparison.OrdinalIgnoreCase) || u.UnitName.Equals(current, StringComparison.OrdinalIgnoreCase));
        using var picker = new AssetPickerForm(units.Catalog, currentId, false, "");
        picker.PlaceUnder(this);
        if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
        AiUnitChoice? chosen = units.ChoiceOf(picker.Chosen ?? "");
        if (chosen == null) return;
        string next = UnitLists.Picked(chosen, kind);
        if (next.Length == 0 || next == Value) return;
        Value = next;
        ValueChanged?.Invoke();
    }
}

internal static class AiFill
{
    public static void Apply(ComboBox box, string unit, string selected) => UnitLists.FillAi(box, unit, selected);
    public static string Id(ComboBox box) => UnitLists.AiId(box);
}

internal sealed class AiRow
{
    public AiRow(string id, string text)
    {
        Id = id;
        Text = text;
    }

    public string Id { get; }
    public string Text { get; }
    public override string ToString() => Text;
}
