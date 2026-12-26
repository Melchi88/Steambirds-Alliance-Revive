using SteambirdsLauncher.Core;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// "Redeem codes" page of the Server tab: the codes of redeem-codes.json made, changed and removed here, next to how many times each one was used
// (redeemed-codes.json, which the server writes). A code is what a player types in the Options menu of the game (or /redeem CODE); what it gives,
// how many times it works and between which dates are set on the right. docs\redeem-codes.md.
// The file keeps its comments: the three top-level values are replaced when saving (the comments inside the list of codes are not kept).
// The server reads the file again by itself, also while it is running.
internal sealed class RedeemCodesPage : UserControl
{
    private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly LauncherContext context;
    private readonly ToolTip tip;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton undoButton;
    private readonly Label statusLabel;
    private readonly Panel body;
    private readonly System.Windows.Forms.Timer watchTimer;
    private readonly Random random = new Random();

    private RedeemCodeFile file = new RedeemCodeFile();
    private Dictionary<string, RedeemedUse> uses = new Dictionary<string, RedeemedUse>(StringComparer.Ordinal);
    private string usesStamp = "";
    private DateTime loadedStamp = DateTime.MinValue;
    private bool dirty;
    private bool loading;
    private bool warnedExternal;

    // Built again by every Reload.
    private ThemedCheckBox enabledBox = null!;
    private NumberBox wrongTries = null!;
    private ThemedListView list = null!;
    private Label countLabel = null!;
    private ThemedButton duplicateButton = null!;
    private ThemedButton removeButton = null!;
    private Panel editorHost = null!;
    private Label emptyNote = null!;
    private Control editorBody = null!;
    private ThemedTextBox codeBox = null!;
    private ThemedTextBox messageBox = null!;
    private NumberBox maxUses = null!;
    private ThemedCheckBox onePerAccount = null!;
    private ThemedTextBox notBeforeBox = null!;
    private Label notBeforeHint = null!;
    private ThemedTextBox expiresBox = null!;
    private Label expiresHint = null!;
    private NumberBox planeXp = null!;
    private NumberBox pilotXp = null!;
    private RewardListEditor currencies = null!;
    private RewardListEditor ingredients = null!;
    private RewardListEditor items = null!;
    private Label usesLabel = null!;
    private Label givesWarning = null!;
    private RedeemCodeEntry? current;

    public RedeemCodesPage(LauncherContext context)
    {
        this.context = context;
        tip = context.ToolTip;

        saveButton = Ui.Button(L.T("Save"), (_, _) => Save());
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => Reload());
        statusLabel = Ui.Note("");
        ThemedButton resetButton = Ui.Button(ServerDefaultsPrompt.ButtonText, (_, _) => ResetToDefaults());
        tip.SetToolTip(resetButton, ServerDefaultsPrompt.ButtonTip(L.T("the redeem codes")));
        var toolbar = Ui.WrapFlow(saveButton, undoButton, resetButton,
            Ui.Button(L.T("Open redeem-codes.json"), (_, _) => OpenFile(RedeemCodeFile.FilePath, L.T("redeem-codes.json does not exist yet: start the server once, or create it here."))),
            Ui.Button(L.T("Open redeemed-codes.json"), (_, _) => OpenFile(RedeemedCodesFile.FilePath, L.T("redeemed-codes.json does not exist yet: the server creates it when the first code is used."))),
            statusLabel);
        toolbar.Dock = DockStyle.Top;

        body = new Panel { Dock = DockStyle.Fill };
        Controls.Add(body);
        Controls.Add(toolbar);

        context.GameDataChanged += OnGameDataChanged;
        watchTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        watchTimer.Tick += (_, _) =>
        {
            if (!Visible) return;
            CheckFile();
            RefreshUses();
        };
        VisibleChanged += (_, _) =>
        {
            if (!Visible) return;
            CheckFile();
            RefreshUses();
        };
        watchTimer.Start();
        Reload();
    }


    // Puts the default redeem-codes.json back (the old one is kept in server\_backup) and loads it.
    private void ResetToDefaults()
    {
        string? status = ServerDefaultsPrompt.RunFile(FindForm(), "redeem-codes.json", L.T("Every code you made is removed and the rules go back to the ones that ship with the server. The list of codes already used (redeemed-codes.json) is not touched."), dirty);
        if (status == null) return;
        Reload();
        Ui.SetStatus(statusLabel, status, TextRole.Good);
    }

    private void OpenFile(string path, string missing)
    {
        if (File.Exists(path)) Ui.OpenFile(FindForm(), path);
        else Ui.ShowInfo(FindForm(), missing);
    }

    // ------------------------------------------------------------------ loading

    private void Reload()
    {
        body.Controls.Clear();
        current = null;
        dirty = false;
        warnedExternal = false;

        if (!File.Exists(RedeemCodeFile.FilePath))
        {
            loadedStamp = DateTime.MinValue;
            UpdateButtons();
            Ui.SetStatus(statusLabel, "", TextRole.Muted);
            Label missing = Ui.Wrapping(L.T("redeem-codes.json does not exist yet: the server creates it the first time it starts (with an example in its comments). Start the server once, or create it now."), 700, gray: false);
            missing.Dock = DockStyle.Top;
            var create = Ui.Button(L.T("Create redeem-codes.json"), (_, _) => CreateFile());
            var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            panel.Controls.Add(missing);
            panel.Controls.Add(create);
            body.Controls.Add(panel);
            return;
        }

        try
        {
            string text = TextFiles.ReadKeepingBom(RedeemCodeFile.FilePath, out _);
            file = RedeemCodeFile.Parse(text);
            loadedStamp = File.GetLastWriteTimeUtc(RedeemCodeFile.FilePath);
        }
        catch (Exception e)
        {
            UpdateButtons();
            Label error = Ui.Wrapping(L.F("Could not read redeem-codes.json: {0}", e.Message), 700, gray: false);
            error.Dock = DockStyle.Top;
            Ui.SetRole(error, TextRole.Bad);
            body.Controls.Add(error);
            return;
        }

        uses = RedeemedCodesFile.Load();
        usesStamp = RedeemedCodesFile.Stamp();
        BuildBody();
        FillList(null);
        UpdateButtons();
    }

    // ------------------------------------------------------------------ layout

    private void BuildBody()
    {
        loading = true;
        enabledBox = new ThemedCheckBox { Text = L.T("Redeem codes are on"), AutoSize = true, Checked = file.Enabled, Margin = new Padding(3, 6, 12, 3) };
        enabledBox.CheckedChanged += (_, _) => OnGeneralChanged();
        wrongTries = new NumberBox { Minimum = 1, Maximum = 100, Value = Math.Clamp(file.MaxWrongTriesPerMinute, 1, 100), Width = 80, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };
        wrongTries.ValueChanged += (_, _) => OnGeneralChanged();
        tip.SetToolTip(enabledBox, L.T("Off: the Redeem code button answers that codes are off, and no code works."));
        tip.SetToolTip(wrongTries, L.T("A player who types this many wrong codes in one minute has to wait for the minute to end."));
        loading = false;

        HelpButton help = Ui.Help(L.T("Codes you hand out. A player types one with **Redeem code** in the game, or `/redeem CODE` in the chat.\n% Plugin Capital letters and spaces do not count.\n% Star A code can give plane XP, pilot XP, gold, iron, scrap, keys, ingredients and items, with a line of your own.\n% People **Works in total** limits it for everyone; **Each account can use it only once** limits each player.\n% Clock Optional dates (UTC) open and close it.\n% Restart **Save** applies at once: no restart. The uses are in `redeemed-codes.json`.\n[Redeem codes in the help](#codes)"),
            L.T("Redeem codes"));
        help.Margin = new Padding(8, 8, 3, 3);
        var general = HelpIds.Mark(Ui.WrapFlow(enabledBox, Ui.Text(L.T("Wrong codes allowed per minute:")), wrongTries, help), "switch");
        general.Dock = DockStyle.Top;

        // Left: the codes.
        list = Ui.Grid((L.T("Code"), 150), (L.T("Uses"), 80), (L.T("State"), 110), (L.T("Gives"), 300));
        list.RowHeight = 24;
        list.SelectedIndexChanged += (_, _) => OnSelect();
        countLabel = Ui.Note("");
        countLabel.Dock = DockStyle.Top;
        var addButton = Ui.Button(L.T("Add a code"), (_, _) => AddCode(duplicate: false));
        duplicateButton = Ui.Button(L.T("Duplicate"), (_, _) => AddCode(duplicate: true));
        removeButton = Ui.Danger(L.T("Remove"), (_, _) => RemoveCode());
        tip.SetToolTip(addButton, L.T("Makes a new code with a random text. Change the text on the right."));
        tip.SetToolTip(duplicateButton, L.T("Copies the selected code (what it gives and its limits) under a new random text."));
        tip.SetToolTip(removeButton, L.T("Takes the selected code out. Players can no longer use it; its uses stay in redeemed-codes.json."));
        var buttons = Ui.WrapFlow(addButton, duplicateButton, removeButton);
        buttons.Dock = DockStyle.Bottom;

        var left = HelpIds.Mark(new Panel { Dock = DockStyle.Fill }, "list");
        left.Controls.Add(Ui.Framed(list));
        left.Controls.Add(buttons);
        left.Controls.Add(countLabel);

        // Right: the selected code.
        editorBody = BuildEditor();
        emptyNote = Ui.Wrapping(L.T("Select a code on the left to change it, or add one."), 500, gray: true);
        emptyNote.Dock = DockStyle.Top;
        editorHost = HelpIds.Mark(new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10, 0, 0, 0) }, "editor");
        editorHost.Controls.Add(editorBody);
        editorHost.Controls.Add(emptyNote);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 560 };
        // The distance only holds once the container has its real width (it starts at the default 150).
        bool placed = false;
        split.SizeChanged += (_, _) =>
        {
            if (placed || split.Width < 500) return;
            placed = true;
            split.SplitterDistance = Math.Clamp((int)(split.Width * 0.45), 380, 640);
        };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(editorHost);

        body.Controls.Clear();
        body.Controls.Add(split);
        body.Controls.Add(general);
        ShowEditor(null);
    }

    private Control BuildEditor()
    {
        codeBox = new ThemedTextBox { Width = 260, MaxLength = RedeemCodeRules.MaxLength + 16, Margin = new Padding(3, 4, 3, 3) };
        messageBox = new ThemedTextBox { Width = 440, MaxLength = 300, Margin = new Padding(3, 4, 3, 3), PlaceholderText = L.T("The server lists what was given") };
        maxUses = new NumberBox { Minimum = 0, Maximum = 1_000_000_000, Width = 110, ThousandsSeparator = true, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };
        onePerAccount = new ThemedCheckBox { Text = L.T("Each account can use it only once"), AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        notBeforeBox = new ThemedTextBox { Width = 200, Margin = new Padding(3, 4, 3, 3), PlaceholderText = "2026-12-24" };
        expiresBox = new ThemedTextBox { Width = 200, Margin = new Padding(3, 4, 3, 3), PlaceholderText = "2026-12-31T23:59:00Z" };
        notBeforeHint = Ui.Note("");
        expiresHint = Ui.Note("");
        planeXp = new NumberBox { Minimum = 0, Maximum = 1_000_000_000, Width = 110, ThousandsSeparator = true, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };
        pilotXp = new NumberBox { Minimum = 0, Maximum = 1_000_000_000, Width = 110, ThousandsSeparator = true, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };

        GameConfigLists(out Dictionary<string, string> currencyIds, out Dictionary<string, string> ingredientIds);
        currencies = new RewardListEditor(currencyIds, withAmount: true, tip, L.T("currency id, for example gold"));
        ingredients = new RewardListEditor(ingredientIds, withAmount: true, tip, L.T("ingredient id"));
        items = new RewardListEditor(ItemCatalogNames.Load(), withAmount: false, tip, L.T("item id, for example armor_3"));

        usesLabel = Ui.Wrapping("", 520, gray: true);
        givesWarning = Ui.Wrapping("", 520, gray: false);
        Ui.SetRole(givesWarning, TextRole.Warn);

        tip.SetToolTip(codeBox, L.T("What the player types. Capital letters and spaces do not count. Up to 64 characters."));
        tip.SetToolTip(messageBox, L.T("The line the player reads when the code works. Empty: the server lists what was given."));
        tip.SetToolTip(maxUses, L.T("How many times the code works in total, for all accounts together. 0 = no limit."));
        tip.SetToolTip(onePerAccount, L.T("Off: the same account can use the code again, until the total above is reached."));
        tip.SetToolTip(notBeforeBox, L.T("Optional. UTC date, like 2026-12-24 or 2026-12-24T18:00:00Z. Before it the code answers \"not valid yet\"."));
        tip.SetToolTip(expiresBox, L.T("Optional. UTC date, like 2026-12-31 or 2026-12-31T23:59:00Z. After it the code answers \"expired\"."));
        tip.SetToolTip(planeXp, L.T("XP for the plane the player is flying. A player with no plane in the air gets a refusal and the code is not used up."));
        tip.SetToolTip(pilotXp, L.T("XP for the pilot (rank)."));

        codeBox.TextChanged += (_, _) => OnEdit();
        messageBox.TextChanged += (_, _) => OnEdit();
        maxUses.ValueChanged += (_, _) => OnEdit();
        onePerAccount.CheckedChanged += (_, _) => OnEdit();
        notBeforeBox.TextChanged += (_, _) => OnEdit();
        expiresBox.TextChanged += (_, _) => OnEdit();
        planeXp.ValueChanged += (_, _) => OnEdit();
        pilotXp.ValueChanged += (_, _) => OnEdit();
        currencies.Changed += OnEdit;
        ingredients.Changed += OnEdit;
        items.Changed += OnEdit;

        var table = Ui.Table(2);
        table.Dock = DockStyle.Top;
        Ui.AddRow(table, Ui.Text(L.T("Code:")), codeBox);
        Ui.AddRow(table, Ui.Text(L.T("Used:")), usesLabel);
        Ui.AddRow(table, Ui.Text(L.T("Message:")), messageBox);
        Ui.AddRow(table, Ui.Text(L.T("Works in total:")), Ui.Flow(maxUses, Ui.Note(L.T("times (0 = no limit)"))));
        Ui.AddRow(table, null, onePerAccount);
        Ui.AddRow(table, Ui.Text(L.T("Opens (UTC):")), Ui.Flow(notBeforeBox, notBeforeHint));
        Ui.AddRow(table, Ui.Text(L.T("Expires (UTC):")), Ui.Flow(expiresBox, expiresHint));
        Ui.AddRow(table, Ui.Text(L.T("Plane XP:")), planeXp);
        Ui.AddRow(table, Ui.Text(L.T("Pilot XP:")), pilotXp);
        Ui.AddRow(table, TopLabel(L.T("Currencies:")), currencies);
        Ui.AddRow(table, TopLabel(L.T("Ingredients:")), ingredients);
        Ui.AddRow(table, TopLabel(L.T("Items:")), items);
        Ui.AddRow(table, null, givesWarning);
        foreach (RewardListEditor editor in new[] { currencies, ingredients, items }) editor.Margin = new Padding(3, 3, 3, 8);

        var host = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        host.Controls.Add(table);
        return host;
    }

    private static Label TopLabel(string text)
    {
        Label label = Ui.Text(text);
        label.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        return label;
    }

    // The currencies and ingredients of the game (the ids the server knows), for the boxes that complete them.
    private void GameConfigLists(out Dictionary<string, string> currencyIds, out Dictionary<string, string> ingredientIds)
    {
        currencyIds = new Dictionary<string, string>(StringComparer.Ordinal);
        ingredientIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string id in context.GameData.Currencies) currencyIds[id] = "";
        foreach (string id in context.GameData.Ingredients) ingredientIds[id] = "";
    }

    // ------------------------------------------------------------------ the list

    private void FillList(RedeemCodeEntry? select)
    {
        loading = true;
        try
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (RedeemCodeEntry entry in file.Codes)
            {
                var item = new ListViewItem(entry.Key) { Tag = entry };
                item.SubItems.Add("");
                item.SubItems.Add("");
                item.SubItems.Add("");
                list.Items.Add(item);
                FillRow(item);
                if (ReferenceEquals(entry, select)) item.Selected = true;
            }
            list.EndUpdate();
        }
        finally
        {
            loading = false;
        }
        UpdateCount();
        OnSelect();
    }

    private void FillRow(ListViewItem item)
    {
        var entry = (RedeemCodeEntry)item.Tag!;
        int used = UsesOf(entry);
        item.Text = entry.Key.Length > 0 ? entry.Key : L.T("(no text)");
        item.SubItems[1].Text = entry.MaxUses > 0 ? used + " / " + entry.MaxUses : used.ToString();
        item.SubItems[2].Text = StateText(entry.StateAt(DateTime.UtcNow, used));
        item.SubItems[3].Text = entry.GivesText();
    }

    private int UsesOf(RedeemCodeEntry entry) => uses.TryGetValue(entry.Key, out RedeemedUse? use) ? use.Uses : 0;

    private static string StateText(RedeemCodeState state) => state switch
    {
        RedeemCodeState.NotYet => L.T("Not open yet"),
        RedeemCodeState.Expired => L.T("Expired"),
        RedeemCodeState.UsedUp => L.T("Used up"),
        _ => L.T("Active")
    };

    private void UpdateCount()
    {
        int used = file.Codes.Count(c => UsesOf(c) > 0);
        Ui.SetStatus(countLabel, file.Codes.Count == 0
            ? L.T("No codes yet. Add one, give it rewards and save: players can use it at once.")
            : L.F("{0} code(s), {1} of them used so far.", file.Codes.Count, used), TextRole.Muted);
    }

    // The selected row of the list, or null.
    private ListViewItem? SelectedRow() => list.SelectedItems.Count > 0 ? list.SelectedItems[0] : null;

    private void OnSelect()
    {
        if (loading) return;
        ListViewItem? row = SelectedRow();
        duplicateButton.Enabled = removeButton.Enabled = row != null;
        ShowEditor(row?.Tag as RedeemCodeEntry);
    }

    // ------------------------------------------------------------------ the editor

    private void ShowEditor(RedeemCodeEntry? entry)
    {
        current = entry;
        editorBody.Visible = entry != null;
        emptyNote.Visible = entry == null;
        duplicateButton.Enabled = removeButton.Enabled = entry != null;
        if (entry == null) return;

        loading = true;
        try
        {
            codeBox.Text = entry.Code;
            messageBox.Text = entry.Message;
            maxUses.Value = Math.Clamp(entry.MaxUses, 0, (int)maxUses.Maximum);
            onePerAccount.Checked = entry.OneUsePerAccount;
            notBeforeBox.Text = entry.NotBefore;
            expiresBox.Text = entry.Expires;
            planeXp.Value = Math.Clamp(entry.PlaneXp, 0, (int)planeXp.Maximum);
            pilotXp.Value = Math.Clamp(entry.PilotXp, 0, (int)pilotXp.Maximum);
            currencies.SetAmounts(entry.Currencies);
            ingredients.SetAmounts(entry.Ingredients);
            items.SetIds(entry.Items);
        }
        finally
        {
            loading = false;
        }
        ShowDateHints();
        ShowDetails(entry);
    }

    // Something in the editor changed: the code takes it, the row follows and the file waits to be saved.
    private void OnEdit()
    {
        if (loading || current == null) return;
        current.Code = codeBox.Text;
        current.Message = messageBox.Text.Trim();
        current.MaxUses = (int)maxUses.Value;
        current.OneUsePerAccount = onePerAccount.Checked;
        current.NotBefore = notBeforeBox.Text.Trim();
        current.Expires = expiresBox.Text.Trim();
        current.PlaneXp = (int)planeXp.Value;
        current.PilotXp = (int)pilotXp.Value;
        current.Currencies = currencies.GetAmounts();
        current.Ingredients = ingredients.GetAmounts();
        current.Items = items.GetIds();

        ListViewItem? row = SelectedRow();
        if (row != null && ReferenceEquals(row.Tag, current)) FillRow(row);
        ShowDateHints();
        ShowDetails(current);
        MarkDirty();
    }

    private void ShowDateHints()
    {
        SetDateHint(notBeforeHint, notBeforeBox.Text);
        SetDateHint(expiresHint, expiresBox.Text);
    }

    private static void SetDateHint(Label label, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) Ui.SetStatus(label, L.T("no limit"), TextRole.Muted);
        else if (!RedeemCodeRules.TryDate(text, out DateTime utc)) Ui.SetStatus(label, L.T("Not a date. Use 2026-12-24 or 2026-12-24T18:00:00Z."), TextRole.Bad);
        else Ui.SetStatus(label, L.F("{0} UTC = {1} on this PC", utc.ToString("yyyy-MM-dd HH:mm"), utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")), TextRole.Good);
    }

    // The line about uses, and a warning when the code would do nothing.
    private void ShowDetails(RedeemCodeEntry entry)
    {
        string text;
        if (entry.Key.Length > 0 && uses.TryGetValue(entry.Key, out RedeemedUse? use) && use.Uses > 0)
        {
            text = L.F("{0} time(s) by {1} account(s).", use.Uses, use.Accounts);
            if (entry.MaxUses > 0) text += " " + L.F("{0} left.", Math.Max(0, entry.MaxUses - use.Uses));
            if (use.LastUsedUtc.Length > 0) text += " " + L.F("Last use: {0} UTC by {1}.", use.LastUsedUtc, use.LastPlayer.Length > 0 ? use.LastPlayer : "?");
        }
        else text = L.T("Not used yet.");
        Ui.SetStatus(usesLabel, text, TextRole.Muted);

        bool gives = entry.GivesText().Length > 0;
        string warning = !gives && entry.Message.Length == 0 ? L.T("This code gives nothing. Add a reward or a message.")
            : !gives ? L.T("This code gives nothing, it only shows the message.") : "";
        givesWarning.Visible = warning.Length > 0;
        Ui.SetStatus(givesWarning, warning, TextRole.Warn);
    }

    // ------------------------------------------------------------------ changes of the list

    private void OnGeneralChanged()
    {
        if (loading) return;
        file.Enabled = enabledBox.Checked;
        file.MaxWrongTriesPerMinute = (int)wrongTries.Value;
        MarkDirty();
    }

    private void AddCode(bool duplicate)
    {
        RedeemCodeEntry? source = duplicate ? SelectedRow()?.Tag as RedeemCodeEntry : null;
        RedeemCodeEntry entry = source != null ? source.Clone() : new RedeemCodeEntry { PilotXp = 100 };
        entry.Code = RandomCode();
        int at = source != null ? file.Codes.IndexOf(source) + 1 : file.Codes.Count;
        file.Codes.Insert(Math.Clamp(at, 0, file.Codes.Count), entry);
        FillList(entry);
        MarkDirty();
        codeBox.Focus();
        codeBox.SelectAll();
    }

    private string RandomCode()
    {
        while (true)
        {
            var chars = new char[8];
            for (int i = 0; i < chars.Length; i++) chars[i] = CodeLetters[random.Next(CodeLetters.Length)];
            string code = new string(chars);
            if (!file.Codes.Any(c => c.Key == code)) return code;
        }
    }

    private void RemoveCode()
    {
        if (SelectedRow()?.Tag is not RedeemCodeEntry entry) return;
        string name = entry.Key.Length > 0 ? entry.Key : L.T("this code");
        if (!Ui.Confirm(FindForm(), L.F("Remove {0}?\n\nPlayers can no longer use it once you save. Its uses stay in redeemed-codes.json.", name))) return;
        int at = file.Codes.IndexOf(entry);
        file.Codes.Remove(entry);
        FillList(file.Codes.Count > 0 ? file.Codes[Math.Min(at, file.Codes.Count - 1)] : null);
        MarkDirty();
    }

    // ------------------------------------------------------------------ the server writes the uses

    private void RefreshUses()
    {
        if (list == null || list.IsDisposed) return;
        string stamp = RedeemedCodesFile.Stamp();
        if (stamp == usesStamp) return;
        usesStamp = stamp;
        uses = RedeemedCodesFile.Load();
        foreach (ListViewItem row in list.Items) FillRow(row);
        UpdateCount();
        if (current != null) ShowDetails(current);
    }

    // ------------------------------------------------------------------ saving

    private void MarkDirty()
    {
        dirty = true;
        UpdateButtons();
        Ui.SetStatus(statusLabel, L.T("Not saved yet."), TextRole.Warn);
    }

    private void UpdateButtons()
    {
        saveButton.Enabled = dirty;
        undoButton.Enabled = dirty;
    }

    private void Save()
    {
        ValidateChildren();
        List<string> problems = file.Problems();
        if (problems.Count > 0)
        {
            Ui.ShowError(FindForm(), L.T("Fix this before saving:") + "\n\n" + string.Join("\n", problems));
            return;
        }

        try
        {
            string path = RedeemCodeFile.FilePath;
            string text = TextFiles.ReadKeepingBom(path, out bool hasBom);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            Dictionary<string, string> values = file.ToRawValues(newline);
            string result = JsoncFile.ApplyChanges(text, values, out List<string> missing);
            if (missing.Count > 0) result = StoreRules.AppendMissing(result, values, missing, newline);
            using (System.Text.Json.JsonDocument.Parse(result, JsoncFile.ParseOptions)) { }
            TextFiles.WriteAtomic(path, result, hasBom);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save redeem-codes.json:\n{0}", e.Message));
            return;
        }

        // The file keeps the codes the way the server reads them (no spaces, upper case): the list shows the same.
        foreach (RedeemCodeEntry entry in file.Codes) entry.Code = entry.Key;
        foreach (ListViewItem row in list.Items) FillRow(row);
        if (current != null)
        {
            loading = true;
            codeBox.Text = current.Code;
            loading = false;
        }
        dirty = false;
        loadedStamp = File.GetLastWriteTimeUtc(RedeemCodeFile.FilePath);
        warnedExternal = false;
        UpdateButtons();
        Ui.SetStatus(statusLabel, L.F("Saved at {0}. The server reads the file again by itself.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
    }

    // The server creates the file the first time it runs; this writes a small one when the host wants to make codes before that.
    private void CreateFile()
    {
        try
        {
            TextFiles.WriteAtomic(RedeemCodeFile.FilePath, RedeemCodeFile.NewFileText(Environment.NewLine), false);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not create redeem-codes.json:\n{0}", e.Message));
            return;
        }
        Reload();
    }

    // Another program (Notepad, the server creating the file) changed redeem-codes.json.
    private void CheckFile()
    {
        bool exists = File.Exists(RedeemCodeFile.FilePath);
        DateTime stamp = exists ? File.GetLastWriteTimeUtc(RedeemCodeFile.FilePath) : DateTime.MinValue;
        if (stamp == loadedStamp) return;
        if (!dirty)
        {
            Reload();
            return;
        }
        if (!warnedExternal)
        {
            warnedExternal = true;
            Ui.SetStatus(statusLabel, L.T("redeem-codes.json changed outside the launcher. Saving writes the codes of this page over it (Undo changes loads the file again)."), TextRole.Warn);
        }
    }

    private void OnGameDataChanged()
    {
        // The currencies and ingredients come from the game: offer them again (unless there are edits not saved).
        if (!dirty) Reload();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            context.GameDataChanged -= OnGameDataChanged;
            watchTimer.Stop();
            watchTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
