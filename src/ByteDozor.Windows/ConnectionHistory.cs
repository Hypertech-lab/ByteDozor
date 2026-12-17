using System.Net.NetworkInformation;
using System.Windows;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal sealed class ConnectionHistory
{
    internal Action<string,string,string,long>? Measured;
    internal LinkMonitor Quality {get;}=new();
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
            Measured?.Invoke(c.Id,c.Name,c.Kind,dt is >0 and <=10000?up+down:0);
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
    private LinkMonitor Monitor => history.Quality;
    private IReadOnlyList<LinkSample>? shown;
    private void RefreshNetwork()
    {
        Adapters.ItemsSource=history.Adapters;
        VpnSummary.Text="Средний поток программ за сеанс    ·    "+history.Comparison;
        Incidents.Text=history.Journal.Length==0?"Ожидаем первые измерения…":history.Journal;
        Probe.IsEnabled=!Monitor.Busy;
        Quality.Text=Monitor.Busy?"Проверяем связь с yandex.ru…":Monitor.Latest?.ToString()??"Проверок пока нет.";
        if(Monitor.Error.Length!=0) Quality.Text+="    "+Monitor.Error;
        ScheduleInfo.Text=Monitor.Minutes==0?"Расписание выключено. Ручные проверки на диск не записываются.":
            $"Каждые {Monitor.Minutes} мин при активном сборе. Журнал за 30 дней хранится на этом компьютере.";
        ClearJournal.IsEnabled=Monitor.Samples.Count>0 || Monitor.Latest!=null || Monitor.Error.Length!=0;
        if(shown==Monitor.Samples)return;
        shown=Monitor.Samples;
        SamplesGrid.ItemsSource=shown;
        int offline=shown.Count(x=>!x.Online);
        int failed=shown.Count(x=>x.Online && x.Code==null);
        SampleStats.Text=shown.Count==0?"Журнал проверок пуст":$"Проверок {shown.Count}    ·    Без сети {offline}    ·    Без ответа HTTPS при доступной сети {failed}";
        SamplesGrid.Visibility=shown.Count==0?Visibility.Collapsed:Visibility.Visible;
    }
    private async void Probe_Click(object sender,RoutedEventArgs e)
    {
        Probe.IsEnabled=false;
        Quality.Text="Проверяем связь с yandex.ru…";
        await Monitor.Run(token:stop.Token);
        shown=null;
        RefreshNetwork();
    }
    private void Schedule_Click(object sender,RoutedEventArgs e)
    {
        if(Interval.SelectedIndex<0)return;
        int minutes=LinkMonitor.Intervals[Interval.SelectedIndex];
        if(minutes==Monitor.Minutes){ScheduleInfo.Text="Этот режим уже выбран.";return;}
        if(minutes>0 && !Confirm($"Проверять yandex.ru каждые {minutes} мин во время сбора, в том числе в трее? Сервер увидит внешний IP. Проверки расходуют трафик. Результаты ручных и автоматических проверок будут храниться локально до 30 дней."))
        {Interval.SelectedIndex=Array.IndexOf(LinkMonitor.Intervals,Monitor.Minutes);return;}
        var old=prefs.ProbeMinutes;
        try
        {
            prefs.ProbeMinutes=minutes;
            Paths.Write(paths.Settings,prefs);
            Monitor.Schedule(minutes);
            RefreshNetwork();
        }
        catch(Exception ex){prefs.ProbeMinutes=old;Quality.Text=ex.Message;}
    }
    private void ClearJournal_Click(object sender,RoutedEventArgs e)
    {
        if(!Confirm("Удалить все результаты проверок связи? Расписание и статистика трафика сохранятся."))return;
        try{Monitor.Clear();shown=null;RefreshNetwork();}
        catch(Exception ex){Quality.Text=ex.Message;}
    }
    private void CopyQuality_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var lines=Monitor.Samples.AsEnumerable();
            if(Monitor.Latest is {} latest && latest!=Monitor.Samples.FirstOrDefault())lines=lines.Prepend(latest);
            Clipboard.SetText("БайтДозор · проверки yandex.ru\n"+string.Join("\n",lines)+"\n"+speedNote+"\nСостояние сети за сеанс\n"+history.Journal);
            ((System.Windows.Controls.Button)sender).Content="Скопировано";
        }
        catch(System.Runtime.InteropServices.ExternalException){Quality.Text="Буфер обмена занят.";}
    }
}
