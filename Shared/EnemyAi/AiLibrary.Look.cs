using System.Globalization;

namespace SteambirdsAi;

// Compile and checks of the look of a state (AiStateFile.Look) and of the shot multipliers of a fire section (AiFire.ShotSpeed, ShotReach):
// docs\enemy-ai.md, "Look of a state". Every field is optional; a file without them compiles to what it always did. A value out of its
// range is used at the nearest end of it, and the problem says so.
public sealed partial class AiLibrary
{
    // The limits the editor offers too. The scale and the opacity travel as multiples of 1/32 and 1/64: a finer step is rounded by the wire.
    public const float MinScale = 0.1f, MaxScale = 8f;
    public const float MinShot = 0.1f, MaxShot = 10f;
    public const int MaxNameLength = 40;
    public const float MaxFade = 60f;

    // The multiplier a fire section asks for, within the limits (unset or not a number = 1).
    public static float ShotMultiplier(float? value)
    {
        if (!value.HasValue || float.IsNaN(value.Value) || float.IsInfinity(value.Value)) return 1f;
        return Math.Clamp(value.Value, MinShot, MaxShot);
    }

    private static string Show(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void CompileLook(AiStateFile s, AiCompiledState run, List<AiProblem> problems, string where)
    {
        AiLook? look = s.Look;
        if (look == null) return;
        var c = new AiCompiledLook();
        bool any = false;
        if (look.Scale.HasValue)
        {
            c.Scale = Math.Clamp(float.IsNaN(look.Scale.Value) ? 1f : look.Scale.Value, MinScale, MaxScale);
            if (c.Scale != look.Scale.Value)
                problems.Add(AiProblem.Of(false, where, "look.scale is from {0} to {1} times the unit's size: {2} is used", Show(MinScale), Show(MaxScale), Show(c.Scale)));
            any = true;
        }
        if (look.Alpha.HasValue)
        {
            c.Alpha = Math.Clamp(float.IsNaN(look.Alpha.Value) ? 1f : look.Alpha.Value, 0f, 1f);
            if (c.Alpha != look.Alpha.Value)
                problems.Add(AiProblem.Of(false, where, "look.alpha is from 0 (invisible) to 1 (solid): {0} is used", Show(c.Alpha)));
            any = true;
        }
        string tint = (look.Tint ?? "").Trim();
        if (tint.Length > 0)
        {
            if (AiLookColor.TryParse(tint, out float r, out float g, out float b))
            {
                c.Red = r;
                c.Green = g;
                c.Blue = b;
                any = true;
            }
            else problems.Add(AiProblem.Of(false, where, "look.tint \"{0}\" is not a colour written as #RRGGBB: the unit is not tinted", tint));
        }
        if (look.Fade != 0f)
        {
            c.Fade = Math.Clamp(float.IsNaN(look.Fade) ? 0f : look.Fade, 0f, MaxFade);
            if (c.Fade != look.Fade)
                problems.Add(AiProblem.Of(false, where, "look.fade is from 0 to {0} seconds: {1} is used", Show(MaxFade), Show(c.Fade)));
            any = true;
        }
        string name = (look.Name ?? "").Trim();
        if (name.Length > 0)
        {
            if (name.Length > MaxNameLength)
            {
                name = name.Substring(0, MaxNameLength);
                problems.Add(AiProblem.Of(false, where, "look.name is cut to {0} letters", MaxNameLength));
            }
            c.Name = name;
            any = true;
        }
        string aim = (look.Aim ?? "").Trim();
        if (aim.Length > 0)
        {
            if (aim.Equals("target", StringComparison.OrdinalIgnoreCase)) c.Aim = AiCompiledLook.AimTarget;
            else if (aim.Equals("nose", StringComparison.OrdinalIgnoreCase)) c.Aim = AiCompiledLook.AimNose;
            else problems.Add(AiProblem.Of(false, where, "look.aim \"{0}\" is neither target nor nose: no direction is told", aim));
            if (c.Aim != AiCompiledLook.AimNone)
            {
                c.AimOffset = Math.Clamp(float.IsNaN(look.AimOffset) ? 0f : look.AimOffset, -180f, 180f);
                if (c.AimOffset != look.AimOffset)
                    problems.Add(AiProblem.Of(false, where, "look.aimOffset is from -180 to 180 degrees: {0} is used", Show(c.AimOffset)));
                any = true;
            }
        }
        else if (look.AimOffset != 0f)
            problems.Add(AiProblem.Of(false, where, "look.aimOffset is not read without a look.aim"));
        if (any) run.Look = c;
    }

    private static void CheckFireLook(List<AiProblem> problems, string where, AiFire fire)
    {
        if (fire.ShotSpeed.HasValue && ShotMultiplier(fire.ShotSpeed) != fire.ShotSpeed.Value)
            problems.Add(AiProblem.Of(false, where,
                "the shot speed of the weapons is from {0} to {1} times the gun's: {2} is used", Show(MinShot), Show(MaxShot), Show(ShotMultiplier(fire.ShotSpeed))));
        if (fire.ShotReach.HasValue && ShotMultiplier(fire.ShotReach) != fire.ShotReach.Value)
            problems.Add(AiProblem.Of(false, where,
                "the shot reach of the weapons is from {0} to {1} times the gun's: {2} is used", Show(MinShot), Show(MaxShot), Show(ShotMultiplier(fire.ShotReach))));
    }
}
