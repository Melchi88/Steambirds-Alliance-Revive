using Lidgren.Network;

// Enemies (part): what the spectator camera asks about units (Admin\Spectate.cs): the unit a "/follow NAME" means, and where a unit is.
public static partial class Enemies
{
    // The enemy of this player's instance that "text" names: its short id, or its unit name (the nearest one to (nearX, nearY) when
    // several have it; a part of the name is enough). False when there is none. typeName is the unit's own name for the chat.
    public static bool FindUnit(NetConnection connection, string text, float nearX, float nearY, out int shortId, out string typeName)
    {
        shortId = 0;
        typeName = "";
        text = text.Trim();
        if (text.Length == 0) return false;
        lock (Game.Lock)
        {
            Instance? inst = InstanceOf(connection);
            if (inst == null) return false;

            if (int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id) &&
                inst.Enemies.TryGetValue(id, out Enemy? byId))
            {
                shortId = byId.ShortId;
                typeName = byId.TypeKey;
                return true;
            }

            Enemy? best = null;
            float bestDistance = float.MaxValue;
            bool bestExact = false;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                bool exact = enemy.TypeKey.Equals(text, StringComparison.OrdinalIgnoreCase);
                if (!exact && enemy.TypeKey.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (bestExact && !exact) continue;
                float d = Distance(enemy.X, enemy.Y, nearX, nearY);
                if (best == null || (exact && !bestExact) || d < bestDistance)
                {
                    best = enemy;
                    bestDistance = d;
                    bestExact = exact;
                }
            }
            if (best == null) return false;
            shortId = best.ShortId;
            typeName = best.TypeKey;
            return true;
        }
    }

    // Where the unit is now (the spectator camera follows it, and the player's view is centered there). False when it is gone.
    public static bool PositionOf(NetConnection connection, int shortId, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        lock (Game.Lock)
        {
            Instance? inst = InstanceOf(connection);
            if (inst == null || !inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return false;
            x = enemy.X;
            y = enemy.Y;
            return true;
        }
    }
}
