using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Quests" page of the Server tab: the settings of the Pilot's Pub (quests.json): which quests it offers, how many a day and at most at
// once, the time to finish them and the rewards. The page is built from the file like the other settings pages (SettingsPage): the
// comment above each key is its help, and the server reads the file again by itself, also while it is running.
// docs\quests.md describes how the Pub works.
internal static class QuestsPage
{
    public static Control Create(ToolTip tip)
    {
        string[] general = { "questsEnabled", "campaignLocksPub", "pubQuestFiles" };
        string[] offers = { "offersPerDay", "bossOffersPerDay", "dayStartsAtUtcHour", "maxActive", "extraHoursToFinish", "collectDropChanceMultiplier" };
        string[] squad = { "squadNearbyRadius", "squadPlayersOverride" };
        string[] rewards = { "rewards", "dailyReward", "bountyRewards" };
        SteambirdsShared.QuestFileKeys.Apply(LauncherPaths.ServerFile("quests.json"), null);
        return new SettingsPage(tip,
            L.T("The Pilot's Pub quests (quests.json): hunts and collects by region, world-boss quests, the boss and squad bounties of the game's event calendar and the daily reward. " +
                "The quests are the game's own; which ones the Pub offered each day and what they paid only existed on the original server, so the offers and the rewards are a reconstruction. " +
                "The server reads the file again by itself, also while it is running."),
            SettingsSection.Part(L.T("General"), "quests.json", general),
            SettingsSection.Part(L.T("Offers and limits"), "quests.json", offers),
            SettingsSection.Part(L.T("Squad bounties"), "quests.json", squad),
            SettingsSection.Part(L.T("Rewards"), "quests.json", rewards),
            SettingsSection.Rest(L.T("Other"), "quests.json", general.Concat(offers).Concat(squad).Concat(rewards)));
    }
}
