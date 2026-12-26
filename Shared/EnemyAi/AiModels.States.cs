using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteambirdsAi;

public sealed partial class AiCondition
{
    public string Type { get; set; } = "always";
    public float Value { get; set; }
    // timeInState: the time is random between value and max.
    public float? Max { get; set; }
    // summonsAtMost and summonInState: only the summons of this unit name. Empty = every summon.
    public string Unit { get; set; } = "";
    // summonsAtMost: count only the summons with this role (a formation piece or a summon line). Empty = every role.
    public string Role { get; set; } = "";
    // summonerInState: the id of the state the summoner has to be in. summonInState: the one a summon has to be in. visited: the state of this AI that must have started before.
    // Empty never matches.
    public string State { get; set; } = "";
    // signaled: the word the unit's formation has to be telling it (a signal link). Empty never matches.
    public string Signal { get; set; } = "";
    // The condition is true when it is NOT met.
    public bool Not { get; set; }
    // damageTaken, damageTakenPoints: count only the damage of the last this many seconds. 0 = since the state started.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Seconds { get; set; }
    // damageTaken, damageTakenPoints: count from the last state that started a count (AiStateFile.MarkDamage) instead of from the start of
    // this state. Seconds wins when both are set.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FromMark { get; set; }
    // playerInArc: the player has to be between these angles from the unit's nose (degrees, clockwise, -180 to 180; From above To wraps
    // behind it; 0 and 0 = any side), and within Value units (0 = any distance). The same two numbers a summon line has.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float ArcFrom { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float ArcTo { get; set; }
    // playersNear: how many players have to be within Value units of the unit (the original EnemyNear: radius and count). 0 = one.
    // "not" makes it true while fewer are.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Count { get; set; }
}

public sealed class AiTransition
{
    public string To { get; set; } = "";
    // Every condition must be true (AND). For OR, write two transitions. No conditions = always.
    public List<AiCondition>? When { get; set; }
    // A random way out (the original ChooseTransition): when the conditions are true the unit goes to one of these states, each picked in
    // proportion to its weight. Then "to" is not read (it may be empty). One entry is the same as a plain "to".
    public List<AiTransitionOption>? Options { get; set; }
}

// One state a random transition may go to, and how likely it is next to the others (4 and 1 = four times in five).
public sealed class AiTransitionOption
{
    public string To { get; set; } = "";
    public float Weight { get; set; } = 1f;
}

public sealed partial class AiStateFile
{
    public string Id { get; set; } = "";
    // A behavior file. When empty the state uses its own move / fire / contact.
    public string? Behavior { get; set; }
    public AiMove? Move { get; set; }
    public AiFire? Fire { get; set; }
    public AiContact? Contact { get; set; }
    // The unit blows up when it enters the state (a fuse).
    public bool SelfDestruct { get; set; }
    // With SelfDestruct: the blast also destroys every unit of this name whose center is within BlastRadius of this one (Kai's Hydrosphere,
    // by a Timed Bomb the player led into it). No XP and no loot. Empty = the blast destroys nothing else.
    public string? BlastKills { get; set; }
    public float BlastRadius { get; set; }
    // With SelfDestruct: the unit blows up without firing its DeathGuns (a missile that hits one of the boss's orbs: the explosion, not the
    // spiral of bullets).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NoDeathGuns { get; set; }
    // The unit stays on one player while the state lasts, even when another one comes closer. The player is the one who made the state
    // start: a transition into this state tries every live player, the nearest first, and one player has to meet all its player
    // conditions. When that player falls or leaves, the unit sees no player for one tick (a "hasTarget" not transition fires) and, when
    // it is still in the state, locks on the nearest one. Off = the unit looks at the nearest player, whoever that is.
    public bool LockTarget { get; set; }
    // The unit itself vanishes when it enters the state, before it shoots: no explosion, no XP, no loot, no wreck, and no death guns or
    // death summons; a leader takes its formation along, and in a dungeon it is not a kill (a unit that flew off the map, Kai's small
    // bubbles at the end of their chase).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Despawn { get; set; }
    // The units this one summoned (any state, any line), and that are still alive, vanish when the state starts, shielded or not: no
    // explosion, no XP, no loot, and no death guns or death summons. Many explosions and bullet rings at once cost the players their
    // frame rate. Summons of the same state come after, and the ones that go do not count for its caps (the Slave Driver's workers
    // before it runs away, Kai when its Hydrosphere breaks).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DespawnSummons { get; set; }
    // With DespawnSummons: only the summons of this unit go (the summon line's "unit", case ignored); the others stay, the shots a boss
    // summons as units among them (Jinn's minions go at each change of phase, his Infernos fly on). Empty = every summon goes.
    public string? DespawnSummonsUnit { get; set; }
    // Health the unit gets back when the state starts, as a fraction of its maximum (1 = all of it). 0 = none.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Heal { get; set; }
    // Health the unit gains (positive) or loses (negative) when the state starts, as a fraction of its maximum (the original
    // AdjustHealthBy: -0.05 hurts it by 5%). A hurt never kills: at least 1 point is left (selfDestruct kills). 0 = none. A positive number
    // is the same as Heal.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float AdjustHealth { get; set; }
    // The unit's health becomes this fraction of its maximum when the state starts (the original AdjustHealthTo), before Heal and
    // AdjustHealth are applied. Never below 1 point. Unset = the health is left as it is.
    public float? SetHealth { get; set; }
    // Chat message shown when the state starts.
    public string? Message { get; set; }
    // Speech bubble (a bark key of the client) when the state starts.
    public string? Bark { get; set; }
    // Who says Bark: another live unit this unit's summoner summoned, by unit name (one of Kai's orbs that gets back to it is announced by
    // the Shielded Sphere). Empty = the unit itself. Nobody of that name alive = the line is not said.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BarkBy { get; set; }
    // Icon over the unit's head when the state starts, for the few seconds the game gives it: a quick chat of the client
    // (configBinary "quick_chat", AiCatalog.Emotes), sent as ClientProximityChat from the unit. "Enemy_Exclamation" is the red
    // "!" the original enemies showed when they noticed a player (the Loose Bomb of the Bomb Factory).
    public string? Emote { get; set; }
    // Gun mounts the unit fires once, at once, when the state starts, whatever their cooldown or the guns of the state (the original
    // FireGunNow). Numbers as in fire.guns (0 = the first mount); each shot aims the way a death gun does. Empty = none.
    public List<int>? FireNow { get; set; }
    // Buffs of the game (the ids the admin command /buffs lists: a curse of the Temple Cultists, Meowza's silence) given to the players near
    // the unit when the state starts (the original GiveBuff). A player who has one already does not get it again. Empty = none.
    public List<string>? GiveBuffs { get; set; }
    // How near a player has to be to get them, in game units. 0 = every live player of the room.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float GiveBuffRadius { get; set; }
    // A sound of the game (a name of its audio bank, such as "Stinger Mission Objective") played for the players of the room when the state
    // starts (the original Audio). A name the game does not have plays nothing. Empty = none.
    public string? Sound { get; set; }
    // The count of the damage conditions that start from the mark (a condition's fromMark) starts here, from nothing: the original
    // MarkStartOfReceivedPercentageDamage. Without any mark the count starts at the unit's birth.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MarkDamage { get; set; }

    // Summons units of this type when the state starts. A "summons" list replaces these four fields.
    public string? Summon { get; set; }
    public int SummonCount { get; set; } = 1;
    public float SummonEvery { get; set; }
    public int SummonMax { get; set; }
    public string? SummonAi { get; set; }
    public string? SummonRole { get; set; }
    public string? SummonPlace { get; set; }
    // Null (not written) is the default distance, so it is not taken for the 0 of "near".
    public float? SummonDistance { get; set; }
    public string? SummonFacing { get; set; }
    public float SummonTurn { get; set; }
    public float SummonAngle { get; set; }
    // Empty or "timer": the line above. "corner": when a steps move finishes a straight step.
    public string? SummonOn { get; set; }
    // Same as a summon line's keepTimer: leaving the state and coming back does not start summonEvery over.
    public bool SummonKeepTimer { get; set; }
    // Several lines: a phase can call different units, each with its own cap, AI and place.
    public List<AiSummonEntry>? Summons { get; set; }

    // The unit turns into another game unit when the state starts: a new body and a new look (the small Pufferfish swells into the
    // big one). It keeps its place, heading, health fraction, group and summoner; the new unit runs BecomesAi (empty = the AI its type
    // names) from state BecomesState (empty = that AI's first state). In the FIRST state of an AI it is a birth instead: the unit is
    // born as the other one and nobody ever sees this one (the open world's Pufferfish is born small this way).
    public string? Becomes { get; set; }
    public string? BecomesAi { get; set; }
    public string? BecomesState { get; set; }

    // The unit ignores damage in this state: for ShieldSeconds, or the whole state when it is 0.
    public bool Shield { get; set; }
    public float ShieldSeconds { get; set; }
    // Visual effect (a statefulEffects name) shown while the shield lasts. Empty = "tankShield".
    public string? ShieldEffect { get; set; }
    // The share of the damage the unit takes while the state lasts: 1 = all of it, 0.5 = half, 0 = none, above 1 = more (the original
    // SetDamageReceivedMultiplier: the original bosses took 1, 0.9 ... 0.1 of each hit as more players came near). A shield still ignores
    // all damage, so this is not read while it is up. Unset = 1.
    public float? DamageTaken { get; set; }

    // Visual effect (a statefulEffects name) the unit shows from this state on. Empty = keeps the one it has.
    public string? Effect { get; set; }
    // A second visual effect, shown together with Effect and with the look of a shield (the client has two slots for them). Empty = keeps
    // the one it has.
    public string? Effect2 { get; set; }
    // The state takes off the visual effects the unit has (an Effect or an Effect2 of the same state wins).
    public bool ClearEffect { get; set; }
    // Short effect (an instantEffects name of the client, such as dangerCircle_2: the red striped circle of a blast about to happen)
    // played on the unit when the state starts and again every WarningEvery seconds while it lasts (0 = once).
    public string? Warning { get; set; }
    public float WarningEvery { get; set; } = 1f;
    // When the warning plays again (AiCatalog.WarningTimes): empty = every WarningEvery seconds; "corner" = each time a path reaches a point,
    // a zigzag dash ends or a steps move ends a straight step, instead of on a timer (the dash sound of Kai at each red circle).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WarningOn { get; set; }
    // Engine plume while this state lasts: "darkSmoke" or "darkSmokeSlow" (EngineTrails). Empty = none.
    // The game hangs these on some units for their whole life (particlePositions). A state plays one on any unit,
    // and only while the state lasts (the Rhino's dash).
    public string? Trail { get; set; }
    // The unit's size, opacity, tint, radar name and the direction its turret art looks while the state lasts (AiLook). Unset = the unit as its
    // type is.
    public AiLook? Look { get; set; }
    // Turns the homing bullets "on" or "off" from this state on (empty = keeps what the unit has).
    public string? Homing { get; set; }

    // Where the state is drawn in the launcher's graph view (editor only, the server ignores it).
    public float? GraphX { get; set; }
    public float? GraphY { get; set; }
    // Seconds between two checks of the ways out (the original SetThinkTime): the unit reacts that slowly. The first check is when the
    // state starts. A short "recentlyHit" window can pass between two checks. Unset or 0 = checked every moment.
    public float? ThinkTime { get; set; }
    // Checked in order, every tick: the first one whose conditions are all true wins.
    public List<AiTransition>? Transitions { get; set; }
}
