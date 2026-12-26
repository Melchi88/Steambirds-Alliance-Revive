using System.Collections.Concurrent;
using Lidgren.Network;

// The versions of the Training Grounds. The client asks for one by its terrain (ServerSendMeToTutorial): the basic training of the
// plane's class (walker, or the planes), and, from Rebel City, the second one of a class flown for the first time. The server plays
// the map of that version (maps\tutorial_*.json); the walker's basic one is the map the host picks (dungeons.json "tutorialMap").
public static partial class Tutorial
{
    private const string WalkerSecond = "DungeonTutorialWalker2";
    private const string Plane = "DungeonTutorial";
    private const string PlaneSecond = "DungeonTutorial2";

    private static readonly string[] versions = { DungeonName, WalkerSecond, Plane, PlaneSecond };

    // What each account was last sent to (the Nexus keeps it; the tutorial server and the way out read it).
    private static readonly ConcurrentDictionary<string, string> requested = new ConcurrentDictionary<string, string>();

    // Needs the account scope. An unknown name is the walker's basic training.
    public static void Request(string? dungeon)
    {
        string version = versions.FirstOrDefault(v => v.Equals((dungeon ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? DungeonName;
        requested[Accounts.AccountIdText] = version;
    }

    // Needs the account scope.
    public static string Requested() => requested.TryGetValue(Accounts.AccountIdText, out string? version) ? version : DungeonName;

    // The basic trainings lead to the first mission.
    public static bool IsBasic(string dungeon) => dungeon == DungeonName || dungeon == Plane;

    private static string MapIdOf(string dungeon) => dungeon switch
    {
        WalkerSecond => "tutorial_walker2",
        Plane => "tutorial_air",
        PlaneSecond => "tutorial_air2",
        _ => DungeonCatalog.TutorialMapId
    };

    // One ClientMapInfo per terrain, with the signs of that version's map. A broken map of another version only takes that one down.
    private static void RegisterVersions(Action<string, string> log)
    {
        foreach (string version in versions)
        {
            string dungeon = version;
            MapInfo.RegisterMap(dungeon, original => BuildMapInfo(dungeon, original));
            MapInfo.RegisterAuthored(dungeon, () => { lock (Game.Lock) return ClientInfoMerge.Of(MapForSession(dungeon)); });
            if (dungeon == DungeonName) continue;
            try
            {
                MapForSession(dungeon);
            }
            catch (InvalidOperationException e)
            {
                log("TUTORIAL", dungeon + ": " + e.Message);
            }
        }
    }
}
