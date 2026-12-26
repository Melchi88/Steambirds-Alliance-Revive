using Lidgren.Network;
using SteambirdsAi;
using SteambirdsShared;

// The world as the AI of one unit sees it (Shared\EnemyAi\AiWorld.cs): the markers of the room or the open world, the words units tell
// each other, the units near and the family of summons, plus the home leash (the game's maxHomeDistance). Everything is made when an AI
// asks for it (AiBrain.NeedsWorld) or a unit has a leash; an enemy that uses none of it has no view, no inbox and no marker store.
// docs\enemy-ai.md ("World awareness") has the rules.
public static partial class Enemies
{
    private sealed partial class Instance
    {
        // The markers the units of this room or of the open world have set; null until the first.
        public AiMarkers? Markers;
        // Words units told "the entrances" or "the exits": the map script of the dungeon reads them (ScriptHeard). Null until the first.
        public Dictionary<string, double>? ScriptWords;
    }

    private sealed partial class Enemy
    {
        // The words other units told this one (null until the first).
        public AiInbox? Inbox;
        // What its AI sees of the world around it (null until its AI first asks).
        public WorldView? View;
    }

    // The view of one unit: a small object kept for its life, so no tick makes one.
    private sealed class WorldView : IAiWorldView
    {
        private readonly Instance inst;
        private readonly Enemy enemy;
        public double Now;

        public WorldView(Instance inst, Enemy enemy)
        {
            this.inst = inst;
            this.enemy = enemy;
        }

        public AiMarkers? Markers => inst.Markers;
        public AiMarkers CreateMarkers() => inst.Markers ??= new AiMarkers();
        public int OwnerKey => enemy.ShortId;
        public AiInbox? Inbox => enemy.Inbox;

        public int CountNear(string unit, float radius, bool allies, int stopAt, bool countable) =>
            CountNearUnits(inst, enemy, unit, radius, stopAt, countable);

        public int CountBuffedPlayers(string buff, float radius, int stopAt) => CountBuffedPilots(inst, enemy, buff, radius, stopAt, Now);

        public int CountKin(AiKin kin, string unit, bool countable)
        {
            int found = 0;
            foreach (Enemy other in inst.Enemies.Values)
                if (IsKin(inst, enemy, other, kin) && (unit.Length == 0 || IsUnit(other, unit)) && (!countable || other.IsCountable)) found++;
            return found;
        }

        public void Send(string word, string to, float radius, string unit) => SendWord(inst, enemy, word, to, radius, unit, Now);

        public void Kill(AiKin kin)
        {
            foreach (Enemy other in inst.Enemies.Values)
            {
                if (!IsKin(inst, enemy, other, kin) || other.Wreck) continue;
                other.Doomed = true;
                other.RingSlot = -1;
            }
        }
    }

    // The view the unit's AI reads this tick.
    private static WorldView ViewOf(Instance inst, Enemy enemy, double now)
    {
        enemy.View ??= new WorldView(inst, enemy);
        enemy.View.Now = now;
        return enemy.View;
    }

    private static bool IsUnit(Enemy other, string unit) =>
        other.Model.Name.Equals(unit, StringComparison.OrdinalIgnoreCase) || other.Type.Name.Equals(unit, StringComparison.OrdinalIgnoreCase) ||
        other.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase);

    // A live enemy a sensor of "enemy" may see: not itself, not a wreck or a unit on its way out, an enemy of the players and not hidden
    // from the AI by the game's data (isVisibleToAI).
    private static bool Sensed(Enemy enemy, Enemy other) =>
        !ReferenceEquals(other, enemy) && !other.Wreck && other.DiesAt < 0 && other.Team == EnemyTeam && IsVisibleToAi(other);

    // typeNear and allyNear: the live units within "radius" of the enemy that match, counted up to "stopAt". The grid of the instance
    // gives the units of the cells around; with a wide radius over few units a plain walk is cheaper.
    private static int CountNearUnits(Instance inst, Enemy enemy, string unit, float radius, int stopAt, bool countable)
    {
        if (radius <= 0f) return 0;
        float r2 = radius * radius;
        int found = 0;
        int x0 = NearCellOf(enemy.X - radius), x1 = NearCellOf(enemy.X + radius);
        int y0 = NearCellOf(enemy.Y - radius), y1 = NearCellOf(enemy.Y + radius);
        if (!inst.NearReady || (long)(x1 - x0 + 1) * (y1 - y0 + 1) > inst.Enemies.Count)
        {
            foreach (Enemy other in inst.Enemies.Values)
            {
                if (!Matches(inst, enemy, other, unit, r2, countable)) continue;
                if (++found >= stopAt) return found;
            }
            return found;
        }
        for (int cx = x0; cx <= x1; cx++)
        {
            for (int cy = y0; cy <= y1; cy++)
            {
                if (!inst.Near.TryGetValue(NearKey(cx, cy), out List<Enemy>? cell)) continue;
                foreach (Enemy other in cell)
                {
                    if (!Matches(inst, enemy, other, unit, r2, countable)) continue;
                    if (++found >= stopAt) return found;
                }
            }
        }
        return found;
    }

    private static bool Matches(Instance inst, Enemy enemy, Enemy other, string unit, float r2, bool countable)
    {
        if (!Sensed(enemy, other) || (countable && !other.IsCountable) || (unit.Length > 0 && !IsUnit(other, unit))) return false;
        float dx = other.X - enemy.X, dy = other.Y - enemy.Y;
        return dx * dx + dy * dy <= r2 && inst.Enemies.ContainsKey(other.ShortId);
    }

    // The first unit of the chain of summoners (a unit nobody summoned is its own root).
    private static Enemy RootOf(Enemy enemy)
    {
        Enemy root = enemy;
        for (int depth = 0; root.Summoner != null && depth < 16; depth++) root = root.Summoner;
        return root;
    }

    // "other" belongs to the family tree of "enemy" in the way "kin" says. A unit is never its own kin.
    private static bool IsKin(Instance inst, Enemy enemy, Enemy other, AiKin kin)
    {
        if (ReferenceEquals(other, enemy) || other.Wreck || other.DiesAt >= 0) return false;
        switch (kin)
        {
            case AiKin.Children:
                return ReferenceEquals(other.Summoner, enemy);
            case AiKin.Descendants:
            {
                Enemy? up = other.Summoner;
                for (int depth = 0; up != null && depth < 16; depth++, up = up.Summoner)
                    if (ReferenceEquals(up, enemy)) return true;
                return false;
            }
            default:
                return ReferenceEquals(RootOf(other), RootOf(enemy));
        }
    }

    // A "send" action. parent, children, family, near and room give the word to units of the instance; entrances and exits give it to
    // the map script of the dungeon.
    private static void SendWord(Instance inst, Enemy enemy, string word, string to, float radius, string unit, double now)
    {
        if (word.Length == 0) return;
        switch (to)
        {
            case "entrances":
            case "exits":
                (inst.ScriptWords ??= new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase))[word] = now;
                return;
            case "":
            case "parent":
                if (enemy.Summoner != null && inst.Enemies.TryGetValue(enemy.Summoner.ShortId, out Enemy? parent) && ReferenceEquals(parent, enemy.Summoner))
                    Tell(parent, word, unit, now);
                return;
        }
        float reach = to == "near" ? (radius > 0f ? radius : 30f) : to == "room" && !enemy.Area.HasValue ? (radius > 0f ? radius : 60f) : 0f;
        float reach2 = reach * reach;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (ReferenceEquals(other, enemy) || other.Wreck || other.DiesAt >= 0) continue;
            bool hears = to switch
            {
                "children" => ReferenceEquals(other.Summoner, enemy),
                "family" => IsKin(inst, enemy, other, AiKin.Family),
                "near" or "room" when reach > 0f => (other.X - enemy.X) * (other.X - enemy.X) + (other.Y - enemy.Y) * (other.Y - enemy.Y) <= reach2,
                "room" => enemy.Area is { } mine && other.Area is { } theirs && theirs.Equals(mine),
                _ => false
            };
            if (hears) Tell(other, word, unit, now);
        }
    }

    private static void Tell(Enemy to, string word, string unit, double now)
    {
        if (unit.Length > 0 && !IsUnit(to, unit)) return;
        (to.Inbox ??= new AiInbox()).Add(word, now);
    }

    // The map script of a dungeon asks if a unit told "the entrances" or "the exits" this word: at any time since the room began
    // (within 0 or less), or in the last "within" seconds.
    public static bool ScriptHeard(NetConnection connection, string word, double now, double within)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) || inst.ScriptWords == null) return false;
            return inst.ScriptWords.TryGetValue(word, out double at) && (within <= 0.0 || now - at <= within);
        }
    }

    // A unit is gone: the markers it set go with it.
    private static void ForgetMarkers(Instance inst, Enemy enemy) => inst.Markers?.RemoveOwnedBy(enemy.ShortId);

    // ------------------------------------------------------------------ the home leash

    // How far from home the unit may be pulled (units), from the game's maxHomeDistance of its template times the host's setting
    // (world.json enemies.homeLeash). 0 = no leash. The open world only: a dungeon holds its units in their rooms, and the tutorial and the
    // Combat Sim have their own scripts. A follower of a group leader and a piece of a formation follow their leader, which has the leash.
    private static float LeashRangeOf(Instance inst, Enemy enemy)
    {
        UnitGameData? data = enemy.Data;
        if (data == null || !data.HasMaxHomeDistance || data.MaxHomeDistance <= 0f) return 0f;
        if (enemy.Area.HasValue || enemy.Leader != null || (enemy.Formation != null && !ReferenceEquals(enemy.Formation.Leader, enemy))) return 0f;
        // The open world only: every other room has no leash (HomeLeashOf), and the scale is the number the room read at most a second ago.
        float scale = HomeLeashOf(inst);
        return scale <= 0f ? 0f : data.MaxHomeDistance * scale;
    }

    // What an AI tick asks of the server besides flying: the "!" of a unit that starts going home, and the health it gets back at home.
    private static void ApplyWorldOutput(Instance inst, Enemy enemy, AiOutput o, double now)
    {
        if (o.EmoteNow.Length > 0) ShowEmote(inst, enemy, o.EmoteNow);
        if (o.HealNow > 0f && enemy.MaxHp > 0f && enemy.Health > 0f)
        {
            enemy.LastHealedAt = now;
            enemy.Health = Math.Min(enemy.MaxHp, enemy.Health + enemy.MaxHp * o.HealNow);
            enemy.HealthChanged = true;
        }
    }
}
