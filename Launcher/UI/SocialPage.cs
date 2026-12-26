using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Social" page of the Server tab: the flocks of this host with their members (flocks.json, read only: the players manage
// them in the game's Flock Hall) and the settings of the social features (social.json: friends, flocks, trading, sale stalls, teleport to players).
internal sealed class SocialPage : UserControl
{
    private readonly ListView flocks;
    private readonly ListView members;
    private readonly Label summary;
    private readonly System.Windows.Forms.Timer clock;
    private DateTime stamp = DateTime.MinValue;
    private List<FlockData> data = new List<FlockData>();

    public SocialPage(LauncherContext context)
    {
        ToolTip tip = context.ToolTip;

        summary = Ui.Note("");
        summary.Dock = DockStyle.Top;
        summary.AutoSize = true;

        flocks = Ui.Grid((L.T("Flock"), 130), (L.T("Founder"), 110), (L.T("Members"), 85), (L.T("Waiting"), 80), (L.T("Joining"), 100), (L.T("Created"), 120));
        flocks.Dock = DockStyle.Fill;
        flocks.SelectedIndexChanged += (_, _) => ShowMembers();

        members = Ui.Grid((L.T("Player"), 130), (L.T("Role"), 90), (L.T("Status"), 90), (L.T("Joined"), 120), (L.T("Last seen"), 120));
        members.Dock = DockStyle.Fill;

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 160 };
        Label flocksTitle = Ui.Bold(L.T("Flocks of this server"));
        flocksTitle.Dock = DockStyle.Top;
        Label membersTitle = Ui.Bold(L.T("Members of the selected flock"));
        membersTitle.Dock = DockStyle.Top;
        split.Panel1.Controls.Add(flocks);
        split.Panel1.Controls.Add(flocksTitle);
        split.Panel2.Controls.Add(members);
        split.Panel2.Controls.Add(membersTitle);

        var openFolder = Ui.Button(L.T("Show flocks.json"), (_, _) =>
        {
            if (File.Exists(FlockData.FilePath)) Ui.OpenFile(FindForm(), FlockData.FilePath);
            else Ui.ShowInfo(FindForm(), L.T("flocks.json does not exist yet: it is created when the first flock is made in the game."));
        });
        tip.SetToolTip(openFolder, L.T("Opens the file where the server keeps the flocks. Change it only with the server stopped."));
        var top = Ui.WrapFlow(openFolder);
        top.Dock = DockStyle.Top;

        var listPage = new Panel { Dock = DockStyle.Fill };
        listPage.Controls.Add(split);
        listPage.Controls.Add(summary);
        listPage.Controls.Add(top);

        string[] friends = { "friendsEnabled", "maxFriends" };
        string[] flocksPart = { "flocksEnabled", "requireFounderToken", "maxMembers", "maxFlocksPerPlayer", "rejoinSeconds", "rejoinAfterJoins", "autoBanMutes", "inactiveSeconds",
            "nearbyMateXpBonus", "nearbyMateRadius", "nearbyMateXpCap", "mateKillXpShare", "mateKillXpRadius", "zombieFlockMode" };
        string[] trading = { "tradeEnabled", "tradeTaxes", "tradeTokens", "tradeTokensAtStart", "tradeTokenSeconds", "stallsEnabled", "stallRadius", "stallAutoTrade" };
        string[] teleport = { "toPlayersInWorld", "joinPlayerServers", "spawnNearTarget", "arrivalDistance" };
        string[] chat = { "chatRateLimit", "chatRateFactor", "chatRateWarn" };
        string[] squads = { "squadMode", "squadGrouping", "squadAroundDistance", "squadFlocksStayTogether", "squadCheckSeconds", "squadLeaderByXp", "squadLeaderPickSeconds" };
        string[] squadPower = { "squadPowerDamage", "squadPowerArmor", "squadPowerCapByTier", "squadPowerNerfByTier", "squadPowerBuffTierBump",
            "squadPowerNerfTierBump", "squadPowerMaxDistance", "squadPowerSolo" };
        // The keys an older social.json lacks are written into it (with their comments), so they show up here.
        SteambirdsShared.SocialFileKeys.Apply(LauncherPaths.ServerFile("social.json"), null);
        var settings = new SettingsPage(tip,
            L.T("Friends, flocks, trading, sale stalls, chat and teleport to players (social.json). The server reads the file again by itself, also while it is running. " +
                "A number at 0 or -1 uses the game's own value."),
            SettingsSection.Part(L.T("Friends"), "social.json", friends),
            SettingsSection.Part(L.T("Flocks"), "social.json", flocksPart),
            SettingsSection.Part(L.T("Trading and sale stalls"), "social.json", trading),
            SettingsSection.Part(L.T("Chat"), "social.json", chat),
            SettingsSection.Part(L.T("Teleport and Join Server"), "social.json", teleport),
            SettingsSection.Part(L.T("Squads"), "social.json", squads),
            SettingsSection.Part(L.T("Squad power levels"), "social.json", squadPower),
            SettingsSection.Rest(L.T("Other"), "social.json",
                friends.Concat(flocksPart).Concat(trading).Concat(chat).Concat(teleport).Concat(squads).Concat(squadPower)));
        // A squad setting that changes nothing under the others is not shown: no squads at all, the room grouping that has no distance
        // and no flocks, the power levels while the mode is not "full", and the limits of a half that is switched off.
        const string social = "social.json";
        settings.HideWhen("squadGrouping", v => v.Text("squadMode", social, "grouping") == "off")
            .HideWhen("squadAroundDistance", v => v.Text("squadMode", social, "grouping") == "off" || v.Text("squadGrouping", social, "room") != "original")
            .HideWhen("squadFlocksStayTogether", v => v.Text("squadMode", social, "grouping") == "off" || v.Text("squadGrouping", social, "room") != "original")
            .HideWhen("squadCheckSeconds", v => v.Text("squadMode", social, "grouping") == "off")
            .HideWhen("squadLeaderByXp", v => v.Text("squadMode", social, "grouping") == "off")
            .HideWhen("squadLeaderPickSeconds", v => v.Text("squadMode", social, "grouping") == "off")
            .HideWhen("squadPowerDamage", v => v.Text("squadMode", social, "grouping") != "full")
            .HideWhen("squadPowerArmor", v => v.Text("squadMode", social, "grouping") != "full")
            .HideWhen("squadPowerCapByTier", v => v.Text("squadMode", social, "grouping") != "full")
            .HideWhen("squadPowerNerfByTier", v => v.Text("squadMode", social, "grouping") != "full" || !v.Bool("squadPowerDamage", social, true))
            .HideWhen("squadPowerBuffTierBump", v => v.Text("squadMode", social, "grouping") != "full" || !v.Bool("squadPowerCapByTier", social, true))
            .HideWhen("squadPowerNerfTierBump", v => v.Text("squadMode", social, "grouping") != "full" || !v.Bool("squadPowerNerfByTier", social, true)
                || !v.Bool("squadPowerDamage", social, true))
            .HideWhen("squadPowerMaxDistance", v => v.Text("squadMode", social, "grouping") != "full")
            .HideWhen("squadPowerSolo", v => v.Text("squadMode", social, "grouping") != "full");

        var tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Flocks"), listPage), "flocks"));
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Settings"), settings), "settings"));
        Controls.Add(tabs);

        clock = new System.Windows.Forms.Timer { Interval = 3000 };
        clock.Tick += (_, _) =>
        {
            if (Visible) Reload(false);
        };
        VisibleChanged += (_, _) =>
        {
            if (Visible) Reload(false);
        };
        clock.Start();
        Reload(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) clock.Dispose();
        base.Dispose(disposing);
    }

    private static TabPage TabOf(string title, Control content)
    {
        var page = new TabPage(title) { Padding = new Padding(6) };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        return page;
    }

    private static string When(long unixSeconds) =>
        unixSeconds <= 0 ? "" : DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime.ToString("yyyy-MM-dd HH:mm");

    private static string JoinMode(int mode) => mode switch
    {
        1 => L.T("Rank 100+"),
        2 => L.T("Invite only"),
        _ => L.T("Open for all")
    };

    private void Reload(bool force)
    {
        DateTime now = FlockData.Stamp();
        if (!force && now == stamp) return;
        stamp = now;
        data = FlockData.Load();

        string? selected = flocks.SelectedItems.Count > 0 ? flocks.SelectedItems[0].Tag as string : null;
        flocks.BeginUpdate();
        flocks.Items.Clear();
        foreach (FlockData flock in data.OrderByDescending(f => f.MemberCount).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
        {
            var item = new ListViewItem(flock.Name) { Tag = flock.Id, Selected = flock.Id == selected };
            item.SubItems.Add(flock.FounderName);
            item.SubItems.Add(flock.MemberCount.ToString());
            item.SubItems.Add(flock.PendingCount.ToString());
            item.SubItems.Add(JoinMode(flock.InviteMode));
            item.SubItems.Add(When(flock.Created));
            flocks.Items.Add(item);
        }
        flocks.EndUpdate();

        Ui.SetStatus(summary, data.Count == 0
            ? L.T("No flocks yet. Players create them in the Flock Hall of the Rebel City (they need a flock founder token).")
            : L.F("{0} flock(s), {1} member(s) in total.", data.Count, data.Sum(f => f.MemberCount)),
            TextRole.Normal);
        ShowMembers();
    }

    private void ShowMembers()
    {
        string? id = flocks.SelectedItems.Count > 0 ? flocks.SelectedItems[0].Tag as string : null;
        FlockData? flock = data.FirstOrDefault(f => f.Id == id);
        members.BeginUpdate();
        members.Items.Clear();
        if (flock != null)
        {
            foreach (FlockMemberData m in flock.Members.OrderByDescending(x => x.Founder).ThenByDescending(x => x.Role == 2).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var item = new ListViewItem(m.Name);
                item.SubItems.Add(L.T(m.RoleName));
                item.SubItems.Add(m.Banned ? L.T("Banned") : m.Pending ? L.T("Waiting") : L.T("Member"));
                item.SubItems.Add(When(m.JoinedAt));
                item.SubItems.Add(When(m.ActiveAt));
                members.Items.Add(item);
            }
        }
        members.EndUpdate();
    }
}
