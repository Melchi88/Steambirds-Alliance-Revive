using SteambirdsLauncher.Core;
using SteambirdsLauncher.EnemyAi;

namespace SteambirdsLauncher.Editor;

// The unit types of the map being edited (and, for the fields that also accept them, the types of enemies.json) as an asset catalog,
// so the fields that name a unit type (the type of a room group, of a gate, what a unit leaves when it dies, what it summons...) use
// the same picker as everything else. A type shows its name, the picture of the game unit it is made from and the name that unit has
// in the game.
internal static class MapTypeCatalog
{
    public const string ThisMap = "Unit types of this map";
    public const string EnemiesFile = "Unit types of enemies.json";

    // "withEnemiesJson": the types of enemies.json are listed too (a field may name one, the server knows them); the tool palette lists
    // the types of the map only.
    public static AssetCatalog Create(EditorContext context, bool withEnemiesJson)
    {
        // Name of the game unit of each type of enemies.json, read again whenever the list is asked for.
        var external = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        List<string> Names()
        {
            own.Clear();
            external.Clear();
            var names = new List<string>();
            foreach (string name in context.TypeNames())
            {
                if (own.Add(name)) names.Add(name);
            }
            if (withEnemiesJson)
            {
                foreach (AiUnitChoice type in AiUnits.EnemyTypes(Path.Combine(LauncherPaths.ServerFolder, "enemies.json")))
                {
                    if (type.TypeId.Length == 0 || own.Contains(type.TypeId) || external.ContainsKey(type.TypeId)) continue;
                    external[type.TypeId] = type.UnitName;
                    names.Add(type.TypeId);
                }
            }
            return names;
        }

        string TemplateOf(string name) => Json.Str(Json.ObjOrNull(Json.ObjOrNull(context.Root, "types"), name), "template");

        GameUnit? UnitOf(string name)
        {
            if (external.TryGetValue(name, out string? unitName)) return unitName.Length > 0 ? EditorAssets.Current.Units.GetValueOrDefault(unitName) : null;
            string template = TemplateOf(name);
            return AiUnits.Resolve(template.Length > 0 ? template : name);
        }

        return new AssetCatalog
        {
            Key = "map-types",
            Title = "Pick a unit type",
            FilterHint = "Filter unit types...",
            Names = Names,
            Picture = name => EditorAssets.Current.PictureOfUnit(UnitOf(name)?.Name ?? ""),
            GroupOf = name => external.ContainsKey(name) ? EnemiesFile : ThisMap,
            GroupOrder = new[] { ThisMap, EnemiesFile },
            Secondary = name =>
            {
                GameUnit? unit = UnitOf(name);
                if (unit == null) return "";
                string game = EditorAssets.UnitDisplayName(unit.Name);
                if (!unit.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) game = game.Length > 0 ? game + "  (" + unit.Name + ")" : unit.Name;
                return game;
            },
            Info = name =>
            {
                GameUnit? unit = UnitOf(name);
                if (unit == null) return name;
                string game = EditorAssets.UnitDisplayName(unit.Name);
                return name + "\n" + L.F("game unit: {0}", unit.Name) + (game.Length > 0 ? "   |   " + L.F("in the game: {0}", game) : "");
            },
            HasPictures = () => EditorAssets.Current.HasPictures,
            NoPicturesHint = "The pictures of the units are not here yet: run SteambirdsGameFiles.exe (Set Up) and the game draws them. You can still pick by name.",
            DefaultWell = 96,
            Well = 96,
            WindowSize = new Size(760, 560)
        };
    }
}
