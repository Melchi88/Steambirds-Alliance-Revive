using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The buttons of a list, the same in every editor: Add (with its text), Duplicate, Up and Down as icons, extra buttons after
// them, and Delete in red at the right end. Each icon button names its action and its key in a tooltip.
internal sealed class ListToolbar : TableLayoutPanel
{
    private readonly FlowLayoutPanel left;

    public ListToolbar(string addText = "Add")
    {
        ColumnCount = 2;
        RowCount = 1;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(0, 0, 0, 2);
        Padding = new Padding(0);
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));

        AddButton = Make(L.T(addText), "", L.T("Add (Insert)"));
        DuplicateButton = Make("", "", L.T("Duplicate (Ctrl+D)"));
        UpButton = Make("", "", L.T("Move up (Alt+Up)"));
        DownButton = Make("", "", L.T("Move down (Alt+Down)"));
        DeleteButton = Make("", "", L.T("Delete (Delete)"));
        DeleteButton.Kind = ButtonKind.Danger;

        left = Ui.Flow(AddButton, DuplicateButton, UpButton, DownButton);
        left.Anchor = AnchorStyles.Left;
        Controls.Add(left, 0, 0);
        DeleteButton.Anchor = AnchorStyles.Right;
        Controls.Add(DeleteButton, 1, 0);
    }

    public ThemedButton AddButton { get; }
    public ThemedButton DuplicateButton { get; }
    public ThemedButton UpButton { get; }
    public ThemedButton DownButton { get; }
    public ThemedButton DeleteButton { get; }

    // A button of this list only (Repeat..., Create AI for members), put after the arrows.
    public T AddExtra<T>(T control) where T : Control
    {
        left.Controls.Add(control);
        return control;
    }

    // Hides the arrows (lists whose order means nothing) or the duplicate button.
    public bool ShowMove
    {
        get => UpButton.Visible;
        set
        {
            UpButton.Visible = value;
            DownButton.Visible = value;
        }
    }

    public bool ShowDuplicate
    {
        get => DuplicateButton.Visible;
        set => DuplicateButton.Visible = value;
    }

    private static ThemedButton Make(string text, string glyph, string tip)
    {
        var button = new ThemedButton { Text = text, Glyph = glyph, Tip = tip, Compact = true, Kind = ButtonKind.Normal, Margin = new Padding(0, 0, 4, 0) };
        if (text.Length == 0) button.AccessibleName = tip;
        return button;
    }
}
