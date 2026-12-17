namespace ByteDozor.Windows;

internal sealed partial class Shield
{
    private sealed record Switch(bool Enabled);
    private readonly BrowserFilter? browser;
    internal bool BrowserMode=>browser!=null;
    internal bool Legacy {get;private set;}
    internal string BrowserStatus {get;private set;}="";
    private string BrowserFile=>Path.Combine(root,"browser.json");
    private long checkProxy;
    internal static Shield Desktop()=>new(WindowsProxy.UserRoot,ShieldHosts.SystemFile(),true,new WindowsProxy());
    internal static void SetupBrowser(string directory,bool enable,bool fresh,string legacy)
    {
        Directory.CreateDirectory(directory);
        var file=Path.Combine(directory,"browser.json");
        if(!fresh && File.Exists(file))return;
        var config=Path.Combine(directory,"shield.json");
        if(!File.Exists(config))
        {
            var prior=Paths.Read<ShieldRules>(Path.Combine(legacy,"shield.json"));
            Paths.Write(config,prior??ShieldRules.Empty with{Auto=enable});
            if(prior!=null)
            {
                var counts=Path.Combine(legacy,"shield-counts.json");
                var target=Path.Combine(directory,"shield-counts.json");
                if(File.Exists(counts) && !File.Exists(target))File.Copy(counts,target,false);
                Paths.Write(Path.Combine(directory,"check-legacy.json"),new Switch(true));
            }
        }
        Paths.Write(file,new Switch(enable));
    }
    private void StartBrowser()
    {
        if(browser==null)return;
        var legacy=Path.Combine(root,"check-legacy.json");
        if(File.Exists(legacy))
        {
            try
            {
                Legacy=hosts.Inspect().Active;
                if(!Legacy)File.Delete(legacy);
            }
            catch(Exception){BrowserStatus="Не удалось проверить старые правила hosts. Встроенный фильтр работает независимо.";}
        }
        try
        {
            browser.RecoverPrevious();
            if(!File.Exists(BrowserFile))return;
            if(Paths.Read<Switch>(BrowserFile)?.Enabled!=true)return;
            if(Until>DateTimeOffset.UtcNow)return;
            if(Until!=null){File.Delete(PauseFile);Until=null;}
            var names=Rules.Effective(feed);
            browser.Apply(names);
            Observe(new("",names));
        }
        catch(Exception ex){Warning=ex.Message;}
    }
    internal async Task RemoveLegacy()
    {
        if(!Legacy || Busy)return;
        Busy=true;
        try
        {
            await Task.Run(()=>hosts.Apply(null));
            File.Delete(Path.Combine(root,"check-legacy.json"));
            Legacy=false;
        }
        finally{Busy=false;}
    }
    private ShieldSection ChangeBrowser(ShieldRules? rules,bool enabled)
    {
        if(browser==null)throw new InvalidOperationException();
        if(rules!=null && rules.Allow.Intersect(rules.Deny).Any())throw new InvalidDataException("Один домен указан в обоих списках.");
        if(enabled && rules==null)throw new InvalidDataException("Нет настроек Щита.");
        var names=enabled?rules!.Effective(feed):new HashSet<string>();
        Directory.CreateDirectory(root);
        var saved=Paths.Read<Switch>(BrowserFile)??new Switch(false);
        if(rules!=null)Paths.Write(Config,rules);
        try
        {
            Paths.Write(BrowserFile,new Switch(enabled || File.Exists(PauseFile)));
            if(enabled)browser.Apply(names);
            else browser.Stop();
            return new("",names);
        }
        catch
        {
            Paths.Write(BrowserFile,saved);
            if(rules!=null)Paths.Write(Config,Rules);
            throw;
        }
    }
    private void CheckBrowser()
    {
        if(browser==null || Busy || !Active || Environment.TickCount64<checkProxy)return;
        checkProxy=Environment.TickCount64+10000;
        try
        {
            if(browser.Attached)return;
            browser.Stop();
            Observe(new("",[]));
            Paths.Write(BrowserFile,new Switch(false));
            Warning="Состояние прокси изменилось. Встроенный фильтр отключён, проверьте настройки Windows.";
        }
        catch(Exception ex){Warning=ex.Message;}
    }
}
