using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "New dungeon" page of the Room editor tab (ProceduralDungeonMaker): the folder of a new procedural dungeon: its name, the look it takes from a dungeon of the
// game (the terrain, the territory and the floor) and either one room of each type to start from, or a copy of another procedural dungeon. The two
// settings files are made too (the creator's with the look, the host's with the defaults).
internal sealed class NewDungeonPanel : UserControl
{
    private readonly ThemedTextBox folderBox;
    private readonly ThemedTextBox nameBox;
    private readonly ThemedComboBox lookBox;
    private readonly ThemedComboBox copyBox;
    private readonly Label message;
    private readonly List<ProceduralDungeonMaker.Look> looks;

    // The folder of the dungeon that was made.
    public event Action<string>? DungeonCreated;

    public NewDungeonPanel()
    {
        looks = ProceduralDungeonMaker.Looks();
        folderBox = new ThemedTextBox { Width = 480, Text = "dungeon_my_dungeon" };
        nameBox = new ThemedTextBox { Width = 480, Text = "My Dungeon" };
        lookBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 480 };
        foreach (ProceduralDungeonMaker.Look look in looks) lookBox.Items.Add(look.Name + "  (" + look.Terrain + ")");
        if (lookBox.Items.Count > 0) lookBox.SelectedIndex = 0;
        copyBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 480 };
        copyBox.SelectedIndexChanged += (_, _) => lookBox.Enabled = copyBox.SelectedIndex == 0;
        message = Ui.Wrapping("", 480, gray: true);
        RefreshCopies();

        ThemedButton ok = Ui.Primary(L.T("Create"), (_, _) => Make());
        var column = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 8, 8, 8) };
        column.Controls.AddRange(new Control[]
        {
            Caption(L.T("Folder (server\\procedural_dungeons\\<folder>)")), folderBox,
            Caption(L.T("Name of the dungeon")), nameBox,
            Caption(L.T("Looks like (the terrain, territory and floor of a dungeon of the game)")), lookBox,
            Caption(L.T("Start from a copy of another procedural dungeon (its rooms and settings)")), copyBox,
            message, ok
        });
        Controls.Add(column);
    }

    private static Label Caption(string text)
    {
        Label label = Ui.Note(text);
        label.Margin = new Padding(3, 10, 3, 2);
        return label;
    }

    // The dungeons that can be copied (the folders of the server).
    public void RefreshCopies()
    {
        copyBox.Items.Clear();
        copyBox.Items.Add(L.T("(no: one 3 x 3 room of each type)"));
        foreach (string folder in ProceduralPreview.Folders()) copyBox.Items.Add(folder);
        copyBox.SelectedIndex = 0;
    }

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
        Ui.SetStatus(message, L.F("The folder procedural_dungeons\\{0} is ready, with its two settings files and one room of each type.", folder), TextRole.Good);
        RefreshCopies();
        DungeonCreated?.Invoke(folder);
    }
}
