using System;

namespace SteambirdsProcedural;

// Where a room's own coordinates end up in the map: turned by `Turns` counterclockwise quarter turns about the room's origin
// (the same turn as RoomFile.Rotated and FloorDrawing.Rotated90, so the entities stay on the floor they were drawn on) and then
// moved by whole tiles. One place for the arithmetic, used by the assembler for every section of a room.
//
//   point (u, v)            -> (-v, u)              rot of an entity: -90 degrees per turn (rot is the angle in the world, 0 = +y,
//                                                   clockwise; +u is 45, +v is 315, so the turn from +u to +v is -90)
//   sub-cell (si, sj)       -> (-sj - 1, si)        tile (a, b) -> (-b - 1, a)        floor-piece slot (p, q) -> (-q - 1, p), rot + 90 per turn
//   rectangle               -> min and max swap and change sign
//   row gate  {sj, siFrom..siTo}  <-> column gate {si, sjFrom..sjTo}: an odd number of turns makes one the other
public sealed class RoomFrame
{
    public int Turns { get; }
    public int TileA { get; }
    public int TileB { get; }

    public RoomFrame(int turns, int tileA, int tileB)
    {
        Turns = turns & 3;
        TileA = tileA;
        TileB = tileB;
    }

    public (double U, double V) Point(double u, double v)
    {
        for (int i = 0; i < Turns; i++)
        {
            double t = u;
            u = -v;
            v = t;
        }
        return (u + 12.0 * TileA, v + 12.0 * TileB);
    }

    public double Rot(double rot)
    {
        rot = (rot - 90.0 * Turns) % 360.0;
        return rot < 0 ? rot + 360.0 : rot;
    }

    public (double MinU, double MaxU, double MinV, double MaxV) Rect(double minU, double maxU, double minV, double maxV)
    {
        for (int i = 0; i < Turns; i++) (minU, maxU, minV, maxV) = (-maxV, -minV, minU, maxU);
        return (minU + 12.0 * TileA, maxU + 12.0 * TileA, minV + 12.0 * TileB, maxV + 12.0 * TileB);
    }

    // A slot of the floor pieces (floor.pieces p, q: two to a tile in each direction): the same turn as a sub-cell, at two to a tile.
    public (int P, int Q) Slot(int p, int q)
    {
        for (int i = 0; i < Turns; i++) (p, q) = (-q - 1, p);
        return (p + 2 * TileA, q + 2 * TileB);
    }

    // `rot` of a floor piece is counterclockwise degrees relative to its tile, so each counterclockwise quarter turn of the room adds 90.
    public double PieceRot(double rot)
    {
        rot = (rot + 90.0 * Turns) % 360.0;
        return rot < 0 ? rot + 360.0 : rot;
    }

    public (int Si, int Sj) Cell(int si, int sj)
    {
        for (int i = 0; i < Turns; i++) (si, sj) = (-sj - 1, si);
        return (si + 4 * TileA, sj + 4 * TileB);
    }

    // A gate is a row of sub-cells: `isRow` is true for {sj, siFrom..siTo} and false for the column {si, sjFrom..sjTo}.
    // `fixedCell` is sj (a row) or si (a column). The result has the same meaning in the new frame.
    public (bool IsRow, int Fixed, int From, int To) Gate(bool isRow, int fixedCell, int from, int to)
    {
        int si0 = isRow ? from : fixedCell, si1 = isRow ? to : fixedCell, sj0 = isRow ? fixedCell : from, sj1 = isRow ? fixedCell : to;
        if (si0 > si1) (si0, si1) = (si1, si0);
        if (sj0 > sj1) (sj0, sj1) = (sj1, sj0);
        for (int i = 0; i < Turns; i++) (si0, si1, sj0, sj1) = (-sj1 - 1, -sj0 - 1, si0, si1);
        si0 += 4 * TileA;
        si1 += 4 * TileA;
        sj0 += 4 * TileB;
        sj1 += 4 * TileB;
        bool row = (Turns & 1) == 0 ? isRow : !isRow;
        return row ? (true, sj0, si0, si1) : (false, si0, sj0, sj1);
    }
}
