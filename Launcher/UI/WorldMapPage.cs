using System.Globalization;
using System.Text.Json;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// "World map" page of the Server tab: the open world (terrain Basic) as the server built it, with every player and dungeon carrier
// on it. The map is a square; the width that is left is three tabs (legend, how enemies spawn, world settings). Hovering a player
// shows its plane, rank, region, position and health. With the server running, the picture is world-map.json. With it closed, a
// preview is built from world.json and kept only on screen: the file that is saved is the seed (and the other settings), and the
// server builds the world again when it starts.
internal sealed class WorldMapPage : UserControl
{
    private const int MinSide = 360;

    private readonly LauncherContext context;
    private readonly WorldMapView view = new WorldMapView();
    private readonly WorldEnemiesPage enemiesPage;
    private readonly SettingsPage settingsPage;
    private readonly List<(ThemedCheckBox Box, WorldMapOverlays Flag)> overlayBoxes = new List<(ThemedCheckBox, WorldMapOverlays)>();
    private readonly Label status;
    private readonly Label rerollStatus;
    private readonly Label summary;
    private readonly FlowLayoutPanel legend;
    private readonly ListView players;
    private readonly ListView carriers;
    private readonly System.Windows.Forms.Timer clock;
    private WorldMapData? map;
    private string? mapError;
    private DateTime mapStamp = DateTime.MinValue;
    private string playersSignature = "";
    private WorldOverlaySettings overlaySettings = new WorldOverlaySettings();
    private bool settingOverlays;
    private string carriersSignature = "";

    // A picture built with the server closed. It is not written to world-map.json.
    private WorldMapData? previewMap;
    private string builtSignature = "";
    private string? previewError;
    private bool previewBusy;
    private int previewRun;
    private CancellationTokenSource? previewCancel;

    // The live data while somebody is in the world and the server keeps it fresh (null otherwise): a boss or a carrier can only be
    // asked for then, because the server creates them for the players who are in the world.
    private WorldLiveData? freshLive;
    private readonly Label actionStatus;
    private readonly System.Windows.Forms.Timer answerClock;
    private string? pendingId;
    private DateTime pendingUntil;
    private string pendingText = "";

    public WorldMapPage(LauncherContext context)
    {
        this.context = context;

        var rerollButton = Ui.Button(L.T("Reroll world"), (_, _) => Reroll());
        context.ToolTip.SetToolTip(rerollButton, L.T("Writes a new random seed in world.json. With the server closed the map shows a preview of it. The server builds that world when it starts, or at once when the world is empty."));
        rerollStatus = Ui.Note("");
        var spawnDungeon = Ui.Button(L.T("Spawn dungeon") + " ▾", null);
        spawnDungeon.Click += (_, _) => ShowDungeonMenu(spawnDungeon, null);
        context.ToolTip.SetToolTip(spawnDungeon, L.T("Opens a dungeon carrier at a random place of the open world. To choose the place, right click the map."));
        actionStatus = Ui.Note(L.T("Right click the map to spawn the boss of that biome or a dungeon carrier there."));
        HelpButton mapHelp = Ui.Help(L.T("The open world as the server built it, with the players on it. With the server stopped, it shows the last map, or a preview of a new seed.\n% Restart **Reroll world** writes a new seed: built at once when nobody is in the world.\n% Pin **Spawn dungeon** opens a carrier somewhere. **Right click** the map to choose the place, or to spawn the boss of that biome.\n% Eye The checkboxes draw the safe zone, spawn sites, reach, edge and arenas. The **Reach** circles follow the pointer.\n% Info The tabs beside the map: **Legend** (players and carriers), **Enemies**, **World settings** and **Difficulty**.\n[The open world in the help](#world)"),
            L.T("The map"));
        mapHelp.Margin = new Padding(8, 8, 3, 3);
        FlowLayoutPanel actions = HelpIds.Mark(Ui.WrapFlow(rerollButton, rerollStatus, spawnDungeon, mapHelp, actionStatus), "actions");
        actions.Dock = DockStyle.Top;
        actionStatus.Margin = new Padding(8, 7, 3, 3);
        view.MapRightClicked += OnMapRightClicked;

        // One fixed row. It does not wrap and it does not grow, so turning a layer on never pushes the map down.
        var layers = HelpIds.Mark(new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            WrapContents = false,
            AutoSize = false,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0, 4, 0, 0),
            Margin = Padding.Empty
        }, "layers");
        AddLayer(layers, L.T("Safe zone"), WorldMapOverlays.SafeZone, MapStroke.SafeZone(),
            L.T("The red dashed circle around the spawn. No spawn site is placed inside it."));
        AddLayer(layers, L.T("Spawn sites"), WorldMapOverlays.Sites, MapStroke.Sites(),
            L.T("The white dots where enemy groups spawn. The legend counts them per biome."));
        AddLayer(layers, L.T("Reach"), WorldMapOverlays.Reach, MapStroke.Spawn(),
            L.T("How far a plane reaches enemies: spawn (blue), wake (orange), freeze (light blue), view (green) and despawn (gray), and the two distances a new group or a boss keeps from a plane (violet and pink). The circles stay where the pointer last was."));
        AddLayer(layers, L.T("World edge"), WorldMapOverlays.Edge, MapStroke.Edge(),
            L.T("The edge of the world. Wall is the orange dashed ring. Nexus is the red ring."));
        AddLayer(layers, L.T("Carrier distance"), WorldMapOverlays.Carriers, MapStroke.Carriers(),
            L.T("The amber dashed ring where a dungeon carrier can appear, measured from the spawn."));
        AddLayer(layers, L.T("Arena safe zone"), WorldMapOverlays.ArenaSafe, MapStroke.ArenaSafe(),
            L.T("The pink dashed square around each boss arena. No ordinary spawn site is placed inside it. It is the arena grown by the distance of \"Safe zone around boss arenas\"."));
        ApplyOverlayChoice(context.Settings.WorldMapOverlays);

        answerClock = new System.Windows.Forms.Timer { Interval = 300 };
        answerClock.Tick += (_, _) => CheckAnswer();

        status = Ui.Note("");
        status.Dock = DockStyle.Top;
        status.AutoSize = true;

        summary = Ui.Wrapping("", 320, gray: false);
        summary.Dock = DockStyle.Top;

        legend = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 2, 0, 6) };

        players = Ui.Grid((L.T("Player"), 80), (L.T("Plane"), 80), (L.T("Lv."), 32), (L.T("Rank"), 38), (L.T("Zone"), 130));
        players.Dock = DockStyle.Fill;
        players.MultiSelect = false;
        players.SelectedIndexChanged += (_, _) =>
        {
            view.SelectedPlayer = players.SelectedItems.Count > 0 ? players.SelectedItems[0].Text : null;
            view.Invalidate();
        };
        view.PlayerClicked += name =>
        {
            foreach (ListViewItem item in players.Items) item.Selected = item.Text == name;
        };

        carriers = Ui.Grid((L.T("Dungeon carrier"), 150), (L.T("Position"), 90), (L.T("Leaves in"), 70));
        carriers.Dock = DockStyle.Bottom;
        carriers.Height = 90;

        Label playersTitle = Ui.Bold(L.T("Players in the open world"));
        playersTitle.Dock = DockStyle.Top;
        Label legendTitle = Ui.Bold(L.T("Regions"));
        legendTitle.Dock = DockStyle.Top;
        Label carriersTitle = Ui.Bold(L.T("Dungeon carriers"));
        carriersTitle.Dock = DockStyle.Bottom;

        var legendBody = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 4, 0, 0) };
        legendBody.Controls.Add(players);
        legendBody.Controls.Add(playersTitle);
        legendBody.Controls.Add(legend);
        legendBody.Controls.Add(legendTitle);
        legendBody.Controls.Add(summary);
        legendBody.Controls.Add(carriersTitle);
        legendBody.Controls.Add(carriers);

        enemiesPage = new WorldEnemiesPage(context);
        enemiesPage.DrawnChanged += ApplyLiveSettings;
        settingsPage = BuildSettings(context);
        settingsPage.Edited += ApplyLiveSettings;

        var tabs = new ThemedTabControl();
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Legend"), legendBody), "legend"));
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Enemies"), enemiesPage), "spawns"));
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("World settings"), settingsPage), "rules"));
        tabs.TabPages.Add(HelpIds.Mark(TabOf(L.T("Difficulty"), new DifficultyPanel(context, DifficultyPanel.Scope.World)), "scaling"));

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(HelpIds.Mark(view, "picture"));
        body.Controls.Add(tabs);
        body.Resize += (_, _) => LayoutMap(body, tabs);

        // Fill first; the Top controls added later sit above it. Last added is the top of the page.
        Controls.Add(body);
        Controls.Add(layers);
        Controls.Add(status);
        Controls.Add(actions);

        clock = new System.Windows.Forms.Timer { Interval = 1000 };
        clock.Tick += (_, _) =>
        {
            if (Visible) RefreshData();
        };
        clock.Start();
        VisibleChanged += (_, _) =>
        {
            if (Visible) RefreshData();
        };
        ApplyLiveSettings();
        RefreshData();
    }

    private static TabPage TabOf(string title, Control content)
    {
        var page = new TabPage(title) { Padding = new Padding(4) };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        return page;
    }

    // The map's side is the height of the row, so the picture is a square. The tabs take the width that is left.
    // A narrow window keeps the tabs wide enough for the forms and shrinks the square.
    private void LayoutMap(Panel body, Control tabs)
    {
        int w = body.ClientSize.Width;
        int h = body.ClientSize.Height;
        if (w < 40 || h < 40) return;
        int mapSide = h;
        if (w - mapSide < MinSide) mapSide = Math.Max(view.MinimumSize.Width, w - MinSide);
        mapSide = Math.Min(mapSide, h);
        int y = Math.Max(0, (h - mapSide) / 2);
        view.SetBounds(0, y, mapSide, mapSide);
        int side = mapSide + 8;
        tabs.SetBounds(side, 0, Math.Max(0, w - side), h);
    }

    private static SettingsPage BuildSettings(LauncherContext context)
    {
        string savedNote = L.T("The server builds the new world right away if nobody is in the open world. With the server closed, the map shows a preview.");
        SettingsSection generation = SettingsSection.Part(L.T("Map generation"), "world.json",
            new[] { "layout", "sizeScale", "biomeSizes", "seed", "pregenerate", "wallDensity", "biomeScale", "landFraction" }, savedNote);
        generation.CustomEditors["sizeScale"] = WorldScaleSlider.Editor;
        generation.CustomEditors["biomeSizes"] = BiomeSizeSliders.Editor;
        return new SettingsPage(context.ToolTip,
            L.T("Settings of the open world (world.json). Saving updates the map beside this form. If nobody is in the world, the server builds it at once; with players inside it starts when the world is empty. With the server closed the picture is a preview and only these settings are saved. How enemies spawn is in the Enemies tab and which enemies live in each biome in the Enemies of each biome tab; dungeon carriers are in Maps and dungeons, Open world carriers; the spawn point is in the file itself (Settings tab, Folders and files)."),
            SettingsSection.Part(L.T("The world"), "world.json", new[] { "enabled", "name", "generatedName", "maxPlayers", "friendJoinExtra", "chatDistance" }, savedNote),
            generation,
            SettingsSection.Part(L.T("World edge"), "world.json", new[] { "edgeMode", "edgeMargin", "edgeNexusDistance" }, savedNote),
            SettingsSection.Part(L.T("Boss arenas and guidance"), "world.json",
                new[] { "bossArenas", "bossArenaSize", "bossArenaMinDistance", "bossArenaSafeZone", "bossArenaFleeDistance", "meowzaGuardMinTier", "meowzaGuardLevel", "meowzaTransport", "meowzaGuidance", "questGuidance" }, savedNote),
            SettingsSection.Part(L.T("Island timer"), "world.json",
                new[] { "islandTimerSeconds", "islandTimerRandomSeconds", "islandTimerAction", "islandTimerWaitSeconds" }),
            SettingsSection.Part(L.T("Event bosses"), "world.json",
                new[] { "eventBosses", "eventBossChance", "eventBossCheckSeconds", "eventBossMaxAlive", "eventBossLifetimeSeconds", "eventBossQuietSeconds", "eventBossAlwaysVisible", "eventBossGuidance" }));
    }

    private WorldMapOverlays ChosenOverlays()
    {
        WorldMapOverlays chosen = WorldMapOverlays.None;
        foreach ((ThemedCheckBox box, WorldMapOverlays flag) in overlayBoxes)
            if (box.Checked) chosen |= flag;
        return chosen;
    }

    // A checkbox and the stroke of the circle it turns on. The row stays one line tall.
    private void AddLayer(FlowLayoutPanel bar, string text, WorldMapOverlays flag, MapStroke sample, string tip)
    {
        var box = new ThemedCheckBox { Text = text, AutoSize = true, Margin = new Padding(4, 2, 10, 0) };
        context.ToolTip.SetToolTip(box, tip);
        context.ToolTip.SetToolTip(sample, tip);
        box.CheckedChanged += (_, _) =>
        {
            if (settingOverlays) return;
            WorldMapOverlays chosen = ChosenOverlays();
            context.Settings.WorldMapOverlays = (int)chosen;
            context.SaveSettings();
            view.Overlays = chosen;
            view.Invalidate();
        };
        overlayBoxes.Add((box, flag));
        bar.Controls.Add(sample);
        bar.Controls.Add(box);
    }

    private void ApplyOverlayChoice(int flags)
    {
        settingOverlays = true;
        foreach ((ThemedCheckBox box, WorldMapOverlays flag) in overlayBoxes)
            box.Checked = (flags & (int)flag) != 0;
        settingOverlays = false;
        view.Overlays = ChosenOverlays();
    }

    private void RefreshData()
    {
        ApplyLiveSettings();
        bool serverUp = ServerUp();
        if (serverUp)
        {
            previewCancel?.Cancel();
            view.ShowPreview = false;
            DateTime stamp = WorldMapData.Stamp();
            if (stamp != mapStamp || previewMap != null && ReferenceEquals(map, previewMap))
            {
                mapStamp = stamp;
                map = WorldMapData.Load(out mapError);
                view.SetMap(map);
                BuildLegend();
            }
        }
        else
        {
            ConsiderPreview();
        }

        if (map == null)
        {
            view.Message = previewBusy
                ? L.T("Building a preview…")
                : (previewError ?? mapError ?? L.T("The server has not built the open world yet.")) + "\n\n" +
                  L.T("The server builds the open world when it starts (or when the first player enters it, if \"Build the world before players come in\" is off).");
            view.SetLive(null);
            if (!previewBusy) status.Text = previewError ?? L.T("No open world yet.");
            SetSummary(null);
            ShowPlayers(null);
            ShowCarriers(null);
            view.Invalidate();
            return;
        }

        WorldLiveData? live = serverUp ? WorldLiveData.Load() : null;
        TimeSpan? age = live?.Age;
        bool fresh = serverUp && live != null && live.Active && age.HasValue && age.Value.TotalSeconds < 8;
        freshLive = fresh ? live : null;
        if (!fresh)
        {
            if (!serverUp)
            {
                if (previewBusy)
                    status.Text = L.T("Building a preview…");
                else if (view.ShowPreview)
                    status.Text = L.F("Preview of seed {0}. The picture is not saved. The server builds this world when it starts.", map.Seed);
                else if (previewError != null)
                    status.Text = previewError;
                else
                    status.Text = L.F("The server is not running. The map is the last world it built (seed {0}).", map.Seed);
            }
            else if (live != null && live.Active)
                status.Text = L.T("The server stopped updating the open world (is it still running?). The map is the last one built.");
            else if (live != null && live.Standby)
                status.Text = L.F("The open world is ready (seed {0}) and waits for the first player.", map.Seed);
            else
                status.Text = L.F("Nobody is in the open world right now. The map is the last one built (seed {0}).", map.Seed);
            live = null;
        }
        else
        {
            status.Text = L.F("{0}: {1} player(s) in the open world.", live!.Name, live.Players.Count);
        }
        view.SetLive(live);
        SetSummary(live);
        ShowPlayers(live);
        ShowCarriers(live);
    }

    private bool ServerUp() => context.Server.State == ServerState.Running || NetworkCheck.AnyServerListening();

    // The circles follow the numbers on the form, saved or not. The picture of the regions waits for Save or Reroll.
    private void ApplyLiveSettings()
    {
        overlaySettings = WorldOverlaySettings.Load();
        overlaySettings.ApplyEnemies(
            enemiesPage.EnemiesOn,
            enemiesPage.FieldValue("safeZoneRadius"),
            enemiesPage.FieldValue("spawnRadius"),
            enemiesPage.FieldValue("despawnRadius"),
            enemiesPage.FieldValue("wakeRadius"),
            enemiesPage.FieldValue("viewRadius"),
            enemiesPage.FieldValue("siteSpacingTiles"),
            enemiesPage.FieldValue("density"),
            enemiesPage.FieldValue("freezeDistance"),
            enemiesPage.FieldValue("minSpawnDistance"),
            enemiesPage.FieldValue("questSpawnMinDistance"));
        if (settingsPage.TryRaw("edgeMode", out string mode))
        {
            float margin = overlaySettings.EdgeMargin;
            float nexus = overlaySettings.EdgeNexusDistance;
            if (settingsPage.TryRaw("edgeMargin", out string marginRaw) && JsonFloat(marginRaw, out float parsedMargin)) margin = parsedMargin;
            if (settingsPage.TryRaw("edgeNexusDistance", out string nexusRaw) && JsonFloat(nexusRaw, out float parsedNexus)) nexus = parsedNexus;
            overlaySettings.ApplyEdge(JsonText(mode), margin, nexus);
        }
        if (settingsPage.TryRaw("bossArenaSafeZone", out string arenaRaw) && JsonFloat(arenaRaw, out float parsedArena))
            overlaySettings.ApplyArenaSafe(parsedArena);
        view.Settings = overlaySettings;
        view.ArenaSafeUnsaved = settingsPage.IsKeyChanged("bossArenaSafeZone");
        view.SafeUnsaved = enemiesPage.FieldDirty("safeZoneRadius");
        view.ReachUnsaved = enemiesPage.FieldDirty("spawnRadius") || enemiesPage.FieldDirty("despawnRadius")
            || enemiesPage.FieldDirty("wakeRadius") || enemiesPage.FieldDirty("viewRadius") || enemiesPage.FieldDirty("freezeDistance")
            || enemiesPage.FieldDirty("minSpawnDistance") || enemiesPage.FieldDirty("questSpawnMinDistance");
        view.EdgeUnsaved = settingsPage.IsKeyChanged("edgeMode") || settingsPage.IsKeyChanged("edgeMargin") || settingsPage.IsKeyChanged("edgeNexusDistance");
        view.Invalidate();
    }

    private static string JsonText(string raw)
    {
        raw = raw.Trim();
        if (raw.Length >= 2 && raw[0] == '"')
        {
            try { return JsonSerializer.Deserialize<string>(raw) ?? ""; }
            catch (JsonException) { return raw.Trim('"'); }
        }
        return raw;
    }

    private static bool JsonFloat(string raw, out float value) =>
        float.TryParse(raw.Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    // With the server closed, draw the world the saved settings ask for. The picture stays in memory.
    private void ConsiderPreview()
    {
        if (!Visible) return;
        string signature = WorldMapPreview.PictureSignature();
        if (previewMap != null && signature == builtSignature && previewError == null)
        {
            if (!ReferenceEquals(map, previewMap))
            {
                map = previewMap;
                mapError = null;
                view.SetMap(map);
                BuildLegend();
            }
            view.ShowPreview = true;
            return;
        }
        if (previewBusy || signature == builtSignature) return;
        StartPreview(signature);
    }

    private void StartPreview(string signature)
    {
        previewCancel?.Cancel();
        previewCancel = new CancellationTokenSource();
        CancellationToken token = previewCancel.Token;
        int run = ++previewRun;
        previewBusy = true;
        previewError = null;
        if (map == null)
        {
            // The last world the server built stays on screen until the preview arrives. With no file, the square says so.
            map = WorldMapData.Load(out mapError);
            if (map != null)
            {
                view.ShowPreview = false;
                view.SetMap(map);
                BuildLegend();
            }
            else view.Message = L.T("Building a preview…");
        }
        status.Text = L.T("Building a preview…");
        string game = context.GameFolder;
        Task.Run(() => WorldMapPreview.Run(game, token), token).ContinueWith(task =>
        {
            if (IsDisposed)
            {
                previewBusy = false;
                return;
            }
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || run != previewRun) return;
                    previewBusy = false;
                    if (task.IsCanceled || task.IsFaulted)
                    {
                        RefreshData();
                        return;
                    }
                    (WorldMapData? built, string? error) = task.Result;
                    if (built == null && error == null) return;
                    if (ServerUp())
                    {
                        view.ShowPreview = false;
                        RefreshData();
                        return;
                    }
                    builtSignature = signature;
                    if (built != null)
                    {
                        previewMap = built;
                        previewError = null;
                        map = built;
                        mapError = null;
                        view.SetMap(map);
                        view.ShowPreview = true;
                        BuildLegend();
                    }
                    else
                    {
                        previewError = error;
                        view.ShowPreview = false;
                        if (map == null || ReferenceEquals(map, previewMap))
                        {
                            map = WorldMapData.Load(out mapError);
                            view.SetMap(map);
                            if (map != null) BuildLegend();
                        }
                    }
                    RefreshData();
                }));
            }
            catch (InvalidOperationException)
            {
                // The page was disposed while the preview was on its way.
                previewBusy = false;
            }
        });
    }

    private void Reroll()
    {
        string path = LauncherPaths.ServerFile("world.json");
        if (!File.Exists(path))
        {
            Ui.ShowInfo(FindForm(), L.T("world.json does not exist yet. Start the server once: it creates the file."));
            return;
        }

        WorldLiveData? live = WorldLiveData.Load();
        bool playing = ServerUp() && live != null && live.Active && live.Players.Count > 0 && (live.Age?.TotalSeconds ?? 999) < 8;
        if (playing && !Ui.Confirm(FindForm(),
                L.F("{0} player(s) are in the open world now. The new world starts when it is empty. Roll a new seed anyway?", live!.Players.Count)))
            return;

        try
        {
            int seed = Random.Shared.Next(1, int.MaxValue);
            string text = TextFiles.ReadKeepingBom(path, out bool hasBom);
            string result = JsoncFile.ApplyChanges(text,
                new Dictionary<string, string> { ["seed"] = seed.ToString(CultureInfo.InvariantCulture) }, out List<string> missing);
            if (missing.Count > 0)
            {
                Ui.ShowError(FindForm(), L.T("world.json has no \"seed\" key."));
                return;
            }
            TextFiles.WriteAtomic(path, result, hasBom);
            bool serverUp = ServerUp();
            Ui.SetStatus(rerollStatus,
                L.F("New seed {0} saved at {1}.", seed, DateTime.Now.ToString("HH:mm:ss")) + " " +
                (!serverUp ? L.T("The server is not running. This map shows a preview of the new seed; the server builds the world when it starts.")
                    : playing ? L.T("It starts when the world is empty.")
                    : L.T("The server is building it now.")),
                TextRole.Good);
            if (!serverUp) builtSignature = "";
            RefreshData();
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not change {0}:\n{1}", path, e.Message));
        }
    }

    private void SetSummary(WorldLiveData? live)
    {
        string text;
        if (map == null) text = "";
        else if (live == null)
            text = L.F("Seed {0}  ·  radius {1} units  ·  {2} x {2} cells", map.Seed, map.Radius.ToString("0"), map.Cells);
        else
            text = L.F("Seed {0}  ·  radius {1} units  ·  open for {2}\nEnemies alive: {3}  ·  spawn sites with enemies: {4} of {5}  ·  sites cleared: {6}",
                live.Seed, live.Radius.ToString("0"), WorldMapView.Duration(live.UptimeSeconds), live.EnemiesAlive, live.ActiveSites, live.Sites, live.SitesCleared);
        string title = IslandTitle(live);
        if (title.Length > 0) text = title + "  ·  " + text;
        if (summary.Text != text) summary.Text = text;
    }

    // The generated island name of this seed, or nothing when the host uses the written world name.
    private string IslandTitle(WorldLiveData? live)
    {
        if (map == null || !WorldOverlaySettings.Load().GeneratedName) return "";
        int seed = live != null && live.Seed != 0 ? live.Seed : map.Seed;
        return seed == 0 ? "" : IslandNames.FromSeed(seed);
    }

    private void BuildLegend()
    {
        legend.SuspendLayout();
        foreach (Control control in legend.Controls.Cast<Control>().ToList())
        {
            legend.Controls.Remove(control);
            control.Dispose();
        }
        if (map != null)
        {
            int[] counts = map.SiteCounts();
            for (int i = 0; i < map.Legend.Count; i++)
            {
                WorldMapData.LegendEntry entry = map.Legend[i];
                string name = entry.Zone.Length > 0 ? entry.Zone : entry.Name;
                bool land = entry.Base != "water" && entry.Base != "canyon";
                bool counted = map.Sites != null && land;
                // A biome with no spawn site gets no enemies at all: the legend says so in red.
                string text = counted ? L.F("{0} ({1})", name, counts[i]) : name;
                legend.Controls.Add(new LegendItem(text, WorldMapView.ColorOf(entry), counted && counts[i] == 0));
            }
        }
        legend.ResumeLayout();
    }

    // One entry of the legend: a square in the color of the zone on the map, then its name, drawn as one piece so the pair never
    // splits across two lines and the theme cannot repaint the square.
    private sealed class LegendItem : Control
    {
        private const int Swatch = 14;
        private const int Gap = 6;
        private readonly Color color;
        private readonly bool warn;

        public LegendItem(string text, Color color, bool warn = false)
        {
            this.color = color;
            this.warn = warn;
            Text = text;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Margin = new Padding(3, 2, 8, 2);
            Size textSize = TextMeasure.Measure(text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            Size = new Size(Swatch + Gap + textSize.Width + 2, Math.Max(Swatch, textSize.Height) + 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Palette palette = Theme.P;
            e.Graphics.Clear(palette.Back);
            int top = (Height - Swatch) / 2;
            using (var fill = new SolidBrush(color)) e.Graphics.FillRectangle(fill, 0, top, Swatch, Swatch);
            using (var border = new Pen(palette.Border)) e.Graphics.DrawRectangle(border, 0, top, Swatch - 1, Swatch - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(Swatch + Gap, 0, Width - Swatch - Gap, Height), warn ? palette.Bad : palette.Text,
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
    }

    private void ShowPlayers(WorldLiveData? live)
    {
        List<WorldLiveData.PlayerInfo> list = live?.Players ?? new List<WorldLiveData.PlayerInfo>();
        string signature = string.Join("|", list.Select(p => p.Name + "," + p.PlaneClass + "," + p.PlaneLevel + "," + p.PilotRank + "," + p.Region));
        if (signature == playersSignature) return;
        playersSignature = signature;
        string? selected = view.SelectedPlayer;
        players.BeginUpdate();
        players.Items.Clear();
        foreach (WorldLiveData.PlayerInfo p in list)
        {
            var item = new ListViewItem(p.Name);
            item.SubItems.Add(p.PlaneClass.Length > 0 ? p.PlaneClass : "-");
            item.SubItems.Add(p.PlaneLevel?.ToString() ?? "-");
            item.SubItems.Add(p.PilotRank?.ToString() ?? "-");
            item.SubItems.Add(p.Region.Length > 0 ? p.Region : "-");
            item.ForeColor = WorldMapView.ColorOfPlayer(p.Name);
            item.Selected = p.Name == selected;
            players.Items.Add(item);
        }
        players.EndUpdate();
    }

    private void ShowCarriers(WorldLiveData? live)
    {
        List<WorldLiveData.CarrierInfo> list = live?.Carriers ?? new List<WorldLiveData.CarrierInfo>();
        string signature = string.Join("|", list.Select(c => c.Label + "," + c.SecondsLeft / 5));
        if (signature == carriersSignature) return;
        carriersSignature = signature;
        carriers.BeginUpdate();
        carriers.Items.Clear();
        foreach (WorldLiveData.CarrierInfo c in list)
        {
            var item = new ListViewItem(c.Label);
            item.SubItems.Add(c.X.ToString("0") + ", " + c.Y.ToString("0"));
            item.SubItems.Add(WorldMapView.Duration(c.SecondsLeft));
            carriers.Items.Add(item);
        }
        carriers.EndUpdate();
    }

    // ------------------------------------------------------------------ asking the server (boss, dungeon carrier)

    // Right click on the map: the boss of the biome under the mouse, or a dungeon carrier there.
    private void OnMapRightClicked(PointF world, Point screen)
    {
        WorldMapData.LegendEntry? entry = view.EntryAt(world.X, world.Y);
        bool land = entry != null && entry.Base != "water" && entry.Base != "canyon";
        string where = world.X.ToString("0") + ", " + world.Y.ToString("0");
        string zone = entry == null ? "" : entry.Zone.Length > 0 ? entry.Zone : entry.Name;

        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        var header = new ToolStripMenuItem(zone.Length > 0 ? where + "  -  " + zone : where) { Enabled = false };
        menu.Items.Add(header);
        menu.Items.Add(new ToolStripSeparator());

        var bossItem = new ToolStripMenuItem(L.T("Spawn boss here")) { Enabled = land };
        if (land)
        {
            List<(string Name, int Parts, bool Default)> bosses = BossesOf(entry!.Name);
            if (bosses.Count == 0)
            {
                bossItem.DropDownItems.Add(new ToolStripMenuItem(L.T("The game has no boss for this biome")) { Enabled = false });
            }
            foreach ((string name, int parts, bool isDefault) in bosses)
            {
                string label = parts > 0 ? L.F("{0} (+{1} parts)", name, parts) : name;
                if (isDefault) label += "  " + L.T("(biome's boss)");
                string captured = name;
                var item = new ToolStripMenuItem(label);
                item.Click += (_, _) => Ask("boss", world, null, L.F("Boss {0} at {1}", captured, where), captured);
                bossItem.DropDownItems.Add(item);
            }
        }
        menu.Items.Add(bossItem);

        var dungeonItem = new ToolStripMenuItem(L.T("Spawn dungeon carrier here")) { Enabled = land };
        FillDungeonItems(dungeonItem.DropDownItems, world);
        menu.Items.Add(dungeonItem);

        view.Mark(world);
        menu.Closed += (_, _) => view.Mark(null);
        menu.Show(view, screen);
    }

    // The button "Spawn dungeon": the list of dungeons of dungeons.json, a carrier at a random place.
    private void ShowDungeonMenu(Control anchor, PointF? world)
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        FillDungeonItems(menu.Items, world);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void FillDungeonItems(ToolStripItemCollection items, PointF? world)
    {
        List<DungeonCatalogFile.Dungeon> dungeons;
        try
        {
            dungeons = DungeonCatalogFile.Exists ? DungeonCatalogFile.Load().Dungeons.Where(d => d.Active).ToList() : new List<DungeonCatalogFile.Dungeon>();
        }
        catch (Exception)
        {
            dungeons = new List<DungeonCatalogFile.Dungeon>();
        }
        if (dungeons.Count == 0)
        {
            items.Add(new ToolStripMenuItem(L.T("No dungeon is turned on in dungeons.json")) { Enabled = false });
            return;
        }
        foreach (DungeonCatalogFile.Dungeon dungeon in dungeons)
        {
            string label = dungeon.Name.Length > 0 ? dungeon.Name : dungeon.Type;
            DungeonCatalogFile.Dungeon captured = dungeon;
            var item = new ToolStripMenuItem(label);
            item.Click += (_, _) => Ask("carrier", world, captured.Type, L.F("Dungeon carrier of {0}", label));
            items.Add(item);
        }
    }

    // The bosses of a biome (tile name) with how many parts and minions come with each; the biome's own boss (what the host chose in the
    // Enemies tab, or the game's) is marked.
    private static List<(string Name, int Parts, bool Default)> BossesOf(string regionKey)
    {
        var result = new List<(string, int, bool)>();
        try
        {
            string chosen = WorldEnemyFiles.LoadEdits().TryGetValue(regionKey, out WorldEnemyRegion? edit) ? edit.Boss : "";
            WorldEnemyRegion? game = WorldEnemyFiles.LoadDefaults(out _)?.FirstOrDefault(r => r.Key.Equals(regionKey, StringComparison.OrdinalIgnoreCase));
            if (game == null) return result;
            string own = chosen.Length > 0 ? chosen : game.Boss;
            foreach (WorldBossGroup boss in game.Bosses)
                result.Add((boss.Name, boss.Parts.Count, boss.Name.Equals(own, StringComparison.OrdinalIgnoreCase)));
            // A unit the host typed that is not one of the game's bosses comes alone.
            if (own.Length > 0 && !result.Any(b => b.Item3)) result.Insert(0, (own, 0, true));
        }
        catch (Exception)
        {
            // No list: the menu says there is no boss.
        }
        return result;
    }

    // Writes the request for the server and waits for its answer (shown in the line next to the button).
    private void Ask(string action, PointF? world, string? dungeon, string what, string? boss = null)
    {
        bool serverUp = context.Server.State == ServerState.Running || NetworkCheck.AnyServerListening();
        if (!serverUp)
        {
            Ui.SetStatus(actionStatus, L.T("The server is not running."), TextRole.Warn);
            return;
        }
        if (freshLive == null || freshLive.Players.Count == 0)
        {
            Ui.SetStatus(actionStatus, L.T("Nobody is in the open world. The server creates bosses and carriers for the players who are in it: go in first."), TextRole.Warn);
            return;
        }
        try
        {
            if (pendingId != null) WorldRequests.Withdraw(pendingId);
            pendingId = WorldRequests.Send(action, world?.X, world?.Y, dungeon, boss);
            pendingText = what;
            pendingUntil = DateTime.Now.AddSeconds(6);
            Ui.SetStatus(actionStatus, L.T("Asking the server..."), TextRole.Muted);
            answerClock.Start();
        }
        catch (Exception e)
        {
            Ui.SetStatus(actionStatus, L.F("Could not ask the server: {0}", e.Message), TextRole.Bad);
        }
    }

    private void CheckAnswer()
    {
        if (pendingId == null)
        {
            answerClock.Stop();
            return;
        }
        WorldRequests.Result? result = WorldRequests.ReadResult(pendingId);
        if (result != null)
        {
            Ui.SetStatus(actionStatus, result.Message, result.Ok ? TextRole.Good : TextRole.Warn);
            pendingId = null;
            answerClock.Stop();
        }
        else if (DateTime.Now > pendingUntil)
        {
            WorldRequests.Withdraw(pendingId);
            Ui.SetStatus(actionStatus, L.T("The server did not answer. Is it running the open world?"), TextRole.Warn);
            pendingId = null;
            answerClock.Stop();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            previewCancel?.Cancel();
            previewCancel?.Dispose();
            clock.Stop();
            clock.Dispose();
            answerClock.Stop();
            answerClock.Dispose();
        }
        base.Dispose(disposing);
    }
}
