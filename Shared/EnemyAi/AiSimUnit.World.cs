using SteambirdsShared;

namespace SteambirdsAi;

// The simulator's side of the world awareness part (AiWorld.cs): what the server does in Enemies.World.cs, over the units of the arena.
// The markers belong to the arena (AiSim.Markers), the words to each unit, and the home leash holds the edited unit as the server holds
// an open-world unit. docs\enemy-ai.md ("World awareness") says what each part does.
public sealed partial class AiSim
{
    // The markers units of this arena have set; null until the first.
    public AiMarkers? Markers;

    // The markers for drawing (the editor), refreshed by the caller.
    public readonly List<AiMarkerPoint> MarkerPoints = new List<AiMarkerPoint>();

    // The home leash of the arena: 1 = the game's distance of the unit, 0 = none (HomeLeashRules).
    public float HomeLeash = 1f;

    public void RefreshMarkerPoints()
    {
        if (Markers == null || Markers.Count == 0) MarkerPoints.Clear();
        else Markers.Snapshot(MarkerPoints, Time);
    }

    // A word told "the entrances" or "the exits": the map script would hear it. The simulator lists them for the log.
    public readonly Dictionary<string, double> ScriptWords = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

    internal IEnumerable<AiSimUnit> LiveUnits() => units.Where(u => !u.Dead);
}

public sealed partial class AiSimUnit
{
    private static int nextKey;

    // Tells one unit from another: what a "$" in a marker name stands for.
    public int Key { get; } = System.Threading.Interlocked.Increment(ref nextKey);

    // The words other units told this one (null until the first).
    public AiInbox? Inbox;

    private SimView? view;

    // The value of one of this AI's variables (0 until an action sets it), for the editor and the tests.
    public float RuntimeVariable(string name) => runtime?.Variable(name) ?? 0f;

    // Every variable the AI has set, for the editor.
    public IReadOnlyDictionary<string, float>? RuntimeVariables => runtime?.Variables;

    // What the AI sees of the arena around the unit, when it asks (AiBrain.NeedsWorld).
    private IAiWorldView? ViewForBrain() => runtime?.Brain.NeedsWorld == true ? view ??= new SimView(this) : null;

    // The leash of the unit: only the edited unit has one in the simulator, from the game's maxHomeDistance times the arena's setting.
    private float LeashRangeNow() => IsMain && Unit.MaxHomeDistance > 0f ? Unit.MaxHomeDistance * Math.Max(0f, world.HomeLeash) : 0f;

    // What a tick asked of the arena besides flying: the "!" and the health of a unit that reached home.
    private void ApplyWorldOutput(AiOutput o)
    {
        if (o.EmoteNow.Length > 0)
        {
            Log(Msg.T("pulled too far from home: it goes back"));
            Emote = o.EmoteNow;
            EmoteUntil = world.Time + AiCatalog.EmoteSeconds(o.EmoteNow);
        }
        if (o.HealNow > 0f && Health > 0f)
        {
            lastHealedAt = world.Time;
            Health = Math.Min(MaxHealth, Health + MaxHealth * o.HealNow);
            Log(Msg.F("home again: {0}% of its health back", (o.HealNow * 100f).ToString("0")));
        }
    }

    private sealed class SimView : IAiWorldView
    {
        private readonly AiSimUnit unit;
        public SimView(AiSimUnit unit) => this.unit = unit;

        private AiSim World => unit.world;
        public AiMarkers? Markers => World.Markers;
        public AiMarkers CreateMarkers() => World.Markers ??= new AiMarkers();
        public int OwnerKey => unit.Key;
        public AiInbox? Inbox => unit.Inbox;

        public int CountNear(string unitName, float radius, bool allies, int stopAt, bool countable)
        {
            if (radius <= 0f) return 0;
            int found = 0;
            foreach (AiSimUnit other in World.LiveUnits())
            {
                if (ReferenceEquals(other, unit)) continue;
                if (unitName.Length > 0 && !other.Unit.Name.Equals(unitName, StringComparison.OrdinalIgnoreCase)) continue;
                if (AiMath.Distance(unit.X, unit.Y, other.X, other.Y) > radius) continue;
                if (++found >= stopAt) break;
            }
            return found;
        }

        // The one player of the simulator carries the buffs a state gave it (the server reads the player's account instead).
        public int CountBuffedPlayers(string buff, float radius, int stopAt)
        {
            if (radius <= 0f || !World.PlayerAlive || World.PlayerBuffs.Count == 0) return 0;
            if (AiMath.Distance(unit.X, unit.Y, World.PlayerX, World.PlayerY) > radius) return 0;
            return buff.Length == 0 || World.PlayerBuffs.Contains(buff) ? 1 : 0;
        }

        private static AiSimUnit Root(AiSimUnit u)
        {
            for (int depth = 0; u.Summoner != null && depth < 16; depth++) u = u.Summoner;
            return u;
        }

        private bool IsKin(AiSimUnit other, AiKin kin)
        {
            if (ReferenceEquals(other, unit) || other.Dead) return false;
            switch (kin)
            {
                case AiKin.Children:
                    return ReferenceEquals(other.Summoner, unit);
                case AiKin.Descendants:
                {
                    AiSimUnit? up = other.Summoner;
                    for (int depth = 0; up != null && depth < 16; depth++, up = up.Summoner)
                        if (ReferenceEquals(up, unit)) return true;
                    return false;
                }
                default:
                    return ReferenceEquals(Root(other), Root(unit));
            }
        }

        public int CountKin(AiKin kin, string unitName, bool countable)
        {
            int found = 0;
            foreach (AiSimUnit other in World.LiveUnits())
                if (IsKin(other, kin) && (unitName.Length == 0 || other.Unit.Name.Equals(unitName, StringComparison.OrdinalIgnoreCase))) found++;
            return found;
        }

        public void Send(string word, string to, float radius, string unitName)
        {
            if (word.Length == 0) return;
            if (to is "entrances" or "exits")
            {
                World.ScriptWords[word] = World.Time;
                unit.Log(Msg.F("tells the map script ({0}): {1}", to, word));
                return;
            }
            int told = 0;
            float reach = to == "near" ? (radius > 0f ? radius : 30f) : to == "room" ? (radius > 0f ? radius : 60f) : 0f;
            foreach (AiSimUnit other in World.LiveUnits())
            {
                if (ReferenceEquals(other, unit)) continue;
                bool hears = to switch
                {
                    "" or "parent" => ReferenceEquals(other, unit.Summoner),
                    "children" => ReferenceEquals(other.Summoner, unit),
                    "family" => IsKin(other, AiKin.Family),
                    "near" or "room" => AiMath.Distance(unit.X, unit.Y, other.X, other.Y) <= reach,
                    _ => false
                };
                if (!hears || (unitName.Length > 0 && !other.Unit.Name.Equals(unitName, StringComparison.OrdinalIgnoreCase))) continue;
                (other.Inbox ??= new AiInbox()).Add(word, World.Time);
                told++;
            }
            unit.Log(Msg.F("tells \"{0}\" to {1} unit(s) ({2})", word, told, (to.Length == 0 ? "parent" : to)));
        }

        public void Kill(AiKin kin)
        {
            int gone = 0;
            foreach (AiSimUnit other in World.LiveUnits().ToList())
            {
                if (other.IsMain || !IsKin(other, kin)) continue;
                other.RingSlot = -1;
                other.Vanish();
                if (other.Role == RoleSummon) World.RemoveSummon(other);
                gone++;
            }
            if (gone > 0) unit.Log(Msg.F("removes {0} unit(s) ({1})", gone, kin.ToString().ToLowerInvariant()));
        }
    }
}
