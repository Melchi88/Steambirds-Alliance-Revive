using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Friends and flocks" tab of the Server tab: the flocks of this host with their members (flocks.json, read only: the players manage
// them in the game's Flock Hall) and the settings of the social features (social.json: friends, flocks, teleport to players).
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

        flocks = Ui.Grid((L.T("Flock"), 130), (L.T("Founder"), 110), (L.T("Members"), 65), (L.T("Waiting"), 60), (L.T("Joining"), 100), (L.T("Created"), 120));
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

        var settings = new SettingsPage(tip,
            L.T("Friends, flocks and teleport to players (social.json). The server reads the file again by itself, also while it is running. " +
                "A number at 0 or -1 uses the game's own value."),
            new SettingsSection(L.T("Friends and flocks"), "social.json", SettingsSection.AllExcept()));

        var tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(TabOf(L.T("Flocks"), listPage));
        tabs.TabPages.Add(TabOf(L.T("Social settings"), settings));
        tabs.TabPages.Add(TabOf(L.T("Codes and reports"), BuildFilesPage(tip)));
        Controls.Add(tabs);

        clock = new System.Windows.Forms.Timer { Interval = 3000 };
        clock.Tick += (_, _) => Reload(false);
        clock.Start();
        Reload(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) clock.Dispose();
        base.Dispose(disposing);
    }

    // The files the host reads or gets from the players: redeem codes (the Options menu of the game) and abuse reports (the friend list).
    private Control BuildFilesPage(ToolTip tip)
    {
        Label codesNote = Ui.Wrapping(L.T("Redeem codes: the host makes them in redeem-codes.json (code, rewards, how many uses, dates). The server reads the file again by itself. " +
            "How many times each code was used is kept in redeemed-codes.json. Players type a code in the Options menu of the game or with /redeem CODE."), 700, gray: false);
        Control codes = FileButton(tip, L.T("Open redeem-codes.json"), "redeem-codes.json",
            L.T("redeem-codes.json does not exist yet: start the server once and it creates the file with an example."),
            L.T("Opens the file where the host makes the redeem codes."));
        Control used = FileButton(tip, L.T("Open redeemed-codes.json"), "redeemed-codes.json",
            L.T("redeemed-codes.json does not exist yet: it is created when the first code is used."),
            L.T("Opens the file where the server counts the uses of each code. Change it only with the server stopped."));

        Label reportsNote = Ui.Wrapping(L.T("Abuse reports: when a player reports someone from the friend list, the game sends the report to the host of the server (the Quieter plugin does this), " +
            "and the server adds it to abuse-reports.txt with the reason, the reporter and the last chat lines."), 700, gray: false);
        Control reports = FileButton(tip, L.T("Open abuse-reports.txt"), "abuse-reports.txt",
            L.T("abuse-reports.txt does not exist yet: it is created when the first report arrives."),
            L.T("Opens the file where the server writes the abuse reports of its players."));

        var page = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        page.Controls.Add(codesNote);
        page.Controls.Add(Ui.WrapFlow(codes, used));
        page.Controls.Add(reportsNote);
        page.Controls.Add(Ui.WrapFlow(reports));
        return page;
    }

    private ThemedButton FileButton(ToolTip tip, string text, string fileName, string missing, string help)
    {
        ThemedButton button = Ui.Button(text, (_, _) =>
        {
            string path = LauncherPaths.ServerFile(fileName);
            if (File.Exists(path)) Ui.OpenFile(FindForm(), path);
            else Ui.ShowInfo(FindForm(), missing);
        });
        tip.SetToolTip(button, help);
        return button;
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
