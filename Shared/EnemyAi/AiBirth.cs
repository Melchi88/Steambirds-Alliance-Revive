namespace SteambirdsAi;

// How long a new unit sleeps before its AI takes its first step: it stands where it was made, does not turn, shoot, summon or change state.
// The server (Enemies.Encounters.cs, Enemies.Become.cs) and the simulator (AiSimUnit.Life.cs) both count with these.
public static class AiBirth
{
    // An ordinary unit, summons and formation pieces included.
    public const double SleepSeconds = 0.3;

    // A unit that arrives in a launch pod sleeps until the pod has landed, never less than this.
    private const double ShortestPod = 0.5;

    // A unit that turns into another one ("becomes"): the time nobody sees it, between the old body and the new one. It sleeps after it too.
    public const double BecomeGapSeconds = 0.25;

    // podSeconds: how long the launch pod of the unit takes to land (0 = it does not come in one).
    public static double Sleep(float podSeconds) => podSeconds > 0f ? Math.Max(ShortestPod, podSeconds) : SleepSeconds;
}
