using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Server tab's notes about enemies (enemies.json).

// Guns that follow each other (mountSync): one after another, as in the game's files, or all at once.
internal sealed class EnemyMountsFigure : HelpFigure
{
    protected override float Height => 270;
    protected override double Period => 8;

    protected override void Paint(Sketch s, double t)
    {
        Block(s, 8, L.T("On: one gun after another"), t, staggered: true);
        Block(s, 140, L.T("Off: each on its own clock"), t, staggered: false);
    }

    private static void Block(Sketch s, float y, string title, double t, bool staggered)
    {
        s.TextLeft(title, 20, y + 14, s.P.Text, 16, true);
        const float left = 120, width = 580;
        float cursor = (float)(t % 8 / 8);
        for (int i = 0; i < 3; i++)
        {
            float row = y + 34 + i * 30;
            s.TextLeft(L.F("Gun {0}", i + 1), 30, row + 10, s.P.Muted, 14);
            s.Fill(left, row + 9, width, 2, s.P.BorderStrong);
            // Bursts: staggered, each gun waits for the one before; otherwise together.
            float offset = staggered ? i * 0.12f : 0.02f * (i % 2);
            for (int burst = 0; burst < 2; burst++)
            {
                float from = 0.05f + burst * 0.5f + offset, to = from + 0.1f;
                bool firing = cursor >= from && cursor < to;
                s.Box(left + width * from, row, width * (to - from), 20, firing ? s.Enemy : s.Tint(s.Enemy, 0.35f), s.Enemy, 1, 4);
            }
        }
        s.Line(left + width * cursor, y + 28, left + width * cursor, y + 126, s.Mark, 2);
    }
}

// The element part of a hit, multiplied by what the enemy takes from that element (elementalSusceptibility).
internal sealed class EnemyElementsFigure : HelpFigure
{
    protected override float Height => 250;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        string[] names = { L.T("weakness"), L.T("weak"), L.T("not listed"), L.T("resist"), L.T("resist more"), L.T("armor") };
        float[] factors = { 2f, 1.5f, 0.99f, 0.5f, 0.25f, 0f };
        int at = (int)(t / 2) % 6;
        for (int i = 0; i < names.Length; i++)
        {
            float x = 16 + i * 116;
            s.Chip(names[i], x, 10, 108, 32, i == at, 14);
            s.Text("×" + factors[i].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), x + 54, 58, i == at ? s.P.AccentText : s.P.Muted, 15, i == at);
        }
        const float unit = 3.2f, left = 190;
        s.TextLeft(L.T("A hit:"), 20, 104, s.P.Text, 16, true);
        s.Box(left, 90, 60 * unit, 28, s.Tint(s.P.Text, 0.3f), s.P.Muted, 1, 3);
        s.Box(left + 60 * unit, 90, 40 * unit, 28, s.Tint(s.Enemy, 0.55f), s.Enemy, 1, 3);
        s.Text(L.T("plain 60"), left + 30 * unit, 104, s.P.Text, 14);
        s.Text(L.T("fire 40"), left + 80 * unit, 104, s.P.Text, 14);

        float grow = Phase(t % 2, 0.1, 0.7);
        float element = Lerp(40, 40 * factors[at], grow);
        s.TextLeft(L.T("Damage taken:"), 20, 178, s.P.Text, 16, true);
        s.Box(left, 164, 60 * unit, 28, s.Tint(s.P.Text, 0.3f), s.P.Muted, 1, 3);
        if (element > 0.5f) s.Box(left + 60 * unit, 164, element * unit, 28, s.Tint(s.Enemy, 0.55f), s.Enemy, 1, 3);
        int total = (int)Math.Round(60 + 40 * factors[at]);
        s.Text(total.ToString(System.Globalization.CultureInfo.InvariantCulture), left + (60 + element) * unit + 26, 178, s.P.AccentText, 20, true);
        s.Text(L.T("Off: every enemy takes 100"), 360, 228, s.P.Muted, 15);
    }
}

// Walls stop enemies, which slide along them (wallCollision).
internal sealed class EnemyWallsFigure : HelpFigure
{
    protected override float Height => 250;
    protected override double Period => 7;

    protected override void Paint(Sketch s, double t)
    {
        Panel(s, 10, L.T("On: stopped, slides along"), t, stops: true);
        Panel(s, 365, L.T("Off: flies through"), t, stops: false);
    }

    private static void Panel(Sketch s, float x, string title, double t, bool stops)
    {
        s.Box(x, 8, 345, 234, s.Tint(s.P.Text, 0.03f), s.P.BorderStrong, 1.5f);
        s.Text(title, x + 172, 28, s.P.Text, 16, true);
        float wall = x + 170;
        s.Fill(wall, 70, 18, 110, s.Tint(s.P.Text, 0.45f));
        var player = new PointF(x + 290, 125);
        s.Plane(player.X, player.Y, 180, s.Player, 15);

        var start = new PointF(x + 40, 125);
        PointF at;
        float angle = 0;
        if (stops)
        {
            // Up to the wall, down along it, then around its end.
            PointF hit = new PointF(wall - 20, 125), corner = new PointF(wall - 16, 205), past = new PointF(wall + 40, 205);
            if (t < 2) at = Lerp(start, hit, Phase(t, 0.3, 2));
            else if (t < 3.8) { at = Lerp(hit, corner, Phase(t, 2, 3.8)); angle = 90; }
            else if (t < 4.6) { at = Lerp(corner, past, Phase(t, 3.8, 4.6)); angle = 0; }
            else { at = Lerp(past, new PointF(player.X - 30, 140), Phase(t, 4.6, 6.2)); angle = -30; }
            s.Path(new[] { start, hit, corner, past, new PointF(player.X - 30, 140) }, s.Fade(s.Enemy, 0.5f), 2, dashed: true);
        }
        else
        {
            at = Lerp(start, new PointF(player.X - 30, 125), Phase(t, 0.3, 4.5));
            s.Line(start.X, start.Y, player.X - 30, 125, s.Fade(s.Enemy, 0.5f), 2, dashed: true);
        }
        s.Plane(at.X, at.Y, angle, s.Enemy, 15);
    }
}

// The health every enemy gets: the game's, times this setting, times the dungeon's own multiplier.
internal sealed class EnemyHealthFigure : HelpFigure
{
    protected override float Height => 250;
    protected override double Period => 10;

    protected override void Paint(Sketch s, double t)
    {
        const float left = 260, unit = 3.2f;
        float global = Lerp(1f, 0.7f, Phase(t, 2.0, 2.8));
        float dungeon = Lerp(1f, 1.5f, Phase(t, 5.0, 5.8));
        Row(s, 30, L.T("The game's health"), left, unit, 100, s.Enemy, true);
        Row(s, 90, L.T("× this setting (0.7)"), left, unit, 100 * global, s.Mark, t >= 2);
        Row(s, 150, L.T("× the dungeon's own (1.5)"), left, unit, 100 * global * dungeon, s.P.Good, t >= 5);
        s.Text(L.T("Every enemy of the server: open world, dungeons, tutorial, Nexus, Combat Sim"), 360, 225, s.P.Muted, 14);
    }

    private static void Row(Sketch s, float y, string title, float left, float unit, float health, Color color, bool lit)
    {
        s.TextLeft(title, 20, y + 14, lit ? s.P.Text : s.P.Muted, 16, lit);
        s.Box(left, y, 100 * unit, 28, s.Tint(s.P.Text, 0.04f), s.P.BorderStrong, 1, 4);
        if (lit) s.Box(left, y, health * unit, 28, s.Tint(color, 0.5f), color, 1.5f, 4);
        if (lit) s.Text((int)Math.Round(health) + "%", left + health * unit + 30, y + 14, s.P.Text, 16, true);
    }
}
