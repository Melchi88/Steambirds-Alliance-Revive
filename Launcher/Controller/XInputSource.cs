using System.Runtime.InteropServices;

namespace SteambirdsLauncher.Controller;

// Reads the first connected controller through XInput (xinput1_4.dll on Windows 10, xinput9_1_0.dll as the fallback). Polling a slot with
// no controller can be slow, so while none is connected the four slots are looked at only every couple of seconds.
internal sealed class XInputSource : IPadSource
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Gamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint PacketNumber;
        public Gamepad Pad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState14(uint user, out State state);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState91(uint user, out State state);

    private const uint Success = 0;
    private const long ScanEveryMs = 2000;

    private bool use14 = true;
    private bool unavailable;
    private int user = -1;
    private long nextScan;

    public bool Read(out PadState state)
    {
        state = PadState.Idle;
        if (unavailable) return false;

        if (user >= 0)
        {
            if (TryGet((uint)user, out State current))
            {
                state = Convert(current);
                return true;
            }
            user = -1;      // unplugged: look again at the next scan
        }

        long now = Environment.TickCount64;
        if (now < nextScan) return false;
        nextScan = now + ScanEveryMs;
        for (uint slot = 0; slot < 4; slot++)
        {
            if (!TryGet(slot, out State found)) continue;
            user = (int)slot;
            state = Convert(found);
            return true;
        }
        return false;
    }

    private bool TryGet(uint slot, out State state)
    {
        state = default;
        try
        {
            return (use14 ? GetState14(slot, out state) : GetState91(slot, out state)) == Success;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            if (use14)
            {
                use14 = false;      // an old Windows: the older library
                return TryGet(slot, out state);
            }
            unavailable = true;     // no XInput at all: the launcher works with the mouse and the keyboard as before
            return false;
        }
    }

    private static PadState Convert(State s) =>
        new PadState((PadButtons)s.Pad.Buttons, s.Pad.ThumbLX, s.Pad.ThumbLY, s.Pad.ThumbRX, s.Pad.ThumbRY);
}
