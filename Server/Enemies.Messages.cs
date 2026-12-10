using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;

// Messages the server sends to the client about enemies: spawns, updates, shots and kills.
public static partial class Enemies
{
    // ================================================================== messages to the client

    // SpawnUnitsBatch: same order as EntitySpawnStructSerializer.Write (see PlaneSpawn).
    // only: a single player that joined later (the others already have these units). resetFlags: false for that case.
    private static void SendSpawns(Instance inst, List<Enemy> added2, double now, NetConnection? only = null)
    {
        // With an interest radius (open world) nobody is told here: UpdateInterest tells each player the units near them.
        if (inst.Filtering) return;
        SendSpawnBatches(inst, added2, now, only);
    }

    private static void SendSpawnBatches(Instance inst, List<Enemy> added2, double now, NetConnection? only)
    {
        if (added2.Count == 0) return;

        for (int start = 0; start < added2.Count; start += 20)
        {
            List<Enemy> part = added2.Skip(start).Take(20).ToList();
            NetOutgoingMessage m = inst.Server.CreateMessage();
            m.Write(MsgSpawnUnitsBatch);
            m.WriteVariableUInt32((uint)(part.Count + 1));             // List: count + 1 (0 = null)
            foreach (Enemy enemy in part)
            {
                m.Write((float)now);                                  // spawnTime
                m.WriteVariableInt32(PrefabGenericUnit);                // prefabId
                m.WriteVariableInt32(enemy.ShortId);                      // shortId
                m.Write(enemy.Model.Hash);                               // templateHash
                m.Write((short)0);                                      // familyRootTemplateHash
                m.WriteVariableInt32(enemy.OwnerShortId);               // parentShortId (owner of an ally, else 0)
                m.WriteVariableInt32(enemy.Team);                        // teamIndex: 2 = aiTeam, 1 = ally
                m.Write((short)0);                                      // artReplacement
                m.Write(inst.Server.UniqueIdentifier);                // authority = server
                m.WriteVariableInt32(0);                                // null unitOptions (GenericUnit does not read options)
                WriteFields(m, enemy, true, enemy.EffectId != 0, enemy.StatusFlags != 0 || enemy.FlagsChanged);
                if (only == null)
                {
                    enemy.EffectChanged = false;
                    enemy.FlagsChanged = false;
                    enemy.HealthChanged = false;
                    enemy.LastHealthSent = now;
                }
            }
            Broadcast(inst, m, only);
        }

        if (only == null && added2.Any(i => i.Boss)) SendBossCount(inst);
    }

    // Sends the message to every connected player of the instance (or only to "only").
    private static void Broadcast(Instance inst, NetOutgoingMessage m, NetConnection? only = null)
    {
        if (only != null)
        {
            if (only.Status == NetConnectionStatus.Connected) inst.Server.SendMessage(m, only, NetDeliveryMethod.ReliableOrdered, 0);
            return;
        }
        List<NetConnection> to = inst.Members.Where(c => c.Status == NetConnectionStatus.Connected).ToList();
        if (to.Count == 0) return;
        if (to.Count == 1) inst.Server.SendMessage(m, to[0], NetDeliveryMethod.ReliableOrdered, 0);
        else inst.Server.SendMessage(m, to, NetDeliveryMethod.ReliableOrdered, 0);
    }

    // UpdateUnitsBatch: list of (shortId, byte 0 = no own time, FieldUpdate) and the batch time at the end.
    private static void SendUpdates(Instance inst, double now)
    {
        // What each unit says this time is decided once (the gun signal and the "sent" marks change as it is read) and then
        // written for every player who knows the unit.
        var items = new List<UnitUpdate>(inst.Enemies.Count);
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            // Turning into another unit: the clients do not know it right now (Enemies.Become.cs).
            if (enemy.HiddenUntil > now) continue;
            bool withHealth = enemy.HealthChanged || now - enemy.LastHealthSent > 2.0;
            bool withEffect = enemy.EffectChanged;
            // Non-zero flags go out on every update, so a client that missed the change still paints them.
            // A change to 0 goes out once (FlagsChanged), which is what turns the paint off.
            bool withFlags = enemy.FlagsChanged || enemy.StatusFlags != 0;
            items.Add(new UnitUpdate(enemy, withHealth, withEffect, withFlags, BuildGunSignal(inst, enemy, now)));
            enemy.EffectChanged = false;
            enemy.FlagsChanged = false;
            if (withHealth)
            {
                enemy.HealthChanged = false;
                enemy.LastHealthSent = now;
            }
        }

        if (!inst.Filtering)
        {
            WriteUpdateBatch(inst, null, items, now);
            return;
        }

        foreach (NetConnection member in inst.Members.ToList())
        {
            if (!inst.Known.TryGetValue(member.RemoteUniqueIdentifier, out HashSet<int>? known) || known.Count == 0) continue;
            List<UnitUpdate> mine = items.Where(u => known.Contains(u.Enemy.ShortId)).ToList();
            if (mine.Count > 0) WriteUpdateBatch(inst, member, mine, now);
        }
    }

    private readonly record struct UnitUpdate(Enemy Enemy, bool WithHealth, bool WithEffect, bool WithFlags, byte[]? Guns);

    private static void WriteUpdateBatch(Instance inst, NetConnection? only, List<UnitUpdate> items, double now)
    {
        NetOutgoingMessage m = inst.Server.CreateMessage();
        m.Write(MsgUpdateUnitsBatch);
        m.WriteVariableUInt32((uint)(items.Count + 1));
        foreach (UnitUpdate item in items)
        {
            m.WriteVariableInt32(item.Enemy.ShortId);
            m.Write((byte)0);
            WriteFields(m, item.Enemy, item.WithHealth, item.WithEffect, item.WithFlags, item.Guns);
        }
        m.Write((float)now);
        Broadcast(inst, m, only);
    }

    // FieldUpdateSerializer.Write: mask, then position (x1024), velocity (x1024), rotation (x32), health (x512, fraction).
    // withEffect: also the visual effect (EFFECTSTATE1 = 8192, short id; 0 turns it off). The client reads the fields in
    // the order of FieldUpdateSerializer: position, velocity, rotation, (aim, state), health, flags, guns, effect state 1.
    // flags: FIELDMASK_FLAGS (2048), the status bits. Bit 0x800 is the enemy shield paint (it is not a statefulEffects name).
    // guns: FIELDMASK_GUNS (4096), the angle of each turret (Enemies.Guns.cs); null = nothing to say.
    private static void WriteFields(NetBuffer m, Enemy enemy, bool withHealth, bool withEffect = false, bool withFlags = false, byte[]? guns = null)
    {
        uint mask = 1u | 2u | 4u | (withHealth ? 8u : 0u) | (withFlags ? 2048u : 0u) | (guns != null ? 4096u : 0u) | (withEffect ? 8192u : 0u);
        float vx = MathF.Sin(enemy.Rot * Rad) * enemy.Vel;
        float vy = MathF.Cos(enemy.Rot * Rad) * enemy.Vel;

        m.WriteVariableUInt32(mask);
        WriteScaled(m, enemy.X, 1024f);
        WriteScaled(m, enemy.Y, 1024f);
        WriteScaled(m, vx, 1024f);
        WriteScaled(m, vy, 1024f);
        WriteScaled(m, NormalizeAngle(enemy.Rot), 32f);
        if (withHealth) WriteScaled(m, Math.Clamp(enemy.Health / enemy.MaxHp, 0f, 1f), 512f);
        if (withFlags) m.WriteVariableUInt32(enemy.StatusFlags);
        if (guns != null)
        {
            m.WriteVariableInt32(guns.Length);
            m.Write(guns);
        }
        if (withEffect) m.Write(enemy.EffectId);
    }

    // Enemy shield paint. While ShieldUntil is in the future the bit is on, on top of the type's statusEffect.
    private const uint FlagShielded = 2048;

    // Current flags for every unit: the type's statusEffect, plus the shield paint while a shield is up.
    // Called after the AI and the formations have renewed or dropped shields, and before the updates go out.
    private static void SyncStatusFlags(Instance inst, double now)
    {
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            uint flags = StatusFlagsOf(enemy.Type.StatusEffect);
            if (enemy.ShieldUntil > now) flags |= FlagShielded;
            if (flags == enemy.StatusFlags) continue;
            enemy.StatusFlags = flags;
            enemy.FlagsChanged = true;
        }
    }

    // Bit of a client status paint (UnitScript flags). "shielded" paints the unit itself; the others spawn a prefab.
    private static uint StatusFlagsOf(string? name)
    {
        switch ((name ?? "").Trim().ToLowerInvariant())
        {
            case "damageboosted": return 1;
            case "safe": return 4;
            case "slow": return 8;
            case "jam": return 16;
            case "burn": return 32;
            case "silence": return 64;
            case "weaken": return 128;
            case "sicken": return 256;
            case "confuse": return 512;
            case "blind": return 1024;
            case "shielded":
            case "shield": return 2048;
            case "scaled": return 8192;
            case "bash": return 16384;
            case "damageresisted": return 32768;
            case "externalshielded": return 131072;
            case "teleporting": return 524288;
            default: return 0;
        }
    }

    // GunFire (62326) or, with several shots in the same turn, GunFireBatch (62327): the bytes are written by GunFireBatcher in the
    // order of GunFireSpecSerializer.Write, for a unit that is not a player:
    // byte (seed 0-31 | 64 if it has a target), ownerId, time, ownerPos (x64), ownerRotation (x256), mountIndex (byte),
    // mountRotation (x256), idCounter, multiple (byte) and, with a target, targetShortId.
    // With a target the bullet becomes homing (BulletScript follows the target in a curve): only with "homingBullets".
    private static void SendShot(Instance inst, Enemy enemy, GameGun gun, float gunRotation, double now)
    {
        bool homing = enemy.Homing && inst.PlayerShortId != 0;
        byte seed = (byte)rng.Next(32);

        // The target is a plane, known by the same id on every client (PlaneSpawn.NewPlaneShortId).
        foreach (NetConnection member in inst.Members.Where(c => c.Status == NetConnectionStatus.Connected).ToList())
        {
            // A client that was not told about the shooter has no unit to fire from.
            if (!IsKnownTo(inst, member, enemy)) continue;

            int target = homing ? inst.PlayerShortId : 0;

            // Queued and sent with the other shots of this turn (GunFireBatcher: one GunFireBatch when there are several).
            GunFireBatcher.Queue(member, new GunFireBatcher.Spec
            {
                Seed = seed,
                OwnerId = enemy.ShortId,
                Time = (float)now,
                X = enemy.X,
                Y = enemy.Y,
                Rotation = NormalizeAngle(enemy.Rot),
                MountIndex = (byte)Math.Clamp(gun.Index, 0, 255),
                MountRotation = NormalizeAngle(gunRotation),
                Counter = enemy.BulletCounter,
                Multiple = (byte)Math.Clamp(enemy.Type.DamageMultiple, 1, 10),
                Target = target
            });
        }

        // Each bullet of the shot uses an id (BulletId = owner << 32 | counter).
        enemy.BulletCounter += Math.Max(1, gun.Multi);
        enemy.Shots++;
    }

    // KillUnitsBatch: (float time, shortId, KillInfo) per item. KillInfoSerializer: reason, x and y in 16 bits
    // in the +-2000 range, rotation in 8 bits in the +-180 range and the bullet result.
    private static void Remove(Instance inst, List<Enemy> dead, byte reason, byte result, double now)
    {
        if (dead.Count == 0) return;
        bool hadBoss = false;

        for (int start = 0; start < dead.Count; start += 30)
        {
            List<Enemy> part = dead.Skip(start).Take(30).ToList();
            if (!inst.Filtering) SendKills(inst, null, part, reason, result, now);
            else
            {
                // Only the players who were told about a unit are told that it is gone.
                foreach (NetConnection member in inst.Members.ToList())
                {
                    if (!inst.Known.TryGetValue(member.RemoteUniqueIdentifier, out HashSet<int>? known)) continue;
                    List<Enemy> seen = part.Where(e => known.Contains(e.ShortId)).ToList();
                    if (seen.Count > 0) SendKills(inst, member, seen, reason, result, now);
                }
            }

            foreach (Enemy enemy in part)
            {
                inst.Enemies.Remove(enemy.ShortId);
                foreach (HashSet<int> known in inst.Known.Values) known.Remove(enemy.ShortId);
                if (enemy.Boss) hadBoss = true;
                // A death (not a unit that only vanished, nor the end of a wreck's death show): what its AI leaves on the spot comes
                // on the next tick (SummonOnDeath), so no caller sees new units appear while it goes through the room.
                if (reason == ReasonDestroyedByDamage && !enemy.Wreck && enemy.Ai != null && enemy.Ai.Brain.DeathSummons.Length > 0 &&
                    !inst.DeathSummonsDue.Contains(enemy))
                    inst.DeathSummonsDue.Add(enemy);
            }
        }

        if (hadBoss) SendBossCount(inst);
    }

    // The KillUnitsBatch of up to 30 units, to everybody or only to "only".
    private static void SendKills(Instance inst, NetConnection? only, List<Enemy> part, byte reason, byte result, double now)
    {
        NetOutgoingMessage m = inst.Server.CreateMessage();
        m.Write(MsgKillUnitsBatch);
        m.WriteVariableUInt32((uint)(part.Count + 1));
        foreach (Enemy enemy in part)
        {
            m.Write((float)now);
            m.WriteVariableInt32(enemy.ShortId);
            m.Write(reason);
            m.WriteRangedSingle(Math.Clamp(enemy.X, -2000f, 2000f), -2000f, 2000f, 16);
            m.WriteRangedSingle(Math.Clamp(enemy.Y, -2000f, 2000f), -2000f, 2000f, 16);
            m.WriteRangedSingle(Math.Clamp(NormalizeAngle(enemy.Rot), -180f, 180f), -180f, 180f, 8);
            m.Write(result);
        }
        Broadcast(inst, m, only);
    }

    // Roles whose boss counter is not the bosses alive ("[world]": the guards of Meowza left, WorldServer.Meowza.cs).
    private static readonly Dictionary<string, Func<int>> bossCounters = new Dictionary<string, Func<int>>(StringComparer.Ordinal);

    public static void SetBossCounter(string role, Func<int>? counter)
    {
        lock (Game.Lock)
        {
            if (counter == null) bossCounters.Remove("[" + role + "]");
            else bossCounters["[" + role + "]"] = counter;
        }
    }

    // The counter of a role changed outside of the units (a guard of Meowza died): every player of that role gets it again.
    public static void RefreshBossCount(string role)
    {
        lock (Game.Lock)
        {
            foreach (Instance inst in instances.Values.Distinct().Where(i => i.Role == "[" + role + "]").ToList())
                SendBossCount(inst);
        }
    }

    private static int BossCountOf(Instance inst) =>
        bossCounters.TryGetValue(inst.Role, out Func<int>? counter) ? counter() : inst.Enemies.Values.Count(i => i.Boss);

    // ClientSetNumBossesRemaining: the HUD shows how many bosses are left (in the open world, also the island mission's
    // "Kill N remaining bosses guarding Meowza").
    private static void SendBossCount(Instance inst)
    {
        int bosses = BossCountOf(inst);
        if (bosses == inst.BossesSent) return;
        inst.BossesSent = bosses;
        SendBossCountTo(inst, null);
    }

    private static void SendBossCountTo(Instance inst, NetConnection? only)
    {
        NetOutgoingMessage m = inst.Server.CreateMessage();
        m.Write(MsgClientSetNumBossesRemaining);
        m.Write(BossCountOf(inst));
        Broadcast(inst, m, only);
    }

    // Game notice (waves, bosses): turned off with "chatWarnings": false.
    private static void Warn(Instance inst, string text)
    {
        if (config.ChatWarnings) Reply(inst, text);
    }

    // Speech bubble over an enemy with a key of the game's texts (ClientShowUnitChat), like the dungeon barks.
    // An icon over the unit's head (an AI state's emote): ClientProximityChat sent from the unit itself with a quick chat id and no
    // text. The client draws that quick chat's picture over the unit (SpeechBubbleManager.AddQuickChat) for the time its config
    // gives (5 s); the enemy quick chats are not isInChat, so nothing goes to the chat panel. "Enemy_Exclamation" is the red "!".
    private const ushort MsgClientProximityChat = 1612;

    private static void ShowEmote(Instance inst, Enemy enemy, string quickChat)
    {
        NetOutgoingMessage m = inst.Server.CreateMessage();
        m.Write(MsgClientProximityChat);
        m.Write(enemy.ShortId);       // senderShortId
        m.Write(0UL);                 // accountId (GeneralID: two longs; empty)
        m.Write(0UL);
        m.Write("");                  // userName
        m.Write("");                  // text
        m.Write(0UL);                 // flockId
        m.Write(0UL);
        m.Write("");                  // flockName
        m.Write(QuickChatNetId(quickChat));
        m.Write(true);                // showToSelf
        m.Write(0);                   // rank
        m.Write(0f);                  // offset (Vector3)
        m.Write(0f);
        m.Write(0f);
        Broadcast(inst, m);
    }

    // QuickChatConfig.netIdShort: the hashOverride of the four text quick chats, else the hash of the id (case sensitive).
    private static short QuickChatNetId(string id)
    {
        switch (id)
        {
            case "A": return 1;
            case "B": return 2;
            case "C": return 3;
            case "D": return 4;
            default: return MonoHash.NetIdShort(id);
        }
    }

    private static void Speak(Instance inst, Enemy enemy, string barkKey)
    {
        float pick = (float)Random.Shared.NextDouble();
        foreach (NetConnection member in inst.Members.ToList())
            WorldObjects.SendSpeech(inst.Server, member, enemy.ShortId, barkKey, 5f, WorldObjects.SpeechBig, "", pick);
    }

    // ClientReceiveText with type ServerSays: it shows in the game chat.
    private static void Reply(Instance inst, string text)
    {
        NetOutgoingMessage m = inst.Server.CreateMessage();
        m.Write(MsgClientReceiveText);
        m.Write(text);
        m.Write((byte)0);
        Broadcast(inst, m);
    }

}
