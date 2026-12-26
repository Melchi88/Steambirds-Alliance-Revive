namespace SteambirdsAi;

// What a state tells the caller about the look of the unit and the flight of its bullets (AiStateFile.Look, AiFire.ShotSpeed and ShotReach).
// The rest of AiOutput is in AiRuntime.cs.
public sealed partial class AiOutput
{
    // The look of the state, as the runtime compiled it (null = the plain unit, which the caller puts back at once).
    public AiCompiledLook? Look;
    // The multipliers of the speed and the flight time of the unit's bullets (1 = the gun's own).
    public float ShotSpeed = 1f, ShotReach = 1f;
}

public sealed partial class AiRuntime
{
    // Every tick, from the state that runs: nothing is worked out here, the caller (Server\Enemies.Look.cs, AiSimUnit.Look.cs) eases and tells.
    private void LookOutput(AiCompiledState state, AiFire f)
    {
        AiOutput o = Out;
        o.Look = state.Look;
        o.ShotSpeed = AiLibrary.ShotMultiplier(f.ShotSpeed);
        o.ShotReach = AiLibrary.ShotMultiplier(f.ShotReach);
    }

    private static void LookIdle(AiOutput o)
    {
        o.Look = null;
        o.ShotSpeed = 1f;
        o.ShotReach = 1f;
    }
}
