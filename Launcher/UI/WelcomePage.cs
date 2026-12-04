using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The first thing the launcher shows: nothing is loaded yet. PLAY (the Client and Server tabs) and CREATE (the editors) are the two big buttons of the header;
// they build their tabs when they are clicked, so a player who only joins a friend's server never pays for the editors.
internal sealed class WelcomePage : UserControl
{
    private readonly Control offerCard;
    private readonly Label offerText;
    private readonly ThemedButton offerButton;
    private Action? updateClick;

    public WelcomePage()
    {
        Padding = new Padding(32, 28, 32, 16);
        AutoScroll = true;

        offerText = Ui.Wrapping(L.F("You have version {0}.", LauncherInfo.Version), 760, gray: false);
        Label offerKeep = Ui.Wrapping(L.T("Your settings, maps, rooms and enemy AI are not replaced."), 760, gray: true);
        offerButton = Ui.Primary(L.T("Update"), (_, _) => updateClick?.Invoke());
        offerButton.Visible = false;
        TableLayoutPanel offerTable = Ui.Table(1);
        offerTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Ui.AddRow(offerTable, offerText);
        Ui.AddRow(offerTable, offerKeep);
        Ui.AddRow(offerTable, Ui.Flow(offerButton));
        offerCard = Ui.Group(L.T("Updates"), offerTable);

        Label heading = Ui.Heading(L.T("Welcome to Steambirds Alliance Revive"));
        Label intro = Ui.Wrapping(L.T("Nothing is loaded until you choose, so the launcher opens fast. Pick what you want to do with the two big buttons at the top left."), 760, true);

        Control play = Ui.Group(L.T("PLAY"), Ui.Wrapping(L.T("Play the game: join the server of a friend (on the local network or on a VPN) or host a server of your own. The Client and Server tabs open."), 420, false));
        Control create = Ui.Group(L.T("CREATE"), Ui.Wrapping(L.T("Make things for the game: maps and dungeons, the rooms of procedural dungeons, enemy AI and formations. Most players never need this. The editor tabs open."), 420, false));
        var cards = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        play.Dock = DockStyle.Fill;
        play.Margin = new Padding(0, 0, 12, 12);
        create.Dock = DockStyle.Fill;
        create.Margin = new Padding(0, 0, 0, 12);
        cards.Controls.Add(play, 0, 0);
        cards.Controls.Add(create, 1, 0);

        Label settings = Ui.Wrapping(L.T("Settings, at the top right, is always there. It can open PLAY by itself when the launcher starts."), 760, true);

        var stack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        foreach (Control c in new Control[] { heading, intro, offerCard, cards, settings })
        {
            c.Dock = DockStyle.Top;
            c.Margin = new Padding(0, 0, 0, 12);
            stack.Controls.Add(c);
        }
        Controls.Add(stack);
    }

    // Status of the GitHub check. The Update button shows only when this install can take the newer release.
    public void ShowStatus(string text, bool canUpdate, Action? onUpdate)
    {
        offerText.Text = text;
        updateClick = onUpdate;
        offerButton.Visible = canUpdate;
        offerCard.Visible = true;
    }
}
