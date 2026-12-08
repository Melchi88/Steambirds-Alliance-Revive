using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// What the map editor uses to reach the Enemy AI tab: the "ai" field of a unit type names an AI file.
internal sealed class AiEditorBridge : IEnemyAiEditor
{
    private readonly AiStore store;
    private readonly Action<string, JsonObject, Action, Action> open;

    public AiEditorBridge(AiStore store, Action<string, JsonObject, Action, Action> open)
    {
        this.store = store;
        this.open = open;
    }

    public string DisplayName => L.T("Enemy AI");

    public IEnumerable<string> BrainIds() => store.Brains.Select(b => b.Id).ToList();

    public IEnumerable<string> ApplicableBrainIds(IEnumerable<string> unitNames) => store.ApplicableBrainIds(unitNames);

    public void Edit(IWin32Window owner, string typeName, JsonObject unitType, Action beforeChange, Action afterChange)
    {
        open(typeName, unitType, beforeChange, afterChange);
    }

    public IEnumerable<string> Validate(string typeName, JsonObject unitType)
    {
        string id = Json.Str(unitType, EnemyAiEditors.AiField).Trim();
        if (id.Length > 0 && store.Find(AiKind.Brain, id) == null)
            yield return L.F("The unit type \"{0}\" uses the AI \"{1}\", which is not in the ai folder (the server will use its normal behavior).", typeName, id);
    }
}
