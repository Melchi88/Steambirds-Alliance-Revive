using System.Globalization;

namespace SteambirdsAi;

// A node of the game's config tree (configBinary), whichever project reads it: the server and the launcher each wrap their own
// ConfigNode class in this interface, so the rules below are written once.
public interface IGameConfigNode
{
    // The value as text ("" when the key is missing).
    string Text(string key);
    // The value as a number (0 when the key is missing or is not a number).
    float Number(string key);
    // The value as true or false (false when the key is missing).
    bool Flag(string key);
    // A Vector2 of the config, written as a list [x, y] ((0, 0) when the key is missing).
    (float X, float Y) Vector(string key);
    // The node under the key (null when it is missing).
    IGameConfigNode? Child(string key);
    // The items of the list under the key (empty when it is missing).
    IReadOnlyList<IGameConfigNode> List(string key);
}

// What the game's own config says about every gun mount of every unit: how far apart the bullets of one shot are, how a sprinkler turns,
// which mount each one is synchronized to, where its bullets leave from and what each bullet is and does (GunBulletRules). The plugin's units_config.txt has the rest (reach, damage, burst...), and its mounts are in
// the same order as the "gunMounts" list of the unit's config (checked against all 2342 mounts of build 201219), so a mount is found by
// the unit and its index. Reading the config directly means the patterns are right without exporting the game files again.
//
// The rules are the client's (GunMountInfo): multiSpread is the mount's own multiSpreadOverride when it has one, else the one of its gun
// type; the gun type is the mount's inline gunTypeConfig, else the gun type of that name in the unit's own list, else in the game's gunlist.
public sealed class GunConfigCatalog
{
    private readonly Dictionary<string, GunPattern[]> units = new Dictionary<string, GunPattern[]>(StringComparer.OrdinalIgnoreCase);

    public int UnitCount => units.Count;

    // The mount with this index of this unit (null when the config does not know it).
    public GunPattern? Find(string unit, int mountIndex)
    {
        if (!units.TryGetValue(unit, out GunPattern[]? mounts) || mountIndex < 0 || mountIndex >= mounts.Length) return null;
        return mounts[mountIndex];
    }

    // unitFiles: the nodes of the unit config files ("Units/..."). globalGunList: the "gunlist" file, with the gun types every unit may use.
    // namedEffects: the "namedEffects" file, for a gun type that names its effect instead of giving the numbers (none does in build 201219).
    public static GunConfigCatalog Read(IEnumerable<IGameConfigNode> unitFiles, IGameConfigNode? globalGunList, IGameConfigNode? namedEffects = null)
    {
        var catalog = new GunConfigCatalog();
        var globalTypes = new Dictionary<string, IGameConfigNode>(StringComparer.Ordinal);
        if (globalGunList != null)
        {
            foreach (IGameConfigNode type in globalGunList.List("gunTypes"))
            {
                string name = type.Text("name");
                if (name.Length > 0) globalTypes[name] = type;
            }
        }

        foreach (IGameConfigNode file in unitFiles)
        {
            string unit = file.Text("templateName");
            if (unit.Length == 0) continue;
            IReadOnlyList<IGameConfigNode> mounts = file.List("gunMounts");
            if (mounts.Count == 0) continue;

            var localTypes = new Dictionary<string, IGameConfigNode>(StringComparer.Ordinal);
            foreach (IGameConfigNode type in file.List("gunTypes"))
            {
                string name = type.Text("name");
                if (name.Length > 0) localTypes[name] = type;
            }

            var patterns = new GunPattern[mounts.Count];
            for (int i = 0; i < mounts.Count; i++)
            {
                IGameConfigNode mount = mounts[i];
                IGameConfigNode? type = mount.Child("gunTypeConfig");
                if (type == null)
                {
                    string template = mount.Text("gunTemplateName");
                    if (template.Length > 0 && !localTypes.TryGetValue(template, out type)) globalTypes.TryGetValue(template, out type);
                }
                float spread = mount.Number("multiSpreadOverride");
                if (spread == 0f && type != null) spread = type.Number("multiSpread");
                (float X, float Y) side = mount.Vector("multiOffsetOverride");
                if (side.X == 0f && side.Y == 0f && type != null) side = type.Vector("multiOffset");
                patterns[i] = new GunPattern
                {
                    MultiSpread = spread,
                    SprinklerStart = mount.Number("sprinklerStartAngle"),
                    SprinklerIncrement = mount.Number("sprinklerIncrementAngle"),
                    SprinklerFlyback = mount.Flag("sprinklerFlyback"),
                    SprinklerTurnback = mount.Number("sprinklerTurnbackAngle"),
                    SyncTo = mount.Text("syncTo"),
                    SyncOffset = mount.Number("syncOffset"),
                    MultiOffsetX = side.X,
                    MultiOffsetY = side.Y,
                    FlashOffset = mount.Number("flashOffset"),
                    Bullet = GunBulletRules.Read(mount, type, namedEffects)
                };
            }
            // Two files with the same template name (a test copy): the last one read wins, like the client's own loading.
            catalog.units[unit] = patterns;
        }
        return catalog;
    }
}

// Which mount of a unit follows which. The client's rules (GunMountInfo, UnitScript.SetupGunSync):
//  - a mount names the mount it follows (syncTo) and a delay (syncOffset);
//  - when the unit wakes, every mount starts empty and reloads syncOffset seconds later (a mount that follows nobody has offset 0);
//  - whenever a mount reloads (its burst is full again), every mount that follows it is emptied and reloads syncOffset seconds later,
//    so the followers fire their bursts in step with it, after their delay;
//  - the mount a name stands for is the last one of the unit with that name (the client's dictionary is filled in order).
// The server and the launcher's simulator both run the plan with their own mount clocks.
public sealed class MountSyncPlan
{
    // Per mount (by index in the unit's list): who it follows (-1 = nobody), how long after that one reloads it starts, and who follows it.
    public readonly int[] Parent;
    public readonly float[] Offset;
    public readonly int[][] Children;

    private MountSyncPlan(int[] parent, float[] offset, int[][] children)
    {
        Parent = parent;
        Offset = offset;
        Children = children;
    }

    // True when at least one mount follows another one (a unit without it needs no clocks of this kind).
    public bool Any => Parent.Any(p => p >= 0);

    // names / patterns: one entry per mount of the unit, in order (the pattern may be null: that mount follows nobody).
    public static MountSyncPlan Build(IReadOnlyList<string> names, IReadOnlyList<GunPattern?> patterns)
    {
        int n = names.Count;
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < n; i++) index[names[i]] = i;

        var parent = new int[n];
        var offset = new float[n];
        var children = new List<int>[n];
        for (int i = 0; i < n; i++) children[i] = new List<int>();
        for (int i = 0; i < n; i++)
        {
            parent[i] = -1;
            GunPattern? pattern = i < patterns.Count ? patterns[i] : null;
            if (pattern == null) continue;
            offset[i] = Math.Max(0f, pattern.SyncOffset);
            if (pattern.SyncTo.Length == 0 || !index.TryGetValue(pattern.SyncTo, out int p) || p == i) continue;
            parent[i] = p;
            children[p].Add(i);
        }
        return new MountSyncPlan(parent, offset, children.Select(c => c.ToArray()).ToArray());
    }
}
