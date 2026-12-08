using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// One member of the formation: who, which unit, and where it sits. The fields are in four sections: Piece (id, unit, AI, role),
// Born and place, Position (the fields the place reads) and On the points (only for place points). A field of Position or On the
// points that the current place does not read is hidden or gray, as Settings > General > Editors (and the View menu) say.
internal sealed class MemberEditor : UserControl
{
    private readonly UnitTreeBox unit = new UnitTreeBox(UnitPickKind.GameUnit);
    private readonly ThemedComboBox ai;
    private readonly ThemedTextBox id = new ThemedTextBox();
    private readonly ThemedTextBox role = new ThemedTextBox();
    private readonly ThemedComboBox born;
    private readonly ThemedComboBox kind;
    private readonly ThemedComboBox motion;
    private readonly NumberBox x = FormationFields.Number(0, -40, 40, 0.5m);
    private readonly NumberBox y = FormationFields.Number(-4, -40, 40, 0.5m);
    private readonly NumberBox radius = FormationFields.Number(8, 0, 40, 0.5m);
    private readonly NumberBox spin = FormationFields.Number(0, -1440, 1440, 0.5m);
    private readonly NumberBox angle = FormationFields.Number(0, -360, 360, 1);
    private readonly NumberBox count = FormationFields.Number(1, 1, 30, 1);
    private readonly NumberBox distance = FormationFields.Number(1.7m, 0.4m, 40m, 0.1m);
    private readonly ThemedTextBox point = new ThemedTextBox();
    private readonly NumberBox pause = FormationFields.Number(0, 0, 20, 0.5m);
    private readonly NumberBox speed = FormationFields.Number(4, 0, 40, 0.5m);
    private readonly NumberBox orbit = FormationFields.Number(0, 0, 40, 0.5m);
    private readonly SectionStack sections;
    private readonly CollapsibleSection pieceSection;
    private readonly CollapsibleSection bornSection;
    private readonly CollapsibleSection positionSection;
    private readonly CollapsibleSection pointsSection;
    // The number fields of Position, with their captions: the summary of the section names the ones the place reads.
    private readonly List<(NumberBox Box, string Label)> positionFields;
    private FormationMember? member;
    private bool filling;
    // Shown in Distance while the member still inherits the formation Spacing (place distance 0).
    private float chainSpacing = 1.7f;
    private bool distanceEdited;

    // openAi: jumps to the Enemy AI tab on that AI file (null = no tab to jump to).
    private readonly Action<string>? openAi;
    private readonly ThemedButton openAiButton;

    public MemberEditor(ToolTip tip, Action<string>? openAi = null)
    {
        this.openAi = openAi;
        openAiButton = Ui.Button(L.T("Open in Enemy AI"), (_, _) => OpenAi());
        Dock = DockStyle.Fill;
        ai = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        born = FormationFields.Choices(
            new FormationFields.NamedChoice("birth", "With the leader", "Born together with the leader, when the formation is created."),
            new FormationFields.NamedChoice("summoned", "When the leader's AI summons it", "Not born with the leader. A summon line of the leader's AI with the place member:<this id> creates it (the Summons section of a state in the Enemy AI tab; the Phase summons tab lists them), and from then on it is a piece of the formation: placed by its place, shielded and killed by the links. Count is how many places it has."));
        kind = FormationFields.Choices(
            new FormationFields.NamedChoice("chain", "Behind along the path", "Each copy follows the path the leader already flew. Distance is the gap to the piece in front (0 uses Spacing of the Leader and settings tab). Turning the leader does not swing it sideways."),
            new FormationFields.NamedChoice("slot", "Bolted to an offset", "Stuck at x (right of the leader) and y (in front; negative is behind), and it turns with the leader. A sudden 90 degree turn moves it there instantly."),
            new FormationFields.NamedChoice("follow", "Flies to an offset", "The destination is the same x and y. The piece flies toward an area around that point and may stop to settle there, so a moving point does not make it loop past and come all the way around. A sudden turn does not teleport it. The Sergeant Pup pods do this."),
            new FormationFields.NamedChoice("ring", "Circle around the leader", "Count copies stand on a circle around the leader. Radius is the size, Angle is where the first sits, and Spin turns the circle (degrees per second)."),
            new FormationFields.NamedChoice("points", "Walks the points", "Uses the points of this formation. Motion chooses patrol, stay, fly to one, or orbit. A point's x is to the right of the leader and y is in front."),
            new FormationFields.NamedChoice("free", "Flies on its own", "Born near the leader, then its own AI flies it. The formation does not hold it. Only Count matters."));
        motion = FormationFields.Choices(
            new FormationFields.NamedChoice("patrol", "Patrol every point", "Walks from point to point at Speed, waits Pause seconds while it turns (Spin; 0 means 90 degrees per second), then takes the next edge."),
            new FormationFields.NamedChoice("fixed", "Stay on one point", "Stays on the point named in Point and does not walk the polygon. An empty Point uses this copy's number."),
            new FormationFields.NamedChoice("toward", "Fly to one point", "Flies in a straight line to that point at Speed, then stays there."),
            new FormationFields.NamedChoice("orbit", "Circle one point", "Orbits that point. Orbit radius is the size of the circle (0 means 2). Spin is degrees per second (0 means 40)."));

        void Tip(Control box, string text) => tip.SetToolTip(box, L.T(text));
        Tip(id, "Name links use for this piece. It stays on even before a unit is chosen.");
        Tip(unit, "The game unit that is born. The list is the same as the Enemy AI unit picker. With no unit, this member is not spawned and the other fields stay gray.");
        Tip(ai, "AI file this piece runs. The list is the AIs made for this unit, then the generic ones. Empty uses the AI of the unit.");
        Tip(openAiButton, "Opens the AI of this piece in the Enemy AI tab. With no AI picked it opens the one the server gives a piece without one (world_formation_turret).");
        Tip(role, "A name a link or a summonsAtMost condition can filter on, for example pod or outer.");
        Tip(kind, "Where this piece sits. chain follows behind and uses Count and Distance (0 uses Spacing of the Leader and settings tab). slot is bolted to x and y. follow uses the same x and y, but the piece flies toward an area around that point and may stop there. ring uses Count, Radius, Spin and Angle. points uses the polygon. free only uses Count.");
        Tip(count, "How many copies of this member are born. Used by chain, ring, free, and by points when Point is empty (each copy starts at the next vertex). A slot ignores it: the copies would sit on the same spot.");
        Tip(distance, "How far this piece sits behind the one in front, in map units. Each copy of Count uses this same gap. Until you set it, the chain uses Spacing of the Leader and settings tab. Only place chain reads this.");
        Tip(x, "Map units to the right of the leader. A slot is bolted there. follow flies toward an area around that point and may stop to settle there.");
        Tip(y, "Map units in front of the leader. Negative is behind. A slot is bolted there. follow flies toward an area around that point and may stop to settle there.");
        Tip(radius, "Size of the circle, in map units. Only a ring reads this.");
        Tip(spin, "Degrees per second. A ring spins the circle. On points, patrol uses it as the turn at a vertex (0 = 90) and orbit uses it as the spin (0 = 40).");
        Tip(angle, "Where the first piece of a ring sits, in degrees. The others are spaced evenly. Only a ring reads this.");
        Tip(motion, "Only for place points. patrol walks vertex to vertex. fixed stays on a point. toward flies to a point. orbit circles a point.");
        Tip(point, "Id of one point of this formation. Empty uses this copy's index, so Count can spread the copies. A named point puts every copy on that point.");
        Tip(pause, "Seconds the piece stands still at a vertex while it turns. Only points with motion patrol. 0 does not wait.");
        Tip(speed, "Map units per second along an edge or toward a point. Only points with motion patrol or toward. 0 uses 4.");
        Tip(orbit, "Radius of the circle around the point, in map units. Only points with motion orbit. 0 uses 2.");

        sections = new SectionStack();

        pieceSection = Section(L.T("Piece"), "formation.section.piece");
        TableLayoutPanel pieceGrid = Grid(pieceSection);
        FormationFields.Add(pieceGrid, L.T("Id"), id);
        FormationFields.Add(pieceGrid, L.T("Unit"), unit);
        FormationFields.Add(pieceGrid, L.T("AI"), FormationFields.Beside(ai, openAiButton));
        FormationFields.Add(pieceGrid, L.T("Role"), role);

        bornSection = Section(L.T("Born and place"), "formation.section.born");
        TableLayoutPanel bornGrid = Grid(bornSection);
        FormationFields.Add(bornGrid, L.T("Born"), FormationFields.Stack(born, tip));
        FormationFields.Add(bornGrid, L.T("Place"), FormationFields.Stack(kind, tip));

        positionSection = Section(L.T("Position"), "formation.section.position");
        TableLayoutPanel positionGrid = Grid(positionSection);
        positionFields = new List<(NumberBox, string)>
        {
            (count, L.T("Count")), (distance, L.T("Distance")), (x, "x"), (y, "y"), (radius, L.T("Radius")), (spin, L.T("Spin")), (angle, L.T("Angle"))
        };
        foreach ((NumberBox box, string label) in positionFields) FormationFields.Add(positionGrid, label, box, false);

        pointsSection = Section(L.T("On the points"), "formation.section.points");
        TableLayoutPanel pointsGrid = Grid(pointsSection);
        FormationFields.Add(pointsGrid, L.T("Motion"), FormationFields.Stack(motion, tip));
        FormationFields.Add(pointsGrid, L.T("Point"), point);
        FormationFields.Add(pointsGrid, L.T("Pause (s)"), pause, false);
        FormationFields.Add(pointsGrid, L.T("Speed"), speed, false);
        FormationFields.Add(pointsGrid, L.T("Orbit radius"), orbit, false);
        Controls.Add(sections);

        id.TextChanged += (_, _) => Push();
        unit.ValueChanged += () =>
        {
            if (filling) return;
            filling = true;
            AiFill.Apply(ai, unit.Value, AiFill.Id(ai));
            filling = false;
            ApplyKind();
            Push();
        };
        ai.SelectedIndexChanged += (_, _) => Push();
        role.TextChanged += (_, _) => Push();
        point.TextChanged += (_, _) => { ApplyKind(); Push(); };
        born.SelectedIndexChanged += (_, _) => { ApplyKind(); Push(); };
        kind.SelectedIndexChanged += (_, _) => { ApplyKind(); Push(); };
        motion.SelectedIndexChanged += (_, _) => { ApplyKind(); Push(); };
        foreach (NumberBox box in new[] { x, y, radius, spin, angle, count, pause, speed, orbit })
            box.ValueChanged += (_, _) => Push();
        distance.ValueChanged += (_, _) =>
        {
            if (!filling) distanceEdited = true;
            Push();
        };
        EditorPrefs.HideUnreadFieldsChanged += ApplyKind;
        Show(null);
    }

    public event Action? Changed;

    protected override void Dispose(bool disposing)
    {
        if (disposing) EditorPrefs.HideUnreadFieldsChanged -= ApplyKind;
        base.Dispose(disposing);
    }

    private CollapsibleSection Section(string title, string memoryKey)
    {
        var section = new CollapsibleSection(title) { MemoryKey = memoryKey };
        sections.Add(section);
        return section;
    }

    private static TableLayoutPanel Grid(CollapsibleSection section)
    {
        TableLayoutPanel grid = FormationFields.Grid();
        grid.Dock = DockStyle.None;
        grid.Padding = new Padding(0, 0, 0, 4);
        section.Add(grid);
        return grid;
    }

    // The gap a chain member shows while its own distance is still 0.
    public void SetChainSpacing(float spacing)
    {
        chainSpacing = Math.Clamp(spacing <= 0.05f ? 1.7f : spacing, 0.4f, 30f);
    }

    // Spacing on the Leader and settings tab changed. A member that has not set Distance follows it.
    public void ApplyChainSpacing(float spacing)
    {
        SetChainSpacing(spacing);
        if (filling || member?.Place == null || distanceEdited || member.Place.Distance > 0.05f) return;
        filling = true;
        FormationFields.SetNumber(distance, chainSpacing);
        filling = false;
        UpdateSummaries();
    }

    public void Show(FormationMember? next)
    {
        member = next;
        filling = true;
        distanceEdited = false;
        bool on = next != null;
        Enabled = on;
        FormationPlace place = next?.Place ?? new FormationPlace();
        id.Text = next?.Id ?? "";
        unit.Value = next?.Unit ?? "";
        AiFill.Apply(ai, next?.Unit ?? "", next?.Ai ?? "");
        role.Text = next?.Role ?? "";
        FormationFields.SelectId(born, next?.Summoned == true ? "summoned" : "birth");
        FormationFields.SelectId(kind, place.Kind.Length == 0 ? "slot" : place.Kind);
        FormationFields.SelectId(motion, place.Motion.Length == 0 ? "patrol" : place.Motion);
        FormationFields.SetNumber(x, place.X);
        FormationFields.SetNumber(y, place.Y);
        FormationFields.SetNumber(radius, place.Radius);
        FormationFields.SetNumber(spin, place.Spin);
        FormationFields.SetNumber(angle, place.Angle);
        FormationFields.SetNumber(count, place.Count <= 0 ? 1 : place.Count);
        FormationFields.SetNumber(distance, place.Distance > 0.05f ? place.Distance : chainSpacing);
        point.Text = place.Point;
        FormationFields.SetNumber(pause, place.Pause);
        FormationFields.SetNumber(speed, place.Speed <= 0f ? 4f : place.Speed);
        FormationFields.SetNumber(orbit, place.OrbitRadius);
        filling = false;
        ApplyKind();
    }

    private void OpenAi()
    {
        if (member == null || openAi == null) return;
        string id = AiFill.Id(ai);
        openAi(id.Length > 0 ? id : FormationFields.DefaultMemberAi);
    }

    private string PlaceId()
    {
        string place = FormationFields.IdOf(kind);
        return place.Length == 0 ? "slot" : place;
    }

    private string MotionId()
    {
        string move = FormationFields.IdOf(motion);
        return move.Length == 0 ? "patrol" : move;
    }

    // Which fields the place (and on the points, the motion) reads: those are on, the others gray or hidden.
    private bool Reads(Control box)
    {
        string place = PlaceId();
        string move = MotionId();
        bool points = place == "points";
        bool namedPoint = point.Text.Trim().Length > 0;
        if (box == count) return place is "chain" or "ring" or "free" || (points && !namedPoint);
        if (box == distance) return place == "chain";
        if (box == x || box == y) return place is "slot" or "follow";
        if (box == radius || box == angle) return place == "ring";
        if (box == spin) return place == "ring" || (points && move is "patrol" or "orbit");
        if (box == motion || box == point) return points;
        if (box == pause) return points && move == "patrol";
        if (box == speed) return points && move is "patrol" or "toward";
        if (box == orbit) return points && move == "orbit";
        return true;
    }

    private void ApplyKind()
    {
        bool on = Enabled && member != null;
        bool hasUnit = on && unit.Value.Length > 0;
        bool hide = EditorPrefs.HideUnreadFields;
        openAiButton.Enabled = hasUnit && openAi != null;
        sections.BeginUpdate();
        FormationFields.SetLive(id, on);
        FormationFields.SetLive(unit, on);
        FormationFields.SetLive(ai, hasUnit);
        FormationFields.SetLive(role, hasUnit);
        FormationFields.SetLive(born, hasUnit);
        FormationFields.SetLive(kind, hasUnit);
        bool anyPosition = false;
        foreach (Control box in new Control[] { count, distance, x, y, radius, spin, angle })
            anyPosition |= Field(box);
        bool anyPoints = false;
        foreach (Control box in new Control[] { motion, point, pause, speed, orbit })
            anyPoints |= Field(box);
        // A section whose every field is hidden goes away too.
        positionSection.Visible = !hide || anyPosition;
        pointsSection.Visible = !hide || anyPoints;
        sections.EndUpdate();
        UpdateSummaries();

        bool Field(Control box)
        {
            bool read = Reads(box);
            FormationFields.SetLive(box, hasUnit && read);
            FormationFields.SetShown(box, !hide || read);
            return read;
        }
    }

    // The gray line after each title: what the section holds, so a closed section still says it.
    private void UpdateSummaries()
    {
        if (member == null)
        {
            pieceSection.Summary = bornSection.Summary = positionSection.Summary = pointsSection.Summary = "";
            pieceSection.SummaryRole = TextRole.Normal;
            return;
        }
        string unitName = unit.Value;
        pieceSection.Summary = unitName.Length == 0
            ? L.T("no unit: this piece is not spawned")
            : string.Join(" · ", new[] { id.Text.Trim(), unitName, AiFill.Id(ai) }.Where(s => s.Length > 0));
        pieceSection.SummaryRole = unitName.Length == 0 ? TextRole.Warn : TextRole.Normal;
        bornSection.Summary = born.Text + " · " + kind.Text;
        positionSection.Summary = string.Join("   ", positionFields.Where(f => Reads(f.Box)).Select(f => f.Label + " " + FormationFields.Short(f.Box)));
        pointsSection.Summary = PlaceId() != "points"
            ? L.T("only read when the place walks the points")
            : motion.Text + (point.Text.Trim().Length > 0 ? " · " + point.Text.Trim() : "");
    }

    private void Push()
    {
        if (filling || member == null) return;
        string nextId = id.Text.Trim();
        if (nextId.Length > 0) member.Id = nextId;
        member.Unit = unit.Value;
        member.Ai = AiFill.Id(ai);
        member.Role = role.Text.Trim();
        member.Summoned = FormationFields.IdOf(born) == "summoned";
        member.Place ??= new FormationPlace();
        member.Place.Kind = FormationFields.IdOf(kind);
        if (member.Place.Kind.Length == 0) member.Place.Kind = "slot";
        member.Place.X = (float)x.Value;
        member.Place.Y = (float)y.Value;
        member.Place.Radius = (float)radius.Value;
        member.Place.Spin = (float)spin.Value;
        member.Place.Angle = (float)angle.Value;
        member.Place.Count = (int)count.Value;
        // 0 in the file means "use Spacing". Writing the number shown for that would freeze the gap.
        if (distanceEdited || member.Place.Distance > 0.05f)
            member.Place.Distance = (float)distance.Value;
        // Kept even while the fields are gray, so changing Place back still has them. The motion code ignores
        // the ones the current place does not read.
        member.Place.Motion = FormationFields.IdOf(motion);
        if (member.Place.Motion.Length == 0) member.Place.Motion = "patrol";
        member.Place.Point = point.Text.Trim();
        member.Place.Pause = (float)pause.Value;
        member.Place.Speed = (float)speed.Value;
        member.Place.OrbitRadius = (float)orbit.Value;
        UpdateSummaries();
        Changed?.Invoke();
    }
}
