using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// What the cursor is over, for the status bar of the editor and for the Alt tooltip: the position and the name of what is
// under the cursor (a decoration, a unit, a point, an area... or else the floor piece, the floor, a wall or nothing).
// Both show the same lines: the status bar puts them side by side, the tooltip one under the other.
internal sealed partial class MapCanvas
{
    private Point hoverPoint;
    private List<string> hoverLines = new List<string>();
    private string hoverText = "";

    // The three parts of the cursor position, in the language of the launcher (the same numbers the file uses).
    public static string[] PositionLines(double u, double v)
    {
        return new[]
        {
            L.F("u {0:0.0}, v {1:0.0}", u, v),
            L.F("tile ({0}, {1})", MapCoords.TileOf(u), MapCoords.TileOf(v)),
            L.F("sub-cell ({0}, {1})", MapCoords.SubOf(u), MapCoords.SubOf(v))
        };
    }

    // The cursor is at this point of the canvas: works out its position and what is under it. The objects are searched only
    // when nothing is being dragged (the search is the costly part, and a drag already says what it moves).
    private void UpdateHover(Point at)
    {
        hoverPoint = at;
        hoverU = MapU(at.X);
        hoverV = MapV(at.Y);
        hoverValid = true;
        SetHoverLines(drag switch
        {
            DragMode.None => DescribeUnderCursor(HitTest(at, null)),
            DragMode.Move or DragMode.Resize => selected != null ? Describe(selected) : new List<string>(),
            _ => new List<string>()
        });
    }

    // The cursor left the canvas: there is nothing under it.
    private void ClearHover()
    {
        hoverValid = false;
        SetHoverLines(new List<string>());
    }

    private void SetHoverLines(List<string> lines)
    {
        hoverLines = lines;
        hoverText = string.Join(", ", lines);
    }

    // The map changed under a cursor that did not move (an object deleted, moved, renamed or undone): the text follows it.
    private void RefreshHover()
    {
        if (!hoverValid || drag != DragMode.None) return;
        UpdateHover(hoverPoint);
        PublishStatus();
    }

    private List<string> DescribeUnderCursor(MapObject? item) => item != null ? Describe(item) : new List<string> { DescribeFloor() };

    // "Kind: name", then one line for each detail (the room and the wave of a unit, the rotation).
    private List<string> Describe(MapObject item)
    {
        string name = item.Name;
        string kind;
        var details = new List<string>();
        switch (item.Kind)
        {
            case ObjectKind.Decor:
                kind = L.T(ReferenceEquals(item.Container, Json.ArrOrNull(Doc.Root, "buildings")) ? "Building" : "Decoration");
                break;
            case ObjectKind.Unit:
                kind = L.T("Unit");
                string shown = EditorAssets.UnitDisplayName(name);
                if (shown.Length > 0 && !shown.Equals(name, StringComparison.OrdinalIgnoreCase)) name += " (" + shown + ")";
                if (item.Owner.Length > 0) details.Add(L.T("Room") + " " + item.Owner);
                if (item.InWave) details.Add(L.T("Wave"));
                break;
            case ObjectKind.Area:
                kind = L.T("Area");
                break;
            case ObjectKind.Collision:
                kind = L.T("Invisible wall");
                break;
            case ObjectKind.Line:
                kind = L.T("Line");
                name += " (v " + Json.Num(item.Data, item.Name).ToString("0.#") + ")";
                break;
            case ObjectKind.Gate:
                kind = L.T("Gate");
                break;
            case ObjectKind.Route:
                kind = L.T("Route point");
                break;
            case ObjectKind.GroupPoint:
                kind = L.T("Group point");
                break;
            case ObjectKind.Point:
                kind = L.T("Point");
                break;
            case ObjectKind.Checkpoint:
                kind = L.T("Checkpoint");
                break;
            case ObjectKind.Sign:
                kind = L.T("Sign");
                break;
            default:
                // The entrance has no name of its own ("spawn" is the key of the file).
                kind = L.T("Entrance");
                name = "";
                break;
        }

        // The rotation is the number of the file, like u and v.
        if (item.HasRotation) details.Add("rot " + item.Rotation.ToString("0.#"));

        var lines = new List<string> { name.Length > 0 ? kind + ": " + name : kind };
        lines.AddRange(details);
        return lines;
    }

    // Nothing but the ground is under the cursor: the floor piece placed one by one, else the wall, the floor or no floor.
    private string DescribeFloor()
    {
        int p = MapCoords.SlotOf(hoverU);
        int q = MapCoords.SlotOf(hoverV);
        foreach (JsonObject piece in Json.Objects(Json.ArrOrNull(Json.ObjOrNull(Doc.Root, "floor"), "pieces")))
        {
            if (Json.Int(piece, "p") != p || Json.Int(piece, "q") != q) continue;
            string name = Json.Str(piece, "name");
            if (name.Length == 0) name = EditorAssets.Current.GroundName(Json.Int(piece, "id"));
            return name.Length > 0 ? L.T("Floor piece") + ": " + name : L.T("Floor piece");
        }

        if (!Doc.Floor.HasTile(MapCoords.TileOf(hoverU), MapCoords.TileOf(hoverV))) return L.T("No floor");
        return Doc.Floor.IsWall(MapCoords.SubOf(hoverU), MapCoords.SubOf(hoverV)) ? L.T("Wall") : L.T("Floor");
    }
}
