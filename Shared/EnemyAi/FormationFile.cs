using System.Text.Json;
using System.Text.Json.Serialization;
using SteambirdsShared;

namespace SteambirdsAi;

// One formation (ai\formations\<id>.json): who is born with the leader, where each one sits, and the links between them
// (a shield that lasts while someone lives, a death that takes the rest, a minion whose health opens the next shield).
// Each piece still flies and shoots with its own AI. This file only says how they belong together.
// Reconstruction: the original servers had no file like this.
public sealed class FormationFile
{
    public int Format { get; set; } = 1;
    public string Id { get; set; } = "";

    // Folder inside ai\formations ("generic", "world", "dungeons/arena"). It is the path, not a field of the file.
    [JsonIgnore]
    public string Origin { get; set; } = "";

    // The file this formation was read from (empty for one that is not saved yet). Its name is the id, but a file renamed by hand
    // can be called anything: the launcher moves it to the file name of its id when it saves.
    [JsonIgnore]
    public string SourcePath { get; set; } = "";
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    // How it was made, whether it is finished and what it was made from (AiCredits).
    public string? MadeBy { get; set; }
    public bool? Ready { get; set; }
    public string? BasedOn { get; set; }
    // When true, a unit with this leader name always comes with the formation, whatever its AI is (the train, the Pup, the Five Star).
    // When false, only an AI, a map or a biome that names it brings it (the Ambassador body, the spirit-vessel example).
    public bool BindToUnit { get; set; } = true;
    public FormationWho Leader { get; set; } = new FormationWho();
    // Default gap of a chain, used when a member's place distance is 0 (a train car is about 1.2 units wide).
    public float Spacing { get; set; } = 1.7f;
    // Points around the leader (x to the right, y in front). A member with place "points" walks them, stays on one, or orbits one.
    public List<FormationPoint> Points { get; set; } = new List<FormationPoint>();
    public List<FormationMember> Members { get; set; } = new List<FormationMember>();
    public List<FormationLink> Links { get; set; } = new List<FormationLink>();

    // States: the formation as a whole goes through named phases, each with a length and a turn of its ring pieces (the Sweeper holds
    // still for ten seconds, then turns for four). Null or empty: the formation has no states and behaves as it always did.
    // Start is the id of the state it is born in (null or empty: the first one). See FormationClock.cs for how a state runs.
    public string? Start { get; set; }
    public List<FormationStateDef>? States { get; set; }

    public string LeaderAi => (Leader?.Ai ?? "").Trim();

    // The AI a piece runs when its member names none: the server and the simulator give it this one.
    public const string DefaultMemberAi = "world_formation_turret";

    [JsonIgnore]
    public bool HasStates => States != null && States.Any(s => s != null && !string.IsNullOrWhiteSpace(s.Id));

    // True when some piece is not born with the leader but created later by a summon line of the leader's AI ("member:<id>").
    [JsonIgnore]
    public bool HasSummoned => Members != null && Members.Any(m => m != null && m.Summoned && !string.IsNullOrWhiteSpace(m.Unit));

    // The pieces a link names that this formation does not have: "died" a member id that does not exist, "shield" a piece that is not
    // there... A member with a count has no piece of its own id: its pieces are "m1#1", "m1#2" and so on, so a link that says "m1"
    // never hears anything (the ghost train's pieces stayed alive when its leader fell). Link is the 0-based row of the link; Hint lists
    // the pieces the name was probably meant for ("m1#1, m1#2"), empty when there are none.
    public List<(int Link, string Name, string Hint)> UnknownLinkPieces()
    {
        var found = new List<(int, string, string)>();
        if (Links == null || Links.Count == 0) return found;
        var ids = new List<string> { "leader" };
        foreach (FormationSlot slot in Expand()) ids.Add(slot.Id);
        var known = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < Links.Count; i++)
        {
            FormationLink link = Links[i];
            if (link == null) continue;
            void Check(string? raw)
            {
                string name = (raw ?? "").Trim();
                if (name.Length == 0 || known.Contains(name)) return;
                if (name.Equals("next", StringComparison.OrdinalIgnoreCase) || name.Equals(FormationWhen.AnyPiece, StringComparison.OrdinalIgnoreCase)) return;
                if (name.StartsWith("role:", StringComparison.OrdinalIgnoreCase)) return;
                string hint = string.Join(", ", ids.Where(id => id.StartsWith(name + "#", StringComparison.OrdinalIgnoreCase)).Take(4));
                if (!found.Any(f => f.Item1 == i && f.Item2.Equals(name, StringComparison.OrdinalIgnoreCase))) found.Add((i, name, hint));
            }
            Check(link.When?.Died);
            Check(link.When?.Member);
            Check(link.WhileAlive);
            foreach (string name in link.WhileAnyAlive ?? new List<string>()) Check(name);
            foreach (string name in link.Shield ?? new List<string>()) Check(name);
            foreach (string name in link.To ?? new List<string>()) Check(name);
            string kind = (link.Do?.Kind ?? "").Trim().ToLowerInvariant();
            if (kind == "unshield" || kind == "heal") Check(link.Do?.Target);
        }
        return found;
    }

    // One entry per piece that is actually spawned (a ring member with count 5 becomes five slots).
    public List<FormationSlot> Expand()
    {
        var slots = new List<FormationSlot>();
        int chain = 0;
        float along = 0f;
        float spacing = Math.Clamp(Spacing <= 0f ? 1.7f : Spacing, 0.4f, 30f);
        int n = 0;
        foreach (FormationMember member in Members ?? new List<FormationMember>())
        {
            if (member == null || string.IsNullOrWhiteSpace(member.Unit)) continue;
            FormationPlace place = member.Place ?? new FormationPlace();
            string kind = (place.Kind ?? "slot").Trim().ToLowerInvariant();
            if (kind != "chain" && kind != "slot" && kind != "ring" && kind != "free" && kind != "points" && kind != "follow") kind = "slot";
            // slot has one place. A named point puts every copy on that same vertex, so count does not multiply it.
            bool usesCount = kind is "chain" or "ring" or "free"
                || (kind == "points" && string.IsNullOrWhiteSpace(place.Point));
            int count = usesCount ? Math.Clamp(place.Count <= 0 ? 1 : place.Count, 1, 30) : 1;
            string role = string.IsNullOrWhiteSpace(member.Role) ? (member.Id ?? "").Trim() : member.Role.Trim();
            if (role.Length == 0) role = (member.Unit ?? "").Trim();
            float step = place.Distance > 0.05f ? Math.Clamp(place.Distance, 0.4f, 40f) : spacing;
            for (int i = 0; i < count; i++)
            {
                n++;
                string id = (member.Id ?? "").Trim();
                if (id.Length == 0) id = "m" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (count > 1) id = id + "#" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                float chainDistance = 0f;
                int chainIndex = -1;
                if (kind == "chain")
                {
                    along += step;
                    chainDistance = along;
                    chainIndex = chain++;
                }
                slots.Add(new FormationSlot
                {
                    Id = id,
                    Unit = (member.Unit ?? "").Trim(),
                    Ai = (member.Ai ?? "").Trim(),
                    Role = role,
                    Summoned = member.Summoned,
                    Kind = kind,
                    ChainIndex = chainIndex,
                    ChainDistance = chainDistance,
                    X = place.X,
                    Y = place.Y,
                    Radius = place.Radius <= 0f ? 8f : place.Radius,
                    Spin = place.Spin,
                    Relative = place.Relative,
                    Angle = place.Angle + (count > 1 && kind != "points" ? 360f * i / count : 0f),
                    RingIndex = i,
                    RingCount = count,
                    Motion = (place.Motion ?? "").Trim().ToLowerInvariant(),
                    Point = (place.Point ?? "").Trim(),
                    Pause = place.Pause,
                    TravelSpeed = place.Speed,
                    OrbitRadius = place.OrbitRadius
                });
            }
        }
        return slots;
    }
}

public sealed class FormationWho
{
    public string Unit { get; set; } = "";
    public string Ai { get; set; } = "";
}

public sealed class FormationMember
{
    public string Id { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Ai { get; set; } = "";
    public string Role { get; set; } = "";
    // true = not born with the leader. It is created when a summon line of the leader's AI has the place "member:<id>", and then it is a
    // piece of the formation like any other: placed by its place, held by the links, found by its id and role. A piece with Count 12
    // has twelve places, filled one by one (and again after one dies) by the units that line summons.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Summoned { get; set; }
    public FormationPlace Place { get; set; } = new FormationPlace();
}

public sealed class FormationPlace
{
    // chain: behind the leader along the path it flew. distance is the gap to the piece in front (0 uses the formation spacing).
    // slot: bolted to x (right) and y (front); a sudden turn carries it.
    // follow: the same x and y, but the piece flies toward an area around that point and may stop to settle there
    // (a sudden turn does not teleport it, and a moving point does not make it loop all the way around).
    // ring: count pieces on a circle (radius, spin degrees per second, angle where the first sits).
    // points: use the formation's points. motion is patrol (vertex to vertex), fixed, toward or orbit.
    // free: born in the group and flies with its own AI (not glued).
    public string Kind { get; set; } = "slot";
    public float X { get; set; }
    public float Y { get; set; }
    public float Radius { get; set; } = 8f;
    public float Spin { get; set; }
    public float Angle { get; set; }
    public int Count { get; set; } = 1;
    // ring: the circle is held to the leader's heading. Angle counts from the front of the leader (0 = straight ahead, clockwise), the
    // circle turns when the leader turns, and the pieces face the way the leader faces. Off (the default): the angle is on the map and
    // the pieces face along the circle. A state's turn and spin (FormationStateDef) move the pieces of a ring either way.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Relative { get; set; }
    // chain: map units behind the piece in front. Each copy of count uses this same gap. 0 uses the formation spacing.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Distance { get; set; }
    // points: patrol, fixed, toward, orbit. Empty on a points place means patrol.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string Motion { get; set; } = "";
    // points: which point id (fixed, toward, orbit). Empty uses this piece's index.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string Point { get; set; } = "";
    // points patrol: seconds standing still at a vertex, turning.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Pause { get; set; }
    // points: units per second along an edge, toward a point, or around one.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Speed { get; set; }
    // points orbit: radius around the chosen point.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float OrbitRadius { get; set; }
}

public sealed class FormationPoint
{
    public string Id { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
}

// One phase of the formation (FormationFile.States). While it lasts the pieces of every ring advance by Turn degrees around the leader
// and every glued piece turns by Spin degrees on itself, spread over Duration. When Duration is over the formation goes to Next.
public sealed class FormationStateDef
{
    public string Id { get; set; } = "";
    // Seconds the state lasts. 0: it has no end of its own, it stays until a link with the action "state" sends the formation elsewhere.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Duration { get; set; }
    // The state that follows when Duration is over. Empty: the next one in the list (the last one goes back to the first).
    public string? Next { get; set; }
    // Degrees every ring piece advances around the leader during the state (clockwise when positive). The advance is kept when the state
    // ends: the next state starts from where this one left the ring. 420 is one lap and 60 degrees more.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Turn { get; set; }
    // Degrees each glued piece turns on itself during the state, on top of the way it faces. 360 is a full turn and leaves it facing as before.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Spin { get; set; }
    // Map units the ring pieces move away from the leader during the state (negative: closer), by role. "*" is every ring piece.
    // Kept when the state ends, like Turn: the Ghost Ship's first skulls move out and a second ring grows from the middle of it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, float>? Push { get; set; }
    // false: Turn, Spin and Push go at a constant rate. true: they start and stop gently (the rate follows a smooth curve).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Ease { get; set; }
}

// shield: who is protected, and while whom. signal + to: who is told something for as long as the link holds. when + do: something
// that happens once (a death, a health line).
public sealed class FormationLink
{
    public List<string>? Shield { get; set; }
    // A word the pieces of To are told while the link holds (its states, and the While fields like a shield). Nothing else happens to
    // them: their AI reads it with the "signaled" condition and decides what to do (the Time Ghost tells its numbers when to fire).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Signal { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? To { get; set; }
    public string? WhileAlive { get; set; }
    public List<string>? WhileAnyAlive { get; set; }
    // Any living piece with this role keeps the shield up.
    public string? WhileRole { get; set; }
    public string? Effect { get; set; }
    public FormationWhen? When { get; set; }
    [JsonConverter(typeof(FormationDoConverter))]
    public FormationDo? Do { get; set; }
    // The link only counts while the formation is in one of these states (ids of FormationFile.States). Null or empty: in every state.
    public List<string>? InState { get; set; }
}

public sealed class FormationWhen
{
    // The id of a piece ("leader" too), or AnyPiece: every piece that dies fires the link once, with that piece as the cause.
    public const string AnyPiece = "any";
    public string? Died { get; set; }
    public string? Role { get; set; }
    public string? Which { get; set; }
    // 33 means 33 percent. A value from 0 to 1 is a fraction.
    public float? HealthBelow { get; set; }
    public string? Member { get; set; }
    // The leader's AI is in the state of this id (a state of the AI, not of the formation). The leader's AI decides when the
    // formation changes, with any condition of the AI (time, distance to the player, health).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LeaderState { get; set; }
}

public sealed class FormationDo
{
    // killAll, killBehind (the pieces behind the one that died in the chain), unshield, heal, state (the formation goes to the state
    // named in Target, from its start, whatever state it was in).
    public string Kind { get; set; } = "";
    // A member id, "leader", "next" (the next living piece of the same role), or "role:<name>". For "state": the id of a state.
    public string Target { get; set; } = "";
    public float Amount { get; set; }
    // killAll and killBehind: seconds before each of those pieces dies. With DelayMax larger than Delay every piece rolls its own time
    // between the two, so they go one by one in no order (the Ghost Ship's skulls). 0: at once.
    public float Delay { get; set; }
    public float DelayMax { get; set; }
}

public sealed class FormationDoConverter : JsonConverter<FormationDo>
{
    public override FormationDo? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType == JsonTokenType.String) return new FormationDo { Kind = reader.GetString() ?? "" };
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("formation do");
        var result = new FormationDo();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            string name = reader.GetString() ?? "";
            reader.Read();
            switch (name.ToLowerInvariant())
            {
                case "kind":
                {
                    string kind = reader.TokenType == JsonTokenType.String ? (reader.GetString() ?? "").Trim() : "";
                    result.Kind = kind.Equals("killall", StringComparison.OrdinalIgnoreCase) ? "killAll"
                        : kind.Equals("killbehind", StringComparison.OrdinalIgnoreCase) ? "killBehind" : kind.ToLowerInvariant();
                    break;
                }
                case "delay":
                    result.Delay = reader.TokenType == JsonTokenType.Number ? (float)reader.GetDouble() : 0f;
                    break;
                case "delaymax":
                    result.DelayMax = reader.TokenType == JsonTokenType.Number ? (float)reader.GetDouble() : 0f;
                    break;
                case "unshield":
                    result.Kind = "unshield";
                    result.Target = reader.TokenType == JsonTokenType.String ? reader.GetString() ?? "" : "";
                    break;
                case "heal":
                    result.Kind = "heal";
                    result.Target = reader.TokenType == JsonTokenType.String ? reader.GetString() ?? "" : "";
                    break;
                case "state":
                    result.Kind = "state";
                    result.Target = reader.TokenType == JsonTokenType.String ? reader.GetString() ?? "" : "";
                    break;
                case "killall":
                    result.Kind = "killAll";
                    if (reader.TokenType == JsonTokenType.String) result.Target = reader.GetString() ?? "";
                    break;
                case "killbehind":
                    result.Kind = "killBehind";
                    break;
                case "amount":
                    result.Amount = reader.TokenType == JsonTokenType.Number ? (float)reader.GetDouble() : 0f;
                    break;
                case "target":
                    result.Target = reader.TokenType == JsonTokenType.String ? reader.GetString() ?? "" : "";
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }
        return result;
    }

    public override void Write(Utf8JsonWriter writer, FormationDo value, JsonSerializerOptions options)
    {
        if (value.Target.Length == 0 && value.Amount == 0f && value.Delay <= 0f && value.DelayMax <= 0f)
        {
            writer.WriteStringValue(value.Kind);
            return;
        }
        writer.WriteStartObject();
        if (value.Kind == "unshield") writer.WriteString("unshield", value.Target);
        else if (value.Kind == "heal") writer.WriteString("heal", value.Target);
        else if (value.Kind == "state") writer.WriteString("state", value.Target);
        else writer.WriteString("kind", value.Kind.Length == 0 ? "killAll" : value.Kind);
        if (value.Kind == "heal" && value.Amount > 0f) writer.WriteNumber("amount", value.Amount);
        if (value.Kind != "unshield" && value.Kind != "heal" && value.Kind != "state" && value.Target.Length > 0) writer.WriteString("target", value.Target);
        if (value.Delay > 0f) writer.WriteNumber("delay", value.Delay);
        if (value.DelayMax > 0f) writer.WriteNumber("delayMax", value.DelayMax);
        writer.WriteEndObject();
    }
}

// One spawned piece (Expand). Not stored in the file.
public sealed class FormationSlot
{
    public string Id = "";
    public string Unit = "";
    public string Ai = "";
    public string Role = "";
    // Created later by a summon line, not born with the leader (FormationMember.Summoned).
    public bool Summoned;
    public string Kind = "slot";
    public int ChainIndex = -1;
    // Map units behind the leader along the path. 0 means this slot was not expanded: use ChainIndex times the formation spacing.
    public float ChainDistance;
    public float X, Y, Radius = 8f, Spin, Angle;
    // ring: the circle is held to the leader's heading (FormationPlace.Relative).
    public bool Relative;
    public int RingIndex, RingCount = 1;
    public string Motion = "";
    public string Point = "";
    public float Pause, TravelSpeed, OrbitRadius;
    // The id of the member this place comes from: a member with Count 3 has the places "m#1", "m#2" and "m#3" (all of member "m").
    public string MemberId
    {
        get
        {
            int cut = Id.IndexOf('#');
            return cut < 0 ? Id : Id.Substring(0, cut);
        }
    }

    // A copy to change what the piece is made of (a summon line may name another unit, AI or role) without touching the file.
    public FormationSlot Copy() => (FormationSlot)MemberwiseClone();

    public bool Glued => Kind == "chain" || Kind == "slot" || Kind == "ring" || Kind == "points" || Kind == "follow";
    // Chain and slot are bolted on: the formation writes their position. follow flies toward an area around that offset.
    public bool FaceLocked => Kind == "chain" || Kind == "slot";
    // Placed exactly on the spot the formation computes each tick (never chasing it), so a fast ring keeps every piece on it.
    public bool Rigid => FaceLocked || Kind == "ring";
}

// The formation files of ai\formations, plus the old formations.json (one object keyed by the boss unit) so a server that
// already wrote that file keeps working. A file in ai\formations wins over the old file for the same leader unit.
public sealed class FormationLibrary
{
    public readonly Dictionary<string, FormationFile> ById = new Dictionary<string, FormationFile>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, FormationFile> ByLeaderUnit = new Dictionary<string, FormationFile>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, string> AiToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Problems = new List<string>();

    public FormationFile? Get(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return ById.TryGetValue(id.Trim(), out FormationFile? file) ? file : null;
    }

    public FormationFile? ForAi(string? aiId)
    {
        if (string.IsNullOrWhiteSpace(aiId)) return null;
        return AiToId.TryGetValue(aiId.Trim(), out string? id) ? Get(id) : null;
    }

    public FormationFile? ForUnit(string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit)) return null;
        return ByLeaderUnit.TryGetValue(unit.Trim(), out FormationFile? file) ? file : null;
    }

    // A unit with a formation always comes with it, whatever AI it runs. Only this choice turns it off: a unit type's
    // "formation", which the open world also writes when the host picks an AI for an enemy instead (BiomeChoice).
    public const string NoFormation = "none";

    public static bool IsNoFormation(string? choice) => string.Equals((choice ?? "").Trim(), NoFormation, StringComparison.OrdinalIgnoreCase);

    // The formation a unit type is born with, the same in the server and the editors: the one its "formation" names ("none" =
    // no formation), else the one its AI names, else the unit's own when it runs on that AI, else any that runs on it, else the
    // unit's own whatever its AI.
    public FormationFile? Of(string? choice, string? ai, string? namedByAi, string? unit)
    {
        if (IsNoFormation(choice)) return null;
        FormationFile? chosen = Get(choice) ?? Get(namedByAi);
        if (chosen != null) return chosen;
        FormationFile? own = ForUnit(unit);
        if (own != null && own.LeaderAi.Equals((ai ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return own;
        return ForAi(ai) ?? own;
    }

    // What the enemy list of a biome (world-enemies.json) says for a unit, as a unit type's "formation": the form picked
    // there; else "none" when the host picked an AI (the launcher turns the Formation cell off then), unless that AI is the
    // one a formation runs on; else empty: the unit's own.
    public string BiomeChoice(string? form, string? hostAi)
    {
        if (!string.IsNullOrWhiteSpace(form)) return form.Trim();
        return !string.IsNullOrWhiteSpace(hostAi) && ForAi(hostAi) == null ? NoFormation : "";
    }

    public void NoteBrain(string aiId, string formationId)
    {
        if (aiId.Length == 0 || formationId.Length == 0 || !ById.ContainsKey(formationId)) return;
        AiToId[aiId] = formationId;
    }

    public static FormationLibrary Load(string aiFolder)
    {
        var library = new FormationLibrary();
        string dir = Path.Combine(aiFolder ?? "", AiCatalog.FormationsFolder);
        if (Directory.Exists(dir))
        {
            foreach (string path in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string id = AiCatalog.CleanId(Path.GetFileNameWithoutExtension(path));
                if (library.ById.ContainsKey(id))
                {
                    library.Problems.Add(Msg.F("{0}: another formation already has the id \"{1}\"", path, id));
                    continue;
                }
                try
                {
                    FormationFile? file = JsonSerializer.Deserialize<FormationFile>(File.ReadAllText(path), AiJson.Options);
                    if (file == null) continue;
                    // The file name is the id, and the only name: an id or a name written inside the file that says otherwise is ignored
                    // (a file renamed by hand keeps working, under its file name).
                    if (!string.IsNullOrWhiteSpace(file.Id) && !string.Equals(file.Id.Trim(), id, StringComparison.Ordinal))
                        library.Problems.Add(Msg.F("{0}: the id written inside (\"{1}\") is ignored, the file name is the id (\"{2}\")", Path.GetFileName(path), file.Id, id));
                    file.Id = id;
                    file.Name = id;
                    file.SourcePath = path;
                    file.Origin = AiLibrary.OriginOf(dir, path);
                    library.Add(file);
                    foreach ((int link, string name, string hint) in file.UnknownLinkPieces())
                        library.Problems.Add(Msg.F("{0}: link {1} names the piece \"{2}\", which this formation does not have{3}: the link never fires", Path.GetFileName(path), (link + 1), name, (hint.Length > 0 ? " " + Msg.F("(its pieces are {0}...)", hint) : "")));
                }
                catch (Exception e) when (e is JsonException || e is IOException)
                {
                    library.Problems.Add(path + ": " + e.Message);
                }
            }
        }
        return library;
    }

    public void Add(FormationFile file)
    {
        if (file == null || string.IsNullOrWhiteSpace(file.Id)) return;
        file.Spacing = Math.Clamp(file.Spacing <= 0f ? 1.7f : file.Spacing, 0.4f, 30f);
        file.Leader ??= new FormationWho();
        file.Members ??= new List<FormationMember>();
        file.Links ??= new List<FormationLink>();
        file.Points ??= new List<FormationPoint>();
        ById[file.Id] = file;
        string unit = (file.Leader.Unit ?? "").Trim();
        if (file.BindToUnit && unit.Length > 0) ByLeaderUnit[unit] = file;
        // A generic AI is shared by many units: naming it on the leader must not give this formation to all of them (the leader unit
        // still brings it, through BindToUnit).
        string ai = (file.Leader.Ai ?? "").Trim();
        if (ai.Length > 0 && !AiCatalog.IdOfReference(ai).StartsWith("generic_", StringComparison.OrdinalIgnoreCase)) AiToId[ai] = file.Id;
    }

    // The old formations.json ("trainA01": { kind, parts, slots, ... }). Skips a leader the new folder already has.
    public void ImportLegacy(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!doc.RootElement.TryGetProperty("formations", out JsonElement map)) return;
        foreach (JsonProperty prop in map.EnumerateObject())
        {
            string unit = prop.Name.Trim();
            if (unit.Length == 0 || ByLeaderUnit.ContainsKey(unit)) continue;
            FormationFile? file = FromLegacy(unit, prop.Value);
            if (file != null) Add(file);
        }
    }

    private static FormationFile? FromLegacy(string unit, JsonElement body)
    {
        string kind = Str(body, "kind");
        bool chain = kind.Equals("chain", StringComparison.OrdinalIgnoreCase);
        var parts = new List<string>();
        if (body.TryGetProperty("parts", out JsonElement partEl) && partEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement one in partEl.EnumerateArray())
                if (one.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(one.GetString())) parts.Add(one.GetString()!.Trim());
        }
        if (parts.Count == 0) return null;
        var slots = new List<List<float>>();
        if (body.TryGetProperty("slots", out JsonElement slotEl) && slotEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement one in slotEl.EnumerateArray())
            {
                var pair = new List<float>();
                if (one.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement n in one.EnumerateArray())
                        if (n.TryGetSingle(out float v)) pair.Add(v);
                slots.Add(pair);
            }
        }
        bool shield = !body.TryGetProperty("shield", out JsonElement sh) || sh.ValueKind != JsonValueKind.False;
        bool tipKills = body.TryGetProperty("tipKillsAll", out JsonElement tip) && tip.ValueKind == JsonValueKind.True;
        string leaderAi = Str(body, "leaderAi");
        float spacing = body.TryGetProperty("spacing", out JsonElement sp) && sp.TryGetSingle(out float s) ? s : 1.7f;
        string id = unit.Equals("trainA01", StringComparison.OrdinalIgnoreCase) ? "shield_convoy"
            : unit.Equals("podleader", StringComparison.OrdinalIgnoreCase) ? "sergeant_pup"
            : AiCatalog.CleanId(unit);
        var file = new FormationFile
        {
            Id = id,
            Name = unit,
            BindToUnit = true,
            Spacing = spacing,
            Leader = new FormationWho { Unit = unit, Ai = leaderAi },
            Description = "Read from the old formations.json."
        };
        for (int i = 0; i < parts.Count; i++)
        {
            var place = new FormationPlace { Kind = chain ? "chain" : "slot", Count = 1 };
            if (!chain)
            {
                List<float> slot = i < slots.Count ? slots[i] : new List<float>();
                place.X = slot.Count > 0 ? slot[0] : 0f;
                place.Y = slot.Count > 1 ? slot[1] : -6f;
            }
            file.Members.Add(new FormationMember
            {
                Id = chain && i == parts.Count - 1 ? "tip" : "p" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Unit = parts[i],
                Role = chain && i == parts.Count - 1 ? "tip" : "part",
                Place = place
            });
        }
        if (shield)
        {
            if (chain)
            {
                var who = new List<string> { "leader" };
                for (int i = 0; i < parts.Count - 1; i++) who.Add("p" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                file.Links.Add(new FormationLink { Shield = who, WhileAlive = "tip" });
            }
            else
            {
                file.Links.Add(new FormationLink
                {
                    Shield = new List<string> { "leader" },
                    WhileRole = "part",
                    Effect = "tankShield"
                });
            }
        }
        if (chain && tipKills)
            file.Links.Add(new FormationLink { When = new FormationWhen { Died = "tip" }, Do = new FormationDo { Kind = "killAll" } });
        return file;
    }

    private static string Str(JsonElement body, string name)
    {
        return body.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String ? (el.GetString() ?? "").Trim() : "";
    }
}
