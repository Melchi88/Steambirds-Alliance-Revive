namespace SteambirdsAi;

// A simulated unit: the mount clocks and the shots.
public sealed partial class AiSimUnit
{
    // The mount clocks of the game (GunMountInfo.Sync / MaybeReload), for a unit whose mounts follow each other (the server does the same,
    // Enemies.TickMounts): when the unit wakes, every mount starts empty and reloads its syncOffset later; whenever a mount reloads, the
    // mounts that follow it are emptied and reload their syncOffset later, so their bursts start in step with it.
    private void TickMounts(double now)
    {
        MountSyncPlan? plan = syncPlan;
        if (plan == null || plan.Parent.Length != guns.Count) return;
        if (!mountsSynced)
        {
            mountsSynced = true;
            for (int i = 0; i < guns.Count; i++)
            {
                guns[i].Ammo = 0;
                guns[i].NextShot = now;
                guns[i].ReloadUntil = now + plan.Offset[i];
            }
        }
        for (int i = 0; i < guns.Count; i++)
        {
            SimGun gun = guns[i];
            if (gun.Ammo > 0 || now < gun.ReloadUntil) continue;
            gun.Ammo = Math.Max(1, gun.Model.Burst);
            foreach (int child in plan.Children[i])
            {
                guns[child].Ammo = 0;
                guns[child].NextShot = now;
                guns[child].ReloadUntil = now + plan.Offset[child];
            }
        }
    }

    // A state with fire.reload just started: the guns it fires start over, empty and ready after their syncOffset (0 for a mount that
    // follows none). Same rule as the server (Enemies.ReloadStateGuns).
    private void ReloadGuns(AiOutput o, double now)
    {
        MountSyncPlan? plan = syncPlan;
        for (int i = 0; i < guns.Count; i++)
        {
            SimGun gun = guns[i];
            if (o.Guns.Length > 0 && Array.IndexOf(o.Guns, gun.Model.Index) < 0) continue;
            gun.Ammo = 0;
            gun.NextShot = now;
            gun.ReloadUntil = now + (plan != null && i < plan.Offset.Length ? plan.Offset[i] : 0f);
        }
    }

    // The numbers the jitter of a gun draws: a generator of its own, with a fixed seed, so a run shows the same scatter every time and the
    // rest of the simulation (which draws from the world's) does not change when a gun scatters. Seeded again when the guns are reset.
    private Random? strayNumbers;
    private const int StraySeed = 20190510;

    // The bullets of one shot are centered on the mount direction and GunPattern.MultiSpread degrees apart (a 360 degree
    // mount with several bullets throws a ring). A speed of 0 stays put: the trail the Worker Bee leaves behind.
    // The rest is the client's GunWielder.CreateBullets, with the rules of the game's config (GunBulletRules, when it was read): each bullet
    // strays by Jitter x (a - b); the speed and the life grow by MultiSpeed and MultiLifetime for each bullet after the first (not
    // centered); Turn is added to the way the bullet flies, but not to where it leaves the barrel; a bullet that a negative MultiLifetime
    // leaves with no more than 0.025 s of life is not made.
    private void Shoot(AiGunStats m, float rotation, bool tracer = false)
    {
        int bullets = Math.Max(1, m.Multi);
        float bulletGap = GunPattern.Spread(m.Pattern, bullets, m.Arc);
        GunBulletRules? rules = m.Pattern?.Bullet;
        bool marker = m.Speed <= 0.05f;
        float baseLife = m.Duration > 0.05f ? m.Duration : 1.5f;
        // Where the client makes each bullet (GunWielder.CreateBullets): the mount's place on the unit and the side by side
        // step of a shot, both turned with the unit, then the length of the barrel along the bullet's own way.
        float facing = Rot * AiMath.Rad;
        float sin = MathF.Sin(facing), cos = MathF.Cos(facing);
        float barrel = m.Pattern?.FlashOffset ?? 0f;
        for (int i = 0; i < bullets; i++)
        {
            float place = i - (bullets - 1) * 0.5f;
            float spread = place * bulletGap;
            float stray = 0f;
            if (rules != null && rules.Jitter != 0f)
            {
                strayNumbers ??= new Random(StraySeed);
                stray = rules.Jitter * (strayNumbers.NextSingle() - strayNumbers.NextSingle());
            }
            float aimed = Rot + rotation + spread + stray;
            float degrees = aimed + (rules?.Turn ?? 0f);
            float heading = degrees * AiMath.Rad;
            float aimHeading = aimed * AiMath.Rad;
            float shotSpeed = marker ? 0f : Math.Max(0f, m.Speed + i * (rules?.MultiSpeed ?? 0f)) * Look.ShotSpeed;
            float life = (baseLife + i * (rules?.MultiLifetime ?? 0f)) * Look.ShotReach;
            if (life <= 0.025f && rules != null && rules.MultiLifetime < 0f) continue;
            float right = m.OffsetX + place * (m.Pattern?.MultiOffsetX ?? 0f);
            float ahead = m.OffsetY + place * (m.Pattern?.MultiOffsetY ?? 0f);
            float x = X + right * cos + ahead * sin + MathF.Sin(aimHeading) * barrel;
            float y = Y - right * sin + ahead * cos + MathF.Cos(aimHeading) * barrel;
            var shot = new AiSimBullet
            {
                X = x, Y = y,
                VX = MathF.Sin(heading) * shotSpeed,
                VY = MathF.Cos(heading) * shotSpeed,
                Life = life,
                Gun = m.Index,
                Source = m,
                Heading = degrees,
                Multiple = Math.Clamp(Tuning.DamageMultiple, 1, 10),
                Harmless = tracer,
                StartX = x, StartY = y,
                DirX = MathF.Sin(heading), DirY = MathF.Cos(heading),
                Speed = tracer && bullets == 1 ? shotSpeed : 0f
            };
            world.Bullets.Add(shot);
            if (m.Look == null || m.Look.Flash) world.AddEffect(AiSimFxKind.Muzzle, shot);
        }
    }

    // Same rules as Enemies.Fire of the server: burst of shots at the fire rate, then the reload.
    private void Fire(AiOutput? o, bool hasTarget)
    {
        double now = world.Time;
        // The AI's own delay wins over the unit type's when it sets one (the server's Enemies.FirstShotDelay).
        if (now < bornAt + 0.3 + Math.Max(0f, Brain?.FirstShotDelay ?? Tuning.FirstShotDelay)) return;
        // Guns that take turns (fire.oneAtATime), the same rule as the server. It takes two guns to take turns.
        bool oneAtATime = o != null && o.OneAtATime && ActiveGuns().Take(2).Count() > 1;
        // The mounts' own clocks run whether or not the unit shoots now (the client ticks every mount every frame). Guns that take
        // turns follow no clock but their own.
        if (!oneAtATime) TickMounts(now);
        if (o == null || !o.FireEnabled) return;
        // Always fire: no player needed and the range is not read. Same rule as the server (Enemies.Fire).
        bool always = o.AlwaysFire;
        if (!hasTarget && !always) return;

        float rateMult = Tuning.FireRateMult > 0f ? Tuning.FireRateMult : 1f;
        rateMult *= o.RateMult > 0f ? o.RateMult : 0.0001f;
        float lead = o.AimLead >= 0f ? o.AimLead : Tuning.AimLead;

        if (oneAtATime && !turns.Ready(now)) return;
        for (int step = 0; step < guns.Count; step++)
        {
            // Every gun in order, or (one at a time) from the gun that holds the turn until one takes it.
            int at = oneAtATime ? turns.Gun(step, guns.Count) : step;
            SimGun gun = guns[at];
            AiGunStats m = gun.Model;
            bool tracer = m.Damage <= 0f && o.IsTracer(m.Index);
            bool plain = m.Damage <= 0f && !tracer && o.IsHarmless(m.Index);
            if (!tracer && !plain && o.Guns.Length > 0 && Array.IndexOf(o.Guns, m.Index) < 0) continue;
            if (m.Damage <= 0f && !tracer && !plain) continue;
            if (tracer && !hasTarget) continue;
            // fire.sweep, the same rule as the server.
            if (o.Sweep && m.Pattern != null && StateTime < m.Pattern.SyncOffset) continue;

            int burst = o.BurstOf(m.Index, m.Burst);
            if (gun.Ammo <= 0 && now >= gun.ReloadUntil) gun.Ammo = burst;
            // Loaded with the gun's own burst (at birth, by a mount it follows, in another state): the state's number is the limit.
            else if (gun.Ammo > burst) gun.Ammo = burst;
            if (gun.Ammo <= 0) continue;    // cooling down (with turns: the next gun may have it)
            // Between two shots of its burst: with turns, the others wait for it.
            if (now < gun.NextShot)
            {
                if (!oneAtATime) continue;
                turns.Hold(at);
                return;
            }

            float tx = world.PlayerX;
            float ty = world.PlayerY;
            float dist = AiMath.Distance(X, Y, tx, ty);
            float range = o.Range > 0f ? o.Range : (Tuning.ShotRange > 0f ? Tuning.ShotRange : AiGunAim.Range(m.Speed, m.Duration, m.Range) * Look.ShotSpeed * Look.ShotReach);
            // Same rule as the server: a bullet that does not travel is a marker left on the path (the Worker Bee's trail, the
            // Ghost Train's track).
            bool marker = AiGunAim.IsMarker(m.Mode, m.Arc, m.Speed);
            if (!marker && (!always || tracer) && dist > range) continue;

            if (hasTarget && lead > 0f && m.Speed * Look.ShotSpeed > 0.5f)
            {
                float t = dist / (m.Speed * Look.ShotSpeed) * lead;
                tx += world.PlayerVX * t;
                ty += world.PlayerVY * t;
            }
            bool fixedMouth = o.UseBuiltin && (o.Builtin == "fixed" || o.Builtin == "mine" || o.Builtin == "idle");
            // With no player to aim at, an always-firing gun aims along its own mount.
            float relative = hasTarget ? AiMath.AngleDifference(Rot, AiMath.Heading(X, Y, tx, ty)) : m.Angle;
            float rotation;
            if (fixedMouth || marker) rotation = m.Angle;
            else if (!AiGunAim.TryAim(m.Mode, m.Angle, m.Arc, burst, gun.Ammo, ref gun.Turn, ref gun.Reverse, Tuning.FreeAim, relative, now,
                    out rotation, AiGunAim.IsAnyDirection(m.Mode, m.Arc, m.Name), m.Pattern, m.Multi))
            {
                // The player is outside the gun's arc: an always-firing gun shoots out of its mouth anyway.
                if (!always || tracer) continue;
                rotation = m.Angle;
            }

            Shoot(m, rotation, tracer);
            ShotsFired++;
            gun.Ammo--;

            float fireRate = (m.FireRate > 0.05f ? m.FireRate : 2f) * rateMult;
            double between = 1.0 / Math.Max(0.05f, fireRate);
            gun.NextShot = now + between;
            double reload = Math.Max(0f, m.Reload) / Math.Max(0.05f, rateMult);
            gun.ReloadUntil = now + Math.Max(reload, between);
            if (!oneAtATime) continue;
            turns.Hold(at);
            if (turns.Fired(burst, gun.Ammo, fireRate, o.TurnSeconds, gun.NextShot)) gun.Ammo = 0;
            return;
        }
    }
}
