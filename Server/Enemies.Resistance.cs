using SteambirdsShared;

// The crowd resistance of a unit (Shared\Units\UnitResistance.cs; docs\enemies.md "Crowd resistance"): the more pilots are near a unit, the
// smaller the share of each hit it takes. Where the ladder comes from, in this order, one at a time (never stacked):
//   1. the host's setting for the unit in Settings > Units ("none", "original" or a formula of x, the pilots near it);
//   2. the ladder of the unit's own AI file (AiBrainFile.CrowdResistance, the 21 boss scripts of the original server), which the AI
//      runtime works out each tick from the pilots within its own radius (AiOutput.CrowdShare);
//   3. the default of the unit's role: the original ladder for bosses, minibosses and boss parts, none for the rest (UnitRoles).
// Asked in TakeDamage, after what the AI state lets through. Only real enemies have one: not allies, walls, chests or props.
public static partial class Enemies
{
    private sealed partial class Enemy
    {
        // Where the ladder comes from (0 none, 1 the host's setting, 2 the AI file, 3 the role), worked out again when the settings change
        // or the AI appears, and every few seconds anyway (an AI that swaps its brain).
        public int ResistGeneration = -1;
        public double ResistSourceAt = double.MinValue;
        public bool ResistHadAi;
        public byte ResistSource;
        public UnitResistance.Setting? ResistOwn;
        // The share for the pilots near it, counted at most once a second (sources 1 and 3).
        public double ResistAt = double.MinValue;
        public float ResistShare = 1f;
    }

    private const double ResistSourceSeconds = 10.0;

    private static byte ResistanceSourceOf(Enemy enemy, out UnitResistance.Setting? own)
    {
        own = UnitResistance.OwnOf(enemy.Model.Name);
        if (own != null) return 1;
        if (enemy.Ai != null && enemy.Ai.Brain.CrowdPlayers.Length > 0) return 2;
        GameUnit unit = enemy.Model;
        UnitRole role = UnitRoles.Of(unit.Name, unit.Wall, unit.Player, unit.Boss, unit.Armed, UnitRoles.IsInvisibleArt(unit.Art));
        return UnitRoles.UsesLadder(role) ? (byte)3 : (byte)0;
    }

    // The pilots alive within radius of a point; a radius of 0 counts every pilot of the room.
    private static int PilotsForResistance(Instance inst, float x, float y, float radius)
    {
        if (radius > 0f) return PilotsNear(inst, x, y, radius);
        int count = 0;
        foreach (PlayerTrack track in inst.Tracks.Values)
        {
            if (track.Has && track.Alive) count++;
        }
        return count;
    }

    // The share of a hit that gets through (1 = all of it).
    private static float ResistanceShare(Instance inst, Enemy enemy, double now)
    {
        if (!DifficultyApplies(enemy)) return 1f;
        int generation = UnitResistance.Generation;
        if (enemy.ResistGeneration != generation || enemy.ResistHadAi != (enemy.Ai != null) || now - enemy.ResistSourceAt >= ResistSourceSeconds)
        {
            enemy.ResistGeneration = generation;
            enemy.ResistHadAi = enemy.Ai != null;
            enemy.ResistSourceAt = now;
            enemy.ResistSource = ResistanceSourceOf(enemy, out enemy.ResistOwn);
            enemy.ResistAt = double.MinValue;
        }

        switch (enemy.ResistSource)
        {
            case 0:
                return 1f;
            case 2:
                return enemy.Ai?.Out.CrowdShare ?? 1f;
        }

        if (now - enemy.ResistAt >= 1.0)
        {
            enemy.ResistAt = now;
            UnitResistance.Setting? own = enemy.ResistOwn;
            float radius = own?.RadiusOr(UnitResistance.RadiusDefault) ?? UnitResistance.RadiusDefault;
            int pilots = PilotsForResistance(inst, enemy.X, enemy.Y, radius);
            enemy.ResistShare = own != null ? own.Share(pilots) : UnitResistance.OriginalShareOf(pilots);
        }
        return enemy.ResistShare;
    }
}
