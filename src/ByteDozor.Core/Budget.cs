namespace ByteDozor.Core;

public readonly record struct Budget(DateOnly Start, DateOnly End, long Used, long Limit, double Forecast)
{
    public double Percent => Limit <= 0 ? 0 : Used * 100d / Limit;
    public int Threshold => Percent switch { >=100 => 100, >=90 => 90, >=80 => 80, >=50 => 50, _ => 0 };
    public static DateOnly PeriodStart(DateOnly today, int day)
    {
        day = Math.Clamp(day,1,28);
        var date = new DateOnly(today.Year,today.Month,day);
        return date > today ? date.AddMonths(-1) : date;
    }
    public static Budget Calculate(DateTime now,int day,long used,decimal gb)
    {
        var start = PeriodStart(DateOnly.FromDateTime(now),day);
        var end = start.AddMonths(1);
        double elapsed = Math.Max((now-start.ToDateTime(TimeOnly.MinValue)).TotalDays,1d/24);
        return new(start,end.AddDays(-1),used,(long)(Math.Clamp(gb,0,1000000)*1000000000m),
            used * (double)(end.DayNumber-start.DayNumber) / elapsed);
    }
}
