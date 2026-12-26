using System.Runtime.CompilerServices;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// A part of the launcher with a help of its own (a key of HelpLibrary): a "#topic" link of a "?" inside it opens that help.
internal interface IHelpScope
{
    string HelpKey { get; }
}

// The names "show:" links point at a control by. A settings tile is named by its key in the file.
internal static class HelpIds
{
    private static readonly ConditionalWeakTable<Control, string> Ids = new ConditionalWeakTable<Control, string>();

    public static T Mark<T>(T control, string id) where T : Control
    {
        Ids.AddOrUpdate(control, id);
        return control;
    }

    public static string? IdOf(Control control) => Ids.TryGetValue(control, out string? id) ? id : null;

    // The control marked with the id inside "root" (root itself included), or null. Lazy pages that were never built have none.
    public static Control? Find(Control root, string id)
    {
        if (Ids.TryGetValue(root, out string? mine) && string.Equals(mine, id, StringComparison.OrdinalIgnoreCase)) return root;
        foreach (Control child in root.Controls)
        {
            Control? found = Find(child, id);
            if (found != null) return found;
        }
        return null;
    }

    // Like Reveal, and the returned action puts the tabs that were selected back.
    public static Action RevealForShot(Control control)
    {
        var before = new List<(TabControl Tabs, TabPage Page)>();
        for (Control? c = control; c != null; c = c.Parent)
            if (c is TabPage page && page.Parent is TabControl tabs && tabs.SelectedTab is { } selected && selected != page)
                before.Add((tabs, selected));
        var folded = new List<FoldCard>();
        for (Control? c = control; c != null; c = c.Parent)
            if (c is FoldCard { Expanded: false } card) folded.Add(card);
        Reveal(control);
        return () =>
        {
            foreach ((TabControl tabs, TabPage page) in before) tabs.SelectedTab = page;
            foreach (FoldCard card in folded) card.SetExpanded(false);
        };
    }

    // Selects the tabs that hold the control, opens a folded card around it and scrolls it into view.
    public static void Reveal(Control control)
    {
        var chain = new List<Control>();
        for (Control? c = control; c != null; c = c.Parent) chain.Add(c);
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            if (chain[i] is TabPage page && page.Parent is TabControl tabs) tabs.SelectedTab = page;
            if (chain[i] is FoldCard card) card.SetExpanded(true);
        }
        foreach (Control holder in chain.Skip(1))
        {
            if (holder is ScrollableControl { AutoScroll: true } scroller) scroller.ScrollControlIntoView(control);
        }
    }
}

// The links of a help text (see HelpTopic): followed from a "?" (the help window follows its own).
internal static class HelpNavigation
{
    public static string? ScopeOf(Control? control)
    {
        for (Control? c = control; c != null; c = c.Parent)
            if (c is IHelpScope scope) return scope.HelpKey;
        return null;
    }

    public static void Follow(Control origin, string? scope, string target)
    {
        Form? owner = origin.FindForm();
        if (owner == null) return;
        if (target.StartsWith("#", StringComparison.Ordinal))
        {
            if (scope != null) HelpLibrary.Show(owner, scope, target.Substring(1));
        }
        else if (target.StartsWith("show:", StringComparison.Ordinal)) Show(owner, target.Substring(5));
        else if (target.StartsWith("do:", StringComparison.Ordinal))
        {
            (string key, string action) = Split(target.Substring(3));
            HelpHosts.Open(key)?.RunHelpAction(action);
        }
        else if (target.IndexOf('#') is int mark && mark > 0)
            HelpLibrary.Show(owner, target.Substring(0, mark), target.Substring(mark + 1));
    }

    // "key/part": brings the part up and frames it for a moment.
    public static void Show(Form owner, string target)
    {
        (string key, string part) = Split(target);
        IHelpHost? host = HelpHosts.Open(key);
        HelpAnchor? anchor = host?.FindHelpAnchor(part);
        if (anchor == null)
        {
            Ui.ShowInfo(owner, L.T("That part could not be opened."));
            return;
        }
        anchor.Reveal?.Invoke();
        owner.Activate();
        // The page or section just revealed gets its place before the frame is drawn around it.
        owner.BeginInvoke(new Action(() =>
        {
            if (anchor.ScreenBounds is { } bounds) HelpHighlight.Flash(bounds);
        }));
    }

    private static (string Key, string Part) Split(string target)
    {
        int slash = target.IndexOf('/');
        return slash <= 0 ? (target, "") : (target.Substring(0, slash), target.Substring(slash + 1));
    }
}
