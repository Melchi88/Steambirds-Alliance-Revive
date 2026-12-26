using Lidgren.Network;

// Two messages about effects that the client sends about its own plane (the original server's bodies are empty in the decompiled GameServer,
// so what they are for comes from the client code that sends them):
//   ServerReportPlayerEffect (13289)  UnitScript.ApplyEffect on the LOCAL plane: Slow, Burn, Confuse, Teleporting... that took. The client
//                                     keeps its own effects, so the server only writes them down (Player.Effects, PlayerEffectStrength).
//                                     The other players already see them: the plane's flags go to them in every FieldUpdate (PlayerRelay).
//   ServerShowInstantEffect (60850)   GameClient.TriggerLocalInstantEffect: the plane played an instant effect on itself (teleport_arrive,
//                                     playerLevelUp...) and played it locally. The server tells the players who see that plane with
//                                     ClientInstantEffect (58535), with the id the observer knows the plane by.
public static partial class Game
{
    private const ushort MsgReportPlayerEffect = 13289;
    private const ushort MsgShowInstantEffect = 60850;
    private const ushort MsgClientInstantEffect = 58535;

    // The client plays at most a few instant effects at once (it takes 10 a frame from its queue); more than this per second is spam.
    private const int InstantEffectsPerSecond = 12;

    // ServerReportPlayerEffect(EffectType effect, float effectAmount, float effectDuration, float clientFixedTime, float clientChosenServerTime).
    // At the end the read goes back to the start of the arguments, so the generic log decodes the whole message.
    private static void HandlePlayerEffect(Player j, NetIncomingMessage msg, double now)
    {
        var start = msg.Position;
        try
        {
            int effect = msg.ReadByte();
            float amount = msg.ReadSingle();
            float duration = msg.ReadSingle();
            if (!float.IsFinite(amount) || !float.IsFinite(duration) || duration > 3600f) return;
            (j.Effects ??= new EnemyStatus()).Record(effect, amount, duration, now);
        }
        finally
        {
            msg.Position = start;
        }
    }

    // How strong a status effect is on the plane of this player right now, as the client reported it (0 = none). For the rules of the
    // server that need to know: a plane that is Confused, Slowed or Teleporting.
    public static float PlayerEffectStrength(long peer, int effect, double now)
    {
        lock (gate)
        {
            return players.TryGetValue(peer, out Player? player) && player.Effects != null ? player.Effects.Strength(effect, now) : 0f;
        }
    }

    // ServerShowInstantEffect(InstantEffectRequest req): shortID (varint), fxID (short), offset x, y, z (varint, x20), scale (varint, x10).
    // Only the effects of the sender's own plane go on, with a known id: an unknown id would stop the effect queue of every client that
    // gets it (GameClient.ShowInstantEffectsFromQueue returns on it without taking it off the queue).
    private static void HandleInstantEffect(NetServer server, Player j, NetIncomingMessage msg, double now, Action<string, string> log)
    {
        var start = msg.Position;
        try
        {
            int shortId = msg.ReadVariableInt32();
            short fx = msg.ReadInt16();
            int ox = msg.ReadVariableInt32();
            int oy = msg.ReadVariableInt32();
            int oz = msg.ReadVariableInt32();
            int scale = msg.ReadVariableInt32();

            if (j.PlaneShortId == 0 || shortId != j.PlaneShortId || msg.SenderConnection == null) return;
            if (Math.Abs(ox) > 1000 || Math.Abs(oy) > 1000 || Math.Abs(oz) > 1000 || scale < 0 || scale > 200) return;
            if (!InstantEffectIds.Known(fx)) return;

            if (now - j.InstantFxSecond >= 1.0)
            {
                j.InstantFxSecond = now;
                j.InstantFxCount = 0;
            }
            if (++j.InstantFxCount > InstantEffectsPerSecond) return;

            foreach (var (observer, relayId) in PlayerRelay.Observers(msg.SenderConnection))
            {
                if (observer.Status != NetConnectionStatus.Connected) continue;
                NetOutgoingMessage m = server.CreateMessage();
                m.Write(MsgClientInstantEffect);
                m.WriteVariableInt32(relayId);
                m.Write(fx);
                m.WriteVariableInt32(ox);
                m.WriteVariableInt32(oy);
                m.WriteVariableInt32(oz);
                m.WriteVariableInt32(scale);
                server.SendMessage(m, observer, NetDeliveryMethod.ReliableOrdered, 0);
            }
        }
        finally
        {
            msg.Position = start;
        }
    }
}

// The ids of the instant effects of the game (the "instantEffects" file of the configBinary): the id of an effect is the Mono hash of its
// name, as InstantEffectConfig.ID computes it.
public static class InstantEffectIds
{
    private static readonly object gate = new object();
    private static string loadedFrom = "";
    private static HashSet<short> ids = new HashSet<short>();

    // True when this is the id of an instant effect of the game. True for everything when the game data is not loaded (nothing to check
    // against), so a server without game data still relays.
    public static bool Known(short id)
    {
        if (!ConfigBinary.Loaded) return true;
        lock (gate)
        {
            if (loadedFrom != ConfigBinary.LoadedPath)
            {
                loadedFrom = ConfigBinary.LoadedPath;
                var built = new HashSet<short>();
                foreach (KeyValuePair<string, ConfigNode> pair in ConfigBinary.Get("instantEffects").Pairs) built.Add(MonoHash.StatefulEffectId(pair.Key));
                ids = built;
            }
            return ids.Count == 0 || ids.Contains(id);
        }
    }
}
