using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.UI;

// "Dungeon" page of the Room editor tab: the creator's side of a procedural dungeon (`_dungeonassets.json`), in a tab (no window): the look of the dungeon
// (name, terrain, territory, key item, the unit that closes a gate), the limits the rooms and the generator need (room and layout sizes, corridor shapes,
// the search limits) and the base unit types the rooms may name. What the host decides (the shape of the dungeon, the gates, the AI of the units, what they
// leave when they die) is the other file, edited in Server > Maps and dungeons > Procedural; a field in the wrong file is refused by the server's check.
internal sealed class DungeonAssetsPanel : UserControl
{
    private readonly ThemedButton saveButton;
    private readonly ThemedButton reloadButton;
    private readonly Label status;
    private readonly ThemedTabControl tabs;
    private readonly DungeonUnitsPanel units;
    private string folder = "";
    private JsonObject? root;
    private bool hasBom;
    private bool dirty;

    // The file was written (the rooms, the check and the preview of the dungeon are out of date: the limits may have changed).
    public event Action? Saved;

    public DungeonAssetsPanel()
    {
        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        reloadButton = Ui.Button(L.T("Reload"), (_, _) => Reload(askFirst: true));
        status = Ui.Note("");
        var top = Ui.WrapFlow(saveButton, reloadButton, status,
            Ui.Help(L.T("The creator's side of a procedural dungeon (_dungeonassets.json): the look, the limits and the base unit types. It comes in the zip with the rooms of the dungeon. The shape of the dungeon, the gates and the AI of the units are the host's (Server tab, Maps and dungeons, Procedural)."),
                L.T("Dungeon settings of the creator")));
        top.Dock = DockStyle.Top;
        top.Padding = new Padding(0, 0, 0, 6);

        units = new DungeonUnitsPanel(hostSide: false, MarkDirty) { Dock = DockStyle.Fill };
        units.TypesChanged += RebuildLook;
        tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        Controls.Add(tabs);
        Controls.Add(top);
        SetEnabled(false);
    }

    public bool Dirty => dirty;

    // Ask before leaving a dungeon whose changes were not saved.
    public bool ConfirmLeave() => !dirty || Ui.Confirm(FindForm(), L.T("Close without saving the changes?"));

    public void SetDungeon(string folderName)
    {
        folder = folderName;
        LoadFiles();
    }

    private void Reload(bool askFirst)
    {
        if (folder.Length == 0 || (askFirst && !ConfirmLeave())) return;
        LoadFiles();
    }

    private void SetEnabled(bool on)
    {
        saveButton.Enabled = on && dirty;
        reloadButton.Enabled = on;
    }

    private void LoadFiles()
    {
        dirty = false;
        tabs.TabPages.Clear();
        root = null;
        if (folder.Length == 0)
        {
            SetEnabled(false);
            Ui.SetStatus(status, L.T("Pick a dungeon above."), TextRole.Muted);
            return;
        }
        try
        {
            root = DungeonSettingsFile.Read(folder, out hasBom);
            DungeonFields.NormalizeDirection(root);
        }
        catch (Exception e)
        {
            SetEnabled(false);
            Ui.SetStatus(status, e.Message, TextRole.Bad);
            return;
        }
        BuildTabs();
        SetEnabled(true);
        Ui.SetStatus(status, L.F("{0}: every value is optional; one you do not change keeps its default and is not written.", DungeonSettingsFile.AssetsFileName), TextRole.Muted);
    }

    private void BuildTabs()
    {
        int keep = Math.Max(0, tabs.SelectedIndex);
        tabs.TabPages.Clear();
        tabs.TabPages.Add(FormPage(L.T("Look"), DungeonFields.CreatorLook(TypeIds)));
        tabs.TabPages.Add(FormPage(L.T("Limits"), DungeonFields.CreatorLimits()));
        units.Bind(root!, folder);
        var unitsPage = new TabPage(L.T("Unit types")) { Padding = Padding.Empty };
        unitsPage.Controls.Add(units);
        tabs.TabPages.Add(unitsPage);
        tabs.SelectedIndex = Math.Min(keep, tabs.TabPages.Count - 1);
    }

    // The first page again: the unit that closes a gate is picked among the types, which changed.
    private void RebuildLook()
    {
        if (root == null || tabs.TabPages.Count == 0) return;
        tabs.TabPages[0].Controls.Clear();
        tabs.TabPages[0].Controls.Add(MakeForm(DungeonFields.CreatorLook(TypeIds)));
    }

    private IEnumerable<string> TypeIds() => root?["types"] is JsonObject types ? types.Select(p => p.Key).ToList() : new List<string>();

    private JsonForm MakeForm(IEnumerable<FieldSpec> fields)
    {
        var form = new JsonForm(fields, () => { }, _ => MarkDirty());
        form.Bind(root!);
        return form;
    }

    private TabPage FormPage(string title, IEnumerable<FieldSpec> fields)
    {
        var page = new TabPage(title) { Padding = new Padding(2, 12, 2, 4) };
        page.Controls.Add(MakeForm(fields));
        return page;
    }

    private void MarkDirty()
    {
        if (root == null) return;
        dirty = true;
        saveButton.Enabled = true;
        Ui.SetStatus(status, L.T("Unsaved changes."), TextRole.Warn);
    }

    // The panel saves what the server would accept: the same check the server makes when it reads the folder.
    private void Save()
    {
        if (root == null) return;
        units.EndEdit();
        List<string> errors = DungeonSettingsFile.Check(root);
        if (errors.Count > 0)
        {
            Ui.ShowError(FindForm(), L.T("The server would not take these settings:") + "\n\n" + string.Join("\n", errors));
            return;
        }
        try
        {
            DungeonSettingsFile.WriteAssets(folder, root, hasBom);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save {0}:\n{1}", DungeonSettingsFile.AssetsFileName, e.Message));
            return;
        }
        dirty = false;
        saveButton.Enabled = false;
        Ui.SetStatus(status, L.F("Saved at {0}.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
        Saved?.Invoke();
    }
}
