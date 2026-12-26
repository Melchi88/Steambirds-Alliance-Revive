namespace SteambirdsLauncher.Editor;

// The colors that tie the weapon list to the simulator: each mount has the color its bullets are drawn in (the dot of the simulator's
// legend and of the cards of the weapon list), and each element (the effect the shots of a mount carry) has a tone.
internal static class GunPalette
{
    private static readonly Color[] Mounts =
    {
        Color.FromArgb(230, 70, 50), Color.FromArgb(240, 160, 30), Color.FromArgb(170, 70, 220), Color.FromArgb(30, 190, 190),
        Color.FromArgb(230, 60, 160), Color.FromArgb(120, 190, 40)
    };

    // The color of mount number "gun" (they repeat after six).
    public static Color Of(int gun, int alpha = 255) => Color.FromArgb(alpha, Mounts[Math.Abs(gun) % Mounts.Length]);

    // The tone of an element: the name of the effect as the game spells it (Burn, Slow...). Anything else is a neutral gray.
    public static Color Element(string effect) => effect.ToLowerInvariant() switch
    {
        "burn" => Color.FromArgb(232, 120, 40),
        "lightning" => Color.FromArgb(226, 184, 24),
        "slow" => Color.FromArgb(70, 140, 230),
        "water" => Color.FromArgb(40, 175, 205),
        "poison" => Color.FromArgb(105, 185, 55),
        "weaken" => Color.FromArgb(165, 95, 205),
        _ => Color.FromArgb(150, 150, 162)
    };
}
