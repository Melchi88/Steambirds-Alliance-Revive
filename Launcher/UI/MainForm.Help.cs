namespace SteambirdsLauncher.UI;

// "Show me" and "Load the example" of a help window: makes the editor if it was not made yet and brings it up.
internal sealed partial class MainForm
{
    private SettingsTab? settingsTab;

    // A click on a tab of the header leaves the focus there, so F1 would reach no page: the window passes it to the page on
    // screen. A page that holds the focus answers F1 itself, and it never gets here.
    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.F1 && nav?.CurrentPage is { } page && ShownHelpHost(page) is { } host)
        {
            host.ShowF1Help();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    // The help host on screen inside the control: the tab itself, or the Units page inside Settings.
    private static IHelpHost? ShownHelpHost(Control control)
    {
        if (!control.Visible) return null;
        if (control is IHelpHost host) return host;
        foreach (Control child in control.Controls)
            if (ShownHelpHost(child) is { } found) return found;
        return null;
    }

    private IHelpHost? OpenForHelp(string key)
    {
        if (nav == null) return null;
        if (key is "server" or "client")
        {
            LoadPlay();
            nav.EnsureBuilt(key);
            nav.Select(key);
            return HelpHosts.Find(key);
        }
        LoadCreate();
        if (key == "units")
        {
            nav.EnsureBuilt("settings");
            nav.Select("settings");
            settingsTab?.ShowUnits();
        }
        else
        {
            // The pages are found by these keys; the help calls the Room editor "rooms".
            string page = key == "rooms" ? "room" : key;
            if (!nav.Has(page)) return null;
            nav.EnsureBuilt(page);
            nav.Select(page);
        }
        return HelpHosts.Find(key);
    }
}
