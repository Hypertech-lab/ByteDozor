using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal static class DomainPolicy
{
    internal static string Normalize(string raw)
    {
        var prefix=raw.StartsWith("*.")?"*.":raw.StartsWith('!')?"!":"";
        return prefix+ShieldRules.Normalize(raw[prefix.Length..]);
    }
    internal static bool Blocks(HashSet<string> rules,string host)
    {
        if(rules.Contains("!"+host))return false;
        if(rules.Contains(host))return true;
        for(int dot=host.IndexOf('.');dot>=0;dot=host.IndexOf('.',dot+1))
            if(rules.Contains("*"+host[dot..]))return true;
        return false;
    }
    internal static readonly string[] Telemetry=["v10.events.data.microsoft.com","v20.events.data.microsoft.com","incoming.telemetry.mozilla.org","telemetry.mozilla.org","watson.telemetry.microsoft.com","metrics.ubuntu.com"];
    internal static readonly string[] Analytics=["www.google-analytics.com","analytics.google.com","stats.g.doubleclick.net","mc.yandex.ru","mc.yandex.com","top-fwz1.mail.ru","www.googletagmanager.com"];
    internal static Uri Validate(string text)
    {
        if(!Uri.TryCreate(text.Trim(),UriKind.Absolute,out var uri) || uri.Scheme!="https" || uri.UserInfo!="" || uri.Port!=443 || uri.HostNameType!=UriHostNameType.Dns || uri.Fragment!="" || uri.IsLoopback || !uri.Host.Contains('.') || text.Length>1200)
            throw new InvalidDataException("Нужна ссылка HTTPS на общедоступный список без логина и пароля.");
        return uri;
    }
    internal static bool Public(IPAddress ip)
    {
        if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
        var b=ip.GetAddressBytes();
        if(GeoDatabase.IsLocal(ip) || IPAddress.IsLoopback(ip))return false;
        return b.Length==4?b[0] is >0 and <224 && !(b[0]==100 && b[1] is >=64 and <=127) && !(b[0]==169 && b[1]==254):
            (b[0]&0xe0)==0x20 && !(b[0]==32 && b[1]==2);
    }
    internal static async Task<string[]> Download(Uri source,CancellationToken token)
    {
        using var handler=new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false,
            ConnectCallback=async (context,t)=>{
                var ips=await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host,t);
                if(ips.Length==0 || !ips.All(Public))throw new IOException("Адрес списка недоступен для загрузки.");
                var s=new Socket(SocketType.Stream,ProtocolType.Tcp);
                try{await s.ConnectAsync(ips,443,t);return new NetworkStream(s,true);}
                catch{s.Dispose();throw;}
            }};
        using var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=1500000};
        var text=await client.GetStringAsync(source,token);
        return Shield.ParseExtra(text,3);
    }
    internal static string Browser(string headers)
    {
        var ua=headers.Split("\r\n").FirstOrDefault(s=>s.StartsWith("User-Agent:",StringComparison.OrdinalIgnoreCase))??"";
        return ua.Contains("Edg/")?"Edge":ua.Contains("YaBrowser/")?"Яндекс Браузер":ua.Contains("OPR/")?"Opera":
            ua.Contains("Firefox/")?"Firefox":ua.Contains("Chrome/")?"Chrome / Chromium":"Не определён";
    }
}
internal sealed partial class Shield
{
    private DateTimeOffset nextCustom;
    private bool loadingLists;
    internal string CustomStatus {get;private set;}="";
    internal async Task CustomLists(string[] sources,string[] masks,bool analytics,bool telemetry,bool auto,CancellationToken token,
        Func<Uri,CancellationToken,Task<string[]>>? load=null)
    {
        if(Busy || Paused || loadingLists || !BrowserMode)throw new InvalidOperationException("Щит занят или на паузе.");
        if(sources.Length>3 || masks.Length>200)throw new InvalidDataException("До трёх списков и 200 масок.");
        var patterns=masks.Select(x=>x.StartsWith("*.")?DomainPolicy.Normalize(x):throw new InvalidDataException("Маска должна начинаться с *.")).Distinct().ToArray();
        var urls=sources.Select(DomainPolicy.Validate).Distinct().ToArray();
        loadingLists=true;
        nextCustom=DateTimeOffset.UtcNow.AddHours(3);
        try
        {
            var names=new HashSet<string>();
            foreach(var url in urls)names.UnionWith(await (load??DomainPolicy.Download)(url,token));
            if(names.Count>16000 || sources.SequenceEqual(Rules.Sources) && Rules.Imported.Length>0 && names.Count<Rules.Imported.Length*.45)
                throw new InvalidDataException("Резкое изменение объёма базы. Действующие списки сохранены.");
            token.ThrowIfCancellationRequested();
            if(disposed || Busy || Paused)throw new InvalidOperationException("Обновление прервано.");
            await Change(Rules with{Analytics=analytics,Telemetry=telemetry,Auto=auto,Patterns=patterns,Sources=sources,Imported=names.ToArray(),Fetched=DateTimeOffset.UtcNow},Active);
            CustomStatus="Личные списки обновлены.";
        }
        catch{CustomStatus="Не удалось обновить личные списки. Предыдущие правила сохранены.";throw;}
        finally{loadingLists=false;}
    }
    private string[] SourcesFor(string domain)
    {
        var sources=new List<string>();
        if(feed.Contains(domain))sources.Add("AdAway");
        if(Rules.Patterns.Any(x=>domain.EndsWith(x[1..],StringComparison.Ordinal)))sources.Add("маска");
        if(Rules.Deny.Contains(domain))sources.Add("вручную");
        if(Rules.Imported.Contains(domain))sources.Add("личный список");
        if(Rules.Analytics && DomainPolicy.Analytics.Contains(domain))sources.Add("аналитика");
        if(Rules.Telemetry && DomainPolicy.Telemetry.Contains(domain))sources.Add("телеметрия");
        if(Rules.Extended && Protection.Tracking.Contains(domain))sources.Add("трекеры");
        if(bundle!=null)for(int i=0;i<3;i++)if((Rules.ExtraFeeds & 1<<i)!=0 && bundle.Lists[i].Contains(domain))sources.Add(FeedNames[i]);
        return sources.ToArray();
    }
    internal string Troubleshoot(string raw)
    {
        var host=ShieldRules.Normalize(Uri.TryCreate(raw.Trim(),UriKind.Absolute,out var u) && u.Scheme is "https" or "http"?u.IdnHost:raw);
        var sources=SourcesFor(host);
        var text=host+" · "+Explain(host);
        if(sources.Length>0)text+="\nСовпадения · "+string.Join(", ",sources);
        var related=Stats.Events.Where(x=>x.Domain==host || x.Domain.EndsWith("."+host,StringComparison.Ordinal)).Select(x=>x.Domain).Distinct().Take(5).ToArray();
        if(related.Length>0)text+="\nНедавно блокировались · "+string.Join(", ",related);
        if(!DomainPolicy.Blocks(active,host))text+="\nПроверьте журнал раздела «Защита» после перезагрузки страницы. Отдельные ресурсы могут загружаться с других доменов.";
        return text;
    }
}
