using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The first thing the launcher shows: nothing is loaded yet. PLAY and CREATE on this page do the same as the header
// buttons (they build their tabs when clicked). The status line is the GitHub check. What's new is the latest release,
// and a newer patch when one exists. Discord and Ko-fi sit under the cards.
internal sealed class WelcomePage : UserControl
{
    private readonly UpdateBanner banner;
    private readonly Label subtitle;
    private readonly Card notesCard;
    private readonly Panel notesScroll;
    private readonly ThemedButton fullLogButton;
    private readonly Label notesHint;
    private Control? notesInner;
    private string notesKey = "";
    private string pageUrl = "";
    private Func<Task>? install;
    private IReadOnlyList<ReleaseNotes.Document> documents = Array.Empty<ReleaseNotes.Document>();

    public WelcomePage(Action openPlay, Action openCreate, Func<Task> checkUpdates)
    {
        Padding = new Padding(24, 18, 24, 12);
        DoubleBuffered = true;

        var heading = new Label
        {
            Text = L.T("What do you want to do?"),
            AutoSize = true,
            Dock = DockStyle.Top,
            Font = Theme.Heading(18f),
            Margin = new Padding(0, 0, 0, 2)
        };
        subtitle = Ui.Wrapping(L.T("Join a game, host one, or make maps and enemy AI. Nothing loads until you open it."), 760, true);
        subtitle.Dock = DockStyle.Top;
        subtitle.Margin = new Padding(0, 2, 0, 0);
        var masthead = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 12)
        };
        masthead.Controls.Add(subtitle);
        masthead.Controls.Add(heading);
        masthead.Resize += (_, _) =>
        {
            int width = Math.Max(240, masthead.ClientSize.Width);
            if (subtitle.MaximumSize.Width != width) subtitle.MaximumSize = new Size(width, 0);
        };

        banner = new UpdateBanner { Dock = DockStyle.Top };
        banner.UpdateClicked += async (_, _) =>
        {
            if (install != null) await install();
        };
        banner.CheckClicked += async (_, _) => await checkUpdates();
        banner.PageClicked += (_, _) => Ui.OpenUrl(FindForm(), pageUrl.Length > 0 ? pageUrl : LauncherInfo.ReleasesUrl);
        pageUrl = LauncherInfo.ReleasesUrl;

        var play = new StartTile(L.T("PLAY"), L.T("Join a friend or host a server of your own."), primary: true, openPlay) { Dock = DockStyle.Fill };
        var create = new StartTile(L.T("CREATE"), L.T("Maps, rooms, enemy AI and formations. Most players never need this."), primary: false, openCreate) { Dock = DockStyle.Fill };
        Label settings = Ui.Wrapping(L.T("Settings stays at the top right. It can open PLAY when the launcher starts."), 340, true);
        settings.Margin = new Padding(2, 8, 0, 0);
        ThemedButton discord = Ui.DiscordButton(L.T("Discord"), (_, _) => Ui.OpenUrl(FindForm(), LauncherInfo.DiscordUrl), ButtonKind.Quiet);
        ThemedButton kofi = Ui.KofiButton(L.T("Ko-fi"), (_, _) => Ui.OpenUrl(FindForm(), LauncherInfo.KofiUrl), ButtonKind.Quiet);
        discord.Margin = new Padding(0, 4, 4, 0);
        kofi.Margin = new Padding(0, 4, 0, 0);
        var tip = new ToolTip();
        tip.SetToolTip(discord, L.T("Opens the invite to the Steambirds Alliance Revive community on Discord."));
        tip.SetToolTip(kofi, L.T("Opens the Ko-fi page, where you can support this project."));
        Disposed += (_, _) => tip.Dispose();

        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(0, 0, 14, 0)
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Ui.AddRow(actions, play);
        Ui.AddRow(actions, create);
        Ui.AddRow(actions, Ui.Flow(discord, kofi));
        Ui.AddRow(actions, settings);
        actions.Resize += (_, _) =>
        {
            int width = Math.Max(180, actions.ClientSize.Width - actions.Padding.Horizontal - 8);
            if (settings.MaximumSize.Width != width) settings.MaximumSize = new Size(width, 0);
        };

        notesCard = new Card { Title = L.T("What's new"), Dock = DockStyle.Fill, AutoSize = false, Margin = Padding.Empty };
        fullLogButton = Ui.Button(L.T("Full update log"), (_, _) => UpdateLogForm.Show(FindForm(), documents));
        fullLogButton.Margin = new Padding(0, 0, 0, 0);
        notesHint = Ui.Wrapping(L.T("The notes are in English."), 420, true);
        notesHint.Margin = new Padding(0, 6, 16, 0);
        // Docked and not AutoSize: an auto-sized row was only as tall as the hint, and the button drew over the notes.
        var tools = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = Padding.Empty,
            Padding = new Padding(0, 0, 0, 8)
        };
        tools.Controls.Add(notesHint);
        tools.Controls.Add(fullLogButton);
        int hintH = notesHint.GetPreferredSize(new Size(420, 0)).Height + notesHint.Margin.Vertical;
        int buttonH = fullLogButton.GetPreferredSize(Size.Empty).Height + fullLogButton.Margin.Vertical;
        tools.Height = Math.Max(hintH, buttonH) + tools.Padding.Vertical;
        notesScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        notesScroll.Resize += (_, _) => ReflowNotes();
        // Dock order is the reverse of the add order: the bar stays put, the notes scroll under it.
        notesCard.Controls.Add(notesScroll);
        notesCard.Controls.Add(tools);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 0) };
        // 340 is the 96 DPI width. The form scales it with the rest of the page, so this must not use Dpi.Px.
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340f));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        var actionHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        actions.Dock = DockStyle.Top;
        actionHost.Controls.Add(actions);
        split.Controls.Add(actionHost, 0, 0);
        split.Controls.Add(notesCard, 1, 0);

        Controls.Add(split);
        Controls.Add(banner);
        Controls.Add(masthead);

        ShowDocuments(ReleaseNotes.Select(null, null));
    }

    // Status of the GitHub check, and the release text when that release is newer than the notes in this build.
    public void ApplyUpdate(UpdateOffer offer)
    {
        string detail = offer.Headline.Detail;
        if (offer.Block.Length > 0) detail = detail.Length == 0 ? offer.Block : detail + "\n\n" + offer.Block;
        pageUrl = offer.PageUrl.Length > 0 ? offer.PageUrl : LauncherInfo.ReleasesUrl;
        install = offer.CanInstall ? offer.Install : null;
        banner.Apply(offer.Headline.Title, detail, offer.Headline.Role, offer.CanInstall, offer.CanCheck, !offer.Checking);

        IReadOnlyList<ReleaseNotes.Document> docs = ReleaseNotes.Select(
            offer.Checking ? null : offer.RemoteVersion,
            offer.Checking ? null : offer.RemoteNotes);
        string key = string.Join("|", docs.Select(d => d.VersionText));
        if (key == notesKey) return;
        ShowDocuments(docs);
    }

    private void ShowDocuments(IReadOnlyList<ReleaseNotes.Document> docs)
    {
        documents = docs;
        notesKey = string.Join("|", docs.Select(d => d.VersionText));
        notesCard.Title = docs.Count == 1 ? L.F("What's new in {0}", docs[0].VersionText) : L.T("What's new");
        fullLogButton.Visible = docs.Any(d => !string.IsNullOrEmpty(d.FullLog));
        notesHint.Visible = docs.Count > 0 && docs.Any(d => d.Sections.Count > 0 || d.Intro.Length > 0);

        notesScroll.SuspendLayout();
        if (notesInner != null)
        {
            notesScroll.Controls.Remove(notesInner);
            notesInner.Dispose();
            notesInner = null;
        }
        notesInner = BuildNotes(docs);
        notesInner.Location = Point.Empty;
        notesScroll.Controls.Add(notesInner);
        notesScroll.ResumeLayout(true);
        ReflowNotes();
    }

    private Control BuildNotes(IReadOnlyList<ReleaseNotes.Document> docs)
    {
        var stack = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(0, 2, 8, 8)
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        if (docs.Count == 0)
        {
            Ui.AddRow(stack, Ui.Wrapping(L.T("The update notes for this version are not in this build."), 480, true));
            return stack;
        }
        for (int n = 0; n < docs.Count; n++)
        {
            ReleaseNotes.Document doc = docs[n];
            if (n > 0) Ui.AddRow(stack, new NotesRule { Dock = DockStyle.Fill });
            if (docs.Count > 1)
            {
                var version = new Label
                {
                    Text = L.F("Version {0}", doc.VersionText),
                    AutoSize = true,
                    Font = Theme.Heading(12f),
                    Margin = new Padding(0, n == 0 ? 0 : 8, 0, 4)
                };
                Ui.AddRow(stack, version);
            }
            if (doc.Intro.Length > 0)
            {
                Label intro = Ui.Wrapping(doc.Intro, 480, true);
                intro.Margin = new Padding(0, 0, 0, 6);
                Ui.AddRow(stack, intro);
            }
            for (int s = 0; s < doc.Sections.Count; s++)
            {
                ReleaseNotes.Section section = doc.Sections[s];
                if (section.Title.Length > 0)
                {
                    var title = new Label
                    {
                        Text = section.Title,
                        AutoSize = true,
                        Font = Theme.Heading(10.5f),
                        Margin = new Padding(0, s == 0 && doc.Intro.Length == 0 ? 0 : 12, 0, 2)
                    };
                    Ui.AddRow(stack, title);
                }
                foreach (ReleaseNotes.Line line in section.Lines)
                {
                    if (line.Lead.Length > 0)
                    {
                        Label lead = Ui.Bold(line.Lead);
                        lead.Margin = new Padding(0, 7, 0, 0);
                        Ui.AddRow(stack, lead);
                    }
                    if (line.Rest.Length > 0)
                    {
                        Label rest = Ui.Wrapping(line.Rest, 480, gray: line.Lead.Length > 0);
                        rest.Margin = new Padding(0, line.Lead.Length > 0 ? 0 : 6, 0, 1);
                        Ui.AddRow(stack, rest);
                    }
                }
            }
        }
        return stack;
    }

    private void ReflowNotes()
    {
        if (notesInner == null) return;
        // Always leave room for the scrollbar, so showing it does not shrink the text and show it again.
        int width = Math.Max(160, notesScroll.Width - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (Label label in Labels(notesInner))
        {
            int inner = Math.Max(80, width - label.Margin.Horizontal - notesInner.Padding.Horizontal);
            if (label.MaximumSize.Width != inner) label.MaximumSize = new Size(inner, 0);
        }
        notesInner.Width = width;
        int height = notesInner.GetPreferredSize(new Size(width, 0)).Height;
        if (notesInner.Height != height) notesInner.Height = height;
        notesScroll.AutoScrollMinSize = new Size(0, height);
    }

    private static IEnumerable<Label> Labels(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is Label label) yield return label;
            foreach (Label nested in Labels(child)) yield return nested;
        }
    }

    // A hairline between the patch notes and the release notes.
    private sealed class NotesRule : Control
    {
        public NotesRule()
        {
            Height = 16;
            Margin = new Padding(0, 4, 0, 0);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }

        public override Size GetPreferredSize(Size proposedSize) => new Size(Math.Max(0, proposedSize.Width), 16);

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.P.Surface);
            int y = Height / 2;
            using var pen = new Pen(Theme.P.Border);
            e.Graphics.DrawLine(pen, 0, y, Width, y);
        }
    }
}
