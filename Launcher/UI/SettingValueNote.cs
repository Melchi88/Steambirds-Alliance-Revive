namespace SteambirdsLauncher.UI;

// The caption beside a number box on the settings pages (SettingsPage). A setting that declares a ValueNote in SettingLabels (the -1 that
// means "the game's value", or a 0 that does) gets a short muted note beside its box while the box holds that value, so the number is not
// a bare -1. A setting that declares none keeps its plain box: no other page changes.
internal static class SettingValueNote
{
    // The control the tile shows for this number box: the box itself, or the box with its caption. The caption takes the rest of the
    // tile's width and goes on a second line when the window is narrow, so none of it is lost.
    public static Control Wrap(NumberBox number, string key)
    {
        string text = SettingLabels.NoteFor(key, out decimal special);
        if (text.Length == 0) return number;

        var note = new Label
        {
            Text = "= " + text,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(8, 0, 0, 0)
        };
        Ui.SetRole(note, TextRole.Muted);

        var row = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Dock = DockStyle.Fill
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        number.Margin = Padding.Empty;
        row.Controls.Add(number, 0, 0);
        row.Controls.Add(note, 1, 0);

        // The caption may use what the tile leaves beside the box; a longer text wraps.
        void Fit()
        {
            int room = Math.Max(60, row.ClientSize.Width - number.Width - number.Margin.Horizontal - note.Margin.Horizontal);
            if (note.MaximumSize.Width != room) note.MaximumSize = new Size(room, 0);
        }
        row.SizeChanged += (_, _) => Fit();
        void Show() => note.Visible = number.Value == special;
        number.ValueChanged += (_, _) => Show();
        Show();
        return row;
    }
}
