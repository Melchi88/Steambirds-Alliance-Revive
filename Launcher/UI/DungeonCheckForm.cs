using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The window of "Check dungeon" (DungeonCheck): runs the check of a procedural dungeon on another thread and shows the report.
internal sealed class DungeonCheckForm : Form
{
    private readonly string folder;
    private readonly NumberBox seedsBox;
    private readonly Label status;
    private readonly ThemedTextBox output;
    private readonly ThemedButton run;
    private bool running;

    public DungeonCheckForm(string folder)
    {
        this.folder = folder;
        Text = L.F("Check dungeon: {0}", folder);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(760, 480);
        ClientSize = new Size(900, 640);
        ShowInTaskbar = false;

        seedsBox = new NumberBox { Minimum = 10, Maximum = 5000, Value = 300, Width = 90, TextAlign = HorizontalAlignment.Right };
        run = Ui.Primary(L.T("Check again"), (_, _) => Start());
        status = Ui.Note("");
        var top = Ui.WrapFlow(Ui.Text(L.T("Seeds to try:")), seedsBox, run, status,
            Ui.Help(L.T("Reads the folder as the server does, makes a layout from each seed (1, 2, 3...), assembles its map and runs the checks of the map editor on it. A room that stays out of every layout is listed: its doors probably fit nothing. A few seeds that make no layout are normal (the server tries another); many are a sign that the rooms do not fit together."),
                L.T("Check dungeon")));
        top.Dock = DockStyle.Top;
        top.Padding = new Padding(4);

        output = new ThemedTextBox
        {
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 10f)
        };
        Controls.Add(Ui.Framed(output));
        Controls.Add(top);
        Theme.AttachWindow(this);
        Shown += (_, _) => Start();
    }

    private async void Start()
    {
        if (running) return;
        running = true;
        run.Enabled = false;
        int seeds = (int)seedsBox.Value;
        output.Text = "";
        Ui.SetStatus(status, L.T("Checking..."), TextRole.Muted);
        DungeonCheckReport report;
        try
        {
            report = await Task.Run(() => DungeonCheck.Run(folder, seeds, n =>
            {
                if (n % 20 == 0 && IsHandleCreated && !IsDisposed) BeginInvoke(() => Ui.SetStatus(status, L.F("Checking... seed {0} of {1}", n, seeds), TextRole.Muted));
            }));
        }
        catch (Exception e)
        {
            Ui.SetStatus(status, e.Message, TextRole.Bad);
            output.Text = e.ToString();
            running = false;
            run.Enabled = true;
            return;
        }
        if (IsDisposed) return;
        output.Text = report.Text().Replace("\r\n", "\n").Replace("\n", "\r\n");
        Ui.SetStatus(status, report.Clean ? L.T("No problem found.") : L.F("{0} problem(s) found.", Math.Max(1, report.Problems.Count)), report.Clean ? TextRole.Good : TextRole.Bad);
        running = false;
        run.Enabled = true;
    }
}
