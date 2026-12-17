using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ByteDozor.Windows;

internal sealed record ShieldRules(string[] Allow,string[] Deny,bool Auto)
{
    public string ScheduledApp {get;init;}="";
    public int Family {get;init;}
    public int From {get;init;}=22;
    public int To {get;init;}=7;
    public bool Extended {get;init;}
    public bool Phishing {get;init;}
    public string[] Patterns {get;init;}=[];
    public string[] Sources {get;init;}=[];
    public string[] Imported {get;init;}=[];
    public bool Telemetry {get;init;}
    public bool Analytics {get;init;}
    public DateTimeOffset Fetched {get;init;}
    public int ExtraFeeds {get;init;}
    public bool AdLists {get;init;}=true;
    internal bool Restricted(int hour)=>Family!=0 && InHours(hour);
    internal bool InHours(int hour)=>(From==To || (From<To ? hour>=From && hour<To : hour>=From || hour<To));
    internal static readonly ShieldRules Empty=new([],[],false);
    internal static string Normalize(string text)
    {
        var name=text.Trim().TrimEnd('.');
        if(name.Length==0 || name.Length>253 || name.Any(char.IsWhiteSpace))
            throw new InvalidDataException("Введите только домен, без пробелов, адреса страницы и пути.");
        try { name=new IdnMapping{UseStd3AsciiRules=true}.GetAscii(name).ToLowerInvariant(); }
        catch(ArgumentException){throw new InvalidDataException("Проверьте имя домена: "+text);}
        var labels=name.Split('.');
        if(name.Length>253 || labels.Length<2 || IPAddress.TryParse(name,out _) ||
           labels[^1].Length<2 || labels[^1].All(char.IsDigit) || labels[^1] is "localhost" or "local" or "internal" or "lan" ||
           labels.Any(s=>s.Length is 0 or >63 || s[0]=='-' || s[^1]=='-' ||
                s.Any(c=>c!='-' && !char.IsAsciiLetterOrDigit(c))))
            throw new InvalidDataException("Недопустимый домен: "+text);
        return name;
    }
    internal static string[] Parse(string text)
    {
        var result=text.Split(['\n','\r'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Select(Normalize).Distinct().Order().ToArray();
        if(result.Length>1000)throw new InvalidDataException("До 1 000 доменов в каждом списке.");
        return result;
    }
    internal static HashSet<string> ReadFeed(string text)
    {
        if(text.Length>2_000_000 || !text.Contains("AdAway",StringComparison.Ordinal))
            throw new InvalidDataException("Неизвестный формат списка AdAway.");
        var names=new HashSet<string>();
        foreach(var raw in text.Split('\n'))
        {
            var line=raw.Split('#',2)[0].Trim();
            if(line.Length==0)continue;
            var pair=line.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(pair.Length!=2 || pair[0] is not ("127.0.0.1" or "0.0.0.0" or "::1"))
                throw new InvalidDataException("Некорректная строка AdAway.");
            if(pair[1]=="localhost")continue;
            var name=Normalize(pair[1]);
            if(name is "bytedozor.ru" or RussiaNetwork.MeterHost or "common.dot.dns.yandex.net" or "github.com" or "raw.githubusercontent.com" or "google.com" or "microsoft.com" or "yandex.ru" or "youtube.com")
                throw new InvalidDataException("Список содержит недопустимое правило.");
            names.Add(name);
        }
        if(names.Count is <3000 or >18000 || !names.Contains("doubleclick.net"))
            throw new InvalidDataException("Список AdAway неполный или слишком большой.");
        return names;
    }
    internal static string Embedded()
    {
        using var stream=typeof(ShieldRules).Assembly.GetManifestResourceStream("ByteDozor.AdAway")!;
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd();
    }
    internal HashSet<string> Effective(HashSet<string> feed)
    {
        var names=new HashSet<string>(feed);
        names.UnionWith(["an.yandex.ru","yabs.yandex.ru","mc.yandex.ru","mc.yandex.com","ad.mail.ru","top-fwz1.mail.ru","adfox.yandex.ru"]);
        if(Extended)names.UnionWith(Protection.Tracking);
        if(Restricted(DateTime.Now.Hour))
            for(int i=0;i<Protection.Family.Length;i++)
                if((Family & (1<<i))!=0)names.UnionWith(Protection.Family[i]);
        names.UnionWith(Deny.Select(Normalize));
        names.ExceptWith(Allow.Select(Normalize));
        return names;
    }
    internal static bool Tracker(string name) => Protection.Tracking.Contains(name) ||
        new[]{"analytic","metric","tracking","tracker","telemetry","counter","appsflyer","adjust.com","hotjar","mixpanel","amplitude","matomo","flurry","crashlytics","mc.yandex.","top-fwz1."}.Any(name.Contains);
}

internal sealed record ShieldSection(string Original,HashSet<string> Names)
{
    // Latin-1 maps bytes 1:1 even if the user's comments are UTF-8 or Windows-1251.
    private const string Begin="# ByteDozor Shield v1 BEGIN ";
    private const string End="# ByteDozor Shield v1 END";
    internal bool Active=>Names.Count>0;
    private static string Hash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(text)));
    private static InvalidDataException Conflict()=>new("Блок БайтДозора в hosts изменён вручную. Проверьте границы и содержимое блока. Файл не изменён.");
    internal static ShieldSection Read(string text)
    {
        if(text.Contains('\0'))throw new InvalidDataException("Не поддерживается кодировка файла hosts.");
        int start=text.IndexOf(Begin,StringComparison.Ordinal);
        int end=text.IndexOf(End,StringComparison.Ordinal);
        if(start<0 && end<0)return new(text,[]);
        if(start<2 || text.Substring(start-2,2)!="\r\n" || end<=start ||
           start!=text.LastIndexOf(Begin,StringComparison.Ordinal) || end!=text.LastIndexOf(End,StringComparison.Ordinal) ||
           !text.AsSpan(end+End.Length).StartsWith("\r\n"))throw Conflict();
        int bodyStart=text.IndexOf("\r\n",start,StringComparison.Ordinal);
        if(bodyStart!=start+Begin.Length+64 || bodyStart+2>=end)throw Conflict();
        string body=text[(bodyStart+2)..end];
        if(Hash(body)!=text[(start+Begin.Length)..bodyStart])throw Conflict();
        var names=new HashSet<string>();
        var lines=body.Split("\r\n",StringSplitOptions.RemoveEmptyEntries);
        for(int i=0;i<lines.Length;i+=2)
        {
            var line=lines[i];
            if(!line.StartsWith("0.0.0.0 ",StringComparison.Ordinal))throw Conflict();
            var name=ShieldRules.Normalize(line[8..]);
            if(!names.Add(name))throw Conflict();
        }
        if(names.Count==0 || RenderBody(names)!=body)throw Conflict();
        string left=text[..(start-2)],right=text[(end+End.Length+2)..];
        // A line appended after the managed block must stay on a line of its own.
        if(left.Length!=0 && right.Length!=0 && !left.EndsWith('\n') && right[0] is not ('\r' or '\n'))
            left+="\r\n";
        return new(left+right,names);
    }
    private static string RenderBody(IEnumerable<string> names)
    {
        var b=new StringBuilder();
        foreach(var name in names.Order(StringComparer.Ordinal))
            b.Append("0.0.0.0 ").Append(name).Append("\r\n:: ").Append(name).Append("\r\n");
        return b.ToString();
    }
    internal string With(HashSet<string> requested)
    {
        var names=new HashSet<string>(requested.Select(ShieldRules.Normalize));
        foreach(var line in Original.Split('\n'))
        {
            var fields=line.Split('#',2)[0].Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            foreach(var alias in fields.Skip(1))names.Remove(alias.TrimEnd('.').ToLowerInvariant());
        }
        if(names.Count==0)throw new InvalidDataException("Нет правил для применения.");
        var body=RenderBody(names);
        return Original+"\r\n"+Begin+Hash(body)+"\r\n"+body+End+"\r\n";
    }
}

internal sealed class ShieldHosts(string path)
{
    internal static ShieldHosts SystemFile()=>new(Path.Combine(Environment.SystemDirectory,"drivers","etc","hosts"));
    private string Load()
    {
        var info=new FileInfo(path);
        if(!info.Exists)throw new FileNotFoundException("Файл hosts не найден.");
        if((info.Attributes&FileAttributes.ReparsePoint)!=0 || info.Length>16_000_000)
            throw new IOException("Файл hosts является ссылкой или слишком большой.");
        return Encoding.Latin1.GetString(File.ReadAllBytes(path));
    }
    internal ShieldSection Inspect()=>ShieldSection.Read(Load());
    internal ShieldSection Apply(HashSet<string>? requested)
    {
        var before=Load();
        var section=ShieldSection.Read(before);
        var after=requested==null?section.Original:section.With(requested);
        if(before==after)return section;
        if(after.Length>16_000_000)throw new IOException("Недостаточно места для правил в hosts.");
        var result=ShieldSection.Read(after);
        var temp=path+".bytedozor-"+Guid.NewGuid().ToString("N");
        try
        {
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                f.Write(Encoding.Latin1.GetBytes(after));
                f.Flush(true);
            }
            using var lease=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            if(Load()!=before)throw new IOException("Файл hosts изменён другой программой. Повторите действие.");
            File.Replace(temp,path,null);
            return result;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
