# Steambirds Alliance Revive 0.20.1

**Status: not released.** English notes for GitHub: `release-notes-0.20.1.md`.

Base: 0.20.0 (26/12/2026). Client **201219.1413**. Steambirds Quieter **1.46.0**.

## Help

- **Fix:** an animated help diagram no longer stops the launcher with "Out of memory". GDI+ refuses to draw a circle whose radius is almost nothing, once the 720-wide sheet is scaled to the page, and .NET turns that refusal into `OutOfMemoryException`. The map editor's dungeon diagram did this when the exit ring first appeared; the spark of a shielded gate and any other ring, dot or pie that grows from nothing could do the same. `Sketch` now leaves out a circle of radius under 1, and a diagram that still fails to draw leaves the rest of the page standing (`UI\Help\HelpFigure.cs`).
