using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// The looping visual effects of the client ("statefulEffects": tankShield, detectionZone_1...) grouped by what they are, so the
// effect picker can list them under headings. The game gives no category: the groups come from the names (the game's own naming
// is regular), and anything that does not fit goes under "Other".
internal static class EffectCatalog
{
    // The headings, in the order the picker lists them (English text; the picker translates it).
    public static readonly string[] Groups =
    {
        "Shields and fields", "Detection zones", "Detection cones", "Enemy effects", "Paladin swords", "Other"
    };

    public const string OtherGroup = "Other";

    public static string GroupOf(string name)
    {
        string key = name.ToLowerInvariant();
        if (key.StartsWith("detectioncone", StringComparison.Ordinal)) return "Detection cones";
        if (key.StartsWith("detectionzone", StringComparison.Ordinal)) return "Detection zones";
        if (key.Contains("shield") || key.StartsWith("stasisfield", StringComparison.Ordinal)) return "Shields and fields";
        if (key.StartsWith("paladinsword", StringComparison.Ordinal)) return "Paladin swords";
        if (key.StartsWith("enemyeffect", StringComparison.Ordinal)) return "Enemy effects";
        return OtherGroup;
    }

    // "about 12 units from the unit's center", from the picture's size: the picture is a little wider than the effect.
    public static string ReachText(AssetPicture? picture)
    {
        if (picture == null || picture.Half <= 0) return "";
        double reach = Math.Round(picture.Half / 1.1, picture.Half >= 10 ? 0 : 1);
        return L.F("reaches about {0} units from the center of the unit", reach.ToString(System.Globalization.CultureInfo.CurrentCulture));
    }
}
