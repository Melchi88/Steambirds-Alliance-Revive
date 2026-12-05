using Lidgren.Network;

// The Dig: the tunneling drill (docs/the-dig.md, phase 1).
//
// The drill is a unit of the map with "behavior": "drill" (Enemies.Ai.cs flies it at its top speed to the point this file gives
// it, or holds it still). The route it follows is the type's "route" (the path in the map's "routes"). Every tick this file:
//   - waits until a pilot is close to it (and a few seconds have passed), then starts it;
//   - stops it in front of a closed gate on the route: a damageable one (the stone walls) is dug by the drill. Every piece
//     within drill reach loses health at 8 times the old one-piece rate (a piece that used to last drillDigSeconds now
//     lasts that divided by 8), so the head breaks several blocks at once; a locked gate is waited for;
//   - stops it while the boss or miniboss of a room that wakes with "drill" is alive (the milestones);
//   - wakes the rooms with "wakes": "drill" when the drill comes into their area;
//   - stops it at the end of the route.
//   - a repair drone (a type whose "target" is the drill) stays put until a pilot comes within drillHealCallRadius,
//     then flies to the drill and heals it while close. Each point it restores costs it the same health, so it dies when spent;
//   - when it dies, the mission is lost: the death unit appears, and the players go back to the Nexus.
// Turrets ("drillThreat": "shot") and magnet bombs ("blast") take its health in Enemies.Ai.cs. The client's
// AI bullets are not authoritative against a green-team unit, so that damage is applied on the server.
// Settings are numbers in the map's "values": drillDigSeconds (30), drillStartRadius (24, world units), drillStartDelay (5, seconds),
// drillHealPerSecond (25), drillHealRadius (8), drillHealCallRadius (8), drillHealCost (1 drone health per point restored).
// Reconstruction: the original drill speed, dig time and stops are not in the game data; the speed is the unit's speed in the
// game's config (1 unit per second), the rest are the numbers above.
public static partial class DungeonServer
{
    private const float DrillArrival = 2.5f;         // how close to a waypoint counts as being there (world units)
    private const float DrillGateGap = 4f;           // the drill stops this far before a closed gate
    private const float DrillDigRadius = 18f;        // pieces of a barricade inside this (world units) are dug together
    private const float DrillDigDamageScale = 8f;    // times the old rate, which emptied one piece in drillDigSeconds
    private const float DrillDefaultDigSeconds = 30f;
    private const float DrillDefaultStartRadius = 24f;
    private const float DrillDefaultStartDelay = 5f;
    private const float DrillDefaultHealPerSecond = 25f;
    private const float DrillDefaultHealRadius = 8f;
    private const float DrillDefaultHealCallRadius = 8f;
    private const double DrillFailDelay = 8.0;

    private sealed class DrillState
    {
        public int Id;
        public string Type = "";
        public List<(float X, float Y)> Route = new List<(float X, float Y)>();
        public float[] Cum = Array.Empty<float>();   // distance along the route to each waypoint
        public int Index;                            // the waypoint it is flying to
        public bool Started;
        public bool Arrived;
        public bool Dead;
        public bool Failed;                          // the mission-lost message and the return home already happened
        public float LastFraction = 1f;
        public bool ToldAttack;
        public bool ToldHalf;
        public bool Healing;
        public readonly HashSet<int> CalledDrones = new HashSet<int>();
        public float LastX;
        public float LastY;
        public string State = "";                    // what it is doing now (for the log and the chat)
        public double LastTick = -1;
        public readonly Dictionary<GateState, float> GateAlong = new Dictionary<GateState, float>();
    }

    private static float DrillValue(Session s, string name, float fallback)
    {
        return s.Data?.File.Values != null && s.Data.File.Values.TryGetValue(name, out float v) && v > 0f ? v : fallback;
    }

    // Makes the drill at the point "drill" of the map (the start of its route when the map has no such point).
    private static void SpawnDrill(Session s, double now, Action<string, string> log)
    {
        if (s.Data == null || s.Map == null) return;
        string typeName = "";
        Enemies.EnemyType? type = null;
        foreach (KeyValuePair<string, Enemies.EnemyType> pair in s.Data.Types)
        {
            if (!string.Equals(Enemies.TypeFlight(pair.Value), "drill", StringComparison.OrdinalIgnoreCase)) continue;
            typeName = pair.Key;
            type = pair.Value;
            break;
        }
        if (type == null) return;
        if (type.RoutePoints is not { Count: > 1 } route)
        {
            log("DUNGEON", "[dungeon] drill: the type '" + typeName + "' has no route with 2 points or more: no drill");
            return;
        }

        float x;
        float y;
        float rot = float.NaN;
        if (s.Map.Points.TryGetValue("drill", out Maps.Point point))
        {
            point.World(out x, out y);
            rot = point.Rotation;
        }
        else
        {
            x = route[0].X;
            y = route[0].Y;
        }
        int id = Enemies.CreateFromScript(s.Server, s.Connection, Role, s.Data.Key(typeName), x, y, rot, "drill", null, null, now, log);
        if (id == 0)
        {
            log("DUNGEON", "[dungeon] drill: the unit '" + typeName + "' could not be created");
            return;
        }

        var drill = new DrillState { Id = id, Type = typeName, Route = route.ToList() };
        drill.Cum = new float[route.Count];
        for (int i = 1; i < route.Count; i++)
            drill.Cum[i] = drill.Cum[i - 1] + Distance(route[i - 1].X, route[i - 1].Y, route[i].X, route[i].Y);
        s.Drill = drill;
        log("DUNGEON", "[dungeon] drill '" + typeName + "' (" + id + ") at (" + Maps.Num(x) + ", " + Maps.Num(y) + "), route of " +
            route.Count + " points, " + Maps.Num(drill.Cum[^1]) + " units");
    }

    private static float Distance(float x0, float y0, float x1, float y1)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    // How far along the route the nearest point to (x, y) is.
    private static float RouteAlong(DrillState d, float x, float y)
    {
        float best = float.MaxValue;
        float along = 0f;
        for (int i = 0; i + 1 < d.Route.Count; i++)
        {
            (float ax, float ay) = d.Route[i];
            (float bx, float by) = d.Route[i + 1];
            float sx = bx - ax;
            float sy = by - ay;
            float len2 = sx * sx + sy * sy;
            float t = len2 > 0.0001f ? Math.Clamp(((x - ax) * sx + (y - ay) * sy) / len2, 0f, 1f) : 0f;
            float d2 = Distance(x, y, ax + sx * t, ay + sy * t);
            if (d2 >= best) continue;
            best = d2;
            along = d.Cum[i] + t * MathF.Sqrt(len2);
        }
        return along;
    }

    private static float GateAlongRoute(Session s, DrillState d, GateState gate)
    {
        if (d.GateAlong.TryGetValue(gate, out float known)) return known;
        float x = 0f;
        float y = 0f;
        foreach ((float px, float py, _) in gate.Pieces)
        {
            x += px;
            y += py;
        }
        float along = gate.Pieces.Count > 0 ? RouteAlong(d, x / gate.Pieces.Count, y / gate.Pieces.Count) : float.MaxValue;
        d.GateAlong[gate] = along;
        return along;
    }

    private static void UpdateDrill(Session s, double now, Action<string, string> log)
    {
        DrillState? d = s.Drill;
        if (d == null || d.Dead) return;
        float dt = d.LastTick < 0 ? 0f : (float)Math.Min(0.5, now - d.LastTick);
        d.LastTick = now;

        if (!Enemies.GetPosition(s.Connection, d.Id, out float x, out float y))
        {
            d.Dead = true;
            FailDrill(s, d, now, log);
            return;
        }
        d.LastX = x;
        d.LastY = y;
        if (Enemies.GetHealth(s.Connection, d.Id, out float fraction))
        {
            if (fraction < d.LastFraction - 0.01f)
            {
                if (!d.ToldAttack)
                {
                    d.ToldAttack = true;
                    Bark(s, d.Id, d.Type, "underAttack");
                }
                if (fraction <= 0.5f && !d.ToldHalf)
                {
                    d.ToldHalf = true;
                    Bark(s, d.Id, d.Type, "damage");
                }
            }
            d.LastFraction = fraction;
        }

        // Waypoints: the next one once it is close to this one; the last one is the end.
        while (d.Index < d.Route.Count - 1 && Distance(x, y, d.Route[d.Index].X, d.Route[d.Index].Y) < DrillArrival) d.Index++;
        if (d.Index == d.Route.Count - 1 && Distance(x, y, d.Route[d.Index].X, d.Route[d.Index].Y) < DrillArrival) d.Arrived = true;
        float along = d.Cum[d.Index] - Distance(x, y, d.Route[d.Index].X, d.Route[d.Index].Y);

        WakeDrillRooms(s, x, y, now, log);

        string hold = "";
        string message = "";
        if (d.Arrived)
        {
            hold = "arrived";
            message = "The drill reached the end of the tunnel.";
            if (d.State != "arrived") Bark(s, d.Id, d.Type, "end");
        }
        else if (!d.Started)
        {
            float radius = DrillValue(s, "drillStartRadius", DrillDefaultStartRadius);
            float delay = DrillValue(s, "drillStartDelay", DrillDefaultStartDelay);
            bool pilot = false;
            foreach (NetConnection member in s.Members.ToList())
            {
                if (Game.GetPlane(member.RemoteUniqueIdentifier, out float px, out float py, out bool alive, out _) && alive &&
                    Distance(x, y, px, py) <= radius) pilot = true;
            }
            if (pilot && now - s.StartedAt >= delay)
            {
                d.Started = true;
                log("DUNGEON", "[dungeon] drill: started");
                Chat(s, "The drill is moving. Keep it safe!");
            }
            else
            {
                hold = "waiting";
            }
        }

        if (hold.Length == 0)
        {
            // A boss or miniboss of a room the drill woke: it does not move until the room is clear (the milestones).
            RoomState? fight = s.Rooms.FirstOrDefault(r => r.Awake && !r.Cleared && (r.Encounter.Boss || r.Encounter.Miniboss) &&
                string.Equals((r.Encounter.Wakes ?? "").Trim(), "drill", StringComparison.OrdinalIgnoreCase));
            if (fight != null)
            {
                hold = "fight:" + fight.Name;
                message = "The drill stops: defeat the " + (fight.Encounter.Boss ? "boss" : "miniboss") + "!";
            }
        }

        GateState? wall = null;
        if (hold.Length == 0)
        {
            float nearest = float.MaxValue;
            foreach (GateState gate in s.Gates)
            {
                if (gate.Open) continue;
                float gap = GateAlongRoute(s, d, gate) - along;
                if (gap < -2f || gap > DrillGateGap || gap >= nearest) continue;
                nearest = gap;
                wall = gate;
            }
            if (wall != null)
            {
                bool dig = wall.Def.Damageable || wall.Unlocked;
                hold = "gate:" + wall.Def.Name;
                message = dig ? "The drill is digging through the " + wall.Def.Name + "." : "The drill waits at the " + wall.Def.Name + ".";
                if (dig) DigNear(s, x, y, dt, now, log);
            }
        }

        (float tx, float ty) = d.Route[d.Index];
        Enemies.SetDrillTarget(s.Connection, d.Id, tx, ty, hold.Length > 0);
        RepairDrill(s, d, x, y, dt, now, log);
        SetDrillState(s, d, hold.Length > 0 ? hold : "moving", message, log);
    }

    // A type whose "target" is the drill stays where it was placed until a pilot comes within drillHealCallRadius.
    // Then it flies to the drill and heals it inside drillHealRadius. Each point restored costs the drone the same
    // health, so a drone can only give what it has and then it is gone.
    private static void RepairDrill(Session s, DrillState d, float x, float y, float dt, double now, Action<string, string> log)
    {
        if (s.Data == null || dt <= 0f || d.Dead) return;
        float radius = DrillValue(s, "drillHealRadius", DrillDefaultHealRadius);
        float call = DrillValue(s, "drillHealCallRadius", DrillDefaultHealCallRadius);
        float rate = DrillValue(s, "drillHealPerSecond", DrillDefaultHealPerSecond);
        float cost = DrillValue(s, "drillHealCost", 1f);
        bool wasHealing = d.Healing;
        bool healed = false;
        int healer = 0;
        string healerType = "";
        foreach (Tracked t in s.Units.Values)
        {
            if (t.Gone) continue;
            if (!string.Equals(s.Data.ExtrasOf(t.Type).Target, d.Type, StringComparison.OrdinalIgnoreCase)) continue;
            if (!Enemies.GetPosition(s.Connection, t.Id, out float dx, out float dy)) continue;

            if (!d.CalledDrones.Contains(t.Id))
            {
                if (!PilotNear(s, dx, dy, call))
                {
                    // The room waking up would send it after the pilot. It waits until someone flies up to it.
                    Enemies.SetDestination(s.Connection, t.Id, dx, dy, false);
                    Enemies.SetAsleep(s.Connection, t.Id, true, 0f);
                    continue;
                }
                d.CalledDrones.Add(t.Id);
                Enemies.SetAsleep(s.Connection, t.Id, false, 0f);
                log("DUNGEON", "[dungeon] drill: repair drone " + t.Id + " is going to the drill");
            }

            Enemies.SetDestination(s.Connection, t.Id, x, y, true);
            if (Distance(x, y, dx, dy) > radius) continue;
            if (!Enemies.GetHealthPoints(s.Connection, t.Id, out float left, out _)) continue;
            if (!Enemies.GetHealthPoints(s.Connection, d.Id, out float drillHp, out float drillMax)) continue;
            float missing = Math.Max(0f, drillMax - drillHp);
            float give = Math.Min(rate * dt, Math.Min(left / cost, missing));
            if (give <= 0.0001f) continue;
            float spend = Math.Min(left, give * cost);
            give = spend / cost;
            if (!Enemies.Heal(s.Connection, d.Id, give)) continue;
            Enemies.TakeDamage(s.Connection, t.Id, spend, now, log);
            healed = true;
            if (healer == 0)
            {
                healer = t.Id;
                healerType = t.Type;
            }
        }
        if (healed && !wasHealing)
        {
            Bark(s, healer, healerType, "heal");
            Bark(s, d.Id, d.Type, "heal");
            log("DUNGEON", "[dungeon] drill: repair drones are healing it");
        }
        d.Healing = healed;
    }

    private static bool PilotNear(Session s, float x, float y, float radius)
    {
        foreach (NetConnection member in s.Members.ToList())
        {
            if (Game.GetPlane(member.RemoteUniqueIdentifier, out float px, out float py, out bool alive, out _) && alive &&
                Distance(x, y, px, py) <= radius) return true;
        }
        return false;
    }

    // The drill is gone: death unit, the mission is lost, and the players go home. The loot from here on is not awarded
    // because the run never completes.
    private static void FailDrill(Session s, DrillState d, double now, Action<string, string> log)
    {
        if (d.Failed) return;
        d.Failed = true;
        SetDrillState(s, d, "destroyed", "The drill was destroyed. The mission is lost.", log);

        int wreck = 0;
        string death = s.Data?.ExtrasOf(d.Type).OnDeath ?? "";
        if (death.Length > 0 && s.Data != null && s.Data.HasType(death))
        {
            wreck = Enemies.CreateFromScript(s.Server, s.Connection, Role, s.Data.Key(death), d.LastX, d.LastY, float.NaN,
                "drill", null, null, now, log);
            if (wreck != 0) Enemies.StartDeathSequence(s.Connection, wreck, now);
        }
        Bark(s, wreck != 0 ? wreck : d.Id, d.Type, "onDeath");
        if (wreck != 0)
        {
            int gone = wreck;
            Schedule(s, now + WreckSeconds, "drill wreck", time => Enemies.RemoveUnit(s.Connection, gone, true, time));
        }

        if (s.Finished || s.Left) return;
        Schedule(s, now + DrillFailDelay, "drill destroyed", _ =>
            LeaveToNexus(s, "the drill was destroyed", false));
    }

    // Every barricade piece near the drill head. The old dig emptied one piece (the middle of the nearest gate) over
    // drillDigSeconds. This hits every piece inside DrillDigRadius, at DrillDigDamageScale times that rate, so several
    // blocks break together. A locked gate is left alone until something unlocks it.
    private static void DigNear(Session s, float x, float y, float dt, double now, Action<string, string> log)
    {
        if (dt <= 0f) return;
        float seconds = DrillValue(s, "drillDigSeconds", DrillDefaultDigSeconds);
        float damagePerSecondOfMax = DrillDigDamageScale / Math.Max(0.05f, seconds);
        foreach (GateState gate in s.Gates)
        {
            if (gate.Open || (!gate.Def.Damageable && !gate.Unlocked)) continue;
            foreach ((float px, float py, int id) in gate.Pieces)
            {
                if (id == 0 || !Enemies.IsAlive(s.Connection, id)) continue;
                if (Distance(x, y, px, py) > DrillDigRadius) continue;
                if (!Enemies.GetHealthPoints(s.Connection, id, out _, out float max) || max <= 0f) continue;
                Enemies.TakeDamage(s.Connection, id, max * damagePerSecondOfMax * dt, now, log);
            }
        }
    }

    // Rooms with "wakes": "drill" come up when the drill is inside their area.
    private static void WakeDrillRooms(Session s, float x, float y, double now, Action<string, string> log)
    {
        Ground.ToGrid(x, y, out float a, out float b);
        foreach (RoomState room in s.Rooms)
        {
            if (room.Awake || !string.Equals((room.Encounter.Wakes ?? "").Trim(), "drill", StringComparison.OrdinalIgnoreCase)) continue;
            if (DistanceToArea(room.Area, a, b) > 0f) continue;
            if (!room.Spawned) SpawnRoom(s, room, now, log);
            WakeRoom(s, room, now, log);
        }
    }

    private static void SetDrillState(Session s, DrillState d, string state, string message, Action<string, string> log)
    {
        if (state == d.State) return;
        d.State = state;
        log("DUNGEON", "[dungeon] drill: " + state);
        if (message.Length > 0) Chat(s, message);
    }
}
