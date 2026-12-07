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

    // Move, fire and contact: the whole of a behavior. A state without a behavior file has these in itself.
    public static IEnumerable<FieldSpec> Behavior()
    {
        yield return FieldSpec.Header("Movement");
        yield return new FieldSpec("move.mode", "Mode", FieldKind.Choice)
        {
            Choices = () => AiCatalog.MoveModes.Select(o => o.Id),
            AllowEmpty = false,
            Help = string.Join("\n", AiCatalog.MoveModes.Select(o => o.Id + ": " + L.T(o.Help)))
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
            Help = "orbit: 1 goes around clockwise, -1 counter-clockwise, 0 picks at random for each unit. steps: 1 turns right at each corner, -1 turns left, so a square, hexagon, triangle or octagon closes. On Custom, 0 alternates left and right. Grid ignores this.",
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

        yield return FieldSpec.Header("Weapons");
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

    // What a state summons, and the look it turns on. The shield is AiFields.Shield, its own tab.
    public static IEnumerable<FieldSpec> Summons(Func<string> summonUnit)
    {
        yield return FieldSpec.Header("Summons");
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
            Choices = () => UnitLists.Places(),
            ChoiceLabel = PlaceLabel,
            PlainIds = true,
            Writer = WritePlace,
            DropDownWidth = 520,
            Help = "Where the units appear. Each place says what it does next to its name. random spreads them anywhere inside a circle of radius Summon distance; near gathers them close to the summoner; ring and around put them evenly on that circle; here puts them on the summoner, facing up the map, so a fixed gun keeps its pattern. A formation point is point:formation/id and sits there (x to the right, y in front of this unit). Empty = behind. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
        yield return Number("summonDistance", "Summon distance", 5, 0, 80, 0.5,
            "How far from the summoner they appear: the radius of the circle for random, near, ring and around. 0 = 5 (near: 0 puts them on the summoner). Gray for here and the places of a formation, which ignore it, and when this line summons nothing.",
            SummonDistance);
        yield return Number("summonAngle", "Summon angle", 0, -360, 360, 5,
            "Where a ring or around starts, in degrees. Gray for every other place, and when this line summons nothing.",
            SummonAngle);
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

        yield return FieldSpec.Header("Look and weapons");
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
        yield return FieldSpec.Header("When this unit dies (whole AI, every state)");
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
        yield return FieldSpec.Header("The unit (whole AI, every state)");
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
            "How far from the spot they appear: the radius of the circle for random, near, ring and around. 0 = 5 (near: 0 puts them on the spot). Gray for here, which ignores it, and when this line leaves nothing.",
            data => DeathLineLive(data) && !AiSummonEntry.IsHere(DeathPlaceOf(data)));
        yield return Number("angle", "Summon angle", 0, -360, 360, 5,
            "Where a ring or around starts, in degrees. Gray for every other place, and when this line leaves nothing.",
            data => DeathLineLive(data) && DeathPlaceOf(data) is "ring" or "around");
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

    public static IEnumerable<FieldSpec> BrainInfo(Func<IEnumerable<string>> stateIds)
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
    }

    public static IEnumerable<FieldSpec> State(Func<IEnumerable<string>> behaviorIds)
    {
        yield return new FieldSpec("id", "State name", FieldKind.Text) { Help = "Name of the state. Transitions and the \"first state\" refer to it." };
        yield return new FieldSpec("behavior", "Behavior (file)", FieldKind.Choice)
        {
            Choices = behaviorIds,
            AllowEmpty = true,
            Help = "The behavior the state acts like: one that lives inside this AI (made with \"New behavior...\") or a file of the behaviors folder. Empty = the state has its own values (the \"Behavior values\" tab)."
        };
        yield return new FieldSpec("selfDestruct", "Blows up when it starts", FieldKind.Bool)
        {
            Help = "The unit explodes (no XP, no loot) as soon as it enters this state: a fuse."
        };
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
            Help = string.Join("\n", AiCatalog.ConditionTypes.Select(o => o.Id + ": " + L.T(o.Help)))
        };
        yield return new FieldSpec("value", "Value", FieldKind.Number) { Increment = 0.5, Help = "Seconds, distance, a fraction or degrees, depending on the condition." };
        yield return new FieldSpec("max", "Up to (random)", FieldKind.OptionalNumber)
        {
            Help = "timeInState only: the time is picked at random between value and this number, each time the state starts."
        };
        yield return new FieldSpec("not", "Not (the opposite)", FieldKind.Bool) { Help = "The condition is true when it is NOT met." };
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
        if (mode is "orbit" or "orbitLeader") return true;
        return mode == "steps" && !ShapeOf(data).Equals("grid", StringComparison.OrdinalIgnoreCase);
    }

    // A movement field is active only for the modes that read it (the list is the "Uses:" of each mode in AiCatalog.MoveModes);
    // for the others it is greyed out.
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

    private static bool SummonAngle(JsonObject data)
    {
        if (!SummonLive(data)) return false;
        string place = SummonPlaceOf(data);
        return place.Equals("ring", StringComparison.OrdinalIgnoreCase) || place.Equals("around", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ShieldOn(JsonObject data) => Json.Bool(data, "shield");

    // ------------------------------------------------------------------ list texts

    public static string DescribeState(JsonObject state)
    {
        string id = Json.Str(state, "id", "?");
        string behavior = Json.Str(state, "behavior");
        string what = behavior.Length > 0 ? behavior : L.T("behavior values") + ": " + Json.Str(Json.ObjOrNull(state, "move"), "mode", "?");
        int transitions = Json.ArrOrNull(state, "transitions")?.Count ?? 0;
        string extras = (Json.Str(state, "summon").Length > 0 ? "  +" + L.T("summons") : "") + (Json.Bool(state, "shield") ? "  +" + L.T("shield") : "");
        return id + "   [" + what + "]" + extras + "   " + transitions + " " + L.T("transition(s)");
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
        if (type != "always" && type != "hasTarget")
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
