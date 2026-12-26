namespace SteambirdsLauncher.UI;

// What a help window can ask of the editor it explains: photograph it, point at one of its parts and do something in it
// (load an example). Each editor says which parts it has (its *.Help.cs file).
internal interface IHelpHost
{
    // The editor itself: what {shot:...} photographs.
    Control HelpRoot { get; }

    // A part of the editor by its id, null when there is no such part.
    HelpAnchor? FindHelpAnchor(string id);

    // F1 that nothing inside took (the focus is on the header): the help of what is on screen.
    void ShowF1Help();

    // "do:key/action" of a help text. False = the editor has no such action.
    bool RunHelpAction(string action);
}

// An editor whose pictured parts are on one of its pages: it shows that page while the picture is taken ("parts" is the
// list of the {shot:...}). The returned action puts back what the person was looking at.
internal interface IHelpShotSetup
{
    Action? PrepareShot(string parts);
}

// A part of an editor: where it is on the screen, and how to bring it up.
internal sealed class HelpAnchor
{
    private readonly Func<Rectangle?> bounds;

    private HelpAnchor(Func<Rectangle?> bounds, Action? reveal)
    {
        this.bounds = bounds;
        Reveal = reveal;
    }

    // Selects the page or opens the section that holds the part. Null when it is always in view.
    public Action? Reveal { get; }

    // Null while the part is not on the screen.
    public Rectangle? ScreenBounds => bounds();

    public static HelpAnchor Of(Func<Control?> control, Action? reveal = null) => new HelpAnchor(() =>
    {
        Control? c = control();
        if (c == null || c.IsDisposed || !c.IsHandleCreated || !c.Visible || c.Width <= 0 || c.Height <= 0) return null;
        return c.RectangleToScreen(c.ClientRectangle);
    }, reveal);

    // A part that is drawn by a control and has no control of its own (the list of a side navigation).
    public static HelpAnchor At(Func<Rectangle?> bounds, Action? reveal = null) => new HelpAnchor(bounds, reveal);

    // A button of a menu or a toolbar.
    public static HelpAnchor Item(Func<ToolStripItem?> item, Action? reveal = null) => new HelpAnchor(() =>
    {
        ToolStripItem? i = item();
        if (i?.Owner == null || !i.Owner.Visible || !i.Available) return null;
        return i.Owner.RectangleToScreen(i.Bounds);
    }, reveal);

    // Several controls that read as one part.
    public static HelpAnchor Around(Func<IEnumerable<Control?>> controls, Action? reveal = null) => new HelpAnchor(() =>
    {
        Rectangle? all = null;
        foreach (Control? c in controls())
        {
            if (c == null || c.IsDisposed || !c.IsHandleCreated || !c.Visible || c.Width <= 0) continue;
            Rectangle r = c.RectangleToScreen(c.ClientRectangle);
            all = all == null ? r : Rectangle.Union(all.Value, r);
        }
        return all;
    }, reveal);
}

// The editors and PLAY tabs that are open, by the key of their help ("map", "rooms", "ai", "formation", "units", "server", "client").
internal static class HelpHosts
{
    private static readonly Dictionary<string, IHelpHost> Hosts = new Dictionary<string, IHelpHost>(StringComparer.Ordinal);

    // Set by the main window: makes the editor if it was not made yet, brings it up and returns it.
    public static Func<string, IHelpHost?>? Opener { get; set; }

    public static void Register(string key, IHelpHost host) => Hosts[key] = host;

    public static IHelpHost? Find(string key) => Hosts.TryGetValue(key, out IHelpHost? host) && !host.HelpRoot.IsDisposed ? host : null;

    public static IHelpHost? Open(string key) => Opener?.Invoke(key) ?? Find(key);
}
