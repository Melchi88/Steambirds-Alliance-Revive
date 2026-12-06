namespace SteambirdsLauncher.Controller;

// Turns the states of a controller into presses: a direction (D-pad or left stick) fires once, then repeats while it is held; a button
// fires once when it goes down. Pure logic with no window and no clock of its own (the caller gives the time), so the self-test can
// run it with a scripted controller.
//
// Nothing fires until every button and direction has been released once after the navigator was created or Reset: the press that
// brought the launcher to the front, or one made in the game, must not press a button of the launcher.
internal sealed class PadNavigator
{
    public const long RepeatDelayMs = 380;
    public const long RepeatEveryMs = 110;
    public const long ScrollEveryMs = 45;

    // A stick counts as pushed past 55% and as released under 35%: it does not flicker around one value.
    private const int PushedAt = 18000;
    private const int ReleasedAt = 11500;

    private readonly bool[] held = new bool[4];                 // Up, Down, Left, Right
    private readonly long[] nextRepeat = new long[4];
    private PadButtons lastButtons;
    private bool armed;
    private int scrollDirection;                                // -1 up, 0 none, 1 down
    private long nextScroll;

    // True once the controller was used at least once: the hint strip shows from then on.
    public bool Used { get; private set; }

    public void Reset()
    {
        armed = false;
        Array.Clear(held);
        lastButtons = PadButtons.None;
        scrollDirection = 0;
    }

    public List<PadAction> Step(PadState state, long nowMs)
    {
        var actions = new List<PadAction>(2);

        bool[] pushed = Directions(state);
        bool any = state.Buttons != PadButtons.None || pushed.Any(p => p) || Math.Abs((int)state.RightY) > ReleasedAt;
        if (any) Used = true;

        if (!armed)
        {
            // Wait for everything to be let go.
            if (!any)
            {
                armed = true;
                lastButtons = PadButtons.None;
            }
            return actions;
        }

        PadAction[] moves = { PadAction.Up, PadAction.Down, PadAction.Left, PadAction.Right };
        // Opposite directions at once (a worn stick, or a D-pad pressed on both sides) are not a move.
        if (pushed[0] && pushed[1]) pushed[0] = pushed[1] = false;
        if (pushed[2] && pushed[3]) pushed[2] = pushed[3] = false;
        for (int i = 0; i < 4; i++)
        {
            if (!pushed[i])
            {
                held[i] = false;
                continue;
            }
            if (!held[i])
            {
                held[i] = true;
                nextRepeat[i] = nowMs + RepeatDelayMs;
                actions.Add(moves[i]);
            }
            else if (nowMs >= nextRepeat[i])
            {
                nextRepeat[i] = nowMs + RepeatEveryMs;
                actions.Add(moves[i]);
            }
        }

        PadButtons pressed = state.Buttons & ~lastButtons;
        lastButtons = state.Buttons;
        if (pressed.HasFlag(PadButtons.A)) actions.Add(PadAction.Accept);
        if (pressed.HasFlag(PadButtons.B)) actions.Add(PadAction.Back);
        if (pressed.HasFlag(PadButtons.LeftShoulder)) actions.Add(PadAction.PreviousTab);
        if (pressed.HasFlag(PadButtons.RightShoulder)) actions.Add(PadAction.NextTab);
        if (pressed.HasFlag(PadButtons.Start)) actions.Add(PadAction.Primary);

        // The right stick scrolls, as long as it is pushed.
        int wanted = state.RightY > PushedAt ? -1 : state.RightY < -PushedAt ? 1 : Math.Abs((int)state.RightY) < ReleasedAt ? 0 : scrollDirection;
        if (wanted != scrollDirection)
        {
            scrollDirection = wanted;
            nextScroll = nowMs;
        }
        if (scrollDirection != 0 && nowMs >= nextScroll)
        {
            nextScroll = nowMs + ScrollEveryMs;
            actions.Add(scrollDirection < 0 ? PadAction.ScrollUp : PadAction.ScrollDown);
        }
        return actions;
    }

    // Up, Down, Left, Right from the D-pad or the left stick (with a gap between pushing and releasing).
    private bool[] Directions(PadState s)
    {
        bool[] result = new bool[4];
        result[0] = s.Buttons.HasFlag(PadButtons.DpadUp) || Stick(s.LeftY, 1, held[0]);
        result[1] = s.Buttons.HasFlag(PadButtons.DpadDown) || Stick(s.LeftY, -1, held[1]);
        result[2] = s.Buttons.HasFlag(PadButtons.DpadLeft) || Stick(s.LeftX, -1, held[2]);
        result[3] = s.Buttons.HasFlag(PadButtons.DpadRight) || Stick(s.LeftX, 1, held[3]);
        return result;
    }

    private static bool Stick(short value, int sign, bool wasHeld)
    {
        int signed = value * sign;
        return signed > (wasHeld ? ReleasedAt : PushedAt);
    }
}
