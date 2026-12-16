using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Windows;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal sealed class ConnectionHistory
{
    internal sealed record Reading(string Id,string Name,string Kind,long Sent,long Received);
    internal sealed record Stat(string Name,string Kind,string Up,string Down,string Total);
    private readonly Dictionary<string,Reading> previous=new();
    private readonly Dictionary<string,long> volumes=new();
    private readonly List<string> log=new();
    internal Stat[] Adapters {get;private set;}=[];
    internal string Journal=>string.Join(Environment.NewLine,log.Take(15));
    private long last;
    private bool? available;
    private bool vpn;
    private readonly long[] seconds=new long[2], traffic=new long[2];
    internal string Comparison=>string.Join("    ·    ",Enumerable.Range(0,2).Select(i=>
        (i==0?"Без VPN":"С VPN")+"   "+(seconds[i]<5000?"мало данных":Format(traffic[i]*1000/seconds[i])+"/с")));
    internal static string Kind(NetworkInterfaceType type,string name)
    {
        if(type is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp ||
           new[]{"vpn","wireguard","wintun","tailscale","tap-windows","tun2socks"}.Any(t=>name.Contains(t,StringComparison.OrdinalIgnoreCase)))return "VPN / туннель";
        return type switch
        {
            NetworkInterfaceType.Wireless80211=>"Wi-Fi",NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet=>"Ethernet",
            NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2=>"Мобильная",_=>"Другое"
        };
    }
    internal void Read(MonitorState? state)
    {
        long now=Environment.TickCount64;
        if(last!=0 && now-last<1500)return;
        try
        {
            var readings=new List<Reading>();
            foreach(var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if(card.NetworkInterfaceType==NetworkInterfaceType.Loopback || card.OperationalStatus!=OperationalStatus.Up)continue;
                try
                {
                    var stats=card.GetIPStatistics();
                    readings.Add(new(card.Id,card.Name,Kind(card.NetworkInterfaceType,card.Name+" "+card.Description),
                        stats.BytesSent,stats.BytesReceived));
                }
                catch(NetworkInformationException){}
            }
            Record(readings,NetworkInterface.GetIsNetworkAvailable(),state,now);
        }
        catch(Exception ex) when(ex is NetworkInformationException or InvalidOperationException or NotSupportedException){}
    }
    internal void Record(List<Reading> cards,bool online,MonitorState? state,long now)
    {
        long dt=last==0?0:Math.Max(0,now-last);
        bool tunnel=cards.Any(c=>c.Kind=="VPN / туннель");
        if(online!=available || tunnel!=vpn)
        {
            log.Insert(0,$"{DateTime.Now:dd.MM  HH:mm:ss}    "+(online?"Сеть доступна":"Нет доступной сети")+
                (tunnel?"    ·    обнаружен туннель":""));
            if(log.Count>100)log.RemoveAt(log.Count-1);
        }
        if(dt is >0 and <=10000 && online && available==true && tunnel==vpn && state!=null)
        {
            int i=tunnel?1:0;
            seconds[i]+=dt;
            traffic[i]+=(long)((state.Up+state.Down)*(dt/1000d));
        }
        Adapters=cards.Select(c=>
        {
            var old=previous.GetValueOrDefault(c.Id)??c;
            long up=Math.Max(0,c.Sent-old.Sent),down=Math.Max(0,c.Received-old.Received);
            long total=volumes[c.Id]=volumes.GetValueOrDefault(c.Id)+up+down;
            string Rate(long n)=>dt<=0?"—":Format((long)(n*1000d/dt))+"/с";
            return new Stat(c.Name,c.Kind,Rate(up),Rate(down),Format(total));
        }).ToArray();
        previous.Clear();
        foreach(var c in cards) previous[c.Id]=c;
        last=now;vpn=tunnel;available=online;
    }
}

internal partial class WatchWindow
{
    private void RefreshNetwork()
    {
        Adapters.ItemsSource=history.Adapters;
        VpnSummary.Text="Средний поток программ за сеанс    ·    "+history.Comparison;
        Incidents.Text=history.Journal.Length==0?"Ожидаем первые измерения…":history.Journal;
    }
    private string measurement="";
    private async void Probe_Click(object sender,RoutedEventArgs e)
    {
        Probe.IsEnabled=false;
        Quality.Text="Проверяем задержку и доступность…";
        var token=stop.Token;
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            var results=new List<long>();
            using var ping=new Ping();
            for(int i=0;i<5;i++)
            {
                try
                {
                    var response=await ping.SendPingAsync("yandex.ru",TimeSpan.FromSeconds(1.5),cancellationToken:timeout.Token);
                    if(response.Status==IPStatus.Success)results.Add(response.RoundtripTime);
                }
                catch(PingException){}
                await Task.Delay(250,timeout.Token);
            }
            var delay=results.Count==0?"Нет ответов ICMP":$"Средняя задержка {results.Average():N0} мс";
            measurement=$"{DateTime.Now:dd.MM HH:mm}   ·   yandex.ru   ·   {delay}   ·   Без ответа {5-results.Count} из 5";
            using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(5)};
            var sw=Stopwatch.StartNew();
            using var request=new HttpRequestMessage(HttpMethod.Head,"https://yandex.ru/");
            using var result=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            measurement+=$"   ·   HTTPS {(int)result.StatusCode} за {sw.ElapsedMilliseconds} мс";
            Quality.Text=measurement+". Сервер может ограничивать ответы ICMP.";
        }
        catch(Exception ex) when(ex is PingException or HttpRequestException or OperationCanceledException or System.Net.Sockets.SocketException)
        {Quality.Text=measurement+"   Проверку не удалось завершить.";}
        finally{Probe.IsEnabled=true;}
    }
    private void CopyQuality_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText("БайтДозор · состояние сетевых интерфейсов Windows за текущий сеанс\n"+measurement+"\n"+speedNote+"\n"+history.Journal);
            ((System.Windows.Controls.Button)sender).Content="Скопировано";
        }
        catch(System.Runtime.InteropServices.ExternalException){Quality.Text="Буфер обмена занят.";}
    }
}
