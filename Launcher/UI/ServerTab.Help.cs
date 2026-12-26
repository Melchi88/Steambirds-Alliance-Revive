namespace SteambirdsLauncher.UI;

// The Server tab's part of the help: F1 opens the topic of the page on screen, and "show:server/<page>" (or
// "<page>.<setting>") links of a "?" or of a help page bring a page up and frame the part.
internal sealed partial class ServerTab : IHelpHost, IHelpScope, IHelpShotSetup
{
    // The pages of the side list by key, in the order they were added. A help topic has the id of its page.
    private readonly List<string> pageKeys = new List<string>();

    public string HelpKey => "server";

    Control IHelpHost.HelpRoot => this;

    // The topic F1 opens: the one of the page on screen.
    private string CurrentPageKey =>
        sideNav != null && sideNav.SelectedPage >= 0 && sideNav.SelectedPage < pageKeys.Count ? pageKeys[sideNav.SelectedPage] : "";

    public void ShowHelp(string topic = "") =>
        HelpLibrary.Show(FindForm() ?? (IWin32Window)this, HelpKey, topic.Length > 0 ? topic : CurrentPageKey);

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.F1)
        {
            ShowHelp();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    // A picture shows the page of its first part; afterwards the page that was on screen comes back. A picture of the whole tab
    // (one with the list of pages) is taken on the first page, with the list at its top.
    public Action? PrepareShot(string parts)
    {
        if (sideNav == null || pageKeys.Count == 0) return null;
        string[] ids = parts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool whole = ids.Contains("nav");
        string first = whole ? pageKeys[0] : ids[0];
        int dot = first.IndexOf('.');
        int index = pageKeys.IndexOf(dot < 0 ? first : first.Substring(0, dot));
        if (index < 0) return null;
        int before = sideNav.SelectedPage;
        int scrolled = sideNav.ScrollOffset;
        sideNav.SelectedPage = index;
        if (whole) sideNav.ScrollOffset = 0;
        Action? tabsBack = null;
        if (dot >= 0 && sideNav.PageControl(index) is { } page && HelpIds.Find(page, first.Substring(dot + 1)) is { } part)
            tabsBack = HelpIds.RevealForShot(part);
        return () =>
        {
            tabsBack?.Invoke();
            sideNav.SelectedPage = before;
            sideNav.ScrollOffset = scrolled;
        };
    }

    public void ShowF1Help() => ShowHelp();

    // "header", "buttons", "nav", a page key, or "<page key>.<setting key or part>".
    public HelpAnchor? FindHelpAnchor(string id)
    {
        if (sideNav == null) return null;
        switch (id)
        {
            case "header": return HelpAnchor.Of(() => headerCard);
            case "buttons": return HelpAnchor.Of(() => headerButtons);
            case "state": return HelpAnchor.Of(() => statePill);
            case "nav": return HelpAnchor.At(() => sideNav.Visible ? sideNav.RectangleToScreen(sideNav.PadArea) : null);
        }
        int dot = id.IndexOf('.');
        string page = dot < 0 ? id : id.Substring(0, dot);
        string part = dot < 0 ? "" : id.Substring(dot + 1);
        int index = pageKeys.IndexOf(page);
        if (index < 0) return null;
        void Select() => sideNav.SelectedPage = index;
        if (part.Length == 0) return HelpAnchor.Of(() => sideNav.PageControl(index), Select);
        Control? Marked() => sideNav.PageControl(index) is { } shown ? HelpIds.Find(shown, part) : null;
        return HelpAnchor.Of(Marked, () =>
        {
            Select();
            if (Marked() is { } found) HelpIds.Reveal(found);
        });
    }

    public bool RunHelpAction(string action) => false;
}
