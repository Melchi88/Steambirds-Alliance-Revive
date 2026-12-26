using SteambirdsShared;

namespace SteambirdsAi;

// The simulator: the step of each tick (formation placement, the player plane, the bullets).
public sealed partial class AiSim
{
    private void PlaceFormation(float dt)
    {
        FormationFile? file = Formation;
        if (file == null) return;
        // Before the pieces are counted: the states go on also while a formation has no piece yet (they are summoned later).
        if (formationClock.Step(file, Time) && formationClock.StateId.Length > 0) Log(Msg.F("formation state: {0}", formationClock.StateId));
        List<AiSimUnit> parts = units.Where(u => u.Role == AiSimUnit.RolePart).ToList();
        if (parts.Count == 0) return;
        if (formationTrail.Count == 0 || AiMath.Distance(formationTrail[^1].X, formationTrail[^1].Y, Main.X, Main.Y) >= 0.5f)
            formationTrail.Add((Main.X, Main.Y));
        float needed = FormationMotion.TrailNeeded(parts.Select(p => p.Slot!), file.Spacing, parts.Count);
        FormationMotion.TrimTrail(formationTrail, Main.X, Main.Y, needed);

        var actors = new List<FormationActor>();
        var byId = new Dictionary<string, AiSimUnit>(StringComparer.OrdinalIgnoreCase) { [ "leader" ] = Main };
        actors.Add(new FormationActor
        {
            Id = "leader", IsLeader = true, Alive = !Main.Dead,
            HealthFraction = Main.MaxHealth > 0f ? Main.Health / Main.MaxHealth : 1f,
            ShieldSuppressed = Main.ShieldSuppressed,
            AiState = Main.StateId
        });
        var roleCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (AiSimUnit part in parts)
        {
            string role = part.SummonRole;
            roleCount.TryGetValue(role, out int n);
            roleCount[role] = n + 1;
            byId[part.SlotId] = part;
            actors.Add(new FormationActor
            {
                Id = part.SlotId, Role = role, RoleOrder = n, IsLeader = false, Alive = !part.Dead,
                HealthFraction = part.MaxHealth > 0f ? part.Health / part.MaxHealth : 0f,
                ShieldSuppressed = part.ShieldSuppressed,
                ChainIndex = part.Slot?.ChainIndex ?? -1
            });
        }
        var orders = new List<FormationOrder>();
        FormationRules.Evaluate(file, actors, formationSeen, formationFired, orders, formationClock.StateId);
        // What the formation tells each piece is what this tick's links say, no more.
        Main.Signals.Clear();
        foreach (AiSimUnit part in parts) part.Signals.Clear();
        foreach (FormationOrder order in orders)
        {
            if (order.State.Length > 0)
            {
                if (formationClock.GoTo(file, order.State, Time)) Log(Msg.F("formation state: {0}", formationClock.StateId));
                continue;
            }
            if (!byId.TryGetValue(order.ActorId, out AiSimUnit? who) || who.Dead) continue;
            if (order.Signal.Length > 0) who.Signals.Add(order.Signal);
            if (order.ClearShield) { who.ShieldSuppressed = true; who.SetShield(false); }
            if (order.HealFraction > 0f) who.Damage(-order.HealFraction);
            if (order.Kill)
            {
                float wait = order.Wait(Rng.NextDouble());
                if (wait > 0f) formationDying.TryAdd(who, Time + wait);
                else who.Damage(2f);
            }
        }
        foreach (KeyValuePair<AiSimUnit, double> pair in formationDying.Where(p => Time >= p.Value).ToList())
        {
            formationDying.Remove(pair.Key);
            pair.Key.Damage(2f);
        }
        ApplyShieldFlags(Main, "leader", orders);
        foreach (AiSimUnit part in parts) ApplyShieldFlags(part, part.SlotId, orders);

        FormationDial dial = formationClock.At(file, Time);
        foreach (AiSimUnit part in parts)
        {
            // A follower flying a move of its own (AiMove.LeavePlace) was moved by its own step.
            if (part.Dead || part.Slot == null || !part.Glued || part.LeftPlace) continue;
            FormationSlot slot = part.Slot;
            FormationMotion.Pose pose = FormationMotion.Place(slot, Main.X, Main.Y, Main.Rot, Main.Vel, file.Spacing,
                formationTrail, file.Points, (float)Time, dial);
            float spin = part.Last == null ? 0f : AiMotion.ScaledSpin(part.Last.SpinRate, part.Last.TurnMult, Tuning.TurnMult);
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
                float own = part.Unit.VelMax > 1f ? part.Unit.VelMax : 8f;
                float top = Math.Max(own, Main.Vel);
                float turn = part.Unit.Turn > 1f ? part.Unit.Turn : 180f;
                FormationMotion.Follow(ref x, ref y, ref rot, ref vel, pose, Main.Vel, Math.Min(part.Unit.VelMin, top), top, turn, dt);
                part.X = x;
                part.Y = y;
                part.Rot = rot;
                part.Vel = vel;
            }
            else
            {
                float x = part.X, y = part.Y, rot = part.Rot, vel = part.Vel;
                float speed = slot.TravelSpeed > 0.05f ? slot.TravelSpeed : Math.Max(1f, part.Unit.VelMax);
                speed = Math.Max(speed, pose.Speed * 1.25f);
                FormationMotion.StepToward(ref x, ref y, ref rot, ref vel, pose, speed, dt);
                part.X = x;
                part.Y = y;
                part.Rot = AiMath.NormalizeAngle(rot + part.SpinAngle);
                part.Vel = vel;
            }
        }
    }

    private static void ApplyShieldFlags(AiSimUnit who, string id, List<FormationOrder> orders)
    {
        if (orders.Any(o => o.ClearShield && o.ActorId.Equals(id, StringComparison.OrdinalIgnoreCase)))
            who.ShieldSuppressed = true;
        bool want = !who.ShieldSuppressed && orders.Any(o => o.Shield && o.ActorId.Equals(id, StringComparison.OrdinalIgnoreCase));
        string effect = "";
        if (want)
        {
            foreach (FormationOrder order in orders)
            {
                if (!order.Shield || !order.ActorId.Equals(id, StringComparison.OrdinalIgnoreCase)) continue;
                effect = order.Effect ?? "";
                break;
            }
        }
        // Every tick, including "off". Skipping the off left the last "on" stuck after the link stopped holding.
        who.SetShield(want, effect);
    }

    internal void Log(string text)
    {
        string line = Time.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).PadLeft(5) + "s  " + text;
        events.Add(line);
        if (events.Count > 300) events.RemoveRange(0, 100);
        EventAdded?.Invoke(line);
    }

    // ------------------------------------------------------------------ step

    public void Step(float dt)
    {
        dt = Math.Clamp(dt, 0f, 0.1f);
        if (dt <= 0f) return;
        Time += dt;

        StepPlayer(dt);

        // A copy: a unit that summons adds to the list while it is stepped.
        foreach (AiSimUnit u in units.ToList()) u.Step(dt);
        PlaceFormation(dt);
        KillOrphanedSummons();
        SummonOnDeath();
        units.RemoveAll(u => u.Role == AiSimUnit.RoleSummon && u.Dead && Time - u.DiedAt > WreckSeconds);

        StepBullets(dt);
    }

    private void StepPlayer(float dt)
    {
        float oldX = PlayerX;
        float oldY = PlayerY;
        switch (PlayerMode)
        {
            case AiPlayerMode.Goal:
            {
                float dx = GoalX - PlayerX;
                float dy = GoalY - PlayerY;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d > 0.4f)
                {
                    float step = Math.Min(d, PlayerSpeed * dt);
                    PlayerX += dx / d * step;
                    PlayerY += dy / d * step;
                }
                break;
            }
            case AiPlayerMode.Circle:
            {
                float radius = Math.Max(3f, CircleRadius);
                circleAngle += PlayerSpeed / radius / AiMath.Rad * dt;
                PlayerX = CircleX + MathF.Sin(circleAngle * AiMath.Rad) * radius;
                PlayerY = CircleY + MathF.Cos(circleAngle * AiMath.Rad) * radius;
                break;
            }
        }
        PlayerVX = (PlayerX - oldX) / dt;
        PlayerVY = (PlayerY - oldY) / dt;
        if (PlayerVX * PlayerVX + PlayerVY * PlayerVY > 1f) PlayerRot = AiMath.Heading(0f, 0f, PlayerVX, PlayerVY);
    }

    private void StepBullets(float dt)
    {
        for (int i = Bullets.Count - 1; i >= 0; i--)
        {
            AiSimBullet b = Bullets[i];
            if (b.Speed > 0f)
            {
                AiTracers.Position(b.StartX, b.StartY, b.DirX, b.DirY, b.Speed, b.Age + dt, PlayerX, PlayerY, out b.X, out b.Y);
            }
            else
            {
                b.X += b.VX * dt;
                b.Y += b.VY * dt;
            }
            b.Life -= dt;
            b.Age += dt;
            bool remove = b.Life <= 0f;
            if (remove) AddEffect(AiSimFxKind.Expired, b);
            else if (PlayerAlive && !b.Struck && AiMath.Distance(b.X, b.Y, PlayerX, PlayerY) < 1.2f)
            {
                if (!b.Harmless) PlayerHits++;
                // A piercing bullet (the game's isPiercing) flies on through the pilot and hurts it once.
                if (b.Source?.Pattern?.Bullet is { Piercing: true } && !b.Harmless) b.Struck = true;
                else remove = true;
                AddEffect(AiSimFxKind.Hit, b);
            }
            if (remove) Bullets.RemoveAt(i);
        }
        int old = 0;
        while (old < Effects.Count && Time - Effects[old].Born > EffectSeconds) old++;
        if (old > 0) Effects.RemoveRange(0, old);
    }

    internal void AddEffect(AiSimFxKind kind, AiSimBullet bullet)
    {
        if (Effects.Count >= MaxEffects) Effects.RemoveAt(0);
        Effects.Add(new AiSimFx { Kind = kind, X = bullet.X, Y = bullet.Y, Born = Time, Bullet = bullet });
    }
}
