using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The context bar of the Formation tab: the open formation (its id, the pencil, the folder it is listed in), its leader and the AI
// the leader runs, Unsaved, the problems and Save. A right click on the formation gives the rest of the file actions.
internal sealed partial class FormationTab
{
    private ContextBar contextBar = null!;
    private Label nameLabel = null!;
    private ThemedButton renameButton = null!;
    private Label folderLabel = null!;
    private FlowLayoutPanel leaderGroup = null!;
    private Label leaderLabel = null!;
    private Label unsavedLabel = null!;
    private StatusPill problemsPill = null!;
    private ThemedButton saveButton = null!;

    private void BuildHeader()
    {
        contextBar = new ContextBar();
        var tip = context.ToolTip;

        nameLabel = ContextBar.Item("", true);
        tip.SetToolTip(nameLabel, L.T("The open formation. Its name is its file name. Right click: copy its id, rename, duplicate, save, reload, open the folder, delete."));
        renameButton = new ThemedButton
        {
            Glyph = "",
            Compact = true,
            Kind = ButtonKind.Quiet,
            Margin = new Padding(0, 4, 3, 3),
            Tip = L.T("Gives the formation another name (F2). The name of a formation is its file name, and everything that points to the old name is updated: AIs, maps, enemies.json and the open world.")
        };
        renameButton.Click += (_, _) => Rename();
        folderLabel = ContextBar.Item("", false, true);
        tip.SetToolTip(folderLabel, L.T("Where the formation is listed on the left. Save moves the file to the folder of its leader unit."));
        var fileMenu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        fileMenu.Opening += (_, e) =>
        {
            FillFileChipMenu(fileMenu.Items, true);
            e.Cancel = fileMenu.Items.Count == 0;
        };
        nameLabel.ContextMenuStrip = fileMenu;
        renameButton.ContextMenuStrip = fileMenu;
        folderLabel.ContextMenuStrip = fileMenu;

        Label leaderCaption = ContextBar.Item(L.T("Leader"), true);
        leaderCaption.Margin = new Padding(14, leaderCaption.Margin.Top, 0, 3);
        leaderLabel = ContextBar.Item("");
        tip.SetToolTip(leaderLabel, L.T("The leader unit, the only one a map places, and the AI file it runs (the Leader and settings tab changes them)."));

        unsavedLabel = ContextBar.Item(L.T("Unsaved"));
        unsavedLabel.Margin = new Padding(14, unsavedLabel.Margin.Top, 3, 3);
        Ui.SetRole(unsavedLabel, TextRole.Warn);
        tip.SetToolTip(unsavedLabel, L.T("The open formation has changes that are not saved (Ctrl+S)."));
        problemsPill = new StatusPill { Cursor = Cursors.Hand, Margin = new Padding(8, LogicalToDeviceUnits(6), 3, 3) };
        problemsPill.Click += (_, _) => bottom.ShowTab("problems");
        tip.SetToolTip(problemsPill, L.T("The problems of the open formation and of the formations folder. Click to see them; F8 goes to the next one."));

        contextBar.Start.Controls.Add(Group(nameLabel, renameButton, folderLabel));
        leaderGroup = Group(leaderCaption, leaderLabel);
        contextBar.Start.Controls.Add(leaderGroup);
        contextBar.Start.Controls.Add(Group(unsavedLabel, problemsPill));

        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        saveButton.Tip = L.T("Saves the open formation (Ctrl+S). The file goes to the folder of its leader unit.");
        saveButton.Margin = new Padding(3, 2, 0, 2);
        contextBar.End.Controls.Add(saveButton);
    }

    // A part of the bar that does not break when the bar wraps.
    private static FlowLayoutPanel Group(params Control[] controls)
    {
        FlowLayoutPanel group = Ui.Flow(controls);
        group.WrapContents = false;
        group.Margin = new Padding(0, 0, 4, 0);
        return group;
    }

    private void UpdateHeader()
    {
        bool open = current != null;
        SetText(nameLabel, current?.Id ?? L.T("No formation"));
        renameButton.Visible = open;
        SetText(folderLabel, current == null ? "" : ListedFolder(current).Replace("/", " > "));
        folderLabel.Visible = open;
        leaderGroup.Visible = open;
        if (current != null)
        {
            string unit = current.Leader?.Unit ?? "";
            string ai = current.LeaderAi;
            SetText(leaderLabel, (unit.Length > 0 ? unit : L.T("(no unit)")) + " · " + L.T("AI") + " " + (ai.Length > 0 ? ai : L.T("(none)")));
        }
        unsavedLabel.Visible = IsDirty;
        saveButton.Enabled = IsDirty;
    }

    private static void SetText(Control control, string text)
    {
        if (control.Text != text) control.Text = text;
    }

    // What can be done to the open formation: the right click of the context bar, and of the list (without New).
    private void FillFileChipMenu(ToolStripItemCollection items, bool clear)
    {
        if (clear) items.Clear();
        bool open = current != null;
        if (clear && !open) return;
        items.Add(MenuItem(L.T("Save"), Save, "Ctrl+S", open));
        items.Add(MenuItem(L.T("Copy id"), CopyId, "Ctrl+Shift+C", open));
        items.Add(MenuItem(L.T("Rename..."), Rename, "F2", open));
        items.Add(MenuItem(L.T("Duplicate"), Duplicate, null, open));
        items.Add(new ToolStripSeparator());
        items.Add(MenuItem(L.T("Reload"), ReloadFromDisk));
        items.Add(MenuItem(L.T("Open folder"), OpenFolder));
        items.Add(new ToolStripSeparator());
        items.Add(DeleteItem());
    }
}
