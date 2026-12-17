using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using ByteDozor.Windows;

internal sealed class TestProxy : IBrowserSettings
{
    internal ProxyProfile Settings=new(9,"");
    internal bool Fail;
    internal int Writes;
    public ProxyProfile Read()=>Settings;
    public void Set(ProxyProfile expected,ProxyProfile next)
    {
        if(Settings!=expected)throw new Exception("concurrent write");
        Settings=next;Writes++;
        if(Fail){Fail=false;throw new IOException("test write failure");}
    }
}
internal static class BrowserTests
{
    private static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS: "+name);
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct Auto {public int Flags,Detect; public string Url;public IntPtr Reserved;public int Reserved2,Login;}
    [StructLayout(LayoutKind.Sequential)]
    private struct Result {public int Access;public IntPtr Proxy,Bypass;}
    [DllImport("winhttp.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr WinHttpOpen(string agent,int mode,IntPtr proxy,IntPtr bypass,int flags);
    [DllImport("winhttp.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern bool WinHttpGetProxyForUrl(IntPtr session,string url,ref Auto opt,out Result info);
    [DllImport("winhttp.dll")] private static extern bool WinHttpCloseHandle(IntPtr session);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr addr);
    private static void CheckNative(string url)
    {
        var session=WinHttpOpen("ByteDozor tests",1,0,0,0);
        try
        {
            var cfg=new Auto{Flags=2,Url=url};
            foreach(var domain in new[]{"ads.example","permitted.example"})
            {
                if(!WinHttpGetProxyForUrl(session,"https://"+domain+"/",ref cfg,out var value))
                {
                    Console.WriteLine("SKIP: WinHTTP PAC test error "+Marshal.GetLastWin32Error());
                    return;
                }
                try
                {
                    var actual=Marshal.PtrToStringUni(value.Proxy);
                    Check(domain=="ads.example"?value.Access==3 && actual=="127.0.0.1:"+new Uri(url).Port:value.Access==1,"WinHTTP PAC decision "+domain);
                }
                finally{if(value.Proxy!=0)GlobalFree(value.Proxy);if(value.Bypass!=0)GlobalFree(value.Bypass);}
            }
        }
        finally{if(session!=0)WinHttpCloseHandle(session);}
    }
    private static async Task ChromeTest(string root,string pac,ShieldStats stats)
    {
        var chrome=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Google\Chrome\Application\chrome.exe");
        if(Environment.GetEnvironmentVariable("BYTEDOZOR_TEST_CHROME") is {Length:>0} testBrowser)chrome=testBrowser;
        using var origin=new TcpListener(IPAddress.Loopback,0);
        origin.Start();
        int port=((IPEndPoint)origin.LocalEndpoint).Port;
        using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(32));
        bool page=false,allowed=false,wrong=false;
        async Task Listen()
        {
            while(!timer.IsCancellationRequested)
            {
                try
                {
                    using var conn=await origin.AcceptTcpClientAsync(timer.Token);
                    using var stream=conn.GetStream();
                    using var reader=new StreamReader(stream);
                    var request=await reader.ReadLineAsync(timer.Token);
                    if(request==null)continue;
                    while(await reader.ReadLineAsync(timer.Token) is {Length:>0}){}
                    if(request.StartsWith("GET /denied "))wrong=true;
                    if(request.StartsWith("GET /ok "))allowed=true;
                    string text="ok";
                    if(request.StartsWith("GET / "))
                    {
                        page=true;
                        text=$"<html><body>ByteDozor-test<img src='http://ads.example:{port}/denied'><img src='/ok'></body></html>";
                    }
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nConnection: close\r\nContent-Length: "+text.Length+"\r\n\r\n"+text),timer.Token);
                }
                catch(IOException){}
                catch(OperationCanceledException){return;}
            }
        }
        var server=Listen();
        int before=stats.Events.Length;
        var command=new ProcessStartInfo(chrome){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string s in new[]{"--headless=new","--disable-gpu","--enable-logging=stderr","--disable-background-networking","--no-first-run","--no-default-browser-check","--disable-sync",
            "--user-data-dir="+Path.Combine(root,"chrome"),"--proxy-pac-url="+pac,
            "--host-resolver-rules=MAP permitted.example 127.0.0.1, MAP ads.example 127.0.0.1, MAP * ~NOTFOUND, EXCLUDE 127.0.0.1",
            "--dump-dom",$"http://permitted.example:{port}/"})command.ArgumentList.Add(s);
        using var process=Process.Start(command)!;
        var output=process.StandardOutput.ReadToEndAsync();
        var errors=process.StandardError.ReadToEndAsync();
        try{await process.WaitForExitAsync(timer.Token);}
        finally
        {
            if(!process.HasExited)process.Kill(true);
            timer.Cancel();
            await server;
        }
        var messages=await errors;
        Console.WriteLine($"INFO: Chrome fixture exit {process.ExitCode}, page {page}, allowed {allowed}, denied reached origin {wrong}, filtered {stats.Events.Length-before}");
        if(!page)Console.WriteLine(messages[Math.Max(0,messages.Length-760)..]);
        Check(page && allowed && !wrong && stats.Events.Length>before && (await output).Contains("ByteDozor-test"),"isolated Chrome uses PAC for only the denied subresource");
    }
    internal static async Task Run(string root,string[] args)
    {
        var dir=Directory.CreateDirectory(Path.Combine(root,"browser")).FullName;
        var oldDir=Directory.CreateDirectory(Path.Combine(dir,"v090")).FullName;
        var userDir=Path.Combine(dir,"updated");
        var missing=Path.Combine(dir,"unavailable-hosts");
        Paths.Write(Path.Combine(oldDir,"shield.json"),new ShieldRules(["doubleclick.net"],["denied.example"],true));
        Shield.SetupBrowser(userDir,true,false,oldDir);
        using(var upgraded=new Shield(userDir,new ShieldHosts(missing),false,new TestProxy()))
        {
            upgraded.Load();
            Check(upgraded.Active && upgraded.Rules.Allow.Contains("doubleclick.net") &&
                upgraded.Explain("denied.example").Contains("Заблокирован") && !File.Exists(missing),
                "0.9 migration retains lists with inaccessible hosts");
        }
        var existing=Path.Combine(dir,"legacy-hosts");
        File.WriteAllText(existing,"# unchanged");
        var legacy=new ShieldHosts(existing);
        legacy.Apply(["legacy.example"]);
        var original=File.ReadAllBytes(existing);
        var other=Path.Combine(dir,"other");
        Shield.SetupBrowser(other,true,false,oldDir);
        using(var upgraded=new Shield(other,legacy,false,new TestProxy()))
        {
            upgraded.Load();
            await upgraded.Change(upgraded.Rules with{Extended=true},true);
            await upgraded.Change(null,false);
            Check(upgraded.Legacy && original.SequenceEqual(File.ReadAllBytes(existing)),"browser mode leaves existing legacy block untouched");
            await upgraded.RemoveLegacy();
            Check(!upgraded.Legacy && File.ReadAllText(existing)=="# unchanged","explicit legacy removal preserves foreign entries");
        }
        var system=new TestProxy();
        var start=system.Settings;
        var file=new ShieldHosts(Path.Combine(dir,"no-such-hosts"));
        using var http=new HttpClient(new HttpClientHandler{UseProxy=false}){Timeout=TimeSpan.FromSeconds(6)};
        Shield.SetupBrowser(dir,true,true,root);
        using(var guard=new Shield(dir,file,false,system))
        {
            guard.Load();
            Check(guard.Active && guard.Count>6000 && system.Settings.Flags==13,"browser installation independent of hosts and preserves autodetection flag");
            var first=system.Settings.Url;
            var response=await http.GetAsync(first);
            Check(response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType=="application/x-ns-proxy-autoconfig","HTTP PAC local listener");
            await guard.Change(guard.Rules with{Deny=["ads.example"],Allow=["doubleclick.net"]},true);
            guard.Stats.Journal=true;
            var address=system.Settings.Url;
            var pac=await http.GetStringAsync(address);
            Check(address!=first && pac.Length<1000000 && !pac.Contains("\"$doubleclick.net\"") && pac.Contains("\"$ads.example\""),"fresh script after rules, allow and deny");
            if(args.Contains("--preview"))
            {
                File.WriteAllText("artifacts/test-shield.pac",pac,new UTF8Encoding(false));
                if(args.Contains("--winhttp"))CheckNative(address);
                try{new WindowsProxy().Read();Console.WriteLine("PASS: read-only WinINet query");}
                catch(Exception ex){Console.WriteLine("SKIP: Windows proxy settings read "+ex.Message);}
            }
            async Task<string> Request(string line)
            {
                using var tcp=new TcpClient();
                await tcp.ConnectAsync(IPAddress.Loopback,new Uri(address).Port);
                using var stream=tcp.GetStream();
                using var timeout=new CancellationTokenSource(5000);
                await stream.WriteAsync(Encoding.ASCII.GetBytes(line+" HTTP/1.1\r\nHost: ads.example\r\n\r\n"),timeout.Token);
                using var reader=new StreamReader(stream);
                return await reader.ReadLineAsync(timeout.Token)??"";
            }
            Check((await Request("CONNECT ADS.EXAMPLE:443")).Contains("403") && (await Request("GET http://ads.example/hidden")).Contains("403"),"HTTPS CONNECT and HTTP refused locally");
            Check((await Request("CONNECT permitted.example:443")).Contains("403") && guard.Stats.Events.Length==2 && guard.Stats.Events.All(x=>x.Domain=="ads.example"),"no forwarding or recording arbitrary host");
            if(args.Contains("--pac-smoke"))
            {
                var js=new ProcessStartInfo("node"){CreateNoWindow=true,UseShellExecute=false};
                js.ArgumentList.Add("-e");
                js.ArgumentList.Add("""
                    const vm=require('vm'),http=require('http'),assert=require('assert');
                    (async()=>{
                      const config=new URL(process.argv[1]);
                      const response=await fetch(config,{signal:AbortSignal.timeout(5000)});
                      const context={};
                      vm.runInNewContext(await response.text(),context,{timeout:3000});
                      const choose=h=>context.FindProxyForURL("https://"+h+"/",h);
                      assert.equal(choose("permitted.example"),"DIRECT");
                      assert.equal(choose("doubleclick.net"),"DIRECT");
                      assert.equal(choose("sub.ads.example"),"DIRECT");
                      for(const name of ["ads.example","ADS.EXAMPLE."]){
                         const route=choose(name);
                         assert.equal(route,"PROXY "+config.host);
                         const [host,port]=route.split(" ")[1].split(":");
                         await new Promise((ok,fail)=>{
                            const request=http.request({host,port,method:"CONNECT",path:name+":443",timeout:4000});
                            request.on("connect",(r,s)=>{s.destroy();assert.equal(r.statusCode,403);ok()});
                            request.on("error",fail);
                            request.on("timeout",()=>request.destroy(new Error("timeout")));
                            request.end();
                         });
                      }
                    })().catch(e=>{console.error(e);process.exitCode=1});
                    """);
                js.ArgumentList.Add(address);
                using var engine=Process.Start(js)!;
                using var deadline=new CancellationTokenSource(15000);
                try{await engine.WaitForExitAsync(deadline.Token);}
                finally{if(!engine.HasExited)engine.Kill();}
                Check(engine.ExitCode==0 && guard.Stats.Events.Length==4,"independent V8 PAC download, evaluation and HTTPS CONNECT rejection");
            }
            if(args.Contains("--browser-smoke"))await ChromeTest(root,address,guard.Stats);
            await guard.Pause(5);
            Check(!guard.Active && guard.Paused && system.Settings==start,"pause restores original proxy");
            await guard.Resume();
            Check(guard.Active && !guard.Paused && system.Settings.Url!=address,"resume creates new PAC");
            await guard.Refresh(default,_=>Task.FromResult(ShieldRules.Embedded()+"\n127.0.0.1 new.example\n"));
            Check((await http.GetStringAsync(system.Settings.Url)).Contains("\"$new.example\""),"live browser rules update");
            var previous=system.Settings;
            system.Fail=true;
            try{await guard.Change(guard.Rules with{Deny=["changed.example"]},true);throw new Exception("failure expected");}catch(IOException){}
            Check(system.Settings==previous && guard.Rules.Deny.Single()=="ads.example" && (await http.GetStringAsync(previous.Url)).Contains("\"$ads.example\""),"rollback after partial Windows setting write");
        }
        Check(system.Settings==start && !File.Exists(Path.Combine(dir,"no-such-hosts")),"normal exit restored original settings without hosts");
        using(var guard=new Shield(dir,file,false,system))
        {
            guard.Load();Check(guard.Active,"browser filter automatically resumes on reopening");
            BrowserFilter.Recover(dir,system,Environment.ProcessId+1);
            Check(system.Settings!=start,"old watchdog cannot reset a later session");
            BrowserFilter.Recover(dir,system,Environment.ProcessId);
            Check(system.Settings==start,"crash recovery restores only matching session");
        }
        using(var guard=new Shield(dir,file,false,system))
        {
            guard.Load();
            system.Settings=new(5,"https://proxy.example/settings.pac");
            await guard.Change(null,false);
            Check(system.Settings.Url=="https://proxy.example/settings.pac","user proxy change respected on disable");
        }
        var oldWrites=system.Writes;
        foreach(var preset in new[]{new ProxyProfile(3,""),new ProxyProfile(5,"http://local.example/proxy.pac")})
        {
            system.Settings=preset;
            using var guard=new Shield(dir,file,false,system);
            guard.Load();
            try{await guard.Change(guard.Rules,true);throw new Exception("no conflict");}catch(IOException){}
            Check(!guard.Active && system.Settings==preset && system.Writes==oldWrites,"existing proxy untouched "+preset.Flags);
        }
        system.Settings=start;
        Shield.SetupBrowser(dir,true,false,root);
        using var again=new Shield(dir,file,false,system);
        again.Load();
        Check(!again.Active,"upgrade preserves disabled browser filter");
    }
}
