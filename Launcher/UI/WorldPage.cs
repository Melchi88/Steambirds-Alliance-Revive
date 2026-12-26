using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Open world" page of the Server tab. The map, how enemies spawn and the world settings are one screen (WorldMapPage):
// the map is a square and the rest is tabs. Which enemies live in each biome is its own tab: that list is wide and does
// not change the picture.
internal sealed class WorldPage : UserControl
{
    public WorldPage(LauncherContext context)
    {
        // An older world.json has no biome-size object and no enemy density: write them in so the sliders and the Enemies tab can show them.
        SteambirdsShared.WorldFileEnsure.Apply(LauncherPaths.ServerFile("world.json"), null);

        var tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Map"), new WorldMapPage(context)), "map"));
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Enemies of each biome"), new WorldBiomeEnemiesPage(context)), "biomes"));
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Hints and events"), new WorldClientInfoPage(context)), "hints"));
        Controls.Add(tabs);
    }

    private static TabPage TabOf(string title, Control content)
    {
        var page = new TabPage(title) { Padding = new Padding(6) };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        return page;
    }
}
