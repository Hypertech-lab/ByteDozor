using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

public partial class MainWindow
{
    private DeskData desk=new();
    private readonly Economy economy=new();
    private bool? connected;
    private long nextNeighbors,nextCaps,blockCount=-1,nextShieldNote,happyUntil,threatUntil;
    private bool checkingCaps,capExceeded;
    private System.Net.IPAddress? previousIp;
    private string lastProblem="";
    private void ActivityPulse(MonitorState? state,long now)
    {
        if(finishing || closing.IsCancellationRequested)return;
        if(!maintaining && now>=maintenanceAt)MaintainHistory();
        if(Palette.Active!=ThemeIndex())Palette.Use(ThemeIndex());
        PlayPulse();
        int waiting=settings.Plus.AskApps && !settings.PrivateScreen?pendingApps.Count:0;
        CenterButton.Content=Labels.T("Центр")+(waiting==0?"":" · "+waiting);
        DrawMini(state);
        if(ledger?.Online is bool online && connected!=online)
        {
            if(connected!=null)
            {
                if(online)happyUntil=now+7000;
                desk.Note("Сеть",online?"Интернет восстановлен":"Соединение потеряно","Изменился статус подключения Windows.");
            }
            connected=online;
        }
        if(!settings.PrivateScreen && settings.Plus.Neighbors && now>=nextNeighbors && !desk.Scanning)
        {
            nextNeighbors=now+60000;
            _=desk.Scan(closing.Token,(a,b)=>Tip(a,b));
        }
        if(now>=nextCaps && !checkingCaps && state!=null)
        {
            nextCaps=now+60000;
            if(settings.Plus.DayGb+settings.Plus.WeekGb+settings.Plus.MonthGb>0)CheckCaps();
            else capExceeded=false;
        }
        if(!economy.Busy && (settings.Plus.Schedule.Count>0 || economy.Pending))
            _=economy.Sync(settings.Plus.Schedule,ledger?.MobileActive==true);
        if(lastProblem!=economy.Problem)
        {
            lastProblem=economy.Problem;
            if(lastProblem!="")Tip("Расписание",lastProblem);
        }
        if(shield!=null && now>=nextShieldNote)
        {
            var total=shield.Stats.Totals(DateOnly.FromDateTime(DateTime.Now)).Today.Total;
            if(blockCount>=0 && total>blockCount)desk.Note("Щит","Заблокировано запросов · "+(total-blockCount),"С начала дня · "+total);
            blockCount=total;nextShieldNote=now+60000;
        }
    }
    private async void CheckCaps()
    {
        checkingCaps=true;
        try
        {
            var today=DateOnly.FromDateTime(DateTime.Today);
            var data=await Task.Run(()=>paths.Store.Snapshot(today.AddDays(-Math.Max(today.Day-1,6)),today,false));
            if(closing.IsCancellationRequested)return;
            var usage=WindowUsage.For(data,today,settings.Plus);
            capExceeded=usage.Any(x=>x.Over);
            foreach(var window in usage)
            {
                if(!window.Over || desk.LimitMarks.GetValueOrDefault(window.Title)==window.Mark)continue;
                desk.LimitMarks[window.Title]=window.Mark;
                Tip("Лимит · "+window.Title,Format(window.Bytes)+" из "+window.Cap+" ГБ");
            }
        }
        catch(Exception ex){paths.Log("Лимиты",ex);}
        finally{checkingCaps=false;}
    }
    private void Discover(Dictionary<string,long> apps)
    {
        if(settings.PrivateScreen)return;
        bool baseline=desk.Programs.Count==0;
        var added=apps.Keys.Where(x=>desk.Programs.Count<10000 && desk.Programs.Add(x.ToUpperInvariant())).ToArray();
        if(added.Length==0)return;
        if(baseline)desk.Save();
        else desk.Note("Программы","Новые программы с интернетом · "+added.Length,string.Join(", ",added.Take(30)));
    }
    private async Task CounterCheck(bool repair)
    {
        if(!repair || paths.ServiceMode || File.Exists(paths.Pause))return;
        var state=ReadMonitorState();
        if(state!=null && DateTime.UtcNow-state.Utc<TimeSpan.FromSeconds(15) && state.Status=="Сбор трафика")return;
        var old=engine;engine=null;
        if(old!=null)await Task.Run(old.Dispose);
        engine=new(paths,false);
        engine.Watch(live?.Buffer);
        engine.Start();await Task.Delay(1800,closing.Token);
    }
    private async Task<string> DiagnoseCounter(bool repair)
    {
        if(File.Exists(paths.Pause))return "Сбор приостановлен пользователем";
        await CounterCheck(repair);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        timeout.CancelAfter(12000);
        var day=DateOnly.FromDateTime(DateTime.Now);
        Task<long> Read()=>Task.Run(()=>SelfCheck.LocalBytes(paths.Store,day,Environment.ProcessPath!));
        long before=await Read();
        await SelfCheck.SendAsync(timeout.Token);
        for(int i=0;i<12;i++)
        {
            await Task.Delay(500,timeout.Token);
            if(await Read()>before)return "Обмен учтён. "+(ReadMonitorState()?.GeoReady==true?"База стран загружена.":"База стран недоступна.");
        }
        return "Тестовый обмен не обнаружен. "+(ReadMonitorState()?.Problem??"Проверьте состояние службы и права на сбор.");
    }
}
