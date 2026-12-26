using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.UI;

// "Hints and events" tab of Server > Open world: what the game's client is told about the open world (a tip on the ground, a speech
// bubble, a conversation, fireworks, the teleport locks), on top of the hints the game has for it. It is the "clientInfo" of world.json
// (docs/map-format.md); the editor is the one of the map editor's Hints tab. Every change is written to the file at once, the way the
// other pages of the Server tab save, and the server reads it again by itself (a pilot who joins afterwards gets it).
internal sealed class WorldClientInfoPage : UserControl
{
    private readonly WorldClientInfoHost host = new WorldClientInfoHost();
    private readonly ClientInfoEditor editor;
    private readonly Label notice;

    public WorldClientInfoPage(LauncherContext context)
    {
        Dock = DockStyle.Fill;
        editor = new ClientInfoEditor(host) { Dock = DockStyle.Fill };
        Controls.Add(editor);
        // Nothing can be saved without the file: say so instead of taking edits that go nowhere.
        notice = Ui.Wrapping("", 460, true);
        notice.Dock = DockStyle.Top;
        notice.Padding = new Padding(6, 4, 6, 4);
        Controls.Add(notice);
        ShowNotice();
        // The file may have been changed by hand or by the server while another tab was shown.
        VisibleChanged += (_, _) =>
        {
            if (!Visible || !IsHandleCreated) return;
            host.ReadFile();
            editor.Reload();
            ShowNotice();
        };
    }

    private void ShowNotice()
    {
        bool missing = !host.FileExists;
        string? error = host.ReadError;
        notice.Visible = missing || error != null;
        editor.Enabled = !notice.Visible;
        notice.Text = missing ? L.T("world.json was not found: start the server once so that it is created, then come back here.")
            : error != null ? L.F("world.json could not be read: {0}", error) : "";
        Ui.SetRole(notice, TextRole.Bad);
    }
}

// world.json as the editor's host: the section is read from the file and every change is patched into it again, so the comments and the
// layout of the rest of the file stay as the host wrote them.
internal sealed class WorldClientInfoHost : IClientInfoHost
{
    private static readonly JsonDocumentOptions Options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly List<string> undo = new List<string>();
    private string text = "";
    private bool hasBom;
    private JsonObject? section;
    private string? readError;

    public WorldClientInfoHost()
    {
        ReadFile();
    }

    private static string Path => LauncherPaths.ServerFile("world.json");

    public string? ReadError => readError;

    public bool FileExists => File.Exists(Path);

    public void ReadFile()
    {
        undo.Clear();
        section = null;
        readError = null;
        try
        {
            if (!File.Exists(Path)) return;
            byte[] bytes = File.ReadAllBytes(Path);
            hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            text = new UTF8Encoding(false).GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
            if (JsonNode.Parse(text, null, Options) is JsonObject root) section = root["clientInfo"] as JsonObject;
            if (section != null) section = (JsonObject)section.DeepClone();
        }
        catch (Exception e)
        {
            readError = e.Message;
        }
    }

    public JsonObject? Section => section;

    public void Attach(JsonObject value) => section = value;

    // The key stays in the file (the server writes it back as the default anyway): an empty section reads as no hints.
    public void DropSectionIfBlank()
    {
    }

    public void Checkpoint()
    {
        undo.Add(section?.ToJsonString() ?? "");
        if (undo.Count > 40) undo.RemoveAt(0);
    }

    // Writes the section into world.json, keeping everything else of the file as it is.
    public void Touch()
    {
        if (readError != null || text.Length == 0) return;
        try
        {
            JsonObject toWrite = section ?? new JsonObject();
            string literal = toWrite.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n").Replace("\n", "\n  ");
            string updated = JsoncPatch.Set(text, "clientInfo", literal, "generatedName", "name");
            if (updated == text) return;
            TextFiles.WriteAtomic(Path, updated, hasBom);
            text = updated;
        }
        catch (Exception e)
        {
            readError = e.Message;
        }
    }

    public bool HasPoints => false;

    public IReadOnlyList<string> PointNames() => Array.Empty<string>();

    public string? CreatePoint(string wantedName) => null;

    public bool OwnUndo => true;

    public bool CanUndo => undo.Count > 0;

    public void Undo()
    {
        if (undo.Count == 0) return;
        string last = undo[undo.Count - 1];
        undo.RemoveAt(undo.Count - 1);
        section = last.Length == 0 ? null : JsonNode.Parse(last) as JsonObject;
        Touch();
    }
}
