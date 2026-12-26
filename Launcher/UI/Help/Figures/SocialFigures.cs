using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Server tab's notes about squads, trading and sale stalls (social.json).

// Who is in one squad (squadGrouping).
internal sealed class SquadGroupFigure : HelpFigure
{
    protected override float Height => 300;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        bool room = t >= 8;
        s.Chip(L.T("original"), 230, 8, 130, 32, !room, 16);
        s.Chip(L.T("room"), 372, 8, 130, 32, room, 16);
        s.Box(20, 48, 680, 244, s.Tint(s.P.Text, 0.03f), s.P.BorderStrong, 1.5f, 14);

        float come = Phase(t, 3, 5);
        var a = new PointF(100, 190);
        var b = new PointF(170, 150);
        var c = new PointF(245, 185);
        PointF d = Lerp(new PointF(470, 230), new PointF(320, 205), come);
        var flock = new PointF(600, 100);
        bool joined = come > 0.75f;
        Color squad = s.Mark, alone = s.P.Muted;

        foreach (PointF p in new[] { a, b, c }) s.Ring(p.X, p.Y, 42, s.Fade(squad, 0.45f), 1.5f, dashed: true);
        if (!room)
        {
            s.Line(a.X, a.Y, b.X, b.Y, squad, 2.5f);
            s.Line(b.X, b.Y, c.X, c.Y, squad, 2.5f);
            if (joined) s.Line(c.X, c.Y, d.X, d.Y, squad, 2.5f);
            s.Line(b.X, b.Y, flock.X - 16, flock.Y, s.Fade(squad, 0.6f), 1.5f, dashed: true);
        }
        s.Plane(a.X, a.Y, -20, squad, 15);
        s.Plane(b.X, b.Y, -20, squad, 15);
        s.Plane(c.X, c.Y, -20, squad, 15);
        s.Plane(d.X, d.Y, come < 1 ? 200 : -20, joined || room ? squad : alone, 15);
        s.Plane(flock.X, flock.Y, 90, squad, 15);
        Flag(s, b.X + 6, b.Y - 34);
        Flag(s, flock.X + 14, flock.Y - 30);

        s.Text("A", a.X, a.Y + 28, s.P.Text, 14, true);
        s.Text("B", b.X - 22, b.Y - 14, s.P.Text, 14, true);
        s.Text("C", c.X, c.Y + 28, s.P.Text, 14, true);
        s.Text("D", d.X, d.Y + 28, s.P.Text, 14, true);
        if (!room)
        {
            s.Text(L.T("A near B, B near C: one squad"), 180, 268, s.P.Text, 14);
            s.TextInside(L.T("same flock: one squad anywhere"), 580, 140, 30, 692, s.P.Text, 14);
            if (joined) s.Text(L.T("D came close: joins"), 400, 268, s.P.Good, 14, true);
        }
        else s.Text(L.T("Everyone in the same world or dungeon run"), 360, 268, s.P.AccentText, 16, true);
    }

    private static void Flag(Sketch s, float x, float y)
    {
        s.Line(x, y, x, y + 18, s.P.Text, 2);
        s.Fill(x + 1, y, 13, 9, s.P.Good);
    }
}

// Power levels: weaker pilots lifted, stronger ones lowered, around the tier of the place (Server\Social\Squads.Power.cs).
internal sealed class SquadPowerFigure : HelpFigure
{
    protected override float Height => 290;
    protected override double Period => 14;

    protected override void Paint(Sketch s, double t)
    {
        bool cap = t < 9;
        bool nerf = t < 9;
        s.Chip(L.T("limit the lift"), 190, 8, 160, 32, cap, 15);
        s.Chip(L.T("lower the stronger"), 362, 8, 180, 32, nerf, 15);
        float change = t < 9 ? Phase(t, 2.5, 4.0) : Phase(t, 9.5, 11);

        const float bottom = 232, scale = 1.7f, weak = 30, strong = 90, place = 60;
        float lifted = cap ? place : strong;
        float lowered = nerf ? place : strong;
        Bar(s, 210, bottom, scale, weak, Lerp(weak, lifted, change), s.Player);
        Bar(s, 450, bottom, scale, strong, Lerp(strong, lowered, change), s.Enemy);
        float line = bottom - place * scale;
        s.Line(120, line, 620, line, s.Mark, 2.5f, dashed: true);
        s.TextLeft(L.T("tier of the place"), 560, line - 14, s.P.AccentText, 14, true);
        s.Text(L.T("weak pilot"), 240, bottom + 18, s.P.Text, 15, true);
        s.Text(L.T("strong pilot"), 480, bottom + 18, s.P.Text, 15, true);
        if (change >= 1)
        {
            s.Text(L.T("hits harder"), 240, bottom + 42, s.P.Good, 15, true);
            s.Text(nerf ? L.T("hits softer") : L.T("unchanged"), 480, bottom + 42, nerf ? s.P.Warn : s.P.Muted, 15, true);
        }
        s.Plane(110, bottom - 40, -90, s.Player, 18);
        s.Plane(630, bottom - 40, -90, s.Enemy, 18);
    }

    private static void Bar(Sketch s, float x, float bottom, float scale, float own, float now, Color color)
    {
        if (now >= own)
        {
            s.Box(x, bottom - own * scale, 60, own * scale, s.Tint(color, 0.6f), color, 1.5f, 3);
            if (now > own) s.Box(x, bottom - now * scale, 60, (now - own) * scale, s.Tint(s.P.Good, 0.45f), s.P.Good, 1.5f, 3);
        }
        else
        {
            s.Box(x, bottom - now * scale, 60, now * scale, s.Tint(color, 0.6f), color, 1.5f, 3);
            s.Box(x, bottom - own * scale, 60, (own - now) * scale, s.Tint(s.P.Warn, 0.12f), s.Fade(s.P.Warn, 0.8f), 1.5f, 3);
        }
    }
}

// Trade tokens: each trade request in the open world costs one, and they come back with time.
internal sealed class TradeTokensFigure : HelpFigure
{
    protected override float Height => 220;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        double[] asks = { 1.0, 3.0, 5.0 };
        int tokens = 2;
        if (t >= asks[0]) tokens = 1;
        if (t >= asks[1]) tokens = 0;
        if (t >= 8) tokens = 1;
        s.TextLeft(L.T("Trade tokens:"), 30, 44, s.P.Text, 17, true);
        for (int i = 0; i < 2; i++)
        {
            float x = 190 + i * 50;
            if (i < tokens) { s.Dot(x, 44, 19, s.Mark); s.Ring(x, 44, 12, s.P.Surface, 2); }
            else s.Ring(x, 44, 19, s.P.BorderStrong, 2, dashed: true);
        }
        if (t >= asks[0] && t < 8)
        {
            float refill = Phase(t, asks[1], 8);
            s.Sector(330, 44, 18, -90, 360 * refill, s.Fade(s.Mark, 0.5f));
            s.Ring(330, 44, 18, s.P.Muted, 2);
            s.TextLeft(L.T("one comes back every 60 s"), 356, 44, s.P.Muted, 14);
        }

        s.Plane(90, 140, 0, s.Player, 20);
        s.Plane(630, 140, 180, s.Player, 20);
        for (int i = 0; i < asks.Length; i++)
        {
            if (t < asks[i] || t > asks[i] + 1.6) continue;
            bool refused = i == 2;
            float go = Phase(t, asks[i], asks[i] + 0.8);
            float x = Lerp(120, refused ? 260 : 600, go);
            s.Box(x - 34, 124, 68, 32, s.Tint(refused ? s.P.Bad : s.P.Good, 0.2f), refused ? s.P.Bad : s.P.Good, 2, 8);
            s.Text(L.T("Trade?"), x, 140, s.P.Text, 14, true);
            if (go >= 1) s.Text(refused ? L.T("No tokens left: wait") : L.T("Request sent"), 360, 192, refused ? s.P.Bad : s.P.Good, 16, true);
        }
    }
}

// A sale stall: pilots inside its radius trade with the vendor at once; two stalls keep twice the radius apart.
internal sealed class StallRadiusFigure : HelpFigure
{
    protected override float Height => 290;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        var stall = new PointF(200, 150);
        const float radius = 80;
        Stall(s, stall, radius, s.Mark);
        s.Line(stall.X, stall.Y, stall.X + radius, stall.Y, s.Mark, 2);
        s.Text(L.T("radius"), stall.X + radius / 2 + 8, stall.Y + 16, s.P.AccentText, 14);

        float come = Phase(t, 0.6, 3);
        PointF pilot = Lerp(new PointF(20, 260), new PointF(170, 195), come);
        bool inside = come >= 0.95f;
        s.Plane(pilot.X, pilot.Y, AngleTo(new PointF(20, 260), new PointF(170, 195)), s.Player, 16);
        if (inside && t < 7)
        {
            s.Box(64, 20, 180, 52, s.P.Input, s.P.Text, 1.5f, 10);
            s.Text(L.T("Trade window"), 154, 46, s.P.Text, 16, true);
        }

        // A second vendor must be far enough.
        if (t >= 6)
        {
            bool tooClose = t < 9;
            var other = tooClose ? new PointF(300, 150) : new PointF(560, 150);
            Stall(s, other, radius, tooClose ? s.P.Bad : s.P.Good);
            s.Text(tooClose ? L.T("Too close: refused") : L.T("At least 2× radius away"), other.X + (tooClose ? 90 : 0), 260,
                tooClose ? s.P.Bad : s.P.Good, 16, true);
        }
    }

    private static void Stall(Sketch s, PointF at, float radius, Color color)
    {
        s.Ring(at.X, at.Y, radius, s.Fade(color, 0.7f), 2, dashed: true);
        s.Box(at.X - 20, at.Y - 8, 40, 26, s.Tint(color, 0.25f), color, 2, 4);
        s.Fill(at.X - 24, at.Y - 20, 48, 10, color);
        for (int i = 0; i < 4; i++) s.Fill(at.X - 24 + i * 12, at.Y - 20, 6, 10, s.Tint(color, 0.4f));
    }
}
