using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// What the drop-down of a setting with a fixed list of values shows for each value: a few words instead of the word written in the file
// (SettingLabels gives the list, SettingsPage builds the drop-down). The file keeps the word; a value somebody typed by hand that the list does
// not know stays in the drop-down as it is. A setting with no entry here keeps the plain editable list of its words.
internal static class SettingChoiceLabels
{
    // One line of the drop-down: the word of the file and what is shown for it.
    public sealed record Item(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    public static bool Has(string key, string[] choices) => choices.Length > 0 && Label(key, choices[0]) != null;

    public static string? Label(string key, string value)
    {
        switch (key.ToLowerInvariant())
        {
            case "chatcommands":
                return value switch
                {
                    "everyone" => L.T("Everyone"),
                    "host" => L.T("Only the game of this PC"),
                    "none" => L.T("Nobody"),
                    _ => null
                };
            case "dungeondifficulty":
                return value switch
                {
                    "normal" => L.T("Normal"),
                    "difficult" => L.T("Difficult"),
                    "lethal" => L.T("Lethal"),
                    _ => null
                };
            case "bossminionloot":
                return value switch
                {
                    "packs" => L.T("Only health and steam packs"),
                    "all" => L.T("The same loot as any enemy"),
                    _ => null
                };
            case "pricemode":
                return value switch
                {
                    "currency" => L.T("The account pays with gold and iron"),
                    "free" => L.T("Everything is free"),
                    _ => null
                };
            case "layout":
                return value switch
                {
                    "rings" => L.T("Rings by elevation"),
                    "original" => L.T("The game's twelve zones"),
                    "random" => L.T("Random islands"),
                    _ => null
                };
            case "edgemode":
                return value switch
                {
                    "wall" => L.T("An invisible wall"),
                    "nexus" => L.T("Back to Rebel City"),
                    "none" => L.T("No limit"),
                    _ => null
                };
            case "islandtimeraction":
                return value switch
                {
                    "restart" => L.T("Everybody back to Rebel City, new world"),
                    "meowza" => L.T("Everybody to the Meowza fight"),
                    _ => null
                };
            case "zombieflockmode":
                return value switch
                {
                    "off" => L.T("Never"),
                    "onePilot" => L.T("Only a flock with one active pilot or fewer"),
                    "game" => L.T("As the game does"),
                    _ => null
                };
            default:
                return null;
        }
    }
}
