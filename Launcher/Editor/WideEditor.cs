namespace SteambirdsLauncher.Editor;

// The "wide view" of an editor that sits next to a simulator (the Enemy AI tab): the simulator is hidden and the editor gets the whole
// width, and the list of states above the form shrinks to its smallest height, which a long list (the weapons of a boss has fourteen
// mounts) needs. It is a switch on the split containers around the control, so it works for any control inside the editor's panel and
// it is undone by the same switch. Nothing of it is remembered between sessions.
internal static class WideEditor
{
    // What the squeezed splits were before: the height of the first panel of each one.
    private static readonly Dictionary<SplitContainer, int> Squeezed = new Dictionary<SplitContainer, int>();

    // The nearest side-by-side split (a vertical splitter) that has the control in its first panel.
    public static SplitContainer? SplitOf(Control control) => Find(control, Orientation.Vertical, firstPanel: true);

    // The nearest split with one panel above the other that has the control in its second panel (the list of states over the form).
    private static SplitContainer? RowsOf(Control control) => Find(control, Orientation.Horizontal, firstPanel: false);

    private static SplitContainer? Find(Control control, Orientation orientation, bool firstPanel)
    {
        for (Control? c = control; c?.Parent != null; c = c.Parent)
        {
            if (c.Parent is SplitterPanel panel && panel.Parent is SplitContainer split && split.Orientation == orientation &&
                ReferenceEquals(firstPanel ? split.Panel1 : split.Panel2, panel)) return split;
        }
        return null;
    }

    public static bool Available(Control control) => SplitOf(control) != null;

    public static bool IsWide(Control control) => SplitOf(control)?.Panel2Collapsed == true;

    public static void Set(Control control, bool wide)
    {
        SplitContainer? side = SplitOf(control);
        if (side != null && side.Panel2Collapsed != wide) side.Panel2Collapsed = wide;

        SplitContainer? rows = RowsOf(control);
        if (rows == null) return;
        try
        {
            if (wide && !Squeezed.ContainsKey(rows))
            {
                Squeezed[rows] = rows.SplitterDistance;
                rows.SplitterDistance = rows.Panel1MinSize;
            }
            else if (!wide && Squeezed.TryGetValue(rows, out int was))
            {
                Squeezed.Remove(rows);
                rows.SplitterDistance = was;
            }
        }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
        {
            // A split that does not take the value stays as it is.
            Squeezed.Remove(rows);
        }
    }

    public static void Toggle(Control control) => Set(control, !IsWide(control));
}
