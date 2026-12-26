using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The helps of the editors and of the Server and Client tabs by key, so a link of one can open a page of another.
internal static class HelpLibrary
{
    public static (string Title, IReadOnlyList<HelpTopic> Topics)? For(string key) => key switch
    {
        "map" => (L.T("Help: Map editor"), Editor.MapEditorHelp.Topics),
        "rooms" => (L.T("Help: Room editor"), RoomEditorHelp.Topics),
        "ai" => (L.T("Help: Enemy AI editor"), EnemyAi.AiHelp.Topics),
        "formation" => (L.T("Help: Formation editor"), EnemyAi.FormationHelp.Topics),
        "units" => (L.T("Help: Units"), UnitOriginsHelp.Topics),
        "server" => (L.T("Help: Server"), ServerHelp.Topics),
        "client" => (L.T("Help: Client"), ClientHelp.Topics),
        _ => null
    };

    public static int IndexOf(IReadOnlyList<HelpTopic> topics, string id)
    {
        for (int i = 0; i < topics.Count; i++)
            if (string.Equals(topics[i].Id, id, StringComparison.Ordinal)) return i;
        return -1;
    }

    // Opens the help of "key" on the topic with this id (its first page when there is no such topic).
    public static void Show(IWin32Window owner, string key, string id = "")
    {
        if (For(key) is not { } help) return;
        HelpWindow.ShowFor(owner, key, help.Title, help.Topics, Math.Max(0, IndexOf(help.Topics, id)));
    }
}
