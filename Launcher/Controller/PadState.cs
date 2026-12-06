namespace SteambirdsLauncher.Controller;

// What one read of a game controller says. The button bits are the ones of XInput (XINPUT_GAMEPAD.wButtons), so an Xbox pad, a Steam
// Deck, and every pad that Steam Input or the PC maps to XInput show up the same way.
[Flags]
internal enum PadButtons : ushort
{
    None = 0,
    DpadUp = 0x0001,
    DpadDown = 0x0002,
    DpadLeft = 0x0004,
    DpadRight = 0x0008,
    Start = 0x0010,
    Back = 0x0020,
    LeftThumb = 0x0040,
    RightThumb = 0x0080,
    LeftShoulder = 0x0100,
    RightShoulder = 0x0200,
    A = 0x1000,
    B = 0x2000,
    X = 0x4000,
    Y = 0x8000
}

// Sticks are -32768..32767 (up is positive on Y, as XInput reports it).
internal readonly record struct PadState(PadButtons Buttons, short LeftX, short LeftY, short RightX, short RightY)
{
    public static PadState Idle => new PadState(PadButtons.None, 0, 0, 0, 0);
}

// Where the state comes from. The real one is XInputSource; the self-test feeds scripted states.
internal interface IPadSource
{
    // False when no controller is connected.
    bool Read(out PadState state);
}

// What a press means to the launcher.
internal enum PadAction
{
    Up,
    Down,
    Left,
    Right,
    Accept,         // A
    Back,           // B
    PreviousTab,    // LB
    NextTab,        // RB
    Primary,        // Start: the main thing to do here (open PLAY, then press Play)
    ScrollUp,       // right stick
    ScrollDown
}
