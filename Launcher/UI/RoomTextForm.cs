using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The room file as text, for what the room editor does not draw: the waves and the other fields of the encounters, the gates and the side gates, the
// decoration, the points, areas and routes, the script, the notes. Check asks the parser the server uses (RoomFile.Parse, with the limits of the dungeon);
// Apply gives the text back to the editor, which opens it as the room (a text that is not a room file cannot be applied).
internal sealed class RoomTextForm : Form
{
    private readonly ThemedTextBox box;
    private readonly Label status;
    private readonly string id;
    private readonly RoomType type;
    private readonly RoomLimits limits;

    // The room made from the text, set when the window closes with Apply.
    public RoomModel? Result { get; private set; }

    public RoomTextForm(string id, RoomType type, string text, RoomLimits limits)
    {
        this.id = id;
        this.type = type;
        this.limits = limits;
        Text = L.F("Room as text: {0}", id);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(800, 560);
        ClientSize = new Size(980, 720);
        ShowInTaskbar = false;

        box = new ThemedTextBox
        {
            Multiline = true,
            AcceptsTab = true,
            AcceptsReturn = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 10f),
            Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n")
        };
        box.Select(0, 0);

        status = Ui.Wrapping(L.T("The whole file of the room. The shape, the doors and the enemies are also edited with the mouse; everything else (waves, gates, script...) only here. Names inside the room are its own (no prefix): the generator gives each room a prefix. Check asks the server's own parser."), 760, gray: true);
        ThemedButton check = Ui.Button(L.T("Check"), (_, _) => Check());
        ThemedButton apply = Ui.Primary(L.T("Apply"), (_, _) => Apply());
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => DialogResult = DialogResult.Cancel);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 70, ColumnCount = 4, Padding = new Padding(6) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 3; i++) bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(status, 0, 0);
        bottom.Controls.Add(check, 1, 0);
        bottom.Controls.Add(apply, 2, 0);
        bottom.Controls.Add(cancel, 3, 0);

        Controls.Add(Ui.Framed(box));
        Controls.Add(bottom);
        CancelButton = cancel;
        Theme.AttachWindow(this);
    }

    // Reads the text as a room; null (with the reason in the status) when it is not one.
    private RoomModel? Read()
    {
        try
        {
            return RoomModel.FromText(box.Text, id, type);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is FormatException || e is InvalidOperationException)
        {
            Ui.SetStatus(status, L.T("This is not a room file:") + " " + e.Message, TextRole.Bad);
            return null;
        }
    }

    private void Check()
    {
        RoomModel? model = Read();
        if (model == null) return;
        RoomParse result = model.Validate(limits);
        if (result.Errors.Count > 0)
            Ui.SetStatus(status, L.T("The server would leave this room out:") + " " + string.Join("; ", result.Errors.Take(4)), TextRole.Bad);
        else if (result.Warnings.Count > 0)
            Ui.SetStatus(status, L.T("The room is fine. Warning:") + " " + string.Join("; ", result.Warnings.Take(3)), TextRole.Warn);
        else
            Ui.SetStatus(status, L.T("The room is fine."), TextRole.Good);
    }

    private void Apply()
    {
        RoomModel? model = Read();
        if (model == null) return;
        Result = model;
        DialogResult = DialogResult.OK;
    }
}
