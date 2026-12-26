using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Room editor tab: what its help can photograph, point at and do (the ids are the ones of RoomEditorHelp's texts).
internal sealed partial class RoomEditorTab : IHelpHost, IHelpShotSetup
{
    public Control HelpRoot => this;

    // Registers the editor with its help and offers the tutorial the first time.
    private void SetUpHelp()
    {
        HelpHosts.Register("rooms", this);
        HelpBanner.Add(this, null, "rooms", () => ShowHelp(0));
    }

    // The tutorial's picture is of the Rooms page.
    public Action? PrepareShot(string parts)
    {
        TabPage? page = tabs.SelectedTab;
        if (page == null || page == roomsPage) return null;
        tabs.SelectedTab = roomsPage;
        return () => tabs.SelectedTab = page;
    }

    public void ShowF1Help() => ShowHelp(0);

    public HelpAnchor? FindHelpAnchor(string id)
    {
        switch (id)
        {
            case "picker": return HelpAnchor.Of(() => dungeonBox);
            case "pages": return HelpAnchor.Of(() => tabs);
            case "new-room": return OnRooms(() => rooms.NewRoomButton);
            case "copy": return OnRooms(() => rooms.CopyButton);
            case "sheet": return OnRooms(() => rooms.SheetArea);
            case "selected": return OnRooms(() => rooms.SelectedArea);
            case "dungeon": return Page(dungeonPage);
            case "check": return Page(checkPage);
            case "preview": return Page(previewPage);
            case "new": return Page(newPage);
        }
        return null;
    }

    private HelpAnchor OnRooms(Func<Control?> control) => HelpAnchor.Of(control, () => tabs.SelectedTab = roomsPage);

    private HelpAnchor Page(TabPage page) => HelpAnchor.Of(() => tabs, () =>
    {
        if (page.Enabled) tabs.SelectedTab = page;
    });

    public bool RunHelpAction(string action)
    {
        if (action != "example") return false;
        if (!rooms.OpenExample())
        {
            tabs.SelectedTab = newPage;
            Ui.SetStatus(status, L.T("The example needs a dungeon: make one on this page first."), TextRole.Warn);
        }
        return true;
    }
}
