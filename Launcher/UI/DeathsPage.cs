using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Deaths" page of the Server tab: what happened when a plane was destroyed on this server, in two tabs.
//  - Death clips (DeathClipsPage.cs): the GIF of every death of every player, with when, where and the plane.
//  - Discord (DiscordFeedPage.cs): post every death to a Discord channel, with the GIF when there is one and as text when there is not.
internal sealed class DeathsPage : UserControl
{
    public DeathsPage(LauncherContext context)
    {
        var clipsTab = HelpIds.Mark(new TabPage(L.T("Death clips")) { Padding = new Padding(2, 14, 2, 4) }, "clips");
        clipsTab.Controls.Add(new DeathClipsPage(context) { Dock = DockStyle.Fill });

        var discordTab = HelpIds.Mark(new TabPage(L.T("Discord")) { Padding = new Padding(2, 14, 2, 4) }, "discord");
        discordTab.Controls.Add(new DiscordFeedPage(context) { Dock = DockStyle.Fill });

        var tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange(new[] { clipsTab, discordTab });
        tabs.SetIcon(clipsTab, Icons.Clips);
        tabs.SetIcon(discordTab, Icons.Chat);
        Controls.Add(tabs);
    }
}
