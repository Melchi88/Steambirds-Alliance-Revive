namespace SteambirdsAi;

// The look of a state in the simulator (AiStateFile.Look, AiFire.ShotSpeed and ShotReach): the same easing the server does (AiLookState),
// so the picture shows what the game would, and the bullets fly with the multipliers the clients are told.
public sealed partial class AiSimUnit
{
    // What the unit shows now: size, opacity, tint and radar name, and the multipliers its bullets fly with.
    public readonly AiLookState Look = new AiLookState();

    private void StepLook(AiOutput o) => Look.Update(o.Look, o.ShotSpeed, o.ShotReach, world.Time);
}
