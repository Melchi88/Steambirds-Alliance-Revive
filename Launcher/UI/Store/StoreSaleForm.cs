using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "When is it on sale?": the dates and the percent of one planned sale (or of several products at once: the same window for all of them).
// A sale can start and end at a moment, or be on already / never end; the percent can be the shared one of the Sales tab or its own.
// The dates are the host's local time, like "Opens at" of the dungeons.
internal sealed class StoreSaleForm : Form
{
    private readonly ThemedCheckBox startsBox;
    private readonly ThemedCheckBox endsBox;
    private readonly DateTimeBox startsPicker;
    private readonly DateTimeBox endsPicker;
    private readonly ThemedCheckBox ownPercent;
    private readonly NumberBox percent;
    private readonly Label problem;

    public string From { get; private set; } = "";
    public string Until { get; private set; } = "";
    public int? DiscountPercent { get; private set; }

    // names: the product(s) this is for. sharedPercent: the percent of the Sales tab. current: the sale being edited (null = a new one).
    public StoreSaleForm(IReadOnlyList<string> names, int sharedPercent, StoreSaleRule? current)
    {
        Text = L.T("When is it on sale?");
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(560, 372);
        Padding = new Padding(14);

        string what = names.Count == 1 ? names[0] : L.F("{0} products", names.Count);
        Label title = Ui.Heading(what);
        title.Dock = DockStyle.Top;
        Label list = Ui.Wrapping(names.Count > 1 ? string.Join(", ", names.Take(8)) + (names.Count > 8 ? ", ..." : "") : L.T("It goes on the Sales shelf of the General Store between these two moments."), 520, gray: true);
        list.Dock = DockStyle.Top;

        DateTime now = DateTime.Now;
        DateTime from = current?.FromTime ?? new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
        DateTime until = current?.UntilTime ?? from.AddDays(1);

        startsBox = new ThemedCheckBox { Text = L.T("Starts at"), AutoSize = true, Checked = current == null || current.FromTime.HasValue };
        endsBox = new ThemedCheckBox { Text = L.T("Ends at"), AutoSize = true, Checked = current == null || current.UntilTime.HasValue };
        startsPicker = Picker(from);
        endsPicker = Picker(until);
        startsBox.CheckedChanged += (_, _) => Refresh2();
        endsBox.CheckedChanged += (_, _) => Refresh2();
        startsPicker.ValueChanged += (_, _) => Refresh2();
        endsPicker.ValueChanged += (_, _) => Refresh2();

        ownPercent = new ThemedCheckBox { Text = L.F("Its own percent (the shared one is {0}%)", sharedPercent), AutoSize = true, Checked = current?.DiscountPercent.HasValue == true };
        percent = new NumberBox { Minimum = 0, Maximum = 100, Value = current?.DiscountPercent ?? sharedPercent, Width = 80, TextAlign = HorizontalAlignment.Right };
        ownPercent.CheckedChanged += (_, _) => Refresh2();

        var table = Ui.Table(2);
        table.Dock = DockStyle.Top;
        Ui.AddRow(table, startsBox, startsPicker);
        Ui.AddRow(table, endsBox, endsPicker);
        Ui.AddRow(table, ownPercent, percent);

        Label presetsLabel = Ui.Note(L.T("Quick choices:"));
        var presets = Ui.WrapFlow(presetsLabel,
            Ui.Button(L.T("Today"), (_, _) => Preset(DateTime.Today, DateTime.Today.AddDays(1))),
            Ui.Button(L.T("Next 24 hours"), (_, _) => Preset(NextHour(), NextHour().AddHours(24))),
            Ui.Button(L.T("This weekend"), (_, _) => Weekend()),
            Ui.Button(L.T("Next 7 days"), (_, _) => Preset(NextHour(), NextHour().AddDays(7))),
            Ui.Button(L.T("Always on"), (_, _) => { startsBox.Checked = false; endsBox.Checked = false; }));
        presets.Dock = DockStyle.Top;

        problem = Ui.Wrapping("", 520, gray: false);
        problem.Dock = DockStyle.Top;
        Ui.SetRole(problem, TextRole.Bad);

        Label explain = Ui.Wrapping(L.T("The percent comes off on top of the store's own discount and of the product's own discount. The shelf holds four products at a time: if more are on at once, the ones that start first are shown. An ended sale stays in the list until you remove it."), 520, gray: true);
        explain.Dock = DockStyle.Top;

        ThemedButton ok = Ui.Primary(L.T("Save"), (_, _) => Accept());
        ThemedButton cancel = Ui.Button(L.T("Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        footer.Controls.Add(cancel);
        footer.Controls.Add(ok);

        Controls.Add(footer);
        Controls.Add(explain);
        Controls.Add(problem);
        Controls.Add(presets);
        Controls.Add(table);
        Controls.Add(list);
        Controls.Add(title);
        CancelButton = cancel;
        Refresh2();
        Theme.AttachWindow(this);
    }

    private static DateTimeBox Picker(DateTime value) => new DateTimeBox { Value = value };

    private static DateTime NextHour()
    {
        DateTime now = DateTime.Now;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);
    }

    private void Preset(DateTime from, DateTime until)
    {
        startsBox.Checked = true;
        endsBox.Checked = true;
        startsPicker.Value = from;
        endsPicker.Value = until;
    }

    // Friday 18:00 to Monday 00:00 (this one, or the next if it is past).
    private void Weekend()
    {
        DateTime day = DateTime.Today;
        int toFriday = ((int)DayOfWeek.Friday - (int)day.DayOfWeek + 7) % 7;
        DateTime start = day.AddDays(toFriday).AddHours(18);
        if (start.AddDays(3).AddHours(-18) <= DateTime.Now) start = start.AddDays(7);
        Preset(start, start.AddHours(-18).AddDays(3));
    }

    private void Refresh2()
    {
        startsPicker.Enabled = startsBox.Checked;
        endsPicker.Enabled = endsBox.Checked;
        percent.Enabled = ownPercent.Checked;
        problem.Text = (startsBox.Checked && !startsPicker.IsValid) || (endsBox.Checked && !endsPicker.IsValid) ? L.T("Type a date as 2026-12-24 18:00 (or press Up and Down on a part of it).")
            : startsBox.Checked && endsBox.Checked && endsPicker.Value <= startsPicker.Value ? L.T("It has to end after it starts.") : "";
    }

    private void Accept()
    {
        ValidateChildren();
        Refresh2();
        if (problem.Text.Length > 0) return;
        From = startsBox.Checked ? startsPicker.Value.ToString(StoreSaleRule.TimeFormat, System.Globalization.CultureInfo.InvariantCulture) : "";
        Until = endsBox.Checked ? endsPicker.Value.ToString(StoreSaleRule.TimeFormat, System.Globalization.CultureInfo.InvariantCulture) : "";
        DiscountPercent = ownPercent.Checked ? (int)percent.Value : null;
        DialogResult = DialogResult.OK;
        Close();
    }
}
