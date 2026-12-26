using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// One icon and one color for each thing a state does, shared by the state list, the overview card of the state and the graph,
// so the same thing looks the same everywhere in the Enemy AI and Formation tabs. The icons are the Segoe MDL2 Assets font.
internal static class AiStateStyle
{
    public const string MoveGlyph = "";
    public const string WeaponGlyph = "";
    public const string SummonGlyph = "";
    public const string ShieldGlyph = "";
    public const string LookGlyph = "";
    public const string BehaviorGlyph = "";
    public const string EventGlyph = "";
    public const string FirstGlyph = "";
    public const string RunningGlyph = "";
    public const string WaysGlyph = "";
    public const string RenameGlyph = "";

    public static Color Move => Color.FromArgb(76, 150, 232);
    public static Color Weapon => Theme.P.Ember;
    public static Color Summon => Theme.Dark ? Color.FromArgb(126, 200, 96) : Color.FromArgb(64, 140, 40);
    public static Color Shield => Theme.Dark ? Color.FromArgb(184, 134, 236) : Color.FromArgb(128, 70, 190);
    public static Color Look => Theme.Dark ? Color.FromArgb(64, 190, 200) : Color.FromArgb(24, 130, 142);
    public static Color Behavior => Theme.P.AccentText;
    public static Color Event => Theme.P.Muted;

    // The color of a state that runs in the simulator (the graph fills the node with it).
    public static Color Running => Color.FromArgb(140, 100, 220);

    // True when the state has something that happens when it starts (besides its name).
    public static bool HasEvents(JsonObject state)
    {
        return Json.Str(state, "message").Length > 0 || Json.Str(state, "bark").Length > 0 || Json.Str(state, "emote").Length > 0 ||
               Json.Bool(state, "selfDestruct") || Json.Bool(state, "despawn") || Json.Bool(state, "despawnSummons") || Json.Num(state, "heal") > 0 ||
               Json.Str(state, "becomes").Length > 0 || AiFields.CombatSummary(state).Any();
    }

    public static bool HasSummons(JsonObject state) =>
        AiFields.SummaryOfSummons(state) != L.T("none");

    public static bool HasLook(JsonObject state) =>
        Json.Str(state, "effect").Length > 0 || Json.Str(state, "homing").Length > 0 || Json.Str(state, "trail").Length > 0 ||
        AiFields.VisualSummary(state).Any();

    public static bool Shoots(JsonObject? values) => values == null || Json.Bool(Json.ObjOrNull(values, "fire"), "enabled", true);
}
