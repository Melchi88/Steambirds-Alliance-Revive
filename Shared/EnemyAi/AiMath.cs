namespace SteambirdsAi;

// Math of the enemy AI, in the game's convention: angle 0 = +Y, 90 = +X (clockwise), direction = (sin r, cos r).
// This folder is compiled into the server AND the launcher (the AI tab simulator), so what you see in the simulator
// is the code the server runs.
public static class AiMath
{
    public const float Rad = MathF.PI / 180f;

    public static float Heading(float x0, float y0, float x1, float y1)
    {
        return MathF.Atan2(x1 - x0, y1 - y0) / Rad;
    }

    // Degrees turned after "time" seconds by a turn that goes evenly from "from" to "to" degrees a second in "over" seconds and stays there.
    public static float Turned(float from, float to, float over, float time)
    {
        if (over <= 0f) return to * time;
        float ramp = Math.Clamp(time, 0f, over);
        return from * ramp + (to - from) * ramp * ramp / (2f * over) + to * Math.Max(0f, time - over);
    }

    // A spiral whose radius goes evenly from r0 to r1 while it turns sweep degrees: how far along it (0-1, in radius and turn) a unit
    // is once it has flown that share of its length (0-1). Flying it at one speed means taking this of an even share of the time.
    public static float SpiralAt(float r0, float r1, float sweep, float share)
    {
        share = Math.Clamp(share, 0f, 1f);
        const int Steps = 48;
        float dr = r1 - r0;
        float turn = Math.Abs(sweep) * Rad;
        Span<float> length = stackalloc float[Steps + 1];
        length[0] = 0f;
        for (int i = 0; i < Steps; i++)
        {
            float r = r0 + dr * (i + 0.5f) / Steps;
            length[i + 1] = length[i] + MathF.Sqrt(dr * dr + r * r * turn * turn) / Steps;
        }
        if (length[Steps] <= 0.0001f) return share;
        float want = share * length[Steps];
        for (int i = 0; i < Steps; i++)
        {
            if (length[i + 1] < want) continue;
            float piece = length[i + 1] - length[i];
            return (i + (piece > 0f ? (want - length[i]) / piece : 0f)) / Steps;
        }
        return 1f;
    }

    public static float NormalizeAngle(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        if (a < -180f) a += 360f;
        return a;
    }

    public static float AngleDifference(float from, float to)
    {
        return NormalizeAngle(to - from);
    }

    // AiBrainFile.HomeLimit: a point is held inside the square of half side "limit" around home (0 = no limit). The server and the
    // simulator clamp both where the unit flies to and where it is after the step.
    public static void HoldNearHome(ref float x, ref float y, float homeX, float homeY, float limit)
    {
        if (!(limit > 0f)) return;
        x = Math.Clamp(x, homeX - limit, homeX + limit);
        y = Math.Clamp(y, homeY - limit, homeY + limit);
    }

    public static float Distance(float x0, float y0, float x1, float y1)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    public static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    public static float Approach(float current, float target, float step)
    {
        if (current < target) return Math.Min(target, current + step);
        return Math.Max(target, current - step);
    }
}

// Plane flight: turns toward the destination at most maxTurn degrees per second and speeds up or slows down toward the
// wanted speed. Same rule the server used for its built-in behaviors.
public static class AiMotion
{
    // The speed a unit is born with: its usual one, but never more than its first AI state flies at. A unit that starts in a hold
    // state is born at rest, and one whose first state has a topSpeed starts no faster than it. Without this a unit fast in the
    // game data lunges before it creeps, because a low topSpeed also brakes slowly (Steer). usual = halfway between its speeds.
    public static float BirthSpeed(AiCompiledState? first, float usual)
    {
        if (first == null) return usual;
        if (first.Move.Mode == "hold") return 0f;
        return first.Move.TopSpeed > 0f ? Math.Min(usual, first.Move.TopSpeed) : usual;
    }

    public static void Steer(ref float x, ref float y, ref float rot, ref float vel, float targetX, float targetY, float targetVel,
        float velMin, float velMax, float maxTurn, bool hold, float dt, float accelRate = 0f)
    {
        float desired = AiMath.Heading(x, y, targetX, targetY);
        float delta = AiMath.AngleDifference(rot, desired);
        float turn = maxTurn * dt;
        rot = AiMath.NormalizeAngle(rot + Math.Clamp(delta, -turn, turn));

        // A sharp turn slows the plane down.
        if (!hold && Math.Abs(delta) > 100f) targetVel = Math.Max(velMin, targetVel * 0.7f);
        // accelRate (move.accel) replaces the usual rule when it is set.
        float accel = (accelRate > 0f ? accelRate : Math.Max(3f, velMax * 1.5f)) * dt;
        vel = AiMath.Approach(vel, targetVel, accel);

        if (vel > 0f)
        {
            x += MathF.Sin(rot * AiMath.Rad) * vel * dt;
            y += MathF.Cos(rot * AiMath.Rad) * vel * dt;
        }
    }

    // The widest spin the editors allow, in degrees per second. The client gets a position about 10 times a second and
    // turns the shortest way between two, so a body turning more than about 1800 degrees per second would look still.
    public const float MaxSpin = 1440f;

    // Degrees per second the body turns by itself: the spinRate of the state, scaled by the same turn multipliers that
    // scale how fast the unit may turn (the state's turnMult and the turnMultiplier of the unit type).
    public static float ScaledSpin(float spinRate, float stateTurnMult, float typeTurnMult)
    {
        float state = stateTurnMult > 0f ? stateTurnMult : 1f;
        float type = typeTurnMult > 0f ? typeTurnMult : 1f;
        return Math.Clamp(spinRate * state * type, -MaxSpin, MaxSpin);
    }

    // A unit in the air (the toss move): the AI says exactly where it is and how fast. The body points along the flight,
    // or tumbles at spinRate degrees per second.
    public static void Thrown(ref float x, ref float y, ref float rot, ref float vel, AiOutput o, float spinRate, float dt)
    {
        x = o.ThrowX;
        y = o.ThrowY;
        vel = o.ThrowSpeed;
        rot = spinRate != 0f ? AiMath.NormalizeAngle(rot + spinRate * dt) : o.ThrowDir;
    }

    // Moves straight to the destination (never past it) while the body turns on its own: toward faceRot when it is a
    // number, otherwise spinRate degrees per second. moveDir is the heading of the step.
    public static void Slide(ref float x, ref float y, ref float rot, ref float vel, out float moveDir, float targetX, float targetY,
        float targetVel, float velMax, float maxTurn, float spinRate, float faceRot, float dt, float accelRate = 0f)
    {
        if (!float.IsNaN(faceRot))
        {
            float turn = maxTurn * dt;
            rot = AiMath.NormalizeAngle(rot + Math.Clamp(AiMath.AngleDifference(rot, faceRot), -turn, turn));
        }
        else rot = AiMath.NormalizeAngle(rot + spinRate * dt);

        float left = AiMath.Distance(x, y, targetX, targetY);
        moveDir = left > 0.0001f ? AiMath.Heading(x, y, targetX, targetY) : rot;
        float accel = (accelRate > 0f ? accelRate : Math.Max(3f, velMax * 3f)) * dt;
        vel = AiMath.Approach(vel, Math.Clamp(targetVel, 0f, Math.Max(0f, velMax)), accel);
        float step = Math.Min(vel * dt, left);
        if (step <= 0f) return;
        x += MathF.Sin(moveDir * AiMath.Rad) * step;
        y += MathF.Cos(moveDir * AiMath.Rad) * step;
        if (step >= left) vel = 0f;
    }
}

// Where one gun points for its next shot (the game's FireMode patterns). Same logic as the client's GunMountInfo.
public static class AiGunAim
{
    // "relative" = angle from the unit's front to the player. Returns false when the player is outside the arc.
    // "rotation" is the direction of the shot relative to the unit's front.
    //
    // "anyDirection" (see IsAnyDirection): the mount shoots all around, turning a little between shots, like a sprinkler.
    public static bool TryAim(int mode, float center, float arc, int burst, int ammo, ref float turn, bool freeAim, float relative,
        double now, out float rotation, bool anyDirection = false)
    {
        bool reverse = false;
        return TryAim(mode, center, arc, burst, ammo, ref turn, ref reverse, freeAim, relative, now, out rotation, anyDirection, null, 1);
    }

    // The same, with the sprinkler of the game: "turn" is the angle the mount points at (NaN = it has not fired yet, so it sits
    // at its mount angle) and "reverse" is the direction a SprinklerTurnback is going. With the pattern of the gun, the mount
    // turns by the gun's own increment after each bullet, flies back to its start when the burst ends (flyback) and turns around
    // at the turnback angle, as GunMountInfo.FireBullet does. "ammo" is the ammo before this shot and "bullets" is multiBullets:
    // the game turns the mount once per bullet, then sends the angle.
    public static bool TryAim(int mode, float center, float arc, int burst, int ammo, ref float turn, ref bool reverse, bool freeAim,
        float relative, double now, out float rotation, bool anyDirection, GunPattern? pattern, int bullets)
    {
        float halfArc = arc > 0.5f ? arc * 0.5f : 30f;
        float deviation = AiMath.AngleDifference(center, relative);
        if (!anyDirection && pattern != null && (mode == 5 || mode == 6))
        {
            if (float.IsNaN(turn)) turn = center;
            for (int i = 0; i < Math.Max(1, bullets); i++)
            {
                int left = ammo - 1 - i;
                if (mode == 5)
                {
                    turn += pattern.SprinklerIncrement;
                }
                else
                {
                    float toGo = reverse ? pattern.SprinklerStart - turn : pattern.SprinklerTurnback - turn;
                    reverse = toGo * pattern.SprinklerIncrement < 0f;
                    turn += reverse ? -pattern.SprinklerIncrement : pattern.SprinklerIncrement;
                }
                if (left == 0 && pattern.SprinklerFlyback) turn = pattern.SprinklerStart;
            }
            rotation = AiMath.NormalizeAngle(turn);
            return true;
        }
        if (float.IsNaN(turn)) turn = 0f;
        if (anyDirection) mode = 5;

        switch (mode)
        {
            case 5: // Sprinkler: spiral, no aiming
            case 6: // SprinklerTurnback
                turn = AiMath.NormalizeAngle(turn + 23f);
                rotation = center + turn;
                return true;

            case 3: // Hose: sweeps the arc from side to side. With no arc it stays on its mount, as in GunMountInfo (the
                    // Ghost Train's track: a sweep there would turn each bar of the track a different way).
                float sweep = arc > 0.5f ? halfArc : 0f;
                rotation = center + sweep * MathF.Sin((float)(now * 3.0));
                return Math.Abs(deviation) <= halfArc + 30f;

            case 1: // ArcRight: crosses the arc during the charge
            case 2: // ArcLeft
            {
                int shots = Math.Max(1, burst);
                float progress = shots <= 1 ? 0.5f : (float)(shots - ammo) / (shots - 1);
                float direction = mode == 1 ? 1f : -1f;
                rotation = center - direction * halfArc + direction * 2f * halfArc * progress;
                return Math.Abs(deviation) <= halfArc + 20f;
            }

            case 7: // JustShootDammit: shoots where the gun points
                rotation = center;
                // 360-degree arc (bullet rings): shoots in any direction, without needing to face it.
                return arc >= 359f || Math.Abs(deviation) <= 60f;
        }

        // Aimed
        if (freeAim || arc >= 359f)
        {
            rotation = relative;
            return true;
        }
        if (arc > 0.5f)
        {
            if (Math.Abs(deviation) > halfArc + 5f)
            {
                rotation = 0f;
                return false;
            }
            rotation = center + Math.Clamp(deviation, -halfArc, halfArc);
            return true;
        }

        // No arc: a gun fixed forward, with a small correction.
        if (Math.Abs(deviation) > 35f)
        {
            rotation = 0f;
            return false;
        }
        rotation = center + Math.Clamp(deviation, -8f, 8f);
        return true;
    }

    // A bullet that does not travel is a marker left on the path, not a shot at the player: it leaves straight out of its mouth,
    // in range or not. The Worker Bee's trail (JustShootDammit) and the Ghost Train's track (a Hose with no arc).
    public static bool IsMarker(int mode, float arc, float speed)
    {
        return (mode == 7 && speed <= 0.05f) || (mode == 3 && arc <= 0.5f && Math.Abs(speed) <= 0.05f);
    }

    // The guns the game names "anydir" and files as JustShootDammit with a 360 degree arc (the Five Star, the Solaris planets and rings,
    // the Meowza mounts) shoot in every direction: on the original server the unit told the mount where to point, and no build has that
    // code. Reconstruction: they turn between shots like a sprinkler. Guns of the same mode with other names keep shooting where they point.
    public static bool IsAnyDirection(int mode, float arc, string name)
    {
        return mode == 7 && arc >= 359f && name.StartsWith("anydir", StringComparison.OrdinalIgnoreCase);
    }

    // How far, to each side of the direction the mount points, the player can be for the mount to fire (the same limits as TryAim).
    // 180 or more = all around.
    public static float FiringHalfWidth(int mode, float arc, bool freeAim)
    {
        float halfArc = arc > 0.5f ? arc * 0.5f : 30f;
        switch (mode)
        {
            case 5:
            case 6:
                return 180f;
            case 3:
                return halfArc + 30f;
            case 1:
            case 2:
                return halfArc + 20f;
            case 7:
                return arc >= 359f ? 180f : 60f;
        }
        if (freeAim || arc >= 359f) return 180f;
        if (arc > 0.5f) return halfArc + 5f;
        return 35f;
    }

    // Name and one-line explanation of a FireMode of the game (the numbers of units_config.txt).
    public static string ModeName(int mode) => mode switch
    {
        0 => "Aimed",
        1 => "ArcRight",
        2 => "ArcLeft",
        3 => "Hose",
        5 => "Sprinkler",
        6 => "SprinklerTurnback",
        7 => "JustShootDammit",
        _ => "Mode " + mode
    };

    public static string ModeHelp(int mode) => mode switch
    {
        0 => "turns toward the player inside its firing arc",
        1 => "sweeps the arc from left to right during each burst",
        2 => "sweeps the arc from right to left during each burst",
        3 => "sweeps the arc back and forth like a hose",
        5 => "spirals around without aiming",
        6 => "spirals around without aiming and turns back",
        7 => "shoots where the mount points, aiming or not",
        _ => "unknown pattern"
    };

    // How far a bullet of this gun goes.
    public static float Range(float speed, float duration, float range)
    {
        float flight = speed * duration;
        float result = range > 0.1f ? range : flight;
        if (flight > 0.1f) result = Math.Min(result, flight * 1.1f);
        return result > 0.5f ? result : 18f;
    }
}
