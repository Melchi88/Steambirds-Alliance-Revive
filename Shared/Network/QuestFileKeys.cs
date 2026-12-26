namespace SteambirdsShared;

// The quests.json created by the first Pilot's Pub release lacks "campaignLocksPub" (the server reads a missing key as false, the default).
// The launcher's Server > Quests page only shows the keys a file has, so the key is written into the host's file with its comment and
// its default value (NetworkFileKeys.AddMissing). Compiled into the server (at startup) and the launcher (when the Quests page is built).
public static class QuestFileKeys
{
    public const string Snippet =
@"{
  ""questsEnabled"": true,

  // The tutorial chain (missions tut_01 to tut_05, docs\tutorial-campaign.md). The original opened the Pub's quests and the
  // bounties only after the fifth mission. true = like the original; false = they open after the first one.
  ""campaignLocksPub"": false
}";

    public static void Apply(string path, Action<string, string>? log)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        NetworkFileKeys.AddMissing(path, Snippet, log, "QUESTS");
    }
}
