using System.Text.Json;

namespace SteambirdsAi;

// The AI library: the checks of the files (summons, movement, fire) made while a brain compiles.
public sealed partial class AiLibrary
{
    // ------------------------------------------------------------------ checks and compile

    public static List<AiProblem> CheckBehavior(string id, AiBehaviorFile file)
    {
        var problems = new List<AiProblem>();
        string where = "behavior " + id;
        CheckMove(problems, where, file.Move);
        CheckFire(problems, where, file.Fire);
        return problems;
    }

    private static AiSummonEntry[] CompileSummons(AiStateFile state, List<AiProblem> problems, string where)
    {
        var lines = new List<AiSummonEntry>();
        if (state.Summons != null && state.Summons.Count > 0)
        {
            foreach (AiSummonEntry line in state.Summons)
            {
                // A line with no unit summons nothing, unless it fills a piece of the formation ("member:<id>"): the piece names the unit.
                if (line == null || (string.IsNullOrWhiteSpace(line.Unit) && !AiSummonEntry.IsMemberPlace(line.Place))) continue;
                lines.Add(NormalizeSummon(line, problems, where));
            }
        }
        else if (!string.IsNullOrWhiteSpace(state.Summon))
        {
            lines.Add(NormalizeSummon(new AiSummonEntry
            {
                Unit = state.Summon!.Trim(),
                Ai = state.SummonAi ?? "",
                Role = state.SummonRole ?? "",
                Place = string.IsNullOrWhiteSpace(state.SummonPlace) ? "behind" : state.SummonPlace!.Trim(),
                Count = state.SummonCount,
                Every = state.SummonEvery,
                Max = state.SummonMax,
                Distance = state.SummonDistance ?? AiSummonEntry.DefaultDistance,
                Angle = state.SummonAngle,
                Facing = state.SummonFacing ?? "",
                Turn = state.SummonTurn,
                On = state.SummonOn ?? "",
                KeepTimer = state.SummonKeepTimer
            }, problems, where));
        }
        return lines.ToArray();
    }

    // The units left where the unit dies. A line with no unit or with amount 0 leaves nothing; an empty place is "here" (the spot of the
    // death), and a piece of the formation cannot be filled by a unit that is already dead.
    private static AiSummonEntry[] CompileDeathSummons(AiBrainFile file, List<AiProblem> problems, string where)
    {
        if (file.DeathSummons == null || file.DeathSummons.Count == 0) return Array.Empty<AiSummonEntry>();
        var lines = new List<AiSummonEntry>();
        string at = where + ", death summons";
        foreach (AiDeathSummon line in file.DeathSummons)
        {
            if (line == null || string.IsNullOrWhiteSpace(line.Unit)) continue;
            if (AiSummonEntry.IsMemberPlace(line.Place))
            {
                problems.Add(AiProblem.Of(false, at, "\"{0}\" cannot fill a piece of the formation when the unit dies: the line is skipped", line.Unit.Trim()));
                continue;
            }
            AiSummonEntry clean = NormalizeSummon(new AiSummonEntry
            {
                Unit = line.Unit,
                Ai = line.Ai ?? "",
                Place = string.IsNullOrWhiteSpace(line.Place) ? "here" : line.Place,
                Count = line.Count,
                Distance = line.Distance,
                Angle = line.Angle,
                Facing = line.Facing ?? "",
                Turn = line.Turn
            }, problems, at);
            if (clean.Count > 0) lines.Add(clean);
        }
        return lines.ToArray();
    }

    private static AiSummonEntry NormalizeSummon(AiSummonEntry line, List<AiProblem> problems, string where)
    {
        // 0 summons nothing. A missing count stays 1 (the property default); only an explicit 0 is skipped.
        int count = line.Count < 0 ? 0 : line.Count;
        if (count > 30)
        {
            problems.Add(AiProblem.Of(false, where, "summons at most 30 units at a time: 30 are used"));
            count = 30;
        }
        float every = Math.Max(0f, line.Every);
        if (every > 0f && every < 0.1f) every = 0.1f;
        string to = (line.To ?? "").Trim().ToLowerInvariant();
        if (to.Length > 0 && !to.StartsWith("point:", StringComparison.Ordinal))
        {
            problems.Add(AiProblem.Of(false, where, "\"to\" is a formation point (point:formation/id), not \"{0}\": it is not read", to));
            to = "";
        }
        return new AiSummonEntry
        {
            Id = line.Id ?? "",
            Unit = (line.Unit ?? "").Trim(),
            Ai = (line.Ai ?? "").Trim(),
            Role = (line.Role ?? "").Trim(),
            Place = string.IsNullOrWhiteSpace(line.Place) ? "behind" : line.Place.Trim().ToLowerInvariant(),
            To = to,
            Count = count,
            Every = every,
            Max = Math.Max(0, line.Max),
            Distance = AiSummonEntry.LineDistance(line.Place, line.Distance),
            Angle = line.Angle,
            Relative = line.Relative,
            ArcFrom = Math.Clamp(line.ArcFrom, -180f, 180f),
            ArcTo = Math.Clamp(line.ArcTo, -180f, 180f),
            Within = Math.Max(0f, line.Within),
            Facing = CleanFacing(line.Facing, problems, where),
            Turn = line.Turn,
            Gap = Math.Clamp(line.Gap, 0f, 180f),
            On = CleanSummonOn(line.On, problems, where),
            KeepTimer = line.KeepTimer,
            Timer = (line.Timer ?? "").Trim(),
            Delay = CleanDelay(line, problems, where),
            AfterGone = CleanAfterGone(line, every, problems, where)
        };
    }

    private static bool CleanAfterGone(AiSummonEntry line, float every, List<AiProblem> problems, string where)
    {
        if (!line.AfterGone) return false;
        if (AiSummonEntry.IsCorner(line.On))
        {
            problems.Add(AiProblem.Of(false, where, "a corner summon has no timer: \"afterGone\" is not read"));
            return false;
        }
        if (every <= 0f)
        {
            problems.Add(AiProblem.Of(false, where, "\"afterGone\" needs \"every\" above 0: it is not read"));
            return false;
        }
        return true;
    }

    private static float CleanDelay(AiSummonEntry line, List<AiProblem> problems, string where)
    {
        if (line.Delay < 0f)
        {
            problems.Add(AiProblem.Of(false, where, "a summon delay below 0 is read as 0 (at once)"));
            return 0f;
        }
        if (line.Delay > 0f && AiSummonEntry.IsCorner(line.On))
        {
            problems.Add(AiProblem.Of(false, where, "a corner summon has no delay: it is not read"));
            return 0f;
        }
        return line.Delay;
    }

    // Empty is the unit's own default; same, away, toward and map are the headings of AiSummonEntry.FacingRot.
    private static string CleanFacing(string? facing, List<AiProblem> problems, string where)
    {
        string text = (facing ?? "").Trim().ToLowerInvariant();
        if (text.Length == 0 || text == "default") return "";
        if (AiSummonEntry.IsFacing(text)) return text;
        problems.Add(AiProblem.Of(false, where, "unknown summon facing \"{0}\": the units keep their own heading", text));
        return "";
    }

    // Empty and "timer" are the state's clock. "corner" waits for a steps move to finish a straight step.
    private static string CleanSummonOn(string? on, List<AiProblem> problems, string where)
    {
        string text = (on ?? "").Trim().ToLowerInvariant();
        if (text.Length == 0 || text == "timer" || text == "start") return "";
        if (text == "corner") return "corner";
        problems.Add(AiProblem.Of(false, where, "unknown summon timing \"{0}\": the line uses the timer", text));
        return "";
    }

    private static void CheckMove(List<AiProblem> problems, string where, AiMove? move)
    {
        if (move == null) return;
        if (!AiCatalog.IsMoveMode(move.Mode))
            problems.Add(AiProblem.Of(true, where, "unknown move mode \"{0}\"", move.Mode));
        if (move.Speed < 0f) problems.Add(AiProblem.Of(false, where, "negative speed"));
        if ((string.Equals(move.Mode, "orbit", StringComparison.Ordinal) || string.Equals(move.Mode, "orbitLeader", StringComparison.Ordinal)) && move.Distance <= 0f)
            problems.Add(AiProblem.Of(false, where, "orbit with distance 0 or less"));
        if (string.Equals(move.Mode, "builtin", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(move.Builtin) &&
            !AiCatalog.BuiltinFlights.Contains((move.Builtin ?? "").Trim().ToLowerInvariant()))
            problems.Add(AiProblem.Of(true, where, "unknown built-in flight \"{0}\"", move.Builtin));
        if (string.Equals(move.Mode, "steps", StringComparison.Ordinal))
        {
            if (move.Distance <= 0f) problems.Add(AiProblem.Of(false, where, "steps with distance 0 or less"));
            string shape = (move.Shape ?? "").Trim();
            if (shape.Length > 0 && !AiCatalog.IsStepShape(shape))
                problems.Add(AiProblem.Of(true, where, "unknown step shape \"{0}\"", shape));
        }
        bool locked = move.Lock && move.Mode == "orbit" && (move.Around ?? "").Trim() is not ("" or "player");
        if ((move.Revolve != 0f || move.CloseSeconds != 0f || move.CloseRate != 0f || move.RevolveTo != 0f) && !locked)
            problems.Add(AiProblem.Of(false, where, "revolve, revolveTo, closeSeconds and closeRate are only read by an orbit with lock around the summoner, the leader or home"));
        if (move.CloseRate < 0f || move.RevolveTo < 0f) problems.Add(AiProblem.Of(false, where, "negative closeRate or revolveTo: 0 is used"));
        if (move.CloseRate > 0f && move.CloseSeconds > 0f) problems.Add(AiProblem.Of(false, where, "closeRate and closeSeconds together: closeRate is used"));
        if (move.RevolveTo > 0f && (move.Revolve <= 0f || (move.CloseRate <= 0f && move.CloseSeconds <= 0f)))
            problems.Add(AiProblem.Of(false, where, "revolveTo needs revolve, and closeRate or closeSeconds, above 0"));
        if (move.Revolve < 0f) problems.Add(AiProblem.Of(false, where, "negative revolve: 0 is used, spin gives the side"));
        if (move.CloseSeconds < 0f) problems.Add(AiProblem.Of(false, where, "negative closeSeconds: 0 is used"));
        if (move.Steady && (!move.Lock || move.Mode != "orbit" || (move.CloseSeconds <= 0f && move.CloseRate <= 0f)))
            problems.Add(AiProblem.Of(false, where, "steady is only read by an orbit with lock and closeSeconds or closeRate above 0"));
        if (move.Arc != 0f && (!move.Lock || move.Mode != "orbit" || (move.Around ?? "").Trim() is "" or "player"))
            problems.Add(AiProblem.Of(false, where, "arc is only read by an orbit with lock around the summoner, the leader or home"));
        if (move.Arc < 0f || move.Arc >= 360f) problems.Add(AiProblem.Of(false, where, "arc below 0 or of 360 and more: the whole circle is used"));
        if (move.ArriveSeconds < 0f) problems.Add(AiProblem.Of(false, where, "negative arriveSeconds: 0 is used"));
        if (move.ArriveSeconds > 0f && move.Mode != "path") problems.Add(AiProblem.Of(false, where, "arriveSeconds is only read by a path"));
        if (move.Absolute && move.Mode == "orbit" && !locked)
            problems.Add(AiProblem.Of(false, where, "absolute on an orbit is only read with lock around the summoner, its summoner, the leader or home"));
        if (move.Accel < 0f) problems.Add(AiProblem.Of(false, where, "negative accel: the usual rule is used"));
        if (!string.IsNullOrWhiteSpace(move.Frame))
        {
            if (!AiCatalog.IsPathFrame(move.Frame))
                problems.Add(AiProblem.Of(true, where, "unknown path \"frame\" \"{0}\": the points are relative to where the unit was born", move.Frame));
            else if (move.Mode != "path")
                problems.Add(AiProblem.Of(false, where, "frame is only read by a path"));
        }
        if (string.Equals(move.Mode, "course", StringComparison.Ordinal) && !AiCatalog.IsCourseSide(move.Side))
            problems.Add(AiProblem.Of(true, where, "unknown \"side\" \"{0}\"", move.Side));
        string around = (move.Around ?? "").Trim();
        if (around.Length > 0 && !AiCatalog.IsAroundPlace(around) &&
            (string.Equals(move.Mode, "orbit", StringComparison.Ordinal) || string.Equals(move.Mode, "wander", StringComparison.Ordinal)))
            problems.Add(string.Equals(move.Mode, "wander", StringComparison.Ordinal)
                ? AiProblem.Of(false, where, "unknown \"around\" \"{0}\": the unit wanders around home", around)
                : AiProblem.Of(false, where, "unknown \"around\" \"{0}\": the circle is around the player", around));
        if (move.SpeedMult <= 0f) problems.Add(AiProblem.Of(false, where, "speedMult 0 or less"));
        if (move.WaveAngle < 0f || move.WaveAngle > 80f)
            problems.Add(move.WaveAngle < 0f
                ? AiProblem.Of(false, where, "waveAngle goes from 0 to 80 degrees: 0 (no sway) is used")
                : AiProblem.Of(false, where, "waveAngle goes from 0 to 80 degrees: 80 is used"));
        if (move.WaveAngle > 0.5f && move.WavePeriod < 0.5f)
            problems.Add(AiProblem.Of(false, where, "wavePeriod is shorter than 0.5 seconds: 0.5 is used"));
        if (string.Equals(move.Mode, "arc", StringComparison.Ordinal) && move.Curve <= 0f)
            problems.Add(AiProblem.Of(false, where, "arc with curve 0 or less flies straight"));
        if (string.Equals(move.Mode, "toss", StringComparison.Ordinal) && move.Duration <= 0f)
            problems.Add(AiProblem.Of(false, where, "toss with duration 0 or less: it is at its spot at once"));
        string facing = (move.Facing ?? "").Trim();
        if (facing.Length > 0 && !AiCatalog.IsHoldFacing(facing))
            problems.Add(AiProblem.Of(true, where, "unknown hold facing \"{0}\"", facing));
        CheckMoveCombat(problems, where, move);
    }

    private static void CheckFire(List<AiProblem> problems, string where, AiFire? fire)
    {
        if (fire == null) return;
        if (fire.RateMult < 0f) problems.Add(AiProblem.Of(false, where, "negative fire rate multiplier"));
        if (fire.TracerGuns is { Count: > 0 } && fire.TracerGuns.Any(g => g < 0))
            problems.Add(AiProblem.Of(false, where, "fire.tracerGuns has a negative gun number"));
        if (fire.HarmlessGuns is { Count: > 0 } && fire.HarmlessGuns.Any(g => g < 0))
            problems.Add(AiProblem.Of(false, where, "fire.harmlessGuns has a negative gun number"));
        if (fire.Burst < 0) problems.Add(AiProblem.Of(false, where, "negative fire.burst"));
        if (fire.Burst <= 0 && fire.BurstGuns is { Count: > 0 })
            problems.Add(AiProblem.Of(false, where, "fire.burstGuns is not read without a fire.burst"));
        if (fire.TurnSeconds < 0f) problems.Add(AiProblem.Of(false, where, "negative turnSeconds of the weapons: 0 (the whole burst) is used"));
        CheckFireLook(problems, where, fire);
    }
}
