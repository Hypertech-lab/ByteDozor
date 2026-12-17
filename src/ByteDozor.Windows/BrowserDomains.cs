using System.IO.Compression;
using System.Text;

namespace ByteDozor.Windows;

internal sealed class BrowserDomains
{
    private readonly HashSet<string> hosts=new(StringComparer.Ordinal);
    internal string Source {get;}
    internal int Count=>hosts.Count;
    internal const string Url=RussiaNetwork.Site+"feeds/browser-domains.txt";
    internal static readonly Lazy<BrowserDomains> Embedded=new(()=>
    {
        using var stream=typeof(BrowserDomains).Assembly.GetManifestResourceStream("ByteDozor.BrowserDomains")!;
        using var reader=new StreamReader(new GZipStream(stream,CompressionMode.Decompress));
        return new BrowserDomains(reader.ReadToEnd());
    });
    internal BrowserDomains(string source)
    {
        if(source.Length>1800000 || !source.StartsWith("! ByteDozor domains v1\n",StringComparison.Ordinal))
            throw new InvalidDataException("Неизвестный формат доменной базы Щита.");
        Source=source;
        using var input=new StringReader(source);
        while(input.ReadLine() is {} host)
        {
            if(host.StartsWith("! ",StringComparison.Ordinal))continue;
            if(host.Length<4 || host.Length>253 || host!=ShieldRules.Normalize(host) || !hosts.Add(host))
                throw new InvalidDataException("Некорректное правило в доменной базе.");
        }
        if(Count is <30000 or >65000 || hosts.Count(h=>h.EndsWith(".ru",StringComparison.Ordinal))<150 ||
           new[]{"bytedozor.ru",RussiaNetwork.MeterHost,"common.dot.dns.yandex.net","yandex.ru","ya.ru",
                 "mail.ru","vk.com","vk.ru","github.com","microsoft.com","google.com","youtube.com",
                 "gosuslugi.ru","co.uk","com.ru","github.io","cloudfront.net","amazonaws.com"}.Any(Matches))
            throw new InvalidDataException("Неполная или небезопасная доменная база.");
    }
    internal bool Contains(string host)=>hosts.Contains(host);
    internal bool Matches(string host)
    {
        while(true)
        {
            if(hosts.Contains(host))return true;
            var dot=host.IndexOf('.');
            if(dot<0)return false;
            host=host[(dot+1)..];
        }
    }
    internal void AddTo(HashSet<string> names)
    {
        // A leading | denotes the domain itself and its descendants, never a substring.
        foreach(var host in hosts)names.Add("|"+host);
    }
}

// Front-code common suffixes. The PAC expands each chunk once into an exact lookup table.
// All input is normalized ASCII (a-z, 0-9, dot, hyphen, internal rule prefixes).
internal static class PacTable
{
    internal static string Build(HashSet<string> names,string probe)
    {
        var exact=names.Where(h=>h!=probe && !h.StartsWith('|')).Order(StringComparer.Ordinal).ToArray();
        var compact=exact.Sum(h=>h.Length+6)>300000;
        var js=new StringBuilder("var bd={\"$").Append(probe).Append("\":1");
        if(!compact && exact.Length!=0)js.Append(',').AppendJoin(',',exact.Select(n=>"\"$"+n+"\":1"));
        js.Append("};\nfunction unpack(s,k){var a=s.split(' '),p='',i,t;for(i=0;i<a.length;i++){"+
                  "t=a[i];p=t.substring(1)+p.substring(p.length-(t.charCodeAt(0)-65));bd['$'+k+p]=1;}}\n");
        void Pack(IEnumerable<string> items,string key)
        {
            var ordered=items.OrderBy(h=>new string(h.Reverse().ToArray()),StringComparer.Ordinal);
            foreach(var group in ordered.Chunk(512))
            {
                js.Append("unpack('");
                string prev="";
                foreach(var host in group)
                {
                    if(prev.Length>0)js.Append(' ');
                    int same=0;
                    while(same<25 && same<prev.Length && same<host.Length &&
                          prev[prev.Length-1-same]==host[host.Length-1-same])same++;
                    js.Append((char)('A'+same)).Append(host,0,host.Length-same);
                    prev=host;
                }
                js.Append("','").Append(key).Append("');\n");
            }
        }
        Pack(names.Where(h=>h.StartsWith('|')).Select(h=>h[1..]),"|");
        if(compact)Pack(exact,"");
        return js.ToString();
    }
}
