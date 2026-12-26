using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// Map editor tab: opening, saving and dropping map and room files.
internal sealed partial class MapEditorTab
{
    // ------------------------------------------------------------------ files

    private string DisplayName =>
        session.Document.Room is RoomInfo room
            ? room.Dungeon + "\\" + ProceduralRules.FolderName(RoomDocument.TypeOf(session.Document)) + "\\" + room.Id + ".json"
            : session.Document.FilePath != null ? Path.GetFileName(session.Document.FilePath) : session.Document.Id + ".json";

    private void UpdateFileLabel()
    {
        bool saved = session.Document.Room is RoomInfo room ? room.Path != null : session.Document.FilePath != null;
        fileLabel.Text = DisplayName + (session.Dirty ? " *" : "") + (!saved ? "  (" + L.T("not saved yet") + ")" : "");
    }

    // Asks what to do with the changes that were not saved. False = the user cancelled.
    public bool ConfirmDiscard()
    {
        if (!session.Dirty) return true;
        DialogResult answer = MessageBox.Show(this, L.F("Save the changes to \"{0}\"?", DisplayName), LauncherInfo.Title,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.Cancel) return false;
        return answer != DialogResult.Yes || Save(false);
    }

    private void NewMap(bool blank)
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new NewMapDialog(blank);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null) return;
        session.SetDocument(dialog.Result, dirty: true);
        canvas.FitToMap();
        issuesLabel.Text = "";
        statusLabel.Text = dialog.Copied
            ? L.T("New map made from a copy of the dungeon. Save it to keep it.")
            : L.T("New empty map. Paint the floor with the Floor tool.");
    }

    private void OpenMap()
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new OpenFileDialog
        {
            Title = L.T("Open map"),
            Filter = L.T("Map files (*.json)") + "|*.json",
            InitialDirectory = Directory.Exists(LauncherPaths.MapsFolder) ? LauncherPaths.MapsFolder : LauncherPaths.BaseFolder
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) LoadFile(dialog.FileName);
    }

    // Loads a map file of the server (used by the Maps and dungeons page). False = the user kept the current map.
    public bool OpenServerMap(string path)
    {
        if (!ConfirmDiscard()) return false;
        LoadFile(path);
        return true;
    }

    private void OpenPath(string path)
    {
        if (!ConfirmDiscard()) return;
        LoadFile(path);
    }

    private void LoadFile(string path)
    {
        try
        {
            MapDocument document = MapDocument.Load(path);
            session.SetDocument(document, dirty: false);
            canvas.FitToMap();
            issuesLabel.Text = "";
            statusLabel.Text = L.F("Opened {0}.", Path.GetFileName(path));
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not open the map:\n{0}", e.Message));
        }
    }

    // A map dropped on the launcher. A file already in the maps folder opens in place. One from anywhere else stays unsaved
    // until Save, which writes it into the maps folder (and asks for a name when that id is already there).
    // False = the user kept the map that was open. Throws when the file is not a map this editor can open.
    public bool OpenDroppedMap(string path, string text)
    {
        MapDocument document = MapDocument.Parse(text);
        string full = Path.GetFullPath(path);
        bool inFolder = JsonFileDrop.IsInside(LauncherPaths.MapsFolder, full);
        if (!inFolder)
        {
            document.Id = MapIdOf(document, path);
            string dest = Path.Combine(LauncherPaths.MapsFolder, document.Id + ".json");
            document.FilePath = File.Exists(dest) ? null : dest;
        }
        else document.FilePath = full;
        if (!ConfirmDiscard()) return false;
        session.SetDocument(document, dirty: !inFolder);
        canvas.FitToMap();
        issuesLabel.Text = "";
        statusLabel.Text = inFolder
            ? L.F("Opened {0}.", Path.GetFileName(path))
            : document.FilePath == null
                ? L.F("Opened {0}. A map called \"{1}\" is already in the maps folder, so Save asks for a file name there.", Path.GetFileName(path), document.Id)
                : L.F("Opened {0}. Save writes it to the maps folder.", Path.GetFileName(path));
        return true;
    }

    // A room dropped on the launcher. The path has to be procedural_dungeons\<dungeon>\<type>\<id>.json (anywhere).
    // A file already in this server's folder opens in place. Any other copy stays unsaved until Save, which writes it
    // into procedural_dungeons and does not delete the file that was dropped. False = the user kept the document that was open.
    public bool OpenDroppedRoom(string path, string text)
    {
        if (!JsonFileDrop.TryRoomPlace(path, out string dungeon, out RoomType type, out string id))
            throw new FormatException(L.T("This is a room file. It has to sit in procedural_dungeons\\<dungeon>\\<room type>\\ (start, common, loot, miniboss, boss or trophy) so Save can put it in the right folder."));
        string canonical = Path.GetFullPath(Path.Combine(LauncherPaths.ProceduralFolder, dungeon, ProceduralRules.FolderName(type), id + ".json"));
        bool inPlace = string.Equals(canonical, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        MapDocument document = RoomDocument.Open(dungeon, type, id, text, inPlace ? path : null);
        if (!ConfirmDiscard()) return false;
        session.SetDocument(document, dirty: !inPlace);
        canvas.FitToMap();
        issuesLabel.Text = "";
        if (inPlace) statusLabel.Text = L.F("Opened the room {0}.", id);
        else if (File.Exists(canonical))
            statusLabel.Text = L.F("Opened {0}. A room called \"{1}\" is already in {2}\\{3}. Save will not replace it until the room has another name or another type.", Path.GetFileName(path), id, dungeon, ProceduralRules.FolderName(type));
        else statusLabel.Text = L.F("Opened {0}. Save writes it to {1}\\{2}.", Path.GetFileName(path), dungeon, ProceduralRules.FolderName(type));
        return true;
    }

    // The id written in the file, or one made from the file name when that id is not a map id.
    private static string MapIdOf(MapDocument document, string path)
    {
        if (MapFactory.IsValidId(document.Id)) return document.Id;
        string stem = Path.GetFileNameWithoutExtension(path);
        if (!stem.Any(char.IsLetterOrDigit))
            throw new FormatException(L.T("The file name is the id of the map: use only lowercase letters, digits and _ (up to 60 characters)."));
        string id = MapFactory.SuggestId(stem);
        if (id.Length > 60) id = id.Substring(0, 60).TrimEnd('_');
        if (!MapFactory.IsValidId(id))
            throw new FormatException(L.T("The file name is the id of the map: use only lowercase letters, digits and _ (up to 60 characters)."));
        return id;
    }

    private string? AskSavePath(MapDocument document)
    {
        string folder = document.FilePath != null ? Path.GetDirectoryName(document.FilePath) ?? LauncherPaths.MapsFolder : LauncherPaths.MapsFolder;
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
            folder = LauncherPaths.BaseFolder;
        }
        using var dialog = new SaveFileDialog
        {
            Title = L.T("Save map"),
            Filter = L.T("Map files (*.json)") + "|*.json",
            DefaultExt = "json",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = folder,
            FileName = (document.Id.Length > 0 ? document.Id : "new_map") + ".json"
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    // Saves the map. A map with errors is only saved as a draft ("draft": true), when the user agrees.
    public bool Save(bool saveAs)
    {
        if (InRoomMode) return SaveRoom();
        MapDocument document = session.Document;
        string? path = document.FilePath;
        if (saveAs || path == null)
        {
            path = AskSavePath(document);
            if (path == null) return false;
        }

        string id = Path.GetFileNameWithoutExtension(path);
        if (!MapFactory.IsValidId(id))
        {
            Ui.ShowError(this, L.T("The file name is the id of the map: use only lowercase letters, digits and _ (up to 60 characters)."));
            return false;
        }
        if (document.Id != id) document.Id = id;

        List<MapIssue> issues = MapValidator.Validate(document);
        int errors = issues.Count(i => i.Level == IssueLevel.Error);
        int warnings = issues.Count - errors;
        bool draft = false;
        if (errors > 0)
        {
            using var dialog = new ValidationDialog(issues, CheckMode.BlockedSave);
            if (dialog.ShowDialog(this) != DialogResult.Yes) return false;
            draft = true;
        }

        // A file that is written for the first time says who made the map.
        if (!File.Exists(path) && !AskMapInfo(document, L.F("Save the new map \"{0}\"", id), L.T("Name (shown in the server log and in messages):")))
            return false;

        if (draft) document.Root["draft"] = true;
        else document.Root.Remove("draft");

        try
        {
            BackupOnce(path);
            document.Save(path);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not save the map:\n{0}", e.Message));
            return false;
        }

        session.MarkSaved();
        UpdateFileLabel();
        if (draft) issuesLabel.Text = L.F("Draft: {0} error(s)", errors);
        else issuesLabel.Text = warnings > 0 ? L.F("{0} warning(s): Tools > Check map", warnings) : "";
        statusLabel.Text = L.F("Saved {0}.", path) + (draft ? " " + L.T("It is a draft: it may not work on the server until the errors are fixed.") : "");
        return true;
    }

    // The window of the first save of a map or a room. False = cancelled, and nothing is written.
    private bool AskMapInfo(MapDocument document, string title, string nameLabel)
    {
        ContentInfo from = ContentInfo.From(document.Root);
        if (from.Name.Length == 0) from.Name = document.Id;
        ContentInfo? info = ContentInfoForm.Ask(FindForm(), context.Settings, title, from, nameLabel, false);
        if (info == null) return false;
        session.Checkpoint();
        document.Name = info.Name;
        info.WriteTo(document.Root, false);
        // The Map page shows what was just written.
        session.Refresh();
        return true;
    }

    // Saves the room in its file of the dungeon (procedural_dungeons\<dungeon>\<type>\<id>.json). A room with errors is left out of the draw by the server,
    // so the user is asked first; the file is written anyway when they agree, so the work is not lost.
    private bool SaveRoom()
    {
        MapDocument document = session.Document;
        RoomInfo info = document.Room!;
        RoomType type = RoomDocument.TypeOf(document);
        List<MapIssue> issues = RoomDocument.Issues(document);
        int errors = issues.Count(i => i.Level == IssueLevel.Error);
        int warnings = issues.Count - errors;
        if (errors > 0)
        {
            using var dialog = new ValidationDialog(issues, CheckMode.BlockedRoomSave);
            if (dialog.ShowDialog(this) != DialogResult.Yes) return false;
        }

        string directory = Path.Combine(LauncherPaths.ProceduralFolder, info.Dungeon, ProceduralRules.FolderName(type));
        string path = Path.Combine(directory, info.Id + ".json");
        bool sameFile = info.Path != null && string.Equals(Path.GetFullPath(info.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        if (!sameFile && File.Exists(path))
        {
            Ui.ShowError(this, L.F("There is already a room {0} in the folder {1}. Pick another type for this room, or another name for it.", info.Id, ProceduralRules.FolderName(type)));
            return false;
        }
        if (info.Path == null && !AskMapInfo(document, L.F("Save the new room \"{0}\"", info.Id), L.T("Name of the room:")))
            return false;
        try
        {
            Directory.CreateDirectory(directory);
            BackupOnce(path, "rooms");
            TextFiles.WriteAtomic(path, RoomDocument.ToText(document), withBom: false);
            // a room moved to another type: the old file goes
            if (info.Path != null && !sameFile && File.Exists(info.Path)) File.Delete(info.Path);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not save the room:\n{0}", e.Message));
            return false;
        }
        info.Path = path;
        info.OriginalType = ProceduralRules.FolderName(type);
        session.MarkSaved();
        UpdateFileLabel();
        issuesLabel.Text = errors > 0 ? L.F("{0} error(s): Tools > Check room", errors) : warnings > 0 ? L.F("{0} warning(s): Tools > Check room", warnings) : "";
        statusLabel.Text = L.F("Saved {0}.", path) + (errors > 0 ? " " + L.T("The server leaves it out of the draw until the errors are fixed.") : "");
        return true;
    }

    // The first time a file of the maps folder is overwritten in this session, the old one is copied to server\_backup.
    private void BackupOnce(string path, string kind = "maps")
    {
        if (!File.Exists(path) || !backedUp.Add(path)) return;
        try
        {
            string folder = LauncherPaths.NewBackupFolder(kind);
            File.Copy(path, Path.Combine(folder, Path.GetFileName(path)), true);
        }
        catch
        {
            // The backup is a courtesy: saving goes on.
        }
    }
}
