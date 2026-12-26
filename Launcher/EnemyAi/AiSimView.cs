using System.Diagnostics;
using System.Drawing.Drawing2D;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The simulator: runs an AI (the same code the server runs, Shared\EnemyAi) against a scripted player plane and draws
// it with the art of the game unit, its guns and bullets. The player flies where you click, in a circle, or stands still.
// The Formation tab uses the same view in formation mode (AiSimView.Formation.cs): the edited unit is the leader of the
// formation being edited, born with its pieces, and the points can be drawn with the mouse.
internal sealed partial class AiSimView : Panel
{
    private readonly bool forFormation;
    private readonly LauncherContext context;
    private readonly AiSim sim = new AiSim();
    private readonly SimCanvas canvas;
    private readonly SimToolbar toolbar;
    private readonly ComboBox playerBox;
    private readonly NumberBox playerSpeed;
    private readonly NumberBox playerRadius;
    private readonly CheckBox playerVisible;
    private readonly AssetPickerBox playerSpriteBox;
    private AssetPicture? playerPicture;
    private readonly NumberBox drain;
    private readonly ComboBox leaderBox;
    private readonly Control leaderPair;
    private readonly NumberBox clickDamage;
    private readonly CheckBox respawn;
    private readonly NumberBox speedMult;
    private readonly NumberBox turnMult;
    private readonly NumberBox fireMult;
    private readonly NumberBox aimLead;
    private readonly CheckBox freeAim;
    private bool showExits = true;
    private bool showRanges;
    // Shots as the game draws them (AiSimShots); off = plain dots, one color per gun.
    private bool showArt = true;
    private int damageMultiple = 1;
    private readonly AiSimShots shots = new AiSimShots();
    private readonly AiSimLooks looks = new AiSimLooks();
    private readonly Label status;
    private readonly TextBox log;
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 33 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<PointF> trail = new List<PointF>();
    private string lastReportedState = "";
    private double lastTick;
    private double lastTrail;
    private AiBrain? brain;
    private string title = "";
    private string unitName = "";
    // The unit type's own rules (regeneration, spawn protection) that go over the game's for the unit (AiUnitChoice.WithRules).
    private AiUnitChoice? ruleChoice;
    private string builtinFlight = "chase";
    private AssetPicture? picture;

    // Player modes, in the order of the box.
    private static readonly AiPlayerMode[] PlayerModes = { AiPlayerMode.Circle, AiPlayerMode.Goal, AiPlayerMode.Still };

    public AiSimView(LauncherContext context, bool forFormation = false)
    {
        this.context = context;
        this.forFormation = forFormation;
        Dock = DockStyle.Fill;
        sim.EventAdded += AddLog;

        canvas = new SimCanvas(this) { Dock = DockStyle.Fill };
        if (forFormation) canvas.DefaultZoom = FormationZoom;
        toolbar = new SimToolbar { Dock = DockStyle.Top };
        toolbar.PlayingChanged += () =>
        {
            lastTick = clock.Elapsed.TotalSeconds;
            canvas.Invalidate();
        };
        toolbar.RestartClicked += Restart;

        playerBox = Combo(new[] { L.T("Flies in a circle"), L.T("Goes where I click"), L.T("Stands still") }, 0, 150);
        playerBox.SelectedIndexChanged += (_, _) => PlayerModeChanged();
        playerSpeed = Number(8, 0, 60, 1, 64);
        playerSpeed.ValueChanged += (_, _) => sim.PlayerSpeed = (float)playerSpeed.Value;
        playerRadius = Number(22, 4, 120, 2, 64);
        playerRadius.ValueChanged += (_, _) => Changed(() => sim.CircleRadius = (float)playerRadius.Value);
        playerSpriteBox = new AssetPickerBox(SpriteCatalog) { Width = 150, EmptyText = L.T("Arrow") };
        playerSpriteBox.TextChanged += (_, _) => PlayerSpriteChanged();
        FillPlayerSprites();
        playerVisible = new ThemedCheckBox { Text = L.T("Player in sight"), AutoSize = true, Checked = true, Margin = new Padding(3, 6, 3, 3) };
        playerVisible.CheckedChanged += (_, _) =>
        {
            Changed(() => sim.PlayerVisible = playerVisible.Checked);
            toolbar.RefreshCaptions();
        };

        drain = Number(0, 0, 100, 1, 64);
        drain.ValueChanged += (_, _) => sim.HealthDrainPerSecond = (float)drain.Value / 100f;
        leaderBox = Combo(new[] { L.T("Runs its AI"), L.T("Goes where I Ctrl+click"), L.T("Stands still"), L.T("Taken away") }, 0, 170);
        leaderBox.SelectedIndexChanged += (_, _) => ApplyLeaderMode();
        clickDamage = Number(25, 1, 100, 5, 64);
        respawn = new ThemedCheckBox { Text = L.T("Comes back after dying"), AutoSize = true, Checked = true, Margin = new Padding(3, 6, 3, 3) };
        respawn.CheckedChanged += (_, _) => sim.AutoRespawn = respawn.Checked;

        speedMult = Number(1, 0.1m, 5, 0.1m, 64);
        turnMult = Number(1, 0.1m, 5, 0.1m, 64);
        fireMult = Number(1, 0.1m, 10, 0.1m, 64);
        aimLead = Number(0, 0, 3, 0.1m, 64);
        freeAim = new ThemedCheckBox { Text = L.T("Free aim"), AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        foreach (NumberBox n in new[] { speedMult, turnMult, fireMult, aimLead })
            n.ValueChanged += (_, _) =>
            {
                TuningChanged();
                TuningEdited?.Invoke();
            };
        freeAim.CheckedChanged += (_, _) => TuningChanged();

        var tip = context.ToolTip;
        tip.SetToolTip(playerBox, L.T("How the player's plane moves in the test. A left click on the canvas sends it to that point."));
        tip.SetToolTip(playerSpriteBox, L.T("The picture of the player's plane in the test (a 2D picture of a plane of the game; it only changes how it looks)."));
        tip.SetToolTip(playerVisible, L.T("Off = there is no player to look at (to test what the AI does when the player is gone)."));
        tip.SetToolTip(drain, L.T("The unit loses this percent of its health every second (to test health conditions and phases)."));
        tip.SetToolTip(leaderBox, L.T("The leader of the group the unit belongs to in the open world (a unit that has one shows it here, running its own AI). \"Goes where I Ctrl+click\" flies it to the point you Ctrl+click; \"Stands still\" parks it (still shooting); \"Taken away\" removes it."));
        tip.SetToolTip(clickDamage, L.T("How much health a right click takes from the unit under the mouse (percent of its maximum)."));
        tip.SetToolTip(speedMult, L.T("\"speedMultiplier\" of the unit type."));
        tip.SetToolTip(turnMult, L.T("\"turnMultiplier\" of the unit type."));
        tip.SetToolTip(fireMult, L.T("\"fireRateMultiplier\" of the unit type."));
        tip.SetToolTip(aimLead, L.T("\"aimLead\" of the unit type (a behavior's own value wins)."));
        tip.SetToolTip(freeAim, L.T("\"freeAim\" of the unit type: the guns turn to the player by themselves."));

        string hit = forFormation ? L.T("Hit: the leader loses a quarter of its health.") : L.T("Hit: the tested unit loses a quarter of its health.");
        toolbar.AddAction("-25%", hit, () => Changed(() => sim.Damage(0.25f)), forFormation ? L.T("Hit the leader (-25%)") : L.T("Hit the tested unit (-25%)"));
        if (forFormation) toolbar.AddAction(L.T("Heal"), L.T("Puts the leader and every piece back to full health and lets the links run again."), () => Changed(sim.HealAll));
        else toolbar.AddAction(L.T("Heal"), L.T("The tested unit gets all its health back."), () => Changed(() => sim.Damage(-1f)));
        toolbar.AddAction(L.T("Summons"), L.T("Destroys the units the AI summoned. They are real units here: they fly, shoot and can be hit with a right click."), () => Changed(() => sim.KillMinions()), L.T("Destroy the summons"))
            .Glyph = "";
        toolbar.AddLayer(L.T("Ways out"), L.T("Draws what makes the AI leave the current state: a circle for a distance, a mark on the health bar, a clock for a time, a cone for facing the player. Each transition has its own color, and a list at the bottom has all of them (a condition that is true now is marked)."),
            true, on => { showExits = on; canvas.Invalidate(); });
        toolbar.AddLayer(L.T("Range"), L.T("Weapon range: draws how far each gun that the current state lets fire can shoot, and the area where the player has to be for it to shoot (the gun's arc). One color per gun, the one of its dot in the list of guns."),
            false, on => { showRanges = on; canvas.Invalidate(); });
        toolbar.AddLayer(L.T("Game art"), L.T("Draws the shots as the game does: the bullet of each gun, the particles of its element, the flash at the gun and the sparks of a hit. Off: plain dots, one color per gun. The pictures come from your own game files."),
            true, on => { showArt = on; canvas.Invalidate(); });
        if (forFormation) AddFormationTools();
        ThemedButton resetView = toolbar.AddAction("", L.T("Reset view: the zoom and the position of the grid go back to the first view. The wheel zooms and a right or middle drag moves the view."),
            () => canvas.ResetCamera(), L.T("Reset view"));
        resetView.Glyph = "";

        toolbar.AddPanel(PlayerCaption, L.T("How the player's plane moves and looks in the test."),
            SimToolbar.Fields(SimToolbar.Pair(L.T("Moves"), playerBox), SimToolbar.Pair(L.T("Speed"), playerSpeed), SimToolbar.Pair(L.T("Circle"), playerRadius),
                SimToolbar.Pair(L.T("Plane"), playerSpriteBox), playerVisible));
        leaderPair = SimToolbar.Pair(L.T("Group leader"), leaderBox);
        leaderPair.Visible = false;
        if (forFormation) AddFormationPanel();
        else
            toolbar.AddPanel(() => L.T("Tested unit"), L.T("What happens to the tested unit in the test: health it loses, what a right click takes, whether it comes back, and its group leader."),
                SimToolbar.Fields(SimToolbar.Pair(L.T("Health lost %/s"), drain), SimToolbar.Pair(L.T("Right click takes %"), clickDamage), respawn, leaderPair));
        Label typeNote = Ui.Text(L.T("Values of the unit type (map or enemies.json), used only in this test; the AI file does not store them."));
        Ui.SetRole(typeNote, TextRole.Muted);
        typeNote.Margin = new Padding(3, 0, 3, 4);
        FlowLayoutPanel typeFields = SimToolbar.Fields(SimToolbar.Pair(L.T("Speed x"), speedMult), SimToolbar.Pair(L.T("Turn x"), turnMult),
            SimToolbar.Pair(L.T("Fire x"), fireMult), SimToolbar.Pair(L.T("Aim lead"), aimLead), freeAim);
        // Anchored on both sides, the note and the fields take the width of the panel, so they wrap instead of running past its edge
        // (a longer translation in a narrow window).
        typeNote.Anchor = typeFields.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        toolbar.AddPanel(() => L.T("Unit type values"), L.T("The values the unit type gives the AI (speed, turn, fire rate, aim). The test starts with the ones of the selected unit."),
            new StackPanel { Controls = { typeNote, typeFields } });
        toolbar.MouseHelp = forFormation
            ? L.T("Left click: send the player there. Click a piece: select its member.\nCtrl+click: send the leader there.\nEdit points on: a click adds a point, a drag moves it, a right click removes it.\nRight click on a unit: hit it (the Leader and pieces panel says how much).\nRight drag or middle drag: move the view.\nWheel: zoom. Reset view puts it back.")
            : L.T("Left click: send the player there.\nCtrl+click: send the group leader there.\nRight click on a unit: hit it (the Tested unit panel says how much).\nRight drag or middle drag: move the view.\nWheel: zoom. Reset view puts it back.");

        status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 20, TextAlign = ContentAlignment.MiddleLeft };
        log = new ThemedTextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font(FontFamily.GenericMonospace, 8.5f) };

        Controls.Add(canvas);
        Controls.Add(status);
        Controls.Add(toolbar);

        timer.Tick += (_, _) => Tick();
        VisibleChanged += (_, _) => UpdateTimer();
        ApplyUnit();
        sim.PlayerSpeed = 8;
        sim.CircleRadius = 22;
        sim.SetPlayerMode(AiPlayerMode.Circle);
        toolbar.Running = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            shots.Dispose();
            if (log.Parent == null) log.Dispose();
        }
        base.Dispose(disposing);
    }

    // The log of what the AI did (the tab shows it in its bottom panel).
    public TextBox Log => log;

    public SimToolbar Toolbar => toolbar;

    private string PlayerCaption()
    {
        if (!playerVisible.Checked) return L.T("Player: gone");
        return PlayerModes[Math.Max(0, playerBox.SelectedIndex)] switch
        {
            AiPlayerMode.Goal => L.T("Player: goes where I click"),
            AiPlayerMode.Still => L.T("Player: stands still"),
            _ => L.T("Player: in a circle")
        };
    }

    private static ComboBox Combo(string[] items, int selected, int width)
    {
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
        box.Items.AddRange(items);
        box.SelectedIndex = selected;
        return box;
    }

    private static NumberBox Number(decimal value, decimal min, decimal max, decimal step, int width)
    {
        return new NumberBox
        {
            Minimum = min, Maximum = max, Increment = step, Value = value, Width = width,
            DecimalPlaces = step < 1 ? 1 : 0, Margin = new Padding(3, 4, 3, 3)
        };
    }

    // ------------------------------------------------------------------ what is simulated

    private void BindFormation(AiBrain? next)
    {
        // In formation mode the formation is the one being edited (ShowFormation).
        if (forFormation) return;
        sim.Formation = null;
        if (next == null) return;
        try
        {
            FormationLibrary library = FormationLibrary.Load(LauncherPaths.AiFolder);
            sim.KnownFormations = library;
            FormationFile? file = string.IsNullOrWhiteSpace(next.Formation) ? null : library.Get(next.Formation);
            file ??= library.ForAi(next.Id);
            if (file == null && !string.IsNullOrWhiteSpace(sim.Unit.Name))
            {
                FormationFile? bound = library.ForUnit(sim.Unit.Name);
                if (bound != null && bound.BindToUnit) file = bound;
            }
            sim.Formation = file;
        }
        catch (IOException)
        {
            sim.Formation = null;
        }
    }

    // Starts simulating this AI (null = nothing to simulate). Called again whenever the file is edited.
    public void SetBrain(AiBrain? newBrain, string newTitle)
    {
        brain = newBrain;
        title = newTitle;
        ApplyUnit();
        BindFormation(brain);
        sim.SetBrain(brain);
        trail.Clear();
        looks.Clear();
        log.Clear();
        UpdateTimer();
        UpdateStatus();
        canvas.Invalidate();
    }

    // The AI was edited: the simulation goes on with the new version (only the Restart button starts it again).
    public void ReplaceBrain(AiBrain newBrain, string newTitle)
    {
        brain = newBrain;
        title = newTitle;
        string before = sim.Formation?.Id ?? "";
        BindFormation(brain);
        sim.ReplaceBrain(newBrain);
        if (!string.Equals(before, sim.Formation?.Id ?? "", StringComparison.OrdinalIgnoreCase)) sim.RespawnFormation();
        UpdateStatus();
        canvas.Invalidate();
    }

    // What the tab chose: the game unit that is flown and drawn, and what the enemy type says about it (speed, aim...).
    // A plain game unit has no type, so its settings are the neutral ones.
    public void SetUnit(AiUnitChoice? choice, AiSimSetup? leader = null)
    {
        sim.LeaderSetup = leader;
        leaderPair.Visible = leader != null;
        if (leaderBox.SelectedIndex != 0) leaderBox.SelectedIndex = 0;
        sim.SetLeaderEnabled(true);
        unitName = choice?.UnitName ?? "";
        ruleChoice = choice;
        builtinFlight = string.IsNullOrWhiteSpace(choice?.BuiltInBehavior) ? "chase" : choice!.BuiltInBehavior.Trim().ToLowerInvariant();
        speedMult.Value = Clamp(speedMult, choice?.SpeedMult ?? 1f);
        turnMult.Value = Clamp(turnMult, choice?.TurnMult ?? 1f);
        fireMult.Value = Clamp(fireMult, choice?.FireRateMult ?? 1f);
        aimLead.Value = Clamp(aimLead, choice?.AimLead ?? 0f);
        freeAim.Checked = choice?.FreeAim ?? false;
        damageMultiple = choice?.DamageMultiple ?? 1;
        ApplyUnit();
        sim.Reset();
        trail.Clear();
        looks.Clear();
        log.Clear();
        canvas.Invalidate();
    }

    // How the AI's summons are made (by the name it gives).
    public Func<string, AiBrain?>? BrainResolver
    {
        get => sim.BrainResolver;
        set => sim.BrainResolver = value;
    }

    public Func<string, AiSimSetup?>? SummonResolver
    {
        get => sim.SummonResolver;
        set => sim.SummonResolver = value;
    }

    // The leader box follows the state of the arena: it only works when the unit has a leader.
    private void ApplyLeaderMode()
    {
        int mode = leaderBox.SelectedIndex;
        Changed(() => sim.SetLeaderEnabled(mode != 3));
        AiSimUnit? leader = sim.Leader;
        if (leader == null) return;
        leader.Control = mode == 1 ? AiSimControl.Goal : mode == 2 ? AiSimControl.Still : AiSimControl.Ai;
        leader.GoalX = leader.X;
        leader.GoalY = leader.Y;
    }

    // The weapons of the unit in the simulator (what the weapons checklist of the editors shows).
    public IReadOnlyList<AiGunStats> UnitGuns => sim.Unit.Guns;

    // The unit in the simulator and the multipliers of its type (what the notes beside the speed and spin fields show).
    public AiUnitStats UnitStats => sim.Unit;
    public AiSimTuning UnitTuning => sim.Tuning;

    // One of the type's boxes (Speed x, Turn x, Fire x, Aim lead) was changed, by the user or by loading a unit.
    public event Action? TuningEdited;

    // Planes of the game the player can be drawn as: the friendly ones first (the pictures come from the game files; the player's own
    // classes have none), then a few fighters. "Arrow" is the plain triangle used when there is no picture.
    private static readonly string[] PlayerSprites =
    {
        "allybird", "allygooseprefab", "enemystarfighter", "enemyfighter", "enemyhunter", "enemyracehunter", "enemylasership", "enemytiewingman"
    };

    // The planes the player can be drawn as, with their pictures, in the same picker as the other lists ("" is the arrow).
    private static readonly AssetCatalog SpriteCatalog = new AssetCatalog
    {
        Key = "sim-planes",
        Title = "Pick a plane",
        FilterHint = "Filter planes...",
        Names = () => PlayerSprites.Where(art => EditorAssets.Current.UnitPicture(art) != null).ToList(),
        Picture = art => EditorAssets.Current.UnitPicture(art),
        HasPictures = () => EditorAssets.Current.HasPictures,
        NoPicturesHint = "The pictures of the units are not here yet: run SteambirdsGameFiles.exe (Set Up) and the game draws them. You can still pick by name.",
        DefaultWell = 96,
        Well = 96,
        WindowSize = new Size(560, 420)
    };

    private void FillPlayerSprites()
    {
        string keep = playerSpriteBox.Value;
        List<string> available = SpriteCatalog.Names().ToList();
        playerSpriteBox.Value = keep.Length > 0 && available.Contains(keep) ? keep : available.FirstOrDefault() ?? "";
    }

    private void PlayerSpriteChanged()
    {
        string chosen = playerSpriteBox.Value;
        playerPicture = chosen.Length > 0 ? EditorAssets.Current.UnitPicture(chosen) : null;
        canvas?.Invalidate();
    }

    private static decimal Clamp(NumberBox box, float value) => Math.Clamp((decimal)value, box.Minimum, box.Maximum);

    private void ApplyUnit()
    {
        if (unitName.Length > 0 && EditorAssets.Current.Units.TryGetValue(unitName, out GameUnit? unit))
        {
            sim.Unit = ruleChoice != null ? ruleChoice.WithRules(unit.ToStats()) : unit.ToStats();
            picture = EditorAssets.Current.UnitPicture(unit.Art);
        }
        else
        {
            sim.Unit = TestPlane();
            picture = null;
        }
        TuningChanged();
    }

    // When there is no game data (units_config.txt): a plane with one gun, so the AI can still be tried.
    private static AiUnitStats TestPlane() => AiSimSetups.TestPlane();

    private void TuningChanged()
    {
        sim.Tuning = new AiSimTuning
        {
            SpeedMult = (float)speedMult.Value,
            TurnMult = (float)turnMult.Value,
            FireRateMult = (float)fireMult.Value,
            AimLead = (float)aimLead.Value,
            FreeAim = freeAim.Checked,
            DamageMultiple = damageMultiple,
            Builtin = builtinFlight
        };
    }

    private void PlayerModeChanged()
    {
        AiPlayerMode mode = PlayerModes[Math.Max(0, playerBox.SelectedIndex)];
        sim.SetPlayerMode(mode);
        playerRadius.Enabled = mode == AiPlayerMode.Circle;
        playerSpeed.Enabled = mode != AiPlayerMode.Still;
        toolbar.RefreshCaptions();
    }

    // ------------------------------------------------------------------ running

    // Play / pause (F5) and restart (Ctrl+R), for the tab's keys and menus.
    public void TogglePlay() => toolbar.TogglePlay();

    public void RestartTest() => toolbar.Restart();

    private void Restart()
    {
        sim.Reset();
        ApplyLeaderMode();
        if (forFormation) ApplyLeaderMotion();
        trail.Clear();
        looks.Clear();
        log.Clear();
        canvas.Invalidate();
    }

    // A change made from the bar or one of its panels: drawn at once, since a paused test draws nothing by itself (Tick).
    private void Changed(Action change)
    {
        change();
        canvas.Invalidate();
    }

    private void UpdateTimer()
    {
        bool run = Visible && IsHandleCreated;
        if (run && !timer.Enabled)
        {
            lastTick = clock.Elapsed.TotalSeconds;
            timer.Start();
        }
        else if (!run)
        {
            timer.Stop();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateTimer();
    }

    private void Tick()
    {
        double now = clock.Elapsed.TotalSeconds;
        double real = Math.Min(0.1, now - lastTick);
        lastTick = now;

        if (toolbar.Playing && brain != null)
        {
            double remaining = real * toolbar.Speed;
            while (remaining > 1e-6)
            {
                float step = (float)Math.Min(0.05, remaining);
                if (forFormation) DriveLeader(step);
                sim.Step(step);
                remaining -= step;
            }
            if (sim.Time - lastTrail >= 0.1)
            {
                lastTrail = sim.Time;
                if (sim.Dead) trail.Clear();
                else trail.Add(new PointF(sim.X, sim.Y));
                if (trail.Count > 160) trail.RemoveAt(0);
            }
            if (sim.Time < lastTrail) lastTrail = 0;
        }
        UpdateStatus();
        if (forFormation) ReportFormationState();
        if (toolbar.Playing) canvas.Invalidate();
    }

    private void AddLog(string line)
    {
        if (log.TextLength > 12000) log.Text = log.Text.Substring(log.TextLength - 6000);
        log.AppendText(line + "\r\n");
    }

    // The state the AI is in now ("" when there is no AI), for the graph view.
    public event Action<string>? RunningStateChanged;

    private void UpdateStatus()
    {
        string running = brain == null ? "" : sim.StateId;
        if (running != lastReportedState)
        {
            lastReportedState = running;
            RunningStateChanged?.Invoke(running);
        }
        toolbar.Running = brain != null;
        if (brain == null)
        {
            status.Text = forFormation ? "" : L.T("Select an AI or a behavior to see it act.");
            return;
        }
        float distance = AiMath.Distance(sim.X, sim.Y, sim.PlayerX, sim.PlayerY);
        status.Text = L.F("State: {0} ({1:0.0}s)   health {2:0}%   shots {3}   hits on the player {4}   distance {5:0.0}",
            sim.StateId, sim.StateTime, sim.MaxHealth > 0 ? sim.Health / sim.MaxHealth * 100f : 0f, sim.ShotsFired, sim.PlayerHits, distance) +
            (forFormation && sim.FormationStateId.Length > 0 ? "   " + L.F("formation: {0}", sim.FormationStateId) : "") +
            (sim.TotalSummoned > 0 ? "   " + L.F("summons alive {0}/{1}", sim.MinionsAlive, sim.TotalSummoned) : "") +
            (sim.Shielded ? "   " + L.T("SHIELD") : "");
    }
}
