using System.Diagnostics;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "GIFs" page of the Client tab: the GIFs this PC's game saved, whatever server it was on (this PC's, or one a friend hosts). The game saves one
// when your plane is destroyed and whenever you press the Capture GIF key (Options > Controls); the Quieter plugin puts a small .json next to each
// with what it shows here (QuieterPlugin\GifClips.cs). They stay in the game's own folder, %USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds
// Alliance. This page only reads that folder: it lists, plays, saves a copy, opens the folder and sends a GIF to the Recycle Bin.
// A server on another PC also gets a copy of a death (and the host sees it on Server > Deaths); a clip saved with the key is never sent.
internal sealed class GifsPage : UserControl
{
    private const int WatchSeconds = 3;
    private static readonly TimeSpan NoticeLife = TimeSpan.FromSeconds(8);

    private readonly ToolTip tip;
    private readonly Label summary;
    private readonly ThemedComboBox typeFilter;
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

    public GifsPage(LauncherContext context)
    {
        tip = context.ToolTip;

        summary = Ui.Note("");
        summary.Dock = DockStyle.Top;
        summary.AutoSize = true;

        typeFilter = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Margin = new Padding(3, 4, 3, 3) };
        typeFilter.Items.AddRange(new object[] { L.T("All"), L.T("Deaths"), L.T("Clips") });
        typeFilter.SelectedIndex = 0;
        typeFilter.SelectedIndexChanged += (_, _) => FillList(false);
        tip.SetToolTip(typeFilter, L.T("Deaths are saved by the game every time your plane is destroyed. Clips are the ones you saved with the Capture GIF key."));

        ThemedButton folderButton = Ui.Button(L.T("Open the folder"), (_, _) => Ui.OpenFolder(FindForm(), GifLibrary.GameFolder));
        tip.SetToolTip(folderButton, L.F("The folder where the game keeps its GIFs:\n{0}", GifLibrary.GameFolder));
        ThemedButton refreshButton = Ui.Button(L.T("Refresh"), (_, _) => Reload(true));
        HelpButton help = Ui.Help(L.T("% Heart Every time your plane is destroyed, the game saves the last 7 seconds: a **death**.\n% Play The **Capture GIF** key (Options > Controls, in the game) saves a **clip** of what just happened.\n% Plugin Both need the Quieter plugin with **Record GIFs of the game** on ([Quieter options](show:client/quieter)).\n% People On a server of another PC, the host gets a copy of your death clips, and can post them to Discord.\n% Trash **Delete** (or the Delete key) sends the picked GIFs to the Recycle Bin.\n[GIFs in the help](#gifs)"),
            L.T("GIFs"));
        help.Margin = new Padding(8, 8, 3, 3);
        var toolbar = Ui.WrapFlow(folderButton, refreshButton, Ui.Text(L.T("Show:")), typeFilter, help);
        toolbar.Dock = DockStyle.Top;

        library = new GifLibraryView(new[] { (L.T("When"), 150), (L.T("Type"), 70), (L.T("Where"), 140), (L.T("Plane"), 170), (L.T("Server"), 150) }, Row);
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
        tip.SetToolTip(deleteButton, L.T("Sends the picked GIFs to the Recycle Bin. You can restore them from there. The Delete key does the same."));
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

    private static string[] Row(GifEntry e)
    {
        string plane = GifLibrary.PlaneText(e.Plane);
        if (e.PlaneLevel > 0) plane += (plane.Length > 0 ? ", " : "") + L.F("level {0}", e.PlaneLevel);
        string server = e.Local ? L.T("this PC") : e.Server;
        return new[] { GifLibrary.FriendlyTime(e.Time), e.IsDeath ? L.T("Death") : L.T("Clip"), GifLibrary.PlaceText(e), plane, server };
    }

    // The folder is read again only when something in it changed (a new death while this page is open shows up by itself).
    private void Reload(bool force)
    {
        string now = GifLibrary.Stamp(GifLibrary.GameFolder);
        if (!force && now == stamp) return;
        stamp = now;
        all = GifLibrary.ReadGameFolder();
        FillList(false);
    }

    private IEnumerable<GifEntry> Shown()
    {
        return typeFilter.SelectedIndex switch
        {
            1 => all.Where(e => e.IsDeath),
            2 => all.Where(e => !e.IsDeath),
            _ => all
        };
    }

    private void FillList(bool afterDelete, int preferIndex = 0)
    {
        if (filling) return;
        filling = true;
        try
        {
            List<GifEntry> shown = Shown().ToList();
            string empty;
            if (all.Count == 0)
                empty = L.T("No GIFs yet.\n\nThe game saves the last 7 seconds every time your plane is destroyed, and whenever you press the Capture GIF key (Options > Controls in the game). They appear here by themselves.\n\nThis needs the Quieter plugin with \"Record GIFs of the game\" turned on (Client > Quieter), and a PC that can record.");
            else
                empty = L.T("No GIF of this kind. Pick another filter above.");
            library.SetEntries(shown, empty, afterDelete ? preferIndex : 0);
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
            Ui.SetStatus(summary, L.T("Your GIFs are kept on this PC, whatever server you play on."), TextRole.Muted);
            return;
        }
        int deaths = all.Count(e => e.IsDeath);
        string text = L.F("{0} GIFs on this PC ({1}): {2} death(s), {3} clip(s). The newest first.", all.Count, GifLibrary.SizeText(all.Sum(e => e.Bytes)),
            deaths, all.Count - deaths);
        Ui.SetStatus(summary, text, TextRole.Muted);
    }

    private void UpdateButtons()
    {
        int picked = library.Selected.Count;
        bool playing = library.Shown != null;
        openButton.Enabled = picked >= 1;
        saveButton.Enabled = picked == 1 && playing;
        revealButton.Enabled = picked >= 1;
        deleteButton.Enabled = picked >= 1;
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
        string suggestion = (entry.IsDeath ? "death " : "clip ") + entry.Time.ToString("yyyy-MM-dd HH-mm-ss");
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
        if (picked.Count == 0) return;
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

        stamp = GifLibrary.Stamp(GifLibrary.GameFolder);
        all = GifLibrary.ReadGameFolder();
        FillList(true, Math.Max(0, shownIndex));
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
