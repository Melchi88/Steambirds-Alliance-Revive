using System.Globalization;

namespace SteambirdsAi;

// How a gun of the game spreads the bullets of one shot and how a sprinkler turns between shots. These are values of the gun
// mount config of the game (the plugin writes them after the gun type name in units_config.txt, columns 21 to 25).
// A gun without a pattern was exported by an older plugin: the old estimates apply (6 degrees between bullets, +23 degrees per
// shot for the sprinklers) until the game files are exported again.
public sealed class GunPattern
{
    // Degrees between two bullets of the same shot (the bullets are centered on the direction of the mount).
    public float MultiSpread;
    // Sprinkler and SprinklerTurnback: the angle it flies back to, the degrees it turns after each bullet, whether it flies
    // back to the start when the burst ends, and the angle where SprinklerTurnback turns around.
    public float SprinklerStart;
    public float SprinklerIncrement;
    public bool SprinklerFlyback;
    public float SprinklerTurnback;

    // Mount synchronization (GunMountConfig.syncTo / syncOffset): the name of the mount of the same unit this one follows, and the
    // seconds after that mount reloads that this one starts its own burst. "" = it follows nobody. Only the game's config has it
    // (GunConfigCatalog); units_config.txt does not.
    public string SyncTo = "";
    public float SyncOffset;

    public const int FirstColumn = 21;
    public const int ColumnCount = 5;

    // Reads the five columns that follow the gun type name. Null when the line is too short (older export).
    public static GunPattern? Parse(string[] columns)
    {
        if (columns.Length < FirstColumn + ColumnCount) return null;
        return new GunPattern
        {
            MultiSpread = Number(columns[FirstColumn]),
            SprinklerStart = Number(columns[FirstColumn + 1]),
            SprinklerIncrement = Number(columns[FirstColumn + 2]),
            SprinklerFlyback = Number(columns[FirstColumn + 3]) != 0f,
            SprinklerTurnback = Number(columns[FirstColumn + 4])
        };
    }

    private static float Number(string text)
    {
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0f;
    }

    // Degrees between the bullets of one shot of this gun: the game's value, or an estimate when the export has none.
    // A ring of bullets (a 360 degree mount with several of them) is spread over the whole circle.
    public static float Spread(GunPattern? pattern, int bullets, float arc)
    {
        if (pattern != null) return pattern.MultiSpread;
        if (bullets > 1 && arc >= 359f) return 360f / bullets;
        return 6f;
    }
}
