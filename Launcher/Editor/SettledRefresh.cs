using System.Runtime.InteropServices;

namespace SteambirdsLauncher.Editor;

// Runs a refresh once the person has finished an edit: the map stopped changing for a moment and no mouse button is held.
// A drag, a paint stroke, a held spin button or a slider still being moved is not finished, even while the mouse rests.
// The work that follows the whole map (the forms of the pages, the lists of the palette, the check of the script and of a
// room) waits for it, so while an edit goes on only the map and the thing being edited are drawn again.
internal sealed class SettledRefresh : IDisposable
{
    private readonly System.Windows.Forms.Timer timer;
    private readonly Action refresh;
    private readonly int quietMs;
    private long lastChange;

    public SettledRefresh(Action refresh, int quietMs = 200)
    {
        this.refresh = refresh;
        this.quietMs = quietMs;
        // The timer only looks at the clock: stopping and starting a WinForms timer on every mouse move would make its window again
        // each time (~1-2 ms a move).
        timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) => Tick();
    }

    // A mouse button is held down: the person is still in the middle of an edit. The physical state is read, so a button
    // released over another window is seen at once.
    public static bool Editing =>
        (GetAsyncKeyState(VkLButton) & 0x8000) != 0 ||
        (GetAsyncKeyState(VkRButton) & 0x8000) != 0 ||
        (GetAsyncKeyState(VkMButton) & 0x8000) != 0;

    // The map changed: the refresh runs once nothing changed for a moment and the mouse is released.
    public void Request()
    {
        lastChange = Environment.TickCount64;
        if (!timer.Enabled) timer.Start();
    }

    // Something else already refreshed everything (the end of a drag): the waiting refresh is not needed.
    public void Cancel() => timer.Stop();

    private void Tick()
    {
        // Still changing, or a button still held: look again at the next tick.
        if (Environment.TickCount64 - lastChange < quietMs || Editing) return;
        timer.Stop();
        refresh();
    }

    public void Dispose() => timer.Dispose();

    private const int VkLButton = 0x01;
    private const int VkRButton = 0x02;
    private const int VkMButton = 0x04;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
