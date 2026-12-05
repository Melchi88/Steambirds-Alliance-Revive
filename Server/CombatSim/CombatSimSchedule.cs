// A small crontab matcher for the fields Combat Sim actually uses.
// The client parses a 5-field string, or a partial dict, with NCrontab (ScheduledTime.CrontabFromDoc).
// NCrontab is in the game, not in the server. This covers "*" , "n", "a-b", lists and "*/n" / "a-b/n".
// GetNextOccurrence is exclusive (the next minute after the base). The period that contains "now" is the
// latest occurrence at or before now, which is what CombatSimModeConfig.GetPeriodFor returns for "0 0 * * *".

sealed class CombatSimSchedule
{
    public string Minute = "*";
    public string Hour = "*";
    public string Day = "*";
    public string Month = "*";
    public string DayOfWeek = "*";

    public static CombatSimSchedule Parse(ConfigNode node)
    {
        if (node.IsScalar)
            return ParseString(node.AsString("*"));
        return FromDict(node);
    }

    // ScheduledTime.CrontabFromDoc for a dictionary. A coarser field forces the finer ones to the start of that unit.
    public static CombatSimSchedule FromDict(ConfigNode doc)
    {
        string month = "*";
        string day = "*";
        string hour = "*";
        string minute = "*";
        string dayOfWeek = "*";
        if (doc.Has("month"))
        {
            month = doc["month"].AsString("*");
            day = "1";
            hour = "0";
            minute = "0";
        }
        if (doc.Has("day"))
        {
            day = doc["day"].AsString("*");
            hour = "0";
            minute = "0";
        }
        if (doc.Has("dayOfWeek"))
        {
            dayOfWeek = doc["dayOfWeek"].AsString("*");
            hour = "0";
            minute = "0";
        }
        if (doc.Has("hour"))
        {
            hour = doc["hour"].AsString("*");
            minute = "0";
        }
        if (doc.Has("minute"))
            minute = doc["minute"].AsString("*");
        return new CombatSimSchedule { Minute = minute, Hour = hour, Day = day, Month = month, DayOfWeek = dayOfWeek };
    }

    public static CombatSimSchedule ParseString(string text)
    {
        string[] parts = (text ?? "").Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5)
            return new CombatSimSchedule();
        return new CombatSimSchedule
        {
            Minute = parts[0],
            Hour = parts[1],
            Day = parts[2],
            Month = parts[3],
            DayOfWeek = parts[4]
        };
    }

    public bool Matches(DateTime utc)
    {
        if (!Field(Minute, utc.Minute, 0, 59)) return false;
        if (!Field(Hour, utc.Hour, 0, 23)) return false;
        if (!Field(Month, utc.Month, 1, 12)) return false;
        bool day = Field(Day, utc.Day, 1, 31);
        bool dow = Field(DayOfWeek, (int)utc.DayOfWeek, 0, 7);
        if (Day == "*" && DayOfWeek == "*") return true;
        if (Day == "*") return dow;
        if (DayOfWeek == "*") return day;
        return day || dow;
    }

    // Latest occurrence at or before utc, or utc itself when it matches. Resolution is one minute.
    public DateTime PeriodContaining(DateTime utc)
    {
        DateTime cursor = new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, DateTimeKind.Utc);
        for (int i = 0; i < 366 * 24 * 60; i++)
        {
            if (Matches(cursor)) return cursor;
            cursor = cursor.AddMinutes(-1);
        }
        return new DateTime(utc.Year, utc.Month, utc.Day, 0, 0, 0, DateTimeKind.Utc);
    }

    // The next match strictly after base.
    public DateTime NextAfter(DateTime baseTime)
    {
        DateTime cursor = new DateTime(baseTime.Year, baseTime.Month, baseTime.Day, baseTime.Hour, baseTime.Minute, 0, DateTimeKind.Utc).AddMinutes(1);
        for (int i = 0; i < 366 * 24 * 60; i++)
        {
            if (Matches(cursor)) return cursor;
            cursor = cursor.AddMinutes(1);
        }
        return baseTime.AddDays(1);
    }

    private static bool Field(string field, int value, int min, int max)
    {
        foreach (string raw in field.Split(','))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;
            int step = 1;
            int slash = part.IndexOf('/');
            if (slash >= 0)
            {
                int.TryParse(part.Substring(slash + 1), out step);
                if (step < 1) step = 1;
                part = part.Substring(0, slash);
            }
            int start;
            int end;
            if (part.Length == 0 || part == "*")
            {
                start = min;
                end = max;
            }
            else
            {
                int dash = part.IndexOf('-');
                if (dash > 0)
                {
                    int.TryParse(part.Substring(0, dash), out start);
                    int.TryParse(part.Substring(dash + 1), out end);
                }
                else
                {
                    int.TryParse(part, out start);
                    end = start;
                }
            }
            if (value < start || value > end) continue;
            if ((value - start) % step == 0) return true;
        }
        return false;
    }
}
