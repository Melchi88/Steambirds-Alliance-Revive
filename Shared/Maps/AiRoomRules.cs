namespace SteambirdsShared;

// The host's rules for how the enemy AI treats a room: the open world (world.json > enemies) or one dungeon (dungeons.json, for all the dungeons or
// one entry). The server (Server\Enemies.Rules.cs) reads them once a second; the launcher writes them (Server > Open world > Enemies, Server >
// Maps and dungeons > Settings). docs\enemy-ai.md, "Rules of the host".
public static class AiRoomRules
{
    // On: a unit whose AI file says which player to go for (AiBrainFile.TargetPriority: the Meowza fights go for the best equipped pilot) does it.
    // Off: every unit goes for the nearest pilot.
    public const bool TargetPriorityDefault = true;

    // Freezing far units (the game's AIUnitActivationController): an awake unit whose whole family has no pilot within this many units stops where
    // it is and thinks and shoots nothing until a pilot comes within it of any unit of the family, or a hit wakes it. The game's own distance
    // (PLAYER_ACTIVATION_RADIUS) is 20 and it is on in the open world; the dungeons keep their units running by default. 0 = never freeze.
    public const float WorldFreezeDefault = 20f;
    public const float DungeonFreezeDefault = 0f;
    public const float FreezeMax = 1000f;

    public static float ClampFreeze(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, FreezeMax) : 0f;
}
