using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Server tab's open world notes.

// The three ways of laying out the island (world.json: layout). A small picture of each, not a real world.
internal sealed class WorldLayoutsFigure : HelpFigure
{
    protected override float Height => 300;
    protected override double Period => 12;

    // Ruined City, lowlands, midlands, highlands, Noble Estates, Imperial Palace.
    private static readonly Color[] Tiers =
    {
        Color.FromArgb(148, 160, 176), Color.FromArgb(108, 176, 92), Color.FromArgb(214, 190, 80),
        Color.FromArgb(196, 130, 70), Color.FromArgb(150, 108, 190), Color.FromArgb(196, 76, 76)
    };

    // The sites of the "original" layout (Server\World\WorldZones.cs): tier, x (right), y (up), weight.
    private static readonly (int Tier, float X, float Y, float Weight)[] Zones =
    {
        (0, 0.00f, -0.05f, 0.62f), (1, -0.05f, 0.38f, 0.90f), (1, -0.20f, -0.38f, 0.88f), (1, 0.40f, -0.10f, 1.05f), (1, 0.34f, 0.24f, 0.65f),
        (2, -0.54f, 0.04f, 0.72f), (2, -0.44f, 0.50f, 0.55f), (2, -0.48f, -0.34f, 0.55f), (2, 0.12f, 0.72f, 1.00f), (2, -0.08f, -0.82f, 1.05f),
        (2, 0.74f, -0.28f, 0.80f), (2, 0.76f, 0.08f, 0.60f), (3, -0.80f, 0.55f, 1.00f), (3, -0.80f, -0.58f, 1.00f), (3, 0.88f, -0.70f, 0.85f),
        (4, 0.86f, 0.40f, 0.90f), (5, 0.52f, 0.95f, 0.60f)
    };

    // Random disks: tier, x, y, radius (fractions of the world radius).
    private static readonly (int Tier, float X, float Y, float Radius)[] Disks =
    {
        (0, -0.05f, 0.05f, 0.24f), (1, -0.45f, 0.35f, 0.26f), (1, 0.35f, -0.30f, 0.22f), (2, 0.45f, 0.45f, 0.24f), (2, -0.35f, -0.55f, 0.22f),
        (3, -0.70f, -0.10f, 0.17f), (3, 0.70f, 0.02f, 0.16f), (4, 0.05f, 0.75f, 0.15f), (5, 0.30f, -0.72f, 0.18f), (1, 0.10f, 0.35f, 0.14f)
    };

    protected override void Paint(Sketch s, double t)
    {
        int lit = (int)(t / 4) % 3;
        string[] titles = { L.T("Rings by elevation"), L.T("The game's zones"), L.T("Random islands") };
        string[] notes = { L.T("the tier rises outwards"), L.T("highlands in the corners"), L.T("islands of random disks") };
        for (int i = 0; i < 3; i++)
        {
            float x = 20 + i * 235;
            s.Box(x, 8, 210, 284, i == lit ? s.Tint(s.Mark, 0.12f) : s.Tint(s.P.Text, 0.03f), i == lit ? s.Mark : s.P.BorderStrong, i == lit ? 3 : 1.5f);
            float cx = x + 105, cy = 132;
            if (i == 0) Rings(s, cx, cy, i == lit ? t % 4 : 4);
            else if (i == 1) Original(s, cx, cy);
            else Islands(s, cx, cy);
            s.Text(titles[i], cx, 248, s.P.Text, 16, true);
            s.Text(notes[i], cx, 272, s.P.Muted, 13);
        }
    }

    private static Color Shade(Sketch s, int tier) => s.Tint(Tiers[tier], 0.78f);

    private static void Rings(Sketch s, float cx, float cy, double t)
    {
        const float radius = 92;
        float[] outer = { 0.16f, 0.34f, 0.52f, 0.68f, 0.82f, 1f };
        for (int tier = 5; tier >= 0; tier--)
            if (t >= tier * 0.35) s.Dot(cx, cy, radius * outer[tier], Shade(s, tier));
        s.Arrow(new PointF(cx, cy), new PointF(cx + 66, cy - 66), s.P.Text, 2);
    }

    private static void Original(Sketch s, float cx, float cy)
    {
        const float radius = 92, step = 7;
        for (float y = -radius; y < radius; y += step)
        {
            for (float x = -radius; x < radius; x += step)
            {
                float u = (x + step / 2) / radius, v = -(y + step / 2) / radius;
                float out2 = u * u + v * v;
                if (out2 > 1) continue;
                int tier = 5;
                if (out2 <= 0.82f * 0.82f)
                {
                    float best = float.MaxValue;
                    foreach ((int Tier, float X, float Y, float Weight) zone in Zones)
                    {
                        float dx = u - zone.X * 0.82f, dy = v - zone.Y * 0.82f;
                        float d = (float)Math.Sqrt(dx * dx + dy * dy) / zone.Weight;
                        if (d < best) { best = d; tier = zone.Tier; }
                    }
                }
                s.Fill(cx + x, cy + y, step, step, Shade(s, tier));
            }
        }
    }

    private static void Islands(Sketch s, float cx, float cy)
    {
        const float radius = 92;
        s.Dot(cx, cy, radius, s.Tint(Color.FromArgb(60, 130, 200), 0.35f));
        foreach ((int Tier, float X, float Y, float Radius) disk in Disks)
            s.Dot(cx + disk.X * radius, cy - disk.Y * radius, disk.Radius * radius, Shade(s, disk.Tier));
    }
}

// What a plane meets at the border (world.json: edgeMode, edgeMargin, edgeNexusDistance).
internal sealed class WorldEdgeFigure : HelpFigure
{
    protected override float Height => 270;
    protected override double Period => 9;

    protected override void Paint(Sketch s, double t)
    {
        const float border = 470;
        s.Text(L.T("edge of the world"), border, 16, s.P.Muted, 14);
        s.Line(border, 30, border, 262, s.P.BorderStrong, 2.5f, dashed: true);
        float fly = Phase(t, 0.4, 3.4);

        // Invisible wall: stopped just inside.
        s.TextLeft(L.T("Invisible wall"), 16, 66, s.P.Text, 16, true);
        s.Fill(border - 16, 44, 4, 46, s.P.Warn);
        float x = Math.Min(Lerp(236, 560, fly), border - 34);
        s.Plane(x, 66, 0, s.Player, 15);
        if (x >= border - 35 && t < 6) s.Ring(border - 20, 66, 10 + 14 * Phase(t % 1, 0, 1), s.Fade(s.P.Warn, 1 - (float)(t % 1)), 2);

        // Back to Rebel City: past the border the chat warns, then the plane is sent home.
        s.TextLeft(L.T("Back to Rebel City"), 16, 146, s.P.Text, 16, true);
        float x2 = Lerp(236, 560, fly);
        float gone = Phase(t, 3.4, 4.2);
        if (gone < 1) s.Plane(x2, 146, 0, s.Fade(s.Player, 1 - gone), 15);
        if (x2 > border + 10 && t < 5) s.Box(520, 112, 180, 26, s.Tint(s.P.Warn, 0.25f), s.P.Warn, 1.5f, 10);
        if (x2 > border + 10 && t < 5) s.Text(L.T("chat: turn back!"), 610, 125, s.P.Text, 14);
        s.Box(640, 150, 60, 34, s.Tint(s.Mark, 0.18f), s.Mark, 1.5f, 6);
        s.Text(L.T("City"), 670, 167, s.P.Text, 13, true);
        if (t >= 4.2) s.Plane(Lerp(560, 628, Phase(t, 4.2, 5.2)), 167, 0, s.Player, 12);

        // No limit: it flies on.
        s.TextLeft(L.T("No limit"), 16, 226, s.P.Text, 16, true);
        float x3 = Lerp(236, 690, Phase(t, 0.4, 5.4));
        s.Plane(x3, 226, 0, s.Player, 15);
    }
}

// The island ends after a while, as on the original server (world.json: islandTimer...).
internal sealed class WorldIslandFigure : HelpFigure
{
    protected override float Height => 270;
    protected override double Period => 14;

    protected override void Paint(Sketch s, double t)
    {
        bool restart = t < 7;
        double inside = t % 7;
        s.Chip(L.T("restart"), 440, 10, 120, 32, restart, 16);
        s.Chip(L.T("meowza"), 575, 10, 120, 32, !restart, 16);

        // The island and its clock.
        float run = Phase(inside, 0, 3.2);
        var island = new PointF(150, 140);
        bool renewed = restart && inside >= 5.4;
        s.Dot(island.X, island.Y, 74, s.Tint(renewed ? Color.FromArgb(214, 190, 80) : Color.FromArgb(108, 176, 92), 0.6f));
        s.Dot(island.X - 40, island.Y + 45, renewed ? 20 : 34, s.Tint(renewed ? Color.FromArgb(214, 190, 80) : Color.FromArgb(108, 176, 92), 0.6f));
        s.Dot(island.X + (renewed ? -30 : 48), island.Y - (renewed ? 52 : 40), 28, s.Tint(renewed ? Color.FromArgb(214, 190, 80) : Color.FromArgb(108, 176, 92), 0.6f));
        s.Ring(island.X, island.Y, 46, s.P.BorderStrong, 6);
        if (!renewed)
        {
            s.Sector(island.X, island.Y, 46, -90, 360 * run, s.Fade(s.Mark, 0.45f));
        }
        s.Text(L.T("island timer"), 150, 240, s.P.Muted, 14);
        if (renewed) s.Text(L.T("a new island"), 150, 262, s.P.Good, 15, true);

        // The warning, then the planes leave.
        if (inside >= 3.2)
        {
            s.Box(250, 62, 220, 34, s.Tint(s.P.Warn, 0.25f), s.P.Warn, 1.5f, 10);
            s.Text(L.T("chat: the island ends soon"), 360, 79, s.P.Text, 14);
        }
        var destination = new PointF(560, 140);
        s.Box(destination.X - 30, destination.Y - 40, 150, 80, s.Tint(s.Mark, restart ? 0.14f : 0.05f), s.Mark, 2);
        s.Text(restart ? L.T("Rebel City") : L.T("Command Center"), destination.X + 45, destination.Y - 16, s.P.Text, 15, true);
        float leave = Phase(inside, 4.4, 5.6);
        for (int i = 0; i < 3; i++)
        {
            var home = new PointF(island.X - 25 + i * 25, island.Y - 10 + (i % 2) * 24);
            var there = new PointF(destination.X + 5 + i * 35, destination.Y + 18);
            PointF at = Lerp(home, there, leave);
            s.Plane(at.X, at.Y, leave > 0 ? AngleTo(home, there) : -90, s.Player, 11);
        }
    }
}

// Event bosses: a roll every so often, and the boss that comes leaves if nobody kills it (world.json: eventBoss...).
internal sealed class WorldEventFigure : HelpFigure
{
    protected override float Height => 270;
    protected override double Period => 14;

    protected override void Paint(Sketch s, double t)
    {
        s.TextLeft(L.T("A roll every few seconds"), 20, 22, s.P.Text, 16, true);
        s.Line(20, 54, 700, 54, s.P.BorderStrong, 1.5f);
        for (int i = 0; i < 6; i++)
        {
            float x = 60 + i * 110;
            double when = 0.6 + i * 0.7;
            if (t < when) { s.Dot(x, 54, 6, s.P.BorderStrong); continue; }
            bool wins = i == 3;
            if (wins) { s.Dot(x, 54, 11, s.Mark); s.Text(L.T("yes!"), x, 80, s.P.AccentText, 15, true); break; }
            s.Dot(x, 54, 7, s.P.Muted);
            s.Text(L.T("no"), x, 78, s.P.Muted, 13);
        }

        // The map: a player, and the boss that appears with its arrow.
        s.Box(20, 98, 680, 160, s.Tint(s.P.Text, 0.04f), s.P.BorderStrong, 1.5f, 14);
        var player = new PointF(170, 180);
        s.Plane(player.X, player.Y, 0, s.Player, 16);
        double appears = 0.6 + 3 * 0.7;
        if (t < appears) return;
        float born = Phase(t, appears, appears + 0.8);
        float left = Phase(t, 10, 12.5);
        var boss = new PointF(530, 172);
        if (left < 1)
        {
            s.Dot(boss.X, boss.Y, 38 * born, s.Fade(s.Tint(s.Enemy, 0.25f), 1 - left));
            s.Plane(boss.X + left * 80, boss.Y - left * 60, 180, s.Fade(s.Enemy, born * (1 - left)), 30);
            s.Arrow(new PointF(player.X + 26, player.Y - 2), new PointF(player.X + 80, player.Y - 6), s.Fade(s.Mark, born * (1 - left)), 4);
            s.Text(L.T("arrow to it"), player.X + 70, player.Y - 28, s.Fade(s.P.AccentText, born * (1 - left)), 14);
        }
        s.Text(L.T("event boss"), boss.X, 232, s.Fade(s.P.Text, born * (1 - left)), 15, true);
        if (t >= 10) s.Text(L.T("Nobody killed it: it leaves"), 360, 132, s.Fade(s.P.Muted, Phase(t, 10, 10.6)), 16);
    }
}

// The distances of world.json > enemies around a pilot's plane, one at a time, with what an enemy does at each. The colors are
// the ones of the circles on the world map (MapStroke). The numbers are the defaults.
internal sealed class WorldRadiiFigure : HelpFigure
{
    protected override float Height => 330;
    protected override double Period => 17.5;

    private static readonly Color Spawn = Color.FromArgb(90, 170, 255);
    private static readonly Color View = Color.FromArgb(70, 220, 120);
    private static readonly Color Wake = Color.FromArgb(255, 150, 40);
    private static readonly Color Freeze = Color.FromArgb(80, 200, 215);

    protected override void Paint(Sketch s, double t)
    {
        int step = (int)(t / 3.5) % 5;
        float inside = Phase(t - step * 3.5, 0, 1.2);

        // The order of the steps: what happens as a pilot comes closer, and then as it flies away.
        (string Name, int Units, float Radius, Color Color, string Note)[] steps =
        {
            (L.T("Spawn"), 150, 104, Spawn, L.T("A spawn site closer than this creates its group of enemies, asleep.")),
            (L.T("View"), 90, 76, View, L.T("Your game only hears about the enemies closer than this: now you see them.")),
            (L.T("Wake"), 75, 54, Wake, L.T("A sleeping enemy wakes up when you come this close, or when you hit it.")),
            (L.T("Freeze"), 20, 24, Freeze, L.T("With nobody this close to its group, an awake enemy stops after a moment.")),
            (L.T("Despawn"), 260, 134, s.P.Muted, L.T("Farther than this from every pilot, the group is taken away."))
        };

        var plane = new PointF(240, 144);
        foreach (int i in new[] { 4, 0, 1, 2, 3 })
        {
            (_, _, float radius, Color color, _) = steps[i];
            if (i == step) s.Dot(plane.X, plane.Y, radius, s.Fade(color, 0.14f));
            s.Ring(plane.X, plane.Y, radius, color, i == step ? 3.5f : 1.5f, i != step);
        }
        s.Plane(plane.X, plane.Y, 0, s.Player, 13);

        // The enemy at this step: just inside the ring (or, for Freeze and Despawn, just outside it).
        float distance = step switch
        {
            0 => Lerp(128, 92, inside),
            1 => Lerp(90, 70, inside),
            2 => Lerp(66, 44, inside),
            3 => Lerp(34, 50, inside),
            _ => Lerp(118, 158, inside)
        };
        const double angle = -32;
        PointF enemy = Around(plane.X, plane.Y, angle, distance);
        float facing = AngleTo(enemy, plane);
        switch (step)
        {
            case 0:
                s.Plane(enemy.X, enemy.Y, facing, s.Fade(s.P.Muted, inside), 11);
                s.Text("z z", enemy.X + 14, enemy.Y - 16, s.Fade(s.P.Text, inside), 15, true);
                break;
            case 1:
                s.Plane(enemy.X, enemy.Y, facing, s.Enemy, 11);
                s.Ring(enemy.X, enemy.Y, 15 + (float)Math.Sin(t * 5) * 2, View, 2);
                break;
            case 2:
                s.Plane(enemy.X, enemy.Y, facing, s.Enemy, 11);
                s.Text("!", enemy.X + 16, enemy.Y - 14, s.Enemy, 20, true);
                for (int n = 0; n < 2; n++)
                {
                    float way = (float)((t * 0.9 + n * 0.5) % 1);
                    PointF shot = Lerp(enemy, plane, way * 0.8f);
                    s.Dot(shot.X, shot.Y, 3.5f, s.Fade(s.Enemy, inside));
                }
                break;
            case 3:
                s.Plane(enemy.X, enemy.Y, facing, s.Tint(Freeze, 0.85f), 11);
                s.Ring(enemy.X, enemy.Y, 16, Freeze, 2, true);
                break;
            default:
                s.Plane(enemy.X, enemy.Y, facing, s.Fade(s.Enemy, 1 - inside), 11);
                break;
        }

        for (int i = 0; i < steps.Length; i++)
        {
            (string name, int units, _, Color color, _) = steps[i];
            float y = 36 + i * 46;
            s.Box(470, y, 230, 36, i == step ? s.Tint(color, 0.22f) : s.Tint(s.P.Text, 0.04f), i == step ? color : s.P.BorderStrong, i == step ? 3 : 1.5f);
            s.Dot(492, y + 18, 7, color);
            s.TextLeft(name, 508, y + 18, s.P.Text, 16, i == step);
            s.TextLeft(units.ToString(), 658, y + 18, s.P.Text, 16, true);
        }
        s.TextInside(L.T("Distances in units (a map tile is 12)"), 585, 276, 8, 712, s.P.Muted, 13);
        s.Text(steps[step].Note, 360, 310, s.P.Text, 16);
    }
}
