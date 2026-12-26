using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The Rooms page for the Room editor's help: the parts it points at, and the tutorial's example room.
internal sealed partial class RoomSheetPanel
{
    public Control NewRoomButton => newButton;
    public Control CopyButton => copyButton;
    public Control SheetArea => gridCard.Visible ? gridCard : sheetCard;
    public Control SelectedArea => preview.Parent?.Parent ?? preview;

    // A common room of this dungeon with a few of its own enemies, open in the Map editor and not saved. False = no dungeon.
    public bool OpenExample()
    {
        if (dungeon.Length == 0) return false;
        string enemy = entries.Where(e => e.Type == RoomType.Common).SelectMany(e => e.Enemies)
            .Concat(entries.SelectMany(e => e.Enemies)).Select(e => e.Type).FirstOrDefault() ?? "";
        string id = UniqueId("common_example", RoomType.Common);
        RoomModel model = NewRoomPanel.Build(RoomType.Common, id, "Example room", 3, 3, new List<Side> { Side.MinusU, Side.PlusU });
        if (enemy.Length > 0)
            foreach ((double u, double v) in new[] { (12.0, 12.0), (24.0, 12.0), (18.0, 25.0) })
                model.Enemies.Add(new RoomPlacement { Type = enemy, U = u, V = v });
        HideActions();
        OpenNewRoom(model);
        return true;
    }
}
