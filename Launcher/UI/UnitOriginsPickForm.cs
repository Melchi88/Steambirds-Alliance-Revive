using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// What the Units page does with the places that are ticked: add the selected units to them, take them out of them, or (one unit) set exactly them.
internal enum UnitOriginsMode
{
    Add,
    Remove,
    Set
}

// The places a unit can come from, as two lists of check boxes (the dungeons and the biomes of the open world) and "Generic".
internal sealed class UnitOriginsPickForm : Form
{
    private readonly List<(UnitPlace Place, ThemedCheckBox Box)> dungeonBoxes = new List<(UnitPlace, ThemedCheckBox)>();
    private readonly List<(UnitPlace Place, ThemedCheckBox Box)> biomeBoxes = new List<(UnitPlace, ThemedCheckBox)>();
    private readonly ThemedCheckBox genericBox;

    public HashSet<string> Dungeons { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Biomes { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public bool Generic => genericBox.Checked;

    public UnitOriginsPickForm(UnitOriginsMode mode, string unitsText, List<UnitPlace> dungeons, List<UnitPlace> biomes,
        ISet<string>? currentDungeons = null, ISet<string>? currentBiomes = null, bool currentGeneric = false)
    {
        Text = mode switch
        {
            UnitOriginsMode.Add => L.F("Add {0} to...", unitsText),
            UnitOriginsMode.Remove => L.F("Take {0} out of...", unitsText),
            _ => L.F("Where {0} comes from", unitsText)
        };
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(780, 560);
        Padding = new Padding(10);

        string hint = mode switch
        {
            UnitOriginsMode.Add => L.T("Tick the places the units are added to. The ones they already have stay."),
            UnitOriginsMode.Remove => L.T("Tick the places the units are taken out of. Nothing else changes."),
            _ => L.T("The unit belongs to exactly the places that are ticked.")
        };

        Label note = Ui.Wrapping(hint, 660, gray: true);
        note.Dock = DockStyle.Top;

        FlowLayoutPanel dungeonList = ListOf(dungeons, dungeonBoxes, currentDungeons);
        FlowLayoutPanel biomeList = ListOf(biomes, biomeBoxes, currentBiomes);
        if (biomes.Count == 0)
            biomeList.Controls.Add(Ui.Wrapping(L.T("The biomes appear once the server has built the open world (start it once)."), 300, gray: true));

        var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        columns.Controls.Add(Section(L.T("Dungeons"), dungeonList), 0, 0);
        columns.Controls.Add(Section(L.T("World (biomes)"), biomeList), 1, 0);

        genericBox = new ThemedCheckBox
        {
            Text = L.T("Generic (tests and commands)"),
            Checked = currentGeneric
        };

        ThemedButton ok = Ui.Primary(L.T("OK"), (_, _) => Accept());
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => DialogResult = DialogResult.Cancel);
        var buttons = Ui.Flow(ok, cancel);
        buttons.Dock = DockStyle.Bottom;
        buttons.FlowDirection = FlowDirection.RightToLeft;
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 70 };
        genericBox.Dock = DockStyle.Top;
        bottom.Controls.Add(buttons);
        bottom.Controls.Add(genericBox);

        Controls.Add(columns);
        Controls.Add(bottom);
        Controls.Add(note);
        AcceptButton = ok;
        CancelButton = cancel;
        Theme.AttachWindow(this);
    }

    // A titled plate whose list takes all the height (Ui.Group sizes its content to itself).
    private static Card Section(string title, Control list)
    {
        var card = new Card { Title = title, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0) };
        list.Dock = DockStyle.Fill;
        card.Controls.Add(list);
        return card;
    }

    private static FlowLayoutPanel ListOf(List<UnitPlace> places, List<(UnitPlace, ThemedCheckBox)> boxes, ISet<string>? current)
    {
        var list = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true
        };
        list.HorizontalScroll.Enabled = false;
        list.HorizontalScroll.Visible = false;
        foreach (UnitPlace place in places)
        {
            var box = new ThemedCheckBox { Text = place.Label, Checked = current != null && current.Contains(place.Id) };
            boxes.Add((place, box));
            list.Controls.Add(box);
        }
        return list;
    }

    private void Accept()
    {
        foreach ((UnitPlace place, ThemedCheckBox box) in dungeonBoxes)
        {
            if (box.Checked) Dungeons.Add(place.Id);
        }
        foreach ((UnitPlace place, ThemedCheckBox box) in biomeBoxes)
        {
            if (box.Checked) Biomes.Add(place.Id);
        }
        DialogResult = DialogResult.OK;
    }
}
