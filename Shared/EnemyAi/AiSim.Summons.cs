using SteambirdsShared;

namespace SteambirdsAi;

// The simulator: blasts, summons and the places of summoned units.
public sealed partial class AiSim
{
    // The unit blows up in a state whose blast destroys other units (AiStateFile.BlastKills). Same rule as the server (Enemies.BlastVictims).
    internal void Blast(AiSimUnit by, AiCompiledState state)
    {
        if (state.BlastKills.Length == 0) return;
        int destroyed = 0;
        int downed = 0;
        foreach (AiSimUnit u in units.ToList())
        {
            if (u.Dead || ReferenceEquals(u, by)) continue;
            if (!u.SummonUnit.Equals(state.BlastKills, StringComparison.OrdinalIgnoreCase) &&
                !u.Unit.Name.Equals(state.BlastKills, StringComparison.OrdinalIgnoreCase)) continue;
            if (AiMath.Distance(by.X, by.Y, u.X, u.Y) > state.BlastRadius) continue;
            // Same as the server: a unit with a downed state goes down instead of dying, one already down is out of reach.
            if (u.Downed) continue;
            if (u.GoDown())
            {
                downed++;
                continue;
            }
            u.Die(true);
            destroyed++;
        }
        Log(destroyed > 0 ? Msg.F("the blast destroyed {0} x {1}", destroyed, state.BlastKills) :
            downed > 0 ? Msg.F("the blast downed {0} x {1}", downed, state.BlastKills) : Msg.F("the blast reached no {0}", state.BlastKills));
    }

    // An AI with killSummonsOnDeath: once the summoner is dead, what it summoned blows up killSummonsAfter seconds later (or at a time
    // of its own up to killSummonsAfterMax). Same rule as the server (Enemies.KillOrphanedSummons). The clock starts when the
    // summoner dies, so a summoner that comes back in time keeps them.
    private void KillOrphanedSummons()
    {
        foreach (AiSimUnit u in units)
        {
            if (u.Dead || u.Summoner == null || u.Summoner.Brain is not { KillSummonsOnDeath: true } brain)
            {
                u.OrphanDiesAt = -1;
                continue;
            }
            if (!u.Summoner.Dead)
            {
                u.OrphanDiesAt = -1;
                continue;
            }
            if (u.OrphanDiesAt < 0)
                u.OrphanDiesAt = (u.Summoner.DiedAt >= 0 ? u.Summoner.DiedAt : Time) + brain.KillSummonsWait(Rng.NextDouble());
            if (Time < u.OrphanDiesAt) continue;
            u.Die(true);
        }
    }

    // A state with despawnSummons: what the unit summoned and is still alive vanishes, with no death and nothing left behind; a unit
    // whose AI has explodeOnDespawn blows up instead, with no death guns. Same rule as the server (Enemies.DoomSummons, KillDoomed).
    // Returns how many went.
    // With despawnSummonsUnit only the summons of that unit go (AiCompiledState.DespawnsSummon).
    internal int DespawnSummons(AiSimUnit by, AiCompiledState state)
    {
        List<AiSimUnit> gone = units.Where(u => !u.Dead && !u.IsMain && ReferenceEquals(u.Summoner, by) && state.DespawnsSummon(u.SummonUnit)).ToList();
        foreach (AiSimUnit u in gone)
        {
            u.RingSlot = -1;   // its place on a ring is free for the units the state summons
            if (u.Brain?.ExplodeOnDespawn == true) u.BlowUpQuietly();
            else u.Vanish();
            // A formation piece keeps its place in the list, dead, so the formation sees it as gone.
            if (u.Role == AiSimUnit.RoleSummon) units.Remove(u);
        }
        return gone.Count;
    }

    // Called when the edited unit comes back: what it summoned before is gone.
    internal void ClearSummons()
    {
        units.RemoveAll(u => u.Role == AiSimUnit.RoleSummon);
    }

    // A summon taken away by the AI of another unit (killChildren and the like).
    internal void RemoveSummon(AiSimUnit u) => units.Remove(u);

    // A unit died: what its AI leaves on the spot (deathSummons) comes on the next step, as on the server (Enemies.SummonOnDeath).
    internal void QueueDeathSummons(AiSimUnit dead)
    {
        if (dead.Brain == null || dead.Brain.DeathSummons.Length == 0 || deathSummonsDue.Contains(dead)) return;
        deathSummonsDue.Add(dead);
    }

    private void SummonOnDeath()
    {
        if (deathSummonsDue.Count == 0) return;
        List<AiSimUnit> dead = deathSummonsDue.ToList();
        deathSummonsDue.Clear();
        foreach (AiSimUnit unit in dead)
        {
            if (unit.Brain == null) continue;
            foreach (AiSummonEntry line in unit.Brain.DeathSummons)
            {
                AiSummonOrder order = AiSummonOrder.From(line);
                Log(Msg.F("{0}leaves {1} x {2} where it died", (unit.IsMain ? "" : unit.Label + ": "), order.Count, order.Type));
                Summon(unit, order, fromDeath: true);
            }
        }
    }

    // Creates "count" units the summoner asked for, behind it (they stay in the arena until they are destroyed).
    // fromDeath: the summoner has just died (deathSummons): the units have no summoner and no leader, as on the server.
    internal void Summon(AiSimUnit by, AiSummonOrder order, bool fromDeath = false)
    {
        if (AiSummonEntry.IsMemberPlace(order.Place))
        {
            SummonIntoFormation(by, order);
            return;
        }
        if (order.Count <= 0 || string.IsNullOrWhiteSpace(order.Type)) return;
        AiSimSetup? setup = SummonResolver?.Invoke(order.Type);
        int count = Math.Min(30, order.Count);
        bool ring = AiSummonEntry.IsRing(order.Place);
        int ringSlots = AiSummonEntry.RingSlots(order.Max, count);
        var heldSlots = new HashSet<int>();
        if (ring && !fromDeath)
        {
            foreach (AiSimUnit u in units)
            {
                if (u.Dead || u.RingSlot < 0 || !ReferenceEquals(u.Summoner, by)) continue;
                if (!u.SummonUnit.Equals(order.Type, StringComparison.OrdinalIgnoreCase)) continue;
                if (!u.SummonRole.Equals(order.Role ?? "", StringComparison.OrdinalIgnoreCase)) continue;
                heldSlots.Add(u.RingSlot);
            }
        }
        for (int i = 0; i < count; i++)
        {
            if (units.Count(u => u.Role == AiSimUnit.RoleSummon && !u.Dead) >= MaxSummons)
            {
                Log(Msg.F("too many summoned units: {0} is the limit of the simulator", MaxSummons));
                return;
            }
            int slot = ring ? AiSummonEntry.PickRingSlot(ringSlots, heldSlots.Contains, i) : -1;
            if (ring) heldSlots.Add(slot);
            SummonPoint(by, order, i, count, slot, ringSlots, out float x, out float y);
            var unit = new AiSimUnit(this, AiSimUnit.RoleSummon, order.Type)
            {
                Unit = setup?.Unit ?? new AiUnitStats { Name = order.Type, MaxHealth = 20f, VelMin = 0f, VelMax = 0f, Radius = 1.2f },
                Tuning = setup?.Tuning ?? new AiSimTuning(),
                Brain = BrainFor(setup, order.Ai),
                Summoner = fromDeath ? null : by,
                Leader = fromDeath ? null : by.Leader ?? by,
                SummonUnit = order.Type,
                SummonRole = order.Role ?? "",
                RingSlot = slot
            };
            if (setup == null && i == 0) Log(Msg.F("the summoned type '{0}' is not known here: a dummy that stands still takes its place", order.Type));
            units.Add(unit);
            unit.Spawn(x, y);
            if (AiSummonEntry.IsHere(order.Place)) unit.Rot = 0f;
            float? facing = AiSummonEntry.FacingRot(order.Facing, order.Turn, by.Rot, by.X, by.Y, x, y);
            if (facing.HasValue) unit.Rot = facing.Value;
            // Where a thrown unit lands: a point beside the summoner as it stands now.
            if (order.To.Length > 0)
            {
                if (TryFormationPoint(by, order.To, out float spotX, out float spotY))
                {
                    unit.HasSpot = true;
                    unit.SpotX = spotX;
                    unit.SpotY = spotY;
                }
                else if (i == 0) Log(Msg.F("'{0}' is not a point of the formation: the unit has no spot to be thrown to", order.To));
            }
        }
    }

    // "point:id" or "point:formation/id": that formation point, in front of and beside the unit.
    private bool TryFormationPoint(AiSimUnit by, string place, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        if (!place.StartsWith("point:", StringComparison.OrdinalIgnoreCase)) return false;
        string rest = place.Substring(6);
        int slash = rest.IndexOf('/');
        FormationFile? file = slash >= 0 ? KnownFormations?.Get(rest.Substring(0, slash)) : Formation;
        file ??= Formation;
        if (!FormationMotion.TryPointOffset(place, file, out float localX, out float localY)) return false;
        FormationMotion.Pose pose = FormationMotion.Slot(by.X, by.Y, by.Rot, 0f, localX, localY);
        x = pose.X;
        y = pose.Y;
        return true;
    }

    // A summon place "member:<id>": the units take the next free places of that summoned piece of the formation and belong to it from
    // then on (the same rule as the server, Enemies.SummonIntoFormation). The line's unit, AI and role win over the piece's own.
    private void SummonIntoFormation(AiSimUnit by, AiSummonOrder order)
    {
        FormationFile? file = Formation;
        string memberId = (order.Place ?? "").Substring(AiSummonEntry.MemberPrefix.Length).Trim();
        if (file == null)
        {
            Log(Msg.F("the AI summons into the formation piece '{0}', but there is no formation here (pick one on the leader)", memberId));
            return;
        }
        List<FormationSlot> places = file.Expand()
            .Where(s => s.Summoned && string.Equals(s.MemberId, memberId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (places.Count == 0)
        {
            Log(Msg.F("the formation has no summoned piece called '{0}' (mark the piece as summoned on the Members tab)", memberId));
            return;
        }
        int wanted = Math.Clamp(order.Count, 1, 30);
        int made = 0;
        foreach (FormationSlot place in places)
        {
            if (made >= wanted) break;
            if (units.Any(u => u.Role == AiSimUnit.RolePart && !u.Dead && u.SlotId == place.Id)) continue;
            FormationSlot slot = place.Copy();
            if (!string.IsNullOrWhiteSpace(order.Type)) slot.Unit = order.Type;
            if (!string.IsNullOrWhiteSpace(order.Ai)) slot.Ai = order.Ai;
            if (!string.IsNullOrWhiteSpace(order.Role)) slot.Role = order.Role;
            AiSimSetup? setup = SummonResolver?.Invoke(slot.Unit);
            // The unit that fell in this place before no longer stands for it, and the rules may hear this one die again.
            units.RemoveAll(u => u.Role == AiSimUnit.RolePart && u.Dead && u.SlotId == slot.Id);
            formationSeen.Remove(slot.Id);
            formationFired.RemoveWhere(k => k.EndsWith("|" + slot.Id, StringComparison.OrdinalIgnoreCase));
            var unit = new AiSimUnit(this, AiSimUnit.RolePart, slot.Id)
            {
                Unit = setup?.Unit ?? new AiUnitStats { Name = slot.Unit, MaxHealth = 40f, VelMin = 0f, VelMax = 8f, Radius = 1.2f },
                Tuning = setup?.Tuning ?? new AiSimTuning(),
                Brain = BrainFor(setup, slot.Ai),
                Summoner = by,
                Leader = by,
                Glued = slot.Glued,
                SlotId = slot.Id,
                SummonRole = slot.Role,
                SummonUnit = slot.Unit,
                Slot = slot
            };
            units.Add(unit);
            FormationMotion.Pose pose = FormationMotion.Place(slot, Main.X, Main.Y, Main.Rot, Main.Vel, file.Spacing,
                formationTrail, file.Points, (float)Time, formationClock.At(file, Time));
            unit.Spawn(pose.X, pose.Y);
            unit.Rot = pose.Rot;
            made++;
        }
        if (made > 0) Log(Msg.F("{0} summoned into the formation piece '{1}'", made, memberId));
    }

    private void SummonPoint(AiSimUnit by, AiSummonOrder order, int index, int count, int ringSlot, int ringSlots, out float x, out float y)
    {
        string place = (order.Place ?? "behind").ToLowerInvariant();
        if (AiSummonEntry.IsRing(place))
        {
            float ringRad = AiSummonEntry.RingAngle(order.Angle + (order.Relative ? by.Rot : 0f), ringSlot, ringSlots) * AiMath.Rad;
            float radius = order.Distance <= 0f ? 5f : order.Distance;
            x = by.X + MathF.Sin(ringRad) * radius;
            y = by.Y + MathF.Cos(ringRad) * radius;
            return;
        }
        if (TryFormationPoint(by, place, out x, out y)) return;
        if (AiSummonEntry.IsHere(place))
        {
            x = by.X;
            y = by.Y;
            return;
        }
        if (AiSummonEntry.IsNear(place))
        {
            AiSummonEntry.Scatter(by.X, by.Y, Math.Max(0f, order.Distance), Rng, out x, out y);
            return;
        }
        if (AiSummonEntry.IsRandom(place))
        {
            AiSummonEntry.Spread(by.X, by.Y, order.Distance, Rng, out x, out y);
            return;
        }
        float distance = order.Distance <= 0f ? 5f : order.Distance;
        // The same fan as the server's (Enemies.Summons.cs SummonOffset).
        float rad = AiSummonEntry.SideAngle(place, by.Rot, index, count, order.Gap) * AiMath.Rad;
        x = by.X + MathF.Sin(rad) * distance;
        y = by.Y + MathF.Cos(rad) * distance;
    }
}
