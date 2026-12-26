using System;
using System.Collections.Generic;
using System.Text;
using SteambirdsShared;

namespace SteambirdsProcedural;

// The `floor.drawing` of a map or a room: a grid of wall sub-cells ('.' free floor, '#' wall, '-' no floor), aligned to tiles
// (siStart, sjStart, the width and the height are multiples of 4, like the map editor writes them). In the file the first
// line is the highest sj row.
public sealed class FloorDrawing
{
    public const char Free = '.';
    public const char Wall = '#';
    public const char NoFloor = '-';

    private readonly char[,] cells;   // [si - SiStart, sj - SjStart]

    public int SiStart { get; }
    public int SjStart { get; }
    public int Width => cells.GetLength(0);
    public int Height => cells.GetLength(1);

    public FloorDrawing(int siStart, int sjStart, int width, int height)
    {
        if (width <= 0 || height <= 0 || ((siStart | sjStart | width | height) & 3) != 0)
            throw new ArgumentException("a drawing is aligned to tiles: " + siStart + "," + sjStart + " " + width + "x" + height);
        SiStart = siStart;
        SjStart = sjStart;
        cells = new char[width, height];
        for (int i = 0; i < width; i++)
        {
            for (int j = 0; j < height; j++) cells[i, j] = NoFloor;
        }
    }

    // A blank drawing (all '-') that covers every given tile.
    public static FloorDrawing Cover(IEnumerable<(int A, int B)> tiles)
    {
        int minA = int.MaxValue, maxA = int.MinValue, minB = int.MaxValue, maxB = int.MinValue;
        foreach ((int a, int b) in tiles)
        {
            if (a < minA) minA = a;
            if (a > maxA) maxA = a;
            if (b < minB) minB = b;
            if (b > maxB) maxB = b;
        }
        if (minA > maxA) throw new ArgumentException("no tiles to cover");
        return new FloorDrawing(minA * 4, minB * 4, (maxA - minA + 1) * 4, (maxB - minB + 1) * 4);
    }

    public char Get(int si, int sj)
    {
        int i = si - SiStart, j = sj - SjStart;
        return (uint)i < (uint)Width && (uint)j < (uint)Height ? cells[i, j] : NoFloor;
    }

    public void Set(int si, int sj, char value)
    {
        int i = si - SiStart, j = sj - SjStart;
        if ((uint)i >= (uint)Width || (uint)j >= (uint)Height)
            throw new ArgumentOutOfRangeException(nameof(si), "cell " + si + "," + sj + " is outside the drawing");
        cells[i, j] = value;
    }

    public bool HasFloor(int si, int sj) => Get(si, sj) != NoFloor;

    public static bool TryParse(int siStart, int sjStart, IReadOnlyList<string> lines, out FloorDrawing? drawing, out string error)
    {
        drawing = null;
        error = "";
        if (lines.Count == 0)
        {
            error = Msg.T("the drawing has no lines");
            return false;
        }
        int width = lines[0].Length;
        if (((siStart | sjStart | width | lines.Count) & 3) != 0)
        {
            error = Msg.F("the drawing is not aligned to tiles (siStart {0}, sjStart {1}, {2} x {3} cells: all four must be multiples of 4)", siStart, sjStart, width, lines.Count);
            return false;
        }
        var result = new FloorDrawing(siStart, sjStart, width, lines.Count);
        for (int r = 0; r < lines.Count; r++)
        {
            string line = lines[r];
            if (line.Length != width)
            {
                error = Msg.F("line {0} of the drawing has {1} cells and the first one {2}", (r + 1), line.Length, width);
                return false;
            }
            int j = lines.Count - 1 - r;
            for (int i = 0; i < width; i++)
            {
                char c = line[i];
                if (c != Free && c != Wall && c != NoFloor)
                {
                    error = Msg.F("line {0} of the drawing has the character '{1}' (use '.', '#' or '-')", (r + 1), c);
                    return false;
                }
                result.cells[i, j] = c;
            }
        }
        drawing = result;
        return true;
    }

    public string[] ToLines()
    {
        var lines = new string[Height];
        var sb = new StringBuilder(Width);
        for (int r = 0; r < Height; r++)
        {
            sb.Clear();
            int j = Height - 1 - r;
            for (int i = 0; i < Width; i++) sb.Append(cells[i, j]);
            lines[r] = sb.ToString();
        }
        return lines;
    }

    // Tiles that have any floor or wall, ordered by b and then a.
    public List<(int A, int B)> Tiles()
    {
        var result = new List<(int A, int B)>();
        for (int b = SjStart >> 2; b < (SjStart + Height) >> 2; b++)
        {
            for (int a = SiStart >> 2; a < (SiStart + Width) >> 2; a++)
            {
                if (TileHasCells(a, b)) result.Add((a, b));
            }
        }
        return result;
    }

    private bool TileHasCells(int a, int b)
    {
        for (int i = 0; i < 4; i++)
        {
            for (int j = 0; j < 4; j++)
            {
                if (Get(a * 4 + i, b * 4 + j) != NoFloor) return true;
            }
        }
        return false;
    }

    // A counterclockwise quarter turn on the canvas: the cell (si, sj) goes to (-sj - 1, si).
    public FloorDrawing Rotated90()
    {
        var turned = new FloorDrawing(-(SjStart + Height), SiStart, Height, Width);
        for (int i = 0; i < Width; i++)
        {
            for (int j = 0; j < Height; j++)
            {
                int si = SiStart + i, sj = SjStart + j;
                turned.cells[(-sj - 1) - turned.SiStart, si - turned.SjStart] = cells[i, j];
            }
        }
        return turned;
    }

    public FloorDrawing Clone()
    {
        var copy = new FloorDrawing(SiStart, SjStart, Width, Height);
        Array.Copy(cells, copy.cells, cells.Length);
        return copy;
    }

    // Copies the cells of `source` that have floor or wall, moved by whole tiles. Returns how many cells it wrote over a
    // cell that was already drawn differently (0 when the footprints do not overlap).
    public int Stamp(FloorDrawing source, int tilesA, int tilesB)
    {
        int conflicts = 0;
        for (int i = 0; i < source.Width; i++)
        {
            for (int j = 0; j < source.Height; j++)
            {
                char c = source.cells[i, j];
                if (c == NoFloor) continue;
                int si = source.SiStart + i + tilesA * 4, sj = source.SjStart + j + tilesB * 4;
                char old = Get(si, sj);
                if (old != NoFloor && old != c) conflicts++;
                Set(si, sj, c);
            }
        }
        return conflicts;
    }
}
