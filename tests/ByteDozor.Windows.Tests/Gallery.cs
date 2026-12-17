using System.IO;
using System.Net;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ByteDozor.Core;
using ByteDozor.Windows;

internal static partial class Program
{
    // Run --gallery from the repository root. Never load the desktop collector or browser settings.
    private static void Gallery(string root)
    {
        Directory.CreateDirectory("artifacts/gallery");
        var now=DateTime.Now;
        var day=DateOnly.FromDateTime(now);
        var month=day.AddDays(1-day.Day);
        var paths=new Paths(root);
        paths.Store.Load();
        var routes=new (string App,string Country,int Mb)[]{
            ("Steam","DE",800),("Chrome","RU",612),("Telegram","NL",295),("Discord","FI",182),
            ("OneDrive","US",144),("Code","GB",106),("Edge","FR",82),("Spotify","SE",49),
            ("Steam","RU",485),("Chrome","DE",224),("Chrome","JP",54),("Telegram","RU",69),
            ("Проводник","LAN",270),("Система","??",3),("Edge","RU",167),("Chrome","CA",96)
        };
        static TrafficZone Zone(string code)=>code switch{
            "RU"=>TrafficZone.Russia,"LAN"=>TrafficZone.Local,"??"=>TrafficZone.Unknown,_=>TrafficZone.Foreign
        };
        var random=new Random(20);
        var history=new List<TrafficRow>();
        for(int ago=34;ago>=0;ago--)
        {
            double scale=0.35+random.NextDouble()*1.35;
            foreach(var (app,country,mb) in routes)
            {
                long bytes=(long)(mb*1e6*scale*(0.5+random.NextDouble()));
                history.Add(new(day.AddDays(-ago),app,country,Zone(country),bytes/12,bytes,
                    random.Next(ago==0?now.Hour+1:24),$@"C:\Demo\{app}.exe"));
            }
        }
        var rows=history.ToArray();
        var current=rows.Where(r=>r.Day>=month).ToArray();
        var apps=TrafficStore.GroupApps(current);
        var prefs=new Preferences{Limit=120,PricePerGb=3,ProbeMinutes=15};
        prefs.Plus.Mbps=500;
        var budget=Budget.Calculate(now,1,apps.Sum(a=>a.Foreign),prefs.Limit);
        static void Capture(Window window,string name,int height=720)
        {
            Window? frame=null;
            if(!window.IsVisible && window.SizeToContent!=SizeToContent.Height)
            {
                var body=window.Content;
                window.Content=null;
                frame=new Window{Resources=window.Resources,Background=window.Background,Content=body,
                    Width=window.Width,Height=height,WindowStyle=WindowStyle.None,ShowActivated=false,
                    ShowInTaskbar=false,Opacity=0,FontFamily=window.FontFamily,FontSize=window.FontSize,
                    Foreground=window.Foreground};
                window=frame;
                frame.Show();
            }
            window.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            SavePreview(window,"gallery/"+name+".png",height);
            frame?.Close();
            Console.WriteLine("Rendered "+name);
        }

        var preview=new UpdatePackage("ByteDozor-win-x64","0.24.0",81800000,"",[
            "Проверка обновлений при запуске и каждые 6 часов.",
            "Напоминания о новых версиях и возможность пропустить выпуск.",
            "Проверка подписи выпуска и резервная копия перед установкой."]);
        var update=new UpdateWindow(preview,()=>Task.CompletedTask,new Version(0,23,0))
            {Opacity=0,ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None};
        update.Show();
        Capture(update,"update");
        update.Close();
        // Show() on MainWindow starts monitoring, so render its content off-screen.
        var main=new MainWindow{Width=1340};
        main.StatusDot.Fill=(Brush)main.FindResource("Mint");
        main.StatusText.Text="Сбор трафика";
        main.IpAddress.Text="203.0.113.42";
        main.IpCountry.Text="Внешний IP  ·  Россия";
        main.ToggleButton.Content="Остановить";
        main.ToggleButton.IsEnabled=main.ReportButton.IsEnabled=main.CheckButton.IsEnabled=main.ShieldButton.IsEnabled=true;
        main.ShieldBrief.Text="Включён  ·  247 за день";
        main.CountText.Text="Событий 18 562   ·   Ошибок 0   ·   Потеряно 0";
        main.GeoText.Text="Встроенная база стран загружена";
        main.TransferText.Text="↓  8,42 МБ/с     ↑  1,17 МБ/с";
        void Draw(string method,params object[] args)=>
            typeof(MainWindow).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(main,args);
        Draw("DrawTable",current,apps);
        Draw("DrawBudget",budget);
        Draw("DrawChart",current,2,day,month);
        Capture(main,"dashboard",942);
        var menu=new AppMenu(main,"Steam",@"C:\Demo\Steam.exe",()=>{});
        menu.SetValue(AppMenu.StatusProperty,"Нет доступных процессов");
        menu.Measure(new Size(340,400));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        var menuPreview=new Window{Width=menu.ActualWidth,SizeToContent=SizeToContent.Height,
            Content=new System.Windows.Shapes.Rectangle{Height=menu.ActualHeight,Fill=new VisualBrush(menu)}};
        Capture(menuPreview,"menu");
        var period=new TimeSlice(day.AddDays(-6),day);
        Capture(new PeriodWindow(day,period),"dates");
        var report=new ReportWindow(TrafficAnalysis.Create(rows,period),apps,budget,day);
        report.Reduction.SelectedIndex=1;
        Capture(report,"report",800);
        var live=new LiveWindow(false);
        long tick=Environment.TickCount64;
        for(int i=1;i<=42;i++)
        {
            int received=0,sent=0;
            for(int j=0;j<8;j++)
            {
                var (app,country,mb)=routes[j];
                var key=new EndpointKey(app,$@"C:\Demo\{app}.exe",IPAddress.Parse($"192.0.2.{10+j}"),
                    443,"TCP",new GeoResult(Zone(country),country));
                int bytes=mb*random.Next(500,14000);
                live.Buffer.Add(key,false,bytes);
                live.Buffer.Add(key,true,bytes/9);
                received+=bytes;
                sent+=bytes/9;
            }
            live.Sample(new MonitorState(DateTime.UtcNow,"Сбор трафика",2,0,0,sent,received,"",null),tick+2000*i);
        }
        Capture(live,"live",615);
        var connections=new ConnectionHistory();
        Paths.Write(Path.Combine(root,"quality.json"),Enumerable.Range(0,24).Select(i=>
            new LinkSample(DateTimeOffset.Now.AddMinutes(-15*i),true,5,random.Next(12,27),200,random.Next(83,154))).ToArray());
        connections.Quality.Start(paths,15);
        var dir=Path.Combine(root,"preview-browser");
        Paths.Write(Path.Combine(root,"shield.json"),new ShieldRules(["news.example"],["ads.example"],true)
            {Patterns=["*.ads.example","*.tracker.example"]});
        Shield.SetupBrowser(dir,true,true,root);
        var hosts=Path.Combine(root,"fake-hosts");
        File.WriteAllText(hosts,"# Demo hosts file\n");
        using var guard=new Shield(dir,new ShieldHosts(hosts),false,new TestProxy());
        guard.Load();
        guard.Stats.Restore(Enumerable.Range(0,30).Select(i=>new ShieldDay(day.AddDays(-i),
            i==0?162:random.Next(50,310),i==0?85:random.Next(30,120))).ToArray());
        var watch=new WatchWindow(rows,now,prefs,paths,connections,"RU",0,guard)
            {Opacity=0,ShowInTaskbar=false,ShowActivated=false};
        watch.Show();
        foreach(var (index,name) in new[]{(0,"summary"),(1,"map"),(3,"network"),(6,"shield")})
        {
            watch.SelectTab(index);
            Capture(watch,name,index==3?684:720);
        }
        watch.Close();
        var desk=new DeskData();
        for(int i=0;i<12;i++)
            desk.Tests.Add(new LineTest(now.AddHours(-8*i),random.Next(415,492),random.Next(312,420),18,2.1,0,10,500));
        var center=new CenterWindow(rows,prefs,paths,connections,new NetworkLedger(paths),guard,new GameSession(),0,desk,"RU")
            {Opacity=0,ShowInTaskbar=false,ShowActivated=false,Height=960,MaxHeight=1024,WindowStyle=WindowStyle.None};
        center.Show();
        foreach(var (index,name) in new[]{(11,"globe"),(0,"center"),(18,"filters"),(7,"speed"),(12,"firewall"),(5,"appearance")})
        {
            center.Select(index);
            center.Pages.Children[index].BeginAnimation(UIElement.OpacityProperty,null);
            center.Scroll.ScrollToTop();
            Capture(center,name,960);
        }
        center.Close();
    }
}
