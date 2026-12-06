using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Controller;

// SteambirdsLauncher.exe --controller-selftest: checks the controller logic without a controller. The navigator runs on scripted states and
// the focus mover on a small window that is opened far off the screen. The keys it would send are recorded, never sent.
internal static class ControllerSelfTest
{
    private sealed class RecordedKeys : IPadKeys
    {
        public readonly List<(Control Target, Keys Key)> Sent = new List<(Control, Keys)>();
        public void Press(Control target, Keys key) => Sent.Add((target, key));
    }

    private sealed class NoPad : IPadSource
    {
        public bool Read(out PadState state)
        {
            state = PadState.Idle;
            return false;
        }
    }

    private static PadState Hold(PadButtons buttons) => new PadState(buttons, 0, 0, 0, 0);
    private static PadState Stick(short x, short y) => new PadState(PadButtons.None, x, y, 0, 0);
    private static PadState RightStick(short y) => new PadState(PadButtons.None, 0, 0, 0, y);

    public static void Run()
    {
        TestNavigator();
        TestFocus();
    }

    private static void Expect(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("controller self-test failed: " + what);
    }

    private static string Names(List<PadAction> actions) => string.Join(",", actions);

    // ------------------------------------------------------------------ PadNavigator

    private static void TestNavigator()
    {
        var nav = new PadNavigator();
        long t = 1000;

        // A button already held when the navigator starts does nothing, and nothing fires until everything was released once.
        Expect(nav.Step(Hold(PadButtons.A), t).Count == 0, "a button held at the start must not fire");
        Expect(nav.Step(Hold(PadButtons.A), t += 30).Count == 0, "still held");
        Expect(nav.Step(PadState.Idle, t += 30).Count == 0, "released");
        Expect(nav.Used, "the pad counts as used");
        Expect(Names(nav.Step(Hold(PadButtons.A), t += 30)) == "Accept", "A after release is Accept");
        Expect(nav.Step(Hold(PadButtons.A), t += 30).Count == 0, "A held does not repeat");
        nav.Step(PadState.Idle, t += 30);

        // A direction fires at once, waits, then repeats while held.
        Expect(Names(nav.Step(Hold(PadButtons.DpadDown), t += 30)) == "Down", "D-pad down fires once");
        Expect(nav.Step(Hold(PadButtons.DpadDown), t += 100).Count == 0, "no repeat before the delay");
        Expect(Names(nav.Step(Hold(PadButtons.DpadDown), t += PadNavigator.RepeatDelayMs)) == "Down", "repeat after the delay");
        Expect(nav.Step(Hold(PadButtons.DpadDown), t += 50).Count == 0, "no repeat before the interval");
        Expect(Names(nav.Step(Hold(PadButtons.DpadDown), t += PadNavigator.RepeatEveryMs)) == "Down", "repeat every interval");
        nav.Step(PadState.Idle, t += 30);

        // The left stick: pushed past 55% fires; wobbling between 35% and 55% while held does not fire again; released under 35%.
        Expect(Names(nav.Step(Stick(20000, 0), t += 30)) == "Right", "stick right fires");
        Expect(nav.Step(Stick(13000, 0), t += 30).Count == 0, "a wobble above the release line is still held");
        Expect(nav.Step(Stick(20000, 0), t += 30).Count == 0, "and does not fire again");
        nav.Step(PadState.Idle, t += 30);
        Expect(Names(nav.Step(Stick(0, 20000), t += 30)) == "Up", "stick up is Up (XInput Y is positive up)");
        nav.Step(PadState.Idle, t += 30);

        // Buttons.
        Expect(Names(nav.Step(Hold(PadButtons.B), t += 30)) == "Back", "B");
        nav.Step(PadState.Idle, t += 30);
        Expect(Names(nav.Step(Hold(PadButtons.LeftShoulder), t += 30)) == "PreviousTab", "LB");
        nav.Step(PadState.Idle, t += 30);
        Expect(Names(nav.Step(Hold(PadButtons.RightShoulder), t += 30)) == "NextTab", "RB");
        nav.Step(PadState.Idle, t += 30);
        Expect(Names(nav.Step(Hold(PadButtons.Start), t += 30)) == "Primary", "Start");
        nav.Step(PadState.Idle, t += 30);

        // Both sides of one axis at once is not a move.
        Expect(nav.Step(Hold(PadButtons.DpadLeft | PadButtons.DpadRight), t += 30).Count == 0, "left and right together");
        nav.Step(PadState.Idle, t += 30);

        // The right stick scrolls while it is pushed.
        Expect(Names(nav.Step(RightStick(-20000), t += 30)) == "ScrollDown", "right stick down scrolls down");
        Expect(nav.Step(RightStick(-20000), t += 10).Count == 0, "scroll is paced");
        Expect(Names(nav.Step(RightStick(-20000), t += PadNavigator.ScrollEveryMs)) == "ScrollDown", "and repeats");
        Expect(nav.Step(PadState.Idle, t += 30).Count == 0, "released");

        // Reset (the launcher lost the front): the next press needs a release first.
        nav.Reset();
        Expect(nav.Step(Hold(PadButtons.A), t += 30).Count == 0, "after Reset a held button waits");
    }

    // ------------------------------------------------------------------ PadFocus on a real window

    private static void TestFocus()
    {
        Theme.Set(false);
        using var form = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-20000, -20000),
            Size = new Size(520, 420),
            ShowInTaskbar = false
        };
        ThemedButton b1 = Place(form, new ThemedButton { Text = "one" }, 20, 20);
        ThemedButton b2 = Place(form, new ThemedButton { Text = "two" }, 240, 20);
        ThemedButton b3 = Place(form, new ThemedButton { Text = "three" }, 20, 100);
        ThemedButton b4 = Place(form, new ThemedButton { Text = "four" }, 240, 100);
        var list = new ThemedListView { View = View.Details, FullRowSelect = true, Location = new Point(20, 170), Size = new Size(300, 90) };
        list.Columns.Add("name", 200);
        list.Items.Add("a");
        list.Items.Add("b");
        form.Controls.Add(list);
        ThemedCheckBox check = Place(form, new ThemedCheckBox { Text = "check", AutoSize = true }, 20, 300);
        var cancel = new ThemedButton { Text = "cancel", Location = new Point(400, 300), Size = new Size(90, 30) };
        form.Controls.Add(cancel);
        form.CancelButton = cancel;
        int clicks = 0;
        int cancelled = 0;
        b1.Click += (_, _) => clicks++;
        cancel.Click += (_, _) => cancelled++;

        form.Show();
        Application.DoEvents();

        var keys = new RecordedKeys();
        int tabSteps = 0;
        int primary = 0;
        using var host = new ControllerHost(form, new NoPad(), keys)
        {
            ChangeTab = step => tabSteps += step,
            Primary = () => primary++
        };
        long t = 5000;
        void Tap(PadButtons buttons)
        {
            host.Process(Hold(buttons), t += 30, form);
            host.Process(PadState.Idle, t += 30, form);
        }
        Control? Focused() => PadFocus.FocusedOf(form);

        host.Process(PadState.Idle, t, form);       // arm

        // Nothing has the focus yet: the first move takes the top left control.
        form.ActiveControl = null;
        Tap(PadButtons.DpadDown);
        Expect(ReferenceEquals(Focused(), b1), "the first move focuses the top left control (got " + Focused()?.Text + ")");

        Tap(PadButtons.DpadRight);
        Expect(ReferenceEquals(Focused(), b2), "right from one is two (got " + Focused()?.Text + ")");
        Tap(PadButtons.DpadDown);
        Expect(ReferenceEquals(Focused(), b4), "down from two is four (got " + Focused()?.Text + ")");
        Tap(PadButtons.DpadLeft);
        Expect(ReferenceEquals(Focused(), b3), "left from four is three (got " + Focused()?.Text + ")");
        Tap(PadButtons.DpadUp);
        Expect(ReferenceEquals(Focused(), b1), "up from three is one (got " + Focused()?.Text + ")");
        Tap(PadButtons.DpadUp);
        Expect(ReferenceEquals(Focused(), b1), "up from the top row stays");

        // A presses a button.
        Tap(PadButtons.A);
        Expect(clicks == 1, "A clicks the focused button");

        // A list takes Up and Down while it can move, and gives the focus away at its ends.
        b3.Focus();
        Tap(PadButtons.DpadDown);
        Expect(ReferenceEquals(Focused(), list), "down from three reaches the list (got " + Focused()?.Text + ")");
        keys.Sent.Clear();
        Tap(PadButtons.DpadDown);
        Expect(keys.Sent.Count == 1 && keys.Sent[0].Key == Keys.Down && ReferenceEquals(keys.Sent[0].Target, list), "an empty selection: the list gets the Down arrow");
        list.Items[0].Selected = true;
        keys.Sent.Clear();
        Tap(PadButtons.DpadDown);
        Expect(keys.Sent.Count == 1 && keys.Sent[0].Key == Keys.Down, "first row selected: the list gets Down");
        list.Items[0].Selected = false;
        list.Items[1].Selected = true;
        keys.Sent.Clear();
        Tap(PadButtons.DpadDown);
        Expect(keys.Sent.Count == 0 && ReferenceEquals(Focused(), check), "last row selected: Down moves on to the check box (got " + Focused()?.Text + ")");

        // A press on a check box is a Space; B is the window's Cancel button.
        keys.Sent.Clear();
        Tap(PadButtons.A);
        Expect(keys.Sent.Count == 1 && keys.Sent[0].Key == Keys.Space, "A on a check box sends Space");
        Tap(PadButtons.B);
        Expect(cancelled == 1, "B presses the Cancel button");

        // The tabs and Start go to the main window's callbacks.
        Tap(PadButtons.RightShoulder);
        Tap(PadButtons.RightShoulder);
        Tap(PadButtons.LeftShoulder);
        Expect(tabSteps == 1, "RB, RB, LB is one tab forward (got " + tabSteps + ")");
        Tap(PadButtons.Start);
        Expect(primary == 1, "Start runs the main window's primary action");

        form.Close();
    }

    private static T Place<T>(Form form, T control, int x, int y) where T : Control
    {
        control.Location = new Point(x, y);
        if (control is Button) control.Size = new Size(120, 36);
        form.Controls.Add(control);
        return control;
    }
}
