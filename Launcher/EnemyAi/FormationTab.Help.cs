using SteambirdsAi;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// Formation tab: what its help can photograph, point at and do (the ids are the ones of FormationHelp's texts).
internal sealed partial class FormationTab : IHelpHost
{
    public Control HelpRoot => this;

    // Registers the editor with its help and offers the tutorial the first time.
    private void SetUpHelp()
    {
        HelpHosts.Register("formation", this);
        HelpBanner.Add(this, menuBar, "formation", () => ShowHelp(0));
    }

    public void ShowF1Help() => ShowHelp(0);

    public HelpAnchor? FindHelpAnchor(string id)
    {
        switch (id)
        {
            case "menu": return HelpAnchor.Of(() => menuBar);
            case "files": return HelpAnchor.Of(() => outer.Panel1Collapsed ? rail : outer.Panel1, () => SetLeftOpen(true));
            case "header": return HelpAnchor.Of(() => contextBar);
            case "pages": return HelpAnchor.Of(() => inner.Panel1);
            case "leader": return HelpAnchor.Of(() => inner.Panel1, () =>
            {
                tabs.SelectedIndex = 0;
                leaderSection.Reveal();
            });
            case "members": return Page(1);
            case "links": return Page(2);
            case "points": return Page(3);
            case "states": return Page(4);
            case "summons": return Page(5);
            case "sim": return HelpAnchor.Of(() => simView);
            case "bottom": return HelpAnchor.Of(() => bottom);
        }
        return null;
    }

    private HelpAnchor Page(int index) => HelpAnchor.Of(() => inner.Panel1, () => tabs.SelectedIndex = index);

    public bool RunHelpAction(string action)
    {
        if (action != "example") return false;
        LoadExample();
        return true;
    }

    // The example formation, not saved. Asked again, the one already open is shown.
    private void LoadExample()
    {
        Pull();
        FormationFile? made = store.Files.FirstOrDefault(f => f.SourcePath.Length == 0 && f.Id.StartsWith(FormationExample.Id, StringComparison.Ordinal));
        if (made == null)
        {
            made = FormationExample.Build(store.Unique(FormationExample.Id));
            store.Files.Add(made);
            dirtyIds.Add(made.Id);
            RefreshList(made.Id);
        }
        else SelectKnown(made);
        tabs.SelectedIndex = 1;
    }
}
