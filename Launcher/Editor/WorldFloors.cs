using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.Editor;

// The "world floor" of a map (floor.worldTile): the ground of a tile kind of the open world (lowlands, highlands3, an Iron Lair
// boss zone...) instead of the ground of a dungeon. The game's own list of tile kinds comes from the configBinary
// (GameConfig.WorldTiles); the server gives the floor its look: the pieces by weight and the random scatter (Server\World\WorldFloorLook.cs).
//
// Choosing one also sets what a reader that does not know "worldTile" needs to draw the same ground: the "territory" of the tile kind
// (light, fog, minimap color, wall art) and the "drawingPieces" (its floor pieces).
internal static class WorldFloors
{
    public static IReadOnlyList<GameConfig.WorldTile> Tiles => EditorAssets.WorldTiles;

    // False without the game's data (no configBinary): the editor cannot list the tile kinds.
    public static bool Available => Tiles.Count > 0;

    public static IEnumerable<string> Names() => Tiles.Select(t => t.Name);

    public static GameConfig.WorldTile? Find(string name)
    {
        if (name.Length == 0) return null;
        foreach (GameConfig.WorldTile tile in Tiles)
        {
            if (string.Equals(tile.Name, name, StringComparison.OrdinalIgnoreCase)) return tile;
        }
        return null;
    }

    // The tile kind the map asks for in "floor.worldTile" (null when it asks for none or the name is not known).
    public static GameConfig.WorldTile? Of(JsonObject root) => Find(Json.Str(Json.ObjOrNull(root, "floor"), "worldTile").Trim());

    // First tile kind with this territory id (the wall art of a map follows its territory).
    public static GameConfig.WorldTile? ForTerritory(int territory) => Tiles.FirstOrDefault(t => t.Id == territory);

    public static string Label(string name) => Find(name)?.ToString() ?? name;

    // What a tile kind gives the map, in one line.
    public static string Describe(GameConfig.WorldTile tile)
    {
        EditorAssets assets = EditorAssets.Current;
        int pieces = assets.CenterPiecesOf(tile.GroundTag).Length;
        string scatter = tile.HasScatter
            ? L.F("scatter '{0}' on {1}% of the tiles with no wall", tile.ScatterTag, Math.Round(tile.ScatterChance * 100))
            : L.T("no scatter");
        return L.F("{0}: territory {1}, {2} floor pieces ('{3}'), {4}.", tile, tile.Id, pieces, tile.GroundTag, scatter);
    }

    // A world floor was picked: the map takes the territory and the floor pieces of the tile kind. The scatter fields stay
    // (they only change the look); the ones that make no sense without a world floor go away when it is cleared.
    public static void Apply(MapDocument document, string name)
    {
        JsonObject floor = document.FloorJson;
        GameConfig.WorldTile? tile = Find(name);
        if (tile == null)
        {
            floor.Remove("scatterChance");
            floor.Remove("scatterSeed");
            return;
        }

        document.Territory = tile.Id;
        int[] pieces = EditorAssets.Current.CenterPiecesOf(tile.GroundTag);
        if (pieces.Length > 0) floor["drawingPieces"] = Json.IntArray(pieces);
    }
}
