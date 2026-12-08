using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The bottom panel of the Formation tab: the problems of the open formation (FormationChecks) and of the formations folder (a
// file that could not be read, two files with one id). A click on a problem of the formation goes to its place.
internal sealed partial class FormationTab
{
    private IssueList issueList = null!;
    private BottomPanel bottom = null!;

    private Control BuildBottom()
    {
        issueList = new IssueList();
        issueList.Chosen += GoToProblem;
        bottom = new BottomPanel("formation.bottom", 130, false);
        bottom.AddTab("problems", L.T("Problems"), issueList);
        return bottom;
    }

    private void ShowProblems()
    {
        var issues = new List<IssueList.Issue>();
        if (current != null)
            issues.AddRange(FormationChecks.Check(current, aiStore).Select(f => new IssueList.Issue(false, f.Where, f.Text, f)));
        issues.AddRange(store.Problems.Select(p => new IssueList.Issue(true, L.T("Folder"), p)));
        issueList.SetIssues(issues);
        bottom.SetTabText("problems", issues.Count == 0 ? L.T("Problems") : L.F("Problems ({0})", issues.Count));
        int errors = issues.Count(i => i.Error);
        problemsPill.Set(issues.Count == 0 ? L.T("No problems") : issues.Count == 1 ? L.T("1 problem") : L.F("{0} problems", issues.Count),
            issues.Count == 0 ? TextRole.Good : errors > 0 ? TextRole.Bad : TextRole.Warn);
        problemsPill.Visible = current != null || issues.Count > 0;
    }

    private void GoToProblem(IssueList.Issue issue)
    {
        if (issue.Tag is not FormationChecks.Finding finding || current == null) return;
        switch (finding.Page)
        {
            case "leader":
                tabs.SelectedIndex = 0;
                leaderSection.Reveal();
                break;
            case "members":
                tabs.SelectedIndex = 1;
                if (finding.Index >= 0 && finding.Index < members.Items.Count) members.SelectedIndex = finding.Index;
                members.Focus();
                break;
            case "points":
                tabs.SelectedIndex = 3;
                break;
        }
    }
}
