using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Room editor's help.

// The generator draws rooms and joins their doors into a way from the start to the boss.
internal sealed class RoomChainFigure : HelpFigure
{
    protected override float Height => 270;
    protected override double Period => 11;

    protected override void Paint(Sketch s, double t)
    {
        // Left, top, width, height, kind and the order they are joined in.
        var rooms = new (float X, float Y, float W, float H, string Kind, Color Color)[]
        {
            (24, 130, 104, 80, L.T("start"), s.P.Good),
            (152, 130, 120, 80, L.T("common"), s.P.BorderStrong),
            (152, 30, 120, 76, L.T("loot"), s.Mark),
            (296, 130, 120, 80, L.T("common"), s.P.BorderStrong),
            (440, 130, 100, 80, L.T("miniboss"), s.Enemy),
            (564, 110, 132, 120, L.T("boss"), s.P.Bad)
        };
        // Which earlier room each one hangs on.
        int[] parent = { -1, 0, 1, 1, 3, 4 };
        int shown = 1 + (int)Math.Min(rooms.Length - 1, t / 1.1);

        for (int i = 0; i < shown; i++)
        {
            (float x, float y, float w, float h, string kind, Color color) = rooms[i];
            float fresh = Phase(t, i * 1.1, i * 1.1 + 0.6);
            if (i == 0) fresh = 1;
            s.Box(x, y, w, h, s.Fade(s.Tint(color, 0.22f), fresh), s.Fade(color, fresh), 3, 4);
            s.Text(kind, x + w / 2, y + h / 2, s.Fade(s.P.Text, fresh), 15, true);
            if (parent[i] < 0) continue;
            (float px, float py, float pw, float ph, _, _) = rooms[parent[i]];
            // The door joins the two walls that face each other.
            bool above = y + h <= py;
            var from = above ? new PointF(x + w / 2, py) : new PointF(px + pw, py + ph / 2);
            var to = above ? new PointF(x + w / 2, y + h) : new PointF(x, from.Y);
            s.Line(from.X, from.Y, to.X, to.Y, s.Fade(s.P.Text, fresh), 9);
            s.Dot(from.X, from.Y, 5, s.Fade(s.Mark, fresh));
            s.Dot(to.X, to.Y, 5, s.Fade(s.Mark, fresh));
        }

        // Then a plane flies the way.
        if (t > 7)
        {
            var way = new[] { new PointF(60, 170), new PointF(212, 170), new PointF(212, 68), new PointF(212, 170), new PointF(356, 170), new PointF(490, 170), new PointF(630, 170) };
            float along = Phase(t, 7.0, 10.6) * (way.Length - 1);
            int leg = Math.Min(way.Length - 2, (int)along);
            PointF at = Lerp(way[leg], way[leg + 1], along - leg);
            s.Plane(at.X, at.Y - 20, AngleTo(way[leg], way[leg + 1]), s.Player, 14);
        }
        s.Text(L.T("Each room is a file. The doors (dots) say where rooms may be joined."), 360, 252, s.P.AccentText, 15);
    }
}

// Two rooms join only door to door: a door with no partner is closed off.
internal sealed class RoomDoorsFigure : HelpFigure
{
    protected override float Height => 210;
    protected override double Period => 8;

    protected override void Paint(Sketch s, double t)
    {
        float join = Phase(t, 1.5, 3.2) - Phase(t, 6.4, 7.6);
        float gap = Lerp(110, 0, join);
        Room(s, 180 - gap / 2, L.T("Room A"), doorRight: true);
        Room(s, 376 + gap / 2, L.T("Room B"), doorRight: false);
        if (join > 0.98f)
        {
            float pulse = (float)Math.Sin(t * 6) * 3;
            s.Ring(360, 95, 22 + pulse, s.P.Good, 3);
            var plane = new PointF(Lerp(270, 450, Phase(t, 3.6, 6.0)), 95);
            s.Plane(plane.X, plane.Y, 0, s.Player, 15);
        }
        s.Text(join > 0.98f ? L.T("Doors that meet open the way.") : L.T("A door with no partner is a wall."), 360, 190, s.P.AccentText, 15);
    }

    private static void Room(Sketch s, float x, string name, bool doorRight)
    {
        s.Box(x, 30, 164, 130, s.Tint(s.P.Text, 0.08f), s.P.BorderStrong, 6, 2);
        float doorX = doorRight ? x + 164 : x;
        s.Fill(doorX - 5, 75, 10, 40, s.Mark);
        s.Text(name, x + 82, 55, s.P.Text, 16, true);
    }
}
