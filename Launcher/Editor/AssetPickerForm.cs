using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The window that opens under an asset field: an AssetBrowser (filter, tree of areas, kinds, tiles that go from big pictures to a plain
// list). The single mode closes when a tile is chosen, on Escape and when it loses the focus (the same way as the old unit picker); the
// multiple mode (a list of assets) stays until OK or Escape.
internal sealed class AssetPickerForm : Form
{
    private readonly AssetBrowser browser;
    private bool closing;

    public AssetPickerForm(AssetCatalog catalog, string current, bool allowEmpty, string emptyText)
        : this(catalog, current.Length > 0 ? new[] { current } : Array.Empty<string>(), false, allowEmpty, emptyText)
    {
    }

    public AssetPickerForm(AssetCatalog catalog, IEnumerable<string> current)
        : this(catalog, current, true, false, "")
    {
    }

    private AssetPickerForm(AssetCatalog catalog, IEnumerable<string> current, bool multi, bool allowEmpty, string emptyText)
    {
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = L.T(catalog.Title);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = catalog.WindowSize;
        KeyPreview = true;

        browser = new AssetBrowser(catalog, multi, false, emptyText);
        List<string> chosen = current.ToList();
        List<string> names = catalog.Names().ToList();
        // A value the catalog does not list (a community map, an older name) still gets its own tile, so it can be seen and kept.
        foreach (string value in chosen)
            if (value.Length > 0 && !names.Contains(value, StringComparer.OrdinalIgnoreCase)) names.Add(value);
        browser.Fill(names, chosen, allowEmpty);
        browser.Chosen += name =>
        {
            Chosen = name;
            DialogResult = DialogResult.OK;
            CloseOnce();
        };
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) CloseOnce();
        };
        if (!multi) Deactivate += (_, _) => CloseOnce();

        if (multi)
        {
            ThemedButton ok = Ui.Primary(L.T("OK"), (_, _) =>
            {
                DialogResult = DialogResult.OK;
                CloseOnce();
            });
            ThemedButton clear = Ui.Button(L.T("Clear all"), (_, _) => browser.ClearPicked());
            ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => CloseOnce());
            FlowLayoutPanel buttons = Ui.Flow(ok, clear, cancel);
            buttons.Dock = DockStyle.Bottom;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            Controls.Add(buttons);
            CancelButton = cancel;
        }
        Controls.Add(browser);
        Theme.AttachWindow(this);
        Shown += (_, _) =>
        {
            browser.FocusFilter();
            browser.Grid.ScrollToSelected();
        };
    }

    // The asset that was picked ("" = the empty choice). Null when the window closed without a pick. Single mode.
    public string? Chosen { get; private set; }

    // The assets that were picked, in the order they were ticked. Multiple mode.
    public List<string> ChosenList => browser.Picked;

    // The window opens under the field; when there is no room below it moves up and, if needed, left. A big window is kept inside the screen.
    public void PlaceUnder(Control field)
    {
        Rectangle area = Screen.FromControl(field).WorkingArea;
        if (Width > area.Width || Height > area.Height)
            ClientSize = new Size(Math.Min(ClientSize.Width, area.Width - 20), Math.Min(ClientSize.Height, area.Height - 60));
        Point under = field.PointToScreen(new Point(0, field.Height));
        int x = Math.Min(under.X, area.Right - Width);
        int y = under.Y;
        if (y + Height > area.Bottom)
        {
            // Above the field when that fits; otherwise against the bottom edge of the screen (it may then cover the field).
            int above = field.PointToScreen(Point.Empty).Y - Height;
            y = above >= area.Top ? above : Math.Max(area.Top, area.Bottom - Height);
        }
        Location = new Point(Math.Max(area.Left, x), y);
    }

    private void CloseOnce()
    {
        if (closing) return;
        closing = true;
        Close();
    }
}
