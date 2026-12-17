using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ByteDozor.Windows;

internal sealed class BrowserFilter(string directory,IBrowserSettings system,ShieldStats stats) : IDisposable
{
    private sealed record Lease(int Pid,string Url,string OldUrl);
    private string FileName=>Path.Combine(directory,"browser-restore.json");
    private BrowserEndpoint? endpoint;
    private Process? watcher;
    private ProxyProfile? applied;
    internal bool Attached=>endpoint is {Running:true} && applied==system.Read() && (watcher==null || !watcher.HasExited);
    internal BrowserEndpoint? Endpoint=>endpoint;
    internal bool Delivered=>endpoint?.Delivered==true;
    private static bool Own(string url)=>Regex.IsMatch(url,@"\Ahttp://127\.0\.0\.1:[0-9]{1,5}/bytedozor/[a-f0-9]{32}\.pac\z",RegexOptions.CultureInvariant);
    internal static void Recover(string directory,IBrowserSettings profile,int? pid=null)
    {
        var file=Path.Combine(directory,"browser-restore.json");
        var lease=Paths.Read<Lease>(file);
        if(lease==null || pid!=null && lease.Pid!=pid)return;
        var current=profile.Read();
        if(Own(current.Url) && (lease.Url==current.Url || lease.OldUrl==current.Url))
        {
            var flags=current.Flags & ~ProxyProfile.Script;
            if(flags==0)flags=ProxyProfile.Direct;
            profile.Set(current,new(flags,""));
        }
        if(Paths.Read<Lease>(file)==lease)File.Delete(file);
    }
    internal void Apply(HashSet<string> names)
    {
        if(endpoint==null)Recover(directory,system);
        var old=system.Read();
        if(endpoint==null?!old.Free:applied!=old)
            throw new IOException("Уже настроен прокси или сценарий Windows. Щит не будет менять чужие параметры.");
        var next=new BrowserEndpoint(names,(n,agent)=>stats.Hit(n,DateOnly.FromDateTime(DateTime.Today),agent));
        var target=new ProxyProfile(old.Flags|ProxyProfile.Script,next.Url);
        try
        {
            Directory.CreateDirectory(directory);
            if(system is WindowsProxy)EnsureWatcher();
            Paths.Write(FileName,new Lease(Environment.ProcessId,next.Url,endpoint?.Url??""));
            system.Set(old,target);
        }
        catch
        {
            try
            {
                var current=system.Read();
                if(current.Url==next.Url)system.Set(current,old);
                if(endpoint==null && system.Read()==old)File.Delete(FileName);
            }
            finally{next.Dispose();}
            throw;
        }
        endpoint?.Dispose();
        endpoint=next;
        applied=target;
    }
    internal void RecoverPrevious()=>Recover(directory,system);
    internal void Stop()
    {
        Recover(directory,system,Environment.ProcessId);
        endpoint?.Dispose();endpoint=null;applied=null;
    }
    private void EnsureWatcher()
    {
        if(watcher is {HasExited:false})return;
        if(!Paths.InProgramFiles || Environment.ProcessPath==null)
            throw new IOException("Установите БайтДозор в Program Files для автоматического восстановления параметров.");
        var id=Guid.NewGuid().ToString("N");
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\ByteDozor-Ready-"+id);
        var info=new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Paths.Installed};
        info.ArgumentList.Add("--browser-guard");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        info.ArgumentList.Add(id);
        watcher?.Dispose();
        watcher=Process.Start(info);
        if(watcher==null || !ready.WaitOne(TimeSpan.FromSeconds(8)) || watcher.HasExited)
            throw new IOException("Не запустилось восстановление прокси. Щит не изменил Windows.");
    }
    internal static int Guard(string pid,string id)
    {
        if(!Paths.InProgramFiles || !int.TryParse(pid,out int owner) || owner==Environment.ProcessId || !Guid.TryParseExact(id,"N",out _))return 1;
        try
        {
            using var parent=Process.GetProcessById(owner);
            if(!string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return 1;
            using(var ready=EventWaitHandle.OpenExisting(@"Local\ByteDozor-Ready-"+id))ready.Set();
            parent.WaitForExit();
            for(int i=0;i<3;i++)
            {
                try{Recover(WindowsProxy.UserRoot,new WindowsProxy(),owner);return 0;}
                catch(Exception){Thread.Sleep(800);}
            }
        }
        catch(Exception){}
        return 1;
    }
    public void Dispose()
    {
        try{Stop();}
        finally{endpoint?.Dispose();watcher?.Dispose();}
    }
}
