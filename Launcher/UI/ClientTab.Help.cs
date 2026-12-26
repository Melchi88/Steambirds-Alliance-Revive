namespace SteambirdsLauncher.UI;

// The Client tab's part of the help: F1 opens the topic of the sub-tab on screen, and "show:client/<part>" links bring a
// part up and frame it. The parts are the controls marked with HelpIds in ClientTab.cs and ClientTab.Servers.cs.
internal sealed partial class ClientTab : IHelpHost, IHelpScope, IHelpShotSetup
{
    public string HelpKey => "client";

    Control IHelpHost.HelpRoot => this;

    public void ShowHelp(string topic = "") =>
        HelpLibrary.Show(FindForm() ?? (IWin32Window)this, HelpKey, topic.Length > 0 ? topic : CurrentTopic);

    // The sub-tabs are marked "servers", "gifs", "quieter" and "console".
    private string CurrentTopic => subTabs.SelectedTab is { } page && HelpIds.IdOf(page) is { } id ? id == "quieter" ? "plugin" : id : "";

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.F1)
        {
            ShowHelp();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    public void ShowF1Help() => ShowHelp();

    public HelpAnchor? FindHelpAnchor(string id)
    {
        if (HelpIds.Find(this, id) is not { } part) return null;
        return HelpAnchor.Of(() => part, () => HelpIds.Reveal(part));
    }

    public Action? PrepareShot(string parts) =>
        HelpIds.Find(this, parts.Split(',')[0].Trim()) is { } part ? HelpIds.RevealForShot(part) : null;

    public bool RunHelpAction(string action) => false;
}
