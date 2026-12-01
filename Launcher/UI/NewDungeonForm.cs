using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "New dungeon...": the folder of a new procedural dungeon (ProceduralDungeonMaker): its name, the look it takes from a dungeon of the game (the terrain, the
// territory and the floor) and either one room of each type to start from, or a copy of another procedural dungeon.
internal sealed class NewDungeonForm : Form
{
    private readonly ThemedTextBox folderBox;
    private readonly ThemedTextBox nameBox;
    private readonly ThemedComboBox lookBox;
    private readonly ThemedComboBox copyBox;
    private readonly Label message;
    private readonly List<ProceduralDungeonMaker.Look> looks;

    // The name of the folder that was made (null when the window was closed without making one).
    public string? Created { get; private set; }

    public NewDungeonForm()
    {
        Text = L.T("New procedural dungeon");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(520, 360);

        looks = ProceduralDungeonMaker.Looks();
        folderBox = new ThemedTextBox { Left = 16, Top = 34, Width = 480, Text = "dungeon_my_dungeon" };
        nameBox = new ThemedTextBox { Left = 16, Top = 94, Width = 480, Text = "My Dungeon" };
        lookBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 16, Top = 154, Width = 480 };
        foreach (ProceduralDungeonMaker.Look look in looks) lookBox.Items.Add(look.Name + "  (" + look.Terrain + ")");
        if (lookBox.Items.Count > 0) lookBox.SelectedIndex = 0;
        copyBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 16, Top = 214, Width = 480 };
        copyBox.Items.Add(L.T("(no: one 3 x 3 room of each type)"));
        foreach (string folder in ProceduralPreview.Folders()) copyBox.Items.Add(folder);
        copyBox.SelectedIndex = 0;
        copyBox.SelectedIndexChanged += (_, _) => lookBox.Enabled = copyBox.SelectedIndex == 0;
        message = Ui.Wrapping("", 480, gray: true);
        message.Left = 16;
        message.Top = 252;
        message.Width = 480;
        message.Height = 52;

        ThemedButton ok = Ui.Primary(L.T("Create"), (_, _) => Make());
        ok.Left = 312;
        ok.Top = 314;
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => DialogResult = DialogResult.Cancel);
        cancel.Left = 410;
        cancel.Top = 314;
        Controls.AddRange(new Control[]
        {
            Caption(L.T("Folder (server\\procedural_dungeons\\<folder>)"), 12), folderBox,
            Caption(L.T("Name of the dungeon"), 72), nameBox,
            Caption(L.T("Looks like (the terrain, territory and floor of a dungeon of the game)"), 132), lookBox,
            Caption(L.T("Start from a copy of another procedural dungeon (its rooms and settings)"), 192), copyBox,
            message, ok, cancel
        });
        Theme.AttachWindow(this);
    }

    private static Label Caption(string text, int top) => new Label { Text = text, Left = 16, Top = top, AutoSize = true };

    private void Make()
    {
        string folder = folderBox.Text.Trim();
        string name = nameBox.Text.Trim().Length > 0 ? nameBox.Text.Trim() : folder;
        ProceduralDungeonMaker.Look? look = lookBox.SelectedIndex >= 0 && lookBox.SelectedIndex < looks.Count ? looks[lookBox.SelectedIndex] : null;
        string? copy = copyBox.SelectedIndex > 0 ? copyBox.SelectedItem as string : null;
        string? problem = ProceduralDungeonMaker.Create(folder, name, look, copy);
        if (problem != null)
        {
            Ui.SetStatus(message, problem, TextRole.Bad);
            return;
        }
        Created = folder;
        DialogResult = DialogResult.OK;
    }
}
