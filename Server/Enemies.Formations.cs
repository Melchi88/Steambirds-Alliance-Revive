using Lidgren.Network;
using SteambirdsAi;

// Units that belong to a leader (ai\formations). Glued pieces (chain, slot, ring) do not fly: each tick they are placed.
// Free pieces fly with their own AI. Links (shield, death, health, heal) are FormationRules, the same code as the simulator.
public static partial class Enemies
{
    private sealed class FormationState
    {
        public FormationFile Def = null!;
        public Enemy Leader = null!;
        public readonly List<Enemy> Parts = new List<Enemy>();
        public readonly List<(float X, float Y)> Trail = new List<(float X, float Y)>();
        public readonly HashSet<string> SeenAlive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Fired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public double BornAt;
        public double PlacedAt;
        public bool Frozen;
        public float AnchorX, AnchorY, AnchorRot;
    }

    // After the leader exists: creates the pieces its AI (or its unit, when the AI is generic) asks for.
    // Returns how many were created. Safe to call when the leader has no formation.
    public static int SpawnFormationMembers(NetConnection connection, int leaderId, double now, Action<string, string> log)
    {
        FormationFile? file;
        Enemy? leader;
        float x, y, rot;
        string group;
        Ground.Rect? area;
        bool freeRoam;
        float healthMult;
        NetServer server;
        string role;
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            if (!inst.Enemies.TryGetValue(leaderId, out leader) || leader.Formation != null) return 0;
            file = ResolveFormation(leader);
            if (file == null) return 0;
            x = leader.X;
            y = leader.Y;
            rot = leader.Rot;
            group = leader.Group;
            area = leader.Area;
            freeRoam = leader.FreeRoam;
            healthMult = leader.Type.HealthMultiplier;
            server = inst.Server;
            role = inst.Role;
        }

        List<FormationSlot> slots = file.Expand();
        var made = new List<(int Id, FormationSlot Slot)>();
        foreach (FormationSlot slot in slots)
        {
            // A summoned piece is born later, when a summon line of the leader's AI puts a unit in its place (SummonIntoFormation).
            if (slot.Summoned) continue;
            FormationMotion.Pose pose = FormationMotion.Place(slot, x, y, rot, 0f, file.Spacing,
                Array.Empty<(float, float)>(), file.Points, 0f);
            string key = EnsureMemberType(leader, slot, freeRoam, healthMult);
            int id = CreateFromScript(server, connection, role, key, pose.X, pose.Y, pose.Rot, group, area, null, now, log);
            if (id == 0) continue;
            made.Add((id, slot));
        }
        // A formation made only of summoned pieces still exists from the start: its leader needs it for the summon lines to land in.
        if (made.Count == 0 && !file.HasSummoned) return 0;
        Attach(connection, leaderId, made, file, now);
        return made.Count;
    }

    // Living pieces of the leader's formation (not the leader itself).
    public static void CopyFormationMemberIds(NetConnection connection, int leaderId, List<int> into)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(leaderId, out Enemy? leader) || leader.Formation == null) return;
            if (!ReferenceEquals(leader.Formation.Leader, leader)) return;
            foreach (Enemy part in leader.Formation.Parts)
            {
                if (part.ShortId != leaderId && inst.Enemies.ContainsKey(part.ShortId)) into.Add(part.ShortId);
            }
        }
    }

    // True when this unit leads a formation. A formation made only of summoned pieces creates none at the start, so "no piece was
    // created" does not mean "no formation": a boss that has one needs no parts made around it by other code.
    public static bool HasFormation(NetConnection connection, int leaderId)
    {
        lock (Game.Lock)
        {
            return instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) &&
                   inst.Enemies.TryGetValue(leaderId, out Enemy? leader) && leader.Formation != null;
        }
    }

    private static FormationFile? ResolveFormation(Enemy leader)
    {
        string forced = (leader.Type.Formation ?? "").Trim();
        if (forced.Length > 0)
        {
            FormationFile? chosen = Formations.Library.Get(forced);
            if (chosen != null) return chosen;
        }
        string ai = leader.Ai?.Brain.Id ?? leader.Type.Ai ?? "";
        string named = leader.Ai?.Brain.Formation ?? "";
        bool generic = ai.Length == 0 || ai.StartsWith("generic_", StringComparison.OrdinalIgnoreCase);
        string template = (leader.Type.Template ?? "").Trim();
        bool realTemplate = template.Length > 0 && !template.StartsWith("auto:", StringComparison.OrdinalIgnoreCase);
        string unit = realTemplate ? template : leader.Type.Name;
        FormationFile? resolved = Formations.Resolve(ai, named, unit, generic);
        if (resolved == null && generic && realTemplate && !template.Equals(leader.Type.Name, StringComparison.OrdinalIgnoreCase))
            resolved = Formations.Library.ForUnit(leader.Type.Name);
        return resolved;
    }

    private static string EnsureMemberType(Enemy leader, FormationSlot slot, bool freeRoam, float healthMult)
    {
        string wantedAi = slot.Ai.Length > 0 ? slot.Ai : "world_formation_turret";
        int slash = leader.TypeKey.LastIndexOf('/');
        if (slash >= 0)
        {
            string local = leader.TypeKey.Substring(0, slash + 1) + slot.Unit;
            EnemyType? onMap = GetEnemyType(local);
            if (onMap != null) return Variant(local, onMap, wantedAi, freeRoam, healthMult);
        }
        EnemyType? plain = GetEnemyType(slot.Unit);
        if (plain != null) return Variant(slot.Unit, plain, wantedAi, freeRoam, healthMult);
        string key = "formation/" + slot.Unit + "~" + wantedAi;
        if (GetEnemyType(key) == null)
        {
            RegisterDefaultType(key, new EnemyType
            {
                Name = slot.Unit,
                Template = slot.Unit,
                Ai = wantedAi,
                FreeRoam = freeRoam,
                HealthMultiplier = healthMult
            });
        }
        return key;
    }

    private static string Variant(string key, EnemyType type, string ai, bool freeRoam, float healthMult)
    {
        if (ai.Length == 0 || string.Equals(type.Ai, ai, StringComparison.OrdinalIgnoreCase)) return key;
        string alt = key + "~" + ai;
        if (GetEnemyType(alt) == null)
        {
            RegisterDefaultType(alt, new EnemyType
            {
                Name = type.Name.Length > 0 ? type.Name : key,
                Template = string.IsNullOrWhiteSpace(type.Template) ? type.Name : type.Template,
                Ai = ai,
                FreeRoam = freeRoam,
                HealthMultiplier = healthMult,
                Boss = false
            });
        }
        return alt;
    }

    private static void Attach(NetConnection connection, int leaderId, List<(int Id, FormationSlot Slot)> made, FormationFile def, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(leaderId, out Enemy? leader)) return;
            var state = new FormationState { Def = def, Leader = leader, BornAt = now };
            int glued = 0;
            foreach ((int id, FormationSlot slot) in made)
            {
                if (!inst.Enemies.TryGetValue(id, out Enemy? part)) continue;
                part.Formation = state;
                part.PartIndex = slot.Glued ? glued++ : -1;
                part.Summoner = leader;
                part.Leader = leader;
                part.SummonUnit = slot.Unit;
                part.SummonRole = slot.Role;
                part.FormationMemberId = slot.Id;
                part.FormationSlot = slot;
                state.Parts.Add(part);
            }
            if (state.Parts.Count == 0 && !def.HasSummoned) return;
            leader.Formation = state;
            leader.PartIndex = -1;
            leader.FormationMemberId = "leader";
            if (state.Parts.Any(p => p.FormationSlot != null && p.FormationSlot.Kind == "chain"))
            {
                float rad = leader.Rot * Rad;
                float reach = FormationMotion.ChainReach(state.Parts.Select(p => p.FormationSlot!), def.Spacing);
                if (reach < 0.4f) reach = state.Parts.Count * Math.Max(0.4f, def.Spacing);
                const float step = 0.5f;
                int samples = Math.Clamp((int)MathF.Ceiling(reach / step) + 2, 4, 800);
                for (int i = samples; i >= 1; i--)
                    state.Trail.Add((leader.X - MathF.Sin(rad) * step * i, leader.Y - MathF.Cos(rad) * step * i));
            }
            // The shield links hold from now, not from the next tick: a piece born shielded cannot be hurt in between.
            UpdateFormation(inst, state, now);
        }
    }

    private static void UpdateFormations(Instance inst, double now)
    {
        HashSet<FormationState>? states = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Formation != null) (states ??= new HashSet<FormationState>()).Add(enemy.Formation);
        }
        if (states == null) return;

        foreach (FormationState f in states) UpdateFormation(inst, f, now);
    }

    // One formation: the links (shields, heals, kills) and the place of its glued pieces. Also called when the formation is
    // created, so a shield link holds from the first instant.
    private static void UpdateFormation(Instance inst, FormationState f, double now)
    {
        bool leaderAlive = inst.Enemies.ContainsKey(f.Leader.ShortId);
        if (!leaderAlive && !f.Frozen)
        {
            // The pieces keep the leader's last place as their base (the Five Stars keep walking that pentagon).
            f.Frozen = true;
            f.AnchorX = f.Leader.X;
            f.AnchorY = f.Leader.Y;
            f.AnchorRot = f.Leader.Rot;
        }
        else if (leaderAlive)
        {
            f.AnchorX = f.Leader.X;
            f.AnchorY = f.Leader.Y;
            f.AnchorRot = f.Leader.Rot;
        }

        var actors = new List<FormationActor>
        {
            new FormationActor
            {
                Id = "leader", IsLeader = true, Alive = leaderAlive,
                HealthFraction = f.Leader.MaxHp > 0f ? f.Leader.Health / f.Leader.MaxHp : 1f,
                ShieldSuppressed = f.Leader.ShieldSuppressed
            }
        };
        var byId = new Dictionary<string, Enemy>(StringComparer.OrdinalIgnoreCase) { ["leader"] = f.Leader };
        var roleCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (Enemy part in f.Parts)
        {
            bool alive = inst.Enemies.ContainsKey(part.ShortId);
            string role = part.SummonRole ?? "";
            roleCount.TryGetValue(role, out int n);
            if (alive) roleCount[role] = n + 1;
            byId[part.FormationMemberId] = part;
            actors.Add(new FormationActor
            {
                Id = part.FormationMemberId, Role = role, RoleOrder = n, Alive = alive,
                HealthFraction = alive && part.MaxHp > 0f ? part.Health / part.MaxHp : 0f,
                ShieldSuppressed = part.ShieldSuppressed,
                ChainIndex = part.FormationSlot?.ChainIndex ?? -1
            });
        }

        var orders = new List<FormationOrder>();
        FormationRules.Evaluate(f.Def, actors, f.SeenAlive, f.Fired, orders);
        var kill = new List<Enemy>();
        foreach (FormationOrder order in orders)
        {
            if (!byId.TryGetValue(order.ActorId, out Enemy? who)) continue;
            if (!inst.Enemies.ContainsKey(who.ShortId)) continue;
            if (order.ClearShield) ClearShield(who);
            if (order.HealFraction > 0f && who.MaxHp > 0f)
            {
                who.Health = Math.Min(who.MaxHp, who.Health + who.MaxHp * order.HealFraction);
                who.HealthChanged = true;
            }
            if (order.Kill) kill.Add(who);
            if (order.Shield) ShieldLook(who, now, order.Effect);
        }
        PlaceParts(f, inst, now);
        if (kill.Count == 0) return;
        foreach (Enemy who in kill)
        {
            ClearShield(who);
            who.Invulnerable = false;
            TakeDamage(inst.Members.FirstOrDefault(), who.ShortId, who.Health + 1f, now, (_, _) => { });
        }
    }

    private static void PlaceParts(FormationState f, Instance inst, double now)
    {
        Enemy leader = f.Leader;
        FormationFile def = f.Def;
        bool anyChain = f.Parts.Any(p => p.FormationSlot != null && p.FormationSlot.Kind == "chain");
        if (anyChain && !f.Frozen)
        {
            (float X, float Y) last = f.Trail.Count > 0 ? f.Trail[^1] : (leader.X + 1000f, leader.Y);
            if (Distance(last.X, last.Y, leader.X, leader.Y) >= 0.5f) f.Trail.Add((leader.X, leader.Y));
            float needed = FormationMotion.TrailNeeded(f.Parts.Select(p => p.FormationSlot!), def.Spacing, f.Parts.Count);
            float length = f.Trail.Count == 0 ? 0f : Distance(f.Trail[^1].X, f.Trail[^1].Y, leader.X, leader.Y);
            int keepFrom = f.Trail.Count - 1;
            while (keepFrom > 0 && length < needed)
            {
                length += Distance(f.Trail[keepFrom].X, f.Trail[keepFrom].Y, f.Trail[keepFrom - 1].X, f.Trail[keepFrom - 1].Y);
                keepFrom--;
            }
            if (keepFrom > 0) f.Trail.RemoveRange(0, keepFrom);
        }

        foreach (Enemy part in f.Parts)
        {
            if (!inst.Enemies.ContainsKey(part.ShortId) || part.FormationSlot == null || !part.FormationSlot.Glued) continue;
            FormationSlot slot = part.FormationSlot;
            double age = Math.Max(0, NowFor(inst) - f.BornAt);
            float dt = f.PlacedAt <= 0 ? 0.05f : (float)Math.Clamp(now - f.PlacedAt, 0, 0.25);
            FormationMotion.Pose pose = FormationMotion.Place(slot, f.AnchorX, f.AnchorY, f.AnchorRot, leader.Vel, def.Spacing,
                f.Trail, def.Points, (float)age);
            // A piece whose AI spins its body (spinRate) turns in place on top of the heading the formation gives it.
            float spin = SpinOf(part);
            part.SpinAngle = spin == 0f ? 0f : AiMath.NormalizeAngle(part.SpinAngle + spin * dt);
            if (slot.Rigid)
            {
                part.X = pose.X;
                part.Y = pose.Y;
                part.Rot = AiMath.NormalizeAngle(pose.Rot + part.SpinAngle);
                part.Vel = pose.Speed;
            }
            else if (slot.Kind == "follow")
            {
                float x = part.X, y = part.Y, rot = part.Rot, vel = part.Vel;
                float top = Math.Max(part.VelMax > 1f ? part.VelMax : 8f, leader.Vel);
                float turn = part.MaxTurn > 1f ? part.MaxTurn : 180f;
                FormationMotion.Follow(ref x, ref y, ref rot, ref vel, pose, leader.Vel, Math.Min(part.VelMin, top), top, turn, dt);
                part.X = x;
                part.Y = y;
                part.Rot = rot;
                part.Vel = vel;
            }
            else
            {
                float x = part.X, y = part.Y, rot = part.Rot, vel = part.Vel;
                float speed = slot.TravelSpeed > 0.05f ? slot.TravelSpeed : Math.Max(1f, part.VelMax);
                // Never slower than the spot it chases (a fast orbit would leave the piece behind, so Spin would seem to do nothing).
                speed = Math.Max(speed, pose.Speed * 1.25f);
                FormationMotion.StepToward(ref x, ref y, ref rot, ref vel, pose, speed, dt);
                part.X = x;
                part.Y = y;
                part.Rot = AiMath.NormalizeAngle(rot + part.SpinAngle);
                part.Vel = vel;
            }
        }
        f.PlacedAt = now;
    }

    // A summon line with the place "member:<id>": the units it creates take the next free places of that summoned piece of the leader's
    // formation (FormationMember.Summoned) and belong to the formation from then on. The links shield and kill them, the formation
    // places them (a ring turns, a slot follows the leader) and their deaths are heard by the rules. A place is free when no living unit
    // stands in it, so a piece that died can be summoned again. The line's unit, AI and role win over the piece's own when it names them.
    private static void SummonIntoFormation(Instance inst, Enemy leader, AiSummonOrder order, double now, Action<string, string>? log)
    {
        string memberId = order.Place.Substring("member:".Length).Trim();
        FormationState? state = leader.Formation != null && ReferenceEquals(leader.Formation.Leader, leader) ? leader.Formation : null;
        if (state == null)
        {
            if (log != null && reportedBrainFailures.Add("member|" + leader.TypeKey + "|" + memberId))
                log("ENEMY", "the AI of '" + leader.TypeKey + "' summons into the formation piece '" + memberId + "', but the unit has no formation (name one on the type or on the AI)");
            return;
        }
        List<FormationSlot> places = state.Def.Expand()
            .Where(s => s.Summoned && string.Equals(s.MemberId, memberId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (places.Count == 0)
        {
            if (log != null && reportedBrainFailures.Add("member|" + state.Def.Id + "|" + memberId))
                log("ENEMY", "the formation '" + state.Def.Id + "' has no summoned piece called '" + memberId + "' (mark the piece as summoned on the Members tab)");
            return;
        }

        var made = new List<Enemy>();
        int wanted = Math.Clamp(order.Count, 1, 30);
        float age = (float)Math.Max(0, NowFor(inst) - state.BornAt);
        foreach (FormationSlot place in places)
        {
            if (made.Count >= wanted) break;
            if (state.Parts.Any(p => p.FormationMemberId == place.Id && inst.Enemies.ContainsKey(p.ShortId))) continue;

            FormationSlot slot = place.Copy();
            if (order.Type.Length > 0) slot.Unit = order.Type;
            if (order.Ai.Length > 0) slot.Ai = order.Ai;
            if (order.Role.Length > 0) slot.Role = order.Role;
            string key = EnsureMemberType(leader, slot, leader.FreeRoam, leader.Type.HealthMultiplier);
            EnemyType? type = GetEnemyType(key);
            if (type == null) continue;
            FormationMotion.Pose pose = FormationMotion.Place(slot, state.AnchorX, state.AnchorY, state.AnchorRot, leader.Vel, state.Def.Spacing,
                state.Trail, state.Def.Points, age);
            Enemy? fresh = CreateEnemy(inst, key, type, pose.X, pose.Y, leader.FromWave, now, log ?? ((_, _) => { }));
            if (fresh == null) break;
            fresh.Rot = pose.Rot;
            fresh.Group = leader.Group;
            fresh.Area = leader.Area;
            fresh.Summoner = leader;
            fresh.Leader = leader;
            fresh.SummonUnit = slot.Unit;
            fresh.SummonRole = slot.Role;
            fresh.Formation = state;
            fresh.FormationMemberId = slot.Id;
            fresh.FormationSlot = slot;
            fresh.PartIndex = slot.Glued ? state.Parts.Count(p => p.PartIndex >= 0 && inst.Enemies.ContainsKey(p.ShortId)) : -1;
            // The unit that fell in this place before no longer stands for it, and the rules may hear this one die again.
            state.Parts.RemoveAll(p => p.FormationMemberId == slot.Id && !inst.Enemies.ContainsKey(p.ShortId));
            state.SeenAlive.Remove(slot.Id);
            state.Fired.RemoveWhere(k => k.EndsWith("|" + slot.Id, StringComparison.OrdinalIgnoreCase));
            state.Parts.Add(fresh);
            made.Add(fresh);
        }
        if (made.Count == 0) return;
        // Shields and places hold before the clients see the new pieces.
        UpdateFormation(inst, state, now);
        SendSpawns(inst, made, now);
        log?.Invoke("ENEMY", inst.Role + " " + Describe(leader) + " summoned " + made.Count + " into the formation piece '" + memberId + "'");
    }

    private static void ShieldLook(Enemy enemy, double now, string effect)
    {
        if (enemy.ShieldSuppressed) return;
        enemy.ShieldUntil = now + 0.35;
        if (effect.Length == 0) return;
        short id = MonoHash.StatefulEffectId(effect);
        if (id != enemy.EffectId)
        {
            enemy.EffectId = id;
            enemy.EffectChanged = true;
        }
    }

    private static void ClearShield(Enemy enemy)
    {
        enemy.ShieldSuppressed = true;
        enemy.ShieldUntil = 0;
        if (enemy.EffectId != enemy.BaseEffect)
        {
            enemy.EffectId = enemy.BaseEffect;
            enemy.EffectChanged = true;
        }
    }
}
