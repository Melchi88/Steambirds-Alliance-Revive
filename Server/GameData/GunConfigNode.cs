using SteambirdsAi;

// Lets the shared gun config reader (Shared\EnemyAi\AiGunConfig.cs) walk the server's ConfigNode tree.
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

    // What the game's config says about the gun mounts of every unit (bullet spread, sprinklers, mount synchronization), read from the
    // loaded configBinary. Null when the game's config is not loaded.
    public static GunConfigCatalog? ReadCatalog()
    {
        if (!ConfigBinary.Loaded) return null;
        IEnumerable<IGameConfigNode> unitFiles = ConfigBinary.WithPrefix("Units/").Select(pair => (IGameConfigNode)new GunConfigNode(pair.Value));
        return GunConfigCatalog.Read(unitFiles, new GunConfigNode(ConfigBinary.Get("gunlist")), new GunConfigNode(ConfigBinary.Get("namedEffects")));
    }
}
