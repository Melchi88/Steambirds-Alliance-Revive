using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Formation editor's help.

// One leader, pieces with places of their own: bolted on beside it, or following its path.
internal sealed class FormationPlacesFigure : HelpFigure
{
    protected override float Height => 260;
    protected override double Period => 10;

    // Where the leader is at "u" (0..1) of its figure of eight.
    private static PointF Path(double u)
    {
        double a = u * Math.PI * 2;
        return new PointF(360 + (float)Math.Sin(a) * 230, 118 + (float)Math.Sin(a * 2) * 62);
    }

    protected override void Paint(Sketch s, double t)
    {
        double u = t / Period;
        PointF leader = Path(u);
        float heading = AngleTo(leader, Path(u + 0.004));
        var trail = new List<PointF>();
        for (int i = 0; i <= 34; i++) trail.Add(Path(u - i * 0.006));
        s.Path(trail, s.Fade(s.P.Muted, 0.6f), 1.5f, dashed: true);

        // A chain: each piece where the leader was a moment before.
        for (int i = 3; i >= 1; i--)
        {
            PointF at = Path(u - i * 0.062);
            s.Plane(at.X, at.Y, AngleTo(at, Path(u - i * 0.062 + 0.004)), s.Tint(s.Enemy, 0.75f), 13);
        }
        // Two slots: bolted to the leader, they turn with it.
        foreach (float side in new[] { -90f, 90f })
        {
            PointF slot = Around(leader.X, leader.Y, heading + side, 40);
            s.Line(leader.X, leader.Y, slot.X, slot.Y, s.P.BorderStrong, 1.5f);
            s.Plane(slot.X, slot.Y, heading, s.Mark, 13);
        }
        s.Plane(leader.X, leader.Y, heading, s.Enemy, 24);

        Legend(s, 70, s.Enemy, L.T("Leader"));
        Legend(s, 270, s.Mark, L.T("Slot: bolted on beside it"));
        Legend(s, 520, s.Tint(s.Enemy, 0.75f), L.T("Chain: follows its path"));
    }

    private static void Legend(Sketch s, float x, Color color, string text)
    {
        s.Plane(x, 236, 0, color, 12);
        s.TextLeft(text, x + 18, 236, s.P.Text, 14, true);
    }
}

// A link: the leader is shielded while its guards live.
internal sealed class FormationLinkFigure : HelpFigure
{
    protected override float Height => 230;
    protected override double Period => 10;

    protected override void Paint(Sketch s, double t)
    {
        var leader = new PointF(430, 112);
        var guards = new[] { new PointF(330, 60), new PointF(330, 164) };
        var dies = new[] { 3.4, 5.6 };
        bool shielded = t < dies[1];
        var pilot = new PointF(100, 112);
        s.Plane(pilot.X, pilot.Y, 0, s.Player, 19);

        for (int i = 0; i < guards.Length; i++)
        {
            float gone = Phase(t, dies[i], dies[i] + 0.4);
            if (gone >= 1) continue;
            if (gone <= 0) s.Line(guards[i].X, guards[i].Y, leader.X, leader.Y, s.Fade(Color.HotPink, 0.8f), 2, dashed: true);
            if (gone <= 0) s.Plane(guards[i].X, guards[i].Y, 180, s.Mark, 17);
            else s.Ring(guards[i].X, guards[i].Y, 8 + gone * 30, s.Fade(s.Mark, 1 - gone), 4);
        }

        s.Plane(leader.X, leader.Y, 180, s.Enemy, 30);
        if (shielded)
        {
            float pulse = (float)Math.Sin(t * 5) * 2;
            s.Dot(leader.X, leader.Y, 46 + pulse, s.Fade(Color.HotPink, 0.18f));
            s.Ring(leader.X, leader.Y, 46 + pulse, Color.HotPink, 2.5f);
        }

        // The pilot shoots a guard, then the other, and only then the leader takes damage.
        PointF aim = t < dies[0] ? guards[0] : t < dies[1] ? guards[1] : leader;
        for (int b = 0; b < 3; b++)
        {
            float fly = (float)((t * 1.5 + b / 3.0) % 1.0);
            PointF end = shielded && aim == leader ? Lerp(pilot, leader, 0.86f) : aim;
            PointF shot = Lerp(pilot, end, fly);
            s.Dot(shot.X, shot.Y, 3.5f, s.Player);
        }
        float health = 1 - 0.7f * Phase(t, dies[1] + 0.4, 9.2);
        s.Fill(leader.X - 40, 40, 80, 8, s.Tint(s.P.Text, 0.18f));
        s.Fill(leader.X - 40, 40, 80 * health, 8, s.P.Good);

        s.TextLeft(L.T("Link: Shield these pieces"), 510, 70, s.P.Text, 15, true);
        s.TextLeft(L.T("Who: the leader"), 510, 100, s.P.Muted, 14);
        s.TextLeft(L.T("While this role lives: guard"), 510, 124, s.P.Muted, 14);
        s.Chip(shielded ? L.T("Shielded") : L.T("Shield down"), 510, 148, 160, 32, !shielded, 14);
        s.Text(L.T("The guards die first, then the leader can be hurt."), 360, 214, s.P.AccentText, 15);
    }
}
