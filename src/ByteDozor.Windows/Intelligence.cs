using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal static class Review
{
    internal static string Describe(IEnumerable<TrafficRow> rows)
    {
        var apps=TrafficStore.GroupApps(rows.Where(x=>x.Zone!=TrafficZone.Local)).OrderByDescending(x=>x.Total).ToArray();
        return apps.Length==0?"За период нет данных.":$"Всего {Format(apps.Sum(x=>x.Total))}   ·   ↑ {Format(apps.Sum(x=>x.Sent))}   ·   ↓ {Format(apps.Sum(x=>x.Received))}\n"+
            string.Join("   ·   ",apps.Take(3).Select(x=>x.App+" "+Format(x.Total)));
    }
    internal static string Compare(TrafficRow[] rows,DateTime time)
    {
        var today=DateOnly.FromDateTime(time);
        var days=rows.Where(x=>x.Zone!=TrafficZone.Local && x.Day>=today.AddDays(-7) && x.Day<=today && x.Hour>=0 && x.Hour<time.Hour)
            .GroupBy(x=>x.Day).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Total));
        var history=days.Where(x=>x.Key<today).Select(x=>x.Value).ToArray();
        if(history.Length<3 || history.Average()==0 || !days.TryGetValue(today,out long now))return "Нужно минимум три дня наблюдений и один полный час сегодня.";
        return $"Сегодня до {time.Hour:00}:00   {Format(now)}   ·   среднее по {history.Length} дням  {Format((long)history.Average())}   ·   {now/history.Average()-1:+0%;-0%;0%}";
    }
    internal static bool Spike(long bytes,IEnumerable<long> values)
    {
        var samples=values.ToArray();
        return samples.Length>=5 && bytes>=25_000_000 && bytes>samples.Average()*5;
    }
}
public partial class MainWindow
{
    private readonly HashSet<string> pendingApps=new(StringComparer.OrdinalIgnoreCase),approvedOnce=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,long> lastUploads=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,Queue<long>> uploadHistory=new(StringComparer.OrdinalIgnoreCase);
    private long spikeAt,maintenanceAt;
    private bool maintaining,readingSignatures;
    private AppUsage[] latestApps=[];
    private void MonitorApps(AppUsage[] usage,DateOnly day,long gap)
    {
        latestApps=usage;
        if(settings.PrivateScreen){pendingApps.Clear();lastUploads.Clear();uploadHistory.Clear();return;}
        if(day!=trafficDay || gap>30000 || previousApps.Count==0){lastUploads.Clear();uploadHistory.Clear();}
        var apps=usage.Where(x=>!string.IsNullOrEmpty(x.Exe) && x.Exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(x.Exe) && !x.Exe.StartsWith(@"\\")).ToArray();
        var fresh=new List<string>();
        foreach(var a in apps)
        {
            var key=a.Exe.ToUpperInvariant();
            if(!lastUploads.TryGetValue(key,out var old) && desk.PathBaseline && !desk.SeenExecutables.Contains(key))fresh.Add(a.Exe);
            if(desk.SeenExecutables.Count<10000)desk.SeenExecutables.Add(key);
            if(settings.Plus.AskApps && !settings.Plus.Approved.Contains(key) && !approvedOnce.Contains(key) &&
               desk.Undecided.Contains(key))pendingApps.Add(a.Exe);
            if(settings.Plus.SmartAlerts && lastUploads.ContainsKey(key))
            {
                if(!uploadHistory.TryGetValue(key,out var samples))uploadHistory[key]=samples=new();
                var delta=Math.Max(0,a.Sent-old);
                if(Environment.TickCount64>=spikeAt && Review.Spike(delta,samples))
                {
                    spikeAt=Environment.TickCount64+300000;
                    Tip("Всплеск отправки · "+a.App,$"Передано {Format(delta)} за {Math.Max(1,gap/1000)} с. Проверьте активные загрузки.");
                }
                samples.Enqueue(delta);if(samples.Count>20)samples.Dequeue();
            }
            lastUploads[key]=a.Sent;
        }
        if(!desk.PathBaseline && apps.Length>0){desk.PathBaseline=true;desk.Save();}
        if(fresh.Count==0)return;
        if(settings.Plus.AskApps)
        {
            int before=pendingApps.Count;
            foreach(var exe in fresh)
            {
                var key=exe.ToUpperInvariant();
                if(settings.Plus.Approved.Contains(key) || approvedOnce.Contains(key))continue;
                if(exe.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase) || exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase))continue;
                if(desk.Undecided.Count<500){pendingApps.Add(exe);desk.Undecided.Add(key);}
            }
            if(pendingApps.Count>before)Tip("Решите, разрешить ли подключение","Центр → Сетевой экран · ожидают решения "+pendingApps.Count);
        }
        desk.Save();
        if(settings.Plus.InspectSignatures && !readingSignatures)InspectNew(fresh);
    }
    private async void InspectNew(List<string> pathsToCheck)
    {
        readingSignatures=true;
        try
        {
            var results=await Privacy.Signatures(pathsToCheck.Take(40),closing.Token);
            if(settings.PrivateScreen || closing.IsCancellationRequested)return;
            var missing=results.Where(x=>x.State=="NotSigned").Select(x=>x.Name).ToArray();
            if(missing.Length>0)Tip("Новые программы без подписи",string.Join(", ",missing));
        }
        catch(Exception ex){if(!closing.IsCancellationRequested)paths.Log("Проверка подписей",ex);}
        finally{readingSignatures=false;}
    }
    private async void MaintainHistory()
    {
        maintaining=true;maintenanceAt=Environment.TickCount64+3600000;
        try
        {
            var today=DateOnly.FromDateTime(DateTime.Now);
            var monday=today.AddDays(-(((int)today.DayOfWeek+6)%7));
            bool report=settings.Plus.Reports && !settings.PrivateScreen;
            bool daily=report && desk.Daily!=today,weekly=report && desk.Weekly!=monday;
            var keep=settings.Plus.KeepDays;
            var history=await Task.Run(()=>{
                if(desk.Cleaned!=today)paths.Store.Retain(today,keep);
                return daily || weekly?paths.Store.Snapshot(monday.AddDays(-7),today.AddDays(-1),false):[];
            });
            if(closing.IsCancellationRequested)return;
            if(desk.Cleaned!=today){desk.Cleaned=today;desk.Save();}
            if(settings.PrivateScreen || !settings.Plus.Reports)return;
            if(daily)
            {
                desk.Daily=today;
                var items=history.Where(x=>x.Day==today.AddDays(-1)).ToArray();
                if(items.Length>0)desk.Note("Отчёты",$"Итоги дня · {today.AddDays(-1):dd.MM}",Review.Describe(items));
                else desk.Save();
            }
            if(weekly)
            {
                desk.Weekly=monday;
                var items=history.Where(x=>x.Day<monday).ToArray();
                if(items.Length>0)desk.Note("Отчёты",$"Итоги недели · {monday.AddDays(-7):dd.MM} – {monday.AddDays(-1):dd.MM}",Review.Describe(items));
                else desk.Save();
            }
        }
        catch(Exception ex){paths.Log("Обслуживание истории",ex);}
        finally{maintaining=false;}
    }
}
internal partial class CenterWindow
{
    private void AnalysisPage()
    {
        var today=DateOnly.FromDateTime(DateTime.Today);
        var daily=Flag("Ежедневные и еженедельные отчёты в уведомлениях",Options.Reports);
        var alerts=Flag("Предупреждать о всплесках отправки",Options.SmartAlerts);
        var day=Choice(Enumerable.Range(0,7).Select(i=>today.AddDays(-i).ToString("dd.MM.yyyy")).ToArray(),0,135);
        var app=Choice(["Все приложения"],0,240);var detail=Hint();
        var grid=Table(210,("Время","Time",1),("Программа","App",2),("Отправлено","Sent",1.3),("Получено","Received",1.3));
        var bars=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Height=70};
        TrafficStore.MinuteEntry[] log=[];
        void Render()
        {
            var chosen=app.SelectedIndex<=0?log:log.Where(x=>x.App==app.SelectedItem?.ToString()).ToArray();
            var data=chosen.GroupBy(x=>x.Minute/30).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Sent+x.Received));
            var peak=Math.Max(1,data.Values.DefaultIfEmpty(0).Max());bars.Children.Clear();
            for(int i=0;i<48;i++)
            {
                var bytes=data.GetValueOrDefault(i);
                bars.Children.Add(new Border{Height=2+68d*bytes/peak,Margin=new Thickness(1,0,1,0),CornerRadius=new CornerRadius(2),VerticalAlignment=VerticalAlignment.Bottom,
                    Background=(Brush)FindResource(bytes==0?"Line":"Cyan"),ToolTip=$"{i/2:00}:{i%2*30:00} · {Format(bytes)}"});
            }
            grid.ItemsSource=chosen.Select(x=>new{Time=$"{x.Minute/60:00}:{x.Minute%60:00}",x.App,Sent=Format(x.Sent),Received=Format(x.Received)}).ToArray();
            detail.Text=log.Length==0?"Данных за день пока нет. Поминутная история ведётся с этой версии.":$"↑ {Format(chosen.Sum(x=>x.Sent))}   ↓ {Format(chosen.Sum(x=>x.Received))}   ·   00:00 – 24:00, столбец за 30 минут";
        }
        async Task Read()
        {
            int index=day.SelectedIndex;
            var previous=app.SelectedItem as string;
            log=await Task.Run(()=>paths.Store.Minutes(today.AddDays(-index)));
            string[] names=["Все приложения",..log.Select(x=>x.App).Distinct().Order()];
            app.ItemsSource=names;app.SelectedIndex=Math.Max(0,Array.IndexOf(names,previous));Render();
        }
        day.SelectionChanged+=async (_,_)=>await Work(Read);
        app.SelectionChanged+=(_,_)=>Render();
        var summary=WatchSummary.Create(rows,DateTime.Now,prefs.StartDay,prefs.Limit,prefs.PricePerGb);
        var loaded=false;
        refreshers.Add((13,()=>{if(!loaded && IsLoaded && !busy){loaded=true;Dispatcher.BeginInvoke(new Action(async ()=>await Work(Read)));}}));
        Page(Card("Обычный расход и отклонения",Hint(Review.Compare(rows,DateTime.Now)),Hint(Review.Describe(rows.Where(x=>x.Day==today))),
            Hint(summary.Exhaustion is {} date?$"По текущему темпу зарубежный лимит будет исчерпан {date:dd.MM}.":"Превышения зарубежного лимита не ожидается или лимит не задан.")),
            Card("Поминутная история",Line(day,app,Btn("Обновить",Read)),detail,bars,grid),
            Card("Автоматический анализ",alerts,daily,Hint("Всплеск — от 25 МБ за интервал и более пяти средних значений за предыдущие интервалы. Фоновые загрузки видны в разделе «Ресурсы»."),
                Act("Сохранить",()=>{Options.SmartAlerts=alerts.IsChecked==true;Options.Reports=daily.IsChecked==true;Save();},true)));
    }
}
