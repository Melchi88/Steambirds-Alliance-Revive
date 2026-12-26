using System.Globalization;
using System.Text.Json.Serialization;

namespace SteambirdsAi;

// The look of a unit in one AI state: its size, opacity, tint, a radar name and the direction its turret art looks (AiStateFile.Look). These
// are the FieldUpdate fields SCALE, ALPHA / COLOR, NAME and AIM that the game's protocol has and the original server never sent for
// enemies (docs\enemy-ai.md, "Look of a state"). Every field is optional and a state that has none shows the unit as its type is: when a
// state with a look ends, the next state without one puts everything back (Fade says how long that takes).
public sealed class AiLook
{
    // Size multiplier: 1 = the unit's own size, 2 = twice as wide and long. Unset = 1.
    public float? Scale { get; set; }
    // Opacity from 0 (invisible) to 1 (solid). Unset = 1.
    public float? Alpha { get; set; }
    // Colour the unit's picture is multiplied by, "#RRGGBB" ("#ffffff" or empty = none). Dark colours darken the unit; there is no way to
    // brighten it.
    public string? Tint { get; set; }
    // Seconds the change takes: size, opacity and tint ease from what the unit shows to what this state asks for. 0 = at once. A state
    // that only says "fade" puts the look back to normal over that time.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Fade { get; set; }
    // The unit's name on the radar (the client's label of the unit). Empty = none, which is how an enemy is on the radar normally.
    public string? Name { get; set; }
    // Where the turret art of the unit looks: "target" (at the player it fights), "nose" (along the unit) or empty (not told). Only a unit
    // whose picture has a turret or an animation that follows its aim shows it.
    public string? Aim { get; set; }
    // Degrees, clockwise, added to the direction of Aim (180 with "target" looks away from the player).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float AimOffset { get; set; }
}

// An AiLook ready to run (AiCompiledState.Look): checked, clamped, the colour split in its channels.
public sealed class AiCompiledLook
{
    public const int AimNone = 0, AimTarget = 1, AimNose = 2;

    // What every state without a look asks for: the unit as its type is, at once.
    public static readonly AiCompiledLook Plain = new AiCompiledLook();

    public float Scale = 1f, Alpha = 1f, Red = 1f, Green = 1f, Blue = 1f;
    public float Fade;
    public string Name = "";
    public int Aim;
    public float AimOffset;
}

// The game's colour for a tint written as text.
public static class AiLookColor
{
    // "#RRGGBB" or "RRGGBB" (also "#RGB"): the channels from 0 to 1.
    public static bool TryParse(string? text, out float red, out float green, out float blue)
    {
        red = green = blue = 1f;
        string hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length == 3) hex = new string(new[] { hex[0], hex[0], hex[1], hex[1], hex[2], hex[2] });
        if (hex.Length != 6) return false;
        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)) return false;
        red = ((rgb >> 16) & 255) / 255f;
        green = ((rgb >> 8) & 255) / 255f;
        blue = (rgb & 255) / 255f;
        return true;
    }

    public static string Format(float red, float green, float blue) =>
        "#" + ToByte(red).ToString("x2", CultureInfo.InvariantCulture) + ToByte(green).ToString("x2", CultureInfo.InvariantCulture) +
        ToByte(blue).ToString("x2", CultureInfo.InvariantCulture);

    private static int ToByte(float channel) => (int)Math.Round(Math.Clamp(channel, 0f, 1f) * 255f);
}

// What a unit shows now and the shot multipliers it flies with, easing toward what its state asks for. The server keeps one per unit that
// ever had a look (null for the rest) and tells the clients what changed; the simulator draws it. The class is plain data: no clock of its own.
public sealed class AiLookState
{
    // What the unit shows now (eased).
    public float Scale = 1f, Alpha = 1f, Red = 1f, Green = 1f, Blue = 1f;
    public string Name = "";
    // The direction of Aim now, set by the caller each tick it wants it (the server needs the player's place, so it is not worked out here).
    public int AimMode;
    public float AimOffset;
    // The multipliers of the speed and the flight time of the bullets of the unit (AiFire.ShotSpeed, ShotReach).
    public float ShotSpeed = 1f, ShotReach = 1f;

    // Bookkeeping of the network writer: what the clients were told last. The server fills it; the simulator never reads it.
    public float SentScale = 1f, SentAlpha = 1f, SentRed = 1f, SentGreen = 1f, SentBlue = 1f;
    public bool SentTinted;
    public string SentName = "";
    public float SentAim, SentShotSpeed = 1f, SentShotReach = 1f;
    public bool SentAimValid;
    // The aim to write this time (worked out by the server before it writes).
    public float AimNow;
    // A unit that once looked in a direction keeps looking along its nose afterwards, so its turret does not freeze where it was.
    public bool AimEver;

    private AiCompiledLook goal = AiCompiledLook.Plain;
    private float fromScale = 1f, fromAlpha = 1f, fromRed = 1f, fromGreen = 1f, fromBlue = 1f;
    private double startedAt;
    private bool easing;

    // The state's look (null = none, which asks for the plain unit at once) and shot multipliers. Call it every tick. True when something
    // the unit shows (size, opacity, tint, name, direction) is different from the tick before.
    public bool Update(AiCompiledLook? look, float shotSpeed, float shotReach, double now)
    {
        ShotSpeed = shotSpeed;
        ShotReach = shotReach;
        AiCompiledLook want = look ?? AiCompiledLook.Plain;
        bool changed = false;
        if (!ReferenceEquals(want, goal))
        {
            goal = want;
            fromScale = Scale;
            fromAlpha = Alpha;
            fromRed = Red;
            fromGreen = Green;
            fromBlue = Blue;
            startedAt = now;
            easing = true;
            // The name and the direction do not fade.
            if (Name != want.Name)
            {
                Name = want.Name;
                changed = true;
            }
            AimMode = want.Aim;
            AimOffset = want.AimOffset;
            if (AimMode != AiCompiledLook.AimNone) AimEver = true;
            else if (AimEver) AimMode = AiCompiledLook.AimNose;
        }
        if (!easing) return changed;
        float t = want.Fade > 0f ? (float)Math.Clamp((now - startedAt) / want.Fade, 0.0, 1.0) : 1f;
        float k = t * t * (3f - 2f * t);
        Scale = Mix(fromScale, goal.Scale, k);
        Alpha = Mix(fromAlpha, goal.Alpha, k);
        Red = Mix(fromRed, goal.Red, k);
        Green = Mix(fromGreen, goal.Green, k);
        Blue = Mix(fromBlue, goal.Blue, k);
        if (t >= 1f) easing = false;
        return true;
    }

    private static float Mix(float from, float to, float k) => from + (to - from) * k;
}
