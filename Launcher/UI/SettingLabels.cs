using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Names and descriptions of the known keys of the server config files, in English (translated through lang\*.json).
// A description is a help note in the marks of UI\Help\HelpTopic.cs, one paragraph per line, so the "?" of a setting can
// show icons, diagrams and links. A language without a translation shows the English note. Keys that are not listed show
// their own name and the comment of the file, so new server settings appear in the launcher without changing it.
internal static partial class SettingLabels
{
    // ValueNote: a number setting whose box holds a special value (the -1, or 0, that means "the game's value") says what it means in a
    // short caption beside the box while the box holds NoteValue (English here, translated through L.T when it is shown).
    public sealed record SettingInfo(string Title, string Description = "", string[]? Choices = null, string ValueNote = "", decimal NoteValue = -1m);

    // The labels of every known key. Each part file (SettingLabels.Progression.cs, .Items.cs, .Network.cs, .World.cs, .Social.cs,
    // .Quests.cs) adds the keys of its settings files, in this order. A key two files share has a "<file>:<key>" entry for the second.
    private static readonly Dictionary<string, SettingInfo> Known = Build();

    private static Dictionary<string, SettingInfo> Build()
    {
        var labels = new Dictionary<string, SettingInfo>(StringComparer.OrdinalIgnoreCase);
        AddProgression(labels);
        AddItems(labels);
        AddStores(labels);
        AddNetwork(labels);
        AddWorld(labels);
        AddSocial(labels);
        AddQuests(labels);
        AddEnemies(labels);
        return labels;
    }

    private static bool TryFind(string key, string file, out SettingInfo info)
    {
        if (file.Length > 0 && Known.TryGetValue(file + ":" + key, out info!)) return true;
        return Known.TryGetValue(key, out info!);
    }

    public static SettingInfo For(string key, string file = "") => TryFind(key, file, out SettingInfo info) ? info : new SettingInfo(key);

    // The caption a number box shows beside itself while it holds `special` (see SettingInfo.ValueNote), in the launcher language.
    // "" when the setting declares none.
    public static string NoteFor(string key, out decimal special, string file = "")
    {
        SettingInfo info = For(key, file);
        special = info.NoteValue;
        return info.ValueNote.Length > 0 ? L.T(info.ValueNote) : "";
    }

    // Title in the launcher language (keys the launcher does not know show their own name).
    public static string Title(string key, string file = "") => TryFind(key, file, out SettingInfo info) ? L.T(info.Title) : key;

    // The note of the "?" in the launcher language; the comment of the file for a key the launcher does not know.
    public static string Description(string key, string fileComment, string file = "")
    {
        SettingInfo info = For(key, file);
        return info.Description.Length > 0 ? L.T(info.Description) : fileComment;
    }
}
