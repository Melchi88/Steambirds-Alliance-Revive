// The game's event calendar (config "events"), which the bounties use in requirements.events:
//   event_daily_monday            { Times: [ { StartsAt: { dayOfWeek: 1, hour: 8, minute: 00 }, RunsFor: "23:00" } ] }
//   event_biweekly_week1and3_monday { StartsAt: { hour: 8, day: "1,...,7,15,...,21", dayOfWeek: 1 }, RunsFor: "01.00:00:00.00" }
// dayOfWeek 0 = Sunday; "day" = days of the month; RunsFor is a TimeSpan. Read in UTC (the server's clock).
public static class QuestEvents
{
    private sealed class Window
    {
        public int? DayOfWeek;
        public HashSet<int>? Days;
        public int Hour;
        public int Minute;
        public TimeSpan RunsFor = TimeSpan.FromDays(1);
    }

    private static readonly object gate = new object();
    private static Dictionary<string, List<Window>>? events;

    private static Dictionary<string, List<Window>> All()
    {
        lock (gate)
        {
            if (events != null) return events;
            var result = new Dictionary<string, List<Window>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, ConfigNode> e in ConfigBinary.Get("events").Pairs)
            {
                var list = new List<Window>();
                foreach (ConfigNode t in e.Value["Times"].Items)
                {
                    ConfigNode s = t["StartsAt"];
                    var w = new Window
                    {
                        DayOfWeek = s["dayOfWeek"].AsNullableInt(),
                        Hour = s["hour"].AsInt(0),
                        Minute = s["minute"].AsInt(0),
                        RunsFor = t["RunsFor"].AsTimeSpan(TimeSpan.FromDays(1))
                    };
                    string days = s["day"].AsString("");
                    if (days.Length > 0)
                    {
                        w.Days = new HashSet<int>();
                        foreach (string d in days.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                            if (int.TryParse(d, out int day)) w.Days.Add(day);
                    }
                    list.Add(w);
                }
                result[e.Key] = list;
            }
            if (ConfigBinary.Loaded) events = result;
            return result;
        }
    }

    public static bool Exists(string eventId) => All().ContainsKey(eventId);

    // Every event id of the game's calendar (ScheduledEvents announces them, the bounties read them).
    public static List<string> Ids() => All().Keys.ToList();

    // The first start of the event after "nowUtc" (the next window; a running event is not counted). Null when it never starts
    // within the next two months.
    public static DateTime? NextStart(string eventId, DateTime nowUtc)
    {
        if (!All().TryGetValue(eventId, out List<Window>? windows)) return null;
        DateTime? best = null;
        foreach (Window w in windows)
        {
            for (int i = 0; i <= 62; i++)
            {
                DateTime date = nowUtc.Date.AddDays(i);
                if (w.DayOfWeek.HasValue && (int)date.DayOfWeek != w.DayOfWeek.Value) continue;
                if (w.Days != null && !w.Days.Contains(date.Day)) continue;
                DateTime start = date.AddHours(w.Hour).AddMinutes(w.Minute);
                if (start <= nowUtc) continue;
                if (best == null || start < best.Value) best = start;
                break;
            }
        }
        return best;
    }

    // The window of the event that contains "now", if any (the start of the latest one when several overlap).
    public static (DateTime Start, DateTime End)? ActiveAt(string eventId, DateTime nowUtc)
    {
        if (!All().TryGetValue(eventId, out List<Window>? windows)) return null;
        (DateTime Start, DateTime End)? best = null;
        foreach (Window w in windows)
        {
            // Every possible start within the event's length before now (and a day of margin).
            int back = (int)Math.Ceiling(w.RunsFor.TotalDays) + 1;
            for (int i = 0; i <= back; i++)
            {
                DateTime date = nowUtc.Date.AddDays(-i);
                if (w.DayOfWeek.HasValue && (int)date.DayOfWeek != w.DayOfWeek.Value) continue;
                if (w.Days != null && !w.Days.Contains(date.Day)) continue;
                DateTime start = date.AddHours(w.Hour).AddMinutes(w.Minute);
                DateTime end = start + w.RunsFor;
                if (start <= nowUtc && nowUtc < end && (best == null || start > best.Value.Start)) best = (start, end);
            }
        }
        return best;
    }
}
