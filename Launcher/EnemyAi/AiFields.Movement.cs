using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// AI editor fields: the movement of a state or behavior.
internal static partial class AiFields
{
    // How a behavior moves (a state that acts on its own values has these in itself). The Movement section of the editor.
    public static IEnumerable<FieldSpec> Movement()
    {
        yield return new FieldSpec("move.mode", "Mode", FieldKind.Choice)
        {
            Choices = () => AiCatalog.MoveModes.Select(o => o.Id),
            AllowEmpty = false,
            Help = string.Join("\n", AiCatalog.MoveModes.Select(o => o.Id + ": " + L.T(o.Help))),
            HelpTranslated = true
        };
        yield return new FieldSpec("move.shape", "Shape", FieldKind.Choice)
        {
            Placeholder = "(square)",
            Choices = () => AiCatalog.StepShapes,
            AllowEmpty = true,
            Help = "steps: the shape the straight steps trace. Square turns 90 degrees and closes, hexagon 60, triangle 120, octagon 45. Grid turns 90 degrees left or right at random, so it stays on a lattice and wanders. Custom uses Turn angle. Empty means square. The path does not follow the player. Gray for every other movement.",
            EnabledWhen = UsedBy("steps")
        };
        yield return Number("move.speed", "Speed (fraction of top speed)", 0.7, 0, 3, 0.05,
            "1 = the unit's top speed. Most modes use it.", UsedBy("orbit", "orbitLeader", "approach", "straight", "wander", "flee", "dash", "arc", "home", "steps", "path", "zigzag", "course", "toMarker"),
            MoveNote("speed", 0.7, (data, fraction) => AiUnitBase.OfTopSpeed(data, fraction, true)));
        yield return new FieldSpec("move.farSpeed", "Speed when far (orbit)", FieldKind.OptionalNumber)
        {
            Help = "orbit: speed while the player is farther than distance x \"far factor\". Empty = the same speed.",
            EnabledWhen = UsedBy("orbit", "orbitLeader"),
            Note = data => Json.ObjOrNull(data, "move")?["farSpeed"] == null
                ? AiUnitBase.OfTopSpeed(data, 0, false)
                : AiUnitBase.OfTopSpeed(data, Json.Num(Json.ObjOrNull(data, "move"), "farSpeed"), true)
        };
        yield return Number("move.distance", "Distance", 14, 0, 500, 1,
            "orbit: radius of the circle. wander: radius around the place it wanders around. zigzag: length of one dash. steps: length of one straight step. toss: how far it flies when its summon line names no landing point.", UsedBy("orbit", "orbitLeader", "wander", "zigzag", "steps", "toss"));
        yield return new FieldSpec("move.side", "Turns (course)", FieldKind.Choice)
        {
            Placeholder = "(straight on)",
            Choices = () => AiCatalog.CourseSides.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCatalog.CourseSides.FirstOrDefault(o => o.Id == id)?.Label ?? id),
            AllowEmpty = true,
            PlainIds = true,
            Help = "course: the way it turns when the state starts, by Turn angle degrees. Empty flies straight on.",
            EnabledWhen = UsedBy("course")
        };
        yield return Number("move.angle", "Turn angle (degrees)", 90, 1, 180, 1,
            "steps, Custom only: how many degrees the unit turns at each corner. 90 is a square, 60 a hexagon, 120 a triangle. course: how far it turns to the side Turns picks.",
            data => StepsCustom(data) || CourseTurns(data));
        yield return Number("move.deviation", "Deviation (degrees)", 30, 0, 180, 5,
            "orbit: how many degrees ahead along the circle the unit aims. zigzag: degrees off the line to the player each dash.", UsedBy("orbit", "orbitLeader", "zigzag"));
        yield return Number("move.farFactor", "Far factor", 1.6, 1, 20, 0.1, "orbit: \"far\" starts at distance x this value.", UsedBy("orbit", "orbitLeader"));
        yield return Number("move.lead", "Lead (s)", 0, 0, 5, 0.05, "approach: seconds of the player's velocity the unit aims ahead (0 = at the player).", UsedBy("approach"));
        yield return Number("move.interval", "Interval (s)", 5, 0.5, 120, 0.5, "wander: seconds between two destinations.", UsedBy("wander"));
        yield return Number("move.duration", "Flight time (s)", 1, 0.1, 10, 0.1,
            "toss: seconds from where it is to its landing spot. It leaves fast and slows to a stop there.", UsedBy("toss"));
        yield return new FieldSpec("move.spin", "Spin (1 right, -1 left, 0 random)", FieldKind.Int)
        {
            Min = -1, Max = 1,
            Help = "orbit: 1 goes around clockwise, -1 counter-clockwise, 0 picks at random for each unit. arc: 1 curves right, -1 curves left, 0 tosses a coin each time the state starts. steps: 1 turns right at each corner, -1 turns left, so a square, hexagon, triangle or octagon closes. On Custom, 0 alternates left and right. Grid ignores this.",
            EnabledWhen = StepsOrOrbitSpin
        };
        yield return new FieldSpec("move.face", "Face the player (hold)", FieldKind.Bool)
        {
            DefaultBool = true, Help = "hold: the unit turns to look at the player (a turret).",
            EnabledWhen = UsedBy("hold")
        };
        yield return new FieldSpec("move.builtin", "Built-in flight (builtin)", FieldKind.Choice)
        {
            Placeholder = "(the unit type's behavior)",
            Choices = () => AiCatalog.BuiltinFlights,
            AllowEmpty = true,
            Help = "builtin: which flight of the server runs. Empty = the \"behavior\" of the unit type.",
            EnabledWhen = UsedBy("builtin")
        };
        yield return Number("move.speedMult", "Speed multiplier (builtin)", 1, 0.1, 5, 0.1,
            "builtin: multiplies the speed of the unit (1.2 = a fifth faster than the unit type says).", UsedBy("builtin"),
            MoveNote("speedMult", 1, (_, factor) => AiUnitBase.OfUnitSpeed(factor)));
        yield return new FieldSpec("move.around", "Around (orbit, wander)", FieldKind.EditableChoice)
        {
            Placeholder = "(the player, or home)",
            Choices = () => AiCatalog.AroundPlaces,
            AllowEmpty = true,
            Help = "marker:<name> (type it): around the nearest marker of that name. orbit: who the circle is around. Empty = the player; summonerSummoner = the unit that summoned its summoner. wander: the place the unit wanders around. Empty = home, where it was born. A place that is not there (no player, the summoner died, no leader): an orbit flies straight ahead, a wander goes around home.",
            EnabledWhen = UsedBy("orbit", "wander")
        };
        foreach (FieldSpec world in WorldMoveFields()) yield return world;
        yield return new FieldSpec("move.absolute", "Fixed on the map (orbit, wander)", FieldKind.Bool)
        {
            Help = "wander: off, the points move with the place the unit wanders around (the player, the summoner). On, each point is picked around the place as it is at that moment and stays where it is on the map: the unit flies to it even if the place moves away. The next point is picked around the place's new position. orbit with lock: on, the circle stays around where its center was when the state started, wherever the center goes; states like this in a row keep the center of the first one, and with Spread over (and no Goes around) the units take fixed places on the map, in the order they were summoned (Jinn's pentagon of small Flame Discs).",
            EnabledWhen = data => ModeOf(data) == "wander" || OrbitLocked(data)
        };
        yield return new FieldSpec("move.lock", "Lock to the circle", FieldKind.Bool)
        {
            Help = "orbit: stay on a fixed place of the circle and turn with the summoner, instead of chasing a point ahead.",
            EnabledWhen = UsedBy("orbit")
        };
        yield return Number("move.revolve", "Goes around (degrees/s)", 0, 0, 720, 1,
            "orbit with lock: the unit goes around by itself this many degrees per second (360 = one lap a second), whatever way the center turns. Spin picks the side (0 is clockwise here). Units that start evenly spread stay evenly spread. 0 = the place turns with the summoner's body. Gray while Lock to the circle is off.", OrbitLocked);
        yield return Number("move.revolveTo", "Turns up to (degrees/s)", 0, 0, 720, 1,
            "orbit with lock: while the circle closes the turn goes evenly from Goes around to this many degrees per second, reached at Distance: a spiral that turns faster as it closes in (Jinn's small Flame Discs). 0 = Goes around all along. Gray unless Goes around and one of the Closes in fields are above 0.", OrbitCloses);
        yield return Number("move.closeRate", "Closes in by (units/s)", 0, 0, 100, 0.05,
            "orbit with lock: the circle shrinks (or grows) toward Distance by this many units a second, instead of in Closes in over seconds. States in a row with the same number go on as one. 0 = Closes in over is used. Gray while Lock to the circle is off.", OrbitLocked);
        yield return Number("move.closeSeconds", "Closes in over (s)", 0, 0, 60, 0.5,
            "orbit with lock: the circle shrinks (or grows) evenly from where the unit is when the state starts to Distance, in this many seconds. 0 = it goes there at once. Gray while Lock to the circle is off.", OrbitLocked);
        yield return Number("move.arc", "Spread over (degrees)", 0, 0, 359, 1,
            "orbit with lock: the units the summoner made of this unit share this many degrees of the circle, evenly from end to end, in the order they go round it when the state starts, instead of keeping the gaps they had (5 units on 180 = a C, 45 degrees apart). The gap that is left is behind the center; on a circle that revolves the arc is centered where the units are. They move to their places in Closes in over (at once when it is 0). 0 = the whole circle. Jinn's small Flame Discs make their C this way. Gray while Lock to the circle is off.", OrbitLocked);
        yield return new FieldSpec("move.steady", "Even pace along the spiral", FieldKind.Bool)
        {
            Help = "orbit with lock: the unit flies the spiral from where it is to Distance at one speed, its length divided by Closes in over, instead of closing the circle and turning evenly (which is faster on the wide part). Goes around turns the place only for those seconds: it ends Goes around x Closes in over degrees round, then stays there, and the next state goes on without a stop. Kai's bubbles weave the Breathing Vortex this way. Gray while Lock to the circle is off or Closes in over is 0.",
            EnabledWhen = data => OrbitLocked(data) &&
                (Json.Num(Json.ObjOrNull(data, "move"), "closeSeconds") > 0 || Json.Num(Json.ObjOrNull(data, "move"), "closeRate") > 0)
        };
        yield return new FieldSpec("move.faceForward", "Face the way it circles", FieldKind.Bool)
        {
            Help = "orbit with lock: face along the circle, the way the center turns.",
            EnabledWhen = UsedBy("orbit")
        };
        yield return Number("move.faceOffset", "Facing offset (degrees)", 0, -360, 360, 5,
            "orbit with lock: where the unit points, in degrees clockwise from the line that goes from the center out through the unit. 0 is the default, 90: across the line, the way a clockwise circle goes. 180 points at the center, -90 across the other way and 360 straight out. With Goes around, the angle is counted from where the unit is at that moment, so it keeps the same side to the center as it circles. Gray while Lock to the circle is off or Face the way it circles is on (that one wins).",
            data => OrbitLocked(data) && !Json.Bool(Json.ObjOrNull(data, "move"), "faceForward"));
        yield return Number("move.spinRate", "Spin (degrees/s)", 0, -1440, 1440, 1,
            "How fast the body turns by itself, up to 1440. On hold, the unit stays put and spins. On a path, the body spins while it slides. On toss, it tumbles in the air. A piece of a formation spins in place on top of its place. The Turn multiplier of this state and of the unit type scale it.",
            UsedBy("hold", "path", "orbit", "toss"), _ => AiUnitBase.UnitTurn());
        yield return Number("move.spinBelow", "Spin only under health (0-1)", 0, 0, 1, 0.05,
            "The body spins only while the unit's health is at or under this fraction (0.5 = half); above it the state runs as if Spin were 0, so a hold keeps facing the way it says. 0 = it always spins. Kai turns clockwise from 50% health on this way. Gray while Spin is 0.",
            data => UsedBy("hold", "path", "orbit", "toss")(data) && Json.Num(Json.ObjOrNull(data, "move"), "spinRate") != 0);
        yield return new FieldSpec("move.facing", "Heading (hold, dash, path, toss)", FieldKind.Choice)
        {
            Placeholder = "(by the face switch)",
            Choices = () => AiCatalog.HoldFacings.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCatalog.HoldFacings.FirstOrDefault(o => o.Id == id)?.Label ?? id),
            AllowEmpty = true,
            PlainIds = true,
            Help = "hold: where the unit turns while it stays still. Empty = by the face switch above. random picks a new heading each time the state starts; a transition with \"Pointing where it wanted\" waits until the unit points there. dash: the heading locked when the state starts. Empty keeps the way it already points. away locks the direction away from the player, player locks the direction toward the player, and random locks a new heading. Entering the state again picks it again. toss: the same choices as dash, read when its summon line names no landing point. path: set, the unit slides along its points with the body held that way instead of turning toward each point (player and away follow the player, random holds the heading of the start); it replaces Spin.",
            EnabledWhen = UsedBy("hold", "dash", "path", "toss")
        };
        yield return Number("move.curve", "Curve (degrees/s)", 40, 0, 360, 5,
            "arc: how fast the heading turns while it flies, so the unit draws a circle arc (0 flies straight). Spin picks the side. A state with a summon line leaves a trail of units along the arc. 70 degrees a second at 6 units a second is an arc about 5 units wide. course: how fast it makes its one turn (0 turns at once).",
            data => ModeOf(data) == "arc" || CourseTurns(data), _ => AiUnitBase.UnitTurn());
        yield return new FieldSpec("move.keepPace", "Keep pace with the drill", FieldKind.Bool)
        {
            Help = "course: the unit flies at the speed the drill of The Dig has at that moment, so it stays beside it and stands when the drill stands. In a dungeon with no drill, and in the simulator, it uses Speed.",
            EnabledWhen = UsedBy("course")
        };
        yield return Number("move.waveAngle", "Sway (degrees)", 0, 0, 80, 1,
            "How far, to each side, the heading swings from the straight line to where it is going, so the unit flies a snake instead of a line. 0 = straight. A formation chain follows the head's path, so a swaying head makes a swaying body (the Catipede). Gray for hold, arc, steps, zigzag, builtin and dash.",
            Sways);
        yield return Number("move.wavePeriod", "Sway period (s)", 4, 0.5, 60, 0.5,
            "Seconds the sway takes to go left, right and back. Gray while Sway is 0.",
            data => Sways(data) && Json.Num(Json.ObjOrNull(data, "move"), "waveAngle") > 0.5);
        yield return Number("move.topSpeed", "Top speed (units/s)", 0, 0, 40, 0.5,
            "Replaces the unit's own top speed while this state lasts. 0 = the unit's speed. A unit the game gives speed 0 needs this to move.",
            note: _ => AiUnitBase.UnitSpeed());
        yield return Number("move.accel", "Acceleration (units/s each second)", 0, 0, 400, 1,
            "How fast the unit gains or loses speed in this state. 0 = the usual rule: 1.5 x the top speed each second (3 x on a move that slides, such as a dash or a path), at least 3. Kai's Tidal Destroyers use 40 to be at full speed in a fifth of a second.");
        yield return Number("move.turnMult", "Turn multiplier", 1, 0.1, 20, 0.1, "Multiplies how fast the unit may turn and how fast it spins (Spin degrees/s). 1 = as the unit says.",
            note: MoveNote("turnMult", 1, (_, factor) => AiUnitBase.OfUnitTurn(factor)));
        foreach (FieldSpec spec in CombatMovement()) yield return spec;
        yield return new FieldSpec("move.leavePlace", "Leaves its formation place", FieldKind.Bool)
        {
            Help = "A piece of a formation flies this move by itself while the state lasts, instead of holding its place; it goes back when a state without this begins (the Irish Setters stop to aim their lasers, the Time Ghost's hands leave its body). It works from any glued place (chain, slot, ring, points, follow); a unit in no formation ignores it."
        };
        yield return Number("move.jitter", "Dash angle random", 0, 0, 90, 1, "zigzag: the dash angle varies by up to this many degrees.", UsedBy("zigzag"));
        yield return Number("move.pause", "Pause between dashes (s)", 0, 0, 5, 0.1,
            "zigzag: it stops and faces the player between dashes. steps: extra seconds stopped at each corner after the turn. 0 means only the time the turn itself takes.",
            UsedBy("zigzag", "steps"));
        yield return new FieldSpec("move.loop", "Loop the path", FieldKind.Bool)
        {
            DefaultBool = true, Help = "path: off = stop at the last point.",
            EnabledWhen = UsedBy("path")
        };
        yield return Number("move.arriveSeconds", "Arrives in (s)", 0, 0, 60, 0.5,
            "path: the whole way, from where the unit is when the state starts to the last point, takes exactly this many seconds at an even pace, however far it is, and the unit stays there. Speed, Top speed, Acceleration and Loop the path are not read then. One point 0 0 brings it back to where it was born (Jinn's return). 0 = it flies at Speed.", UsedBy("path"));
        yield return new FieldSpec("move.frame", "Points measured from", FieldKind.Choice)
        {
            Placeholder = "(where the unit was born)",
            Choices = () => AiCatalog.PathFrames.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCatalog.PathFrames.FirstOrDefault(o => o.Id == id)?.Label ?? id),
            AllowEmpty = true,
            PlainIds = true,
            Help = "path: empty = where the unit was born, x to the right of the map and y up the map. entry = where the unit is when the state starts, x to its right and y ahead of it, so the path turns with the way it points and starts again from wherever it is each time the state starts (Kai's dash through his red circles).",
            EnabledWhen = UsedBy("path")
        };
        yield return new FieldSpec("move.points", "Path points (x y)", FieldKind.MultiText)
        {
            Help = "path: one point per line, \"x y\", relative to where the unit was born, or to where it is and the way it points when the state starts (Points measured from). The unit slides from point to point.",
            EnabledWhen = UsedBy("path"),
            Reader = ReadPathPoints,
            Writer = WritePathPoints
        };
    }
}
