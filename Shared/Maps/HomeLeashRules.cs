namespace SteambirdsShared;

// The home leash of the open world (world.json enemies.homeLeash): the units the game gives a maxHomeDistance (90 units: 45, 50 or 60 units)
// go back to where they were born when a player pulls them farther than that. The setting multiplies the game's distance. The server uses
// it (Enemies.World.cs) and the launcher shows it on Server > Open world > Enemies; docs\enemy-ai.md ("The home leash") has the rules.
public static class HomeLeashRules
{
    // 1 = the game's own distance.
    public const float Default = 1f;
    // 0 = no leash.
    public const float Min = 0f;
    // Three times the game's distance (135 to 180 units): well past the view radius, so a unit rarely turns back.
    public const float Max = 3f;

    public static float Clamp(float value) => float.IsNaN(value) ? Default : Math.Clamp(value, Min, Max);
}
