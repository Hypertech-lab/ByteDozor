using System.Net.Http;
using System.Text;

namespace ByteDozor.Windows;

internal sealed partial class BrowserEndpoint
{
    internal string CheckName {get;}="probe-"+Guid.NewGuid().ToString("N")+".invalid";
    private string Challenge=>new Uri(Url).AbsolutePath+".check";
    internal string TestUrl=>Url+".check";
    private sealed record Attempt(string Token,long Deadline,bool Passed);
    private readonly Dictionary<string,Attempt> probes=[];
    internal string Result
    {
        get
        {
            lock(probes)
            {
                if(probes.Count==0)return "Проверка браузера ещё не запущена";
                return string.Join("\n",probes.Select(x=>x.Key+" · "+(x.Value.Passed?"запрос перехвачен":
                    Environment.TickCount64>x.Value.Deadline?"перехват не подтверждён. Проверьте системный прокси браузера.":"ожидаем тестовый запрос…")));
            }
        }
    }
    private async Task<bool> HandleProbe(string[] request,byte[] raw,int length,Stream stream,CancellationToken token)
    {
        if(request[0]!="GET")return false;
        var path=request[1];
        bool landing=path==Challenge;
        bool status=path.StartsWith(Challenge+"/status/",StringComparison.Ordinal);
        bool synthetic=path.StartsWith("http://"+CheckName+Challenge+"/",StringComparison.Ordinal);
        if(!landing && !status && !synthetic)return false;
        string body,kind="text/plain";
        if(landing)
        {
            var h=Encoding.ASCII.GetString(raw,0,length);
            var ua=h.Split("\r\n").FirstOrDefault(s=>s.StartsWith("User-Agent:",StringComparison.OrdinalIgnoreCase))??"";
            var probe=ua.Contains("Edg/")?"Edge":ua.Contains("YaBrowser/")?"Яндекс Браузер":ua.Contains("OPR/")?"Opera":ua.Contains("Firefox/")?"Firefox":ua.Contains("Chrome/")?"Chrome / Chromium":"Браузер";
            string id=Guid.NewGuid().ToString("N");
            lock(probes)probes[probe]=new(id,Environment.TickCount64+16000,false);
            kind="text/html";
            body="""
                <!doctype html><html lang="ru"><meta charset="utf-8"><title>БайтДозор · Проверка Щита</title>
                <style>body{background:#071831;color:#edf7ff;font:18px 'Segoe UI',sans-serif;display:grid;min-height:90vh;place-items:center}main{max-width:600px;padding:36px;border-radius:20px;background:#102646}b{color:#36ebcb}p{color:#aecbe3}</style>
                <main><b>БайтДозор</b><h1 id="label">Проверяем Щит…</h1><p>Проверка использует тестовый адрес .invalid. После проверки вкладку можно закрыть.</p></main>
                <script>let count=0;const img=new Image();img.src='http://HOST'+location.pathname+'/TOKEN';
                const loop=setInterval(async()=>{try{let r=await fetch(location.pathname+'/status/TOKEN',{cache:'no-store'});if((await r.text())==='yes'){clearInterval(loop);document.querySelector('#label').textContent='Щит перехватил тестовый запрос';return}}catch{}
                if(++count>26){clearInterval(loop);document.querySelector('#label').textContent='Перехват не подтверждён. Проверьте параметры прокси браузера.'}},500);</script></html>
                """.Replace("HOST",CheckName).Replace("TOKEN",id);
        }
        else
        {
            var id=path[(path.LastIndexOf('/')+1)..];
            lock(probes)
            {
                var found=probes.FirstOrDefault(p=>p.Value.Token==id);
                if(found.Key==null)return false;
                if(synthetic && Environment.TickCount64<=found.Value.Deadline)probes[found.Key]=found.Value with{Passed=true};
                body=synthetic?"":found.Value.Passed?"yes":"no";
            }
        }
        var data=Encoding.UTF8.GetBytes(body);
        string code=synthetic?"403 Forbidden":"200 OK";
        string header=$"HTTP/1.1 {code}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Frame-Options: DENY\r\nContent-Type: {kind}; charset=utf-8\r\nContent-Length: {data.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header),token);
        await stream.WriteAsync(data,token);
        return true;
    }
}

internal sealed partial class Shield
{
    internal static readonly string[] FeedNames=["Peter Lowe · реклама","NoCoin · майнеры","URLhaus · вредоносные сайты"];
    private static readonly string[] Sources=[
        "https://pgl.yoyo.org/adservers/serverlist.php?hostformat=hosts&showintro=0&mimetype=plaintext",
        "https://raw.githubusercontent.com/hoshsadiq/adblock-nocoin-list/master/hosts.txt",
        "https://malware-filter.gitlab.io/malware-filter/urlhaus-filter-domains-online.txt"];
    private sealed record FeedBundle(int Mask,DateTimeOffset At,string[][] Lists);
    private FeedBundle? bundle;
    private string BundleFile=>Path.Combine(root,"subscriptions.json");
    private readonly Dictionary<string,DateTimeOffset> temporary=[];
    private DateTimeOffset retryFeed;
    private bool fetching;
    internal string FeedStatus {get;private set;}="";
    internal string? ProbeUrl=>Active?browser?.Endpoint?.TestUrl:null;
    internal string ProbeStatus=>browser?.Endpoint?.Result??"Включите встроенный Щит";
    internal string ShortAllow=>string.Join("    ",temporary.Select(kv=>$"{kv.Key} до {kv.Value.LocalDateTime:HH:mm:ss}"));
    internal static string[] ParseExtra(string raw,int index)
    {
        if(raw.Length>3000000 || raw.Contains("<html",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Неожиданный формат фильтра.");
        var names=new HashSet<string>();
        foreach(var line in raw.Split('\n'))
        {
            var cells=line.Split('#',2)[0].Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            var host=cells.Length==1?cells[0]:cells.Length==2 && cells[0] is "127.0.0.1" or "0.0.0.0" or "::1"?cells[1]:"";
            if(host.Length==0)continue;
            try{names.Add(ShieldRules.Normalize(host));}catch(InvalidDataException){}
        }
        if(names.Count<(index==3?1:index==1?30:150) || names.Count>16000 || names.Overlaps(["github.com","google.com","microsoft.com","cloudflare.com","youtube.com","yandex.ru","vk.com","raw.githubusercontent.com","mail.ru","apple.com","www.google.com"]))
            throw new InvalidDataException("Список неполный или содержит служебные домены.");
        return names.Order().ToArray();
    }
    internal static async Task<string[]> DownloadExtra(int i,CancellationToken token)
    {
        using var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(20),MaxResponseContentBufferSize=3000000};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ByteDozor/"+ReleaseCheck.Current);
        var text=await client.GetStringAsync(Sources[i],token).ConfigureAwait(false);
        return ParseExtra(text,i);
    }
    private HashSet<string> Combined(ShieldRules rules,HashSet<string> baseFeed)
    {
        var result=rules.Effective(baseFeed);
        if(bundle!=null)
            for(int i=0;i<3;i++)if((rules.ExtraFeeds & (1<<i))!=0)result.UnionWith(bundle.Lists[i]);
        if(rules.Analytics)result.UnionWith(DomainPolicy.Analytics);
        if(rules.Telemetry)result.UnionWith(DomainPolicy.Telemetry);
        result.UnionWith(rules.Imported.Select(ShieldRules.Normalize));
        result.UnionWith(rules.Patterns.Select(DomainPolicy.Normalize));
        if(rules.Patterns.Length>0)
            foreach(var host in rules.Allow.Concat(temporary.Keys))
                if(rules.Patterns.Any(p=>host.EndsWith(p[1..],StringComparison.Ordinal)))result.Add("!"+host);
        result.ExceptWith(rules.Allow);
        result.ExceptWith(temporary.Keys);
        return result;
    }
    private void ReadSubscriptions()
    {
        if(!BrowserMode || Rules.ExtraFeeds==0)return;
        try
        {
            var item=Paths.Read<FeedBundle>(BundleFile);
            if(item==null || item.Mask!=Rules.ExtraFeeds || item.Lists.Length!=3)throw new InvalidDataException();
            for(int i=0;i<3;i++)if((item.Mask&(1<<i))!=0)item.Lists[i]=ParseExtra(string.Join("\n",item.Lists[i]),i);
            bundle=item;FeedStatus=$"Дополнительные списки от {item.At.LocalDateTime:dd.MM HH:mm}";
        }
        catch(Exception){FeedStatus="Дополнительные списки недоступны. Основная база сохранена.";}
    }
    internal async Task Subscribe(int mask,CancellationToken token,Func<int,CancellationToken,Task<string[]>>? get=null)
    {
        if(mask is <0 or >7 || !BrowserMode || Paused || Busy || fetching)throw new InvalidOperationException("Завершите обновление или снимите паузу.");
        fetching=true;retryFeed=DateTimeOffset.UtcNow.AddHours(3);
        var prior=bundle;
        try
        {
            var lists=new string[3][];
            for(int i=0;i<3;i++)
            {
                lists[i]=[];
                if((mask&(1<<i))==0)continue;
                var names=await (get??DownloadExtra)(i,token);
                if(prior?.Lists[i].Length is int n && n>0 && (names.Length<n*.45 || names.Length>n*2.5))
                    throw new InvalidDataException("Слишком резкое изменение списка. Сохранена предыдущая версия.");
                lists[i]=names;
            }
            token.ThrowIfCancellationRequested();
            if(disposed || Busy || Paused)throw new InvalidOperationException("Повторите обновление позже.");
            var next=new FeedBundle(mask,DateTimeOffset.UtcNow,lists);
            Directory.CreateDirectory(root);
            Paths.Write(BundleFile,next);
            bundle=next;
            try{await Change(Rules with{ExtraFeeds=mask},Active);}
            catch{bundle=prior;if(prior!=null)Paths.Write(BundleFile,prior);else File.Delete(BundleFile);throw;}
            FeedStatus=mask==0?"Подписки отключены":$"Обновлено {next.At.LocalDateTime:dd.MM HH:mm} · {lists.Sum(x=>x.Length):N0} записей";
        }
        catch{FeedStatus="Сбой обновления. Предыдущие правила сохранены.";throw;}
        finally{fetching=false;}
    }
    internal async Task AllowBriefly(string raw,DateTimeOffset now)
    {
        var domain=ShieldRules.Normalize(raw);
        if(!BrowserMode || !Active || Busy || !DomainPolicy.Blocks(active,domain))throw new InvalidOperationException("Домен не заблокирован.");
        temporary[domain]=now.AddMinutes(10);
        try{await Change(Rules,true);}catch{temporary.Remove(domain);throw;}
    }
    internal async Task Expire(DateTimeOffset now)
    {
        var expired=temporary.Where(x=>x.Value<=now).ToArray();
        if(expired.Length==0)return;
        foreach(var x in expired)temporary.Remove(x.Key);
        try{if(Active)await Change(Rules,true);}
        catch{foreach(var x in expired)temporary[x.Key]=x.Value;throw;}
    }
    private async Task MaintainFilters(CancellationToken token,bool editing)
    {
        if(!BrowserMode)return;
        try
        {
            var now=DateTimeOffset.UtcNow;
            await Expire(now);
            if(!loadingLists && !editing && Active && Rules.Auto && Rules.Sources.Length!=0 && now>nextCustom && now>Rules.Fetched.AddDays(1))await CustomLists(Rules.Sources,Rules.Patterns,Rules.Analytics,Rules.Telemetry,true,token);
            if(!fetching && !editing && Active && Rules.Auto && Rules.ExtraFeeds!=0 && now>retryFeed && (bundle==null || now>bundle.At.AddDays(1)))await Subscribe(Rules.ExtraFeeds,token);
        }
        catch(Exception ex){Warning=ex.Message;}
    }
    internal async Task<string> Diagnose(bool repair,CancellationToken token)
    {
        if(browser==null)return "Нет встроенного фильтра";
        if(!Active)
        {
            if(repair && !Paused){browser.RecoverPrevious();if(Paths.Read<Switch>(BrowserFile)?.Enabled==true)await Change(Rules,true);}
            if(!Active)return Paused?"Щит на паузе":"Щит выключен. "+Warning;
        }
        async Task<bool> Ping()
        {
            if(!browser.Attached || browser.Endpoint is not {} e)return false;
            using var client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(4)};
            using var reply=await client.GetAsync(e.Url,token);
            return reply.IsSuccessStatusCode && (await reply.Content.ReadAsStringAsync(token)).Contains(e.CheckName);
        }
        bool ok;
        try{ok=await Ping();}catch(HttpRequestException){ok=false;}
        if(!ok && repair){await Change(Rules,true);ok=await Ping();}
        return ok?"Прокси и сценарий Щита доступны. Браузер проверяется отдельно.":"Проверьте параметры Щита и прокси Windows.";
    }
}
