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
        // Pieces a link condemned to die later (FormationDo.Delay), and when.
        public readonly Dictionary<Enemy, double> Dying = new Dictionary<Enemy, double>();
        // Which state of the formation file it is in and how far its states have turned the pieces.
        public readonly FormationClock Clock = new FormationClock();
        public double BornAt;
        public double PlacedAt;
        public bool Frozen;
        // When its leader froze far from the pilots (-1 = it has not): the clock of the formation stops until it wakes (Enemies.Freeze.cs).
        public double FrozenAt = -1;
        public float AnchorX, AnchorY, AnchorRot;
        // AnchorRot at the last placing: how fast the leader turns, for the velocity of a ring held to it.
        public float PlacedRot;
        // What UpdateFormation builds every tick for the link rules (the pieces as the rules see them, who is who, how many of each role, the
        // orders they give). Kept here and cleared each time, so a formation that only stands in its place allocates nothing at 20 Hz.
        public readonly List<FormationActor> Actors = new List<FormationActor>();
        public readonly Dictionary<string, Enemy> ById = new Dictionary<string, Enemy>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> RoleCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<FormationOrder> Orders = new List<FormationOrder>();
    }

    // Every unit that has a formation gets it here, the first time it is shown (SendSpawns), whatever made it: a world site or
    // boss, a dungeon room, a map script, a wave, an AI summon, a chat command. No caller asks for it, so a new way of creating
    // enemies cannot forget it. Pieces of a formation, the players' allies and wrecks bring none of their own.
    // Returns the units to show: the given ones, plus the pieces made now.
    private static List<Enemy> WithFormations(Instance inst, List<Enemy> units, double now)
    {
        List<Enemy>? all = null;
        foreach (Enemy leader in units)
        {
            leader.PiecesDue = 0;
            if (leader.Formation != null || leader.Alone || leader.Wreck || leader.AllyKind != 0 || !inst.Enemies.ContainsKey(leader.ShortId)) continue;
            FormationFile? file = ResolveFormation(leader);
            if (file == null) continue;

            var made = new List<(Enemy Part, FormationSlot Slot)>();
            foreach (FormationSlot slot in file.Expand())
            {
                // A summoned piece is born later, when a summon line of the leader's AI puts a unit in its place (SummonIntoFormation).
                if (slot.Summoned) continue;
                FormationMotion.Pose pose = FormationMotion.Place(slot, leader.X, leader.Y, leader.Rot, 0f, file.Spacing,
                    Array.Empty<(float, float)>(), file.Points, 0f);
                string key = EnsureMemberType(leader, slot, leader.FreeRoam, leader.Type.HealthMultiplier);
                EnemyType? type = GetEnemyType(key);
                if (type == null) continue;
                Enemy? part = CreateEnemy(inst, key, type, pose.X, pose.Y, leader.FromWave, now, spawnLog, companion: true);
                if (part == null) continue;
                part.Rot = NormalizeAngle(pose.Rot);
                part.Group = leader.Group;
                part.Area = leader.Area;
                made.Add((part, slot));
            }
            // A formation made only of summoned pieces still exists from the start: its leader needs it for the summon lines to land in.
            if (made.Count == 0 && !file.HasSummoned) continue;
            Attach(inst, leader, made, file, now);
            all ??= new List<Enemy>(units);
            all.AddRange(made.Select(m => m.Part));
        }
        return all ?? units;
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

    // The formation a unit of this type is born with, or null: the rule that attaches it, asked before the unit exists.
    public static FormationFile? FormationBornWith(string key)
    {
        lock (Game.Lock)
        {
            EnemyType? type = GetEnemyType(key);
            if (type == null) return null;
            string ai = EffectiveAi(type) ?? "";
            return FormationOf(type, ai, aiLibrary.Get(ai)?.Formation ?? "");
        }
    }

    private static FormationFile? ResolveFormation(Enemy leader) =>
        FormationOf(leader.Type, leader.Ai?.Brain.Id ?? leader.Type.Ai ?? "", leader.Ai?.Brain.Formation ?? "");

    private static FormationFile? FormationOf(EnemyType type, string ai, string named)
    {
        string template = (type.Template ?? "").Trim();
        bool realTemplate = template.Length > 0 && !template.StartsWith("auto:", StringComparison.OrdinalIgnoreCase);
        FormationFile? resolved = Formations.Library.Of(type.Formation, ai, named, realTemplate ? template : type.Name);
        if (resolved == null && realTemplate && !FormationLibrary.IsNoFormation(type.Formation) &&
            !template.Equals(type.Name, StringComparison.OrdinalIgnoreCase))
            resolved = Formations.Library.ForUnit(type.Name);
        return resolved;
    }

    private static string EnsureMemberType(Enemy leader, FormationSlot slot, bool freeRoam, float healthMult)
    {
        string wantedAi = slot.Ai.Length > 0 ? slot.Ai : FormationFile.DefaultMemberAi;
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

    private static void Attach(Instance inst, Enemy leader, List<(Enemy Part, FormationSlot Slot)> made, FormationFile def, double now)
    {
        var state = new FormationState { Def = def, Leader = leader, BornAt = now };
        state.Clock.Start(def, 0);
        int glued = 0;
        foreach ((Enemy part, FormationSlot slot) in made)
        {
            part.Formation = state;
            part.PartIndex = slot.Glued ? glued++ : -1;
            SetSummoner(part, leader);
            part.MadeByOther = true;
            part.FromBoss |= leader.FromBoss || leader.IsBoss;
            part.Leader = leader;
            // As free as its leader, whatever its type says: a piece that leaves its place (AiMove.LeavePlace) flies by
            // itself and must not be pulled into the arena square of a room the open world does not have.
            part.FreeRoam |= leader.FreeRoam;
            part.SummonUnit = slot.Unit;
            part.SummonRole = slot.Role;
            part.FormationMemberId = slot.Id;
            part.FormationSlot = slot;
            state.Parts.Add(part);
        }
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

    private static void UpdateFormations(Instance inst, double now)
    {
        HashSet<FormationState> states = inst.FormationScratch;
        states.Clear();
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Formation != null) states.Add(enemy.Formation);
        }
        if (states.Count == 0) return;

        foreach (FormationState f in states)
        {
            // Far from every pilot: the pieces stand where they are and the formation's clock stops, then goes on from there when it wakes.
            if (FormationIsFrozen(inst, f))
            {
                if (f.FrozenAt < 0) f.FrozenAt = now;
                continue;
            }
            if (f.FrozenAt >= 0)
            {
                f.BornAt += now - f.FrozenAt;
                f.PlacedAt = 0;
                f.FrozenAt = -1;
            }
            UpdateFormation(inst, f, now);
        }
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

        // The pieces as the link rules see them: the leader first, then every piece in the order they joined. The objects are the formation's own,
        // refilled each tick (every field is set, so nothing of the last tick stays).
        List<FormationActor> actors = f.Actors;
        while (actors.Count < f.Parts.Count + 1) actors.Add(new FormationActor());
        if (actors.Count > f.Parts.Count + 1) actors.RemoveRange(f.Parts.Count + 1, actors.Count - f.Parts.Count - 1);
        FormationActor head = actors[0];
        head.Id = "leader";
        head.Role = "";
        head.RoleOrder = 0;
        head.Alive = leaderAlive;
        head.IsLeader = true;
        head.HealthFraction = f.Leader.MaxHp > 0f ? f.Leader.Health / f.Leader.MaxHp : 1f;
        head.ShieldSuppressed = f.Leader.ShieldSuppressed;
        head.AiState = f.Leader.Ai is { Brain.States.Length: > 0 } brain ? brain.State.Id : "";
        head.ChainIndex = -1;
        Dictionary<string, Enemy> byId = f.ById;
        byId.Clear();
        byId["leader"] = f.Leader;
        Dictionary<string, int> roleCount = f.RoleCount;
        roleCount.Clear();
        int at = 1;
        foreach (Enemy part in f.Parts)
        {
            bool alive = inst.Enemies.ContainsKey(part.ShortId);
            string role = part.SummonRole ?? "";
            roleCount.TryGetValue(role, out int n);
            if (alive) roleCount[role] = n + 1;
            byId[part.FormationMemberId] = part;
            FormationActor actor = actors[at++];
            actor.Id = part.FormationMemberId;
            actor.Role = role;
            actor.RoleOrder = n;
            actor.Alive = alive;
            actor.IsLeader = false;
            actor.HealthFraction = alive && part.MaxHp > 0f ? part.Health / part.MaxHp : 0f;
            actor.ShieldSuppressed = part.ShieldSuppressed;
            actor.AiState = "";
            actor.ChainIndex = part.FormationSlot?.ChainIndex ?? -1;
        }

        double age = Math.Max(0, NowFor(inst) - f.BornAt);
        f.Clock.Step(f.Def, age);
        List<FormationOrder> orders = f.Orders;
        orders.Clear();
        FormationRules.Evaluate(f.Def, actors, f.SeenAlive, f.Fired, orders, f.Clock.StateId);
        // Only a formation that kills something this tick makes the list.
        List<Enemy>? kill = null;
        // What the formation tells each piece is what this tick's links say, no more.
        f.Leader.Signals.Clear();
        foreach (Enemy part in f.Parts) part.Signals.Clear();
        foreach (FormationOrder order in orders)
        {
            if (order.State.Length > 0)
            {
                f.Clock.GoTo(f.Def, order.State, age);
                continue;
            }
            if (!byId.TryGetValue(order.ActorId, out Enemy? who)) continue;
            if (!inst.Enemies.ContainsKey(who.ShortId)) continue;
            if (order.Signal.Length > 0) who.Signals.Add(order.Signal);
            if (order.ClearShield) ClearShield(who);
            if (order.HealFraction > 0f && who.MaxHp > 0f)
            {
                who.Health = Math.Min(who.MaxHp, who.Health + who.MaxHp * order.HealFraction);
                who.HealthChanged = true;
            }
            if (order.Kill)
            {
                float wait = order.Wait(Random.Shared.NextDouble());
                if (wait > 0f) f.Dying.TryAdd(who, now + wait);
                else (kill ??= new List<Enemy>()).Add(who);
            }
            if (order.Shield) ShieldLook(who, now, order.Effect);
        }
        PlaceParts(f, inst, now);
        if (f.Dying.Count > 0)
        {
            foreach (KeyValuePair<Enemy, double> pair in f.Dying.Where(p => now >= p.Value).ToList())
            {
                f.Dying.Remove(pair.Key);
                if (inst.Enemies.TryGetValue(pair.Key.ShortId, out Enemy? still) && ReferenceEquals(still, pair.Key)) (kill ??= new List<Enemy>()).Add(still);
            }
        }
        if (kill == null) return;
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
        bool anyChain = false;
        foreach (Enemy piece in f.Parts)
        {
            if (piece.FormationSlot != null && piece.FormationSlot.Kind == "chain")
            {
                anyChain = true;
                break;
            }
        }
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

        double age = Math.Max(0, NowFor(inst) - f.BornAt);
        float dt = f.PlacedAt <= 0 ? 0.05f : (float)Math.Clamp(now - f.PlacedAt, 0, 0.25);
        float leaderTurn = f.PlacedAt <= 0 || dt < 0.001f ? 0f : Math.Clamp(AiMath.NormalizeAngle(f.AnchorRot - f.PlacedRot) / dt, -360f, 360f);
        f.PlacedRot = f.AnchorRot;
        FormationDial dial = f.Clock.At(def, age).WithLeaderTurning(leaderTurn);
        foreach (Enemy part in f.Parts)
        {
            if (!inst.Enemies.ContainsKey(part.ShortId) || part.FormationSlot == null || !part.FormationSlot.Glued) continue;
            // A piece flying a move of its own (AiMove.LeavePlace) is moved by Think, not placed.
            if (LeftFormationPlace(part)) continue;
            FormationSlot slot = part.FormationSlot;
            FormationMotion.Pose pose = FormationMotion.Place(slot, f.AnchorX, f.AnchorY, f.AnchorRot, leader.Vel, def.Spacing,
                f.Trail, def.Points, (float)age, dial);
            // A piece whose AI spins its body (spinRate) turns in place on top of the heading the formation gives it.
            float spin = SpinOf(part);
            part.SpinAngle = spin == 0f ? 0f : AiMath.NormalizeAngle(part.SpinAngle + spin * dt);
            if (slot.Rigid)
            {
                part.X = pose.X;
                part.Y = pose.Y;
                part.Rot = AiMath.NormalizeAngle(pose.Rot + part.SpinAngle);
                part.Course = pose.Course ?? pose.Rot;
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
                state.Trail, state.Def.Points, age, state.Clock.At(state.Def, age));
            Enemy? fresh = CreateEnemy(inst, key, type, pose.X, pose.Y, leader.FromWave, now, log ?? ((_, _) => { }), companion: true);
            if (fresh == null) break;
            fresh.Rot = pose.Rot;
            fresh.Group = leader.Group;
            fresh.Area = leader.Area;
            fresh.FreeRoam |= leader.FreeRoam;
            SetSummoner(fresh, leader);
            fresh.MadeByOther = true;
            fresh.FromBoss |= leader.FromBoss || leader.IsBoss;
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
