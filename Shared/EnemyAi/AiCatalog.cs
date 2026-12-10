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
public static class AiCatalog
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
        new AiOption("wander", "Wander near home",
            "Picks a random point around the place where the unit was born, flies there, and picks another. Uses: distance (radius), interval, speed."),
        new AiOption("hold", "Stay still",
            "Does not move, only turns. Facing says where to: the player (a turret), away from the player, or a heading picked at random each time the state starts. Uses: facing (or face)."),
        new AiOption("arc", "Fly an arc",
            "Flies on a heading that keeps turning: curve degrees per second, to the side spin picks (spin 0 tosses a coin each time the state starts). It starts on the heading the unit has, so a state before it (a hold that points somewhere) aims the arc. Uses: curve, spin, speed."),
        new AiOption("flee", "Run away",
            "Flies away from the player. Uses: speed."),
        new AiOption("home", "Go back home",
            "Flies to the place where the unit was born and circles there. Uses: speed."),
        new AiOption("path", "Follow a path",
            "Flies through the points of \"points\" (each one [x, y] relative to where the unit was born) and starts again. Uses: points, speed."),
        new AiOption("zigzag", "Zigzag toward the player",
            "Flies toward the player, swapping side every few seconds. Uses: deviation (how wide), interval, speed."),
        new AiOption("steps", "Walk a shape",
            "Straight steps of a fixed length, then a turn by a fixed angle, and the same again. The path does not follow the player. Square turns 90 degrees, hexagon 60, triangle 120, octagon 45. Grid turns 90 degrees left or right at random and stays on a lattice. Custom uses the angle you type. Spin 1 turns right and -1 turns left, so a square, hexagon, triangle or octagon closes. On Custom, spin 0 alternates. A summon line set to corner appears at each turn. Uses: shape, distance, angle, spin, pause, speed."),
        new AiOption("builtin", "Built-in flight",
            "Runs one of the server's built-in flights (the \"behavior\" of the unit type, or the one named in \"builtin\": chase, circle, charge, turret, route, kamikaze, patrol, escort). Uses: builtin, speedMult. In the simulator it is only an approximation.")
    };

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
        new AiOption("recentlyHit", "Was hit in the last (s)", "True when the unit took damage in the last value seconds."),
        new AiOption("facingTarget", "Facing the player (degrees)", "True when the player is inside this angle in front of the unit."),
        new AiOption("turned", "Pointing where it wanted (degrees)",
            "True when the unit points within this angle of the heading a stay-still state turns to (the random heading, away from the player or the player). In a state with no heading of its own it is the same as facing the player."),
        new AiOption("summonerInState", "Summoner is in state",
            "For a summoned unit: true while its summoner's AI is in the state named in \"state\" (the bombs of the Bomb Kitten explode when it starts its next round). False when the unit has no live summoner."),
        new AiOption("summonsAtMost", "Own summons alive at most",
            "True when the units this unit summoned that are still alive number at most this value (0 = all of them are dead). Unit and role, when set, count only that kind."),
        new AiOption("siblingsAtMost", "Summoner's other summons alive at most",
            "For a summoned unit: the other live units its summoner summoned number at most this value. Unit, when set, counts only that summon type. True when this unit was not summoned."),
        new AiOption("legsDone", "Dashes done at least",
            "True after this many zigzag dashes in the state, after a path has reached this many points, or after a steps move has finished this many straight steps."),
        new AiOption("chance", "Chance per second (0-1)", "Every second the transition happens with this probability (0.5 = about once every two seconds).")
    };

    public static bool IsMoveMode(string? id) => MoveModes.Any(o => string.Equals(o.Id, id, StringComparison.Ordinal));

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
