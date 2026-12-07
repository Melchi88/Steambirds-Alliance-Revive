using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Server" tab: hosts the server of this PC for this PC and for players of other PCs,
// and edits its config files, its network settings (network.json) and the accounts of the players.
// The pages are grouped in a side navigation: what the server prints (Monitor), how the game is tuned (Game rules),
// what drops and what it costs (Loot and economy), who plays (Players), what is played on (World) and how others join (Connection).
// Settings pages are split into titled parts (SettingsSection.Part), so a page of a dozen switches reads as a few small groups.
// Features the server does not have yet (map preview...) are shown grayed out until they exist.
// Folders and files are opened from the Settings tab.
internal sealed class ServerTab : UserControl
{
    private readonly LauncherContext context;
    private readonly ThemedButton startButton;
    private readonly ThemedButton stopButton;
    private readonly ThemedButton restartButton;
    private readonly StatusPill statePill;
    private readonly Label portsLabel;
    private readonly System.Windows.Forms.Timer clock;

    public ServerTab(LauncherContext context)
    {
        this.context = context;
        ToolTip tip = context.ToolTip;
        Padding = new Padding(12, 10, 12, 0);

        // ------------------------------------------------------------ header
        startButton = Ui.Primary(L.T("Start server"), (_, _) => context.StartServer());
        stopButton = Ui.Button(L.T("Stop"), (_, _) => context.StopServer());
        restartButton = Ui.Button(L.T("Restart"), (_, _) => context.RestartServer());
        statePill = new StatusPill { Anchor = AnchorStyles.Right };
        portsLabel = Ui.Note("");
        portsLabel.Margin = new Padding(3, 2, 3, 0);

        FlowLayoutPanel buttons = Ui.Flow(startButton, stopButton, restartButton);
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 2 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(buttons, 0, 0);
        top.Controls.Add(statePill, 1, 0);
        top.Controls.Add(portsLabel, 0, 1);
        top.SetColumnSpan(portsLabel, 2);
        var header = new Card
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ContentPadding = new Padding(12, 8, 14, 8),
            Margin = Padding.Empty
        };
        header.Controls.Add(top);

        // ------------------------------------------------------------ console page
        var console = new ConsoleView(context.ServerConsole) { Dock = DockStyle.Fill };
        console.AddInfoToggle(context.Settings.ShowServerInfoLines, tip, on =>
        {
            context.Settings.ShowServerInfoLines = on;
            context.SaveSettings();
        });
        // The report is about what the console shows (server output and game logs): its button lives beside Clear and Copy all.
        ThemedButton reportButton = Ui.Button(L.T("Write report now"), (_, _) => context.WriteReport());
        tip.SetToolTip(reportButton, L.T("Writes logs\\server-report.txt (server output, game logs, account.json and the .txt files of BepInEx)."));
        console.Toolbar.Controls.Add(reportButton);
        // Commands of the server, run as the player the host picks (ConsoleCommandBar, Server\Admin\ConsoleCommands.cs).
        var commandRow = new ConsoleCommandBar(context) { Dock = DockStyle.Bottom };
        var consolePage = new Panel { Dock = DockStyle.Fill };
        consolePage.Controls.Add(Ui.Framed(console));
        consolePage.Controls.Add(commandRow);

        // ------------------------------------------------------------ game rules
        // The keys the New account defaults page owns are left out here; a key a newer server adds lands in the last part by itself.
        string[] progressionParts = { "planeXpMultiplier", "pilotXpMultiplier", "capXpPerKill", "permadeath", "deathPilotXpBonus",
            "unlockAllClasses", "unlockClassesByLevel", "skillLoadoutSlots", "hangarSlots", "validateSkills", "killSkillTrigger",
            "postFightDetails", "randomPortrait", "careerRewards", "events", "startingPilotLevel", "startingUnlocks" };
        var progressionPage = new SettingsPage(tip,
            L.T("Pilot, planes and skills (progression.json). Can be changed with the server running: it reads the file again by itself."),
            SettingsSection.Part(L.T("Experience"), "progression.json", new[] { "planeXpMultiplier", "pilotXpMultiplier", "capXpPerKill" }),
            SettingsSection.Part(L.T("When a plane goes down"), "progression.json", new[] { "permadeath", "deathPilotXpBonus" }),
            SettingsSection.Part(L.T("Classes, skills and hangar"), "progression.json",
                new[] { "unlockAllClasses", "unlockClassesByLevel", "skillLoadoutSlots", "hangarSlots", "validateSkills", "killSkillTrigger" }),
            SettingsSection.Part(L.T("After the fight and portraits"), "progression.json", new[] { "postFightDetails", "randomPortrait" }),
            SettingsSection.Part(L.T("Rewards and events"), "progression.json", new[] { "careerRewards", "events" }),
            SettingsSection.Rest(L.T("Other"), "progression.json", progressionParts));

        // Loot and what a plane keeps when it falls. The starting money, ingredients and items belong to New account defaults and the
        // dungeon loot difficulty to Enemies and difficulty.
        string[] itemParts = { "lootEnabled", "lootRolls", "normalLootTable", "bossLootTable", "useGameUnitLoot", "extraLootTables", "lootBagLifetime",
            "sharedCargoForAllPlanes", "extraCargoSlots", "extraStorageSlots", "keepCargoOnDeath", "keepEquippedOnDeath",
            "deathSalvageRandomEquipment", "degradeSalvagedItems", "mulchOnTrash", "reforgeEnabled",
            "startingCurrencies", "startingIngredients", "startingStorageItems", "dungeonDifficulty" };
        var itemsPage = new SettingsPage(tip,
            L.T("Loot, cargo, storage, reforge and what is lost when a plane goes down (items.json). The loot tables are in server\\loot_tables. Can be changed with the server running."),
            SettingsSection.Part(L.T("Loot drops"), "items.json",
                new[] { "lootEnabled", "lootRolls", "normalLootTable", "bossLootTable", "useGameUnitLoot", "extraLootTables", "lootBagLifetime" }),
            SettingsSection.Part(L.T("Cargo and storage"), "items.json", new[] { "sharedCargoForAllPlanes", "extraCargoSlots", "extraStorageSlots" }),
            SettingsSection.Part(L.T("What is kept when a plane goes down"), "items.json",
                new[] { "keepCargoOnDeath", "keepEquippedOnDeath", "deathSalvageRandomEquipment", "degradeSalvagedItems" }),
            SettingsSection.Part(L.T("Workshop"), "items.json", new[] { "mulchOnTrash", "reforgeEnabled" }),
            SettingsSection.Rest(L.T("Other"), "items.json", itemParts));
        itemsPage.AddToolbarButton(L.T("Edit loot tables"), (_, _) => Ui.OpenFolder(FindForm(), LauncherPaths.ServerFile("loot_tables")));

        var difficultyPage = new SettingsPage(tip,
            L.T("Enemy health and loot difficulty. The enemies of each dungeon also have their own health multiplier, in the Maps and dungeons page. The enemy types and encounters of the tutorial and the Nexus are in enemies.json (Settings tab, Files)."),
            new SettingsSection(L.T("Enemies"), "enemies.json", SettingsSection.Only("globalHealthMultiplier", "chatWarnings", "mountSync", "elementalSusceptibility", "wallCollision")),
            new SettingsSection(L.T("Dungeon loot"), "items.json", SettingsSection.Only("dungeonDifficulty")));

        // ------------------------------------------------------------ pages in the side navigation
        var nav = new NavPages { Dock = DockStyle.Fill };
        nav.AddGroup(L.T("Monitor"));
        nav.AddPage(L.T("Console"), Pad(consolePage), Icons.Console);
        nav.AddPage(L.T("Chat"), Pad(new ChatPage(context)), Icons.Chat);
        nav.AddPage(L.T("Abuse reports"), Pad(new AbuseReportsPage(context)), Icons.Report);
        nav.AddPage(L.T("Deaths"), Pad(new DeathsPage(context)), Icons.Clips);
        nav.AddGroup(L.T("Game rules"));
        nav.AddPage(L.T("Progression"), Pad(progressionPage), Icons.Progression);
        nav.AddPage(L.T("Enemies and difficulty"), Pad(difficultyPage), Icons.Enemies);
        nav.AddGroup(L.T("Loot and economy"));
        nav.AddPage(L.T("Items and loot"), Pad(itemsPage), Icons.Items);
        nav.AddPage(L.T("Store"), Pad(new StorePage(context)), Icons.Store);
        nav.AddPage(L.T("Redeem codes"), Pad(new RedeemCodesPage(context)), Icons.Codes);
        nav.AddGroup(L.T("Players"));
        nav.AddPage(L.T("Accounts"), Pad(new AccountsPage(context)), Icons.Account);
        nav.AddPage(L.T("New account defaults"), Pad(new NewAccountsPage(context)), Icons.NewAccount);
        nav.AddPage(L.T("Social"), Pad(new SocialPage(context)), Icons.Friends);
        nav.AddGroup(L.T("World"));
        nav.AddPage(L.T("Maps and dungeons"), Pad(new MapsPage(context)), Icons.Maps);
        nav.AddPage(L.T("Open world"), Pad(new WorldPage(context)), Icons.World);
        nav.AddGroup(L.T("Connection"));
        nav.AddPage(L.T("Network and multiplayer"), Pad(new NetworkPage(context)), Icons.Network);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
        body.Controls.Add(nav);

        Controls.Add(body);
        Controls.Add(header);

        context.ServerStateChanged += UpdateState;
        clock = new System.Windows.Forms.Timer { Interval = 1000 };
        clock.Tick += (_, _) => UpdateState();
        clock.Start();
        UpdateState();
    }

    // Space around a page, inside the side navigation.
    private static Control Pad(Control content)
    {
        var page = new Panel { Padding = new Padding(18, 4, 4, 12) };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        return page;
    }

    private void UpdateState()
    {
        ServerProcess server = context.Server;
        string text;
        TextRole role;
        switch (server.State)
        {
            case ServerState.Starting:
                text = L.T("Starting...");
                role = TextRole.Warn;
                break;
            case ServerState.Running:
                TimeSpan uptime = server.StartedAt.HasValue ? DateTime.Now - server.StartedAt.Value : TimeSpan.Zero;
                text = L.F("Running for {0}  ·  open connections: {1}", uptime.ToString(@"hh\:mm\:ss"), server.ConnectionCount);
                role = TextRole.Good;
                break;
            case ServerState.Stopping:
                text = L.T("Stopping...");
                role = TextRole.Warn;
                break;
            default:
                if (NetworkCheck.AnyServerListening())
                {
                    text = L.T("Stopped (another server is running on this PC, outside the launcher)");
                    role = TextRole.Warn;
                }
                else
                {
                    text = server.LastExitCode.HasValue && server.LastExitCode.Value != 0
                        ? L.F("Stopped (the server closed with code {0})", server.LastExitCode.Value)
                        : L.T("Stopped");
                    role = TextRole.Muted;
                }
                break;
        }

        statePill.Set(text, role);
        // One short line: which server and who can join. The ports are the tooltip of the line and the Ports part of the Network page.
        ServerNetworkFile network = ServerNetworkFile.Read();
        string ports = network.ServerName + "  ·  " +
                       (network.AllowOtherPlayers ? L.T("accepts players of other PCs") : L.T("only this PC"));
        if (portsLabel.Text != ports)
        {
            portsLabel.Text = ports;
            context.ToolTip.SetToolTip(portsLabel, network.PortsDescription);
        }
        startButton.Enabled = server.State == ServerState.Stopped;
        stopButton.Enabled = server.State == ServerState.Starting || server.State == ServerState.Running;
        restartButton.Enabled = server.State == ServerState.Running;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            context.ServerStateChanged -= UpdateState;
            clock.Stop();
            clock.Dispose();
        }
        base.Dispose(disposing);
    }
}
