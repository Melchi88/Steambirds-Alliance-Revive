using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;
using SteambirdsAi;

// Enemy AI: the guns of a unit (drawing, firing, mount clocks, aim).
public static partial class Enemies
{
    // The guns with no damage of a type with "drawsHarmlessGuns", each at its own fire rate, straight out of its mount. Not
    // an attack: no target, no range and no AI state is needed (Fire leaves those guns alone).
    private static void DrawHarmlessGuns(Instance inst, Enemy enemy, double now)
    {
        if (enemy.Asleep || enemy.Arriving) return;
        foreach (GunState gun in enemy.Guns)
        {
            GameGun m = gun.Model;
            if (m.Damage > 0f || now < gun.NextShot) continue;
            SendShot(inst, enemy, m, m.Angle, now);
            gun.NextShot = now + 1.0 / Math.Max(0.5f, m.FireRate);
        }
    }

    // Guns: a charge (burst) fired at the fire rate (rof); after the charge, it waits for the reload (cooldown).
    // Same logic as the client's GunMountInfo.FireBullet/MaybeReload.
    // The guns of a unit that deal damage and that its state lets shoot. (Not a lambda inside Fire: a lambda that captures a parameter
    // makes the compiler allocate its closure on every call of the method, one per unit per tick.)
    private static int CountGunsThatShoot(Enemy enemy)
    {
        int count = 0;
        foreach (GunState g in enemy.Guns)
        {
            if (g.Model.Damage > 0f && GunAllowed(enemy, g.Model.Index)) count++;
        }
        return count;
    }

    private static void Fire(Instance inst, Enemy enemy, double now, Action<string, string>? log = null)
    {
        // Allies and idle objects do not shoot the pilots. A repair drone does shoot the unit it was sent to heal.
        if (enemy.Departing || enemy.Behavior == "idle") return;
        if (enemy.Team != EnemyTeam && enemy.ShotHealPerSecond <= 0f) return;
        if (now < enemy.ActiveAt + FirstShotDelay(enemy)) return;
        // Confuse: a unit that is confused does not shoot (Enemies.Status.cs).
        if (enemy.Status != null && StatusCannotShoot(enemy, now)) return;
        // An AI file decides, state by state, whether the unit shoots, with which guns, how fast, how far and how it aims.
        AiOutput? brain = enemy.Ai?.Out;
        // Guns that take turns (fire.oneAtATime, AiGunTurns). It takes two guns to take turns.
        bool oneAtATime = brain != null && brain.OneAtATime && CountGunsThatShoot(enemy) > 1;
        // The mounts' own clocks run whether or not the unit shoots now (the client ticks every mount every frame). Guns that take
        // turns follow no clock but their own.
        if (!oneAtATime) TickMounts(enemy, now);
        // Blind: it does not see a pilot to aim at. Weaken: a slower rate of fire (Enemies.Status.cs).
        bool canAim = enemy.Aggro && inst.HasPlayer && inst.PlayerAlive && (enemy.Status == null || !StatusBlind(enemy, now));
        float fireRateMult = Positive(enemy.Type.FireRateMultiplier);
        if (enemy.Status != null) fireRateMult *= Math.Max(0.05f, StatusFireRate(enemy, now));
        // Difficulty scaling (Enemies.Difficulty.cs): more pilots near it, a faster rate of fire. 1 when it is off.
        fireRateMult *= DifficultyFireRate(inst, enemy, now);

        float aimLead = enemy.Type.AimLead;
        float rangeOverride = 0f;
        // fire.always: shoots with or without a player and ignores the range. A unit that is asleep (waiting for the script or
        // for a player to come near) still does not shoot.
        bool always = false;
        if (brain != null)
        {
            if (!brain.FireEnabled) return;
            fireRateMult *= brain.RateMult;
            rangeOverride = brain.Range;
            if (brain.AimLead >= 0f) aimLead = brain.AimLead;
            always = brain.AlwaysFire && !enemy.Asleep;
        }
        fireRateMult *= DungeonFireScale(inst, enemy, fireRateMult, oneAtATime);
        // A /guntest unit fires whether or not the player is in range, also the mounts that deal no damage (warnings, markers,
        // charge-up rings), and restarts its mount soon after each burst (Enemies.GunTest.cs).
        bool gunTest = enemy.GunTestLoop > 0f;
        if (gunTest) always = true;

        if (oneAtATime && !enemy.GunTurns.Ready(now)) return;
        for (int step = 0; step < enemy.Guns.Count; step++)
        {
            // Every gun in order, or (one at a time) from the gun that holds the turn until one takes it.
            int at = oneAtATime ? enemy.GunTurns.Gun(step, enemy.Guns.Count) : step;
            GunState gun = enemy.Guns[at];
            GameGun m = gun.Model;
            // A harmless mount the state shoots as a tracer (fire.tracerGuns): only at a player in its range and arc.
            bool tracer = m.Damage <= 0f && !gunTest && brain != null && brain.IsTracer(m.Index);
            // A harmless mount the state fires as an ordinary shot (fire.harmlessGuns): a warning or a marker the game draws.
            bool plain = m.Damage <= 0f && !gunTest && !tracer && brain != null && brain.IsHarmless(m.Index);
            if (!tracer && !plain && !GunAllowed(enemy, m.Index)) continue;
            // Any other shot with no damage is only a picture, unless this state named the mount and the shots heal (the repair drone).
            if (m.Damage <= 0f && !gunTest && !tracer && !plain && !ListedHealGun(enemy, m.Index)) continue;
            if (tracer && !canAim) continue;
            // fire.sweep: this mount's start offset, counted from the beginning of the state.
            if (brain != null && brain.Sweep && m.Pattern != null && enemy.Ai!.StateTime(now) < m.Pattern.SyncOffset) continue;

            int burst = brain?.BurstOf(m.Index, m.Burst) ?? Math.Max(1, m.Burst);
            if (gun.Ammo <= 0 && now >= gun.ReloadUntil) gun.Ammo = burst;
            // Loaded with the gun's own burst (at birth, by a mount it follows, in another state): the state's number is the limit.
            else if (gun.Ammo > burst) gun.Ammo = burst;
            if (gun.Ammo <= 0) continue;    // cooling down (with turns: the next gun may have it)
            // Between two shots of its burst, or nobody to shoot at: with turns, the others wait for it.
            if ((!canAim && !always) || now < gun.NextShot)
            {
                if (!oneAtATime) continue;
                enemy.GunTurns.Hold(at);
                return;
            }
            // Jam: this attempt fails and the gun tries again next tick (the client rolls it every frame the trigger is held).
            if (enemy.Status != null && StatusJams(enemy, now)) continue;

            float tx = inst.PlayerX;
            float ty = inst.PlayerY;
            float dist = Distance(enemy.X, enemy.Y, tx, ty);
            float range = rangeOverride > 0f ? rangeOverride : enemy.Type.ShotRange > 0f ? enemy.Type.ShotRange : GunRange(m) * ShotSpeedOf(enemy) * ShotReachOf(enemy);
            // A bullet that does not travel is laid along the steps whether or not the player is in range (AiGunAim.IsMarker).
            bool marker = SteambirdsAi.AiGunAim.IsMarker(m.Mode, m.Arc, m.Speed);
            if (!marker && (!always || tracer) && dist > range) continue;

            float gunRotation;
            if (IsFixedGun(enemy) || marker)
            {
                // Fixed cannon, or a stationary marker: the burst goes straight out of the gun's mouth.
                gunRotation = m.Angle;
            }
            else
            {
                if (canAim && aimLead > 0f && m.Speed * ShotSpeedOf(enemy) > 0.5f)
                {
                    float t = dist / (m.Speed * ShotSpeedOf(enemy)) * aimLead;
                    tx += inst.PlayerVX * t;
                    ty += inst.PlayerVY * t;
                }

                // Always fire with no player to aim at: the gun aims along its own mount. A player outside the gun's arc:
                // the shot leaves out of its mouth anyway.
                float relative = canAim ? AngleDifference(enemy.Rot, Heading(enemy.X, enemy.Y, tx, ty)) : m.Angle;
                if (!AimGun(gun, enemy.Type.FreeAim, relative, now, out gunRotation, burst))
                {
                    if (!always || tracer) continue;
                    gunRotation = m.Angle;
                }
            }

            bool follows = tracer && TrackTracer(inst, enemy, m, gunRotation, now);
            SendShot(inst, enemy, m, gunRotation, now, follows);
            if (!tracer && !plain && enemy.AttackTarget is Enemy victim && inst.Enemies.ContainsKey(victim.ShortId)) HurtTarget(inst, enemy, victim, now, log ?? ((_, _) => { }));
            float shotRate = (m.FireRate > 0.05f ? m.FireRate : 2f) * fireRateMult;
            if (!tracer && !plain && ListedHealGun(enemy, m.Index) && enemy.AttackTarget is Enemy healed && inst.Enemies.ContainsKey(healed.ShortId) &&
                HealByShot(inst, enemy, healed, shotRate, now, log)) return;
            gun.Aim = gunRotation;
            gun.AimAt = now;
            gun.Ammo--;

            float fireRate = (m.FireRate > 0.05f ? m.FireRate : 2f) * fireRateMult;
            double betweenShots = 1.0 / Math.Max(0.05f, fireRate);
            gun.NextShot = now + betweenShots;
            double reload = Math.Max(0f, m.Reload) / Math.Max(0.05f, fireRateMult);
            gun.ReloadUntil = now + Math.Max(reload, betweenShots);
            if (gunTest) gun.ReloadUntil = Math.Min(gun.ReloadUntil, now + Math.Max(enemy.GunTestLoop, betweenShots));
            if (!oneAtATime) continue;
            enemy.GunTurns.Hold(at);
            if (enemy.GunTurns.Fired(burst, gun.Ammo, fireRate, brain!.TurnSeconds, gun.NextShot)) gun.Ammo = 0;
            return;
        }
    }

    // Which mount follows which for this unit (null = none does, or "mountSync" is off in enemies.json). See SteambirdsAi.MountSyncPlan.
    private static SteambirdsAi.MountSyncPlan? SyncPlanOf(Enemy enemy)
    {
        if (!config.MountSync) return null;
        GameUnit model = enemy.Model;
        if (!model.SyncPlanBuilt)
        {
            model.SyncPlanBuilt = true;
            SteambirdsAi.MountSyncPlan plan = SteambirdsAi.MountSyncPlan.Build(
                model.Guns.Select(g => g.Name).ToList(), model.Guns.Select(g => g.Pattern).ToList());
            model.SyncPlan = plan.Any ? plan : null;
        }
        return model.SyncPlan;
    }

    // The mount clocks of the game (GunMountInfo.Sync / MaybeReload), for a unit whose mounts follow each other: when the unit wakes,
    // every mount starts empty and reloads its syncOffset later; whenever a mount reloads, the mounts that follow it are emptied and reload
    // their syncOffset later, so their bursts start in step with it. Units whose mounts follow nobody fire as before.
    private static void TickMounts(Enemy enemy, double now)
    {
        if (enemy.Asleep) return;
        // A /guntest mount fires on its own clock, without waiting for the mount it follows.
        if (enemy.GunTestLoop > 0f) return;
        SteambirdsAi.MountSyncPlan? plan = SyncPlanOf(enemy);
        if (plan == null || plan.Parent.Length != enemy.Guns.Count) return;

        if (!enemy.MountsSynced)
        {
            enemy.MountsSynced = true;
            for (int i = 0; i < enemy.Guns.Count; i++)
            {
                GunState g = enemy.Guns[i];
                g.Ammo = 0;
                g.NextShot = now;
                g.ReloadUntil = now + plan.Offset[i];
            }
        }
        for (int i = 0; i < enemy.Guns.Count; i++)
        {
            GunState g = enemy.Guns[i];
            if (g.Ammo > 0 || now < g.ReloadUntil) continue;
            g.Ammo = Math.Max(1, g.Model.Burst);
            foreach (int child in plan.Children[i])
            {
                GunState c = enemy.Guns[child];
                c.Ammo = 0;
                c.NextShot = now;
                c.ReloadUntil = now + plan.Offset[child];
            }
        }
    }

    // Dungeons only: the original units picked ONE gun pattern at a time with a state machine that is not in any client
    // build, while this server fires every gun of the template together (the Slicer has four guns and put out ~70 bullets
    // per second). Host settings (dungeons.json): "fireRateScale" multiplies every fire rate and "maxBulletsPerSecond" limits
    // what one unit puts out (the fire rate of all its active guns goes down together until it fits; 0 = no limit). A map may
    // set its own limit ("values.maxBulletsPerSecond"), and a type or one placed unit its own too ("maxBulletsPerSecond",
    // -1 = none).
    private static float DungeonFireScale(Instance inst, Enemy enemy, float fireRateMult, bool oneAtATime = false)
    {
        if (!string.Equals(inst.Role.Trim('[', ']'), DungeonServer.Role, StringComparison.Ordinal)) return 1f;

        float scale = Positive(DungeonCatalog.FireRateScale);
        float cap = enemy.BulletLimit != 0f ? enemy.BulletLimit
            : enemy.Type.MaxBulletsPerSecond != 0f ? enemy.Type.MaxBulletsPerSecond
            : inst.BulletLimit ?? DungeonCatalog.MaxBulletsPerSecond;
        if (cap <= 0f) return scale;

        float perSecond = 0f;
        foreach (GunState gun in enemy.Guns)
        {
            GameGun m = gun.Model;
            if (m.Damage <= 0f && !ListedHealGun(enemy, m.Index)) continue;
            if (!GunAllowed(enemy, m.Index)) continue;
            float rate = (m.FireRate > 0.05f ? m.FireRate : 2f) * fireRateMult * scale;
            float bullets = rate * Math.Max(1, m.Multi);
            if (m.Burst > 1 && m.Burst < 1000 && m.Reload > 0f)
            {
                // A charge of "burst" shots and then the reload: the average over the whole cycle.
                float charge = m.Burst / Math.Max(0.05f, rate);
                float reload = m.Reload / Math.Max(0.05f, fireRateMult * scale);
                bullets *= charge / (charge + reload);
            }
            // Guns that take turns never put out more than one of them does.
            perSecond = oneAtATime ? Math.Max(perSecond, bullets) : perSecond + bullets;
        }
        return perSecond > cap ? scale * cap / perSecond : scale;
    }

    // Angle of the gun (relative to the unit's front) for this shot. False = the player is outside the arc.
    // The patterns live in Shared\EnemyAi\AiMath.cs (AiGunAim), shared with the launcher's simulator.
    private static bool AimGun(GunState gun, bool freeAim, float relative, double now, out float rotation, int burst = 0)
    {
        GameGun m = gun.Model;
        return AiGunAim.TryAim(m.Mode, m.Angle, m.Arc, burst > 0 ? burst : m.Burst, gun.Ammo, ref gun.Turn, ref gun.Reverse, freeAim, relative, now, out rotation,
            AiGunAim.IsAnyDirection(m.Mode, m.Arc, m.Name), m.Pattern, m.Multi);
    }

    private static float GunRange(GameGun m)
    {
        return AiGunAim.Range(m.Speed, m.Duration, m.Range);
    }
}
