using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the map editor's help. Positions are on the sheet of HelpFigure (720 units wide).

// A dungeon in one picture: the plane comes in, clears the room, the gate opens and the exit appears.
internal sealed class MapPiecesFigure : HelpFigure
{
    protected override float Height => 282;
    protected override double Period => 13;

    protected override void Paint(Sketch s, double t)
    {
        const float top = 46, bottom = 214, left = 24, middle = 380, right = 696;
        // Floor, then walls around it and the gate in the middle wall.
        s.Fill(left, top, right - left, bottom - top, s.Tint(s.P.Text, 0.07f));
        for (float x = left + 42; x < right; x += 42) s.Line(x, top, x, bottom, s.Tint(s.P.Text, 0.12f), 1);
        for (float y = top + 42; y < bottom; y += 42) s.Line(left, y, right, y, s.Tint(s.P.Text, 0.12f), 1);
        Color wall = s.P.BorderStrong;
        s.Fill(left - 8, top - 8, right - left + 16, 8, wall);
        s.Fill(left - 8, bottom, right - left + 16, 8, wall);
        s.Fill(left - 8, top, 8, bottom - top, wall);
        s.Fill(right, top, 8, bottom - top, wall);
        s.Fill(middle - 7, top, 14, 48, wall);
        s.Fill(middle - 7, bottom - 48, 14, 48, wall);

        // The gate: shielded boxes that fade away once the room is cleared.
        float open = Phase(t, 5.6, 6.4);
        for (int i = 0; i < 3; i++)
        {
            float y = top + 48 + i * 24.5f;
            s.Box(middle - 11, y, 22, 22, s.Fade(s.Tint(Color.HotPink, 0.55f), 1 - open), s.Fade(Color.HotPink, 1 - open), 2, 4);
        }

        // The entrance, and the exit that comes after the boss.
        s.Ring(78, 130, 22, s.Player, 2.5f, dashed: true);
        float exit = Phase(t, 9.8, 10.6);
        if (exit > 0)
        {
            float pulse = (float)Math.Sin(t * 6) * 3;
            s.Ring(656, 130, (20 + pulse) * exit, s.P.Good, 3.5f);
            s.Dot(656, 130, 8 * exit, s.P.Good);
        }

        // The plane: to the first room, through the gate to the boss, then to the exit.
        var from = new PointF(78, 130);
        var shooting = new PointF(150, 130);
        var before = new PointF(440, 130);
        var exitAt = new PointF(656, 130);
        PointF plane = t < 6.4 ? Lerp(from, shooting, Phase(t, 0.6, 1.8))
            : t < 10.8 ? Lerp(shooting, before, Phase(t, 6.6, 7.8))
            : Lerp(before, exitAt, Phase(t, 10.8, 12.2));

        // Enemies, shot one by one.
        var enemies = new[] { new PointF(232, 92), new PointF(290, 136), new PointF(232, 180) };
        var dies = new[] { 2.6, 3.6, 4.6 };
        for (int i = 0; i < enemies.Length; i++)
        {
            float gone = Phase(t, dies[i], dies[i] + 0.35);
            if (gone < 1) s.Plane(enemies[i].X, enemies[i].Y, AngleTo(enemies[i], plane), s.Enemy, 17);
            if (gone > 0 && gone < 1) s.Ring(enemies[i].X, enemies[i].Y, 8 + gone * 26, s.Fade(s.Mark, 1 - gone), 4);
            Shots(s, t, plane, enemies[i], dies[i] - 0.9, 3);
        }

        // The boss, bigger and with more to take.
        var boss = new PointF(562, 130);
        float fallen = Phase(t, 9.4, 9.8);
        if (fallen < 1) s.Plane(boss.X, boss.Y, AngleTo(boss, plane), s.Enemy, 34);
        if (fallen > 0 && fallen < 1) s.Ring(boss.X, boss.Y, 14 + fallen * 50, s.Fade(s.Mark, 1 - fallen), 6);
        if (fallen < 1)
        {
            s.Fill(boss.X - 36, boss.Y - 56, 72, 7, s.Tint(s.P.Text, 0.18f));
            s.Fill(boss.X - 36, boss.Y - 56, 72 * (1 - Phase(t, 8.0, 9.4)), 7, s.P.Good);
        }
        Shots(s, t, plane, boss, 7.8, 7);

        float heading = 0;
        if (t > 1.8 && t < 4.8) heading = AngleTo(plane, enemies[t < 2.7 ? 0 : t < 3.7 ? 1 : 2]);
        if (t < 12.3) s.Plane(plane.X, plane.Y, heading, s.Player, 18);

        s.Text(L.T("Entrance"), 78, 232, s.P.Text, 16, true);
        s.Text(L.T("A room with its enemies"), 232, 232, s.P.Text, 16, true);
        s.Text(L.T("Gate"), middle, 24, s.P.Text, 16, true);
        s.Text(L.T("Boss room"), 540, 232, s.P.Text, 16, true);
        s.Text(L.T("Exit"), 656, 232, s.P.Text, 16, true);
        string now = t < 1.8 ? L.T("The plane appears at the entrance.")
            : t < 5.6 ? L.T("Entering the room wakes its enemies.")
            : t < 7.8 ? L.T("Room cleared: the gate opens.")
            : t < 9.6 ? L.T("The boss fight.")
            : L.T("Last boss room cleared: the exit appears.");
        s.Text(now, 360, 264, s.P.AccentText, 15);
    }

    // The bullets of the plane on their way to a target, one every 0.22 seconds.
    private static void Shots(Sketch s, double t, PointF plane, PointF target, double start, int count)
    {
        for (int b = 0; b < count; b++)
        {
            float fly = Phase(t, start + b * 0.22, start + 0.6 + b * 0.22);
            if (fly <= 0 || fly >= 1) continue;
            PointF at = Lerp(plane, target, fly);
            s.Dot(at.X, at.Y, 3.5f, s.Mark);
        }
    }
}

// Painting floor and walls: left paints, right erases, and the walls of the edges come by themselves.
internal sealed class MapPaintFigure : HelpFigure
{
    protected override float Height => 230;
    protected override double Period => 9;

    private const int Columns = 8, Rows = 4;
    private const float Cell = 40, Left = 200, Top = 24;

    // Floor tiles in the order the drag paints them.
    private static readonly (int X, int Y)[] Stroke =
    {
        (1, 1), (2, 1), (3, 1), (4, 1), (5, 1), (6, 1), (6, 2), (5, 2), (4, 2), (3, 2), (2, 2), (1, 2)
    };

    protected override void Paint(Sketch s, double t)
    {
        float painted = Phase(t, 0.6, 4.6) * Stroke.Length;
        bool erasing = t > 5.4 && t < 7.6;
        float erased = Phase(t, 5.6, 7.2) * 3;
        var floor = new HashSet<(int, int)>();
        for (int i = 0; i < Stroke.Length && i < painted; i++) floor.Add(Stroke[i]);
        for (int i = 0; i < 3 && i < erased; i++) floor.Remove((6 - i, 2));

        for (int x = 0; x < Columns; x++)
            for (int y = 0; y < Rows; y++)
            {
                float px = Left + x * Cell, py = Top + y * Cell;
                s.Fill(px + 1, py + 1, Cell - 2, Cell - 2, floor.Contains((x, y)) ? s.Tint(s.Mark, 0.4f) : s.Tint(s.P.Text, 0.06f));
            }
        // A wall on each edge of a tile of floor that has no floor beside it.
        foreach ((int x, int y) in floor)
        {
            float px = Left + x * Cell, py = Top + y * Cell;
            if (!floor.Contains((x, y - 1))) s.Line(px, py, px + Cell, py, s.P.Text, 4);
            if (!floor.Contains((x, y + 1))) s.Line(px, py + Cell, px + Cell, py + Cell, s.P.Text, 4);
            if (!floor.Contains((x - 1, y))) s.Line(px, py, px, py + Cell, s.P.Text, 4);
            if (!floor.Contains((x + 1, y))) s.Line(px + Cell, py, px + Cell, py + Cell, s.P.Text, 4);
        }

        PointF at = Center(Stroke[0]);
        if (t < 0.6) at = Lerp(new PointF(150, 170), at, Phase(t, 0, 0.6));
        else if (t < 4.6)
        {
            int i = Math.Min(Stroke.Length - 1, (int)painted);
            at = Lerp(Center(Stroke[i]), Center(Stroke[Math.Min(Stroke.Length - 1, i + 1)]), painted - (int)painted);
        }
        else if (t < 5.6) at = Lerp(Center(Stroke[^1]), Center((6, 2)), Phase(t, 4.8, 5.4));
        else at = Lerp(Center((6, 2)), Center((4, 2)), Phase(t, 5.6, 7.2));
        s.Pointer(at.X, at.Y);

        bool left = t > 0.6 && t < 4.6;
        s.Mouse(56, 62, left, erasing);
        s.Text(left ? L.T("Left: paints") : erasing ? L.T("Right: erases") : L.T("Mouse"), 69, 122, s.P.Text, 16, true);
        s.Text(L.T("The walls of the edges appear by themselves."), 360, 208, s.P.AccentText, 15);
    }

    private static PointF Center((int X, int Y) cell) => new PointF(Left + cell.X * Cell + Cell / 2, Top + cell.Y * Cell + Cell / 2);
}

// The two ways a gate closes: boxes the players shoot down, and shielded boxes that wait for a condition.
internal sealed class MapGatesFigure : HelpFigure
{
    protected override double Period => 8;

    protected override void Paint(Sketch s, double t)
    {
        Half(s, 0, t, L.T("Destructible barricade"), L.T("The players shoot it down."), shielded: false);
        Half(s, 360, t, L.T("Shielded gate"), L.T("It waits for Opens when."), shielded: true);
        s.Line(360, 20, 360, 240, s.P.Border, 1.5f);
    }

    private static void Half(Sketch s, float x0, double t, string title, string note, bool shielded)
    {
        s.Text(title, x0 + 180, 24, s.P.Text, 17, true);
        Color wall = s.P.BorderStrong;
        s.Fill(x0 + 222, 46, 16, 46, wall);
        s.Fill(x0 + 222, 164, 16, 46, wall);

        float gone = shielded ? Phase(t, 5.2, 6.0) : Phase(t, 4.4, 5.0);
        float health = 1 - Phase(t, 1.0, 4.4);
        for (int i = 0; i < 3; i++)
        {
            float y = 93 + i * 23.5f;
            Color fill = shielded ? s.Tint(Color.HotPink, 0.55f) : s.Tint(s.Enemy, 0.5f);
            s.Box(x0 + 219, y, 22, 22, s.Fade(fill, 1 - gone), s.Fade(shielded ? Color.HotPink : s.Enemy, 1 - gone), 2, 4);
        }
        if (!shielded && gone < 1)
        {
            s.Fill(x0 + 248, 93, 6, 70, s.Tint(s.P.Text, 0.15f));
            s.Fill(x0 + 248, 93 + 70 * (1 - health), 6, 70 * health, s.P.Good);
        }
        if (!shielded && gone > 0 && gone < 1) s.Ring(x0 + 230, 128, 10 + gone * 50, s.Fade(s.Mark, 1 - gone), 5);

        // The plane and its shots. Against the shield they stop with a spark.
        float push = Phase(t, 6.2, 7.6);
        var plane = new PointF(x0 + 90 + push * 220, 128);
        if (push < 1) s.Plane(plane.X, plane.Y, 0, s.Player, 18);
        if (t > 1.0 && t < 4.4)
        {
            for (int b = 0; b < 3; b++)
            {
                float fly = (float)((t * 2.2 + b / 3.0) % 1.0);
                float bx = Lerp(x0 + 112, x0 + 216, fly);
                s.Dot(bx, 128, 3.5f, s.Mark);
                if (shielded && fly > 0.88f) s.Ring(x0 + 216, 128, (fly - 0.88f) * 90, s.Mark, 2);
            }
        }
        if (shielded)
        {
            bool met = t > 4.4;
            s.Chip(met ? L.T("Room cleared ✓") : L.T("Room cleared?"), x0 + 40, 170, 150, 28, met, 14);
        }
        s.Text(note, x0 + 180, 236, s.P.AccentText, 15);
    }
}

// Scripts and hints are sentences: when something happens, then something is done.
internal sealed class MapRuleFigure : HelpFigure
{
    protected override float Height => 190;
    protected override double Period => 9;

    protected override void Paint(Sketch s, double t)
    {
        s.Text(L.T("When..."), 190, 22, s.P.Muted, 15, true);
        s.Text(L.T("Then..."), 530, 22, s.P.Muted, 15, true);
        Row(s, 62, t, 0.8, L.T("a room is cleared"), L.T("a gate opens"), L.T("Script tab"));
        Row(s, 110, t, 3.6, L.T("a line is crossed"), L.T("enemies appear"), L.T("Script tab"));
        Row(s, 158, t, 6.4, L.T("the pilot reaches a spot"), L.T("a hint is written"), L.T("Hints tab"));
    }

    private static void Row(Sketch s, float y, double t, double start, string when, string then, string where)
    {
        bool left = t >= start && t < start + 2.4;
        bool right = t >= start + 0.9 && t < start + 2.4;
        s.Chip(when, 80, y - 18, 220, 36, left);
        float travel = Phase(t, start + 0.2, start + 0.9);
        s.Arrow(new PointF(310, y), new PointF(410, y), s.P.BorderStrong, 2.5f);
        if (travel > 0 && travel < 1) s.Dot(Lerp(310, 410, travel), y, 6, s.Mark);
        s.Chip(then, 420, y - 18, 220, 36, right);
        s.TextLeft(where, 648, y, s.P.Muted, 13);
    }
}
