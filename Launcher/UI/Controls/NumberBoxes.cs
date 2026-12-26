namespace SteambirdsLauncher.UI;

// Number fields the rule panels (Server > Difficulty, Server > Dungeon rules) build the same way.
internal static class NumberBoxes
{
    // A number field with the range, the decimals and the step of its setting.
    public static NumberBox Box(float min, float max, int decimals, float step) => new NumberBox
    {
        Minimum = (decimal)min,
        Maximum = (decimal)max,
        DecimalPlaces = decimals,
        Increment = (decimal)step,
        Width = 96,
        TextAlign = HorizontalAlignment.Right
    };

    // The value held inside the field's own range.
    public static decimal Clamp(NumberBox box, decimal value) => Math.Min(box.Maximum, Math.Max(box.Minimum, value));
}
