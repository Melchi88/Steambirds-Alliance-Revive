using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// The Alt tooltip: while Alt is held with the cursor over the canvas, a small window beside the cursor shows what the status
// bar shows (the position, then what is under the cursor), one line under the other.
//
// Alt pressed and released by itself would open the menu bar of the editor and take the keyboard from the canvas, so the
// key is taken here, before the form sees it (an application message filter), when the cursor is over the canvas. The key-up
// of an Alt that was taken is taken too, wherever the cursor is by then. Alt with another key (Alt+F for the File menu) still
// works: only the Alt key itself is taken. AltGr (it comes with Ctrl) is left alone.
internal sealed partial class MapCanvas
{
    private const int WmSysKeyDown = 0x104;
    private const int WmSysKeyUp = 0x105;
    private const int VkMenu = 0x12;

    private bool altTooltip;
    private AltFilter? altFilter;
    private HoverTip? tip;
    private System.Windows.Forms.Timer? altTimer;
    private bool altTaken;   // the key-down of Alt was taken, so the key-up has to be taken too
    private bool altShowing; // the tooltip is on

    // The Map editor turns it on; the thumbnails of the Server tab have no tooltip.
    public bool AltTooltip
    {
        get => altTooltip;
        set
        {
            altTooltip = value;
            if (value && IsHandleCreated) AttachFilter();
            else if (!value) DetachFilter();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (altTooltip) AttachFilter();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        DetachFilter();
        base.OnHandleDestroyed(e);
    }

    private void AttachFilter()
    {
        if (altFilter != null) return;
        altFilter = new AltFilter(this);
        Application.AddMessageFilter(altFilter);
    }

    private void DetachFilter()
    {
        ShowAlt(false);
        altTaken = false;
        if (altFilter != null) Application.RemoveMessageFilter(altFilter);
        altFilter = null;
    }

    private void DisposeTip()
    {
        altTimer?.Dispose();
        altTimer = null;
        tip?.Dispose();
        tip = null;
    }

    private sealed class AltFilter : IMessageFilter
    {
        private readonly MapCanvas canvas;

        public AltFilter(MapCanvas canvas) => this.canvas = canvas;

        public bool PreFilterMessage(ref Message m) => canvas.TakeAlt(ref m);
    }

    // True when the message is the Alt key and it is the canvas's: nobody else sees it.
    private bool TakeAlt(ref Message m)
    {
        if ((m.Msg != WmSysKeyDown && m.Msg != WmSysKeyUp) || (int)m.WParam != VkMenu) return false;

        if (m.Msg == WmSysKeyUp)
        {
            if (!altTaken) return false;
            altTaken = false;
            ShowAlt(false);
            return true;
        }

        if (!altTaken)
        {
            if ((ModifierKeys & Keys.Control) != 0 || !CursorOverCanvas()) return false;
            altTaken = true;
        }
        ShowAlt(CursorOverCanvas());
        return true;
    }

    // The launcher is the active window and the cursor is on the canvas itself (not on a menu or a window over it).
    private bool CursorOverCanvas()
    {
        if (!IsHandleCreated || !Visible) return false;
        Form? form = FindForm();
        if (form == null || !ReferenceEquals(Form.ActiveForm, form)) return false;
        Point cursor = Cursor.Position;
        return ClientRectangle.Contains(PointToClient(cursor)) && ReferenceEquals(FromHandle(WindowFromPoint(cursor)), this);
    }

    // The window under a point of the screen (the tooltip lets the mouse through, so it is never the answer).
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    // Turns the tooltip on or off. On, it follows the cursor and is checked now and then: an Alt released in another window
    // (Alt+Tab) or a cursor that left must not leave it behind.
    private void ShowAlt(bool on)
    {
        if (altShowing == on) return;
        altShowing = on;
        if (on)
        {
            altTimer ??= MakeAltTimer();
            altTimer.Start();
            if (drag == DragMode.None) UpdateHover(PointToClient(Cursor.Position));
            PublishStatus();
        }
        else
        {
            altTimer?.Stop();
            tip?.Hide();
        }
    }

    private System.Windows.Forms.Timer MakeAltTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += (_, _) =>
        {
            if ((ModifierKeys & Keys.Alt) == 0)
            {
                // Alt was let go where the launcher could not see it.
                altTaken = false;
                ShowAlt(false);
            }
            else if (!CursorOverCanvas())
            {
                ShowAlt(false);
            }
        };
        return timer;
    }

    // The cursor came back over the canvas with the Alt that was taken still held.
    private void ResumeAlt()
    {
        if (altTooltip && altTaken && !altShowing && (ModifierKeys & Keys.Alt) != 0) ShowAlt(true);
    }

    // The tooltip shows the position and what is under the cursor, a line each. Called whenever the status bar text is made.
    private void UpdateTip()
    {
        if (!altShowing) return;
        if (!hoverValid)
        {
            tip?.Hide();
            return;
        }

        var lines = new List<string>(PositionLines(hoverU, hoverV));
        lines.AddRange(hoverLines);
        tip ??= new HoverTip();
        tip.ShowAt(FindForm(), string.Join("\n", lines), Cursor.Position);
    }
}
