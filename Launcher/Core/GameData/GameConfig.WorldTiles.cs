using System.Drawing;
using System.Globalization;

namespace SteambirdsLauncher.Core.GameData;

// The tile kinds of the game's ground (the configBinary file "territoryTiles"): the biomes of the open world (beach, lowlands,
// midlands, highlands, mountains, highmountains), its boss zones and the grounds of the dungeons. The map editor offers them as
// the "world floor" of a map (floor.worldTile): what the server (World\WorldData.cs) reads from the same file.
public sealed partial class GameConfig
{
    public sealed class WorldTile
    {
        public string Name { get; init; } = "";

        // TerritoryTileConfig.ID: the "territory" of a map (light, fog, minimap color, wall art).
        public int Id { get; init; }

        // Prefixes of the floor pieces ("<tag>_center_01...") and of the walls ("<tag>_wall_01...") in the game's ground assets.
        public string GroundTag { get; init; } = "";
        public string WallTag { get; init; } = "";
        public string ScatterTag { get; init; } = "";

        // True when the kind has floor pieces. A kind whose ground tag is "_none_" (the Combat Sim, the Nexus) still has walls and colors.
        public bool HasFloor { get; init; }

        // minimap, fog, key light, ambient and the groundColors list, in that order. The editor draws them as the territory's palette.
        public Color[] Colors { get; init; } = Array.Empty<Color>();

        // Chance that a tile with no wall gets one scatter piece (0 when the kind has no scatter).
        public float ScatterChance { get; init; }

        // What the game's texts call the zone ("Iron Lair"); empty when they have no name for it.
        public string ZoneName { get; init; } = "";

        public bool HasScatter => ScatterTag.Length > 0 && ScatterChance > 0f;

        public override string ToString() => ZoneName.Length > 0 && !string.Equals(ZoneName, Name, StringComparison.OrdinalIgnoreCase)
            ? ZoneName + " (" + Name + ")"
            : Name;
    }

    // In the order of their ids: the biomes of the world first, then the boss zones and the grounds of the dungeons.
    // Only kinds that have floor pieces. The editor's "Ground of the open world" lists these.
    public List<WorldTile> WorldTiles { get; } = new List<WorldTile>();

    // Every territory, including kinds with no floor (Combat Sim, Nexus). Walls and the color palette use this list.
    public List<WorldTile> TerritoryTiles { get; } = new List<WorldTile>();

    private const string NoTag = "_none_";

    private void ReadWorldTiles(Dictionary<string, ConfigNode> files)
    {
        ConfigNode tiles = files.TryGetValue("territoryTiles", out ConfigNode? found) ? found : ConfigNode.Missing;
        if (!tiles.IsDictionary) return;
        ConfigNode lore = files.TryGetValue("Texts/en-US/lore", out ConfigNode? texts) ? texts : ConfigNode.Missing;

        // A field of a tile kind, looking through "basedOn" like the client does (and like World\WorldData.cs).
        ConfigNode Inherited(string tile, string key)
        {
            string current = tile;
            for (int depth = 0; depth < 12 && current.Length > 0; depth++)
            {
                ConfigNode node = tiles[current];
                if (node.IsMissing) break;
                if (node.Has(key)) return node[key];
                current = node["basedOn"].AsString("");
            }
            return ConfigNode.Missing;
        }

        foreach (KeyValuePair<string, ConfigNode> pair in tiles.Pairs)
        {
            // "default" and "empty" are only the parents the others take their values from.
            if (pair.Key is "default" or "empty") continue;
            int id = Inherited(pair.Key, "ID").AsInt(0);
            string ground = Inherited(pair.Key, "groundTag").AsString("");
            if (id <= 0 || id > 255 || ground.Length == 0) continue;
            bool hasFloor = ground != NoTag;
            string wall = Inherited(pair.Key, "wallTag").AsString("");
            if (wall.Length == 0 || wall == NoTag) wall = hasFloor ? ground : "";

            string scatter = Inherited(pair.Key, "scatterTag").AsString(NoTag);
            var tile = new WorldTile
            {
                Name = pair.Key,
                Id = id,
                GroundTag = hasFloor ? ground : "",
                WallTag = wall,
                HasFloor = hasFloor,
                ScatterTag = scatter == NoTag ? "" : scatter,
                ScatterChance = scatter == NoTag ? 0f : Math.Clamp(Inherited(pair.Key, "groundScatterProbability").AsFloat(0f), 0f, 1f),
                ZoneName = lore["territory_tile_" + pair.Key + "_name"].AsString(""),
                Colors = ReadColors(pair.Key, Inherited)
            };
            TerritoryTiles.Add(tile);
            if (hasFloor) WorldTiles.Add(tile);
        }
        WorldTiles.Sort((a, b) => a.Id.CompareTo(b.Id));
        TerritoryTiles.Sort((a, b) => a.Id != b.Id ? a.Id.CompareTo(b.Id) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    // Hex from the config: RRGGBB, or RRGGBBAA (the client's HTML form). A fully transparent color is left out.
    private static Color? ReadColor(ConfigNode node)
    {
        string text = node.AsString("").Trim();
        if (text.StartsWith('#')) text = text.Substring(1);
        if (text.Length != 6 && text.Length != 8) return null;
        if (!uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hex)) return null;
        if (text.Length == 6)
            return Color.FromArgb(255, (int)((hex >> 16) & 255), (int)((hex >> 8) & 255), (int)(hex & 255));
        int alpha = (int)(hex & 255);
        if (alpha < 16) return null;
        return Color.FromArgb(alpha, (int)((hex >> 24) & 255), (int)((hex >> 16) & 255), (int)((hex >> 8) & 255));
    }

    private static Color[] ReadColors(string tile, Func<string, string, ConfigNode> inherited)
    {
        var colors = new List<Color>();
        void Add(ConfigNode node)
        {
            Color? color = ReadColor(node);
            if (color.HasValue) colors.Add(color.Value);
        }
        Add(inherited(tile, "miniRadarColor"));
        Add(inherited(tile, "fogColor"));
        Add(inherited(tile, "keyColor"));
        Add(inherited(tile, "ambientColor"));
        foreach (ConfigNode item in inherited(tile, "groundColors").Items) Add(item);
        return colors.ToArray();
    }
}
