using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The labels of progression.json and stores.json (items.json is in SettingLabels.Items.cs). Each description is a help note in the
// marks of UI\Help\HelpTopic.cs, one paragraph per line; lang\pt-BR.json translates the whole text as one key.
internal static partial class SettingLabels
{
    private static void AddProgression(Dictionary<string, SettingInfo> labels)
    {
        // ---------------------------------------------------------------- progression.json: experience
        labels["planeXpMultiplier"] = new SettingInfo("Plane XP multiplier",
            "How much plane XP each kill gives.\n" +
            "% Info **1** = the normal amount (rebuilt formula: the enemy's health × its tier × its own XP factor).\n" +
            "% Lightning **2** = double, **0.5** = half. It does not change pilot XP: that has [its own multiplier](show:server/progression.pilotXpMultiplier).");
        labels["pilotXpMultiplier"] = new SettingInfo("Pilot XP multiplier",
            "How much **pilot** XP the planes give. The pilot rank is what unlocks Career rewards.\n" +
            "% Info **1** = the original amount, **2** = double.\n" +
            "% Clock Pilot XP arrives **in real time** while the plane earns plane XP; see [what a crash pays](show:server/progression.deathPilotXpBonus).");
        labels["capXpPerKill"] = new SettingInfo("Limit the XP per kill (original rule)",
            "Stops one very strong enemy from raising a plane many levels at once.\n" +
            "% Check **On:** one kill gives at most half of the current level (at the top level, a fixed limit).\n" +
            "% Cross **Off:** a kill gives all its XP.");

        // ---------------------------------------------------------------- when a plane goes down
        labels["permadeath"] = new SettingInfo("Permadeath",
            "What happens to a plane that is destroyed.\n" +
            "{figure:death.rules}\n" +
            "% Check **On:** the plane **leaves the account for good**, with its items. The pilot keeps the XP it already earned.\n" +
            "% Cross **Off:** the plane goes back to the hangar; the crash costs item wear and upgrades. This is the rule of the last build of the game, and the default.\n" +
            "% Warning What the crash costs is set by the fields below (shown only while this is off); what an account keeps of a lost plane is in [Items and loot](show:server/items.keepCargoOnDeath) (used only while this is on).");
        labels["deathPilotXpBonus"] = new SettingInfo("Extra pilot XP when a plane goes down",
            "A plane's XP is worth pilot XP. Most of it arrives while you fly; the rest only when you **retire** the plane (hangar, Retire plane).\n" +
            "{figure:death.xp}\n" +
            "This number pays part of that rest also when the plane is shot down:\n" +
            "% Info **0** = the original: nothing extra. **0.5** = half of the rest. **1** = all of it.\n" +
            "% Star The iron of that rest is paid on every crash, whatever you set here.");
        labels["deathItemWear"] = new SettingInfo("Items wear when a plane crashes",
            "Only while [Permadeath](show:server/progression.permadeath) is off.\n" +
            "% Check **On:** every crash takes one level off each equipped item (both loadouts), up to 4 levels, from Scuffed to Wrecked. A supercharged item loses its extra stats first. The Workshop repairs them.\n" +
            "% Cross **Off:** items never wear.\n" +
            "% Clock **Original game:** on, in its last build.");
        labels["deathWearCargo"] = new SettingInfo("Cargo items wear too",
            "Only while [items wear](show:server/progression.deathItemWear).\n" +
            "% Check **On:** the items carried in the cargo also lose a level with each crash.\n" +
            "% Cross **Off:** the cargo is left alone, as the game does.");
        labels["deathUpgradeReduction"] = new SettingInfo("Share of the upgrades lost in a crash",
            "Upgrades are the permanent bonuses a plane collects (damage, armor...). A crash takes away part of them.\n" +
            "% Info **0** = none. **0.5** = half (the game's own number). **1** = all of them.\n" +
            "> With 4 damage upgrades and 0.5, a crash leaves 2.");
        labels["deathUpgradeRounding"] = new SettingInfo("How the lost upgrades are rounded",
            "For when the share is not a whole number of upgrades (half of 3 is 1.5).\n" +
            "% Shield **down:** the plane keeps the extra one (loses 1 of 3; one upgrade alone is kept).\n" +
            "% Info **nearest:** the usual rounding (1.5 counts as 2).\n" +
            "% Warning **up:** the plane loses the extra one (loses 2 of 3).",
            new[] { "down", "nearest", "up" });

        // ---------------------------------------------------------------- classes, skills and hangar
        labels["unlockAllClasses"] = new SettingInfo("All classes unlocked",
            "Which plane classes a player can fly.\n" +
            "% Check **On:** every class from the start, except the unfinished pre-release Big Bird and Angler ([how to give those](show:server/newaccounts.startingUnlocks)).\n" +
            "% Cross **Off:** classes unlock [by plane level](show:server/progression.unlockClassesByLevel), as in the game.\n" +
            "% Warning Unlocks are never taken back: turning this off later does not lock classes that players already have.");
        labels["unlockClassesByLevel"] = new SettingInfo("Unlock classes by plane level",
            "Follows the game's unlock rules: reaching a level with some planes unlocks the next classes.\n" +
            "% Cross **Off:** no class unlocks by level; players get only the starting ones (and what you give them).");
        labels["skillLoadoutSlots"] = new SettingInfo("Skill loadouts per pilot",
            "How many sets of pilot skills a player can save and switch between.\n" +
            "% Info **0** = the game's base number (1). The maximum is 10, plus what a player buys in the store.\n" +
            "% Clock **Original game:** extra ones were bought in the store.");
        labels["hangarSlots"] = new SettingInfo("Hangar slots (planes per account)",
            "How many planes each account can keep, 1 to 20 (plus the slots bought in the [store](show:server/store)).\n" +
            "% Clock **Original game:** 2, and it sold more.");
        labels["validateSkills"] = new SettingInfo("Check pilot skills on the server",
            "Protects the server against modified games.\n" +
            "% Check **On:** the server checks points, requirements and the highest level of every skill change.\n" +
            "% Cross **Off:** accepts what the game sends.");
        labels["killSkillTrigger"] = new SettingInfo("\"On kill\" pilot skills",
            "Some pilot skills fire when you destroy an enemy.\n" +
            "% Check **On:** they work.\n" +
            "% Cross **Off:** they never fire.");

        // ---------------------------------------------------------------- after the fight and portraits
        labels["postFightDetails"] = new SettingInfo("Show the damage done after bosses",
            "The \"you did X% of the damage\" text after a boss.\n" +
            "% Check **On:** shows it, and a pilot below the boss's minimum share gets **no loot** (and the kill does not count for quests).\n" +
            "% Cross **Off:** no text and **no minimum**: everyone gets loot.");
        labels["randomPortrait"] = new SettingInfo("Random portrait for pilots without one",
            "Gives a pilot with no picture a random one.\n" +
            "% Plugin Needs the portraits list the game files tool makes (Quieter 1.20.0 or newer).");

        // ---------------------------------------------------------------- rewards and events
        labels["careerRewards"] = new SettingInfo("Career rewards",
            "Gifts the Pilot School timeline gives when the pilot reaches a rank. Written as a list in JSON.\n" +
            "% Info One entry: `{ \"id\": \"career_reward_rank5\", \"pilotLevel\": 5, \"rewards\": [ { \"type\": \"PilotXp\", \"amount\": 10 } ] }`\n" +
            "% Star Types that work: `PilotXp`, `PlaneXp` and `Unlock` (the `id` is then an unlock item).");
        labels["events"] = new SettingInfo("Scheduled events",
            "The game's own calendar (weekday double XP and bounty weeks), read in UTC time.\n" +
            "% Clock Whether the start and end are announced in the chat, what each event gives and where.\n" +
            "% Star Besides XP, a bonus can give better loot: `lootTierBonus` (tiers added), `materialChanceMultiplier` (catalysts more likely) and `materialExtraAmount` (more in each stack). **0** turns each one off.\n" +
            "> Type /events in the game chat to see what runs now and what comes next.");

        // ---------------------------------------------------------------- new accounts (progression.json)
        labels["startingPilotLevel"] = new SettingInfo("Starting pilot rank",
            "The rank a new pilot starts at (also where /reset_pilot puts a pilot back).");
        labels["startingUnlocks"] = new SettingInfo("Starting unlocks",
            "Plane classes and other unlock items given to every account.\n" +
            "% People New accounts get them at once; **existing accounts too**, at their next login.\n" +
            "% Warning Unlocks are never taken back: removing one here does not remove it from accounts that already have it.\n" +
            "% Plugin The pre-release **Big Bird** and **Angler** come only from here or from an account's unlocks, and every player then needs Steambirds Quieter 1.43.0 or newer to join.");
    }

    private static void AddStores(Dictionary<string, SettingInfo> labels)
    {
        // ---------------------------------------------------------------- stores.json
        labels["purchasesEnabled"] = new SettingInfo("Purchases enabled",
            "% Cross **Off:** the stores open, but every purchase is refused.");
        labels["priceMode"] = new SettingInfo("How prices are charged",
            "% Info **currency:** the account pays with its own gold and iron.\n" +
            "% Star **free:** everything costs 0 and the game shows \"100% off\".",
            new[] { "currency", "free" });
        labels["discountPercent"] = new SettingInfo("Discount on every price (%)",
            "Percent taken off every price, 0 to 100. The game shows it as \"x% off\". A product can have its own discount.");
        labels["showPreRelease"] = new SettingInfo("Sell pre-release products",
            "The game marks a few trails and emotes as pre-release and hides them.\n" +
            "% Check **On:** they are sold too.");
        labels["stores"] = new SettingInfo("Rules per store",
            "Which shelves and products each store shows. Written in JSON.\n" +
            "% Info Stores: `store_general`, `store_hangar`, `store_storage`, `store_skill_loadouts`. Each has `enabled` and `sections`; each section `enabled`, `include` and `exclude` (product ids or `tag:<tag>`).\n" +
            "> Turn off the keys shelf: `{ \"store_general\": { \"sections\": { \"general_keys\": { \"enabled\": false } } } }`");
        labels["products"] = new SettingInfo("Rules per product",
            "Rules for one product at a time, by its id (`hangar_slot`, `store_key_eye`...). Written in JSON.\n" +
            "% Info `enabled: false` hides it; `discount` percent off; `stock` units the server can sell (0 = no limit); `maxPerAccount` per account (0 = the game's limit).\n" +
            "> `{ \"hangar_slot\": { \"discount\": 50, \"maxPerAccount\": 5 } }`");
    }
}
