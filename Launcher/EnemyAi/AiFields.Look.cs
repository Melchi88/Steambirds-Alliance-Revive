using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// The look of a state in the forms of the Enemy AI editor (docs\enemy-ai.md, "Look of a state"): the unit's size, opacity, tint and radar
// name, the direction its turret art looks, and, in the weapons, the speed and reach of its bullets. They are the FieldUpdate fields of the
// game's protocol that the original server never sent for enemies. Every field is optional and a state without them shows the unit as its
// type is. The engine is Shared\EnemyAi\AiLook.cs, AiLibrary.Look.cs and Server\Enemies.Look.cs.
internal static partial class AiFields
{
    // The tints the list offers: names for the colours that read well on the units' pictures. Any "#RRGGBB" can be typed.
    private static readonly (string Hex, string Name)[] TintChoices =
    {
        ("#ff5a5a", "Red"), ("#ff9a3c", "Orange"), ("#ffe14d", "Yellow"), ("#6be36b", "Green"),
        ("#4fc3ff", "Blue"), ("#b57cff", "Purple"), ("#ff7ac8", "Pink"), ("#8a8a8a", "Grey"), ("#3a3a3a", "Dark")
    };

    // After the effects of the Look section: size, opacity and tint of the unit, how long they take, its radar name and where its turret looks.
    public static IEnumerable<FieldSpec> VisualLook()
    {
        yield return FieldSpec.Header("Size, opacity and colour");
        yield return new FieldSpec("look.scale", "Size (x the unit's)", FieldKind.OptionalNumber)
        {
            Min = AiLibrary.MinScale, Max = AiLibrary.MaxScale, Increment = 0.1,
            Help = "How big the unit is drawn in this state: 1 = its own size, 2 = twice as wide and long, 0.5 = half. Only the picture changes: the hit box and the distances of the AI (contact, blast, where it shoots) stay the unit's own. In the game it needs the Steambirds Quieter plugin 1.44.0 or newer (the stock game ignores it). Empty = its own size."
        };
        yield return new FieldSpec("look.alpha", "Opacity (0-1)", FieldKind.OptionalNumber)
        {
            Min = 0, Max = 1, Increment = 0.05,
            Help = "How solid the unit is drawn: 1 = solid, 0.3 = see-through, 0 = invisible (it can still be hit, and still shoots). In the game the unit wears lit, see-through copies of its materials while it is not solid, so its shading differs a little from the solid unit, and the glows and lines of its picture stay. It needs the Steambirds Quieter plugin 1.44.0 or newer (the stock game ignores it). Empty = solid."
        };
        yield return new FieldSpec("look.tint", "Tint", FieldKind.EditableChoice)
        {
            Placeholder = "(none)",
            Choices = () => TintChoices.Select(c => c.Hex),
            ChoiceLabel = TintLabel,
            PlainIds = true,
            AllowEmpty = true,
            EmptyText = "(none)",
            Help = "A colour the unit's picture is multiplied by, written #RRGGBB (pick one or type your own). A light colour changes it little; a dark one darkens it: a tint cannot make it brighter. White or empty = none. In the game the unit wears lit copies of its materials while it is tinted, as with Opacity, and it needs the Steambirds Quieter plugin 1.44.0 or newer (the stock game ignores it)."
        };
        yield return new FieldSpec("look.fade", "Change takes (s)", FieldKind.Number)
        {
            Min = 0, Max = AiLibrary.MaxFade, Increment = 0.25, Default = 0,
            Help = "Seconds the size, opacity and tint take to go from what the unit shows to what this state asks for (the server eases them ten times a second). 0 = at once. A state with a look that is only a fade puts the unit back to normal over that time: a state with no look at all puts it back at once."
        };
        yield return new FieldSpec("look.name", "Radar name", FieldKind.Text)
        {
            Help = "A name the game's radar shows for this unit (the label of its marker). The name over the unit in the game is its type's, and cannot change. Up to 40 letters. Empty = none."
        };
        yield return FieldSpec.Header("Turret direction");
        yield return new FieldSpec("look.aim", "Turret looks", FieldKind.Choice)
        {
            Choices = () => new[] { "target", "nose" },
            ChoiceLabel = id => id == "target" ? L.T("at the player") : L.T("along the unit"),
            AllowEmpty = true,
            EmptyText = "(not told)",
            PlainIds = true,
            Help = "Where the turret art of the unit looks (the game's aim of the unit): at the player it fights, or along its nose. Only a unit whose picture has a turret, or an animation that follows its aim, shows it; the guns have their own aim. Once a state has set it the unit keeps looking along its nose in the states after, so the turret does not freeze. Empty = not told."
        };
        yield return new FieldSpec("look.aimOffset", "Turn it by (degrees)", FieldKind.Number)
        {
            Min = -180, Max = 180, Increment = 15, Default = 0,
            Help = "Degrees clockwise added to the direction above: 180 with \"at the player\" looks away from it, 90 along the unit looks to its right. Gray while Turret looks is empty.",
            EnabledWhen = data => Json.Str(Json.ObjOrNull(data, "look"), "aim").Length > 0
        };
    }

    private static string TintLabel(string hex)
    {
        foreach ((string value, string name) in TintChoices)
            if (value.Equals(hex, StringComparison.OrdinalIgnoreCase)) return L.T(name) + "  " + value;
        return hex;
    }

    // In the Weapons section, after the aim lead: how fast and how far the bullets of the unit fly in this state.
    public static IEnumerable<FieldSpec> ShotFlight()
    {
        yield return new FieldSpec("fire.shotSpeed", "Bullet speed (x the gun's)", FieldKind.OptionalNumber)
        {
            Min = AiLibrary.MinShot, Max = AiLibrary.MaxShot, Increment = 0.1,
            Help = "Multiplies the speed of every bullet the unit fires in this state: 2 = twice as fast, 0.5 = half. The game flies the shots of the unit with it. Bullets also go that much farther, as their flight time stays: lower Bullet reach to keep the distance (speed 2 and reach 0.5 fly the same distance, in half the time). The AI's aim ahead of a moving player and its shooting range follow. Empty = the gun's own.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.shotReach", "Bullet reach (x the gun's)", FieldKind.OptionalNumber)
        {
            Min = AiLibrary.MinShot, Max = AiLibrary.MaxShot, Increment = 0.1,
            Help = "Multiplies how long every bullet of the unit flies in this state, which is how far it goes: 2 = twice as far, 0.5 = half as far (the game's gun range of the unit). A bullet that would fly less than a few hundredths of a second is not made. Empty = the gun's own.",
            EnabledWhen = FireOn
        };
    }

    public static IEnumerable<string> VisualSummary(JsonObject state)
    {
        JsonObject? look = Json.ObjOrNull(state, "look");
        if (look == null) yield break;
        if (Json.Has(look, "scale")) yield return L.F("size x{0}", Short(Json.Num(look, "scale", 1)));
        if (Json.Has(look, "alpha")) yield return L.F("opacity {0}", Short(Json.Num(look, "alpha", 1)));
        string tint = Json.Str(look, "tint").Trim();
        if (tint.Length > 0) yield return L.F("tint {0}", tint);
        if (Json.Str(look, "name").Trim().Length > 0) yield return L.F("radar name {0}", Json.Str(look, "name").Trim());
        string aim = Json.Str(look, "aim").Trim();
        if (aim.Length > 0) yield return aim == "target" ? L.T("turret at the player") : L.T("turret along the unit");
        double fade = Json.Num(look, "fade");
        if (fade > 0) yield return L.F("changes in {0} s", Short(fade));
    }

    // The part of the weapons summary about the bullets.
    public static IEnumerable<string> ShotSummary(JsonObject? fire)
    {
        if (fire == null) yield break;
        if (Json.Has(fire, "shotSpeed") && Math.Abs(Json.Num(fire, "shotSpeed", 1) - 1) > 1e-6) yield return L.F("bullet speed x{0}", Short(Json.Num(fire, "shotSpeed", 1)));
        if (Json.Has(fire, "shotReach") && Math.Abs(Json.Num(fire, "shotReach", 1) - 1) > 1e-6) yield return L.F("bullet reach x{0}", Short(Json.Num(fire, "shotReach", 1)));
    }
}
