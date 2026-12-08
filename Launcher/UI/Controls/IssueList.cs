using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// A list of problems: the severity, where it is and what is wrong. Double-click or Enter chooses one (the editor then shows
// the place it is about).
internal sealed class IssueList : Panel
{
    public sealed record Issue(bool Error, string Where, string Text, object? Tag = null);

    private readonly ThemedListView list;
    private readonly Label empty;
    private List<Issue> issues = new List<Issue>();

    public IssueList()
    {
        Dock = DockStyle.Fill;
        list = Ui.Grid((L.T("Kind"), 90), (L.T("Where"), 170), (L.T("Problem"), 600));
        list.FullRowSelect = true;
        list.MultiSelect = false;
        list.HideSelection = false;
        list.ItemActivate += (_, _) => ChooseSelected();
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = true;
            ChooseSelected();
        };
        empty = Ui.Note(L.T("No problems found."));
        empty.Dock = DockStyle.Top;
        empty.Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(6), 0, 0);
        Controls.Add(list);
        Controls.Add(empty);
        SetIssues(Array.Empty<Issue>());
    }

    public event Action<Issue>? Chosen;

    public IReadOnlyList<Issue> Issues => issues;

    public void SetIssues(IEnumerable<Issue> items)
    {
        issues = items.ToList();
        list.BeginUpdate();
        list.Items.Clear();
        foreach (Issue issue in issues)
        {
            var item = new ListViewItem(issue.Error ? L.T("Error") : L.T("Warning")) { Tag = issue, UseItemStyleForSubItems = false };
            item.SubItems[0].ForeColor = issue.Error ? Theme.P.Bad : Theme.P.Warn;
            item.SubItems.Add(issue.Where);
            item.SubItems.Add(issue.Text);
            list.Items.Add(item);
        }
        list.EndUpdate();
        list.Visible = issues.Count > 0;
        empty.Visible = issues.Count == 0;
    }

    // Selects the next (or the previous) problem and chooses it. False when there is none.
    public bool Step(bool forward)
    {
        if (issues.Count == 0) return false;
        int at = list.SelectedIndices.Count > 0 ? list.SelectedIndices[0] : -1;
        int next = at < 0 ? (forward ? 0 : issues.Count - 1) : (at + (forward ? 1 : -1) + issues.Count) % issues.Count;
        list.SelectedIndices.Clear();
        list.Items[next].Selected = true;
        list.Items[next].Focused = true;
        list.EnsureVisible(next);
        Chosen?.Invoke(issues[next]);
        return true;
    }

    private void ChooseSelected()
    {
        if (list.SelectedItems.Count == 0 || list.SelectedItems[0].Tag is not Issue issue) return;
        Chosen?.Invoke(issue);
    }
}
