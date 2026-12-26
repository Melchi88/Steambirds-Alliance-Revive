using System;

// 1.44.0: the arithmetic of the look an AI state gives an enemy (size, opacity, tint), kept apart from the game so it can be tested on
// its own: no Unity types here. EntityLook.cs feeds it what the server sends (FieldUpdate SCALE, ALPHA, COLOR) and paints what it says.
public static class UnitLookMath
{
    // The look of the server is a multiple of the unit's own size, and the editor offers 0.1 to 8. A value outside this is a broken packet.
    public const float MinScale = 0.05f, MaxScale = 20f;

    // How fast the picture follows the server. The server eases a look in steps ten times a second; the plugin glides between them
    // (about 95% of a step in three times this), so a fade is not seen as ten jumps. A change of a single step takes about this long.
    public const float EaseSeconds = 0.06f;

    // A value this close to its goal is the goal, so an eased look ends exactly on what the state asked for.
    public const float Snap = 0.004f;

    // At or above this a channel is "not changed": the server writes the default as exactly 1, and the wire holds 64ths.
    public const float PlainAt = 0.996f;

    // The art scale of a unit with the look's size on top: UnitScript.SetupArt scales the art by the unit type's artScale (never below 0.01).
    public static float ArtSize(float artScale, float scale)
    {
        float baseScale = artScale > 0.01f ? artScale : 1f;
        return baseScale * Math.Min(Math.Max(scale, MinScale), MaxScale);
    }

    // A size the server can mean: finite and inside the limits above. The client's "unset" marker (-1234567.9) fails this.
    public static bool IsValidScale(float scale)
    {
        return !float.IsNaN(scale) && scale >= MinScale && scale <= MaxScale;
    }

    // A colour channel or an opacity: finite and 0 to 1 (a little slack for the wire's rounding).
    public static bool IsValidChannel(float value)
    {
        return !float.IsNaN(value) && value >= -0.001f && value <= 1.001f;
    }

    public static float Clamp01(float value)
    {
        return value < 0f ? 0f : (value > 1f ? 1f : value);
    }

    // One step of the glide: from "current" toward "goal" over "seconds". Never passes the goal, lands on it once it is close,
    // and a zero or negative time changes nothing.
    public static float Approach(float current, float goal, float seconds)
    {
        if (current == goal) return goal;
        float gap = goal - current;
        if (gap < Snap && gap > -Snap) return goal;
        if (seconds <= 0f) return current;
        float share = 1f - (float)Math.Exp(-seconds / EaseSeconds);
        float next = current + gap * share;
        float left = goal - next;
        return (left < Snap && left > -Snap) ? goal : next;
    }

    // A look that changes nothing: opaque and not tinted.
    public static bool IsPlain(float alpha, float red, float green, float blue)
    {
        return alpha >= PlainAt && red >= PlainAt && green >= PlainAt && blue >= PlainAt;
    }

    // The game flashes a unit it hits by writing _AddTint, a mix toward the flash colour as strong as its alpha. The materials a look puts on a
    // unit have no such property, so the flash is folded into the tint instead: toward the flash colour by its alpha (a white flash lifts a
    // dark tint toward the unit's own colours, which is all a multiplying tint can do).
    public static float Flash(float tint, float flashColor, float flashAlpha)
    {
        float k = Clamp01(flashAlpha);
        return tint + (flashColor - tint) * k;
    }
}

// What one unit shows of its look and where it is going: the goals are what the server last said, the shown values glide toward them.
// Everything a unit that was never given a look costs is that nobody makes one. Plain data and arithmetic only (tested by a console harness).
public sealed class UnitLookEase
{
    // Shown now. Size is the look's multiple (1 = the unit's own).
    public float Scale = 1f, Alpha = 1f, Red = 1f, Green = 1f, Blue = 1f;
    // The hit flash on top (the game's _AddTint colour; alpha 0 = no flash).
    public float FlashRed, FlashGreen, FlashBlue, FlashAlpha;

    private float goalScale = 1f, goalAlpha = 1f, goalRed = 1f, goalGreen = 1f, goalBlue = 1f;
    private bool haveScale, haveAlpha, haveTint;
    private float lastTime = float.NegativeInfinity;

    // True once the server has said a size (the plugin leaves the art's size alone until then).
    public bool HasScale { get { return haveScale; } }

    public void Reset()
    {
        Scale = Alpha = Red = Green = Blue = 1f;
        goalScale = goalAlpha = goalRed = goalGreen = goalBlue = 1f;
        FlashRed = FlashGreen = FlashBlue = FlashAlpha = 0f;
        haveScale = haveAlpha = haveTint = false;
        lastTime = float.NegativeInfinity;
    }

    // The first size, opacity or tint a unit is told shows at once (a unit that arrives with a look is not seen growing into it);
    // after that each is a goal the shown value glides to.
    public void SetScale(float scale)
    {
        if (!UnitLookMath.IsValidScale(scale)) return;
        goalScale = scale;
        if (!haveScale)
        {
            haveScale = true;
            Scale = scale;
        }
    }

    public void SetAlpha(float alpha)
    {
        if (!UnitLookMath.IsValidChannel(alpha)) return;
        goalAlpha = UnitLookMath.Clamp01(alpha);
        if (!haveAlpha)
        {
            haveAlpha = true;
            Alpha = goalAlpha;
        }
    }

    public void SetTint(float red, float green, float blue)
    {
        if (!UnitLookMath.IsValidChannel(red) || !UnitLookMath.IsValidChannel(green) || !UnitLookMath.IsValidChannel(blue)) return;
        goalRed = UnitLookMath.Clamp01(red);
        goalGreen = UnitLookMath.Clamp01(green);
        goalBlue = UnitLookMath.Clamp01(blue);
        if (!haveTint)
        {
            haveTint = true;
            Red = goalRed;
            Green = goalGreen;
            Blue = goalBlue;
        }
    }

    public void SetFlash(float red, float green, float blue, float alpha)
    {
        FlashRed = red;
        FlashGreen = green;
        FlashBlue = blue;
        FlashAlpha = alpha > 0f ? UnitLookMath.Clamp01(alpha) : 0f;
    }

    // Moves the shown values toward the goals by the time since the last step. The same moment twice does nothing. True when something moved.
    public bool Step(float now)
    {
        if (!(now > lastTime)) return false;
        float seconds = float.IsNegativeInfinity(lastTime) ? 0f : Math.Min(now - lastTime, 0.25f);
        lastTime = now;
        float scale = UnitLookMath.Approach(Scale, goalScale, seconds);
        float alpha = UnitLookMath.Approach(Alpha, goalAlpha, seconds);
        float red = UnitLookMath.Approach(Red, goalRed, seconds);
        float green = UnitLookMath.Approach(Green, goalGreen, seconds);
        float blue = UnitLookMath.Approach(Blue, goalBlue, seconds);
        bool moved = scale != Scale || alpha != Alpha || red != Red || green != Green || blue != Blue;
        Scale = scale;
        Alpha = alpha;
        Red = red;
        Green = green;
        Blue = blue;
        return moved;
    }

    // Nothing to paint: opaque, not tinted and no flash on it.
    public bool IsPlain
    {
        get { return FlashAlpha <= 0.001f && UnitLookMath.IsPlain(Alpha, Red, Green, Blue); }
    }

    // The colour and opacity to paint: the tint with the flash folded in, and the opacity.
    public void Shown(out float red, out float green, out float blue, out float alpha)
    {
        red = UnitLookMath.Flash(Red, FlashRed, FlashAlpha);
        green = UnitLookMath.Flash(Green, FlashGreen, FlashAlpha);
        blue = UnitLookMath.Flash(Blue, FlashBlue, FlashAlpha);
        alpha = Alpha;
    }
}
