using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed class EtwCollector(TrafficStore store, Action<string, Exception> log) : IDisposable
{
    private readonly Dictionary<int,(string Name,string Exe,long Until)> processes = new();
    private HashSet<IPAddress> interfaces = [];
    private long nextRefresh;
    private readonly object gate = new();
    private TraceEventSession? session;
    private Task? worker;
    private bool stopping;
    private GeoDatabase database = GeoDatabase.Empty;
    private volatile string status = "Остановлен";
    private long accepted, errors, lost, sessionLost, sent, received;
    public string Status => status;
    public long Accepted => Interlocked.Read(ref accepted);
    public long Errors => Interlocked.Read(ref errors);
    public long Sent => Interlocked.Read(ref sent);
    public long Received => Interlocked.Read(ref received);
    public long Lost
    {
        get { lock(gate) { ReadLoss(); return lost + sessionLost; } }
    }
    private void ReadLoss()
    {
        if (session == null) return;
        try { sessionLost = Math.Max(sessionLost, session.EventsLost); }
        catch (Exception ex) { if (sessionLost >= 0) log("ETW: статистика потерь",ex); }
    }
    public bool Running { get { lock(gate) return worker is {IsCompleted:false}; } }
    public void SetGeo(GeoDatabase db) => Volatile.Write(ref database, db);
    public void Start()
    {
        lock (gate)
        {
            if (Running) return;
            stopping = false;
            status = "Подключение к ETW…";
            worker = Task.Factory.StartNew(Run, TaskCreationOptions.LongRunning);
        }
    }

    private void Run()
    {
        TraceEventSession? current = null;
        try
        {
            processes.Clear();
            nextRefresh = 0;
            RefreshInterfaces();
            lock(gate)
            {
                if (stopping) return;
                current = new TraceEventSession("ByteDozor-Network-" + Environment.ProcessId) { StopOnDispose = true };
                // Accessing Source starts the session, so enable the kernel provider first.
                current.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP |
                                             KernelTraceEventParser.Keywords.Process);
                var k = current.Source.Kernel;
                k.ProcessStart += e => processes.Remove(e.ProcessID);
                k.ProcessStop += e => processes.Remove(e.ProcessID);
                k.TcpIpSend += e => Record(e, true, e.size, e.saddr, e.daddr, e.sport, e.dport, "TCP");
                k.TcpIpRecv += e => Record(e, false, e.size, e.saddr, e.daddr, e.sport, e.dport, "TCP");
                k.TcpIpSendIPV6 += e => Record(e, true, e.size, e.saddr, e.daddr, e.sport, e.dport, "TCP");
                k.TcpIpRecvIPV6 += e => Record(e, false, e.size, e.saddr, e.daddr, e.sport, e.dport, "TCP");
                k.UdpIpSend += e => Record(e, true, e.size, e.saddr, e.daddr, e.sport, e.dport, "UDP");
                k.UdpIpRecv += e => Record(e, false, e.size, e.saddr, e.daddr, e.sport, e.dport, "UDP");
                k.UdpIpSendIPV6 += e => Record(e, true, e.size, e.saddr, e.daddr, e.sport, e.dport, "UDP");
                k.UdpIpRecvIPV6 += e => Record(e, false, e.size, e.saddr, e.daddr, e.sport, e.dport, "UDP");
                session = current;
                status = "Сбор трафика";
            }
            current.Source.Process();
            status = "Сессия ETW завершена";
        }
        catch (Exception ex)
        {
            status = "Ошибка ETW: " + ex.GetBaseException().Message;
            log("ETW",ex);
        }
        finally
        {
            lock (gate)
            {
                lost += sessionLost;
                sessionLost = 0;
                session = null;
                try { current?.Dispose(); } catch (Exception ex) { log("ETW: закрытие",ex); }
                if (stopping) status = "Остановлен";
            }
        }
    }

    internal volatile LiveBuffer? Live;
    private void Record(TraceEvent ev, bool outgoing, int bytes, IPAddress source, IPAddress destination,
        int sourcePort,int destinationPort,string protocol)
    {
        if (bytes <= 0) return;
        try
        {
            RefreshInterfaces();
            source=Normalize(source);
            destination=Normalize(destination);
            var remote = Remote(interfaces,source,destination);
            var geo = Volatile.Read(ref database).Lookup(remote);
            var (name,exe,_) = GetProcess(ev.ProcessID);
            var time = ev.TimeStamp.ToLocalTime();
            store.Add(DateOnly.FromDateTime(time),name,geo,outgoing,bytes,time.Hour,exe,time.Minute);
            if (outgoing) Interlocked.Add(ref sent,bytes); else Interlocked.Add(ref received,bytes);
            Interlocked.Increment(ref accepted);
            if(Live is {} live)
            {
                int port=remote==null || IPAddress.IsLoopback(remote)?0:
                    remote.Equals(source)?sourcePort:destinationPort;
                live.Add(new(name,exe,remote,port,protocol,geo),outgoing,bytes);
            }
        }
        catch(Exception ex)
        {
            if (Interlocked.Increment(ref errors) % 1000 == 1) log("ETW: событие",ex);
        }
    }
    private static IPAddress Normalize(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() :
        ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && ip.ScopeId != 0 ?
        new IPAddress(ip.GetAddressBytes()) : ip;

    private void RefreshInterfaces()
    {
        long now=Environment.TickCount64;
        if(now<nextRefresh) return;
        nextRefresh=now+5000;
        try
        {
            interfaces=NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
                .Select(a=>Normalize(a.Address)).ToHashSet();
            interfaces.Add(IPAddress.Loopback);
            interfaces.Add(IPAddress.IPv6Loopback);
        }
        catch(NetworkInformationException ex) { log("Сетевые интерфейсы",ex); }
    }
    internal static IPAddress? Remote(HashSet<IPAddress> local, IPAddress source, IPAddress destination)
    {
        bool a=local.Contains(source), b=local.Contains(destination);
        return (a,b) switch
        {
            (true,true)=>IPAddress.Loopback, (true,false)=>destination,
            (false,true)=>source, _=>null
        };
    }
    private (string,string,long) GetProcess(int pid)
    {
        if (pid==4) return ("System","",0);
        if (pid<=0) return ("Не определён (PID)","",0);
        var now=Environment.TickCount64;
        if (processes.TryGetValue(pid,out var p) && p.Until>now) return p;
        string name = $"PID {pid} (не определён)", exe="";
        try
        {
            using var process=Process.GetProcessById(pid);
            name=process.ProcessName;
            exe=process.MainModule?.FileName ?? "";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) {}
        if (processes.Count>16000) processes.Clear();
        return processes[pid]=(name,exe,now+15000);
    }
    public void Stop()
    {
        Task? running;
        TraceEventSession? current;
        lock(gate)
        {
            stopping=true;
            running=worker;
            current=session;
            ReadLoss();
        }
        if (current!=null)
        {
            try { current.Source.StopProcessing(); } catch (Exception ex) { log("ETW: остановка обработки",ex); }
            try { current.Stop(); } catch(Exception ex) { log("ETW: остановка",ex); }
        }
        if (running?.Wait(TimeSpan.FromSeconds(6)) == false) throw new TimeoutException("ETW не завершил работу");
        status="Остановлен";
    }
    public void Dispose()=>Stop();
}
