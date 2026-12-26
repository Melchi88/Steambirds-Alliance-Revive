namespace SteambirdsAi;

public sealed class AiGunStats
{
    public int Index;
    public string Name = "";
    public int Mode;
    public float Angle;
    public float Arc;
    public float FireRate;
    public int Burst = 1;
    public float Reload;
    public float Damage;
    public float Speed;
    public float Duration;
    public float Range;
    public int Multi = 1;
    // Spread of the bullets and sprinkler turning from the game's gun mount config. Null = data exported by an older plugin.
    public GunPattern? Pattern;

    // Where the mount sits on the unit (x to its right, y ahead): the simulator's bullets leave from there. The rest is extra
    // data for the launcher that the simulation does not use: turn speed of the mount, the gun group of the client, the
    // bullet's own turn rate and the name of the gun type (shot type) of the game.
    public float SlewRate;
    public float OffsetX;
    public float OffsetY;
    public int Group;
    public float BulletTurn;
    public string GunType = "";
    // How the client draws its bullets (not used by the simulation). Null = data exported by a plugin older than 1.36.0.
    public AiBulletLook? Look;
}

// The bullets of a gun as the client draws them: the columns Shared\Bullets\BulletArt.cs adds to units_config.txt.
public sealed class AiBulletLook
{
    // The bullet config of the client, and the palette and hue of its gradient shader.
    public string Config = "";
    public string Palette = "";
    public string Hue = "";
    public float Size = 1f;
    // "fire", "ice", "lightning", "water", "poison" or "": the particles the bullets carry and throw where they hit.
    public string Element = "";
    // The mount flashes when it shoots.
    public bool Flash = true;
}

// What the simulator needs to know about a game unit (the launcher reads it from units_config.txt).
public sealed class AiUnitStats
{
    public string Name = "";
    public string Art = "";
    public float MaxHealth = 100f;
    public float VelMin = 4f;
    public float VelMax = 9f;
    public float Turn = 120f;
    public float Radius = 1f;
    // From the game's own unit data (UnitGameData): points regenerated per second at this health, and the seconds of spawn protection.
    public float RegenPerSecond;
    public float SpawnProtectSeconds;
    // The seconds its launch pod takes to land (the game's useSpawnDuration, spawnDuration): asleep and untouchable until then. 0 = no pod.
    public float PodSeconds;
    // The game's maxHomeDistance of the unit (units): the leash. 0 = none.
    public float MaxHomeDistance;
    public List<AiGunStats> Guns = new List<AiGunStats>();
}

// Settings of the unit type that matter to the AI (what enemies.json / the map "types" say).
public sealed class AiSimTuning
{
    public float SpeedMult = 1f;
    public float TurnMult = 1f;
    public float FireRateMult = 1f;
    public float HealthMult = 1f;
    public float AimLead;
    public float ShotRange;
    // "damageMultiple" of the unit type: the client draws that many sprites side by side for each bullet.
    public int DamageMultiple = 1;
    public float FirstShotDelay = 1.5f;
    public bool FreeAim;
    // The gun mounts follow each other as the game's config says (see MountSyncPlan); false = each one fires on its own clock.
    public bool SyncMounts = true;
    // The "behavior" of the unit type (what a builtin move with no name runs on the server).
    public string Builtin = "chase";
}

public enum AiPlayerMode
{
    // Flies to the point the user clicked and stays there.
    Goal,
    // Flies in a circle around a point.
    Circle,
    // Does not move.
    Still
}

public sealed class AiSimBullet
{
    public float X, Y, VX, VY;
    public float Life;
    public bool FromPlayer;

    // Index of the gun that fired it (AiGunStats.Index), so the launcher can color the shots by gun.
    public int Gun;

    // A tracer (AiFire.TracerGuns): it ends at the player without hurting. One with a speed homes in on them (AiTracers).
    public bool Harmless;
    public float StartX, StartY, DirX, DirY, Speed;

    // What the launcher draws it with: the gun that fired it, the way it was fired (degrees, 0 = up, clockwise; a bullet that
    // stays put keeps it too), how long ago, and how many sprites the client puts side by side.
    public AiGunStats? Source;
    public float Heading;
    public float Age;
    public int Multiple = 1;
    // A piercing bullet (GunBulletRules.Piercing) goes on after it hits the player; it hurts once.
    public bool Struck;
}

// Something that happens to a bullet and is only seen: the flash of the gun, the hit, the end of its life.
public enum AiSimFxKind
{
    Muzzle,
    Hit,
    Expired
}

public sealed class AiSimFx
{
    public AiSimFxKind Kind;
    public float X, Y;
    public double Born;
    public AiSimBullet Bullet = null!;
}
