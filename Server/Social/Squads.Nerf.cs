// Squads, part 4: the lowering of the stronger pilots, applied by the server. The game's client has its own switch for it
// (squad.shouldNerfByTier), off in this build, so the server lowers the pilot's damage with the game's "damage" player setting
// (ClientSetFloatPlayerDebugSetting, Admin\DebugSettings.cs) and says so in a chat line (the game's line on screen needs the switch).
public static partial class Squads
{
    // A change smaller than this (in percent points) is applied without a new chat line.
    private const int NerfNoticeStep = 5;

    // factor: what the pilot's damage is multiplied by (1 = not lowered).
    private static void ApplyNerf(Member member, float factor, Action<string, string> log)
    {
        // Rounded down, as the game words it (PlayerHud.ShowSquadPowerLevel).
        int percent = (int)((1f - Math.Clamp(factor, 0f, 1f)) * 100f);
        if (percent == member.NerfPercent) return;
        member.NerfPercent = percent;
        DebugSettings.SetDamageNerf(member.Server, member.Connection, percent == 0 ? 1f : factor);

        string? text = null;
        if (percent == 0)
        {
            if (member.NerfTold > 0) text = "Squad power: your damage is back to normal.";
        }
        else if (member.NerfTold == 0 || Math.Abs(percent - member.NerfTold) >= NerfNoticeStep)
        {
            text = "Squad power: your damage is lowered by " + percent + "% so your squad can fly with you.";
        }
        if (text == null) return;
        member.NerfTold = percent;
        WorldObjects.SendChat(member.Server, member.Connection, text);
        log("SQUAD", member.Name + ": " + text);
    }
}
