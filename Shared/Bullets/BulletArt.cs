// How the game draws a shot, as the export of the game files writes it and the Enemy AI simulator reads it:
//   - six more columns on every "gun" line of units_config.txt: the bullet config of the client, its palette and hue (the
//     colors of the gradient shader), its size, the element whose particles it carries and whether the mount flashes;
//   - one picture per look in editor-assets\bullets, and the particle effects as frames in editor-assets\fx.
//
// Compiled into the export plugin (ExportPlugin\GameFilesExport.Bullets.cs writes) and the launcher (EditorAssets reads), so the two
// name the same files and columns. Written in C# 7.3 for the plugin (net46): block namespace, no newer syntax.
namespace SteambirdsShared
{
    public static class BulletArt
    {
        // Columns of a "gun" line, counted from 0. The columns before them are the older ones (see GameFilesExport.Data.cs).
        public const int ConfigColumn = 26;
        public const int PaletteColumn = 27;
        public const int HueColumn = 28;
        public const int SizeColumn = 29;
        public const int ElementColumn = 30;
        public const int FlashColumn = 31;
        public const int Columns = 32;

        // A line of its own in units_config.txt: how far apart the client draws the sprites of one bullet that hits for several.
        public const string SpacingLine = "bulletSpacing";

        public const string BulletFolder = "bullets";
        public const string EffectFolder = "fx";

        // The sprite the client treats as "draw nothing" (BulletScript.INVISIBLE_BULLET).
        public const string InvisibleSprite = "invisible_bullet";

        // Effects, by the names of the game's particle holder. An element ("fire", "ice", "lightning", "water", "poison") is the
        // trail its bullets carry; the hit of that element is the same name with HitSuffix.
        public const string Muzzle = "muzzle";
        public const string Spark = "spark";
        public const string HitSuffix = "Hit";
        // Frames of a trail left by a bullet that does not move (the Worker Bee's mark).
        public const string StillSuffix = "_still";

        // Speed of the bullet the trail frames were drawn for (world units a second).
        public const float TrailSpeed = 10f;

        // The name of the picture of a look, also its key in thumbs.json.
        public static string Key(string config, string palette, string hue)
        {
            string key = ((config ?? "") + "~" + (palette ?? "") + "~" + (hue ?? "")).ToLowerInvariant();
            var safe = new System.Text.StringBuilder(key.Length);
            foreach (char c in key)
                safe.Append(char.IsLetterOrDigit(c) || c == '~' || c == '_' || c == '-' ? c : '_');
            return safe.ToString();
        }

        // Picture of frame "index" of an effect.
        public static string FrameFile(string effect, int index)
        {
            return effect.ToLowerInvariant() + "_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png";
        }
    }
}
