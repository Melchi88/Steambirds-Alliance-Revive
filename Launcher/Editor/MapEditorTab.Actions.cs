using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// Map editor tab: the test play, the check, the field export and import and the text edit.
internal sealed partial class MapEditorTab
{
    // ------------------------------------------------------------------ tools

    private bool testing;

    // The plane and the equipment of the Play test (MapTestLoadoutForm). The test server reads the choice when the game logs in.
    private async void EditTestLoadout()
    {
        if (testing) return;
        testing = true;
        try
        {
            statusLabel.Text = L.T("Listing the items of the game...");
            string problem = await MapTestLoadoutFile.EnsureOptionsAsync(context.GameFolder);
            if (problem.Length > 0)
            {
                statusLabel.Text = L.T("The test loadout could not be opened.");
                Ui.ShowError(this, problem);
                return;
            }
            List<MapTestLoadoutFile.PlaneClass> classes = MapTestLoadoutFile.LoadOptions();
            if (classes.Count == 0)
            {
                statusLabel.Text = L.T("The test loadout could not be opened.");
                Ui.ShowError(this, L.T("The server listed no planes. Check the game folder in the Client tab."));
                return;
            }
            using var form = new MapTestLoadoutForm(classes, MapTestLoadoutFile.Load());
            if (form.ShowDialog(this) != DialogResult.OK)
            {
                statusLabel.Text = "";
                return;
            }
            MapTestLoadoutFile.Save(form.Result);
            statusLabel.Text = L.T("Test loadout saved. It applies the next time the game is opened with Play test.");
        }
        catch (Exception e)
        {
            statusLabel.Text = L.T("The test loadout could not be opened.");
            Ui.ShowError(this, L.F("Could not save the test loadout: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }

    // Saves the map and opens the game on it (MapTestRunner): the server of the test has nothing but this map.
    private async void PlayTest()
    {
        if (testing) return;
        if (InRoomMode)
        {
            await PlayTestRoom();
            return;
        }
        testing = true;
        try
        {
            MapDocument document = session.Document;
            if ((document.FilePath == null || session.Dirty) && !Save(false)) return;
            if (document.FilePath == null) return;
            if (document.Root.ContainsKey("draft"))
            {
                Ui.ShowInfo(this, L.T("The map has errors (it was saved as a draft), so the server would not take it. Fix them first: Tools > Check map."));
                return;
            }

            statusLabel.Text = L.T("Starting the test server and the game...");
            bool opened = await MapTestRunner.RunAsync(context, this, document.FilePath);
            statusLabel.Text = opened
                ? L.T("The game is on this map. After changing it, save and type /restart in the game's chat.")
                : L.T("The test did not start.");
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not start the test: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }

    // "Play test" in room mode: the room as it is now (not the file), alone in a map made by the same assembler the server uses, in the game through the map test server.
    private async Task PlayTestRoom()
    {
        RoomInfo info = session.Document.Room!;
        RoomParse parsed;
        try
        {
            parsed = RoomDocument.Parse(session.Document);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, e.Message);
            return;
        }
        if (parsed.Room == null || parsed.Errors.Count > 0)
        {
            Ui.ShowError(this, L.T("The room has errors: fix them first (Tools > Check room says which)."));
            return;
        }
        testing = true;
        try
        {
            string path = RoomPlayTest.FileOf(info.Dungeon, info.Id);
            File.WriteAllText(path, RoomPlayTest.MapText(info.Dungeon, parsed.Room), new System.Text.UTF8Encoding(false));
            statusLabel.Text = L.T("Starting the test server and the game...");
            bool opened = await MapTestRunner.RunAsync(context, this, path);
            statusLabel.Text = opened
                ? L.T("The game is on this room. After changing it, press Play test again, or type /restart in the game's chat.")
                : L.T("The test did not start.");
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not start the test: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }

    private void CheckMap()
    {
        bool room = InRoomMode;
        List<MapIssue> issues = room ? RoomDocument.Issues(session.Document) : MapValidator.Validate(session.Document);
        int errors = issues.Count(i => i.Level == IssueLevel.Error);
        issuesLabel.Text = issues.Count == 0 ? "" : L.F("{0} error(s), {1} warning(s)", errors, issues.Count - errors);
        using var dialog = new ValidationDialog(issues, room ? CheckMode.ReportRoom : CheckMode.Report);
        dialog.ShowDialog(this);
    }

    private void CenterMap()
    {
        session.Checkpoint();
        if (!MapTransforms.CenterOnGrid(session.Document))
        {
            Ui.ShowInfo(this, L.T("The map has no floor yet, or it is already centered."));
            return;
        }
        session.Touch();
        ReloadVisiblePage();
        canvas.FitToMap();
    }

    // Tools > Export fields: every list of the right side of the editor, as text, on the clipboard.
    private void ExportFields()
    {
        string text = MapFieldTransfer.Export(session.Document, out int sections, out int entries);
        if (text.Length == 0)
        {
            Ui.ShowInfo(this, L.T("This map has no fields to copy yet."));
            return;
        }
        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not use the clipboard: {0}", e.Message));
            return;
        }
        statusLabel.Text = L.F("Copied {0} lists ({1} entries) to the clipboard. Open another map and use Tools > Import fields from the clipboard.", sections, entries);
    }

    // Tools > Import fields: reads the clipboard, asks what to bring in and how, and puts it into the map (one undo step).
    private void ImportFields()
    {
        string text;
        try
        {
            text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not use the clipboard: {0}", e.Message));
            return;
        }
        CopiedFields? copied = MapFieldTransfer.Parse(text, out string error);
        if (copied == null)
        {
            Ui.ShowError(this, error.Length > 0 ? error : L.T("The clipboard has no text."));
            return;
        }

        using var dialog = new ImportFieldsDialog(copied, session.Document);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        HashSet<string> chosen = dialog.Chosen;
        if (chosen.Count == 0) return;

        session.Checkpoint();
        List<string> report = MapFieldTransfer.Apply(session.Document, copied, chosen, dialog.Replace);
        session.Touch();
        foreach (EditorPage page in pageList) stalePages.Add(page);
        ReloadVisiblePage();
        RefreshChoices();
        canvas.Invalidate();
        statusLabel.Text = L.T("Fields imported.");
        Ui.ShowInfo(this, string.Join("\n", report));
    }

    private void EditText()
    {
        // In room mode the text is the room file as it would be saved (the unit types are the dungeon's, with `typeOverrides` for what this room changes).
        bool room = InRoomMode;
        string before;
        try
        {
            before = room ? RoomDocument.ToText(session.Document) : session.Document.Serialize();
        }
        catch (Exception e)
        {
            Ui.ShowError(this, e.Message);
            return;
        }
        using var dialog = new RawJsonDialog(before);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string text = dialog.EditedText.Replace("\r\n", "\n");
        if (text == before.Replace("\r\n", "\n")) return;
        try
        {
            if (room)
            {
                // the text is a room file: it becomes the document again (the room keeps its place in the dungeon; the id and the type follow the text)
                RoomInfo info = session.Document.Room!;
                RoomType type = ProceduralRules.TryParseType(Json.Str(session.Document.Root, "type"), out RoomType now) ? now : RoomType.Common;
                MapDocument edited = RoomDocument.Open(info.Dungeon, type, info.Id, text, info.Path);
                session.ReplaceText(edited.Serialize());
                // the floor art and the flags of the new document stay as the dungeon gives them
                session.Document.Room!.HallFollowsFloor = edited.Room!.HallFollowsFloor;
                session.Document.Room.SynthesizedHall = edited.Room.SynthesizedHall;
            }
            else session.ReplaceText(text);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("The text is not a valid map:\n{0}", e.Message));
        }
    }
}
