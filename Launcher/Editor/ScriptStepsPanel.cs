using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// The steps of a script ("/step N" of the tutorial): each one is a jump, named by its number: which rules count as done, which groups are
// put to wait or removed, which gates are open, and the checkpoint the plane is taken to.
internal sealed class ScriptStepSource : ObjectDictionarySource
{
    private readonly Func<JsonObject?> find;

    public ScriptStepSource(Func<JsonObject?> find, Func<JsonObject> findOrCreate)
        : base(find, findOrCreate, _ => new JsonObject())
    {
        this.find = find;
    }

    // A step is named by its number: the next one is made, whatever the list is called.
    public override ListItem? Add(string suggestedName)
    {
        int next = 1;
        foreach (string key in find()?.Select(p => p.Key) ?? Enumerable.Empty<string>())
        {
            if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number >= next) next = number + 1;
        }
        return base.Add(next.ToString(CultureInfo.InvariantCulture));
    }
}

internal sealed class ScriptStepsPanel : Panel
{
    private readonly ScriptNames names;

    public ScriptStepsPanel(EditorContext context, ScriptBinder binder, Action listChanged)
    {
        names = binder.Names;
        Dock = DockStyle.Fill;
        var source = new ScriptStepSource(
            () => Json.ObjOrNull(Json.ObjOrNull(context.Root, "script"), "steps"),
            () => Json.Obj(Json.Obj(context.Root, "script"), "steps"));
        List = new CollectionPanel(context.Session, source, Fields(), "step", listHeight: 120) { SizeKey = "script steps" };
        List.ListChanged += listChanged;
        List.EmptyText = L.T("No steps. Steps are jumps for the /step command of the tutorial.");
        Controls.Add(List);
    }

    public CollectionPanel List { get; }

    private IEnumerable<FieldSpec> Fields()
    {
        yield return new FieldSpec("checkpoint", "Checkpoint", FieldKind.Choice)
        {
            Placeholder = "(stays where it is)",
            Choices = names.Checkpoints,
            Help = "The plane is taken to this checkpoint when the step runs. Empty = it stays where it is."
        };
        yield return new FieldSpec("done", "Rules done", FieldKind.StringList)
        {
            Help = "Rule ids, separated by commas: they count as fired, without running their actions."
        };
        yield return new FieldSpec("fire", "Rules to run", FieldKind.StringList)
        {
            Help = "Rule ids, separated by commas: they run now, as if their condition had just become true."
        };
        yield return new FieldSpec("quiet", "Groups to quiet", FieldKind.StringList)
        {
            Help = "Groups of units, separated by commas, that go back to waiting."
        };
        yield return new FieldSpec("remove", "Groups to remove", FieldKind.StringList)
        {
            Help = "Groups of units, separated by commas, that disappear."
        };
        yield return new FieldSpec("open", "Gates to open", FieldKind.StringList)
        {
            Help = "Gates, separated by commas, that open without exploding."
        };
    }
}
