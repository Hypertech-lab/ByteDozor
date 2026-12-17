using System.Net;
using System.Net.Http;
using Microsoft.Diagnostics.Tracing.Session;
using Microsoft.Diagnostics.Tracing;

namespace ByteDozor.Windows;

internal record ShieldDay(DateOnly Date,long Ads,long Trackers)
{
    public long Total=>Ads+Trackers;
}
internal sealed class ShieldStats
{
    private readonly object gate=new();
    private ShieldDay[] days=[];
    private bool dirty,journal;
    private readonly List<BlockEvent> events=[];
    internal bool Journal {get{lock(gate)return journal;} set{lock(gate){journal=value;if(!value)events.Clear();}}}
    internal BlockEvent[] Events {get{lock(gate)return events.ToArray();}}
    internal long Ads(DateOnly month){lock(gate)return days.Where(d=>d.Date.Month==month.Month && d.Date.Year==month.Year).Sum(d=>d.Ads);}
    internal string? Alert;
    internal void Warn(string name)=>Interlocked.Exchange(ref Alert,name);
    internal void Restore(ShieldDay[]? saved)
    {
        lock(gate)days=(saved??[]).Where(d=>d!=null && d.Ads>=0 && d.Trackers>=0).Take(62).ToArray();
    }
    private readonly Dictionary<string,long> browsers=[];
    internal string BrowserSummary{get{lock(gate)return string.Join("    ·    ",browsers.OrderByDescending(x=>x.Value).Select(x=>x.Key+"  "+x.Value));}}
    internal ShieldDay[] History{get{lock(gate)return days.ToArray();}}
    internal void Hit(string name,DateOnly now,string agent="")
    {
        var tracker=ShieldRules.Tracker(name);
        lock(gate)
        {
            if(agent!="")browsers[agent]=browsers.GetValueOrDefault(agent)+1;
            if(days.Length==0 || days[0].Date!=now)
                days=[new(now,0,0),..days.Where(d=>d.Date<now && d.Date>=now.AddDays(-61))];
            if(journal)
            {
                events.Insert(0,new(DateTime.Now,name,tracker?"Трекер":"Домен"));
                if(events.Count>60)events.RemoveAt(60);
            }
            var d=days[0];
            days[0]=tracker?d with{Trackers=d.Trackers+1}:d with{Ads=d.Ads+1};
            dirty=true;
        }
    }
    internal (ShieldDay Today,long Month) Totals(DateOnly now)
    {
        lock(gate)return (days.FirstOrDefault(d=>d.Date==now)??new(now,0,0),
            days.Where(d=>d.Date.Year==now.Year && d.Date.Month==now.Month && d.Date<=now).Sum(d=>d.Total));
    }
    internal void Flush(string file)
    {
        lock(gate)
        {
            if(!dirty)return;
            Paths.Write(file,days);
            dirty=false;
        }
    }
}

internal sealed class ShieldObserver(ShieldStats stats) : IDisposable
{
    private TraceEventSession? session;
    private volatile HashSet<string> names=[];
    internal volatile HashSet<string> Threats=[];
    private volatile string status="Счётчик отключён";
    internal string Status=>status;
    internal static bool Blocked(string result)
    {
        foreach(var field in result.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            if(IPAddress.TryParse(field,out var ip) && (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)
                || ip.IsIPv4MappedToIPv6 && ip.MapToIPv4().Equals(IPAddress.Any)))return true;
        }
        return false;
    }
    internal void Set(HashSet<string> current,bool monitorOnly=false)
    {
        names=current;
        if(current.Count==0 && !monitorOnly){Dispose();return;}
        if(session!=null)return;
        try
        {
            var s=session=new TraceEventSession("ByteDozor-Dns-"+Environment.ProcessId){StopOnDispose=true};
            var source=s.Source;
            source.Dynamic.All+=e=>
            {
                if((int)e.ID!=3008)return;
                try
                {
                    if(e.PayloadByName("QueryName") is not string host)return;
                    host=host.TrimEnd('.').ToLowerInvariant();
                    if(Threats.Contains(host))stats.Warn(host);
                    if(!names.Contains(host) || e.PayloadByName("QueryResults") is not string results || !Blocked(results))return;
                    stats.Hit(host,DateOnly.FromDateTime(DateTime.Now));
                }
                catch(Exception){status="Часть событий Windows недоступна";}
            };
            s.EnableProvider("Microsoft-Windows-DNS-Client",TraceEventLevel.Verbose);
            status="Счётчик DNS работает";
            _=Task.Factory.StartNew(()=>
            {
                try{source.Process();}catch(Exception){}
                if(ReferenceEquals(session,s))status="Счётчик DNS недоступен";
            },TaskCreationOptions.LongRunning);
        }
        catch(Exception){Dispose();status="Счётчик DNS недоступен";}
    }
    public void Dispose()
    {
        var old=session;
        session=null;
        status="Счётчик отключён";
        try{old?.Dispose();}catch(Exception){}
    }
}

internal sealed record ShieldDatabase(string Source,DateTimeOffset Checked,string? Domains=null);
internal sealed partial class Shield : IDisposable
{
    internal static string DataRoot=>Path.Combine(Paths.Installed,"ShieldData");
    internal const string Url=RussiaNetwork.Site+"feeds/adaway.txt";
    private readonly ShieldHosts hosts;
    private readonly string root;
    private string Config=>Path.Combine(root,"shield.json");
    private string Cache=>Path.Combine(root,"shield-feed.json");
    private string Counts=>Path.Combine(root,"shield-counts.json");
    private readonly ShieldObserver? observer;
    internal ShieldStats Stats {get;}=new();
    internal string ObserverStatus=>BrowserMode?(Active?(browser!.Delivered?"Сценарий получен":"Ожидаем загрузку сценария"):"Локальный фильтр отключён"):observer?.Status??"Счётчик отключён";
    internal ShieldRules Rules {get;private set;}=ShieldRules.Empty;
    private HashSet<string> feed=[];
    private BrowserDomains? domains;
    private int activeCount,additionalCount;
    private void CountDomains()=>additionalCount=domains==null?0:domains.Count-feed.Count(domains.Contains);
    private HashSet<string> active=[];
    private DateTimeOffset nextUpdate;
    private long nextSave;
    internal bool Active=>active.Count!=0;
    internal int Count=>Active?activeCount:feed.Count+(Rules.AdLists?additionalCount:0);
    internal DateTimeOffset? Updated {get;private set;}
    internal string Warning {get;private set;}="";
    internal bool Busy {get;private set;}
    internal Shield(string directory,ShieldHosts system,bool watch,IBrowserSettings? proxy=null)
    {
        hosts=system;
        if(proxy!=null)browser=new(directory,proxy,Stats);
        root=directory;
        if(watch)observer=new(Stats);
    }
    // The installer uses the embedded feed before the main window starts, including offline.
    // Repairs and upgrades must not turn a previously disabled shield back on.
    internal async Task InstallDefaults(bool enable,bool freshInstall)
    {
        var configured=File.Exists(Config);
        if(configured && !freshInstall)return;
        if(!enable)
        {
            if(!configured)
            {
                Directory.CreateDirectory(root);
                Paths.Write(Config,ShieldRules.Empty);
            }
            return;
        }
        Load();
        if(Active)return;
        if(Warning.Length!=0)throw new InvalidDataException(Warning);
        await Change(Rules with{Auto=true},true);
    }
    internal void Load()
    {
        feed=ShieldRules.ReadFeed(ShieldRules.Embedded());
        if(BrowserMode)domains=BrowserDomains.Embedded.Value;
        try
        {
            var saved=Paths.Read<ShieldRules>(Config);
            if(saved!=null)Rules=saved with{Allow=ShieldRules.Parse(string.Join("\n",saved.Allow)),Deny=ShieldRules.Parse(string.Join("\n",saved.Deny))};
        }
        catch(Exception){Warning="Не удалось прочитать списки исключений. Проверьте их перед включением.";}
        try
        {
            if(Paths.Read<ShieldDatabase>(Cache) is {} db)
            {
                var cached=ShieldRules.ReadFeed(db.Source);
                if(BrowserMode && db.Domains!=null)domains=new BrowserDomains(db.Domains);
                feed=cached;
                if(!BrowserMode || !Rules.AdLists || db.Domains!=null)
                {
                    Updated=db.Checked;
                    nextUpdate=db.Checked.AddDays(1);
                }
            }
        }
        catch(Exception){Warning="Ошибка чтения базы. Используется встроенный список.";}
        try{Stats.Restore(Paths.Read<ShieldDay[]>(Counts));}catch(Exception){Warning="Не удалось прочитать статистику Щита.";}
        if(!BrowserMode)try{Observe(hosts.Inspect());}catch(Exception ex){Warning=ex.Message;}
        ReadExtras();
        CountDomains();
        ReadSubscriptions();
        StartBrowser();
    }
    private void Observe(ShieldSection section)
    {
        active=section.Names;
        activeCount=active.Count(h=>!h.StartsWith('!') && (h.StartsWith('|') || !active.Contains("|"+h)));
        if(!disposed && !BrowserMode)observer?.Set(active);
        SyncThreats();
    }
    internal string Explain(string raw)
    {
        var name=ShieldRules.Normalize(raw);
        if(Rules.Phishing && threats.Contains(name))return "Предупреждение о фишинге";
        if(DomainPolicy.Blocks(active,name))return BrowserMode?"Заблокирован встроенным фильтром":"Заблокирован в hosts";
        if(Rules.Allow.Contains(name))return "В белом списке";
        if(temporary.ContainsKey(name))return "Временно разрешён";
        if(!DomainPolicy.Blocks(Combined(Rules,feed),name))return "Нет правила блокировки";
        return Active?"Пропущен или ожидает применения":"Будет заблокирован после включения";
    }
    internal async Task Change(ShieldRules? rules,bool enabled)
    {
        if(Busy)throw new InvalidOperationException("Дождитесь окончания обновления.");
        Busy=true;
        try
        {
            var result=await Task.Run(()=>
            {
                if(browser!=null)return ChangeBrowser(rules,enabled);
                if(rules==null)return hosts.Apply(null);
                if(rules.Allow.Intersect(rules.Deny).Any())throw new InvalidDataException("Один домен указан в обоих списках. Оставьте его только в одном.");
                var effective=rules.Effective(feed);
                var previous=hosts.Inspect();
                if(!enabled && previous.Active)throw new IOException("Состояние изменилось. Откройте Щит заново.");
                Directory.CreateDirectory(root);
                Paths.Write(Config,rules);
                try{return enabled?hosts.Apply(effective):previous;}
                catch
                {
                    Paths.Write(Config,Rules);
                    throw;
                }
            });
            if(rules!=null)Rules=rules;
            restricted=Rules.Restricted(DateTime.Now.Hour);
            Observe(result);
            Warning="";
        }
        finally{Busy=false;}
    }
    internal async Task Refresh(CancellationToken token,Func<CancellationToken,Task<string>>? get=null,
        Func<CancellationToken,Task<string>>? getDomains=null)
    {
        if(Busy)throw new InvalidOperationException("Операция уже выполняется.");
        Busy=true;
        nextUpdate=DateTimeOffset.UtcNow.AddHours(2);
        try
        {
            var text=await (get??Fetch)(token);
            string? source=null;
            if(BrowserMode && Rules.AdLists)
            {
                if(getDomains!=null)source=await getDomains(token);
                else if(get==null)source=await FetchDomains(token);
            }
            var now=DateTimeOffset.UtcNow;
            var (names,result,next)=await Task.Run(()=>
            {
                var parsed=ShieldRules.ReadFeed(text);
                var updated=source==null?domains:new BrowserDomains(source);
                if(updated!=null && domains!=null && (updated.Count<domains.Count*.8 || updated.Count>domains.Count*1.2))
                    throw new InvalidDataException("Изменился объём доменной базы. Предыдущие правила сохранены.");
                if(parsed.Count<feed.Count*0.7 || parsed.Count>feed.Count*1.5)
                    throw new InvalidDataException("Необычное изменение размера списка. Старая база сохранена.");
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(root);
                ShieldSection? section=null;
                if(Active && browser!=null)
                {
                    var names=Combined(Rules,parsed,updated);
                    browser.Apply(names);
                    section=new("",names);
                }
                else if(Active)
                {
                    var before=hosts.Inspect();
                    if(!before.Names.SetEquals(active))throw new IOException("Правила в hosts изменились. Перезапустите БайтДозор.");
                    section=hosts.Apply(Rules.Effective(parsed));
                }
                try{Paths.Write(Cache,new ShieldDatabase(text,now,updated?.Source));}
                catch
                {
                    if(section!=null)
                    {
                        if(browser!=null)browser.Apply(active);
                        else hosts.Apply(active);
                    }
                    throw;
                }
                return (parsed,section,updated);
            },token);
            domains=next;
            if(result!=null)Observe(result);
            feed=names;
            CountDomains();
            Updated=now;
            nextUpdate=now.AddDays(1);
            Warning="";
        }
        finally{Busy=false;}
    }
    private static async Task<string> FetchDomains(CancellationToken token)
    {
        using var http=new HttpClient(RussiaNetwork.Handler())
            {Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=1800000};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ByteDozor/"+ReleaseCheck.Current);
        return await http.GetStringAsync(BrowserDomains.Url,token);
    }
    private static async Task<string> Fetch(CancellationToken token)
    {
        using var http=new HttpClient(RussiaNetwork.Handler())
            {Timeout=TimeSpan.FromSeconds(18),MaxResponseContentBufferSize=2_000_000};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ByteDozor/"+ReleaseCheck.Current);
        using var response=await http.GetAsync(Url,token);
        if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("База AdAway недоступна.");
        return await response.Content.ReadAsStringAsync(token);
    }
    internal async void Tick(CancellationToken token,bool editing)
    {
        if(Environment.TickCount64>=nextSave)
        {
            nextSave=Environment.TickCount64+30000;
            try{Stats.Flush(Counts);}catch(Exception){Warning="Не удалось сохранить счётчики.";}
        }
        CheckBrowser();
        if(!Busy && !disposed && !token.IsCancellationRequested)await MaintainFilters(token,editing);
        await Schedule(token);
        if(editing || Busy || !Active || !Rules.Auto || DateTimeOffset.UtcNow<nextUpdate || token.IsCancellationRequested)return;
        try{await Refresh(token);}
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception){Warning="Не удалось обновить базу. Повторная попытка через два часа.";}
    }
    public void Dispose()
    {
        disposed=true;
        if(browser!=null)
        {
            try{browser.Dispose();if(Paused)File.Delete(PauseFile);}catch(Exception ex){Warning=ex.Message;}
        }
        else if(Paused && !Busy)
        {
            try{hosts.Apply(Rules.Effective(feed));File.Delete(PauseFile);Until=null;}
            catch(Exception ex){Warning=ex.Message;}
        }
        observer?.Dispose();
        try{Stats.Flush(Counts);}catch(Exception){}
    }
}
