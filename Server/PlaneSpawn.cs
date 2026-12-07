using System;
using Lidgren.Network;

public static class PlaneSpawn
{
    // ID of the SpawnUnitsBatch message (GeneratedDispatcher.Pack_SpawnUnitsBatch).
    public const ushort MsgSpawnUnitsBatch = 45862;

    // Index of the "playerPlane" prefab (prefab_table.txt: playerPlanePrefabIndex=0).
    public const int PlayerPlanePrefabId = 0;

    // GetTemplateHash("playerPlane") on the client (runtime_values.txt).
    // Default only: each class flies with its own template (planeName), see Planes\PlayerPlaneTemplates.cs.
    public const short PlayerPlaneTemplateHash = 32607;

    // playerTeam.teamIndex on the client (runtime_values.txt).
    public const int PlayerTeamIndex = 0;

    // Id of a player's plane in the world (its shortId). Every plane that spawns, on any server role, takes a new id from one counter
    // of the whole server, and the owner's game and the games of the other players in the room know the plane by that same id
    // (PlayerRelay shows it to them under it). So an id names one plane for everybody: a turret or a mine sent with its owner's plane
    // as parentShortId joins that plane's family on every screen (the client puts it in the family whose root has that id, and the
    // engineer's "teleport to turret" looks for its own family), an enemy aiming at a plane names the same plane for every player,
    // and a bullet id (owner shortId << 32 | counter) is unique in the room. Until 0.14.0 every player's own plane was 1000 (1001...
    // after a hangar swap) and only the others saw a relay id, so in a shared room a turret of one player was put in the family of
    // another player's plane. Changing planes in the hangar takes a new id too: the old plane and the new one arrive together and the
    // client discards a spawn whose shortId is still alive (EntityHandler.SpawnFromQueue).
    // The range starts above the loot bags (5,000,000) and far above the buildings and the enemies of an instance.
    public const int FirstPlaneShortId = 7000000;

    private static int lastPlaneShortId = FirstPlaneShortId - 1;

    // KillUnitsBatch (GeneratedDispatcher.Pack_KillUnitsBatch) e KillReason.ChangePlane.
    public const ushort MsgKillUnitsBatch = 45863;
    public const byte ReasonPlaneSwap = 16;

    // A new id for a plane that spawns (never given before while this server runs).
    public static int NewPlaneShortId()
    {
        return System.Threading.Interlocked.Increment(ref lastPlaneShortId);
    }

    // KillUnitsBatch with one item: the player's plane leaves the world because they swapped planes in the hangar
    // (KillReason.ChangePlane). On the client this is NOT a death: GameClient.OnPlayerPlaneDied does not take the plane
    // out of the hangar or open the death screen.
    // Order: ListEntityKillStructCopperSerializer (Count + 1), EntityKillStructSerializer (float time,
    // varint shortId) and KillInfoSerializer (reason, x and y in 16 bits, rotation in 8 bits, BulletHitResult).
    public static void WritePlaneSwap(NetBuffer buf, float time, int shortId, float x, float y, float rotation)
    {
        buf.Write(MsgKillUnitsBatch);
        buf.WriteVariableUInt32(2u);            // 1 item + 1
        buf.Write(time);
        buf.WriteVariableInt32(shortId);
        buf.Write(ReasonPlaneSwap);
        buf.WriteRangedSingle(Math.Clamp(x, -2000f, 2000f), -2000f, 2000f, 16);
        buf.WriteRangedSingle(Math.Clamp(y, -2000f, 2000f), -2000f, 2000f, 16);
        float rot = rotation;
        while (rot > 180f) rot -= 360f;
        while (rot < -180f) rot += 360f;
        buf.WriteRangedSingle(rot, -180f, 180f, 8);
        buf.Write((byte)0);                     // BulletHitResult.None
    }

    // Writes the SpawnUnitsBatch message with a single item: the player's plane.
    // options: buffer of PlayerData.WritePlaneOptions (unitOptions). Null = no options.
    // shortId: a new id of NewPlaneShortId, on the first spawn and on a plane swap.
    // templateHash: UnitConfig of the plane (PlayerPlaneTemplates.ForClass). It decides how the plane flies and aims:
    // walkerClassPlane = 8 directions + guns follow the mouse; playerPlane = always forward + guns forward.
    // Writing order equal to ListEntitySpawnStructCopperSerializer.Write, EntitySpawnStructSerializer.Write,
    // NetBufferCopperSerializer.Write and FieldUpdateSerializer.Write.
    //
    // WARNING: two counts of this message follow the Copper "value + 1" rule (0 = null):
    //  - the list sends Count + 1. Sending 1 becomes an EMPTY list: the client logs "items=0",
    //    the plane does not spawn and the camera has no target (black screen).
    //  - unitOptions sends LengthBytes + 1. Sending only the size makes the client read one byte less
    //    (it loses the decoration byte and the rest of the message comes out misaligned).
    public static void WritePlaneSpawn(NetBuffer buf, long playerAuthority, int shortId, float spawnTime, float x, float y, float rotation,
        NetBuffer? options = null, short templateHash = PlayerPlaneTemplateHash, string? variant = null)
    {
        const int itemCount = 1;

        buf.Write(MsgSpawnUnitsBatch);          // ushort: message ID
        buf.WriteVariableUInt32((uint)(itemCount + 1)); // List<T>: Count + 1 (0 = null list)

        buf.Write(spawnTime);                   // float spawnTime
        buf.WriteVariableInt32(PlayerPlanePrefabId);  // int prefabId
        buf.WriteVariableInt32(shortId);        // int shortId
        buf.Write(templateHash);                // short templateHash (planeName of the class)
        buf.Write((short)0);                    // short familyRootTemplateHash
        buf.WriteVariableInt32(0);              // int parentShortId (0 = none)
        buf.WriteVariableInt32(PlayerTeamIndex);        // int teamIndex
        buf.Write((short)0);                    // short artReplacement
        buf.Write(playerAuthority);             // PeerId: Lidgren long (8 bytes)

        // unitOptions (NetBufferCopperSerializer): LengthBytes + 1, then the bytes. 0 = null.
        if (options == null)
        {
            buf.WriteVariableInt32(0);
        }
        else
        {
            buf.WriteVariableInt32(options.LengthBytes + 1);
            buf.Write(options);                  // the LengthBytes of the options buffer
        }

        // FieldUpdate: POS (1) + ROT (4) mask, and the variant (524288) when it is not the default one: the client builds the plane
        // art from it (Entity.SyncVariant), as the original spawn did. Order: position, rotation, variant (a string).
        bool withVariant = !string.IsNullOrEmpty(variant) && !string.Equals(variant, "default", StringComparison.Ordinal);
        buf.WriteVariableUInt32(1u | 4u | (withVariant ? 524288u : 0u));
        WriteScaled(buf, x, 1024f);
        WriteScaled(buf, y, 1024f);
        WriteScaled(buf, rotation, 32f);
        if (withVariant) buf.Write(variant!);
    }

    // The client's ScaledHelper.WriteScaled: variable integer of floor(value * scale).
    private static void WriteScaled(NetBuffer buf, float val, float scale)
    {
        buf.WriteVariableInt32((int)Math.Floor((double)val * scale));
    }
}
