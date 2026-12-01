using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// One unit type of a procedural dungeon as text, inside its tab (not in a window): the fields the table above it does not show. The two sides of the
// dungeon edit different fields of the same type (Shared\Procedural\DungeonFiles.cs):
//   host side     (Server > Procedural)   what the unit does: onDeath, sequence, durationSeconds, visualEffect, periodicSummon (the same in every room)
//   creator side  (Room editor > Dungeon) everything else of the type (health, guns, summons, barks...), which a room may change with `typeOverrides`
// Apply puts the text back into the settings tree (the form it belongs to saves the file); a field of the other side is refused with the reason.
internal sealed class UnitJsonPanel : UserControl
{
    private static readonly JsonSerializerOptions TextOptions = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly bool hostSide;
    private readonly Label title;
    private readonly ThemedTextBox box;
    private readonly Label status;
    private readonly ThemedButton apply;
    private readonly ThemedButton revert;
    private JsonObject? type;
    private string id = "";
    private Action? applied;

    public UnitJsonPanel(bool hostSide)
    {
        this.hostSide = hostSide;
        title = Ui.Note("");
        title.Dock = DockStyle.Top;
        box = new ThemedTextBox
        {
            Multiline = true,
            AcceptsTab = true,
            AcceptsReturn = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 10f)
        };
        status = Ui.Wrapping("", 600, gray: true);
        apply = Ui.Primary(L.T("Apply"), (_, _) => Apply());
        revert = Ui.Button(L.T("Revert"), (_, _) => ShowText());
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 56, ColumnCount = 3, Padding = new Padding(0, 6, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(status, 0, 0);
        bottom.Controls.Add(apply, 1, 0);
        bottom.Controls.Add(revert, 2, 0);
        Controls.Add(Ui.Framed(box));
        Controls.Add(bottom);
        Controls.Add(title);
        Show(null, "", null);
    }

    // The type to edit (null: none selected). `onApplied` runs after the text was put into the tree.
    public void Show(JsonObject? type, string id, Action? onApplied)
    {
        this.type = type;
        this.id = id;
        applied = onApplied;
        ShowText();
    }

    // The host's table shows the AI and the formation, so they are not in the text; the creator's text has every field that is not the host's.
    private bool Mine(string key) => hostSide ? DungeonFiles.IsHostTypeKey(key) && key is not ("ai" or "formation") : !DungeonFiles.IsHostTypeKey(key);

    private void ShowText()
    {
        bool has = type != null;
        box.Enabled = apply.Enabled = revert.Enabled = has;
        if (type == null)
        {
            title.Text = hostSide ? L.T("Select a unit type above to edit what it does when it dies and what it summons.") : L.T("Select a unit type above to edit all its fields.");
            box.Text = "";
            Ui.SetStatus(status, "", TextRole.Muted);
            return;
        }
        var mine = new JsonObject();
        foreach ((string key, JsonNode? value) in type)
        {
            if (Mine(key)) mine[key] = value?.DeepClone();
        }
        title.Text = hostSide
            ? L.F("{0}: what it leaves when it dies and what it summons (the same in every room)", id)
            : L.F("{0}: every field except the AI side (health, guns, summons, barks...); a room may change them", id);
        box.Text = mine.ToJsonString(TextOptions).Replace("\r\n", "\n").Replace("\n", "\r\n");
        box.Select(0, 0);
        Ui.SetStatus(status, hostSide
            ? L.T("Fields: onDeath, sequence, durationSeconds, visualEffect, periodicSummon. The AI and the formation are in the table above. Apply puts the text in the settings; Save writes the file.")
            : L.T("The same fields the server reads in the \"types\" of a map: template, name, health, guns, summons, barks... The AI, the formation and what the unit leaves when it dies are the host's (Server > Procedural). Apply puts the text in the settings; Save writes the file."), TextRole.Muted);
    }

    private void Apply()
    {
        if (type == null) return;
        JsonObject parsed;
        try
        {
            if (JsonNode.Parse(box.Text, null, JsoncFile.ParseOptions) is not JsonObject obj)
            {
                Ui.SetStatus(status, L.T("The text must be one JSON object, between { and }."), TextRole.Bad);
                return;
            }
            parsed = obj;
        }
        catch (JsonException e)
        {
            Ui.SetStatus(status, L.T("This is not valid JSON:") + " " + e.Message, TextRole.Bad);
            return;
        }
        string? wrong = parsed.Select(p => p.Key).FirstOrDefault(k => !Mine(k));
        if (wrong != null)
        {
            Ui.SetStatus(status, !hostSide
                ? L.F("\"{0}\" is the host's field (Server > Procedural), the same in every room. It is not edited here.", wrong)
                : wrong is "ai" or "formation"
                    ? L.F("\"{0}\" is in the table above.", wrong)
                    : L.F("\"{0}\" is the creator's field (Room editor > Dungeon). Only onDeath, sequence, durationSeconds, visualEffect and periodicSummon are edited here.", wrong), TextRole.Bad);
            return;
        }

        // The other side's fields stay where they are; this side's become what the text says.
        var keep = type.Where(p => !Mine(p.Key)).Select(p => (p.Key, Value: p.Value?.DeepClone())).ToList();
        type.Clear();
        if (hostSide)
        {
            foreach ((string key, JsonNode? value) in keep) type[key] = value;
            foreach ((string key, JsonNode? value) in parsed) type[key] = value?.DeepClone();
        }
        else
        {
            foreach ((string key, JsonNode? value) in parsed) type[key] = value?.DeepClone();
            foreach ((string key, JsonNode? value) in keep) type[key] = value;
        }
        Ui.SetStatus(status, L.T("Applied. Save to write the file."), TextRole.Good);
        applied?.Invoke();
    }
}
