using System.Runtime.InteropServices;

namespace SteambirdsLauncher.Controller;

// Game controller support for the launcher (Recomp Standards: playable start to finish on a controller, for Big Picture mode and the
// Steam Deck). It reads the first connected pad about 30 times a second and turns what it says into moves and presses of the
// launcher's own windows (PadFocus).
//
//   D-pad or left stick   move between controls (a list, a slider or an open drop-down takes the direction first)
//   A                     press what has the focus
//   B                     close a drop-down or a window, else nothing
//   LB / RB               the previous and the next tab
//   Start                 the main thing to do (open PLAY, then press Play)
//   right stick           scroll
//
// It only acts while a window of the launcher is in front: the game and every other program keep their controller to themselves
// (RecompLauncher's guide asks that input is not read in the background). The press that brought the window to the front does nothing
// (PadNavigator waits for every button to be released first).
internal sealed class ControllerHost : IDisposable
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    private const uint KeyUp = 0x0002;

    private readonly Form main;
    private readonly IPadSource source;
    private readonly PadNavigator navigator = new PadNavigator();
    private readonly PadFocus focus;
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 30 };
    private bool connected;
    private bool wasUsed;

    // Settings switch: false = the pad is not even read.
    public Func<bool> Enabled { get; set; } = () => true;

    // The launcher's own actions, given by the main window: LB and RB (the step is -1 or 1) and Start.
    public Action<int>? ChangeTab { get; set; }
    public Action? Primary { get; set; }

    // A pad is connected, and the first press has happened (the hint strip shows from then on).
    public bool Connected => connected;
    public bool Used => navigator.Used;
    public event Action? StateChanged;

    public ControllerHost(Form main, IPadSource source, IPadKeys keys)
    {
        this.main = main;
        this.source = source;
        focus = new PadFocus(keys);
        timer.Tick += (_, _) => Tick();
    }

    public void Start() => timer.Start();

    public void Dispose()
    {
        timer.Stop();
        timer.Dispose();
    }

    // "bigpicture" when RecompLauncher started the launcher from its Big Picture mode, else "desktop" (or empty outside RecompLauncher).
    public static bool BigPicture =>
        string.Equals(Environment.GetEnvironmentVariable("RECOMPLAUNCHER_MODE"), "bigpicture", StringComparison.OrdinalIgnoreCase);

    // "xbox" or "playstation": what the buttons are called in the hint strip.
    public static bool PlayStationLabels =>
        string.Equals(Environment.GetEnvironmentVariable("RECOMPLAUNCHER_PAD"), "playstation", StringComparison.OrdinalIgnoreCase);

    private void Tick()
    {
        if (!Enabled())
        {
            navigator.Reset();
            return;
        }

        bool present = source.Read(out PadState state);
        if (present != connected)
        {
            connected = present;
            StateChanged?.Invoke();
        }
        if (!present)
        {
            navigator.Reset();
            return;
        }

        Form? active = Form.ActiveForm;
        if (active == null && !ForegroundIsThisProgram())
        {
            // The game or another program is in front: not ours to press anything.
            navigator.Reset();
            return;
        }
        Process(state, Environment.TickCount64, active);
    }

    // One step. `active` is the window of the launcher that has the focus, or null when a native dialog of the launcher (a message box)
    // has it. The self-test calls this with its own window and scripted states.
    internal void Process(PadState state, long nowMs, Form? active)
    {
        List<PadAction> actions = navigator.Step(state, nowMs);
        if (navigator.Used && !wasUsed)
        {
            wasUsed = true;
            StateChanged?.Invoke();
        }
        foreach (PadAction action in actions)
        {
            if (active == null) NativeDialog(action);
            else Execute(action, active);
        }
    }

    private void Execute(PadAction action, Form form)
    {
        bool isMain = ReferenceEquals(form, main);
        switch (action)
        {
            case PadAction.Up:
            case PadAction.Down:
            case PadAction.Left:
            case PadAction.Right:
                focus.Move(form, action);
                break;
            case PadAction.Accept:
                focus.Accept(form);
                break;
            case PadAction.Back:
                focus.Back(form, isMain);
                break;
            case PadAction.PreviousTab:
                if (isMain) ChangeTab?.Invoke(-1);
                break;
            case PadAction.NextTab:
                if (isMain) ChangeTab?.Invoke(1);
                break;
            case PadAction.Primary:
                if (isMain) Primary?.Invoke();
                break;
            case PadAction.ScrollUp:
                focus.Scroll(form, -1);
                break;
            case PadAction.ScrollDown:
                focus.Scroll(form, 1);
                break;
        }
    }

    // A message box of the launcher ("Yes / No"): it is not a Form, so its keys go to it the way a keyboard would, and only after the
    // window in front was checked to be this program's.
    private static void NativeDialog(PadAction action)
    {
        if (!ForegroundIsThisProgram()) return;
        switch (action)
        {
            case PadAction.Up:
            case PadAction.Left:
                Tap(0x09, shift: true);         // Shift+Tab: the previous button
                break;
            case PadAction.Down:
            case PadAction.Right:
                Tap(0x09, shift: false);        // Tab: the next button
                break;
            case PadAction.Accept:
                Tap(0x20, shift: false);        // Space: press the button that has the focus
                break;
            case PadAction.Back:
                Tap(0x1B, shift: false);        // Esc
                break;
        }
    }

    private static void Tap(byte key, bool shift)
    {
        if (shift) keybd_event(0x10, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, KeyUp, UIntPtr.Zero);
        if (shift) keybd_event(0x10, 0, KeyUp, UIntPtr.Zero);
    }

    private static bool ForegroundIsThisProgram()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero) return false;
        GetWindowThreadProcessId(window, out uint processId);
        return processId == (uint)Environment.ProcessId;
    }
}
