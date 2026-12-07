using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.Editor;

// One line of the Floor pieces list: a piece of the floor and how often it comes up.
internal sealed class FloorPieceRow
{
    public int Id;
    public string Name = "";

    // Relative weight: a piece that weighs 2 comes up twice as often as one that weighs 1. 0 = the map does not use it.
    public float Weight;
}

// What a map's floor pieces are in the file ("floor.drawingPieces": the pieces it draws; "floor.pieceWeights": how often each one comes
// up, piece id -> weight) and what the Floor pieces list shows. Without weights the pieces repeat on a fixed diagonal, which gives each
// the same share of the floor; the list then shows them all at the same weight, and the first change writes the weights.
//
// The list shows the pieces the map uses and, at weight 0, the other pieces of the map's own floor (its territory's ground), so a piece
// that was switched off can be switched on again. The server and the preview pick the piece of each slot with the same function
// (Shared\Maps\FloorPieces.cs).
internal static class FloorPieceSettings
{
    public const float MaxWeight = 4f;
    public const float Step = 0.25f;

    // Weight of a piece the file lists no weight for, and the weight the game gives most pieces.
    public const float NormalWeight = 1f;

    public static bool HasWeights(JsonObject root) => Json.ObjOrNull(Json.ObjOrNull(root, "floor"), "pieceWeights") is { Count: > 0 };

    // The rows of the list: the map's pieces in the file's order, then the pieces of its territory's floor that it does not use.
    public static List<FloorPieceRow> Read(JsonObject root)
    {
        JsonObject? floor = Json.ObjOrNull(root, "floor");
        JsonObject? weights = Json.ObjOrNull(floor, "pieceWeights");
        EditorAssets assets = EditorAssets.Current;
        var rows = new List<FloorPieceRow>();
        var seen = new HashSet<int>();

        foreach (int id in Json.Ints(floor?["drawingPieces"]))
        {
            if (!seen.Add(id)) continue;
            float weight = weights != null && weights.ContainsKey(id.ToString(CultureInfo.InvariantCulture))
                ? (float)Json.Num(weights, id.ToString(CultureInfo.InvariantCulture), NormalWeight)
                : NormalWeight;
            rows.Add(new FloorPieceRow { Id = id, Name = NameOf(id), Weight = Math.Max(0f, weight) });
        }

        foreach (int id in OwnPieces(Json.Int(root, "territory", 0)))
        {
            if (seen.Add(id)) rows.Add(new FloorPieceRow { Id = id, Name = NameOf(id), Weight = 0f });
        }
        return rows;
    }

    // Writes the rows back: the pieces that weigh something are the map's pieces, in the order of the list.
    public static void Write(JsonObject root, IReadOnlyList<FloorPieceRow> rows)
    {
        JsonObject floor = Json.Obj(root, "floor");
        List<FloorPieceRow> used = rows.Where(r => r.Weight > 0f).ToList();
        floor["drawingPieces"] = Json.IntArray(used.Select(r => r.Id));
        var weights = new JsonObject();
        foreach (FloorPieceRow row in used)
            weights[row.Id.ToString(CultureInfo.InvariantCulture)] = Math.Round(row.Weight, 3);
        if (weights.Count > 0) floor["pieceWeights"] = weights;
        else floor.Remove("pieceWeights");
    }

    // The map takes the floor of this territory: every piece of its ground, each at the game's own frequency. A territory with no floor
    // (the Combat Sim walls, the Nexus) leaves the pieces as they are.
    public static void UseGameFloor(JsonObject floor, GameConfig.WorldTile tile)
    {
        List<int> ids = PiecesOfTag(tile.HasFloor ? tile.GroundTag : "");
        if (ids.Count == 0) return;
        floor["drawingPieces"] = Json.IntArray(ids);
        var weights = new JsonObject();
        foreach (int id in ids)
            weights[id.ToString(CultureInfo.InvariantCulture)] = Math.Round(EditorAssets.GameWeightOf(NameOf(id)), 3);
        floor["pieceWeights"] = weights;
    }

    // Puts the weights back to the game's own, on the pieces of the map's own floor (the other pieces are left out).
    public static void UseGameWeights(JsonObject root)
    {
        GameConfig.WorldTile? tile = WorldFloors.ForTerritory(Json.Int(root, "territory", 0));
        if (tile == null) return;
        UseGameFloor(Json.Obj(root, "floor"), tile);
    }

    // The pieces of the map's own ground: what the list offers at weight 0.
    public static List<int> OwnPieces(int territory)
    {
        GameConfig.WorldTile? tile = WorldFloors.ForTerritory(territory);
        return PiecesOfTag(tile != null && tile.HasFloor ? tile.GroundTag : "");
    }

    private static List<int> PiecesOfTag(string tag)
    {
        if (tag.Length == 0) return new List<int>();
        int[] centers = EditorAssets.Current.CenterPiecesOf(tag);
        return (centers.Length > 0 ? centers : Territories.PiecesOf(tag)).ToList();
    }

    public static string NameOf(int id)
    {
        string name = EditorAssets.Current.GroundName(id);
        return name.Length > 0 ? name : id.ToString(CultureInfo.InvariantCulture);
    }

    // The weights as the server reads them: one per piece of "drawingPieces", null when the file has none (the diagonal pattern).
    // The preview draws with the same function the server does (SteambirdsShared.FloorPiecePicker).
    public static float[]? WeightsOf(JsonObject? floor, IReadOnlyList<int> pieces) => WeightsOf(floor, pieces, out _);

    public static float[]? WeightsOf(JsonObject? floor, IReadOnlyList<int> pieces, out string problem)
    {
        problem = "";
        JsonObject? weights = Json.ObjOrNull(floor, "pieceWeights");
        if (weights == null || weights.Count == 0) return null;
        var byId = new Dictionary<int, float>();
        foreach (KeyValuePair<string, JsonNode?> pair in weights)
        {
            if (int.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                byId[id] = (float)Json.AsNumber(pair.Value, NormalWeight);
            else
            {
                problem = "\"" + pair.Key + "\" is not a floor piece id";
                return null;
            }
        }
        return SteambirdsShared.FloorPieces.Weights(pieces, byId, out problem);
    }
}
