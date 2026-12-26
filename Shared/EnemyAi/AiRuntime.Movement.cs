namespace SteambirdsAi;

// The running AI: what a state does with its movement (course, orbit, steps, path, toss).
public sealed partial class AiRuntime
{
    private void StartCourse(AiMove m, in AiSense s)
    {
        float from = float.IsNaN(courseNow) ? s.Rot : courseNow;
        float angle = m.Angle > 0f ? m.Angle : 90f;
        float turn = 0f;
        switch ((m.Side ?? "").Trim().ToLowerInvariant())
        {
            case "left":
                turn = -angle;
                break;
            case "right":
                turn = angle;
                break;
            case "out":
            {
                // The side that leads away from the middle of the room (of where it was born, with no room). Dead center: a coin toss.
                float cx = s.HasRoom ? s.RoomX : s.HomeX;
                float cy = s.HasRoom ? s.RoomY : s.HomeY;
                float right = (from + 90f) * AiMath.Rad;
                float dot = (s.X - cx) * MathF.Sin(right) + (s.Y - cy) * MathF.Cos(right);
                turn = Math.Abs(dot) < 0.5f ? arcSide * angle : dot > 0f ? angle : -angle;
                break;
            }
        }
        courseNow = from;
        courseGoal = AiMath.NormalizeAngle(from + turn);
    }

    // ------------------------------------------------------------------ what the state does

    private bool OrbitCenter(string around, in AiSense s, out float cx, out float cy)
    {
        if (AiCatalog.IsMarkerAround(around)) return MarkerCenter(around, s, out cx, out cy);
        switch ((around ?? "").Trim().ToLowerInvariant())
        {
            case "summoner":
                cx = s.SummonerX;
                cy = s.SummonerY;
                return s.HasSummoner;
            case "summonersummoner":
                cx = s.SummonerSummonerX;
                cy = s.SummonerSummonerY;
                return s.HasSummonerSummoner;
            case "home":
                cx = s.HomeX;
                cy = s.HomeY;
                return true;
            case "leader":
                cx = s.LeaderX;
                cy = s.LeaderY;
                return s.HasLeader;
            default:
                cx = s.TargetX;
                cy = s.TargetY;
                return s.HasTarget;
        }
    }

    // The same, for a locked orbit with absolute: where the center was when the first of these states in a row started.
    private bool FixedCenter(AiMove m, in AiSense s, out float cx, out float cy)
    {
        if (float.IsNaN(fixedCenterX))
        {
            if (!OrbitCenter(m.Around, s, out cx, out cy)) return false;
            fixedCenterX = cx;
            fixedCenterY = cy;
        }
        cx = fixedCenterX;
        cy = fixedCenterY;
        return true;
    }

    // path with arriveSeconds: where the unit has to be "elapsed" seconds into the state, going from where it was when the state started
    // through every point at one even pace.
    private void TimedPathPoint(AiMove m, List<AiPoint> points, in AiSense s, float elapsed, out float x, out float y)
    {
        float length = 0f, fromX = pathFromX, fromY = pathFromY;
        foreach (AiPoint point in points)
        {
            PathPoint(m, point, s, out float px, out float py);
            length += AiMath.Distance(fromX, fromY, px, py);
            fromX = px;
            fromY = py;
        }
        x = fromX;
        y = fromY;
        if (elapsed >= m.ArriveSeconds) return;
        float left = length * Math.Max(0f, elapsed) / m.ArriveSeconds;
        fromX = pathFromX;
        fromY = pathFromY;
        foreach (AiPoint point in points)
        {
            PathPoint(m, point, s, out float px, out float py);
            float leg = AiMath.Distance(fromX, fromY, px, py);
            if (left <= leg && leg > 0.0001f)
            {
                x = fromX + (px - fromX) * left / leg;
                y = fromY + (py - fromY) * left / leg;
                return;
            }
            left -= leg;
            fromX = px;
            fromY = py;
        }
    }

    // orbit lock with arc: this unit's place on the arc, relative to baseRot (as lockAngle). The unit and the other units of the same
    // unit its summoner summoned share "arc" degrees of the circle, evenly from end to end, in the order they go round it now. Counted
    // once, when the state starts. On the summoner's body (no revolve) the gap that is left is centered behind the center (180 degrees
    // from baseRot). On a circle that revolves the arc is centered where the group is now, and the order is counted round from one unit
    // of the group (the first in Order), not from a fixed heading: the units of a group may start the state a tick apart and they
    // revolve meanwhile, so a fixed heading could fall between two of them for one and not for the other, and two would take one place.
    // "byOrder" (a fixed center with no revolve): the places go by the order the units were summoned in, whatever their headings, because
    // units still circling something else beside the center pass each other as seen from it, and two that count a moment apart could take
    // one place.
    private static float ArcSlot(float arc, float myAngle, AiSense s, float ox, float oy, float baseRot, bool revolves, bool byOrder)
    {
        static float Wrap(float a) { a %= 360f; return a < 0f ? a + 360f : a; }
        var group = new List<(float Angle, int Order)> { (myAngle, 0) };
        foreach ((float x, float y, int order) in s.SiblingPlaces?.Invoke() ?? Array.Empty<(float, float, int)>())
            group.Add((AiMath.Heading(ox, oy, x, y) - baseRot, order));
        int count = group.Count;
        float step = count > 1 ? arc / (count - 1) : 0f;
        if (!revolves && byOrder)
        {
            int before = 0;
            foreach (var g in group) if (g.Order < 0) before++;
            return AiMath.NormalizeAngle(180f + (360f - arc) / 2f + (count > 1 ? before * step : arc / 2f));
        }
        if (!revolves)
        {
            float mine = Wrap(myAngle - 180f);
            int behind = 0;
            foreach (var g in group) if (Wrap(g.Angle - 180f) < mine) behind++;
            return AiMath.NormalizeAngle(180f + (360f - arc) / 2f + (count > 1 ? behind * step : arc / 2f));
        }
        float anchor = group[0].Angle;
        int first = 0;
        foreach (var g in group) if (g.Order < first) { first = g.Order; anchor = g.Angle; }
        float myOffset = Wrap(myAngle - anchor), sum = 0f;
        int rank = 0;
        foreach (var g in group)
        {
            float offset = Wrap(g.Angle - anchor);
            sum += offset;
            if (offset < myOffset) rank++;
        }
        float middle = anchor + sum / count;
        return AiMath.NormalizeAngle(middle + (rank - (count - 1) / 2f) * step);
    }

    // The place a wander move wanders around: "player", "summoner", "leader" or "home". Empty (and anything else) is home, the way wander
    // always worked. When that place is not there this tick (no player, the summoner or the leader is gone) it is home too.
    private void WanderCenter(string? around, in AiSense s, out float cx, out float cy)
    {
        if (AiCatalog.IsMarkerAround(around) && MarkerCenter(around!, s, out cx, out cy)) return;
        string kind = (around ?? "").Trim().ToLowerInvariant();
        if ((kind == "player" && s.HasTarget) || (kind == "summoner" && s.HasSummoner) || (kind == "summonersummoner" && s.HasSummonerSummoner) || (kind == "leader" && s.HasLeader))
        {
            if (kind == "player") { cx = s.TargetX; cy = s.TargetY; }
            else if (kind == "summoner") { cx = s.SummonerX; cy = s.SummonerY; }
            else if (kind == "summonersummoner") { cx = s.SummonerSummonerX; cy = s.SummonerSummonerY; }
            else { cx = s.LeaderX; cy = s.LeaderY; }
            return;
        }
        cx = s.HomeX;
        cy = s.HomeY;
    }

    // Flies to a circle of "radius" around (cx, cy) and goes around it; far from the circle it goes at "farSpeed".
    private void Orbit(in AiSense s, AiMove m, float cx, float cy, float radius, float distance, float speed, float top, AiOutput o)
    {
        float spin = m.Spin > 0 ? 1f : m.Spin < 0 ? -1f : defaultSpin;
        float heading = AiMath.Heading(cx, cy, s.X, s.Y);
        float a = (heading + spin * m.Deviation) * AiMath.Rad;
        o.TargetX = cx + MathF.Sin(a) * radius;
        o.TargetY = cy + MathF.Cos(a) * radius;
        float far = m.FarSpeed ?? speed;
        o.TargetVel = top * (distance > radius * Math.Max(1f, m.FarFactor) ? far : speed);
    }

    // Straight steps of a fixed length, then a turn by a fixed angle. The destination never uses the player.
    // The body stops at the corner and turns before the next step, so the path is the shape and not a rounded corner.
    private void Steps(in AiSense s, AiMove m, float top, float speed, AiOutput o)
    {
        float turn = StepAngle(m);
        float length = Math.Max(0.5f, m.Distance);
        float pace = Math.Max(0.1f, top * speed);
        o.Slide = true;

        if (stepPhase == 0)
        {
            cornerX = s.X;
            cornerY = s.Y;
            legHeading = SnapHeading(s.Rot, turn);
            zigSide = m.Spin < 0 ? -1f : 1f;
            SetStepEnd(length);
            stepPhase = 1;
        }

        if (stepPhase == 1)
        {
            float left = AiMath.Distance(s.X, s.Y, legX, legY);
            if (left >= 0.2f)
            {
                o.TargetX = legX;
                o.TargetY = legY;
                o.TargetVel = pace;
                o.FaceRot = legHeading;
                return;
            }
            legsDone++;
            CornerWarning(Brain.States[stateIndex], o);
            stepPhase = 2;
            cornerDropped = false;
            nextHeading = NextStepHeading(m, turn);
            pauseUntil = s.Now + Math.Max(0f, m.Pause);
            turnDeadline = pauseUntil + 3.0;
        }

        float gap = AiMath.Distance(s.X, s.Y, legX, legY);
        if (gap > 0.08f)
        {
            o.TargetX = legX;
            o.TargetY = legY;
            o.TargetVel = Math.Min(pace, gap * 6f);
            o.FaceRot = nextHeading;
            return;
        }
        if (!cornerDropped)
        {
            cornerDropped = true;
            QueueCornerSummons(s);
        }
        bool facing = Math.Abs(AiMath.AngleDifference(s.Rot, nextHeading)) < 8f;
        bool waited = s.Now >= pauseUntil;
        if ((!facing && s.Now < turnDeadline) || (facing && !waited))
        {
            o.TargetX = legX;
            o.TargetY = legY;
            o.TargetVel = 0f;
            o.FaceRot = nextHeading;
            return;
        }
        cornerX = legX;
        cornerY = legY;
        legHeading = nextHeading;
        SetStepEnd(length);
        stepPhase = 1;
        o.TargetX = legX;
        o.TargetY = legY;
        o.TargetVel = pace;
        o.FaceRot = legHeading;
    }

    private void SetStepEnd(float length)
    {
        float rad = legHeading * AiMath.Rad;
        legX = cornerX + MathF.Sin(rad) * length;
        legY = cornerY + MathF.Cos(rad) * length;
    }

    private static float SnapHeading(float rot, float angle)
    {
        if (angle < 1f) return AiMath.NormalizeAngle(rot);
        return AiMath.NormalizeAngle(MathF.Round(rot / angle) * angle);
    }

    // Degrees turned at each corner. Grid and an empty shape are the 90 degree square; custom reads Angle.
    private static float StepAngle(AiMove m)
    {
        switch ((m.Shape ?? "").Trim().ToLowerInvariant())
        {
            case "hexagon": return 60f;
            case "triangle": return 120f;
            case "octagon": return 45f;
            case "custom":
                return m.Angle >= 1f && m.Angle <= 180f ? m.Angle : 90f;
            default:
                return 90f;
        }
    }

    private float NextStepHeading(AiMove m, float angle)
    {
        string shape = (m.Shape ?? "").Trim().ToLowerInvariant();
        float sign;
        if (shape == "grid") sign = rng.Next(2) == 0 ? -1f : 1f;
        else if (m.Spin < 0) sign = -1f;
        else if (m.Spin > 0 || shape != "custom") sign = 1f;
        else
        {
            zigSide = -zigSide;
            sign = zigSide;
        }
        return AiMath.NormalizeAngle(legHeading + sign * angle);
    }

    // A state whose warning plays at each corner (AiStateFile.WarningOn "corner"): this tick's corner plays it.
    private static void CornerWarning(AiCompiledState state, AiOutput o)
    {
        if (!state.WarningOnCorner || state.Warning.Length == 0) return;
        o.Warning = state.Warning;
    }

    // Where a point of a path is on the map: from where the unit was born, or (frame "entry") from where it was and the way it pointed
    // when the state started, x to its right and y ahead.
    private void PathPoint(AiMove m, AiPoint point, in AiSense s, out float x, out float y)
    {
        if (string.Equals((m.Frame ?? "").Trim(), "entry", StringComparison.OrdinalIgnoreCase))
        {
            float r = pathFromRot * AiMath.Rad;
            float sin = MathF.Sin(r), cos = MathF.Cos(r);
            x = pathFromX + point.X * cos + point.Y * sin;
            y = pathFromY - point.X * sin + point.Y * cos;
            return;
        }
        x = s.HomeX + point.X;
        y = s.HomeY + point.Y;
    }

    private void QueueCornerSummons(in AiSense s)
    {
        foreach (AiSummonEntry line in Brain.States[stateIndex].Summons)
            if (AiSummonEntry.IsCorner(line.On)) QueueSummon(line, s);
    }

    // The heading a dash locks when the state starts. Empty facing keeps the way the unit already points.
    // path with a facing: where the body points while it slides. random holds the heading noted when the state started.
    private float PathFace(string facing, in AiSense s)
    {
        if (facing == "player" && s.HasTarget) return AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY);
        if (facing == "away" && s.HasTarget) return AiMath.Heading(s.TargetX, s.TargetY, s.X, s.Y);
        if (facing == "random" && !float.IsNaN(wantedHeading)) return wantedHeading;
        return pathFromRot;
    }

    private float DashHeading(AiMove m, in AiSense s)
    {
        string facing = (m.Facing ?? "").Trim().ToLowerInvariant();
        if (facing == "random")
            return AiMath.NormalizeAngle((float)(rng.NextDouble() * 360.0 - 180.0));
        if (facing == "away" && s.HasTarget)
            return AiMath.Heading(s.TargetX, s.TargetY, s.X, s.Y);
        if (facing == "player" && s.HasTarget)
            return AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY);
        return s.Rot;
    }

    // Where a toss starts and ends: the spot of the summon line, else Distance along the heading facing picks (as a dash does).
    private void StartToss(AiMove m, in AiSense s)
    {
        tossFromX = s.X;
        tossFromY = s.Y;
        if (s.HasSpot)
        {
            tossToX = s.SpotX;
            tossToY = s.SpotY;
            tossHeading = AiMath.Distance(s.X, s.Y, s.SpotX, s.SpotY) > 0.01f ? AiMath.Heading(s.X, s.Y, s.SpotX, s.SpotY) : s.Rot;
            return;
        }
        tossHeading = DashHeading(m, s);
        float distance = Math.Max(0f, m.Distance);
        tossToX = s.X + MathF.Sin(tossHeading * AiMath.Rad) * distance;
        tossToY = s.Y + MathF.Cos(tossHeading * AiMath.Rad) * distance;
    }

    // The moves that fly toward a point and can sway on the way (waveAngle).
    private static bool SwaysAlong(string mode)
    {
        switch (mode)
        {
            case "orbit":
            case "orbitLeader":
            case "approach":
            case "straight":
            case "wander":
            case "flee":
            case "home":
            case "path":
                return true;
            default:
                return false;
        }
    }
}
