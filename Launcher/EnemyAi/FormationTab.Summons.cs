using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The Phase summons tab: what each state of the leader's AI summons. The lines are stored in that AI, not in the formation, and
// they are edited in one place, the Summons section of the state in the Enemy AI tab: here they are only listed, each state
// with "Edit in Enemy AI". Nothing here changes the AI.
internal sealed partial class FormationTab
{
    private TabPage summonsPage = null!;
    private Label summonsTitle = null!;
    private TableLayoutPanel summonsTable = null!;
    private string summonsShown = "";

    private TabPage BuildSummonsPage()
    {
        summonsPage = new TabPage(L.T("Phase summons"));
        var stack = new SectionStack();
        summonsPage.Controls.Add(stack);

        summonsTitle = Ui.Wrapping("", 520, false);
        summonsTitle.MaximumSize = Size.Empty;
        summonsTitle.AutoSize = true;
        HelpButton help = PageHelp(L.T("Phase summons are units the leader's AI creates during a state. They are not born with the formation, and they are stored in the leader's AI. A line whose place is member:<id> fills a summoned piece of this formation (Members tab, Born: When the leader's AI summons it): that piece is then placed, shielded and killed by this formation. The lines are edited in the Summons section of the state, in the Enemy AI tab."),
            L.T("Phase summons"));
        var head = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 4, 0, 6) };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        summonsTitle.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        head.Controls.Add(summonsTitle, 0, 0);
        head.Controls.Add(help, 1, 0);
        stack.Add(head);

        summonsTable = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
        summonsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        summonsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        summonsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        stack.Add(summonsTable);
        return summonsPage;
    }

    private AiDoc? LeaderBrain()
    {
        if (current == null || current.LeaderAi.Length == 0) return null;
        return aiStore.Find(AiKind.Brain, current.LeaderAi);
    }

    // The table of states and their summon lines, rebuilt when the leader's AI or what it summons changed.
    private void FillSummons()
    {
        if (summonsTable == null) return;
        AiDoc? brain = LeaderBrain();
        var rows = new List<(string State, List<string> Lines)>();
        if (brain != null)
        {
            foreach (JsonObject state in Json.Objects(Json.ArrOrNull(brain.Root, "states")))
                rows.Add((Json.Str(state, "id"), AiFields.SummonLinesOf(state).Select(AiFields.DescribeSummonLine).ToList()));
        }
        string ai = current?.LeaderAi ?? "";
        string key = (current?.Id ?? "") + "|" + ai + "|" + (brain != null) + "|" +
                     string.Join(";", rows.Select(r => r.State + "=" + string.Join(",", r.Lines)));
        if (key == summonsShown) return;
        summonsShown = key;

        if (current == null) summonsTitle.Text = L.T("No formation is open.");
        else if (ai.Length == 0) summonsTitle.Text = L.T("The leader has no AI file, so nothing is summoned. Pick one in Leader and settings.");
        else if (brain == null) summonsTitle.Text = L.F("The leader's AI \"{0}\" is not in the ai folder.", ai);
        else summonsTitle.Text = L.F("What each state of \"{0}\" summons. The lines are stored in that AI, not in this formation.", ai);
        Ui.SetRole(summonsTitle, current != null && ai.Length > 0 && brain == null ? TextRole.Warn : TextRole.Normal);

        summonsTable.SuspendLayout();
        foreach (Control old in summonsTable.Controls.Cast<Control>().ToList()) old.Dispose();
        summonsTable.Controls.Clear();
        summonsTable.RowStyles.Clear();
        summonsTable.RowCount = 0;
        if (brain != null)
        {
            AddSummonRow(Ui.Bold(L.T("State")), Ui.Bold(L.T("Summon lines")), null);
            foreach ((string state, List<string> lines) in rows)
            {
                Label name = Ui.Text(state);
                Label text = Ui.Text(lines.Count == 0 ? L.T("none") : string.Join("\n", lines));
                text.AutoSize = true;
                if (lines.Count == 0) Ui.SetRole(text, TextRole.Muted);
                string stateId = state;
                ThemedButton edit = Ui.Quiet(L.T("Edit in Enemy AI"), (_, _) => context.OpenAiState?.Invoke(ai, stateId, "summons"));
                edit.Compact = true;
                edit.Tip = L.F("Opens \"{0}\" in the Enemy AI tab on the state {1}, with its Summons section open.", ai, stateId);
                edit.Enabled = context.OpenAiState != null;
                AddSummonRow(name, text, edit);
            }
        }
        summonsTable.ResumeLayout(true);
    }

    private void AddSummonRow(Label state, Label lines, Control? button)
    {
        int row = summonsTable.RowCount;
        summonsTable.RowCount = row + 1;
        summonsTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        state.Margin = new Padding(0, 6, 16, 4);
        lines.Margin = new Padding(0, 6, 8, 4);
        summonsTable.Controls.Add(state, 0, row);
        summonsTable.Controls.Add(lines, 1, row);
        if (button == null) return;
        button.Margin = new Padding(0, 2, 0, 2);
        button.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        summonsTable.Controls.Add(button, 2, row);
    }
}
