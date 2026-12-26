using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The help of the Enemy AI tab: using an AI in the game, generic AIs, sharing files, menus and limits.
internal static partial class AiHelp
{
    private static HelpTopic[] FilesTopics() => new[]
    {
        new HelpTopic("Using an AI in the game",
            "An AI does nothing until a unit type uses it.",
            "{figure:ai.flow}",
            "- In the map editor: Units tab, pick the unit type, Enemy AI tab, choose the AI in the \"AI (file)\" field. The AI is not stored in the map: only its id is, so the same AI serves many maps.",
            "- In enemies.json (the enemies of the Nexus and the tutorial): write \"ai\": \"<id>\" in the type.",
            "- In the open world: Server > Open world > Enemies of each biome, the AI column, or Set as the default AI for this unit on a unit of that biome.",
            "- A boss with phases is just an AI with a state per phase (see Phases inside an AI). The Phases tab of the map editor does not exist any more.",
            "## What the server does",
            "Every enemy of that type is born with the AI and starts in its first state. The AI decides where it flies and when it shoots. The usual things the server adds afterwards still happen: enemies keep apart from each other, they stay inside the area of their room, and they cannot turn faster than their plane.",
            "The aggro radius of the old built-in behaviors is ignored: an enemy with an AI is awake when a live player exists, and the states decide when it fights.",
            "If the id does not exist the server writes a warning in its log and the unit uses its normal built-in behavior. The map check also warns about it.",
            "Typing /brains in the game chat lists the AIs the server loaded."),

        new HelpTopic("Generic AIs are protected",
            "## Never overwritten",
            "The AIs of the generic folder (and the behavior files they use) run for every unit that has no AI of its own, so the editor never changes them. A unit that runs one opens it as it is.",
            "## Editing one",
            "Change anything and the AI in the editor becomes \"new <unit> AI\": a new AI made for the unit in the simulator, with what you changed, in the folder of that unit (a dungeon, or world). The generic AI stays as it was. The new AI is unsaved until you save it; Save writes it in its folder and the AI picker offers it for the unit.",
            "## Save as, Duplicate, Export and New",
            "Save as... saves what is open under the name you type; for a generic AI the result is an AI made for the unit. Duplicate, Export and New AI do the same: what comes out of a generic AI is made for the unit in the simulator, never generic. A generic AI cannot be renamed, moved or deleted from the editor."),

        new HelpTopic("Sharing files: import and export",
            "## Export...",
            "Writes one file with the selected AI and every behavior it uses, so it can be sent to someone else in a single file.",
            "## Import...",
            "Reads such a file and adds its AIs and behaviors to your folder. Nothing of yours is overwritten: when an id already exists the new file gets another id. Before adding, it shows what the file holds.",
            "## Open folder",
            "Opens the folder the open file is in, with the file selected (a file not saved yet: the folder it will be written to). Files can also be copied into the ai folder by hand and loaded with Reload. A new AI for a unit of a dungeon is saved in brains\\dungeons\\ and that dungeon; Move to folder lists the folders it can go to.",
            "## Reload",
            "Reads the folder from the disk again. Files with unsaved changes are kept as they are in the launcher.",
            "## Drop a file on the launcher",
            "Drag a .json onto the launcher. An AI (a file with states), a behavior or a shared package opens in this tab. A file that is already in server\\ai just opens. A file from somewhere else stays unsaved until Save, and Save writes a copy into the ai folder: into the folder the path names under brains, or into brains\\world when it names none or names generic, so a generic AI is never overwritten. Save does not change the file you dropped. If that id already exists, the new file gets another name and the launcher says so. A map or a formation dropped on the window opens in its own tab."),

        new HelpTopic("Menus and shortcuts",
            "## File",
            "- New AI and New behavior file...: ask for a name and make the file (it is saved at once, so its id exists for the maps). A new AI also asks who made it and how; so does the first Save of an AI that has no answer yet.",
            "- Save, Save all and Revert: Save writes the file shown in the editor; Save all lists every changed file in a window and writes them once you confirm (closing the launcher with unsaved files shows the same list); Revert throws away the changes of the file shown and reads it from the disk. Save stays enabled while that file has changes.",
            "- Import, Export, Open folder and Reload: see Sharing files.",
            "## Edit",
            "- Copy id, Duplicate, Rename..., Move to folder... and Delete act on the open file. A right click on the file name in the bar at the top has them too.",
            "- Rename (F2, or the pencil next to the file name): changes the file name of the file that is open. The name of an AI is its file name: there is no other name. Everything that names the old file follows: the unit types of enemies.json and of the maps (the open one too), the enemies of the open world, the formations and the AIs that summon it. The launcher lists those places first and asks.",
            "- Delete: sends the file to server\\_backup, so it is not lost for good. AIs that use a deleted behavior are left with a state that has a missing behavior.",
            "## Unit, State, Simulator and View",
            "- Unit: Load another AI..., Back to the unit's AI, Set as the default AI for this unit, and the Enemy types.",
            "Set as the default AI for this unit makes the open AI the one that unit runs. A generic AI is saved as a new AI made for the unit, and the generic file stays as it is. An AI that already belongs to some units gains this unit in its Made for list. When the map editor sent the unit, that unit type of the map is updated. When the unit was picked from a biome, the open-world list is updated. When the row is a type of enemies.json, that type is updated. It does not walk every dungeon map. The tip of the command says when it cannot do it.",
            "- State: New state, Duplicate, Rename state..., Set as first state, Move up, Move down and Delete, for the selected state. A right click on the list of states has the same.",
            "- Simulator: the commands of the simulator toolbar.",
            "- View: the left panel and the panel at the bottom, the two pages, the list or the graph, Problems, Log and Routes, and whether the fields a choice does not read are hidden.",
            "## Shortcuts",
            "- Ctrl+Z and Ctrl+Y (Edit menu): undo and redo the changes of the open file, one step at a time (changes that come one right after the other are one step). Ctrl+Shift+Z is redo too.",
            "- Ctrl+S: save the file in the editor.",
            "- Ctrl+Shift+S: save all.",
            "- Ctrl+N: new AI.",
            "- Ctrl+Shift+N: new state. Ctrl+D duplicates the selected state and Alt+Up / Alt+Down move it; Insert and Delete work in the list of states.",
            "- F2: renames what has the focus: the state when the list or the graph has it, the open file anywhere else.",
            "- Ctrl+Shift+C: copy the id of the open file.",
            "- Ctrl+G: the list or the graph. Ctrl+B: the left panel. Ctrl+J: the panel at the bottom.",
            "- F8 and Shift+F8: the next and the previous problem.",
            "- F5: play or pause the simulator. Ctrl+R: restart it.",
            "- F1: this help.",
            "The launcher asks to save before closing when any file has changes that are not saved."),

        new HelpTopic("Limits",
            "- This is a reconstruction. The original server AI is not in any file of the game, so nothing here claims to be what the original did.",
            "- The simulator has no walls, rooms or other enemies. In the game the server also keeps enemies inside their room and apart from each other.",
            "- Shots leave from the gun mounts as in the game: with the scatter of the guns that shake their aim (the same every run), the speed and the life that change from one bullet of a shot to the next, the turn of each bullet and the piercing ones. The simulator has no homing bullets and no guaranteed hits.",
            "- The built-in flights are approximated in the simulator (the server runs the real ones).",
            "- Undo and Redo go through the changes made since the file was shown (a file read from the disk again starts anew). Revert still throws every change away at once."),
    };
}
