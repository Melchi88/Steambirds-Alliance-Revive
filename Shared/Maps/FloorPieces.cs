namespace SteambirdsShared;

// Which floor piece each slot of a map's floor uses ("floor.drawingPieces" and "floor.pieceWeights").
// The server and the map editor share this, so the preview draws the pieces the game will draw.
//
//   - No weights: the pieces repeat on a fixed diagonal, the way the recreated dungeons always did.
//   - With weights: each slot gets a piece at random, a piece with a bigger weight comes up more often, and a piece with weight 0 never.
//     The same slot always gets the same piece (the roll comes from the slot's position, not from a random generator that moves).
public sealed class FloorPiecePicker
{
    private readonly int count;
    private readonly float[]? cumulative;
    private readonly float total;

    // weights = null: the diagonal pattern. Otherwise one weight per piece (see FloorPieces.Weights).
    public FloorPiecePicker(int count, float[]? weights)
    {
        this.count = Math.Max(0, count);
        if (weights == null || weights.Length != this.count || this.count == 0) return;
        cumulative = new float[this.count];
        float sum = 0f;
        for (int i = 0; i < this.count; i++)
        {
            sum += Math.Max(0f, weights[i]);
            cumulative[i] = sum;
        }
        total = sum;
        if (total <= 0f) cumulative = null;
    }

    // Index of the piece for the slot (k, l) of tile (a, b); 0 when there are no pieces.
    public int Index(int a, int b, int k, int l)
    {
        if (count <= 1) return 0;
        if (cumulative == null)
        {
            int sum = a + b + k + l;
            return ((sum % count) + count) % count;
        }

        unchecked
        {
            uint hash = (uint)((a * 2 + k) * 374761393) ^ (uint)((b * 2 + l) * 668265263) ^ 0x9e3779b9u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            hash *= 3266489917u;
            hash ^= hash >> 16;
            float roll = (float)(hash / 4294967296.0) * total;
            for (int i = 0; i < count; i++)
            {
                if (roll < cumulative[i]) return i;
            }
            // Rounding at the very end of the range: the last piece that can come up.
            for (int i = count - 1; i >= 0; i--)
            {
                if (cumulative[i] > (i == 0 ? 0f : cumulative[i - 1])) return i;
            }
            return count - 1;
        }
    }
}

public static class FloorPieces
{
    // The weights of the pieces in the order of "drawingPieces". "byId" is what the file's "pieceWeights" says (piece id -> weight);
    // a piece it does not list weighs 1, an id it lists that is not a piece is ignored.
    // Null when the file has no weights (the pieces then repeat on the diagonal). "problem" is empty when the weights are fine; a
    // problem (a negative or not-a-number weight, or every weight 0) also gives null, so a floor is never drawn with no piece.
    public static float[]? Weights(IReadOnlyList<int> pieces, IReadOnlyDictionary<int, float>? byId, out string problem)
    {
        problem = "";
        if (byId == null || byId.Count == 0 || pieces.Count == 0) return null;

        var weights = new float[pieces.Count];
        float sum = 0f;
        for (int i = 0; i < pieces.Count; i++)
        {
            float weight = byId.TryGetValue(pieces[i], out float found) ? found : 1f;
            if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f)
            {
                problem = Msg.F("the weight of floor piece {0} is not a number from 0 up", pieces[i]);
                return null;
            }
            weights[i] = weight;
            sum += weight;
        }
        if (sum <= 0f)
        {
            problem = Msg.T("every floor piece has weight 0, so none could be drawn");
            return null;
        }
        return weights;
    }
}
