using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The bottom panel of the Enemy AI tab (Problems of the open file, the Log of the test, the Routes of the selected state) and the
// test: what is open is compiled, its problems listed and the simulator given the result.
internal sealed partial class AiTab
{
    private IssueList issueList = null!;
    private TextBox routesBox = null!;
    private BottomPanel bottom = null!;

    private Control BuildBottom()
    {
        issueList = new IssueList();
        issueList.Chosen += GoToProblem;
        routesBox = new ThemedTextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font(FontFamily.GenericSansSerif, 9f) };
        brainEditor.RoutesChanged += ShowRoutes;
        bottom = new BottomPanel("ai.bottom", 150);
        bottom.AddTab("problems", L.T("Problems"), issueList);
        bottom.AddTab("log", L.T("Log"), simView.Log);
        bottom.AddTab("routes", L.T("Routes"), routesBox);
        context.ToolTip.SetToolTip(routesBox, L.T("What it takes to leave the selected state and to arrive at it."));
        return bottom;
    }

    // Compiles what is open and shows the problems. Another AI (restart = true) starts the simulator again; an edit of the
    // same one is handed to the simulation that is running, which goes on from where it is: only the Restart button
    // starts it again. An edit that does not compile leaves the last good version running.
    private void Simulate(bool restart)
    {
        var found = new List<AiProblem>();
        AiBrain? brain = current == null ? null : store.Compile(current, found);
        ShowProblems(found);
        string name = current == null ? "" : current.DisplayName;
        if (restart || current == null) simView.SetBrain(brain, name);
        else if (brain != null) simView.ReplaceBrain(brain, name);
    }

    private void ShowProblems(List<AiProblem> found)
    {
        if (current == null) found = new List<AiProblem>();
        issueList.SetIssues(found.Select(p => new IssueList.Issue(p.Error, AiProblemLocator.ShortPlace(p), p.Display, p)));
        bottom.SetTabText("problems", found.Count == 0 ? L.T("Problems") : L.F("Problems ({0})", found.Count));
        int errors = found.Count(p => p.Error);
        problemsPill.Set(found.Count == 0 ? L.T("No problems") : found.Count == 1 ? L.T("1 problem") : L.F("{0} problems", found.Count),
            found.Count == 0 ? TextRole.Good : errors > 0 ? TextRole.Bad : TextRole.Warn);
        problemsPill.Visible = current != null;
        ShowRoutes();
    }

    // A problem of the list was chosen: the editor shows the state and the section it is about.
    private void GoToProblem(IssueList.Issue issue)
    {
        if (issue.Tag is not AiProblem problem) return;
        AiProblemLocator.Place? place = AiProblemLocator.Find(problem);
        if (place == null || current?.Kind != AiKind.Brain) return;
        if (place.Whole) brainEditor.ShowWholeAi(place.Section);
        else brainEditor.ShowState(place.State, place.Section);
    }

    private void ShowRoutes()
    {
        string text = current?.Kind == AiKind.Brain ? brainEditor.RoutesText : "";
        if (routesBox.Text != text) routesBox.Text = text;
    }
}
