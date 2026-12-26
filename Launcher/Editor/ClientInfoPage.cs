using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// "Hints" page: what the game's client is told about the map (hints on the ground, speech bubbles, dialogue, fireworks, teleport locks).
// All of it is the "clientInfo" section of the map file (docs/map-format.md); the editor is ClientInfoEditor, shared with Server > Open world.
internal sealed class ClientInfoPage : EditorPage
{
    private readonly ClientInfoEditor editor;

    public ClientInfoPage(EditorContext context) : base(context)
    {
        editor = new ClientInfoEditor(new MapClientInfoHost(context)) { Dock = DockStyle.Fill };
        Controls.Add(editor);
    }

    public override void Reload() => editor.Reload();
}
