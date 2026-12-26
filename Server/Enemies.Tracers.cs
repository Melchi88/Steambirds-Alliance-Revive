using Lidgren.Network;

// Harmless bullets that home in on a player and end there ("fire.tracerGuns" of an AI state): the dotted green line of Kai's Timed Bomb.
//
// The client only checks a bullet against a plane when the bullet deals damage (BulletScript.HandleHit returns at damage 0), so a harmless
// one never ends at a plane. The shot names its target, so the client bends it toward that plane every frame and it cannot miss
// (AiTracers, Shared\EnemyAi: the same curve). The server follows each one and ends it with ClientKillBullet, the game's own message,
// when it reaches that plane. One that runs out of flight time first (gun speed x duration) fades on its way there. The kill carries the time of the touch on the same clock as
// the shot, so a client that draws a moment behind the server ends it at the right place too. Only mounts with one bullet per shot: the
// bullets of a spread would need the client's own order of them.
public static partial class Enemies
{
    // A plane's reach: the same circle the simulator uses for a hit (AiSim.StepBullets).
    private const float TracerReach = 1.2f;
    // Players farther than this from the bullet do not see it: they are not told.
    private const float TracerSight = 80f;

    private sealed class TracerShot
    {
        public ulong Bullet;
        public float X, Y, DirX, DirY, Speed;
        // The plane it follows, and where that plane was last seen alive (the client keeps flying there too).
        public long Target;
        public float TargetX, TargetY;
        public double At, Until;
    }

    // Called right before the shot is sent: the bullet takes the unit's next bullet id (BulletId = owner << 32 | counter).
    // Returns true when the shot homes in on the player in focus: the caller names that plane in it.
    private static bool TrackTracer(Instance inst, Enemy enemy, GameGun gun, float gunRotation, double now)
    {
        if (gun.Multi > 1 || gun.Speed <= 0.05f || inst.PlayerShortId == 0) return false;
        PlayerTrack? target = inst.Tracks.Values.FirstOrDefault(t => t.ShortId == inst.PlayerShortId);
        if (target == null) return false;
        float heading = (enemy.Rot + gunRotation) * Rad;
        inst.Tracers.Add(new TracerShot
        {
            Bullet = ((ulong)(uint)enemy.ShortId << 32) | (uint)enemy.BulletCounter,
            X = enemy.X, Y = enemy.Y, DirX = MathF.Sin(heading), DirY = MathF.Cos(heading), Speed = gun.Speed * ShotSpeedOf(enemy),
            Target = target.Peer, TargetX = target.X, TargetY = target.Y,
            At = now, Until = now + (gun.Duration > 0.05f ? gun.Duration : 1.5f) * ShotReachOf(enemy)
        });
        return true;
    }

    private static void UpdateTracers(Instance inst, double now)
    {
        for (int i = inst.Tracers.Count - 1; i >= 0; i--)
        {
            TracerShot shot = inst.Tracers[i];
            if (inst.Tracks.TryGetValue(shot.Target, out PlayerTrack? target) && target.Has && target.Alive)
            {
                shot.TargetX = target.X;
                shot.TargetY = target.Y;
            }
            bool hit = SteambirdsAi.AiTracers.Position(shot.X, shot.Y, shot.DirX, shot.DirY, shot.Speed, (float)(now - shot.At),
                shot.TargetX, shot.TargetY, out float x, out float y) || Distance(x, y, shot.TargetX, shot.TargetY) <= TracerReach;
            if (!hit && now < shot.Until) continue;
            inst.Tracers.RemoveAt(i);
            if (!hit) continue;
            foreach (NetConnection member in inst.Members.ToList())
            {
                if (!inst.Tracks.TryGetValue(member.RemoteUniqueIdentifier, out PlayerTrack? t) || !t.Has ||
                    Distance(x, y, t.X, t.Y) > TracerSight) continue;
                GunFireBatcher.FlushFor(member);   // the shot that made this bullet goes first
                ScreenEffects.VanishBullet(inst.Server, member, shot.Bullet, x, y, (float)now);
            }
        }
    }
}
