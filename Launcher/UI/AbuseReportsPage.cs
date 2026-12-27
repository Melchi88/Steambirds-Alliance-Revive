using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Abuse reports" page of the Server tab: what the players reported from the friend list of the game (cheating, chat, other). The Quieter
// plugin sends each report to the host of the server, which adds it to abuse-reports.txt (Server\Admin\AbuseReports.cs; docs\admin-tools.md).
// The page only reads the file: it lists the reports, the newest first, and shows the one picked in full (the reason, the links and the chat lines
// before the report). What to do about a report is up to the host: the server bans and mutes nobody by itself.
internal sealed class AbuseReportsPage : UserControl
{
    private readonly ToolTip tip;
    private readonly ThemedListView list;
    private readonly ThemedComboBox typeFilter;
    private readonly ThemedTextBox detail;
    private readonly Label summary;
    private readonly ThemedButton copyButton;
    private readonly System.Windows.Forms.Timer watchTimer;

    private List<AbuseReportEntry> reports = new List<AbuseReportEntry>();
    private string stamp = "\0";
    private bool filling;

    public AbuseReportsPage(LauncherContext context)
    {
        tip = context.ToolTip;

        summary = Ui.Note("");
        summary.Dock = DockStyle.Top;
        summary.AutoSize = true;

        typeFilter = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Margin = new Padding(3, 4, 3, 3) };
        typeFilter.SelectedIndexChanged += (_, _) => FillList();
        tip.SetToolTip(typeFilter, L.T("Shows only the reports of one kind."));

        copyButton = Ui.Button(L.T("Copy report"), (_, _) => CopySelected());
        tip.SetToolTip(copyButton, L.T("Copies the text of the selected report, to paste it where you keep your notes."));
        HelpButton help = Ui.Help(L.T("% Warning What players send with **Report** in the friend list of the game: cheating, chat or other.\n% Plugin The player needs the Quieter plugin with **Abuse reports go to the host** on; without the plugin the game sends them to its original developer.\n% Folder They are kept in `abuse-reports.txt` in the server folder.\n% Info **(not verified)** = the server could not confirm which player sent it.\n[Abuse reports in the help](#reports)"),
            L.T("Abuse reports"));
        help.Margin = new Padding(8, 8, 3, 3);
        var toolbar = HelpIds.Mark(Ui.WrapFlow(
            Ui.Button(L.T("Open abuse-reports.txt"), (_, _) => OpenFile()),
            Ui.Button(L.T("Open the folder"), (_, _) => Ui.OpenFolder(FindForm(), LauncherPaths.ServerFolder)),
            copyButton,
            Ui.Text(L.T("Kind:")),
            typeFilter,
            help), "actions");
        toolbar.Dock = DockStyle.Top;

        list = Ui.Grid((L.T("When"), 130), (L.T("Kind"), 90), (L.T("Reported"), 150), (L.T("Reported by"), 260), (L.T("Reason"), 400));
        list.RowHeight = 24;
        list.SelectedIndexChanged += (_, _) => ShowSelected();

        detail = new ThemedTextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Font = new Font(FontFamily.GenericMonospace, Font.SizeInPoints)
        };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 280 };
        // The distance only holds once the container has its real height (it starts at the default 150).
        bool placed = false;
        split.SizeChanged += (_, _) =>
        {
            if (placed || split.Height < 300) return;
            placed = true;
            split.SplitterDistance = Math.Clamp((int)(split.Height * 0.55), 160, 520);
        };
        split.Panel1.Controls.Add(HelpIds.Mark(Ui.Framed(list), "list"));
        Label detailTitle = Ui.Bold(L.T("The selected report"));
        detailTitle.Dock = DockStyle.Top;
        split.Panel2.Controls.Add(HelpIds.Mark(Ui.Framed(detail), "report"));
        split.Panel2.Controls.Add(detailTitle);

        Controls.Add(split);
        Controls.Add(summary);
        Controls.Add(toolbar);

        watchTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        // Only while the page is on screen: a closed page has nothing to refresh (and it reads the files when it is shown again).
        watchTimer.Tick += (_, _) =>
        {
            if (Visible) Reload(false);
        };
        VisibleChanged += (_, _) =>
        {
            if (Visible) Reload(false);
        };
        watchTimer.Start();
        Reload(true);
    }

    private void OpenFile()
    {
        if (File.Exists(AbuseReportFile.FilePath)) Ui.OpenFile(FindForm(), AbuseReportFile.FilePath);
        else Ui.ShowInfo(FindForm(), L.T("abuse-reports.txt does not exist yet: the server creates it when the first report arrives."));
    }

    private void Reload(bool force)
    {
        string now = AbuseReportFile.Stamp();
        if (!force && now == stamp) return;
        stamp = now;
        reports = AbuseReportFile.Load();

        // The kinds that exist, keeping the one that was picked.
        string? picked = typeFilter.SelectedItem as string;
        string all = L.T("All");
        filling = true;
        typeFilter.Items.Clear();
        typeFilter.Items.Add(all);
        foreach (string type in reports.Select(r => r.Type).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.OrdinalIgnoreCase))
            typeFilter.Items.Add(type);
        int index = picked != null ? typeFilter.Items.IndexOf(picked) : 0;
        typeFilter.SelectedIndex = index >= 0 ? index : 0;
        filling = false;
        FillList();
    }

    private void FillList()
    {
        if (filling) return;
        string all = L.T("All");
        string? kind = typeFilter.SelectedItem as string;
        IEnumerable<AbuseReportEntry> shown = reports;
        if (kind != null && kind != all) shown = shown.Where(r => string.Equals(r.Type, kind, StringComparison.OrdinalIgnoreCase));

        // Keeps the same report selected when the file grew.
        string? selectedRaw = SelectedReport()?.Raw;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (AbuseReportEntry report in shown)
        {
            string reportedBy = report.Reporter.Replace("(unverified: no login session)", L.T("(not verified)")).Trim();
            var item = new ListViewItem(report.LocalTime) { Tag = report };
            item.SubItems.Add(report.Type);
            item.SubItems.Add(report.ReportedName);
            item.SubItems.Add(reportedBy);
            item.SubItems.Add(report.Reason);
            list.Items.Add(item);
            if (report.Raw == selectedRaw) item.Selected = true;
        }
        list.EndUpdate();

        Ui.SetStatus(summary, reports.Count == 0
            ? L.T("No reports yet. They arrive when a player uses Report in the friend list of the game (the Quieter plugin must be on: setting Abuse reports go to the host).")
            : list.Items.Count == reports.Count
                ? L.F("{0} report(s), the newest first.", reports.Count)
                : L.F("{0} of {1} report(s), the newest first.", list.Items.Count, reports.Count), TextRole.Muted);
        ShowSelected();
    }

    private AbuseReportEntry? SelectedReport() => list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as AbuseReportEntry : null;

    private void ShowSelected()
    {
        AbuseReportEntry? report = SelectedReport();
        copyButton.Enabled = report != null;
        string text = report?.Raw ?? "";
        if (detail.Text != text) detail.Text = text;
    }

    private void CopySelected()
    {
        AbuseReportEntry? report = SelectedReport();
        if (report == null) return;
        try
        {
            Clipboard.SetText(report.Raw);
        }
        catch (Exception)
        {
            Ui.ShowError(FindForm(), L.T("Could not copy to the clipboard. Select the text and press Ctrl+C."));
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
