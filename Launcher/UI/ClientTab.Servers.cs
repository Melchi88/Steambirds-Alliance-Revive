using System.Drawing.Drawing2D;
using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The "Servers" card of Client > Play: the list (a colored dot per row: green answers, yellow full or another game build,
// gray offline), the search toolbar and "Connect by IP". The first row is this PC; the featured servers
// (LauncherInfo.FeaturedServers) are always listed and checked over HTTP by every search (LauncherContext.SearchServersAsync).
internal sealed partial class ClientTab
{
    private ThemedListView servers = null!;
    private EllipsisLabel searchStatus = null!;
    private ThemedButton searchButton = null!;
    private ThemedTextBox ipBox = null!;
    private ThemedButton connectButton = null!;
    private ThemedButton forgetButton = null!;
    private Font? boldFont;
    private bool connecting;
    private bool updatingList;
    private bool choosing;
    private readonly Dictionary<(int Color, int Size), Bitmap> dots = new();

    private Card BuildServersCard(ToolTip tip)
    {
        servers = Ui.Grid((L.T("Server"), 250), (L.T("Players"), 80), (L.T("Ping (ms)"), 80), (L.T("Network"), 120), (L.T("Status"), 160));
        servers.ShowItemToolTips = true;
        servers.PictureColumn = 0;
        servers.PictureSize = 10;
        servers.PictureOf = (item, size) => DotOf(item.SubItems[0].Tag is TextRole role ? role : TextRole.Muted, size);
        servers.SelectedIndexChanged += (_, _) => OnServerClicked();
        servers.DoubleClick += async (_, _) => await PlayAsync();

        // ---- toolbar: search, the result of the last search, help.
        searchButton = Ui.Button(L.T("Search again"), async (_, _) => await context.SearchServersAsync());
        var autoSearch = new ThemedCheckBox
        {
            Text = L.T("Search by itself"),
            Checked = context.Settings.AutoSearch,
            Margin = new Padding(10, 6, 3, 3)
        };
        autoSearch.CheckedChanged += (_, _) =>
        {
            context.Settings.AutoSearch = autoSearch.Checked;
            context.SaveSettings();
        };
        tip.SetToolTip(autoSearch, L.T("Searches the local network and the VPNs (Radmin, Hamachi...) when the launcher opens and every minute while this tab is open."));
        searchStatus = new EllipsisLabel { Dock = DockStyle.Fill, Margin = new Padding(10, 6, 3, 3) };
        Ui.SetRole(searchStatus, TextRole.Muted);
        HelpButton serversHelp = Ui.Help(L.T("% Home **This PC** (your own server) and **the community server** are always listed. Servers of your local network and of VPNs such as Radmin VPN and Hamachi show up by themselves (**Search by itself**, or **Search again**).\n% Link A server that is not found is added with **Connect by IP**: the IP of the server PC, plus `:port` when it is not 6443. It stays in the list; **Remove from list** takes it away.\n## The dot of each row\n% Check **Green**: the server answers.\n% Warning **Yellow**: full, made for another build of the game, or your own server starting or stopping.\n% Cross **Gray**: offline, or not checked yet.\n> Click a row to choose where **PLAY** takes you (it turns bold); double-click to play there at once. **Status** also names the players online.\n{figure:client.find}\n[Finding a server in the help](#servers)"),
            L.T("Servers"));
        serversHelp.Anchor = AnchorStyles.Right;

        var toolbar = HelpIds.Mark(new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 0, 0, 8), Margin = Padding.Empty }, "search");
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.Controls.Add(Ui.Flow(searchButton, autoSearch), 0, 0);
        toolbar.Controls.Add(searchStatus, 1, 0);
        ThemedButton helpButton = Ui.Quiet(L.T("Help (F1)"), (_, _) => ShowHelp("tutorial"));
        tip.SetToolTip(helpButton, L.T("The guide to the Client tab: playing on a server, step by step. F1 opens the page of what is on screen."));
        FlowLayoutPanel helpRow = Ui.Flow(helpButton, serversHelp);
        helpRow.Anchor = AnchorStyles.Right;
        toolbar.Controls.Add(helpRow, 2, 0);

        // ---- footer: Connect by IP on the left, Remove from list on the right.
        ipBox = new ThemedTextBox { Width = 210, PlaceholderText = L.T("e.g. 26.10.20.30 or 26.10.20.30:6443"), Margin = new Padding(3, 4, 3, 3) };
        ipBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await ConnectByIpAsync();
        };
        connectButton = Ui.Button(L.T("Connect"), async (_, _) => await ConnectByIpAsync());
        forgetButton = Ui.Quiet(L.T("Remove from list"), (_, _) => ForgetSelected());
        forgetButton.Anchor = AnchorStyles.Right;
        tip.SetToolTip(ipBox, L.T("IP of the server PC (local network, Radmin, Hamachi or internet) and, when it is not 6443, the login port of the server."));
        tip.SetToolTip(forgetButton, L.T("Removes the chosen typed server. The community server comes back with Connect by IP."));

        var footer = HelpIds.Mark(new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 8, 0, 0), Margin = Padding.Empty }, "ip");
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        FlowLayoutPanel connect = Ui.Flow(Ui.Note(L.T("Connect by IP:")), ipBox, connectButton);
        connect.Anchor = AnchorStyles.Left;
        footer.Controls.Add(connect, 0, 0);
        footer.Controls.Add(forgetButton, 1, 0);

        var card = HelpIds.Mark(new Card { Title = L.T("Servers"), Dock = DockStyle.Fill }, "list");
        card.Controls.Add(HelpIds.Mark(Ui.Framed(servers), "rows"));
        card.Controls.Add(footer);
        card.Controls.Add(toolbar);
        return card;
    }

    private Font BoldFont => boldFont ??= new Font(servers.Font, FontStyle.Bold);

    private void RefreshServerButtons()
    {
        connectButton.Enabled = !connecting;
        searchButton.Enabled = !context.Searching;
    }

    // Builds the list again (after a search, a new server, a change of the chosen one).
    private void FillServers()
    {
        updatingList = true;
        servers.BeginUpdate();
        try
        {
            servers.Items.Clear();
            ServerNetworkFile local = ServerNetworkFile.Read();
            servers.Items.Add(new ListViewItem(new[] { "", "", "", L.T("this PC"), "" }) { ToolTipText = "localhost:" + local.HttpPort });

            foreach (FoundServer server in context.Servers)
            {
                string status = ServerStatusText(server);
                var item = new ListViewItem(new[]
                {
                    server.Name,
                    server.MaxPlayers > 0 && server.Answering ? server.Players + "/" + server.MaxPlayers : "",
                    server.PingMs >= 0 && server.Answering ? server.PingMs.ToString(CultureInfo.InvariantCulture) : "",
                    server.Network,
                    status
                })
                {
                    Tag = server,
                    ToolTipText = server.Address + "\n" + status
                };
                item.SubItems[0].Tag = ServerDot(server);
                servers.Items.Add(item);
            }
            UpdateThisPcRow();
            MarkTarget();
        }
        finally
        {
            servers.EndUpdate();
            updatingList = false;
        }

        string text;
        string detail = "";
        TextRole role = TextRole.Muted;
        if (context.Searching)
        {
            text = L.T("searching the local network and the VPNs...");
            role = TextRole.Warn;
        }
        else if (context.LastSearch != DateTime.MinValue)
        {
            text = L.F("{0} online · searched at {1}", context.Servers.Count(s => s.Answering), context.LastSearch.ToLocalTime().ToString("HH:mm:ss"));
            detail = L.F("Searched on: {0}", context.SearchedNetworks.Count == 0
                ? L.T("no network found")
                : string.Join(", ", context.SearchedNetworks.Select(n => n.ToString())));
        }
        else
        {
            text = L.T("not searched yet");
        }
        if (searchStatus.Text != text) searchStatus.Text = text;
        Ui.SetRole(searchStatus, role);
        context.ToolTip.SetToolTip(searchStatus, detail.Length > 0 ? text + "\n" + detail : text);
        UpdateTarget();
        RefreshServerButtons();
    }

    private string ServerStatusText(FoundServer server)
    {
        if (server.SeenAt == DateTime.MinValue)
            return context.LastSearch != DateTime.MinValue && (server.Featured || server.Manual) ? L.T("offline") : L.T("not checked yet (Search again or Connect)");
        if (!server.Answering) return L.F("not answering (last answer at {0})", server.SeenAt.ToLocalTime().ToString("HH:mm"));
        var parts = new List<string> { L.T("online") };
        if (server.MaxPlayers > 0 && server.Players >= server.MaxPlayers) parts.Add(L.T("full"));
        if (server.PlayerNames.Count > 0) parts.Add(string.Join(", ", server.PlayerNames.Take(6)) + (server.PlayerNames.Count > 6 ? "..." : ""));
        if (!server.AcceptsPlayerName) parts.Add(L.T("older server: the name comes from the account"));
        if (server.Build.Length > 0 && server.Build != LauncherInfo.ExpectedGameBuild) parts.Add(L.F("game build {0}", server.Build));
        return string.Join(" · ", parts);
    }

    // Green: answers. Yellow: answers, but full or another game build. Gray: offline or not checked.
    private static TextRole ServerDot(FoundServer server)
    {
        if (!server.Answering) return TextRole.Muted;
        bool full = server.MaxPlayers > 0 && server.Players >= server.MaxPlayers;
        bool otherBuild = server.Build.Length > 0 && server.Build != LauncherInfo.ExpectedGameBuild;
        return full || otherBuild ? TextRole.Warn : TextRole.Good;
    }

    // First row: the server of this PC (the launcher's, or one started outside it).
    private void UpdateThisPcRow()
    {
        if (servers.Items.Count == 0) return;
        ListViewItem row = servers.Items[0];
        ServerNetworkFile local = ServerNetworkFile.Read();
        FoundServer? answer = context.ThisPcAnswer;
        bool outside = !context.Server.IsActive && NetworkCheck.AnyServerListening();
        bool up = context.Server.State == ServerState.Running || outside;
        string players = up && answer != null && answer.MaxPlayers > 0 ? answer.Players + "/" + answer.MaxPlayers : "";

        string status;
        TextRole dot;
        if (context.Server.State == ServerState.Running)
        {
            status = L.F("running ({0} connection(s))", context.Server.ConnectionCount);
            dot = TextRole.Good;
        }
        else if (context.Server.State is ServerState.Starting or ServerState.Stopping)
        {
            status = context.Server.State == ServerState.Starting ? L.T("starting...") : L.T("stopping...");
            dot = TextRole.Warn;
        }
        else if (outside)
        {
            status = L.T("running outside the launcher");
            dot = TextRole.Good;
        }
        else
        {
            status = context.Settings.StartServerWithGame ? L.T("stopped (starts when you click Play)") : L.T("stopped");
            dot = TextRole.Muted;
        }

        SetCell(row, 0, L.F("This PC: {0}", local.ServerName));
        SetCell(row, 1, players);
        SetCell(row, 4, status);
        string tipText = "localhost:" + local.HttpPort + "\n" + status;
        if (row.ToolTipText != tipText) row.ToolTipText = tipText;
        if (row.SubItems[0].Tag is not TextRole old || old != dot)
        {
            row.SubItems[0].Tag = dot;
            servers.Invalidate(row.Bounds);
        }
    }

    private static void SetCell(ListViewItem row, int index, string text)
    {
        if (row.SubItems.Count > index && row.SubItems[index].Text != text) row.SubItems[index].Text = text;
    }

    // A round dot of the color of the state, centered in a square of the given size (cached per color and size).
    private Image DotOf(TextRole role, int size)
    {
        Color color = Theme.ColorOf(role);
        if (dots.TryGetValue((color.ToArgb(), size), out Bitmap? cached)) return cached;
        var bitmap = new Bitmap(size, size);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, 0.5f, 0.5f, size - 1.5f, size - 1.5f);
        }
        dots[(color.ToArgb(), size)] = bitmap;
        return bitmap;
    }

    // Bold row = the server Play joins (it is also the selected row).
    private void MarkTarget()
    {
        FoundServer? target = context.SelectedServer;
        foreach (ListViewItem item in servers.Items)
        {
            bool isTarget = item.Tag is FoundServer s ? target != null && s.Key == target.Key : target == null;
            item.Font = isTarget ? BoldFont : servers.Font;
            if (isTarget && !item.Selected) item.Selected = true;
        }
    }

    // A click on a row only marks the new choice (bold) and updates the bar: building the list again under the click
    // made the native list drop the highlight of the row just clicked.
    private void OnServerClicked()
    {
        if (updatingList || servers.SelectedItems.Count == 0) return;
        choosing = true;
        try
        {
            context.SelectServer(servers.SelectedItems[0].Tag as FoundServer);
        }
        finally
        {
            choosing = false;
        }
    }

    // ServersChanged: a search, a typed or removed server, or a choice made elsewhere builds the list again.
    private void OnServersChanged()
    {
        if (!choosing)
        {
            FillServers();
            return;
        }
        MarkTarget();
        UpdateTarget();
    }

    // Label next to Play and the "start the server of this PC" option, which is off (and grayed) for another PC.
    private void UpdateTarget()
    {
        FoundServer? target = context.SelectedServer;
        string text = target == null ? L.T("Joins: this PC") : L.F("Joins: {0} ({1})", target.Name, target.Address);
        if (targetLabel.Text != text) targetLabel.Text = text;

        bool thisPc = target == null;
        updatingCheckbox = true;
        try
        {
            if (startServerWithGame.Enabled != thisPc) startServerWithGame.Enabled = thisPc;
            bool shown = thisPc && context.Settings.StartServerWithGame;
            if (startServerWithGame.Checked != shown) startServerWithGame.Checked = shown;
        }
        finally
        {
            updatingCheckbox = false;
        }
        bool removable = target != null && (target.Manual || target.Featured);
        if (forgetButton.Enabled != removable) forgetButton.Enabled = removable;
    }

    private void ForgetSelected()
    {
        FoundServer? target = context.SelectedServer;
        if (target == null || !(target.Manual || target.Featured)) return;
        context.RemoveServer(target);
    }

    private async Task ConnectByIpAsync()
    {
        if (connecting) return;
        if (!ServerBrowser.TryParseAddress(ipBox.Text, out string host, out int port))
        {
            Ui.ShowError(FindForm(), L.T("Type the IP of the server PC, for example 26.10.20.30 (Radmin), 25.1.2.3 (Hamachi) or 192.168.0.15 (local network). Add :port when the server does not use 6443."));
            return;
        }

        connecting = true;
        RefreshStatus();
        context.ClientNotice(L.F("checking {0}:{1}...", host, port));
        try
        {
            ServerBrowser.ProbeResult result = await ServerBrowser.ProbeAsync(host, port, 5000, CancellationToken.None);
            if (result.Server == null)
            {
                context.ClientNotice(result.Error);
                Ui.ShowError(FindForm(), result.Error + "\n\n" + ConnectionHints());
                return;
            }
            FoundServer server = result.Server;
            context.AddManualServer(server);
            context.SelectServer(server);
            context.ClientNotice(L.F("server found: {0} ({1}), {2} player(s), {3} ms. Click Play to join.", server.Name, server.Address, server.Players, server.PingMs));
            ipBox.Text = "";
        }
        finally
        {
            connecting = false;
            RefreshStatus();
        }
    }

    private static string ConnectionHints() =>
        L.T("Check that:\n• the server is running on the other PC and accepts players of other PCs (Server tab > Network and multiplayer);\n• both PCs are on the same network or VPN (Radmin, Hamachi) and the VPN is connected;\n• the Windows Firewall of the server PC allows the server (Server tab > Network and multiplayer > Allow in the Windows Firewall);\n• on the internet, the router of the server forwards the ports (TCP 6443 and UDP 1111 to 1115 by default, and from 1121 for extra Nexus).");

    private void DisposeServerList()
    {
        boldFont?.Dispose();
        foreach (Bitmap dot in dots.Values) dot.Dispose();
        dots.Clear();
    }
}
