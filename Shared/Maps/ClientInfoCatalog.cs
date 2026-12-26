using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SteambirdsShared;

// What the client's event system understands (ClientEventManager, TimedEvents, ClientEventConditionEvaluator in the decompiled client):
// the triggers it raises, the condition codes and the reactions, with what each field of a condition or a reaction means. The map
// editor builds its drop-downs from these tables and ClientInfoRules checks a file against them, so they live once.
// The texts are English; the launcher translates the ones it shows.

public enum ClientFieldKind { Text, Number, Count, Seconds, Distance, Level }

// One field of a condition (slots name, value0, value1, value2) or of a reaction (parameter, asset, f0, f1, f2, rotation).
// Known = values the game itself uses (a suggestion list: other values still work unless NoOthers).
public sealed record ClientField(string Slot, string Label, ClientFieldKind Kind, string Hint = "", string[]? Known = null,
    bool NoOthers = false, float Default = 0f);

public sealed record ClientTriggerInfo(string Name, string Group, string Description, bool HasUnit = false, bool HasPosition = false);

public sealed record ClientConditionInfo(int Code, string Name, string Group, string Label, string Description, ClientField[] Fields)
{
    // And, Or and Not hold other conditions.
    public bool Composite => Code == 1 || Code == 2 || Code == 3;
}

public sealed record ClientReactionInfo(string Type, string Group, string Label, string Description, ClientField[] Fields,
    bool NeedsUnit = false);

public static class ClientInfoCatalog
{
    private static ClientField F(string slot, string label, ClientFieldKind kind, string hint = "", string[]? known = null,
        bool noOthers = false, float def = 0f) => new ClientField(slot, label, kind, hint, known, noOthers, def);

    private static ClientField Text(string slot, string label, string hint = "", string[]? known = null, bool noOthers = false) =>
        F(slot, label, ClientFieldKind.Text, hint, known, noOthers);

    private static ClientField Num(string slot, string label, ClientFieldKind kind, string hint = "", float def = 0f) =>
        F(slot, label, kind, hint, null, false, def);

    // ================================================================== triggers

    public const string GroupPilot = "Pilot and plane";
    public const string GroupCombat = "Fights";
    public const string GroupItems = "Items and inventory";
    public const string GroupControls = "Camera and controls";
    public const string GroupSocial = "Flocks";
    public const string GroupBuildings = "Buildings";
    public const string GroupWorld = "Places";
    public const string GroupTimers = "Timers";

    // The suggestions of the patterned triggers: the tile kinds the original data reacts to, and the building triggers it uses.
    public static readonly string[] TileKinds =
    {
        "beach", "lowlands", "lowlands2", "lowlands3", "midlands", "midlands2", "midlands3",
        "highlands", "highlands2", "highlands3", "mountains", "highmountains"
    };

    public static readonly IReadOnlyList<ClientTriggerInfo> Triggers = new List<ClientTriggerInfo>
    {
        new("welcome", GroupPilot, "When the pilot joins the server (once per login)."),
        new("on_player_gets_plane", GroupPilot, "Each time the pilot's plane appears (picking a plane, respawning).", true, true),
        new("levelup", GroupPilot, "When the pilot's plane levels up.", true, true),
        new("tutorial_first_crash", GroupPilot, "In the Nexus, after the pilot's first crash."),
        new("tutorial_supercharge_crash", GroupPilot, "In the Nexus, after a crash while using super speed."),
        new("show_mission_complete", GroupPilot, "When the unit the guidance arrow points to is destroyed (mission complete).", true, true),
        new("unit_killed", GroupCombat, "When any unit near the pilot dies.", true, true),
        new("unit_killed_ally", GroupCombat, "When an ally near the pilot dies.", true, true),
        new("unit_killed_enemy", GroupCombat, "When an enemy near the pilot dies.", true, true),
        new("danger", GroupCombat, "When an enemy much stronger than the plane comes close.", true, true),
        new("pickup_health", GroupItems, "When the pilot picks up health.", true, true),
        new("pickup_energy", GroupItems, "When the pilot picks up energy.", true, true),
        new("pickup_lootbag", GroupItems, "When the pilot picks up a loot bag.", true, true),
        new("pickup_item", GroupItems, "When the pilot picks up an item.", true, true),
        new("consume", GroupItems, "When the pilot uses a consumable.", true, true),
        new("equip_auto", GroupItems, "When an item is equipped by itself.", true, true),
        new("equip_manual", GroupItems, "When the pilot equips an item.", true, true),
        new("inventory_full", GroupItems, "When a pickup fails because the inventory is full."),
        new("open_inventory", GroupItems, "When the pilot opens the inventory."),
        new("open_inventory_full", GroupItems, "When the pilot opens the whole inventory (with the storage side)."),
        new("close_inventory", GroupItems, "When the pilot closes the inventory."),
        new("chill", GroupItems, "When the pilot opens the chill menu."),
        new("crafter_opened", GroupItems, "When the pilot opens the Workshop.", true, true),
        new("pilot_school_opened", GroupItems, "When the pilot opens the Pilot School."),
        new("zoom_in", GroupControls, "When the camera zooms in."),
        new("zoom_out", GroupControls, "When the camera zooms out."),
        new("chat", GroupControls, "When the pilot sends a chat message."),
        new("input_chill", GroupControls, "When the pilot presses the chill key.", false, true),
        new("input_returnhome", GroupControls, "When the pilot presses the return-home key.", false, true),
        new("input_teleport", GroupControls, "When the pilot presses the teleport key.", false, true),
        new("input_quick_heal", GroupControls, "When the pilot presses the quick-heal key.", false, true),
        new("input_gif_capture", GroupControls, "When the pilot presses the GIF capture key."),
        new("portal", GroupWorld, "When a portal appears on the pilot's screen.", true, true),
        new("flock_join", GroupSocial, "When the Flock Hall offers to join a flock."),
        new("flock_create", GroupSocial, "When the Flock Hall offers to create a flock."),
        new("show_flock_join", GroupSocial, "When the pilot opens the join-a-flock page."),
        new("show_flock_create", GroupSocial, "When the pilot opens the create-a-flock page."),
        new("flock_joined", GroupSocial, "When the pilot joins a flock."),
        new("flock_joined_pending", GroupSocial, "When the pilot's request to join a flock is waiting for approval."),
        new("flock_joined_non_pending", GroupSocial, "When the pilot joins a flock with no approval needed."),
        new("flock_created", GroupSocial, "When the pilot creates a flock."),
        new("notify_zombie_flock", GroupSocial, "When the server says the pilot's flock has no leader."),
        new("tavern", GroupBuildings, "While the pilot is near the Pub (repeats every few seconds).", true, true),
        new("tavern_opened", GroupBuildings, "When the pilot opens the Pub.", true, true),
        new("store", GroupBuildings, "While the pilot is near a store.", true, true),
        new("store_docked", GroupBuildings, "When the pilot docks at a store.", true, true),
        new("hangar", GroupBuildings, "While the pilot is near the Hangar.", true, true),
        new("hangar_docked", GroupBuildings, "When the pilot docks at the Hangar.", true, true),
        new("storage", GroupBuildings, "While the pilot is near a storage carrier.", true, true),
        new("storage_docked", GroupBuildings, "When the pilot docks at a storage carrier.", true, true),
        new("crafter", GroupBuildings, "While the pilot is near the Workshop.", true, true),
        new("pilot_school", GroupBuildings, "While the pilot is near the Pilot School.", true, true),
        new("megacarrier", GroupBuildings, "While the pilot is near the mega carrier.", true, true),
        new("flockhall", GroupBuildings, "While the pilot is near the Flock Hall.", true, true),
        new("combatsim", GroupBuildings, "While the pilot is near the Combat Sim.", true, true),
        new("combatsim_opened", GroupBuildings, "When the pilot opens the Combat Sim.", true, true)
    };

    // Triggers whose name has a part the author picks: "<prefix><something>".
    public sealed record TriggerPattern(string Prefix, string Group, string Description, string Part, string[] Suggestions, bool HasUnit, bool HasPosition);

    public static readonly IReadOnlyList<TriggerPattern> TriggerPatterns = new List<TriggerPattern>
    {
        new("repeatEvery_", GroupTimers, "Every so many seconds, for as long as the pilot plays.", "seconds", new[] { "5", "30", "60", "900" }, false, false),
        new("onceAfter_", GroupTimers, "Once, so many seconds after the place's info arrives.", "seconds", new[] { "60", "120", "1200" }, false, false),
        new("territory_tile_", GroupWorld, "When the plane flies over a tile of this kind (a tile kind of the ground).", "tile kind", TileKinds, true, true),
        new("territory_elev_", GroupWorld, "When the plane enters this elevation of the terrain.", "elevation", Array.Empty<string>(), true, true),
        new("maneuver_", GroupCombat, "When the pilot uses this maneuver.", "maneuver", Array.Empty<string>(), true, true)
    };

    private static readonly Dictionary<string, ClientTriggerInfo> triggerByName =
        Triggers.ToDictionary(t => t.Name, StringComparer.Ordinal);

    public static ClientTriggerInfo? TriggerByName(string name) => triggerByName.TryGetValue(name ?? "", out ClientTriggerInfo? t) ? t : null;

    // "repeatEvery_30" / "each_30" (every 30 s, for good) and "onceAfter_60" / "after_60" (once, 60 s later): the client's TimedEvents
    // reads the part before the first "_" and the whole seconds after it. Returns false for any other name.
    public static bool IsTimed(string trigger, out bool repeats, out int seconds)
    {
        repeats = false;
        seconds = 0;
        int at = (trigger ?? "").IndexOf('_');
        if (at <= 0) return false;
        string prefix = trigger!.Substring(0, at);
        bool each = prefix.StartsWith("repeatEvery", StringComparison.Ordinal) || prefix.StartsWith("each", StringComparison.Ordinal);
        bool after = prefix.StartsWith("onceAfter", StringComparison.Ordinal) || prefix.StartsWith("after", StringComparison.Ordinal);
        if (!each && !after) return false;
        if (!int.TryParse(trigger.AsSpan(at + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds) || seconds <= 0) return false;
        repeats = each;
        return true;
    }

    // Does the client ever raise this trigger? A fixed name, a timer or a patterned name; anything else never fires (a typo).
    public static bool IsKnown(string trigger, out ClientTriggerInfo? info)
    {
        info = TriggerByName(trigger);
        if (info != null) return true;
        if (IsTimed(trigger, out bool repeats, out _))
        {
            info = new ClientTriggerInfo(trigger, GroupTimers, repeats ? "Every so many seconds." : "Once, so many seconds after the info arrives.");
            return true;
        }
        foreach (TriggerPattern p in TriggerPatterns)
        {
            if (trigger.Length > p.Prefix.Length && trigger.StartsWith(p.Prefix, StringComparison.Ordinal))
            {
                info = new ClientTriggerInfo(trigger, p.Group, p.Description, p.HasUnit, p.HasPosition);
                return true;
            }
        }
        return false;
    }

    // A timer's event happens at the world origin with no unit, so a position written in it is absolute.
    public static bool IsTimerTrigger(string trigger) => IsTimed(trigger, out _, out _);

    // ================================================================== conditions

    public const string CondLogic = "Combine";
    public const string CondTrigger = "How often";
    public const string CondPilot = "Pilot";
    public const string CondPlace = "Place";
    public const string CondScreen = "Screen";
    public const string CondQuests = "Quests and flocks";

    public static readonly IReadOnlyList<ClientConditionInfo> Conditions = new List<ClientConditionInfo>
    {
        new(0, "None", CondLogic, "Never true", "The client reads an unset code as false (only an event with no condition at all always passes), so use True instead.", Array.Empty<ClientField>()),
        new(1, "And", CondLogic, "All of these", "True when every condition inside is true.", Array.Empty<ClientField>()),
        new(2, "Or", CondLogic, "Any of these", "True when at least one condition inside is true.", Array.Empty<ClientField>()),
        new(3, "Not", CondLogic, "The opposite of", "True when the condition inside (the first one) is false.", Array.Empty<ClientField>()),
        new(4, "True", CondLogic, "True", "Always true.", Array.Empty<ClientField>()),
        new(5, "False", CondLogic, "False", "Never true (switches an event off without deleting it).", Array.Empty<ClientField>()),
        new(6, "TriggerCount", CondTrigger, "The trigger fired exactly N times", "Counts how often this trigger has been raised in the session, this one included.",
            new[] { Num("value0", "Times", ClientFieldKind.Count, "", 1) }),
        new(7, "MinTriggerCount", CondTrigger, "The trigger fired at least N times", "",
            new[] { Num("value0", "Times", ClientFieldKind.Count, "", 1) }),
        new(8, "TriggerNth", CondTrigger, "Every Nth time the trigger fires", "True on the 5th, 10th, 15th... time when N is 5.",
            new[] { Num("value0", "Every", ClientFieldKind.Count, "At least 1.", 2) }),
        new(9, "InventoryOpen", CondScreen, "The inventory is open", "", Array.Empty<ClientField>()),
        new(18, "ApplicationFocused", CondScreen, "The game window has focus", "", Array.Empty<ClientField>()),
        new(10, "LowHealth", CondPilot, "Health is below", "The plane's health points are below the value.",
            new[] { Num("value0", "Health points", ClientFieldKind.Number, "", 100) }),
        new(11, "LowEnergy", CondPilot, "Energy is below", "The plane's energy is below the value.",
            new[] { Num("value0", "Energy", ClientFieldKind.Number, "", 50) }),
        new(13, "PlayerPlaneClass", CondPilot, "The plane class is", "The pilot flies this class of plane.",
            new[] { Text("name", "Plane class", "A class id: walker, olfaithful, ...", new[] { "walker", "olfaithful" }) }),
        new(27, "MinPlayerPlaneLevel", CondPilot, "Plane level is at least", "", new[] { Num("value0", "Level", ClientFieldKind.Level, "", 1) }),
        new(28, "MinPlayerPilotLevel", CondPilot, "Pilot level is at least", "", new[] { Num("value0", "Level", ClientFieldKind.Level, "", 1) }),
        new(29, "MaxPlayerPlaneLevel", CondPilot, "Plane level is below", "", new[] { Num("value0", "Level", ClientFieldKind.Level, "", 10) }),
        new(30, "MaxPlayerPilotLevel", CondPilot, "Pilot level is below", "", new[] { Num("value0", "Level", ClientFieldKind.Level, "", 10) }),
        new(31, "PlayerNearPos", CondPlace, "The plane is near a spot", "The plane is closer to the spot than the radius. Place the spot on the map.",
            new[] { Num("value2", "Radius", ClientFieldKind.Distance, "Map units; a tile is 12.", 14) }),
        new(12, "PlayerPlaneNearby", CondPlace, "The plane is near where the trigger happened", "Closer to the place of the trigger (a portal, a building, a kill) than the radius. Timers have none.",
            new[] { Num("value0", "Radius", ClientFieldKind.Distance, "World units.", 30) }),
        new(16, "MoreAlliesNearby", CondPlace, "More than N allies are near", "Counts the allies within the distance (squared) of the plane.",
            new[] { Num("value0", "More than", ClientFieldKind.Count, "", 1), Num("value1", "Distance squared", ClientFieldKind.Distance, "Squared, in world units.", 900) }),
        new(17, "MoreEnemiesNearby", CondPlace, "More than N enemies are near", "Counts the enemies within the distance (squared) of the plane.",
            new[] { Num("value0", "More than", ClientFieldKind.Count, "", 1), Num("value1", "Distance squared", ClientFieldKind.Distance, "Squared, in world units.", 900) }),
        new(19, "MinPlayersOnRadar", CondScreen, "The radar shows at least N players", "", new[] { Num("value0", "Players", ClientFieldKind.Count, "", 1) }),
        new(20, "MinEnemiesOnRadar", CondScreen, "The radar shows at least N enemies", "", new[] { Num("value0", "Enemies", ClientFieldKind.Count, "", 1) }),
        new(21, "MinPortalsOnRadar", CondScreen, "The radar shows at least N portals", "", new[] { Num("value0", "Portals", ClientFieldKind.Count, "", 1) }),
        new(22, "MinQuestsOnRadar", CondScreen, "The radar shows at least N quests", "", new[] { Num("value0", "Quests", ClientFieldKind.Count, "", 1) }),
        new(23, "MinBuildingsOnRadar", CondScreen, "The radar shows at least N buildings", "", new[] { Num("value0", "Buildings", ClientFieldKind.Count, "", 1) }),
        new(24, "MinLootbagsOnRadar", CondScreen, "The radar shows at least N loot bags", "", new[] { Num("value0", "Loot bags", ClientFieldKind.Count, "", 1) }),
        new(25, "MinDungeonMarkersOnRadar", CondScreen, "The radar shows at least N dungeon markers", "", new[] { Num("value0", "Markers", ClientFieldKind.Count, "", 1) }),
        new(26, "MaxActiveLoreTexts", CondScreen, "At most N floor texts are showing", "Stops a hint from piling on top of other texts.",
            new[] { Num("value0", "At most", ClientFieldKind.Count, "", 1) }),
        new(14, "OnceKeySet", CondTrigger, "A once-key is already used", "The key was used by an event of this session (or kept from earlier ones when it is persistent).",
            new[] { Text("name", "Once-key", "The once-key of another event.") }),
        new(15, "NotOnceKeySet", CondTrigger, "A once-key is not used yet", "",
            new[] { Text("name", "Once-key", "The once-key of an event.") }),
        new(32, "CompletedQuest", CondQuests, "A quest is completed", "The pilot finished this quest.",
            new[] { Text("name", "Quest id", "A quest id of the game.") }),
        new(33, "NotCompletedQuest", CondQuests, "A quest is not completed", "",
            new[] { Text("name", "Quest id", "A quest id of the game.") }),
        new(34, "HasFlock", CondQuests, "The pilot is in a flock", "", Array.Empty<ClientField>())
    };

    private static readonly Dictionary<string, ClientConditionInfo> conditionByName =
        Conditions.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<int, ClientConditionInfo> conditionByCode = Conditions.ToDictionary(c => c.Code);

    // A condition code written as a name (any letter case) or as the client's number; null when the client has no such code.
    public static ClientConditionInfo? ConditionOf(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        string t = code.Trim();
        if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) return conditionByCode.TryGetValue(number, out ClientConditionInfo? n) ? n : null;
        return conditionByName.TryGetValue(t, out ClientConditionInfo? c) ? c : null;
    }

    public static ClientConditionInfo? ConditionByCode(int code) => conditionByCode.TryGetValue(code, out ClientConditionInfo? c) ? c : null;

    // ================================================================== reactions

    public const string ReactText = "Text and speech";
    public const string ReactScreen = "Screen";
    public const string ReactCelebrate = "Effects";

    // Names the original data uses; the portrait is the face shown beside a spoken line.
    public static readonly string[] Portraits = { "sergeant", "portaloperator", "combatsimfox", "workshopowl" };
    public static readonly string[] HintNames = { "inventory_hint", "inventory_hint_close" };
    // The plane classes the tutorial gives (a suggestion list: any class id of the game works).
    public static readonly string[] PlaneClasses = { "walker", "olfaithful" };
    public static readonly string[] LoreTextPrefabs = { "LoreTextClient", "LoreTextClientHint", "LoreTextClientTerritory", "LoreTextClientArrow", "LoreTextClientArrowDark" };
    public static readonly string[] Barks =
    {
        "idle_moved_to_nexus", "combatsim_beginner", "combatsim_unlock", "pilotSchool_levelup_pending", "pilotSchool_unspent",
        "crafting_unlock", "crafting_beginner", "storage_intro"
    };
    public static readonly string[] Conversations =
    {
        "intro", "intro-flock", "zombie-flock", "flock-joined",
        "intro-pilot-school", "intro-hangar", "intro-store", "intro-storage",
        "intro-crafting", "intro-pub", "tut_00", "tut_01_start",
        "tut_01_complete", "tut_01_2_start", "tut_01_2_complete", "tut_02_start",
        "tut_02_complete", "tut_03_start", "tut_03_firstKillGoal0", "tut_04_start",
        "tut_04_complete", "tut_05_start", "tut_05_firstKillGoal0", "tut_06",
        "tutorial-quests-complete", "tutorial-quest-item-storage", "meowza-new-player", "meowza1_warning_belowL30",
        "boss-hunt", "idle-warning-recall", "idle-warning-disconnect", "intro-first-crash",
        "intro-mulching", "intro-supercharged-crash", "intro-combatsim"
    };

    private static ClientField TextParam(string hint = "The words to show. The client looks the text up as the id of one of the game's texts and shows the words themselves when there is none, so plain text works.") =>
        Text("parameter", "Text", hint);

    private static ClientField Prefab() =>
        Text("asset", "Look", "Which floor text the client draws: LoreTextClient (plain) or LoreTextClientArrow (with an arrow). Empty = plain.", LoreTextPrefabs);

    public static readonly IReadOnlyList<ClientReactionInfo> Reactions = new List<ClientReactionInfo>
    {
        new("lore_text_relative_pos", ReactText, "Floor text at a spot", "Writes a text on the ground where the plane can fly over it. The spot is the offset from where the trigger happened; on a timer it is a place on the map.",
            new[] { TextParam(), Prefab(), Num("f0", "X offset", ClientFieldKind.Distance, "World units east of where the trigger happened."), Num("f1", "Y offset", ClientFieldKind.Distance, "World units north of where the trigger happened."),
                Num("f2", "Depth", ClientFieldKind.Number, "Drawing depth; the game's own signs use -1.6 (nearer the camera than the ground).", -1.6f),
                Num("rotation", "Turn (degrees)", ClientFieldKind.Number, "Rotation of the text.") }),
        new("lore_text", ReactText, "Floor text beside the plane", "Writes the text near the pilot's plane.",
            new[] { TextParam(), Prefab(), Num("f0", "Search radius", ClientFieldKind.Distance, "Looks for free ground this far from the plane.", 8), Num("f1", "Clearance", ClientFieldKind.Distance, "Free space the text needs."),
                Num("f2", "Disappears after (s)", ClientFieldKind.Seconds, "0 = stays until the pilot leaves it.") }),
        new("lore_text_higher", ReactText, "Floor text drawn in front", "Like the floor text beside the plane, drawn nearer the camera so it is not hidden by other floor texts.",
            new[] { TextParam(), Prefab(), Num("f0", "Search radius", ClientFieldKind.Distance, "", 8), Num("f1", "Clearance", ClientFieldKind.Distance), Num("f2", "Disappears after (s)", ClientFieldKind.Seconds, "0 = stays.") }),
        new("lore_text_hint", ReactText, "Hint on the ground beside the plane", "A floor text styled as a tip.",
            new[] { TextParam(), Prefab(), Num("f0", "Search radius", ClientFieldKind.Distance, "", 8), Num("f1", "Clearance", ClientFieldKind.Distance), Num("f2", "Disappears after (s)", ClientFieldKind.Seconds, "0 = stays.") }),
        new("lore_text_hint_higher", ReactText, "Hint on the ground drawn in front", "A tip floor text drawn nearer the camera, in front of the other floor texts.",
            new[] { TextParam(), Prefab(), Num("f0", "Search radius", ClientFieldKind.Distance, "", 8), Num("f1", "Clearance", ClientFieldKind.Distance), Num("f2", "Disappears after (s)", ClientFieldKind.Seconds, "0 = stays.") }),
        new("lore_text_territory", ReactText, "Name of a region on the ground", "A region title; also plays the new-area sound.",
            new[] { TextParam(), Prefab(), Num("f0", "Search radius", ClientFieldKind.Distance, "", 8), Num("f1", "Clearance", ClientFieldKind.Distance), Num("f2", "Disappears after (s)", ClientFieldKind.Seconds, "0 = stays.") }),
        new("clear_lore_text", ReactText, "Remove floor texts", "Takes floor texts off the ground.",
            new[] { Num("f0", "Radius", ClientFieldKind.Distance, "0 = everywhere."), Num("f1", "At most", ClientFieldKind.Count, "0 = all of them.") }),
        new("dialog_hint", ReactText, "Speech bubble over the unit", "A bubble over the unit that raised the trigger (needs a trigger that has a unit).",
            new[] { TextParam(), Num("f0", "Seconds", ClientFieldKind.Seconds, "How long the bubble stays.", 5), Num("f1", "Big bubble (1 = yes)", ClientFieldKind.Count, "0 = small, 1 = big.") }, true),
        new("chat", ReactText, "Line in the chat", "Adds the text to the pilot's chat panel.", new[] { TextParam() }),
        new("dialogue_text", ReactText, "Spoken line with a portrait", "A line from the game's bark list shown with a portrait (the text must be a bark of the game).",
            new[] { Text("asset", "Line", "A key of the game's bark texts.", Barks), Text("parameter", "Portrait", "Who speaks. Empty = sergeant.", Portraits) }),
        new("conversation", ReactText, "Conversation", "Starts one of the game's conversations (it must be one the game lets events start).",
            new[] { Text("asset", "Conversation", "A conversation id of the game.", Conversations) }),
        new("show_hint", ReactScreen, "Show a hint on the screen", "Shows a hint the game's screen already has (hints are made in the game; only these two exist).",
            new[] { Text("parameter", "Hint", "The name of the hint.", HintNames) }),
        new("hide_hint", ReactScreen, "Hide a hint on the screen", "Hides a hint the game's screen has.",
            new[] { Text("parameter", "Hint", "The name of the hint.", HintNames) }),
        new("open_inventory", ReactScreen, "Open the inventory", "Opens the pilot's inventory.", Array.Empty<ClientField>()),
        new("show_inventory", ReactScreen, "Show the whole inventory", "Shows the whole inventory window.", Array.Empty<ClientField>()),
        new("hide_inventory", ReactScreen, "Hide the inventory", "Closes the inventory.", Array.Empty<ClientField>()),
        new("enable_item_pickup_panel", ReactScreen, "Turn the pickup panel on", "Shows the panel that lists picked-up items.", Array.Empty<ClientField>()),
        new("disable_item_pickup_panel", ReactScreen, "Turn the pickup panel off", "Hides the panel that lists picked-up items.", Array.Empty<ClientField>()),
        new("enable_flock_hall_is_interesting", ReactScreen, "Highlight the Flock Hall", "Marks the Flock Hall as interesting on the radar.", Array.Empty<ClientField>()),
        new("disable_flock_hall_is_interesting", ReactScreen, "Stop highlighting the Flock Hall", "Takes the highlight off the Flock Hall.", Array.Empty<ClientField>()),
        new("fireworks", ReactCelebrate, "Fireworks", "Sets off the celebration fireworks around the pilot.", Array.Empty<ClientField>())
    };

    // Names the client also accepts ("chill" opens the inventory like open_inventory; "debug" does nothing).
    private static readonly string[] extraReactions = { "chill", "debug" };

    private static readonly Dictionary<string, ClientReactionInfo> reactionByType =
        Reactions.ToDictionary(r => r.Type, StringComparer.Ordinal);

    public static ClientReactionInfo? ReactionByType(string? type) => type != null && reactionByType.TryGetValue(type, out ClientReactionInfo? r) ? r : null;

    public static bool IsKnownReaction(string? type) => type != null && (reactionByType.ContainsKey(type) || extraReactions.Contains(type));
}
