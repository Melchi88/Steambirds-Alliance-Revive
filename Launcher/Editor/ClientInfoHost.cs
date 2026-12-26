using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// What the "Hints and events" editor (ClientInfoEditor) needs from the place it edits: the map editor (a map file, with its undo and its
// named points) or Server > Open world (world.json). The editor only works on the JSON object called "clientInfo"; the host says where
// it lives, makes the undo point and saves.
internal interface IClientInfoHost
{
    // The "clientInfo" object, or null while there is none.
    JsonObject? Section { get; }
    // Puts the object where it belongs (the file's "clientInfo"), replacing the one that was there.
    void Attach(JsonObject section);
    // Removes the object again when it holds nothing worth keeping.
    void DropSectionIfBlank();
    // Called before a change (the undo point) and after it (mark the file changed, or save).
    void Checkpoint();
    void Touch();
    // The map's named points. The open world has none: a spot there is u and v.
    bool HasPoints { get; }
    IReadOnlyList<string> PointNames();
    // Makes a named point (at the map's entrance) for a spot and returns its name; null where there are no points.
    string? CreatePoint(string wantedName);
    // Hosts without a global undo (the map editor has Ctrl+Z) offer their own.
    bool OwnUndo { get; }
    bool CanUndo { get; }
    void Undo();
}

internal sealed class MapClientInfoHost : IClientInfoHost
{
    private readonly EditorContext context;

    public MapClientInfoHost(EditorContext context)
    {
        this.context = context;
    }

    public JsonObject? Section => Json.ObjOrNull(context.Root, "clientInfo");

    public void Attach(JsonObject section) => context.Root["clientInfo"] = section;

    public void DropSectionIfBlank()
    {
        if (Section != null && ClientInfoEditor.IsBlank(Section)) context.Root.Remove("clientInfo");
    }

    public void Checkpoint() => context.Session.Checkpoint();

    public void Touch() => context.Session.Touch();

    public bool HasPoints => true;

    public IReadOnlyList<string> PointNames() => context.PointNames().ToList();

    // The map editor shows the point on the canvas at once: the author drags it where the hint should happen.
    public string? CreatePoint(string wantedName)
    {
        JsonObject root = context.Root;
        JsonObject points = Json.Obj(root, "points");
        string name = Json.UniqueName(points.Select(p => p.Key), wantedName);
        JsonObject? spawn = Json.ObjOrNull(root, "spawn");
        points[name] = Json.NewPoint(Json.Num(spawn, "u"), Json.Num(spawn, "v"), 0);
        return name;
    }

    // The map editor has Ctrl+Z for everything.
    public bool OwnUndo => false;

    public bool CanUndo => false;

    public void Undo()
    {
    }
}
