using System.Globalization;
using System.Text;

// /guntest: shows one gun mount of a unit on its own, so an attack seen in the game can be tied to the mount name the game data gives it
// (the names an AI file's "fire.guns" picks by index). The unit stands still in front of the player, faces them, cannot be hurt, and fires
// only that mount, starting it again a few seconds after each burst even when the game's cooldown is far longer (many boss mounts have
// a cooldown of 100000: the original AI restarted them). Mounts that deal no damage (warnings, markers, charge-up rings) fire too, and
// the mounts do not wait for the mount they follow (syncTo). A new /guntest replaces the previous test unit; /clear removes it as well.
public static partial class Enemies
{
    private const float GunTestDistance = 14f;
    private const float GunTestDefaultLoop = 3f;

    private static void GunTestCommand(Instance inst, List<string> pieces, double now, Action<string, string> log)
    {
        if (pieces.Count < 2 || string.IsNullOrWhiteSpace(pieces[1]))
        {
            Reply(inst, "Use /guntest UNIT to list its gun mounts, /guntest UNIT MOUNT [seconds] to fire one (MOUNT: index or name; " +
                "seconds: pause after each burst, default " + Num(GunTestDefaultLoop) + "), /guntest off to remove the test unit.");
            return;
        }

        string unit = pieces[1].Trim();
        if (unit.Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            int removed = RemoveGunTests(inst, now);
            Reply(inst, removed > 0 ? "Gun test unit removed." : "No gun test unit here.");
            return;
        }

        var type = new EnemyType { Name = "guntest", Template = unit, Behavior = "turret", FreeAim = true, Invulnerable = true };
        GameUnit? model = Resolver(type, out string reason);
        if (model == null)
        {
            Reply(inst, "Unit '" + unit + "' not found: " + reason);
            return;
        }
        if (model.Guns.Count == 0)
        {
            Reply(inst, model.Name + " has no gun mounts.");
            return;
        }

        if (pieces.Count < 3)
        {
            Reply(inst, model.Name + ": " + model.Guns.Count + " gun mount(s). Fire one with /guntest " + model.Name + " INDEX.");
            foreach (GameGun gun in model.Guns.OrderBy(g => g.Index)) Reply(inst, GunTestLine(gun));
            return;
        }

        string wanted = pieces[2].Trim();
        GameGun? chosen = int.TryParse(wanted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
            ? model.Guns.FirstOrDefault(g => g.Index == index)
            : model.Guns.FirstOrDefault(g => string.Equals(g.Name, wanted, StringComparison.OrdinalIgnoreCase));
        if (chosen == null)
        {
            Reply(inst, model.Name + " has no mount '" + wanted + "'. Mounts: " +
                string.Join(", ", model.Guns.OrderBy(g => g.Index).Select(g => g.Index.ToString(CultureInfo.InvariantCulture) + " " + g.Name)));
            return;
        }

        float loop = GunTestDefaultLoop;
        if (pieces.Count > 3) float.TryParse(pieces[3], NumberStyles.Float, CultureInfo.InvariantCulture, out loop);
        loop = Math.Clamp(loop <= 0f ? GunTestDefaultLoop : loop, 0.5f, 60f);

        RemoveGunTests(inst, now);
        float facing = MathF.Abs(inst.PlayerVX) + MathF.Abs(inst.PlayerVY) > 0.01f
            ? Heading(0f, 0f, inst.PlayerVX, inst.PlayerVY) : 0f;
        PositionNearPlayer(inst, facing, GunTestDistance, out float x, out float y);
        Enemy? enemy = CreateEnemy(inst, "guntest:" + model.Name, type, x, y, false, now, log);
        if (enemy == null)
        {
            Reply(inst, "Could not create " + model.Name + " (enemy limit of this server?).");
            return;
        }

        // No AI: the test fires the one mount, nothing else decides.
        enemy.Ai = null;
        enemy.Behavior = "turret";
        enemy.Invulnerable = true;
        enemy.FreeRoam |= InOpenWorld(inst);
        enemy.Aggro = true;
        enemy.Vel = 0f;
        enemy.GunTestLoop = loop;
        enemy.ActiveGuns = new List<int> { chosen.Index };
        foreach (GunState gun in enemy.Guns)
        {
            gun.Ammo = Math.Max(1, gun.Model.Burst);
            gun.NextShot = now;
            gun.ReloadUntil = now;
        }
        SendSpawns(inst, new List<Enemy> { enemy }, now);
        Reply(inst, "Gun test: " + model.Name + " fires only " + GunTestLine(chosen) + ", again " + Num(loop) +
            "s after each burst. /guntest off removes it.");
    }

    // A test unit does not move; it keeps its front on the player, like a turret that turns at once.
    private static void GunTestThink(Instance inst, Enemy enemy)
    {
        enemy.Vel = 0f;
        enemy.Aggro = true;
        if (inst.HasPlayer && inst.PlayerAlive) enemy.Rot = Heading(enemy.X, enemy.Y, inst.PlayerX, inst.PlayerY);
    }

    private static int RemoveGunTests(Instance inst, double now)
    {
        List<Enemy> tests = inst.Enemies.Values.Where(e => e.GunTestLoop > 0f).ToList();
        if (tests.Count > 0) Remove(inst, tests, ReasonVanished, ResultNone, now);
        return tests.Count;
    }

    // "2 kaijuricochetblast: JustShootDammit, 12 bullet(s) per shot, burst 1 at 1/s, cooldown 100000s, speed 3, lifetime 6s, damage 0.1"
    private static string GunTestLine(GameGun gun)
    {
        var sb = new StringBuilder();
        sb.Append(gun.Index.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(gun.Name).Append(": ").Append(FireModeName(gun.Mode));
        if (gun.Multi > 1) sb.Append(", ").Append(gun.Multi.ToString(CultureInfo.InvariantCulture)).Append(" bullets per shot");
        sb.Append(", burst ").Append(gun.Burst >= 100000 ? "endless" : gun.Burst.ToString(CultureInfo.InvariantCulture))
            .Append(" at ").Append(Num(gun.FireRate)).Append("/s");
        sb.Append(", cooldown ").Append(Num(gun.Reload)).Append('s');
        sb.Append(", speed ").Append(Num(gun.Speed)).Append(", lifetime ").Append(Num(gun.Duration)).Append('s');
        sb.Append(gun.Damage > 0f ? ", damage " + Num(gun.Damage) : ", no damage (a warning or marker)");
        return sb.ToString();
    }

    private static string FireModeName(int mode)
    {
        return mode switch
        {
            0 => "Aimed",
            1 => "ArcRight",
            2 => "ArcLeft",
            3 => "Hose",
            5 => "Sprinkler",
            6 => "SprinklerTurnback",
            7 => "JustShootDammit",
            _ => "mode " + mode.ToString(CultureInfo.InvariantCulture)
        };
    }
}
