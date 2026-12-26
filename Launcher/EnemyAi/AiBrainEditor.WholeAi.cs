using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The Whole AI page: what belongs to the AI whatever the state. About (author, description, the units it is made for, the first
// state, the formation it brings), The unit (first shot, life span, room clear) and When it dies (the units it leaves on the spot,
// and what happens to its summons).
internal sealed partial class AiBrainEditor
{
    private JsonForm info = null!;
    private JsonForm unitForm = null!;
    private ListEditor deathList = null!;
    private JsonForm deathForm = null!;
    private JsonForm aiSummonsForm = null!;
    private JsonObject? deathLine;
    private CollapsibleSection aboutSection = null!;
    private CollapsibleSection unitSection = null!;
    private CollapsibleSection deathSection = null!;

    private void BuildWholePage()
    {
        var page = new SectionStack();

        aboutSection = Section(page, L.T("About"), "ai.section.about");
        info = SectionForm(AiFields.BrainInfo(StateIds, FormationIds), spec =>
        {
            if (spec.Key == "formation") formations = null;
            statesList.RefreshText();
            UpdateSummaries();
            UpdateWholeSummaries();
            Changed();
        });
        aboutSection.Add(info);

        unitSection = Section(page, L.T("The unit"), "ai.section.unit");
        unitSection.Add(Hint(L.T("These belong to the whole AI, whatever the state, and work in every map: a map does not have to set them on its unit type. An empty or off field keeps the unit type's own setting.")));
        unitForm = SectionForm(AiFields.UnitOfTheAi(), _ =>
        {
            UpdateWholeSummaries();
            Changed();
        });
        unitSection.Add(unitForm);

        deathSection = Section(page, L.T("When it dies"), "ai.section.death");
        deathSection.Add(Hint(L.T("Each line is a unit created where this one dies: shot down, blown up, out of time (Lives only) or killed with its leader; not when it only vanishes (a room reset). The Bomb Factory's ring of bullets is the invisible bombbarrelboom left here, with an AI that stands still, shoots at once and lives a moment. If the map's unit type also has When it dies > Leaves, both appear.")));
        deathList = new ListEditor(AiFields.NewDeathSummon, AiFields.DescribeDeathSummon, 120, addText: "Add a line") { Dock = DockStyle.None };
        deathForm = SectionForm(AiFields.DeathSummon(() => Json.Str(deathLine, "unit")), _ =>
        {
            deathList.RefreshText();
            UpdateWholeSummaries();
            Changed();
        });
        deathList.SelectionChanged += line =>
        {
            deathLine = line;
            deathForm.Bind(line);
        };
        deathList.Edited += () =>
        {
            UpdateWholeSummaries();
            Changed();
        };
        deathSection.Add(deathList);
        deathSection.Add(deathForm);
        aiSummonsForm = SectionForm(AiFields.SummonsOfTheAi(StateIds), _ =>
        {
            UpdateWholeSummaries();
            Changed();
        });
        deathSection.Add(aiSummonsForm);

        wholePage.Controls.Add(page);
    }

    private void BindWholeAi()
    {
        if (doc == null) return;
        info.Bind(doc.Root);
        unitForm.Bind(doc.Root);
        aiSummonsForm.Bind(doc.Root);
        deathList.Bind(Json.ArrOrNull(doc.Root, "deathSummons"), () => Json.Arr(doc.Root, "deathSummons"));
        UpdateWholeSummaries();
    }

    private void UpdateWholeSummaries()
    {
        if (doc == null) return;
        JsonObject root = doc.Root;
        var about = new List<string>();
        string initial = Json.Str(root, "initial");
        if (initial.Length > 0) about.Add(L.F("first state {0}", initial));
        List<string> units = Json.Strings(root["units"]).ToList();
        if (units.Count > 0) about.Add(L.F("made for {0}", string.Join(", ", units)));
        if (Json.Str(root, "formation").Length > 0) about.Add(L.F("formation {0}", Json.Str(root, "formation")));
        aboutSection.Summary = string.Join(" · ", about);

        var unit = new List<string>();
        if (root["firstShotDelay"] != null) unit.Add(L.F("first shot after {0} s", Json.Num(root, "firstShotDelay").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
        if (Json.Num(root, "durationSeconds") > 0) unit.Add(L.F("lives {0} s", Json.Num(root, "durationSeconds").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
        if (Json.Str(root, "loopEffect").Length > 0) unit.Add(L.F("repeats {0}", Json.Str(root, "loopEffect")));
        if (Json.Bool(root, "excludeFromRoomClear")) unit.Add(L.T("does not count to clear the room"));
        if (Json.Num(root, "homeLimit") > 0) unit.Add(L.F("stays within {0} of home", Json.Num(root, "homeLimit").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
        int ladder = Json.ArrOrNull(Json.ObjOrNull(root, "crowdResistance"), "steps")?.Count ?? 0;
        if (ladder > 0) unit.Add(L.F("resistance ladder of {0} steps", ladder));
        unitSection.Summary = unit.Count == 0 ? L.T("as the unit type says") : string.Join(" · ", unit);

        // A line with no unit leaves nothing; one kind of unit is named, more are counted.
        List<JsonObject> leaves = Json.Objects(Json.ArrOrNull(root, "deathSummons")).Where(l => Json.Str(l, "unit").Length > 0).ToList();
        var death = new List<string>
        {
            leaves.Count == 0 ? L.T("leaves nothing")
            : leaves.Count == 1 ? L.F("leaves {0} x {1}", Json.Int(leaves[0], "count", 1), Json.Str(leaves[0], "unit"))
            : L.F("leaves {0} kinds of unit", leaves.Count)
        };
        if (Json.Str(root, "downedState").Length > 0) death.Insert(0, L.F("shot down: goes to {0}", Json.Str(root, "downedState")));
        List<int> deathGuns = Json.Ints(root["deathGuns"]).ToList();
        if (deathGuns.Count > 0) death.Add(L.F("fires guns {0}", string.Join(" ", deathGuns.Select(g => "#" + g))));
        if (Json.Str(root, "deathBark").Length > 0) death.Add(L.F("says {0}", Json.Str(root, "deathBark")));
        if (Json.Bool(root, "killSummonsOnDeath")) death.Add(L.T("kills its summons"));
        if (Json.Bool(root, "explodeOnDespawn")) death.Add(L.T("blows up when sent away"));
        deathSection.Summary = string.Join(" · ", death);
    }

    // Shows the Whole AI page and opens one of its sections ("about", "unit", "death"): the problems list goes there.
    public void ShowWholeAi(string section)
    {
        if (pageSwitch.SelectedIndex != 1) pageSwitch.SelectedIndex = 1;
        CollapsibleSection? target = section switch
        {
            "about" => aboutSection,
            "unit" => unitSection,
            "death" => deathSection,
            _ => null
        };
        target?.Reveal();
    }
}
