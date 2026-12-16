using System.ServiceProcess;
using System.Text.Json;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed class Preferences
{
    public decimal Limit { get; set; }
    public int StartDay { get; set; } = 1;
    public bool AutoGeo { get; set; }
    public bool CloseToTray { get; set; }
    public bool Asked { get; set; }
    public Dictionary<string,decimal> AppLimits { get; set; } = new();
    public Dictionary<string,string> Alerts { get; set; } = new();
    public HashSet<string> Exceptions { get; set; } = new();
}

internal sealed class Paths
{
    public const string ServiceName = "ByteDozorMonitor";
    public static readonly string Local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ByteDozor");
    public static readonly string Installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"ByteDozor");
    public static bool InProgramFiles => string.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),Installed,StringComparison.OrdinalIgnoreCase);
    public bool ServiceMode => InProgramFiles && File.Exists(Path.Combine(Installed,"service.enabled"));
    public string Root { get; }
    public string Geo => Path.Combine(Root,"dbip-country.csv.gz");
    public string Pause => Path.Combine(Root,"pause");
    public string Settings => Path.Combine(Root,"settings.json");
    public string State => Path.Combine(Root,"status.json");
    public string LogFile => Path.Combine(Root,"ByteDozor.log");
    public TrafficStore Store { get; }
    public Paths(string? root = null)
    {
        // Preserve the shared directory for legacy installations and Windows services.
        var shared = Path.Combine(Installed,"Data");
        Root = root ?? (InProgramFiles && (ServiceMode || Directory.Exists(shared)) ? shared : Local);
        Store = new(Path.Combine(Root,"traffic.db"));
    }
    public void LoadHistory()
    {
        SeedGeo(Path.Combine(AppContext.BaseDirectory,"GeoIP","dbip-country.csv.gz"));
        var history = Path.Combine(Root,"traffic.json");
        if (!File.Exists(history) && !File.Exists(Store.Path) && Root == Local)
        {
            var previous = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GeoTraffic","traffic.json");
            if (File.Exists(previous))
            {
                Directory.CreateDirectory(Root);
                File.Copy(previous,history);
            }
        }
        Store.Load(history);
    }
    internal void SeedGeo(string source)
    {
        if (File.Exists(Geo) || !File.Exists(source)) return;
        Directory.CreateDirectory(Root);
        var temp = Path.Combine(Root,Guid.NewGuid()+".tmp");
        try
        {
            File.Copy(source,temp);
            try { File.Move(temp,Geo); }
            catch (IOException) when (File.Exists(Geo)) { }
        }
        finally { File.Delete(temp); }
    }
    public static void Write<T>(string file,T data)
    {
        var temp=file+"."+Guid.NewGuid()+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(data));
            File.Move(temp,file,true);
        }
        finally { File.Delete(temp); }
    }
    public static T? Read<T>(string file) where T:class
    {
        if(!File.Exists(file)) return null;
        using var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        return JsonSerializer.Deserialize<T>(f);
    }
    public void Log(string stage,Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Root);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length>1048576) File.Move(LogFile,LogFile+".old",true);
            File.AppendAllText(LogFile,$"{DateTimeOffset.Now:O}  {stage}  {ex.GetType().Name}  {ex.GetBaseException().Message}{Environment.NewLine}");
        }
        catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
}

internal record MonitorState(DateTime Utc,string Status,long Events,long Errors,long Lost,long Up,long Down,string Geo,string? Problem,bool GeoReady=false);
internal sealed class MonitorEngine(Paths paths, bool service) : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly EtwCollector collector = new(paths.Store,paths.Log);
    private Task? worker;
    public volatile MonitorState? Latest;
    public void Start() => worker ??= Task.Run(Work);
    private async Task Work()
    {
        var token=stop.Token;
        var geo=new GeoIpService(paths.Root);
        DateTime? geoTime=null;
        string geoLabel="GeoIP не загружена";
        string? geoProblem=null;
        long sent=0,received=0, tick=Environment.TickCount64, nextTry=0;
        DateTime nextBackup=DateTime.MinValue, nextAuto=DateTime.MinValue;
        Task? update=null;
        void Publish(string? problem=null)
        {
            var now=Environment.TickCount64;
            var seconds=Math.Max(0.1,(now-tick)/1000d);
            var a=collector.Sent; var b=collector.Received;
            Latest=new(DateTime.UtcNow,collector.Status,collector.Accepted,collector.Errors,collector.Lost,
                (long)((a-sent)/seconds),(long)((b-received)/seconds),geoLabel,problem??geoProblem,geoTime.HasValue && geoProblem==null);
            tick=now; sent=a; received=b;
            if(service) Paths.Write(paths.State,Latest);
        }
        try
        {
            using var exclusive = File.Open(Path.Combine(paths.Root,"collector.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            try
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        var version=File.GetLastWriteTimeUtc(paths.Geo);
                        if (geoTime!=version)
                        {
                            geoTime=version;
                            try
                            {
                                var (db,label)=await geo.LoadAsync();
                                collector.SetGeo(db);
                                geoLabel=label;
                                geoProblem=db.Count==0?"Для определения стран установите GeoIP":null;
                            }
                            catch(Exception ex) { paths.Log("GeoIP",ex); geoProblem="Ошибка GeoIP. Обновите базу."; }
                        }
                        if(DateTime.UtcNow>=nextAuto && update?.IsCompleted!=false)
                        {
                            nextAuto=DateTime.UtcNow.AddMinutes(15);
                            if (version < DateTime.UtcNow.AddDays(-30) && Paths.Read<Preferences>(paths.Settings)?.AutoGeo==true)
                            {
                                nextAuto=DateTime.UtcNow.AddHours(12);
                                update=Task.Run(async () =>
                                {
                                    try { await geo.DownloadAsync(token); }
                                    catch(Exception ex) when (!token.IsCancellationRequested) { paths.Log("Автообновление",ex); }
                                    catch(OperationCanceledException) {}
                                });
                            }
                        }
                        if(File.Exists(paths.Pause))
                        {
                            if(collector.Running || collector.Status!="Остановлен") collector.Stop();
                            nextTry=0;
                        }
                        else if(!collector.Running && Environment.TickCount64>=nextTry)
                        {
                            collector.Start();
                            nextTry=Environment.TickCount64+15000;
                        }
                        paths.Store.Save();
                        Publish();
                        if(DateTime.Now>=nextBackup)
                        {
                            nextBackup=DateTime.Now.AddMinutes(30);
                            if(File.GetLastWriteTimeUtc(paths.Store.Path+".bak")<DateTime.UtcNow.AddDays(-1) && collector.Accepted>0)
                            {
                                paths.Store.Backup();
                                nextBackup=DateTime.Now.AddDays(1);
                            }
                            else if(collector.Accepted==0) nextBackup=DateTime.Now.AddSeconds(30);
                        }
                    }
                    catch(Exception ex) { paths.Log("Мониторинг",ex); Publish(ex.Message); }
                    await Task.Delay(2000,token);
                }
            }
            finally
            {
                try { collector.Dispose(); }
                finally { paths.Store.Save(); Publish(); }
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) {}
        catch(Exception ex)
        {
            paths.Log("Монитор остановлен",ex);
            Latest=new(DateTime.UtcNow,"Монитор остановлен",collector.Accepted,collector.Errors,0,0,0,geoLabel,ex.Message);
            if(service) { try { Paths.Write(paths.State,Latest); } catch(Exception e) { paths.Log("Статус",e); } }
            throw;
        }
    }
    public void Dispose()
    {
        stop.Cancel();
        worker?.GetAwaiter().GetResult();
        stop.Dispose();
    }
}

internal sealed class MonitorService : ServiceBase
{
    private readonly Paths paths = new();
    private MonitorEngine? engine;
    public MonitorService() { ServiceName=Paths.ServiceName; CanShutdown=true; AutoLog=false; }
    protected override void OnStart(string[] args)
    {
        if (!paths.ServiceMode) throw new InvalidOperationException("Установите службу через Install.ps1");
        try
        {
            paths.LoadHistory();
            engine=new(paths,true);
            engine.Start();
        }
        catch(Exception ex) { paths.Log("Запуск службы",ex); throw; }
    }
    protected override void OnStop() { engine?.Dispose(); engine=null; }
    protected override void OnShutdown()=>OnStop();
}
