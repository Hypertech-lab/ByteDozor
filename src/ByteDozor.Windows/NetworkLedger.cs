using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal static class Provider
{
    internal static string Lookup(IPAddress address)
    {
        using var stream=typeof(Provider).Assembly.GetManifestResourceStream("ByteDozor.Asn")!;
        using var gzip=new GZipStream(stream,CompressionMode.Decompress);
        using var reader=new StreamReader(gzip);
        var bytes=address.GetAddressBytes();
        Span<byte> buffer=stackalloc byte[16];
        while(reader.ReadLine() is {} line)
        {
            var s=line.AsSpan();
            int first=s.IndexOf(',');
            if(first<0 || (bytes.Length==4)!=s[..first].Contains('.'))continue;
            var rest=s[(first+1)..];
            int next=rest.IndexOf(',');
            if(next<=0 || !IPAddress.TryParse(rest[..next],out var end) || !end.TryWriteBytes(buffer,out int len) ||
                len!=bytes.Length || bytes.AsSpan().SequenceCompareTo(buffer[..len])>0)continue;
            if(!IPAddress.TryParse(s[..first],out var start) || bytes.AsSpan().SequenceCompareTo(start.GetAddressBytes())<0)break;
            var fields=rest[(next+1)..].ToString().Split(',',2);
            if(fields.Length==2)return fields[1].Trim('"').Replace("\"\"","\"")+" · AS"+fields[0];
        }
        return "Не определён";
    }
}
internal sealed record AddressChange(DateTime At,string Address,string Provider);
internal sealed record NetworkMonth(string Key,string Name,string Kind,long Bytes,decimal Limit,int Notified){[System.Text.Json.Serialization.JsonIgnore] public string Volume=>Format(Bytes);}
internal sealed record ProfileInfo(string Name,bool Mobile);
internal sealed class NetworkLedger
{
    private readonly string file;
    private readonly string addresses;
    internal List<AddressChange> Changes {get;}=[];
    internal List<NetworkMonth> Networks {get;}=[];
    private IReadOnlyDictionary<string,ProfileInfo> profiles=new Dictionary<string,ProfileInfo>();
    private long saveAt,refreshAt;
    private bool dirty,reading;
    internal string Dns {get;private set;}="—";
    internal bool? Online {get;private set;}
    internal bool MobileActive=>profiles.Values.Any(p=>p.Mobile);
    internal string Month=>DateTime.Today.ToString("yyyy-MM");
    internal NetworkLedger(Paths paths)
    {
        file=Path.Combine(paths.Root,"networks.json");
        addresses=Path.Combine(paths.Root,"addresses.json");
        try{Networks.AddRange(Paths.Read<NetworkMonth[]>(file)??[]);}catch(Exception ex){paths.Log("Сети",ex);}
        try
        {
            Changes.AddRange(Paths.Read<AddressChange[]>(addresses)??[]);
            if(Changes.RemoveAll(x=>x.At<DateTime.Now.AddDays(-30))>0)Paths.Write(addresses,Changes);
        }catch(Exception ex){paths.Log("Адреса",ex);}
    }
    internal void Address(AddressChange item)
    {
        if(Changes.FirstOrDefault()?.Address==item.Address && Changes[0].At>=item.At.AddDays(-30))return;
        Changes.Insert(0,item);
        Changes.RemoveAll(x=>x.At<item.At.AddDays(-30));
        if(Changes.Count>100)Changes.RemoveRange(100,Changes.Count-100);
        Paths.Write(addresses,Changes);
    }
    internal void Forget(){File.Delete(addresses);Changes.Clear();}
    internal void Save()
    {
        if(!dirty)return;
        Paths.Write(file,Networks);
        dirty=false;
        saveAt=Environment.TickCount64+30000;
    }
    internal void Limit(NetworkMonth network,decimal gb)
    {
        if(gb<0 || gb>1000000)throw new ArgumentException("Укажите лимит от 0 до 1 000 000 ГБ.");
        var index=Networks.FindIndex(x=>x.Name==network.Name && x.Kind==network.Kind && x.Key==Month);
        if(index<0)throw new ArgumentException("Обновите список сетей.");
        Networks[index]=Networks[index] with{Limit=gb,Notified=0};
        dirty=true;Save();
    }
    internal static bool Mobile(string name)=>new[]{"iphone","android","hotspot","раздача","rndis","remote ndis","galaxy","redmi","pixel ","huawei","xiaomi"}.Any(t=>name.Contains(t,StringComparison.OrdinalIgnoreCase));
    internal void Sample(string id,string fallback,string kind,long bytes,Action<string,string> notify)
    {
        if(kind is not ("Wi-Fi" or "Мобильная" or "Ethernet") || bytes<0)return;
        var profile=profiles.GetValueOrDefault(id.Trim('{','}').ToUpperInvariant());
        if(profile==null && kind=="Wi-Fi")return;
        string name=profile?.Name??fallback;
        if(profile?.Mobile==true || Mobile(name+" "+fallback))kind="Мобильная · "+kind;
        var key=Month;
        int index=Networks.FindIndex(x=>x.Name==name && x.Kind==kind && x.Key==key);
        if(index<0)
        {
            var prior=Networks.LastOrDefault(x=>x.Name==name && x.Kind==kind);
            index=Networks.Count;
            Networks.Add(new(key,name,kind,0,prior?.Limit??0,0));
            dirty=true;
        }
        var n=Networks[index];
        long value=n.Bytes+bytes;
        int threshold=n.Limit<=0?0:value>=n.Limit*1000000000m?100:value>=n.Limit*800000000m?80:0;
        if(threshold>n.Notified)notify("Лимит сети · "+threshold+"%",Format(value)+" из "+n.Limit+" ГБ");
        Networks[index]=n with{Bytes=value,Notified=Math.Max(n.Notified,threshold)};
        dirty|=bytes>0 || threshold>n.Notified;
    }
    internal void Invalidate(){refreshAt=0;profiles=new Dictionary<string,ProfileInfo>();}
    internal async void Refresh()
    {
        if(reading || Environment.TickCount64<refreshAt)return;
        reading=true;
        refreshAt=Environment.TickCount64+15000;
        try
        {
            (profiles,Dns,Online)=await Task.Run(Read);
            if(Environment.TickCount64>=saveAt)Save();
        }
        catch(Exception){Online=null;}
        finally{reading=false;}
    }
    [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetworkConnection
    {
        void GetNetwork(out IntPtr result);
        void Internet(out short result);
        void Connected(out short result);
        void Connectivity(out int result);
        void GetConnectionId(out Guid result);
        void GetAdapterId(out Guid result);
    }
    internal static (Dictionary<string,ProfileInfo>,string,bool?) Read()
    {
        var dns=new HashSet<string>();
        var cards=NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==OperationalStatus.Up && x.NetworkInterfaceType!=NetworkInterfaceType.Loopback).ToArray();
        foreach(var c in cards)
        {
            try{foreach(var d in c.GetIPProperties().DnsAddresses)dns.Add(d.ToString());}catch(NetworkInformationException){}
        }
        bool? online=null;
        var profiles=new Dictionary<string,ProfileInfo>();
        try
        {
            dynamic manager=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"),true)!)!;
            online=manager.IsConnectedToInternet;
            foreach(dynamic connection in manager.GetNetworkConnections())
            {
                if(!connection.IsConnected)continue;
                ((INetworkConnection)connection).GetAdapterId(out Guid id);
                string name=connection.GetNetwork().GetName();
                var card=cards.FirstOrDefault(c=>Guid.TryParse(c.Id,out var g) && g==id);
                profiles[id.ToString("D").ToUpperInvariant()]=new(name,Mobile(name+" "+card?.Description) || card?.NetworkInterfaceType is NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2);
            }
        }
        catch(Exception){}
        return (profiles,string.Join("   ·   ",dns),online);
    }
}
internal static class Insights
{
    internal static bool Success(LinkSample x)=>x.Online && (x.Replies>0 || x.Code!=null);
    internal static (int Count,int Minutes) Outages(IEnumerable<LinkSample> samples,int interval)
    {
        var a=samples.OrderBy(x=>x.At).ToArray();
        int count=0;
        double minutes=0;
        bool lost=false;
        for(int i=0;i<a.Length;i++)
        {
            if(Success(a[i])){lost=false;continue;}
            if(!lost)count++;
            lost=true;
            if(i+1==a.Length)break;
            var gap=(a[i+1].At-a[i].At).TotalMinutes;
            if(gap>Math.Max(5,interval)*1.6){lost=false;continue;}
            minutes+=gap;
        }
        return (count,(int)Math.Round(minutes));
    }
    internal static IEnumerable<string> Advice(TrafficRow[] rows, DateTime now, Preferences prefs,LinkMonitor monitor)
    {
        var today=DateOnly.FromDateTime(now);
        var summary=WatchSummary.Create(rows,now,prefs.StartDay,prefs.Limit,prefs.PricePerGb);
        if(summary.Exhaustion is {} end)yield return summary.Remainder==0?"Зарубежный лимит исчерпан.":$"При текущем расходе лимита хватит примерно до {end:dd.MM}. На день остаётся {Format(summary.PerDay)}.";
        if(summary.Night.FirstOrDefault() is {} night)yield return $"С 23:00 до 07:00 больше всего трафика у {night.App} — {Format(night.Total)}, из них загружено {Format(night.Received)}.";
        var week=rows.Where(x=>x.Zone!=TrafficZone.Local && x.Day>=today.AddDays(-7) && x.Day<=today && x.Hour<=now.Hour).ToArray();
        var days=week.Where(x=>x.Day<today).Select(x=>x.Day).Distinct().Count();
        if(days>=3)
        {
            foreach(var a in week.GroupBy(x=>x.App).Select(g=>(g.Key,Today:g.Where(x=>x.Day==today).Sum(x=>x.Total),Mean:g.Where(x=>x.Day<today).Sum(x=>x.Total)/days))
                .Where(x=>x.Mean>0 && x.Today>10000000 && x.Today>1.5*x.Mean).OrderByDescending(x=>x.Today-x.Mean).Take(3))
                yield return $"{a.Key} сегодня использует на {a.Today*100d/a.Mean-100:N0}% больше обычного к этому часу · {Format(a.Today)} против {Format(a.Mean)}.";
        }
        var probes=monitor.Samples.Where(x=>x.At>now.AddDays(-7)).ToArray();
        if(probes.Length>0)
        {
            var o=Outages(probes,monitor.Minutes);
            yield return $"За 7 дней узел проверки не отвечал в {o.Count} эпизодах. По интервалам проверок это примерно {o.Minutes} мин.";
        }
        var first=new DateOnly(today.Year,today.Month,1);
        var prev=first.AddMonths(-1);
        int n=Math.Min(today.Day,DateTime.DaysInMonth(prev.Year,prev.Month));
        long Total(DateOnly start)=>rows.Where(x=>x.Zone!=TrafficZone.Local && x.Day>=start && x.Day<start.AddDays(n) && (x.Day.Day<n || x.Hour<=now.Hour)).Sum(x=>x.Total);
        if(Total(prev)>0)
        {
            long delta=Total(prev)-Total(first);
            yield return $"За первые {n} дн. до {now.Hour}:59 · сейчас {Format(Total(first))}, месяц назад {Format(Total(prev))}. Расход {(delta>=0?"снизился":"вырос")} на {Format(Math.Abs(delta))}.";
            if(prefs.PricePerGb>0)
            {
                long Foreign(DateOnly start)=>rows.Where(x=>x.Zone==TrafficZone.Foreign && x.Day>=start && x.Day<start.AddDays(n) && (x.Day.Day<n || x.Hour<=now.Hour)).Sum(x=>x.Total);
                var priced=Foreign(prev)-Foreign(first);
                yield return $"Зарубежный трафик по тарифу {prefs.PricePerGb} ₽/ГБ · {(priced>=0?"экономия":"дополнительный расход")} {Math.Abs(priced)*prefs.PricePerGb/1000000000m:N2} ₽.";
            }
        }
        else yield return "Сравнение месяцев появится, когда накопится история прошлого месяца.";
    }
}
