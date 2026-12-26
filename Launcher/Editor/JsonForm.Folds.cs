using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The folds of a form: a header that opens and closes the rows under it (FieldSpec.Fold).
internal sealed partial class JsonForm
{
    // A header that opens and closes the rows under it.
    private sealed class FoldState
    {
        public ThemedButton Button = null!;
        public bool Open;
    }

    // The fold the rows being added belong to (null = none).
    private FoldState? fold;
    private readonly List<FoldState> folds = new List<FoldState>();

    private void AddFold(FieldSpec spec, int rowIndex)
    {
        var state = new FoldState();
        var button = new ThemedButton { Text = L.T(spec.Label), Kind = ButtonKind.Quiet, Compact = true, Glyph = "\uE76C", Margin = new Padding(0, 10, 3, 2), Anchor = AnchorStyles.Left };
        button.Click += (_, _) =>
        {
            state.Open = !state.Open;
            ShowFolds();
            if (state.Open) BeginInvoke(new Action(() => ShowOpenedFold(state)));
        };
        state.Button = button;
        folds.Add(state);
        fold = state;
        table.Controls.Add(button, 0, rowIndex);
        table.SetColumnSpan(button, 2);
    }

    // The chevrons follow the folds, and their rows are shown or hidden.
    private void ShowFolds()
    {
        foreach (FoldState state in folds) state.Button.Glyph = state.Open ? "\uE70D" : "\uE76C";
        ApplyDependencies();
    }

    // After the user opens a fold: scrolls the page (the form's own, or the one around it) just enough to show the rows that appeared, and
    // never so far that the header leaves the view. A fold opened near the bottom used to grow below the edge, out of sight.
    private void ShowOpenedFold(FoldState state)
    {
        if (IsDisposed || !state.Open) return;
        ScrollableControl? scroll = null;
        for (Control? parent = this; parent != null; parent = parent.Parent)
        {
            if (parent is ScrollableControl { AutoScroll: true } found)
            {
                scroll = found;
                break;
            }
        }
        if (scroll == null) return;
        scroll.PerformLayout();
        int top = scroll.PointToClient(state.Button.PointToScreen(Point.Empty)).Y;
        int bottom = top + state.Button.Height;
        foreach (Row row in rows)
        {
            if (row.Fold != state || row.Hidden || !row.Cell.Visible) continue;
            bottom = Math.Max(bottom, scroll.PointToClient(row.Cell.PointToScreen(new Point(0, row.Cell.Height))).Y);
        }
        int shift = Math.Min(bottom - scroll.ClientSize.Height, top - LogicalToDeviceUnits(4));
        if (shift > 0) scroll.AutoScrollPosition = new Point(-scroll.AutoScrollPosition.X, -scroll.AutoScrollPosition.Y + shift);
    }
}
