using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// Enemy AI tab: what its help can photograph, point at and do (the ids are the ones of AiHelp's texts).
internal sealed partial class AiTab : IHelpHost
{
    // The unit the tutorial's example is tried on: armed, small, one of the game's own.
    private const string ExampleUnit = "bomberjet";

    public Control HelpRoot => this;

    // Registers the editor with its help and offers the tutorial the first time.
    private void SetUpHelp()
    {
        HelpHosts.Register("ai", this);
        HelpBanner.Add(this, menu, "ai", () => ShowHelp(0));
    }

    public void ShowF1Help() => ShowHelp(0);

    public HelpAnchor? FindHelpAnchor(string id)
    {
        switch (id)
        {
            case "menu": return HelpAnchor.Of(() => menu);
            case "units": return HelpAnchor.Of(() => outer.Panel1Collapsed ? rail : outer.Panel1, () => SetLeftOpen(true));
            case "header": return HelpAnchor.Of(() => contextBar);
            case "picker": return HelpAnchor.Of(() => aiPicker);
            case "save": return HelpAnchor.Of(() => saveButton);
            case "editor": return HelpAnchor.Of(() => inner.Panel1);
            case "states": return HelpAnchor.Of(() => inner.Panel1, () => brainEditor.ShowState(""));
            case "whole": return HelpAnchor.Of(() => inner.Panel1, () => brainEditor.ShowWholeAi("about"));
            case "movement":
            case "weapons":
            case "transitions":
            case "summons": return HelpAnchor.Of(() => inner.Panel1, () => brainEditor.ShowState("", id));
            case "sim": return HelpAnchor.Of(() => simView);
            case "bottom": return HelpAnchor.Of(() => bottom);
        }
        return null;
    }

    public bool RunHelpAction(string action)
    {
        if (action != "example") return false;
        LoadExample();
        return true;
    }

    // The example AI, on a unit with guns and not saved. Asked again, the one already open is shown.
    private void LoadExample()
    {
        AiUnitChoice? unit = byLabel.Values.FirstOrDefault(c => !c.IsType && c.UnitName == ExampleUnit);
        if (unit != null) ApplyChoice(unit, false);
        AiDoc doc = store.Brains.FirstOrDefault(d => d.IsNew && d.Id == AiExample.Id)
                    ?? store.Add(AiKind.Brain, AiExample.Id, AiExample.Build(), false, "world");
        SelectNode(doc);
        LoadPicked();
        brainEditor.ShowState("wait");
    }
}
