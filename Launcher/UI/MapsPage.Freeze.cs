using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// MapsPage (part): the "Freeze at" column of the table, a dungeon's own distance beyond which its units far from every pilot freeze (the
// number all the dungeons share is in the Enemies card). An empty cell follows that number and shows it in gray, like the table of the Joining
// tab. The rule: Shared\Maps\AiRoomRules.cs; how the server uses it: docs/dungeon-server.md.
internal sealed partial class MapsPage
{
    private Font? freezeItalic;

    private void AddFreezeColumn()
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "freeze",
            HeaderText = L.T("Freeze at"),
            Width = 70,
            ToolTipText = L.T("The distance (units) beyond which this dungeon's units far from every pilot freeze, 0 = never. Empty = the number of the Enemies card (shown in gray).")
        });
        grid.CellPainting += PaintFreezeInherited;
    }

    // An empty cell shows the number of all the dungeons in gray; while it is edited it is empty, so typing starts from nothing.
    private void PaintFreezeInherited(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.Graphics == null || e.ColumnIndex != grid.Columns["freeze"]!.Index) return;
        if (!string.IsNullOrWhiteSpace(Convert.ToString(e.Value))) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
        bool editing = grid.IsCurrentCellInEditMode && grid.CurrentCell?.RowIndex == e.RowIndex && grid.CurrentCell.ColumnIndex == e.ColumnIndex;
        if (!editing)
        {
            Rectangle area = Rectangle.Inflate(e.CellBounds, -4, 0);
            freezeItalic ??= new Font(e.CellStyle?.Font ?? Font, FontStyle.Italic);   // gray and italic: the number is not this dungeon's own
            TextRenderer.DrawText(e.Graphics, freezeDistance.Value.ToString("0.###", CultureInfo.InvariantCulture), freezeItalic, area, Theme.P.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        e.Handled = true;
    }

    // The cell as the dungeon's own number: empty = none (the shared one applies), else a number from 0 to the limit.
    private static void ReadFreezeCell(DataGridViewRow row, string label, DungeonCatalogFile.Dungeon dungeon, List<string> errors)
    {
        string text = (Convert.ToString(row.Cells["freeze"].Value) ?? "").Trim().Replace(',', '.');
        if (text.Length == 0) return;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value < 0 || value > AiRoomRules.FreezeMax)
        {
            errors.Add(L.F("{0}: \"Freeze at\" must be a number from 0 to {1} (0 = never freeze) or empty.", label, AiRoomRules.FreezeMax.ToString("0", CultureInfo.InvariantCulture)));
            return;
        }
        dungeon.FreezeDistance = value;
    }
}
