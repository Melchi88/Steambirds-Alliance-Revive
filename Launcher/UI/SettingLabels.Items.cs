using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The labels of items.json: loot, cargo and storage, what a lost plane keeps, the Workshop and what a new account starts with.
internal static partial class SettingLabels
{
    private static void AddItems(Dictionary<string, SettingInfo> labels)
    {
        // ---------------------------------------------------------------- loot drops
        labels["lootEnabled"] = new SettingInfo("Enemies drop loot",
            "% Check **On:** destroyed enemies can leave loot bags.\n" +
            "% Cross **Off:** no loot at all.");
        labels["lootRolls"] = new SettingInfo("Loot rolls per kill",
            "How many times the loot of a kill is drawn.\n" +
            "{figure:loot.drop}\n" +
            "% Info **1** = the original. **2** = two draws (about twice the loot). **0** = no loot (the extra tables are skipped too).");
        labels["normalLootTable"] = new SettingInfo("Loot table of common enemies",
            "The loot table used when a normal enemy has no loot of its own.\n" +
            "% Folder A file of `server\\loot_tables`, written without `.json`. [Edit loot tables](show:server/items) opens the folder.");
        labels["bossLootTable"] = new SettingInfo("Loot table of bosses and chests",
            "The same, for bosses and chests that have no loot of their own.\n" +
            "% Folder A file of `server\\loot_tables`, written without `.json`.");
        labels["useGameUnitLoot"] = new SettingInfo("Use the loot written in the game's units",
            "Many enemies carry their own loot in the game files (for example a dungeon key).\n" +
            "% Check **On:** that loot is also drawn.\n" +
            "% Cross **Off:** only your tables count.\n" +
            "% Info Named tables of the original server are lost; a file with that id in `loot_tables` (or a `replaces` pattern) takes their place.");
        labels["extraLootTables"] = new SettingInfo("Extra loot tables on every kill",
            "Adds crafting materials (copper, catalysts) to every kill, on top of the enemy's own loot.\n" +
            "% Cross **Off:** enemies only drop their own loot, so crafting materials become rare.");
        labels["bossMinionLoot"] = new SettingInfo("Loot of summons and formation pieces",
            "What the helpers of a boss drop: summoned units and the pieces of a formation.\n" +
            "% Heart **packs:** only health and steam packs, at their usual odds (stops farming the helpers).\n" +
            "% Star **all:** the same loot as any enemy.\n" +
            "% Info The boss and the formation leader are not affected.",
            new[] { "packs", "all" });
        labels["lootBagLifetime"] = new SettingInfo("Time a loot bag stays in the world (seconds)",
            "% Clock **0** = the game's time, 30 seconds. Raise it so players have longer to pick bags up.");

        // ---------------------------------------------------------------- cargo and storage
        labels["sharedCargoForAllPlanes"] = new SettingInfo("Cargo shared by all planes",
            "% Check **On:** one cargo pod for all the planes of an account (the game's rule): switching planes keeps the same cargo.\n" +
            "% Cross **Off:** each plane carries its own.");
        labels["extraCargoSlots"] = new SettingInfo("Extra cargo slots",
            "More cargo slots on the plane, for every account, on top of the game's.");
        labels["extraStorageSlots"] = new SettingInfo("Extra storage slots",
            "More storage slots, for every account, on top of the game's.");

        // ---------------------------------------------------------------- what is kept when a plane goes down
        labels["keepCargoOnDeath"] = new SettingInfo("Keep the cargo when the plane goes down",
            "Only matters with [Permadeath](show:server/progression.permadeath) on (the plane is lost).\n" +
            "{figure:death.items}\n" +
            "% Check **On:** the cargo survives: a shared pod simply stays; a plane's own cargo goes to storage (starter items are thrown away; what does not fit is lost).\n" +
            "% Cross **Off:** the cargo is lost with the plane, as in the original game.");
        labels["keepEquippedOnDeath"] = new SettingInfo("Keep the equipped items when the plane goes down",
            "Only matters with [Permadeath](show:server/progression.permadeath) on.\n" +
            "% Check **On:** every equipped item goes to storage, in good condition (starter items are never worth a slot).\n" +
            "% Cross **Off:** they are lost, except the random ones [saved below](show:server/items.deathSalvageRandomEquipment). This is the original game.");
        labels["deathSalvageRandomEquipment"] = new SettingInfo("Equipped items saved when the plane goes down",
            "Only matters with [Permadeath](show:server/progression.permadeath) on. A consolation prize: this many random equipped items go to storage.\n" +
            "% Info **0** = none (this game version has no such rule), up to **4**.\n" +
            "% Warning Saved items lose condition. To stop that, turn off **Saved items lose condition**: the field appears below while this number is above 0.");
        labels["degradeSalvagedItems"] = new SettingInfo("Saved items lose condition",
            "% Check **On:** the items saved from a lost plane are worn (repair them in the Workshop) and lose their supercharge.\n" +
            "% Cross **Off:** they arrive as they were.\n" +
            "% Info Shown only while permadeath is on and some items are saved.");

        // ---------------------------------------------------------------- Workshop and the rest
        labels["mulchOnTrash"] = new SettingInfo("Recycle items thrown in the trash",
            "Deleting an item from the inventory always destroys it.\n" +
            "% Check **On:** it also pays the recycling currency, by the game's own table.\n" +
            "% Cross **Off:** the item is destroyed for nothing.");
        labels["reforgeEnabled"] = new SettingInfo("Reforge and supercharge in the Workshop",
            "% Check **On:** players can reforge and supercharge items in the Workshop, with the game's own costs.\n" +
            "% Cross **Off:** those two Workshop actions are refused.");
        labels["dungeonDifficulty"] = new SettingInfo("Dungeon loot difficulty",
            "Some loot is different per difficulty (entries ending in `_normal`, `_difficult` and `_lethal`).\n" +
            "% Lightning This picks which of them the dungeons use, **and** which list of dungeon modifiers they get.",
            new[] { "normal", "difficult", "lethal" });
        labels["exportItemCatalog"] = new SettingInfo("Export the item catalog",
            "Writes the list of every item of the game to `catalog\\item_catalog.md` (and `.json`) when the game version changes.\n" +
            "% Folder Useful to find item ids for [starting items](show:server/newaccounts.startingStorageItems), codes and loot tables.");

        // ---------------------------------------------------------------- new accounts (items.json)
        labels["startingCurrencies"] = new SettingInfo("Starting currencies",
            "Money a new account starts with: gold, iron, scrap and keys. Accounts that already exist do not change: edit them in [Accounts](show:server/accounts).");
        labels["startingIngredients"] = new SettingInfo("Starting ingredients",
            "Crafting ingredients of a new account, as `{ \"ingredient_copper\": 10 }`.");
        labels["startingStorageItems"] = new SettingInfo("Starting storage items",
            "Items a new account finds in its storage, as a list: `[\"armor_2\", \"engine_speed_2\"]`.\n" +
            "% Folder The ids are in `catalog\\item_catalog.md`.");
    }
}
