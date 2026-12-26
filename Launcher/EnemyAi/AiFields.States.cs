using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// AI editor fields: the shield, the AI's information, the states, the transitions and their conditions.
internal static partial class AiFields
{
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
            Placeholder = "(none)",
            Choices = formationIds,
            AllowEmpty = true,
            PlainIds = true,
            Help = "The formation this AI brings when its unit is the leader (a file of the Formation tab). A map or the open world can still pick another formation for the unit. Its summoned pieces are places a summon line can fill (member:<id>). Empty = none."
        };
        yield return IncludeStatesField();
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
            Placeholder = "(no icon)",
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
        foreach (FieldSpec spec in CombatStart()) yield return spec;
        yield return FieldSpec.Header("While it lasts");
        yield return new FieldSpec("lockTarget", "Lock on one player", FieldKind.Bool)
        {
            Help = "On = while this state lasts the unit stays on one player, even when another one comes closer. It is the player who made the state start: a transition into this state tries every live player, the nearest first, and the same player has to meet all its player conditions (closer than, facing). Use both conditions together for a detection cone. When that player falls or leaves, a transition with Has a player set to not fires; without one the unit locks on the nearest player. Off = the unit always looks at the nearest player."
        };
        yield return Number("heal", "Health given back (0-1)", 0, 0, 1, 0.05,
            "Health the unit gets back when the state starts, as a fraction of its maximum: 1 is all of it, 0 none.");
        foreach (FieldSpec spec in CombatHealth()) yield return spec;
        yield return FieldSpec.Header("Becomes another unit");
        yield return new FieldSpec("becomes", "Becomes", FieldKind.UnitTree)
        {
            OnChanged = (_, _, _) => { },
            Help = "When the state starts, this unit is swapped for another one in place (the Pufferfish swells: pufferfishpre becomes pufferfish). The body, the art, the guns and the stats change; the health fraction, the place, the heading and the unit's id are kept, and its summons and formation stay with it. The new unit runs the AI below. As the first state it is a swap at birth: the unit is born as that other one. Empty = nothing changes."
        };
        yield return new FieldSpec("becomesAi", "AI of the new unit", FieldKind.Choice)
        {
            Placeholder = "(the unit type's AI)",
            Choices = () => UnitLists.Applicable(becomesUnit()).Select(row => row.Id),
            ChoiceLabel = id => UnitLists.AiText(becomesUnit(), id),
            Help = "The AI the new unit runs. The list is the AIs made for it, then the generic ones. Empty = the AI of the unit type. Gray while Becomes is empty.",
            EnabledWhen = data => Json.Str(data, "becomes").Length > 0
        };
        yield return new FieldSpec("becomesState", "Starts in state", FieldKind.EditableChoice)
        {
            Placeholder = "(the first state)",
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
            Help = "The state the unit changes to when every condition below is true. Transitions are checked in order; the first that matches wins. Gray while a Random way out lists states to pick from.",
            EnabledWhen = data => (Json.ArrOrNull(data, "options")?.Count ?? 0) == 0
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
            Help = "Seconds, distance, a fraction, health points or degrees, depending on the condition. Gray for a condition that does not read a number.",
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
            EnabledWhen = data => Json.Str(data, "type") is "summonsAtMost" or "summonInState" or "siblingsAtMost" or "siblingWithin" || UsesUnit(Json.Str(data, "type"))
        };
        yield return new FieldSpec("role", "Count only this role", FieldKind.Text)
        {
            Help = "summonsAtMost only: count summons with this role. Empty = every role. Gray for every other condition.",
            EnabledWhen = data => Json.Str(data, "type") == "summonsAtMost"
        };
        foreach (FieldSpec spec in CombatCondition()) yield return spec;
        foreach (FieldSpec world in WorldConditionFields()) yield return world;
    }
}
