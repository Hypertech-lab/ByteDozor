using System.IO;
using System.Net;
using System.Net.Http;
using ByteDozor.Core;
using ByteDozor.Windows;

internal static class ActivityTests
{
    private static void Check(bool good,string title)
    {if(!good)throw new Exception(title);Console.WriteLine("PASS: "+title);}
    private sealed class Server : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            var url=request.RequestUri!;
            Check(url.Host=="speedtest.selectel.ru" && url.Scheme=="https","fixed speed test target");
            if(request.Method==HttpMethod.Post)
            {
                Check(url.AbsolutePath=="/empty.php","Selectel upload path");
                Check((await request.Content!.ReadAsByteArrayAsync(token)).Length==2000000,"speed test fixed upload size");
                return new(HttpStatusCode.OK);
            }
            int count=url.AbsolutePath switch{"/10MB"=>10485834,"/empty.php"=>0,_=>throw new Exception("unexpected speed path")};
            return new(HttpStatusCode.OK){Content=new ByteArrayContent(new byte[count])};
        }
    }
    internal static async Task Run(Paths paths,string[] args)
    {
        Check(paths.Store.QuickCheck()=="ok","SQLite history integrity check");
        var speed=await LineMeter.Run(300,default,new Server());
        Check(speed.Down>0 && speed.Up>0 && speed.Count==0 && speed.Loss=="—","offline speed test and unavailable ICMP");
        Check(LineMeter.Jitter([25,10,15])==10 && LineMeter.Jitter([])==null,"jitter ignores missing samples");
        var start=new DateTime(2026,12,1,11,20,0);
        var result=Enumerable.Range(0,6).Select(i=>speed with{At=start.AddDays(i).AddHours(i/3),Down=i>=3?100:i+10}).ToArray();
        Check(LineMeter.Best(result).Contains("12:00") && LineMeter.Report(result).Contains("300"),"hourly stability and provider report");
        var list=Devices.Parse("00-00-0C-00-00-11|192.168.0.1\n00-00-0C-00-00-11|192.168.0.2\nFF-FF-FF-FF-FF-FF|192.168.0.255\n12-00-00-00-00-01|8.8.8.8");
        Check(list.Length==1 && Devices.Vendor(list[0].Mac).Contains("Cisco",StringComparison.OrdinalIgnoreCase) && Devices.Vendor("02:00:00:00:00:00").Contains("Частный"),"passive cache filters and embedded IEEE lookup");
        var data=DeskData.Load(paths);int alerts=0;
        data.Update(list,start,(_,_)=>alerts++);
        data.Update([..list,("02-44-77-11-22-33","10.0.0.1")],start.AddMinutes(5),(_,_)=>alerts++);
        Check(alerts==1 && data.Devices.Single(d=>d.Mac==list[0].Mac).Visits==2,"device baseline, new neighbor and return");
        data.Note("Сеть","Изменение IP","network");
        Check(DeskData.Load(paths).Find("Сеть","ip").Length==1 && data.Find("Игры","").Length==0,"local activity persistence and search");
        var day=new DateOnly(2026,12,1);
        var totals=WindowUsage.For([new(day,"a","DE",TrafficZone.Foreign,0,1000000000),new(day.AddDays(-1),"b","RU",TrafficZone.Russia,0,123),new(day,"c","",TrafficZone.Local,999,999)],day,new(){DayGb=1});
        Check(totals[0].Over && totals[1].Bytes==1000000123 && totals[2].Bytes==1000000000,"calendar caps exclude LAN across month boundary");
        var schedule=new SaveRule("app.exe",23,8,false);
        Check(schedule.Matches(23,false) && schedule.Matches(7,false) && !schedule.Matches(8,false),"overnight restrictions");
        var economy=new Economy();var actions=new List<bool>();
        Task Change(string app,bool remove){actions.Add(remove);return Task.CompletedTask;}
        await economy.Sync([schedule with{Mobile=true}],true,false,Change);
        await economy.Sync([schedule with{Mobile=true}],true,false,Change);
        await economy.Sync([],false,true,Change);
        Check(actions.SequenceEqual([false,true]) && !economy.Pending,"mobile policy idempotent and reverted on exit");
        Check(Earth.Unit(new(540,270)).Z==1 && Math.Abs(Earth.Unit(new(0,0)).Y-1)<.001,"globe projection equator and pole");
        Check(new RunningApp(1,"bg3_dx11.exe").Game(""),"extended foreground game detection");
        Check(Labels.T("Защита")=="Защита","Russian labels by default");
        Labels.English=true;
        Check(Labels.T("Защита")=="Protection","English navigation");
        Labels.English=false;
        if(args.Contains("--extra-feeds"))
            for(int i=0;i<3;i++)Check((await Shield.DownloadExtra(i,default)).Length>=30,"optional live validation of subscription "+i);
    }
}
