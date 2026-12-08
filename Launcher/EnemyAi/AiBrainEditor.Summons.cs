using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The Summons section: the summon lines of a state. A state with one line keeps it in its own "summon..." fields (the file does not
// change); "Add a line" moves that line into the state's "summons" list and adds a second one, so a state can call several kinds of
// unit. The lines of the list are edited one at a time, and each edit writes the line the way the Formation tab did.
internal sealed partial class AiBrainEditor
{
    private CollapsibleSection summonsSection = null!;
    private Panel singleSummons = null!;
    private ListToolbar singleToolbar = null!;
    private JsonForm singleForm = null!;
    private Panel listSummons = null!;
    private ListEditor summonLines = null!;
    private JsonForm lineForm = null!;
    private JsonObject? summonLine;

    private void BuildSummonsSection()
    {
        summonsSection = Section(sections, L.T("Summons"), "ai.section.summons");
        summonsSection.Add(Hint(L.T("What this state calls in, one line per kind of unit. The unit list is the same as the unit picker. Role and place include what the formation files use; a place can be a point of a formation, or a summoned piece of this AI's formation (member:<id>). What happens to the summons when the unit dies is on the Whole AI page.")));

        singleToolbar = new ListToolbar("Add a line") { ShowMove = false, ShowDuplicate = false };
        singleToolbar.DeleteButton.Visible = false;
        singleToolbar.AddButton.Tip = L.T("Adds a second line, so this state can call another kind of unit too.");
        singleToolbar.AddButton.Click += (_, _) => AddSummonLine();
        singleForm = SectionForm(AiFields.Summons(() => Json.Str(state, "summon"), FormationOfAi), _ => StatePartEdited());
        singleSummons = Stack(singleToolbar, singleForm);
        summonsSection.Add(singleSummons);

        summonLines = new ListEditor(() => AiFields.NewSummonLine(FormationOfAi()), AiFields.DescribeSummonLine, 140, addText: "Add a line");
        summonLines.SelectionChanged += line =>
        {
            summonLine = line;
            lineForm.Bind(line);
        };
        summonLines.Edited += OnSummonLinesEdited;
        lineForm = SectionForm(AiFields.SummonLine(() => Json.Str(summonLine, "unit"), FormationOfAi), _ => OnSummonLineField());
        listSummons = Stack(summonLines, lineForm);
        summonsSection.Add(listSummons);
    }

    // A column of controls as one part of a section.
    private static Panel Stack(params Control[] controls)
    {
        var stack = new StackPanel();
        foreach (Control control in controls)
        {
            if (control.Dock == DockStyle.None || control is ListEditor)
            {
                control.Dock = DockStyle.None;
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            }
            stack.Controls.Add(control);
        }
        return stack;
    }

    private void BindSummons(int select = -1)
    {
        bool list = AiFields.HasSummonList(state);
        singleSummons.Visible = !list;
        listSummons.Visible = list;
        if (list)
        {
            singleForm.Bind(null);
            summonLines.Bind(Json.ArrOrNull(state, "summons"), null, select);
        }
        else
        {
            summonLines.Unbind();
            singleForm.Bind(state);
        }
        singleToolbar.AddButton.Enabled = state != null;
    }

    // "Add a line" on a state with one line (or none): the line moves into the "summons" list and a new line is added after it.
    private void AddSummonLine()
    {
        if (state == null) return;
        JsonArray lines = AiFields.EnsureSummonList(state);
        lines.Add(AiFields.NewSummonLine(FormationOfAi()));
        BindSummons(lines.Count - 1);
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    private void OnSummonLinesEdited()
    {
        // The last line deleted: the state has no summons, and the section shows the single line again.
        if (!AiFields.HasSummonList(state)) BindSummons();
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    private void OnSummonLineField()
    {
        if (summonLine != null) AiFields.NormalizeSummonLine(summonLine);
        summonLines.RefreshText();
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }
}
