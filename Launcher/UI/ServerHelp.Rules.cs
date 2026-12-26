namespace SteambirdsLauncher.UI;

// The help of the Server tab: the game rules, loot and economy pages.
internal static partial class ServerHelp
{
    // ------------------------------------------------------------------ Game rules

    private static HelpTopic ProgressionPage() => new HelpTopic("Progression",
        "How pilots and planes grow, and what a crash costs (`progression.json`). The server reads it again while it runs.",
        "{shot:progression.planeXpMultiplier,progression.pilotXpMultiplier,progression.permadeath}",
        "@ XP of each kill for the plane.",
        "@ XP for the pilot rank.",
        "@ What happens to a destroyed plane.",
        "## Experience",
        "% Info **Plane XP** comes from kills and levels the plane up.",
        "% Star **Pilot XP** arrives while you fly; the pilot rank unlocks Career rewards.",
        "## When a plane goes down",
        "{figure:death.rules}",
        "% Shield **Permadeath off** (the default, as the last build of the game): the plane goes back to the hangar; the crash costs item wear and part of the upgrades.",
        "% Warning **Permadeath on**: the plane is gone for good; what stays of it is set on [Items and loot](show:server/items.keepCargoOnDeath).",
        "{figure:death.xp}",
        "~ Pilot XP comes while you fly; the rest is paid on retirement, and part of it on a crash if you set it.",
        "## Classes, events and more",
        "% Play **All classes unlocked**, or unlocking by plane level; loadouts and hangar slots.",
        "% Clock **Scheduled events**: the game's calendar of double XP days and bounty weeks. **Career rewards**: gifts by pilot rank.",
        "> Each field has a **?** with what it does, its default and when a change applies.",
        "=> [Show me Progression](show:server/progression) [Scheduled events](show:server/progression.events)")
    {
        Id = "progression"
    };

    private static HelpTopic EnemiesPage() => new HelpTopic("Enemies and difficulty",
        "How tough the enemies are on the whole server (`enemies.json` and `items.json`).",
        "{shot:enemies.globalHealthMultiplier,enemies.mountSync,enemies.dungeonDifficulty}",
        "@ The health of every enemy.",
        "@ Rules of the game's guns, elements and walls.",
        "@ Which loot difficulty the dungeons use.",
        "{figure:enemy.health}",
        "~ The general number and the number of a dungeon multiply each other.",
        "## The other difficulty settings",
        "% Pin Each dungeon: its **Health ×** in the [table of maps](show:server/maps.table), and scaling with the number of pilots on the [Difficulty](show:server/maps.difficulty) tab.",
        "% Globe The open world: its [health multiplier and spawn rules](show:server/world.spawns) and its own [Difficulty](show:server/world.scaling).",
        "## What the switches do",
        "{figure:enemy.mounts}",
        "{figure:enemy.elements}",
        "{figure:enemy.walls}")
    {
        Id = "enemies"
    };

    private static HelpTopic QuestsPage() => new HelpTopic("Quests",
        "The Pilot's Pub quests (`quests.json`): hunts, collects, world-boss quests, bounties and the daily reward. The quests are the game's own; which were offered each day and what they paid existed only on the original server, so that part is a reconstruction.",
        "{shot:quests.questsEnabled,quests.offersPerDay,quests.maxActive}",
        "@ Turn the Pub quests on or off.",
        "@ How many quests are offered each day.",
        "@ How many a pilot can have taken at once.",
        "% Clock The offers change once a day, at the **Hour the Pub's day changes** (UTC).",
        "% Info The Pub opens after the first tutorial mission; **Pub opens after the whole tutorial chain** makes it the fifth.",
        "% Star The rewards are written as JSON; the **?** of each lists its keys.",
        "% People Squad bounties need other players near; a small server can lower the number needed.",
        "> Bounty weeks and double XP are on the [Progression](show:server/progression.events) page. Type `/events` in the game chat to see what runs now.")
    {
        Id = "quests"
    };

    // ------------------------------------------------------------------ Loot and economy

    private static HelpTopic ItemsPage() => new HelpTopic("Items and loot",
        "What enemies drop, what planes carry and what a crash takes (`items.json`). The server reads it again while it runs.",
        "{shot:items.lootEnabled,items.lootRolls,items.sharedCargoForAllPlanes}",
        "@ Loot on or off.",
        "@ How many times the loot of a kill is drawn.",
        "@ Cargo and storage.",
        "## Loot",
        "{figure:loot.drop}",
        "% Folder **Edit loot tables** opens `server\\loot_tables`: each file is a list of what can drop, with its chance.",
        "% Star A unit can also carry its own loot from the game's files (**Use the loot written in the game's units**).",
        "## What is kept when a plane goes down",
        "{figure:death.items}",
        "% Info These only matter with [Permadeath](show:server/progression.permadeath) on.",
        "## Workshop",
        "% Trash Recycling of trashed items, and reforge and supercharge. The recipes are on the [Crafting](#crafting) page.")
    {
        Id = "items"
    };

    private static HelpTopic StorePage() => new HelpTopic("Store",
        "What the stores of the game sell and what it costs (`stores.json`). Press **Save** after a change; the server reads the file again by itself.",
        "{shot:store.general}",
        "@ Purchases, how prices are charged and the discount.",
        "## The tabs",
        "% Info [General](show:server/store.general): purchases on or off, how prices are charged, a discount on everything.",
        "% Star [Currency packages](show:server/store.packages): the Buy currency window of the game (on by default, free).",
        "% Clock [Sales](show:server/store.sales): the Sales shelf, off, drawn at random every day or your own list.",
        "% Trash [Prices and products](show:server/store.products): discount, stock and limit of each product.",
        "% Eye [Shelves](show:server/store.shelves): which shelves each store shows.",
        "## Money",
        "% Star **Gold** comes from you: currency packages, [redeem codes](#codes), the [account editor](#accounts) or `/currency gold 5000` in the chat.",
        "% Shield **Iron** is paid for pilot XP when a plane is retired or destroyed: 1 iron for every 10.",
        "> Prices can only go down: the game draws them from its own config, so the discount is the only dial.")
    {
        Id = "store"
    };

    private static HelpTopic CraftingPage() => new HelpTopic("Crafting",
        "The recipes of the Workshop (`crafting.json`): which are on, and what each one makes. The costs are the game's own.",
        "{shot:crafting.switch,crafting.filters,crafting.actions,crafting.recipes}",
        "@ The Workshop switch, and the **?** that explains the colors.",
        "@ Search by name, id or cost, or show one category.",
        "@ Turn the recipes shown on or off, or change what the selected one makes.",
        "@ The recipes: the tick turns one on or off.",
        "% Heart **Green**: set in crafting.json. **Gray**: found from the recipe's name. **Red**: no output, so the Workshop leaves it out.",
        "% Info A cost marked with * can be paid in parts.",
        "+ Tick or untick recipes, or select one and press **Change what it makes...**.",
        "+ Press **Save**. The server reads the file again by itself.")
    {
        Id = "crafting"
    };

    private static HelpTopic CodesPage() => new HelpTopic("Redeem codes",
        "Codes you hand out, that players redeem for rewards.",
        "{shot:codes.switch,codes.list,codes.editor}",
        "@ Codes on or off, and how many wrong tries a minute a player gets.",
        "@ The codes, their uses and state.",
        "@ The selected code: its text, what it gives and its limits.",
        "+ Press **Add a code**, or **Duplicate** one.",
        "+ On the right, type the text and what it gives: plane or pilot XP, gold, iron, scrap, keys, ingredients, items and a message.",
        "+ Set the limits (**Works in total**, **Each account can use it only once**, dates in UTC) and press **Save**: it applies at once.",
        "+ The player types it with **Redeem code** in the game, or `/redeem CODE` in the chat.",
        "> Capital letters and spaces do not count. Plane XP needs the player to be flying: otherwise the code is refused and not used up.")
    {
        Id = "codes"
    };
}
