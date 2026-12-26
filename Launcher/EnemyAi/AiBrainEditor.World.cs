using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The "Markers, variables and words" section: the actions of a state (Shared\EnemyAi\AiModels.World.cs). One line per action, in the
// order they happen when the state starts (or after their delay); each line is edited with a form that shows only the fields its action
// reads. Nothing here is needed by an AI that does not use markers, variables or words.
internal sealed partial class AiBrainEditor
{
    private CollapsibleSection worldSection = null!;
    private ListEditor actionLines = null!;
    private JsonForm actionForm = null!;
    private JsonObject? actionLine;

    private void BuildWorldSection()
    {
        worldSection = Section(sections, L.T("Markers, variables and words"), "ai.section.world", open: false);
        worldSection.Add(Hint(L.T("What the state does besides moving and shooting, one line each, in this order: set or remove a marker, change a variable, tell other units a word, remove the units it summoned. Other states read them with the conditions Marker closer than, Variable is below, Heard a word and the move Fly to a marker. An action with a delay runs that many seconds after the state starts.")));
        actionLines = new ListEditor(AiFields.NewAction, AiFields.DescribeAction, 120, addText: "Add an action");
        actionLines.SelectionChanged += line =>
        {
            actionLine = line;
            actionForm.Bind(line);
        };
        actionLines.Edited += OnActionLinesEdited;
        actionForm = SectionForm(AiFields.ActionLine(), _ => OnActionField());
        worldSection.Add(Stack(actionLines, actionForm));
    }

    private void BindWorld(int select = -1)
    {
        actionLines.Bind(Json.ArrOrNull(state, "actions"), () => Json.Arr(state!, "actions"), select);
        worldSection.Summary = AiFields.SummaryOfActions(state ?? new JsonObject());
    }

    private void OnActionLinesEdited()
    {
        // The last action deleted: the state has an empty list, which the file does not need.
        if (state != null && Json.ArrOrNull(state, "actions") is { Count: 0 }) state.Remove("actions");
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    private void OnActionField()
    {
        if (actionLine != null) AiFields.NormalizeAction(actionLine);
        actionLines.RefreshText();
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }
}
