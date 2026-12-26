using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The help of the Enemy AI tab: what the editor does, the unit list and the AI picker.
internal static partial class AiHelp
{
    private static HelpTopic[] EditorTopics() => new[]
    {
        new HelpTopic("What the Enemy AI editor does",
            "An enemy of the game is a unit (its art, health, speed and guns) plus an AI: the rules that say where it flies and when it shoots. The original AI only ran on the original servers, so here the AI is rebuilt from files that anyone can make, test and share.",
            "This tab makes those files and tests them without opening the game: the simulator on the right flies the real unit with the real guns against a plane that you control, using the same code the server runs.",
            "=> [Start the tutorial](#tutorial)",
            "## How the pieces fit",
            "- A behavior is one way of acting: how to move, whether to shoot and with which guns, and whether to blow up when the player is close.",
            "- An AI is a set of states (for example wait, chase, retreat). Each state acts like a behavior, and has transitions that say when to change to another state.",
            "- A unit type of a map (or of enemies.json) points to an AI with its \"ai\" field. The server gives that AI to every enemy of that type.",
            "## The parts of the tab",
            "{shot:units,header,editor,sim,bottom}",
            "- The bar at the top: the unit (its picture, its name and where it lives), the AI picker, what runs on the unit, the open file with its rename pencil, Unsaved, the problems and Save.",
            "- Left: the units, sorted by where they live, and the enemy types of enemies.json. Click one to fly it in the simulator. Ctrl+B hides or shows this panel.",
            "- Middle: the editor of the AI or behavior file that runs on the unit, on two pages: States and Whole AI.",
            "- Right: the simulator, to see what you built act, with its toolbar.",
            "- Bottom: Problems, Log and Routes. Ctrl+J opens or closes it.",
            "The sizes of the panels, the open sections and the chosen pages are remembered between sessions.",
            "## Where the files are",
            "Every AI is a .json file in server\\ai\\brains and every behavior is one in server\\ai\\behaviors. The file name is the id. The running server reads the folder again by itself when a file changes: enemies that are born afterwards use the new version. Enemies that are already alive keep the old one.",
            "This window: the box at the top searches every topic. Every word you type has to appear. The matches are marked in the text, F3 goes to the next match and Shift+F3 to the previous one. Esc clears the search, and the next Esc closes the window."),

        new HelpTopic("The unit list",
            "The Units tab of the left panel chooses the unit the simulator flies, and the editor shows that unit's AI. It is sorted by where the unit lives: a dungeon, a biome of the open world, generic, or no origin. A unit that lives in several places is listed in each, and each entry runs the AI that place gives it.",
            "=> [Show me the list](show:ai/units)",
            "## What is in the list",
            "- Dungeon entries are the unit types of each dungeon map (and the tutorial). \"map type:\" entries are the unit type the map editor sent with \"Load unit in the AI editor\".",
            "- World entries are the enemies of each biome, with the AI that biome gives them.",
            "- Generic entries are the enemy types of enemies.json.",
            "- All game units lists every unit of the game, once, whatever else uses it. Plain game units have no AI of their own, so they are good for trying any AI on any plane. The map editor, the Formation tab and the enemies of each biome pick units from this same list.",
            "- \"world enemy:\" entries are the enemy the Enemies list of the open world sent with \"Load unit in the AI editor\".",
            "## Filter",
            "The box above the tree hides every unit whose name, type, game unit or AI does not contain what you type.",
            "## Kind",
            "The Kind box keeps one kind of unit. Any armed unit hides the units that have no guns (walls, scenery, units that only fly). Any kind, the default, lists every unit of the game, like the other unit lists. + and - (or Ctrl and the wheel) change the size of the pictures, down to a list.",
            "A unit the game gives engine smoke (darkSmoke or darkSmokeSlow, the plume behind a dash) shows it under its name. The bar at the top says the same for the unit that is open, or that it has none.",
            "## Green",
            "A unit written in green already has its own AI: a file made for it, not one of the generic AIs.",
            "## Units in another color",
            "A unit written in a different color has no AI file. Click any unit to fly it. Its own AI opens in the editor.",
            "## Enemy types",
            "The Enemy types tab is the list of the types of enemies.json (the enemies of the Nexus, of the tutorial and of /enemy): Id, Name, Template, AI, Death unit and Boss, with New, Save and Delete. More settings has the other fields of a type: passes through walls, boss minion, aim lead, how close it comes and when it starts attacking, the status paint, the game's rules for the unit (spawn protection, summon limit, regeneration, seen by the AI, never freezes, counts as a kill, immune to effects; the game's value is shown beside each box) and the wreck of a death. They are the fields the map editor's Unit types page has. Picking a type puts it in the simulator, like its entry in the Generic folder of Units."),

        new HelpTopic("The AI picker",
            "The AI picker in the bar at the top shows the AI on the unit selected on the left. Its list has the AIs that fit the unit: the ones made for it first, then the generic ones, with the unit's own AI marked. Then Other AIs (every other AI, by folder), Behavior files and A file on this computer.... Picking one loads it on the unit, to edit and test. It does not change which AI that unit uses in a map or in enemies.json.",
            "=> [Show me the picker](show:ai/picker)",
            "## Load another AI...",
            "Unit > Load another AI... opens the same list. A new behavior is made in the Behavior section of a state (New behavior...) or with File > New behavior file....",
            "## Opened from the map editor or from the open world",
            "When the tab was opened by \"Load unit in the AI editor\" (a unit type of the map you are editing, or an enemy of Server > Open world > Enemies of each biome), picking another AI in the picker, or loading one, sets that AI on that unit type or that enemy, there and then. The map or the list follows, and there is no \"testing an AI that is not the unit's\" to warn about. If the unit had a formation, the note under the bar says it is off now: an AI and a formation are not both set. A type or an enemy that brings a formation opens the AI of the formation's leader.",
            "## Rename",
            "The pencil next to the file name (or F2 while no state has the focus) gives the open file another name. A right click on the file name has Copy id, Rename, Duplicate, Move to folder, Save as, Revert, Export, Open folder and Delete.",
            "## Copy id",
            "Copies the id of the file that is open. To use an AI in the game, write that id in the \"ai\" field of a unit type (map editor, Units, Enemy AI) or of enemies.json.",
            "## What runs on the unit",
            "The mark next to the picker tells which file runs on the unit: Unit's own AI (green), Loaded to test (yellow: a file you loaded just to test it), Copy of a generic AI, Behavior file, or a problem such as Missing file (red). Rest the mouse on it for the whole sentence. Anything you edit is the file shown next to it.",
            "## Back to the unit's AI",
            "In the picker and in the Unit menu while a file is loaded on the unit. It stops the test and shows the unit's own AI again. If the file has changes that are not saved it asks what to do first.",
            "## What changes in the game",
            "Nothing, until the file is saved: the editor works on a copy in memory. After Save, the server (if it is running) reads the new file and the next enemies that are born with that AI use it."),
    };
}
