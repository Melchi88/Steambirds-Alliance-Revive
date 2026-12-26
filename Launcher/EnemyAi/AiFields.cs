using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// The fields of the AI forms (JsonForm specs) and the texts of the lists. Keys are the names used in the AI files.
internal static class AiFields
{
    public static IEnumerable<FieldSpec> Info()
    {
        yield return new FieldSpec("author", "Author", FieldKind.Text) { Help = "Who made it (shown to whoever you share the file with)." };
        yield return new FieldSpec("description", "Description", FieldKind.MultiText) { Help = "What it does, in a few words." };
        yield return new FieldSpec("madeBy", "How it was made", FieldKind.Choice)
        {
            Choices = () => AiCredits.MadeBy.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCredits.LabelOf(id)),
            PlainIds = true,
            // Every file says how it was made: no empty entry that would take it out again.
            AllowEmpty = false,
            Help = "By a person, or with an AI assistant: from a person's description, converted from the original game's files, or in batch and not reviewed."
        };
        yield return new FieldSpec("basedOn", "Based on", FieldKind.Text) { Help = "What it was made from: a video, the wiki, your memory of the game." };
    }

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
            Choices = () => AiCatalog.StepShapes,
            AllowEmpty = true,
            Help = "steps: the shape the straight steps trace. Square turns 90 degrees and closes, hexagon 60, triangle 120, octagon 45. Grid turns 90 degrees left or right at random, so it stays on a lattice and wanders. Custom uses Turn angle. Empty means square. The path does not follow the player. Gray for every other movement.",
            EnabledWhen = UsedBy("steps")
        };
        yield return Number("move.speed", "Speed (fraction of top speed)", 0.7, 0, 3, 0.05,
            "1 = the unit's top speed. Most modes use it.", UsedBy("orbit", "orbitLeader", "approach", "straight", "wander", "flee", "dash", "arc", "home", "steps", "path", "zigzag", "course"),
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
            Choices = () => AiCatalog.BuiltinFlights,
            AllowEmpty = true,
            Help = "builtin: which flight of the server runs. Empty = the \"behavior\" of the unit type.",
            EnabledWhen = UsedBy("builtin")
        };
        yield return Number("move.speedMult", "Speed multiplier (builtin)", 1, 0.1, 5, 0.1,
            "builtin: multiplies the speed of the unit (1.2 = a fifth faster than the unit type says).", UsedBy("builtin"),
            MoveNote("speedMult", 1, (_, factor) => AiUnitBase.OfUnitSpeed(factor)));
        yield return new FieldSpec("move.around", "Around (orbit, wander)", FieldKind.Choice)
        {
            Choices = () => AiCatalog.AroundPlaces,
            AllowEmpty = true,
            Help = "orbit: who the circle is around. Empty = the player; summonerSummoner = the unit that summoned its summoner. wander: the place the unit wanders around. Empty = home, where it was born. A place that is not there (no player, the summoner died, no leader): an orbit flies straight ahead, a wander goes around home.",
            EnabledWhen = UsedBy("orbit", "wander")
        };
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
        yield return Number("move.spinRate", "Spin (degrees/s)", 0, -1440, 1440, 1,
            "How fast the body turns by itself, up to 1440. On hold, the unit stays put and spins. On a path, the body spins while it slides. On toss, it tumbles in the air. A piece of a formation spins in place on top of its place. The Turn multiplier of this state and of the unit type scale it.",
            UsedBy("hold", "path", "orbit", "toss"), _ => AiUnitBase.UnitTurn());
        yield return Number("move.spinBelow", "Spin only under health (0-1)", 0, 0, 1, 0.05,
            "The body spins only while the unit's health is at or under this fraction (0.5 = half); above it the state runs as if Spin were 0, so a hold keeps facing the way it says. 0 = it always spins. Kai turns clockwise from 50% health on this way. Gray while Spin is 0.",
            data => UsedBy("hold", "path", "orbit", "toss")(data) && Json.Num(Json.ObjOrNull(data, "move"), "spinRate") != 0);
        yield return new FieldSpec("move.facing", "Heading (hold, dash, path, toss)", FieldKind.Choice)
        {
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

    // How a behavior shoots, and what happens on contact. The Weapons section of the editor.
    public static IEnumerable<FieldSpec> Weapons()
    {
        yield return new FieldSpec("fire.enabled", "Shoots", FieldKind.Bool) { DefaultBool = true, Help = "Off = the unit does not shoot in this state. The other weapon fields stay gray." };
        yield return new FieldSpec("fire.always", "Always shoots (no player in range needed)", FieldKind.Bool)
        {
            Help = "On = the unit shoots all the time, whether or not a player is in range, or anywhere at all. With a player it still aims at them; with none, or with the player outside a gun's arc, the shot leaves along the gun mount. Shooting range is not read, so it turns gray. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.guns", "Weapons (mounts)", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            Help = "The gun mounts of the unit in the simulator. Checked = shoots in this state. All checked = every mount of the unit. Click a name to see its data.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.oneAtATime", "One gun at a time", FieldKind.Bool)
        {
            Help = "On = the guns take turns instead of shooting together, in the order of the list: one gun fires its burst, and the next one starts only while that one is cooling down. Never two at once. A gun still cooling down, or whose arc or range the player is out of, passes its turn. With a single gun it changes nothing.",
            EnabledWhen = FireOn
        };
        yield return Number("fire.turnSeconds", "Longest turn of a gun (s)", 0, 0, 600, 0.5,
            "With One gun at a time. 0 = a gun keeps the turn for its whole burst; a gun that never cools down (an endless stream) keeps it 3 seconds. Another number also cuts a longer burst short: that gun goes into its cooldown and the next one starts.",
            TurnsOn);
        yield return new FieldSpec("fire.sweep", "Sweep (guns start on their offsets)", FieldKind.Bool)
        {
            Help = "On = each gun also waits its own start offset (the game's delay of that mount) after the state begins. A ring of mounts made to fire one after another then sweeps round instead of going off all at once. Guns with no offset are not held back.",
            EnabledWhen = FireOn
        };
        yield return Number("fire.rateMult", "Fire rate multiplier", 1, 0, 20, 0.1, "2 = twice as often.", FireOn);
        yield return Number("fire.range", "Shooting range", 0, 0, 500, 1,
            "Distance at which the unit starts to shoot. 0 = the range of the gun. Gray while Always shoots is on (it shoots at any distance) and while Shoots is off.",
            RangeUsed);
        yield return new FieldSpec("fire.aimLead", "Aim lead", FieldKind.OptionalNumber)
        {
            Help = "How far ahead of a moving player the unit aims (0 = at the player). Empty = the value of the unit type.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.reload", "Reload the guns when the state starts", FieldKind.Bool)
        {
            Help = "On = when this state starts, the guns it fires start over, even a gun still waiting out its cooldown. Many boss guns have a cooldown of 100000 seconds in the game data, so without this they fire one burst per fight. A gun that follows another one (syncTo) waits its sync offset first, as when the unit wakes. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.burst", "Shots per burst", FieldKind.Int)
        {
            Min = 0, Max = 1000,
            Help = "Greater than 0 = how many shots the guns picked below fire before their cooldown, instead of the gun's own burst. A gun that fires three waves and then waits 2 seconds fires one wave every 2 seconds with 1. The bullets of each shot stay as the game has them. 0 = the gun's own burst.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.burstGuns", "Guns with that burst", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            Help = "The gun mounts that fire that many shots. All checked = every gun the state fires. Gray while that number is 0.",
            EnabledWhen = BurstUsed
        };

        yield return new FieldSpec("fire.harmlessGuns", "Harmless guns it fires as plain shots", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            EmptyMeansNone = true,
            Help = "Harmless mounts (damage 0 in the game data, which never shoot otherwise) this state fires as ordinary shots, whatever is checked in Weapons: warnings and markers the game draws, such as the seven red circles of Kai's kaijuricochet. They follow Always shoots and Shooting range like any gun and hurt no one. None checked = none. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.tracerGuns", "Harmless guns it fires too", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            EmptyMeansNone = true,
            Help = "Harmless mounts (damage 0 in the game data, which never shoot otherwise) this state fires too, whatever is checked in Weapons: a line of dots from the unit to the player it looks at. Each dot follows that player, so it cannot be dodged, and goes away when it reaches them. It fires only at a player inside Shooting range and the gun's arc, even with Always shoots on. None checked = none. The green dots of Kai's Timed Bomb. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };

        yield return FieldSpec.Header("Contact");
        yield return Number("contact.explodeRadius", "Explodes within", 0, 0, 50, 0.1,
            "The unit blows up (no XP, no loot) when the player gets this close. 0 = never. For a unit type that attacks another unit (map editor, Units tab), \"the player\" of this AI is that unit.");
        yield return Number("contact.pilotRadius", "Also near a pilot", 0, 0, 50, 0.1,
            "Only for a unit that attacks another unit: a pilot this close sets it off too, without hurting anybody. 0 = pilots do not.");
    }

    // What a state summons while it has one summon line: the line is kept in the state's own "summon..." fields. A state with more
    // lines keeps them in its "summons" list (SummonLine).
    public static IEnumerable<FieldSpec> Summons(Func<string> summonUnit, Func<FormationFile?> formation)
    {
        yield return new FieldSpec("summon", "Unit", FieldKind.UnitTree)
        {
            OnChanged = (_, _, _) => { },
            Help = "The unit this state calls. The list is the same as the Enemy AI unit picker: dungeons, world biomes, generic types, and units with no origin. Empty = no summons."
        };
        yield return new FieldSpec("summonAi", "AI", FieldKind.Choice)
        {
            Choices = () => UnitLists.Applicable(summonUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(summonUnit(), id),
            Help = "AI the summoned units run. The list is the AIs made for this unit, then the generic ones. Empty = the AI of the unit type. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
        yield return new FieldSpec("summonRole", "Role", FieldKind.EditableChoice)
        {
            Choices = UnitLists.Roles,
            Help = "Role name, so a summonsAtMost condition or a formation link can count only this kind. The list is the roles used by formations; you can type a new one. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
        yield return new FieldSpec("summonPlace", "Place", FieldKind.EditableChoice)
        {
            Choices = () => UnitLists.Places(formation()),
            ChoiceLabel = PlaceLabel,
            PlainIds = true,
            Writer = WritePlace,
            DropDownWidth = 520,
            Help = "Where the units appear. Each place says what it does next to its name. random spreads them anywhere inside a circle of radius Summon distance; near gathers them close to the summoner; ring puts them on fixed slots of that circle, one for each At most alive (the ring fills up and a freed slot is filled again); here puts them on the summoner, facing up the map, so a fixed gun keeps its pattern. A formation point is point:formation/id and sits there (x to the right, y in front of this unit). Empty = behind. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
        yield return Number("summonDistance", "Summon distance", 5, 0, 80, 0.5,
            "How far from the summoner they appear: the radius of the circle for random, near and ring. 0 = 5 (near: 0 puts them on the summoner). Gray for here and the places of a formation, which ignore it, and when this line summons nothing.",
            SummonDistance);
        yield return Number("summonAngle", "Summon angle", 0, -360, 360, 5, AngleHelp, data => SummonLive(data) && AiSummonEntry.IsRing(SummonPlaceOf(data)));
        yield return FacingField("summonFacing", SummonLive);
        yield return Number("summonTurn", "Turn", 0, -360, 360, 5, TurnHelp, data => SummonLive(data) && FacingUsesTurn(Json.Str(data, "summonFacing")));
        yield return new FieldSpec("summonCount", "Amount each time", FieldKind.Int)
        {
            Min = 0, Max = 30, Default = 1,
            Help = "How many units appear each time. 0 summons nothing, and the other fields of this line stay gray. 1 to 30 summon that many."
        };
        yield return new FieldSpec("summonOn", "Summon when", FieldKind.Choice)
        {
            Choices = () => new[] { "timer", "corner" },
            ChoiceLabel = id => id == "corner" ? L.T("At each corner") : L.T("On a timer"),
            AllowEmpty = true,
            Help = "timer (or empty): when the state starts, then again every \"Again every\" seconds. corner: once each time a Walk a shape movement finishes a straight step. The Zookeeper's mine uses corner. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
        yield return Number("summonEvery", "Again every (s)", 0, 0, 600, 0.5,
            "0 = only when the state starts. Otherwise it summons again every this many seconds while the state lasts. Leaving the state and coming back starts this time over, unless Keep the timer when the state is left is on. Gray for a corner summon, which ignores this, and when this line summons nothing.",
            SummonRepeats);
        yield return new FieldSpec("summonKeepTimer", "Keep the timer when the state is left", FieldKind.Bool)
        {
            Help = "On: leaving this state and coming back does not summon at once and does not start the timer over. The time until the next summon is kept, and time spent outside the state still counts. The line summons once when that time runs out, then the timer starts again. The first time the state starts, it still summons at once. With Again every at 0, it summons only that first time. Off: every time the state starts, the line summons at once and the timer starts over. Gray for a corner summon, which has no timer, and when this line summons nothing.",
            EnabledWhen = SummonRepeats
        };
        yield return new FieldSpec("summonMax", "At most alive", FieldKind.Int)
        {
            Min = 0, Max = 100,
            Help = "No new summons of this line while this many of them are alive. 0 = no limit. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
    }

    // One line of a state's "summons" list. The keys are the ones the Formation tab wrote (unit, ai, role, place, count, every,
    // keepTimer, timer, max, distance, angle, on), and every change writes the whole line the way it did (NormalizeSummonLine), so a line looks the same
    // whichever tab edited it last.
    public static IEnumerable<FieldSpec> SummonLine(Func<string> lineUnit, Func<FormationFile?> formation)
    {
        yield return new FieldSpec("unit", "Unit", FieldKind.UnitTree)
        {
            Writer = (data, value) => data["unit"] = value,
            Help = "The unit this line creates. Empty summons nothing (unless the place is a summoned piece of the formation, which names it). The list is the same as the Enemy AI unit picker."
        };
        yield return new FieldSpec("ai", "AI", FieldKind.Choice)
        {
            Choices = () => UnitLists.Applicable(lineUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(lineUnit(), id),
            Writer = (data, value) => data["ai"] = value,
            Help = "AI the summoned units run. The list is the AIs made for this unit, then the generic ones. Empty = the AI of the unit type. Gray when this line summons nothing.",
            EnabledWhen = LineLive
        };
        yield return new FieldSpec("role", "Role", FieldKind.EditableChoice)
        {
            Choices = UnitLists.Roles,
            Writer = (data, value) => data["role"] = value,
            Help = "Role name, so a summonsAtMost condition or a formation link can count only this kind. The list is the roles used by formations; you can type a new one. Gray when this line summons nothing.",
            EnabledWhen = LineLive
        };
        yield return new FieldSpec("place", "Place", FieldKind.EditableChoice)
        {
            Choices = () => UnitLists.Places(formation()),
            ChoiceLabel = PlaceLabel,
            PlainIds = true,
            Writer = (data, value) =>
            {
                string id = PlaceIdOf(value);
                data["place"] = id.Length == 0 ? "behind" : id;
            },
            OnChanged = (data, _, value) => FillFromMember(data, PlaceIdOf(value), formation()),
            DropDownWidth = 520,
            Help = "Where the units appear. random spreads them anywhere inside a circle of radius Summon distance; near gathers them close to the summoner; ring puts them on fixed slots of that circle, one for each At most alive (the ring fills up and a freed slot is filled again); here puts them on the summoner, facing up the map. A formation point is point:formation/id. member:id puts them in the places of a summoned piece of the AI's formation, and fills an empty unit, AI and role from that piece. Empty = behind.",
            EnabledWhen = data => LineCount(data) > 0
        };
        yield return new FieldSpec("to", "Lands at (thrown units)", FieldKind.EditableChoice)
        {
            Choices = () => UnitLists.Places(formation()).Where(id => id.StartsWith("point:", StringComparison.OrdinalIgnoreCase)),
            ChoiceLabel = PlaceLabel,
            PlainIds = true,
            Writer = (data, value) => WritePlaceTo(data, "to", value),
            DropDownWidth = 520,
            Help = "For units that move with Thrown to a spot: the formation point they land on, measured from this unit as it is when it summons (x to the right, y in front). Place is where they leave from. Empty = no landing point: they fly the Distance of their own movement.",
            EnabledWhen = LineLive
        };
        yield return Number("distance", "Summon distance", 5, 0, 80, 0.5,
            "How far from the summoner they appear: the radius of the circle for random, near and ring. 0 = 5 (near: 0 puts them on the summoner). Gray for here, the formation points and pieces, which ignore it, and when this line summons nothing.",
            data => LineLive(data) && LineSpreads(data));
        yield return Number("angle", "Summon angle", 0, -360, 360, 5, AngleHelp, data => LineLive(data) && AiSummonEntry.IsRing(LinePlaceOf(data)));
        yield return new FieldSpec("relative", "Angle from the unit's nose", FieldKind.Bool)
        {
            Help = "ring only. On: Summon angle counts from the way the unit points instead of from the top of the map, so the slots turn with it (the mines SN-Z drops at its shoulders). Off: the angle is on the map. Gray for the other places and when this line summons nothing.",
            EnabledWhen = data => LineLive(data) && AiSummonEntry.IsRing(LinePlaceOf(data))
        };
        yield return Number("gap", "Fan gap (degrees)", 0, 0, 180, 5,
            "Degrees between two units of one summon that fan out on a side of the summoner (in front of the summoner, behind it, on its left or on its right), spread evenly around that side. 0 = 40. Four at 60 make a half circle. Gray for the other places and when this line summons nothing.",
            data => LineLive(data) && LinePlaceOf(data) is "front" or "behind" or "left" or "right");
        yield return FacingField("facing", LineLive);
        yield return Number("turn", "Turn", 0, -360, 360, 5, TurnHelp, data => LineLive(data) && FacingUsesTurn(Json.Str(data, "facing")));
        yield return new FieldSpec("count", "Amount each time", FieldKind.Int)
        {
            Min = 0, Max = 30, Default = 1,
            Help = "How many units appear each time. 0 summons nothing, and the other fields of this line stay gray. 1 to 30 summon that many."
        };
        yield return new FieldSpec("on", "Summon when", FieldKind.Choice)
        {
            Choices = () => new[] { "timer", "corner" },
            ChoiceLabel = id => id == "corner" ? L.T("At each corner") : L.T("On a timer"),
            PlainIds = true,
            AllowEmpty = false,
            Reader = data => Json.Str(data, "on").Equals("corner", StringComparison.OrdinalIgnoreCase) ? "corner" : "timer",
            Writer = (data, value) =>
            {
                if (value == "corner") data["on"] = "corner";
                else data.Remove("on");
            },
            Help = "On a timer: when the state starts, then again every \"Again every\" seconds. At each corner: once each time a Walk a shape movement finishes a straight step. Gray when this line summons nothing.",
            EnabledWhen = LineLive
        };
        yield return Number("every", "Again every (s)", 0, 0, 600, 0.5,
            "0 = only when the state starts. Otherwise it summons again every this many seconds while the state lasts. Leaving the state and coming back starts this time over, unless Keep the timer when the state is left is on. Gray for a corner summon, which ignores this, and when this line summons nothing.",
            LineRepeats);
        yield return new FieldSpec("keepTimer", "Keep the timer when the state is left", FieldKind.Bool)
        {
            Help = "On: leaving this state and coming back does not summon at once and does not start the timer over. The time until the next summon is kept, and time spent outside the state still counts. The line summons once when that time runs out, then the timer starts again. The first time the state starts, it still summons at once. With Again every at 0, it summons only that first time. Off: every time the state starts, the line summons at once and the timer starts over. Gray for a corner summon, which has no timer, and when this line summons nothing.",
            EnabledWhen = LineRepeats
        };
        yield return new FieldSpec("timer", "Shared timer", FieldKind.Text)
        {
            Help = "A name of your choice. Lines in different states with the same name share one timer: Again every keeps counting while the unit goes from state to state, and only the first of those states to start summons at once. Write the same line in each state. Empty = this line has its own timer. Keep the timer when the state is left is not read when this is filled.",
            EnabledWhen = LineRepeats
        };
        yield return Number("delay", "First summon after (s)", 0, 0, 600, 0.5,
            "Seconds after the state starts before this line first summons, instead of at once (0 = at once). Each time the state starts the wait starts over. With a Shared timer name the wait is that timer's: lines with the same name in the states that follow (and no delay of their own) summon when it runs out, whichever of those states the unit is in. Gray for a corner summon and when this line summons nothing.",
            LineRepeats);
        yield return new FieldSpec("afterGone", "Count Again every from the last one gone", FieldKind.Bool)
        {
            Help = "On: Again every starts counting only when no unit of this line (its unit and role) is alive any more, so the line summons again that many seconds after the last of its units dies, blows up or vanishes. While one lives, nothing is summoned. Off: Again every counts from the last summon. Needs Again every above 0. Gray for a corner summon and when this line summons nothing.",
            EnabledWhen = LineRepeats
        };
        yield return new FieldSpec("max", "At most alive", FieldKind.Int)
        {
            Min = 0, Max = 100,
            Help = "No new summons of this line while this many of them are alive. 0 = no limit. Gray when this line summons nothing.",
            EnabledWhen = LineLive
        };
        yield return Number("arcFrom", "Player side from (degrees)", 0, -180, 180, 5,
            "The line only summons while the nearest player is between Player side from and Player side to, measured from the unit's nose, clockwise: 0 is ahead, 90 is its right, -90 is its left. From above to wraps behind it. Both 0 = any side. A line that is due waits until the player is there. Gray when this line summons nothing.", LineLive);
        yield return Number("arcTo", "Player side to (degrees)", 0, -180, 180, 5,
            "The other end of Player side from. Gray when this line summons nothing.", LineLive);
        yield return Number("within", "Only with the player within", 0, 0, 200, 1,
            "The line only summons while the nearest player is this close. 0 = any distance. A line that is due waits until one is. Gray when this line summons nothing.", LineLive);
    }

    // The look a state turns on: an effect, homing bullets. The Look section of the editor.
    public static IEnumerable<FieldSpec> Look()
    {
        yield return new FieldSpec("effect", "Visual effect from here on", FieldKind.Effect)
        {
            EmptyText = "(keeps the one it has)",
            Catalog = AssetCatalog.StateEffects,
            Help = "A client effect (statefulEffects, e.g. detectionZone_1) the unit shows from this state on. Click it to see a picture of each one. Empty = keeps the one it has. none = takes off the one it wears."
        };
        yield return new FieldSpec("effect2", "Second visual effect", FieldKind.Effect)
        {
            EmptyText = "(keeps the one it has)",
            Help = "A second client effect, shown together with the first one and with a shield's look: the game has two slots per unit. Empty = keeps the one it has."
        };
        yield return new FieldSpec("clearEffect", "Takes the effect off", FieldKind.Bool)
        {
            Help = "On = this state takes off the visual effects the unit has from an earlier state, the second one too. Gray while Visual effect from here on names one.",
            EnabledWhen = data => Json.Str(data, "effect").Length == 0
        };
        yield return new FieldSpec("warning", "Warning effect", FieldKind.EditableChoice)
        {
            Choices = () => WarningCircles.Select(c => c.Id),
            ChoiceLabel = WarningLabel,
            PlainIds = true,
            Writer = (data, value) => WritePlaceTo(data, "warning", value),
            DropDownWidth = 480,
            Help = "A short effect of the game (instantEffects) played on the unit when the state starts, and again while it lasts. The list has the striped red circles that warn of a blast; you can type another name. It is only a picture: put it on the state before the one that blows up. Empty = none."
        };
        yield return Number("warningEvery", "Warning again every (s)", 1, 0, 60, 0.05,
            "Seconds between two plays. The red circles last 1 second, so 1 or a little less keeps them on. 0 = only when the state starts. Gray while Warning effect is empty or it plays at each corner.",
            data => WarningUsed(data) && Json.Str(data, "warningOn").Length == 0);
        yield return new FieldSpec("warningOn", "Warning plays again", FieldKind.Choice)
        {
            Choices = () => AiCatalog.WarningTimes.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCatalog.WarningTimes.FirstOrDefault(o => o.Id == id)?.Label ?? id),
            AllowEmpty = true,
            PlainIds = true,
            Help = "Empty = every Warning again every seconds. corner = each time the move reaches a corner instead: a path reaches one of its points, a zigzag dash ends or a steps move ends a straight step (Kai's booster sound at each red circle). It always plays when the state starts. Gray while Warning effect is empty.",
            EnabledWhen = WarningUsed
        };
        yield return new FieldSpec("homing", "Homing bullets", FieldKind.Choice)
        {
            Choices = () => new[] { "on", "off" },
            AllowEmpty = true,
            Help = "on / off: turns the homing bullets on or off from this state on. Empty = keeps what the unit has."
        };
        yield return new FieldSpec("trail", "Engine trail", FieldKind.Choice)
        {
            Choices = () => new[] { SteambirdsShared.EngineTrails.DarkSmoke, SteambirdsShared.EngineTrails.DarkSmokeSlow },
            ChoiceLabel = id => id == SteambirdsShared.EngineTrails.DarkSmokeSlow ? L.T("Slow engine smoke") : L.T("Engine smoke"),
            AllowEmpty = true,
            EmptyText = "(none)",
            Help = "The engine plume the unit leaves while this state lasts (the purple trail of a dash). Engine smoke is the one on the Rhino. Slow engine smoke is the softer one. Empty plays nothing. Any unit can use either, including one the game does not give smoke of its own. The line under this field says what smoke the open unit already has. It needs Steambirds Quieter 1.35.0 in the game.",
            Note = _ => AiUnitBase.EngineSmokeText()
        };
    }

    // The striped red circles of the game's instantEffects that warn of a blast, and how far each one reaches (the game's own pictures,
    // measured). Any other name can be typed.
    private static readonly (string Id, string Radius)[] WarningCircles =
    {
        ("dangerCircle_1", "3"), ("dangerCircle_2", "6"), ("dangerCircle_2_1", "6.6"), ("dangerCircle_3", "9"),
        ("dangerRect_1", ""), ("dangerRect_2", ""), ("dangerRect_3", ""),
        ("enemyDashMild", ""), ("enemyDashMedium", ""), ("enemyDashHot", ""), ("enemyDashDeadly", "")
    };

    private static string WarningLabel(string id)
    {
        foreach ((string circle, string radius) in WarningCircles)
        {
            if (circle != id) continue;
            if (id.StartsWith("dangerCircle", StringComparison.Ordinal)) return id + "  (" + L.F("Striped red circle that reaches {0} units", radius) + ")";
            if (id.StartsWith("dangerRect", StringComparison.Ordinal)) return id + "  (" + L.T("Red rectangle ahead of the unit") + ")";
            return id + "  (" + L.T("Booster sound of a sudden dash or turn, no picture") + ")";
        }
        return id;
    }

    private static bool WarningUsed(JsonObject data) => Json.Str(data, "warning").Length > 0;

    // What happens to the summons when the unit dies. It belongs to the whole AI (the file's top level), not to one state, so the
    // Summons tab shows it in a form of its own bound to the AI.
    public static IEnumerable<FieldSpec> SummonsOfTheAi(Func<IEnumerable<string>> stateIds)
    {
        yield return new FieldSpec("downedState", "Shot down: goes to state", FieldKind.Choice)
        {
            Choices = stateIds,
            AllowEmpty = true,
            EmptyText = "(it dies)",
            PlainIds = true,
            Help = "The state the unit goes to instead of dying, the first time its health runs out (shot down, not blown up). Its health bar stays empty, Lives only stops counting and it never fires the guns of Guns fired on death any more. Give that state a shield, or the next hit kills it. The players get no XP and no loot for it. Empty = it dies. Kai's Timed Bombs follow the player this way."
        };
        yield return new FieldSpec("deathGuns", "Guns fired on death", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            EmptyMeansNone = true,
            Help = "The gun mounts the unit fires as it dies (shot down, blown up, out of time or killed with its leader), one shot each, wherever it is. The unit stays a fraction of a second with no health left, fires them and goes; a gun that follows another one (syncTo) waits its sync offset. Uncheck them in the states' Weapons if they should only fire then. None checked = it fires nothing when it dies. Kai's Timed Bombs explode this way."
        };
        yield return new FieldSpec("deathBark", "Speech on death (bark key)", FieldKind.Text)
        {
            Help = "Key of a speech line of the client, said as the unit dies (shot down, blown up, out of time or killed with its leader; not when it only vanishes). It shows in the dialogue box at the bottom right of the screen and in the chat, to the players who had the unit near them. Kai says kaijuDEATH, \"Shield test complete. Analyzing Data...\". Empty = nothing."
        };
        yield return new FieldSpec("deathBarkPortrait", "Portrait of that speech", FieldKind.Text)
        {
            Help = "The face beside the line and the name over it: a portrait key of the client, such as kaiju (Commander Kai), sergeant or bosscat. Empty = no face, with the unit's own name. Gray while Speech on death is empty.",
            EnabledWhen = data => Json.Str(data, "deathBark").Length > 0
        };
        yield return new FieldSpec("explodeOnDespawn", "Blows up when its summoner sends it away", FieldKind.Bool)
        {
            Help = "On = when a state of the unit that summoned it sends its summons away (Its summons vanish), this unit blows up instead of vanishing: the explosion only, with no XP, no loot, none of the Guns fired on death and none of the units of When it dies. Kai's spear missiles blow up this way when its triangle phase starts. Off = it vanishes without a sound."
        };
        yield return new FieldSpec("killSummonsOnDeath", "Kill all summons when the leader dies", FieldKind.Bool)
        {
            Help = "On = when the unit that runs this AI dies, every unit it summoned (from any state, formation pieces it summoned too) dies a moment later. They blow up: no XP and no loot. Off = they stay and keep fighting."
        };
        yield return Number("killSummonsAfter", "Summons die after (s)", 0, 0, 600, 0.5,
            "Seconds between the leader's death and the death of its summons. 0 = at once. Gray while Kill all summons when the leader dies is off.",
            data => Json.Bool(data, "killSummonsOnDeath"));
        yield return Number("killSummonsAfterMax", "Summons die up to (s)", 0, 0, 600, 0.5,
            "Larger than Summons die after = each summon dies at its own random time between the two, so they do not all go at once (the Slave Driver's workers: 0.5 to 1.5). 0 = all of them after the same time.",
            data => Json.Bool(data, "killSummonsOnDeath"));
        yield return new FieldSpec("comesAlone", "Comes alone in the open world", FieldKind.Bool)
        {
            Help = "On = the open world places this unit without the rest of its group, because the AI summons its own escorts (the Slave Driver and its 16 workers). A group whose amounts you set on Server > World map keeps them."
        };
    }

    // The unit as a whole (the file's top level, every state): when it starts shooting, how long it lives and whether a dungeon room
    // waits for it. Empty or off leaves the unit type's own setting.
    public static IEnumerable<FieldSpec> UnitOfTheAi()
    {
        yield return new FieldSpec("firstShotDelay", "Delay of the first shot (s)", FieldKind.OptionalNumber)
        {
            Min = 0, Max = 600, Increment = 0.1,
            Help = "Seconds the unit waits before its first shot after it wakes up. Empty = the unit type's own delay (1.5 s unless the map or enemies.json says otherwise). 0 = it shoots at once: the shooter that a bomb leaves where it died needs 0."
        };
        yield return Number("durationSeconds", "Lives only (s)", 0, 0, 3600, 0.5,
            "The unit blows up by itself this many seconds after it wakes up: no XP and no loot, and it still leaves the units of When it dies. 0 = it lives until it is shot down.");
        yield return new FieldSpec("loopEffect", "Repeated effect", FieldKind.EditableChoice)
        {
            Choices = () => new[] { "explosionSmallMuted" },
            PlainIds = true,
            Writer = (data, value) => WritePlaceTo(data, "loopEffect", value),
            Help = "A short effect of the game (instantEffects) played on the unit when it wakes up and again and again while it lives, in every state and together with the states' own Warning effect. explosionSmallMuted is a small burst of fire with no sound of its own: the jet of Kai's spear missiles. You can type another name. Empty = none."
        };
        yield return Number("loopEffectEvery", "Repeated effect every (s)", 1, 0.1, 60, 0.05,
            "Seconds between two plays of the repeated effect, counted from the moment the unit wakes up: a change of state does not start it over. Gray while Repeated effect is empty.",
            data => Json.Str(data, "loopEffect").Length > 0);
        yield return Number("loopEffectX", "Repeated effect to the right", 0, -30, 30, 0.05,
            "Where on the unit the repeated effect plays: units to its right of the center (negative = left). It turns with the unit. Gray while Repeated effect is empty.",
            data => Json.Str(data, "loopEffect").Length > 0);
        yield return Number("loopEffectY", "Repeated effect in front", 0, -30, 30, 0.05,
            "Where on the unit the repeated effect plays: units in front of the center (negative = behind). Kai's spear missile has its engine at -1.55. It turns with the unit. Gray while Repeated effect is empty.",
            data => Json.Str(data, "loopEffect").Length > 0);
        yield return Number("homeLimit", "Stays near home (units)", 0, 0, 500, 1,
            "The unit never goes farther than this from where it was born, along the map's x or y: a square twice this wide around that point, in every state, whatever it chases and whatever pushes it. For an event boss on the arena painted under it (Jinn: 20 keeps him on his 48-unit arena). The open world's limits and a dungeon room still hold it too. 0 = no limit of its own.");
        yield return new FieldSpec("excludeFromRoomClear", "Does not count to clear the room", FieldKind.Bool)
        {
            Help = "On = a dungeon room never waits for this unit: the room is cleared, and its next wave comes, while it is still alive. For the shooter that a bomb leaves where it died, or a decoy. Map scripts still count it in its group."
        };
    }

    // One line of "deathSummons": a unit left where the unit that runs this AI dies.
    public static IEnumerable<FieldSpec> DeathSummon(Func<string> lineUnit)
    {
        yield return new FieldSpec("unit", "Unit", FieldKind.UnitTree)
        {
            OnChanged = (_, _, _) => { },
            Help = "The unit left where this one dies. The list is the same as the Enemy AI unit picker. The Bomb Factory's ring of bullets is the invisible bombbarrelboom. Empty = this line leaves nothing."
        };
        yield return new FieldSpec("ai", "AI", FieldKind.Choice)
        {
            Choices = () => UnitLists.Applicable(lineUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(lineUnit(), id),
            Help = "AI the unit left behind runs. The list is the AIs made for this unit, then the generic ones. Empty = the AI of the unit type (a plain game unit chases). For a ring of bullets pick an AI that stands still, shoots at once and lives a moment. Gray when this line leaves nothing.",
            EnabledWhen = DeathLineLive
        };
        yield return new FieldSpec("place", "Place", FieldKind.EditableChoice)
        {
            Choices = () => AiCatalog.SummonPlaces.Select(o => o.Id),
            ChoiceLabel = PlaceLabel,
            PlainIds = true,
            Writer = (data, value) => WritePlaceTo(data, "place", value),
            DropDownWidth = 520,
            Help = "Where the units appear, around the spot where this unit died. Empty = here: on the spot, facing up the map, so a fixed gun keeps its pattern. Gray when this line leaves nothing.",
            EnabledWhen = DeathLineLive
        };
        yield return Number("distance", "Summon distance", 5, 0, 80, 0.5,
            "How far from the spot they appear: the radius of the circle for random, near and ring. 0 = 5 (near: 0 puts them on the spot). Gray for here, which ignores it, and when this line leaves nothing.",
            data => DeathLineLive(data) && !AiSummonEntry.IsHere(DeathPlaceOf(data)));
        yield return Number("angle", "Summon angle", 0, -360, 360, 5, AngleHelp, data => DeathLineLive(data) && AiSummonEntry.IsRing(DeathPlaceOf(data)));
        yield return FacingField("facing", DeathLineLive);
        yield return Number("turn", "Turn", 0, -360, 360, 5, TurnHelp, data => DeathLineLive(data) && FacingUsesTurn(Json.Str(data, "facing")));
        yield return new FieldSpec("count", "Amount", FieldKind.Int)
        {
            Min = 0, Max = 30, Default = 1,
            Help = "How many units this line leaves. 0 leaves nothing, and the other fields of this line stay gray."
        };
    }

    // The shield of a state. The look is the same list the formation editor uses.
    public static IEnumerable<FieldSpec> Shield()
    {
        yield return new FieldSpec("shield", "Shield", FieldKind.Bool) { Help = "The unit ignores all damage while the shield is up." };
        yield return Number("shieldSeconds", "Shield lasts (s)", 0, 0, 600, 0.5,
            "0 = the whole time the unit is in this state. Gray while Shield is off.", ShieldOn);
        yield return new FieldSpec("shieldEffect", "Shield look", FieldKind.Effect)
        {
            EmptyText = "(no bubble)",
            Help = "A client effect shown while the shield is up. Click it to see a picture of each one. Empty = no bubble, the unit still takes no damage. tankShield is the player tank's bubble: leave it for that plane. Gray while Shield is off.",
            EnabledWhen = ShieldOn
        };
    }

    public static IEnumerable<FieldSpec> BrainInfo(Func<IEnumerable<string>> stateIds, Func<IEnumerable<string>> formationIds)
    {
        foreach (FieldSpec spec in Info()) yield return spec;
        yield return new FieldSpec("ready", "Finished", FieldKind.Bool)
        {
            DefaultBool = true,
            Help = "On: the open world may spawn the unit when it only spawns finished units (Server > Open world)."
        };
        yield return new FieldSpec("units", "Made for (units)", FieldKind.StringList)
        {
            Help = "Names of the game units this AI was made for (the \"template\" of the unit type, such as swarmboss). The AI is offered only to them. Ignored for an AI in the generic folder: it works for any unit."
        };
        yield return new FieldSpec("initial", "First state", FieldKind.Choice)
        {
            Choices = stateIds,
            AllowEmpty = false,
            Help = "The state the unit is in when it is born."
        };
        yield return new FieldSpec("formation", "Formation", FieldKind.Choice)
        {
            Choices = formationIds,
            AllowEmpty = true,
            PlainIds = true,
            Help = "The formation this AI brings when its unit is the leader (a file of the Formation tab). A map or the open world can still pick another formation for the unit. Its summoned pieces are places a summon line can fill (member:<id>). Empty = none."
        };
    }

    public static IEnumerable<FieldSpec> State(Func<string> becomesUnit, Func<string> becomesAiId)
    {
        yield return new FieldSpec("id", "State name", FieldKind.Text) { Help = "Name of the state. Transitions and the \"first state\" refer to it. F2 in the list of states renames it too." };
        yield return FieldSpec.Header("When it starts");
        yield return new FieldSpec("message", "Chat message", FieldKind.Text) { Help = "Shown in the chat when the state starts." };
        yield return new FieldSpec("bark", "Speech (bark key)", FieldKind.Text) { Help = "Key of a speech line of the client, said by the unit when the state starts." };
        yield return new FieldSpec("barkBy", "Said by", FieldKind.UnitTree)
        {
            OnChanged = (_, _, _) => { },
            Help = "Who says the line of Speech: another live unit that the unit's summoner summoned, by its unit name. The chat shows that unit's name and the bubble is over it. Kai's orbs have the Shielded Sphere (kaijubigbubble2) say \"Damage detected.\" as each one gets back. Empty = the unit itself. With no such unit alive, nothing is said. Gray while Speech is empty.",
            EnabledWhen = data => Json.Str(data, "bark").Length > 0
        };
        yield return new FieldSpec("emote", "Icon over the head", FieldKind.Choice)
        {
            Choices = () => AiCatalog.Emotes.Select(o => o.Id),
            ChoiceLabel = EmoteLabel,
            PlainIds = true,
            Writer = (data, value) => WritePlaceTo(data, "emote", value),
            // The picture the game draws (exported from the player's own game, plugin 1.34.0), in rows tall enough to see it.
            Picture = id => EditorAssets.Current.EmotePicture(id),
            PictureSize = 44,
            DropDownWidth = 480,
            Help = "A picture over the unit's head when the state starts, for about 5 seconds. Enemy_Exclamation is the red ! the original enemies showed when they noticed a player (the Loose Bomb). The others are the game's player emotes. Empty = none. The pictures of the list come from your own game: export the game files again (SteambirdsGameFiles.exe) with plugin 1.34.0 or later to see them."
        };
        yield return new FieldSpec("selfDestruct", "Blows up when it starts", FieldKind.Bool)
        {
            Help = "The unit explodes (no XP, no loot) as soon as it enters this state: a fuse."
        };
        yield return new FieldSpec("blastKills", "Blast destroys", FieldKind.UnitTree)
        {
            OnChanged = (_, _, _) => { },
            Help = "The blast also destroys every unit of this name whose center is within Blast radius (no XP, no loot). Kai's Hydrosphere dies this way, by a Timed Bomb led next to it. Empty = it destroys nothing else. Gray while Blows up when it starts is off.",
            EnabledWhen = data => Json.Bool(data, "selfDestruct")
        };
        yield return Number("blastRadius", "Blast radius", 0, 0, 200, 0.5, "How far from the unit's center the blast reaches. Gray while Blast destroys is empty.",
            data => Json.Bool(data, "selfDestruct") && Json.Str(data, "blastKills").Length > 0);
        yield return new FieldSpec("noDeathGuns", "Blows up without its death guns", FieldKind.Bool)
        {
            Help = "On = this blast fires none of the Guns fired on death and leaves none of the units of When it dies: only the explosion. Kai's spear missile that hits an orb blows up this way, without the spiral of bullets it fires at the end of its run. Gray while Blows up when it starts is off.",
            EnabledWhen = data => Json.Bool(data, "selfDestruct")
        };
        yield return new FieldSpec("despawn", "Leaves the game when it starts", FieldKind.Bool)
        {
            Help = "The unit vanishes as soon as it enters this state, before it shoots: no explosion, no XP, no loot, no wreck. Its death guns do not fire and it leaves nothing behind; a leader takes its formation with it, and in a dungeon it does not count as a kill. For a unit that flew off the map, or Kai's small bubbles at the end of their chase."
        };
        yield return new FieldSpec("despawnSummons", "Its summons vanish", FieldKind.Bool)
        {
            Help = "When the state starts, every unit this one summoned (in any state) and that is still alive disappears, shielded or not: no explosion, no XP, no loot, and their death guns do not fire. Only vanish below can limit it to one unit. Summons of this same state come after, and the ones that went do not count for its limits. The Slave Driver sends its workers away this way before it runs, and Kai clears its field when its Hydrosphere breaks."
        };
        yield return new FieldSpec("despawnSummonsUnit", "Only vanish", FieldKind.UnitTree)
        {
            OnChanged = (_, _, _) => { },
            Help = "Only the summons of this unit vanish (the Unit of their summon line); the others stay, such as the shots a boss summons as units. Jinn sends his Holy Serpents (raijinminion) away at each change of phase while his fire keeps flying. Empty = every summon vanishes. Gray while Its summons vanish is off.",
            EnabledWhen = data => Json.Bool(data, "despawnSummons")
        };
        yield return FieldSpec.Header("While it lasts");
        yield return new FieldSpec("lockTarget", "Lock on one player", FieldKind.Bool)
        {
            Help = "On = while this state lasts the unit stays on one player, even when another one comes closer. It is the player who made the state start: a transition into this state tries every live player, the nearest first, and the same player has to meet all its player conditions (closer than, facing). Use both conditions together for a detection cone. When that player falls or leaves, a transition with Has a player set to not fires; without one the unit locks on the nearest player. Off = the unit always looks at the nearest player."
        };
        yield return Number("heal", "Health given back (0-1)", 0, 0, 1, 0.05,
            "Health the unit gets back when the state starts, as a fraction of its maximum: 1 is all of it, 0 none.");
        yield return FieldSpec.Header("Becomes another unit");
        yield return new FieldSpec("becomes", "Becomes", FieldKind.UnitTree)
        {
            OnChanged = (_, _, _) => { },
            Help = "When the state starts, this unit is swapped for another one in place (the Pufferfish swells: pufferfishpre becomes pufferfish). The body, the art, the guns and the stats change; the health fraction, the place, the heading and the unit's id are kept, and its summons and formation stay with it. The new unit runs the AI below. As the first state it is a swap at birth: the unit is born as that other one. Empty = nothing changes."
        };
        yield return new FieldSpec("becomesAi", "AI of the new unit", FieldKind.Choice)
        {
            Choices = () => UnitLists.Applicable(becomesUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(becomesUnit(), id),
            Help = "The AI the new unit runs. The list is the AIs made for it, then the generic ones. Empty = the AI of the unit type. Gray while Becomes is empty.",
            EnabledWhen = data => Json.Str(data, "becomes").Length > 0
        };
        yield return new FieldSpec("becomesState", "Starts in state", FieldKind.EditableChoice)
        {
            Choices = () => UnitLists.StatesOf(becomesAiId()),
            PlainIds = true,
            Help = "The state of that AI the new unit starts in. Empty = the first state of that AI. Gray while Becomes is empty.",
            EnabledWhen = data => Json.Str(data, "becomes").Length > 0
        };
    }

    // "Enemy_Exclamation  (red ! over the head, for enemies)": the quick chat id, then what it is.
    private static string EmoteLabel(string id)
    {
        AiOption? option = AiCatalog.Emote(id);
        return option == null ? id : id + "  (" + L.T(option.Label) + ")";
    }

    public static IEnumerable<FieldSpec> Transition(Func<IEnumerable<string>> stateIds)
    {
        yield return new FieldSpec("to", "Go to state", FieldKind.Choice)
        {
            Choices = stateIds,
            AllowEmpty = false,
            Help = "The state the unit changes to when every condition below is true. Transitions are checked in order; the first that matches wins."
        };
    }

    public static IEnumerable<FieldSpec> Condition()
    {
        yield return new FieldSpec("type", "Condition", FieldKind.Choice)
        {
            Choices = () => AiCatalog.ConditionTypes.Select(o => o.Id),
            AllowEmpty = false,
            Help = string.Join("\n", AiCatalog.ConditionTypes.Select(o => o.Id + ": " + L.T(o.Help))),
            HelpTranslated = true
        };
        yield return new FieldSpec("value", "Value", FieldKind.Number)
        {
            Increment = 0.5,
            Help = "Seconds, distance, a fraction or degrees, depending on the condition. Gray for a condition that does not read a number.",
            EnabledWhen = ConditionReadsValue
        };
        yield return new FieldSpec("max", "Up to (random)", FieldKind.OptionalNumber)
        {
            Help = "timeInState only: the time is picked at random between value and this number, each time the state starts.",
            EnabledWhen = data => Json.Str(data, "type") == "timeInState"
        };
        yield return new FieldSpec("not", "Not (the opposite)", FieldKind.Bool) { Help = "The condition is true when it is NOT met." };
        yield return new FieldSpec("state", "State it is about", FieldKind.Text)
        {
            Help = "summonerInState: the name of the state of the summoner's AI this condition waits for (the Bomb Kitten's bombs wait for its state \"aim\"). summonInState: the name of the state of a summon's AI. visited: the state of this AI that must have started before (Kai's breakpoints use \"not\" with it). Gray for every other condition.",
            EnabledWhen = data => Json.Str(data, "type") is "summonerInState" or "summonInState" or "visited"
        };
        yield return new FieldSpec("signal", "Signal", FieldKind.Text)
        {
            Help = "signaled only: the word a Signal rule of the formation has to be telling this piece (Formation tab, Links).",
            EnabledWhen = data => Json.Str(data, "type") == "signaled"
        };
        yield return new FieldSpec("unit", "Count only this unit", FieldKind.Text)
        {
            Help = "summonsAtMost, summonInState, siblingsAtMost and siblingWithin: only summons of this unit name. Empty = every unit. Gray for every other condition.",
            EnabledWhen = data => Json.Str(data, "type") is "summonsAtMost" or "summonInState" or "siblingsAtMost" or "siblingWithin"
        };
        yield return new FieldSpec("role", "Count only this role", FieldKind.Text)
        {
            Help = "summonsAtMost only: count summons with this role. Empty = every role. Gray for every other condition.",
            EnabledWhen = data => Json.Str(data, "type") == "summonsAtMost"
        };
    }

    private static FieldSpec Number(string key, string label, double def, double min, double max, double step, string help, Func<JsonObject, bool>? enabledWhen = null,
        Func<JsonObject, string>? note = null)
    {
        return new FieldSpec(key, label, FieldKind.Number) { Default = def, Min = min, Max = max, Increment = step, Help = help, EnabledWhen = enabledWhen, Note = note };
    }

    // The note beside a number of "move": it is read from the move object the field lives in, with the default the field shows when the
    // file does not have it.
    private static Func<JsonObject, string> MoveNote(string key, double def, Func<JsonObject, double, string> note)
    {
        return data => note(data, Json.Num(Json.ObjOrNull(data, "move"), key, def));
    }

    // The movement mode of a behavior (or of a state with its own values); an empty one is "orbit", like the file reader.
    private static string ModeOf(JsonObject data)
    {
        string mode = Json.Str(Json.ObjOrNull(data, "move"), "mode");
        return mode.Length > 0 ? mode : "orbit";
    }

    private static string ShapeOf(JsonObject data)
    {
        string shape = Json.Str(Json.ObjOrNull(data, "move"), "shape");
        return shape.Length > 0 ? shape : "square";
    }

    private static bool StepsCustom(JsonObject data) =>
        ModeOf(data) == "steps" && ShapeOf(data).Equals("custom", StringComparison.OrdinalIgnoreCase);

    private static bool OrbitLocked(JsonObject data) => ModeOf(data) == "orbit" && Json.Bool(Json.ObjOrNull(data, "move"), "lock");

    private static bool OrbitCloses(JsonObject data)
    {
        if (!OrbitLocked(data)) return false;
        JsonObject? move = Json.ObjOrNull(data, "move");
        return Json.Num(move, "revolve") > 0 && (Json.Num(move, "closeSeconds") > 0 || Json.Num(move, "closeRate") > 0);
    }

    // Spin is the orbit direction, and the way a shape turns. Grid picks the side itself.
    private static bool StepsOrOrbitSpin(JsonObject data)
    {
        string mode = ModeOf(data);
        if (mode is "orbit" or "orbitLeader" or "arc") return true;
        return mode == "steps" && !ShapeOf(data).Equals("grid", StringComparison.OrdinalIgnoreCase);
    }

    private static bool CourseTurns(JsonObject data) =>
        ModeOf(data) == "course" && Json.Str(Json.ObjOrNull(data, "move"), "side").Length > 0;

    // A movement field is active only for the modes that read it (the list is the "Uses:" of each mode in AiCatalog.MoveModes);
    // for the others it is greyed out.
    // The moves that can sway while they fly (AiRuntime.SwaysAlong).
    private static bool Sways(JsonObject data) =>
        ModeOf(data) is "orbit" or "orbitLeader" or "approach" or "straight" or "wander" or "flee" or "home" or "path";

    private static Func<JsonObject, bool> UsedBy(params string[] modes) => data => modes.Contains(ModeOf(data), StringComparer.Ordinal);

    // Conditions that read the number in "value". The others (always, has a player, summoner's state, a hit since the state started) do not.
    private static bool ConditionReadsValue(JsonObject data)
    {
        string type = Json.Str(data, "type");
        return type is not ("always" or "hasTarget" or "summonerInState" or "summonInState" or "summonerDead" or "hitInState" or "signaled" or "visited" or "routeDone");
    }

    // The weapon fields are read only while the unit shoots ("enabled" is on when it is missing, as in the file reader).
    private static bool FireOn(JsonObject data) => Json.Bool(Json.ObjOrNull(data, "fire"), "enabled", true);

    // Always shoots ignores the range: the field that sets when a shot starts goes gray.
    private static bool BurstUsed(JsonObject data) => FireOn(data) && Json.Int(Json.ObjOrNull(data, "fire"), "burst") > 0;

    private static bool RangeUsed(JsonObject data) => FireOn(data) &&
        (!Json.Bool(Json.ObjOrNull(data, "fire"), "always") || Json.Ints(Json.ObjOrNull(data, "fire")?["tracerGuns"]).Any());

    // The length of a turn is only read while the guns take turns.
    private static bool TurnsOn(JsonObject data) => FireOn(data) && Json.Bool(Json.ObjOrNull(data, "fire"), "oneAtATime");

    // A summon line does nothing without a unit, or with amount 0 (the runtime skips that line).
    private static bool SummonLive(JsonObject data)
    {
        if (Json.Str(data, "summon").Length == 0) return false;
        return data["summonCount"] == null || Json.Int(data, "summonCount", 1) > 0;
    }

    private static string SummonPlaceOf(JsonObject data)
    {
        string place = Json.Str(data, "summonPlace").Trim();
        return place.Length == 0 ? "behind" : place;
    }

    private static bool SummonRepeats(JsonObject data)
    {
        if (!SummonLive(data)) return false;
        return !Json.Str(data, "summonOn").Equals("corner", StringComparison.OrdinalIgnoreCase);
    }

    private static bool SummonDistance(JsonObject data)
    {
        if (!SummonLive(data)) return false;
        string place = SummonPlaceOf(data);
        return !place.StartsWith("point:", StringComparison.OrdinalIgnoreCase) && !AiSummonEntry.IsHere(place) && !AiSummonEntry.IsMemberPlace(place);
    }

    // "random  (random spot inside the circle)": the id, then what it does. Formation places say what they are.
    private static string PlaceLabel(string place)
    {
        AiOption? option = AiCatalog.SummonPlace(place);
        string what = option != null ? L.T(option.Label)
            : place.StartsWith("point:", StringComparison.OrdinalIgnoreCase) ? L.T("on a point of a formation")
            : AiSummonEntry.IsMemberPlace(place) ? L.T("in a summoned piece of the leader's formation")
            : "";
        return what.Length == 0 ? place : place + "  (" + what + ")";
    }

    // The place (or another id picked from a labeled list) as it is stored: the id, never the text shown next to it (a label typed
    // over or left in the box).
    private static void WritePlace(JsonObject data, string value) => WritePlaceTo(data, "summonPlace", value);

    private static void WritePlaceTo(JsonObject data, string key, string value)
    {
        string id = value.Trim();
        int label = id.IndexOf("  (", StringComparison.Ordinal);
        if (label > 0 && id.EndsWith(")", StringComparison.Ordinal)) id = id.Substring(0, label).Trim();
        if (id.Length == 0) data.Remove(key);
        else data[key] = id;
    }

    // A death summon line leaves nothing without a unit, or with amount 0 (the file reader skips that line).
    private static bool DeathLineLive(JsonObject data)
    {
        if (Json.Str(data, "unit").Length == 0) return false;
        return data["count"] == null || Json.Int(data, "count", 1) > 0;
    }

    // An empty place of a death summon is "here", the spot where the unit died.
    private static string DeathPlaceOf(JsonObject data)
    {
        string place = Json.Str(data, "place").Trim().ToLowerInvariant();
        return place.Length == 0 ? "here" : place;
    }

    private const string AngleHelp =
        "Where slot 0 of a ring sits, in degrees on the map (0 = up, 90 = right, clockwise). The other slots follow, evenly apart. Gray for every other place, and when this line summons nothing.";

    private const string TurnHelp =
        "Degrees added to Facing, clockwise (90 turns the units to the right of that heading). With a fixed heading on the map it is the heading itself: 0 = up the map, 90 = right, 180 = down. Gray while Facing is the unit's own way, and when this line summons nothing.";

    // "Facing": which way the summoned units point. The stored value is empty for the unit's own way, shown as "default".
    private static FieldSpec FacingField(string key, Func<JsonObject, bool> live) => new FieldSpec(key, "Facing", FieldKind.Choice)
    {
        Choices = () => new[] { "default" }.Concat(AiCatalog.SummonFacings.Where(o => o.Id.Length > 0).Select(o => o.Id)),
        ChoiceLabel = FacingLabel,
        PlainIds = true,
        AllowEmpty = false,
        Reader = data => AiSummonEntry.IsFacing(Json.Str(data, key)) ? Json.Str(data, key).Trim().ToLowerInvariant() : "default",
        Writer = (data, value) =>
        {
            string id = PlaceIdOf(value).ToLowerInvariant();
            if (AiSummonEntry.IsFacing(id)) data[key] = id;
            else data.Remove(key);
        },
        Help = "Which way the summoned units point. default: each unit is born the way its type is (facing the player, or up the map for a fixed pattern). same: the way the summoner points, so a summon flies off in the summoner's direction. away: straight out from the summoner. toward: at the summoner. map: a fixed heading, set by Turn. Gray when this line summons nothing.",
        EnabledWhen = live
    };

    private static string FacingLabel(string id)
    {
        AiOption? option = AiCatalog.SummonFacing(id == "default" ? "" : id);
        return option == null ? id : id + "  (" + L.T(option.Label) + ")";
    }

    private static bool FacingUsesTurn(string facing) => AiSummonEntry.IsFacing(facing);

    private static bool ShieldOn(JsonObject data) => Json.Bool(data, "shield");

    // ------------------------------------------------------------------ summon lines

    // The keys of the single summon line a state keeps in itself ("summon", "summonCount"...).
    public static readonly string[] SingleSummonKeys =
        { "summon", "summonAi", "summonRole", "summonPlace", "summonCount", "summonEvery", "summonKeepTimer", "summonMax", "summonDistance", "summonAngle", "summonFacing", "summonTurn", "summonOn" };

    // A line of a "summons" list summons something: a unit (or a summoned piece of the formation, which names one) and an amount.
    private static bool LineLive(JsonObject data) =>
        (Json.Str(data, "unit").Length > 0 || AiSummonEntry.IsMemberPlace(LinePlaceOf(data))) && LineCount(data) > 0;

    private static int LineCount(JsonObject data) => data["count"] == null ? 1 : Json.Int(data, "count", 1);

    private static bool LineRepeats(JsonObject data) =>
        LineLive(data) && !Json.Str(data, "on").Equals("corner", StringComparison.OrdinalIgnoreCase);

    private static string LinePlaceOf(JsonObject data)
    {
        string place = Json.Str(data, "place").Trim().ToLowerInvariant();
        return place.Length == 0 ? "behind" : place;
    }

    // Places that spread the units at a distance: every place but here, a formation point and a formation piece.
    private static bool LineSpreads(JsonObject data)
    {
        string place = LinePlaceOf(data);
        return !place.StartsWith("point:", StringComparison.Ordinal) && !AiSummonEntry.IsHere(place) && !AiSummonEntry.IsMemberPlace(place);
    }

    // The id of a place picked from the labeled list ("ring  (evenly on a circle)" is "ring").
    private static string PlaceIdOf(string value)
    {
        string id = value.Trim();
        int label = id.IndexOf("  (", StringComparison.Ordinal);
        if (label > 0 && id.EndsWith(")", StringComparison.Ordinal)) id = id.Substring(0, label).Trim();
        return id;
    }

    // Choosing a summoned piece of the formation as the place fills what the line leaves empty from that piece: unit, AI and role.
    private static void FillFromMember(JsonObject line, string place, FormationFile? formation)
    {
        if (!AiSummonEntry.IsMemberPlace(place) || formation == null) return;
        string id = place.Substring(AiSummonEntry.MemberPrefix.Length).Trim();
        FormationMember? member = formation.Members.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (member == null) return;
        if (Json.Str(line, "unit").Length == 0 && member.Unit.Length > 0) line["unit"] = member.Unit;
        if (Json.Str(line, "role").Trim().Length == 0) line["role"] = member.Role.Length > 0 ? member.Role : member.Id;
        if (Json.Str(line, "ai").Length == 0 && member.Ai.Length > 0) line["ai"] = member.Ai;
    }

    // Writes every key of a summon line, in the order and with the values the Formation tab wrote: a line edited here and a line
    // edited there are the same file.
    public static void NormalizeSummonLine(JsonObject line)
    {
        line["unit"] = Json.Str(line, "unit");
        line["ai"] = Json.Str(line, "ai");
        line["role"] = Json.Str(line, "role").Trim();
        string place = Json.Str(line, "place").Trim();
        line["place"] = place.Length == 0 ? "behind" : place;
        line["count"] = Json.Int(line, "count", 1);
        if (Json.Str(line, "on").Equals("corner", StringComparison.OrdinalIgnoreCase)) line["on"] = "corner";
        else line.Remove("on");
        line["every"] = Json.Num(line, "every");
        if (Json.Bool(line, "keepTimer")) line["keepTimer"] = true;
        else line.Remove("keepTimer");
        string timer = Json.Str(line, "timer").Trim();
        if (timer.Length > 0) line["timer"] = timer;
        else line.Remove("timer");
        if (Json.Num(line, "delay") > 0) line["delay"] = Json.Num(line, "delay");
        else line.Remove("delay");
        if (Json.Bool(line, "afterGone")) line["afterGone"] = true;
        else line.Remove("afterGone");
        line["max"] = Json.Int(line, "max");
        line["distance"] = Json.Num(line, "distance", 5);
        string facing = Json.Str(line, "facing").Trim().ToLowerInvariant();
        line["angle"] = Json.Num(line, "angle");
        if (Json.Num(line, "gap") > 0) line["gap"] = Json.Num(line, "gap");
        else line.Remove("gap");
        line["facing"] = AiSummonEntry.IsFacing(facing) ? facing : "";
        line["turn"] = Json.Num(line, "turn");
        if (Json.Bool(line, "relative")) line["relative"] = true;
        else line.Remove("relative");
        foreach (string key in new[] { "arcFrom", "arcTo", "within" })
        {
            if (Json.Num(line, key) != 0) line[key] = Json.Num(line, key);
            else line.Remove(key);
        }
    }

    // A new line of a "summons" list: the unit of the first piece of the AI's formation, else none yet.
    public static JsonObject NewSummonLine(FormationFile? formation)
    {
        string unit = formation?.Members.Select(m => m.Unit).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)) ?? "";
        return new JsonObject
        {
            ["unit"] = unit, ["ai"] = "", ["role"] = "", ["place"] = "behind",
            ["count"] = 1, ["every"] = 0, ["max"] = 0, ["distance"] = 5, ["angle"] = 0, ["facing"] = "", ["turn"] = 0
        };
    }

    // True when the state keeps its summons as a list of lines (a state with one line keeps it in its own "summon..." fields).
    public static bool HasSummonList(JsonObject? state) => (Json.ArrOrNull(state, "summons")?.Count ?? 0) > 0;

    // Moves the state's single line into a "summons" list (the list replaces those fields; the runtime reads one or the other),
    // as the Formation tab did. The list is returned, empty when the state summoned nothing.
    public static JsonArray EnsureSummonList(JsonObject state)
    {
        JsonArray? list = Json.ArrOrNull(state, "summons");
        if (list != null && list.Count > 0) return list;
        list = new JsonArray();
        if (Json.Str(state, "summon").Length > 0) list.Add(SingleLineOf(state));
        state["summons"] = list;
        foreach (string key in SingleSummonKeys) state.Remove(key);
        return list;
    }

    // The state's single line (its own "summon..." fields) as a line of a list.
    private static JsonObject SingleLineOf(JsonObject state)
    {
        var line = new JsonObject
        {
            ["unit"] = Json.Str(state, "summon"),
            ["ai"] = Json.Str(state, "summonAi"),
            ["role"] = Json.Str(state, "summonRole"),
            ["place"] = Json.Str(state, "summonPlace").Length == 0 ? "behind" : Json.Str(state, "summonPlace"),
            ["count"] = Json.Int(state, "summonCount", 1),
            ["every"] = Json.Num(state, "summonEvery"),
            ["max"] = Json.Int(state, "summonMax"),
            ["distance"] = Json.Num(state, "summonDistance", 5),
            ["angle"] = Json.Num(state, "summonAngle"),
            ["facing"] = Json.Str(state, "summonFacing"),
            ["turn"] = Json.Num(state, "summonTurn"),
            ["on"] = Json.Str(state, "summonOn")
        };
        if (Json.Bool(state, "summonKeepTimer")) line["keepTimer"] = true;
        return line;
    }

    // The summon lines of a state, to read them (the Formation tab's Summons tab): its list, or its single line as a
    // copy. The state is not changed.
    public static IEnumerable<JsonObject> SummonLinesOf(JsonObject state)
    {
        if (HasSummonList(state)) return Json.Objects(Json.ArrOrNull(state, "summons"));
        return Json.Str(state, "summon").Length > 0 ? new[] { SingleLineOf(state) } : Array.Empty<JsonObject>();
    }

    // "3 x ambassador_cat  [ai]   around  role pod"
    public static string DescribeSummonLine(JsonObject line)
    {
        string unit = Json.Str(line, "unit");
        string place = LinePlaceOf(line);
        if (unit.Length == 0 && !AiSummonEntry.IsMemberPlace(place)) return L.T("(no unit: summons nothing)");
        string ai = Json.Str(line, "ai");
        string role = Json.Str(line, "role");
        bool corner = Json.Str(line, "on").Equals("corner", StringComparison.OrdinalIgnoreCase);
        // The landing point of a thrown unit, by its name alone: lines that differ only in it must read differently.
        string to = Json.Str(line, "to");
        to = to.Substring(to.LastIndexOfAny(new[] { '/', ':' }) + 1);
        return LineCount(line) + " x " + (unit.Length > 0 ? unit : place) + (ai.Length > 0 ? "  [" + ai + "]" : "") + "   " + place +
               (to.Length > 0 ? "   " + L.F("lands at {0}", to) : "") +
               (role.Length > 0 ? "   " + L.T("role") + " " + role : "") +
               (corner ? "   " + L.T("at each corner") : "") +
               (corner ? "" : Json.Str(line, "timer").Length > 0 ? "   " + L.F("shared timer {0}", Json.Str(line, "timer"))
                   : Json.Bool(line, "keepTimer") ? "   " + L.T("keeps its timer") : "") +
               (!corner && Json.Num(line, "delay") > 0 ? "   " + L.F("first after {0}s", Json.Num(line, "delay")) : "") +
               (!corner && Json.Bool(line, "afterGone") ? "   " + L.T("again after the last is gone") : "") +
               (Json.Num(line, "arcFrom") != 0 || Json.Num(line, "arcTo") != 0
                   ? "   " + L.F("player at {0} to {1} degrees", Json.Num(line, "arcFrom"), Json.Num(line, "arcTo")) : "") +
               (Json.Num(line, "within") > 0 ? "   " + L.F("player within {0}", Json.Num(line, "within")) : "");
    }

    // ------------------------------------------------------------------ section summaries

    public static string SummaryOfState(JsonObject state, bool first)
    {
        var parts = new List<string> { Json.Str(state, "id", "?") };
        if (first) parts.Add(L.T("first state"));
        string events = SummaryOfEvents(state);
        if (events.Length > 0) parts.Add(events);
        return string.Join(" · ", parts);
    }

    // What happens when the state starts ("chat message · heals 0.5"), "" = nothing.
    public static string SummaryOfEvents(JsonObject state)
    {
        var parts = new List<string>();
        if (Json.Str(state, "message").Length > 0) parts.Add(L.T("chat message"));
        if (Json.Str(state, "bark").Length > 0) parts.Add(L.T("speech"));
        if (Json.Str(state, "emote").Length > 0) parts.Add(L.F("icon {0}", Json.Str(state, "emote")));
        if (Json.Bool(state, "selfDestruct")) parts.Add(L.T("blows up"));
        if (Json.Bool(state, "selfDestruct") && Json.Str(state, "blastKills").Length > 0) parts.Add(L.F("blast destroys {0}", Json.Str(state, "blastKills")));
        if (Json.Bool(state, "selfDestruct") && Json.Bool(state, "noDeathGuns")) parts.Add(L.T("no death guns"));
        if (Json.Bool(state, "lockTarget")) parts.Add(L.T("locks on one player"));
        if (Json.Bool(state, "despawn")) parts.Add(L.T("leaves"));
        if (Json.Bool(state, "despawnSummons"))
            parts.Add(Json.Str(state, "despawnSummonsUnit").Length > 0 ? L.F("{0} summons vanish", Json.Str(state, "despawnSummonsUnit")) : L.T("summons vanish"));
        if (Json.Num(state, "heal") > 0) parts.Add(L.F("heals {0}", Json.Num(state, "heal").ToString("0.##", CultureInfo.InvariantCulture)));
        if (Json.Str(state, "becomes").Length > 0) parts.Add(L.F("becomes {0}", Json.Str(state, "becomes")));
        return string.Join(" · ", parts);
    }

    public static string SummaryOfMovement(JsonObject? values)
    {
        if (values == null) return "";
        string mode = ModeOf(values);
        JsonObject? move = Json.ObjOrNull(values, "move");
        string text = mode == "builtin" && Json.Str(move, "builtin").Length > 0 ? mode + " " + Json.Str(move, "builtin") : mode;
        if (move != null && move["speed"] != null) text += " · " + L.F("speed {0}", Json.Num(move, "speed").ToString("0.##", CultureInfo.InvariantCulture));
        return text;
    }

    public static string SummaryOfWeapons(JsonObject? values)
    {
        if (values == null) return "";
        if (!FireOn(values)) return L.T("does not shoot");
        JsonObject? fire = Json.ObjOrNull(values, "fire");
        var parts = new List<string> { Json.Bool(fire, "always") ? L.T("always shoots") : L.T("shoots") };
        List<int> guns = Json.Ints(fire?["guns"]).ToList();
        parts.Add(guns.Count == 0 ? L.T("all guns") : L.F("guns {0}", string.Join(" ", guns.Select(g => "#" + g))));
        if (Json.Bool(fire, "oneAtATime")) parts.Add(L.T("one at a time"));
        if (Json.Bool(fire, "sweep")) parts.Add(L.T("sweep"));
        if (fire != null && fire["rateMult"] != null && Math.Abs(Json.Num(fire, "rateMult", 1) - 1) > 1e-6)
            parts.Add(L.F("rate x{0}", Json.Num(fire, "rateMult", 1).ToString("0.##", CultureInfo.InvariantCulture)));
        if (Json.Bool(fire, "reload")) parts.Add(L.T("reloads on start"));
        List<int> dots = Json.Ints(fire?["tracerGuns"]).ToList();
        if (dots.Count > 0) parts.Add(L.F("dots from {0}", string.Join(" ", dots.Select(g => "#" + g))));
        List<int> plain = Json.Ints(fire?["harmlessGuns"]).ToList();
        if (plain.Count > 0) parts.Add(L.F("harmless shots from {0}", string.Join(" ", plain.Select(g => "#" + g))));
        if (Json.Int(fire, "burst") > 0) parts.Add(L.F("bursts of {0}", Json.Int(fire, "burst")));
        if (Json.Num(Json.ObjOrNull(values, "contact"), "explodeRadius") > 0) parts.Add(L.T("explodes on contact"));
        return string.Join(" · ", parts);
    }

    public static string SummaryOfSummons(JsonObject state)
    {
        JsonArray? list = Json.ArrOrNull(state, "summons");
        if (list != null && list.Count > 0)
            return list.Count == 1 && list[0] is JsonObject only ? DescribeSummonLine(only) : L.F("{0} lines", list.Count);
        string unit = Json.Str(state, "summon");
        if (unit.Length == 0) return L.T("none");
        int count = state["summonCount"] == null ? 1 : Json.Int(state, "summonCount", 1);
        if (count <= 0) return L.T("none");
        string place = Json.Str(state, "summonPlace").Trim();
        string text = count + " x " + unit + "   " + (place.Length == 0 ? "behind" : place);
        if (!Json.Str(state, "summonOn").Equals("corner", StringComparison.OrdinalIgnoreCase) && Json.Bool(state, "summonKeepTimer"))
            text += "   " + L.T("keeps its timer");
        return text;
    }

    public static string SummaryOfLook(JsonObject state)
    {
        var parts = new List<string>();
        if (Json.Str(state, "effect").Length > 0) parts.Add(L.F("effect {0}", Json.Str(state, "effect")));
        else if (Json.Bool(state, "clearEffect")) parts.Add(L.T("takes the effect off"));
        if (Json.Str(state, "effect2").Length > 0) parts.Add(L.F("second effect {0}", Json.Str(state, "effect2")));
        if (Json.Str(state, "warning").Length > 0) parts.Add(L.F("warning {0}", Json.Str(state, "warning")));
        if (Json.Str(state, "homing").Length > 0) parts.Add(L.F("homing {0}", Json.Str(state, "homing")));
        if (Json.Str(state, "trail").Length > 0) parts.Add(L.F("engine trail {0}", Json.Str(state, "trail")));
        return parts.Count == 0 ? L.T("keeps its look") : string.Join(" · ", parts);
    }

    public static string SummaryOfShield(JsonObject state)
    {
        if (!Json.Bool(state, "shield")) return L.T("off");
        double seconds = Json.Num(state, "shieldSeconds");
        string effect = Json.Str(state, "shieldEffect");
        return L.T("on") + " · " + (seconds > 0 ? L.F("{0} s", seconds.ToString("0.##", CultureInfo.InvariantCulture)) : L.T("whole state")) + " · " +
               (effect.Length > 0 ? effect : L.T("no bubble"));
    }

    public static string SummaryOfTransitions(JsonObject state)
    {
        int count = Json.ArrOrNull(state, "transitions")?.Count ?? 0;
        return WaysOut(count);
    }

    private static string WaysOut(int count) => count == 0 ? L.T("no way out") : count == 1 ? L.T("1 way out") : L.F("{0} ways out", count);

    // ------------------------------------------------------------------ list texts

    // One row of the list of states, in columns (tab stops): a star on the first state, the name, a mark on the state the simulator
    // runs, what it acts like (the move mode or the behavior), what it adds (summons, shield, effect) and its ways out. A behavior of
    // this AI is shown by its name, without the "<id of the AI>_" its id starts with (embeddedPrefix).
    public static string DescribeState(JsonObject state, bool first, bool running, string embeddedPrefix = "")
    {
        string id = Json.Str(state, "id", "?");
        string behavior = Json.Str(state, "behavior");
        if (embeddedPrefix.Length > 0 && behavior.Length > embeddedPrefix.Length && behavior.StartsWith(embeddedPrefix, StringComparison.OrdinalIgnoreCase))
            behavior = behavior.Substring(embeddedPrefix.Length);
        string what = behavior.Length > 0 ? behavior : ModeOf(state);
        var extras = new List<string>();
        if (Json.Str(state, "summon").Length > 0 || HasSummonList(state)) extras.Add(L.T("summons"));
        if (Json.Bool(state, "shield")) extras.Add(L.T("shield"));
        if (Json.Str(state, "effect").Length > 0) extras.Add(L.T("effect"));
        int transitions = Json.ArrOrNull(state, "transitions")?.Count ?? 0;
        return (first ? "\u2605 " : "     ") + id + (running ? "  \u25B6" : "") + "\t" + what + "\t" + string.Join(" ", extras) + "\t" + WaysOut(transitions);
    }

    // "1 x bombbarrelboom  [new_bombbarrelboom_ai]   here"
    public static string DescribeDeathSummon(JsonObject line)
    {
        string unit = Json.Str(line, "unit");
        if (unit.Length == 0) return L.T("(no unit: leaves nothing)");
        string ai = Json.Str(line, "ai");
        return Json.Int(line, "count", 1) + " x " + unit + (ai.Length > 0 ? "  [" + ai + "]" : "") + "   " + DeathPlaceOf(line);
    }

    public static string DescribeTransition(JsonObject transition)
    {
        string to = Json.Str(transition, "to", "?");
        return "→ " + to + "   " + L.T("when") + " " + DescribeWhen(transition);
    }

    // The conditions of a transition in words ("player within 12 and time in the state 3"), "always" for none.
    public static string DescribeWhen(JsonObject transition)
    {
        List<JsonObject> conditions = Json.Objects(Json.ArrOrNull(transition, "when")).ToList();
        return conditions.Count == 0 ? L.T("always") : string.Join(" " + L.T("and") + " ", conditions.Select(DescribeCondition));
    }

    public static string DescribeCondition(JsonObject condition)
    {
        string type = Json.Str(condition, "type", "always");
        AiOption? option = AiCatalog.ConditionTypes.FirstOrDefault(o => o.Id == type);
        string label = option == null ? type : L.T(option.Label);
        string text = label;
        if (type is "summonerInState" or "summonInState" or "visited")
        {
            string wanted = Json.Str(condition, "state").Trim();
            text += " " + (wanted.Length == 0 ? "?" : "\"" + wanted + "\"");
        }
        else if (type == "signaled")
        {
            string word = Json.Str(condition, "signal").Trim();
            text += " " + (word.Length == 0 ? "?" : "\"" + word + "\"");
        }
        else if (type != "always" && type != "hasTarget" && type != "hitInState" && type != "summonerDead" && type != "routeDone")
        {
            text += " " + Json.Num(condition, "value").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            if (type == "timeInState" && Json.Has(condition, "max"))
                text += "–" + Json.Num(condition, "max").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
        return Json.Bool(condition, "not") ? L.T("not") + " (" + text + ")" : text;
    }

    // ------------------------------------------------------------------ new things

    public static JsonObject NewState(IEnumerable<string> existing)
    {
        return new JsonObject
        {
            ["id"] = AiCatalog.UniqueStateId("state", existing),
            ["move"] = new JsonObject { ["mode"] = "orbit", ["distance"] = 14, ["speed"] = 0.7 },
            ["fire"] = new JsonObject { ["enabled"] = true }
        };
    }

    // A copy of a state never keeps the name of the original: "attack" becomes "attack_copy", then "attack_copy_2", "attack_copy_3"...
    // (a copy of "attack_copy" or "attack_copy_2" is numbered too, never "attack_copy_copy"). Its transitions are kept as they are.
    public static JsonObject CopyState(JsonObject source, IEnumerable<string> existing)
    {
        var copy = (JsonObject)source.DeepClone();
        copy["id"] = AiCatalog.UniqueStateId(CopyName(Json.Str(source, "id").Trim()), existing);
        return copy;
    }

    private static string CopyName(string id)
    {
        if (id.Length == 0) return "state_copy";
        System.Text.RegularExpressions.Match numbered = System.Text.RegularExpressions.Regex.Match(id, "^(.*_copy)(_[0-9]+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return numbered.Success && numbered.Groups[1].Value.Length > "_copy".Length ? numbered.Groups[1].Value : id + "_copy";
    }

    public static JsonObject NewTransition(string to)
    {
        return new JsonObject
        {
            ["to"] = to,
            ["when"] = new JsonArray(new JsonObject { ["type"] = "timeInState", ["value"] = 3 })
        };
    }

    public static JsonObject NewDeathSummon()
    {
        return new JsonObject { ["unit"] = "", ["place"] = "here", ["count"] = 1 };
    }

    public static JsonObject NewCondition()
    {
        return new JsonObject { ["type"] = "timeInState", ["value"] = 3 };
    }

    public static JsonObject NewBehavior(string name)
    {
        return new JsonObject
        {
            ["name"] = name,
            ["author"] = "",
            ["description"] = "",
            ["move"] = new JsonObject { ["mode"] = "orbit", ["distance"] = 14, ["deviation"] = 30, ["speed"] = 0.7, ["farSpeed"] = 1 },
            ["fire"] = new JsonObject { ["enabled"] = true }
        };
    }

    public static JsonObject NewBrain(string name)
    {
        return new JsonObject
        {
            ["name"] = name,
            ["author"] = "",
            ["description"] = "",
            ["initial"] = "wait",
            ["states"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = "wait",
                    ["move"] = new JsonObject { ["mode"] = "wander", ["distance"] = 10, ["interval"] = 5, ["speed"] = 0.45 },
                    ["fire"] = new JsonObject { ["enabled"] = false },
                    ["transitions"] = new JsonArray(new JsonObject
                    {
                        ["to"] = "attack",
                        ["when"] = new JsonArray(new JsonObject { ["type"] = "playerWithin", ["value"] = 60 })
                    })
                },
                new JsonObject
                {
                    ["id"] = "attack",
                    ["move"] = new JsonObject { ["mode"] = "orbit", ["distance"] = 14, ["deviation"] = 30, ["speed"] = 0.7, ["farSpeed"] = 1 },
                    ["fire"] = new JsonObject { ["enabled"] = true },
                    ["transitions"] = new JsonArray(new JsonObject
                    {
                        ["to"] = "wait",
                        ["when"] = new JsonArray(new JsonObject { ["type"] = "hasTarget", ["not"] = true })
                    })
                })
        };
    }

    private static string ReadPathPoints(JsonObject state)
    {
        if (state["move"] is not JsonObject move || move["points"] is not JsonArray points) return "";
        var lines = new List<string>();
        foreach (JsonNode? node in points)
        {
            if (node is JsonObject point)
                lines.Add(point["x"]?.ToString() + " " + point["y"]?.ToString());
            else if (node is JsonArray pair && pair.Count >= 2)
                lines.Add(pair[0]?.ToString() + " " + pair[1]?.ToString());
        }
        return string.Join("\r\n", lines);
    }

    private static void WritePathPoints(JsonObject state, string text)
    {
        JsonObject move = state["move"] as JsonObject ?? new JsonObject();
        state["move"] = move;
        var points = new JsonArray();
        foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split(new[] { ' ', ',', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) continue;
            if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)) continue;
            points.Add(new JsonObject { ["x"] = x, ["y"] = y });
        }
        if (points.Count == 0) move.Remove("points");
        else move["points"] = points;
    }
}
