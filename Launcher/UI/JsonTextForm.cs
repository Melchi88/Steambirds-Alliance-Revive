using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// A JSON object as text in a window of its own: every field of it, not only the ones a form shows. Apply hands back the edited object (the text must be
// a JSON object; comments and trailing commas are fine). Used for the unit types of a procedural dungeon ("Edit all fields...").
internal sealed class JsonTextForm : Form
{
    private readonly ThemedTextBox box;
    private readonly Label status;

    public JsonObject? Result { get; private set; }

    public JsonTextForm(string title, JsonObject value, string help)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(640, 460);
        ClientSize = new Size(820, 620);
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
            Text = value.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n").Replace("\n", "\r\n")
        };
        box.Select(0, 0);
        status = Ui.Wrapping(help, 640, gray: true);
        ThemedButton apply = Ui.Primary(L.T("Apply"), (_, _) => Apply());
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => DialogResult = DialogResult.Cancel);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 72, ColumnCount = 3, Padding = new Padding(6) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(status, 0, 0);
        bottom.Controls.Add(apply, 1, 0);
        bottom.Controls.Add(cancel, 2, 0);
        Controls.Add(Ui.Framed(box));
        Controls.Add(bottom);
        CancelButton = cancel;
        Theme.AttachWindow(this);
    }

    private void Apply()
    {
        try
        {
            if (JsonNode.Parse(box.Text, null, JsoncFile.ParseOptions) is not JsonObject parsed)
            {
                Ui.SetStatus(status, L.T("The text must be one JSON object, between { and }."), TextRole.Bad);
                return;
            }
            Result = parsed;
            DialogResult = DialogResult.OK;
        }
        catch (JsonException e)
        {
            Ui.SetStatus(status, L.T("This is not valid JSON:") + " " + e.Message, TextRole.Bad);
        }
    }
}
