using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The help of the Formation tab: the tutorial (first in the list).
internal static partial class FormationHelp
{
    private static HelpTopic Tutorial() => new HelpTopic("Tutorial: your first formation",
        "In a few minutes you have a leader with a guard on each side. While a guard lives, the leader takes no damage.",
        "> Press **Beside the editor** at the top of this window to follow along while you work. A button like the ones below shows you where something is.",
        "=> [Load the example](do:formation/example) [Show me the simulator](show:formation/sim)",
        "~ The example is built in the editor and not saved. It does not come with its unit until you turn that on, so even saving it changes nothing in the game.",
        "{figure:formation.places}",
        "~ A formation says who is born with a leader and where each piece stays. Each piece still flies and shoots with its own AI.",
        "## The screen",
        "{shot:files,header,pages,sim,bottom}",
        "@ The **formation files**. A * marks one that is not saved.",
        "@ The bar: the formation, its leader and **Save**.",
        "@ The tabs: **Leader**, **Members**, **Links**, **Points**, **States** and **Summons**.",
        "@ The **simulator**: the leader and its pieces fly and shoot against a plane you move.",
        "@ **Problems**: what is wrong with the open formation. A click goes to it.",
        "## Make your own",
        "+ **File > New formation** (`Ctrl+N`): say who made it and how. It starts empty.",
        "+ On the [Leader](show:formation/leader) tab, pick the **Leader unit**. A formation still called formation takes that unit's name.",
        "+ On the [Members](show:formation/members) tab, **Add member**. It starts as a pod that shoots, in a slot behind the leader. Give it the Id left, the Role guard, x -6 and y 0.",
        "+ Add a second one: Id right, Role guard, x 6 and y 0.",
        "+ On the [Links](show:formation/links) tab, **Add link**. Rule: Shield these pieces. Shielded pieces: leader. Holds while: While this role has a living piece. Waits for: guard. Pick a Shield look, to see the bubble.",
        "{figure:formation.link}",
        "## Try it",
        "+ In the [simulator](show:formation/sim), right click a guard until it dies, then the other. The bubble goes away and the leader can be hurt.",
        "+ A left click sends your plane there. The guards turn with the leader as it flies.",
        "+ **Save** (`Ctrl+S`). To meet it in the game, turn on **The leader unit always comes with this formation**, or pick the formation on a unit of a map (Map editor, Units, Enemy AI: Formation).",
        "## Go further",
        "=> [Members](#members) [Links](#links) [States](#states) [Make an enemy AI](ai#tutorial)")
    {
        Id = "tutorial",
        Tutorial = true
    };
}
