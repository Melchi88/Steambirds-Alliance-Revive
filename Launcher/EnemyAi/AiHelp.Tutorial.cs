using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The help of the Enemy AI tab: the tutorial (first in the list).
internal static partial class AiHelp
{
    private static HelpTopic[] TutorialTopics() => new[]
    {
        new HelpTopic("Tutorial: your first enemy AI",
            "In about ten minutes you have an enemy that waits, attacks when you come near and runs away when it is badly hurt.",
            "> Press **Beside the editor** at the top of this window to follow along while you work. A button like the ones below shows you where something is.",
            "=> [Load the example](do:ai/example) [Show me the simulator](show:ai/sim)",
            "~ The example is the finished AI on a plane of the game, built in the editor and not saved. Fly near it in the simulator, or follow the steps to make your own.",
            "{figure:ai.states}",
            "~ An AI is a set of states. The unit is in one of them at a time, and each state has its ways out.",
            "## The screen",
            "{shot:units,header,editor,sim,bottom}",
            "@ The **units**. Pick the one to fly in the simulator.",
            "@ The bar: the unit, the **AI** on it and **Save**.",
            "@ The editor: the **States** of the AI, and what belongs to the **Whole AI**.",
            "@ The **simulator**: the same code the server runs, against a plane you move.",
            "@ **Problems**, the **Log** of the test and the **Routes** between states.",
            "## Make your own",
            "+ In [Units](show:ai/units), pick a plane with guns (the **Kind** box, Any armed unit, hides the rest). All game units has every one.",
            "+ **File > New AI** (`Ctrl+N`): a name, how it was made and **Save**. It is born with two states, **wait** and **attack**.",
            "+ Open **wait**. It wanders, does not shoot and leaves for attack when a player is closer than a distance. Change the distance in [Transitions](show:ai/transitions).",
            "+ Open **attack**. In [Movement](show:ai/movement) it orbits the player; in [Weapons](show:ai/weapons) check the guns it fires here.",
            "+ Make a third state with the **+** over the list, and name it run away (`F2`). Set its movement to **Run away** and turn **Shoots** off.",
            "+ Back in **attack**: **Add a way out** to run away, with the condition **Health below (0-1)** 0.3. In run away, add one back to attack with **Time in this state (s)** 4.",
            "{figure:ai.move}",
            "~ Some ways to move. The Movement topic has them all.",
            "## Try it",
            "+ In the [simulator](show:ai/sim), a left click sends your plane there. Come near and watch the state change.",
            "+ A right click on the unit hits it, and **-25%** hurts it at once. **Ways out** shows which conditions are true now.",
            "{figure:ai.guns}",
            "~ A gun shoots only at what is inside its arc and its reach. Range in the simulator's toolbar draws both.",
            "+ **Save** (`Ctrl+S`). To use it in the game: **Unit > Set as the default AI for this unit**, or pick it on a unit type of a map.",
            "{figure:ai.flow}",
            "## Go further",
            "=> [States](#states) [Conditions](#transitions-and-conditions) [Movement](#movement) [Weapons](#weapons-and-contact) [Use it in the game](#using-an-ai-in-the-game) [Make a formation](formation#tutorial)")
        {
            Id = "tutorial",
            Tutorial = true
        },
    };
}
