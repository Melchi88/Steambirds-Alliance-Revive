using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// MapsPage (part): what 0.20.0 added to dungeons.json.
//  - The repeating schedule of a dungeon (the "Repeats every" and "Open for" columns, in minutes): the dungeon opens for "Open for" minutes
//    out of every "Repeats every" minutes, counted from its "Opens at" (or from midnight of 1 January 2000 when that is empty). Both empty =
//    always open, the default. Only the entrance follows it: a run that is going on does not close with it. docs/dungeon-server.md.
//  - Two switches: the carrier to the next dungeon of a chain (Meowza's Throne > The Three Brothers > the Inner Sanctum) and the quest
//    arrow that points at a dungeon's carrier in the Nexus (docs/dungeon-server.md, docs/quests.md).
internal sealed partial class MapsPage
{
    private ThemedCheckBox chainPortals = null!;
    private ThemedCheckBox nexusQuestPointer = null!;

    private void CreateScheduleSwitches(ToolTip tip)
    {
        chainPortals = new ThemedCheckBox
        {
            Text = L.T("A boss that leads on opens a carrier to the next dungeon"),
            OffText = L.T("A boss that leads on opens a carrier to the next dungeon"),
            Switch = true
        };
        tip.SetToolTip(chainPortals, L.T("On: a dungeon whose map leads to another one (Meowza's Throne, then The Three Brothers, then the Inner Sanctum) opens a carrier to it beside the exit carrier when its boss is down, and the players go on to a new run without a key. Off: only the exit carrier to the Nexus; the keys still lead to each dungeon."));
        nexusQuestPointer = new ThemedCheckBox
        {
            Text = L.T("Quest arrow points at the dungeon's carrier in the Nexus"),
            OffText = L.T("Quest arrow points at the dungeon's carrier in the Nexus"),
            Switch = true
        };
        tip.SetToolTip(nexusQuestPointer, L.T("On: while the mission you track needs a dungeon (Special Mission: The Dig, The Vaults, a bounty done in one dungeon), the arrow of the game in the Rebel City points at the carrier of that dungeon, if the city has it. Off: no arrow in the city."));
        chainPortals.CheckedChanged += (_, _) => MarkDirty();
        nexusQuestPointer.CheckedChanged += (_, _) => MarkDirty();
    }

    // A column is as wide as its heading needs in the language of the launcher (the text is longer in some), and never narrower than asked.
    private int HeadingWidth(string heading, int least) =>
        Math.Max(least, TextRenderer.MeasureText(heading, grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font).Width + 28);

    private void AddScheduleColumns()
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "repeat",
            HeaderText = L.T("Repeats every (min)"),
            Width = HeadingWidth(L.T("Repeats every (min)"), 120),
            ToolTipText = L.T("Empty = the dungeon is always open (after \"Opens at\"). Otherwise it opens again every this many minutes, counted from \"Opens at\" (from midnight of 1 January 2000 when that is empty): 60 with \"Open for\" 10 opens it for the first 10 minutes of every hour.")
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "openFor",
            HeaderText = L.T("Open for (min)"),
            Width = HeadingWidth(L.T("Open for (min)"), 100),
            ToolTipText = L.T("How many minutes of every \"Repeats every\" the dungeon is open. Shorter than \"Repeats every\". A run that is going on does not close with it: only the entrance does.")
        });
    }

    private static void FillScheduleCells(DataGridViewRow row, DungeonCatalogFile.Dungeon dungeon)
    {
        bool on = dungeon.RepeatEveryMinutes > 0 && dungeon.OpenForMinutes > 0;
        row.Cells["repeat"].Value = on ? dungeon.RepeatEveryMinutes.ToString(CultureInfo.InvariantCulture) : "";
        row.Cells["openFor"].Value = on ? dungeon.OpenForMinutes.ToString(CultureInfo.InvariantCulture) : "";
    }

    // Both empty = no schedule; else two whole numbers of minutes, "open for" shorter than "repeats every".
    private static void ReadScheduleCells(DataGridViewRow row, string label, DungeonCatalogFile.Dungeon dungeon, List<string> errors)
    {
        string repeatText = (Convert.ToString(row.Cells["repeat"].Value) ?? "").Trim();
        string openText = (Convert.ToString(row.Cells["openFor"].Value) ?? "").Trim();
        if (repeatText.Length == 0 && openText.Length == 0) return;
        if (!int.TryParse(repeatText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int repeat) || repeat <= 0 ||
            !int.TryParse(openText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int open) || open <= 0 || open >= repeat)
        {
            errors.Add(L.F("{0}: \"Repeats every\" and \"Open for\" are both whole numbers of minutes above 0, and \"Open for\" is shorter than \"Repeats every\" (or both are empty).", label));
            return;
        }
        dungeon.RepeatEveryMinutes = repeat;
        dungeon.OpenForMinutes = open;
    }
}
