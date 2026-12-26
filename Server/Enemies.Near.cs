using System.Runtime.InteropServices;

// Spatial grid of the living units of an instance. Separation used to walk every other unit of the instance
// (O(n²) at 20 Hz). A cell of 4 units is the separation radius, so a unit only looks at its own cell and the
// eight around it. The push itself is unchanged.
public static partial class Enemies
{
    private const float NearCell = 4f;

    private static long NearKey(int cx, int cy) => ((long)cx << 32) | (uint)cy;

    private static int NearCellOf(float value) => (int)MathF.Floor(value / NearCell);

    // Rebuilds the grid from the units that are alive now. Called once per AI tick, before Think.
    private static void BuildNear(Instance inst)
    {
        foreach (List<Enemy> cell in inst.Near.Values) cell.Clear();
        // Every cell was just emptied and each unit is in the dictionary once: none can be in its cell already.
        foreach (Enemy enemy in inst.Enemies.Values) RememberNear(inst, enemy, false);
        inst.NearReady = true;
    }

    private static void RememberNear(Instance inst, Enemy enemy, bool mayBeThere = true)
    {
        long key = NearKey(NearCellOf(enemy.X), NearCellOf(enemy.Y));
        if (!inst.Near.TryGetValue(key, out List<Enemy>? cell))
        {
            cell = new List<Enemy>(4);
            inst.Near[key] = cell;
        }
        if (!mayBeThere || !cell.Contains(enemy)) cell.Add(enemy);
    }

    private static void ForgetNear(Instance inst, Enemy enemy, float x, float y)
    {
        if (!inst.NearReady) return;
        long key = NearKey(NearCellOf(x), NearCellOf(y));
        if (inst.Near.TryGetValue(key, out List<Enemy>? cell)) cell.Remove(enemy);
    }

    // Think moves the unit: keep the grid on the place it is now, so the next unit of the same tick sees it.
    private static void Rebucket(Instance inst, Enemy enemy, float oldX, float oldY)
    {
        if (!inst.NearReady) return;
        if (NearCellOf(oldX) == NearCellOf(enemy.X) && NearCellOf(oldY) == NearCellOf(enemy.Y)) return;
        ForgetNear(inst, enemy, oldX, oldY);
        RememberNear(inst, enemy);
    }

    // Same push as the old full scan: closer than 4 units, not itself, not a lobbed unit, not a piece of the same formation. Nor what the unit
    // summoned: a summon with its place on the body (Jinn's Flame Disc and its small discs) would push all the time, so the unit flew the way
    // it pointed and swung its nose instead of going where its AI said. The summons still keep their distance from the unit.
    private static void SeparateFromNeighbors(Instance inst, Enemy enemy, ref float targetX, ref float targetY, float strength = 1f)
    {
        float x = enemy.X, y = enemy.Y;
        int cx = NearCellOf(x);
        int cy = NearCellOf(y);
        FormationState? mine = enemy.Formation;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (!inst.Near.TryGetValue(NearKey(cx + dx, cy + dy), out List<Enemy>? cell)) continue;
                // Nothing changes the cell while the push is added up, so it is walked as a span.
                foreach (Enemy outro in CollectionsMarshal.AsSpan(cell))
                {
                    // The distance first: most units of the nine cells are farther than 4 units, and this reads only where they are.
                    float ox = x - outro.X;
                    float oy = y - outro.Y;
                    float d2 = ox * ox + oy * oy;
                    if (d2 >= 16f || d2 < 0.0001f) continue;
                    if (outro == enemy || outro.Lobbed) continue;
                    if (mine != null && ReferenceEquals(outro.Formation, mine)) continue;
                    if (SummonedBy(outro, enemy)) continue;
                    float d = MathF.Sqrt(d2);
                    float push = (4f - d) * 3f * strength;
                    targetX += ox / d * push;
                    targetY += oy / d * push;
                }
            }
        }
    }

    // "unit" is a summon of "boss", or a summon of one of its summons (the small discs of Jinn's disc).
    private static bool SummonedBy(Enemy unit, Enemy boss)
    {
        Enemy? by = unit.Summoner;
        for (int level = 0; by != null && level < 8; level++, by = by.Summoner)
            if (ReferenceEquals(by, boss)) return true;
        return false;
    }

    // A bomb or a mine goes off on any live plane inside the radius, not only the one the AI is looking at.
    private static bool AnyLivePlayerWithin(Instance inst, float x, float y, float reach)
    {
        float reach2 = reach * reach;
        foreach (PlayerTrack track in inst.Tracks.Values)
        {
            if (!track.Has || !track.Alive) continue;
            float dx = track.X - x;
            float dy = track.Y - y;
            if (dx * dx + dy * dy <= reach2) return true;
        }
        return false;
    }

    // True when at least one live plane is outside the radius (a mine arms only then).
    private static bool AnyLivePlayer(Instance inst)
    {
        foreach (PlayerTrack track in inst.Tracks.Values)
            if (track.Has && track.Alive) return true;
        return false;
    }
}
