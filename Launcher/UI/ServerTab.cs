using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Server" tab: hosts the server of this PC for this PC and for players of other PCs,
// and edits its config files, its network settings (network.json) and the accounts of the players.
// The pages are grouped in a side navigation: what the server prints (Monitor), how the game is tuned (Game rules),
// what drops and what it costs (Loot and economy), who plays (Players), what is played on (World) and how others join (Connection).
// Settings pages are split into titled parts (SettingsSection.Part), so a page of a dozen switches reads as a few small groups.
// Features the server does not have yet (map preview...) are shown grayed out until they exist.
// Folders and files are opened from the Settings tab.
internal sealed partial class ServerTab : UserControl
{
    private readonly LauncherContext context;
    private readonly ThemedButton startButton;
    private readonly ThemedButton stopButton;
    private readonly ThemedButton restartButton;
    private readonly StatusPill statePill;
    private readonly Label portsLabel;
    private readonly System.Windows.Forms.Timer clock;
    private readonly Card headerCard;
    private readonly Control headerButtons;
    private readonly NavPages sideNav;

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
        headerButtons = buttons;
        ThemedButton helpButton = Ui.Quiet(L.T("Help (F1)"), (_, _) => ShowHelp("tutorial"));
        tip.SetToolTip(helpButton, L.T("The guide to the Server tab: your first server, step by step. F1 opens the page of what is on screen."));
        helpButton.Anchor = AnchorStyles.Right;
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 2 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(buttons, 0, 0);
        top.Controls.Add(statePill, 1, 0);
        top.Controls.Add(helpButton, 2, 0);
        top.Controls.Add(portsLabel, 0, 1);
        top.SetColumnSpan(portsLabel, 3);
        var header = new Card
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ContentPadding = new Padding(12, 8, 14, 8),
            Margin = Padding.Empty
        };
        header.Controls.Add(top);
        headerCard = header;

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
        var commands = new CommandBrowser(commandRow.PutCommand, commandRow.PutChoice) { Dock = DockStyle.Fill };
        var consoleSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = LogicalToDeviceUnits(5),
            // A new SplitContainer is 150 x 100 px: on a scaled screen the minimum sizes below do not fit in it and throw.
            Size = new Size(LogicalToDeviceUnits(1000), LogicalToDeviceUnits(1000)),
            Panel1MinSize = LogicalToDeviceUnits(120),
            Panel2MinSize = LogicalToDeviceUnits(220)
        };
        consoleSplit.Panel1.Controls.Add(Ui.Framed(console));
        consoleSplit.Panel2.Controls.Add(commands);
        LayoutMemory.Bind(consoleSplit, "server.console", 360, fromEnd: true);
        HelpIds.Mark(consoleSplit.Panel1, "log");
        HelpIds.Mark(commands, "commands");
        HelpIds.Mark(commandRow, "bar");
        var consolePage = new Panel { Dock = DockStyle.Fill };
        consolePage.Controls.Add(consoleSplit);
        consolePage.Controls.Add(commandRow);

        // ------------------------------------------------------------ game rules
        // The keys the New account defaults page owns are left out here; a key a newer server adds lands in the last part by itself.
        string[] progressionParts = { "planeXpMultiplier", "pilotXpMultiplier", "capXpPerKill", "permadeath", "deathPilotXpBonus",
            "deathItemWear", "deathWearCargo", "deathUpgradeReduction", "deathUpgradeRounding", "unlockAllClasses", "unlockClassesByLevel", "skillLoadoutSlots", "hangarSlots", "validateSkills", "killSkillTrigger",
            "postFightDetails", "randomPortrait", "careerRewards", "events", "startingPilotLevel", "startingUnlocks" };
        Func<Control> progressionPage = () =>
        {
            // The keys an older progression.json lacks are written into it (with their comments), so they show up here.
            SteambirdsShared.ProgressionFileKeys.Apply(LauncherPaths.ServerFile("progression.json"), null);
            const string file = "progression.json";
            return new SettingsPage(tip,
                L.T("Pilot, planes and skills (progression.json). Can be changed with the server running: it reads the file again by itself."),
                SettingsSection.Part(L.T("Experience"), file, new[] { "planeXpMultiplier", "pilotXpMultiplier", "capXpPerKill" }),
                SettingsSection.Part(L.T("When a plane goes down"), file,
                    new[] { "permadeath", "deathPilotXpBonus", "deathItemWear", "deathWearCargo", "deathUpgradeReduction", "deathUpgradeRounding" }),
                SettingsSection.Part(L.T("Classes, skills and hangar"), file,
                    new[] { "unlockAllClasses", "unlockClassesByLevel", "skillLoadoutSlots", "hangarSlots", "validateSkills", "killSkillTrigger" }),
                SettingsSection.Part(L.T("After the fight and portraits"), file, new[] { "postFightDetails", "randomPortrait" }),
                SettingsSection.Part(L.T("Rewards and events"), file, new[] { "careerRewards", "events" }),
                SettingsSection.Rest(L.T("Other"), file, progressionParts))
                // What a crash costs a plane that comes back to the hangar means nothing while a plane that goes down is lost for good.
                .HideWhen("deathItemWear", v => v.Bool("permadeath", file, false))
                .HideWhen("deathWearCargo", v => v.Bool("permadeath", file, false) || !v.Bool("deathItemWear", file, false))
                .HideWhen("deathUpgradeReduction", v => v.Bool("permadeath", file, false))
                .HideWhen("deathUpgradeRounding", v => v.Bool("permadeath", file, false) || v.Number("deathUpgradeReduction", file, 0) <= 0);
        };

        // Loot and what a plane keeps when it falls. The starting money, ingredients and items belong to New account defaults and the
        // dungeon loot difficulty to Enemies and difficulty.
        string[] itemParts = { "lootEnabled", "lootRolls", "normalLootTable", "bossLootTable", "useGameUnitLoot", "extraLootTables", "bossMinionLoot", "lootBagLifetime",
            "sharedCargoForAllPlanes", "extraCargoSlots", "extraStorageSlots", "keepCargoOnDeath", "keepEquippedOnDeath",
            "deathSalvageRandomEquipment", "degradeSalvagedItems", "mulchOnTrash", "reforgeEnabled",
            "startingCurrencies", "startingIngredients", "startingStorageItems", "dungeonDifficulty" };
        Func<Control> itemsPage = () =>
        {
            var page = new SettingsPage(tip,
            L.T("Loot, cargo, storage, reforge and what is lost when a plane goes down (items.json). The loot tables are in server\\loot_tables. Can be changed with the server running."),
            SettingsSection.Part(L.T("Loot drops"), "items.json",
                new[] { "lootEnabled", "lootRolls", "normalLootTable", "bossLootTable", "useGameUnitLoot", "extraLootTables", "bossMinionLoot", "lootBagLifetime" }),
            SettingsSection.Part(L.T("Cargo and storage"), "items.json", new[] { "sharedCargoForAllPlanes", "extraCargoSlots", "extraStorageSlots" }),
            SettingsSection.Part(L.T("What is kept when a plane goes down"), "items.json",
                new[] { "keepCargoOnDeath", "keepEquippedOnDeath", "deathSalvageRandomEquipment", "degradeSalvagedItems" }),
            SettingsSection.Part(L.T("Workshop"), "items.json", new[] { "mulchOnTrash", "reforgeEnabled" }),
            SettingsSection.Rest(L.T("Other"), "items.json", itemParts));
            page.AddToolbarButton(L.T("Edit loot tables"), (_, _) => Ui.OpenFolder(FindForm(), LauncherPaths.ServerFile("loot_tables")));
            // The items that are saved when a plane goes down lose condition only if a plane that goes down is lost (progression.json
            // permadeath) and some of its items are saved: with all of them lost there is nothing to wear.
            page.HideWhen("degradeSalvagedItems", v => !v.Bool("permadeath", "progression.json", true)
                || v.Bool("keepEquippedOnDeath", "items.json", false) || v.Number("deathSalvageRandomEquipment", "items.json", 0) <= 0);
            return page;
        };

        Func<Control> difficultyPage = () => new SettingsPage(tip,
            L.T("Enemy health and loot difficulty. The enemies of each dungeon also have their own health multiplier, in the Maps and dungeons page. The enemy types and encounters of the tutorial and the Nexus are in enemies.json (Settings tab, Folders and files)."),
            new SettingsSection(L.T("Enemies"), "enemies.json", SettingsSection.Only("globalHealthMultiplier", "chatWarnings", "mountSync", "elementalSusceptibility", "wallCollision")),
            new SettingsSection(L.T("Dungeon loot"), "items.json", SettingsSection.Only("dungeonDifficulty")));

        // ------------------------------------------------------------ pages in the side navigation
        var nav = new NavPages { Dock = DockStyle.Fill };
        sideNav = nav;
        // The key of a page is the id of its help topic and the name "show:server/<key>" links use.
        void Page(string key, string title, Func<Control> make, string icon)
        {
            pageKeys.Add(key);
            nav.AddPage(title, make, icon);
        }
        nav.AddGroup(L.T("Monitor"));
        pageKeys.Add("console");
        nav.AddPage(L.T("Console"), Pad(consolePage), Icons.Console);
        Page("chat", L.T("Chat"), () => Pad(new ChatPage(context)), Icons.Chat);
        Page("reports", L.T("Abuse reports"), () => Pad(new AbuseReportsPage(context)), Icons.Report);
        Page("deaths", L.T("Deaths"), () => Pad(new DeathsPage(context)), Icons.Clips);
        nav.AddGroup(L.T("Game rules"));
        Page("progression", L.T("Progression"), () => Pad(progressionPage()), Icons.Progression);
        Page("enemies", L.T("Enemies and difficulty"), () => Pad(difficultyPage()), Icons.Enemies);
        Page("quests", L.T("Quests"), () => Pad(QuestsPage.Create(tip)), Icons.Report);
        nav.AddGroup(L.T("Loot and economy"));
        Page("items", L.T("Items and loot"), () => Pad(itemsPage()), Icons.Items);
        Page("store", L.T("Store"), () => Pad(new StorePage(context)), Icons.Store);
        Page("crafting", L.T("Crafting"), () => Pad(new CraftingPage(context)), Icons.Crafting);
        Page("codes", L.T("Redeem codes"), () => Pad(new RedeemCodesPage(context)), Icons.Codes);
        nav.AddGroup(L.T("Players"));
        Page("accounts", L.T("Accounts"), () => Pad(new AccountsPage(context)), Icons.Account);
        Page("newaccounts", L.T("New account defaults"), () => Pad(new NewAccountsPage(context)), Icons.NewAccount);
        Page("social", L.T("Social"), () => Pad(new SocialPage(context)), Icons.Friends);
        nav.AddGroup(L.T("World"));
        Page("maps", L.T("Maps and dungeons"), () => Pad(new MapsPage(context)), Icons.Maps);
        Page("world", L.T("Open world"), () => Pad(new WorldPage(context)), Icons.World);
        nav.AddGroup(L.T("Connection"));
        Page("network", L.T("Network and multiplayer"), () => Pad(new NetworkPage(context)), Icons.Network);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
        body.Controls.Add(nav);

        Controls.Add(body);
        Controls.Add(header);
        HelpBanner.Add(this, header, "server", () => ShowHelp("tutorial"));

        context.ServerStateChanged += UpdateState;
        clock = new System.Windows.Forms.Timer { Interval = 1000 };
        // Only while the tab is on screen: the header reads network.json and asks Windows for the open ports.
        clock.Tick += (_, _) =>
        {
            if (Visible) UpdateState();
        };
        VisibleChanged += (_, _) =>
        {
            if (Visible) UpdateState();
        };
        clock.Start();
        UpdateState();
        HelpHosts.Register(HelpKey, this);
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
