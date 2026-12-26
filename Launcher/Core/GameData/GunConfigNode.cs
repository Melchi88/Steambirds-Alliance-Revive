using SteambirdsAi;

namespace SteambirdsLauncher.Core.GameData;

// Lets the shared gun config reader (Shared\EnemyAi\AiGunConfig.cs) walk the launcher's ConfigNode tree.
internal sealed class GunConfigNode : IGameConfigNode
{
    private readonly ConfigNode node;

    public GunConfigNode(ConfigNode node)
    {
        this.node = node;
    }

    public string Text(string key) => node[key].AsString("");

    public float Number(string key) => node[key].AsFloat(0f);

    public bool Flag(string key) => node[key].AsBool(false);

    public (float X, float Y) Vector(string key) => (node[key][0].AsFloat(0f), node[key][1].AsFloat(0f));

    public IGameConfigNode? Child(string key)
    {
        ConfigNode child = node[key];
        return child.IsMissing ? null : new GunConfigNode(child);
    }

    public IReadOnlyList<IGameConfigNode> List(string key)
    {
        return node[key].Items.Select(item => (IGameConfigNode)new GunConfigNode(item)).ToList();
    }

    // What the game's config says about the gun mounts of every unit (bullet spread, sprinklers, mount synchronization).
    public static GunConfigCatalog ReadCatalog(Dictionary<string, ConfigNode> files)
    {
        IEnumerable<IGameConfigNode> unitFiles = files.Where(pair => pair.Key.StartsWith("Units/", StringComparison.Ordinal))
            .Select(pair => (IGameConfigNode)new GunConfigNode(pair.Value));
        files.TryGetValue("gunlist", out ConfigNode? gunlist);
        files.TryGetValue("namedEffects", out ConfigNode? namedEffects);
        return GunConfigCatalog.Read(unitFiles, gunlist == null ? null : new GunConfigNode(gunlist), namedEffects == null ? null : new GunConfigNode(namedEffects));
    }
}
