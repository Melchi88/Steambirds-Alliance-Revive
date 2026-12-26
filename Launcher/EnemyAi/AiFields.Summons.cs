using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// AI editor fields: the summon lists and lines of a state, the AI's own units and the death summons.
internal static partial class AiFields
{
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
            Placeholder = "(the unit type's AI)",
            Choices = () => UnitLists.Applicable(summonUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(summonUnit(), id),
            Help = "AI the summoned units run. The list is the AIs made for this unit, then the generic ones. Empty = the AI of the unit type. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
        yield return new FieldSpec("summonRole", "Role", FieldKind.EditableChoice)
        {
            Placeholder = "(no role)",
            Choices = UnitLists.Roles,
            Help = "Role name, so a summonsAtMost condition or a formation link can count only this kind. The list is the roles used by formations; you can type a new one. Gray when this line summons nothing.",
            EnabledWhen = SummonLive
        };
        yield return new FieldSpec("summonPlace", "Place", FieldKind.EditableChoice)
        {
            Placeholder = "(behind)",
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
            Placeholder = "(on a timer)",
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
            Placeholder = "(the unit type's AI)",
            Choices = () => UnitLists.Applicable(lineUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(lineUnit(), id),
            Writer = (data, value) => data["ai"] = value,
            Help = "AI the summoned units run. The list is the AIs made for this unit, then the generic ones. Empty = the AI of the unit type. Gray when this line summons nothing.",
            EnabledWhen = LineLive
        };
        yield return new FieldSpec("role", "Role", FieldKind.EditableChoice)
        {
            Placeholder = "(no role)",
            Choices = UnitLists.Roles,
            Writer = (data, value) => data["role"] = value,
            Help = "Role name, so a summonsAtMost condition or a formation link can count only this kind. The list is the roles used by formations; you can type a new one. Gray when this line summons nothing.",
            EnabledWhen = LineLive
        };
        yield return new FieldSpec("place", "Place", FieldKind.EditableChoice)
        {
            Placeholder = "(behind)",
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
            Placeholder = "(no landing point)",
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
            Compact = true,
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
            Placeholder = "(none)",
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
        foreach (FieldSpec spec in CombatWhole()) yield return spec;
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
            Placeholder = "(the unit type's AI)",
            Choices = () => UnitLists.Applicable(lineUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(lineUnit(), id),
            Help = "AI the unit left behind runs. The list is the AIs made for this unit, then the generic ones. Empty = the AI of the unit type (a plain game unit chases). For a ring of bullets pick an AI that stands still, shoots at once and lives a moment. Gray when this line leaves nothing.",
            EnabledWhen = DeathLineLive
        };
        yield return new FieldSpec("place", "Place", FieldKind.EditableChoice)
        {
            Placeholder = "(here)",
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
}
