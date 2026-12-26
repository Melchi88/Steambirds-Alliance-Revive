using System.Diagnostics;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Death clips" tab of the Server > Deaths page (DeathsPage.cs holds it next to the Discord tab, DiscordFeedPage.cs): the GIF of every plane that
// was destroyed on this server, from every player who died, with when, where in the game, the plane and its level. Two folders feed it, so
// nothing is stored twice:
//  - the server's death-clips folder: the copies the games of players on other PCs sent when their plane was destroyed
//    (Server\Admin\DeathClips.cs, death-clips.json; docs\admin-tools.md);
//  - the game's own folder of this PC: the deaths of the host's own game on this server. That game sends nothing (the clip is already here),
//    and Client > GIFs shows the same files.
// The page only reads them. Delete removes a copy the server kept (to the Recycle Bin); a death of the host's own game is deleted on
// Client > GIFs, which is where that file belongs.
internal sealed class DeathClipsPage : UserControl
{
    private const int WatchSeconds = 3;
    private static readonly TimeSpan NoticeLife = TimeSpan.FromSeconds(8);

    private readonly ToolTip tip;
    private readonly Label summary;
    private readonly ThemedComboBox playerFilter;
    private readonly GifLibraryView library;
    private readonly ThemedButton openButton;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton revealButton;
    private readonly ThemedButton deleteButton;
    private readonly System.Windows.Forms.Timer timer;

    private List<GifEntry> all = new List<GifEntry>();
    private string stamp = "\0";
    private string notice = "";
    private DateTime noticeUntil = DateTime.MinValue;
    private bool filling;

    public DeathClipsPage(LauncherContext context)
    {
        tip = context.ToolTip;

        summary = Ui.Note("");
        summary.Dock = DockStyle.Top;
        summary.AutoSize = true;

        playerFilter = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(3, 4, 3, 3) };
        playerFilter.SelectedIndexChanged += (_, _) => FillList(0);
        tip.SetToolTip(playerFilter, L.T("Shows only the deaths of one player."));

        ThemedButton folderButton = Ui.Button(L.T("Open the folder"), (_, _) => OpenServerFolder());
        tip.SetToolTip(folderButton, L.F("The death-clips folder of this server (a GIF and a .json of details for each death):\n{0}", GifLibrary.ServerFolder));
        ThemedButton refreshButton = Ui.Button(L.T("Refresh"), (_, _) => Reload(true));
        HelpButton help = Ui.Help(L.T("% Heart A GIF for every death of every player: their game saves the last 7 seconds, and from another PC sends a copy here (the `death-clips` folder).\n% Plugin They need the Quieter plugin with **Record GIFs of the game** on. The limits are in `death-clips.json`.\n% Info The deaths of your own game are listed too; delete those on [Client > GIFs](show:client/gifs).\n% Trash **Delete** (or the Delete key) sends GIFs to the Recycle Bin.\n[Deaths in the help](#deaths)"),
            L.T("Death clips"));
        help.Margin = new Padding(8, 8, 3, 3);
        var toolbar = Ui.WrapFlow(folderButton, refreshButton, Ui.Text(L.T("Player:")), playerFilter, help);
        toolbar.Dock = DockStyle.Top;

        library = new GifLibraryView(new[] { (L.T("When"), 150), (L.T("Player"), 120), (L.T("Where"), 150), (L.T("Plane"), 140), (L.T("Level"), 50) }, Row);
        library.Dock = DockStyle.Fill;
        library.SelectionChanged += (_, _) => UpdateButtons();
        library.PictureChanged += (_, _) => UpdateButtons();
        library.DeletePressed += (_, _) => DeleteSelected();

        openButton = Ui.Button(L.T("Open the GIF"), (_, _) => OpenSelected());
        tip.SetToolTip(openButton, L.T("Opens the GIF in the program Windows uses for GIFs."));
        saveButton = Ui.Button(L.T("Save as..."), (_, _) => SaveSelected());
        tip.SetToolTip(saveButton, L.T("Saves a copy of the GIF where you choose, to share it."));
        revealButton = Ui.Button(L.T("Show in folder"), (_, _) => Reveal());
        tip.SetToolTip(revealButton, L.T("Opens the folder with this GIF picked."));
        deleteButton = Ui.Danger(L.T("Delete"), (_, _) => DeleteSelected());
        deleteButton.Margin = new Padding(24, 3, 3, 3);
        library.Actions.Controls.AddRange(new Control[] { openButton, saveButton, revealButton, deleteButton });

        Controls.Add(library);
        Controls.Add(summary);
        Controls.Add(toolbar);

        timer = new System.Windows.Forms.Timer { Interval = 1000 };
        int sinceCheck = 0;
        timer.Tick += (_, _) =>
        {
            if (!Visible) { sinceCheck = WatchSeconds; return; }
            UpdateSummary();
            if (++sinceCheck < WatchSeconds) return;
            sinceCheck = 0;
            Reload(false);
        };
        timer.Start();
        VisibleChanged += (_, _) =>
        {
            if (Visible) Reload(false);
        };

        Reload(true);
    }

    private static string[] Row(GifEntry e) => new[]
    {
        GifLibrary.FriendlyTime(e.Time),
        e.Player.Length > 0 ? e.Player : "?",
        GifLibrary.PlaceText(e),
        GifLibrary.PlaneText(e.Plane),
        e.PlaneLevel > 0 ? e.PlaneLevel.ToString() : ""
    };

    private void OpenServerFolder()
    {
        if (!Directory.Exists(GifLibrary.ServerFolder))
        {
            Ui.ShowInfo(FindForm(), L.T("The death-clips folder does not exist yet: the server creates it when the first death clip of a player on another PC arrives."));
            return;
        }
        Ui.OpenFolder(FindForm(), GifLibrary.ServerFolder);
    }

    // Both folders are read again only when something in either changed (a death while this page is open shows up by itself).
    private void Reload(bool force, int preferIndex = 0)
    {
        string now = GifLibrary.Stamp(GifLibrary.ServerFolder) + "#" + GifLibrary.Stamp(GifLibrary.GameFolder);
        if (!force && now == stamp) return;
        stamp = now;

        var merged = GifLibrary.ReadServerFolder();
        merged.AddRange(GifLibrary.ReadLocalDeaths());
        merged.Sort((a, b) => b.Time.CompareTo(a.Time));
        all = merged;

        // The players that appear, keeping the one that was picked.
        string everyone = L.T("Everyone");
        string? picked = playerFilter.SelectedItem as string;
        filling = true;
        playerFilter.Items.Clear();
        playerFilter.Items.Add(everyone);
        foreach (string player in all.Select(e => e.Player).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            playerFilter.Items.Add(player);
        int index = picked != null ? playerFilter.Items.IndexOf(picked) : 0;
        playerFilter.SelectedIndex = index >= 0 ? index : 0;
        filling = false;
        FillList(preferIndex);
    }

    private IEnumerable<GifEntry> Shown()
    {
        string? player = playerFilter.SelectedIndex > 0 ? playerFilter.SelectedItem as string : null;
        return player == null ? all : all.Where(e => string.Equals(e.Player, player, StringComparison.OrdinalIgnoreCase));
    }

    private void FillList(int preferIndex)
    {
        if (filling) return;
        filling = true;
        try
        {
            string empty = all.Count == 0
                ? L.T("No deaths yet.\n\nWhen a player's plane is destroyed, their game saves the last 7 seconds, and (if they joined from another PC) sends the server a copy. Your own deaths on this server are listed too, straight from your game's folder.\n\nThe players need the Quieter plugin with \"Record GIFs of the game\" on. The limits are in death-clips.json.")
                : L.T("No deaths of this player. Pick another one above.");
            library.SetEntries(Shown().ToList(), empty, preferIndex);
        }
        finally
        {
            filling = false;
        }
        UpdateSummary();
        UpdateButtons();
    }

    private void UpdateSummary()
    {
        if (notice.Length > 0 && DateTime.UtcNow < noticeUntil)
        {
            Ui.SetStatus(summary, notice, TextRole.Good);
            return;
        }
        notice = "";
        if (all.Count == 0)
        {
            Ui.SetStatus(summary, L.T("The deaths of every player on this server show up here, with their GIF."), TextRole.Muted);
            return;
        }
        int players = all.Select(e => e.Player).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Ui.SetStatus(summary, L.F("{0} deaths of {1} player(s), the newest first.", all.Count, players), TextRole.Muted);
    }

    private void UpdateButtons()
    {
        IReadOnlyList<GifEntry> picked = library.Selected;
        bool playing = library.Shown != null;
        openButton.Enabled = picked.Count >= 1;
        saveButton.Enabled = picked.Count == 1 && playing;
        revealButton.Enabled = picked.Count >= 1;

        // A death of the host's own game is that game's file: it is deleted on Client > GIFs.
        bool deletable = picked.Count >= 1 && picked.All(e => e.InServerFolder);
        deleteButton.Enabled = deletable;
        tip.SetToolTip(deleteButton, picked.Count >= 1 && !deletable
            ? L.T("This death is your own game's file, kept in its folder. Delete it on Client > GIFs.")
            : L.T("Sends the picked GIFs to the Recycle Bin. You can restore them from there. The Delete key does the same."));
    }

    private void OpenSelected()
    {
        IReadOnlyList<GifEntry> picked = library.Selected;
        if (picked.Count > 0) Ui.OpenFile(FindForm(), picked[0].Path);
    }

    private void Reveal()
    {
        IReadOnlyList<GifEntry> picked = library.Selected;
        if (picked.Count == 0) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + picked[0].Path + "\"") { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not open the folder: {0}", e.Message));
        }
    }

    private void SaveSelected()
    {
        IReadOnlyList<GifEntry> picked = library.Selected;
        if (picked.Count != 1) return;
        GifEntry entry = picked[0];
        string suggestion = (entry.Player.Length > 0 ? entry.Player : "death") + " " + entry.Time.ToString("yyyy-MM-dd HH-mm-ss");
        foreach (char bad in Path.GetInvalidFileNameChars()) suggestion = suggestion.Replace(bad, '_');

        using var dialog = new SaveFileDialog
        {
            Title = L.T("Save a copy of the GIF"),
            Filter = "GIF (*.gif)|*.gif",
            FileName = suggestion + ".gif",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            File.Copy(entry.Path, dialog.FileName, true);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save the file: {0}", e.Message));
        }
    }

    // To the Recycle Bin, so a wrong click costs nothing: one GIF goes without asking, several ask once.
    private void DeleteSelected()
    {
        IReadOnlyList<GifEntry> picked = library.Selected;
        if (picked.Count == 0 || !picked.All(e => e.InServerFolder)) return;
        if (picked.Count > 1 && !Ui.Confirm(FindForm(), L.F("Send {0} GIFs to the Recycle Bin?", picked.Count))) return;

        int shownIndex = Shown().ToList().FindIndex(e => e.Path == picked[0].Path);
        int moved = 0;
        string? error = null;
        foreach (GifEntry entry in picked)
        {
            string? failed = GifLibrary.Recycle(entry);
            if (failed == null) moved++;
            else error = failed;
        }
        if (error != null) Ui.ShowError(FindForm(), L.F("Could not delete the GIF: {0}", error));

        Reload(true, Math.Max(0, shownIndex));
        if (moved > 0)
        {
            notice = moved == 1 ? L.T("The GIF is in the Recycle Bin.") : L.F("{0} GIFs are in the Recycle Bin.", moved);
            noticeUntil = DateTime.UtcNow + NoticeLife;
            UpdateSummary();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Stop();
            timer.Dispose();
        }
        base.Dispose(disposing);
    }
}
