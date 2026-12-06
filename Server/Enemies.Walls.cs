using Lidgren.Network;

// Enemies: the walls of the map.
//
// Until 0.12.0 an enemy was only kept inside the rectangle of its room (Ground.Rect), so it flew straight through the pillars,
// narrowings and corridor sides drawn inside that rectangle, and through the wall lines of the open world. Now the server of a map
// hands the enemies a question, "is there a wall at this point?" (SetWallTest), and the flight code of Think stops a unit that
// would enter a wall and slides it along the wall instead (KeepOutOfWalls).
//
//  - dungeons and the tutorial: the floor plan of the map. A sub-cell (3 units) is solid when it has no floor, is an edge wall, or
//    was closed by the map's "collisions" (Ground.FloorPlan.SubIsFree). The gates are units, not sub-cells of the plan.
//  - open world: WorldMap.IsWall, the wall lines the generator places inside a region.
//  - there is no pathfinding: a unit whose target is behind a wall stays at the wall, as the original server's AI did.
//
// Reconstruction: the original server's collision data is not in the client, so the unit's body is a few sample points around its
// center (BodyReach), not the real collider. enemies.json "wallCollision": false turns the whole thing off; "passesWalls": true on
// an enemy type lets that type through (a ghost); the drill of The Dig always digs through.
public static partial class Enemies
{
    // The server of a map tells where its walls are: solidAt(x, y) is true inside a wall. null = the enemies know no walls.
    public static void SetWallTest(NetServer server, NetConnection connection, string role, Func<float, float, bool>? solidAt, double now)
    {
        lock (Game.Lock)
        {
            Instance inst = GetInstance(server, connection, role, now);
            inst.SolidAt = solidAt;
        }
    }

    // The wall test of a floor plan (dungeons and the tutorial). The plan is asked for on every call, so a session that swaps its
    // plan (a new procedural layout) keeps the right walls; no plan = no walls.
    public static Func<float, float, bool> WallTestOf(Func<Ground.FloorPlan?> plan)
    {
        return (x, y) =>
        {
            Ground.FloorPlan? current = plan();
            if (current == null) return false;
            Ground.ToGrid(x, y, out float a, out float b);
            int si = (int)MathF.Floor(a * Ground.WallsPerCell);
            int sj = (int)MathF.Floor(b * Ground.WallsPerCell);
            return !current.SubIsFree(si, sj);
        };
    }

    // Half the width of the body the walls see: half the unit's radius, between a small plane and the width of one wall sub-cell.
    private static float BodyReach(Enemy enemy)
    {
        return Math.Clamp(enemy.Model.Radius * 0.5f, 0.6f, 1.5f);
    }

    // Is the unit's body (its center and four points around it, along the axes of the tile grid) in a wall?
    private static bool BodyInWall(Func<float, float, bool> solid, float x, float y, float reach)
    {
        if (solid(x, y)) return true;
        Ground.ToGrid(x, y, out float a, out float b);
        float step = reach / Ground.CellSize;
        Ground.ToWorld(a + step, b, out float x1, out float y1);
        if (solid(x1, y1)) return true;
        Ground.ToWorld(a - step, b, out x1, out y1);
        if (solid(x1, y1)) return true;
        Ground.ToWorld(a, b + step, out x1, out y1);
        if (solid(x1, y1)) return true;
        Ground.ToWorld(a, b - step, out x1, out y1);
        return solid(x1, y1);
    }

    // Called by Think after the unit moved from (prevX, prevY): a move into a wall is cut. It slides along the wall by keeping
    // the part of the move on one axis of the tile grid; with no free axis it stays where it was.
    private static void KeepOutOfWalls(Instance inst, Enemy enemy, float prevX, float prevY)
    {
        Func<float, float, bool>? solid = inst.SolidAt;
        if (solid == null || !config.WallCollision || enemy.Type.PassesWalls) return;
        // No area is not "no walls" for an enemy (the open world gives its units no area); an ally that passes through the rooms
        // of a dungeon (a rescue escort) is not stopped at the corners of a door.
        if (enemy.FreeRoam && enemy.Team != EnemyTeam) return;
        if (enemy.X == prevX && enemy.Y == prevY) return;

        float reach = BodyReach(enemy);
        if (!BodyInWall(solid, enemy.X, enemy.Y, reach)) return;
        // It was already in a wall (it spawned there): it may leave in any direction.
        if (BodyInWall(solid, prevX, prevY, reach)) return;

        Ground.ToGrid(prevX, prevY, out float pa, out float pb);
        Ground.ToGrid(enemy.X, enemy.Y, out float na, out float nb);
        float intended = MathF.Sqrt((enemy.X - prevX) * (enemy.X - prevX) + (enemy.Y - prevY) * (enemy.Y - prevY));

        Ground.ToWorld(na, pb, out float ax, out float ay);
        Ground.ToWorld(pa, nb, out float bx, out float by);
        if (!BodyInWall(solid, ax, ay, reach))
        {
            enemy.X = ax;
            enemy.Y = ay;
        }
        else if (!BodyInWall(solid, bx, by, reach))
        {
            enemy.X = bx;
            enemy.Y = by;
        }
        else
        {
            enemy.X = prevX;
            enemy.Y = prevY;
        }

        // Pushing straight into the wall: the unit has no speed left (the client extrapolates from the speed it is sent).
        float moved = MathF.Sqrt((enemy.X - prevX) * (enemy.X - prevX) + (enemy.Y - prevY) * (enemy.Y - prevY));
        if (moved < intended * 0.25f) enemy.Vel = 0f;
    }
}
