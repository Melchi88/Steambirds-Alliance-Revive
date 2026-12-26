using System.Globalization;
using SteambirdsAi;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// What the weapon list (GunMountList) says about one mount, in plain words: the short line under its name, the tip of its chip and the
// rows of its open card. The numbers are the ones of units_config.txt and of the game's configBinary (docs\enemy-ai.md, "Guns").
internal static class GunMountDetails
{
    // One row of an open card: a short key, its value and, under the value, a gray line that explains it. A row with no key is a note.
    internal readonly record struct Row(string Key, string Value, string Sub = "");

    private static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string NameOf(AiGunStats gun) => gun.Name.Length > 0 ? gun.Name : "gun" + gun.Index;

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

    // The line under the name of a card: how the mount shoots, at a glance.
    public static string Stats(AiGunStats gun)
    {
        var parts = new List<string>
        {
            L.T(AiGunAim.ModeName(gun.Mode)),
            L.F("{0} shots/s", Num(gun.FireRate)),
            gun.Damage > 0f ? L.F("{0} x {1} damage", Math.Max(1, gun.Multi), Num(gun.Damage)) : L.T("no damage"),
            L.F("reach {0}", Num(AiGunAim.Range(gun.Speed, gun.Duration, gun.Range)))
        };
        return string.Join("  \u00B7  ", parts);
    }

    // The tip of a chip or of a long name: the name, the line above and what its shots carry.
    public static string Tip(AiGunStats? gun, int index)
    {
        if (gun == null) return "#" + index + "  " + L.T("(this unit has no such mount)");
        string effect = GunBulletText.Effect(gun);
        string text = "#" + gun.Index + "  " + NameOf(gun) + "\n" + Stats(gun);
        return effect.Length > 0 ? text + "\n" + L.F("Shots carry: {0}", effect) : text;
    }

    // The rows of the open card of a mount.
    public static List<Row> Rows(AiGunStats? gun)
    {
        var rows = new List<Row>();
        if (gun == null)
        {
            rows.Add(new Row("", L.T("The file names a mount that this unit does not have: it is ignored here.")));
            return rows;
        }

        rows.Add(new Row(L.T("Pattern"), L.T(AiGunAim.ModeName(gun.Mode)), Capital(L.T(AiGunAim.ModeHelp(gun.Mode)))));

        string where = L.F("{0} degrees from the front", Num(gun.Angle));
        rows.Add(new Row(L.T("Aim"), where, gun.Arc >= 359f
            ? L.T("can turn all the way around (firing arc 360)")
            : gun.Arc > 0.5f ? L.F("firing arc {0} degrees", Num(gun.Arc)) : L.T("fixed, with no firing arc")));
        if (gun.SlewRate > 0f) rows.Add(new Row(L.T("Turns at"), Num(gun.SlewRate)));
        rows.Add(new Row(L.T("Position"), L.F("({0}, {1}) on the unit's art", Num(gun.OffsetX), Num(gun.OffsetY))));

        rows.Add(new Row(L.T("Fire rate"), L.F("{0} shots per second", Num(gun.FireRate)),
            gun.Burst >= 1000
                ? gun.Reload > 0f ? L.F("no limit per burst, then {0} s of reload", Num(gun.Reload)) : L.T("no limit per burst, it never stops to reload")
                : L.F("{0} shots per burst, then {1} s of reload", gun.Burst, Num(gun.Reload))));
        rows.Add(new Row(L.T("Per shot"), L.F("{0} bullet(s), {1} damage each", Math.Max(1, gun.Multi), Num(gun.Damage)),
            L.F("speed {0}, lasts {1} s, reach about {2}", Num(gun.Speed), Num(gun.Duration), Num(AiGunAim.Range(gun.Speed, gun.Duration, gun.Range)))));

        float perSecond = Math.Max(0.05f, gun.FireRate) * Math.Max(1, gun.Multi);
        if (gun.Burst > 1 && gun.Burst < 1000 && gun.Reload > 0f)
        {
            float charge = gun.Burst / Math.Max(0.05f, gun.FireRate);
            perSecond *= charge / (charge + gun.Reload);
        }
        rows.Add(new Row(L.T("Output"), L.F("{0} bullets per second, {1} damage per second", Num(perSecond), Num(perSecond * gun.Damage)),
            L.T("while it shoots, if every bullet hits")));

        if (gun.Pattern != null && gun.Multi > 1)
            rows.Add(new Row(L.T("Spread"), L.F("{0} degrees between the bullets of a shot", Num(gun.Pattern.MultiSpread))));
        rows.Add(new Row(L.T("Shot type"), gun.GunType.Length > 0
            ? gun.GunType
            : L.T("not in your units_config.txt yet (rebuild the plugin and export the game files again)")));

        if (gun.Pattern?.SyncTo.Length > 0)
        {
            rows.Add(new Row(L.T("Follows"), gun.Pattern.SyncTo, gun.Pattern.SyncOffset >= 1000f
                ? L.F("{0} s after it reloads: a spare mount that practically never shoots", Num(gun.Pattern.SyncOffset))
                : L.F("its bursts start {0} s after that mount reloads", Num(gun.Pattern.SyncOffset))));
        }

        bool first = true;
        foreach (string line in GunBulletText.Lines(gun))
        {
            rows.Add(new Row(first ? L.T("Bullets") : "", "\u2022 " + line));
            first = false;
        }
        if (gun.Pattern == null)
        {
            rows.Add(new Row(L.T("Note"), L.T("Pattern: ESTIMATED. The game's config was not read (no configBinary next to the launcher or in the game folder), so the spread between the bullets of a shot and the turning of a sprinkler are guesses and can differ from the game.")));
        }
        return rows;
    }
}
