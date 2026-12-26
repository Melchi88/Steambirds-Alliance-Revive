namespace SteambirdsLauncher.UI;

// The help of Settings > Units: the tutorial (first in the list).
internal static partial class UnitOriginsHelp
{
    private static HelpTopic Tutorial() => new HelpTopic("Tutorial: give a unit its place and AI",
        "In a few minutes you find a unit of the game, put it where you want it in the unit pickers and choose the AI it runs.",
        "> Press **Beside the editor** at the top of this window to follow along while you work. A button like the ones below shows you where something is.",
        "=> [Select an example unit](do:units/example) [Show me the list](show:units/units)",
        "~ Selecting a unit changes nothing. What you change on this page is saved at once.",
        "{figure:units.ai}",
        "~ Which AI a unit runs: the most specific pick wins.",
        "## The screen",
        "{shot:view,filters,pills,list,details,default}",
        "@ Two views: **Units** and **AI files**.",
        "@ **Find** and the filters.",
        "@ Who made the AIs. A click keeps only that kind.",
        "@ The list. Select one line or several.",
        "@ The panel of the selected line.",
        "@ The **Default AI** of the page.",
        "## Try it",
        "+ Press [Select an example unit](do:units/example). The [panel](show:units/details) shows its data, its role and where it comes from.",
        "+ Under Comes from, **Add to...** puts a unit in a dungeon, a biome or Generic. The unit pickers list it there.",
        "+ Under **Default AI**, pick the AI it runs when nothing else names one.",
        "+ Under Crowd resistance, a boss takes less of each hit the more pilots are near it.",
        "{figure:units.crowd}",
        "> Without unit-origins.json, the first change writes the file from the maps and world lists, so nothing disappears from a picker.",
        "## Review AIs made in batch",
        "+ Open the [AI files](show:units/files) view, click **In batch** and tick **Unfinished only**.",
        "+ Try a file in its editor, then turn **Finished** on. It leaves the list and the next one is selected.",
        "## Go further",
        "=> [Giving a unit a place](#giving-a-unit-a-place) [Default AI](#default-ai) [Crowd resistance](#crowd-resistance) [Make an enemy AI](ai#tutorial)")
    {
        Id = "tutorial",
        Tutorial = true
    };
}
