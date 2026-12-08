using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The file actions of the Enemy AI tab (File and Edit menus, the file's menu in the context bar): new, save, save as, revert, rename,
// move, duplicate, delete, import, export; and what an edit of the open file does (a generic AI sends it to a new AI).
internal sealed partial class AiTab
{
    // What the actions can do now (the menus read it when they open, the context bar when it is updated).
    private bool CanEdit => current != null && current.LoadError == null;
    private bool HasPicked => picked != null;
    private bool PickedReadable => picked != null && picked.LoadError == null;
    private bool PickedLocked => picked != null && store.IsProtected(picked);
    private bool CanSave => CanEdit && (current!.Dirty || current.IsNew || DirtyBehaviorsOfCurrent().Any());
    private bool CanRevert => CanEdit && current!.Dirty && !current.IsNew;
    private bool CanMove => HasPicked && picked!.Kind == AiKind.Brain && !PickedLocked;
    private bool CanSetDefault => PickedReadable && picked!.Kind == AiKind.Brain && choice != null && UnitForAi().Length > 0;

    private void CopyId()
    {
        if (picked != null) Clipboard.SetText(picked.Id);
    }

    private void OnEdited()
    {
        if (current == null) return;
        if (store.IsProtected(current))
        {
            // A generic AI is never changed: the edit is moved to a new AI made for the unit once the field that raised it is done.
            if (diverting) return;
            diverting = true;
            if (IsHandleCreated) BeginInvoke(new Action(DivertToCopy));
            else DivertToCopy();
            return;
        }
        current.Dirty = true;
        UpdateHeader();
        Simulate(false);
    }

    // The open file is generic (or a behavior one uses) and was changed in memory: the changes become "new <unit> AI" (unsaved, in the
    // folder of the unit, offered to the unit) and the generic file is read from the disk again. The simulation goes on.
    private void DivertToCopy()
    {
        diverting = false;
        AiDoc? source = current;
        if (source == null || !store.IsProtected(source)) return;
        try
        {
            AiDoc copy = store.DivertEdits(source, UnitForAi(), FolderForAi());
            divertedFrom = source.Id;
            divertedTo = copy;
            loaded = copy;
            SelectNode(copy);
            Rebind(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Text.Json.JsonException)
        {
            Ui.ShowError(this, L.F("Could not keep the generic AI as it was: {0}", e.Message));
        }
    }

    private void NewDoc(AiKind kind)
    {
        string? name = AiPrompt.Ask(this, kind == AiKind.Brain ? L.T("New AI") : L.T("New behavior"),
            L.T("Name (the file name is made from it):"), kind == AiKind.Brain ? L.T("My AI") : L.T("My behavior"));
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            JsonObject root = kind == AiKind.Brain ? AiFields.NewBrain(name) : AiFields.NewBehavior(name);
            string unit = UnitForAi();
            // A new AI is made for the unit in the simulator and goes to its folder (a generic AI is protected, so none is made by accident).
            if (kind == AiKind.Brain && unit.Length > 0) root["units"] = new JsonArray(unit);
            AiDoc doc = store.Add(kind, name, root, true, kind == AiKind.Brain ? FolderForAi() : null);
            SelectNode(doc);
            LoadPicked();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    private void DuplicateCurrent()
    {
        if (picked == null) return;
        AiDoc copy = store.Duplicate(picked, UnitForAi(), FolderForAi());
        SelectNode(copy);
        LoadPicked();
    }

    // The enemy types of enemies.json that run an AI file (those are told to change if the file goes away or changes id).
    private IEnumerable<string> TypesUsing(AiDoc doc)
    {
        if (doc.Kind != AiKind.Brain) return Enumerable.Empty<string>();
        return byLabel.Values.Where(c => c.IsType && c.Label.StartsWith(L.T("type") + ":", StringComparison.Ordinal) &&
                                         string.Equals(c.OwnAi, doc.Id, StringComparison.OrdinalIgnoreCase)).Select(c => c.TypeId).ToList();
    }

    // The name of an AI is its file name. Renaming keeps everything that points to the file pointing to it: the unit types of
    // enemies.json and of every map, the enemies of the open world, the formations and the AIs that summon it.
    private void RenameCurrent()
    {
        if (picked == null) return;
        if (Protected(picked)) return;
        string? typed = AiPrompt.Ask(this, L.T("Rename"), L.T("New file name (lowercase letters, digits and _):"), picked.Id);
        if (string.IsNullOrWhiteSpace(typed)) return;
        string id = AiCatalog.CleanId(typed);
        if (id.Length == 0 || string.Equals(id, picked.Id, StringComparison.Ordinal)) return;

        AiDoc doc = picked;
        string oldId = doc.Id;
        bool wasClean = !doc.Dirty && !doc.IsNew;
        List<RefUse> uses = doc.Kind == AiKind.Brain ? AiReferences.Find(RefKind.Brain, oldId, store) : new List<RefUse>();
        if (uses.Count > 0 && !Ui.Confirm(this, L.F("\"{0}\" is used in:\n{1}\n\nRename it to \"{2}\" and update all of those?", oldId, AiReferences.Describe(uses), id)))
            return;
        try
        {
            store.Rename(doc, id);
        }
        catch (Exception e) when (e is InvalidOperationException || e is IOException)
        {
            Ui.ShowError(this, e.Message);
            return;
        }

        if (doc.Kind == AiKind.Brain)
        {
            AiReferences.Rename(RefKind.Brain, oldId, doc.Id, store, out List<string> problems);
            // The type the tab was opened for may not be in the open map (a world enemy is a copy made for the tab): it follows too.
            if (mapType != null && string.Equals(Json.Str(mapType, EnemyAiEditors.AiField).Trim(), oldId, StringComparison.OrdinalIgnoreCase))
                mapType[EnemyAiEditors.AiField] = doc.Id;
            if (problems.Count > 0) Ui.ShowError(this, L.F("Some places could not be updated:\n{0}", string.Join("\n", problems)));
        }
        // A file that had nothing unsaved gets the new name written inside it at once (id and name), so the file and what it says agree.
        if (wasClean)
        {
            try
            {
                store.Save(doc);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            {
                Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
            }
        }
        SelectNode(doc);
        RefreshAfterRename();
    }

    // The labels of the unit list carry the AI of each type ("type: boss1 - AI old_id"), so the list is made again, on the same unit.
    private void RefreshAfterRename()
    {
        AiUnitChoice? was = choice;
        AiDoc? keepLoaded = loaded;
        if (mapType != null && mapChoice != null && was != null && (ReferenceEquals(was, mapChoice) || was.Label == mapChoice.Label))
        {
            OpenType(mapTypeName, mapType);
        }
        else
        {
            string typeId = was?.IsType == true ? was.TypeId : "";
            string kind = was?.IsType == true && was.Label.Contains(':') ? was.Label.Substring(0, was.Label.IndexOf(':') + 1) : "";
            FillUnits(false, was != null && !was.IsType ? was.Label : null,
                typeId.Length == 0 ? null : c => c.IsType && c.TypeId == typeId && c.Label.StartsWith(kind, StringComparison.Ordinal));
        }
        if (keepLoaded != null && !ReferenceEquals(keepLoaded, OwnDoc()))
        {
            loaded = keepLoaded;
            Rebind();
        }
        else UpdateHeader();
    }

    private void MoveCurrent()
    {
        if (picked == null || picked.Kind != AiKind.Brain) return;
        if (Protected(picked)) return;
        string? typed = AiPrompt.Ask(this, L.T("Move to folder"),
            L.T("Folder: generic, world or dungeons/<name> (the tutorial is a dungeon):"), picked.Origin.Length > 0 ? picked.Origin : AiCatalog.GenericFolder);
        if (string.IsNullOrWhiteSpace(typed)) return;
        string? origin = AiStore.NormalizeOrigin(typed);
        if (origin == null)
        {
            Ui.ShowError(this, L.T("Use generic, world, or dungeons/<name> (for example dungeons/arena)."));
            return;
        }
        try
        {
            store.Move(picked, origin);
            SelectNode(picked);
        }
        catch (Exception e) when (e is IOException || e is InvalidOperationException)
        {
            Ui.ShowError(this, e.Message);
        }
    }

    // A generic AI (or a behavior one uses) is never renamed, moved or deleted from here: says so and returns true.
    private bool Protected(AiDoc doc)
    {
        if (!store.IsProtected(doc)) return false;
        Ui.ShowInfo(this, L.T(AiStore.ProtectedText));
        return true;
    }

    private void DeleteCurrent()
    {
        if (picked == null) return;
        if (Protected(picked)) return;
        string extra = picked.Kind == AiKind.Behavior && store.UsedBy(picked).Any()
            ? "\n\n" + L.F("These AIs use it and will have a state with a missing behavior: {0}", string.Join(", ", store.UsedBy(picked)))
            : "";
        List<string> types = TypesUsing(picked).ToList();
        if (types.Count > 0) extra += "\n\n" + L.F("The enemy types {0} (enemies.json) use this AI and will fall back to their normal behavior.", string.Join(", ", types));
        if (!Ui.Confirm(this, L.F("Delete \"{0}\"?\n\nThe file goes to server\\_backup, it is not lost for good.", picked.Id) + extra)) return;
        try
        {
            AiDoc doc = picked;
            if (ReferenceEquals(loaded, doc)) loaded = null;
            picked = null;
            store.Delete(doc);
            Rebind();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not delete the file: {0}", e.Message));
        }
    }

    // The behavior files the open AI uses that were changed from its states (Movement and Weapons of a state that acts like a file).
    private IEnumerable<AiDoc> DirtyBehaviorsOfCurrent()
    {
        if (current == null || current.Kind != AiKind.Brain) return Enumerable.Empty<AiDoc>();
        return AiPackage.UsedBehaviors(current.Root)
            .Select(id => store.Find(AiKind.Behavior, id))
            .Where(d => d != null && d.Dirty)
            .Cast<AiDoc>()
            .ToList();
    }

    private void OnValuesFileEdited(AiDoc behavior)
    {
        UpdateHeader();
        Simulate(false);
    }

    private void SaveCurrent()
    {
        if (current == null) return;
        try
        {
            if (current.Dirty || current.IsNew) store.Save(current);
            foreach (AiDoc behavior in DirtyBehaviorsOfCurrent()) store.Save(behavior);
            UpdateHeader();
            Simulate(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    // "Save as...": the open file under a new name, saved now in the folder of the unit (a generic AI becomes an AI made for the unit).
    private void SaveAs()
    {
        if (current == null || current.LoadError != null) return;
        string unit = UnitForAi();
        bool generic = current.Kind == AiKind.Brain && AiLibrary.IsGenericOrigin(current.Origin);
        string suggestion = generic || store.IsProtected(current) ? AiStore.SpecificName(current.Kind, unit) : current.DisplayName + " " + L.T("(copy)");
        string? name = AiPrompt.Ask(this, L.T("Save as"), L.T("Name (the file name is made from it):"), suggestion);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            AiDoc made = store.SaveAs(current, name, unit, FolderForAi());
            loaded = ReferenceEquals(made, OwnDoc()) ? null : made;
            divertedTo = null;
            SelectNode(made);
            Rebind(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is System.Text.Json.JsonException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    private void SaveAll()
    {
        TrySaveAll();
        UpdateHeader();
    }

    private bool TrySaveAll()
    {
        try
        {
            store.SaveAll();
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
            return false;
        }
    }

    // Throws away the changes of the open file and reads it from the disk again.
    private void Revert()
    {
        if (current == null || current.IsNew) return;
        if (!Ui.Confirm(this, L.F("Throw away the changes of \"{0}\" and read it from the disk again?", current.Id))) return;
        current.Dirty = false;
        ReloadStore();
    }

    private void ReloadFromDisk()
    {
        ReloadStore();
        FillUnits(true);
        if (store.AnyDirty) Ui.ShowInfo(this, L.T("Files with unsaved changes were kept as they are in the launcher."));
    }

    // Reads the ai folder again; the file loaded on the unit and the selected one are found again in the new documents.
    private void ReloadStore()
    {
        (AiKind Kind, string Id)? loadedKey = loaded == null ? null : (loaded.Kind, loaded.Id);
        (AiKind Kind, string Id)? pickedKey = picked == null ? null : (picked.Kind, picked.Id);
        store.Reload();
        loaded = loadedKey == null ? null : store.Find(loadedKey.Value.Kind, loadedKey.Value.Id);
        picked = pickedKey == null ? null : store.Find(pickedKey.Value.Kind, pickedKey.Value.Id);
        if (picked != null) SelectNode(picked);
        Rebind();
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(store.BrainsFolder);
            Directory.CreateDirectory(store.BehaviorsFolder);
        }
        catch (IOException)
        {
            // Opening the folder reports it.
        }
        Ui.OpenFolder(this, store.Folder);
    }

    private void ExportCurrent()
    {
        if (picked == null) return;
        using var dialog = new SaveFileDialog
        {
            Title = L.T("Export"),
            Filter = L.T("AI files") + " (*.json)|*.json",
            FileName = picked.Id + ".ai.json",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            // A generic AI is exported as an AI made for the unit in the simulator, never as the generic one.
            string exported = store.Export(picked, dialog.FileName, UnitForAi(), FolderForAi());
            int behaviors = picked.Kind == AiKind.Brain ? AiPackage.UsedBehaviors(picked.Root).Count(id => store.Find(AiKind.Behavior, id) != null) : 0;
            Ui.ShowInfo(this, L.F("Saved {0}\n\nIt holds \"{1}\"{2}.", dialog.FileName, exported,
                behaviors > 0 ? " " + L.F("and {0} behavior(s) it uses", behaviors) : ""));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    private void ImportFile()
    {
        using var dialog = new OpenFileDialog { Title = L.T("Import"), Filter = L.T("AI files") + " (*.json)|*.json|" + L.T("All files") + "|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            AiPackage.Contents contents = AiStore.ReadShared(dialog.FileName);
            string what = string.Join(", ", contents.Brains.Select(b => b.Id).Concat(contents.Behaviors.Select(b => b.Id)));
            if (!Ui.Confirm(this, L.F("Add {0} AI(s) and {1} behavior(s) to your files?\n\n{2}\n\nNothing of yours is overwritten: a file with the same id gets a new one.",
                    contents.Brains.Count, contents.Behaviors.Count, what))) return;
            List<AiDoc> added = store.Import(contents, true, (FolderForAi(), UnitForAi()));
            AiDoc? first = added.FirstOrDefault(d => d.Kind == AiKind.Brain) ?? added.FirstOrDefault();
            if (first != null)
            {
                SelectNode(first);
                LoadPicked();
            }
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not read the file: {0}", e.Message));
        }
    }
}
