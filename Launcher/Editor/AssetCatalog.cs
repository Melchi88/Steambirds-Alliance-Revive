using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// What an asset picker (AssetPickerBox / AssetPickerForm) shows: a list of names, the picture of each one, how they are grouped
// under headings and, for the long lists, a tree of areas and a filter by kind on the left, so the right one can be found.
// Two catalogs exist: the visual effects of the client, and the ground assets (floor pieces, walls, cliffs and decorations).
internal sealed class AssetCatalog
{
    // Names the catalog for the size the user chose last time (the picker remembers a zoom per key while the launcher is open).
    public string Key { get; init; } = "";

    public string Title { get; init; } = "Pick one";
    public string FilterHint { get; init; } = "Filter...";
    // What the filter looks in, shown when the pointer is on it (empty: the hint itself), so the hint can stay short.
    public string FilterTip { get; init; } = "";
    public Func<IEnumerable<string>> Names { get; init; } = () => Array.Empty<string>();
    public Func<string, AssetPicture?> Picture { get; init; } = _ => null;

    // What an entry is called in the list: the name the files use. Secondary is the extra text under it (or after it in the list view),
    // one line per line break: the name the game shows, the AI... Role colors the name (green, warning).
    public Func<string, string> Label { get; init; } = name => name;
    public Func<string, string> Secondary { get; init; } = _ => "";
    public Func<string, SteambirdsLauncher.UI.TextRole> Role { get; init; } = _ => SteambirdsLauncher.UI.TextRole.Normal;

    // The text the filter box looks in (the name by default; the units add the name the game shows and the folder).
    public Func<string, string>? FilterText { get; init; }

    // The section the picker opens on when the field holds nothing yet (a path of the tree).
    public string[] DefaultSection { get; init; } = Array.Empty<string>();

    // The size the tiles start at, as the side of the dark square in pixels; 0 = the list view.
    public int DefaultWell { get; init; } = -1;

    // The heading a name sits under when the whole list is shown (English text; translated when drawn).
    public Func<string, string> GroupOf { get; init; } = _ => "";

    // The order of the headings; one that is not here comes after them, in alphabetical order.
    public string[] GroupOrder { get; init; } = Array.Empty<string>();

    // The line under the tiles for the tile the pointer is on.
    public Func<string, string> Info { get; init; } = _ => "";

    public Func<bool> HasPictures { get; init; } = () => true;

    // What to say when there are no pictures (English text).
    public string NoPicturesHint { get; init; } = "";

    // Side of the dark square behind each picture, in device-independent pixels, and the size of the window.
    public int Well { get; init; } = 80;
    public Size WindowSize { get; init; } = new Size(640, 540);

    // Optional navigation for a long list. SectionOf gives the path of a name in the tree (two levels at most); KindOf its kind, and the
    // picker offers a filter by kind. Without them the picker shows the headings only.
    public Func<string, string[]>? SectionOf { get; init; }
    public Func<string, string>? KindOf { get; init; }
    public string[] KindOrder { get; init; } = Array.Empty<string>();
    // Entries of the kind filter that cover several kinds ("Any armed unit"), listed after "Any kind".
    public (string Name, Func<string, bool> Match)[] KindGroups { get; init; } = Array.Empty<(string, Func<string, bool>)>();
    public string[] SectionOrder { get; init; } = Array.Empty<string>();
    // True when SectionOf and GroupOf give names that are already in the language of the launcher (the unit folders, which come
    // from the Enemy AI tab's groups): the picker shows them as they are instead of translating them again.
    public bool SectionsTranslated { get; init; }

    // A folder or heading name as the picker shows it.
    public string SectionText(string name) => SectionsTranslated ? name : L.T(name);

    // ------------------------------------------------------------------ the visual effects

    public static AssetCatalog Effects { get; } = new AssetCatalog
    {
        Key = "effects",
        Title = "Pick an effect",
        FilterHint = "Filter effects...",
        Names = EditorAssets.EffectChoices,
        Picture = name => EditorAssets.Current.EffectPicture(name),
        GroupOf = EffectCatalog.GroupOf,
        GroupOrder = EffectCatalog.Groups,
        Info = name =>
        {
            string reach = EffectCatalog.ReachText(EditorAssets.Current.EffectPicture(name));
            return name + "\n" + (reach.Length > 0 ? reach : L.T("no picture of this effect"));
        },
        HasPictures = () => EditorAssets.Current.HasEffectPictures,
        NoPicturesHint = "The pictures of the effects are not here yet: run SteambirdsGameFiles.exe again (Set Up) and the game draws them. You can still pick by name.",
        Well = 80,
        WindowSize = new Size(640, 540)
    };

    // ------------------------------------------------------------------ the ground assets

    public static readonly string[] GroundKinds = { "Floor", "Walls", "Cliffs", "Decoration", "Props", "Other pieces" };
    public static readonly string[] GroundAreas = { "Open world", "Bosses", "Dungeons", "Rebel City", "Other" };

    private static readonly HashSet<string> OpenWorldTags = new HashSet<string>(StringComparer.Ordinal)
    {
        "lowlands", "lowlands2", "lowlands3", "lowlandsfence", "lowlands2fence", "midlands", "midlands2", "midlands3",
        "highlands", "highlands2", "highlands3", "highmountains", "mountains", "beach", "beachy", "ruins", "water", "canyonfloor", "overworld"
    };

    // "lowlands2_center_01" -> "lowlands2".
    public static string GroundTag(string name)
    {
        int cut = name.IndexOf('_');
        return (cut < 0 ? name : name.Substring(0, cut)).ToLowerInvariant();
    }

    public static string GroundArea(string name)
    {
        string tag = GroundTag(name);
        if (tag == "rebelcity" || tag == "nexus") return "Rebel City";
        if (tag.EndsWith("boss", StringComparison.Ordinal)) return "Bosses";
        if (tag.StartsWith("dungeon", StringComparison.Ordinal) || tag == "tut03") return "Dungeons";
        if (OpenWorldTags.Contains(tag)) return "Open world";
        return "Other";
    }

    // What a ground asset is, from the words of its name (the game's naming is regular: <ground>_<kind>_NN).
    public static string GroundKind(string name)
    {
        string key = name.ToLowerInvariant();
        if (key.Contains("prop") || key.StartsWith("rebelcity", StringComparison.Ordinal) || key.StartsWith("nexus_lamps", StringComparison.Ordinal)) return "Props";
        if (key.Contains("_center")) return "Floor";
        if (key.Contains("cliff")) return "Cliffs";
        if (key.Contains("wall")) return "Walls";
        if (key.Contains("decor")) return "Decoration";
        return "Other pieces";
    }

    public static AssetCatalog Ground { get; } = new AssetCatalog
    {
        Key = "ground",
        Title = "Pick a ground asset",
        FilterHint = "Filter by name (for example lowlands, cliff, wall)...",
        Names = () => EditorAssets.Current.GroundNames.Values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
        Picture = name => EditorAssets.Current.PictureOfGround(name),
        GroupOf = name => GroundTag(name),
        Info = name =>
        {
            AssetPicture? picture = EditorAssets.Current.PictureOfGround(name);
            string size = picture != null && picture.Half > 0
                ? "; " + L.F("about {0} units across", (Math.Round(picture.Half * 2 / 1.04, 1)).ToString(CultureInfo.CurrentCulture))
                : "";
            return name + "\n" + L.T(GroundKind(name)) + ", " + GroundTag(name) + size;
        },
        HasPictures = () => EditorAssets.Current.HasPictures,
        NoPicturesHint = "The pictures of the ground assets are not here yet: run SteambirdsGameFiles.exe (Set Up) and the game draws them. You can still pick by name.",
        Well = 150,
        WindowSize = new Size(1080, 760),
        SectionOf = name => new[] { GroundArea(name), GroundTag(name) },
        SectionOrder = GroundAreas,
        KindOf = GroundKind,
        KindOrder = GroundKinds
    };

    // Floor pieces only: the map's "Floor pieces" field. Walls have their own picker.
    public static AssetCatalog Floors { get; } = new AssetCatalog
    {
        Key = "floors",
        Title = "Pick floor pieces",
        FilterHint = "Filter floor pieces (for example lowlands, dungeon)...",
        Names = () => Ground.Names().Where(name => GroundKind(name) == "Floor").ToList(),
        Picture = name => EditorAssets.Current.PictureOfGround(name),
        GroupOf = name => GroundTag(name),
        Info = Ground.Info,
        HasPictures = () => EditorAssets.Current.HasPictures,
        NoPicturesHint = Ground.NoPicturesHint,
        Well = 120,
        DefaultWell = 120,
        WindowSize = new Size(1080, 760),
        SectionOf = name => new[] { GroundArea(name), GroundTag(name) },
        SectionOrder = GroundAreas
    };

    // Wall pieces only. Picking one sets the map's territory to the territory that uses that wall.
    public static AssetCatalog Walls { get; } = new AssetCatalog
    {
        Key = "walls",
        Title = "Pick a wall",
        FilterHint = "Filter walls (for example dungeon, nexus)...",
        Names = () => Ground.Names().Where(name => GroundKind(name) == "Walls").ToList(),
        Picture = name => EditorAssets.Current.PictureOfGround(name),
        GroupOf = name => GroundTag(name),
        Info = name => name + "\n" + GroundTag(name),
        HasPictures = () => EditorAssets.Current.HasPictures,
        NoPicturesHint = Ground.NoPicturesHint,
        Well = 120,
        DefaultWell = 120,
        WindowSize = new Size(1080, 760),
        SectionOf = name => new[] { GroundArea(name), GroundTag(name) },
        SectionOrder = GroundAreas
    };
}
