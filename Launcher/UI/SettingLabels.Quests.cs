using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The labels of quests.json (the Pilot's Pub: offers, limits and rewards).
internal static partial class SettingLabels
{
    private static void AddQuests(Dictionary<string, SettingInfo> labels)
    {
        labels["questsEnabled"] = new SettingInfo("Pub quests",
            "% Check **On:** the Pilot's Pub in Rebel City offers quests, bounties and the daily reward.\n" +
            "% Cross **Off:** it offers nothing.");
        labels["campaignLocksPub"] = new SettingInfo("Pub opens after the whole tutorial chain",
            "% Check **On:** the Pub opens only after the fifth tutorial mission (the original game).\n" +
            "% Cross **Off:** it opens after the first one, and missions 2 to 5 are optional (default).");
        labels["pubQuestFiles"] = new SettingInfo("Quest files the Pub offers from",
            "The kinds of quests the Pub can offer. Written as a list.\n" +
            "% Star `quests_basic` (hunts and collects), `quests_bosses` (one per world boss), `quests_daily` (bounties and the daily reward).\n" +
            "> Remove one to take that kind out of the Pub.");
        labels["offersPerDay"] = new SettingInfo("Ordinary quests offered a day",
            "% Info Hunt and collect quests picked for each player, among those their plane level can take. The same list all day.");
        labels["bossOffersPerDay"] = new SettingInfo("World-boss quests offered a day",
            "% Info Bounties on the open world's bosses, picked for each player. The same list all day.");
        labels["dayStartsAtUtcHour"] = new SettingInfo("Hour the Pub's day changes (UTC, 0-23)",
            "% Clock The offers change at this hour, in UTC time. The game's daily events start at **8**.");
        labels["maxActive"] = new SettingInfo("Quests a pilot can have taken at once",
            "% Info At the limit, the pilot must hand one in (or let it expire) before taking another.");
        labels["extraHoursToFinish"] = new SettingInfo("Extra hours to finish a quest",
            "A taken quest ends when its offer ends (the next day change, or the bounty's event end) plus these hours; then it fails.\n" +
            "% Clock **0** = only the same day.");
        labels["collectDropChanceMultiplier"] = new SettingInfo("Quest item drop chance (x the game's)",
            "% Info Chance that an enemy of a collect quest drops the quest item: **1** = the game's (always), **0.5** = half the time.");
        labels["rewards"] = new SettingInfo("Rewards of Pub quests (edited as JSON)",
            "What each Pub quest pays. The original server chose this, so it is a reconstruction.\n" +
            "% Star Plane XP = the kills' XP × `planeXpFactor`; pilot XP and currency grow with the quest's tier; plus an item from a loot table.\n" +
            "% Info Keys: `planeXpFactor`, `bossPlaneXpFactor`, `minimumPlaneXp`, `pilotXpPerTier`, `currencyId`, `currencyPerTier`, `itemTable`, `bossItemTable`, `bossMultiplier`.");
        labels["squadNearbyRadius"] = new SettingInfo("Squad bounty: range of the others (units)",
            "% Pin A kill of a squad bounty (\"Team up with 2 other Steambirds\") counts only with enough other players this close.");
        labels["squadPlayersOverride"] = new SettingInfo("Squad bounty: players needed",
            "% People **-1** = the game's number (2 others). A small server can lower it; **0** = a pilot alone is enough.", ValueNote: "the game's number: 2 others");
        labels["bountyRewards"] = new SettingInfo("What each bounty pays on top (edited as JSON)",
            "Extra rewards, by quest id (the `_week5` copies use the same entry).\n" +
            "% Info The boss bounties' texts name their steel; the amounts and the squad bounties' steel are a reconstruction.");
        labels["dailyReward"] = new SettingInfo("Daily reward (edited as JSON)",
            "What \"Daily Reward: Monday\"... pays once a day.\n" +
            "% Info Keys: `pilotXp`, `currencyId`, `currency`, `itemTable`.");
    }
}
