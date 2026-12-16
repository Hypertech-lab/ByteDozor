using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using ByteDozor.Windows;
using ByteDozor.Core;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Contains("--process-child")) { Thread.Sleep(20000); return 0; }
        var root=Path.Combine(Path.GetTempPath(),"ByteDozor-check-"+Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var v4=IPAddress.Parse("192.168.1.5");
            var v6=IPAddress.Parse("2001:db9::1");
            var remote=IPAddress.Parse("2606:4700:4700::1111");
            var local=new HashSet<IPAddress>{v4,v6};
            if(EtwCollector.Remote(local,remote,v6)!=remote ||
               EtwCollector.Remote(local,v6,remote)!=remote ||
               EtwCollector.Remote(local,v4,v6)!=IPAddress.Loopback ||
               EtwCollector.Remote(local,remote,remote)!=null) throw new Exception("Endpoint classification");
            Console.WriteLine("PASS: IPv4/IPv6 endpoints");
            var paths=new Paths(root);
            paths.Store.Load();
            Paths.Write(paths.Settings,new Preferences{Limit=100});
            if(Paths.Read<Preferences>(paths.Settings)?.Limit!=100) throw new Exception("preferences");
            Console.WriteLine("PASS: settings");
            File.WriteAllText(paths.Pause,"paused");
            using(var engine=new MonitorEngine(paths,true))
            {
                engine.Start();
                if(!SpinWait.SpinUntil(()=>File.Exists(paths.State),TimeSpan.FromSeconds(8))) throw new Exception("service timeout");
                var state=Paths.Read<MonitorState>(paths.State);
                if(state is not {Status:"Остановлен", Events:0}) throw new Exception("service pause");
                Console.WriteLine("PASS: paused background collector and service status");
            }
            File.Delete(paths.Pause);
            using(var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                SelfCheck.SendAsync(timeout.Token).GetAwaiter().GetResult();
            Console.WriteLine("PASS: self-check local TCP and UDP transfer");
            var day=DateOnly.FromDateTime(DateTime.Now);
            paths.Store.Add(day,"Example",GeoResult.Local,true,20,1,@"C:\One\app.exe");
            paths.Store.Add(day,"Example",GeoResult.Local,true,10,1,@"C:\Two\app.exe");
            paths.Store.Add(day,"Example",GeoResult.Unknown,true,60,1,@"C:\One\app.exe");
            if(SelfCheck.LocalBytes(paths.Store,day,@"C:\One\app.exe")!=20)
                throw new Exception("self-check picked up unrelated traffic");
            Console.WriteLine("PASS: self-check isolates local traffic for the running executable");
            var ipv4=PublicIp.Parse("""{"ok":true,"ip":"8.8.8.8","country":"us"}""");
            if(ipv4.Country!="US" || ipv4.Address.ToString()!="8.8.8.8" || string.IsNullOrEmpty(ipv4.CountryName))
                throw new Exception("IPv4 label");
            var ipv6=PublicIp.Parse("""{"ok":true,"ip":"2606:4700:4700::1111","country":""}""");
            if(ipv6.Country.Length!=2 || ipv6.Address.AddressFamily!=AddressFamily.InterNetworkV6)
                throw new Exception("IPv6 country fallback");
            Console.WriteLine("PASS: public IPv4 and IPv6, local country fallback");
            foreach(string response in new[]{"""{"ok":false}""","""{"ok":true,"ip":"bad"}""","""{"ok":true,"ip":"10.1.2.3"}"""})
            {
                try { PublicIp.Parse(response); throw new Exception("Accepted invalid IP"); }
                catch(InvalidDataException) { }
            }
            Console.WriteLine("PASS: missing, malformed and local addresses refused");
            var watchRoutes=new RouteWatch();
            var known=new TrafficRow(day.AddDays(-30),"Browser","DE",TrafficZone.Foreign,20,80,1,"a");
            var first=known with{Day=day,Country="FI"};
            if(watchRoutes.Observe(day,[known]).Length!=0 ||
               watchRoutes.Observe(day,[known with{Day=day,Exe="A"},first,first,first with{Zone=TrafficZone.Local,Country="LAN"}]).Length!=1 ||
               watchRoutes.Observe(day,[first]).Length!=0 ||
               watchRoutes.Observe(day.AddDays(31),[first with{Day=day.AddDays(31)}]).Length!=1)
                throw new Exception("route alerts");
            Console.WriteLine("PASS: silent baseline, new destinations, expiry and duplicate suppression");
            var buffer=new LiveBuffer();
            var key=new EndpointKey("A","a",remote,443,"TCP",new(TrafficZone.Foreign,"DE"));
            Parallel.For(0,10000,n=>buffer.Add(key,n%2==0,42));
            if(buffer.Drain()[key]!=new Flow(210000,210000) || buffer.Drain().Count!=0)
                throw new Exception("live counters");
            Console.WriteLine("PASS: parallel traffic totals and atomic drain");
            for(int n=0;n<5000;n++) buffer.Add(key with{Port=n},true,30);
            var frame=buffer.Drain();
            if(frame.Count>LiveBuffer.Capacity+1 || frame.Sum(x=>x.Value.Total)!=150000)
                throw new Exception("live cap");
            Console.WriteLine("PASS: live buffer bounded without losing totals");
            var march=new DateOnly(2028,3,1);
            if(MainWindow.RangeFor(6,march,march)!=(march.AddMonths(-1),march.AddDays(-1)) ||
                MainWindow.RangeFor(5,march,march)!=(march.AddDays(-29),march) ||
                MainWindow.RangeFor(4,march,march)!=(march.AddDays(-1),march.AddDays(-1)) ||
                MainWindow.RangeFor(7,day,day.AddDays(-5))!=(day.AddDays(-5),day))
                throw new Exception("report presets");
            Console.WriteLine("PASS: yesterday, leap month, 30 days and billing cycle");
            var adapters=new ConnectionHistory();
            adapters.Record([new("a","Test","Wi-Fi",100,100)],true,null,1000);
            adapters.Record([new("a","Test","Wi-Fi",5100,3100)],true,null,3000);
            if(adapters.Adapters.Single().Total!=BytesConverter.Format(8000) ||
                adapters.Adapters.Single().Down!=BytesConverter.Format(1500)+"/с") throw new Exception("adapter rate");
            adapters.Record([new("a","Test","Wi-Fi",5,3)],false,null,5000);
            if(adapters.Adapters.Single().Total!=BytesConverter.Format(8000) || !adapters.Journal.Contains("Нет доступной")) throw new Exception("adapter reset");
            if(ConnectionHistory.Kind(System.Net.NetworkInformation.NetworkInterfaceType.Ethernet,"Wintun")!="VPN / туннель")
                throw new Exception("adapter classification");
            Console.WriteLine("PASS: adapter deltas, resets, tunnel and disconnection");
            const string releases="""
              [{"tag_name":"v10.1.0","draft":true,"assets":[]},{"tag_name":"v4.2.0","draft":false,"assets":[]},
               {"tag_name":"v1.9.0","draft":false,"assets":[{"name":"ByteDozor-Setup-1.9.0.exe","state":"uploaded"}]},
               {"tag_name":"v1.10.0","draft":false,"assets":[{"name":"ByteDozor-Setup-1.10.0.exe","state":"uploaded"}]}]
              """;
            if(ReleaseCheck.Latest(releases)!=new Version(1,10,0)) throw new Exception("wrong release");
            Console.WriteLine("PASS: numeric version selection ignores drafts and missing payloads");
            string fake=Path.Combine(root,"Example with spaces.exe");
            File.WriteAllText(fake,"");
            var qos=Bandwidth.Command(fake,3200,1,false);
            if(qos.Environment["BYTEDOZOR_RATE"]!="3200000000" || qos.ArgumentList.Any(x=>x.Contains(fake)) ||
               Bandwidth.Name(fake)!=Bandwidth.Name(fake.ToUpperInvariant())) throw new Exception("QoS command");
            try {Bandwidth.Command(fake,0,0,false);throw new Exception("empty policy");}
            catch(ArgumentException){}
            Console.WriteLine("PASS: QoS options and path isolation (no policy applied)");
            if(args.Contains("--ip-live"))
            {
                var live=PublicIp.GetAsync(CancellationToken.None).GetAwaiter().GetResult();
                if(live.Country.Length!=2 || string.IsNullOrEmpty(live.CountryName)) throw new Exception("Country lookup");
                Console.WriteLine("PASS: live public IP and country (values withheld)");
            }
            if(args.Contains("--plan"))
            {
                var db=GeoIpService.Database;
                if(db.Count<100000 || db.Lookup(IPAddress.Parse("77.88.8.8")).Zone!=TrafficZone.Russia ||
                   db.Lookup(IPAddress.Parse("2606:4700:4700::1111")).Zone!=TrafficZone.Foreign)
                    throw new Exception("Embedded IPv4/IPv6 database");
                Console.WriteLine($"PASS: embedded countries, {db.Count} ranges");
                var batches=AccessRules.Plan(Path.ChangeExtension(typeof(Program).Assembly.Location,".exe"));
                if(batches.Length==0 || batches.Any(b=>b.Length>30000 || b.Contains('*')))
                    throw new Exception("GeoIP rule plan");
                Console.WriteLine($"PASS: embedded database, {batches.Length} firewall batches (preview only)");
            }
            if(args.Contains("--ui"))
            {
                var app=new Application();
                var w=new MainWindow();
                var dialog=new OptionsWindow(new Preferences(),null,paths);
                foreach(var window in new Window[]{w,dialog})
                {
                    window.Measure(new Size(1280,768));
                    window.Arrange(new Rect(0,0,1280,768));
                    window.UpdateLayout();
                }
                Console.WriteLine("PASS: WPF initialization");
                if(w.Icon==null || dialog.Icon==null || w.Owl.Source==null)
                    throw new Exception("Missing window icon or owl");
                foreach(int size in new[]{16,20,24,32,48,64})
                {
                    using var icon=MainWindow.LoadTrayIcon(size);
                    if(icon.Width!=size || icon.Height!=size) throw new Exception("Tray icon size");
                }
                Console.WriteLine("PASS: window icons and six tray resolutions");
                var watch=(System.Windows.Media.Animation.Storyboard)w.FindResource("Watch");
                watch.Begin(w,true);
                watch.SeekAlignedToLastTick(w,TimeSpan.FromSeconds(1.08),System.Windows.Media.Animation.TimeSeekOrigin.BeginTime);
                if(w.Glints.Opacity<0.9 || w.LeftSpark.Width<10 || w.RightSpark.Width<10)
                    throw new Exception("Eye animation");
                watch.SeekAlignedToLastTick(w,TimeSpan.FromSeconds(2),System.Windows.Media.Animation.TimeSeekOrigin.BeginTime);
                if(w.Glints.Opacity!=0) throw new Exception("Sparkle did not fade");
                watch.Remove(w);
                Console.WriteLine("PASS: animated eye glints and fade");
                w.PeriodBox.ApplyTemplate();
                if(w.PeriodBox.Template.FindName("DropPanel",w.PeriodBox) is not System.Windows.Controls.Border ||
                   w.PeriodBox.Items.Count!=8 || w.PeriodBox.SelectedIndex!=2)
                    throw new Exception("Period template");
                w.PeriodBox.SelectedIndex=0;
                if(w.PeriodBox.Text!="Сегодня") throw new Exception("Period selection");
                Console.WriteLine("PASS: custom period selector and selection");
                var history=new[]{first,first with{Day=day.AddDays(-1),Received=40}};
                var report=new ReportWindow(TrafficAnalysis.Create(history,new(day,day)),
                    TrafficStore.GroupApps([first]),new Budget(day,day.AddDays(9),100,150,200),day);
                if(report.Routes.Items.Count!=1 || !report.Prediction.Text.Contains("150 Б") ||
                   !report.Change.Text.Contains("+40")) throw new Exception("report values");
                report.Reduction.SelectedIndex=3;
                if(!report.Prediction.Text.Contains("100 Б") || report.ConfigurePath!="a") throw new Exception("report what if");
                report.NewOnly.IsChecked=true;
                if(report.Routes.Items.Count!=0) throw new Exception("new route filter");
                report.NewOnly.IsChecked=false;
                report.Search.Text="ZZZ";
                if(report.Routes.Items.Count!=0 || report.Reduction.IsEnabled) throw new Exception("report filter");
                report.Search.Text="fi";
                if(report.Routes.Items.Count!=1) throw new Exception("country search");
                Console.WriteLine("PASS: analysis UI, forecast, route and country filters");
                var live=new LiveWindow(false);
                var tick=Environment.TickCount64;
                live.Buffer.Add(key,true,2000);
                live.Buffer.Add(key with{Port=80,Geo=GeoResult.Local},false,1000);
                var sample=new MonitorState(DateTime.UtcNow,"Сбор трафика",2,0,0,1000,500,"",null);
                live.Sample(sample,tick+2000);
                if(live.Activity.Items.Count!=1 || !live.Meter.Text.Contains("3,00")) throw new Exception("app totals");
                live.Activity.SelectedIndex=0;
                if(!live.Peak.Text.StartsWith("A   ·") || live.All.Visibility!=Visibility.Visible) throw new Exception("per app focus");
                Press(live.All);
                if(live.All.Visibility!=Visibility.Collapsed) throw new Exception("clear graph filter");
                Console.WriteLine("PASS: per-app graph and return to overall rates");
                live.Mode.SelectedIndex=1;
                if(live.Activity.Items.Count!=2) throw new Exception("endpoints");
                live.Foreign.IsChecked=true;
                if(live.Activity.Items.Count!=1) throw new Exception("foreign");
                live.Query.Text="80";
                if(live.Activity.Items.Count!=0) throw new Exception("port");
                live.Query.Text="";
                live.Sample(sample,tick+4000);
                if(live.Download.Points.Count!=2) throw new Exception("chart");
                live.Sample(sample,tick+66000);
                if(live.Download.Points.Count!=1) throw new Exception("chart window");
                Console.WriteLine("PASS: live grouping, port and zone filters, 60 second chart");
                void Press(System.Windows.Controls.Button b)=>b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Press(live.Mini);
                if(!live.Topmost || live.Activity.Visibility!=Visibility.Collapsed) throw new Exception("mini");
                Press(live.Mini); Press(live.Reset);
                if(live.Topmost || live.Activity.Items.Count!=0 || live.Download.Points.Count!=0) throw new Exception("reset");
                if(new LiveWindow(true).Tools.Visibility!=Visibility.Collapsed) throw new Exception("service");
                Console.WriteLine("PASS: compact mode, reset and service display");
                var localTime=new DateTime(2026,12,16,8,0,0);
                var night=new TrafficRow(DateOnly.FromDateTime(localTime),"Example","DE",TrafficZone.Foreign,1,2,2);
                var hub=new WatchWindow([night,night with{Country="RU",Zone=TrafficZone.Russia}],localTime,
                    new Preferences{Limit=2},paths,adapters,"RU",0);
                hub.Measure(new Size(1080,700));hub.Arrange(new Rect(0,0,1080,700));hub.UpdateLayout();
                if(hub.Days.Children.Count!=35 || hub.NightGrid.Items.Count!=1)throw new Exception("summary window");
                Console.WriteLine("PASS: 35 days and last night aggregation");
                hub.SelectTab(1);
                hub.UpdateLayout();
                if(hub.World.Children.Count<220 || hub.Places.Children.Count!=2 || !hub.FocusTitle.Text.Contains("Германия"))
                    throw new Exception("world geometry");
                hub.MapPeriod.SelectedIndex=0;
                if(hub.Places.Children.Count!=2)throw new Exception("map period");
                for(int tab=2;tab<=5;tab++){hub.SelectTab(tab);hub.UpdateLayout();}
                Console.WriteLine("PASS: offline map, country selection and six watch pages");
                foreach(int theme in new[]{1,2,0})
                {
                    Palette.Use(theme);
                    var color=((System.Windows.Media.SolidColorBrush)w.Background).Color;
                    if(color.R!=(theme switch{1=>0,2=>240,_=>6}))throw new Exception("theme colors");
                }
                Console.WriteLine("PASS: night, AMOLED and light themes");
                var hidden=new LiveWindow(false,true);
                if(hidden.Mode.Items.Count!=1)throw new Exception("address privacy");
                if(dialog.Updates.IsChecked!=false || dialog.Morning.IsChecked!=false)throw new Exception("optional settings defaults");
                Console.WriteLine("PASS: presentation mode and opt-in defaults");
                CheckProcessMenu(w);
                if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000) && !SystemParameters.HighContrast)
                {
                    foreach(var window in new Window[]{w,dialog})
                    {
                        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
                        if(!TitleBar.Apply(window)) throw new Exception("Window caption colors");
                    }
                    Console.WriteLine("PASS: Windows 11 title bar colors for both windows");
                }
            }
            if(args.Contains("--etw"))
            {
                using var collector=new EtwCollector(paths.Store,(stage,e)=>Console.WriteLine(stage+": "+e.Message));
                collector.Start();
                for(int i=0;i<60 && collector.Running && collector.Status!="Сбор трафика";i++) Thread.Sleep(100);
                if(!collector.Running || collector.Status!="Сбор трафика") throw new Exception(collector.Status);
                foreach(var ip in new[]{IPAddress.Loopback,IPAddress.IPv6Loopback})
                {
                    if(ip.AddressFamily==AddressFamily.InterNetworkV6 && !Socket.OSSupportsIPv6) continue;
                    using var listener=new TcpListener(ip,0);
                    listener.Start();
                    using var client=new TcpClient(ip.AddressFamily);
                    client.Connect((IPEndPoint)listener.LocalEndpoint);
                    using var server=listener.AcceptTcpClient();
                    var data=new byte[8192];
                    client.GetStream().Write(data);
                    server.GetStream().ReadExactly(data);
                    using var udp=new UdpClient(new IPEndPoint(ip,0));
                    udp.Client.ReceiveTimeout=2500;
                    using var sender=new UdpClient(ip.AddressFamily);
                    sender.Send(data,1024,(IPEndPoint)udp.Client.LocalEndPoint!);
                    IPEndPoint? from=null;
                    udp.Receive(ref from);
                }
                Thread.Sleep(3000);
                collector.Stop();
                var own=paths.Store.Snapshot().Where(x=>x.Zone==TrafficZone.Local &&
                    x.App==System.Diagnostics.Process.GetCurrentProcess().ProcessName).Sum(x=>x.Total);
                Console.WriteLine($"ETW events {collector.Accepted}, own local bytes {own}, errors {collector.Errors}, lost {collector.Lost}");
                if(collector.Accepted==0 || own==0 || collector.Errors!=0 || collector.Lost!=0) throw new Exception("ETW: check loopback and event counters");
                Console.WriteLine("PASS: ETW loopback");
            }
            return 0;
        }
        catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        finally {Directory.Delete(root,true);}
    }

    private static void CheckProcessMenu(MainWindow owner)
    {
        var exe=Path.ChangeExtension(typeof(Program).Assembly.Location,".exe");
        if(ProcessActions.CanInspect("") || ProcessActions.CanInspect(Path.Combine(Environment.SystemDirectory,"svchost.exe")) ||
           ProcessActions.CanInspect(Path.Combine(AppContext.BaseDirectory,"ByteDozor.exe")))
            throw new Exception("Unsafe process target");
        var menu=new AppMenu(owner,"Пример","",()=>{});
        menu.ApplyTemplate();
        menu.RefreshTargetsAsync().GetAwaiter().GetResult();
        if(menu.Terminate.IsEnabled || menu.Limits.IsEnabled || menu.CopyPath.IsEnabled)
            throw new Exception("Missing executable should disable actions");
        Console.WriteLine("PASS: menu protects system processes and missing paths");

        System.Diagnostics.Process Child()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,"--process-child")
            {UseShellExecute=false,CreateNoWindow=true})!;
        using var first=Child();
        using var other=Child();
        try
        {
            ProcessTarget[] targets=[];
            if(!SpinWait.SpinUntil(()=>
            {
                targets=ProcessActions.Find(exe).Where(t=>t.Pid==first.Id || t.Pid==other.Id).ToArray();
                return targets.Length==2;
            },TimeSpan.FromSeconds(5))) throw new Exception("Missing test children");
            var activeMenu=new AppMenu(owner,"Проверка",exe,()=>{});
            var frame=new System.Windows.Threading.DispatcherFrame();
            activeMenu.Dispatcher.InvokeAsync(async () =>
            {
                try { await activeMenu.RefreshTargetsAsync(); }
                finally { frame.Continue=false; }
            });
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            if(!activeMenu.Terminate.IsEnabled || !activeMenu.CopyPath.IsEnabled || !activeMenu.Limits.IsEnabled)
                throw new Exception("Menu did not find the running executable");
            Console.WriteLine("PASS: active process menu actions enabled");
            var dialog=new EndProcessWindow(targets);
            if(dialog.Selected!=null || dialog.EndButton.IsEnabled) throw new Exception("Implicit PID selection");
            dialog.Instances.SelectedIndex=1;
            if(dialog.Selected!=targets[1] || !dialog.EndButton.IsEnabled) throw new Exception("PID selection");
            var target=targets.Single(t=>t.Pid==first.Id);
            if(new EndProcessWindow([target]).Selected!=target) throw new Exception("Single PID selection");
            Console.WriteLine("PASS: explicit choice between multiple process instances");
            if(ProcessActions.End(target with {StartedUtc=target.StartedUtc.AddSeconds(-1)}) ||
               ProcessActions.End(target with {Exe=Path.Combine(Path.GetTempPath(),Path.GetFileName(exe))}) || first.HasExited)
                throw new Exception("Mismatched process identity");
            Console.WriteLine("PASS: stale PID and mismatched executable refused");
            if(!ProcessActions.End(target) || !first.HasExited || other.HasExited || ProcessActions.End(target))
                throw new Exception("Process targeting");
            Console.WriteLine("PASS: termination limited to the selected test child");
        }
        finally
        {
            foreach(var child in new[]{first,other})
                if(!child.HasExited) child.Kill();
        }
    }
}
