using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Enemy AI editor's help.

// An AI is a set of states: the plane comes near, the unit attacks; it gets hurt, the unit runs; it heals and comes back.
internal sealed class AiStatesFigure : HelpFigure
{
    protected override float Height => 286;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        // The pilot comes in, stays, hurts the unit and leaves.
        var unit = new PointF(190, 130);
        float near = Phase(t, 1.5, 3.2) - Phase(t, 9.0, 10.6);
        var pilot = new PointF(Lerp(30, 118, near), Lerp(214, 160, near));
        float health = 1 - 0.75f * Phase(t, 4.2, 6.2) + 0.75f * Phase(t, 7.4, 9.0);
        int state = t < 3.0 ? 0 : t < 6.0 ? 1 : t < 9.2 ? 2 : t < 10.6 ? 1 : 0;

        // The unit: waiting it turns slowly, attacking it circles the pilot, hurt it runs.
        PointF at = unit;
        float heading = (float)(t * 40);
        if (state == 1)
        {
            at = Around(unit.X, unit.Y, -40 + (t - 3) * 36, 26);
            heading = AngleTo(at, pilot);
        }
        else if (state == 2)
        {
            float run = Phase(t, 6.0, 7.2) - Phase(t, 8.4, 9.2);
            at = Lerp(Around(unit.X, unit.Y, 70, 26), new PointF(330, 62), run);
            heading = AngleTo(pilot, at);
        }
        s.Ring(unit.X, unit.Y, 112, s.Fade(s.P.Muted, 0.7f), 1.5f, dashed: true);
        s.Text(L.T("60 units"), unit.X, unit.Y + 126, s.P.Muted, 13);
        s.Plane(at.X, at.Y, heading, s.Enemy, 21);
        s.Plane(pilot.X, pilot.Y, AngleTo(pilot, at), s.Player, 17);
        s.Fill(at.X - 24, at.Y - 34, 48, 6, s.Tint(s.P.Text, 0.18f));
        s.Fill(at.X - 24, at.Y - 34, 48 * health, 6, health < 0.3f ? s.P.Bad : s.P.Good);
        if (state == 1)
            for (int b = 0; b < 3; b++)
            {
                float fly = (float)((t * 1.6 + b / 3.0) % 1.0);
                PointF shot = Lerp(at, pilot, fly);
                s.Dot(shot.X, shot.Y, 3.5f, s.Mark);
            }

        // The states and the ways out.
        const float x = 500;
        s.Chip(L.T("Wait"), x, 24, 130, 40, state == 0, 17);
        s.Chip(L.T("Attack"), x, 112, 130, 40, state == 1, 17);
        s.Chip(L.T("Run away"), x, 200, 130, 40, state == 2, 17);
        Way(s, new PointF(x + 40, 66), new PointF(x + 40, 110), t is >= 2.6 and < 3.6, L.T("player within 60"), x - 6, 88, right: true);
        Way(s, new PointF(x + 90, 110), new PointF(x + 90, 66), t is >= 10.2 and < 11.2, L.T("no player"), x + 138, 88, right: false);
        Way(s, new PointF(x + 40, 154), new PointF(x + 40, 198), t is >= 5.6 and < 6.6, L.T("health below 30%"), x - 6, 176, right: true);
        Way(s, new PointF(x + 90, 198), new PointF(x + 90, 154), t is >= 8.8 and < 9.8, L.T("4 s passed"), x + 138, 176, right: false);
        s.Text(L.T("One state at a time. Its ways out say when to change."), 360, 272, s.P.AccentText, 15);
    }

    private static void Way(Sketch s, PointF from, PointF to, bool used, string label, float x, float y, bool right)
    {
        Color color = used ? s.Mark : s.P.BorderStrong;
        s.Arrow(from, to, color, used ? 4 : 2);
        float width = s.Measure(label, 13, used);
        s.TextLeft(label, right ? x - width + 36 : x - 20, y, used ? s.P.AccentText : s.P.Muted, 13, used);
    }
}

// The four ways of moving that are used the most.
internal sealed class AiMoveFigure : HelpFigure
{
    protected override float Height => 230;
    protected override double Period => 6;

    protected override void Paint(Sketch s, double t)
    {
        float k = (float)(t / Period);
        for (int i = 0; i < 4; i++)
        {
            float x0 = i * 180;
            if (i > 0) s.Line(x0, 20, x0, 210, s.P.Border, 1.5f);
            var center = new PointF(x0 + 90, 110);
            switch (i)
            {
                case 0: // Orbit the player.
                    s.Ring(center.X, center.Y, 56, s.P.BorderStrong, 1.5f, dashed: true);
                    s.Plane(center.X, center.Y, -90, s.Player, 15);
                    PointF orbit = Around(center.X, center.Y, k * 360, 56);
                    s.Plane(orbit.X, orbit.Y, k * 360 + 90, s.Enemy, 16);
                    s.Text(L.T("Orbit the player"), center.X, 208, s.P.Text, 15, true);
                    break;
                case 1: // Go for the player.
                    var target = new PointF(center.X + 46, center.Y - 46);
                    var from = new PointF(center.X - 52, center.Y + 52);
                    PointF chase = Lerp(from, target, Math.Min(1, k * 1.25f));
                    s.Line(from.X, from.Y, target.X, target.Y, s.P.BorderStrong, 1.5f, dashed: true);
                    s.Plane(target.X, target.Y, -45, s.Player, 15);
                    s.Plane(chase.X, chase.Y, -45, s.Enemy, 16);
                    s.Text(L.T("Go for the player"), center.X, 208, s.P.Text, 15, true);
                    break;
                case 2: // Stay still and turn to the player.
                    PointF pilot = Around(center.X, center.Y, 180 + Math.Sin(k * Math.PI * 2) * 70, 62);
                    float aim = AngleTo(center, pilot);
                    s.Sector(center.X, center.Y, 68, aim - 16, 32, s.Fade(s.Mark, 0.25f));
                    s.Plane(center.X, center.Y, aim, s.Enemy, 18);
                    s.Plane(pilot.X, pilot.Y, aim + 180, s.Player, 15);
                    s.Text(L.T("Stay still (turret)"), center.X, 208, s.P.Text, 15, true);
                    break;
                default: // Run away.
                    var pursuer = new PointF(Lerp(x0 + 30, x0 + 96, k), Lerp(170, 116, k));
                    var runner = new PointF(Lerp(x0 + 76, x0 + 152, k), Lerp(130, 58, k));
                    s.Plane(pursuer.X, pursuer.Y, -42, s.Player, 15);
                    s.Plane(runner.X, runner.Y, -42, s.Enemy, 16);
                    s.Text(L.T("Run away"), center.X, 208, s.P.Text, 15, true);
                    break;
            }
        }
    }
}

// Guns shoot inside their arc and reach: outside, the unit turns first.
internal sealed class AiGunsFigure : HelpFigure
{
    protected override float Height => 260;
    protected override double Period => 7;

    protected override void Paint(Sketch s, double t)
    {
        var unit = new PointF(170, 130);
        double swing = Math.Sin(t / Period * Math.PI * 2);
        PointF pilot = Around(unit.X, unit.Y, swing * 50, 140);
        const float heading = 0, half = 30, reach = 200;
        float angle = AngleTo(unit, pilot);
        bool inside = Math.Abs(angle - heading) <= half;
        s.Sector(unit.X, unit.Y, reach, heading - half, half * 2, s.Fade(s.Mark, inside ? 0.28f : 0.12f));
        s.Ring(unit.X, unit.Y, 30, s.P.BorderStrong, 1.5f);
        s.Plane(unit.X, unit.Y, heading, s.Enemy, 24);
        s.Plane(pilot.X, pilot.Y, angle + 180, s.Player, 17);
        if (inside)
            for (int b = 0; b < 4; b++)
            {
                float fly = (float)((t * 1.4 + b / 4.0) % 1.0);
                PointF shot = Lerp(unit, pilot, fly);
                s.Dot(shot.X, shot.Y, 4, s.Mark);
            }
        s.TextLeft(L.T("Arc: where the gun can shoot"), 440, 80, s.P.Text, 15, true);
        s.TextLeft(L.T("Reach: how far its shot goes"), 440, 110, s.P.Text, 15, true);
        s.Chip(inside ? L.T("Shooting") : L.T("Out of the arc"), 440, 150, 180, 34, inside);
    }
}

// What the simulator is for: try the AI before the game.
internal sealed class AiFlowFigure : HelpFigure
{
    protected override float Height => 150;
    protected override double Period => 8;

    protected override void Paint(Sketch s, double t)
    {
        string[] steps = { L.T("Pick a unit"), L.T("Add states"), L.T("Try in the simulator"), L.T("Save"), L.T("Use it on a map") };
        int lit = (int)(t / 1.6) % steps.Length;
        for (int i = 0; i < steps.Length; i++)
        {
            float x = 16 + i * 142;
            s.Chip(steps[i], x, 50, 120, 50, i == lit, 13);
            if (i < steps.Length - 1) s.Arrow(new PointF(x + 122, 75), new PointF(x + 140, 75), i < lit ? s.Mark : s.P.BorderStrong, 2);
            s.Dot(x + 60, 28, 13, i <= lit ? s.Mark : s.Tint(s.P.Text, 0.14f));
            s.Text((i + 1).ToString(), x + 60, 28, i <= lit ? s.P.AccentInk : s.P.Muted, 14, true);
        }
    }
}
