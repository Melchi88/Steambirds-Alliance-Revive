using SteambirdsShared;

namespace SteambirdsAi;

// What the game's own unit data (Shared\Units\UnitGameData.cs) does to a simulated unit: the spawn protection it is born with and the
// health it regenerates. The same two rules the server applies in Enemies.UnitData.cs, so the test shows what the game will do.
public sealed partial class AiSimUnit
{
    // No damage until this simulated time (-1 = no spawn protection).
    private double protectedUntil = -1;

    public bool SpawnProtected => world.Time < protectedUntil;

    // The unit was born (or became another unit): its protection starts now.
    private void StartSpawnProtection()
    {
        // The launch pod cannot be touched until it lands (Enemies.UnitData.cs).
        float seconds = Unit.PodSeconds > 0f ? Math.Max(Unit.SpawnProtectSeconds, (float)AiBirth.Sleep(Unit.PodSeconds)) : Unit.SpawnProtectSeconds;
        protectedUntil = seconds > 0f ? world.Time + seconds : -1;
        if (seconds > 0f) Log(Msg.F("spawn protection: no damage for {0} s", seconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
    }

    // Health points per second the game gives the unit, scaled the way this unit's health was (the type's health multiplier).
    private void Regenerate(float dt)
    {
        if (Health <= 0f || Health >= MaxHealth || Downed || Unit.MaxHealth <= 0f) return;
        Health = Math.Min(MaxHealth, Health + Unit.RegenPerSecond * (MaxHealth / Unit.MaxHealth) * dt);
    }
}
