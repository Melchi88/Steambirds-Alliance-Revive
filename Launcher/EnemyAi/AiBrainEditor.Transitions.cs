using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The Transitions section: the ways out of the state, in the order they are checked, and the card of the selected one (where it
// goes, and the conditions that must all be true).
internal sealed partial class AiBrainEditor
{
    private CollapsibleSection transitionsSection = null!;
    private ListEditor transitions = null!;
    private Label wayOutTitle = null!;
    private JsonForm toForm = null!;
    private ListEditor conditions = null!;
    private JsonForm conditionForm = null!;
    private Label conditionHelp = null!;
    private ListEditor options = null!;
    private JsonForm optionForm = null!;
    private Control transitionCard = null!;

    private void BuildTransitionsSection()
    {
        transitionsSection = Section(sections, L.T("Transitions"), "ai.section.transitions");
        transitionsSection.Add(Hint(L.T("Checked in order, every moment. The first transition whose conditions are all true changes the state.")));

        transitions = new ListEditor(() => AiFields.NewTransition(DefaultTarget()), AiFields.DescribeTransition, 130, addText: "Add a way out");
        transitions.SelectionChanged += OnTransitionSelected;
        transitions.Edited += () =>
        {
            statesList.RefreshText();
            UpdateSummaries();
            Changed();
        };
        transitions.Dock = DockStyle.None;
        transitionsSection.Add(transitions);

        wayOutTitle = Ui.Bold("");
        wayOutTitle.Margin = new Padding(3, 4, 3, 2);
        toForm = SectionForm(AiFields.Transition(StateIds), _ =>
        {
            transitions.RefreshText();
            statesList.RefreshText();
            Changed();
        });
        Label randomTitle = Ui.Bold(L.T("Random way out (optional)"));
        randomTitle.Margin = new Padding(3, 8, 3, 2);
        Label randomHelp = Hint(L.T("List the states to pick from: when the conditions below are true the unit goes to one of them, each in proportion to its weight (4 and 1 = four times in five). With a state listed here, Go to state is not read."));
        options = new ListEditor(() => AiFields.NewOption(DefaultTarget()), AiFields.DescribeOption, 70, addText: "Add a state to pick from");
        options.Edited += () =>
        {
            toForm.RefreshValues();
            transitions.RefreshText();
            statesList.RefreshText();
            UpdateSummaries();
            Changed();
        };
        options.SelectionChanged += option => optionForm.Bind(option);
        optionForm = SectionForm(AiFields.TransitionOption(StateIds), _ =>
        {
            options.RefreshText();
            transitions.RefreshText();
            statesList.RefreshText();
            Changed();
        });
        Label whenTitle = Ui.Bold(L.T("When all of these are true"));
        whenTitle.Margin = new Padding(3, 8, 3, 2);
        conditions = new ListEditor(AiFields.NewCondition, AiFields.DescribeCondition, 120, addText: "Add a condition");
        conditions.Edited += () =>
        {
            transitions.RefreshText();
            Changed();
        };
        conditions.SelectionChanged += condition =>
        {
            conditionForm.Bind(condition);
            ShowConditionHelp();
        };
        conditionForm = SectionForm(AiFields.Condition(), _ =>
        {
            conditions.RefreshText();
            transitions.RefreshText();
            ShowConditionHelp();
            Changed();
        });
        conditionHelp = Hint("");

        // The card of the selected transition: a frame around what belongs to it.
        Panel card = Stack(wayOutTitle, toForm, randomTitle, randomHelp, options, optionForm, whenTitle, conditions, conditionForm, conditionHelp);
        card.Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(4), LogicalToDeviceUnits(8), LogicalToDeviceUnits(6));
        card.Margin = new Padding(0, LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(4));
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.P.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        transitionCard = card;
        transitionsSection.Add(card);
    }

    private void BindTransitions()
    {
        transitions.Bind(Json.ArrOrNull(state, "transitions"), state == null ? null : () => Json.Arr(state!, "transitions"));
    }

    private void RefreshTransitions()
    {
        toForm.RefreshValues();
        transitions.RefreshText();
    }

    private string DefaultTarget()
    {
        List<string> ids = StateIds().ToList();
        return ids.FirstOrDefault(i => i != stateId) ?? stateId;
    }

    private void OnTransitionSelected(JsonObject? transition)
    {
        toForm.Bind(transition);
        conditions.Bind(Json.ArrOrNull(transition, "when"), transition == null ? null : () => Json.Arr(transition, "when"));
        options.Bind(Json.ArrOrNull(transition, "options"), transition == null ? null : () => Json.Arr(transition, "options"));
        transitionCard.Visible = transition != null;
        wayOutTitle.Text = transition == null ? "" : L.F("Way out {0}", transitions.SelectedIndex + 1);
    }

    private void ShowConditionHelp()
    {
        string type = Json.Str(conditions.Current, "type");
        AiOption? option = AiCatalog.ConditionTypes.FirstOrDefault(o => o.Id == type);
        conditionHelp.Text = option == null ? "" : L.T(option.Help);
        conditionHelp.Visible = conditionHelp.Text.Length > 0;
    }
}
