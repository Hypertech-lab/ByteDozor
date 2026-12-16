namespace ByteDozor.Core;

public enum Signal { Idle, Normal, Warning, Critical }

public sealed record WatchSummary(Budget Cycle, DateOnly? Exhaustion, long Remainder, long PerDay,
    decimal Cost, Signal Signal, AppUsage[] Leaders, AppUsage[] Night, DateOnly NightStart, long NightTotal,
    long Today, long? Typical, RouteUsage? Growth, int SampleDays)
{
    public static Signal Status(Budget b) => b.Limit<=0 ? Signal.Idle :
        b.Used>=b.Limit ? Signal.Critical : b.Forecast>b.Limit || b.Percent>=80 ? Signal.Warning : Signal.Normal;
    public static DateOnly? Until(Budget b, DateTime now)
    {
        if(b.Limit<=0 || b.Used==0) return null;
        if(b.Used>=b.Limit) return DateOnly.FromDateTime(now);
        if(b.Forecast<=b.Limit) return null;
        double days=(b.End.DayNumber-b.Start.DayNumber+1)*(double)b.Limit/b.Forecast;
        var estimate=b.Start.AddDays((int)Math.Floor(days));
        return estimate<DateOnly.FromDateTime(now)?DateOnly.FromDateTime(now):estimate;
    }
    public static WatchSummary Create(TrafficRow[] rows,DateTime now,int startDay,decimal limit,decimal price)
    {
        var today=DateOnly.FromDateTime(now);
        var start=Budget.PeriodStart(today,startDay);
        var foreign=rows.Where(r=>r.Zone==TrafficZone.Foreign && r.Day<=today).ToArray();
        var cycle=foreign.Where(x=>x.Day>=start).ToArray();
        var budget=Budget.Calculate(now,startDay,cycle.Sum(x=>x.Total),limit);
        var remaining=Math.Max(0,budget.Limit-budget.Used);
        var nightStart=today.AddDays(now.Hour<7?-2:-1);
        var night=rows.Where(x=>(x.Day==nightStart && x.Hour is >=23 and <24) ||
                         (x.Day==nightStart.AddDays(1) && x.Hour is >=0 and <7))
                      .Where(x=>x.Zone!=TrafficZone.Local).ToArray();
        var current=foreign.Where(r=>r.Day==today && r.Hour>=0 && r.Hour<=now.Hour).ToArray();
        var comparable=rows.Where(r=>r.Day>=today.AddDays(-7) && r.Day<today && r.Hour>=0 && r.Hour<=now.Hour)
            .GroupBy(r=>r.Day).Select(g=>g.Where(x=>x.Zone==TrafficZone.Foreign).Sum(x=>x.Total)).ToArray();
        var yesterday=today.AddDays(-1);
        var prior=foreign.Where(r=>r.Day==yesterday && r.Hour>=0 && r.Hour<=now.Hour).ToArray();
        var growth=prior.Length==0?null:TrafficAnalysis.Create(current.Concat(prior).ToArray(),new(today,today))
            .Routes.Where(x=>x.Delta>0).MaxBy(x=>x.Delta);
        return new(budget,Until(budget,now),remaining,remaining/(budget.End.DayNumber-today.DayNumber+1),
            Math.Round(budget.Used/1000000000m*Math.Clamp(price,0,1000000),2),Status(budget),
            TrafficStore.GroupApps(cycle).Take(2).ToArray(),TrafficStore.GroupApps(night).OrderByDescending(x=>x.Total).ToArray(),
            nightStart,night.Sum(x=>x.Total),current.Sum(x=>x.Total),
            comparable.Length>=3?(long)comparable.Average():null,growth,comparable.Length);
    }
}
