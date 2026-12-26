using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;

// Enemies: the chat commands that spawn, list and control enemies.
public static partial class Enemies
{
    // Chat SlashCommand. Returns false if the command is not an enemy one (Game only logs it).
    public static bool Command(NetServer server, NetConnection? connection, string role, List<string> pieces, double now,
        Action<string, string> log)
    {
        if (connection == null || pieces.Count == 0) return false;
        string command = pieces[0].Trim().ToLowerInvariant();
        string? arg = pieces.Count > 1 ? pieces[1].Trim() : null;

        lock (Game.Lock)
        {
            Instance inst;
            switch (command)
            {
                case "/enemies":
                case "/enemyhelp":
                    inst = GetInstance(server, connection, role, now);
                    Reply(inst, "Commands: /wave N, /next, /boss, /enemy TYPE [count], /spawn TEMPLATE [count], " +
                        "/clear, /reset, /encounter [name], /types, /catalog [filter], /brains, /wreck UNIT [seconds] [effect|none] [state], /guntest UNIT [MOUNT] [seconds], " +
                        "/effect NAME [amount] [seconds] [radius]");
                    Reply(inst, "Tutorial: /step N, /portal, /restart (help: /tutorialhelp)");
                    Reply(inst, "Now: " + StateText(inst));
                    break;

                case "/wave":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null || encounter.Waves.Count == 0) { Reply(inst, "No encounter with waves for this server."); break; }
                    if (!int.TryParse(arg, NumberStyles.Integer, Inv, out int number) || number < 1 || number > encounter.Waves.Count)
                    {
                        Reply(inst, "Use /wave N (from 1 to " + encounter.Waves.Count + ").");
                        break;
                    }
                    JumpToWave(inst, encounter, number - 1, now);
                    Reply(inst, "Wave " + number + " in 1 second.");
                    break;
                }

                case "/next":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null || encounter.Waves.Count == 0) { Reply(inst, "No encounter with waves for this server."); break; }
                    int next = inst.WaveScheduled >= 0 ? inst.WaveScheduled : inst.CurrentWave + 1;
                    if (next >= encounter.Waves.Count) next = 0;
                    JumpToWave(inst, encounter, next, now);
                    Reply(inst, "Wave " + (next + 1) + " in 1 second.");
                    break;
                }

                case "/boss":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null || encounter.Waves.Count == 0) { Reply(inst, "No encounter with waves for this server."); break; }
                    int index = encounter.Waves.Count - 1;
                    for (int i = 0; i < encounter.Waves.Count; i++)
                    {
                        if (encounter.Waves[i].Groups.Any(g => config.Types.TryGetValue(g.Type, out var t) && t.Boss)) { index = i; break; }
                    }
                    JumpToWave(inst, encounter, index, now);
                    Reply(inst, "Boss wave (" + (index + 1) + ") in 1 second.");
                    break;
                }

                case "/enemy":
                case "/spawn":
                {
                    inst = GetInstance(server, connection, role, now);
                    if (string.IsNullOrEmpty(arg))
                    {
                        Reply(inst, command == "/spawn" ? "Use /spawn TEMPLATENAME [count]" : "Use /enemy TYPE [count]. Types: " +
                            string.Join(", ", config.Types.Keys));
                        break;
                    }
                    int count = 1;
                    if (pieces.Count > 2) int.TryParse(pieces[2], NumberStyles.Integer, Inv, out count);
                    count = Math.Clamp(count, 1, 20);

                    string key;
                    EnemyType? type;
                    if (command == "/spawn")
                    {
                        key = "spawn:" + arg;
                        type = new EnemyType { Name = arg, Template = arg, Behavior = "chase", FreeAim = true };
                    }
                    else
                    {
                        key = arg;
                        type = GetEnemyType(arg) ?? TypeFromAi(arg, out key);
                        if (type == null) type = TypeFromUnit(arg, out key);
                        if (type == null)
                        {
                            Reply(inst, "Type '" + arg + "' does not exist. It can be a type of enemies.json, an AI id " +
                                "(ai_ambassador, ambassador, time_ghost_ai) or a unit with an AI made for it (clockboss, ufo). " +
                                "Use /spawn for a unit with no AI. Types: " +
                                string.Join(", ", config.Types.Keys));
                            break;
                        }
                    }

                    var added2 = new List<Enemy>();
                    float angle = (float)(rng.NextDouble() * 360.0);
                    for (int i = 0; i < count; i++)
                    {
                        PositionNearPlayer(inst, angle + i * (360f / count), 20f, out float x, out float y);
                        Enemy? enemy = CreateEnemy(inst, key, type, x, y, false, now, log);
                        if (enemy == null) continue;
                        enemy.FreeRoam |= InOpenWorld(inst);
                        added2.Add(enemy);
                    }
                    SendSpawns(inst, added2, now);
                    Reply(inst, added2.Count > 0
                        ? added2.Count + "x " + Describe(added2[0]) + " (health " + Num(added2[0].MaxHp) + ")"
                        : "Could not create: " + FailureReason(type));
                    break;
                }

                case "/clear":
                {
                    inst = GetInstance(server, connection, role, now);
                    int total = inst.Enemies.Count;
                    Remove(inst, inst.Enemies.Values.ToList(), ReasonVanished, ResultNone, now);
                    inst.WaveScheduled = -1;
                    inst.Done = true;
                    Reply(inst, total + " enemy(ies) removed. Waves stopped: /reset or /wave N.");
                    break;
                }

                case "/reset":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null) { Reply(inst, "No encounter for this server."); break; }
                    StartEncounter(inst, encounter, now, log);
                    break;
                }

                case "/encounter":
                {
                    inst = GetInstance(server, connection, role, now);
                    if (string.IsNullOrEmpty(arg))
                    {
                        Reply(inst, "Encounters: " + string.Join(", ", config.Encounters.Select(e =>
                            e.Name + " (" + e.Server + (e.Active ? "" : ", off") + ", " + e.Waves.Count + " waves)")));
                        break;
                    }
                    EncounterConfig? encounter = config.Encounters.FirstOrDefault(e => string.Equals(e.Name, arg, StringComparison.OrdinalIgnoreCase));
                    if (encounter == null) { Reply(inst, "Encounter '" + arg + "' does not exist."); break; }
                    StartEncounter(inst, encounter, now, log);
                    break;
                }

                case "/types":
                {
                    inst = GetInstance(server, connection, role, now);
                    foreach (var pair in config.Types)
                    {
                        GameUnit? model = Resolver(pair.Value, out string reason);
                        Reply(inst, pair.Key + ": " + (model == null ? "NO TEMPLATE (" + reason + ")" : ModelText(model)) +
                            " | " + pair.Value.Behavior + (pair.Value.Boss ? ", boss" : ""));
                    }
                    break;
                }

                case "/brains":
                {
                    inst = GetInstance(server, connection, role, now);
                    ReplyBrains(inst);
                    break;
                }

                case "/guntest":
                {
                    inst = GetInstance(server, connection, role, now);
                    GunTestCommand(inst, pieces, now, log);
                    break;
                }

                case "/wreck":
                {
                    inst = GetInstance(server, connection, role, now);
                    WreckCommand(inst, pieces, now, log);
                    break;
                }

                case "/effect":
                {
                    inst = GetInstance(server, connection, role, now);
                    StatusCommand(inst, connection, pieces, now, log);
                    break;
                }

                case "/catalog":
                {
                    inst = GetInstance(server, connection, role, now);
                    if (catalog.Count == 0) { Reply(inst, "Empty catalog: " + CatalogPath() + " does not exist yet."); break; }
                    var foundAll = catalog.Values
                        .Where(u => u.Armed && !u.Wall && !u.Player)
                        .Where(u => string.IsNullOrEmpty(arg) || u.Name.Contains(arg, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(u => u.MaxHp).ThenBy(u => u.Name, StringComparer.Ordinal)
                        .ToList();
                    Reply(inst, foundAll.Count + " armed unit(s)" + (string.IsNullOrEmpty(arg) ? "" : " with '" + arg + "'") +
                        (foundAll.Count > 15 ? " (showing 15; use /catalog FILTER)" : "") + ":");
                    foreach (GameUnit unit in foundAll.Take(15)) Reply(inst, ModelText(unit));
                    break;
                }

                default:
                    return false;
            }

            log("COMMAND", "[" + role + "] " + string.Join(" ", pieces));
            return true;
        }
    }
}
