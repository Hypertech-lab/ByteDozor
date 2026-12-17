using ByteDozor.Core;
using Forms=System.Windows.Forms;

namespace ByteDozor.Windows;

// Start silently from observed application/country pairs. No network queries.
internal sealed class RouteWatch
{
    private readonly Dictionary<(string,string,string),DateOnly> seen=new();
    internal DateOnly? LastDay {get;private set;}
    internal TrafficRow[] Observe(DateOnly today,IEnumerable<TrafficRow> rows)
    {
        bool baseline=LastDay==null || LastDay>today;
        if(baseline) seen.Clear();
        if(LastDay!=today)
            foreach(var key in seen.Where(p=>p.Value<today.AddDays(-30)).Select(p=>p.Key).ToArray())
                seen.Remove(key);
        var fresh=new List<TrafficRow>();
        foreach(var row in rows.OrderBy(x=>x.Day))
        {
            if(row.Zone!=TrafficZone.Foreign || row.Day<today.AddDays(-30) || row.Day>today || row.Total<=0) continue;
            var key=(row.App.ToUpperInvariant(),row.Exe.ToUpperInvariant(),row.Country);
            if(!baseline && !seen.ContainsKey(key)) fresh.Add(row);
            seen[key]=row.Day;
        }
        LastDay=today;
        return fresh.OrderByDescending(x=>x.Total).ToArray();
    }
}

public partial class MainWindow
{
    private RouteWatch? watchRoutes;
    private long checkRoutesAt;
    private void NotifyRoutes(DateOnly today, TrafficRow[] rows)
    {
        var watch=watchRoutes??=new RouteWatch();
        checkRoutesAt=Environment.TickCount64+30000;
        var changes=watch.Observe(today,rows);
        if(changes.Length==0) return;
        var first=changes[0];
        var more=changes.Length>1?$"  ·  ещё {changes.Length-1}":"";
        if(game.Quiet)return;
        tray.ShowBalloonTip(7000,"Новое зарубежное направление",
            $"{first.App} → {PublicIp.PlaceName(first.Country)}{more}. Откройте «Разбор» за сегодня.",Forms.ToolTipIcon.Info);
    }
}
