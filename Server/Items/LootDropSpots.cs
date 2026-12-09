// Where the items a player drops land: a half circle BELOW the plane (toward -Y, the bottom of the screen),
// so the player can fly out through the open top without touching a bag, and no bag sits on another.
//
// Rings of spots around the plane: the first ring is far enough that the plane does not touch its bags (a bag is
// collected by contact once it is 1 second old), later rings are one step further out. The spots of a ring are
// evenly spaced along the half circle, at least `Spacing` apart, and are used from the bottom outward. A spot is
// free when no bag the player can see is within `Spacing` of it.
public static class LootDropSpots
{
    // World units. The bag is drawn at scale 0.87; the plane's own size decides the first ring.
    public const float FirstRadius = 1.9f;
    public const float Spacing = 1.15f;
    public const int MaxRings = 40;

    // The first free spot around (centerX, centerY). `occupied` holds the positions of the bags in the way.
    // With every ring full (never in practice) the outermost spot is returned.
    public static (float X, float Y) Pick(float centerX, float centerY, IReadOnlyList<(float X, float Y)> occupied)
    {
        float limit = Spacing * Spacing * 0.98f;
        (float X, float Y) last = (centerX, centerY - FirstRadius);
        for (int ring = 0; ring < MaxRings; ring++)
        {
            float radius = FirstRadius + ring * Spacing;
            int gaps = Math.Max(1, (int)Math.Floor(Math.PI * radius / Spacing));
            // Bottom center first, then alternating right and left, so a few items form a tidy fan under the plane.
            foreach (int slot in SlotOrder(gaps + 1))
            {
                double theta = Math.PI * slot / gaps;     // 0 = right, pi/2 = straight below, pi = left
                float x = centerX + (float)(Math.Cos(theta) * radius);
                float y = centerY - (float)(Math.Sin(theta) * radius);
                last = (x, y);
                if (IsFree(x, y, occupied, limit)) return last;
            }
        }
        return last;
    }

    private static bool IsFree(float x, float y, IReadOnlyList<(float X, float Y)> occupied, float limitSquared)
    {
        foreach ((float ox, float oy) in occupied)
        {
            float dx = ox - x, dy = oy - y;
            if (dx * dx + dy * dy < limitSquared) return false;
        }
        return true;
    }

    // Slot numbers 0..count-1 ordered from the middle outward.
    private static IEnumerable<int> SlotOrder(int count)
    {
        return Enumerable.Range(0, count).OrderBy(i => Math.Abs(i - (count - 1) / 2.0)).ThenBy(i => i);
    }
}
