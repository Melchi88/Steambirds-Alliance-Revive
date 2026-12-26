using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Units page's help.

// Which AI a unit runs: the first of these that names one. A dungeon and the open world ask in a different order
// (Server\Enemies.Brains.cs EffectiveAi, Server\World\WorldServer.Spawning.cs WorldAiOf).
internal sealed class UnitAiLadderFigure : HelpFigure
{
    protected override float Height => 292;
    protected override double Period => 15;

    protected override void Paint(Sketch s, double t)
    {
        int round = (int)(t / 3) % 5;
        double inside = t % 3;
        Ladder(s, 8, L.T("In a dungeon"), new[]
        {
            L.T("A formation named on the map"),
            L.T("The AI named on the map"),
            L.T("The Default AI of this page")
        }, Math.Min(round, 2), inside);
        Ladder(s, 368, L.T("In the open world"), new[]
        {
            L.T("A form picked for the biome"),
            L.T("An AI picked for the biome"),
            L.T("The formation of the unit"),
            L.T("An AI made for the unit"),
            L.T("The Default AI of this page")
        }, round, inside);
        s.Text(L.T("Asked from top to bottom: the first one that names an AI wins."), 360, 278, s.P.AccentText, 15);
    }

    // One list of places asked in turn; the pass stops at "stop", as if the ones above named nothing.
    private static void Ladder(Sketch s, float x, string title, string[] steps, int stop, double inside)
    {
        const float width = 344;
        s.Text(title, x + width / 2, 18, s.P.Text, 16, true);
        int at = Math.Min(stop, (int)(inside / 0.35));
        bool found = inside >= (stop + 1) * 0.35;
        for (int i = 0; i < steps.Length; i++)
        {
            float y = 36 + i * 46;
            bool chosen = found && i == stop;
            bool passed = i < at || (found && i < stop);
            s.Box(x, y, width, 36, chosen ? s.Tint(s.Mark, 0.35f) : s.Tint(s.P.Text, 0.06f),
                chosen || (!found && i == at) ? s.Mark : s.P.BorderStrong, chosen ? 3 : 1.5f);
            s.TextLeft((i + 1) + ".  " + steps[i], x + 12, y + 18, passed ? s.P.Muted : s.P.Text, 14, chosen);
            if (passed) s.TextLeft(L.T("empty"), x + width - 52, y + 18, s.P.Muted, 12);
            else if (chosen) s.TextLeft(L.T("used"), x + width - 52, y + 18, s.P.Good, 14, true);
        }
    }
}

// Crowd resistance: the more pilots near, the less of each hit a boss takes (the game's ladder).
internal sealed class UnitCrowdFigure : HelpFigure
{
    protected override float Height => 260;
    protected override double Period => 12;

    // The damage taken, in percent, with this many pilots near (the ladder of the original bosses).
    private static int Taken(int pilots) => pilots >= 36 ? 10 : pilots >= 17 ? 20 : pilots >= 13 ? 40 : pilots >= 9 ? 60
        : pilots >= 5 ? 80 : pilots >= 3 ? 90 : 100;

    protected override void Paint(Sketch s, double t)
    {
        int pilots = 1 + (int)(Phase(t, 0.8, 9.5) * 39);
        var boss = new PointF(150, 122);
        s.Ring(boss.X, boss.Y, 104, s.P.BorderStrong, 1.5f, dashed: true);
        s.Plane(boss.X, boss.Y, (float)(t * 25), s.Enemy, 32);
        for (int i = 0; i < pilots; i++)
        {
            // Spread them evenly in the radius, always at the same places.
            double angle = i * 137.5;
            float radius = 42 + (i % 6) * 11;
            PointF at = Around(boss.X, boss.Y, angle + t * 12, radius);
            s.Plane(at.X, at.Y, AngleTo(at, boss), s.Player, 9);
        }
        s.Text(L.T("Pilots count within 30 units"), boss.X, 244, s.P.Muted, 13);

        // The chart: damage taken by number of pilots.
        const float left = 330, bottom = 200, height = 150, width = 360;
        s.Line(left, bottom, left + width, bottom, s.P.BorderStrong, 1.5f);
        s.Line(left, bottom - height, left, bottom, s.P.BorderStrong, 1.5f);
        for (int n = 1; n <= 40; n++)
        {
            float bar = height * Taken(n) / 100f;
            s.Fill(left + 3 + (n - 1) * 8.9f, bottom - bar, 6.5f, bar, n == pilots ? s.Mark : s.Tint(s.P.Text, n < pilots ? 0.34f : 0.14f));
        }
        s.Text("1", left + 6, bottom + 14, s.P.Muted, 13);
        s.Text("40", left + width - 8, bottom + 14, s.P.Muted, 13);
        s.Text(L.T("pilots near"), left + width / 2, bottom + 14, s.P.Muted, 13);
        s.Text(L.F("{0} pilot(s): each hit does {1}%", pilots, Taken(pilots)), left + width / 2, 28, s.P.AccentText, 17, true);
    }
}
