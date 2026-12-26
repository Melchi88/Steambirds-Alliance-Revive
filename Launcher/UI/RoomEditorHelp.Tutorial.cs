namespace SteambirdsLauncher.UI;

// The help of the Room editor tab: the tutorial (first in the list).
internal static partial class RoomEditorHelp
{
    private static HelpTopic Tutorial() => new HelpTopic("Tutorial: your first room",
        "In a few minutes you have a new room for a procedural dungeon: a floor, two doors and a few enemies.",
        "> Press **Beside the editor** at the top of this window to follow along while you work. A button like the ones below shows you where something is.",
        "=> [Load the example](do:rooms/example) [Show me the rooms](show:rooms/sheet)",
        "~ The example opens in the Map editor, in room mode, with enemies of the dungeon picked here. It is not saved: close it without saving to discard it.",
        "{figure:rooms.chain}",
        "~ The server builds a dungeon by joining rooms like these through their doors, from a seed.",
        "## The screen",
        "{shot:picker,new-room,copy,sheet,selected}",
        "@ The **dungeon** you work on: a folder of rooms.",
        "@ **New room...**",
        "@ **Copy from a map...**",
        "@ The **rooms**, by type. A red dot marks one that is left out of the draw.",
        "@ The selected room, with **Edit...**.",
        "## Make your own",
        "+ Pick the [dungeon](show:rooms/picker) at the top, or make one on [+ New dungeon](show:rooms/new).",
        "+ Press [New room...](show:rooms/new-room): type common, a name, 3 by 3 tiles, a door on the left and on the right. **Create** opens it in the Map editor.",
        "+ Paint the floor and the walls with the pictures of this dungeon. The **Door** tool moves the doors.",
        "{figure:rooms.doors}",
        "+ Place enemies with the **Enemy** tool, in the types of the dungeon. The **Encounters** tab says when they wake up.",
        "+ **Tools > Check room** runs the server's check, and **Play test** opens the game on this room alone.",
        "+ **Save** (`Ctrl+S`), then **File > Back to the Room editor**.",
        "## See it in a dungeon",
        "+ [Check](show:rooms/check) runs the server's check on the whole folder, over many seeds.",
        "+ [Preview](show:rooms/preview) builds one layout. Click a room to find yours, and **Play test this layout** flies it.",
        "## Go further",
        "=> [Rooms page](#rooms-page) [Editing a room](#editing-a-room) [Dungeon page](#dungeon-page) [Room mode of the Map editor](map#room-mode-a-room-of-a-procedural-dungeon)")
    {
        Id = "tutorial",
        Tutorial = true
    };
}
