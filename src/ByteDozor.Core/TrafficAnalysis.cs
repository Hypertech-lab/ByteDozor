namespace ByteDozor.Core;

// Hour -1 includes the full interval, including migrated rows without a time.
public readonly record struct TimeSlice(DateOnly From, DateOnly To, int Hour = -1)
{
    public int Days => To.DayNumber - From.DayNumber + 1;
    public TimeSlice Previous => new(From.AddDays(-Days), From.AddDays(-1), Hour);
    public bool Contains(TrafficRow row) => row.Day >= From && row.Day <= To && (Hour < 0 || row.Hour == Hour);
    public string Label => Hour >= 0 ? $"{From:dd.MM.yyyy}  ·  {Hour:00}:00–{Hour:00}:59" :
        From == To ? From.ToString("dd.MM.yyyy") : $"{From:dd.MM.yyyy} — {To:dd.MM.yyyy}";
}

public sealed record RouteUsage(string App, string Exe, string Country, TrafficZone Zone,
    long Sent, long Received, long Previous)
{
    public long Total => Sent + Received;
    public long Delta => Total - Previous;
}

public sealed record TrafficAnalysis(TimeSlice Period, RouteUsage[] Routes, int RecordedDays, int PreviousDays)
{
    public static TrafficAnalysis Create(TrafficRow[] rows, TimeSlice period)
    {
        var previous = period.Previous;
        var current = rows.Where(period.Contains).ToArray();
        var prior = rows.Where(previous.Contains).ToArray();
        var routes = current.Concat(prior)
            .GroupBy(r => (r.App.ToUpperInvariant(), r.Exe.ToUpperInvariant(), r.Country, r.Zone))
            .Select(g =>
            {
                var row = g.First();
                return new RouteUsage(row.App, row.Exe, row.Country, row.Zone,
                    g.Where(period.Contains).Sum(x=>x.Sent), g.Where(period.Contains).Sum(x=>x.Received),
                    g.Where(previous.Contains).Sum(x=>x.Total));
            }).OrderByDescending(x=>x.Total).ThenByDescending(x=>x.Previous).ToArray();
        return new(period, routes, current.Select(x=>x.Day).Distinct().Count(), prior.Select(x=>x.Day).Distinct().Count());
    }
}

public sealed record SavingsPlan(long Forecast, long Savings, long Remaining, long DailyAllowance, long OverLimit)
{
    public static SavingsPlan Estimate(Budget budget, DateOnly today, long appForeign, int reduction)
    {
        // Only future traffic can be reduced. The app's share comes from the same billing cycle.
        var forecast = (long)Math.Clamp(budget.Forecast, budget.Used, 9e18);
        var future = forecast - budget.Used;
        double share = budget.Used > 0 ? Math.Clamp((double)appForeign/budget.Used,0,1) : 0;
        long saved = Math.Clamp((long)Math.Round(future * share * (Math.Clamp(reduction,0,100)/100d)),0,future);
        long left = Math.Max(0,budget.Limit-budget.Used);
        int days = Math.Max(1, budget.End.DayNumber-today.DayNumber+1);
        return new(forecast-saved,saved,left,left/days,
            budget.Limit > 0 ? Math.Max(0,forecast-saved-budget.Limit) : 0);
    }
}
