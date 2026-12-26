using System.Globalization;
using System.Text.Json;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Builds a special editor for one key (the unlock chips, the currency fields). null = use the default editor.
internal delegate SettingEditor? CustomEditorFactory(SettingsSection section, JsoncProperty property);

// Part of a server config file shown on a settings page.
internal sealed class SettingsSection
{
    public SettingsSection(string title, string fileName, Func<string, bool> includeKey)
    {
        Title = title;
        FileName = fileName;
        IncludeKey = includeKey;
    }

    public string Title { get; }
    public string FileName { get; }
    public Func<string, bool> IncludeKey { get; }

    // Text shown after saving instead of "the server reads the file again by itself" (network.json: the ports need a
    // restart of the server).
    public string? SavedNote { get; init; }
    public string FilePath => LauncherPaths.ServerFile(FileName);
    public Dictionary<string, CustomEditorFactory> CustomEditors { get; } = new Dictionary<string, CustomEditorFactory>(StringComparer.OrdinalIgnoreCase);

    // A part of a page that has several: when the file has none of its keys (an older file, before a setting existed),
    // the part is left out instead of showing the "none of the keys were found" note.
    public bool HideWhenEmpty { get; init; }

    public static Func<string, bool> Only(params string[] keys)
    {
        var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        return key => set.Contains(key);
    }

    // One titled part of a page: the keys it lists, in the order they have in the file.
    public static SettingsSection Part(string title, string fileName, string[] keys, string? savedNote = null) =>
        new SettingsSection(title, fileName, Only(keys)) { HideWhenEmpty = true, SavedNote = savedNote };

    // The last part of a page: every key the other parts (and the pages that own the rest) did not take, so a setting that a newer
    // server adds still shows up by itself.
    public static SettingsSection Rest(string title, string fileName, IEnumerable<string> taken, string? savedNote = null) =>
        new SettingsSection(title, fileName, AllExcept(taken.ToArray())) { HideWhenEmpty = true, SavedNote = savedNote };

    public static Func<string, bool> AllExcept(params string[] keys)
    {
        var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        return key => !set.Contains(key);
    }
}

// Editor for the server config files (progression.json, items.json, enemies.json...). The screen is built from the file
// itself: every top-level key becomes a tile and the comment above it becomes its "?" note, so new settings of the
// server show up here by themselves. Saving changes only the values that were edited and keeps the comments.
// The server reads these files again by itself (about once per second), also while it is running.
//
// Tiles flow left to right and fill the width: a wide window shows several columns, a narrow one a single column.
internal sealed class SettingsPage : UserControl
{
    private const int MinTileWidth96 = 330;
    private const int Gap96 = 10;

    private sealed class Tile
    {
        public Tile(Control control, string search, SettingsSection section, bool fullWidth, string key)
        {
            Control = control;
            Search = search;
            Section = section;
            FullWidth = fullWidth;
            Key = key;
        }

        public string Key { get; }
        public Control Control { get; }
        public string Search { get; }
        public SettingsSection Section { get; }
        public bool FullWidth { get; }
    }

    private readonly SettingsSection[] sections;
    private readonly ToolTip toolTip;
    private readonly FlowLayoutPanel flow;
    private readonly Panel scroller;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton undoButton;
    private readonly ThemedButton resetButton;
    private readonly Label statusLabel;
    private readonly FlowLayoutPanel toolbarLeft;
    private readonly ThemedTextBox filterBox;
    private readonly List<SettingEditor> editors = new List<SettingEditor>();
    private readonly List<Tile> tiles = new List<Tile>();
    private readonly List<(SectionHeader Header, SettingsSection Section)> headers = new List<(SectionHeader, SettingsSection)>();
    private readonly List<Label> notes = new List<Label>();
    // Settings that are hidden while a rule says so (HideWhen), and what the last look at them decided (so a timer does not redo the layout).
    private readonly List<(string Key, Func<SettingValues, bool> Hidden)> hideRules = new List<(string, Func<SettingValues, bool>)>();
    private SettingValues? settingValues;
    private string lastVisibility = "";
    private readonly HashSet<string> reportedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private string headerFile = "";
    private readonly Dictionary<string, DateTime> loadedStamps = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Forms.Timer watchTimer;
    private bool loading;
    private bool warnedExternalChange;

    public SettingsPage(ToolTip toolTip, string intro, params SettingsSection[] sections)
    {
        this.toolTip = toolTip;
        this.sections = sections;

        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        saveButton.Enabled = false;
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => Reload());
        undoButton.Enabled = false;
        resetButton = Ui.Button(ServerDefaultsPrompt.ButtonText, (_, _) => ResetToDefaults());
        toolTip.SetToolTip(resetButton, ServerDefaultsPrompt.ButtonTip(L.T("every setting of this page")));
        statusLabel = Ui.Note("");

        toolbarLeft = Ui.Flow(saveButton, undoButton, resetButton, statusLabel);
        toolbarLeft.Anchor = AnchorStyles.Left;

        filterBox = new ThemedTextBox { Width = 200, PlaceholderText = L.T("Filter settings..."), Margin = new Padding(3, 5, 3, 3) };
        filterBox.TextChanged += (_, _) => ApplyFilter();
        HelpButton help = Ui.Help(intro);
        FlowLayoutPanel toolbarRight = Ui.Flow(filterBox, help);
        toolbarRight.Anchor = AnchorStyles.Right;

        var toolbar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 0, 0, 8) };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.Controls.Add(toolbarLeft, 0, 0);
        toolbar.Controls.Add(toolbarRight, 1, 0);

        flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(0, 0, 0, 12)
        };
        scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(flow);
        scroller.Resize += (_, _) => LayoutTiles();
        // WinForms works out the scroll bar while the page is still hidden (a page is built before it is selected) and keeps that
        // answer: the last row was cut off with no bar to reach it (Network and multiplayer > Other, launcher opened maximized).
        // A new layout once the page is on screen puts it right.
        scroller.VisibleChanged += (_, _) =>
        {
            if (scroller.Visible && scroller.IsHandleCreated) scroller.BeginInvoke(new Action(scroller.PerformLayout));
        };

        // Fill first, then the Top control (WinForms docks the last added control first).
        Controls.Add(scroller);
        Controls.Add(toolbar);

        watchTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        watchTimer.Tick += (_, _) =>
        {
            if (!Visible) return;
            CheckExternalChanges();
            if (hideRules.Count > 0) ApplyFilter();      // a rule can read another file, which another page may have saved
        };
        VisibleChanged += (_, _) =>
        {
            if (!Visible) return;
            CheckExternalChanges();
            if (hideRules.Count > 0) ApplyFilter();
        };
        watchTimer.Start();

        Reload();
    }

    public bool HasUnsavedChanges => editors.Any(e => e.IsChanged);

    // Hides the tile of `key` while the rule says so: a setting that changes nothing under the other settings (what a crash costs a plane
    // is not shown while a plane that falls is lost for good). The rule is looked at again after every edit and reload, and every
    // few seconds, because it may read another file (SettingValues). The value in the file is not touched.
    public SettingsPage HideWhen(string key, Func<SettingValues, bool> hidden)
    {
        hideRules.Add((key, hidden));
        lastVisibility = "";
        ApplyFilter();
        return this;
    }

    private string? OnScreen(string key, string fileName)
    {
        SettingEditor? editor = editors.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase) &&
                                                            e.Section.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));
        return editor?.CurrentRaw("\n").Trim();
    }

    // A field on this page changed and has not been saved. The world map draws the edge from these values.
    public event Action? Edited;

    public bool IsKeyChanged(string key) =>
        editors.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.IsChanged == true;

    // The text in the field now (a number, or a JSON string). False when this page does not show the key.
    public bool TryRaw(string key, out string raw)
    {
        raw = "";
        SettingEditor? editor = editors.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (editor == null) return false;
        raw = editor.CurrentRaw("\n").Trim();
        return true;
    }

    // Something about the page that is not a setting (Network and multiplayer: how players join), above the settings and scrolling
    // with them, so it can never push them out of a small window. Hidden while the filter is used: what was found is then at the top.
    public void AddAbove(Control control)
    {
        control.Dock = DockStyle.Top;
        control.TabIndex = 0;
        flow.TabIndex = 1;
        flow.Padding = new Padding(0, LogicalToDeviceUnits(6), 0, flow.Padding.Bottom);
        // The last control added docks first: on top.
        scroller.Controls.Add(control);
        filterBox.TextChanged += (_, _) => control.Visible = filterBox.Text.Trim().Length == 0;
    }

    // Extra button in the toolbar, before the status text (for example a shortcut to a folder the settings point to).
    public void AddToolbarButton(string text, EventHandler onClick)
    {
        ThemedButton button = Ui.Button(text, onClick);
        toolbarLeft.Controls.Add(button);
        toolbarLeft.Controls.SetChildIndex(button, toolbarLeft.Controls.GetChildIndex(statusLabel));
    }

    // Puts the default value back on every key this page shows (the other keys of the file and its comments stay).
    private void ResetToDefaults()
    {
        var targets = sections.GroupBy(s => s.FileName, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ServerDefaultsPrompt.Target(g.Key, key => g.Any(section => section.IncludeKey(key))));
        string? status = ServerDefaultsPrompt.RunKeys(FindForm(), targets, HasUnsavedChanges);
        if (status == null) return;
        Reload();
        Ui.SetStatus(statusLabel, status, TextRole.Good);
    }

    // Reads the files again (drops unsaved edits).
    public void Reload()
    {
        loading = true;
        scroller.SuspendLayout();
        flow.SuspendLayout();
        try
        {
            foreach (Control old in flow.Controls.Cast<Control>().ToList()) old.Dispose();
            flow.Controls.Clear();
            editors.Clear();
            tiles.Clear();
            lastVisibility = "";
            headers.Clear();
            notes.Clear();
            reportedFiles.Clear();
            headerFile = "";
            loadedStamps.Clear();
            warnedExternalChange = false;

            foreach (SettingsSection section in sections) LoadSection(section);
            if (tiles.Count == 0 && notes.Count == 0) AddNote(L.T("None of the keys of this part were found in the file."));
            LayoutTiles();
            ApplyFilter();
        }
        finally
        {
            flow.ResumeLayout(true);
            scroller.ResumeLayout(true);
            loading = false;
        }
        UpdateButtons();
    }

    private void LoadSection(SettingsSection section)
    {
        // The file name goes beside the title of the first part of a file; the next parts of the same file do not repeat it.
        string previousFile = headerFile;
        bool sameFile = string.Equals(headerFile, section.FileName, StringComparison.OrdinalIgnoreCase);
        var header = new SectionHeader(section.Title, sameFile ? "" : section.FileName);
        headerFile = section.FileName;
        flow.Controls.Add(header);
        flow.SetFlowBreak(header, true);
        headers.Add((header, section));

        if (!File.Exists(section.FilePath))
        {
            // One note per file, under the first part that finds the problem; the other parts of that file say nothing.
            if (!reportedFiles.Add(section.FilePath)) DropHeader(header, previousFile);
            else AddNote(L.F("File not found: {0}. The server creates it with the default values the first time it starts.", section.FilePath));
            return;
        }

        // The date is kept even when the file has an error, so it is only read again after it changes.
        loadedStamps[section.FilePath] = File.GetLastWriteTimeUtc(section.FilePath);
        List<JsoncProperty> properties;
        try
        {
            string text = TextFiles.ReadKeepingBom(section.FilePath, out _);
            properties = JsoncFile.ReadTopLevel(text);
        }
        catch (Exception e)
        {
            if (!reportedFiles.Add(section.FilePath)) DropHeader(header, previousFile);
            else AddNote(L.F("Could not read {0}: {1}. Fix the file (Settings tab, Folders and files) and click Undo changes to read it again.", section.FileName, e.Message));
            return;
        }

        int shown = 0;
        foreach (JsoncProperty property in properties)
        {
            if (!section.IncludeKey(property.Key)) continue;
            SettingEditor editor = SettingEditor.Create(section, property);
            editor.Changed += () =>
            {
                if (loading) return;
                UpdateButtons();
                if (hideRules.Count > 0) ApplyFilter();
                Edited?.Invoke();
            };
            editors.Add(editor);
            AddTile(editor);
            shown++;
        }
        if (shown == 0)
        {
            if (section.HideWhenEmpty) DropHeader(header, previousFile);
            else AddNote(L.T("None of the keys of this part were found in the file."));
        }
    }

    // A part with nothing to show leaves no title behind.
    private void DropHeader(SectionHeader header, string previousFile)
    {
        headerFile = previousFile;
        flow.Controls.Remove(header);
        headers.RemoveAll(h => h.Header == header);
        header.Dispose();
    }

    // One setting: its name (and a "?" with the note), and the field under it.
    private void AddTile(SettingEditor editor)
    {
        string titleText = SettingLabels.Title(editor.Key, editor.Section.FileName);
        string description = SettingLabels.Description(editor.Key, editor.Property.Comment, editor.Section.FileName);

        var card = new Card
        {
            ContentPadding = new Padding(12, 10, 12, 12),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, Dpi.Px(this, Gap96), Dpi.Px(this, Gap96))
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var title = new Label
        {
            Text = titleText,
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Font = Ui.BoldFont,
            Height = TextMeasure.Measure("Ag", Font).Height + 8,
            Margin = new Padding(0, 0, 0, 4),
            TextAlign = ContentAlignment.MiddleLeft
        };
        toolTip.SetToolTip(title, L.F("Key \"{0}\" in {1}", editor.Key, editor.Section.FileName));
        MapStroke? stroke = MapStroke.ForSetting(editor.Key);
        if (stroke == null)
        {
            layout.Controls.Add(title, 0, 0);
        }
        else
        {
            // The sample sits on the title, in the same color and dash as the circle this key draws.
            var titleRow = new Panel { Dock = DockStyle.Fill, Height = title.Height, Margin = new Padding(0, 0, 0, 4) };
            title.Margin = new Padding(6, 0, 0, 0);
            stroke.Dock = DockStyle.Left;
            title.Dock = DockStyle.Fill;
            titleRow.Controls.Add(title);
            titleRow.Controls.Add(stroke);
            layout.Controls.Add(titleRow, 0, 0);
        }
        if (description.Length > 0)
        {
            HelpButton help = Ui.Help(description, titleText);
            help.Margin = new Padding(6, 0, 0, 4);
            help.Badges = () => SettingBadges.For(editor);
            layout.Controls.Add(help, 1, 0);
        }

        Control field = editor.Control;
        field.Margin = Padding.Empty;
        layout.Controls.Add(field, 0, 1);
        layout.SetColumnSpan(field, 2);
        card.Controls.Add(layout);

        flow.Controls.Add(HelpIds.Mark(card, editor.Key));
        string words = string.Join(" ", description.Split('\n').Select(HelpMarkup.Strip));
        string search = (titleText + " " + editor.Key + " " + words).ToLowerInvariant();
        tiles.Add(new Tile(card, search, editor.Section, editor.FullWidth, editor.Key));
    }

    private void AddNote(string text)
    {
        Label note = Ui.Wrapping(text, 600, gray: false);
        Ui.SetRole(note, TextRole.Warn);
        flow.Controls.Add(note);
        flow.SetFlowBreak(note, true);
        notes.Add(note);
    }

    // Sizes the tiles so that whole columns fill the width.
    private void LayoutTiles()
    {
        int gap = Dpi.Px(this, Gap96);
        int available = Math.Max(Dpi.Px(this, 300), scroller.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2);
        int columns = Math.Max(1, available / (Dpi.Px(this, MinTileWidth96) + gap));
        int tileWidth = available / columns - gap - 1;

        flow.SuspendLayout();
        foreach (Tile tile in tiles)
        {
            int width = tile.FullWidth ? available - gap - 1 : tileWidth;
            tile.Control.MinimumSize = new Size(width, 0);
            tile.Control.MaximumSize = new Size(width, 0);
        }
        foreach ((SectionHeader header, _) in headers) header.Width = available - gap;
        foreach (Label note in notes) note.MaximumSize = new Size(available - gap, 0);
        flow.ResumeLayout(true);
    }

    // Shows only the tiles whose name, key or note has the typed text, and not the ones a rule hides (HideWhen).
    private void ApplyFilter()
    {
        string wanted = filterBox.Text.Trim().ToLowerInvariant();
        SettingValues? values = null;
        if (hideRules.Count > 0) values = settingValues ??= new SettingValues(OnScreen);
        var visible = new bool[tiles.Count];
        for (int i = 0; i < tiles.Count; i++)
        {
            Tile tile = tiles[i];
            bool hidden = values != null && hideRules.Any(r => r.Key.Equals(tile.Key, StringComparison.OrdinalIgnoreCase) && r.Hidden(values));
            visible[i] = !hidden && (wanted.Length == 0 || tile.Search.Contains(wanted));
        }
        string snapshot = wanted + "|" + new string(visible.Select(v => v ? '1' : '0').ToArray());
        if (snapshot == lastVisibility) return;
        lastVisibility = snapshot;

        flow.SuspendLayout();
        for (int i = 0; i < tiles.Count; i++) tiles[i].Control.Visible = visible[i];
        foreach ((SectionHeader header, SettingsSection section) in headers)
        {
            bool hasTiles = tiles.Any(t => t.Section == section);
            header.Visible = hasTiles ? Enumerable.Range(0, tiles.Count).Any(i => visible[i] && tiles[i].Section == section) : wanted.Length == 0;
        }
        flow.ResumeLayout(true);
    }

    private void UpdateButtons()
    {
        bool changed = HasUnsavedChanges;
        saveButton.Enabled = changed;
        undoButton.Enabled = changed;
        if (changed) Ui.SetStatus(statusLabel, L.T("Unsaved changes."), TextRole.Warn);
        else if (statusLabel.Text == L.T("Unsaved changes.")) statusLabel.Text = "";
    }

    private void Save()
    {
        // Commits a number typed in a field that still has the focus.
        ValidateChildren();

        List<string> errors = editors.Where(e => e.IsChanged).Select(e => e.Validate()).OfType<string>().ToList();
        if (errors.Count > 0)
        {
            Ui.ShowError(FindForm(), L.T("Fix these before saving:") + "\n\n" + string.Join("\n", errors));
            return;
        }

        var warnings = new List<string>();
        var savedNotes = new List<string>();
        int files = 0;
        foreach (IGrouping<string, SettingEditor> group in editors.Where(e => e.IsChanged)
                     .GroupBy(e => e.Section.FilePath, StringComparer.OrdinalIgnoreCase))
        {
            string path = group.Key;
            try
            {
                string text = TextFiles.ReadKeepingBom(path, out bool hasBom);
                string newline = text.Contains("\r\n") ? "\r\n" : "\n";
                var changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (SettingEditor editor in group) changes[editor.Key] = editor.CurrentRaw(newline);
                string result = JsoncFile.ApplyChanges(text, changes, out List<string> missing);
                TextFiles.WriteAtomic(path, result, hasBom);
                files++;
                foreach (string? note in group.Select(e => e.Section.SavedNote).Distinct())
                    if (!string.IsNullOrEmpty(note) && !savedNotes.Contains(note)) savedNotes.Add(note);
                if (missing.Count > 0)
                    warnings.Add(L.F("{0}: the key(s) {1} are no longer in the file and were not saved.", Path.GetFileName(path), string.Join(", ", missing)));
            }
            catch (Exception e)
            {
                Ui.ShowError(FindForm(), L.F("Could not save {0}:\n{1}", path, e.Message));
                return;
            }
        }

        Reload();
        string saved = savedNotes.Count > 0
            ? L.F("Saved at {0}.", DateTime.Now.ToString("HH:mm:ss")) + " " + string.Join(" ", savedNotes)
            : L.F("Saved at {0}. The server reads the file again by itself.", DateTime.Now.ToString("HH:mm:ss"));
        Ui.SetStatus(statusLabel, files > 0 ? saved : L.T("Nothing to save."), TextRole.Good);
        if (warnings.Count > 0) Ui.ShowInfo(FindForm(), string.Join("\n", warnings));
    }

    // Another program (Notepad, another page of the launcher, the server creating a default file) changed a file.
    private void CheckExternalChanges()
    {
        bool changedOnDisk = sections.Any(s =>
        {
            bool exists = File.Exists(s.FilePath);
            bool known = loadedStamps.TryGetValue(s.FilePath, out DateTime stamp);
            if (!exists) return known;
            return !known || File.GetLastWriteTimeUtc(s.FilePath) != stamp;
        });
        if (!changedOnDisk) return;

        if (!HasUnsavedChanges)
        {
            Reload();
            return;
        }
        if (!warnedExternalChange)
        {
            warnedExternalChange = true;
            Ui.SetStatus(statusLabel, L.T("The file changed outside the launcher. Saving keeps the other changes and writes only the fields edited here."), TextRole.Warn);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            watchTimer.Stop();
            watchTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}

// One field of a settings page, chosen by the type of the value in the file (or a custom editor of the section).
internal sealed class SettingEditor
{
    private readonly Func<string, string> currentRaw;
    private readonly Func<bool> isChanged;
    private readonly Func<string?> validate;

    private SettingEditor(SettingsSection section, JsoncProperty property, Control control,
        Func<string, string> currentRaw, Func<bool> isChanged, Func<string?> validate, bool fullWidth = false)
    {
        Section = section;
        Property = property;
        Control = control;
        FullWidth = fullWidth;
        this.currentRaw = currentRaw;
        this.isChanged = isChanged;
        this.validate = validate;
    }

    public SettingsSection Section { get; }
    public JsoncProperty Property { get; }
    public Control Control { get; }

    // The tile takes the whole row (lists, JSON text, the unlock chips).
    public bool FullWidth { get; }
    public string Key => Property.Key;
    public bool IsChanged => isChanged();

    public event Action? Changed;

    // Raw JSON text of the value, with the line breaks of the file.
    public string CurrentRaw(string newline) => currentRaw(newline);

    // Error text, or null when the value can be saved.
    public string? Validate() => validate();

    public void NotifyChanged() => Changed?.Invoke();

    // Editor for a custom control: currentRaw gives the JSON text of the value, isChanged compares with the file.
    public static SettingEditor Custom(SettingsSection section, JsoncProperty property, Control control,
        Func<string> currentRaw, Func<bool> isChanged, bool fullWidth = true)
    {
        return new SettingEditor(section, property, control, _ => currentRaw(), isChanged, () => null, fullWidth);
    }

    public static SettingEditor Create(SettingsSection section, JsoncProperty property)
    {
        if (section.CustomEditors.TryGetValue(property.Key, out CustomEditorFactory? factory))
        {
            SettingEditor? custom = factory(section, property);
            if (custom != null) return custom;
        }

        string title = SettingLabels.Title(property.Key, section.FileName);
        switch (property.Kind)
        {
            case JsoncKind.Bool:
            {
                bool original = property.RawValue.Trim() == "true";
                var box = new ThemedCheckBox { Text = L.T("On"), OffText = L.T("Off"), Switch = true, Checked = original, Anchor = AnchorStyles.Left };
                var editor = new SettingEditor(section, property, box,
                    _ => JsoncFile.FormatBool(box.Checked),
                    () => box.Checked != original,
                    () => null);
                box.CheckedChanged += (_, _) => editor.NotifyChanged();
                return editor;
            }

            case JsoncKind.Number:
            {
                string raw = property.RawValue.Trim();
                if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal original))
                    return CreateRaw(section, property, title);
                bool asDecimal = raw.Contains('.') || raw.Contains('e') || raw.Contains('E');
                int dot = raw.IndexOf('.');
                int decimals = asDecimal ? Math.Clamp(dot >= 0 ? raw.Length - dot - 1 : 2, 2, 4) : 0;
                var number = new NumberBox
                {
                    Minimum = -1_000_000_000m,
                    CommitWhileTyping = true,
                    Maximum = 1_000_000_000m,
                    DecimalPlaces = decimals,
                    Increment = asDecimal ? 0.1m : 1m,
                    Width = 150,
                    TextAlign = HorizontalAlignment.Right,
                    Anchor = AnchorStyles.Left
                };
                number.Value = Math.Clamp(original, number.Minimum, number.Maximum);
                var editor = new SettingEditor(section, property, SettingValueNote.Wrap(number, property.Key),
                    _ => JsoncFile.FormatNumber(number.Value, asDecimal),
                    () => number.Value != original,
                    () => null);
                number.ValueChanged += (_, _) => editor.NotifyChanged();
                return editor;
            }

            case JsoncKind.String:
            {
                string original = JsoncFile.ReadStringValue(property.RawValue) ?? "";
                string[]? choices = SettingLabels.For(property.Key).Choices;
                if (choices != null && SettingChoiceLabels.Has(property.Key, choices))
                {
                    // A short text for each word of the file. A value typed into the file by hand that the list does not know stays as the last line.
                    var pick = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
                    var lines = choices.Select(c => new SettingChoiceLabels.Item(c, SettingChoiceLabels.Label(property.Key, c) ?? c)).ToList();
                    if (!lines.Any(i => i.Value == original)) lines.Add(new SettingChoiceLabels.Item(original, original));
                    pick.Items.AddRange(lines.Cast<object>().ToArray());
                    pick.SelectedItem = lines.First(i => i.Value == original);
                    string Chosen() => (pick.SelectedItem as SettingChoiceLabels.Item)?.Value ?? original;
                    var picked = new SettingEditor(section, property, pick,
                        _ => JsoncFile.FormatString(Chosen()),
                        () => Chosen() != original,
                        () => null);
                    pick.SelectedIndexChanged += (_, _) => picked.NotifyChanged();
                    return picked;
                }
                Control input;
                if (choices != null)
                {
                    var combo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDown, Dock = DockStyle.Fill, Placeholder = L.T("(type or pick)") };
                    combo.Items.AddRange(choices.Cast<object>().ToArray());
                    combo.Text = original;
                    input = combo;
                }
                else
                {
                    input = new ThemedTextBox { Text = original, Dock = DockStyle.Fill };
                }
                var editor = new SettingEditor(section, property, input,
                    _ => JsoncFile.FormatString(input.Text),
                    () => input.Text != original,
                    () => null);
                input.TextChanged += (_, _) => editor.NotifyChanged();
                return editor;
            }

            default:
                return CreateRaw(section, property, title);
        }
    }

    // Lists, objects and anything else: edited as JSON text.
    private static SettingEditor CreateRaw(SettingsSection section, JsoncProperty property, string title)
    {
        string original = Normalize(property.RawValue);
        int lines = original.Split('\n').Length;
        var box = new ThemedTextBox
        {
            Multiline = true,
            AcceptsReturn = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = false,
            Font = new Font("Consolas", 9f),
            Text = original.Replace("\n", "\r\n"),
            Height = Math.Clamp(lines * 16 + 14, 40, 220),
            Dock = DockStyle.Fill
        };
        var editor = new SettingEditor(section, property, box,
            newline => Normalize(box.Text).Replace("\n", newline),
            () => Normalize(box.Text) != original,
            () =>
            {
                try
                {
                    using JsonDocument parsed = JsonDocument.Parse(box.Text, JsoncFile.ParseOptions);
                    return null;
                }
                catch (JsonException e)
                {
                    return L.F("\"{0}\": the value is not valid JSON ({1})", title, e.Message);
                }
            }, fullWidth: true);
        box.TextChanged += (_, _) => editor.NotifyChanged();
        return editor;
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Trim();
}
