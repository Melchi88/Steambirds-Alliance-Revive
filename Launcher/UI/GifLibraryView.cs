using System.Text;
using System.Text.RegularExpressions;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The body of the GIF pages (Client > GIFs and Server > Deaths): the list of GIFs on the left, the one picked playing on the right with
// what is known about it under the picture, and a row of buttons the page fills in. The pages decide which GIFs are listed and what the
// buttons do; this only shows them, so both look and behave the same.
// The GIF is read into memory when it is picked, so the file is never held open and can be deleted while it plays.
internal sealed class GifLibraryView : UserControl
{
    private readonly ThemedListView list;
    private readonly GifView view;
    private readonly ThemedTextBox details;
    private readonly FlowLayoutPanel actions;
    private readonly Func<GifEntry, string[]> row;

    private List<GifEntry> entries = new List<GifEntry>();
    private string emptyMessage = "";
    private bool filling;
    private int showVersion;
    private string shownPath = "";
    private byte[]? shownBytes;

    public GifLibraryView((string Title, int Width)[] columns, Func<GifEntry, string[]> row)
    {
        this.row = row;

        list = Ui.Grid(columns);
        list.RowHeight = 26;
        list.MultiSelect = true;
        list.SelectedIndexChanged += async (_, _) =>
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            await ShowSelectedAsync();
        };
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete) return;
            e.Handled = true;
            DeletePressed?.Invoke(this, EventArgs.Empty);
        };

        view = new GifView { Font = Font };
        details = new ThemedTextBox
        {
            Dock = DockStyle.Bottom,
            Height = 200,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Font = new Font(FontFamily.GenericMonospace, Font.SizeInPoints)
        };
        actions = Ui.WrapFlow();
        actions.Dock = DockStyle.Bottom;

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 440 };
        // The distance only holds once the container has its real width (it starts at the default 150).
        bool placed = false;
        split.SizeChanged += (_, _) =>
        {
            if (placed || split.Width < 500) return;
            placed = true;
            split.SplitterDistance = Math.Clamp((int)(split.Width * 0.5), 320, 720);
        };
        split.Panel1.Controls.Add(Ui.Framed(list));
        split.Panel2.Controls.Add(Ui.Framed(view));
        split.Panel2.Controls.Add(details);
        split.Panel2.Controls.Add(actions);
        Controls.Add(split);

        view.Clear("");
    }

    // The list changed its selection (the picture follows by itself).
    public event EventHandler? SelectionChanged;

    // The Delete key was pressed on the list.
    public event EventHandler? DeletePressed;

    // The picture that plays changed (it finished loading, or was taken away): Save as needs it.
    public event EventHandler? PictureChanged;

    public FlowLayoutPanel Actions => actions;

    public IReadOnlyList<GifEntry> Selected =>
        list.SelectedItems.Cast<ListViewItem>().Select(i => (GifEntry)i.Tag!).ToList();

    // The GIF that is playing (null while nothing is picked or it could not be read).
    public GifEntry? Shown => shownBytes != null ? entries.FirstOrDefault(e => e.Path == shownPath) : null;

    // The bytes of the GIF that is playing, for Save as.
    public byte[]? ShownBytes => shownBytes;

    public int Count => entries.Count;

    // Puts these GIFs in the list (the newest first), keeping the ones that were picked. With the list empty the picture area says why.
    // When none of the picked ones is left (first time, or the page deleted them), the one at preferIndex is picked: the newest by default,
    // the next one down after a delete.
    public void SetEntries(IReadOnlyList<GifEntry> shown, string whenEmpty, int preferIndex = 0)
    {
        emptyMessage = whenEmpty;
        var keep = new HashSet<string>(Selected.Select(e => e.Path), StringComparer.OrdinalIgnoreCase);
        entries = shown.ToList();

        filling = true;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (GifEntry entry in entries)
        {
            string[] cells = row(entry);
            var item = new ListViewItem(cells[0]) { Tag = entry };
            for (int i = 1; i < cells.Length; i++) item.SubItems.Add(cells[i]);
            list.Items.Add(item);
            if (keep.Contains(entry.Path)) item.Selected = true;
        }
        // Nothing is left picked: this one plays, so the page is never an empty picture while there is something to see.
        if (list.SelectedItems.Count == 0 && list.Items.Count > 0) list.Items[Math.Clamp(preferIndex, 0, list.Items.Count - 1)].Selected = true;
        list.EndUpdate();
        filling = false;

        SelectionChanged?.Invoke(this, EventArgs.Empty);
        _ = ShowSelectedAsync();
    }

    private async Task ShowSelectedAsync()
    {
        if (filling || IsDisposed) return;
        IReadOnlyList<GifEntry> picked = Selected;
        if (picked.Count == 0)
        {
            shownPath = "";
            shownBytes = null;
            showVersion++;
            view.Clear(emptyMessage);
            details.Text = "";
            PictureChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        GifEntry first = picked[0];
        if (picked.Count > 1)
        {
            details.Text = L.F("{0} GIFs selected, {1} in all.", picked.Count, GifLibrary.SizeText(picked.Sum(e => e.Bytes)));
        }
        else
        {
            details.Text = Describe(first);
        }

        // The same file is already showing (the list was filled again): the picture is not restarted.
        if (first.Path == shownPath && shownBytes != null) return;

        int version = ++showVersion;
        shownPath = first.Path;
        shownBytes = null;
        view.Clear(L.T("Loading the GIF..."));
        PictureChanged?.Invoke(this, EventArgs.Empty);
        byte[]? bytes;
        try
        {
            bytes = await Task.Run(() => File.ReadAllBytes(first.Path));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            bytes = null;
        }
        if (IsDisposed || version != showVersion) return;
        if (bytes == null)
        {
            view.Clear(L.T("This GIF can no longer be read."));
            return;
        }
        if (view.Play(bytes)) shownBytes = bytes;
        PictureChanged?.Invoke(this, EventArgs.Empty);
    }

    // ------------------------------------------------------------------ the words about one GIF

    // "Fulano died in Bomb Factory, level 12" (a death) or "Clip saved in Rebel City". Whole sentences, so each one can be translated.
    public static string Headline(GifEntry e)
    {
        string where = GifLibrary.PlaceText(e);
        if (e.IsDeath)
        {
            if (e.Player.Length == 0) return where.Length > 0 ? L.F("A plane was destroyed in {0}", where) : L.T("A plane was destroyed");
            if (where.Length > 0 && e.PlaneLevel > 0) return L.F("{0} died in {1}, level {2}", e.Player, where, e.PlaneLevel);
            if (where.Length > 0) return L.F("{0} died in {1}", e.Player, where);
            if (e.PlaneLevel > 0) return L.F("{0} died, level {1}", e.Player, e.PlaneLevel);
            return L.F("{0} died", e.Player);
        }
        return where.Length > 0 ? L.F("Clip saved in {0}", where) : L.T("Clip saved with the Capture GIF key");
    }

    public static string Describe(GifEntry e)
    {
        var text = new StringBuilder();
        text.AppendLine(Headline(e)).AppendLine();
        Line(text, L.T("When"), e.Time.ToString("G") + "  (" + GifLibrary.FriendlyTime(e.Time) + ")");
        Line(text, L.T("Type"), e.IsDeath ? L.T("Death") : L.T("Clip"));
        if (e.Player.Length > 0) Line(text, L.T("Player"), e.Player);

        string kind = GifLibrary.PlaceKind(e.Place);
        string place = e.Where.Length > 0 && kind.Length > 0 && kind != e.Where ? e.Where + " (" + kind + ")" : GifLibrary.PlaceText(e);
        Line(text, L.T("Where"), place);

        string plane = GifLibrary.PlaneText(e.Plane);
        if (e.PlaneLevel > 0) plane += (plane.Length > 0 ? ", " : "") + L.F("level {0}", e.PlaneLevel);
        Line(text, L.T("Plane"), plane);
        if (e.PilotLevel > 0) Line(text, L.T("Pilot rank"), e.PilotLevel.ToString());
        if (e.IsDeath && e.Reason.Length > 0) Line(text, L.T("Cause"), Regex.Replace(e.Reason, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant());
        if (e.X != 0f || e.Y != 0f) Line(text, L.T("Position"), "x " + e.X.ToString("0") + ", y " + e.Y.ToString("0"));

        if (!e.InServerFolder)
        {
            if (e.Server.Length > 0) Line(text, L.T("Server"), e.Server + (e.Local ? "  (" + L.T("this PC") + ")" : ""));
            if (e.IsDeath)
            {
                string copy = e.Local ? L.T("not needed, the server is on this PC (Server > Deaths reads this folder)")
                    : e.Sent ? L.T("sent, the host's server has a copy")
                    : L.T("not sent: it stays on this PC (the server keeps no death clips, or could not be reached)");
                Line(text, L.T("Host copy"), copy);
            }
        }

        Line(text, L.T("File"), System.IO.Path.GetFileName(e.Path) + ", " + GifLibrary.SizeText(e.Bytes));
        return text.ToString().TrimEnd();
    }

    private static void Line(StringBuilder text, string name, string value)
    {
        if (value.Length == 0) return;
        text.Append((name + ":").PadRight(20)).AppendLine(value);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) view.Clear("");
        base.Dispose(disposing);
    }
}
