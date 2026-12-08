using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The AI on the unit: the AI picker of the context bar (the AIs that fit the unit, the other AIs, the behavior files, a file of this
// computer, back to the unit's AI, set as the default) and what loading one does.
internal sealed partial class AiTab
{
    // The AIs that fit the unit in the simulator, with a note: the unit's own, the ones made for it, then the generic ones. The AI
    // open now comes first when it is none of those.
    private List<(string Id, string Note)> FittingAis()
    {
        var list = new List<(string Id, string Note)>();
        if (choice == null) return list;
        string own = OwnDoc()?.Id ?? "";
        string now = current != null && current.Kind == AiKind.Brain ? current.Id : "";
        var names = new List<string>();
        if (choice.UnitName.Length > 0) names.Add(choice.UnitName);
        List<(string Id, bool Specific)> fit = store.ApplicableBrains(names);
        if (now.Length > 0 && !fit.Any(f => f.Id.Equals(now, StringComparison.OrdinalIgnoreCase)))
            list.Add((now, L.T("not made for this unit")));
        foreach ((string id, bool specific) in fit)
            list.Add((id, id.Equals(own, StringComparison.OrdinalIgnoreCase) ? L.T("the unit's AI") : specific ? L.T("made for this unit") : L.T("generic")));
        return list;
    }

    // The menu of the AI picker, under the control that opened it.
    private void ShowAiPicker(Control anchor)
    {
        if (choice == null) return;
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        string now = current != null && current.Kind == AiKind.Brain ? current.Id : "";
        foreach ((string id, string note) in FittingAis())
        {
            string captured = id;
            var item = new ToolStripMenuItem(id)
            {
                ShortcutKeyDisplayString = note,
                Checked = id.Equals(now, StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) => PickAi(captured);
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(OtherAisItem());
        menu.Items.Add(BehaviorFilesItem());
        menu.Items.Add(Item(L.T("A file on this computer..."), LoadAiFromFile));
        menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem back = Item(L.T("Back to the unit's AI"), BackToOwn);
        back.Enabled = loaded != null;
        menu.Items.Add(back);
        ToolStripMenuItem setDefault = Item(L.T("Set as the default AI for this unit"), SetAsDefault);
        setDefault.Enabled = CanSetDefault;
        setDefault.ToolTipText = SetDefaultTip;
        menu.Items.Add(setDefault);
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private static string SetDefaultTip => L.T("Sets this AI as the default for this unit and adds it to the unit's specific AI list. A unit in a biome of the open world is saved for that biome. A type of enemies.json is updated there. For dungeons it does not change every dungeon map.");

    // "Other AIs": any AI of the folders (also the ones made for other units), by folder.
    private ToolStripMenuItem OtherAisItem()
    {
        var other = new ToolStripMenuItem(L.T("Other AIs"));
        foreach (IGrouping<string, AiDoc> folder in store.Brains.Where(d => d.LoadError == null)
                     .GroupBy(d => d.Origin.Length == 0 ? L.T("(no folder)") : d.Origin).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var sub = new ToolStripMenuItem(folder.Key);
            foreach (AiDoc doc in folder.OrderBy(d => d.Id, StringComparer.OrdinalIgnoreCase))
            {
                AiDoc captured = doc;
                var item = new ToolStripMenuItem(doc.Id) { Checked = ReferenceEquals(doc, current) };
                item.Click += (_, _) =>
                {
                    SelectNode(captured);
                    if (!FollowOnMap(captured)) LoadPicked();
                };
                sub.DropDownItems.Add(item);
            }
            other.DropDownItems.Add(sub);
        }
        other.Enabled = other.DropDownItems.Count > 0;
        return other;
    }

    // "Behavior files": a file of the behaviors folder opens in the editor (its Movement and Weapons), loaded on the unit to test it.
    private ToolStripMenuItem BehaviorFilesItem()
    {
        var files = new ToolStripMenuItem(L.T("Behavior files"));
        foreach (AiDoc doc in store.Behaviors.Where(d => d.LoadError == null))
        {
            AiDoc captured = doc;
            var item = new ToolStripMenuItem(doc.Id) { Checked = ReferenceEquals(doc, current) };
            item.Click += (_, _) => OpenBehaviorFile(captured);
            files.DropDownItems.Add(item);
        }
        files.Enabled = files.DropDownItems.Count > 0;
        return files;
    }

    // One of the AIs that fit was picked (the picker or the empty page).
    private void PickAi(string id)
    {
        AiDoc? doc = store.Find(AiKind.Brain, id);
        if (doc == null || doc.LoadError != null) return;
        SelectNode(doc);
        if (!FollowOnMap(doc)) LoadPicked();
    }

    private void LoadPicked()
    {
        if (picked == null) return;
        if (picked.LoadError != null)
        {
            Ui.ShowError(this, L.F("This file could not be read, so it cannot be edited here:\n\n{0}\n\nFix it with a text editor (the file is in the ai folder) and press Reload.", picked.LoadError));
            return;
        }
        loaded = ReferenceEquals(picked, OwnDoc()) ? null : picked;
        Rebind();
    }

    private void BackToOwn()
    {
        if (loaded == null) return;
        if (loaded.Dirty)
        {
            DialogResult answer = MessageBox.Show(this,
                L.F("\"{0}\" has changes that are not saved.\n\nYes: save it and go back.\nNo: go back without saving (it stays marked as unsaved in the list).", loaded.Id),
                LauncherInfo.Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return;
            if (answer == DialogResult.Yes)
            {
                try
                {
                    store.Save(loaded);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
                {
                    Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
                    return;
                }
            }
        }
        loaded = null;
        Rebind();
    }

    // The tab was opened for a unit type of the map: picking another AI here picks it on that type too, so the map, the unit in the
    // simulator and the editor all agree and there is no "this is not the unit's AI" to warn about. False = not the case, nothing changed.
    private bool FollowOnMap(AiDoc doc)
    {
        if (mapType == null || mapChoice == null || choice == null || doc.Kind != AiKind.Brain) return false;
        if (!ReferenceEquals(choice, mapChoice) && !string.Equals(choice.Label, mapChoice.Label, StringComparison.Ordinal)) return false;
        if (string.Equals(Json.Str(mapType, EnemyAiEditors.AiField).Trim(), doc.Id, StringComparison.OrdinalIgnoreCase)) return false;
        mapBefore?.Invoke();
        string formation = Json.Str(mapType, "formation").Trim();
        mapType[EnemyAiEditors.AiField] = doc.Id;
        // An AI on a type means no formation picked on it (the map editor does the same when the AI field changes).
        mapType.Remove("formation");
        mapAfter?.Invoke();
        OpenType(mapTypeName, mapType);
        if (formation.Length > 0)
        {
            followNote = L.F("The formation \"{0}\" is off for this unit now: an AI and a formation are not both set.", formation);
            UpdateHeader();
        }
        return true;
    }

    private void LoadAiFromFile()
    {
        using var dialog = new OpenFileDialog { Title = L.T("Load an AI file"), Filter = L.T("AI files") + " (*.json)|*.json|" + L.T("All files") + "|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            AiPackage.Contents contents = AiStore.ReadShared(dialog.FileName);
            if (contents.Brains.Count == 0)
            {
                Ui.ShowError(this, L.T("That file has no AI in it (only behaviors, or something else)."));
                return;
            }
            // The file goes into the list as new, unsaved files (nothing is written to the ai folder until you save them).
            List<AiDoc> added = store.Import(contents, false, (FolderForAi(), UnitForAi()));
            AiDoc? brain = added.FirstOrDefault(d => d.Kind == AiKind.Brain);
            if (brain == null) return;
            SelectNode(brain);
            if (!FollowOnMap(brain)) LoadPicked();
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not read the file: {0}", e.Message));
        }
    }

    // Sets the open brain as the unit's specific AI. A generic brain becomes a saved copy made for the unit; an already specific
    // brain gets the unit in "units". Where that AI is written depends on the row: the open map type, the biome of a world row
    // (world-enemies.json; a world row's id is the game unit, not a type of enemies.json), or a type of enemies.json.
    // Dungeon maps are intentionally not rewritten here: every dungeon file would need to be found.
    private void SetAsDefault()
    {
        if (picked == null || picked.Kind != AiKind.Brain || choice == null) return;
        string unit = UnitForAi();
        if (unit.Length == 0) return;
        string biome = choice.WorldBiome;
        string typeId = choice.TypeId;
        bool enemiesJson = choice.InEnemiesJson;
        try
        {
            AiDoc defaultDoc = picked;
            if (store.IsProtected(picked))
            {
                defaultDoc = store.AddSpecific(picked,
                    (JsonObject)picked.Root.DeepClone(),
                    AiStore.SpecificName(AiKind.Brain, unit),
                    unit,
                    FolderForAi(),
                    true);
            }
            else
            {
                var units = Json.Strings(defaultDoc.Root["units"]).ToList();
                if (!units.Contains(unit, StringComparer.OrdinalIgnoreCase))
                {
                    units.Add(unit);
                    defaultDoc.Root["units"] = new JsonArray(units.Select(name => (JsonNode?)JsonValue.Create(name)).ToArray());
                }
                if (defaultDoc.Dirty || defaultDoc.IsNew) store.Save(defaultDoc);
            }

            loaded = defaultDoc;
            SelectNode(defaultDoc);

            // The row the map editor or the world list opened here is that live object. Any other row is written on its own.
            bool openedHere = mapType != null && mapChoice != null &&
                (ReferenceEquals(choice, mapChoice) || string.Equals(choice.Label, mapChoice.Label, StringComparison.Ordinal));
            bool wroteIdentity = false;
            if (openedHere)
            {
                if (!IsDungeonChoice())
                    FollowOnMap(defaultDoc);
            }
            else if (biome.Length > 0)
            {
                // The id of a biome row is the game unit (flamer), which enemies.json does not have as a type.
                WorldEnemyFiles.SetBiomeAi(biome, typeId, defaultDoc.Id);
                wroteIdentity = true;
            }
            else if (enemiesJson && !IsDungeonChoice())
            {
                EnemyTypeFile.SetAi(typeId, defaultDoc.Id);
                wroteIdentity = true;
            }

            if (wroteIdentity)
            {
                FillUnits(true, null, c => biome.Length > 0
                    ? c.WorldBiome.Equals(biome, StringComparison.OrdinalIgnoreCase) && c.TypeId.Equals(typeId, StringComparison.OrdinalIgnoreCase)
                    : c.InEnemiesJson && c.TypeId.Equals(typeId, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                FillUnits(true);
            }

            if (loaded != null && OwnDoc() != null && loaded.Id.Equals(OwnDoc()!.Id, StringComparison.OrdinalIgnoreCase))
                loaded = null;
            Rebind(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is FormatException || e is System.Text.Json.JsonException)
        {
            Ui.ShowError(this, L.F("Could not set \"{0}\" as the default AI: {1}", picked.Id, e.Message));
        }
    }

    // "Open the file" of a state: the behavior file is loaded in the editor (the AI picker or Back returns to the unit's AI).
    private void OpenBehaviorFile(AiDoc behavior)
    {
        if (behavior.LoadError != null) return;
        SelectNode(behavior);
        loaded = behavior;
        Rebind();
    }
}
