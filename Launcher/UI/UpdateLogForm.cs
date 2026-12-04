using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The long update log (docs\update-notes), for the versions the welcome page is showing. English, as the notes are.
internal static class UpdateLogForm
{
    public static void Show(IWin32Window? owner, IReadOnlyList<ReleaseNotes.Document> docs)
    {
        List<ReleaseNotes.Document> withLog = docs.Where(d => !string.IsNullOrEmpty(d.FullLog)).ToList();
        if (withLog.Count == 0) return;

        using var form = new Form();
        form.SuspendLayout();
        form.AutoScaleDimensions = new SizeF(96F, 96F);
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.Text = withLog.Count == 1 ? L.F("Update notes {0}", withLog[0].VersionText) : L.T("Update notes");
        form.StartPosition = FormStartPosition.CenterParent;
        form.MinimizeBox = false;
        form.ShowInTaskbar = false;
        form.ClientSize = new Size(760, 640);
        form.MinimumSize = new Size(480, 320);

        var box = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            HideSelection = true,
            Font = Theme.Heading(9.5f),
            Text = string.Join("\r\n\r\n", withLog.Select(d => d.FullLog))
        };
        form.Shown += (_, _) =>
        {
            box.SelectionStart = 0;
            box.SelectionLength = 0;
        };
        var close = Ui.Button(L.T("Close"), (_, _) => form.Close());
        FlowLayoutPanel buttons = Ui.Flow(close);
        buttons.Dock = DockStyle.Bottom;
        buttons.FlowDirection = FlowDirection.RightToLeft;
        buttons.Padding = new Padding(0, 8, 0, 0);
        form.CancelButton = close;

        var root = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12) };
        root.Controls.Add(box);
        root.Controls.Add(buttons);
        form.Controls.Add(root);
        form.ResumeLayout(true);
        Theme.AttachWindow(form);
        form.ShowDialog(owner);
    }
}
