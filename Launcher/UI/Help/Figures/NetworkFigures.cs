using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Server tab's notes about who reaches the server, and about its chat.

// "Players of other PCs can join": the ways in.
internal sealed class NetJoinFigure : HelpFigure
{
    protected override float Height => 300;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        bool on = t < 7;
        s.Chip(on ? L.T("Other PCs can join: on") : L.T("Other PCs can join: off"), 200, 8, 320, 34, on, 17);

        var server = new PointF(150, 170);
        s.Box(70, 120, 160, 100, s.Tint(s.Mark, 0.18f), s.Mark, 2);
        s.Text(L.T("This PC"), 150, 146, s.P.Text, 18, true);
        s.Text(L.T("server + your game"), 150, 172, s.P.Muted, 14);
        s.Plane(150, 198, -90, s.Player, 14);

        string[] ways = { L.T("Same network (LAN)"), L.T("VPN: Radmin, Hamachi"), L.T("Internet (router ports)") };
        for (int i = 0; i < ways.Length; i++)
        {
            float y = 82 + i * 76;
            var box = new PointF(452, y);
            s.Box(box.X, box.Y - 26, 260, 52, s.Tint(s.P.Text, 0.05f), s.P.BorderStrong, 1.5f);
            s.TextLeft(ways[i], box.X + 46, box.Y, s.P.Text, 15);
            s.Plane(box.X + 24, box.Y, 180, on ? s.Player : s.P.Muted, 14);
            var from = new PointF(232, server.Y + (i - 1) * 24);
            var to = new PointF(box.X - 2, box.Y);
            s.Line(from.X, from.Y, to.X, to.Y, on ? s.Fade(s.Mark, 0.8f) : s.Fade(s.P.Bad, 0.6f), 2.5f, dashed: !on);
            if (on)
            {
                float run = (float)((t * 0.55 + i * 0.33) % 1);
                PointF dot = Lerp(to, from, run);
                s.Dot(dot.X, dot.Y, 6, s.Player);
            }
            else
            {
                PointF mid = Lerp(from, to, 0.5f);
                s.Dot(mid.X, mid.Y, 13, s.P.Surface);
                s.Line(mid.X - 7, mid.Y - 7, mid.X + 7, mid.Y + 7, s.P.Bad, 3.5f);
                s.Line(mid.X + 7, mid.Y - 7, mid.X - 7, mid.Y + 7, s.P.Bad, 3.5f);
            }
        }
        if (!on) s.Text(L.T("Only the game of this PC"), 150, 245, s.P.Bad, 16, true);
    }
}

// Several Nexus: each one is its own room, on its own UDP port (network.json: nexusCount, extraNexusPort).
internal sealed class NetNexusFigure : HelpFigure
{
    protected override float Height => 290;
    protected override double Period => 10;

    protected override void Paint(Sketch s, double t)
    {
        int[] ports = { 1111, 1121, 1122 };
        int[] crowd = { 6, 3, 2 };
        for (int i = 0; i < 3; i++)
        {
            float x = 20 + i * 235;
            s.Box(x, 58, 210, 160, s.Tint(s.P.Text, 0.05f), s.P.BorderStrong, 1.5f);
            s.Text(L.F("Nexus {0}", i + 1), x + 105, 80, s.P.Text, 18, true);
            s.Text(L.F("UDP {0}", ports[i]), x + 105, 232, s.P.Muted, 15);
            for (int n = 0; n < crowd[i]; n++)
            {
                double angle = n * 137.5 + t * 30;
                PointF at = Around(x + 105, 153, angle, 18 + (n % 3) * 17);
                s.Plane(at.X, at.Y, (float)angle + 90, s.Player, 9);
            }
        }
        // One player moves to another Nexus with the game's menu.
        float go = Phase(t, 2.5, 5.5);
        PointF from = new PointF(125, 118), to = new PointF(595, 118);
        float arc = (float)Math.Sin(go * Math.PI) * 74;
        PointF me = Lerp(from, to, go);
        if (t >= 2) s.Plane(me.X, me.Y - arc, go < 0.5f ? -20 : 20, s.Mark, 15);
        s.Text(L.T("Options menu: Teleport to other Nexus"), 360, 18, s.Fade(s.P.AccentText, Phase(t, 1.5, 2.2)), 16, true);
        s.Text(L.T("Each Nexus only shows its own players"), 360, 268, s.P.Muted, 16);
    }
}

// How far a chat line travels in the open world (world.json: chatDistance).
internal sealed class ChatReachFigure : HelpFigure
{
    protected override float Height => 290;
    protected override double Period => 10;

    protected override void Paint(Sketch s, double t)
    {
        bool everyone = t < 5;
        double inside = t % 5;
        s.Chip(L.T("0 = the whole world"), 110, 8, 240, 32, everyone, 16);
        s.Chip(L.T("A distance: only near"), 370, 8, 240, 32, !everyone, 16);
        s.Box(60, 52, 600, 228, s.Tint(s.P.Text, 0.04f), s.P.BorderStrong, 1.5f, 16);

        var me = new PointF(200, 190);
        PointF[] others = { new PointF(320, 140), new PointF(150, 240), new PointF(330, 225), new PointF(420, 110), new PointF(520, 210), new PointF(610, 90), new PointF(120, 90), new PointF(600, 255) };
        float limit = everyone ? 560 : 150;
        float radius = limit * Phase(inside, 0.8, 2.8);
        s.Clip(61, 53, 598, 226);
        if (radius > 1) s.Ring(me.X, me.Y, radius, s.Fade(s.Mark, 0.8f), 2.5f, dashed: true);
        s.Unclip();
        foreach (PointF other in others)
        {
            float distance = (float)Math.Sqrt(Math.Pow(other.X - me.X, 2) + Math.Pow(other.Y - me.Y, 2));
            bool reads = radius >= distance;
            s.Plane(other.X, other.Y, AngleTo(other, me), reads ? s.Mark : s.P.Muted, 13);
        }
        s.Plane(me.X, me.Y, -90, s.Player, 18);
        if (inside >= 0.5)
        {
            s.Box(me.X + 14, me.Y - 50, 80, 30, s.P.Input, s.P.Text, 1.5f, 12);
            s.Text(L.T("hi!"), me.X + 54, me.Y - 35, s.P.Text, 16, true);
        }
    }
}
