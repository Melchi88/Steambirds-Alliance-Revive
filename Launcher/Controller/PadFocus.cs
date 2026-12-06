using System.Runtime.InteropServices;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Controller;

// How the controller reaches a control of the launcher. Only keys that are sent to a control of this process go through here: the
// self-test records them instead of sending them.
internal interface IPadKeys
{
    void Press(Control target, Keys key);
}

// Posts WM_KEYDOWN and WM_KEYUP to the control's own window. Nothing is injected into the system's input, so a key can never reach
// another program, and the control sees what a keyboard would have told it.
internal sealed class PostedKeys : IPadKeys
{
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    public void Press(Control target, Keys key)
    {
        if (!target.IsHandleCreated) return;
        PostMessage(target.Handle, WmKeyDown, (IntPtr)(int)key, (IntPtr)1);
        PostMessage(target.Handle, WmKeyUp, (IntPtr)(int)key, unchecked((IntPtr)(int)0xC0000001));
    }
}

// A control that is not as big as its rectangle says for the controller (the side list of NavPages, without the page beside it).
internal interface IPadFocusArea
{
    Rectangle PadArea { get; }
}

// Moves the focus of a window the way a controller wants it, and presses what has the focus. Spatial: Up, Down, Left and Right go to the
// nearest control in that direction on the screen, which suits the launcher's pages better than the tab order. A control that uses the
// arrows itself (a list, a slider, a side navigation, an open drop-down) gets them first, until it cannot move any further.
internal sealed class PadFocus
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private const uint WmChangeUiState = 0x0127;
    private const uint WmVScroll = 0x0115;
    private const int ScrollLineUp = 0;
    private const int ScrollLineDown = 1;

    private readonly IPadKeys keys;

    public PadFocus(IPadKeys keys)
    {
        this.keys = keys;
    }

    // The control that has the focus inside a window, however deep.
    public static Control? FocusedOf(Form form)
    {
        Control? control = form.ActiveControl;
        while (control is ContainerControl container && container.ActiveControl != null) control = container.ActiveControl;
        return control;
    }

    // ------------------------------------------------------------------ moving

    public void Move(Form form, PadAction direction)
    {
        Control? focused = FocusedOf(form);
        if (focused != null && Consumes(focused, direction))
        {
            keys.Press(focused, direction switch { PadAction.Up => Keys.Up, PadAction.Down => Keys.Down, PadAction.Left => Keys.Left, _ => Keys.Right });
            return;
        }

        List<Control> candidates = Focusables(form);
        if (candidates.Count == 0) return;
        if (focused == null || !candidates.Contains(focused))
        {
            Focus(form, candidates.OrderBy(c => ScreenRect(c).Top).ThenBy(c => ScreenRect(c).Left).First());
            return;
        }
        Control? target = Pick(focused, candidates, direction);
        if (target != null) Focus(form, target);
    }

    private static void Focus(Form form, Control target)
    {
        target.Focus();
        if (!ReferenceEquals(FocusedOf(form), target)) form.ActiveControl = target;
        // Windows hides the focus rectangle until a key is pressed: say that one was ("the user is using the keyboard").
        if (form.IsHandleCreated) SendMessage(form.Handle, WmChangeUiState, (IntPtr)0x00010002, IntPtr.Zero);
        target.Invalidate();
    }

    // Everything the player can reach: visible, enabled controls that take the focus with Tab.
    public static List<Control> Focusables(Control root)
    {
        var found = new List<Control>();
        void Walk(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible) continue;
                if (child.Enabled && child.TabStop && child.CanFocus && child.Width > 0 && child.Height > 0) found.Add(child);
                Walk(child);
            }
        }
        Walk(root);
        return found;
    }

    // The nearest control in the direction: how far it is along that direction (gap between the edges, and a little for the centers) plus
    // four times how far it is off that line, so a control straight ahead beats a nearer one at the side.
    public static Control? Pick(Control from, IReadOnlyList<Control> candidates, PadAction direction)
    {
        Rectangle f = ScreenRect(from);
        Point fc = Center(f);
        Control? best = null;
        double bestScore = double.MaxValue;
        foreach (Control candidate in candidates)
        {
            if (ReferenceEquals(candidate, from)) continue;
            Rectangle r = ScreenRect(candidate);
            Point rc = Center(r);
            double along;
            double across;
            switch (direction)
            {
                case PadAction.Right:
                    if (rc.X <= fc.X) continue;
                    along = Math.Max(0, r.Left - f.Right) + 0.25 * (rc.X - fc.X);
                    across = Gap(f.Top, f.Bottom, r.Top, r.Bottom) * 4 + 0.5 * Math.Abs(rc.Y - fc.Y);
                    break;
                case PadAction.Left:
                    if (rc.X >= fc.X) continue;
                    along = Math.Max(0, f.Left - r.Right) + 0.25 * (fc.X - rc.X);
                    across = Gap(f.Top, f.Bottom, r.Top, r.Bottom) * 4 + 0.5 * Math.Abs(rc.Y - fc.Y);
                    break;
                case PadAction.Down:
                    if (rc.Y <= fc.Y) continue;
                    along = Math.Max(0, r.Top - f.Bottom) + 0.25 * (rc.Y - fc.Y);
                    across = Gap(f.Left, f.Right, r.Left, r.Right) * 4 + 0.5 * Math.Abs(rc.X - fc.X);
                    break;
                default:
                    if (rc.Y >= fc.Y) continue;
                    along = Math.Max(0, f.Top - r.Bottom) + 0.25 * (fc.Y - rc.Y);
                    across = Gap(f.Left, f.Right, r.Left, r.Right) * 4 + 0.5 * Math.Abs(rc.X - fc.X);
                    break;
            }
            double score = along + across;
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    // Distance between two ranges on one axis (0 when they overlap).
    private static int Gap(int aStart, int aEnd, int bStart, int bEnd) => Math.Max(0, Math.Max(aStart, bStart) - Math.Min(aEnd, bEnd));

    private static Point Center(Rectangle r) => new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);

    private static Rectangle ScreenRect(Control c)
    {
        if (c is IPadFocusArea area) return c.RectangleToScreen(area.PadArea);
        if (c is TabControl { TabCount: > 0 } tabs)
        {
            Rectangle strip = tabs.GetTabRect(0);
            for (int i = 1; i < tabs.TabCount; i++) strip = Rectangle.Union(strip, tabs.GetTabRect(i));
            return tabs.RectangleToScreen(strip);
        }
        return c.RectangleToScreen(c.ClientRectangle);
    }

    // Does the control use this direction itself right now?
    private static bool Consumes(Control c, PadAction direction)
    {
        bool vertical = direction is PadAction.Up or PadAction.Down;
        switch (c)
        {
            case ListView list:
                if (!vertical || list.Items.Count == 0) return false;
                if (list.SelectedIndices.Count == 0) return true;       // the first press selects a row
                int selected = list.SelectedIndices[0];
                return direction == PadAction.Up ? selected > 0 : selected < list.Items.Count - 1;
            case ComboBox combo:
                return combo.DroppedDown && vertical;
            case TabControl:
                return !vertical;
            case StepSlider:
            case ChipList:
                return !vertical;
            case NavPages nav:
                return vertical && nav.CanStep(direction == PadAction.Up ? -1 : 1);
            default:
                return false;
        }
    }

    // ------------------------------------------------------------------ pressing

    public void Accept(Form form)
    {
        Control? c = FocusedOf(form);
        if (c == null)
        {
            List<Control> candidates = Focusables(form);
            if (candidates.Count > 0) Focus(form, candidates.OrderBy(x => ScreenRect(x).Top).ThenBy(x => ScreenRect(x).Left).First());
            return;
        }
        switch (c)
        {
            case Button button:
                button.PerformClick();
                break;
            case ButtonBase:                                            // check boxes and radio buttons
                keys.Press(c, Keys.Space);
                break;
            case ComboBox { DroppedDown: false } combo:
                combo.DroppedDown = true;
                break;
            case TextBoxBase:
            case TabControl:
                break;
            default:
                keys.Press(c, Keys.Enter);                              // a list row, a tile, a chip, an open drop-down
                break;
        }
    }

    // B: closes an open drop-down, else the window's Cancel button, else a dialog. The main window itself does not close.
    public void Back(Form form, bool isMainWindow)
    {
        Control? c = FocusedOf(form);
        if (c is ComboBox { DroppedDown: true } combo)
        {
            combo.DroppedDown = false;
            return;
        }
        if (form.CancelButton is Button { Enabled: true } cancel)
        {
            cancel.PerformClick();
            return;
        }
        if (isMainWindow) return;
        if (form.Modal) form.DialogResult = DialogResult.Cancel;
        form.Close();
    }

    // The right stick: scrolls the page or the list that has the focus (direction -1 up, 1 down).
    public void Scroll(Form form, int direction)
    {
        for (Control? p = FocusedOf(form) ?? form; p != null; p = p.Parent)
        {
            if (p is ListView or TextBoxBase)
            {
                SendMessage(p.Handle, WmVScroll, (IntPtr)(direction > 0 ? ScrollLineDown : ScrollLineUp), IntPtr.Zero);
                return;
            }
            if (p is ScrollableControl { AutoScroll: true } scrollable && scrollable.VerticalScroll.Visible)
            {
                Point at = scrollable.AutoScrollPosition;
                scrollable.AutoScrollPosition = new Point(-at.X, -at.Y + direction * Dpi.Px(scrollable, 56));
                return;
            }
            if (ReferenceEquals(p, form)) return;
        }
    }
}
