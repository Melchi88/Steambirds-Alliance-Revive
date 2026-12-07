using System.Globalization;
using Lidgren.Network;

// Sale stalls. The game has the pieces of a stall but no way to use it: the client's TradeClient sends RequestOpenStall(Vector2) `60871`
// (RPC, answers a bool) and RequestCloseStall `22615`, but the line that calls them is cut out of this build (the key "System_Open_Trade_Stall"
// is read and thrown away), and the stall itself (the entity "TradingStall", prefab 20) is only a sign: a carrier's art with the text
// "<vendor>'s stall" and a trigger zone that does nothing. The original server's rules are in its TradeServer: a stall cannot be closer to
// another than twice its radius, a vendor has one stall at a time, and it goes when the vendor closes it.
//
// What this does, rebuilt on top of that:
//  - the two messages above, with those rules, and /stall (open or close at the plane) for a client that has no stall key; the Steambirds
//    Quieter plugin 1.30.0 puts the client's own TradeClient on a key (StallKey) so the game's messages are the ones used;
//  - the stall entity is spawned for every pilot who sees the vendor's plane (its options are the vendor's id as THAT client knows it: the
//    client looks the vendor up when the sign appears, so the sign is only sent after the vendor's plane), and taken away when it closes;
//  - the stall is open for business: a pilot inside its radius who picks Trade on the vendor gets the secure-trade window at once, without
//    the vendor having to answer (SecureTrade.Initiate asks OpensTradeFor; social.json "stallAutoTrade"). The trade itself is the game's own
//    (items and gold, 4 slots, both sides accept, fee), so nothing is invented about prices.
// The stall closes when its vendor's plane is gone (destroyed, swapped, left), the vendor leaves the room or the connection drops.
public static class SaleStalls
{
    public const ushort RpcOpenStall = 60871;
    public const ushort MsgCloseStall = 22615;

    private const int PrefabTradingStall = 20;                 // prefab_table.txt: 20 TradingStall
    private const byte ReasonDestroyed = 2;                    // KillReason.Destroyed
    private const float MaxOffset = 25f;                       // how far from the plane the client may put the stall
    private const double CheckEvery = 0.5;

    private sealed class Stall
    {
        public NetServer Server = null!;
        public NetConnection Vendor = null!;
        public long Peer;
        public string Name = "";
        public string Room = "";
        public int Id;
        public float X;
        public float Y;
        public int PlaneShortId;                               // the vendor's own plane when the stall opened
        public double NextCheck;
        // Who was sent the sign (peer id -> connection), the vendor included.
        public readonly Dictionary<long, NetConnection> ShownTo = new Dictionary<long, NetConnection>();
    }

    private static readonly Dictionary<long, Stall> stalls = new Dictionary<long, Stall>();   // by the vendor's peer id
    private static double lastNow;                                // the clock of the last message or turn: for the signs a dropped player leaves

    public static bool Handles(ushort id) => id == RpcOpenStall || id == MsgCloseStall;

    private static float Radius => SocialSettingsFile.Current.StallRadius;

    // The message is positioned after the message id. Returns true when it was one of the stall messages.
    public static bool Handle(NetServer server, NetIncomingMessage msg, ushort id, string role, double now, Action<string, string> log)
    {
        if (!Handles(id)) return false;
        NetConnection connection = msg.SenderConnection;
        lock (Game.Lock)
        {
            lastNow = now;
            if (id == RpcOpenStall)
            {
                float x = msg.ReadSingle();
                float y = msg.ReadSingle();
                ushort rpc = msg.ReadUInt16();
                bool opened = Open(server, connection, x, y, now, role, log, out string refusal);
                SocialWire.ReplyBool(server, connection, rpc, opened);
                if (!opened && refusal.Length > 0) WorldObjects.SendChat(server, connection, refusal);
            }
            else if (stalls.TryGetValue(connection.RemoteUniqueIdentifier, out Stall? stall))
            {
                Close(stall, "You closed your stall.", now, log);
            }
        }
        return true;
    }

    // /stall: opens a stall at the plane, or closes the one the player has. /stall open and /stall close do one thing only.
    public static bool Command(NetServer server, NetConnection connection, string role, List<string> pieces, double now, Action<string, string> log)
    {
        if (pieces.Count == 0 || !pieces[0].Trim().Equals("/stall", StringComparison.OrdinalIgnoreCase)) return false;
        string what = pieces.Count > 1 ? pieces[1].Trim().ToLowerInvariant() : "";
        lock (Game.Lock)
        {
            bool has = stalls.TryGetValue(connection.RemoteUniqueIdentifier, out Stall? stall);
            if (has && what != "open")
            {
                Close(stall!, "You closed your stall.", now, log);
                return true;
            }
            if (!has && what == "close")
            {
                WorldObjects.SendChat(server, connection, "You have no stall open.");
                return true;
            }
            if (!Game.GetPlane(connection.RemoteUniqueIdentifier, out float x, out float y, out _, out _))
            {
                WorldObjects.SendChat(server, connection, "You need a plane in the air to open a stall.");
                return true;
            }
            if (!Open(server, connection, x, y, now, role, log, out string refusal) && refusal.Length > 0)
                WorldObjects.SendChat(server, connection, refusal);
        }
        return true;
    }

    private static bool Open(NetServer server, NetConnection connection, float x, float y, double now, string role, Action<string, string> log,
        out string refusal)
    {
        refusal = "";
        long peer = connection.RemoteUniqueIdentifier;
        string name = PlayerSessions.NameOf(connection);

        if (!SocialSettingsFile.Current.StallsEnabled)
        {
            refusal = "Sale stalls are turned off on this server.";
            return false;
        }
        if (stalls.ContainsKey(peer))
        {
            refusal = "You already have a stall open: close it first.";
            return false;
        }
        string? room = PlayerRelay.RoomOf(connection);
        if (room == null)
        {
            refusal = "There are no stalls here (the tutorial is private).";
            return false;
        }
        if (!Game.GetPlane(peer, out float planeX, out float planeY, out bool alive, out int planeId) || !alive || planeId == 0)
        {
            refusal = "You need a plane in the air to open a stall.";
            return false;
        }

        // The client says where; the server only believes a place near the plane it knows.
        if (!float.IsFinite(x) || !float.IsFinite(y) || Distance(x, y, planeX, planeY) > MaxOffset)
        {
            x = planeX;
            y = planeY;
        }

        float closest = 2f * Radius;
        foreach (Stall other in stalls.Values)
        {
            if (other.Server != server || other.Room != room) continue;
            if (Distance(x, y, other.X, other.Y) < closest)
            {
                refusal = "Another stall is too close: move " + Math.Ceiling(closest - Distance(x, y, other.X, other.Y)).ToString(CultureInfo.InvariantCulture) + " units away.";
                return false;
            }
        }

        var stall = new Stall
        {
            Server = server,
            Vendor = connection,
            Peer = peer,
            Name = name,
            Room = room,
            Id = WorldObjects.NewShortId(),
            X = x,
            Y = y,
            PlaneShortId = planeId,
            NextCheck = now + CheckEvery
        };
        stalls[peer] = stall;

        // The vendor and the players who see the vendor's plane (one plane id for everybody since 0.14.0, PlaneSpawn.NewPlaneShortId).
        Show(stall, connection, planeId, now);
        foreach ((NetConnection observer, int ownerId) in PlayerRelay.Observers(connection))
            Show(stall, observer, ownerId, now);

        foreach (NetConnection member in PlayerRelay.RoomMembers(server, connection))
        {
            if (member == connection) continue;
            WorldObjects.SendChat(server, member, name + " opened a stall. Pick Trade on their plane to buy and sell" +
                (SocialSettingsFile.Current.StallAutoTrade ? " (fly within " + Radius.ToString("0.#", CultureInfo.InvariantCulture) + " units: they do not need to answer)." : "."));
        }
        WorldObjects.SendChat(server, connection, "Your stall is open. Pilots who pick Trade on you" +
            (SocialSettingsFile.Current.StallAutoTrade ? " from within " + Radius.ToString("0.#", CultureInfo.InvariantCulture) + " units get the trade window at once" : " can trade with you") +
            ". Close it with /stall" + " (it also closes when your plane is gone).");
        log("STALL", "[" + role + "] " + name + " opened a stall at (" + x.ToString("0", CultureInfo.InvariantCulture) + ", " +
            y.ToString("0", CultureInfo.InvariantCulture) + ") in " + room + ", seen by " + stall.ShownTo.Count + " player(s)");
        return true;
    }

    // The sign of the stall for one player: the entity "TradingStall" with the vendor's id (as that player knows the vendor) as its option.
    private static void Show(Stall stall, NetConnection to, int vendorIdForThem, double now)
    {
        if (to.Status != NetConnectionStatus.Connected || stall.ShownTo.ContainsKey(to.RemoteUniqueIdentifier)) return;
        WorldObjects.SendBuilding(stall.Server, to, stall.Id, PrefabTradingStall, stall.X, stall.Y, 0f,
            vendorIdForThem.ToString(CultureInfo.InvariantCulture), now);
        stall.ShownTo[to.RemoteUniqueIdentifier] = to;
    }

    private static void Hide(Stall stall, NetConnection from, double now)
    {
        if (from.Status == NetConnectionStatus.Connected)
            WorldObjects.SendRemoval(stall.Server, from, stall.Id, stall.X, stall.Y, ReasonDestroyed, now);
        stall.ShownTo.Remove(from.RemoteUniqueIdentifier);
    }

    private static void Close(Stall stall, string toVendor, double now, Action<string, string> log)
    {
        foreach (NetConnection shown in stall.ShownTo.Values.ToList()) Hide(stall, shown, now);
        stalls.Remove(stall.Peer);
        if (toVendor.Length > 0) WorldObjects.SendChat(stall.Server, stall.Vendor, toVendor);
        log("STALL", stall.Name + "'s stall closed");
    }

    // Each loop turn of a game server: the signs follow who sees the vendor, and a stall whose vendor is gone closes.
    public static void Update(NetServer server, double now, Action<string, string> log)
    {
        if (stalls.Count == 0) return;
        lock (Game.Lock)
        {
            lastNow = now;
            foreach (Stall stall in stalls.Values.Where(s => s.Server == server && now >= s.NextCheck).ToList())
            {
                stall.NextCheck = now + CheckEvery;

                if (stall.Vendor.Status != NetConnectionStatus.Connected)
                {
                    Close(stall, "", now, log);
                    continue;
                }
                int planeNow = Game.GetPlaneShortId(stall.Vendor);
                if (planeNow == 0 || planeNow != stall.PlaneShortId || PlayerRelay.RelayIdOf(stall.Peer) == 0)
                {
                    Close(stall, "Your stall closed: your plane is gone.", now, log);
                    continue;
                }
                if (PlayerRelay.RoomOf(stall.Vendor) != stall.Room)
                {
                    Close(stall, "Your stall closed: you left the place where you opened it.", now, log);
                    continue;
                }

                // Pilots who see the vendor's plane see the stall; the ones who stopped seeing the plane lose the sign.
                var seeing = new Dictionary<long, (NetConnection Connection, int OwnerId)>();
                foreach ((NetConnection observer, int ownerId) in PlayerRelay.Observers(stall.Vendor))
                    seeing[observer.RemoteUniqueIdentifier] = (observer, ownerId);
                foreach (long peer in stall.ShownTo.Keys.Where(p => p != stall.Peer && !seeing.ContainsKey(p)).ToList())
                    Hide(stall, stall.ShownTo[peer], now);
                foreach ((NetConnection observer, int ownerId) in seeing.Values)
                    Show(stall, observer, ownerId, now);
            }
        }
    }

    // The connection ended (dropped, or went to another server): its stall goes with it.
    public static void PlayerLeft(NetConnection? connection, Action<string, string> log)
    {
        if (connection == null) return;
        lock (Game.Lock)
        {
            if (stalls.TryGetValue(connection.RemoteUniqueIdentifier, out Stall? stall)) Close(stall, "", lastNow, log);
            // A player who was only looking: they are not shown anything any more.
            foreach (Stall other in stalls.Values) other.ShownTo.Remove(connection.RemoteUniqueIdentifier);
        }
    }

    // SecureTrade.Initiate: is "vendor" a pilot with a stall open who takes trades from "buyer" without answering? The buyer has to be in
    // the same room and inside the stall's radius (a small margin for the plane's movement).
    public static bool OpensTradeFor(NetConnection vendor, NetConnection buyer)
    {
        if (!SocialSettingsFile.Current.StallAutoTrade) return false;
        lock (Game.Lock)
        {
            if (!stalls.TryGetValue(vendor.RemoteUniqueIdentifier, out Stall? stall)) return false;
            if (PlayerRelay.RoomOf(buyer) != stall.Room) return false;
            if (!Game.GetPlane(buyer.RemoteUniqueIdentifier, out float x, out float y, out bool alive, out _) || !alive) return false;
            return Distance(x, y, stall.X, stall.Y) <= Radius + 1.5f;
        }
    }

    private static float Distance(float ax, float ay, float bx, float by)
    {
        float dx = ax - bx, dy = ay - by;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
