using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;
using SteambirdsAi;

// Enemy AI: the flight helpers (flying in, departing, routes, orbit points).
public static partial class Enemies
{
    // A straight flight to DestX/DestY at ArriveSpeed that slows down to the unit's own speed over the last stretch
    // (Shared\Maps\ArriveDirections.cs: BrakeDistance, MinOwnSpeed, SecondsToPoint).
    private static void FlyIn(Enemy enemy, float dt)
    {
        float dx = enemy.DestX - enemy.X;
        float dy = enemy.DestY - enemy.Y;
        float left = MathF.Sqrt(dx * dx + dy * dy);
        float fast = enemy.ArriveSpeed;
        float own = Math.Min(fast, Math.Max(enemy.VelMax, SteambirdsShared.ArriveDirections.MinOwnSpeed));
        float speed = MathF.Sqrt(own * own + (fast * fast - own * own) * Math.Min(1f, left / SteambirdsShared.ArriveDirections.BrakeDistance));
        if (left <= speed * dt)
        {
            enemy.X = enemy.DestX;
            enemy.Y = enemy.DestY;
            enemy.Vel = Math.Min(own, enemy.VelMax);
            enemy.Arriving = false;
            enemy.HasDest = false;
            enemy.Aggro = true;
            return;
        }
        enemy.X += dx / left * speed * dt;
        enemy.Y += dy / left * speed * dt;
        enemy.Rot = HeadingTo(dx, dy);
        enemy.Vel = speed;
    }

    // Straight to the leaving point at top speed. The body turns to face the way, and nothing (a wall, a room) bends the line.
    private static void FlyDeparting(Enemy enemy, float dt)
    {
        float top = Math.Max(enemy.VelMax, enemy.VelMin);
        if (top < 0.05f) top = 3.5f;
        float face = Heading(enemy.X, enemy.Y, enemy.DepartX, enemy.DepartY);
        AiMotion.Slide(ref enemy.X, ref enemy.Y, ref enemy.Rot, ref enemy.Vel, out float moveDir,
            enemy.DepartX, enemy.DepartY, top, top, Math.Max(enemy.MaxTurn, 1f), 0f, face, dt);
        enemy.OnCourse = true;
        enemy.Course = moveDir;
    }

    // Units whose AI state has "despawn": they vanish (no explosion, no XP, no loot, no wreck), a leader with its formation.
    private static void Despawn(Instance inst, List<Enemy> leaving, double now, Action<string, string> log)
    {
        var gone = new List<Enemy>(leaving);
        foreach (Enemy enemy in leaving)
        {
            if (enemy.Formation == null || !ReferenceEquals(enemy.Formation.Leader, enemy)) continue;
            gone.AddRange(enemy.Formation.Parts.Where(part => inst.Enemies.ContainsKey(part.ShortId) && !gone.Contains(part)));
        }
        foreach (Enemy enemy in gone) inst.Despawned.Add(enemy.ShortId);
        Remove(inst, gone, ReasonVanished, ResultNone, now);
        foreach (Enemy enemy in gone) log("ENEMY", inst.Role + " " + Describe(enemy) + " left at (" + Num(enemy.X) + ", " + Num(enemy.Y) + ")");
    }

    // A piece of a formation flies on its own while the state of its AI says so (AiMove.LeavePlace): it leaves the place it was
    // glued to (ring, slot, chain, points or follow) until a state without it begins.
    private static bool LeftFormationPlace(Enemy enemy)
    {
        return enemy.Formation != null && enemy.Ai != null && enemy.Ai.Out.LeavePlace && enemy.FormationSlot is { Glued: true };
    }

    // Degrees per second the body of the unit turns by itself in the state it is in (0 = it does not). The turn multipliers
    // of the state and of the unit type scale it, like they scale how fast the unit may turn.
    private static float SpinOf(Enemy enemy)
    {
        AiOutput? o = enemy.Ai?.Out;
        if (o == null || o.SpinRate == 0f) return 0f;
        return AiMotion.ScaledSpin(o.SpinRate, o.TurnMult, enemy.Type.TurnMultiplier);
    }

    // Which flight code a behavior name runs: away from the player a unit patrols; a route needs its points; a unit that
    // cannot move stands like a turret.
    private static string FlightMode(Enemy enemy, string behavior, float velMax)
    {
        if (behavior == "route") return "route";    // without points it stands turned the way it is (Think)
        if (behavior == "drill") return "drill";
        if (velMax <= 0.05f) return "turret";
        return behavior == "escort" ? "escort" : (enemy.Aggro ? behavior : "patrol");
    }

    // Next point of the unit's route: starts at the nearest one (a route flown once: at the first) and goes on to the next
    // each time it gets close. False = a route flown once has reached its end.
    private static bool RouteTarget(Enemy enemy, float velMax, out float x, out float y)
    {
        List<(float X, float Y)> points = enemy.Type.RoutePoints!;
        bool once = enemy.Type.RouteStops;
        if (enemy.RouteIndex < 0 || enemy.RouteIndex >= points.Count)
        {
            float best = float.MaxValue;
            int pick = 0;
            for (int i = 0; !once && i < points.Count; i++)
            {
                float d = Distance(enemy.X, enemy.Y, points[i].X, points[i].Y);
                if (d < best)
                {
                    best = d;
                    pick = i;
                }
            }
            enemy.RouteIndex = pick;
        }
        for (int guard = 0; guard < points.Count && Distance(enemy.X, enemy.Y, points[enemy.RouteIndex].X, points[enemy.RouteIndex].Y) < RouteArrival; guard++)
        {
            if (once && enemy.RouteIndex == points.Count - 1) break;
            enemy.RouteIndex = (enemy.RouteIndex + 1) % points.Count;
        }
        x = points[enemy.RouteIndex].X;
        y = points[enemy.RouteIndex].Y;
        if (once && enemy.RouteIndex == points.Count - 1 && Distance(enemy.X, enemy.Y, x, y) <= Math.Max(0.3f, velMax * 0.1f))
            enemy.RouteDone = true;
        return !enemy.RouteDone;
    }

    // The Dig: a unit the drill follows stands while the drill is far behind it (a little more than the distance the drill
    // waits at, so the two move together).
    private static bool AwaitsDrill(Instance inst, Enemy enemy) =>
        enemy.Type.DrillFollowDistance > 0f && DrillOf(inst) is Enemy drill &&
        Distance(enemy.X, enemy.Y, drill.X, drill.Y) > enemy.Type.DrillFollowDistance + 2f;

    // Point on the circle of radius "radius" around the player, ahead by "deviation" degrees in the orbit direction.
    // Far from the player the point is almost on the line to them (the enemy approaches); close, it goes around.
    private static void OrbitPoint(Instance inst, Enemy enemy, float radius, float deviation, out float x, out float y)
    {
        float heading = Heading(inst.PlayerX, inst.PlayerY, enemy.X, enemy.Y);
        float a = (heading + enemy.OrbitDirection * deviation) * Rad;
        x = inst.PlayerX + MathF.Sin(a) * radius;
        y = inst.PlayerY + MathF.Cos(a) * radius;
    }
}
