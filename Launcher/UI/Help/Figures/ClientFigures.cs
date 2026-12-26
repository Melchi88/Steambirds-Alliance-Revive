using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Client tab's help.

// How the servers get into the list, and what PLAY does with the chosen row.
internal sealed class ClientFindFigure : HelpFigure
{
    protected override float Height => 300;
    protected override double Period => 14;

    protected override void Paint(Sketch s, double t)
    {
        var me = new PointF(205, 140);
        s.Box(30, 92, 175, 96, s.Tint(s.Mark, 0.18f), s.Mark, 2);
        s.Text(L.T("Your launcher"), 117, 118, s.P.Text, 18, true);
        s.Plane(117, 158, -90, s.Player, 16);

        // The search reaches the local network and the VPNs.
        bool searching = t >= 0.4 && t < 3.6;
        s.Chip(L.T("Search again"), 42, 40, 150, 32, searching, 15);
        if (searching)
        {
            s.Clip(0, 0, 720, 300);
            for (int i = 0; i < 3; i++)
            {
                float wave = (float)((t * 0.9 + i / 3.0) % 1);
                s.Ring(me.X, me.Y, 20 + wave * 200, s.Fade(s.Mark, 0.6f * (1 - wave)), 2.5f);
            }
            s.Unclip();
        }

        // The typed address reaches a server the search cannot find.
        const string address = "26.10.20.30";
        int typed = (int)Math.Round(Phase(t, 4.2, 5.8) * address.Length);
        bool typing = t >= 4 && t < 9;
        s.Box(30, 212, 175, 34, s.P.Input, typing ? s.Mark : s.P.BorderStrong, typing ? 2.5f : 1.5f, 6);
        s.Text(typed > 0 && t >= 4 ? address.Substring(0, typed) : L.T("Connect by IP"), 117, 229,
            typed > 0 && t >= 4 ? s.P.Text : s.P.Muted, 16, typed > 0 && t >= 4);

        bool[] found = { t >= 3.2, true, t >= 7.4 };
        int chosen = t >= 9 ? 0 : -1;
        string[] names = { L.T("Same network or VPN"), L.T("Community server"), L.T("Over the internet") };
        string[] notes = { L.T("found by the search"), L.T("always listed"), L.T("needs Connect by IP") };
        for (int i = 0; i < 3; i++)
        {
            float y = 50 + i * 90;
            bool pick = chosen == i;
            s.Box(410, y - 30, 280, 60, pick ? s.Tint(s.Mark, 0.28f) : s.Tint(s.P.Text, 0.05f), pick ? s.Mark : s.P.BorderStrong, pick ? 3f : 1.5f);
            s.TextLeft(names[i], 424, y - 10, s.P.Text, 17, true);
            s.TextLeft(notes[i], 424, y + 13, s.P.Muted, 14);
            s.Dot(668, y, 9, found[i] ? s.P.Good : s.P.Muted);
        }

        // Replies.
        if (t >= 2.2 && t < 3.2)
        {
            PointF back = Lerp(new PointF(406, 50), me, Phase(t, 2.2, 3.2));
            s.Dot(back.X, back.Y, 7, s.P.Good);
        }
        if (t >= 6 && t < 7.4)
        {
            s.Line(207, 229, 406, 230, s.Fade(s.Mark, 0.7f), 2.5f, dashed: true);
            float go = Phase(t, 6, 7.4);
            PointF at = Lerp(new PointF(207, 229), new PointF(406, 230), go);
            s.Dot(at.X, at.Y, 7, s.Mark);
        }

        if (t >= 9)
        {
            float go = Phase(t, 10.2, 12.4);
            s.Arrow(new PointF(209, 122), new PointF(404, 50), s.Fade(s.Mark, 0.9f), 3f);
            PointF at = Lerp(new PointF(209, 122), new PointF(404, 50), go);
            if (t >= 10.2) s.Plane(at.X, at.Y, AngleTo(new PointF(209, 122), new PointF(404, 50)), s.Player, 15);
            s.Chip(L.T("PLAY"), 62, 254, 110, 34, true, 18);
        }
        else
        {
            s.Chip(L.T("PLAY"), 62, 254, 110, 34, false, 18);
        }
    }
}
