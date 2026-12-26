using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// Map editor tab: what its help can photograph, point at and do (the ids are the ones of MapEditorHelp's texts).
internal sealed partial class MapEditorTab : IHelpHost
{
    public Control HelpRoot => this;

    // Registers the editor with its help and offers the tutorial the first time.
    private void SetUpHelp()
    {
        HelpHosts.Register("map", this);
        HelpBanner.Add(this, menu, "map", () => ShowHelp(0));
    }

    public void ShowF1Help() => ShowHelp(0);

    public HelpAnchor? FindHelpAnchor(string id)
    {
        switch (id)
        {
            case "menu": return HelpAnchor.Of(() => menu);
            case "file":
            case "view":
            case "tools":
            case "playtest": return HelpAnchor.Item(() => menu.Items[id]);
            case "palette": return HelpAnchor.Of(() => palette);
            case "options": return HelpAnchor.Of(() => toolBar);
            case "canvas": return HelpAnchor.Of(() => canvas);
            case "lists": return HelpAnchor.Of(() => pages);
            case "status": return HelpAnchor.Of(() => statusStrip);
            case "tab-map": return TabAnchor(InRoomMode ? roomTab : mapTab);
            case "tab-rooms": return TabAnchor(roomsTab);
            case "tab-units": return TabAnchor(unitsTab);
            case "tab-gates": return TabAnchor(gatesTab);
            case "tab-objects": return TabAnchor(pointsTab);
            case "tab-script": return TabAnchor(scriptTab);
            case "tab-hints": return TabAnchor(hintsTab);
        }
        const string tool = "tool-";
        if (id.StartsWith(tool, StringComparison.Ordinal) && Enum.TryParse(id.Substring(tool.Length), ignoreCase: true, out EditorTool wanted)
            && toolButtons.TryGetValue(wanted, out ToolButton? button))
        {
            return HelpAnchor.Of(() => button, () =>
            {
                // Choosing the tool too shows its options and its hint over the map.
                if (button.Available) canvas.Tool = wanted;
                palette.ScrollControlIntoView(button);
            });
        }
        return null;
    }

    private HelpAnchor TabAnchor(TabPage? tab) => HelpAnchor.Of(() => pages, () =>
    {
        if (tab != null && pages.TabPages.Contains(tab)) pages.SelectedTab = tab;
    });

    public bool RunHelpAction(string action)
    {
        if (action != "example") return false;
        if (!ConfirmDiscard()) return true;
        session.SetDocument(MapExample.Build(), dirty: true);
        canvas.FitToMap();
        issuesLabel.Text = "";
        statusLabel.Text = L.T("The example is loaded and is not saved. Look around it, change it, or press Play test (F5).");
        if (roomsTab != null) pages.SelectedTab = roomsTab;
        return true;
    }
}
