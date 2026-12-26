using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The diagrams of the Server tab's notes about losing a plane and about loot.

// What a destroyed plane does with permadeath on and off (Server\Progression\PilotProgression.Death.cs).
internal sealed class DeathRulesFigure : HelpFigure
{
    protected override float Height => 270;
    protected override double Period => 9;

    protected override void Paint(Sketch s, double t)
    {
        s.Line(360, 12, 360, 258, s.P.BorderStrong, 1.5f, dashed: true);
        Side(s, 0, t, permadeath: true);
        Side(s, 360, t, permadeath: false);
    }

    private static void Side(Sketch s, float x, double t, bool permadeath)
    {
        s.Text(permadeath ? L.T("Permadeath on") : L.T("Permadeath off"), x + 180, 22, s.P.Text, 20, true);
        var start = new PointF(x + 50, 80);
        var hit = new PointF(x + 180, 80);
        var shooter = new PointF(x + 320, 80);
        s.Plane(shooter.X, shooter.Y, 180, s.Enemy, 18);
        float fly = Phase(t, 0.4, 2.4);
        if (t < 2.6)
        {
            PointF at = Lerp(start, hit, fly);
            s.Plane(at.X, at.Y, 0, s.Player, 18);
        }
        if (t >= 1.9 && t < 2.6) s.Dot(Lerp(shooter.X - 20, hit.X + 8, Phase(t, 1.9, 2.5)), hit.Y, 4, s.Enemy);
        if (t >= 2.5 && t < 3.4)
        {
            float boom = Phase(t, 2.5, 3.4);
            s.Ring(hit.X, hit.Y, 8 + 28 * boom, s.Fade(s.Enemy, 1 - boom), 4);
            s.Dot(hit.X, hit.Y, 10 * (1 - boom), s.Fade(s.Enemy, 1 - boom));
        }

        // The hangar, and where the plane ends up.
        float shown = Phase(t, 3.2, 4.2);
        s.Box(x + 110, 124, 140, 52, s.Tint(s.P.Text, 0.06f), s.P.BorderStrong, 1.5f);
        s.Text(L.T("Hangar"), x + 180, 188, s.P.Muted, 15);
        if (t < 3.2) return;
        if (permadeath)
        {
            s.Plane(x + 180, 150, -90, s.Fade(s.P.Muted, 0.35f), 18);
            s.Line(x + 160, 134, x + 200, 166, s.Fade(s.P.Bad, shown), 5);
            s.Line(x + 200, 134, x + 160, 166, s.Fade(s.P.Bad, shown), 5);
            s.Text(L.T("Gone for good, items too"), x + 180, 218, s.Fade(s.P.Bad, shown), 17, true);
            s.Text(L.T("Pilot XP already earned stays"), x + 180, 245, s.Fade(s.P.Muted, shown), 15);
        }
        else
        {
            PointF back = Lerp(hit, new PointF(x + 180, 150), shown);
            s.Plane(back.X, back.Y, -90, s.Player, 18);
            s.Text(L.T("Back in the hangar"), x + 180, 218, s.Fade(s.P.Good, shown), 17, true);
            float wear = Phase(t, 4.4, 5.4);
            for (int i = 0; i < 3; i++)
            {
                float y = 130 + i * 15;
                s.Box(x + 262, y, 46, 11, wear > 0.5f ? s.Tint(s.P.Warn, 0.35f) : s.Tint(s.Mark, 0.35f), s.Fade(s.P.Muted, 0.6f), 1, 3);
            }
            s.Text(L.T("Items wear, upgrades drop"), x + 180, 245, s.Fade(s.P.Muted, wear), 15);
        }
    }
}

// How a plane's XP reaches the pilot: most while flying, the rest on retirement (or, on a fall, the part set by the host).
internal sealed class DeathXpFigure : HelpFigure
{
    protected override float Height => 270;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        const float left = 250, width = 420, share = 0.9f;
        float filled = Phase(t, 0.3, 3.6);
        Row(s, 36, L.T("While you fly"), s.Player, left, width, share * filled, 0, t >= 3.6 ? L.T("the rest waits") : "");
        float retired = Phase(t, 4.0, 5.0);
        Row(s, 116, L.T("Retire the plane"), s.P.Good, left, width, share, (1 - share) * retired, retired >= 1 ? L.T("all of it paid") : "");

        // Shot down: the host's number decides how much of the rest is paid.
        float[] values = { 0f, 0.5f, 1f };
        float value = values[t < 6 ? 0 : (int)((t - 6) / 2) % 3];
        Row(s, 196, L.T("Shot down"), s.Player, left, width, share, (1 - share) * value, "");
        if (value < 1)
        {
            float x = left + width * (share + (1 - share) * value);
            float end = left + width;
            s.Line(x + 2, 200, end - 2, 226, s.P.Bad, 2.5f);
            s.Line(end - 2, 200, x + 2, 226, s.P.Bad, 2.5f);
        }
        s.Text(L.F("This setting: {0}", value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)), left + width / 2, 250, s.P.AccentText, 17, true);
    }

    private static void Row(Sketch s, float y, string title, Color color, float left, float width, float first, float second, string note)
    {
        s.TextLeft(title, 20, y + 15, s.P.Text, 17, true);
        s.Box(left, y, width, 30, s.Tint(s.P.Text, 0.05f), s.P.BorderStrong, 1.5f, 4);
        if (first > 0) s.Fill(left + 2, y + 2, Math.Max(0, width * first - 2), 26, s.Tint(color, 0.7f));
        if (second > 0) s.Fill(left + width * 0.9f, y + 2, Math.Max(0, width * second - 2), 26, s.P.Good);
        s.Line(left + width * 0.9f, y, left + width * 0.9f, y + 30, s.P.BorderStrong, 1.5f, dashed: true);
        s.Text("90%", left + width * 0.45f, y + 15, s.P.Text, 15, true);
        s.Text("10%", left + width * 0.95f, y + 43, s.P.Muted, 13);
        if (note.Length > 0) s.Text(note, left + width / 2, y + 45, s.P.Muted, 15);
    }
}

// What happens to the items of a plane that is lost for good (InventoryHandler.PlaneDestroyed).
internal sealed class DeathItemsFigure : HelpFigure
{
    protected override float Height => 290;
    protected override double Period => 15;

    protected override void Paint(Sketch s, double t)
    {
        int round = (int)(t / 5) % 3;
        double inside = t % 5;
        string[] rules = { L.T("The original game"), L.T("Salvage 2 items"), L.T("Keep cargo") };
        for (int i = 0; i < rules.Length; i++) s.Chip(rules[i], 40 + i * 215, 10, 205, 34, i == round, 16);

        s.Plane(90, 150, 0, s.P.Muted, 26);
        if (inside < 1.2)
        {
            float boom = Phase(inside, 0.3, 1.2);
            s.Ring(90, 150, 12 + 36 * boom, s.Fade(s.Enemy, 1 - boom), 4);
        }
        s.TextLeft(L.T("Equipped"), 150, 92, s.P.Muted, 15);
        s.TextLeft(L.T("Cargo"), 150, 188, s.P.Muted, 15);
        s.Box(560, 80, 140, 170, s.Tint(s.P.Text, 0.05f), s.P.BorderStrong, 1.5f);
        s.Text(L.T("Storage"), 630, 98, s.P.Text, 16, true);

        float move = Phase(inside, 1.4, 2.8);
        int saved = 0, kept = 0;
        for (int i = 0; i < 4; i++)
        {
            bool salvaged = round == 1 && (i == 1 || i == 3);
            var from = new PointF(150 + i * 52, 108);
            if (salvaged) Item(s, Lerp(from, new PointF(575 + saved++ * 54, 118), move), s.Mark, worn: move >= 1, 1);
            else Item(s, from, s.Mark, false, 1 - move);
        }
        for (int i = 0; i < 3; i++)
        {
            var from = new PointF(150 + i * 52, 204);
            if (round == 2) Item(s, Lerp(from, new PointF(575 + kept++ * 42, 190), move), s.Player, false, 1);
            else Item(s, from, s.Player, false, 1 - move);
        }
        string result = round == 0 ? L.T("Everything goes with the plane") : round == 1 ? L.T("Two items reach storage, worn") : L.T("The cargo survives");
        s.Text(result, 300, 265, s.Fade(round == 0 ? s.P.Bad : s.P.Good, Phase(inside, 2.6, 3.2)), 18, true);
    }

    private static void Item(Sketch s, PointF at, Color color, bool worn, float alpha)
    {
        if (alpha <= 0.02f) return;
        s.Box(at.X, at.Y, 38, 38, s.Fade(s.Tint(color, 0.4f), alpha), s.Fade(color, alpha), 2, 6);
        if (worn) s.Line(at.X + 6, at.Y + 30, at.X + 30, at.Y + 8, s.P.Warn, 3);
    }
}

// The loot of a kill: drawn once per roll, into bags that stay a while (Server\Items\LootDrops.cs).
internal sealed class LootDropFigure : HelpFigure
{
    protected override float Height => 260;
    protected override double Period => 12;

    protected override void Paint(Sketch s, double t)
    {
        int rolls = t < 6 ? 1 : 2;
        double inside = t % 6;
        s.Chip(L.T("lootRolls 1"), 200, 10, 150, 32, rolls == 1, 16);
        s.Chip(L.T("lootRolls 2"), 370, 10, 150, 32, rolls == 2, 16);

        var enemy = new PointF(120, 130);
        if (inside < 1.0) s.Plane(enemy.X, enemy.Y, 180, s.Enemy, 22);
        else if (inside < 1.8)
        {
            float boom = Phase(inside, 1.0, 1.8);
            s.Ring(enemy.X, enemy.Y, 10 + 30 * boom, s.Fade(s.Enemy, 1 - boom), 4);
        }
        float reach = Phase(inside, 0.4, 1.0);
        if (inside < 1.0) s.Dot(Lerp(30, enemy.X - 20, reach), enemy.Y, 4, s.Player);

        // One die and one bag per roll.
        for (int i = 0; i < rolls; i++)
        {
            float y = rolls == 1 ? 130 : 92 + i * 80;
            float die = Phase(inside, 1.4 + i * 0.3, 2.2 + i * 0.3);
            if (die > 0)
            {
                s.Box(230, y - 18, 36, 36, s.Tint(s.P.Text, 0.08f), s.Fade(s.P.Text, die), 2, 7);
                if (die >= 1) { s.Dot(240, y - 8, 3, s.P.Text); s.Dot(248, y, 3, s.P.Text); s.Dot(256, y + 8, 3, s.P.Text); }
                s.Arrow(new PointF(276, y), new PointF(330, y), s.Fade(s.P.Muted, die), 2);
            }
            float bag = Phase(inside, 2.4 + i * 0.3, 2.8 + i * 0.3);
            if (bag > 0 && inside < 4.8)
            {
                var at = new PointF(370, y);
                s.Dot(at.X, at.Y + 4, 17, s.Fade(s.Tint(s.Mark, 0.7f), bag));
                s.Box(at.X - 8, at.Y - 18, 16, 10, s.Fade(s.Tint(s.Mark, 0.7f), bag), s.Fade(s.Mark, bag), 1, 3);
                float left = 1 - Phase(inside, 2.8, 4.8);
                s.Sector(at.X, at.Y + 4, 27, -90, 360 * left, s.Fade(s.Mark, 0.18f * bag));
                s.Ring(at.X, at.Y + 4, 27, s.Fade(s.Mark, bag), 2);
            }
        }
        s.Text(L.T("a bag stays 30 s"), 372, 232, s.P.Muted, 15);

        float pick = Phase(inside, 3.6, 4.8);
        PointF pilot = Lerp(new PointF(660, 130), new PointF(410, 130), pick);
        s.Plane(pilot.X, pilot.Y, 180, s.Player, 20);
        if (inside >= 4.8) s.Text(rolls == 1 ? L.T("One draw, one reward") : L.T("Two draws, about twice the loot"), 570, 200, s.P.Good, 16, true);
    }
}
