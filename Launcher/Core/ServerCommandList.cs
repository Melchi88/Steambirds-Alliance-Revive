namespace SteambirdsLauncher.Core;

// The chat commands of our server, for the command browser of the Server tab (Console page). Same commands as "Chat commands.md":
// they are typed in the game chat by a player or here by the host, who picks the player they run for. The game's own client
// commands (/help, /options, /die...) never reach the server and are not here.
public static class ServerCommandList
{
    public sealed class Arg
    {
        public Arg(string name, string description, bool optional = false, string[]? choices = null)
        {
            Name = name;
            Description = description;
            Optional = optional;
            Choices = choices ?? Array.Empty<string>();
        }

        // "ID", "[N]", "effects|off": what the host types after the command.
        public string Name { get; }
        public string Description { get; }
        public bool Optional { get; }
        // Words the argument accepts (on, off, effects...). Empty when the value is free text.
        public string[] Choices { get; }
    }

    public sealed class Entry
    {
        public Entry(string group, string usage, string description, params Arg[] arguments)
        {
            Group = group;
            Usage = usage;
            Description = description;
            Arguments = arguments;
        }

        public string Group { get; }
        // "/item ID [N]": the command and its arguments.
        public string Usage { get; }
        public string Description { get; }
        public Arg[] Arguments { get; }

        // "/item": what goes in the box when the entry is picked (the arguments are typed after it).
        public string Command
        {
            get
            {
                int space = Usage.IndexOf(' ');
                return space < 0 ? Usage : Usage.Substring(0, space);
            }
        }
    }

    // Built on each call, in the language of the launcher.
    public static List<Entry> All()
    {
        string network = L.T("Network and admin");
        string items = L.T("Items");
        string progression = L.T("Progression");
        string dungeons = L.T("Dungeons and world");
        string tutorial = L.T("Tutorial");
        string enemies = L.T("Enemies (tests)");
        string stores = L.T("Stores and social");
        return new List<Entry>
        {
            new Entry(network, "/players", L.T("Lists the players online (written in the server log; needs no player)")),
            new Entry(network, "/admin", L.T("Lists the admin and debug commands")),
            new Entry(network, "/debug [NAME] [VALUE]", L.T("Shows the debug settings of the plane, or sets one (damage, speed, health...)"),
                ArgOpt("NAME", L.T("A setting (damage, speed, health...), or clear, or latency. With no name, lists the settings of the plane."), "clear", "latency"),
                ArgOpt("VALUE", L.T("The number to set, on or off for a switch, or the setting clear takes off. latency takes on or off."), "on", "off")),
            new Entry(network, "/god [effects|off]", L.T("Nothing hurts the plane. effects: no damage, but slow, frost and the other effects still work. off: ends it."),
                ArgOpt("MODE", L.T("effects = no damage, status effects still work. off = god mode ends. With nothing, god mode is on and status effects are ignored too."), "effects", "off")),
            new Entry(network, "/sound [NAME]", L.T("Plays a sound of the game for the player; with no name, lists them"),
                ArgOpt("NAME", L.T("A sound of the game's audio bank, by name or by number. Empty lists the known names."))),
            new Entry(network, "/soundall NAME", L.T("Plays a sound for everybody on the server the player is on"),
                ArgReq("NAME", L.T("A sound of the game's audio bank, by name or by number."))),
            new Entry(network, "/screenshot [PLAYER]", L.T("The player's game takes a picture and uploads it to the server (client-uploads)"),
                ArgOpt("PLAYER", L.T("Another player on this part of the server. Empty = the player the command runs for. Another player's picture needs the game of the host's PC."))),
            new Entry(network, "/stats", L.T("Server loop time, packets, memory and players")),
            new Entry(network, "/serverstats [on|off]", L.T("Sends the server time chart to the player's game"),
                ArgOpt("SWITCH", L.T("on or off. Empty turns the chart the other way."), "on", "off")),
            new Entry(network, "/audit", L.T("Inventory audit of the player's connection")),
            new Entry(network, "/watchai [ID]", L.T("AI text of an enemy (the closest one when there is no id)"),
                ArgOpt("ID", L.T("The short id of an enemy. Empty = the enemy closest to the plane."))),
            new Entry(network, "/passwd NAME PASSWORD", L.T("Changes the password of an account with username and password"),
                ArgReq("NAME", L.T("The username of the account.")),
                ArgReq("PASSWORD", L.T("The new password (4 to 64 characters). Only the game of the host's PC can change passwords."))),
            new Entry(network, "/conversation [ID]", L.T("Starts one of the game's conversations; with no id, lists them"),
                ArgOpt("ID", L.T("A conversation id of the game. Empty lists every id."))),

            new Entry(items, "/items", L.T("Lists the item commands")),
            new Entry(items, "/item ID [N]", L.T("Puts N of the item in the cargo (up to 20), for example /item armor_3"),
                ArgReq("ID", L.T("An item id of the catalog, for example armor_3.")),
                ArgOpt("N", L.T("How many to put in the cargo, 1 to 20. Empty = 1."))),
            new Entry(items, "/loot [UNIT] [TIER]", L.T("Rolls the loot of a kill in front of the plane"),
                ArgOpt("UNIT", L.T("The unit whose loot is rolled. A name that contains boss uses the boss table. Empty = test.")),
                ArgOpt("TIER", L.T("The tier of that kill. Empty = 1."))),
            new Entry(items, "/inventory", L.T("Shows the plane's inventory as text")),
            new Entry(items, "/clear_cargo", L.T("Empties the cargo")),
            new Entry(items, "/currency [ID N]", L.T("Shows the currencies, or adds N to one. Also /currencies."),
                ArgOpt("ID", L.T("A currency id, for example gold. Empty lists the currencies of the account.")),
                ArgOpt("N", L.T("How much to add. Empty = 1."))),
            new Entry(items, "/ingredient ID N", L.T("Adds N of an ingredient"),
                ArgReq("ID", L.T("An ingredient id of the game.")),
                ArgOpt("N", L.T("How many to add. Empty = 1. A negative number takes them away."))),
            new Entry(items, "/bags", L.T("Counts the player's loot bags in the world and lists the loot tables")),
            new Entry(items, "/clear_bags", L.T("Removes the player's loot bags")),
            new Entry(items, "/export_items", L.T("Writes the item catalog again (catalog folder)")),

            new Entry(progression, "/progression", L.T("Lists the progression commands")),
            new Entry(progression, "/pilot", L.T("Shows the pilot's rank, XP and status")),
            new Entry(progression, "/xp N", L.T("Gives N XP to the plane"),
                ArgReq("N", L.T("XP to give, greater than 0."))),
            new Entry(progression, "/level N", L.T("Puts the plane at level N"),
                ArgReq("N", L.T("The plane level to set."))),
            new Entry(progression, "/rank N", L.T("Puts the pilot at rank N"),
                ArgReq("N", L.T("The pilot rank to set."))),
            new Entry(progression, "/reset_pilot", L.T("Resets the pilot's rank, XP and skills")),
            new Entry(progression, "/buff [ID]", L.T("Gives a buff; with no id, lists the buffs"),
                ArgOpt("ID", L.T("A buff id. Empty lists the buffs."))),
            new Entry(progression, "/buffs", L.T("Lists the buffs")),
            new Entry(progression, "/no_buffs", L.T("Takes every buff off")),
            new Entry(progression, "/portrait", L.T("Rolls a new portrait for the pilot")),

            new Entry(dungeons, "/dungeons", L.T("Lists the dungeons and whether they are open")),
            new Entry(dungeons, "/dungeon NAME", L.T("Sends the player to a dungeon, for example /dungeon bomb"),
                ArgReq("NAME", L.T("A dungeon of dungeons.json, or tut_03 / tut_05 of the tutorial missions. /dungeons lists them."))),
            new Entry(dungeons, "/dungeonhelp", L.T("Help and the state of the current dungeon")),
            new Entry(dungeons, "/room [N]", L.T("In a dungeon: lists the rooms, or jumps to room N"),
                ArgOpt("N", L.T("The room to jump to: a number, or in a procedural dungeon a name such as 3 or 3b2. Empty lists the rooms."))),
            new Entry(dungeons, "/boss", L.T("In a dungeon: jumps to the boss room. Outside a dungeon: calls the boss wave of the encounter.")),
            new Entry(dungeons, "/restart [new]", L.T("In a dungeon or the tutorial: starts it again. new: another layout of a procedural dungeon."),
                ArgOpt("new", L.T("In a procedural dungeon, builds another layout. Empty restarts the same one."), "new")),
            new Entry(dungeons, "/seed", L.T("In a dungeon: the layout of a procedural dungeon (seed, rooms, size)")),
            new Entry(dungeons, "/leave", L.T("In a dungeon or the tutorial: goes back to the Nexus")),
            new Entry(dungeons, "/world", L.T("Sends the player to the open world")),
            new Entry(dungeons, "/worldinfo", L.T("Seed, players, spawn sites and carriers of the open world")),
            new Entry(dungeons, "/carrier [NAME]", L.T("In the open world: puts a dungeon carrier next to the player"),
                ArgOpt("NAME", L.T("An open dungeon. Empty = the first open dungeon that has no carrier yet."))),
            new Entry(dungeons, "/eventboss [UNIT]", L.T("In the open world, host's PC: calls an event boss now and turns the quest pointer to it"),
                ArgOpt("UNIT", L.T("An event boss of eventBossList. Empty = a random one. When no fitting zone is near the players, it appears in any fitting zone."))),
            new Entry(dungeons, "/events", L.T("The scheduled events running now and the next four")),

            new Entry(tutorial, "/tutorialhelp", L.T("Help and the current step of the tutorial")),
            new Entry(tutorial, "/step N", L.T("In the tutorial: jumps to step N (1 drones ... 5 portal)"),
                ArgReq("N", L.T("The step to jump to. /tutorialhelp lists them."))),
            new Entry(tutorial, "/portal", L.T("In the tutorial: creates the portal to the Nexus in front of the plane")),

            new Entry(enemies, "/enemies", L.T("Lists the enemy commands and the state of the encounter. Also /enemyhelp.")),
            new Entry(enemies, "/wave N", L.T("Jumps to wave N of the encounter"),
                ArgReq("N", L.T("The wave, from 1."))),
            new Entry(enemies, "/next", L.T("Calls the next wave")),
            new Entry(enemies, "/enemy TYPE [COUNT]", L.T("Creates enemies near the player (up to 20). TYPE is a type of enemies.json, an AI id, or a game unit with an AI made for it."),
                ArgReq("TYPE", L.T("A type of enemies.json, an AI id (time_ghost_ai) or a game unit with an AI made for it (clockboss).")),
                ArgOpt("COUNT", L.T("How many to create, 1 to 20. Empty = 1."))),
            new Entry(enemies, "/spawn TEMPLATE [COUNT]", L.T("Creates any unit of the game by its template name (up to 20)"),
                ArgReq("TEMPLATE", L.T("The template name of a game unit.")),
                ArgOpt("COUNT", L.T("How many to create, 1 to 20. Empty = 1."))),
            new Entry(enemies, "/clear", L.T("Removes every enemy and stops the waves")),
            new Entry(enemies, "/reset", L.T("Restarts the encounter")),
            new Entry(enemies, "/encounter [NAME]", L.T("Lists the encounters or starts one"),
                ArgOpt("NAME", L.T("An encounter of enemies.json. Empty lists them."))),
            new Entry(enemies, "/types", L.T("Lists the enemy types of enemies.json")),
            new Entry(enemies, "/catalog [FILTER]", L.T("Searches the armed units of the game"),
                ArgOpt("FILTER", L.T("Part of a unit name. Empty lists the first armed units."))),
            new Entry(enemies, "/brains", L.T("Lists the AI files the server loaded")),
            new Entry(enemies, "/wreck UNIT [seconds] [effect|none] [state]", L.T("Spawns a still wreck of that unit in front of the player"),
                ArgReq("UNIT", L.T("A type of enemies.json or a game unit.")),
                ArgOpt("seconds", L.T("How long the wreck stays, 0.5 to 120. Empty = 6.")),
                ArgOpt("effect", L.T("A visual effect of the wreck, or none. Empty = the default death effects."), "none"),
                ArgOpt("state", L.T("The unit state of the wreck."))),
            new Entry(enemies, "/guntest UNIT [MOUNT] [seconds]", L.T("Lists a unit's gun mounts, or fires one mount on a still unit in front of the player. off removes the test unit."),
                ArgReq("UNIT", L.T("A game unit, or off to remove the test unit."), "off"),
                ArgOpt("MOUNT", L.T("The gun mount, by index or by name. Empty lists the mounts of the unit.")),
                ArgOpt("seconds", L.T("The pause after each burst. Empty = 3."))),

            new Entry(stores, "/store", L.T("Lists the store commands. Also /loja and /shop."),
                ArgOpt("ACTION", L.T("info, list, buy, reset or restock. Empty lists the store commands."), "info", "list", "buy", "reset", "restock")),
            new Entry(stores, "/store info", L.T("Purchases on or off, price mode, slots and the player's currencies")),
            new Entry(stores, "/store list [STORE]", L.T("Lists the shelves of a store"),
                ArgOpt("STORE", L.T("store_general, store_hangar, store_storage or store_skill_loadouts. Empty = store_general."))),
            new Entry(stores, "/store buy PRODUCT [PRICE]", L.T("Buys a product for the player (PRICE: normal or iron)"),
                ArgReq("PRODUCT", L.T("A product id of a shelf. /store list shows the ids.")),
                ArgOpt("PRICE", L.T("normal = gold, iron = iron. Empty = normal."), "normal", "iron")),
            new Entry(stores, "/store reset", L.T("Forgets the purchases of the account")),
            new Entry(stores, "/store restock", L.T("Refills the server stock")),
            new Entry(stores, "/friends", L.T("Lists the player's friends and where each one is")),
            new Entry(stores, "/addfriend NAME", L.T("Adds any player this server knows, even offline or on another server"),
                ArgReq("NAME", L.T("The player to add."))),
            new Entry(stores, "/redeem CODE", L.T("Redeems a code of the host"),
                ArgReq("CODE", L.T("A code of redeem-codes.json."))),
            new Entry(stores, "/stall [open|close]", L.T("Opens a sale stall at the plane, or closes it. With nothing, toggles."),
                ArgOpt("ACTION", L.T("open or close. Empty opens a stall, or closes the one that is open."), "open", "close"))
        };
    }

    private static Arg ArgReq(string name, string description, params string[] choices) => new Arg(name, description, false, choices);
    private static Arg ArgOpt(string name, string description, params string[] choices) => new Arg(name, description, true, choices);
}
