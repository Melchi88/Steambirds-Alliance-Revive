using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// "New room..." of the Room editor, inside the Rooms tab (no window): the type of the room, its name, its size in whole tiles (a block of width x height tiles, at most 6 x 6)
// and which sides have a door (in the middle of the side; the rest is moved in the editor). Create makes the room model, the same one the room file is
// saved from; the Rooms tab opens it for the details.
internal sealed class NewRoomPanel : UserControl
{
    private readonly ThemedComboBox typeBox;
    private readonly ThemedTextBox nameBox;
    private readonly NumberBox widthBox;
    private readonly NumberBox heightBox;
    private readonly ThemedCheckBox[] doorBoxes;
    private readonly Label message;
    private RoomLimits limits = new RoomLimits();

    private static readonly (Side Side, string Label)[] DoorSides =
    {
        (Side.MinusU, "Left"), (Side.PlusU, "Right"), (Side.PlusV, "Top"), (Side.MinusV, "Bottom")
    };

    // The type, the name, the width and the height, the sides with a door: the room is made by the caller (it knows the file names).
    public event Action<RoomType, string, int, int, List<Side>>? RoomRequested;
    public event Action? Cancelled;

    public NewRoomPanel()
    {
        typeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        foreach (RoomType type in Enum.GetValues(typeof(RoomType))) typeBox.Items.Add(ProceduralRules.FolderName(type));
        typeBox.SelectedIndex = (int)RoomType.Common;
        nameBox = new ThemedTextBox { Width = 220 };
        widthBox = new NumberBox { Minimum = 2, Maximum = 6, Value = 3, Width = 70, TextAlign = HorizontalAlignment.Right };
        heightBox = new NumberBox { Minimum = 2, Maximum = 6, Value = 3, Width = 70, TextAlign = HorizontalAlignment.Right };
        doorBoxes = DoorSides.Select(d => new ThemedCheckBox { Text = L.T(d.Label), OffText = L.T(d.Label), Checked = true, AutoSize = true }).ToArray();
        message = Ui.Note("");

        ThemedButton create = Ui.Primary(L.T("Create"), (_, _) => Make());
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => Cancelled?.Invoke());
        var doors = Ui.WrapFlow(doorBoxes);
        doors.Margin = Padding.Empty;
        var flow = Ui.WrapFlow(
            Field(L.T("Type of room:"), typeBox), Field(L.T("Name:"), nameBox),
            Field(L.T("Width (tiles):"), widthBox), Field(L.T("Height (tiles):"), heightBox),
            Field(L.T("Doors on the sides:"), doors));
        var buttons = Ui.WrapFlow(create, cancel, message);
        var content = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        content.Controls.Add(flow);
        content.Controls.Add(buttons);
        var card = new Card { Title = L.T("New room"), Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
        content.Dock = DockStyle.Top;
        card.Controls.Add(content);
        card.SizeChanged += (_, _) => content.MaximumSize = new Size(Math.Max(120, card.ClientSize.Width - card.Padding.Horizontal), 0);
        Controls.Add(card);
        Dock = DockStyle.Top;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
    }

    private static Control Field(string name, Control field)
    {
        var block = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 18, 6) };
        Label label = Ui.Note(name);
        label.Margin = new Padding(3, 0, 3, 2);
        block.Controls.Add(label);
        block.Controls.Add(field);
        return block;
    }

    // Starts a new room: the type already chosen (a "+" card of the sheet) and the size limits of the dungeon.
    public void Begin(RoomType? preset, RoomLimits roomLimits)
    {
        limits = roomLimits;
        int max = Math.Clamp(limits.MaxRoomTiles, 2, 6);
        int min = Math.Clamp(limits.MinRoomTiles, 2, max);
        widthBox.Minimum = heightBox.Minimum = min;
        widthBox.Maximum = heightBox.Maximum = max;
        widthBox.Value = Math.Clamp(3, min, max);
        heightBox.Value = Math.Clamp(3, min, max);
        if (preset != null) typeBox.SelectedIndex = (int)preset.Value;
        nameBox.Text = "";
        foreach (ThemedCheckBox box in doorBoxes) box.Checked = true;
        Ui.SetStatus(message, L.F("A room is between {0} x {0} and {1} x {1} tiles.", min, max), TextRole.Muted);
        nameBox.Focus();
    }

    private void Make()
    {
        if (!ProceduralRules.TryParseType(typeBox.SelectedItem as string, out RoomType type)) return;
        var sides = new List<Side>();
        for (int i = 0; i < doorBoxes.Length; i++)
        {
            if (doorBoxes[i].Checked) sides.Add(DoorSides[i].Side);
        }
        if (sides.Count == 0)
        {
            Ui.SetStatus(message, L.T("A room needs at least one door."), TextRole.Bad);
            return;
        }
        RoomRequested?.Invoke(type, nameBox.Text.Trim(), (int)widthBox.Value, (int)heightBox.Value, sides);
    }

    // The room of a rectangle of whole tiles with a door in the middle of each chosen side.
    public static RoomModel Build(RoomType type, string id, string name, int width, int height, List<Side> doorSides)
    {
        RoomModel model = RoomModel.NewRoom(type, id, name);
        model.Tiles.Clear();
        for (int a = 0; a < width; a++)
        {
            for (int b = 0; b < height; b++) model.Tiles.Add((a, b));
        }
        model.Doors.Clear();
        int n = 0;
        foreach (Side side in doorSides)
        {
            // along a +u / -u side the tile is b; along a +v / -v side it is a
            int along = side is Side.PlusU or Side.MinusU ? (height - 1) / 2 : (width - 1) / 2;
            model.Doors.Add(new RoomDoorMark { Id = "d" + (++n), Side = side, Tile = along, Thickness = 1 });
        }
        return model;
    }
}
