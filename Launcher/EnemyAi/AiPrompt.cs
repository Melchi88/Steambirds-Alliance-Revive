using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// A small "type a name" dialog.
internal static class AiPrompt
{
    public static string? Ask(IWin32Window owner, string title, string label, string initial)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(380, 112),
            AutoScaleMode = AutoScaleMode.Dpi
        };
        var caption = new Label { Text = label, AutoSize = false, Left = 12, Top = 12, Width = 356, Height = 20 };
        var box = new ThemedTextBox { Text = initial, Left = 12, Top = 36, Width = 356 };
        var ok = new ThemedButton { Text = L.T("OK"), DialogResult = DialogResult.OK, Left = 212, Top = 72, Width = 75 };
        var cancel = new ThemedButton { Text = L.T("Cancel"), DialogResult = DialogResult.Cancel, Left = 293, Top = 72, Width = 75 };
        form.Controls.AddRange(new Control[] { caption, box, ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        Theme.AttachWindow(form);
        box.SelectAll();
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
    }

    // "Repeat this piece": how many more copies, how many degrees each one is turned from the one before (a ring), and whether
    // the number at the end of the id and of the unit name goes up by one in each copy (number01, number02...). Null = cancelled.
    public static (int Copies, float Step, bool CountUp)? AskRepeat(IWin32Window owner, string title, string hint, int copies, float step)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(440, 232),
            AutoScaleMode = AutoScaleMode.Dpi
        };
        var caption = new Label { Text = hint, AutoSize = false, Left = 12, Top = 10, Width = 416, Height = 62 };
        var copiesLabel = new Label { Text = L.T("More copies"), AutoSize = false, Left = 12, Top = 84, Width = 200, Height = 20 };
        var copiesBox = new NumberBox { Minimum = 1, Maximum = 29, Increment = 1, DecimalPlaces = 0, Value = Math.Clamp(copies, 1, 29), Left = 220, Top = 80, Width = 80 };
        var stepLabel = new Label { Text = L.T("Degrees between copies"), AutoSize = false, Left = 12, Top = 114, Width = 200, Height = 20 };
        var stepBox = new NumberBox
        {
            Minimum = -360, Maximum = 360, Increment = 1, DecimalPlaces = 1,
            Value = (decimal)Math.Clamp(step, -360f, 360f), Left = 220, Top = 110, Width = 80
        };
        var countUp = new ThemedCheckBox
        {
            Text = L.T("Count the id and the unit up (01, 02, 03...)"), Checked = true, AutoSize = true, Left = 12, Top = 146
        };
        var ok = new ThemedButton { Text = L.T("OK"), DialogResult = DialogResult.OK, Left = 272, Top = 192, Width = 75 };
        var cancel = new ThemedButton { Text = L.T("Cancel"), DialogResult = DialogResult.Cancel, Left = 353, Top = 192, Width = 75 };
        form.Controls.AddRange(new Control[] { caption, copiesLabel, copiesBox, stepLabel, stepBox, countUp, ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        Theme.AttachWindow(form);
        if (form.ShowDialog(owner) != DialogResult.OK) return null;
        return ((int)copiesBox.Value, (float)stepBox.Value, countUp.Checked);
    }
}
