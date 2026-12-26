using System.Diagnostics;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The reading pane of a help window: the paragraphs of one topic drawn by the launcher (text with links, animated diagrams,
// pictures of the editor and buttons). The layout is in HelpPage.Layout.cs, the painting in HelpPage.Paint.cs.
internal sealed partial class HelpPage : ScrollableControl, IThemeDrawn
{
    private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 33 };
    private readonly Stopwatch watch = Stopwatch.StartNew();
    private readonly List<Item> items = new List<Item>();
    private List<HelpBlock> blocks = new List<HelpBlock>();
    private string plain = "";
    private int layoutWidth = -1;
    // Set while the page is laid out: a scroll bar coming or going resizes the page in the middle of it.
    private bool building;

    public HelpPage()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        AutoScroll = true;
        TabStop = true;
        clock.Tick += (_, _) => Animate();
        var menu = new ContextMenuStrip { Renderer = new Editor.EditorRenderer() };
        var copy = new ToolStripMenuItem(L.T("Copy this page"));
        copy.Click += (_, _) =>
        {
            if (plain.Length > 0) Clipboard.SetText(plain);
        };
        menu.Items.Add(copy);
        ContextMenuStrip = menu;
    }

    // A link was clicked or a button pressed: the target of [text](target).
    public event Action<string>? LinkClicked;

    // Takes the picture of the parts named by a {shot:...}: null when there is nothing to photograph.
    public Func<string, HelpShotImage?>? Shoot { get; set; }

    // Smaller type and tighter spacing, for the floating note of a "?".
    public bool Compact { get; set; }

    // Drawn on the color of a card instead of the color of a text box.
    public bool OnCard { get; set; }

    private Color Backdrop => OnCard ? Theme.P.Surface : Theme.P.Input;

    // How tall the laid out page is.
    public int ContentHeight => AutoScrollMinSize.Height;

    // The words of the page: what the search counts its matches on.
    public string PlainText => plain;

    public void Display(HelpTopic topic)
    {
        blocks = HelpMarkup.Parse(topic);
        plain = HelpMarkup.Plain(blocks);
        AccessibleName = blocks.Count > 0 && blocks[0].Spans.Count > 0 ? blocks[0].Spans[0].Text : "";
        AccessibleDescription = plain;
        layoutWidth = -1;
        ranges = new List<(int Start, int Length)>();
        current = -1;
        AutoScrollPosition = Point.Empty;
        Rebuild();
        AutoScrollPosition = Point.Empty;
        Invalidate();
    }

    // The scroll bar of the theme: the page draws itself, and the note of a "?" is in no themed window.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeTheme.StyleScrollBars(this);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (blocks.Count > 0 && Width != layoutWidth) Rebuild();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        layoutWidth = -1;
        if (blocks.Count > 0) Rebuild();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        clock.Enabled = Visible && items.Any(i => i.Figure != null);
    }

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int line = LogicalToDeviceUnits(40);
        int screen = Math.Max(line, ClientSize.Height - line);
        int at = -AutoScrollPosition.Y;
        switch (e.KeyCode)
        {
            case Keys.Up: at -= line; break;
            case Keys.Down: at += line; break;
            case Keys.PageUp: at -= screen; break;
            case Keys.PageDown: at += screen; break;
            case Keys.Home: at = 0; break;
            case Keys.End: at = int.MaxValue / 2; break;
            default: return;
        }
        e.Handled = true;
        ScrollTo(at);
    }

    private void ScrollTo(int y)
    {
        AutoScrollPosition = new Point(0, Math.Max(0, y));
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hand = LinkAt(e.Location) != null || FigureAt(e.Location) != null;
        Cursor = hand ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        string? target = LinkAt(e.Location);
        if (target != null)
        {
            LinkClicked?.Invoke(target);
            return;
        }
        // A click on a diagram stops it, and another one lets it go on.
        Item? figure = FigureAt(e.Location);
        if (figure == null) return;
        double now = watch.Elapsed.TotalSeconds;
        if (figure.PausedAt == null) figure.PausedAt = now;
        else
        {
            figure.Start += now - figure.PausedAt.Value;
            figure.PausedAt = null;
        }
        InvalidateItem(figure);
    }

    private Point Content(Point onScreen) => new Point(onScreen.X - AutoScrollPosition.X, onScreen.Y - AutoScrollPosition.Y);

    private string? LinkAt(Point point)
    {
        Point at = Content(point);
        foreach (Item item in items)
        {
            if (at.Y < item.Top || at.Y > item.Top + item.Height) continue;
            foreach (Run run in item.Runs)
                if (run.Span.Target != null && run.Bounds.Contains(at)) return run.Span.Target;
        }
        return null;
    }

    private Item? FigureAt(Point point)
    {
        Point at = Content(point);
        return items.FirstOrDefault(i => i.Figure != null && i.Picture.Contains(at));
    }

    private void Animate()
    {
        // In a drop-down there is no window above the page.
        if (!Visible || FindForm() is { WindowState: FormWindowState.Minimized }) return;
        foreach (Item item in items)
        {
            if (item.Figure == null || item.PausedAt != null) continue;
            InvalidateItem(item);
        }
    }

    private void InvalidateItem(Item item)
    {
        var area = item.Picture;
        area.Offset(AutoScrollPosition);
        if (area.IntersectsWith(ClientRectangle)) Invalidate(area);
    }

    // ------------------------------------------------------------------ search

    private List<(int Start, int Length)> ranges = new List<(int Start, int Length)>();
    private int current = -1;

    // The matches of the search (places in PlainText) and the one the arrows are on.
    public void Highlight(List<(int Start, int Length)> matches, int index, bool scroll)
    {
        ranges = matches;
        current = index;
        if (scroll)
        {
            if (current >= 0 && current < ranges.Count) ScrollToPlain(ranges[current].Start);
            else ScrollTo(0);
        }
        Invalidate();
    }

    private void ScrollToPlain(int position)
    {
        foreach (Item item in items)
            foreach (Run run in item.Runs)
            {
                if (position < run.PlainStart || position >= run.PlainStart + run.Text.Length) continue;
                int view = -AutoScrollPosition.Y;
                if (run.Bounds.Top < view || run.Bounds.Bottom > view + ClientSize.Height)
                    ScrollTo(run.Bounds.Top - ClientSize.Height / 3);
                return;
            }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            clock.Dispose();
            ClearItems();
            DisposeFonts();
            ContextMenuStrip?.Dispose();
        }
        base.Dispose(disposing);
    }
}
