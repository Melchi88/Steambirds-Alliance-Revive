using Lidgren.Network;

// Skill clouds that are alive, for the players who arrive while they last.
//
// CreateCloud sends a cloud to its owner and to the players of the room that see the owner's plane at that moment
// (PlayerRelay.Observers). A player whose plane enters the room later (joins the Nexus or a dungeon, comes back from the hangar)
// was not in that list and never saw the cloud, although it still hurts, heals or shields: the server applies those effects to
// everybody inside it. So every cloud is remembered with the players that got it, and when a plane enters the room
// (PlayerRelay.PlaneSpawned) the server sends it the clouds that are still alive and that it has not got.
//
// The cloud goes with its original start time, so the client ends it at the same moment as the others; its owner is the plane of
// the cloud's owner as the new player knows it (the relay id). A cloud whose owner has left the room is not sent: the client needs
// the owner to place and to follow it. The kill message goes out when the cloud ends, like for the other players (PendingDeath).
public static partial class Game
{
    // A cloud that is alive.
    private sealed class LiveCloud
    {
        public int ShortId;
        public long OwnerPeer;
        public string Room = "";
        public string Name = "";
        public Cloud Cloud = null!;
        public float Start;
        public float X;
        public float Y;
        public float Rotation;
        public short Art;
        public double Until;
        public readonly HashSet<long> Receivers = new HashSet<long>();   // peers that were sent the spawn
    }

    private static readonly List<LiveCloud> liveClouds = new List<LiveCloud>();

    // CreateCloud: the cloud was sent to the owner and to these players.
    private static void RememberCloud(Player owner, NetConnection ownerConnection, int shortId, string name, Cloud cloud, float start,
        float x, float y, float rotation, short art, double until, List<(NetConnection Connection, int OwnerId)> observers)
    {
        var live = new LiveCloud
        {
            ShortId = shortId,
            OwnerPeer = owner.Peer,
            Room = PlayerRelay.RoomOf(ownerConnection) ?? "",
            Name = name,
            Cloud = cloud,
            Start = start,
            X = x,
            Y = y,
            Rotation = rotation,
            Art = art,
            Until = until
        };
        live.Receivers.Add(owner.Peer);
        foreach ((NetConnection connection, _) in observers) live.Receivers.Add(connection.RemoteUniqueIdentifier);
        liveClouds.Add(live);
    }

    // A plane entered the room: the clouds alive in it that this player has not got are sent now. ownerIdFor gives the unit id the
    // player knows the plane of a peer by (0 = it does not see that plane). Called by PlayerRelay.PlaneSpawned, under the lock.
    public static int ReplayLiveClouds(NetServer server, NetConnection target, string room, double now, Func<long, int> ownerIdFor,
        Action<string, string>? log)
    {
        if (liveClouds.Count == 0 || room.Length == 0) return 0;
        long peer = target.RemoteUniqueIdentifier;
        int sent = 0;
        for (int i = liveClouds.Count - 1; i >= 0; i--)
        {
            LiveCloud c = liveClouds[i];
            if (c.Until <= now)
            {
                liveClouds.RemoveAt(i);
                continue;
            }
            if (c.Room != room || c.Receivers.Contains(peer)) continue;
            int ownerId = ownerIdFor(c.OwnerPeer);
            if (ownerId == 0) continue;

            SendCloudSpawn(server, target, c.ShortId, ownerId, c.Cloud, c.Start, c.X, c.Y, c.Rotation, c.Art);
            pendingDeaths.Add(new PendingDeath
            {
                When = c.Until,
                Server = server,
                Connection = target,
                ShortId = c.ShortId,
                X = c.X,
                Y = c.Y,
                Name = c.Name
            });
            c.Receivers.Add(peer);
            sent++;
        }
        if (sent > 0)
            log?.Invoke("SKILL", "[" + room + "] " + sent + " cloud(s) still alive sent to a player who just arrived");
        return sent;
    }

    // The client of this peer lost the clouds it had (it joined a room again after a server switch).
    public static void ForgetCloudReceiver(long peer)
    {
        lock (gate)
        {
            foreach (LiveCloud c in liveClouds) c.Receivers.Remove(peer);
        }
    }

    // Clouds whose time is over leave the list (called with the other end-of-cloud work).
    private static void DropEndedClouds(double now)
    {
        if (liveClouds.Count == 0) return;
        liveClouds.RemoveAll(c => c.Until <= now);
    }
}
