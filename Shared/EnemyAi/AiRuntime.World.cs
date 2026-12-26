namespace SteambirdsAi;

// What the unit's AI does with the world around it (AiModels.World.cs): the actions of a state, the conditions that read markers, variables,
// words and the family tree, the move to a marker, and the home leash. The runtime reads the world through AiSense.World, which only a brain
// that uses these is given (AiBrain.NeedsWorld), so every other AI pays nothing for any of it. Variables, the cache of resolved names and
// the pending-action mask are made or used only when an AI asks.

public sealed partial class AiOutput
{
    // The unit shows this quick chat over its head now (the "!" of a unit that starts going home). Empty almost always.
    public string EmoteNow = "";
    // Health the unit gets back this tick, as a fraction of its maximum (a leashed unit that has got home: 0.5). 0 almost always.
    public float HealNow;
    // The home leash has the unit flying home: it does not shoot and the states wait. The caller must not turn it into anything else.
    public bool Leashed;
}

public sealed partial class AiRuntime
{
    // The marker names a "$" has been resolved for (the unit's key never changes, so each is built once).
    private Dictionary<string, string>? resolvedNames;
    // The variables of this AI (setVariable and friends): null until one is set.
    private Dictionary<string, float>? variables;
    // Bit i set = action i of the current state still waits for its delay.
    private int delayedActions;

    // The value of a variable of this AI (0 until an action sets it).
    public float Variable(string name) => variables != null && variables.TryGetValue(name, out float value) ? value : 0f;

    // Every variable that has been set, for the simulator's display. Null when none was.
    public IReadOnlyDictionary<string, float>? Variables => variables;

    // ---------------------------------------------------------------- the state's actions

    // The state was entered: its actions without a delay run now, the others wait for their time.
    private void EnterWorld(AiCompiledState state, in AiSense s)
    {
        delayedActions = 0;
        AiAction[] actions = state.Actions;
        for (int i = 0; i < actions.Length; i++)
        {
            if (actions[i].Delay > 0f && i < 31) delayedActions |= 1 << i;
            else RunAction(actions[i], s);
        }
    }

    // Once a tick, before the transitions: the delayed actions whose time has come, and the home leash. True while the unit is flying home.
    private bool WorldTick(in AiSense s, AiOutput o)
    {
        o.EmoteNow = "";
        o.HealNow = 0f;
        o.Leashed = false;
        if (delayedActions != 0)
        {
            AiAction[] actions = State.Actions;
            double inState = s.Now - enteredAt;
            for (int i = 0; i < actions.Length && i < 31; i++)
            {
                if ((delayedActions & (1 << i)) == 0 || inState + 0.001 < actions[i].Delay) continue;
                delayedActions &= ~(1 << i);
                RunAction(actions[i], s);
            }
        }
        return LeashTick(s, o);
    }

    private void RunAction(AiAction a, in AiSense s)
    {
        IAiWorldView? world = s.World;
        switch (a.Do)
        {
            case "setMarker":
            {
                if (world == null || a.Name.Length == 0) return;
                float heading = (s.Rot + a.Angle) * AiMath.Rad;
                float x = s.X + MathF.Sin(heading) * a.Distance;
                float y = s.Y + MathF.Cos(heading) * a.Distance;
                world.CreateMarkers().Set(Resolve(a.Name, s), world.OwnerKey, x, y, a.Seconds > 0f ? s.Now + a.Seconds : AiMarkers.Forever);
                break;
            }
            case "removeMarker":
                world?.Markers?.Remove(Resolve(a.Name, s));
                break;
            case "setVariable":
                if (a.Name.Length > 0) (variables ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase))[a.Name] = a.Value;
                break;
            case "addVariable":
                if (a.Name.Length > 0) (variables ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase))[a.Name] = Variable(a.Name) + a.Value;
                break;
            case "subtractVariable":
                if (a.Name.Length > 0) (variables ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase))[a.Name] = Variable(a.Name) - a.Value;
                break;
            case "send":
                world?.Send(a.Name, a.To ?? "", a.Radius, a.Unit ?? "");
                break;
            case "killChildren":
                world?.Kill(AiKin.Children);
                break;
            case "killDescendants":
                world?.Kill(AiKin.Descendants);
                break;
            case "killFamily":
                world?.Kill(AiKin.Family);
                break;
        }
    }

    // The name a marker has for this unit: a "$" stands for the unit's key (a marker only it sets and reads).
    private string Resolve(string name, in AiSense s)
    {
        if (name.IndexOf('$') < 0) return name;
        resolvedNames ??= new Dictionary<string, string>(StringComparer.Ordinal);
        if (!resolvedNames.TryGetValue(name, out string? resolved))
        {
            resolved = AiMarkers.Name(name, s.World?.OwnerKey ?? 0);
            resolvedNames[name] = resolved;
        }
        return resolved;
    }

    // Where the nearest marker of that name is and how far from the unit. "_HOME_" is the place the unit was born.
    private bool MarkerAt(string? name, in AiSense s, out float markerX, out float markerY, out float distance)
    {
        markerX = markerY = 0f;
        distance = float.MaxValue;
        if (string.IsNullOrEmpty(name)) return false;
        if (AiMarkers.IsHome(name))
        {
            markerX = s.HomeX;
            markerY = s.HomeY;
            distance = AiMath.Distance(s.X, s.Y, s.HomeX, s.HomeY);
            return true;
        }
        AiMarkers? markers = s.World?.Markers;
        return markers != null && markers.Nearest(Resolve(name, s), s.X, s.Y, s.Now, out markerX, out markerY, out distance);
    }

    // The centre of an orbit or a wander "around": "marker:<name>".
    private bool MarkerCenter(string around, in AiSense s, out float cx, out float cy) =>
        MarkerAt(AiCatalog.MarkerOfAround(around), s, out cx, out cy, out _);

    // ---------------------------------------------------------------- the conditions

    // The conditions of the world awareness part. A type that is not one of them is false (the caller already knows the others).
    private bool EvaluateWorld(AiCondition c, float value, in AiSense s)
    {
        IAiWorldView? world = s.World;
        switch (c.Type)
        {
            case "receive":
            {
                string word = c.Name ?? "";
                if (word.Length == 0) return false;
                if (s.Signals != null && s.Signals.Contains(word)) return true;
                AiInbox? inbox = world?.Inbox;
                return inbox != null && inbox.Heard(word, s.Now);
            }
            case "nearMarker":
                return MarkerAt(c.Name, s, out _, out _, out float near) && near <= value;
            case "farMarker":
                return MarkerAt(c.Name, s, out _, out _, out float far) && far > value;
            case "variableBelow":
                return Variable(c.Name ?? "") < value;
            case "variableAtLeast":
                return Variable(c.Name ?? "") >= value;
            case "variableEquals":
                return Math.Abs(Variable(c.Name ?? "") - value) < 0.0001f;
            case "typeNear":
            {
                int need = Math.Max(1, c.Amount);
                return world != null && c.Unit.Length > 0 && world.CountNear(c.Unit, value, false, need, c.Countable) >= need;
            }
            case "allyNear":
            {
                int need = Math.Max(1, c.Amount);
                return world != null && world.CountNear(c.Unit, value, true, need, c.Countable) >= need;
            }
            case "buffedEnemiesNear":
            {
                int need = Math.Max(1, c.Amount);
                return world != null && value > 0f && world.CountBuffedPlayers((c.Name ?? "").Trim(), value, need) >= need;
            }
            case "nearParent":
                return s.HasSummoner && AiMath.Distance(s.X, s.Y, s.SummonerX, s.SummonerY) <= value;
            case "childrenBelow":
                return Kin(world, AiKin.Children, c) < value;
            case "childrenAtLeast":
                return Kin(world, AiKin.Children, c) >= value;
            case "descendantsBelow":
                return Kin(world, AiKin.Descendants, c) < value;
            case "descendantsAtLeast":
                return Kin(world, AiKin.Descendants, c) >= value;
            case "familyBelow":
                return Kin(world, AiKin.Family, c) < value;
            case "familyAtLeast":
                return Kin(world, AiKin.Family, c) >= value;
            default:
                return false;
        }
    }

    private static int Kin(IAiWorldView? world, AiKin kin, AiCondition c) => world == null ? 0 : world.CountKin(kin, c.Unit, c.Countable);

    // The transition that fired used up the words it heard (a negated "receive" uses up nothing).
    private void UseWords(AiCompiledTransition tr, in AiSense s)
    {
        AiInbox? inbox = s.World?.Inbox;
        if (inbox == null) return;
        foreach (AiCondition c in tr.When)
            if (!c.Not && c.Type == "receive" && !string.IsNullOrEmpty(c.Name)) inbox.Consume(c.Name);
    }

    // ---------------------------------------------------------------- the move to a marker

    private void MarkerMove(in AiSense s, AiMove m, float top, float speed, AiOutput o)
    {
        if (!MarkerAt(m.Marker, s, out float mx, out float my, out float distance))
        {
            // No such marker: the unit waits where it is.
            o.Hold = true;
            o.TargetX = s.X;
            o.TargetY = s.Y;
            o.TargetVel = 0f;
            return;
        }
        // On the marker (or within the distance the move was given) the unit settles there; the last stretch is flown slower, so it does
        // not circle the marker at speed.
        if (distance <= Math.Max(0.4f, m.StopWithin))
        {
            o.Hold = true;
            o.TargetX = s.X;
            o.TargetY = s.Y;
            o.TargetVel = 0f;
            return;
        }
        o.TargetX = mx;
        o.TargetY = my;
        float velocity = top * speed;
        if (distance < 5f) velocity *= Math.Max(0.15f, distance / 5f);
        o.TargetVel = velocity;
    }

    // ---------------------------------------------------------------- the home leash

    // The distances and the times of the way home (the original goinghome states, converted).
    private const float LeashArrive = 1.5f;
    private const float LeashWakeDistance = 25f;
    private const float LeashSlowSeconds = 1f;
    private const float LeashSlowSpeed = 1f;
    private const float LeashFastSpeed = 10f;
    private const float LeashTurnMult = 2.5f;
    private const float LeashHeal = 0.5f;

    // 0 = not going home. 1 = the first second, slowly, with a "!" over its head. 2 = flying home fast. 3 = home, waiting for a player to come.
    private int leashPhase;
    private double leashSince;
    private double leashPhaseAt;
    private int ownHomeState = -2;

    // The unit is flying home because it was pulled farther than its leash.
    public bool GoingHome => leashPhase != 0;

    private int OwnHomeState()
    {
        if (ownHomeState == -2) ownHomeState = Brain.IndexOf("goinghome");
        return ownHomeState;
    }

    // The leash (AiSense.LeashRange: the game's maxHomeDistance of the unit times the host's setting; 0 = none) holds the unit: farther from
    // home than that, it stops what it was doing, shows "!", flies home at speed 10 without shooting, gets half its health back once it is
    // home and a player is near, and goes on in the state it was in. An AI with a state called "goinghome" (an included pack of the original
    // states, or its own) is sent there instead, and that AI's states do all of it.
    private bool LeashTick(in AiSense s, AiOutput o)
    {
        if (leashPhase == 0)
        {
            if (s.LeashRange <= 0f) return false;
            if (AiMath.Distance(s.X, s.Y, s.HomeX, s.HomeY) <= s.LeashRange || !LeashApplies()) return false;
            int own = OwnHomeState();
            if (own >= 0)
            {
                string id = State.Id;
                if (id.StartsWith("goinghome", StringComparison.OrdinalIgnoreCase) || id.StartsWith("deactivation", StringComparison.OrdinalIgnoreCase)) return false;
                if (!o.Entered) o.PreviousState = State;
                Enter(own, s);
                o.Entered = true;
                return false;
            }
            leashPhase = 1;
            leashSince = leashPhaseAt = s.Now;
            o.EmoteNow = "Enemy_Exclamation";
        }
        switch (leashPhase)
        {
            case 1:
                if (s.Now - leashPhaseAt >= LeashSlowSeconds) { leashPhase = 2; leashPhaseAt = s.Now; }
                break;
            case 2:
                if (AiMath.Distance(s.X, s.Y, s.HomeX, s.HomeY) <= LeashArrive) { leashPhase = 3; leashPhaseAt = s.Now; }
                break;
            case 3:
                if (s.HasTarget && AiMath.Distance(s.X, s.Y, s.TargetX, s.TargetY) <= LeashWakeDistance)
                {
                    // Home, with a player at hand: half its health back, and the state it was in goes on where it left off.
                    o.HealNow = LeashHeal;
                    enteredAt += s.Now - leashSince;
                    leashPhase = 0;
                    return false;
                }
                break;
        }
        return true;
    }

    // A unit that is on a course, is thrown, or flies a route is made to leave: the leash does not hold it.
    private bool LeashApplies()
    {
        AiMove m = State.Move;
        if (m.Mode is "course" or "toss") return false;
        return !(m.Mode == "builtin" && (m.Builtin ?? "").Trim().ToLowerInvariant() is "route" or "escort" or "kamikaze");
    }

    // What the unit does while it goes home: the state's own output is replaced (no shooting, no summons, no shield).
    private void LeashOutput(in AiSense s, AiOutput o)
    {
        o.Leashed = true;
        o.Summons.Clear();
        o.FireEnabled = false;
        o.AlwaysFire = false;
        o.Explode = false;
        o.UseBuiltin = false;
        o.Slide = false;
        o.Thrown = false;
        o.Free = false;
        o.ShieldOn = false;
        o.SpinRate = 0f;
        o.FaceRot = float.NaN;
        o.Warning = "";
        o.MinTurn = 0f;
        o.Accel = 0f;
        o.TopSpeed = LeashFastSpeed;
        o.TurnMult = LeashTurnMult;
        if (leashPhase == 3)
        {
            o.Hold = true;
            o.TargetX = s.X;
            o.TargetY = s.Y;
            o.TargetVel = 0f;
            return;
        }
        o.Hold = false;
        o.TargetX = s.HomeX;
        o.TargetY = s.HomeY;
        o.TargetVel = leashPhase == 1 ? LeashSlowSpeed : LeashFastSpeed;
    }
}
