using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The units of the launcher as an asset catalog, so the same picker (tiles that go down to a list, a tree of folders, a filter) chooses
// them everywhere: the Enemy AI tab, the unit field of the map editor and the Formation tab, and the enemies of the open world.
// The folders are the ones of AiUnitOrigins (Dungeons > each dungeon, World > each biome, Generic, All game units). A unit that lives in
// several folders is an entry in each, so an entry is told apart by its index, not by its name ("u12").
// Each entry shows the name the files use and, when the game has one, the name the unit has in the game.
internal sealed class UnitCatalog
{
    public static readonly string[] Kinds = { "Bosses", "Armed units", "Walls and scenery", "Unarmed units" };

    private sealed class Entry
    {
        public AiUnitChoice Choice = null!;
        public string[] Path = Array.Empty<string>();
    }

    private readonly List<Entry> entries = new List<Entry>();
    private readonly Dictionary<AiUnitChoice, string> ids = new Dictionary<AiUnitChoice, string>();

    public UnitCatalog(List<AiUnitGroup> groups, Func<AiUnitChoice, bool> hasAi, Func<AiUnitChoice, bool>? personal, string key, int defaultWell)
    {
        foreach (AiUnitGroup top in groups)
        {
            foreach (AiUnitChoice unit in top.Units) Add(unit, new[] { top.Title });
            foreach (AiUnitGroup child in top.Children)
            {
                foreach (AiUnitChoice unit in child.AllUnits()) Add(unit, new[] { top.Title, child.Title });
            }
        }
        Names = entries.Select((_, i) => "u" + i).ToList();

        Catalog = new AssetCatalog
        {
            Key = key,
            Title = "Pick a unit",
            FilterHint = "Filter units...",
            FilterTip = "Finds a unit by its name, its name in the game, its AI or its folder.",
            Names = () => Names,
            Picture = id => PictureOf(ChoiceOf(id)),
            Label = id => LabelOf(ChoiceOf(id)),
            Secondary = id => ExtraOf(ChoiceOf(id)),
            Role = id =>
            {
                AiUnitChoice? choice = ChoiceOf(id);
                if (choice == null) return TextRole.Normal;
                if (personal != null && personal(choice)) return TextRole.Good;
                return hasAi(choice) ? TextRole.Normal : TextRole.Warn;
            },
            FilterText = id => FilterOf(id),
            GroupOf = id => PathOf(id).LastOrDefault() ?? "",
            SectionOf = PathOf,
            SectionsTranslated = true,
            KindOf = id => KindOf(ChoiceOf(id)),
            KindOrder = Kinds,
            // "Any armed unit": every unit with a gun, whatever its kind (a boss, a turret wall).
            KindGroups = new (string, Func<string, bool>)[] { ("Any armed unit", id => IsArmed(ChoiceOf(id))) },
            Info = id => InfoOf(ChoiceOf(id)),
            HasPictures = () => EditorAssets.Current.HasPictures,
            NoPicturesHint = "The pictures of the units are not here yet: run SteambirdsGameFiles.exe (Set Up) and the game draws them. You can still pick by name.",
            DefaultSection = new[] { L.T("All game units") },
            DefaultWell = defaultWell,
            Well = defaultWell,
            WindowSize = new Size(1080, 720)
        };
    }

    public AssetCatalog Catalog { get; }

    // The ids of every entry, in the order of the folders.
    public List<string> Names { get; }

    private void Add(AiUnitChoice unit, string[] path)
    {
        if (ids.ContainsKey(unit)) return;
        ids[unit] = "u" + entries.Count;
        entries.Add(new Entry { Choice = unit, Path = path });
    }

    public string IdOf(AiUnitChoice? unit) => unit != null && ids.TryGetValue(unit, out string? id) ? id : "";

    // The id of the first entry that fits ("" when none does).
    public string IdWhere(Func<AiUnitChoice, bool> fits)
    {
        for (int i = 0; i < entries.Count; i++)
            if (fits(entries[i].Choice)) return "u" + i;
        return "";
    }

    public AiUnitChoice? ChoiceOf(string id)
    {
        return id.Length > 1 && id[0] == 'u' && int.TryParse(id.AsSpan(1), out int index) && index >= 0 && index < entries.Count ? entries[index].Choice : null;
    }

    private string[] PathOf(string id)
    {
        return id.Length > 1 && id[0] == 'u' && int.TryParse(id.AsSpan(1), out int index) && index >= 0 && index < entries.Count ? entries[index].Path : Array.Empty<string>();
    }

    // ------------------------------------------------------------------ what an entry shows

    // The folders a unit is listed under ("World", "Imperial Palace"); empty when it is not in the list.
    public string[] PathOfUnit(AiUnitChoice? unit) => PathOf(IdOf(unit));

    public static AssetPicture? PictureOf(AiUnitChoice? unit) => unit == null || unit.UnitName.Length == 0 ? null : EditorAssets.Current.PictureOfUnit(unit.UnitName);

    // The name the files use: the type id of an enemy type, otherwise the game unit.
    public static string LabelOf(AiUnitChoice? unit)
    {
        if (unit == null) return "";
        if (unit.IsType && unit.TypeId.Length > 0) return unit.TypeId;
        return unit.UnitName.Length > 0 ? unit.UnitName : unit.Label;
    }

    // The name the unit has in the game ("" when the game has no text for it).
    public static string GameName(AiUnitChoice? unit)
    {
        if (unit == null || unit.UnitName.Length == 0) return "";
        return EditorAssets.UnitDisplayName(unit.UnitName);
    }

    // The lines under the name: the name in the game (with the game unit when it is not the name above) and, for a type, its AI.
    private static string ExtraOf(AiUnitChoice? unit)
    {
        if (unit == null) return "";
        string label = LabelOf(unit);
        string game = GameName(unit);
        string first = game;
        if (first.Length == 0 && unit.IsType && unit.TypeName.Length > 0 && !unit.TypeName.Equals(unit.TypeId, StringComparison.OrdinalIgnoreCase)) first = unit.TypeName;
        if (unit.UnitName.Length > 0 && !unit.UnitName.Equals(label, StringComparison.OrdinalIgnoreCase))
            first = first.Length > 0 ? first + "  (" + unit.UnitName + ")" : unit.UnitName;
        string second = unit.IsType
            ? unit.OwnAi.Length > 0 ? L.F("AI {0}", unit.OwnAi) : unit.BuiltInBehavior.Length > 0 ? L.T("built-in") + " " + unit.BuiltInBehavior : L.T("no AI")
            : "";
        return first + "\n" + second;
    }

    private string FilterOf(string id)
    {
        AiUnitChoice? unit = ChoiceOf(id);
        if (unit == null) return id;
        return string.Join(" ", LabelOf(unit), unit.Label, unit.UnitName, unit.TypeName, GameName(unit), unit.OwnAi, string.Join(" ", PathOf(id)));
    }

    private static bool IsArmed(AiUnitChoice? unit)
    {
        GameUnit? game = unit == null || unit.UnitName.Length == 0 ? null : EditorAssets.Current.Units.GetValueOrDefault(unit.UnitName);
        return game != null && game.Armed;
    }

    private static string KindOf(AiUnitChoice? unit)
    {
        GameUnit? game = unit == null || unit.UnitName.Length == 0 ? null : EditorAssets.Current.Units.GetValueOrDefault(unit.UnitName);
        if (game == null) return "Unarmed units";
        if (game.Boss) return "Bosses";
        if (game.Wall) return "Walls and scenery";
        return game.Armed ? "Armed units" : "Unarmed units";
    }

    private static string InfoOf(AiUnitChoice? unit)
    {
        if (unit == null) return "";
        var parts = new List<string> { unit.Label };
        string game = GameName(unit);
        if (game.Length > 0) parts.Add(L.F("in the game: {0}", game));
        if (unit.UnitName.Length > 0) parts.Add(L.F("game unit: {0}", unit.UnitName));
        return parts[0] + "\n" + string.Join("   |   ", parts.Skip(1));
    }
}
