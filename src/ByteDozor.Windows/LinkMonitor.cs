using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.Json.Serialization;

namespace ByteDozor.Windows;

internal sealed record LinkSample(DateTimeOffset At, bool Online, int Replies, long? PingMs, int? Code, long? HttpsMs)
{
    [JsonIgnore] public string Time => At.LocalDateTime.ToString("dd.MM.yyyy  HH:mm:ss");
    [JsonIgnore] public string State => !Online ? "Нет сети Windows" : Code != null ? "Узел ответил" :
        Replies>0 ? "Нет ответа HTTPS" : "Узел не ответил";
    [JsonIgnore] public string Delay => !Online ? "—" : PingMs is long ms ? $"{ms} мс  ·  {Replies}/5" : "0/5";
    [JsonIgnore] public string Https => Code.HasValue ? $"{Code}  ·  {HttpsMs} мс" : "—";
    public override string ToString() => $"{Time}    {State}    ·    ICMP {Delay}    ·    HTTPS {Https}";
}

// All state changes run on the UI dispatcher. The probe itself runs off it.
internal sealed class LinkMonitor
{
    internal static readonly int[] Intervals = [0,5,15,30,60];
    private readonly Func<CancellationToken,Task<LinkSample>> measure;
    private CancellationTokenSource? pending;
    private string? file;
    private LinkSample[] samples=[];
    internal int Minutes { get; private set; }
    internal DateTimeOffset Due { get; private set; }
    internal bool Busy => pending!=null;
    internal string Error { get; private set; }="";
    internal LinkSample? Latest { get; private set; }
    internal IReadOnlyList<LinkSample> Samples => samples;
    internal LinkMonitor(Func<CancellationToken,Task<LinkSample>>? probe=null) => measure=probe??Measure;

    internal void Start(Paths paths,int minutes)
    {
        file=Path.Combine(paths.Root,"quality.json");
        try
        {
            var loaded=Paths.Read<LinkSample[]>(file)??[];
            var now=DateTimeOffset.UtcNow;
            samples=loaded.Where(x=>x!=null && x.At>now.AddDays(-30) && x.At<=now)
                .OrderByDescending(x=>x.At).Take(10000).ToArray();
            if(samples.Length!=loaded.Length)Save();
            Latest=samples.FirstOrDefault();
        }
        catch(Exception) { samples=[]; Error="Не удалось прочитать журнал проверок."; }
        Schedule(minutes);
    }
    internal void Cancel() => pending?.Cancel();
    internal void Schedule(int minutes)
    {
        Cancel();
        Minutes=Intervals.Contains(minutes)?minutes:0;
        Due=DateTimeOffset.UtcNow;
    }
    internal void Clear()
    {
        if(file!=null) File.Delete(file);
        Cancel();
        samples=[];
        Latest=null;
        Error="";
        Due=DateTimeOffset.UtcNow.AddMinutes(Minutes);
    }
    private void Prune(DateTimeOffset now)
    {
        if(Latest is {} last && (last.At<=now.AddDays(-30) || last.At>now))Latest=null;
        if(samples.Length==0 || samples[^1].At>now.AddDays(-30) && samples[0].At<=now && samples.Length<=10000)return;
        samples=samples.Where(x=>x.At>now.AddDays(-30) && x.At<=now).Take(10000).ToArray();
        Latest??=samples.FirstOrDefault();
        Save();
    }
    private void Save()
    {
        if(file==null)return;
        try { Paths.Write(file,samples); Error=""; }
        catch(Exception) { Error="Не удалось сохранить журнал проверок на диске."; }
    }
    private bool scheduled;
    internal void Tick(bool collecting,DateTimeOffset now)
    {
        Prune(now);
        if(!collecting && scheduled)Cancel();
        if(collecting && Minutes>0 && now>=Due && !Busy) _=Run(true);
    }
    internal async Task Run(bool automatic=false,CancellationToken token=default)
    {
        if(Busy || automatic && Minutes==0)return;
        using var request=CancellationTokenSource.CreateLinkedTokenSource(token);
        pending=request;
        scheduled=automatic;
        try
        {
            var result=await measure(request.Token);
            request.Token.ThrowIfCancellationRequested();
            Latest=result;
            Error="";
            if(Minutes>0)
            {
                samples=[result,..samples.Take(9999)];
                Save();
            }
        }
        catch(OperationCanceledException) when(request.IsCancellationRequested){}
        catch(Exception) { Error="Не удалось выполнить проверку связи."; }
        finally
        {
            if(!request.IsCancellationRequested)Due=DateTimeOffset.UtcNow.AddMinutes(Minutes);
            scheduled=false;
            pending=null;
        }
    }

    private static async Task<LinkSample> Measure(CancellationToken token)
    {
        if(!NetworkInterface.GetIsNetworkAvailable()) return new(DateTimeOffset.UtcNow,false,0,null,null,null);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(18));
        var t=timeout.Token;
        var replies=new List<long>();
        using var ping=new Ping();
        try
        {
            var target=(await RussiaNetwork.Resolve("yandex.ru",t).ConfigureAwait(false))[0];
            for(int i=0;i<5;i++)
            {
                try
                {
                    var reply=await ping.SendPingAsync(target,TimeSpan.FromSeconds(1.5),cancellationToken:t).ConfigureAwait(false);
                    if(reply.Status==IPStatus.Success)replies.Add(reply.RoundtripTime);
                }
                catch(Exception e) when(e is PingException or System.Net.Sockets.SocketException){}
                if(i<4)await Task.Delay(250,t).ConfigureAwait(false);
            }
        }
        catch(Exception e) when(!token.IsCancellationRequested && e is OperationCanceledException or IOException or System.Net.Sockets.SocketException){ }
        token.ThrowIfCancellationRequested();
        int? code=null;
        long? elapsed=null;
        try
        {
            using var http=new HttpClient(RussiaNetwork.Handler()){Timeout=TimeSpan.FromSeconds(5)};
            using var request=new HttpRequestMessage(HttpMethod.Head,"https://yandex.ru/");
            var timer=Stopwatch.StartNew();
            using var result=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            code=(int)result.StatusCode;
            elapsed=timer.ElapsedMilliseconds;
        }
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException){token.ThrowIfCancellationRequested();}
        if(!NetworkInterface.GetIsNetworkAvailable()) return new(DateTimeOffset.UtcNow,false,0,null,null,null);
        return new(DateTimeOffset.UtcNow,true,replies.Count,replies.Count==0?null:(long)Math.Round(replies.Average()),code,elapsed);
    }
}
