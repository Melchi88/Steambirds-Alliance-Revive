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
            "1 = the unit's top speed. Most modes use it.", UsedBy("orbit", "orbitLeader", "approach", "straight", "wander", "flee", "home", "steps", "path", "zigzag"));
        yield return new FieldSpec("move.farSpeed", "Speed when far (orbit)", FieldKind.OptionalNumber)
        {
            Help = "orbit: speed while the player is farther than distance x \"far factor\". Empty = the same speed.",
            EnabledWhen = UsedBy("orbit", "orbitLeader")
        };
        yield return Number("move.distance", "Distance", 14, 0, 500, 1,
            "orbit: radius of the circle. wander: radius around home. zigzag: length of one dash. steps: length of one straight step.", UsedBy("orbit", "orbitLeader", "wander", "zigzag", "steps"));
        yield return Number("move.angle", "Turn angle (degrees)", 90, 1, 180, 1,
            "steps, Custom only: how many degrees the unit turns at each corner. 90 is a square, 60 a hexagon, 120 a triangle.",
            StepsCustom);
        yield return Number("move.deviation", "Deviation (degrees)", 30, 0, 180, 5,
            "orbit: how many degrees ahead along the circle the unit aims. zigzag: degrees off the line to the player each dash.", UsedBy("orbit", "orbitLeader", "zigzag"));
        yield return Number("move.farFactor", "Far factor", 1.6, 1, 20, 0.1, "orbit: \"far\" starts at distance x this value.", UsedBy("orbit", "orbitLeader"));
        yield return Number("move.lead", "Lead (s)", 0, 0, 5, 0.05, "approach: seconds of the player's velocity the unit aims ahead (0 = at the player).", UsedBy("approach"));
        yield return Number("move.interval", "Interval (s)", 5, 0.5, 120, 0.5, "wander: seconds between two destinations.", UsedBy("wander"));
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
            "builtin: multiplies the speed of the unit (1.2 = a fifth faster than the unit type says).", UsedBy("builtin"));
        yield return new FieldSpec("move.around", "Circle around", FieldKind.Choice)
        {
            Choices = () => new[] { "player", "summoner", "leader", "home" },
            AllowEmpty = true,
            Help = "orbit: who the circle is around. Empty = the player.",
            EnabledWhen = UsedBy("orbit")
        };
        yield return new FieldSpec("move.lock", "Lock to the circle", FieldKind.Bool)
        {
            Help = "orbit: stay on a fixed place of the circle and turn with the summoner, instead of chasing a point ahead.",
            EnabledWhen = UsedBy("orbit")
        };
        yield return new FieldSpec("move.faceForward", "Face the way it circles", FieldKind.Bool)
        {
            Help = "orbit with lock: face along the circle, the way the center turns.",
            EnabledWhen = UsedBy("orbit")
        };
        yield return Number("move.spinRate", "Spin (degrees/s)", 0, -1440, 1440, 1,
            "How fast the body turns by itself, up to 1440. On hold, the unit stays put and spins. On a path, the body spins while it slides. A piece of a formation spins in place on top of its place. The Turn multiplier of this state and of the unit type scale it.",
            UsedBy("hold", "path", "orbit"));
        yield return new FieldSpec("move.facing", "Turns to (hold)", FieldKind.Choice)
        {
            Choices = () => AiCatalog.HoldFacings.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCatalog.HoldFacings.FirstOrDefault(o => o.Id == id)?.Label ?? id),
            AllowEmpty = true,
            PlainIds = true,
            Help = "hold: where the unit turns to. Empty = by the face switch above. random picks a new heading each time the state starts; a transition with the \"Pointing where it wanted\" condition waits until the unit points there.",
            EnabledWhen = UsedBy("hold")
        };
        yield return Number("move.curve", "Curve (degrees/s)", 40, 0, 360, 5,
            "arc: how fast the heading turns while it flies, so the unit draws a circle arc (0 flies straight). Spin picks the side. A state with a summon line leaves a trail of units along the arc. 70 degrees a second at 6 units a second is an arc about 5 units wide.",
            UsedBy("arc"));
        yield return Number("move.waveAngle", "Sway (degrees)", 0, 0, 80, 1,
            "How far, to each side, the heading swings from the straight line to where it is going, so the unit flies a snake instead of a line. 0 = straight. A formation chain follows the head's path, so a swaying head makes a swaying body (the Catipede). Gray for hold, spin and arc.",
            Sways);
        yield return Number("move.wavePeriod", "Sway period (s)", 4, 0.5, 60, 0.5,
            "Seconds the sway takes to go left, right and back. Gray while Sway is 0.",
            data => Sways(data) && Json.Num(Json.ObjOrNull(data, "move"), "waveAngle") > 0.5);
        yield return Number("move.topSpeed", "Top speed (units/s)", 0, 0, 40, 0.5,
            "Replaces the unit's own top speed while this state lasts. 0 = the unit's speed. A unit the game gives speed 0 needs this to move.");
        yield return Number("move.turnMult", "Turn multiplier", 1, 0.1, 20, 0.1, "Multiplies how fast the unit may turn and how fast it spins (Spin degrees/s). 1 = as the unit says.");
        yield return Number("move.jitter", "Dash angle random", 0, 0, 90, 1, "zigzag: the dash angle varies by up to this many degrees.", UsedBy("zigzag"));
        yield return Number("move.pause", "Pause between dashes (s)", 0, 0, 5, 0.1,
            "zigzag: it stops and faces the player between dashes. steps: extra seconds stopped at each corner after the turn. 0 means only the time the turn itself takes.",
            UsedBy("zigzag", "steps"));
        yield return new FieldSpec("move.loop", "Loop the path", FieldKind.Bool)
        {
            DefaultBool = true, Help = "path: off = stop at the last point.",
            EnabledWhen = UsedBy("path")
        };
        yield return new FieldSpec("move.points", "Path points (x y)", FieldKind.MultiText)
        {
            Help = "path: one point per line, \"x y\", relative to where the unit was born. The unit slides from point to point.",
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
        yield return Number("fire.rateMult", "Fire rate multiplier", 1, 0, 20, 0.1, "2 = twice as often.", FireOn);
        yield return Number("fire.range", "Shooting range", 0, 0, 500, 1,
            "Distance at which the unit starts to shoot. 0 = the range of the gun. Gray while Always shoots is on (it shoots at any distance) and while Shoots is off.",
            RangeUsed);
        yield return new FieldSpec("fire.aimLead", "Aim lead", FieldKind.OptionalNumber)
        {
            Help = "How far ahead of a moving player the unit aims (0 = at the player). Empty = the value of the unit type.",
            EnabledWhen = FireOn
        };

        yield return FieldSpec.Header("Contact");
        yield return Number("contact.explodeRadius", "Explodes within", 0, 0, 50, 0.1,
            "The unit blows up (no XP, no loot) when the player gets this close. 0 = never.");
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
            "0 = only when the state starts. Otherwise it summons again every this many seconds while the state lasts. Gray for a corner summon, which ignores this, and when this line summons nothing.",
            SummonRepeats);
        yield return new FieldSpec("summonMax", "At most alive", FieldKind.Int)
        {
            Min = 0, Max = 100,
            Help = "No new summons of this line while this many of them are alive. 0 = no limit. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
    }

    // One line of a state's "summons" list. The keys are the ones the Formation tab wrote (unit, ai, role, place, count, every, max,
    // distance, angle, on), and every change writes the whole line the way it did (NormalizeSummonLine), so a line looks the same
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
        yield return Number("distance", "Summon distance", 5, 0, 80, 0.5,
            "How far from the summoner they appear: the radius of the circle for random, near and ring. 0 = 5 (near: 0 puts them on the summoner). Gray for here, the formation points and pieces, which ignore it, and when this line summons nothing.",
            data => LineLive(data) && LineSpreads(data));
        yield return Number("angle", "Summon angle", 0, -360, 360, 5, AngleHelp, data => LineLive(data) && AiSummonEntry.IsRing(LinePlaceOf(data)));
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
            "0 = only when the state starts. Otherwise it summons again every this many seconds while the state lasts. Gray for a corner summon, which ignores this, and when this line summons nothing.",
            data => LineLive(data) && !Json.Str(data, "on").Equals("corner", StringComparison.OrdinalIgnoreCase));
        yield return new FieldSpec("max", "At most alive", FieldKind.Int)
        {
            Min = 0, Max = 100,
            Help = "No new summons of this line while this many of them are alive. 0 = no limit. Gray when this line summons nothing.",
            EnabledWhen = LineLive
        };
    }

    // The look a state turns on: an effect, homing bullets. The Look section of the editor.
    public static IEnumerable<FieldSpec> Look()
    {
        yield return new FieldSpec("effect", "Visual effect from here on", FieldKind.Effect)
        {
            EmptyText = "(keeps the one it has)",
            Help = "A client effect (statefulEffects, e.g. detectionZone_1) the unit shows from this state on. Click it to see a picture of each one. Empty = keeps the one it has."
        };
        yield return new FieldSpec("homing", "Homing bullets", FieldKind.Choice)
        {
            Choices = () => new[] { "on", "off" },
            AllowEmpty = true,
            Help = "on / off: turns the homing bullets on or off from this state on. Empty = keeps what the unit has."
        };
    }

    // What happens to the summons when the unit dies. It belongs to the whole AI (the file's top level), not to one state, so the
    // Summons tab shows it in a form of its own bound to the AI.
    public static IEnumerable<FieldSpec> SummonsOfTheAi()
    {
        yield return new FieldSpec("killSummonsOnDeath", "Kill all summons when the leader dies", FieldKind.Bool)
        {
            Help = "On = when the unit that runs this AI dies, every unit it summoned (from any state, formation pieces it summoned too) dies a moment later. They blow up: no XP and no loot. Off = they stay and keep fighting."
        };
        yield return Number("killSummonsAfter", "Summons die after (s)", 0, 0, 600, 0.5,
            "Seconds between the leader's death and the death of its summons. 0 = at once. Gray while Kill all summons when the leader dies is off.",
            data => Json.Bool(data, "killSummonsOnDeath"));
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
        yield return new FieldSpec("value", "Value", FieldKind.Number) { Increment = 0.5, Help = "Seconds, distance, a fraction or degrees, depending on the condition." };
        yield return new FieldSpec("max", "Up to (random)", FieldKind.OptionalNumber)
        {
            Help = "timeInState only: the time is picked at random between value and this number, each time the state starts."
        };
        yield return new FieldSpec("not", "Not (the opposite)", FieldKind.Bool) { Help = "The condition is true when it is NOT met." };
        yield return new FieldSpec("state", "Summoner's state", FieldKind.Text)
        {
            Help = "summonerInState only: the name of the state of the summoner's AI this condition waits for (the Bomb Kitten's bombs wait for its state \"aim\").",
            EnabledWhen = data => Json.Str(data, "type") == "summonerInState"
        };
        yield return new FieldSpec("unit", "Count only this unit", FieldKind.Text)
        {
            Help = "summonsAtMost only: count summons of this unit name. Empty = every unit."
        };
        yield return new FieldSpec("role", "Count only this role", FieldKind.Text)
        {
            Help = "summonsAtMost only: count summons with this role. Empty = every role."
        };
    }

    private static FieldSpec Number(string key, string label, double def, double min, double max, double step, string help, Func<JsonObject, bool>? enabledWhen = null)
    {
        return new FieldSpec(key, label, FieldKind.Number) { Default = def, Min = min, Max = max, Increment = step, Help = help, EnabledWhen = enabledWhen };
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

    // Spin is the orbit direction, and the way a shape turns. Grid picks the side itself.
    private static bool StepsOrOrbitSpin(JsonObject data)
    {
        string mode = ModeOf(data);
        if (mode is "orbit" or "orbitLeader" or "arc") return true;
        return mode == "steps" && !ShapeOf(data).Equals("grid", StringComparison.OrdinalIgnoreCase);
    }

    // A movement field is active only for the modes that read it (the list is the "Uses:" of each mode in AiCatalog.MoveModes);
    // for the others it is greyed out.
    // The moves that can sway while they fly (AiRuntime.SwaysAlong).
    private static bool Sways(JsonObject data) =>
        ModeOf(data) is "orbit" or "orbitLeader" or "approach" or "straight" or "wander" or "flee" or "home" or "path";

    private static Func<JsonObject, bool> UsedBy(params string[] modes) => data => modes.Contains(ModeOf(data), StringComparer.Ordinal);

    // The weapon fields are read only while the unit shoots ("enabled" is on when it is missing, as in the file reader).
    private static bool FireOn(JsonObject data) => Json.Bool(Json.ObjOrNull(data, "fire"), "enabled", true);

    // Always shoots ignores the range: the field that sets when a shot starts goes gray.
    private static bool RangeUsed(JsonObject data) => FireOn(data) && !Json.Bool(Json.ObjOrNull(data, "fire"), "always");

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
        { "summon", "summonAi", "summonRole", "summonPlace", "summonCount", "summonEvery", "summonMax", "summonDistance", "summonAngle", "summonFacing", "summonTurn", "summonOn" };

    // A line of a "summons" list summons something: a unit (or a summoned piece of the formation, which names one) and an amount.
    private static bool LineLive(JsonObject data) =>
        (Json.Str(data, "unit").Length > 0 || AiSummonEntry.IsMemberPlace(LinePlaceOf(data))) && LineCount(data) > 0;

    private static int LineCount(JsonObject data) => data["count"] == null ? 1 : Json.Int(data, "count", 1);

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
        line["max"] = Json.Int(line, "max");
        line["distance"] = Json.Num(line, "distance", 5);
        string facing = Json.Str(line, "facing").Trim().ToLowerInvariant();
        line["angle"] = Json.Num(line, "angle");
        line["facing"] = AiSummonEntry.IsFacing(facing) ? facing : "";
        line["turn"] = Json.Num(line, "turn");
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
    private static JsonObject SingleLineOf(JsonObject state) => new JsonObject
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

    // The summon lines of a state, to read them (the Formation tab's Phase summons overview): its list, or its single line as a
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
        return LineCount(line) + " x " + (unit.Length > 0 ? unit : place) + (ai.Length > 0 ? "  [" + ai + "]" : "") + "   " + place +
               (role.Length > 0 ? "   " + L.T("role") + " " + role : "") +
               (Json.Str(line, "on").Equals("corner", StringComparison.OrdinalIgnoreCase) ? "   " + L.T("at each corner") : "");
    }

    // ------------------------------------------------------------------ section summaries

    public static string SummaryOfState(JsonObject state, bool first)
    {
        var parts = new List<string> { Json.Str(state, "id", "?") };
        if (first) parts.Add(L.T("first state"));
        if (Json.Str(state, "message").Length > 0) parts.Add(L.T("chat message"));
        if (Json.Str(state, "bark").Length > 0) parts.Add(L.T("speech"));
        if (Json.Str(state, "emote").Length > 0) parts.Add(L.F("icon {0}", Json.Str(state, "emote")));
        if (Json.Bool(state, "selfDestruct")) parts.Add(L.T("blows up"));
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
        if (fire != null && fire["rateMult"] != null && Math.Abs(Json.Num(fire, "rateMult", 1) - 1) > 1e-6)
            parts.Add(L.F("rate x{0}", Json.Num(fire, "rateMult", 1).ToString("0.##", CultureInfo.InvariantCulture)));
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
        return count + " x " + unit + "   " + (place.Length == 0 ? "behind" : place);
    }

    public static string SummaryOfLook(JsonObject state)
    {
        var parts = new List<string>();
        if (Json.Str(state, "effect").Length > 0) parts.Add(L.F("effect {0}", Json.Str(state, "effect")));
        if (Json.Str(state, "homing").Length > 0) parts.Add(L.F("homing {0}", Json.Str(state, "homing")));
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
        List<JsonObject> conditions = Json.Objects(Json.ArrOrNull(transition, "when")).ToList();
        string when = conditions.Count == 0 ? L.T("always") : string.Join(" " + L.T("and") + " ", conditions.Select(DescribeCondition));
        return "→ " + to + "   " + L.T("when") + " " + when;
    }

    public static string DescribeCondition(JsonObject condition)
    {
        string type = Json.Str(condition, "type", "always");
        AiOption? option = AiCatalog.ConditionTypes.FirstOrDefault(o => o.Id == type);
        string label = option == null ? type : L.T(option.Label);
        string text = label;
        if (type == "summonerInState")
        {
            string wanted = Json.Str(condition, "state").Trim();
            text += " " + (wanted.Length == 0 ? "?" : "\"" + wanted + "\"");
        }
        else if (type != "always" && type != "hasTarget")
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
