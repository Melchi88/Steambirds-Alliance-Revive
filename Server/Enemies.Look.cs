using Lidgren.Network;
using SteambirdsAi;

// The look of the enemies on the wire: the FieldUpdate fields SCALE (32768), ALPHA (256), COLOR (512), NAME (1024), AIM (64), GUNRANGE
// (131072) and BULLETSPEED (262144) that the game's protocol has and the original server never sent for enemies. An AI state asks for them
// (AiStateFile.Look, AiFire.ShotSpeed and ShotReach; docs\enemy-ai.md, "Look of a state"); AiLookState eases the look toward the state's.
//
// What the stock client does with each (checked in the decompiled client, docs\enemy-ai.md): GUNRANGE and BULLETSPEED are read into the unit's
// gun modifiers and change the bullets it fires (GunWielder.localFireBulletSingle: flight time x range, speed x speed), so the server uses the
// same numbers for the shots it follows itself. ALPHA, COLOR and SCALE are read and dropped (Entity.SyncAlpha, SyncColor and SyncScale do
// nothing for a unit), NAME is the unit's radar label, and AIM turns the turret art of a unit that has one. The Steambirds Quieter plugin
// (1.44.0, QuieterPlugin\EntityLook.cs) paints the first three; without it the game shows no change.
//
// The fields are read in the order of FieldUpdateSerializer.Read: pos, vel, rot, AIM, state, health, energy, ammo, SCALE, ALPHA, COLOR, NAME,
// flags, guns, effect 1, effect 2, decoration, GUNRANGE, BULLETSPEED, variant. WriteFields calls the three writers below at those places.
public static partial class Enemies
{
    private const uint LookAim = 64u, LookAlpha = 256u, LookColor = 512u, LookName = 1024u, LookScale = 32768u;
    private const uint LookGunRange = 131072u, LookBulletSpeed = 262144u;
    // Written right after the rotation, after the energy and ammo (never written), and after the second effect.
    private const uint LookEarly = LookAim;
    private const uint LookMiddle = LookScale | LookAlpha | LookColor | LookName;
    private const uint LookLate = LookGunRange | LookBulletSpeed;
    // An aim that moved less than this is not told again.
    private const float LookAimTolerance = 1.5f;
    // The wire holds opacity and colour in 64ths, and the size in 32nds (FieldUpdate.COLOR_SCALE, SCALE_SCALE).
    private const float OpacityStep = 64f, ScaleStep = 32f;

    // The multipliers an enemy flies its bullets with (1 = the gun's own): the server follows some of its own shots, aims ahead of a moving
    // player and decides whether the player is in reach with them.
    private static float ShotSpeedOf(Enemy enemy) => enemy.Look?.ShotSpeed ?? 1f;
    private static float ShotReachOf(Enemy enemy) => enemy.Look?.ShotReach ?? 1f;

    // Every tick, after the AIs ran: each unit eases toward the look of its state. A unit whose AI never asks for one costs three comparisons.
    private static void SyncLook(Instance inst, double now)
    {
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            AiOutput? o = enemy.Ai?.Out;
            AiLookState? look = enemy.Look;
            if (look == null)
            {
                if (o == null || (o.Look == null && o.ShotSpeed == 1f && o.ShotReach == 1f)) continue;
                look = enemy.Look = new AiLookState();
            }
            look.Update(o?.Look, o?.ShotSpeed ?? 1f, o?.ShotReach ?? 1f, now);
        }
    }

    private static int Steps(float value, float scale) => (int)Math.Floor((double)value * scale);

    // The look fields to write for this unit now. full: for a spawn, everything that is not the plain unit; else what changed since the
    // clients were told (as the wire holds it: a step too small to change a whole number is not sent).
    private static uint LookDue(Instance inst, Enemy enemy, bool full)
    {
        AiLookState? look = enemy.Look;
        if (look == null) return 0;
        uint mask = 0;
        int scale = Steps(look.Scale, ScaleStep);
        if (full ? scale != (int)ScaleStep : scale != Steps(look.SentScale, ScaleStep)) mask |= LookScale;

        // Opacity alone is ALPHA; any tint, or the tint going back to none, is the whole COLOR (the client's FieldUpdate.ApplyColor).
        int alpha = Steps(look.Alpha, OpacityStep);
        bool tinted = IsTinted(look.Red, look.Green, look.Blue);
        if (full)
        {
            if (tinted) mask |= LookColor;
            else if (alpha != (int)OpacityStep) mask |= LookAlpha;
        }
        else
        {
            bool alphaMoved = alpha != Steps(look.SentAlpha, OpacityStep);
            bool tintMoved = tinted != look.SentTinted || (tinted && (Steps(look.Red, OpacityStep) != Steps(look.SentRed, OpacityStep) ||
                Steps(look.Green, OpacityStep) != Steps(look.SentGreen, OpacityStep) || Steps(look.Blue, OpacityStep) != Steps(look.SentBlue, OpacityStep)));
            if (tinted || look.SentTinted) { if (alphaMoved || tintMoved) mask |= LookColor; }
            else if (alphaMoved) mask |= LookAlpha;
        }

        if (full ? look.Name.Length > 0 : look.Name != look.SentName) mask |= LookName;
        if (look.AimMode != AiCompiledLook.AimNone)
        {
            look.AimNow = LookAimNow(inst, enemy, look);
            if (full || !look.SentAimValid || Math.Abs(AngleDifference(look.SentAim, look.AimNow)) >= LookAimTolerance) mask |= LookAim;
        }
        if (full ? look.ShotReach != 1f : look.ShotReach != look.SentShotReach) mask |= LookGunRange;
        if (full ? look.ShotSpeed != 1f : look.ShotSpeed != look.SentShotSpeed) mask |= LookBulletSpeed;
        return mask;
    }

    private static bool IsTinted(float red, float green, float blue) =>
        Steps(red, OpacityStep) != (int)OpacityStep || Steps(green, OpacityStep) != (int)OpacityStep || Steps(blue, OpacityStep) != (int)OpacityStep;

    // The world direction the turret art looks: at the player the unit fights (its nose when there is none), or along the unit, turned by the offset.
    private static float LookAimNow(Instance inst, Enemy enemy, AiLookState look)
    {
        float aim = enemy.Rot;
        if (look.AimMode == AiCompiledLook.AimTarget && inst.HasPlayer && inst.PlayerAlive)
            aim = Heading(enemy.X, enemy.Y, inst.PlayerX, inst.PlayerY);
        return NormalizeAngle(aim + look.AimOffset);
    }

    // The clients were told these fields of this unit: from now on only a change is news.
    private static void LookSent(Enemy enemy, uint mask)
    {
        AiLookState? look = enemy.Look;
        if (look == null || mask == 0) return;
        if ((mask & LookScale) != 0) look.SentScale = look.Scale;
        if ((mask & (LookAlpha | LookColor)) != 0)
        {
            look.SentAlpha = look.Alpha;
            look.SentRed = look.Red;
            look.SentGreen = look.Green;
            look.SentBlue = look.Blue;
            look.SentTinted = IsTinted(look.Red, look.Green, look.Blue);
        }
        if ((mask & LookName) != 0) look.SentName = look.Name;
        if ((mask & LookAim) != 0)
        {
            look.SentAim = look.AimNow;
            look.SentAimValid = true;
        }
        if ((mask & LookGunRange) != 0) look.SentShotReach = look.ShotReach;
        if ((mask & LookBulletSpeed) != 0) look.SentShotSpeed = look.ShotSpeed;
    }

    // FieldUpdateSerializer: AIM (the angle, x32) comes right after the rotation.
    private static void WriteLookEarly(NetBuffer m, Enemy enemy, uint mask)
    {
        if ((mask & LookAim) != 0) WriteScaled(m, NormalizeAngle(enemy.Look!.AimNow), 32f);
    }

    // SCALE (x32), then ALPHA (the alpha, x64) or COLOR (red, green, blue, alpha, each x64), then NAME (a string).
    private static void WriteLookMiddle(NetBuffer m, Enemy enemy, uint mask)
    {
        AiLookState look = enemy.Look!;
        if ((mask & LookScale) != 0) WriteScaled(m, look.Scale, ScaleStep);
        if ((mask & LookAlpha) != 0) WriteScaled(m, look.Alpha, OpacityStep);
        if ((mask & LookColor) != 0)
        {
            WriteScaled(m, look.Red, OpacityStep);
            WriteScaled(m, look.Green, OpacityStep);
            WriteScaled(m, look.Blue, OpacityStep);
            WriteScaled(m, look.Alpha, OpacityStep);
        }
        if ((mask & LookName) != 0) m.Write(look.Name);
    }

    // GUNRANGE then BULLETSPEED: plain floats, the multipliers of the unit's bullets (the client's UnitScript.gunRangeMod and gunBulletSpeedMod).
    private static void WriteLookLate(NetBuffer m, Enemy enemy, uint mask)
    {
        AiLookState look = enemy.Look!;
        if ((mask & LookGunRange) != 0) m.Write(look.ShotReach);
        if ((mask & LookBulletSpeed) != 0) m.Write(look.ShotSpeed);
    }
}
