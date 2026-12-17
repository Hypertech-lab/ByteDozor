using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal sealed record LoadRow(string App,int Pid,string Cpu,string Ram,string Disk,string Gpu,string Tcp);
internal sealed class ResourceSampler(bool watchDisk=true) : IDisposable
{
    [DllImport("iphlpapi.dll")] private static extern uint GetExtendedTcpTable(IntPtr table,ref int size,bool order,int family,int kind,int reserved);
    [DllImport("pdh.dll")] private static extern int PdhOpenQueryW(IntPtr path,IntPtr data,out IntPtr handle);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] private static extern int PdhAddEnglishCounterW(IntPtr query,string path,IntPtr data,out IntPtr counter);
    [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern int PdhGetFormattedCounterArrayW(IntPtr counter,int flags,ref int size,out int count,IntPtr values);
    [DllImport("pdh.dll")] private static extern int PdhCloseQuery(IntPtr query);
    private IntPtr query,counter;
    private readonly Dictionary<int,long> disk=[];
    private TraceEventSession? session;
    private volatile bool diskAvailable;
    private Dictionary<int,TimeSpan> previous=[];
    private long last;
    private bool disposed;
    private void Start()
    {
        if(PdhOpenQueryW(0,0,out query)==0 && PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",0,out counter)==0)
            PdhCollectQueryData(query);
        if(!watchDisk)return;
        try
        {
            var s=session=new TraceEventSession("ByteDozor-Resources-"+Environment.ProcessId){StopOnDispose=true};
            s.EnableKernelProvider(KernelTraceEventParser.Keywords.DiskIO|KernelTraceEventParser.Keywords.DiskIOInit|KernelTraceEventParser.Keywords.Thread|KernelTraceEventParser.Keywords.Process);
            var source=s.Source;
            void Add(int id,int size){if(id>0)lock(disk)disk[id]=disk.GetValueOrDefault(id)+size;}
            source.Kernel.DiskIORead+=e=>Add(e.ProcessID,e.TransferSize);
            source.Kernel.DiskIOWrite+=e=>Add(e.ProcessID,e.TransferSize);
            diskAvailable=true;
            _=Task.Factory.StartNew(()=>{try{source.Process();}catch(Exception){}finally{diskAvailable=false;}},TaskCreationOptions.LongRunning);
        }
        catch(Exception){diskAvailable=false;}
    }
    private Dictionary<int,double>? Gpu()
    {
        if(counter==0 || IntPtr.Size!=8 || PdhCollectQueryData(query)!=0)return null;
        int size=0;
        PdhGetFormattedCounterArrayW(counter,0x200,ref size,out _,0);
        if(size is <=0 or >16000000)return null;
        var ptr=Marshal.AllocHGlobal(size);
        try
        {
            if(PdhGetFormattedCounterArrayW(counter,0x200,ref size,out var n,ptr)!=0 || n>size/24)return null;
            var values=new Dictionary<int,double>();
            for(int i=0;i<n;i++)
            {
                var entry=ptr+i*24;
                if(Marshal.ReadInt32(entry,8)>1)continue;
                var name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(entry))?.Split('_');
                if(name?.Length>2 && name[0]=="pid" && int.TryParse(name[1],out var pid))
                    values[pid]=Math.Max(values.GetValueOrDefault(pid),BitConverter.Int64BitsToDouble(Marshal.ReadInt64(entry,16)));
            }
            return values;
        }
        finally{Marshal.FreeHGlobal(ptr);}
    }
    internal static void CountTable(Dictionary<int,int> result,int family,IntPtr ptr,int size)
    {
        int stride=family==2?24:56;
        for(int i=0;i<Math.Min(Marshal.ReadInt32(ptr),(size-4)/stride);i++)
        {
            var row=ptr+4+i*stride;
            if(Marshal.ReadInt32(row,family==2?0:48)!=5)continue;
            int pid=Marshal.ReadInt32(row,stride-4);
            result[pid]=result.GetValueOrDefault(pid)+1;
        }
    }
    private static Dictionary<int,int>? Connections()
    {
        var result=new Dictionary<int,int>();
        foreach(int family in new[]{2,23})
        {
            int size=0;
            if(GetExtendedTcpTable(0,ref size,false,family,5,0)==50 && family==23)continue;
            if(size is <4 or >32000000)return null;
            size+=65536;
            var ptr=Marshal.AllocHGlobal(size);
            try
            {
                var code=GetExtendedTcpTable(ptr,ref size,false,family,5,0);
                if(code==50 && family==23)continue;
                if(code!=0)return null;
                CountTable(result,family,ptr,size);
            }
            finally{Marshal.FreeHGlobal(ptr);}
        }
        return result;
    }
    internal LoadRow[] Read()
    {
        lock(this)
        {
            if(disposed)return [];
            if(last==0)Start();
            var tcp=Connections();
            var gpu=Gpu();
            Dictionary<int,long> io;
            lock(disk){io=new(disk);disk.Clear();}
            var now=Environment.TickCount64;
            var elapsed=Math.Max(1,now-last);
            Dictionary<int,TimeSpan> current=[];
            var result=new List<(double,LoadRow)>();
            foreach(var p in Process.GetProcesses())
            using(p)
            {
                try
                {
                    if(p.Id==0)continue;
                    var t=current[p.Id]=p.TotalProcessorTime;
                    var cpu=previous.TryGetValue(p.Id,out var prev)?Math.Clamp((t-prev).TotalMilliseconds*100/elapsed/Environment.ProcessorCount,0,100):-1;
                    result.Add((cpu,new(p.ProcessName,p.Id,cpu<0?"—":$"{cpu:N1}%",Format(p.WorkingSet64),
                        diskAvailable && last>0?Format(io.GetValueOrDefault(p.Id)*1000/elapsed)+"/с":"—",
                        gpu==null?"—":$"{gpu.GetValueOrDefault(p.Id):N1}%",tcp?.GetValueOrDefault(p.Id).ToString()??"—")));
                }
                catch(Exception){}
            }
            previous=current;last=now;
            return result.OrderByDescending(x=>x.Item1).ThenBy(x=>x.Item2.App).Select(x=>x.Item2).ToArray();
        }
    }
    public void Dispose()
    {
        lock(this)
        {
            if(disposed)return;
            disposed=true;
            if(query!=0)PdhCloseQuery(query);
            try{session?.Dispose();}catch(Exception){}
        }
    }
}
