using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Settings > Units: what its help can photograph, point at and do (the ids are the ones of UnitOriginsHelp's texts).
internal sealed partial class UnitOriginsPage : IHelpHost, IHelpShotSetup
{
    // The unit the tutorial selects: a boss of a dungeon, so every part of the panel has something to show.
    private const string ExampleUnit = "bombboss";

    public Control HelpRoot => this;

    // Registers the page with its help and offers the tutorial the first time.
    private void SetUpHelp()
    {
        HelpHosts.Register("units", this);
        HelpBanner.Add(this, null, "units", ShowHelp);
    }

    // The tutorial's picture is of the Units view.
    public Action? PrepareShot(string parts)
    {
        int view = viewSwitch.SelectedIndex;
        if (view == ViewUnits) return null;
        viewSwitch.SelectedIndex = ViewUnits;
        return () => viewSwitch.SelectedIndex = view;
    }

    public void ShowF1Help() => ShowHelp();

    public HelpAnchor? FindHelpAnchor(string id)
    {
        switch (id)
        {
            case "view": return HelpAnchor.Of(() => viewSwitch);
            case "filters": return HelpAnchor.Around(() => new Control[] { searchBox, placeBox, roleBox, typeBox, armedOnly, unfinishedOnly });
            case "pills": return HelpAnchor.Of(() => pills);
            case "list": return HelpAnchor.Of(() => split.Panel1);
            case "details": return HelpAnchor.Of(() => split.Panel2);
            case "default": return HelpAnchor.Of(() => defaultAiRow, () => viewSwitch.SelectedIndex = ViewUnits);
            case "units": return HelpAnchor.Of(() => split.Panel1, () => viewSwitch.SelectedIndex = ViewUnits);
            case "files": return HelpAnchor.Of(() => split.Panel1, () => viewSwitch.SelectedIndex = ViewFiles);
        }
        return null;
    }

    // Selecting a line changes nothing in any file: the page saves only what the person changes in it.
    public bool RunHelpAction(string action)
    {
        if (action != "example") return false;
        GoToUnit(ExampleUnit);
        return true;
    }
}
