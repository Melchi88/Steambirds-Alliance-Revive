using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The chips under the title of a setting's "?": its default value, whether the file differs from it, when a change takes
// effect (some need a restart of the server, some only shape the next open world) and the plugin version the players need.
internal static class SettingBadges
{
    // network.json: everything else is read again while the server runs.
    private static readonly HashSet<string> Restart = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "allowOtherPlayers", "nexusCount", "extraNexusPort", "httpPort", "nexusPort", "tutorialPort", "dungeonPort",
        "worldPort", "combatSimPort", "searchPort"
    };

    // world.json: what the map of an open world is made from. A running world keeps the map it was built with.
    private static readonly HashSet<string> NextWorld = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "seed", "sizeScale", "biomeScale", "biomeSizes", "layout", "landFraction", "spawn", "bossArenas", "bossArenaSize",
        "bossArenaMinDistance", "bossArenaSafeZone", "bossArenaBosses", "wallDensity", "pregenerate"
    };

    // Settings that only work for players with this version of Steambirds Quieter or a newer one.
    private static readonly Dictionary<string, string> Plugin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["network.json:nexusCombat"] = "1.33.0",
        ["social.json:squadPowerNerfByTier"] = "1.45.0"
    };

    // An untouched field stands for what the file holds: a slider shows fewer decimals than the file and would look changed.
    public static IReadOnlyList<HelpBadge> For(SettingEditor editor) =>
        For(editor.Section.FileName, editor.Key, editor.IsChanged ? editor.CurrentRaw("\n") : editor.Property.RawValue);

    public static IReadOnlyList<HelpBadge> For(string file, string key, string? currentRaw)
    {
        var badges = new List<HelpBadge>();
        if (ServerDefaults.RawDefault(file, key) is { } wanted)
        {
            string shown = Words(file, key, wanted);
            if (shown.Length > 0) badges.Add(new HelpBadge(L.F("Default: {0}", shown), HelpBadgeKind.Neutral, HelpIcons.Info));
            if (currentRaw != null && !ServerDefaults.SameJson(currentRaw, wanted))
                badges.Add(new HelpBadge(L.T("Changed from the default"), HelpBadgeKind.Info, HelpIcons.Star));
        }
        badges.Add(When(file, key));
        if (Plugin.TryGetValue(file + ":" + key, out string? version))
            badges.Add(new HelpBadge(L.F("Players need Quieter {0}+", version), HelpBadgeKind.Info, HelpIcons.Plugin));
        return badges;
    }

    private static HelpBadge When(string file, string key)
    {
        if (file.Equals("network.json", StringComparison.OrdinalIgnoreCase) && Restart.Contains(key))
            return new HelpBadge(L.T("Needs a server restart"), HelpBadgeKind.Warn, HelpIcons.Restart);
        if (file.Equals("world.json", StringComparison.OrdinalIgnoreCase) && NextWorld.Contains(key))
            return new HelpBadge(L.T("Applies to the next world"), HelpBadgeKind.Warn, HelpIcons.Globe);
        return new HelpBadge(L.T("Applies while the server runs"), HelpBadgeKind.Good, HelpIcons.Live);
    }

    // The value as the launcher shows it: On / Off, the text of a choice, a number with what it means.
    private static string Words(string file, string key, string raw)
    {
        raw = raw.Trim();
        if (raw == "true") return L.T("On");
        if (raw == "false") return L.T("Off");
        if (raw.StartsWith("\"", StringComparison.Ordinal))
        {
            string text = JsoncFile.ReadStringValue(raw) ?? "";
            if (text.Length == 0) return L.T("empty");
            return SettingChoiceLabels.Label(key, text) ?? text;
        }
        if (decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number))
        {
            string note = SettingLabels.NoteFor(key, out decimal special, file);
            string value = number.ToString("0.####", CultureInfo.CurrentCulture);
            return note.Length > 0 && number == special ? value + " = " + note : value;
        }
        if (raw == "[]") return L.T("an empty list");
        if (raw == "{}") return L.T("nothing");
        string flat = string.Join(" ", raw.Split(new[] { '\r', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= 40 ? flat : "";
    }
}
