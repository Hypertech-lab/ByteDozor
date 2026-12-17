using System.Diagnostics;
using System.IO.Compression;
using System.Net.NetworkInformation;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed record LineTest(DateTime At,double Down,double Up,double? Ping,double? Jitter,int Lost,int Count,double Plan)
{
    public string? Server {get;init;}
    public string Time=>At.ToString("dd.MM.yyyy  HH:mm");
    public string Speed=>$"{Down:N1}  /  {Up:N1}";
    public string Latency=>Ping==null?"—":$"{Ping:N0} / "+(Jitter is double j?$"{j:N1}":"—");
    public string Loss=>Count==0?"—":$"{Lost*100d/Count:N0}%";
    public string Ratio=>Plan<=0?"—":$"{Down*100/Plan:N0}%";
}
internal static class LineMeter
{
    internal static double? Jitter(long[] times)=>times.Length<2?null:times.Zip(times.Skip(1),(a,b)=>(double)Math.Abs(a-b)).Average();
    internal static string Best(IEnumerable<LineTest> rows)
    {
        var best=rows.GroupBy(x=>x.At.Hour).Where(g=>g.Count()>=3 && g.Average(x=>x.Down)>0)
            .Select(g=>new{Hour=g.Key,N=g.Count(),Avg=g.Average(x=>x.Down),Spread=g.Max(x=>x.Down)-g.Min(x=>x.Down),Loss=g.Average(x=>x.Lost/(double)Math.Max(1,x.Count))})
            .OrderBy(g=>g.Spread/g.Avg+g.Loss).ThenByDescending(g=>g.Avg).FirstOrDefault();
        return best==null?"Для сравнения нужно от трёх замеров в одном и том же часу.":$"Самый стабильный час среди измеренных · {best.Hour:00}:00–{best.Hour:00}:59   ·   {best.Avg:N1} Мбит/с   ·   замеров {best.N}";
    }
    internal static async Task<LineTest> Run(double plan,CancellationToken token,HttpMessageHandler? handler=null)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(72));
        using var http=new HttpClient(handler??RussiaNetwork.Handler()){Timeout=TimeSpan.FromSeconds(35),MaxResponseContentBufferSize=12000000};
        var t=timeout.Token;
        using var ping=new Ping();
        var delays=new List<long>();
        int count=0;
        if(handler==null)
        {
            var target=(await RussiaNetwork.Resolve(RussiaNetwork.MeterHost,t).ConfigureAwait(false))[0];
            for(int i=0;i<10;i++)
            {
                try
                {
                    var reply=await ping.SendPingAsync(target,TimeSpan.FromMilliseconds(1100),cancellationToken:t).ConfigureAwait(false);
                    count++;
                    if(reply.Status==IPStatus.Success)delays.Add(reply.RoundtripTime);
                }
                catch(PingException){break;}
                await Task.Delay(100,t).ConfigureAwait(false);
            }
        }
        const int up=2000000;
        using var warmup=await http.GetAsync(RussiaNetwork.Upload,t).ConfigureAwait(false);
        warmup.EnsureSuccessStatusCode();
        var clock=Stopwatch.StartNew();
        using var response=await http.GetAsync(RussiaNetwork.Download,t).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes=await response.Content.ReadAsByteArrayAsync(t).ConfigureAwait(false);
        int down=bytes.Length;
        var rate=down*8/Math.Max(0.001,clock.Elapsed.TotalSeconds)/1e6;
        if(response.StatusCode!=System.Net.HttpStatusCode.OK || down is <10000000 or >11000000 || response.Content.Headers.ContentLength is long length && length!=down)throw new IOException("Неполный ответ сервера скорости. Замер не записан.");
        using var payload=new ByteArrayContent(bytes,0,up);
        clock.Restart();
        using var replyUp=await http.PostAsync(RussiaNetwork.Upload,payload,t).ConfigureAwait(false);
        replyUp.EnsureSuccessStatusCode();
        if((await replyUp.Content.ReadAsByteArrayAsync(t)).Length!=0)throw new IOException("Сервер не подтвердил передачу данных.");
        return new(DateTime.Now,rate,up*8/Math.Max(.001,clock.Elapsed.TotalSeconds)/1e6,delays.Count==0?null:delays.Average(),Jitter(delays.ToArray()),count-delays.Count,count,plan){Server=RussiaNetwork.MeterHost};
    }
    internal static string Report(IEnumerable<LineTest> data)
    {
        var log=data.OrderByDescending(x=>x.At).ToArray();
        var text=new StringBuilder("БайтДозор · отчёт о качестве подключения\n");
        text.AppendLine("Сформирован "+DateTime.Now.ToString("dd.MM.yyyy HH:mm")+" по местному времени.");
        text.AppendLine("Один поток HTTPS, около 10 МБ приёма, 2 МБ передачи. Задержка и потери по ICMP. Запрет ICMP может влиять на результат.");
        text.AppendLine("Джиттер рассчитан по абсолютной разнице соседних успешных ответов. Результат отражает маршрут до сервера в момент замера.");
        text.AppendLine(Best(log));
        foreach(var x in log)
            text.AppendLine($"{x.Time}    {x.Server??"замер из предыдущей версии"}    ↓ / ↑ {x.Speed} Мбит/с    пинг / джиттер {x.Latency} мс    без ответа {x.Loss} ({x.Lost}/{x.Count})    тариф {x.Plan} Мбит/с    доля {x.Ratio}");
        return text.ToString();
    }
}

internal sealed record KnownDevice(string Mac,string Ip,string Alias,DateTime First,DateTime Last,int Visits)
{
    public string Vendor=>Devices.Vendor(Mac);
    public string Seen=>Last.ToString("dd.MM HH:mm");
    public string Since=>First.ToString("dd.MM HH:mm");
}
internal static class Devices
{
    private static readonly Lazy<Dictionary<string,string>> vendors=new(()=>
    {
        using var raw=typeof(Devices).Assembly.GetManifestResourceStream("ByteDozor.Oui")!;
        using var gzip=new GZipStream(raw,CompressionMode.Decompress);
        using var reader=new StreamReader(gzip);
        var map=new Dictionary<string,string>();
        while(reader.ReadLine() is {} line)if(line.Length>7)map[line[..6]]=line[7..];
        return map;
    });
    internal static string Vendor(string mac)
    {
        var key=mac.Replace("-","").Replace(":","").ToUpperInvariant();
        if(key.Length!=12 || !key.All(char.IsAsciiHexDigit))return "—";
        if((Convert.ToByte(key[..2],16)&2)!=0)return "Частный MAC";
        return vendors.Value.GetValueOrDefault(key[..6])??"—";
    }
    internal static (string Mac,string Ip)[] Parse(string text)
    {
        var rows=new List<(string,string)>();
        foreach(var line in text.Split('\n'))
        {
            var fields=line.Trim().Split('|');
            if(fields.Length!=2 || !Regex.IsMatch(fields[0],@"^[0-9A-F][02468ACE](-[0-9A-F]{2}){5}$") || fields[0]=="00-00-00-00-00-00" ||
               !System.Net.IPAddress.TryParse(fields[1],out var address) || !GeoDatabase.IsLocal(address))continue;
            rows.Add((fields[0],fields[1]));
        }
        return rows.DistinctBy(x=>x.Item1).ToArray();
    }
    // Only the neighbor cache that Windows has already populated. No network probes.
    private static async Task<string> ReadTool(bool wlan,CancellationToken token)
    {
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,wlan?"netsh.exe":@"WindowsPowerShell\v1.0\powershell.exe"))
            {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Environment.SystemDirectory};
        if(wlan)start.Arguments="wlan show interfaces";
        else
        {
            foreach(string arg in new[]{"-NoProfile","-NonInteractive","-Command"})start.ArgumentList.Add(arg);
            start.ArgumentList.Add("""
                $ErrorActionPreference='Stop'
                Import-Module (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\Modules\NetTCPIP\NetTCPIP.psd1')
                Get-NetNeighbor -AddressFamily IPv4 | Where-Object { $_.State -in 'Reachable','Stale','Delay','Probe' } | ForEach-Object { $_.LinkLayerAddress+'|'+$_.IPAddress }
                """);
        }
        using var running=Process.Start(start)??throw new IOException("Не удалось открыть сведения Windows.");
        var output=running.StandardOutput.ReadToEndAsync(token);
        var err=running.StandardError.ReadToEndAsync(token);
        try
        {
            await running.WaitForExitAsync(token);
            await err;
            if(running.ExitCode!=0 && !wlan)throw new IOException("Windows не предоставила кэш соседей.");
            return await output;
        }
        finally{if(!running.HasExited)running.Kill();}
    }
    internal static async Task<((string Mac,string Ip)[] Items,string Signal)> Read(CancellationToken token)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);limit.CancelAfter(12000);
        string wireless="";
        try{wireless=await ReadTool(true,limit.Token);}catch(Exception) when(!limit.IsCancellationRequested){}
        var wifi=Regex.Match(wireless,@"(?m):\s*(100|\d{1,2})\s*%");
        var entries=Parse(await ReadTool(false,limit.Token));
        return (entries,wifi.Success?wifi.Groups[1].Value+"%":"—");
    }
}
internal sealed record Notice(DateTime At,string Category,string Title,string Message)
{
    public string Time=>At.ToString("dd.MM HH:mm");
}
internal sealed record SessionInfo(DateTime Start,string Name,int Seconds,double[] Frames,double PeakCpu,double PeakGpu)
{
    public string Time=>Start.ToString("dd.MM  HH:mm");
    public string Duration=>TimeSpan.FromSeconds(Seconds).ToString(@"hh\:mm\:ss");
    public string Fps=>Frames.Length==0?"—":$"{Frames.Average():N0} / {Frames.Min():N0}";
    public string Load=>(PeakCpu<0?"—":$"{PeakCpu:N0}%")+" / "+(PeakGpu<0?"—":$"{PeakGpu:N0}%");
}
internal sealed class DeskData
{
    public DateOnly Daily {get;set;}
    public DateOnly Weekly {get;set;}
    public DateOnly Cleaned {get;set;}
    public bool PathBaseline {get;set;}
    public HashSet<string> SeenExecutables {get;set;}=[];
    public HashSet<string> Undecided {get;set;}=[];
    public List<Notice> Items {get;set;}=[];
    public List<KnownDevice> Devices {get;set;}=[];
    public List<LineTest> Tests {get;set;}=[];
    public List<SessionInfo> Sessions {get;set;}=[];
    public HashSet<string> Programs {get;set;}=[];
    public Dictionary<string,string> LimitMarks {get;set;}=[];
    internal string Signal="—",DeviceStatus="";
    internal bool Scanning;
    private string file="";
    internal static DeskData Load(Paths paths)
    {
        string path=Path.Combine(paths.Root,"activity.json");
        DeskData? data=null;
        try{data=Paths.Read<DeskData>(path);}catch(Exception ex){paths.Log("История событий",ex);}
        data??=new();
        data.file=path;return data;
    }
    internal void Save()
    {
        if(file=="")return;
        try{Paths.Write(file,this);}catch(Exception){DeviceStatus="Ошибка сохранения истории событий.";}
    }
    internal void Note(string category,string title,string message)
    {
        Items.Insert(0,new(DateTime.Now,category,title,message));
        if(Items.Count>500)Items.RemoveRange(500,Items.Count-500);
        Save();
    }
    internal Notice[] Find(string category,string term)=>Items.Where(x=>(category=="" || x.Category==category) &&
        (x.Title+" "+x.Message).Contains(term.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
    internal void Update((string Mac,string Ip)[] list,DateTime now,Action<string,string>? alert)
    {
        bool first=Devices.Count==0;
        foreach(var (mac,ip) in list)
        {
            int i=Devices.FindIndex(d=>d.Mac==mac);
            if(i<0)
            {
                Devices.Add(new(mac,ip,"",now,now,1));
                if(!first)alert?.Invoke("Новое устройство",global::ByteDozor.Windows.Devices.Vendor(mac)+" · "+ip);
            }
            else
            {
                var old=Devices[i];
                Devices[i]=old with{Ip=ip,Last=now,Visits=old.Visits+((now-old.Last).TotalMinutes>3?1:0)};
            }
        }
        Devices=Devices.OrderByDescending(x=>x.Last).Take(500).ToList();
        Save();
    }
    internal async Task Scan(CancellationToken token,Action<string,string>? alert)
    {
        if(Scanning)return;
        Scanning=true;
        try
        {
            var result=await global::ByteDozor.Windows.Devices.Read(token);
            Signal=result.Signal;
            DeviceStatus=$"В кэше Windows · {result.Items.Length}   ·   {DateTime.Now:HH:mm}";
            Update(result.Items,DateTime.Now,alert);
        }
        catch(Exception){DeviceStatus="Нет доступа к данным Windows или проверка прервана.";}
        finally{Scanning=false;}
    }
}
