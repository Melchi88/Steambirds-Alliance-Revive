namespace SteambirdsAi;

// One choice of a list (a way to move, a kind of condition) with the text the editor shows.
public sealed class AiOption
{
    public AiOption(string id, string label, string help)
    {
        Id = id;
        Label = label;
        Help = help;
    }

    public string Id { get; }
    public string Label { get; }
    public string Help { get; }
}

// Everything an AI file may use. The server runs these; the launcher editor builds its lists from them, so a new move
// or condition is added here, in AiRuntime and in the editor texts (L.T), and nowhere else.
public static partial class AiCatalog
{
    public const int FormatVersion = 1;
    public const string BehaviorsFolder = "behaviors";
    public const string BrainsFolder = "brains";
    public const string FormationsFolder = "formations";
    // Inside brains\: generic\ (AIs that work for any unit), world\ (AIs of open-world units) and dungeons\<name>\ (one folder
    // per dungeon; the tutorial is a dungeon too). Every brain file name (without the folder) is its id and must be unique.
    public const string GenericFolder = "generic";
    public const string WorldFolder = "world";
    public const string DungeonsFolder = "dungeons";
    // original\: boss scripts converted from the game's old config versions (docs/original-boss-ai.md). They only run when nobody
    // made an AI for the unit, or when a map names them.
    public const string OriginalFolder = "original";
    public const string PackageKind = "steambirds-ai-package";

    public static readonly AiOption[] MoveModes =
    {
        new AiOption("orbit", "Orbit the player",
            "Flies to a circle around the player and goes around it. Far away it approaches in a straight line. Uses: distance, deviation, speed, farSpeed, farFactor, spin."),
        new AiOption("orbitLeader", "Orbit the group leader",
            "Flies to a circle around the leader of its group and goes around it (the escorts of a group of the open world). Without a leader it circles the player on a wider circle. Uses: distance, deviation, speed, farSpeed, farFactor, spin."),
        new AiOption("approach", "Go for the player",
            "Flies straight at the player, a little ahead of where the plane is going. Uses: speed, lead."),
        new AiOption("straight", "Keep going straight",
            "Does not turn toward anything: keeps flying where it points (a pass through the player). Uses: speed."),
        new AiOption("wander", "Wander around a place",
            "Picks a random point around a place, flies there, and picks another. The place is where the unit was born (home) unless around says the player, the summoner or the group leader; a place that is not there (no player, the summoner died) is replaced by home. The points follow the place when it moves, unless absolute is on: then each point is picked around the place as it is at that moment and stays where it is on the map. Uses: around, absolute, distance (radius), interval, speed."),
        new AiOption("hold", "Stay still",
            "Does not move, only turns. Facing says where to: the player (a turret), away from the player, or a heading picked at random each time the state starts. Uses: facing (or face)."),
        new AiOption("arc", "Fly an arc",
            "Flies on a heading that keeps turning: curve degrees per second, to the side spin picks (spin 0 tosses a coin each time the state starts). It starts on the heading the unit has, so a state before it (a hold that points somewhere) aims the arc. Uses: curve, spin, speed."),
        new AiOption("course", "Fly a straight course",
            "Flies one straight line that nothing bends: the room, the walls and the other enemies do not hold it back, so it can cross a dungeon and leave it. The line is the way the unit points when the state starts (the way it flew in), turned by Turn angle to the side Turns picks. The turn is a curve of Curve degrees per second. Keep pace with the drill copies the drill's speed, stopping when it stops. Uses: side, angle, curve, speed, keepPace."),
        new AiOption("flee", "Run away",
            "Flies away from the player. The direction updates every moment, so the unit keeps turning as the player moves. Uses: speed."),
        new AiOption("dash", "Dash on a locked heading",
            "Flies straight on a heading chosen once when the state starts, and slides along it while the body turns to face it, so a slow turn does not eat the distance. Facing says which heading: away from the player, toward the player, a random heading, or empty to keep the way it already points. Entering the state again picks the heading again. Uses: facing, speed."),
        new AiOption("toss", "Thrown to a spot",
            "Flies once to a spot, fast at first and slowing to a stop there, like a grenade or a missile. The spot is the \"Lands at\" point of the summon line that made the unit; without one it is Distance units along the heading facing picks (player, away, random, or empty for the way it already points). Walls do not stop it. The unit points along its flight unless Spin degrees/s tumbles it. Uses: duration (flight time), distance, facing, spinRate."),
        new AiOption("home", "Go back home",
            "Flies to the place where the unit was born and circles there. Uses: speed."),
        new AiOption("toMarker", "Fly to a marker", AiWorldHelp.ToMarker),
        new AiOption("path", "Follow a path",
            "Flies through the points of \"points\" and starts again, or stops at the last one when loop is off. Each point is [x, y] relative to where the unit was born, or, with frame entry, to where it is and the way it points when the state starts. Uses: points, frame, loop, speed."),
        new AiOption("zigzag", "Zigzag toward the player",
            "Straight dashes toward the player, swapping side after each one. Uses: distance (length of a dash), deviation (how wide), speed, pause, jitter."),
        new AiOption("steps", "Walk a shape",
            "Straight steps of a fixed length, then a turn by a fixed angle, and the same again. The path does not follow the player. Square turns 90 degrees, hexagon 60, triangle 120, octagon 45. Grid turns 90 degrees left or right at random and stays on a lattice. Custom uses the angle you type. Spin 1 turns right and -1 turns left, so a square, hexagon, triangle or octagon closes. On Custom, spin 0 alternates. A summon line set to corner appears at each turn. Uses: shape, distance, angle, spin, pause, speed."),
        new AiOption("builtin", "Built-in flight",
            "Runs one of the server's built-in flights (the \"behavior\" of the unit type, or the one named in \"builtin\": chase, circle, charge, turret, route, kamikaze, patrol, escort). Uses: builtin, speedMult. In the simulator it is only an approximation.")
    };

    // path: what the points are measured from (AiMove.Frame).
    public static readonly AiOption[] PathFrames =
    {
        new AiOption("", "where it was born, on the map",
            "Each point is x to the right of the map and y up the map, from where the unit was born."),
        new AiOption("entry", "where it is when the state starts, turned with it",
            "Each point is x to the unit's right and y ahead of it, from where it is and the way it points when the state starts. Entering the state again measures it again, so the same path can be flown from anywhere, toward wherever the unit faces (Kai's dash through his red circles).")
    };

    public static bool IsPathFrame(string? id) => PathFrames.Any(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    // When a state's warning plays again after the start (AiStateFile.WarningOn).
    public static readonly AiOption[] WarningTimes =
    {
        new AiOption("", "on a timer", "Again every \"Warning again every\" seconds while the state lasts."),
        new AiOption("corner", "at each corner",
            "Again each time the move reaches a corner: a path reaches one of its points, a zigzag dash ends or a steps move ends a straight step. The timer is not read. A sound of the game played this way marks each turn (enemyDashMedium: Kai at each red circle).")
    };

    public static bool IsWarningTime(string? id) => WarningTimes.Any(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    // The places a move's "around" can name (orbit: the circle is around it, empty = the player; wander: the unit wanders around it,
    // empty = home).
    public static readonly string[] AroundPlaces = { "player", "summoner", "summonerSummoner", "leader", "home" };

    public static bool IsAroundPlace(string? id) =>
        AroundPlaces.Contains((id ?? "").Trim(), StringComparer.OrdinalIgnoreCase) || IsMarkerAround(id);

    // The built-in flights a state can ask for (the behaviors of the server).
    public static readonly string[] BuiltinFlights = { "chase", "circle", "charge", "turret", "route", "kamikaze", "patrol", "escort", "fixed", "idle", "mine" };

    // steps: the closed shapes and the two open ones (grid wanders, custom uses Angle).
    public static readonly string[] StepShapes = { "square", "hexagon", "triangle", "octagon", "grid", "custom" };

    public static bool IsStepShape(string? id) => StepShapes.Any(o => string.Equals(o, id, StringComparison.OrdinalIgnoreCase));

    // hold: where the unit turns to (AiMove.Facing). Empty is decided by face (the player, or nowhere).
    public static readonly AiOption[] HoldFacings =
    {
        new AiOption("", "by the face switch",
            "The player when face is on, otherwise the way it already points."),
        new AiOption("player", "toward the player", "Turns to the player, whatever the face switch says."),
        new AiOption("away", "away from the player", "Turns its back to the player."),
        new AiOption("random", "a random heading",
            "A new heading each time the state starts. A transition with the turned condition waits until the unit points there.")
    };

    public static bool IsHoldFacing(string? id) => HoldFacings.Any(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    // course: the side the unit turns to when the state starts (AiMove.Side).
    public static readonly AiOption[] CourseSides =
    {
        new AiOption("", "straight on", "No turn: it keeps the way it points when the state starts."),
        new AiOption("left", "to its left", "Turns Turn angle degrees to its left."),
        new AiOption("right", "to its right", "Turns Turn angle degrees to its right."),
        new AiOption("out", "away from the middle of its room",
            "Turns Turn angle degrees to the side that leads away from the middle of its room, so a unit on the left of the passage leaves to the left and one on the right leaves to the right. In the open world, away from where it was born.")
    };

    public static bool IsCourseSide(string? id) => CourseSides.Any(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    // Where a summon line puts its units (AiSummonEntry.Place). The label is the short text the editor shows next to the id; the
    // places of a formation (point:<formation>/<id>, member:<id>) are not listed here, the editor adds them from the formation files.
    public static readonly AiOption[] SummonPlaces =
    {
        new AiOption("behind", "behind the summoner",
            "Behind the summoner, Distance away. Several units fan out 40 degrees apart. The default when Place is empty."),
        new AiOption("front", "in front of the summoner", "In front of the summoner, Distance away. Several units fan out 40 degrees apart."),
        new AiOption("left", "on the summoner's left", "On the summoner's left, Distance away. Several units fan out 40 degrees apart."),
        new AiOption("right", "on the summoner's right", "On the summoner's right, Distance away. Several units fan out 40 degrees apart."),
        new AiOption("ring", "on a circle, in fixed slots",
            "On a circle of radius Distance around the summoner. The circle is cut into At most alive equal slots (Amount each time when At most alive is 0) and each new unit takes the first slot no live unit of this line holds, so the ring fills up and a freed slot is refilled. Angle is where slot 0 sits on the map (0 = up, clockwise)."),
        new AiOption("random", "random spot inside the circle",
            "A random point anywhere inside a circle of radius Distance around the summoner, spread evenly. Each unit gets its own point. Distance 0 means 5."),
        new AiOption("near", "random spot, close to the middle",
            "A random point within Distance of the summoner, most of them close to it. Distance 0 puts them on the summoner."),
        new AiOption("here", "on the summoner, facing up",
            "On the summoner itself, facing up the map, so a fixed gun keeps the pattern it was built with (the Laser Fence). Distance is not read.")
    };

    // Which way a summon line points the units it creates (AiSummonEntry.Facing); Turn is added to it. Empty is the unit's own default.
    public static readonly AiOption[] SummonFacings =
    {
        new AiOption("", "the unit's own way",
            "Each unit is born the way its type is: facing the player, or up the map for a fixed pattern (and for here)."),
        new AiOption("same", "the same way as the summoner",
            "The summoner's heading when the units appear, so they fly off the way their summoner points. Turn is added."),
        new AiOption("away", "away from the summoner",
            "Pointing straight out from the summoner, so units placed on a circle fly outward. On the summoner itself it is the summoner's heading. Turn is added."),
        new AiOption("toward", "toward the summoner",
            "Pointing at the summoner. On the summoner itself it is the summoner's heading. Turn is added."),
        new AiOption("map", "a fixed heading on the map",
            "Turn is the heading itself, in degrees: 0 = up the map, 90 = right, 180 = down, -90 = left.")
    };

    public static AiOption? SummonFacing(string? id) =>
        SummonFacings.FirstOrDefault(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    public static AiOption? SummonPlace(string? id) =>
        SummonPlaces.FirstOrDefault(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    // Icons a state can show over the unit's head (AiStateFile.Emote): the quick chats of the client's configBinary ("quick_chat",
    // build 201219) that draw a picture over a unit. The two Enemy_ ones are hidden from the players' emote wheel and were made for
    // enemies; the others are the players' emotes. Left out: A, B, C and D (lines of text) and RRR (drawn on the screen, not over the
    // unit). The game reads the id with its case (EmoteId gives the listed spelling).
    public static readonly AiOption[] Emotes = BuildEmotes();

    // Seconds the game shows a quick chat (QuickChatConfig.duration): 5 unless the config says otherwise.
    private static readonly Dictionary<string, float> EmoteDurations =
        new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase) { ["Wings"] = 3f, ["RallyPremium"] = 8f };

    private static AiOption[] BuildEmotes()
    {
        var list = new List<AiOption>
        {
            new AiOption("Enemy_Exclamation", "red ! over the head, for enemies",
                "The red exclamation mark the original enemies showed over their heads when they noticed a player (the Loose Bomb of the Bomb Factory)."),
            new AiOption("Enemy_Health", "red + over the head, for enemies",
                "The other quick chat the game made for enemies: a red cross, the sign of health.")
        };
        string[] players =
        {
            "Warning", "Caution", "Charge", "Explode", "Blast", "Dizzy", "Sleepy", "Time", "Shield", "RIP", "DeathWreath", "OutOfSteam",
            "ThumbsUp", "ThumbsDown", "Wave", "LOL", "MusicNotes", "Disco", "Pizza", "FirstPlace", "Wings", "LoveCommon", "LoveEpic",
            "RainbowHearts", "LoveFireworks", "PurpleFireworks", "FireworksEpic", "LaunchConfetti", "RallyPremium"
        };
        foreach (string id in players)
            list.Add(new AiOption(id, "player emote", "One of the players' emotes of the game, shown over the unit."));
        return list.ToArray();
    }

    public static AiOption? Emote(string? id) =>
        Emotes.FirstOrDefault(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    // The id as the game spells it when it is in the list, else the text as written (trimmed). Empty = no icon.
    public static string EmoteId(string? id) => Emote(id)?.Id ?? (id ?? "").Trim();

    // How long the game shows that icon.
    public static float EmoteSeconds(string? id) =>
        EmoteDurations.TryGetValue((id ?? "").Trim(), out float seconds) ? seconds : 5f;

    public static readonly AiOption[] ConditionTypes =
    {
        new AiOption("always", "Always", "Always true. The transition happens at once."),
        new AiOption("timeInState", "Time in this state (s)",
            "True after this many seconds in the state. With \"max\" the time is picked at random between value and max each time the state starts."),
        new AiOption("playerWithin", "Player closer than",
            "True when a player is closer than this distance (units). False when there is no player."),
        new AiOption("playerBeyond", "Player farther than",
            "True when a player exists and is farther than this distance (units)."),
        new AiOption("hasTarget", "Has a player to look at",
            "True while a live player is in the dungeon. Use \"not\" for: the player is gone."),
        new AiOption("healthBelow", "Health below (0-1)", "True when the health fraction is at or under the value (0.5 = half)."),
        new AiOption("healthAbove", "Health above (0-1)", "True when the health fraction is at or over the value."),
        new AiOption("recentlyHit", "Was hit in the last (s)", "True when the unit took damage in the last value seconds. The hit that just made the unit enter this state still counts, so a transition back into the same state would fire at once. Use \"Hit since this state started\" for a new hit."),
        new AiOption("recentlyHealed", "Healed in the last (s)",
            "True when the unit got health back, or gave health to another unit (a repair drone), in the last value seconds."),
        new AiOption("hitInState", "Hit since this state started",
            "True when the unit took damage after this state started. The hit that caused the transition into the state does not count, so a transition back into the same state runs once per new hit (it summons again and the timer starts over)."),
        new AiOption("damageTaken", "Damage taken at least (0-1)",
            "True once hits took this share of the unit's maximum health (0.2 = a fifth), counted from when this state started. \"Within the last (s)\" counts only that many seconds instead, and \"From the damage mark\" counts from the last state that marked it. Healing does not take it back, and a hit the shield or a damage multiplier of 0 ignored never counted."),
        new AiOption("damageTakenPoints", "Damage taken at least (health points)",
            "The same as \"Damage taken at least (0-1)\", counted in health points of the unit instead of a share of its maximum health."),
        new AiOption("facingTarget", "Facing the player (degrees)", "True when the player is inside this angle in front of the unit."),
        new AiOption("playerInArc", "Player inside an arc",
            "True when a player is inside the arc from \"Arc from\" to \"Arc to\", measured in degrees clockwise from the unit's nose (-180 to 180; from above to wraps behind it; 0 and 0 = any side), and not farther than the value (0 = any distance). The shoulder mines of Sneezy wait for a player in such an arc. Use \"not\" for: nobody is in the arc."),
        new AiOption("playersNear", "Players near (count)",
            "True when at least \"Players\" players (1 when empty) are within the value (a distance in game units) of the unit. Every live player of the room counts, not only the nearest. Use it for a phase that starts when a crowd comes near. Use \"not\" for: fewer than that many are near."),
        new AiOption("turned", "Pointing where it wanted (degrees)",
            "True when the unit points within this angle of the heading a stay-still state turns to, or of the heading a dash locked when it started. In a state with no heading of its own it is the same as facing the player."),
        new AiOption("summonerInState", "Summoner is in state",
            "For a summoned unit: true while its summoner's AI is in the state named in \"state\" (the bombs of the Bomb Kitten explode when it starts its next round). False when the unit has no live summoner."),
        new AiOption("summonInState", "A summon of its own is in state",
            "True while a live unit this unit summoned has its AI in the state named in \"state\" (Jinn changes his gun while his Flame Disc is open). Unit, when set, looks only at that kind. False when none is alive."),
        new AiOption("signaled", "Formation signals",
            "For a piece of a formation: true while the formation tells it the word in \"signal\" (a Signal rule of the Formation tab, usually limited to some states of the formation). Use \"not\" for: the signal stopped."),
        new AiOption("receive", "Heard a word from another unit", AiWorldHelp.Receive),
        new AiOption("nearMarker", "Marker closer than (units)", AiWorldHelp.NearMarker),
        new AiOption("farMarker", "Marker farther than (units)", AiWorldHelp.FarMarker),
        new AiOption("variableBelow", "Variable is below", AiWorldHelp.VariableBelow),
        new AiOption("variableAtLeast", "Variable is at least", AiWorldHelp.VariableAtLeast),
        new AiOption("variableEquals", "Variable equals", AiWorldHelp.VariableEquals),
        new AiOption("typeNear", "Units of a kind within (units)", AiWorldHelp.TypeNear),
        new AiOption("allyNear", "Other enemies within (units)", AiWorldHelp.AllyNear),
        new AiOption("buffedEnemiesNear", "Players with a buff within (units)", AiWorldHelp.BuffedEnemiesNear),
        new AiOption("nearParent", "Summoner closer than (units)", AiWorldHelp.NearParent),
        new AiOption("childrenBelow", "Units it summoned: fewer than", AiWorldHelp.ChildrenBelow),
        new AiOption("childrenAtLeast", "Units it summoned: at least", AiWorldHelp.ChildrenAtLeast),
        new AiOption("descendantsBelow", "Its summons and theirs: fewer than", AiWorldHelp.DescendantsBelow),
        new AiOption("descendantsAtLeast", "Its summons and theirs: at least", AiWorldHelp.DescendantsAtLeast),
        new AiOption("familyBelow", "Whole summon family: fewer than", AiWorldHelp.FamilyBelow),
        new AiOption("familyAtLeast", "Whole summon family: at least", AiWorldHelp.FamilyAtLeast),
        new AiOption("summonerDead", "Summoner died",
            "For a summoned unit: true once its summoner is dead or gone (a unit that wanders around its summoner goes for the player when the summoner dies). False while the summoner lives, and for a unit nobody summoned. Use \"not\" for: the summoner is still alive."),
        new AiOption("summonsAtMost", "Own summons alive at most",
            "True when the units this unit summoned that are still alive number at most this value (0 = all of them are dead). Unit and role, when set, count only that kind."),
        new AiOption("siblingsAtMost", "Summoner's other summons alive at most",
            "For a summoned unit: the other live units its summoner summoned number at most this value. Unit, when set, counts only that summon type. True when this unit was not summoned."),
        new AiOption("siblingWithin", "Summoner's other summon within (units)",
            "For a summoned unit: true when another live unit its summoner summoned is at most this many units away, center to center (a missile that touches a bubble of the same boss). Unit, when set, looks only at that summon type. A unit gone down (downedState) does not count. False when this unit was not summoned."),
        new AiOption("visited", "Has been in state",
            "True once the state named in \"state\" has started at least once in this unit's life, even if it left it long ago. With \"not\" it runs a transition only once: a health breakpoint (health at or under 75% and not visited the state it leads to)."),
        new AiOption("legsDone", "Dashes done at least",
            "True after this many zigzag dashes in the state, after a path has reached this many points, or after a steps move has finished this many straight steps."),
        new AiOption("outsideRoom", "Outside its room by (units)",
            "True once the unit is more than this many units outside the room it was placed in (0 = as soon as it crosses the edge). A unit with no room (the open world) is never outside. In the simulator the room is a square of 30 by 30 units around where the unit was born."),
        new AiOption("routeDone", "Route is finished",
            "True once a route flown once has reached its last point and the unit has stopped there. False while it is still on the way, and for a unit that is not flying a route. The simulator never finishes a route."),
        new AiOption("outsideArena", "Past the arena edge by (units)",
            "True once the unit is at least this many units past the edge of the square the server keeps units in (0 = as soon as it reaches the edge; a negative value = that many units before it). In the open world that is the arena square of enemies.json (40 units from its middle); in a dungeon the room the unit was placed in. Only a unit on a course gets past it (a course is not held inside). In the simulator the square is 40 units around where the main unit was born."),
        new AiOption("summonerWithin", "Closer to its summoner than (units)",
            "For a summoned unit: true once it is at most this many units from its summoner, center to center (Jinn's small Flame Discs circle tight again when they are back at their disc). False while the summoner is dead or gone, and for a unit nobody summoned."),
        new AiOption("summonerBeyond", "Farther from its summoner than (units)",
            "For a summoned unit: true once it is more than this many units from its summoner, center to center, wherever that summoner stands (the lanes of Kai's Tidal Destroyers end 40 units from Kai). False while the summoner is dead or gone, and for a unit nobody summoned."),
        new AiOption("chance", "Chance per second (0-1)", "Every second the transition happens with this probability (0.5 = about once every two seconds).")
    };

    public static bool IsMoveMode(string? id) => MoveModes.Any(o => string.Equals(o.Id, id, StringComparison.Ordinal));

    // Sound groups of the game's own audio bank that its code is known to play (the server's /sound lists the same ones). Any other name of the
    // bank works too; a name the game does not have plays nothing.
    public static readonly string[] GameSounds =
    {
        "Ui back", "Ui activate selection", "Ui options_open", "Ui options_close",
        "Inventory Open", "Inventory Close", "Player Drop Item", "Player Swap Item", "Player Equip",
        "Pickup Lower Tier", "Pickup Current Tier", "Pickup Higher Tier", "Pickup Full",
        "Out of steam", "No Ammo", "Player Low Health Warning",
        "Teleport - Rebel City", "Teleport - Another Player",
        "Stinger Overworld Enter New Area", "Stinger Mission Objective", "New mission pop up appear",
        "Chat Message", "Chat Speech Bubble"
    };

    public static bool IsConditionType(string? id) => ConditionTypes.Any(o => string.Equals(o.Id, id, StringComparison.Ordinal));

    // File name and id of a brain or behavior: lowercase letters, digits and "_".
    // The id an "ai" field means: the id itself, or the file name at the end of a path inside brains\ ("generic/generic_chase",
    // "dungeons\arena\dungeon_arena_swarmboss"). The file name is the id, whatever folder the file is in.
    public static string IdOfReference(string? reference)
    {
        string text = (reference ?? "").Trim();
        int cut = Math.Max(text.LastIndexOf('/'), text.LastIndexOf('\\'));
        if (cut >= 0) text = text.Substring(cut + 1);
        if (text.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) text = text.Substring(0, text.Length - 5);
        // The launcher's lists show "id  (made for this unit)". That label is never part of an id: a map saved with it still means the id.
        int label = text.IndexOf(" (", StringComparison.Ordinal);
        if (label > 0 && text.EndsWith(")", StringComparison.Ordinal)) text = text.Substring(0, label);
        return text.Trim();
    }

    // Two states of one AI never share a name. Case is ignored: "Attack" and "attack" are the same name (a transition's "to" is matched
    // exactly, so two names that differ only in case would only confuse whoever reads the file). The editor and the check of a brain
    // both use this.
    public static readonly StringComparer StateIdComparer = StringComparer.OrdinalIgnoreCase;

    // A state name that none of "taken" uses: the wanted one, else "<wanted>_2", "<wanted>_3"...
    public static string UniqueStateId(string? wanted, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()), StateIdComparer);
        string id = (wanted ?? "").Trim();
        if (id.Length == 0) id = "state";
        string candidate = id;
        for (int n = 2; used.Contains(candidate); n++) candidate = id + "_" + n;
        return candidate;
    }

    public static string CleanId(string? text)
    {
        var chars = new List<char>();
        foreach (char c in (text ?? "").Trim().ToLowerInvariant())
        {
            if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_') chars.Add(c);
            else if (c == ' ' || c == '-' || c == '.') chars.Add('_');
        }
        string id = new string(chars.ToArray()).Trim('_');
        return id.Length > 60 ? id.Substring(0, 60) : id;
    }
}
